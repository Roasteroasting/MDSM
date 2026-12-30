using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using MDSM.Gameplay;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Rendering;

public sealed partial class WorldRenderer
{
    private readonly record struct SectionMeshJob(
        CubicSection Source,
        SectionCoord Coord,
        int Revision,
        int WaterRevision,
        Task<StreamedMeshResult> Task);

    private const int MaxSectionJobs = 6;
    private readonly Dictionary<SectionCoord, ChunkMesh> _sectionMeshes = new();
    private readonly Dictionary<SectionCoord, int> _sectionBuiltRevisions = new();
    private readonly HashSet<SectionCoord> _activeSectionJobs = new();
    private readonly List<SectionMeshJob> _sectionJobs = new(MaxSectionJobs);
    private readonly Queue<(SectionMeshJob Job, StreamedMeshResult Result)> _readySectionResults = new();
    private readonly Queue<ChunkMesh> _retiringSections = new();
    private readonly List<SectionCoord> _staleSections = new();
    private readonly List<(CubicSection Section, float Score)> _dirtySectionsScratch = new();
    private long _sectionBufferBytes;
    private long _retiringSectionBytes;
    private long _sectionVertexCount;
    private int _lastPrunedSectionVersion = -1;
    private long _lastPrunedCamX = long.MinValue, _lastPrunedCamZ;
    private int _lastPrunedRenderDist = -1;

    internal int VisibleCubicSections { get; private set; }
    internal int CubicMeshCount => _sectionMeshes.Count;
    internal int RetiringCubicCount => _retiringSections.Count;
    internal long CubicBufferBytes => _sectionBufferBytes + _retiringSectionBytes;

    private void EnqueueRetireSection(SectionCoord coord)
    {
        if (_sectionMeshes.Remove(coord, out var mesh))
        {
            _sectionBufferBytes -= mesh.BufferBytes;
            _sectionVertexCount -= mesh.VertexCount;
            _retiringSectionBytes += mesh.BufferBytes;
            _retiringSections.Enqueue(mesh);
        }
    }

    private void InvalidateAllInfiniteSections()
    {
        _sectionBuiltRevisions.Clear();
        // Keep existing GPU meshes visible until each bounded replacement finishes.
    }

    private void DrainSectionJobs()
    {
        for (int i = _sectionJobs.Count - 1; i >= 0; i--)
        {
            var job = _sectionJobs[i];
            try
            {
                var result = job.Task.GetAwaiter().GetResult();
                ReturnBuilder(result.Terrain);
            }
            catch (Exception) { }
        }
        _sectionJobs.Clear();
        while (_readySectionResults.TryDequeue(out var ready))
            ReturnBuilder(ready.Result.Terrain);
        _activeSectionJobs.Clear();
    }

    private void PrepareUnifiedSections(Camera camera, int budget, bool initial)
    {
        long start = Stopwatch.GetTimestamp();
        RebuiltChunks = 0;
        TerrainBuildMilliseconds = WaterBuildMilliseconds = 0;
        _frustum.Matrix = camera.View * camera.Projection(_device.Viewport.AspectRatio);

        var camAbs = _world.AbsolutePosition(camera.Position);
        var camSec = SectionCoord.At((long)Math.Floor(camAbs.X), (int)Math.Floor(camAbs.Y), (long)Math.Floor(camAbs.Z));
        long originX = _world.OriginX;
        long originZ = _world.OriginZ;
        int renderDist = Math.Max(4, _world.StreamedRenderDistance);
        int evictDist = renderDist + 1;

        // 1. Retire built revisions & GPU meshes for unloaded or out-of-render-distance sections.
        int currentSectionVersion = _world.SectionVersion;
        bool needPrune = _lastPrunedSectionVersion != currentSectionVersion
            || _lastPrunedCamX != camSec.X
            || _lastPrunedCamZ != camSec.Z
            || _lastPrunedRenderDist != renderDist;
        if (needPrune && (_sectionBuiltRevisions.Count > 0 || _sectionMeshes.Count > 0))
        {
            _lastPrunedSectionVersion = currentSectionVersion;
            _lastPrunedCamX = camSec.X;
            _lastPrunedCamZ = camSec.Z;
            _lastPrunedRenderDist = renderDist;

            _staleSections.Clear();
            foreach (var coord in _sectionBuiltRevisions.Keys)
                if (!_world.TryGetCubicSection(coord, out _)
                    || Math.Abs(coord.X - camSec.X) > evictDist
                    || Math.Abs(coord.Z - camSec.Z) > evictDist)
                    _staleSections.Add(coord);
            for (int i = 0; i < _staleSections.Count; i++)
            {
                var coord = _staleSections[i];
                _sectionBuiltRevisions.Remove(coord);
                EnqueueRetireSection(coord);
                _water.EvictSection(coord);
            }
            _staleSections.Clear();
            foreach (var coord in _sectionMeshes.Keys)
                if (!_world.TryGetCubicSection(coord, out _)
                    || Math.Abs(coord.X - camSec.X) > evictDist
                    || Math.Abs(coord.Z - camSec.Z) > evictDist)
                    _staleSections.Add(coord);
            for (int i = 0; i < _staleSections.Count; i++)
            {
                var coord = _staleSections[i];
                EnqueueRetireSection(coord);
                _water.EvictSection(coord);
            }
        }

        // 2. Staggered GPU buffer disposal.
        int retireLimit = initial ? 24 : 4;
        int retired = 0;
        while (retired < retireLimit && _retiringSections.TryDequeue(out var old))
        {
            _retiringSectionBytes -= old.BufferBytes;
            old.Dispose();
            retired++;
            if (!initial && Stopwatch.GetElapsedTime(start).TotalMilliseconds >= 0.35)
                break;
        }

        // 3a. Always drain every completed worker task into _readySectionResults immediately so all
        //     MaxSectionJobs background workers stay continuously fed (never blocked by upload budget).
        for (int i = _sectionJobs.Count - 1; i >= 0; i--)
        {
            var job = _sectionJobs[i];
            if (!job.Task.IsCompleted) continue;
            _sectionJobs.RemoveAt(i);
            StreamedMeshResult result;
            try
            {
                result = job.Task.GetAwaiter().GetResult();
            }
            catch (Exception)
            {
                _activeSectionJobs.Remove(job.Coord);
                continue;
            }
            _readySectionResults.Enqueue((job, result));
        }

        // 3b. Upload ready background worker results within balanced live budget.
        int uploadLimit = initial ? Math.Max(budget, 12) : 6;
        long uploadStart = Stopwatch.GetTimestamp();
        SeasonProfile currentProfile = _world.Seasons.Profile;
        while (_readySectionResults.Count > 0)
        {
            if (!initial && (RebuiltChunks >= uploadLimit || (RebuiltChunks > 0 && Stopwatch.GetElapsedTime(uploadStart).TotalMilliseconds >= 1.25)))
                break;
            if (initial && RebuiltChunks >= uploadLimit)
                break;

            var (job, result) = _readySectionResults.Dequeue();
            _activeSectionJobs.Remove(job.Coord);
            try
            {
                if (!_world.TryGetCubicSection(job.Coord, out var live) || live != job.Source)
                    continue;
                if (Math.Abs(job.Coord.X - camSec.X) > evictDist || Math.Abs(job.Coord.Z - camSec.Z) > evictDist)
                    continue;
                if (result.Light != null)
                    _world.Lighting.AcceptSectionPage(job.Coord, result.Light, result.CompleteLight);

                bool terrainValid = result.Terrain != null
                    && live.Revision == job.Revision
                    && result.Terrain.SmoothLighting == SmoothLighting
                    && result.Terrain.FancyGraphics == FancyGraphics
                    && result.Terrain.FoliageProfile == currentProfile
                    && result.Terrain.BiomeBlendRadius == _biomeBlendRadius;
                bool waterValid = result.Water != null && live.WaterRevision == job.WaterRevision;

                if (terrainValid)
                {
                    _sectionBuiltRevisions[job.Coord] = job.Revision;
                    int totalVerts = result.Terrain.VertexCount + result.Terrain.TextVertexCount + result.Terrain.TranslucentVertexCount;
                    if (totalVerts == 0)
                    {
                        EnqueueRetireSection(job.Coord);
                    }
                    else
                    {
                        if (!_sectionMeshes.TryGetValue(job.Coord, out var mesh))
                        {
                            var bounds = new BoundingBox(
                                new Vector3(job.Coord.BlockX, job.Coord.BlockY, job.Coord.BlockZ),
                                new Vector3(job.Coord.BlockX + 16, job.Coord.BlockY + 16, job.Coord.BlockZ + 16));
                            mesh = new ChunkMesh(_device, job.Coord, bounds);
                            _sectionMeshes.Add(job.Coord, mesh);
                        }
                        long prevBytes = mesh.BufferBytes;
                        long prevVerts = mesh.VertexCount;
                        mesh.UploadPrepared(result.Terrain, job.Revision);
                        _sectionBufferBytes += mesh.BufferBytes - prevBytes;
                        _sectionVertexCount += mesh.VertexCount - prevVerts;
                    }
                }
                if (waterValid)
                    _water.UploadPreparedSection(job.Coord, result.Water, job.WaterRevision);

                if (terrainValid || waterValid)
                {
                    RebuiltChunks++;
                    PreparedChunks++;
                }
            }
            finally
            {
                ReturnBuilder(result.Terrain);
            }
        }
        TerrainBuildMilliseconds = Stopwatch.GetElapsedTime(uploadStart).TotalMilliseconds;

        // 4. Identify dirty sections within render distance (O(1) skip for empty-air / occluded-solid).
        int pendingDirty = _readySectionResults.Count;
        _dirtySectionsScratch.Clear();

        foreach (var section in _world.LoadedSections)
        {
            var coord = section.Coord;
            long dx = coord.X - camSec.X;
            long dz = coord.Z - camSec.Z;
            if (Math.Abs(dx) > renderDist || Math.Abs(dz) > renderDist) continue;

            bool needTerrain = !_sectionBuiltRevisions.TryGetValue(coord, out int builtRev) || builtRev != section.Revision;
            bool needWater = _water.SectionNeedsBuild(section);
            if (!needTerrain && !needWater) continue;

            if (needTerrain && !needWater && ChunkMeshBuilder.IsSectionDefinitelyEmpty(_world, section))
            {
                _sectionBuiltRevisions[coord] = section.Revision;
                EnqueueRetireSection(coord);
                continue;
            }

            pendingDirty++;
            if (_activeSectionJobs.Contains(coord)) continue;

            int dy = coord.Y - camSec.Y;
            float distSq = dx * dx + dy * dy + dz * dz;
            float score;
            if (Math.Abs(dx) <= 1 && Math.Abs(dz) <= 1 && Math.Abs(dy) <= 1)
            {
                score = distSq - 2_000_000f; // Immediate 3x3x3 around player first (edits + zero void fall).
            }
            else if (_sectionMeshes.ContainsKey(coord))
            {
                score = distSq + 25_000f; // Already visible terrain border refreshes trail unbuilt void holes.
            }
            else
            {
                var bounds = new BoundingBox(
                    new Vector3(section.OriginX - originX, section.OriginY, section.OriginZ - originZ),
                    new Vector3(section.OriginX - originX + 16, section.OriginY + 16, section.OriginZ - originZ + 16));
                score = _frustum.Intersects(bounds) ? distSq : distSq + 100_000f;
            }
            _dirtySectionsScratch.Add((section, score));
        }

        // 5. Dispatch up to MaxSectionJobs background workers (keep all 6 workers busy).
        if (_sectionJobs.Count < MaxSectionJobs && _dirtySectionsScratch.Count > 0
            && (initial || Stopwatch.GetElapsedTime(start).TotalMilliseconds < 2.2))
        {
            if (_dirtySectionsScratch.Count > 1)
                _dirtySectionsScratch.Sort((a, b) => a.Score.CompareTo(b.Score));

            int slots = MaxSectionJobs - _sectionJobs.Count;
            long dispatchStart = Stopwatch.GetTimestamp();
            for (int i = 0; i < _dirtySectionsScratch.Count && i < slots; i++)
            {
                if (!initial && i > 0 && Stopwatch.GetElapsedTime(dispatchStart).TotalMilliseconds >= 1.25)
                    break;

                var section = _dirtySectionsScratch[i].Section;
                var coord = section.Coord;
                bool buildTerrain = !_sectionBuiltRevisions.TryGetValue(coord, out int builtRev) || builtRev != section.Revision;
                bool buildWater = _water.SectionNeedsBuild(section);
                bool smooth = SmoothLighting;
                bool fancy = FancyGraphics;
                int biomeBlend = _biomeBlendRadius;
                int revision = section.Revision;
                int waterRevision = section.WaterRevision;
                World snapshot = _world.SectionMeshSnapshot(section);
                var localCoord = new SectionCoord(0, coord.Y, 0);
                bool cachedLight = _world.Lighting.CopyReadySectionPage(coord, snapshot.Lighting, localCoord);
                bool completeLight = !snapshot.HasMissingSections;

                var task = Task.Run(() =>
                {
                    try
                    {
                        snapshot.PopulateMissingSnapshotHeightmaps();
                        if (!snapshot.TryGetCubicSection(localCoord, out var center))
                            return new StreamedMeshResult(null, null, null, false);
                        ChunkMeshBuilder builder = null;
                        if (buildTerrain)
                        {
                            builder = RentBuilder();
                            builder.SmoothLighting = smooth;
                            builder.FancyGraphics = fancy;
                            builder.FoliageProfile = currentProfile;
                            builder.BiomeBlendRadius = biomeBlend;
                            builder.BuildSection(snapshot, center);
                        }
                        List<WaterFace> faces = null;
                        if (buildWater)
                        {
                            faces = new();
                            WaterMeshBuilder.BuildSection(snapshot, center, faces, biomeBlend);
                        }
                        byte[] lightData = cachedLight ? null : snapshot.Lighting.GetSectionPage(localCoord).Data;
                        return new StreamedMeshResult(builder, faces, lightData, completeLight);
                    }
                    finally
                    {
                        snapshot.Lighting.ReleaseWorkerScratch();
                    }
                });

                _sectionJobs.Add(new SectionMeshJob(section, coord, revision, waterRevision, task));
                _activeSectionJobs.Add(coord);
            }
        }

        // 6. Update public telemetry counters uniformly.
        MeshedChunks = _sectionBuiltRevisions.Count;
        GpuChunks = _sectionMeshes.Count;
        PendingChunks = pendingDirty;
        BufferBytes = _sectionBufferBytes + _retiringSectionBytes;
        VertexCount = _sectionVertexCount;
        PrepareMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    private void DisposeCubicSections()
    {
        DrainSectionJobs();
        foreach (var mesh in _sectionMeshes.Values)
            mesh.Dispose();
        _sectionMeshes.Clear();
        while (_retiringSections.TryDequeue(out var old))
            old.Dispose();
        _sectionBuiltRevisions.Clear();
        _dirtySectionsScratch.Clear();
        _staleSections.Clear();
        _sectionBufferBytes = 0;
        _retiringSectionBytes = 0;
        _sectionVertexCount = 0;
    }
}
