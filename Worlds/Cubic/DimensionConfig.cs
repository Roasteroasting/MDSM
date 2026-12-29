using System;
using System.Collections.Concurrent;
using MDSM.ContentModel;

namespace MDSM.Worlds;

/// <summary>Declarative vertical coordinate bounds for a dimension.</summary>
public readonly record struct WorldVerticalBounds(
    int MinY,
    int MaxY,
    int VoidKillY,
    int BuildMinY,
    int BuildMaxY)
{
    public int Height => MaxY - MinY;
    public int MinSectionY => MinY >> 4;
    public int MaxSectionY => MaxY >> 4;
    public int SectionCount => (MaxY - MinY) >> 4;
    public bool Contains(int y) => y >= MinY && y < MaxY;
    public bool CanBuild(int y) => y >= BuildMinY && y < BuildMaxY;
}

/// <summary>
/// Declarative configuration describing a world dimension's height, streaming mode,
/// skylight rules, default sea fluid, and environmental cycle.
/// </summary>
public sealed record DimensionConfig(
    ContentKey Id,
    ContentKey DefaultGenerator,
    WorldVerticalBounds Bounds,
    bool CubicStreaming,
    bool HasSkylight,
    byte AmbientLight,
    int SeaLevel,
    BlockType SeaFluid,
    bool HasWeather,
    bool HasDayCycle)
{
    public static readonly ContentKey OverworldId = new("mdsm:overworld");

    public static readonly DimensionConfig LegacyOverworld = new(
        Id: OverworldId,
        DefaultGenerator: new("mdsm:beta"),
        Bounds: new(MinY: 0, MaxY: World.Height, VoidKillY: -16, BuildMinY: 0, BuildMaxY: World.Height),
        CubicStreaming: false,
        HasSkylight: true,
        AmbientLight: 0,
        SeaLevel: 63,
        SeaFluid: BlockType.WaterSource,
        HasWeather: true,
        HasDayCycle: true);

    public static readonly DimensionConfig Overworld = new(
        Id: OverworldId,
        DefaultGenerator: new("mdsm:beta"),
        Bounds: new(MinY: -1_048_576, MaxY: 1_048_576, VoidKillY: -1_048_592, BuildMinY: -1_048_576, BuildMaxY: 1_048_576),
        CubicStreaming: true,
        HasSkylight: true,
        AmbientLight: 0,
        SeaLevel: 63,
        SeaFluid: BlockType.WaterSource,
        HasWeather: true,
        HasDayCycle: true);
}

/// <summary>Registry of dimension configurations keyed by stable namespaced ContentKey.</summary>
public static class DimensionRegistry
{
    private static readonly ConcurrentDictionary<ContentKey, DimensionConfig> Dimensions = new();

    static DimensionRegistry()
    {
        Dimensions[DimensionConfig.Overworld.Id] = DimensionConfig.Overworld;
    }

    public static void Register(DimensionConfig config)
    {
        if (config == null || config.Id.Value == null)
            throw new ArgumentException("Invalid dimension configuration.", nameof(config));
        if (config.Bounds.MaxY <= config.Bounds.MinY || ((config.Bounds.MinY & 15) != 0) || ((config.Bounds.MaxY & 15) != 0))
            throw new ArgumentException("Dimension Y bounds must be aligned to 16-block sections and have positive height.", nameof(config));
        if (!Dimensions.TryAdd(config.Id, config))
            throw new ArgumentException("Duplicate dimension registration: " + config.Id.Value, nameof(config));
    }

    public static DimensionConfig Get(ContentKey id) =>
        Dimensions.TryGetValue(id, out var config) ? config : DimensionConfig.Overworld;

    public static bool TryGet(ContentKey id, out DimensionConfig config) =>
        Dimensions.TryGetValue(id, out config);
}
