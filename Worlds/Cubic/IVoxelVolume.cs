using MDSM.ContentModel;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds;

/// <summary>
/// Minimal coordinate-agnostic voxel access contract decoupling lighting, meshing,
/// fluid simulation, and terrain generation from full-column Chunk arrays.
/// </summary>
public interface IVoxelVolume
{
    WorldVerticalBounds VerticalBounds { get; }
    BlockType GetBlock(long x, int y, long z);
    int GetStateHandle(long x, int y, long z);
    bool IsSolid(long x, int y, long z);
    bool IsLoaded(Point3 cell);
    bool TryGetSection(SectionCoord coord, out PaletteSection section);
}
