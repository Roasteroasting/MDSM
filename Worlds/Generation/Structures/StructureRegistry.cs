using System;
using System.Collections.Generic;

namespace MDSM.Worlds.Generation.Structures;

internal static class StructureRegistry
{
    public static readonly string[] LocateStructureKeys =
    {
        "dungeon",
        "trappers_cabin",
        "mossy_watchtower",
        "bog_shack",
        "scrubland_shrine",
        "alpine_refuge"
    };

    public static readonly string[] StructureKeys =
    {
        "trappers_cabin",
        "mossy_watchtower",
        "bog_shack",
        "scrubland_shrine",
        "alpine_refuge"
    };

    private static readonly IStructureBuilder[] Builders =
    {
        new TrappersCabinBuilder(),
        new MossyWatchtowerBuilder(),
        new BogShackBuilder(),
        new ScrublandShrineBuilder(),
        new AlpineRefugeBuilder()
    };

    internal static ReadOnlySpan<IStructureBuilder> All => Builders;

    public static string Key(StructureKind kind) => StructureKeys[(int)kind];

    public static string DisplayName(StructureKind kind) => Get(kind).DisplayName;

    public static bool TryParse(string token, out StructureKind kind)
    {
        kind = default;
        if (string.IsNullOrWhiteSpace(token)) return false;
        string normalized = token.Trim();
        if (normalized.StartsWith("mdsm:", StringComparison.OrdinalIgnoreCase))
            normalized = normalized[5..];
        switch (normalized.ToLowerInvariant())
        {
            case "trappers_cabin":
            case "cabin":
            case "trapper":
                kind = StructureKind.TrappersCabin;
                return true;
            case "mossy_watchtower":
            case "watchtower":
            case "tower":
                kind = StructureKind.MossyWatchtower;
                return true;
            case "bog_shack":
            case "shack":
            case "bog":
                kind = StructureKind.BogShack;
                return true;
            case "scrubland_shrine":
            case "shrine":
            case "ruin":
                kind = StructureKind.ScrublandShrine;
                return true;
            case "alpine_refuge":
            case "refuge":
            case "cairn":
                kind = StructureKind.AlpineRefuge;
                return true;
            default:
                return false;
        }
    }

    internal static IStructureBuilder Get(StructureKind kind)
    {
        int idx = (int)kind;
        if ((uint)idx >= (uint)Builders.Length)
            throw new ArgumentOutOfRangeException(nameof(kind));
        return Builders[idx];
    }

    internal static IStructureBuilder SelectForBiome(Biome biome, ulong hash)
    {
        Span<int> matches = stackalloc int[Builders.Length];
        int count = 0;
        for (int i = 0; i < Builders.Length; i++)
        {
            if (Builders[i].MatchesBiome(biome))
                matches[count++] = i;
        }
        if (count == 0) return null;
        return Builders[matches[(int)(hash % (ulong)count)]];
    }
}
