using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using MDSM.ContentModel;
using MDSM.Worlds;
using MDSM.Worlds.Generation;
using MDSM.Worlds.Generation.Structures;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class SurfaceLavaPoolChecks
{
    private static void Require(bool ok, string msg)
    {
        if (!ok) throw new InvalidOperationException(msg);
    }

    internal static int Run()
    {
        try
        {
            var pools = RarityContainmentRimsAndDeterminism(24);
            NighttimeLightingGlow(pools[0]);
            Console.WriteLine("PASS: Beta-style surface lava pools (rarity, containment, Basalt/Stone rims, vegetation cleanup, order independence, and night lighting).");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    internal static void Fast()
    {
        RarityContainmentRimsAndDeterminism(18);
    }

    private static bool IsClearedFlora(BlockType b)
        => b == BlockType.Snow
            || b == BlockType.TallGrass
            || b == BlockType.DoubleTallGrassLower
            || b == BlockType.DoubleTallGrassUpper
            || b == BlockType.DeadBush
            || Blocks.Flower(b)
            || b == WildlifeContent.LavenderBlock
            || b == DesertFloraContent.Brittlebush
            || b == DesertFloraContent.DesertMarigold
            || b == DesertFloraContent.PricklyPear
            || b == CoastalContent.Sugarcane
            || WoodContent.IsSapling(b);

    private static List<(long Ox, long Oz, SurfaceLavaPoolGenerator.PoolPlan Plan, byte[] Mask)> FindPools(int seed, int radiusChunks, out int landChunks)
    {
        var gen = new BetaDensityGenerator(seed, 6);
        var found = new List<(long, long, SurfaceLavaPoolGenerator.PoolPlan, byte[])>();
        landChunks = 0;
        Span<byte> mask = stackalloc byte[SurfaceLavaPoolGenerator.MaskSize];

        for (long cz = -radiusChunks; cz <= radiusChunks; cz++)
        for (long cx = -radiusChunks; cx <= radiusChunks; cx++)
        {
            var addr = new ChunkAddress(cx, cz);
            var scratch = gen.RentScratch();
            try
            {
                var features = new InfiniteFeatures(gen, seed, addr, CancellationToken.None, null, scratch);
                long midX = addr.BlockX + 8, midZ = addr.BlockZ + 8;
                if (!features.WaterProfile(midX, midZ).Wet)
                    landChunks++;

                var structCtx = new StructurePlanContext(seed, gen, gen.SurfaceClimate, features.WaterProfile);
                if (SurfaceLavaPoolGenerator.TryEvaluatePool(
                    seed, cx, cz,
                    features.TerrainAtForTest,
                    features.WaterProfile,
                    features.SurfaceForTest,
                    structCtx,
                    mask,
                    out var plan))
                {
                    found.Add((cx, cz, plan, mask.ToArray()));
                }
            }
            finally
            {
                gen.ReturnScratch(scratch);
            }
        }
        return found;
    }

    private static BlockType ReadSnap(Dictionary<ChunkAddress, ChunkSnapshot> snaps, long wx, int wy, long wz)
    {
        if (wy < 0 || wy >= 128) return BlockType.Air;
        var addr = ChunkAddress.At(wx, wz);
        return snaps[addr].BlockAt(Coordinates.Index(Coordinates.Mod16(wx), wy, Coordinates.Mod16(wz)));
    }

    private static int HandleSnap(ChunkSnapshot snap, int x, int y, int z)
    {
        int idx = Coordinates.Index(x, y, z);
        return snap.StateData != null ? snap.StateData[idx] : BlockStates.Default((BlockType)snap.Blocks[idx]);
    }

    private static List<(long Ox, long Oz, SurfaceLavaPoolGenerator.PoolPlan Plan, byte[] Mask)> RarityContainmentRimsAndDeterminism(int radiusChunks)
    {
        const int seed = 173;
        var pools = FindPools(seed, radiusChunks, out int landChunks);
        double ratio = pools.Count > 0 ? (double)landChunks / pools.Count : double.PositiveInfinity;
        Console.WriteLine($"SURFACE LAVA RARITY: seed={seed} pools={pools.Count} landChunks={landChunks} rate=1 in {ratio:F1} land chunks");

        Require(pools.Count >= 4, $"Expected multiple surface lava pools across {landChunks} land chunks, found {pools.Count}.");
        Require(ratio >= 100.0 && ratio <= 300.0, $"Surface lava pool frequency out of rare target (1 in {ratio:F1} land chunks).");

        int checkedPools = 0;
        int multiChunkChecked = 0;
        int totalLavaChecked = 0;
        int basaltRimChecked = 0;

        for (int pIdx = 0; pIdx < pools.Count && checkedPools < 6; pIdx++)
        {
            var (_, _, plan, mask) = pools[pIdx];
            long minCx = Coordinates.FloorDiv(plan.OriginX - 2, 16);
            long maxCx = Coordinates.FloorDiv(plan.OriginX + 17, 16);
            long minCz = Coordinates.FloorDiv(plan.OriginZ - 2, 16);
            long maxCz = Coordinates.FloorDiv(plan.OriginZ + 17, 16);

            var chunkList = new List<ChunkAddress>();
            for (long cz = minCz; cz <= maxCz; cz++)
            for (long cx = minCx; cx <= maxCx; cx++)
                chunkList.Add(new(cx, cz));

            var genFwd = new BetaDensityGenerator(seed, 6);
            var snapsFwd = new Dictionary<ChunkAddress, ChunkSnapshot>();
            foreach (var c in chunkList) snapsFwd[c] = genFwd.GenerateComplete(c);

            // Verify order independence on multi-chunk pools.
            if (chunkList.Count >= 2 && multiChunkChecked < 2)
            {
                var genRev = new BetaDensityGenerator(seed, 6);
                for (int i = chunkList.Count - 1; i >= 0; i--)
                {
                    var c = chunkList[i];
                    var rev = genRev.GenerateComplete(c);
                    var fwd = snapsFwd[c];
                    for (int y = 0; y < 128; y++)
                    for (int z = 0; z < 16; z++)
                    for (int x = 0; x < 16; x++)
                        Require(HandleSnap(fwd, x, y, z) == HandleSnap(rev, x, y, z),
                            $"Surface lava pool non-deterministic across chunk order at {c} ({x},{y},{z}).");
                }
                multiChunkChecked++;
            }

            // Inspect every placed LavaSource block, rim, and vegetation/snow clearance.
            int poolLavaFound = 0;
            for (int ly = 1; ly < 4; ly++)
            for (int lz = 1; lz < 15; lz++)
            for (int lx = 1; lx < 15; lx++)
            {
                if (mask[(ly * 16 + lz) * 16 + lx] == 0) continue;
                long wx = plan.OriginX + lx, wz = plan.OriginZ + lz;
                int wy = plan.OriginY + ly;
                BlockType b = ReadSnap(snapsFwd, wx, wy, wz);
                Require(b == BlockType.LavaSource, $"Expected LavaSource at ({wx},{wy},{wz}), found {b}.");
                poolLavaFound++;
                totalLavaChecked++;

                // Floor check: NEVER floating over Air, NEVER touching Water/Ice.
                BlockType below = ReadSnap(snapsFwd, wx, wy - 1, wz);
                Require(below == BlockType.LavaSource || Blocks.IsSolid(below), $"Floating surface lava at ({wx},{wy},{wz}) over {below}.");
                Require(!Water.IsWater(below) && !IceContent.IsIce(below), $"Surface lava touches water/ice below at ({wx},{wy},{wz}).");
                if (below != BlockType.LavaSource)
                {
                    Require(below == RockContent.Basalt || below == BlockType.Stone,
                        $"Surface lava floor at ({wx},{wy - 1},{wz}) should be Basalt/Stone, found {below}.");
                    if (below == RockContent.Basalt) basaltRimChecked++;
                }

                // 4 horizontal containment checks: solid Basalt/Stone wall or adjacent LavaSource.
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    BlockType side = ReadSnap(snapsFwd, wx + dx, wy, wz + dz);
                    Require(side == BlockType.LavaSource || Blocks.IsSolid(side), $"Surface lava spills/exposed sideways at ({wx},{wy},{wz}) -> {side}.");
                    Require(!Water.IsWater(side) && !IceContent.IsIce(side), $"Surface lava touches water/ice horizontally at ({wx},{wy},{wz}).");
                    if (side != BlockType.LavaSource)
                    {
                        Require(side == RockContent.Basalt || side == BlockType.Stone,
                            $"Surface lava wall at ({wx + dx},{wy},{wz + dz}) should be Basalt/Stone, found {side}.");
                        if (side == RockContent.Basalt) basaltRimChecked++;
                    }
                }
            }

            // Vegetation/snow cleanup within 1–2 blocks horizontally of lava cells.
            for (int lz = -2; lz <= 17; lz++)
            for (int lx = -2; lx <= 17; lx++)
            {
                bool near = false;
                for (int sz = Math.Max(1, lz - 2); sz <= Math.Min(14, lz + 2) && !near; sz++)
                for (int sx = Math.Max(1, lx - 2); sx <= Math.Min(14, lx + 2) && !near; sx++)
                {
                    int dx = lx - sx, dz = lz - sz;
                    if (dx * dx + dz * dz > 5) continue;
                    if (mask[(3 * 16 + sz) * 16 + sx] != 0 || mask[(2 * 16 + sz) * 16 + sx] != 0 || mask[(1 * 16 + sz) * 16 + sx] != 0)
                        near = true;
                }
                if (!near) continue;
                long wx = plan.OriginX + lx, wz = plan.OriginZ + lz;
                for (int wy = plan.OriginY + 2; wy <= Math.Min(126, plan.OriginY + 11); wy++)
                {
                    BlockType cur = ReadSnap(snapsFwd, wx, wy, wz);
                    Require(!IsClearedFlora(cur), $"Vegetation/snow {cur} not cleared near surface lava rim at ({wx},{wy},{wz}).");
                }
            }

            Require(poolLavaFound >= 12, $"Pool {pIdx} had too few lava blocks ({poolLavaFound}).");
            checkedPools++;
        }

        Console.WriteLine($"SURFACE LAVA INTEGRITY: checkedPools={checkedPools} multiChunk={multiChunkChecked} lavaBlocks={totalLavaChecked} basaltRimWallsFloors={basaltRimChecked}");
        Require(basaltRimChecked > 0, "Expected Basalt rim blocks around surface lava pools.");
        Require(multiChunkChecked >= 1, "Expected at least 1 multi-chunk surface lava pool verified for order independence.");
        return pools;
    }

    private static void NighttimeLightingGlow((long Ox, long Oz, SurfaceLavaPoolGenerator.PoolPlan Plan, byte[] Mask) pool)
    {
        const int seed = 173;
        var (_, _, plan, mask) = pool;

        Point3 surfaceLava = default;
        bool foundCell = false;
        for (int lz = 1; lz < 15 && !foundCell; lz++)
        for (int lx = 1; lx < 15 && !foundCell; lx++)
        {
            if (mask[(3 * 16 + lz) * 16 + lx] != 0)
            {
                surfaceLava = new Point3(plan.OriginX + lx, plan.OriginY + 3, plan.OriginZ + lz);
                foundCell = true;
            }
        }
        Require(foundCell, "Missing ly=3 lava cell in pool for lighting check.");

        string parent = Path.GetFullPath(AppContext.BaseDirectory);
        string dir = Path.Combine(parent, ".surface-lava-light-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        World world = null;
        try
        {
            world = World.OpenStreamed(seed, Path.Combine(dir, "regions"), loaded: 3, render: 0, simulation: 0, generatorVersion: 6);
            world.Time.Restore(0.75 * WorldTime.DaySeconds); // Midnight.
            var center = SectionCoord.At(surfaceLava.X, surfaceLava.Y, surfaceLava.Z);
            var sw = Stopwatch.StartNew();
            while (!world.IsLoaded(surfaceLava) || !world.IsLoaded(new Point3(surfaceLava.X, surfaceLava.Y + 1, surfaceLava.Z)))
            {
                world.UpdateSectionStreaming(center);
                if (world.ChunkLifecycle?.Error is Exception err) throw err;
                if (sw.Elapsed.TotalSeconds > 30) throw new TimeoutException("Timed out streaming surface lava pool for lighting check.");
                Thread.Sleep(1);
            }
            Require(world.GetBlock(surfaceLava.X, surfaceLava.Y, surfaceLava.Z) == BlockType.LavaSource, "Streamed surface lava block missing.");
            int atLava = world.Lighting.Packed(surfaceLava) & 0x0F;
            int aboveLava = world.Lighting.Packed(new Point3(surfaceLava.X, surfaceLava.Y + 1, surfaceLava.Z)) & 0x0F;
            Console.WriteLine($"SURFACE LAVA NIGHT LIGHT: atLava={atLava} aboveLava={aboveLava}");
            Require(atLava == 14, $"Expected surface lava block light 14, got {atLava}.");
            Require(aboveLava >= 13, $"Expected air above surface lava block light >= 13, got {aboveLava}.");
        }
        finally
        {
            world?.ChunkLifecycle?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            if (Path.GetDirectoryName(Path.GetFullPath(dir)) == Path.TrimEndingDirectorySeparator(parent) && Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
    }
}
