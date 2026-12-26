using System;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation.Structures;

public enum StructureKind : byte
{
    TrappersCabin = 0,
    MossyWatchtower = 1,
    BogShack = 2,
    ScrublandShrine = 3,
    AlpineRefuge = 4
}

internal readonly record struct StructureBounds(long MinX, int MinY, long MinZ, long MaxX, int MaxY, long MaxZ)
{
    internal bool IntersectsChunk(ChunkAddress address) =>
        MaxX >= address.BlockX && MinX <= address.BlockX + 15
        && MaxZ >= address.BlockZ && MinZ <= address.BlockZ + 15;

    internal bool Contains(long x, int y, long z) =>
        x >= MinX && x <= MaxX && y >= MinY && y <= MaxY && z >= MinZ && z <= MaxZ;
}

internal readonly record struct StructureAnchor(
    StructureKind Kind,
    long RegionX,
    long RegionZ,
    Point3 Origin,
    int Rotation,
    ulong Hash,
    Biome Biome,
    StructureBounds Bounds);

/// <summary>
/// Pure, order-independent context used to plan structure anchors.
/// Builders MUST only query deterministic coordinate probes here — never mutable chunk blocks —
/// so every chunk intersecting a multi-chunk structure computes the identical anchor.
/// </summary>
internal sealed class StructurePlanContext(
    int seed,
    BetaDensityGenerator terrain,
    Climate climate,
    Func<long, long, WaterColumn> waterProfile)
{
    internal int Seed { get; } = seed;
    internal BetaDensityGenerator Terrain { get; } = terrain;
    internal Climate Climate { get; } = climate;
    internal Func<long, long, WaterColumn> WaterProfile { get; } = waterProfile;

    internal int SurfaceY(long x, long z) => Terrain.PlanSurface(x, z);

    internal bool TryCheckFootprintDry(long centerX, long centerZ, int halfX, int halfZ, out int minY, out int maxY)
    {
        minY = int.MaxValue;
        maxY = int.MinValue;
        long[] xs = { centerX, centerX - halfX, centerX + halfX, centerX - halfX, centerX + halfX };
        long[] zs = { centerZ, centerZ - halfZ, centerZ - halfZ, centerZ + halfZ, centerZ + halfZ };
        for (int i = 0; i < 5; i++)
        {
            long px = xs[i], pz = zs[i];
            var water = WaterProfile(px, pz);
            if (water.Wet) return false;
            int y = SurfaceY(px, pz);
            if (y < BetaDensityGenerator.SeaLevel || y >= 120) return false;
            if (y < minY) minY = y;
            if (y > maxY) maxY = y;
        }
        return true;
    }

    internal static StructureBounds RotatedBounds(Point3 origin, int rotation, int minLx, int minLy, int minLz, int maxLx, int maxLy, int maxLz)
    {
        long minX = long.MaxValue, maxX = long.MinValue;
        long minZ = long.MaxValue, maxZ = long.MinValue;
        int rot = rotation & 3;
        int[] xs = { minLx, maxLx };
        int[] zs = { minLz, maxLz };
        for (int ix = 0; ix < 2; ix++)
        for (int iz = 0; iz < 2; iz++)
        {
            StructureStampContext.RotateOffset(xs[ix], zs[iz], rot, out int rx, out int rz);
            long wx = origin.X + rx;
            long wz = origin.Z + rz;
            if (wx < minX) minX = wx;
            if (wx > maxX) maxX = wx;
            if (wz < minZ) minZ = wz;
            if (wz > maxZ) maxZ = wz;
        }
        return new(minX, Math.Max(1, origin.Y + minLy), minZ, maxX, Math.Min(126, origin.Y + maxLy), maxZ);
    }
}

internal interface IStructureBuilder
{
    StructureKind Kind { get; }
    string Key { get; }
    string DisplayName { get; }
    bool MatchesBiome(Biome biome);
    bool TryPlan(StructurePlanContext ctx, long regionX, long regionZ, long anchorX, long anchorZ, Biome biome, ulong hash, out StructureAnchor anchor);
    void Stamp(StructureStampContext ctx, in StructureAnchor anchor);
}
