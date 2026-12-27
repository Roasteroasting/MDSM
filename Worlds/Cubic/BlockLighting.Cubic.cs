using System;
using System.Buffers;
using System.Collections.Generic;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds;

public sealed partial class BlockLighting
{
    internal const int SectionPageSide = 18;
    internal const int SectionPageLength = SectionPageSide * SectionPageSide * SectionPageSide; // 5,832 bytes
    private const int MaximumCachedSections = 2048;

    internal sealed class SectionPage
    {
        internal readonly SectionCoord Coord;
        internal readonly byte[] Data;
        internal bool Dirty;
        internal bool Complete;

        internal SectionPage(SectionCoord coord)
        {
            Coord = coord;
            Data = new byte[SectionPageLength];
        }

        internal SectionPage(SectionCoord coord, byte[] data)
        {
            Coord = coord;
            Data = data;
        }

        internal byte At(long x, int y, long z)
        {
            int lx = (int)(x - Coord.BlockX) + 1;
            int ly = y - Coord.BlockY + 1;
            int lz = (int)(z - Coord.BlockZ) + 1;
            if ((uint)lx >= SectionPageSide || (uint)ly >= SectionPageSide || (uint)lz >= SectionPageSide)
                return 0;
            return Data[(ly * SectionPageSide + lz) * SectionPageSide + lx];
        }
    }

    private readonly object _secGate = new();
    private readonly Dictionary<SectionCoord, LinkedListNode<SectionPage>> _sectionPages = new();
    private readonly LinkedList<SectionPage> _sectionLru = new();
    private SectionPage _snapshotSectionPage;
    private byte[] _pooledSectionSnapshotData;

    internal void ReleaseSectionWorkerScratch()
    {
        if (_pooledSectionSnapshotData != null)
        {
            ArrayPool<byte>.Shared.Return(_pooledSectionSnapshotData);
            _pooledSectionSnapshotData = null;
            _snapshotSectionPage = null;
        }
    }

    internal void SetSectionSnapshot(SectionCoord coord, byte[] packed)
    {
        if (_workerScratch)
        {
            if (_pooledSectionSnapshotData != null)
                ArrayPool<byte>.Shared.Return(_pooledSectionSnapshotData);
            byte[] rented = ArrayPool<byte>.Shared.Rent(SectionPageLength);
            packed.AsSpan(0, SectionPageLength).CopyTo(rented);
            _pooledSectionSnapshotData = rented;
            _snapshotSectionPage = new SectionPage(coord, rented) { Complete = true, Dirty = false };
            return;
        }
        _snapshotSectionPage = new SectionPage(coord) { Complete = true, Dirty = false };
        packed.AsSpan(0, SectionPageLength).CopyTo(_snapshotSectionPage.Data);
    }

    internal bool HasSectionPage(SectionCoord coord)
    {
        lock (_secGate)
            return _sectionPages.ContainsKey(coord);
    }

    internal bool CopyReadySectionPage(SectionCoord coord, BlockLighting target, SectionCoord targetCoord)
    {
        lock (_secGate)
        {
            if (!_sectionPages.TryGetValue(coord, out var node) || node.Value.Dirty || !node.Value.Complete)
                return false;
            _sectionLru.Remove(node);
            _sectionLru.AddLast(node);
            target.SetSectionSnapshot(targetCoord, node.Value.Data);
            return true;
        }
    }

    internal void AcceptSectionPage(SectionCoord coord, ReadOnlySpan<byte> packed, bool complete = true)
    {
        lock (_secGate)
        {
            SectionPage page;
            if (_sectionPages.TryGetValue(coord, out var node))
            {
                _sectionLru.Remove(node);
                _sectionLru.AddLast(node);
                page = node.Value;
            }
            else if (_sectionPages.Count >= MaximumCachedSections)
            {
                var first = _sectionLru.First;
                _sectionLru.RemoveFirst();
                _sectionPages.Remove(first.Value.Coord);
                page = new SectionPage(coord);
                _sectionPages.Add(coord, _sectionLru.AddLast(page));
            }
            else
            {
                page = new SectionPage(coord);
                _sectionPages.Add(coord, _sectionLru.AddLast(page));
            }
            packed[..SectionPageLength].CopyTo(page.Data);
            page.Complete = complete;
            page.Dirty = false;
            BuiltPages++;
        }
    }

    internal void InvalidateSection(SectionCoord coord)
    {
        lock (_secGate)
        {
            for (int dy = -1; dy <= 1; dy++)
            for (long dz = -1; dz <= 1; dz++)
            for (long dx = -1; dx <= 1; dx++)
            {
                var sc = new SectionCoord(coord.X + dx, coord.Y + dy, coord.Z + dz);
                if (_sectionPages.TryGetValue(sc, out var node))
                    node.Value.Dirty = true;
            }
        }
    }

    internal SectionPage GetSectionPage(SectionCoord coord)
    {
        if (_snapshotSectionPage != null && _snapshotSectionPage.Coord == coord)
            return _snapshotSectionPage;

        SectionPage toBuild = null;
        lock (_secGate)
        {
            if (_sectionPages.TryGetValue(coord, out var node))
            {
                _sectionLru.Remove(node);
                _sectionLru.AddLast(node);
                if (!node.Value.Dirty) return node.Value;
                toBuild = node.Value;
            }
        }

        if (toBuild != null)
        {
            BuildSectionPage(toBuild);
            return toBuild;
        }

        var page = new SectionPage(coord);
        BuildSectionPage(page);
        lock (_secGate)
        {
            if (_sectionPages.TryGetValue(coord, out var existing))
            {
                _sectionLru.Remove(existing);
                _sectionLru.AddLast(existing);
                if (!existing.Value.Dirty) return existing.Value;
                Buffer.BlockCopy(page.Data, 0, existing.Value.Data, 0, SectionPageLength);
                existing.Value.Complete = page.Complete;
                existing.Value.Dirty = false;
                return existing.Value;
            }
            var newNode = _sectionLru.AddLast(page);
            _sectionPages.Add(coord, newNode);
            while (_sectionLru.Count > MaximumCachedSections)
            {
                var first = _sectionLru.First;
                _sectionLru.RemoveFirst();
                _sectionPages.Remove(first.Value.Coord);
            }
            return page;
        }
    }

    internal bool TryGetCachedSectionPacked(Point3 p, out byte packed)
    {
        var sc = SectionCoord.At(p.X, p.Y, p.Z);
        lock (_secGate)
        {
            if (_sectionPages.TryGetValue(sc, out var node))
            {
                packed = node.Value.At(p.X, p.Y, p.Z);
                return true;
            }
        }
        packed = 0;
        return false;
    }

    [ThreadStatic] private static CubicSection[] _tSecRefs;
    [ThreadStatic] private static ColumnHeightmap[] _tMaps;

    private void BuildSectionPage(SectionPage page)
    {
        // Local 44x44x44 BFS volume centered around the 16x16x16 section (full 14-block light halo).
        const int pad = 14;
        const int dim = 16 + pad * 2; // 44
        const int dim2 = dim * dim;   // 1,936
        const int vol = dim * dim * dim; // 85,184
        const int queueSize = 1 << 17; // 131,072
        const int queueMask = queueSize - 1;
        int maxSurfaceSectionY = (_world.MaxY >> 4) - 1;
        var center = page.Coord;
        long ox = center.BlockX - pad;
        int oy = center.BlockY - pad;
        long oz = center.BlockZ - pad;
        int topY = oy + dim - 1;

        // Pre-fetch 3x3x3 neighbor CubicSections uniformly across all Y levels.
        CubicSection[] secRefs = _tSecRefs ??= new CubicSection[27];
        Array.Clear(secRefs);
        bool anyEmitters = _towerSources.Count > 0;
        bool anyMissing = _world.HasMissingSections;
        bool allAirOrEmpty = true;

        for (int dy = -1; dy <= 1; dy++)
        {
            int sy = center.Y + dy;
            int yBase = (dy + 1) * 9;
            if (sy > maxSurfaceSectionY) continue;
            if (sy < (_world.MinY >> 4)) { allAirOrEmpty = false; continue; }
            for (int dz = -1; dz <= 1; dz++)
            {
                long sz = center.Z + dz;
                int zBase = yBase + (dz + 1) * 3;
                for (int dx = -1; dx <= 1; dx++)
                {
                    long sx = center.X + dx;
                    if (_world.TryGetCubicSection(new SectionCoord(sx, sy, sz), out var sec))
                    {
                        secRefs[zBase + dx + 1] = sec;
                        if (sec.HasEmitters) anyEmitters = true;
                        if (!sec.IsEmptyAir) allAirOrEmpty = false;
                    }
                    else
                    {
                        anyMissing = true;
                        allAirOrEmpty = false;
                    }
                }
            }
        }

        // Fast O(1) per-column skylight lookup via pre-fetched 3x3 ColumnHeightmaps.
        Span<byte> colSky = stackalloc byte[dim2];
        Span<int> colOcc = stackalloc int[dim2];
        colOcc.Fill(int.MinValue);
        bool anySky = false;
        bool allFullSky = center.Y >= 0 && !anyEmitters && _world.Config.HasSkylight;

        if (_world.Config.HasSkylight && _world.Heightmaps != null)
        {
            var gen = _world.ChunkLifecycle?.Generator as BetaDensityGenerator;
            ColumnHeightmap[] maps = _tMaps ??= new ColumnHeightmap[9];
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                maps[(dz + 1) * 3 + dx + 1] = _world.Heightmaps.GetOrCompute(new ChunkAddress(center.X + dx, center.Z + dz), gen);

            int attenStartY = Math.Max(0, topY + 1);
            int maxNonAirY = World.Height - 1;
            for (int mi = 0; mi < 9; mi++)
                if (maps[mi].HighestNonAirY > maxNonAirY) maxNonAirY = maps[mi].HighestNonAirY;
            int maxAttenSecY = Math.Min(maxSurfaceSectionY, maxNonAirY >> 4);
            bool needTopAtten = center.Y >= 0 && topY < maxNonAirY;

            for (int lz = 0; lz < dim; lz++)
            {
                long wz = oz + lz;
                int mz = (int)(Coordinates.FloorDiv16(wz) - center.Z + 1);
                int mlz = Coordinates.Mod16(wz);
                int rowOff = lz * dim;
                for (int lx = 0; lx < dim; lx++)
                {
                    long wx = ox + lx;
                    int mx = (int)(Coordinates.FloorDiv16(wx) - center.X + 1);
                    int mlx = Coordinates.Mod16(wx);
                    int occ = maps[mz * 3 + mx].OccluderY(mlx, mlz);
                    colOcc[rowOff + lx] = occ;
                    if (occ > topY)
                    {
                        colSky[rowOff + lx] = 0;
                        allFullSky = false;
                        continue;
                    }

                    int sky = Maximum;
                    if (occ >= oy) allFullSky = false;
                    if (needTopAtten && occ >= attenStartY)
                    {
                        // Attenuate through any non-empty sections above topY (e.g. leaves, water, ice).
                        long scx = Coordinates.FloorDiv16(wx);
                        long scz = Coordinates.FloorDiv16(wz);
                        for (int wy = Math.Min(maxNonAirY, occ + 1); wy >= attenStartY && sky > 0; wy--)
                        {
                            if (_world.TryGetCubicSection(new SectionCoord(scx, wy >> 4, scz), out var upper))
                            {
                                if (upper.IsEmptyAir) { wy = (wy & ~15); continue; }
                                sky = Math.Max(0, sky - Transmission(upper.GetBlock(mlx, wy & 15, mlz)));
                            }
                        }
                        if (sky < Maximum) allFullSky = false;
                    }
                    else if (needTopAtten)
                    {
                        // Still check translucent cover (leaves/water/ice) that doesn't raise OccluderY.
                        long scx = Coordinates.FloorDiv16(wx);
                        long scz = Coordinates.FloorDiv16(wz);
                        for (int sy = maxAttenSecY; sy >= (attenStartY >> 4) && sky > 0; sy--)
                        {
                            if (!_world.TryGetCubicSection(new SectionCoord(scx, sy, scz), out var upper) || upper.IsEmptyAir)
                                continue;
                            int yHi = Math.Min(15, maxNonAirY - sy * 16);
                            int yLo = Math.Max(0, attenStartY - sy * 16);
                            for (int uy = yHi; uy >= yLo && sky > 0; uy--)
                            {
                                int c = Transmission(upper.GetBlock(mlx, uy, mlz));
                                if (c > 0) { sky = Math.Max(0, sky - c); allFullSky = false; }
                            }
                        }
                    }

                    colSky[rowOff + lx] = (byte)sky;
                    if (sky > 0) anySky = true;
                }
            }
        }
        else if (_world.Config.HasSkylight && center.Y >= 0)
        {
            colSky.Fill((byte)Maximum);
            anySky = true;
        }
        else
        {
            colSky.Clear();
            allFullSky = false;
        }

        // Fast path 1: completely unlit deep sections clear in ~1 us with no 44^3 loop or BFS.
        if (!anySky && !anyEmitters)
        {
            Array.Clear(page.Data);
            MergeTowerSectionPage(page);
            page.Complete = !anyMissing;
            page.Dirty = false;
            return;
        }

        // Fast path 2: pure open sky with zero solid/translucent blocks and zero emitters.
        if (allFullSky && allAirOrEmpty)
        {
            Array.Fill(page.Data, (byte)0xe0);
            MergeTowerSectionPage(page);
            page.Complete = !anyMissing;
            page.Dirty = false;
            return;
        }

        byte[] cost = ArrayPool<byte>.Shared.Rent(vol);
        byte[] light = ArrayPool<byte>.Shared.Rent(vol);
        byte[] inQueue = ArrayPool<byte>.Shared.Rent(vol);
        int[] queue = ArrayPool<int>.Shared.Rent(queueSize);
        try
        {
            Array.Clear(light, 0, vol);
            Array.Clear(inQueue, 0, vol);
            int read = 0, write = 0;

            bool hasTowers = _towerSources.Count > 0;
            bool hasIndustry = _world.Industry.HasAnyRims;
            int minY = _world.MinY;
            int maxY = _world.MaxY;

            // Populate cost & seed sky/emitters across local 44^3 volume top-down.
            for (int ly = dim - 1; ly >= 0; ly--)
            {
                int wy = oy + ly;
                bool aboveWorld = wy >= maxY;
                bool belowWorld = wy < minY;
                int yIdx = aboveWorld || belowWorld ? -1 : ((wy >> 4) - center.Y + 1);
                int localY = wy & 15;
                int yOff = ly * dim2;
                for (int lz = 0; lz < dim; lz++)
                {
                    long wz = oz + lz;
                    int czIdx = (int)(Coordinates.FloorDiv16(wz) - center.Z + 1);
                    int localZ = Coordinates.Mod16(wz);
                    int zOff = yOff + lz * dim;
                    int rowOff = lz * dim;
                    for (int lx = 0; lx < dim; lx++)
                    {
                        int idx = zOff + lx;
                        if (belowWorld) { cost[idx] = 16; continue; }
                        if (aboveWorld)
                        {
                            cost[idx] = 0;
                            int aSky = colSky[rowOff + lx];
                            if (aSky > 0)
                            {
                                light[idx] = (byte)(aSky << 4);
                                inQueue[idx] = 1;
                                queue[write++ & queueMask] = idx;
                            }
                            continue;
                        }

                        long wx = ox + lx;
                        int cxIdx = (int)(Coordinates.FloorDiv16(wx) - center.X + 1);
                        var sec = secRefs[yIdx * 9 + czIdx * 3 + cxIdx];
                        if (sec == null)
                        {
                            // Above the column's opaque occluder (e.g. unloaded sky sections above mountain peaks),
                            // treat as open sky Air so summits receive full skylight (14) with zero pitch-black seams.
                            int skyMissing = colSky[rowOff + lx];
                            if (wy > colOcc[rowOff + lx] && skyMissing > 0)
                            {
                                cost[idx] = 0;
                                light[idx] = (byte)(skyMissing << 4);
                                if (inQueue[idx] == 0)
                                {
                                    inQueue[idx] = 1;
                                    queue[write++ & queueMask] = idx;
                                }
                            }
                            else
                            {
                                cost[idx] = 16;
                                colSky[rowOff + lx] = 0;
                            }
                            continue;
                        }

                        int localX = Coordinates.Mod16(wx);
                        BlockType b = sec.IsEmptyAir ? BlockType.Air : sec.GetBlock(localX, localY, localZ);
                        int c = b == BlockType.Air
                            ? 0
                            : hasIndustry && WoodContent.IsPlanks(b)
                                ? CellTransmission(new Point3(wx, wy, wz), b)
                                : Transmission(b);
                        cost[idx] = (byte)c;

                        int emit = 0;
                        if (b != BlockType.Air && (sec.HasEmitters || hasTowers))
                        {
                            if (b is BlockType.Torch or BlockType.Fire || b == WildlifeContent.MarshLantern || Lava.IsLava(b))
                                emit = Maximum;
                            else if (CubicSection.IsLightEmitter(b))
                                emit = Emission(new Point3(wx, wy, wz), b);
                        }

                        int sky = colSky[rowOff + lx];
                        if (sky > 0)
                        {
                            sky = Math.Max(0, sky - c);
                            colSky[rowOff + lx] = (byte)sky;
                        }
                        if (emit > 0 || sky > 0)
                        {
                            light[idx] = (byte)((sky << 4) | emit);
                            if (inQueue[idx] == 0)
                            {
                                inQueue[idx] = 1;
                                queue[write++ & queueMask] = idx;
                            }
                        }
                    }
                }
            }

            // 6-neighbor BFS propagation over a bounded power-of-2 ring buffer (cannot overflow).
            while (read != write)
            {
                int i = queue[read++ & queueMask];
                inQueue[i] = 0;
                byte val = light[i];
                int sky = val >> 4;
                int blk = val & 15;
                if (sky <= 1 && blk <= 1) continue;

                int ly = i / dim2;
                int rem = i - ly * dim2;
                int lz = rem / dim;
                int lx = rem - lz * dim;

                if (lx > 0) Spread(i - 1, sky, blk);
                if (lx < dim - 1) Spread(i + 1, sky, blk);
                if (lz > 0) Spread(i - dim, sky, blk);
                if (lz < dim - 1) Spread(i + dim, sky, blk);
                if (ly > 0) Spread(i - dim2, sky, blk);
                if (ly < dim - 1) Spread(i + dim2, sky, blk);
            }

            void Spread(int to, int fromSky, int fromBlk)
            {
                int step = 1 + cost[to];
                if (step > Maximum) return;
                int ns = Math.Max(0, fromSky - step);
                int nb = Math.Max(0, fromBlk - step);
                byte cur = light[to];
                int cs = cur >> 4, cb = cur & 15;
                if (ns <= cs && nb <= cb) return;
                light[to] = (byte)((Math.Max(ns, cs) << 4) | Math.Max(nb, cb));
                if (inQueue[to] == 0)
                {
                    inQueue[to] = 1;
                    queue[write++ & queueMask] = to;
                }
            }

            // Copy central 18x18x18 region into page.Data.
            for (int py = 0; py < SectionPageSide; py++)
            {
                int sy = pad - 1 + py;
                for (int pz = 0; pz < SectionPageSide; pz++)
                {
                    int sz = pad - 1 + pz;
                    int dst = (py * SectionPageSide + pz) * SectionPageSide;
                    int src = (sy * dim + sz) * dim + (pad - 1);
                    Buffer.BlockCopy(light, src, page.Data, dst, SectionPageSide);
                }
            }
            MergeTowerSectionPage(page);
            page.Complete = !anyMissing;
            page.Dirty = false;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(cost);
            ArrayPool<byte>.Shared.Return(light);
            ArrayPool<byte>.Shared.Return(inQueue);
            ArrayPool<int>.Shared.Return(queue);
        }
    }
}
