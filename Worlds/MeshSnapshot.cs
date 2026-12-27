using System;
using System.Collections.Generic;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds;

public sealed partial class World
{
    private HashSet<ChunkAddress> _meshMissing;
    private HashSet<SectionCoord> _meshMissingSections;
    internal bool IsMeshMissing(long cx, long cz) => _meshMissing != null && _meshMissing.Contains(new ChunkAddress(cx, cz));
    internal bool IsMeshSectionMissing(SectionCoord coord) => _meshMissingSections != null && _meshMissingSections.Contains(coord);
    internal bool HasMissingNeighbors => _meshMissing != null && _meshMissing.Count > 0;
    internal bool HasMissingSections => _meshMissingSections != null && _meshMissingSections.Count > 0;
    internal bool MeshSampleKnown(Point3 p) => TryMeshBlock(p, out _);

    internal bool TryMeshBlock(Point3 p, out BlockType block)
    {
        if (!IsInfinite || p.Y < MinY || p.Y >= MaxY) { block = GetBlock(p.X, p.Y, p.Z); return true; }
        var sc = SectionCoord.At(p.X, p.Y, p.Z);
        if (_residentSections.TryGetValue(sc, out var sec) && (_meshMissingSections == null || !_meshMissingSections.Contains(sc)))
        {
            block = sec.GetBlock(Coordinates.Mod16(p.X), p.Y & 15, Coordinates.Mod16(p.Z));
            return true;
        }
        if (p.Y >= 0 && TryGetChunkAt(p.X, p.Z, out var chunk) && (_meshMissing == null || !_meshMissing.Contains(ChunkAddress.At(p.X, p.Z))))
        {
            block = chunk.GetBlock(Coordinates.Mod(p.X, 16), p.Y, Coordinates.Mod(p.Z, 16));
            return true;
        }
        block = BlockType.Air;
        return false; // Only presentation treats unknown samples this way.
    }

    private static readonly MDSM.ContentModel.PaletteChunk MissingBedrockStorage =
        MDSM.ContentModel.PaletteChunk.Uniform(MDSM.ContentModel.BlockStates.Default(BlockType.Bedrock));
    private static readonly MDSM.ContentModel.PaletteSection MissingBedrockSection =
        new(MDSM.ContentModel.BlockStates.Default(BlockType.Bedrock));
    private static readonly MDSM.ContentModel.PaletteSection MissingAirSection =
        new(MDSM.ContentModel.BlockStates.Default(BlockType.Air));

    internal long MeshOriginX, MeshOriginZ;
    internal BetaDensityGenerator SnapshotTerrainGen;
    internal ColumnHeightmapCache LiveHeightmaps;
    internal long SnapshotCenterChunkX, SnapshotCenterChunkZ;

    internal void PopulateMissingSnapshotHeightmaps()
    {
        if (Heightmaps == null || LiveHeightmaps == null || SnapshotTerrainGen == null) return;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            var localAddr = new ChunkAddress(dx, dz);
            if (Heightmaps.TryGet(localAddr, out _)) continue;
            var srcCol = new ChunkAddress(SnapshotCenterChunkX + dx, SnapshotCenterChunkZ + dz);
            var map = LiveHeightmaps.GetOrCompute(srcCol, SnapshotTerrainGen);
            if (map != null) Heightmaps.SetForSnapshot(localAddr, map);
        }
    }

    internal World SectionMeshSnapshot(CubicSection center)
    {
        var copy = new World(Seed, Climate);
        copy._config = _config;
        copy.MeshOriginX = center.OriginX;
        copy.MeshOriginZ = center.OriginZ;
        copy.Heightmaps = new ColumnHeightmapCache();
        copy.LiveHeightmaps = Heightmaps;
        copy.SnapshotTerrainGen = ChunkLifecycle?.Generator as BetaDensityGenerator;
        copy.SnapshotCenterChunkX = center.Coord.X;
        copy.SnapshotCenterChunkZ = center.Coord.Z;

        int minSecY = MinY >> 4;
        int maxSecY = (MaxY >> 4) - 1;

        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            var srcCol = new ChunkAddress(center.Coord.X + dx, center.Coord.Z + dz);
            ColumnHeightmap map = null;
            if (Heightmaps != null && Heightmaps.TryGet(srcCol, out map))
                copy.Heightmaps.SetForSnapshot(new ChunkAddress(dx, dz), map);

            for (int dy = -1; dy <= 1; dy++)
            {
                int sy = center.Coord.Y + dy;
                if (sy < minSecY || sy > maxSecY) continue;
                var localCoord = new SectionCoord(dx, sy, dz);
                var srcCoord = new SectionCoord(center.Coord.X + dx, sy, center.Coord.Z + dz);
                if (_residentSections.TryGetValue(srcCoord, out var src))
                {
                    var cloned = new CubicSection(localCoord, src.Storage.CloneReadOnly());
                    cloned.CopyCachesFrom(src);
                    copy._residentSections[localCoord] = cloned;
                }
                else if (sy >= Height / 16)
                {
                    // Unloaded upper sky sections must NEVER act as an opaque bedrock roof over mountains.
                    copy._residentSections[localCoord] = new CubicSection(localCoord, MissingAirSection);
                    if (map == null || sy * 16 <= map.HighestNonAirY + 16)
                        (copy._meshMissingSections ??= new()).Add(localCoord);
                }
                else
                {
                    copy._residentSections[localCoord] = new CubicSection(localCoord, MissingBedrockSection);
                    (copy._meshMissingSections ??= new()).Add(localCoord);
                }
            }
        }

        Point3 origin = new(center.OriginX, 0, center.OriginZ);
        copy.Industry.CopyGeometry(Industry, origin);
        copy.Lighting.CopyTowers(Lighting, origin);
        copy.Household.CopyLights(Household, origin);
        copy.Electricity.CopyConsumerGeometry(Electricity, origin);

        Point3 Relative(Point3 p) => new(p.X - center.OriginX, p.Y, p.Z - center.OriginZ);

        // Copy structure index membership within the 3x3x3 section halo (keeping true Y).
        if (Structures.Count > 0)
        {
            int yMin = center.OriginY - 16;
            int yMax = center.OriginY + 32;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                if (Structures.TryGetChunkCells(new ChunkAddress(center.Coord.X + dx, center.Coord.Z + dz), out var cells))
                    foreach (var cell in cells)
                        if (cell.Y >= yMin && cell.Y < yMax)
                            copy.Structures.AttachIndex(Relative(cell));
        }

        if (Signs.Count > 0)
        {
            long xMin = center.OriginX - 16, xMax = center.OriginX + 32;
            int yMin = center.OriginY - 16, yMax = center.OriginY + 32;
            long zMin = center.OriginZ - 16, zMax = center.OriginZ + 32;
            foreach (var pair in Signs)
            {
                var k = pair.Key;
                if (k.X >= xMin && k.X < xMax && k.Y >= yMin && k.Y < yMax && k.Z >= zMin && k.Z < zMax)
                    copy.Signs[Relative(k)] = pair.Value;
            }
        }

        if (Fire.Count > 0)
            Fire.CopyChunkTo(new ChunkAddress(center.Coord.X, center.Coord.Z), origin, copy.Fire);

        if (Containers.Entries.Count > 0)
            Containers.CopyActiveHaloTo(origin, copy.Containers);

        copy.Lighting.UseWorkerScratch();
        return copy;
    }

    internal World MeshSnapshot(Chunk center, bool includeLighting = true)
    {
        var copy = new World(Seed, Climate);
        copy._config = _config;
        copy.MeshOriginX = center.OriginX;
        copy.MeshOriginZ = center.OriginZ;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            Chunk chunk;
            bool present = TryGetChunkAt(center.OriginX + dx * 16, center.OriginZ + dz * 16, out var source);
            if (present)
            {
                chunk = new Chunk(dx, dz, source.Storage.CloneReadOnly(), allocateSurface: dx == 0 && dz == 0);
                if (dx == 0 && dz == 0) chunk.CopyCachesFrom(source);
            }
            else
            {
                chunk = new Chunk(dx, dz, MissingBedrockStorage, allocateSurface: false);
                (copy._meshMissing ??= new()).Add(new(dx, dz));
            }
            copy._resident.Add(new(dx, dz), chunk);
            if (present)
            {
                for (int sy = 0; sy < Height / 16; sy++)
                {
                    var localSc = new SectionCoord(dx, sy, dz);
                    copy._residentSections[localSc] = new CubicSection(localSc, chunk.Storage.Section(sy));
                }
            }
        }
        copy.RefreshResidents();
        if (IsInfinite && _residentSections.Count > 0)
        {
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                var subCoord = new SectionCoord(center.X + dx, -1, center.Z + dz);
                if (_residentSections.TryGetValue(subCoord, out var subSec))
                {
                    var localSub = new SectionCoord(dx, -1, dz);
                    copy._residentSections[localSub] = new CubicSection(localSub, subSec.Storage.CloneReadOnly());
                }
            }
        }
        copy.Industry.CopyGeometry(Industry, new(center.OriginX, 0, center.OriginZ));
        copy.Lighting.CopyTowers(Lighting, new(center.OriginX, 0, center.OriginZ));
        copy.Household.CopyLights(Household, new(center.OriginX, 0, center.OriginZ));
        copy.Electricity.CopyConsumerGeometry(Electricity, new(center.OriginX, 0, center.OriginZ));
        Point3 Relative(Point3 p) => new(p.X - center.OriginX, p.Y, p.Z - center.OriginZ);
        if (Structures.Count > 0)
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                if (Structures.TryGetChunkCells(new(center.X + dx, center.Z + dz), out var cells))
                    foreach (var cell in cells) copy.Structures.AttachIndex(Relative(cell));
        if (Signs.Count > 0)
            foreach (var pair in Signs) if (pair.Key.X >= center.OriginX - 16 && pair.Key.X < center.OriginX + 32 && pair.Key.Z >= center.OriginZ - 16 && pair.Key.Z < center.OriginZ + 32) copy.Signs[Relative(pair.Key)] = pair.Value;
        if (Fire.Count > 0)
            Fire.CopyChunkTo(new(center.X, center.Z), new(center.OriginX, 0, center.OriginZ), copy.Fire);
        if (Containers.Entries.Count > 0)
            Containers.CopyActiveHaloTo(new(center.OriginX, 0, center.OriginZ), copy.Containers);
        if (includeLighting) copy.Lighting.SetSnapshot((byte[])Lighting.GetPage(center.X, center.Z).Data.Clone());
        else copy.Lighting.UseWorkerScratch();
        return copy;
    }
}
