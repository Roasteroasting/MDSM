using System;
using System.Buffers;
using System.Threading;
using MDSM.ContentModel;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation;

/// <summary>
/// Deterministic 3D generator for deep underground cubic sections (cy &lt; 0, y = -1024 .. -1).
/// Features unified Beta-style carved tunnel caves, deep lava pools, depth-adapted ores,
/// and a smooth bedrock density ramp across y = -960 .. -1024.
/// </summary>
internal static class DeepUndergroundGenerator
{
    internal const int BedrockRampTopY = -960;
    internal const int BedrockFloorY = -1024;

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
        int stoneHandle = BlockStates.Default(BlockType.Stone);
        int bedrockHandle = BlockStates.Default(BlockType.Bedrock);
        int airHandle = BlockStates.Default(BlockType.Air);
        int lavaHandle = BlockStates.Default(BlockType.LavaSource);

        var section = new PaletteSection(stoneHandle);
        int baseY = coord.BlockY;
        long baseX = coord.BlockX;
        long baseZ = coord.BlockZ;

        // Carve a padded 32x32x32 (pad = 8) mask so both the 16^3 section, ±7 lava floor/rim checks, and ±4 ore probes do O(1) lookups.
        const int pad = 8;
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

            Span<SubterraneanLavaGenerator.LavaPool> poolsBuf = stackalloc SubterraneanLavaGenerator.LavaPool[32];
            int poolCount = SubterraneanLavaGenerator.CollectPoolsForBox(seed, baseX, baseY, baseZ, baseX + 15, baseY + 15, baseZ + 15, poolsBuf);
            ReadOnlySpan<SubterraneanLavaGenerator.LavaPool> pools = poolsBuf[..poolCount];

            bool hasBedrockBand = baseY <= BedrockRampTopY;
            // Carve caves, deep lava pools, and bottom bedrock ramp.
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
                    long wz = baseZ + lz;
                    for (int lx = 0; lx < 16; lx++)
                    {
                        long wx = baseX + lx;
                        if (hasBedrockBand && IsBedrock(seed, wx, wy, wz))
                        {
                            section[SectionCoord.LocalIndex(lx, ly, lz)] = bedrockHandle;
                            continue;
                        }
                        if (mask[zOff + lx] != 0)
                        {
                            bool fillLava = poolCount > 0 && SubterraneanLavaGenerator.IsSupportedPoolCell(seed, pools, wx, wy, wz, mask, maskMinX, maskMinY, maskMinZ, dim);
                            section[SectionCoord.LocalIndex(lx, ly, lz)] = fillLava ? lavaHandle : airHandle;
                        }
                    }
                }
            }

            // Occasional dynamic wall lava springs spilling into carved caves.
            bool IsCarvedLocal(long cx, int cy, long cz)
            {
                int mx = (int)(cx - maskMinX), my = cy - maskMinY, mz = (int)(cz - maskMinZ);
                return (uint)mx < dim && (uint)my < dim && (uint)mz < dim && mask[(my * dim + mz) * dim + mx] != 0;
            }
            bool IsStoneLocal(long sx, int sy, long sz)
            {
                if (sx >= baseX && sx < baseX + 16 && sy >= baseY && sy < baseY + 16 && sz >= baseZ && sz < baseZ + 16)
                    return section.TypeAt(SectionCoord.LocalIndex((int)(sx - baseX), sy - baseY, (int)(sz - baseZ))) == BlockType.Stone;
                int mx = (int)(sx - maskMinX), my = sy - maskMinY, mz = (int)(sz - maskMinZ);
                return (uint)mx < dim && (uint)my < dim && (uint)mz < dim && mask[(my * dim + mz) * dim + mx] == 0 && !IsBedrock(seed, sx, sy, sz);
            }
            for (int ly = 0; ly < 16; ly++)
            {
                int wy = baseY + ly;
                if (wy <= BedrockFloorY + 6 || wy >= 0) continue;
                for (int lz = 0; lz < 16; lz++)
                for (int lx = 0; lx < 16; lx++)
                {
                    long wx = baseX + lx;
                    long wz = baseZ + lz;
                    if (!SubterraneanLavaGenerator.IsWallSpringCandidate(seed, wx, wy, wz)) continue;
                    int idx = SectionCoord.LocalIndex(lx, ly, lz);
                    if (section.TypeAt(idx) != BlockType.Stone || !IsStoneLocal(wx, wy + 1, wz)) continue;
                    if ((IsCarvedLocal(wx + 1, wy, wz) && IsCarvedLocal(wx + 1, wy - 1, wz))
                        || (IsCarvedLocal(wx - 1, wy, wz) && IsCarvedLocal(wx - 1, wy - 1, wz))
                        || (IsCarvedLocal(wx, wy, wz + 1) && IsCarvedLocal(wx, wy - 1, wz + 1))
                        || (IsCarvedLocal(wx, wy, wz - 1) && IsCarvedLocal(wx, wy - 1, wz - 1)))
                        section[idx] = lavaHandle;
                }
            }

            // Depth-adapted ores placed strictly in remaining solid stone cells (bedrock & caves untouched).
            OreDistribution.GenerateSectionOres(
                seed,
                coord,
                (wx, wy, wz) =>
                {
                    if (wy >= 0 || wy <= BedrockFloorY) return false;
                    if (wx >= baseX && wx < baseX + 16 && wy >= baseY && wy < baseY + 16 && wz >= baseZ && wz < baseZ + 16)
                        return section.TypeAt(SectionCoord.LocalIndex((int)(wx - baseX), wy - baseY, (int)(wz - baseZ))) == BlockType.Stone;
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
                    if (section.TypeAt(idx) == BlockType.Stone)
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
