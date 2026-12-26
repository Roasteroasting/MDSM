using System;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation.Structures;

/// <summary>
/// Deterministic region-grid structure planner. Each 16x16-chunk (256x256-block) region
/// owns at most one jittered anchor kept at least 32 blocks inside its borders so
/// structures never overlap adjacent regions and chunks only ever query one region.
/// </summary>
internal static class StructurePlanner
{
    internal const int RegionChunks = 16;
    internal const int RegionBlocks = RegionChunks * Chunk.Size; // 256
    internal const int RegionMarginBlocks = 32;
    internal const int SpawnExclusionBlocks = 48;
    internal const long FarLandsCutoff = 12_000_000;

    private static readonly (int Dx, int Dz)[] AttemptOffsets =
    {
        (0, 0),
        (24, -18),
        (-22, 20)
    };

    internal static bool TryGetChunkAnchor(StructurePlanContext ctx, ChunkAddress address, out StructureAnchor anchor)
    {
        long rx = Coordinates.FloorDiv(address.BlockX, RegionBlocks);
        long rz = Coordinates.FloorDiv(address.BlockZ, RegionBlocks);
        if (TryPlanRegion(ctx, rx, rz, out anchor) && anchor.Bounds.IntersectsChunk(address))
            return true;
        anchor = default;
        return false;
    }

    internal static bool TryPlanRegion(StructurePlanContext ctx, long regionX, long regionZ, out StructureAnchor anchor)
    {
        if (ctx.Terrain.TryGetStructureRegion(regionX, regionZ, out var cached))
        {
            if (cached.HasValue) { anchor = cached.Value; return true; }
            anchor = default;
            return false;
        }

        StructureAnchor? planned = PlanRegionCore(ctx, regionX, regionZ);
        ctx.Terrain.CacheStructureRegion(regionX, regionZ, planned);
        if (planned.HasValue) { anchor = planned.Value; return true; }
        anchor = default;
        return false;
    }

    internal static bool RegionCouldMatchKind(int seed, Climate climate, long regionX, long regionZ, StructureKind targetKind)
    {
        ulong h = NoiseMath.Hash(seed ^ 0x53545255, regionX, 0, regionZ);
        int span = RegionBlocks - RegionMarginBlocks * 2;
        long baseX = regionX * RegionBlocks + RegionMarginBlocks + (long)((h >> 8) % (ulong)span);
        long baseZ = regionZ * RegionBlocks + RegionMarginBlocks + (long)((h >> 16) % (ulong)span);
        long minX = regionX * RegionBlocks + RegionMarginBlocks;
        long maxX = (regionX + 1) * RegionBlocks - RegionMarginBlocks - 1;
        long minZ = regionZ * RegionBlocks + RegionMarginBlocks;
        long maxZ = (regionZ + 1) * RegionBlocks - RegionMarginBlocks - 1;

        for (int attempt = 0; attempt < AttemptOffsets.Length; attempt++)
        {
            long ax = Math.Clamp(baseX + AttemptOffsets[attempt].Dx, minX, maxX);
            long az = Math.Clamp(baseZ + AttemptOffsets[attempt].Dz, minZ, maxZ);

            if (Math.Abs(ax) < SpawnExclusionBlocks && Math.Abs(az) < SpawnExclusionBlocks)
                continue;
            if (Math.Abs(ax) > FarLandsCutoff || Math.Abs(az) > FarLandsCutoff)
                continue;
            if (!Coordinates.Valid(ax - 24, az - 24) || !Coordinates.Valid(ax + 24, az + 24))
                continue;

            Biome biome = climate.At(ax, az);
            ulong attemptHash = NoiseMath.Hash(unchecked((int)(h ^ (uint)(attempt * 0x9e3779b9))), ax, 0, az);
            IStructureBuilder builder = StructureRegistry.SelectForBiome(biome, attemptHash >> 8);
            if (builder != null && builder.Kind == targetKind)
                return true;
        }
        return false;
    }

    private static StructureAnchor? PlanRegionCore(StructurePlanContext ctx, long regionX, long regionZ)
    {
        ulong h = NoiseMath.Hash(ctx.Seed ^ 0x53545255, regionX, 0, regionZ);
        int span = RegionBlocks - RegionMarginBlocks * 2;
        long baseX = regionX * RegionBlocks + RegionMarginBlocks + (long)((h >> 8) % (ulong)span);
        long baseZ = regionZ * RegionBlocks + RegionMarginBlocks + (long)((h >> 16) % (ulong)span);
        long minX = regionX * RegionBlocks + RegionMarginBlocks;
        long maxX = (regionX + 1) * RegionBlocks - RegionMarginBlocks - 1;
        long minZ = regionZ * RegionBlocks + RegionMarginBlocks;
        long maxZ = (regionZ + 1) * RegionBlocks - RegionMarginBlocks - 1;

        for (int attempt = 0; attempt < AttemptOffsets.Length; attempt++)
        {
            long ax = Math.Clamp(baseX + AttemptOffsets[attempt].Dx, minX, maxX);
            long az = Math.Clamp(baseZ + AttemptOffsets[attempt].Dz, minZ, maxZ);

            if (Math.Abs(ax) < SpawnExclusionBlocks && Math.Abs(az) < SpawnExclusionBlocks)
                continue;
            if (Math.Abs(ax) > FarLandsCutoff || Math.Abs(az) > FarLandsCutoff)
                continue;
            if (!Coordinates.Valid(ax - 24, az - 24) || !Coordinates.Valid(ax + 24, az + 24))
                continue;

            Biome biome = ctx.Climate.At(ax, az);
            ulong attemptHash = NoiseMath.Hash(unchecked((int)(h ^ (uint)(attempt * 0x9e3779b9))), ax, 0, az);
            IStructureBuilder builder = StructureRegistry.SelectForBiome(biome, attemptHash >> 8);
            if (builder == null) continue;

            if (builder.TryPlan(ctx, regionX, regionZ, ax, az, biome, attemptHash, out var result))
                return result;
        }
        return null;
    }
}
