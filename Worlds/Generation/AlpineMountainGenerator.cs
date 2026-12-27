using System;
using System.Threading;
using MDSM.ContentModel;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation;

/// <summary>
/// Deterministic, biome-scoped rugged mountain &amp; Alpine Highlands massif generator.
/// Uses domain-warped 4-octave ridged multifractal shaping, asymmetric valleys, craggy spurs,
/// and strict slope-based painting (exposed Stone on cliffs; Grass/Dirt/Snow only on gentle
/// shelves), sharing one exact height function across y=0..127 and upper cubic sections (y&gt;=128).
/// </summary>
internal static class AlpineMountainGenerator
{
    internal const int MaxPeakCapY = 448;
    internal const int BaseSnowlineY = 142;
    internal const int MinUpperSectionY = World.Height / 16; // 8

    private static double Smoothstep(double edge0, double edge1, double x)
    {
        double t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    internal static double MountainMask(Climate climate, long wx, long wz)
    {
        if (climate == null || !climate.NoiseBiomes) return 0.0;
        double elev = climate.SampleElevation(wx, wz);
        if (elev <= 0.30) return 0.0;
        double temp = climate.SampleTemperature(wx, wz);
        if (temp >= 0.42) return 0.0;
        double elevT = Smoothstep(0.30, 0.72, elev);
        double tempT = 1.0 - Smoothstep(0.24, 0.42, temp);
        return elevT * tempT;
    }

    internal static double ComputePeakHeight(int seed, Climate climate, long wx, long wz)
    {
        double mask = MountainMask(climate, wx, wz);
        if (mask <= 0.0001) return 64.0;

        // 2-octave domain warp breaks radial symmetry and twists ridgelines organically.
        double warpX = NoiseMath.Noise(seed ^ 0x57525031, wx / 190.0, 0.0, wz / 190.0) * 52.0
                     + NoiseMath.Noise(seed ^ 0x57525032, wx / 75.0, 0.0, wz / 75.0) * 16.0;
        double warpZ = NoiseMath.Noise(seed ^ 0x57525033, wx / 190.0, 0.0, wz / 190.0) * 52.0
                     + NoiseMath.Noise(seed ^ 0x57525034, wx / 75.0, 0.0, wz / 75.0) * 16.0;
        double qx = wx + warpX;
        double qz = wz + warpZ;

        // 4-octave Musgrave ridged multifractal for sharp arêtes, jagged sub-peaks, and spurs.
        double ridgeSum = 0.0;
        double weight = 1.0;
        double amp = 0.50;
        double freq = 1.0 / 250.0;
        double norm = 0.0;
        int octSeed = seed ^ 0x414c5031;
        for (int o = 0; o < 4; o++)
        {
            double n = NoiseMath.Noise(octSeed + o * 0x1013, qx * freq, 0.0, qz * freq);
            double sig = 1.0 - Math.Abs(n);
            sig = Math.Clamp(sig, 0.0, 1.0);
            sig *= sig;
            sig *= weight;
            weight = Math.Clamp(sig * 1.9, 0.20, 1.0);
            ridgeSum += sig * amp;
            norm += amp;
            freq *= 2.08;
            amp *= 0.50;
        }
        double ridge = ridgeSum / Math.Max(0.0001, norm);

        // Asymmetric glacial valley channels split massifs into distinct peaks and mountain passes.
        double valleyField = Math.Abs(NoiseMath.Noise(seed ^ 0x414c5056, qx / 175.0, 0.0, qz / 175.0));
        double valley = 0.22 + 0.78 * Smoothstep(0.015, 0.44, valleyField);

        double massifField = NoiseMath.Noise(seed ^ 0x414c504d, wx / 340.0, 0.0, wz / 340.0);
        double massif = 0.58 + 0.42 * Smoothstep(-0.18, 0.62, massifField);

        // Secondary rocky spurs and micro-crags break flat planes into rugged voxel ledges.
        double crag = NoiseMath.Noise(seed ^ 0x414c5053, qx / 36.0, 0.0, qz / 36.0) * 14.0
                    + NoiseMath.Noise(seed ^ 0x414c5044, wx / 14.0, 0.0, wz / 14.0) * 6.5
                    + NoiseMath.Noise(seed ^ 0x414c5045, wx / 7.0, 0.0, wz / 7.0) * 2.5;

        double rawY = 66.0 + Math.Pow(mask, 1.45) * (36.0 + ridge * valley * massif * 395.0 + crag);
        if (rawY > 422.0)
        {
            double excess = rawY - 422.0;
            rawY = 422.0 + 26.0 * Math.Tanh(excess / 38.0);
        }
        return Math.Clamp(rawY, 64.0, MaxPeakCapY);
    }

    internal static bool TryMountainTopY(int seed, Climate climate, long wx, long wz, int betaSurfaceY, out int topY, out double mask)
    {
        mask = MountainMask(climate, wx, wz);
        if (mask <= 0.001)
        {
            topY = betaSurfaceY;
            return false;
        }
        double peak = ComputePeakHeight(seed, climate, wx, wz);
        double blend = Smoothstep(0.0, 0.22, mask);
        double h = betaSurfaceY * (1.0 - blend) + peak * blend;
        // Never allow foothill blend to sink beneath a mountain rising near or above y=128.
        if (peak >= 120.0) h = Math.Max(h, peak);
        topY = Math.Clamp((int)Math.Round(h), 1, MaxPeakCapY);
        return true;
    }

    internal static int PlanHeight(int seed, Climate climate, long wx, long wz)
    {
        double mask = MountainMask(climate, wx, wz);
        if (mask <= 0.0001) return 0;
        return (int)Math.Round(ComputePeakHeight(seed, climate, wx, wz));
    }

    internal static int MaxColumnPeakY(int seed, Climate climate, long cx, long cz)
    {
        if (climate == null || !climate.NoiseBiomes) return 0;
        long bx = cx * 16, bz = cz * 16;
        // 9-point bounding probe across the 16x16 column so jagged ridges/cliffs never clip at edges.
        double m = 0.0;
        double h = 0.0;
        for (int gz = 0; gz <= 2; gz++)
        {
            long wz = bz + (gz == 0 ? 0 : gz == 1 ? 8 : 15);
            for (int gx = 0; gx <= 2; gx++)
            {
                long wx = bx + (gx == 0 ? 0 : gx == 1 ? 8 : 15);
                double cm = MountainMask(climate, wx, wz);
                if (cm > m) m = cm;
                if (cm > 0.001)
                {
                    double ch = ComputePeakHeight(seed, climate, wx, wz);
                    if (ch > h) h = ch;
                }
            }
        }
        if (m <= 0.001) return 0;
        return Math.Min(MaxPeakCapY + 6, (int)Math.Ceiling(h) + 6);
    }

    internal static int SnowlineAt(int seed, long wx, long wz)
        => BaseSnowlineY + (int)Math.Round(NoiseMath.Noise(seed ^ 0x534e4c4e, wx / 46.0, 0.0, wz / 46.0) * 16.0);

    internal static bool PaintColumnBlock(
        int seed,
        long wx,
        int wy,
        long wz,
        int topY,
        int slope1,
        int slope2,
        int snowline,
        double talusNoise,
        out BlockType block)
    {
        if (wy > topY + 1)
        {
            block = BlockType.Air;
            return false;
        }

        // Organic noise-warped altitude zone boundaries eliminate flat horizontal zebra stripes.
        double zoneNoise = NoiseMath.Noise(seed ^ 0x5a4f4e45, wx / 54.0, 0.0, wz / 54.0) * 14.0;
        double boulderNoise = NoiseMath.Noise(seed ^ 0x424f554c, wx / 11.0, 0.0, wz / 11.0);
        double snowPatchNoise = NoiseMath.Noise(seed ^ 0x534e5041, wx / 22.0, 0.0, wz / 22.0);
        double iceNoise = NoiseMath.Noise(seed ^ 0x49434550, wx / 26.0, 0.0, wz / 26.0);
        double rockMix = NoiseMath.Noise(seed ^ 0x524f434b, wx / 15.0, wy / 12.0, wz / 15.0);

        double foothillTop = 118.0 + zoneNoise;
        double timberTop = 168.0 + zoneNoise;
        double tundraTop = 235.0 + zoneNoise;

        bool cliff = slope1 >= 3 || slope2 >= 6;
        bool gentle = slope1 <= 1 && slope2 <= 3;
        bool moderate = slope1 <= 2 && slope2 <= 4;

        // Zone 4: Glacial peaks & snow-capped summits
        if (topY >= tundraTop)
        {
            if (wy == topY + 1)
            {
                if (slope1 <= 1 && snowPatchNoise > -0.35)
                {
                    block = BlockType.Snow;
                    return true;
                }
                block = BlockType.Air;
                return false;
            }
            int depth = topY - wy;
            if (cliff)
            {
                block = rockMix > 0.58 && depth == 0 ? BlockType.Cobblestone : BlockType.Stone;
                return true;
            }
            if (depth == 0 && gentle && iceNoise > 0.42)
            {
                block = IceContent.Block;
                return true;
            }
            block = depth == 0 && slope1 == 2 && talusNoise > 0.48 ? BlockType.Gravel
                : depth == 0 && rockMix > 0.60 ? BlockType.Cobblestone
                : BlockType.Stone;
            return true;
        }

        // Zone 3: High crags & alpine tundra (patchy drifts + glacial ice hollows + scree chutes)
        if (topY >= timberTop)
        {
            if (wy == topY + 1)
            {
                if (slope1 <= 1 && snowPatchNoise > -0.15 && topY >= snowline)
                {
                    block = BlockType.Snow;
                    return true;
                }
                block = BlockType.Air;
                return false;
            }
            int depth = topY - wy;
            if (cliff)
            {
                block = depth == 0 && rockMix > 0.55 ? BlockType.Cobblestone : BlockType.Stone;
                return true;
            }
            if (depth == 0 && topY >= 205 && gentle && iceNoise > 0.42)
            {
                block = IceContent.Block;
                return true;
            }
            if (depth == 0)
            {
                block = slope1 == 2 && talusNoise > 0.30 ? BlockType.Gravel
                    : gentle && snowPatchNoise < -0.25 ? BlockType.Grass
                    : rockMix > 0.52 ? BlockType.Cobblestone
                    : BlockType.Stone;
                return true;
            }
            if (depth == 1 && gentle && snowPatchNoise < -0.25)
            {
                block = BlockType.Dirt;
                return true;
            }
            block = BlockType.Stone;
            return true;
        }

        // Zone 2: Subalpine timberline & scree (grass benches, dirt/gravel scree fans, stone outcrops)
        if (topY >= foothillTop)
        {
            if (wy == topY + 1)
            {
                if (topY >= snowline && gentle && snowPatchNoise > 0.05)
                {
                    block = BlockType.Snow;
                    return true;
                }
                block = BlockType.Air;
                return false;
            }
            int depth = topY - wy;
            if (cliff)
            {
                block = BlockType.Stone;
                return true;
            }
            if (depth == 0)
            {
                if (gentle)
                    block = boulderNoise > 0.68 ? (rockMix > 0.0 ? BlockType.MossyCobblestone : BlockType.Cobblestone) : BlockType.Grass;
                else if (slope1 == 2)
                    block = talusNoise > 0.15 ? BlockType.Gravel : rockMix > 0.35 ? BlockType.Cobblestone : BlockType.Dirt;
                else
                    block = BlockType.Stone;
                return true;
            }
            if (depth <= 2)
            {
                block = gentle ? BlockType.Dirt : slope1 == 2 && talusNoise > 0.35 ? BlockType.Gravel : BlockType.Stone;
                return true;
            }
            ulong oH = NoiseMath.Hash(seed ^ 0x414f5245, wx, wy, wz);
            block = wy <= 300 && NoiseMath.Unit(oH) < 0.008
                ? ((oH & 1) == 0 ? BlockType.CoalOre : BlockType.IronOre)
                : BlockType.Stone;
            return true;
        }

        // Zone 1: Lush foothills & glacial valleys (grass/dirt slopes, mossy boulders, conifers)
        if (wy == topY + 1)
        {
            if (topY >= snowline && gentle && snowPatchNoise > 0.25)
            {
                block = BlockType.Snow;
                return true;
            }
            block = BlockType.Air;
            return false;
        }
        {
            int depth = topY - wy;
            if (cliff)
            {
                block = BlockType.Stone;
                return true;
            }
            if (depth == 0)
            {
                if (moderate && boulderNoise > 0.62)
                    block = rockMix > -0.1 ? BlockType.MossyCobblestone : BlockType.Cobblestone;
                else if (moderate)
                    block = BlockType.Grass;
                else
                    block = talusNoise > 0.45 ? BlockType.Gravel : BlockType.Stone;
                return true;
            }
            if (depth <= 2)
            {
                block = moderate ? BlockType.Dirt : BlockType.Stone;
                return true;
            }
            ulong oreH = NoiseMath.Hash(seed ^ 0x414f5245, wx, wy, wz);
            block = wy <= 300 && NoiseMath.Unit(oreH) < 0.008
                ? ((oreH & 1) == 0 ? BlockType.CoalOre : BlockType.IronOre)
                : BlockType.Stone;
            return true;
        }
    }

    internal static CubicSectionSnapshot GenerateUpperSection(
        int seed,
        SectionCoord coord,
        Climate climate,
        int generatorVersion,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        int airHandle = BlockStates.Default(BlockType.Air);
        int baseY = coord.BlockY;

        if (generatorVersion < 6 || climate == null || baseY > MaxPeakCapY + 4 || MaxColumnPeakY(seed, climate, coord.X, coord.Z) < baseY - 2)
            return new CubicSectionSnapshot(coord, generatorVersion, new PaletteSection(airHandle), null, ChunkGameplay.Empty);

        long baseX = coord.BlockX, baseZ = coord.BlockZ;
        const int pad = 2;
        const int grid = 16 + pad * 2; // 20x20 for exact slope1 & slope2 across section seams.
        Span<int> heights = stackalloc int[grid * grid];
        int maxH = 0;
        for (int gz = 0; gz < grid; gz++)
        {
            long wz = baseZ + gz - pad;
            int row = gz * grid;
            for (int gx = 0; gx < grid; gx++)
            {
                long wx = baseX + gx - pad;
                double m = MountainMask(climate, wx, wz);
                int h = m > 0.001 ? (int)Math.Round(ComputePeakHeight(seed, climate, wx, wz)) : 0;
                heights[row + gx] = h;
                if (gx >= pad && gx < pad + 16 && gz >= pad && gz < pad + 16 && h > maxH) maxH = h;
            }
        }

        if (maxH < baseY - 1)
            return new CubicSectionSnapshot(coord, generatorVersion, new PaletteSection(airHandle), null, ChunkGameplay.Empty);

        int stoneHandle = BlockStates.Default(BlockType.Stone);
        int cobbleHandle = BlockStates.Default(BlockType.Cobblestone);
        int mossyHandle = BlockStates.Default(BlockType.MossyCobblestone);
        int dirtHandle = BlockStates.Default(BlockType.Dirt);
        int grassHandle = BlockStates.Default(BlockType.Grass);
        int gravelHandle = BlockStates.Default(BlockType.Gravel);
        int snowCapHandle = BlockStates.Default(BlockType.Snow);
        int iceHandle = BlockStates.Default(IceContent.Block);
        int coalHandle = BlockStates.Default(BlockType.CoalOre);
        int ironHandle = BlockStates.Default(BlockType.IronOre);

        int HandleOf(BlockType b)
        {
            if (b == IceContent.Block) return iceHandle;
            return b switch
            {
                BlockType.Stone => stoneHandle,
                BlockType.Cobblestone => cobbleHandle,
                BlockType.MossyCobblestone => mossyHandle,
                BlockType.Dirt => dirtHandle,
                BlockType.Grass => grassHandle,
                BlockType.Gravel => gravelHandle,
                BlockType.Snow => snowCapHandle,
                BlockType.CoalOre => coalHandle,
                BlockType.IronOre => ironHandle,
                _ => airHandle
            };
        }

        var section = new PaletteSection(airHandle);
        for (int lz = 0; lz < 16; lz++)
        {
            token.ThrowIfCancellationRequested();
            long wz = baseZ + lz;
            int gz = lz + pad;
            for (int lx = 0; lx < 16; lx++)
            {
                long wx = baseX + lx;
                int gx = lx + pad;
                int topY = heights[gz * grid + gx];
                if (topY < baseY - 1) continue;

                int slope1 = Math.Max(
                    Math.Max(Math.Abs(heights[gz * grid + gx + 1] - topY), Math.Abs(heights[gz * grid + gx - 1] - topY)),
                    Math.Max(Math.Abs(heights[(gz + 1) * grid + gx] - topY), Math.Abs(heights[(gz - 1) * grid + gx] - topY)));
                int slope2 = Math.Max(
                    Math.Abs(heights[gz * grid + gx + 2] - heights[gz * grid + gx - 2]),
                    Math.Abs(heights[(gz + 2) * grid + gx] - heights[(gz - 2) * grid + gx]));
                int snowline = SnowlineAt(seed, wx, wz);
                double talusNoise = NoiseMath.Noise(seed ^ 0x54414c55, wx / 18.0, 0.0, wz / 18.0);

                for (int ly = 0; ly < 16; ly++)
                {
                    int wy = baseY + ly;
                    if (wy > topY + 1) break;
                    if (PaintColumnBlock(seed, wx, wy, wz, topY, slope1, slope2, snowline, talusNoise, out BlockType block))
                        section[SectionCoord.LocalIndex(lx, ly, lz)] = HandleOf(block);
                }
            }
        }

        section.Compact();
        return new CubicSectionSnapshot(coord, generatorVersion, section, null, ChunkGameplay.Empty);
    }
}
