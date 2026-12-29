using System;
using System.Collections.Generic;
using MDSM.ContentModel;
using MDSM.Worlds.Generation.Structures;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation;

/// <summary>
/// Deterministic, chunk-safe Minecraft Beta (WorldGenLakes-style) surface lava pool generator
/// for Infinite Overworld generation (GenerationVersion &gt;= 6).
/// Each owner chunk rolls once; valid 16x8x16 ellipsoid basins (with ±2 rim/cleanup margin)
/// strictly clip writes to the currently generating chunk so cross-chunk pools assemble
/// identically regardless of load order with zero cascading.
/// </summary>
internal static class SurfaceLavaPoolGenerator
{
    private const int Width = 16;
    private const int Height = 8;
    private const int Depth = 16;
    internal const int MaskSize = Width * Height * Depth; // 2,048 bytes
    internal const int RimMargin = 2;
    private const double CandidateProbability = 1.0 / 28.0;
    private const int SpawnExclusionBlocks = 48;

    private struct PoolRng
    {
        private ulong _state;
        internal PoolRng(ulong seed) => _state = seed != 0 ? seed : 0x9e3779b97f4a7c15UL;
        internal ulong NextU64()
        {
            _state += 0x9e3779b97f4a7c15UL;
            ulong z = _state;
            z = (z ^ (z >> 30)) * 0xbf58476d1ce4e5b9UL;
            z = (z ^ (z >> 27)) * 0x94d049bb133111ebUL;
            return z ^ (z >> 31);
        }
        internal int NextInt(int bound) => (int)(NextU64() % (ulong)bound);
        internal double NextDouble() => (NextU64() >> 11) * (1.0 / (1UL << 53));
    }

    internal readonly struct PoolPlan
    {
        public readonly long OriginX, OriginZ;
        public readonly int OriginY;
        public readonly int LavaCells;
        public PoolPlan(long originX, int originY, long originZ, int lavaCells)
        {
            OriginX = originX;
            OriginY = originY;
            OriginZ = originZ;
            LavaCells = lavaCells;
        }
    }

    private static int MaskIndex(int lx, int ly, int lz) => (ly * Depth + lz) * Width + lx;

    private static bool IsVegetationOrSnow(BlockType b)
        => b == BlockType.Snow
            || b == BlockType.TallGrass
            || b == BlockType.DoubleTallGrassLower
            || b == BlockType.DoubleTallGrassUpper
            || b == BlockType.DeadBush
            || Blocks.Flower(b)
            || b == WildlifeContent.LavenderBlock
            || b == DesertFloraContent.Brittlebush
            || b == DesertFloraContent.DesertMarigold
            || b == DesertFloraContent.PricklyPear
            || b == CoastalContent.Sugarcane
            || WoodContent.IsSapling(b);

    internal static bool TryEvaluatePool(
        int seed,
        long ownerChunkX,
        long ownerChunkZ,
        Func<long, int, long, BlockType> terrainAt,
        Func<long, long, WaterColumn> waterProfile,
        Func<long, long, int> surfaceY,
        StructurePlanContext structureCtx,
        Span<byte> mask,
        out PoolPlan plan)
    {
        plan = default;
        if (mask.Length < MaskSize) return false;

        ulong h = NoiseMath.Hash(seed ^ 0x534c4156, ownerChunkX, 0, ownerChunkZ);
        if (NoiseMath.Unit(h) >= CandidateProbability)
            return false;

        long originX = ownerChunkX * 16 + (long)((h >> 8) & 15) - 8;
        long originZ = ownerChunkZ * 16 + (long)((h >> 16) & 15) - 8;
        long centerX = originX + 8;
        long centerZ = originZ + 8;

        if (!Coordinates.Valid(originX - RimMargin, originZ - RimMargin)
            || !Coordinates.Valid(originX + Width + RimMargin, originZ + Depth + RimMargin))
            return false;

        if (Math.Abs(centerX) < SpawnExclusionBlocks && Math.Abs(centerZ) < SpawnExclusionBlocks)
            return false;

        if (waterProfile(centerX, centerZ).Wet)
            return false;

        int centerY = surfaceY(centerX, centerZ);
        if (centerY < BetaDensityGenerator.SeaLevel + 1 || centerY > 115)
            return false;

        int originY = centerY - 4;
        if (originY < 4 || originY + Height + 2 >= 127)
            return false;

        // Avoid overlapping planned overworld structures.
        if (structureCtx != null)
        {
            long rMinX = Coordinates.FloorDiv(originX - RimMargin, StructurePlanner.RegionBlocks);
            long rMaxX = Coordinates.FloorDiv(originX + Width + RimMargin - 1, StructurePlanner.RegionBlocks);
            long rMinZ = Coordinates.FloorDiv(originZ - RimMargin, StructurePlanner.RegionBlocks);
            long rMaxZ = Coordinates.FloorDiv(originZ + Depth + RimMargin - 1, StructurePlanner.RegionBlocks);
            for (long rz = rMinZ; rz <= rMaxZ; rz++)
            for (long rx = rMinX; rx <= rMaxX; rx++)
            {
                if (!StructurePlanner.TryPlanRegion(structureCtx, rx, rz, out var anchor)) continue;
                if (anchor.Bounds.MaxX >= originX - RimMargin && anchor.Bounds.MinX <= originX + Width + RimMargin - 1
                    && anchor.Bounds.MaxZ >= originZ - RimMargin && anchor.Bounds.MinZ <= originZ + Depth + RimMargin - 1)
                    return false;
            }
        }

        // Stamp 4 to 8 overlapping random ellipsoids inside [1..14, 1..6, 1..14].
        mask[..MaskSize].Clear();
        var rng = new PoolRng(NoiseMath.Hash(seed ^ 0x4245544c, ownerChunkX, 0, ownerChunkZ));
        int count = 4 + rng.NextInt(5);
        for (int i = 0; i < count; i++)
        {
            double rx = 1.6 + rng.NextDouble() * 2.8;
            double ry = 1.1 + rng.NextDouble() * 1.9;
            double rz = 1.6 + rng.NextDouble() * 2.8;

            double minCx = 1.3 + rx, maxCx = (Width - 1.3) - rx;
            double minCz = 1.3 + rz, maxCz = (Depth - 1.3) - rz;
            double cx = minCx + rng.NextDouble() * Math.Max(0.1, maxCx - minCx);
            double cz = minCz + rng.NextDouble() * Math.Max(0.1, maxCz - minCz);
            double cy = 2.6 + rng.NextDouble() * 2.0; // Biased around y = 3.5..4 so lava & air bowl both form.

            double invRx = 1.0 / (rx * rx);
            double invRy = 1.0 / (ry * ry);
            double invRz = 1.0 / (rz * rz);

            int x0 = Math.Max(1, (int)Math.Floor(cx - rx));
            int x1 = Math.Min(Width - 2, (int)Math.Ceiling(cx + rx));
            int y0 = Math.Max(1, (int)Math.Floor(cy - ry));
            int y1 = Math.Min(Height - 2, (int)Math.Ceiling(cy + ry));
            int z0 = Math.Max(1, (int)Math.Floor(cz - rz));
            int z1 = Math.Min(Depth - 2, (int)Math.Ceiling(cz + rz));

            for (int ly = y0; ly <= y1; ly++)
            {
                double dy = ly - cy;
                double dy2 = dy * dy * invRy;
                if (dy2 >= 1.0) continue;
                for (int lz = z0; lz <= z1; lz++)
                {
                    double dz = lz - cz;
                    double dyz2 = dy2 + dz * dz * invRz;
                    if (dyz2 >= 1.0) continue;
                    for (int lx = x0; lx <= x1; lx++)
                    {
                        double dx = lx - cx;
                        if (dyz2 + dx * dx * invRx < 1.0)
                            mask[MaskIndex(lx, ly, lz)] = 1;
                    }
                }
            }
        }

        // Count bottom-half lava cells and top surface cells.
        int lavaCells = 0;
        int surfaceLava = 0;
        int minColY = int.MaxValue, maxColY = int.MinValue;
        for (int lz = 1; lz < Depth - 1; lz++)
        for (int lx = 1; lx < Width - 1; lx++)
        {
            bool colTouches = false;
            bool colHasLava = false;
            for (int ly = 1; ly < Height - 1; ly++)
            {
                if (mask[MaskIndex(lx, ly, lz)] == 0) continue;
                colTouches = true;
                if (ly < 4)
                {
                    lavaCells++;
                    colHasLava = true;
                    if (ly == 3) surfaceLava++;
                }
            }
            if (!colTouches) continue;

            // Reject if any column touching or immediately adjacent to the basin is wet (Ocean/River/Lake).
            long wx = originX + lx, wz = originZ + lz;
            if (waterProfile(wx, wz).Wet
                || waterProfile(wx + 1, wz).Wet || waterProfile(wx - 1, wz).Wet
                || waterProfile(wx, wz + 1).Wet || waterProfile(wx, wz - 1).Wet)
                return false;

            if (colHasLava)
            {
                int sy = surfaceY(wx, wz);
                if (sy < BetaDensityGenerator.SeaLevel + 1 || sy > 118) return false;
                if (sy < minColY) minColY = sy;
                if (sy > maxColY) maxColY = sy;
            }
        }

        // Skip tiny puddles, steep cliffs, or basins that sit deeply buried under hills.
        if (lavaCells < 12 || surfaceLava < 6) return false;
        if (maxColY - minColY > 4) return false;
        if (minColY < originY + 3 || maxColY > originY + 6) return false;

        // Validate strict containment & safety over the entire basin border.
        for (int ly = 0; ly < Height; ly++)
        for (int lz = 0; lz < Depth; lz++)
        for (int lx = 0; lx < Width; lx++)
        {
            if (mask[MaskIndex(lx, ly, lz)] != 0) continue;

            bool nearAny = false;
            bool nearLavaHorizOrBelow = false;
            bool directlyBelowLava = false;

            if (lx > 0 && mask[MaskIndex(lx - 1, ly, lz)] != 0) { nearAny = true; if (ly < 4) nearLavaHorizOrBelow = true; }
            if (lx < Width - 1 && mask[MaskIndex(lx + 1, ly, lz)] != 0) { nearAny = true; if (ly < 4) nearLavaHorizOrBelow = true; }
            if (lz > 0 && mask[MaskIndex(lx, ly, lz - 1)] != 0) { nearAny = true; if (ly < 4) nearLavaHorizOrBelow = true; }
            if (lz < Depth - 1 && mask[MaskIndex(lx, ly, lz + 1)] != 0) { nearAny = true; if (ly < 4) nearLavaHorizOrBelow = true; }
            if (ly > 0 && mask[MaskIndex(lx, ly - 1, lz)] != 0) nearAny = true;
            if (ly < Height - 1 && mask[MaskIndex(lx, ly + 1, lz)] != 0)
            {
                nearAny = true;
                if (ly + 1 < 4) { nearLavaHorizOrBelow = true; directlyBelowLava = true; }
            }
            if (!nearAny) continue;

            long wx = originX + lx, wz = originZ + lz;
            int wy = originY + ly;
            BlockType b = terrainAt(wx, wy, wz);
            if (Water.IsWater(b) || IceContent.IsIce(b))
                return false;

            if (nearLavaHorizOrBelow)
            {
                if (!Blocks.IsSolid(b))
                    return false;
                if (directlyBelowLava)
                {
                    BlockType sub = terrainAt(wx, wy - 1, wz);
                    if (!Blocks.IsSolid(sub) || Water.IsWater(sub) || IceContent.IsIce(sub))
                        return false;
                }
            }
        }

        // Also ensure no Water or Ice immediately sits above top carved air cells.
        for (int lz = 1; lz < Depth - 1; lz++)
        for (int lx = 1; lx < Width - 1; lx++)
        {
            if (mask[MaskIndex(lx, Height - 2, lz)] == 0 && mask[MaskIndex(lx, 3, lz)] == 0) continue;
            long wx = originX + lx, wz = originZ + lz;
            int sy = surfaceY(wx, wz);
            for (int wy = originY + 4; wy <= Math.Min(126, sy + 2); wy++)
            {
                BlockType above = terrainAt(wx, wy, wz);
                if (Water.IsWater(above) || IceContent.IsIce(above))
                    return false;
            }
        }

        plan = new PoolPlan(originX, originY, originZ, lavaCells);
        return true;
    }

    internal static void StampForChunk(
        int seed,
        ChunkAddress address,
        Func<long, int, long, BlockType> terrainAt,
        Func<long, long, WaterColumn> waterProfile,
        Func<long, long, int> surfaceY,
        StructurePlanContext structureCtx,
        Func<long, int, long, BlockType> readCell,
        Action<long, int, long, BlockType> writeCell,
        List<Point3> leaves)
    {
        Span<byte> mask = stackalloc byte[MaskSize];
        long minOx = address.X - 1;
        long maxOx = address.X + 1;
        long minOz = address.Z - 1;
        long maxOz = address.Z + 1;

        Span<bool> touched = stackalloc bool[256];
        bool anyTouched = false;

        for (long ocz = minOz; ocz <= maxOz; ocz++)
        for (long ocx = minOx; ocx <= maxOx; ocx++)
        {
            if (!TryEvaluatePool(seed, ocx, ocz, terrainAt, waterProfile, surfaceY, structureCtx, mask, out var plan))
                continue;

            long pMinX = plan.OriginX - RimMargin;
            long pMaxX = plan.OriginX + Width - 1 + RimMargin;
            long pMinZ = plan.OriginZ - RimMargin;
            long pMaxZ = plan.OriginZ + Depth - 1 + RimMargin;
            if (pMaxX < address.BlockX || pMinX >= address.BlockX + 16 || pMaxZ < address.BlockZ || pMinZ >= address.BlockZ + 16)
                continue;

            long chunkX0 = address.BlockX;
            long chunkZ0 = address.BlockZ;
            int localX0 = (int)Math.Max(-RimMargin, chunkX0 - plan.OriginX);
            int localX1 = (int)Math.Min(Width - 1 + RimMargin, chunkX0 + 15 - plan.OriginX);
            int localZ0 = (int)Math.Max(-RimMargin, chunkZ0 - plan.OriginZ);
            int localZ1 = (int)Math.Min(Depth - 1 + RimMargin, chunkZ0 + 15 - plan.OriginZ);

            // A. Stamp bottom lava (dy < 4) & top recessed air (dy >= 4) + clear thin crust directly above lava.
            for (int lz = Math.Max(1, localZ0); lz <= Math.Min(Depth - 2, localZ1); lz++)
            for (int lx = Math.Max(1, localX0); lx <= Math.Min(Width - 2, localX1); lx++)
            {
                long wx = plan.OriginX + lx;
                long wz = plan.OriginZ + lz;
                int cx = (int)(wx - chunkX0);
                int cz = (int)(wz - chunkZ0);
                bool colHasLava = false;
                bool colHasCarve = false;
                for (int ly = 1; ly < Height - 1; ly++)
                {
                    if (mask[MaskIndex(lx, ly, lz)] == 0) continue;
                    int wy = plan.OriginY + ly;
                    if (ly < 4)
                    {
                        writeCell(wx, wy, wz, BlockType.LavaSource);
                        colHasLava = true;
                    }
                    else
                    {
                        writeCell(wx, wy, wz, BlockType.Air);
                        colHasCarve = true;
                    }
                    touched[cz * 16 + cx] = true;
                    anyTouched = true;
                }
                if (colHasLava || colHasCarve)
                {
                    int topClear = Math.Min(126, Math.Max(plan.OriginY + Height + 2, surfaceY(wx, wz) + 2));
                    for (int wy = plan.OriginY + 4; wy <= topClear; wy++)
                    {
                        BlockType cur = readCell(wx, wy, wz);
                        if (cur == BlockType.Air) continue;
                        if (wy <= plan.OriginY + 7 || IsVegetationOrSnow(cur) || WoodContent.IsLog(cur) || WoodContent.IsLeaves(cur) || CherryContent.IsAnyLeaves(cur))
                        {
                            writeCell(wx, wy, wz, BlockType.Air);
                            touched[cz * 16 + cx] = true;
                            anyTouched = true;
                        }
                    }
                }
            }

            // B. Baked geological rim: Basalt directly bordering lava walls/floor, noise-warped Basalt/Stone outer ring.
            for (int ly = -RimMargin; ly <= 5; ly++)
            {
                int wy = plan.OriginY + ly;
                if (wy <= 1 || wy >= 126) continue;
                for (int lz = localZ0; lz <= localZ1; lz++)
                for (int lx = localX0; lx <= localX1; lx++)
                {
                    if ((uint)lx < Width && (uint)ly < Height && (uint)lz < Depth && mask[MaskIndex(lx, ly, lz)] != 0)
                        continue;

                    int minD2 = 99;
                    int sx0 = Math.Max(1, lx - RimMargin), sx1 = Math.Min(Width - 2, lx + RimMargin);
                    int sy0 = Math.Max(1, ly - RimMargin), sy1 = Math.Min(3, ly + RimMargin);
                    int sz0 = Math.Max(1, lz - RimMargin), sz1 = Math.Min(Depth - 2, lz + RimMargin);
                    for (int sy = sy0; sy <= sy1; sy++)
                    {
                        int dy = ly - sy;
                        int dy2 = dy * dy;
                        if (dy2 >= minD2) continue;
                        for (int sz = sz0; sz <= sz1; sz++)
                        {
                            int dz = lz - sz;
                            int dyz2 = dy2 + dz * dz;
                            if (dyz2 >= minD2) continue;
                            for (int sx = sx0; sx <= sx1; sx++)
                            {
                                if (mask[MaskIndex(sx, sy, sz)] == 0) continue;
                                int dx = lx - sx;
                                int d2 = dyz2 + dx * dx;
                                if (d2 < minD2) minD2 = d2;
                            }
                        }
                    }
                    if (minD2 > 4) continue;

                    long wx = plan.OriginX + lx;
                    long wz = plan.OriginZ + lz;
                    BlockType cur = readCell(wx, wy, wz);
                    if (!Blocks.IsSolid(cur) || cur == BlockType.Bedrock || cur == BlockType.LavaSource
                        || Water.IsWater(cur) || IceContent.IsIce(cur)
                        || WoodContent.IsLog(cur) || WoodContent.IsLeaves(cur) || CherryContent.IsAnyLeaves(cur))
                        continue;

                    int cx = (int)(wx - chunkX0);
                    int cz = (int)(wz - chunkZ0);
                    if (minD2 <= 1)
                    {
                        writeCell(wx, wy, wz, RockContent.Basalt);
                        touched[cz * 16 + cx] = true;
                        anyTouched = true;
                    }
                    else
                    {
                        double w = NoiseMath.Noise(seed ^ 0x534c524d, wx / 3.5, wy / 3.5, wz / 3.5);
                        double rLimit = 1.65 + w * 0.45;
                        if (minD2 <= rLimit * rLimit)
                        {
                            BlockType mat = (minD2 <= 2 || w > 0.05) ? RockContent.Basalt : BlockType.Stone;
                            writeCell(wx, wy, wz, mat);
                            touched[cz * 16 + cx] = true;
                            anyTouched = true;
                        }
                    }
                }
            }

            // C. Clear Snow, TallGrass, Flowers, DeadBushes, and small flora within 1–2 blocks of the lava rim.
            for (int lz = localZ0; lz <= localZ1; lz++)
            for (int lx = localX0; lx <= localX1; lx++)
            {
                int minHD2 = 99;
                int sx0 = Math.Max(1, lx - RimMargin), sx1 = Math.Min(Width - 2, lx + RimMargin);
                int sz0 = Math.Max(1, lz - RimMargin), sz1 = Math.Min(Depth - 2, lz + RimMargin);
                for (int sz = sz0; sz <= sz1 && minHD2 > 1; sz++)
                {
                    int dz = lz - sz;
                    int dz2 = dz * dz;
                    if (dz2 >= minHD2) continue;
                    for (int sx = sx0; sx <= sx1; sx++)
                    {
                        int dx = lx - sx;
                        int hd2 = dx * dx + dz2;
                        if (hd2 >= minHD2) continue;
                        if (mask[MaskIndex(sx, 3, sz)] != 0 || mask[MaskIndex(sx, 2, sz)] != 0 || mask[MaskIndex(sx, 1, sz)] != 0)
                            minHD2 = hd2;
                    }
                }
                if (minHD2 > 5) continue;

                long wx = plan.OriginX + lx;
                long wz = plan.OriginZ + lz;
                int cx = (int)(wx - chunkX0);
                int cz = (int)(wz - chunkZ0);
                int yMax = Math.Min(126, plan.OriginY + 11);
                for (int wy = plan.OriginY + 2; wy <= yMax; wy++)
                {
                    BlockType cur = readCell(wx, wy, wz);
                    if (IsVegetationOrSnow(cur))
                    {
                        writeCell(wx, wy, wz, BlockType.Air);
                        touched[cz * 16 + cx] = true;
                        anyTouched = true;
                    }
                }
            }
        }

        if (!anyTouched) return;

        // D. Restore Grass/falling-block invariants and drop stale leaf entries on touched columns.
        for (int cz = 0; cz < 16; cz++)
        for (int cx = 0; cx < 16; cx++)
        {
            if (!touched[cz * 16 + cx]) continue;
            long wx = address.BlockX + cx, wz = address.BlockZ + cz;
            for (int wy = 2; wy < 126; wy++)
            {
                BlockType cur = readCell(wx, wy, wz);
                if (cur == BlockType.Grass && Blocks.IsOpaque(readCell(wx, wy + 1, wz)))
                    writeCell(wx, wy, wz, BlockType.Dirt);
                else if (Blocks.Falls(cur) && !Blocks.IsSolid(readCell(wx, wy - 1, wz)))
                    writeCell(wx, wy, wz, RockContent.Basalt);
            }
        }

        for (int i = leaves.Count - 1; i >= 0; i--)
        {
            Point3 p = leaves[i];
            long ox = p.X - address.BlockX, oz = p.Z - address.BlockZ;
            if ((ulong)ox >= 16 || (ulong)oz >= 16) continue;
            if (!touched[(int)oz * 16 + (int)ox]) continue;
            BlockType cur = readCell(p.X, p.Y, p.Z);
            if (!WoodContent.IsLeaves(cur) && !CherryContent.IsAnyLeaves(cur))
                leaves.RemoveAt(i);
        }
    }
}
