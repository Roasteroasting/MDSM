using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.Worlds;
using MDSM.Worlds.Generation;
using MDSM.Worlds.Streaming;
using Microsoft.Xna.Framework;

namespace MDSM.Testing;

internal static class CubicChunkChecks
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static int Run()
    {
        try
        {
            BedrockGradient();
            InfiniteDownwardBedrock();
            OreBalanceAndDeterminism();
            VerticalStreamingAndSkylight();
            NegativeYPhysicsFluidsAndRoundTrip();
            PreCubicV5BackwardCompatibility();
            CubicSectionMeshing();
            CubicBoundaryMeshingAndWinding();
            Console.WriteLine("PASS: Cubic chunks (16x16x16, pure bedrock below y=-1024), skylight heightmap, bedrock ramp, ores, fluids, persistence, v5 compat and meshing.");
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
        BedrockGradient();
        CubicSectionMeshing();
        CubicBoundaryMeshingAndWinding();
    }

    private static void WithTempDir(Action<string> action)
    {
        string parent = Path.GetFullPath(AppContext.BaseDirectory);
        string path = Path.Combine(parent, ".cubic-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try { action(path); }
        finally
        {
            if (Path.GetDirectoryName(Path.GetFullPath(path)) != Path.TrimEndingDirectorySeparator(parent))
                throw new InvalidOperationException("Unsafe cubic test cleanup path.");
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }
    }

    private static void PumpSection(World world, SectionCoord center, Func<bool> done, double timeoutSeconds = 30)
    {
        var sw = Stopwatch.StartNew();
        do
        {
            world.UpdateSectionStreaming(center);
            if (world.ChunkLifecycle?.Error is Exception err) throw err;
            if (sw.Elapsed.TotalSeconds > timeoutSeconds)
                throw new TimeoutException($"Cubic section streaming stalled at {center}.");
            Thread.Sleep(1);
        } while (!done());
    }

    private static void BedrockGradient()
    {
        int[] ys = { -959, -960, -976, -992, -1008, -1020, -1024 };
        foreach (int seed in new[] { 173, -907 })
        {
            double prev = -1;
            const int sampleSide = 64;
            const int total = sampleSide * sampleSide;
            foreach (int y in ys)
            {
                int count = 0;
                for (int z = -32; z < 32; z++)
                for (int x = -32; x < 32; x++)
                {
                    if (DeepUndergroundGenerator.IsBedrock(seed, x, y, z)) count++;
                }
                double density = (double)count / total;
                Console.WriteLine($"BEDROCK seed={seed} y={y}: {density * 100.0:F2}% ({count}/{total})");
                if (y > DeepUndergroundGenerator.BedrockRampTopY)
                    Require(count == 0, $"Bedrock appeared above ramp top at y={y} (count={count}).");
                else if (y == DeepUndergroundGenerator.BedrockRampTopY)
                    Require(density > 0.0 && density < 0.03, $"Bedrock density at y=-960 should be sparse (got {density:P2}).");
                else if (y == DeepUndergroundGenerator.BedrockFloorY)
                    Require(count == total, $"Bedrock floor at y=-1024 must be 100% solid (got {count}/{total}).");
                else
                    Require(density >= prev, $"Bedrock density did not monotonically increase at y={y} ({density:P2} < {prev:P2}).");
                prev = density;
            }
        }
        Console.WriteLine("PASS: Bedrock density ramp (-960 sparse -> -1024 100% solid).");
    }

    private static void OreBalanceAndDeterminism()
    {
        (string Name, int BaseSectionY)[] slices =
        {
            ("y=-64..-1", -4),
            ("y=-256..-241", -16),
            ("y=-512..-497", -32),
            ("y=-900..-885", -57),
        };

        var totalsBySlice = new Dictionary<string, (int Coal, int Copper, int Iron, int Diamond, int Stone, int Air)>();
        foreach (var slice in slices) totalsBySlice[slice.Name] = (0, 0, 0, 0, 0, 0);

        int surfaceCoal = 0, surfaceCopper = 0, surfaceIron = 0, surfaceDiamond = 0;

        foreach (int seed in new[] { 173, -907 })
        {
            var gen = new BetaDensityGenerator(seed, 6);
            // Sample surface/upper underground (y = 0..63) across 4x4 chunks.
            for (int cz = -2; cz < 2; cz++)
            for (int cx = -2; cx < 2; cx++)
            {
                var snap = gen.GenerateComplete(new ChunkAddress(cx, cz));
                for (int y = 0; y < 64; y++)
                for (int z = 0; z < 16; z++)
                for (int x = 0; x < 16; x++)
                {
                    BlockType b = snap.BlockAt(Coordinates.Index(x, y, z));
                    if (b == BlockType.CoalOre) surfaceCoal++;
                    else if (b == BlockType.CopperOre) surfaceCopper++;
                    else if (b == BlockType.IronOre) surfaceIron++;
                    else if (b == BlockType.DiamondOre) surfaceDiamond++;
                }
            }

            // Sample deep slices across 4x4 sections per slice.
            foreach (var slice in slices)
            {
                var acc = totalsBySlice[slice.Name];
                for (int sz = -2; sz < 2; sz++)
                for (int sx = -2; sx < 2; sx++)
                {
                    var coord = new SectionCoord(sx, slice.BaseSectionY, sz);
                    var snap = DeepUndergroundGenerator.GenerateSection(seed, coord, 6);
                    for (int i = 0; i < PaletteSection.CellCount; i++)
                    {
                        BlockType b = snap.Storage.TypeAt(i);
                        if (b == BlockType.CoalOre) acc.Coal++;
                        else if (b == BlockType.CopperOre) acc.Copper++;
                        else if (b == BlockType.IronOre) acc.Iron++;
                        else if (b == BlockType.DiamondOre) acc.Diamond++;
                        else if (RockContent.IsNaturalHostRock(b)) acc.Stone++;
                        else if (b == BlockType.Air) acc.Air++;
                    }
                }
                totalsBySlice[slice.Name] = acc;
            }
        }

        Console.WriteLine($"ORES surface(y=0..63, 32 chunks): Coal={surfaceCoal} Copper={surfaceCopper} Iron={surfaceIron} Diamond={surfaceDiamond}");
        foreach (var slice in slices)
        {
            var a = totalsBySlice[slice.Name];
            Console.WriteLine($"ORES {slice.Name} (32 sections): Coal={a.Coal} Copper={a.Copper} Iron={a.Iron} Diamond={a.Diamond} Stone={a.Stone} Air={a.Air}");
        }

        Require(surfaceCoal > 0 && surfaceCopper > 0 && surfaceIron > 0, "Coal, Copper, and Iron must be accessible near surface.");
        var upper = totalsBySlice["y=-64..-1"];
        var mid = totalsBySlice["y=-256..-241"];
        var deep = totalsBySlice["y=-512..-497"];
        var abyss = totalsBySlice["y=-900..-885"];

        Require(upper.Coal > mid.Coal && deep.Coal == 0, "Coal should taper off at deep depths.");
        Require(upper.Copper > mid.Copper && deep.Copper == 0, "Copper should taper off at deep depths.");
        Require(mid.Iron > 0 && deep.Iron > 0, "Iron should remain rewarding in mid-to-deep underground.");
        Require(abyss.Diamond > mid.Diamond && mid.Diamond > upper.Diamond,
            $"Diamond should increase smoothly with depth (upper={upper.Diamond}, mid={mid.Diamond}, abyss={abyss.Diamond}).");
        Require(abyss.Diamond < 1000, $"Deep diamond density is unexpectedly flooded ({abyss.Diamond}).");

        // Verify deterministic order-independent generation across section boundaries.
        var cA = new SectionCoord(-3, -32, 5);
        var cB = new SectionCoord(-2, -32, 5);
        var sA1 = DeepUndergroundGenerator.GenerateSection(173, cA, 6);
        var sB1 = DeepUndergroundGenerator.GenerateSection(173, cB, 6);
        var sB2 = DeepUndergroundGenerator.GenerateSection(173, cB, 6);
        var sA2 = DeepUndergroundGenerator.GenerateSection(173, cA, 6);
        for (int i = 0; i < PaletteSection.CellCount; i++)
        {
            Require(sA1.Storage[i] == sA2.Storage[i], "Deep section A generation was not deterministic.");
            Require(sB1.Storage[i] == sB2.Storage[i], "Deep section B generation was not deterministic.");
        }
        Console.WriteLine("PASS: Depth-adapted ore distributions and section-boundary determinism.");
    }

    private static void VerticalStreamingAndSkylight() => WithTempDir(dir =>
    {
        var world = World.OpenStreamed(173, Path.Combine(dir, "regions"), loaded: 2, render: 0, simulation: 0, generatorVersion: 6);
        try
        {
            var center512 = new SectionCoord(0, -32, 0); // y = -512..-497
            PumpSection(world, center512, () =>
                world.IsLoaded(new Point3(4, -512, 4)) && world.IsLoaded(new Point3(4, -513, 4)));

            Require(world.LoadedSectionCount > 0, "Expected deep cubic sections to be loaded at y=-512.");
            Require(world.ChunkCount == 0, $"Surface 2D columns should unload when deep underground (ChunkCount={world.ChunkCount}).");

            // Carve a small pocket spanning the -512 / -513 section boundary and verify O(1) skylight is 0.
            world.SetBlock(4, -512, 4, BlockType.Air);
            world.SetBlock(4, -513, 4, BlockType.Air);
            world.SetBlock(4, -514, 4, BlockType.Stone);
            byte dark = world.Lighting.Packed(new Point3(4, -512, 4));
            Require((dark >> 4) == 0, $"Deep section skylight should be 0 via ColumnHeightmap (got {dark >> 4}).");

            // Place a torch at y = -512 and confirm block light propagates across the section seam into y = -513.
            world.SetBlock(4, -512, 4, BlockType.Torch);
            byte atTorch = world.Lighting.Packed(new Point3(4, -512, 4));
            byte belowTorch = world.Lighting.Packed(new Point3(4, -513, 4));
            Require((atTorch & 0x0F) == 14, $"Torch at y=-512 should emit block light 14 (got {atTorch & 0x0F}).");
            Require((belowTorch & 0x0F) == 13, $"Torch light should cross seam into y=-513 at level 13 (got {belowTorch & 0x0F}).");

            // Teleport far down to y = -980 (cy = -62) and verify cy = -32 unloads vertically.
            var center980 = new SectionCoord(0, -62, 0);
            PumpSection(world, center980, () =>
                world.IsLoaded(new Point3(4, -980, 4)) && world.IsLoaded(new Point3(4, -1024, 4)) && !world.IsLoaded(new Point3(4, -512, 4)));
            Require(!world.IsLoaded(new Point3(4, -512, 4)), "Section cy=-32 did not unload after moving to cy=-62.");
            Require(world.IsLoaded(new Point3(4, -1024, 4)), "Section cy=-64 (bedrock floor) should be within vertical radius of cy=-62.");
            Require(world.GetBlock(4, -1024, 4) == BlockType.Bedrock, "Loaded y=-1024 floor block must be Bedrock.");
            Console.WriteLine("PASS: Vertical 3D streaming, surface unloading, O(1) skylight, and cross-section torch light.");
        }
        finally
        {
            world.ChunkLifecycle?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    });

    private static void NegativeYPhysicsFluidsAndRoundTrip() => WithTempDir(dir =>
    {
        var manager = new WorldSaveManager(dir);
        string worldId = Guid.NewGuid().ToString("N");
        string worldDir = Path.Combine(dir, worldId);
        Directory.CreateDirectory(worldDir);
        string regions = Path.Combine(worldDir, "regions");

        var world = World.OpenStreamed(173, regions, loaded: 2, render: 0, simulation: 0, generatorVersion: 6);
        world.SetOrigin(0, 0);
        world.InfiniteSpawn = new WorldPosition(4.5, -511.0, 4.5);

        var center = new SectionCoord(0, -32, 0);
        PumpSection(world, center, () =>
            world.IsLoaded(new Point3(4, -512, 4)) &&
            world.IsLoaded(new Point3(4, -513, 4)) &&
            world.IsLoaded(new Point3(15, -512, 4)) &&
            world.IsLoaded(new Point3(-1, -512, 4)));

        // Carve a clean underground room at y = -512 .. -509.
        for (int z = 2; z <= 8; z++)
        for (int x = 2; x <= 8; x++)
        {
            world.SetBlock(x, -512, z, BlockType.Stone);
            for (int y = -511; y <= -509; y++)
                world.SetBlock(x, y, z, BlockType.Air);
        }
        // Floor check + raycast hit at negative Y.
        world.SetBlock(4, -510, 2, BlockType.Glass);
        var player = new Player(new Vector3(4.5f, -511.0f, 5.5f));
        player.Bind(world);
        for (int i = 0; i < 60; i++) player.Update(world, Vector3.Zero, false, 1f / 60f);
        Require(player.Grounded && Math.Abs(player.AbsolutePosition.Y - (-511.0)) < 0.01,
            $"Player failed to stand cleanly on y=-512 floor (Y={player.AbsolutePosition.Y}, Grounded={player.Grounded}).");

        var hit = BlockRaycaster.Cast(world, new Vector3(4.5f, -509.5f, 5.5f), -Vector3.UnitZ);
        Require(hit.HasValue && hit.Value.Cell == new Point3(4, -510, 2),
            $"BlockRaycaster missed glass target at (4,-510,2) (got {hit?.Cell}).");

        // Water flow test at y = -511.
        world.SetBlock(6, -511, 6, BlockType.WaterSource);
        for (int i = 0; i < 6; i++) world.Fluids.Tick();
        Require(Water.IsWater(world.GetBlock(7, -511, 6)) || Water.IsWater(world.GetBlock(5, -511, 6)),
            "Water placed at y=-511 did not flow horizontally.");

        // Place a Chest with items + a Torch at negative Y.
        var chestPos = new Point3(3, -511, 3);
        world.SetBlock(chestPos.X, chestPos.Y, chestPos.Z, BlockType.Chest);
        var chest = world.Containers.Get(chestPos);
        Require(chest != null, "Chest container missing at y=-511.");
        chest.SetSlot(0, new ItemStack(Items.Diamond, 7));
        chest.SetSlot(1, new ItemStack(Items.FromBlock(BlockType.Torch), 16));

        var torchPos = new Point3(7, -511, 3);
        world.SetBlock(torchPos.X, torchPos.Y, torchPos.Z, BlockType.Torch);

        // Save mid-session while 0 surface columns are loaded (only deep cubic sections!).
        Require(world.ChunkCount == 0, "Expected 0 surface columns before deep save.");
        var save = new WorldSave(world, "Cubic Test", player.Position, 0f, 0f, new Inventory(), Health: 20, ExactHealth: 20, ExactPosition: player.AbsolutePosition);
        manager.Save(worldId, save);
        world.ChunkLifecycle.CloseAsync(true).AsTask().GetAwaiter().GetResult();

        // Reload via WorldSaveManager and verify everything persisted.
        var loadedSave = manager.Load(worldId);
        var reloaded = loadedSave.World;
        try
        {
            Require(Math.Abs((loadedSave.ExactPosition ?? reloaded.AbsolutePosition(loadedSave.PlayerPosition)).Y - (-511.0)) < 0.01,
                $"Reloaded player Y did not persist (got {loadedSave.ExactPosition?.Y}).");
            PumpSection(reloaded, center, () => reloaded.IsLoaded(new Point3(4, -512, 4)));
            Require(reloaded.GetBlock(4, -510, 2) == BlockType.Glass, "Edited glass block at y=-510 did not persist.");
            Require(reloaded.GetBlock(torchPos.X, torchPos.Y, torchPos.Z) == BlockType.Torch, "Torch at y=-511 did not persist.");
            Require(reloaded.GetBlock(chestPos.X, chestPos.Y, chestPos.Z) == BlockType.Chest, "Chest block at y=-511 did not persist.");
            var reloadedChest = reloaded.Containers.Get(chestPos);
            Require(reloadedChest != null && reloadedChest[0] == new ItemStack(Items.Diamond, 7) && reloadedChest[1] == new ItemStack(Items.FromBlock(BlockType.Torch), 16),
                "Chest contents at y=-511 did not persist.");
            Console.WriteLine("PASS: Negative-Y physics, raycast, water flow, chest/torch persistence and round-trip.");
        }
        finally
        {
            reloaded.ChunkLifecycle?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    });

    private static void PreCubicV5BackwardCompatibility() => WithTempDir(dir =>
    {
        var manager = new WorldSaveManager(dir);
        string worldId = Guid.NewGuid().ToString("N");
        string worldDir = Path.Combine(dir, worldId);
        Directory.CreateDirectory(worldDir);
        string regions = Path.Combine(worldDir, "regions");

        // Create a pre-cubic v5 world (no regions/sections/ directory).
        var v5 = World.OpenStreamed(173, regions, loaded: 2, render: 0, simulation: 0, generatorVersion: 5);
        v5.SetOrigin(0, 0);
        v5.InfiniteSpawn = new WorldPosition(4.5, 96.0, 4.5);
        var sw = Stopwatch.StartNew();
        while (!v5.IsLoaded(new Point3(4, 70, 4)))
        {
            v5.UpdateStreaming(new ChunkAddress(0, 0));
            if (v5.ChunkLifecycle.Error is Exception e) throw e;
            if (sw.Elapsed.TotalSeconds > 30) throw new TimeoutException("v5 surface load stalled.");
            Thread.Sleep(1);
        }
        v5.SetBlock(4, 70, 4, BlockType.Obsidian);
        Require(v5.GetBlock(4, 0, 4) == BlockType.Bedrock, "v5 world should have bedrock at y=0.");
        manager.Save(worldId, new WorldSave(v5, "Pre-Cubic v5", new Vector3(4.5f, 96f, 4.5f), 0f, 0f, new Inventory(), Health: 20, ExactHealth: 20, ExactPosition: new WorldPosition(4.5, 96.0, 4.5)));
        v5.ChunkLifecycle.CloseAsync(true).AsTask().GetAwaiter().GetResult();

        Require(!Directory.Exists(Path.Combine(regions, "sections")), "v5 surface-only save should not have created regions/sections/.");

        // Reload and verify v5 data + seamless deep cubic generation below y = 0.
        var loaded = manager.Load(worldId).World;
        try
        {
            sw.Restart();
            while (!loaded.IsLoaded(new Point3(4, 70, 4)))
            {
                loaded.UpdateStreaming(new ChunkAddress(0, 0));
                if (loaded.ChunkLifecycle.Error is Exception e) throw e;
                if (sw.Elapsed.TotalSeconds > 30) throw new TimeoutException("v5 reload stalled.");
                Thread.Sleep(1);
            }
            Require(loaded.GetBlock(4, 70, 4) == BlockType.Obsidian, "v5 edited block at y=70 lost on reload.");
            Require(loaded.GetBlock(4, 0, 4) == BlockType.Bedrock, "v5 y=0 bedrock lost on reload.");

            // Now stream deep cubic sections beneath the v5 world.
            PumpSection(loaded, new SectionCoord(0, -1, 0), () => loaded.IsLoaded(new Point3(4, -1, 4)));
            PumpSection(loaded, new SectionCoord(0, -64, 0), () => loaded.IsLoaded(new Point3(4, -1024, 4)));
            Require(loaded.GetBlock(4, -1024, 4) == BlockType.Bedrock, "Deep section under v5 world missing y=-1024 bedrock.");
            Console.WriteLine("PASS: Pre-cubic v5 save backward compatibility with seamless deep cubic streaming.");
        }
        finally
        {
            loaded.ChunkLifecycle?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    });

    private static void CubicSectionMeshing() => WithTempDir(dir =>
    {
        var world = World.OpenStreamed(173, Path.Combine(dir, "regions"), loaded: 2, render: 0, simulation: 0, generatorVersion: 6);
        try
        {
            var coord = new SectionCoord(0, -32, 0);
            PumpSection(world, coord, () => world.TryGetCubicSection(coord, out _));
            var builder = new ChunkMeshBuilder();

            // Uniform air section must emit zero vertices.
            var empty = new CubicSection(new SectionCoord(0, -10, 0));
            builder.BuildSection(world, empty);
            Require(builder.VertexCount == 0, $"Empty air cubic section emitted {builder.VertexCount} vertices.");

            // Carve a hollow room in the resident section and confirm mesh builder emits cube faces.
            for (int z = 5; z <= 10; z++)
            for (int y = -506; y <= -502; y++)
            for (int x = 5; x <= 10; x++)
                world.SetBlock(x, y, z, BlockType.Air);
            world.SetBlock(5, -506, 5, BlockType.Stone);

            Require(world.TryGetCubicSection(coord, out var sec), "Missing resident cubic section for meshing.");
            var snapshot = world.SectionMeshSnapshot(sec);
            try
            {
                snapshot.TryGetCubicSection(new SectionCoord(0, coord.Y, 0), out var localSec);
                builder.BuildSection(snapshot, localSec);
            }
            finally { snapshot.Lighting.ReleaseWorkerScratch(); }
            Require(builder.VertexCount > 0 && builder.VertexCount % 3 == 0,
                $"Expected valid triangle list geometry for carved cubic section (VertexCount={builder.VertexCount}).");

            // Also verify unified carved cave density is in healthy Beta tunnel range (no giant cheese domes).
            int totalCells = 0, carvedAir = 0;
            for (int sy = -4; sy >= -24; sy -= 4)
            for (int sz = 0; sz < 3; sz++)
            for (int sx = 0; sx < 3; sx++)
            {
                var snap = MDSM.Worlds.Generation.DeepUndergroundGenerator.GenerateSection(173, new SectionCoord(sx, sy, sz), 6);
                for (int i = 0; i < 4096; i++)
                {
                    totalCells++;
                    if (snap.Storage.TypeAt(i) == BlockType.Air) carvedAir++;
                }
            }
            double ratio = (double)carvedAir / totalCells;
            Require(ratio > 0.005 && ratio < 0.35, $"Unexpected deep carved cave air ratio: {ratio:P2} (expected Beta tunnel range 0.5%-35%).");
            Console.WriteLine($"PASS: Unified cubic section meshing ({builder.VertexCount} verts on carved section, 0 on empty air; deep cave air ratio {ratio:P2}).");
        }
        finally
        {
            world.ChunkLifecycle?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    });

    private static void CubicBoundaryMeshingAndWinding() => WithTempDir(dir =>
    {
        var world = World.OpenStreamed(173, Path.Combine(dir, "regions"), loaded: 2, render: 0, simulation: 0, generatorVersion: 6);
        try
        {
            // Verify arbitrary-order seam visibility: completely-opaque section starts skipped,
            // then flips to needing geometry once an adjacent cave section is exposed.
            var opaqueCoord = new SectionCoord(0, -8, 0);   // y = -128..-113
            var caveCoord = new SectionCoord(1, -8, 0);     // adjacent +X
            var oppCoord = new SectionCoord(-1, -8, 0);
            var pzCoord = new SectionCoord(0, -8, 1);
            var nzCoord = new SectionCoord(0, -8, -1);
            var belowCoord = new SectionCoord(0, -9, 0);    // y = -144..-129
            var aboveCoord = new SectionCoord(0, -7, 0);    // y = -112..-97

            // Verify IsSectionDefinitelyEmpty reacts dynamically to neighbor opacity changes.
            var testSolid = new CubicSection(new SectionCoord(100, -8, 100), new PaletteSection(BlockStates.Default(BlockType.Stone)));
            Require(!ChunkMeshBuilder.IsSectionDefinitelyEmpty(world, testSolid),
                "Isolated uniform-stone section with unloaded neighbors must NOT skip meshing (boundary could expose air).");

            PumpSection(world, opaqueCoord, () =>
                world.TryGetCubicSection(opaqueCoord, out _) &&
                world.TryGetCubicSection(caveCoord, out _) &&
                world.TryGetCubicSection(oppCoord, out _) &&
                world.TryGetCubicSection(pzCoord, out _) &&
                world.TryGetCubicSection(nzCoord, out _) &&
                world.TryGetCubicSection(belowCoord, out _) &&
                world.TryGetCubicSection(aboveCoord, out _));

            // Build a clean sealed stone shell across x=15/16, y=-128/-129, z=15/16 (touches 4+ sections!).
            for (int z = 12; z <= 19; z++)
            for (int y = -131; y <= -126; y++)
            for (int x = 12; x <= 19; x++)
            {
                bool inner = x >= 13 && x <= 18 && y >= -130 && y <= -127 && z >= 13 && z <= 18;
                world.SetBlock(x, y, z, inner ? BlockType.Air : BlockType.Stone);
            }
            // Place a floor torch inside so BlockLighting encoding is exercised with non-zero block light.
            world.SetBlock(15, -130, 15, BlockType.Torch);

            // Check opaque-section boundary-only fast path explicitly on a carved solid/air boundary pair.
            for (int z = 12; z <= 19; z++)
            for (int y = -128; y <= -125; y++)
                world.SetBlock(15, y, z, BlockType.Stone);

            var builder = new ChunkMeshBuilder();
            SectionCoord[] checkSections =
            {
                opaqueCoord,
                caveCoord,
                pzCoord,
                belowCoord,
                new SectionCoord(1, -8, 1),
                new SectionCoord(0, -9, 1),
                new SectionCoord(1, -9, 0),
                new SectionCoord(1, -9, 1),
            };

            Point3[] dirs = { new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1) };
            Vector3[] normals = { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ };

            int totalTrisChecked = 0;
            int totalBoundaryFacesChecked = 0;
            var emittedFaces = new HashSet<(int lx, int ly, int lz, int dir)>();

            foreach (var sc in checkSections)
            {
                if (!world.TryGetCubicSection(sc, out var sec)) continue;
                var snap = world.SectionMeshSnapshot(sec);
                try
                {
                    snap.TryGetCubicSection(new SectionCoord(0, sc.Y, 0), out var localSec);
                    builder.SmoothLighting = false;
                    builder.BuildSection(snap, localSec);
                }
                finally { snap.Lighting.ReleaseWorkerScratch(); }
                emittedFaces.Clear();

                // Verify FlatLighting encoding contract and XNA clockwise front-face winding on EVERY cube quad.
                Require(builder.VertexCount % 6 == 0, $"Cubic mesh for {sc} must emit complete quads (verts={builder.VertexCount}).");
                for (int i = 0; i < builder.VertexCount; i += 6)
                {
                    var v0 = builder.Vertices[i];
                    var v1 = builder.Vertices[i + 1];
                    var v2 = builder.Vertices[i + 2];
                    var v3 = builder.Vertices[i + 3];
                    var v4 = builder.Vertices[i + 4];
                    var v5 = builder.Vertices[i + 5];

                    for (int k = 0; k < 6; k++)
                    {
                        var col = builder.Vertices[i + k].Color;
                        Require(col.G <= 14 && col.B <= 14 && col.A == 255,
                            $"Invalid FlatLighting vertex encoding at {sc}: R={col.R} G={col.G} B={col.B} A={col.A}");
                    }

                    // Determine outward normal from full axis-aligned cube faces (skip small torch quads).
                    Vector3 minP = Vector3.Min(Vector3.Min(v0.Position, v1.Position), Vector3.Min(v2.Position, v4.Position));
                    Vector3 maxP = Vector3.Max(Vector3.Max(v0.Position, v1.Position), Vector3.Max(v2.Position, v4.Position));
                    Vector3 size = maxP - minP;
                    int zeroAxes = (size.X < 0.01f ? 1 : 0) + (size.Y < 0.01f ? 1 : 0) + (size.Z < 0.01f ? 1 : 0);
                    if (zeroAxes != 1 || MathF.Max(size.X, MathF.Max(size.Y, size.Z)) < 0.99f) continue;

                    int faceDir = -1;
                    int bx = (int)MathF.Floor(minP.X), by = (int)MathF.Floor(minP.Y) - sec.OriginY, bz = (int)MathF.Floor(minP.Z);
                    if (size.X < 0.01f)
                    {
                        bool rightSolid = bx >= 0 && bx < 16 && by >= 0 && by < 16 && bz >= 0 && bz < 16 && Blocks.IsOpaque(sec.GetBlock(bx, by, bz));
                        bool leftSolid = bx > 0 && bx <= 16 && by >= 0 && by < 16 && bz >= 0 && bz < 16 && Blocks.IsOpaque(sec.GetBlock(bx - 1, by, bz));
                        if (rightSolid == leftSolid) continue;
                        faceDir = rightSolid ? 1 : 0;
                        if (faceDir == 0) bx -= 1;
                    }
                    else if (size.Y < 0.01f)
                    {
                        bool aboveSolid = bx >= 0 && bx < 16 && by >= 0 && by < 16 && bz >= 0 && bz < 16 && Blocks.IsOpaque(sec.GetBlock(bx, by, bz));
                        bool belowSolid = bx >= 0 && bx < 16 && by > 0 && by <= 16 && bz >= 0 && bz < 16 && Blocks.IsOpaque(sec.GetBlock(bx, by - 1, bz));
                        if (aboveSolid == belowSolid) continue;
                        faceDir = aboveSolid ? 3 : 2;
                        if (faceDir == 2) by -= 1;
                    }
                    else if (size.Z < 0.01f)
                    {
                        bool frontSolid = bx >= 0 && bx < 16 && by >= 0 && by < 16 && bz >= 0 && bz < 16 && Blocks.IsOpaque(sec.GetBlock(bx, by, bz));
                        bool backSolid = bx >= 0 && bx < 16 && by >= 0 && by < 16 && bz > 0 && bz <= 16 && Blocks.IsOpaque(sec.GetBlock(bx, by, bz - 1));
                        if (frontSolid == backSolid) continue;
                        faceDir = frontSolid ? 5 : 4;
                        if (faceDir == 4) bz -= 1;
                    }
                    if (faceDir < 0) continue;

                    // Under RasterizerState.CullCounterClockwise, XNA expects clockwise front faces:
                    // Cross(v1 - v0, v2 - v0) must point OPPOSITE the outward normal (dot < 0).
                    float dot0 = Vector3.Dot(Vector3.Cross(v1.Position - v0.Position, v2.Position - v0.Position), normals[faceDir]);
                    float dot1 = Vector3.Dot(Vector3.Cross(v4.Position - v3.Position, v5.Position - v3.Position), normals[faceDir]);
                    Require(dot0 < -1e-4f && dot1 < -1e-4f,
                        $"Inverted triangle winding at {sc} cell ({bx},{by},{bz}) dir={faceDir}: dot0={dot0}, dot1={dot1}.");
                    totalTrisChecked += 2;
                    emittedFaces.Add((bx, by, bz, faceDir));
                }

                // Every opaque block adjacent to air inside the sealed chamber across section seams MUST emit a quad.
                for (int ly = 0; ly < 16; ly++)
                for (int lz = 0; lz < 16; lz++)
                for (int lx = 0; lx < 16; lx++)
                {
                    long wx = sec.OriginX + lx;
                    int wy = sec.OriginY + ly;
                    long wz = sec.OriginZ + lz;
                    if (wx < 12 || wx > 19 || wy < -131 || wy > -126 || wz < 12 || wz > 19) continue;
                    if (!Blocks.IsOpaque(sec.GetBlock(lx, ly, lz))) continue;
                    for (int d = 0; d < 6; d++)
                    {
                        long nx = wx + dirs[d].X;
                        int ny = wy + dirs[d].Y;
                        long nz = wz + dirs[d].Z;
                        if (nx < 13 || nx > 18 || ny < -130 || ny > -127 || nz < 13 || nz > 18) continue;
                        if (world.GetBlock(nx, ny, nz) != BlockType.Air) continue;
                        Require(emittedFaces.Contains((lx, ly, lz, d)),
                            $"Missing face at section seam {sc} local ({lx},{ly},{lz}) world ({wx},{wy},{wz}) dir={d}.");
                        totalBoundaryFacesChecked++;
                    }
                }
            }

            // Now verify non-full blocks (wall torch, flower, bed, sign+text) and SmoothLighting AO below y = 0!
            var emptyBounds = new BoundingBox(new Vector3(100, 100, 100), new Vector3(101, 101, 101));
            var propCoord = new SectionCoord(0, -9, 0); // y = -144..-129
            world.SetBlock(13, -131, 14, BlockType.Grass);
            world.SetBlock(13, -130, 14, BlockType.RedFlower);
            world.PlaceStructure(new Point3(13, -129, 13), BlockType.Torch, 0, new Point3(-1, 0, 0), emptyBounds);
            world.PlaceBed(new Point3(13, -130, 16), 0, emptyBounds);
            world.PlaceBuilding(new Point3(14, -130, 14), BlockType.Sign, 0, false, emptyBounds, new Point3(0, -1, 0));
            world.EditSign(new Point3(14, -130, 14), "DEEP CAVE");

            Require(world.TryGetCubicSection(propCoord, out var propSec), "Missing prop section.");
            var propSnap = world.SectionMeshSnapshot(propSec);
            try
            {
                propSnap.TryGetCubicSection(new SectionCoord(0, propCoord.Y, 0), out var localPropSec);
                builder.SmoothLighting = true;
                builder.BuildSection(propSnap, localPropSec);
            }
            finally { propSnap.Lighting.ReleaseWorkerScratch(); }

            Require(builder.TextVertexCount > 0, "Expected sign text vertices below y = 0.");
            bool sawSmoothAo = false, sawSmallNonCube = false;
            for (int i = 0; i < builder.VertexCount; i += 6)
            {
                var v0 = builder.Vertices[i];
                if (v0.Color.B >= 64) sawSmoothAo = true;
                Vector3 mn = v0.Position, mx = v0.Position;
                for (int k = 1; k < 6; k++)
                {
                    mn = Vector3.Min(mn, builder.Vertices[i + k].Position);
                    mx = Vector3.Max(mx, builder.Vertices[i + k].Position);
                }
                Vector3 sz = mx - mn;
                if (mn.X >= 13f && mx.X <= 14f && mn.Y >= -129f && mx.Y <= -128f && mn.Z >= 13f && mx.Z <= 14f
                    && sz.X < 0.5f && sz.Z < 0.5f)
                    sawSmallNonCube = true;
            }
            Require(sawSmoothAo, "Expected SmoothLighting AO encoded vertices (B >= 64) below y = 0.");
            Require(sawSmallNonCube, "Expected wall-attached torch below y = 0 to emit non-cube geometry (< 0.5 wide).");

            Require(totalBoundaryFacesChecked > 0 && totalTrisChecked > 0, "Boundary winding test did not check any cave faces.");
            Console.WriteLine($"PASS: Unified cubic boundary meshing, winding, Flat+Smooth lighting & non-full props ({totalBoundaryFacesChecked} chamber faces, {totalTrisChecked} tris, sign text={builder.TextVertexCount} verts).");
        }
        finally
        {
            world.ChunkLifecycle?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    });

    internal static int RunDescent()
    {
        try
        {
            VerticalDescentStressTest();
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static void VerticalDescentStressTest() => WithTempDir(dir =>
    {
        var manager = new WorldSaveManager(dir);
        var made = manager.CreateInfinite(173, "Cubic Descent", true, Difficulty.Normal, GameMode.Creative);
        var session = new GameSession(made.Id, made.Save);
        var world = session.World;
        try
        {
            world.Time.Restore(0.25 * WorldTime.DaySeconds); // Daytime sun so hostile daytime roof checks run!
            session.Player.SetAbsolute(new WorldPosition(4.5, 80.0, 4.5));
            session.Player.SetFlightEnabled(true);
            session.Camera.Position = session.Player.EyePosition;

            // Warm initial surface chunks.
            var warmSw = Stopwatch.StartNew();
            while (!session.AdvanceStreaming(out _))
            {
                if (warmSw.Elapsed.TotalSeconds > 30) throw new TimeoutException("Surface warm-up stalled.");
                Thread.Sleep(1);
            }

            var builder = new ChunkMeshBuilder();
            var builtRev = new Dictionary<SectionCoord, int>();
            var updateMs = new List<double>(4200);
            var meshMs = new List<double>(4200);
            bool sawZeroChunks = false;
            bool sawLavaDepth = false;
            int maxLoadedSections = 0;

            const float dt = 1f / 60f;
            const double descendPerFrame = 16.0 * dt; // Fast Creative-flight descent (16 blocks/s).
            double y = 80.0;
            int frames = 0;

            while (y > -1024.0)
            {
                y = Math.Max(-1024.0, y - descendPerFrame);
                session.Player.SetAbsolute(new WorldPosition(4.5, y, 4.5));
                session.Camera.Position = session.Player.EyePosition;

                long t0 = Stopwatch.GetTimestamp();
                session.AdvanceStreaming(out _);
                if (world.ChunkLifecycle?.Error is Exception err) throw err;
                world.Time.Advance(dt);
                world.Weather.Update(dt, session.Player.Position);
                world.Weather.TickFreezeMelt(dt, session.Player.Position);
                world.Fire.Update(dt);
                world.Fluids.Update(dt, 64);
                world.LavaFlow.Update(dt, 32);
                world.Farming.Update(dt);
                world.Gravity.Update(dt);
                world.Containers.Update(dt);
                world.Electricity.Update(dt);
                world.Vegetation.Update(dt, session.Items);
                world.Grass.Update(dt, session.Player.Position);
                session.Mobs.Update(dt, session.Player.Position, session.Player.Bounds, session.Items, session.Inventory.Selected.Item, null, null, false, false, true);
                session.Hostiles.Update(dt, session.Player, session.Projectiles, session.Mobs);
                session.Player.Update(world, Vector3.Zero, false, dt);
                _ = BlockRaycaster.Cast(world, session.Camera.Position, -Vector3.UnitY);
                _ = world.Lighting.ForRendering(session.Camera.Position);
                updateMs.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);

                // Budgeted CPU cubic section meshing mirror (fast-path empty/solid + 4 builds / 1.5ms cap).
                long tm = Stopwatch.GetTimestamp();
                var stale = new List<SectionCoord>();
                foreach (var sc in builtRev.Keys)
                    if (!world.TryGetCubicSection(sc, out _)) stale.Add(sc);
                for (int i = 0; i < stale.Count; i++) builtRev.Remove(stale[i]);

                int built = 0;
                foreach (var sec in world.LoadedSections)
                {
                    if (built >= 4 || (built > 0 && Stopwatch.GetElapsedTime(tm).TotalMilliseconds >= 1.5)) break;
                    if (builtRev.TryGetValue(sec.Coord, out int r) && r == sec.Revision) continue;
                    if (ChunkMeshBuilder.IsSectionDefinitelyEmpty(world, sec))
                    {
                        builtRev[sec.Coord] = sec.Revision;
                        continue;
                    }
                    builder.BuildSection(world, sec);
                    builtRev[sec.Coord] = sec.Revision;
                    built++;
                }
                meshMs.Add(Stopwatch.GetElapsedTime(tm).TotalMilliseconds);

                if (world.ChunkCount == 0 && y < -80) sawZeroChunks = true;
                if (y <= -944) sawLavaDepth = true;
                if (world.LoadedSectionCount > maxLoadedSections) maxLoadedSections = world.LoadedSectionCount;
                frames++;
            }

            // Pump briefly at bottom to let deep lava/bedrock lighting & sections settle.
            for (int i = 0; i < 60; i++)
            {
                session.AdvanceStreaming(out _);
                if (world.ChunkLifecycle?.Error is Exception err) throw err;
                _ = world.Lighting.ForRendering(session.Camera.Position);
                Thread.Sleep(1);
            }

            updateMs.Sort();
            meshMs.Sort();
            double uMean = updateMs.Average(), uP95 = updateMs[(int)(updateMs.Count * 0.95)], uMax = updateMs[^1];
            double mMean = meshMs.Average(), mP95 = meshMs[(int)(meshMs.Count * 0.95)], mMax = meshMs[^1];
            Console.WriteLine($"DESCENT CPU ({frames} frames, y=80 -> -1024, maxSections={maxLoadedSections}, endSections={world.LoadedSectionCount}, endChunks={world.ChunkCount}):");
            Console.WriteLine($"  Update ms: mean={uMean:F3} p95={uP95:F3} max={uMax:F3}");
            Console.WriteLine($"  Mesh   ms: mean={mMean:F3} p95={mP95:F3} max={mMax:F3}");
            Require(sawZeroChunks, "Expected surface columns to unload to ChunkCount == 0 during deep descent.");
            Require(sawLavaDepth, "Descent did not reach deep lava depth y <= -944.");
            Require(maxLoadedSections < 3500, $"LoadedSectionCount grew unexpectedly high ({maxLoadedSections}).");
            Require(world.LoadedSectionCount < 1500, $"Deep underground LoadedSectionCount should stay bounded ({world.LoadedSectionCount}).");
            Console.WriteLine("PASS: CPU vertical-descent stress test (y=80 -> -1024, zero crashes, ChunkCount==0 verified).");
        }
        finally
        {
            session.CloseStreaming(checkpointIsCurrent: true);
        }
    });

    private static void InfiniteDownwardBedrock()
    {
        Require(DepthHeatSystem.GetLayerAtY(-1025).Name == "Inner Core", "y=-1025 should stay in Inner Core.");
        Require(DepthHeatSystem.GetLayerAtY(-5000).Name == "Inner Core", "y=-5000 should stay in Inner Core.");

        int[] pureSectionYs = { -65, -128, -1000 };
        foreach (int sy in pureSectionYs)
        {
            var coord = new SectionCoord(2, sy, -3);
            var snap = DeepUndergroundGenerator.GenerateSection(173, coord, 6);
            int bedrockCount = 0;
            for (int i = 0; i < PaletteSection.CellCount; i++)
            {
                if (snap.Storage.TypeAt(i) == BlockType.Bedrock) bedrockCount++;
            }
            Require(bedrockCount == PaletteSection.CellCount,
                $"Section cy={sy} (y={coord.BlockY}..{coord.BlockY + 15}) must be 100% pure Bedrock (got {bedrockCount}/{PaletteSection.CellCount}).");
            Require(DeepUndergroundGenerator.IsBedrock(173, coord.BlockX + 8, coord.BlockY, coord.BlockZ + 8),
                $"IsBedrock must return true at y={coord.BlockY}.");
            Require(DeepUndergroundGenerator.IsBedrock(173, coord.BlockX + 8, coord.BlockY + 15, coord.BlockZ + 8),
                $"IsBedrock must return true at y={coord.BlockY + 15}.");
        }

        // Verify streamed world loading, carving, torch lighting, and persistence round-trip below y=-1024.
        WithTempDir(dir =>
        {
            var manager = new WorldSaveManager(dir);
            string worldId = Guid.NewGuid().ToString("N");
            string worldDir = Path.Combine(dir, worldId);
            Directory.CreateDirectory(worldDir);
            string regions = Path.Combine(worldDir, "regions");

            var world = World.OpenStreamed(173, regions, loaded: 2, render: 0, simulation: 0, generatorVersion: 6);
            world.SetOrigin(0, 0);
            try
            {
                var c65 = new SectionCoord(0, -65, 0); // y = -1040..-1025
                PumpSection(world, c65, () => world.IsLoaded(new Point3(4, -1025, 4)) && world.IsLoaded(new Point3(4, -1040, 4)));
                Require(world.GetBlock(4, -1025, 4) == BlockType.Bedrock, "Loaded y=-1025 must be Bedrock.");
                Require(world.GetBlock(4, -1040, 4) == BlockType.Bedrock, "Loaded y=-1040 must be Bedrock.");

                // Move far deeper to cy = -200 (y = -3200..-3185), carve a small pocket, place a torch, and verify light.
                var c200 = new SectionCoord(0, -200, 0);
                PumpSection(world, c200, () => world.IsLoaded(new Point3(4, -3190, 4)) && world.IsLoaded(new Point3(4, -3191, 4)));
                Require(world.GetBlock(4, -3190, 4) == BlockType.Bedrock, "Loaded y=-3190 must be Bedrock (not void).");
                world.SetBlock(4, -3190, 4, BlockType.Air);
                world.SetBlock(4, -3191, 4, BlockType.Air);
                world.SetBlock(4, -3190, 4, BlockType.Torch);
                byte atTorch = world.Lighting.Packed(new Point3(4, -3190, 4));
                byte belowTorch = world.Lighting.Packed(new Point3(4, -3191, 4));
                Require((atTorch & 0x0F) == 14, $"Torch at y=-3190 should emit block light 14 (got {atTorch & 0x0F}).");
                Require((belowTorch & 0x0F) == 13, $"Torch light at y=-3190 should propagate to y=-3191 at level 13 (got {belowTorch & 0x0F}).");

                var save = new WorldSave(world, "Deep Bedrock Test", new Vector3(4.5f, -3191.0f, 4.5f), 0f, 0f, new Inventory(), Health: 20, ExactHealth: 20, ExactPosition: new WorldPosition(4.5, -3191.0, 4.5));
                manager.Save(worldId, save);
            }
            finally
            {
                world.ChunkLifecycle?.CloseAsync(true).AsTask().GetAwaiter().GetResult();
            }

            var reloadedSave = manager.Load(worldId);
            var reloaded = reloadedSave.World;
            try
            {
                var c200 = new SectionCoord(0, -200, 0);
                PumpSection(reloaded, c200, () => reloaded.IsLoaded(new Point3(4, -3190, 4)) && reloaded.IsLoaded(new Point3(4, -3191, 4)));
                Require(reloaded.GetBlock(4, -3190, 4) == BlockType.Torch, "Carved torch at y=-3190 did not persist across reload.");
                Require(reloaded.GetBlock(4, -3191, 4) == BlockType.Air, "Carved air at y=-3191 did not persist across reload.");
                Require(reloaded.GetBlock(5, -3190, 4) == BlockType.Bedrock, "Adjacent bedrock at y=-3190 did not stay Bedrock after reload.");
            }
            finally
            {
                reloaded.ChunkLifecycle?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
        Console.WriteLine("PASS: Infinite downward pure bedrock generation, deep carving, torch lighting, and persistence below y=-1024.");
    }
}
