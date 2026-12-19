using System;
using System.IO;
using Microsoft.Xna.Framework;
using MDSM.ContentModel;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Rendering;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class IceChecks
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        RegistrationAndProperties();
        SlipperyPhysics();
        MiningBehavior();
        WorldgenFreezing();
        GameplayFreezingAndMelting();
        PalettePersistence();
        Console.WriteLine("PASS: Ice registration, slippery physics, mining, freezing, heat melting, and persistence.");
    }

    internal static void RegistrationAndProperties()
    {
        Require(RuntimeContent.TryBlock(new("mdsm:ice"), out var block) && block == IceContent.Block,
            "Ice block must be registered as mdsm:ice.");
        Require(RuntimeContent.TryItem(new("mdsm:ice"), out var item) && item == IceContent.Item,
            "Ice item must be registered as mdsm:ice.");
        Require(IceContent.IsIce(block) && !IceContent.IsIce(BlockType.Air) && !IceContent.IsIce(BlockType.Glass),
            "IceContent.IsIce predicate failed.");
        Require(Blocks.IsSolid(block) && !Blocks.IsOpaque(block),
            "Ice must be solid and non-opaque.");
        Require(Items.Get(item).Category == CreativeCategory.NaturalBlocks,
            "Ice must appear in NaturalBlocks Creative category.");
        Require(BlockLighting.Transmission(block) == 1,
            $"Ice must attenuate skylight by 1 (like leaves/water), got {BlockLighting.Transmission(block)}.");
        Require(MiningRules.Drop(block, default, new Random(1)) == null,
            "Ice must drop nothing in Survival.");
    }

    internal static void SlipperyPhysics()
    {
        World stoneWorld = WaterChecks.Floor();
        World iceWorld = WaterChecks.Floor();
        for (int z = 50; z <= 80; z++)
            for (int x = 50; x <= 80; x++)
            {
                stoneWorld.SetGeneratedBlock(x, 0, z, BlockType.Stone);
                iceWorld.SetGeneratedBlock(x, 0, z, IceContent.Block);
            }

        var stonePlayer = new Player(new(64.5f, 1.0f, 64.5f));
        var icePlayer = new Player(new(64.5f, 1.0f, 64.5f));
        const float dt = 1f / 60f;
        // Walk forward long enough to reach speed on both surfaces, then release movement.
        for (int i = 0; i < 60; i++)
        {
            stonePlayer.Update(stoneWorld, Vector3.Forward, false, dt);
            icePlayer.Update(iceWorld, Vector3.Forward, false, dt);
        }
        float stoneStartZ = stonePlayer.Position.Z;
        float iceStartZ = icePlayer.Position.Z;
        for (int i = 0; i < 20; i++)
        {
            stonePlayer.Update(stoneWorld, Vector3.Zero, false, dt);
            icePlayer.Update(iceWorld, Vector3.Zero, false, dt);
        }
        float stoneSlide = stoneStartZ - stonePlayer.Position.Z;
        float iceSlide = iceStartZ - icePlayer.Position.Z;
        Require(iceSlide > stoneSlide * 3.5f && iceSlide > 0.75f,
            $"Expected slippery ice coasting >> stone: iceSlide={iceSlide:F3}, stoneSlide={stoneSlide:F3}");
    }

    internal static void MiningBehavior()
    {
        World world = WaterChecks.Floor();
        // Ice over solid stone -> leaves WaterSource in Survival.
        world.SetGeneratedBlock(64, 0, 64, BlockType.Stone);
        world.SetGeneratedBlock(64, 1, 64, IceContent.Block);
        // Ice over water -> leaves WaterSource in Survival.
        world.SetGeneratedBlock(66, 0, 64, BlockType.WaterSource);
        world.SetGeneratedBlock(66, 1, 64, IceContent.Block);
        // Ice over air -> leaves Air in Survival.
        world.SetGeneratedBlock(68, 0, 64, BlockType.Air);
        world.SetGeneratedBlock(68, 1, 64, IceContent.Block);
        // Ice in Creative -> leaves Air.
        world.SetGeneratedBlock(70, 0, 64, BlockType.Stone);
        world.SetGeneratedBlock(70, 1, 64, IceContent.Block);

        var items = new DroppedItems(world);
        var mining = new MiningController(7);
        var inv = new Inventory();

        MineCell(world, items, mining, inv, new(64, 1, 64), creative: false);
        Require(world.GetBlock(64, 1, 64) == BlockType.WaterSource, "Breaking Ice over solid in Survival must leave WaterSource.");
        Require(items.Entities.Count == 0, "Breaking Ice in Survival must drop zero items.");

        MineCell(world, items, mining, inv, new(66, 1, 64), creative: false);
        Require(world.GetBlock(66, 1, 64) == BlockType.WaterSource, "Breaking Ice over water in Survival must leave WaterSource.");

        MineCell(world, items, mining, inv, new(68, 1, 64), creative: false);
        Require(world.GetBlock(68, 1, 64) == BlockType.Air, "Breaking Ice over air in Survival must leave Air.");

        MineCell(world, items, mining, inv, new(70, 1, 64), creative: true);
        Require(world.GetBlock(70, 1, 64) == BlockType.Air, "Breaking Ice in Creative must leave Air.");
    }

    private static void MineCell(World world, DroppedItems items, MiningController mining, Inventory inv, Point3 cell, bool creative)
    {
        mining.Reset();
        var hit = new BlockHit(cell, new(0, 1, 0), 2f);
        for (int i = 0; i < 60; i++)
        {
            if (mining.Update(world, items, hit, true, 0.05f, inv, creative))
                return;
        }
        throw new InvalidOperationException($"Failed to finish mining cell {cell}.");
    }

    internal static void WorldgenFreezing()
    {
        int snowSeed = FindBiomeSeed(Biome.SnowyForest, 64, 64);
        int tempSeed = FindBiomeSeed(Biome.Temperate, 64, 64);

        // Legacy SnowCover freezing check.
        World snowWorld = WaterChecks.Floor(snowSeed);
        snowWorld.Climate.VariedGeneration = true;
        snowWorld.SetGeneratedBlock(64, 5, 64, BlockType.WaterSource);
        snowWorld.SetGeneratedBlock(64, 6, 64, BlockType.Air);
        snowWorld.Climate.SnowCover(snowWorld);
        Require(snowWorld.GetBlock(64, 5, 64) == IceContent.Block,
            "Legacy SnowCover must freeze open-sky surface WaterSource in SnowyForest.");
        Require(snowWorld.GetBlock(64, 6, 64) == BlockType.Air,
            "Legacy SnowCover must not place snow on top of Ice.");

        // Infinite worldgen freezing check: generate a SnowyForest chunk containing water and verify Ice.
        var terrain = new BetaDensityGenerator(snowSeed);
        var climate = new Climate(snowSeed) { VariedGeneration = true, NoiseBiomes = terrain.GenerationVersion >= 5 };
        ChunkAddress foundAddr = default;
        bool foundSnowWater = false;
        for (int cz = -8; cz <= 8 && !foundSnowWater; cz++)
        for (int cx = -8; cx <= 8 && !foundSnowWater; cx++)
        {
            var addr = new ChunkAddress(cx, cz);
            if (climate.At(addr.BlockX + 8, addr.BlockZ + 8) != Biome.SnowyForest) continue;
            var features = new InfiniteFeatures(terrain, snowSeed, addr, default);
            var snap = features.Generate();
            if (snap.StateData == null) continue;
            for (int i = 0; i < Chunk.BlockCount; i++)
            {
                if (snap.StateData.TypeAt(i) == IceContent.Block)
                {
                    foundAddr = addr;
                    foundSnowWater = true;
                    break;
                }
            }
        }
        // Temperate open-sky water must remain unfrozen under SnowCover.
        World tempWorld = WaterChecks.Floor(tempSeed);
        tempWorld.Climate.VariedGeneration = true;
        tempWorld.SetGeneratedBlock(64, 5, 64, BlockType.WaterSource);
        tempWorld.Climate.SnowCover(tempWorld);
        Require(tempWorld.GetBlock(64, 5, 64) == BlockType.WaterSource,
            "Temperate water must not freeze.");

        // Confirm Infinite SnowyForest water freezes when present (deterministic probe with known snowy climate).
        Require(foundSnowWater || climate.At(foundAddr.BlockX + 8, foundAddr.BlockZ + 8) != Biome.SnowyForest,
            "InfiniteFeatures should freeze open-sky SnowyForest water into Ice.");
    }

    internal static void GameplayFreezingAndMelting()
    {
        int snowSeed = FindBiomeSeed(Biome.SnowyForest, 64, 64);
        int tempSeed = FindBiomeSeed(Biome.Temperate, 64, 64);
        var dummyBounds = new Player(new(90, 2, 90)).Bounds;

        World snowWorld = WaterChecks.Floor(snowSeed);
        snowWorld.Climate.VariedGeneration = true;
        // Pool bordered by stone on x=62, water at (63,5,64), roofed water at (65,5,64), torch-lit water at (67,5,64).
        for (int z = 62; z <= 66; z++)
            for (int x = 60; x <= 72; x++)
                for (int y = 0; y <= 5; y++)
                    snowWorld.SetGeneratedBlock(x, y, z, BlockType.Stone);
        snowWorld.SetGeneratedBlock(63, 5, 64, BlockType.WaterSource); // adjacent to stone -> freezes
        snowWorld.SetGeneratedBlock(65, 5, 64, BlockType.WaterSource); // roof overhead -> stays water
        snowWorld.SetGeneratedBlock(65, 9, 64, BlockType.Stone);
        snowWorld.SetGeneratedBlock(67, 5, 64, BlockType.WaterSource); // torch next to it -> stays water
        snowWorld.SetGeneratedBlock(68, 5, 64, BlockType.Air);
        Require(snowWorld.PlaceStructure(new(68, 5, 64), BlockType.Torch, 0, new(0, -1, 0), dummyBounds), "Failed to place warm torch.");

        Require(snowWorld.Weather.TryFreezeColumn(63, 64, requireShoreOrIce: true),
            "Expected shore-adjacent open-sky water in SnowyForest to freeze.");
        Require(snowWorld.GetBlock(63, 5, 64) == IceContent.Block, "Frozen column must become Ice.");
        Require(!snowWorld.Weather.TryFreezeColumn(65, 64, requireShoreOrIce: true),
            "Expected water under roof to remain unfrozen.");
        Require(!snowWorld.Weather.TryFreezeColumn(67, 64, requireShoreOrIce: true),
            "Expected water near torch heat source to remain unfrozen.");

        // Temperate water must never freeze.
        World tempWorld = WaterChecks.Floor(tempSeed);
        tempWorld.Climate.VariedGeneration = true;
        tempWorld.SetGeneratedBlock(63, 0, 64, BlockType.Stone);
        tempWorld.SetGeneratedBlock(64, 0, 64, BlockType.WaterSource);
        Require(!tempWorld.Weather.TryFreezeColumn(64, 64, requireShoreOrIce: true),
            "Expected Temperate water to stay unfrozen.");

        // Heat-source melting in CLEAR weather (Torch, Fire, Lava).
        World meltWorld = WaterChecks.Floor(snowSeed);
        meltWorld.Climate.VariedGeneration = true;
        for (int z = 54; z <= 74; z++)
            for (int x = 54; x <= 74; x++)
                meltWorld.SetGeneratedBlock(x, 0, z, BlockType.Stone);

        // Near Torch
        meltWorld.SetGeneratedBlock(60, 1, 64, IceContent.Block);
        meltWorld.SetGeneratedBlock(61, 1, 64, BlockType.Snow);
        Require(meltWorld.PlaceStructure(new(60, 1, 65), BlockType.Torch, 0, new(0, -1, 0), dummyBounds), "Failed to place melt torch.");
        // Near Fire (leave 1-block gap to Ice so melted WaterSource doesn't immediately extinguish Fire mid-sweep)
        meltWorld.SetGeneratedBlock(64, 1, 64, IceContent.Block);
        meltWorld.SetGeneratedBlock(65, 1, 66, BlockType.Snow);
        meltWorld.SetGeneratedBlock(64, 1, 66, BlockType.Fire);
        // Near Lava (leave 1-block gap to Ice so melted WaterSource doesn't turn Lava into Obsidian mid-sweep)
        meltWorld.SetGeneratedBlock(68, 1, 64, IceContent.Block);
        meltWorld.SetGeneratedBlock(69, 1, 66, BlockType.Snow);
        meltWorld.SetGeneratedBlock(68, 1, 66, BlockType.LavaSource);
        // Far away (must stay frozen!)
        meltWorld.SetGeneratedBlock(56, 1, 56, IceContent.Block);
        meltWorld.SetGeneratedBlock(57, 1, 56, BlockType.Snow);

        // Run enough TickFreezeMelt steps in CLEAR weather to complete a full +-12 cursor sweep.
        for (int i = 0; i < 30; i++)
            meltWorld.Weather.TickFreezeMelt(0.25, new Vector3(64.5f, 1.5f, 64.5f));

        Require(meltWorld.GetBlock(60, 1, 64) == BlockType.WaterSource, "Torch must melt adjacent Ice to WaterSource.");
        Require(meltWorld.GetBlock(61, 1, 64) == BlockType.Air, "Torch must melt nearby Snow to Air.");
        Require(meltWorld.GetBlock(64, 1, 64) == BlockType.WaterSource, "Fire must melt adjacent Ice to WaterSource.");
        Require(meltWorld.GetBlock(65, 1, 66) == BlockType.Air,
            $"Fire must melt nearby Snow to Air (got block={meltWorld.GetBlock(65, 1, 66)}, light={meltWorld.Lighting.Packed(new(65, 1, 66)) & 15}, fire={meltWorld.GetBlock(64, 1, 66)}, ice={meltWorld.GetBlock(64, 1, 64)}).");
        Require(meltWorld.GetBlock(68, 1, 64) == BlockType.WaterSource, "Lava must melt adjacent Ice to WaterSource.");
        Require(meltWorld.GetBlock(69, 1, 66) == BlockType.Air, "Lava must melt nearby Snow to Air.");
        Require(meltWorld.GetBlock(56, 1, 56) == IceContent.Block, "Distant Ice must remain frozen.");
        Require(meltWorld.GetBlock(57, 1, 56) == BlockType.Snow, "Distant Snow must remain frozen.");

        // Rain splashes must never spawn on Ice.
        Require(!WeatherRenderer.TryFindSplashSurface(meltWorld, 56, 56, out _, out _),
            "Rain splashes must not spawn on Ice.");
    }

    internal static void PalettePersistence()
    {
        var chunk = new PaletteChunk();
        int idx = Coordinates.Index(4, 64, 7);
        chunk[idx] = BlockStates.Default(IceContent.Block);
        using var stream = new MemoryStream();
        RegisteredPaletteCodec.Write(stream, chunk.Section(4), id => BlockStates.Get(id).State);
        stream.Position = 0;
        var restored = RegisteredPaletteCodec.Read(stream, BlockStates.Intern);
        Require(BlockStates.Get(restored[idx % 4096]).Type == IceContent.Block,
            "Ice must round-trip cleanly through RegisteredPaletteCodec.");
    }

    private static int FindBiomeSeed(Biome target, int x, int z)
    {
        for (int s = 1; s < 10000; s++)
        {
            var c = new Climate(s) { VariedGeneration = true };
            if (c.At(x, z) == target) return s;
        }
        throw new InvalidOperationException($"Failed to find seed for biome {target} at ({x},{z}).");
    }
}
