using System;
using System.Collections.Generic;
using MDSM.Entities;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation.Structures;

internal sealed class StructureStageData
{
    internal StructurePlanContext PlanContext { get; }
    internal List<Point3> Leaves { get; }
    internal List<BlockEntityState> Containers { get; }
    internal List<LocatedMob> Animals { get; }
    internal List<LocatedMob> Hostiles { get; }
    internal List<CellTimer> CaneTimers { get; }
    internal CropState[] Crops { get; set; }

    internal StructureStageData(
        StructurePlanContext planContext,
        List<Point3> leaves,
        List<BlockEntityState> containers,
        List<LocatedMob> animals,
        List<LocatedMob> hostiles,
        List<CellTimer> caneTimers,
        CropState[] crops)
    {
        PlanContext = planContext;
        Leaves = leaves;
        Containers = containers;
        Animals = animals;
        Hostiles = hostiles;
        CaneTimers = caneTimers;
        Crops = crops;
    }
}

/// <summary>
/// Pipeline stage plugged into <see cref="ComposableChunkGenerator"/> that queries the
/// deterministic region planner and stamps any overlapping structure into the current chunk.
/// </summary>
internal sealed class OverworldStructureStage : IChunkGenerationStage
{
    public string Name => "OverworldStructures";

    public void Execute(GenerationContext context)
    {
        var data = context.StructureData;
        if (data == null) return;
        if (!StructurePlanner.TryGetChunkAnchor(data.PlanContext, context.Address, out var anchor))
            return;

        IStructureBuilder builder = StructureRegistry.Get(anchor.Kind);
        var cropList = data.Crops.Length > 0 ? new List<CropState>(data.Crops) : new List<CropState>(0);
        var stamp = new StructureStampContext(
            context.Address,
            context.Seed,
            context.Blocks,
            context.StateData,
            in anchor,
            data.Leaves,
            data.Containers,
            data.Animals,
            data.Hostiles,
            data.CaneTimers,
            cropList);

        builder.Stamp(stamp, in anchor);
        stamp.FinalizeChunk();
        context.StateData = stamp.StateData;
        if (stamp.AnyCropsRemoved)
            data.Crops = stamp.FilterCrops(data.Crops);
    }
}
