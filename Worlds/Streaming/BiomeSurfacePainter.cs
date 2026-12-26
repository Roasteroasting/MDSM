using System;

namespace MDSM.Worlds.Streaming;

/// <summary>
/// Pure biome-specific surface and underwater bed material selector for generator v3+.
/// </summary>
internal static class BiomeSurfacePainter
{
    private static double Noise(int seed, double x, double z) => NoiseMath.Noise(seed, x, 0, z);

    internal static BlockType SelectMaterial(
        int seed,
        long x,
        long z,
        WaterColumn c,
        Climate activeClimate,
        Func<long, long, WaterColumn> columnAt,
        Func<long, int, long, BlockType> raw)
    {
        int slope = 0, nearWater3 = -1;
        bool nearRiver = c.Kind == NaturalWater.River;
        for (int i = 0; i < 4; i++)
        {
            int dx = i == 0 ? 1 : i == 1 ? -1 : 0;
            int dz = i == 2 ? 1 : i == 3 ? -1 : 0;
            var n = columnAt(x + dx * 3, z + dz * 3);
            slope = Math.Max(slope, Math.Abs(n.Floor - c.Floor));
            if (n.Wet)
            {
                nearWater3 = Math.Max(nearWater3, n.Level);
                if (n.Kind == NaturalWater.River) nearRiver = true;
            }
        }
        int nearWater6 = -1, nearWater9 = -1;
        if (!c.Wet && (c.Floor <= InfiniteWaterTerrain.Sea + 4 || c.Kind != NaturalWater.None))
        {
            for (int i = 0; i < 4; i++)
            {
                int dx = i == 0 ? 1 : i == 1 ? -1 : 0;
                int dz = i == 2 ? 1 : i == 3 ? -1 : 0;
                var n6 = columnAt(x + dx * 6, z + dz * 6);
                if (n6.Wet) { nearWater6 = Math.Max(nearWater6, n6.Level); if (n6.Kind == NaturalWater.River) nearRiver = true; }
                var n9 = columnAt(x + dx * 9, z + dz * 9);
                if (n9.Wet) { nearWater9 = Math.Max(nearWater9, n9.Level); if (n9.Kind == NaturalWater.River) nearRiver = true; }
            }
        }
        Biome biome = activeClimate.At(x, z);
        bool desert = biome == Biome.Desert, snowy = Climate.IsPermanentSnow(biome);
        double sediment = Noise(seed ^ 0x53454449, x / 36.0, z / 36.0);
        if (biome == Biome.AlpineHighlands)
        {
            int snowline = activeClimate.AlpineSnowline(x, z);
            if (c.Wet) return slope >= 5 ? BlockType.Stone : BlockType.Gravel;
            if (slope >= 4 || c.Floor >= snowline - 1) return sediment > 0.48 && slope <= 5 ? BlockType.Gravel : BlockType.Stone;
            return BlockType.Grass;
        }
        if (biome == Biome.DryScrublands)
        {
            double scrub = Noise(seed ^ 0x53435255, x / 22.0, z / 22.0);
            double mesa = Noise(seed ^ 0x4d455341, x / 38.0, z / 38.0);
            if (c.Wet) return (c.Level - c.Floor) <= 3 && slope <= 3 ? BlockType.Sand : BlockType.Dirt;
            if ((slope >= 5 && c.Floor >= InfiniteWaterTerrain.Sea + 6) || (mesa > 0.48 && c.Floor >= InfiniteWaterTerrain.Sea + 8)) return BlockType.Sandstone;
            return scrub < -0.34 ? BlockType.Sand : scrub > 0.28 ? BlockType.Dirt : BlockType.Grass;
        }
        if (biome == Biome.WillowFen)
        {
            if (c.Wet) return sediment > 0.15 ? BlockType.Clay : sediment < -0.25 ? BlockType.Gravel : BlockType.Dirt;
            if (nearWater3 >= 0 && c.Floor <= nearWater3 + 1)
                return sediment > 0.30 ? BlockType.Clay : sediment < -0.15 ? BlockType.Dirt : BlockType.Grass;
            return BlockType.Grass;
        }
        if (!c.Wet && c.Kind == NaturalWater.None && nearWater3 < 0 && nearWater6 < 0 && nearWater9 < 0)
        {
            if (desert) return BlockType.Sand;
            BlockType surfaceBlock = raw(x, c.Floor, z);
            return surfaceBlock == BlockType.Dirt ? BlockType.Grass : surfaceBlock;
        }
        double coastType = Noise(seed ^ 0x434f4153, x / 110.0, z / 110.0);
        double beachDetail = Noise(seed ^ 0x42454143, x / 28.0, z / 28.0);
        if (c.Wet)
        {
            if (slope >= 6) return BlockType.Stone;
            int depth = c.Level - c.Floor;
            if (snowy) return sediment > -0.15 ? BlockType.Gravel : BlockType.Dirt;
            if (desert) return depth <= 4 && slope <= 3 ? BlockType.Sand : sediment > .05 ? BlockType.Gravel : BlockType.Dirt;
            if (c.Kind == NaturalWater.River) return sediment > 0.05 ? BlockType.Gravel : BlockType.Dirt;
            if (depth <= 4 && slope <= 3 && (coastType > -0.25 || (depth <= 2 && sediment > -0.20)))
                return BlockType.Sand;
            return sediment > .05 ? BlockType.Gravel : BlockType.Dirt;
        }
        if (desert) return BlockType.Sand;
        if (snowy)
        {
            if (nearWater3 >= 0 && c.Floor <= nearWater3 + 1 && slope <= 3 && coastType < 0.15)
                return sediment > -0.10 ? BlockType.Gravel : BlockType.Stone;
            return BlockType.Grass;
        }
        // Temperate varied coastlines: steep banks keep classic grass/dirt tops,
        // riverbanks stay mostly grassy with gravel bars, and open shores alternate
        // between wide organic sandy beaches/coves, grassy banks, and gravel/stone shores.
        if (slope >= 4) return BlockType.Grass;
        if (nearRiver)
        {
            if (nearWater3 >= 0 && c.Floor <= nearWater3 + 1 && slope <= 3 && sediment > 0.35)
                return BlockType.Gravel;
            return BlockType.Grass;
        }
        if (coastType > 0.05)
        {
            if (slope <= 2)
            {
                if (nearWater3 >= 0 && c.Floor <= nearWater3 + 2) return BlockType.Sand;
                if (nearWater6 >= 0 && c.Floor <= nearWater6 + 2 && coastType + beachDetail * 0.35 > 0.18) return BlockType.Sand;
                if (nearWater9 >= 0 && c.Floor <= nearWater9 + 1 && coastType + beachDetail * 0.35 > 0.42) return BlockType.Sand;
            }
            else if (slope == 3 && nearWater3 >= 0 && c.Floor <= nearWater3 + 1 && beachDetail > 0.05) return BlockType.Sand;
            return BlockType.Grass;
        }
        if (coastType < -0.25 && nearWater3 >= 0 && c.Floor <= nearWater3 + 1 && slope <= 3)
            return sediment > 0.10 ? BlockType.Stone : BlockType.Gravel;
        return BlockType.Grass;
    }
}
