using System;
using System.Collections.Generic;

namespace MDSM.Worlds;

/// <summary>
/// Central registry of all Overworld biome definitions and lookups.
/// </summary>
public static class BiomeRegistry
{
    private static readonly BiomeDefinition[] Definitions =
    {
        new(
            Biome.Temperate, "temperate", "TEMPERATE",
            new[] { "temperate" },
            IsPermanentSnow: false, SupportsShoreCrops: true, SupportsSpringCherry: true,
            TreeChancePercent: 35UL, AllowDirtTreeRoot: false),
        new(
            Biome.Desert, "desert", "DESERT",
            new[] { "desert" },
            IsPermanentSnow: false, SupportsShoreCrops: false, SupportsSpringCherry: false,
            TreeChancePercent: 0UL, AllowDirtTreeRoot: false),
        new(
            Biome.SnowyForest, "snowy_forest", "SNOWY FOREST",
            new[] { "snowy_forest", "snowyforest" },
            IsPermanentSnow: true, SupportsShoreCrops: false, SupportsSpringCherry: false,
            TreeChancePercent: 65UL, AllowDirtTreeRoot: false),
        new(
            Biome.WildflowerMeadows, "wildflower_meadows", "WILDFLOWER MEADOWS",
            new[] { "wildflower_meadows", "wildflowermeadows", "meadows" },
            IsPermanentSnow: false, SupportsShoreCrops: true, SupportsSpringCherry: true,
            TreeChancePercent: 6UL, AllowDirtTreeRoot: false),
        new(
            Biome.WillowFen, "willow_fen", "WILLOW FEN",
            new[] { "willow_fen", "willowfen", "fen" },
            IsPermanentSnow: false, SupportsShoreCrops: true, SupportsSpringCherry: false,
            TreeChancePercent: 48UL, AllowDirtTreeRoot: true),
        new(
            Biome.AlpineHighlands, "alpine_highlands", "ALPINE HIGHLANDS",
            new[] { "alpine_highlands", "alpinehighlands", "alpine" },
            IsPermanentSnow: false, SupportsShoreCrops: false, SupportsSpringCherry: false,
            TreeChancePercent: 18UL, AllowDirtTreeRoot: true),
        new(
            Biome.IceFlats, "ice_flats", "ICE FLATS",
            new[] { "ice_flats", "iceflats" },
            IsPermanentSnow: true, SupportsShoreCrops: false, SupportsSpringCherry: false,
            TreeChancePercent: 3UL, AllowDirtTreeRoot: false),
        new(
            Biome.DryScrublands, "dry_scrublands", "DRY SCRUBLANDS",
            new[] { "dry_scrublands", "dryscrublands", "scrublands" },
            IsPermanentSnow: false, SupportsShoreCrops: false, SupportsSpringCherry: false,
            TreeChancePercent: 3UL, AllowDirtTreeRoot: true),
    };

    private static readonly Dictionary<string, Biome> ByAlias = BuildAliases();

    private static Dictionary<string, Biome> BuildAliases()
    {
        var map = new Dictionary<string, Biome>(StringComparer.OrdinalIgnoreCase);
        foreach (var def in Definitions)
        {
            map[def.Key] = def.Id;
            foreach (string alias in def.Aliases)
                map[alias] = def.Id;
        }
        return map;
    }

    public static BiomeDefinition Get(Biome biome)
    {
        int index = (int)biome;
        return (uint)index < (uint)Definitions.Length ? Definitions[index] : Definitions[0];
    }

    public static IReadOnlyList<BiomeDefinition> All => Definitions;

    public static bool TryParse(string token, out Biome biome)
    {
        if (string.IsNullOrWhiteSpace(token)) { biome = default; return false; }
        return ByAlias.TryGetValue(token.Trim(), out biome);
    }
}
