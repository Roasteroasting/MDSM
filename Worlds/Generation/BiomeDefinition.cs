namespace MDSM.Worlds;

/// <summary>
/// Declarative metadata for a biome. Adding new biomes or dimensions only
/// requires registering a new definition in <see cref="BiomeRegistry"/>.
/// </summary>
public sealed record BiomeDefinition(
    Biome Id,
    string Key,
    string DisplayName,
    string[] Aliases,
    bool IsPermanentSnow,
    bool SupportsShoreCrops,
    bool SupportsSpringCherry,
    ulong TreeChancePercent,
    bool AllowDirtTreeRoot);
