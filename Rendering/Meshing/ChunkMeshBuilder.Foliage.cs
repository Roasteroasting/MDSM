using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal sealed partial class ChunkMeshBuilder
{
    private void EvaluateLeafTint(World world, BlockType block, int x, int y, int z, long worldX, long worldZ, SeasonProfile activeProfile)
    {
        if (CherryContent.IsLeaves(block))
        {
            if (activeProfile == SeasonProfile.NuclearWinter)
            {
                _seasonalTint = new Color(138, 126, 128);
                _seasonalRecolor = true;
            }
            else
            {
                _seasonalTint = CherryLeafColor(world.Seed, world.MeshOriginX + worldX, y, world.MeshOriginZ + worldZ);
                _seasonalRecolor = false;
            }
            return;
        }

        WoodFamily leafFamily = WoodContent.TryFamily(block);
        bool isConifer = leafFamily is { Species: WoodSpecies.Spruce or WoodSpecies.Fir or WoodSpecies.Pine or WoodSpecies.Larch };
        Biome leafBiome = ColumnBiome(x, z, worldX, worldZ);
        bool snowyCol = leafBiome is Biome.SnowyForest or Biome.IceFlats
            || (leafBiome == Biome.AlpineHighlands && (isConifer || ColumnTerrainGroundY(x, z) >= world.Climate.AlpineSnowline(world.MeshOriginX + worldX, world.MeshOriginZ + worldZ) - 2));
        _snowyLeaves = false; // Temperate/deciduous leaves stay natural green at cold biome edges instead of turning white.
        _frostedConifer = isConifer && snowyCol && activeProfile != SeasonProfile.NuclearWinter;
        if (activeProfile == SeasonProfile.Autumn && leafFamily != null && !_snowyLeaves)
        {
            if (leafFamily.Species == WoodSpecies.Maple)
            {
                _seasonalTint = MapleAutumnColor(world.Seed, world.MeshOriginX + worldX, y, world.MeshOriginZ + worldZ);
                _seasonalRecolor = true;
            }
            else if (leafFamily.Species == WoodSpecies.Sycamore)
            {
                _seasonalTint = SycamoreAutumnColor(world.Seed, world.MeshOriginX + worldX, y, world.MeshOriginZ + worldZ);
                _seasonalRecolor = true;
            }
            else if (leafFamily.Species == WoodSpecies.Willow)
            {
                Color wc = WillowAutumnColor(world.Seed, world.MeshOriginX + worldX, y, world.MeshOriginZ + worldZ);
                _seasonalTint = leafBiome == Biome.WillowFen ? Color.Lerp(wc, new Color(188, 170, 52), 0.35f) : wc;
                _seasonalRecolor = true;
            }
            else if (leafFamily.Species == WoodSpecies.Larch)
            {
                Color larchCol = LarchAutumnColor(world.Seed, world.MeshOriginX + worldX, y, world.MeshOriginZ + worldZ);
                _seasonalTint = snowyCol ? Color.Lerp(larchCol, ConiferFrostSideTint, 0.24f) : larchCol;
                _seasonalRecolor = true;
                _frostedConifer = false;
            }
            else if (leafFamily.Species == WoodSpecies.Oak)
            {
                _seasonalTint = AutumnLeafColor(world.Seed, world.MeshOriginX + worldX, y, world.MeshOriginZ + worldZ);
                _seasonalRecolor = true;
            }
            // Spruce, Fir, Pine stay evergreen in Autumn (with subtle frost in SnowyForest/IceFlats/Alpine)!
        }
        else if (activeProfile == SeasonProfile.NuclearWinter)
        {
            _seasonalTint = _snowyLeaves ? new Color(142, 144, 140) : new Color(116, 112, 104);
            _seasonalRecolor = true;
        }
        else if (!_snowyLeaves && !isConifer && activeProfile is SeasonProfile.Summer or SeasonProfile.Spring or SeasonProfile.Winter)
        {
            EnsureBiomeBlend(world, activeProfile);
            Color folTint = _biomeBlender.GetFoliageTint(x, z);
            if (folTint != Color.White)
            {
                _seasonalTint = folTint;
                _seasonalRecolor = false;
            }
        }
    }

    private void EvaluateNonLeafTint(World world, BlockType block, int x, int z, long worldX, long worldZ, SeasonProfile activeProfile)
    {
        if (block == BlockType.Grass && activeProfile != SeasonProfile.NuclearWinter)
        {
            Biome grassBiome = ColumnBiome(x, z, worldX, worldZ);
            _noPuddleGrass = grassBiome == Biome.IceFlats;
            EnsureBiomeBlend(world, activeProfile);
            if (_biomeBlender.TryGetGrassTint(x, z, out Color blendedGrass))
            {
                _grassTopTint = blendedGrass;
                _grassSideTint = blendedGrass;
                _grassTopRecolor = true;
            }
        }
        else if (activeProfile == SeasonProfile.Winter && Blocks.Flower(block))
        {
            _seasonalTint = new Color(168, 186, 216);
            _seasonalRecolor = false;
        }
        else if (activeProfile == SeasonProfile.NuclearWinter)
        {
            if (Blocks.Flower(block) || block == DesertFloraContent.DesertMarigold || block == DesertFloraContent.Brittlebush)
            {
                _seasonalTint = new Color(124, 120, 112);
                _seasonalRecolor = true;
            }
            else if (block is BlockType.TallGrass or BlockType.DoubleTallGrassLower or BlockType.DoubleTallGrassUpper || WoodContent.IsSapling(block))
            {
                _seasonalTint = new Color(110, 110, 100);
                _seasonalRecolor = true;
            }
        }
        else if (block is BlockType.TallGrass or BlockType.DoubleTallGrassLower or BlockType.DoubleTallGrassUpper)
        {
            EnsureBiomeBlend(world, activeProfile);
            if (_biomeBlender.TryGetGrassTint(x, z, out Color blendedTg))
            {
                _seasonalTint = blendedTg;
                _seasonalRecolor = true;
            }
        }
    }

    internal static bool TryBiomeGrassTint(Biome biome, SeasonProfile profile, out Color topTint, out Color sideTint)
    {
        switch (biome)
        {
            case Biome.DryScrublands:
                if (profile == SeasonProfile.Autumn) { topTint = new(192, 134, 48); }
                else if (profile == SeasonProfile.Winter) { topTint = new(158, 144, 92); }
                else { topTint = new(184, 152, 60); }
                sideTint = topTint;
                return true;
            case Biome.IceFlats:
                topTint = new(132, 168, 156);
                sideTint = topTint;
                return true;
            case Biome.WillowFen:
                if (profile == SeasonProfile.Autumn) { topTint = new(138, 128, 48); sideTint = topTint; return true; }
                if (profile == SeasonProfile.Winter) { topTint = default; sideTint = default; return false; }
                topTint = new(54, 126, 62);
                sideTint = topTint;
                return true;
            case Biome.WildflowerMeadows:
                if (profile == SeasonProfile.Autumn) { topTint = new(198, 148, 48); sideTint = topTint; return true; }
                if (profile == SeasonProfile.Winter) { topTint = default; sideTint = default; return false; }
                topTint = new(104, 196, 54);
                sideTint = topTint;
                return true;
            case Biome.AlpineHighlands:
                if (profile == SeasonProfile.Autumn) { topTint = new(158, 134, 58); sideTint = topTint; return true; }
                if (profile == SeasonProfile.Winter) { topTint = default; sideTint = default; return false; }
                topTint = new(88, 148, 76);
                sideTint = topTint;
                return true;
            default:
                topTint = default; sideTint = default;
                return false;
        }
    }

    internal static Color CherryLeafColor(int seed, long wx, int wy, long wz)
    {
        ulong h = MDSM.Worlds.Streaming.InfiniteFeatures.Hash(seed ^ 0x43485259, wx, wy, wz);
        double t = (h & 255UL) / 255.0;
        if (t < 0.5)
            return Color.Lerp(new Color(255, 218, 232), new Color(255, 236, 244), (float)(t * 2.0));
        return Color.Lerp(new Color(255, 236, 244), new Color(255, 252, 255), (float)((t - 0.5) * 2.0));
    }

    internal static Color AutumnLeafColor(int seed, long wx, int wy, long wz)
    {
        double macro = MDSM.Worlds.Streaming.InfiniteFeatures.Noise(seed ^ 0x4155544d, wx / 24.0, wy / 32.0, wz / 24.0);
        double detail = MDSM.Worlds.Streaming.InfiniteFeatures.Noise(seed ^ 0x4c454146, wx / 7.5, wy / 10.0, wz / 7.5);
        double baseT = 0.5 + (macro * 0.78 + detail * 0.22) * 0.95;
        ulong h = MDSM.Worlds.Streaming.InfiniteFeatures.Hash(seed ^ 0x414c4546, wx, wy, wz);
        double hHue = ((h & 255UL) / 127.5) - 1.0;
        double hBright = (((h >> 8) & 255UL) / 127.5) - 1.0;
        double t = Math.Clamp(baseT + hHue * 0.13, 0.0, 1.0);
        Color c = t < 0.5
            ? Color.Lerp(new Color(204, 44, 34), new Color(234, 114, 32), (float)(t * 2.0))
            : Color.Lerp(new Color(234, 114, 32), new Color(244, 198, 52), (float)((t - 0.5) * 2.0));
        float bScale = 1.0f + (float)(hBright * 0.12);
        return new Color(
            Math.Clamp((int)MathF.Round(c.R * bScale), 0, 255),
            Math.Clamp((int)MathF.Round(c.G * bScale), 0, 255),
            Math.Clamp((int)MathF.Round(c.B * bScale), 0, 255),
            255);
    }

    private static Color VaryColor(Color c, int seed, long wx, int wy, long wz, float amt = 0.11f)
    {
        ulong h = MDSM.Worlds.Streaming.InfiniteFeatures.Hash(seed ^ 0x56415259, wx, wy, wz);
        float bScale = 1.0f + (((h & 255UL) / 127.5f) - 1.0f) * amt;
        return new Color(
            Math.Clamp((int)MathF.Round(c.R * bScale), 0, 255),
            Math.Clamp((int)MathF.Round(c.G * bScale), 0, 255),
            Math.Clamp((int)MathF.Round(c.B * bScale), 0, 255),
            255);
    }

    internal static Color MapleAutumnColor(int seed, long wx, int wy, long wz)
    {
        double macro = MDSM.Worlds.Streaming.InfiniteFeatures.Noise(seed ^ 0x4d41504c, wx / 20.0, wy / 26.0, wz / 20.0);
        float t = Math.Clamp((float)(0.5 + macro * 0.85), 0f, 1f);
        Color c = t < 0.5f
            ? Color.Lerp(new Color(188, 28, 26), new Color(228, 68, 24), t * 2f)
            : Color.Lerp(new Color(228, 68, 24), new Color(245, 132, 26), (t - 0.5f) * 2f);
        return VaryColor(c, seed, wx, wy, wz, 0.12f);
    }

    internal static Color SycamoreAutumnColor(int seed, long wx, int wy, long wz)
    {
        double macro = MDSM.Worlds.Streaming.InfiniteFeatures.Noise(seed ^ 0x53594341, wx / 22.0, wy / 26.0, wz / 22.0);
        float t = Math.Clamp((float)(0.5 + macro * 0.8), 0f, 1f);
        Color c = Color.Lerp(new Color(176, 108, 42), new Color(216, 168, 58), t);
        return VaryColor(c, seed, wx, wy, wz, 0.10f);
    }

    internal static Color WillowAutumnColor(int seed, long wx, int wy, long wz)
    {
        double macro = MDSM.Worlds.Streaming.InfiniteFeatures.Noise(seed ^ 0x57494c4c, wx / 22.0, wy / 26.0, wz / 22.0);
        float t = Math.Clamp((float)(0.5 + macro * 0.7), 0f, 1f);
        Color c = Color.Lerp(new Color(188, 178, 62), new Color(224, 198, 72), t);
        return VaryColor(c, seed, wx, wy, wz, 0.09f);
    }

    internal static Color LarchAutumnColor(int seed, long wx, int wy, long wz)
    {
        double macro = MDSM.Worlds.Streaming.InfiniteFeatures.Noise(seed ^ 0x4c415243, wx / 18.0, wy / 22.0, wz / 18.0);
        float t = Math.Clamp((float)(0.5 + macro * 0.8), 0f, 1f);
        Color c = Color.Lerp(new Color(218, 176, 38), new Color(248, 222, 68), t);
        return VaryColor(c, seed, wx, wy, wz, 0.11f);
    }
}
