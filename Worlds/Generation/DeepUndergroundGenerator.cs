using System;
using System.Buffers;
using System.Threading;
using MDSM.ContentModel;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation;

/// <summary>
/// Deterministic 3D generator for deep underground cubic sections (cy &lt; 0).
/// Features unified Beta-style carved tunnel caves, deep lava pools, depth-adapted ores,
/// and a smooth bedrock density ramp across y = -960 .. -1024. Sections strictly below
/// BedrockFloorY (cy &lt;= -65, y &lt;= -1025) generate pure solid Bedrock as a placeholder
/// until future sub--1024 content is added.
/// </summary>
internal static class DeepUndergroundGenerator
{
    internal const int BedrockRampTopY = -960;
    internal const int BedrockFloorY = -1024;
    internal const int BedrockFloorSectionY = BedrockFloorY >> 4; // -64

    internal static bool IsBedrock(int seed, long wx, int wy, long wz)
    {
        if (wy > BedrockRampTopY) return false;
        if (wy <= BedrockFloorY) return true;
        double t = (BedrockRampTopY - wy) / 64.0;
        double baseProb = 0.004 + 0.996 * Math.Pow(t, 2.35);
        double cluster = NoiseMath.Noise(seed ^ 0x42444e53, wx / 6.0, wy / 4.0, wz / 6.0) * 0.06 * (1.0 - t) * t * 4.0;
        double prob = Math.Clamp(baseProb + cluster, 0.0, 1.0);
        return NoiseMath.Unit(NoiseMath.Hash(seed ^ 0x42454452, wx, wy, wz)) < prob;
    }

    internal static bool IsDeepCave(int seed, long wx, int wy, long wz)
        => UnifiedCaveCarver.IsCarved(seed, wx, wy, wz);

    internal static CubicSectionSnapshot GenerateSection(int seed, SectionCoord coord, int generatorVersion, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (coord.BlockY + 15 <= BedrockFloorY)
            return new CubicSectionSnapshot(coord, generatorVersion, new PaletteSection(BlockStates.Default(BlockType.Bedrock)), null, ChunkGameplay.Empty);
        int stoneHandle = BlockStates.Default(BlockType.Stone);
        int limestoneHandle = BlockStates.Default(RockContent.Limestone);
        int slateHandle = BlockStates.Default(RockContent.Slate);
        int graniteHandle = BlockStates.Default(RockContent.Granite);
        int basaltHandle = BlockStates.Default(RockContent.Basalt);
        int marbleHandle = BlockStates.Default(RockContent.Marble);
        int bedrockHandle = BlockStates.Default(BlockType.Bedrock);
        int airHandle = BlockStates.Default(BlockType.Air);
        int lavaHandle = BlockStates.Default(BlockType.LavaSource);

        int HandleFor(BlockType rock)
        {
            if (rock == BlockType.Stone) return stoneHandle;
            if (rock == RockContent.Limestone) return limestoneHandle;
            if (rock == RockContent.Slate) return slateHandle;
            if (rock == RockContent.Granite) return graniteHandle;
            if (rock == RockContent.Basalt) return basaltHandle;
            if (rock == RockContent.Marble) return marbleHandle;
            return BlockStates.Default(rock);
        }

        var section = new PaletteSection(stoneHandle);
        int baseY = coord.BlockY;
        long baseX = coord.BlockX;
        long baseZ = coord.BlockZ;

        // Precompute 2D geological column cache once per (lx, lz) — zero heap allocations.
        Span<GeologicalRockResolver.ColumnGeology> columns = stackalloc GeologicalRockResolver.ColumnGeology[256];
        GeologicalRockResolver.PrecomputeColumns(seed, baseX, baseZ, columns);

        Span<GeologicalRockResolver.MarbleLens> marbleBuf = stackalloc GeologicalRockResolver.MarbleLens[24];
        int marbleCount = GeologicalRockResolver.CollectMarbleLenses(
            seed, baseX, baseY, baseZ, baseX + 15, baseY + 15, baseZ + 15, marbleBuf);
        ReadOnlySpan<GeologicalRockResolver.MarbleLens> marbleLenses = marbleBuf[..marbleCount];

        // Carve a padded 32x32x32 (pad = 8) mask so the 16^3 section, ±6 lava-contact basalt shells,
        // ±7 lava floor/rim checks, and ±4 ore probes all do O(1) lookups.
        const int pad = 8;
        const int halo = GeologicalRockResolver.MaxLavaShellRadius; // 6
        const int dim = 16 + pad * 2; // 32
        const int dim2 = dim * dim;
        const int vol = dim * dim * dim; // 32,768
        long maskMinX = baseX - pad;
        int maskMinY = baseY - pad;
        long maskMinZ = baseZ - pad;

        byte[] mask = ArrayPool<byte>.Shared.Rent(vol);
        try
        {
            Array.Clear(mask, 0, vol);
            UnifiedCaveCarver.CarveBox(seed, maskMinX, maskMinY, maskMinZ, dim, dim, dim, mask, token);

            Span<SubterraneanLavaGenerator.LavaPool> poolsBuf = stackalloc SubterraneanLavaGenerator.LavaPool[64];
            int poolCount = SubterraneanLavaGenerator.CollectPoolsForBox(
                seed,
                baseX - halo, baseY - halo, baseZ - halo,
                baseX + 15 + halo, baseY + 15 + halo, baseZ + 15 + halo,
                poolsBuf);
            ReadOnlySpan<SubterraneanLavaGenerator.LavaPool> pools = poolsBuf[..poolCount];

            // Lazily initialized squared-distance grid to nearest actual lava cell within ±6 blocks.
            Span<byte> lavaDist = stackalloc byte[PaletteSection.CellCount];
            bool hasLavaDist = false;

            bool hasBedrockBand = baseY <= BedrockRampTopY;
            bool IsCarvedMask(long cx, int cy, long cz)
            {
                int mx = (int)(cx - maskMinX), my = cy - maskMinY, mz = (int)(cz - maskMinZ);
                return (uint)mx < dim && (uint)my < dim && (uint)mz < dim && mask[my * dim2 + mz * dim + mx] != 0;
            }
            bool IsSolidHostMask(long sx, int sy, long sz)
            {
                if (sy <= BedrockFloorY || sy >= 0) return false;
                int mx = (int)(sx - maskMinX), my = sy - maskMinY, mz = (int)(sz - maskMinZ);
                return (uint)mx < dim && (uint)my < dim && (uint)mz < dim
                    && mask[my * dim2 + mz * dim + mx] == 0
                    && (sy > BedrockRampTopY || !IsBedrock(seed, sx, sy, sz));
            }

            // First pass: carve caves & bedrock inside the 16^3 section and stamp lava distance from pools in [-6..21].
            if (poolCount > 0)
            {
                for (int ly = -halo; ly < 16 + halo; ly++)
                {
                    int wy = baseY + ly;
                    if (wy <= BedrockFloorY || wy >= 0) continue;
                    int yOff = (ly + pad) * dim2;
                    bool yIn = (uint)ly < 16;
                    for (int lz = -halo; lz < 16 + halo; lz++)
                    {
                        int zOff = yOff + (lz + pad) * dim + pad;
                        long wz = baseZ + lz;
                        bool zIn = (uint)lz < 16;
                        for (int lx = -halo; lx < 16 + halo; lx++)
                        {
                            if (mask[zOff + lx] == 0) continue;
                            long wx = baseX + lx;
                            if (wy <= BedrockRampTopY && IsBedrock(seed, wx, wy, wz)) continue;
                            if (!SubterraneanLavaGenerator.IsSupportedPoolCell(seed, pools, wx, wy, wz, mask, maskMinX, maskMinY, maskMinZ, dim))
                                continue;
                            if (!hasLavaDist) { lavaDist.Fill(GeologicalRockResolver.NoLava); hasLavaDist = true; }
                            GeologicalRockResolver.StampLavaDistance(lavaDist, 0, 0, 0, 16, 16, 16, lx, ly, lz);
                            if (yIn && zIn && (uint)lx < 16)
                                section[SectionCoord.LocalIndex(lx, ly, lz)] = lavaHandle;
                        }
                    }
                }
            }

            // Second pass: wall lava springs in [-6..21] (stamp Basalt shells seamlessly across boundaries).
            for (int ly = -halo; ly < 16 + halo; ly++)
            {
                int wy = baseY + ly;
                if (wy <= BedrockFloorY + 6 || wy >= 0) continue;
                bool yIn = (uint)ly < 16;
                for (int lz = -halo; lz < 16 + halo; lz++)
                {
                    long wz = baseZ + lz;
                    bool zIn = (uint)lz < 16;
                    for (int lx = -halo; lx < 16 + halo; lx++)
                    {
                        long wx = baseX + lx;
                        if (!SubterraneanLavaGenerator.IsWallSpringCandidate(seed, wx, wy, wz)) continue;
                        if (!IsSolidHostMask(wx, wy, wz) || !IsSolidHostMask(wx, wy + 1, wz)) continue;
                        if ((IsCarvedMask(wx + 1, wy, wz) && IsCarvedMask(wx + 1, wy - 1, wz))
                            || (IsCarvedMask(wx - 1, wy, wz) && IsCarvedMask(wx - 1, wy - 1, wz))
                            || (IsCarvedMask(wx, wy, wz + 1) && IsCarvedMask(wx, wy - 1, wz + 1))
                            || (IsCarvedMask(wx, wy, wz - 1) && IsCarvedMask(wx, wy - 1, wz - 1)))
                        {
                            if (!hasLavaDist) { lavaDist.Fill(GeologicalRockResolver.NoLava); hasLavaDist = true; }
                            GeologicalRockResolver.StampLavaDistance(lavaDist, 0, 0, 0, 16, 16, 16, lx, ly, lz);
                            if (yIn && zIn && (uint)lx < 16)
                                section[SectionCoord.LocalIndex(lx, ly, lz)] = lavaHandle;
                        }
                    }
                }
            }

            // Third pass: fill bedrock, cave air, and geologically resolved host rocks inside the 16^3 section.
            for (int ly = 0; ly < 16; ly++)
            {
                int wy = baseY + ly;
                if (wy <= BedrockFloorY)
                {
                    for (int lz = 0; lz < 16; lz++)
                    for (int lx = 0; lx < 16; lx++)
                        section[SectionCoord.LocalIndex(lx, ly, lz)] = bedrockHandle;
                    continue;
                }
                int yOff = (ly + pad) * dim2;
                for (int lz = 0; lz < 16; lz++)
                {
                    int zOff = yOff + (lz + pad) * dim + pad;
                    int colRow = lz * 16;
                    long wz = baseZ + lz;
                    for (int lx = 0; lx < 16; lx++)
                    {
                        long wx = baseX + lx;
                        int idx = SectionCoord.LocalIndex(lx, ly, lz);
                        if (hasBedrockBand && IsBedrock(seed, wx, wy, wz))
                        {
                            section[idx] = bedrockHandle;
                            continue;
                        }
                        if (section[idx] == lavaHandle)
                            continue;
                        if (mask[zOff + lx] != 0)
                        {
                            section[idx] = airHandle;
                            continue;
                        }
                        byte ld = hasLavaDist ? lavaDist[idx] : GeologicalRockResolver.NoLava;
                        BlockType rock = GeologicalRockResolver.ResolveVoxel(seed, in columns[colRow + lx], wx, wy, wz, ld, marbleLenses);
                        if (rock != BlockType.Stone)
                            section[idx] = HandleFor(rock);
                    }
                }
            }

            // Depth-adapted ores placed strictly in remaining solid natural host rock cells (bedrock & caves untouched).
            OreDistribution.GenerateSectionOres(
                seed,
                coord,
                (wx, wy, wz) =>
                {
                    if (wy >= 0 || wy <= BedrockFloorY) return false;
                    if (wx >= baseX && wx < baseX + 16 && wy >= baseY && wy < baseY + 16 && wz >= baseZ && wz < baseZ + 16)
                        return RockContent.IsNaturalHostRock(section.TypeAt(SectionCoord.LocalIndex((int)(wx - baseX), wy - baseY, (int)(wz - baseZ))));
                    if (IsBedrock(seed, wx, wy, wz)) return false;
                    int mx = (int)(wx - maskMinX);
                    int my = wy - maskMinY;
                    int mz = (int)(wz - maskMinZ);
                    if ((uint)mx < dim && (uint)my < dim && (uint)mz < dim)
                        return mask[(my * dim + mz) * dim + mx] == 0;
                    return !UnifiedCaveCarver.IsCarved(seed, wx, wy, wz);
                },
                (lx, ly, lz, ore) =>
                {
                    int idx = SectionCoord.LocalIndex(lx, ly, lz);
                    if (RockContent.IsNaturalHostRock(section.TypeAt(idx)))
                        section[idx] = BlockStates.Default(ore);
                });
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(mask);
        }

        section.Compact();
        return new CubicSectionSnapshot(coord, generatorVersion, section, null, ChunkGameplay.Empty);
    }
}
