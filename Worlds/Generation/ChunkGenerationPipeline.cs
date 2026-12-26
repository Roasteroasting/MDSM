using System.Collections.Generic;
using System.Threading;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds;

/// <summary>
/// Shared mutable context passed through stages of a <see cref="ComposableChunkGenerator"/>.
/// Designed so dimensions (Overworld, future underground or alternate realms) can compose
/// independent terrain, carving, water, and decoration stages.
/// </summary>
internal sealed class GenerationContext(
    int seed,
    ChunkAddress address,
    DimensionConfig dimension,
    CancellationToken cancellation)
{
    internal int Seed { get; } = seed;
    internal ChunkAddress Address { get; } = address;
    internal DimensionConfig Dimension { get; } = dimension;
    internal CancellationToken Cancellation { get; } = cancellation;
    internal byte[] Blocks { get; set; }
    internal ContentModel.PaletteChunk StateData { get; set; }
    internal Generation.Structures.StructureStageData StructureData { get; init; }
}

/// <summary>
/// A single composable stage in chunk generation.
/// </summary>
internal interface IChunkGenerationStage
{
    string Name { get; }
    void Execute(GenerationContext context);
}

/// <summary>
/// Executes an ordered pipeline of <see cref="IChunkGenerationStage"/> instances.
/// </summary>
internal sealed class ComposableChunkGenerator
{
    private readonly List<IChunkGenerationStage> _stages = new();

    internal IReadOnlyList<IChunkGenerationStage> Stages => _stages;

    internal ComposableChunkGenerator Add(IChunkGenerationStage stage)
    {
        _stages.Add(stage);
        return this;
    }

    internal void Run(GenerationContext context)
    {
        for (int i = 0; i < _stages.Count; i++)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            _stages[i].Execute(context);
        }
    }
}
