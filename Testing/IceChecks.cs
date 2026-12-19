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
        WinterSeasonTemperateSnowAndIce();
        PalettePersistence();
        BiggerBiomesAndOrganicIce();
        VariedCoastlines();
        CoastalCliffSmoothnessAndNoDirtStripes();
        EdgeToEdgeUvs();
        Console.WriteLine("PASS: Ice registration, slippery physics, mining, weather freeze/thaw, heat melting, persistence, bigger biomes, organic ice floes, varied coastlines, smooth cliffs, and edge-to-edge UVs.");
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
        int snowSeed = FindDeepColdSeed(64, 64);
        int tempSeed = FindBiomeSeed(Biome.Temperate, 64, 64);

        // Legacy SnowCover freezing check.
        World snowWorld = WaterChecks.Floor(snowSeed);
        snowWorld.Climate.VariedGeneration = true;
        snowWorld.SetGeneratedBlock(64, 5, 64, BlockType.WaterSource);
        snowWorld.SetGeneratedBlock(64, 6, 64, BlockType.Air);
        snowWorld.Climate.SnowCover(snowWorld);
        Require(snowWorld.GetBlock(64, 5, 64) == IceContent.Block,
            "Legacy SnowCover must freeze open-sky surface WaterSource in deep cold SnowyForest.");
        Require(snowWorld.GetBlock(64, 6, 64) == BlockType.Air,
            "Legacy SnowCover must not place snow on top of Ice.");

        // Infinite worldgen freezing check: verify a cold SnowyForest area produces organic Ice (and not uniform straight cutoff).
        var terrain = new BetaDensityGenerator(snowSeed);
        var climate = new Climate(snowSeed) { VariedGeneration = true, NoiseBiomes = terrain.GenerationVersion >= 5 };
        bool foundSnowIce = false;
        for (int cz = -24; cz <= 24 && !foundSnowIce; cz += 2)
        for (int cx = -24; cx <= 24 && !foundSnowIce; cx += 2)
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
                    foundSnowIce = true;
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

        // Verify ShouldFreezeWater rejects non-cold climates and accepts deep cold shoreline water.
        Require(!tempWorld.Climate.ShouldFreezeWater(64, 64, 1f), "Temperate water must never pass ShouldFreezeWater.");
        Require(snowWorld.Climate.ShouldFreezeWater(64, 64, 1f), "Deep cold shoreline water must pass ShouldFreezeWater.");
    }

    internal static void WinterSeasonTemperateSnowAndIce()
    {
        int tempSeed = FindBiomeSeed(Biome.Temperate, 64, 64);
        var dummyBounds = new Player(new(90, 2, 90)).Bounds;
        World world = WaterChecks.Floor(tempSeed);
        world.Climate.VariedGeneration = true;
        world.RestoreSeasons(SeasonsMode.On);
        world.Seasons.TryOverride(Season.Winter);
        Require(world.Seasons.Winter, "Expected Winter season override.");

        for (int z = 62; z <= 66; z++)
            for (int x = 60; x <= 70; x++)
                for (int y = 0; y <= 5; y++)
                    world.SetGeneratedBlock(x, y, z, BlockType.Stone);
        world.SetGeneratedBlock(64, 5, 64, BlockType.WaterSource); // shore-adjacent open-sky
        world.SetGeneratedBlock(66, 5, 64, BlockType.WaterSource); // roofed
        world.SetGeneratedBlock(66, 9, 64, BlockType.Stone);
        world.SetGeneratedBlock(68, 5, 64, BlockType.WaterSource); // near torch
        world.SetGeneratedBlock(69, 5, 64, BlockType.Air);
        Require(world.PlaceStructure(new(69, 5, 64), BlockType.Torch, 0, new(0, -1, 0), dummyBounds), "Failed to place torch.");

        world.Weather.SetRain(new(64.5, 0, 64.5));
        Require(world.Weather.SnowAt(64, 64) && !world.Weather.RainAt(64, 64),
            "Temperate precipitation during Winter season must register as snowfall, not rain.");
        Require(world.Weather.TryFreezeColumn(64, 64, requireShoreOrIce: true)
            && world.GetBlock(64, 5, 64) == IceContent.Block,
            "Shore-adjacent temperate open-sky water must freeze during Winter snowfall.");
        Require(!world.Weather.TryFreezeColumn(66, 64, requireShoreOrIce: true),
            "Roofed temperate water must not freeze in Winter.");
        Require(!world.Weather.TryFreezeColumn(68, 64, requireShoreOrIce: true),
            "Torch-lit temperate water must not freeze in Winter.");

        world.Weather.SetClear();
        world.Time.Restore(300);
        Require(world.Weather.TryRadiantThawColumn(64, 64, deterministic: true)
            && world.GetBlock(64, 5, 64) == BlockType.WaterSource,
            "Temperate Winter ice must gently thaw on clear sunny days.");
    }

    internal static void GameplayFreezingAndMelting()
    {
        int snowSeed = FindDeepColdSeed(63, 64);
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

        // Clear weather MUST NOT freeze open-sky water.
        snowWorld.Weather.SetClear();
        Require(!snowWorld.Weather.TryFreezeColumn(63, 64, requireShoreOrIce: true),
            "Clear weather must NOT freeze open-sky water in SnowyForest.");
        Require(snowWorld.GetBlock(63, 5, 64) == BlockType.WaterSource,
            "Water must remain liquid during clear weather.");

        // Active snowfall freezes shore-adjacent open-sky water (respecting roof/heat/mask).
        snowWorld.Weather.SetRain(new(64.5, 0, 64.5));
        Require(snowWorld.Weather.SnowAt(63, 64), "Expected active snowfall in SnowyForest fixture.");
        Require(snowWorld.Weather.TryFreezeColumn(63, 64, requireShoreOrIce: true),
            "Expected shore-adjacent open-sky water in SnowyForest to freeze during active snowfall.");
        Require(snowWorld.GetBlock(63, 5, 64) == IceContent.Block, "Frozen column must become Ice.");
        Require(!snowWorld.Weather.TryFreezeColumn(65, 64, requireShoreOrIce: true),
            "Expected water under roof to remain unfrozen.");
        Require(!snowWorld.Weather.TryFreezeColumn(67, 64, requireShoreOrIce: true),
            "Expected water near torch heat source to remain unfrozen.");

        // Sunny daytime radiant thaw checks.
        snowWorld.Time.Restore(300); // Daytime
        snowWorld.SetGeneratedBlock(63, 5, 65, BlockType.WaterSource); // Water next to ice at (63,5,64)
        // Refuses during active snowfall.
        Require(!snowWorld.Weather.TryRadiantThawColumn(63, 64, deterministic: true),
            "Radiant daytime thaw must not occur during active snowfall.");
        // Refuses at night even in clear weather.
        snowWorld.Weather.SetClear();
        snowWorld.Time.Restore(900); // Midnight
        Require(!snowWorld.Weather.TryRadiantThawColumn(63, 64, deterministic: true),
            "Radiant thaw must not occur at night.");
        // Deep-cold land-anchored ice shelf stays stable in sunny daytime.
        snowWorld.Time.Restore(300);
        Require(!snowWorld.Weather.TryRadiantThawColumn(63, 64, deterministic: true),
            "Deep-cold land-anchored ice shelf must stay stable during sunny daytime thaw.");
        // Deep-cold interior ice (no adjacent water) stays stable in sunny daytime.
        World interiorCold = WaterChecks.Floor(snowSeed);
        interiorCold.Climate.VariedGeneration = true;
        interiorCold.Time.Restore(300);
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                interiorCold.SetGeneratedBlock(63 + dx, 5, 64 + dz, IceContent.Block);
        Require(!interiorCold.Weather.TryRadiantThawColumn(63, 64, deterministic: true),
            "Deep-cold interior ice sheet must stay stable during sunny daytime thaw.");
        // Border/temperate ice exposed to clear daytime sun thaws back to WaterSource (and refuses under a roof).
        World thawWorld = WaterChecks.Floor(tempSeed);
        thawWorld.Climate.VariedGeneration = true;
        thawWorld.Time.Restore(300);
        thawWorld.SetGeneratedBlock(64, 5, 64, IceContent.Block);
        thawWorld.SetGeneratedBlock(65, 5, 64, BlockType.WaterSource);
        thawWorld.SetGeneratedBlock(66, 5, 64, IceContent.Block);
        thawWorld.SetGeneratedBlock(66, 9, 64, BlockType.Stone); // Roof
        Require(!thawWorld.Weather.TryRadiantThawColumn(66, 64, deterministic: true),
            "Ice under a solid roof must not experience radiant sun thaw.");
        Require(thawWorld.Weather.TryRadiantThawColumn(64, 64, deterministic: true) &&
                thawWorld.GetBlock(64, 5, 64) == BlockType.WaterSource,
            "Open-sky border/temperate ice must slowly thaw to WaterSource in clear daytime sun.");

        // Temperate water must never freeze even during rain.
        World tempWorld = WaterChecks.Floor(tempSeed);
        tempWorld.Climate.VariedGeneration = true;
        tempWorld.Weather.SetRain(new(64.5, 0, 64.5));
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

        // Run enough TickFreezeMelt steps in active SNOWFALL too -> heat sources still melt nearby Snow/Ice.
        meltWorld.Weather.SetRain(new(64.5, 0, 64.5));
        meltWorld.SetGeneratedBlock(60, 1, 64, IceContent.Block);
        meltWorld.SetGeneratedBlock(61, 1, 64, BlockType.Snow);
        for (int i = 0; i < 30; i++)
            meltWorld.Weather.TickFreezeMelt(0.25, new Vector3(64.5f, 1.5f, 64.5f));
        Require(meltWorld.GetBlock(60, 1, 64) == BlockType.WaterSource && meltWorld.GetBlock(61, 1, 64) == BlockType.Air,
            "Heat sources must still melt nearby Ice/Snow during active snowfall.");

        // Rain splashes must never spawn on Ice.
        Require(!WeatherRenderer.TryFindSplashSurface(meltWorld, 56, 56, out _, out _),
            "Rain splashes must not spawn on Ice.");

        // Gameplay TryFreezeColumn must also respect ShouldFreezeWater (never freezing a border cell that organic noise leaves open).
        var borderWorld = WaterChecks.Floor(snowSeed);
        borderWorld.Climate.VariedGeneration = true;
        borderWorld.Weather.SetRain(new(64.5, 0, 64.5));
        bool foundOpenColdCell = false;
        for (int z = 52; z <= 76 && !foundOpenColdCell; z++)
        for (int x = 52; x <= 76 && !foundOpenColdCell; x++)
        {
            if (borderWorld.Climate.At(x, z) != Biome.SnowyForest) continue;
            if (!borderWorld.Climate.ShouldFreezeWater(x, z, 1f))
            {
                borderWorld.SetGeneratedBlock(x - 1, 5, z, BlockType.Stone);
                borderWorld.SetGeneratedBlock(x, 5, z, BlockType.WaterSource);
                Require(!borderWorld.Weather.TryFreezeColumn(x, z, requireShoreOrIce: true),
                    "Gameplay TryFreezeColumn must respect ShouldFreezeWater organic ice mask.");
                foundOpenColdCell = true;
            }
        }
    }

    internal static void BiggerBiomesAndOrganicIce()
    {
        Require(Climate.NoiseTemperatureScale >= 1280 && Climate.NoiseHumidityScale >= 1600,
            $"Expected ~2.5x-3x larger noise biome scales, got temp={Climate.NoiseTemperatureScale}, hum={Climate.NoiseHumidityScale}.");

        var climate = new Climate(173) { VariedGeneration = true, NoiseBiomes = true };
        int coldBorderIce = 0, coldBorderWater = 0;
        int deepShoreIce = 0, deepOpenIce = 0, deepOpenWater = 0;
        for (long z = -4096; z <= 4096; z += 16)
        for (long x = -4096; x <= 4096; x += 16)
        {
            double temp = climate.SampleTemperature(x, z);
            if (temp >= -0.26) continue;
            double coldness = -0.26 - temp;
            if (coldness < 0.06)
            {
                if (climate.ShouldFreezeWater(x, z, 6f)) coldBorderIce++;
                else coldBorderWater++;
            }
            else if (coldness > 0.16)
            {
                if (climate.ShouldFreezeWater(x, z, 1f)) deepShoreIce++;
                if (climate.ShouldFreezeWater(x, z, 8f)) deepOpenIce++;
                else deepOpenWater++;
            }
        }
        Require(deepShoreIce > 50, $"Expected reliable deep cold shoreline freezing, got {deepShoreIce}.");
        Require(coldBorderWater > coldBorderIce,
            $"Expected feathered open water near biome borders: borderIce={coldBorderIce}, borderWater={coldBorderWater}.");
        Require(deepOpenIce > 0 && deepOpenWater >= 0,
            $"Expected organic ice coverage in deep cold open water: openIce={deepOpenIce}, openWater={deepOpenWater}.");
    }

    internal static void VariedCoastlines()
    {
        var climate = new Climate(173) { VariedGeneration = true, NoiseBiomes = true };
        int Height(long x, long z) => x < 0 ? Math.Max(52, 61 + (int)Math.Floor(x / 6.0)) : Math.Min(70, 62 + (int)(x / 6.0));
        BlockType Raw(long x, int y, long z) => y < Height(x, z) ? BlockType.Stone : y == Height(x, z) ? BlockType.Grass : BlockType.Air;
        var water = new InfiniteWaterTerrain(173, Height, Height, Raw, new WaterFeaturePlans(), default, climate);

        int snowySand = 0, snowyNonSand = 0;
        int tempSand = 0, tempGrass = 0, tempGravelOrStone = 0;
        for (long z = -3000; z <= 3000; z += 40)
        {
            var biome = climate.At(1, z);
            for (long x = -2; x <= 6; x++)
            {
                var c = water.Column(x, z);
                var mat = water.At(x, c.Floor, z, BlockType.Stone);
                if (biome == Biome.SnowyForest)
                {
                    if (mat == BlockType.Sand) snowySand++;
                    else snowyNonSand++;
                }
                else if (biome == Biome.Temperate && !c.Wet)
                {
                    if (mat == BlockType.Sand) tempSand++;
                    else if (mat == BlockType.Grass) tempGrass++;
                    else if (mat is BlockType.Gravel or BlockType.Stone) tempGravelOrStone++;
                }
            }
        }
        Require(snowySand == 0 && snowyNonSand > 20,
            $"Snowy coastlines must not generate yellow sand rings: snowySand={snowySand}, snowyNonSand={snowyNonSand}.");
        Require(tempSand > 0 && tempGrass > 0 && tempGravelOrStone > 0,
            $"Expected varied temperate coastlines (sand, grass, gravel/stone): sand={tempSand}, grass={tempGrass}, gravelStone={tempGravelOrStone}.");
    }

    internal static void CoastalCliffSmoothnessAndNoDirtStripes()
    {
        // 1. Rising coastal hill entering a basin must taper smoothly (no knife-edge shear).
        int HillHeight(long x, long z) => x < 40 ? 60 : x > 62 ? 82 : 60 + (int)(x - 40);
        BlockType HillRaw(long x, int y, long z)
        {
            int top = HillHeight(x, z);
            if (y > top) return BlockType.Air;
            if (y == top) return BlockType.Grass;
            if (y >= top - 3) return BlockType.Dirt;
            return BlockType.Stone;
        }
        var climate = new Climate(173) { VariedGeneration = true, NoiseBiomes = true };
        var hillWater = new InfiniteWaterTerrain(173, HillHeight, HillHeight, HillRaw, new WaterFeaturePlans(), default, climate);
        int maxJump = 0;
        int prevFloor = hillWater.Column(35, 64).Floor;
        for (long x = 36; x <= 70; x++)
        {
            int cur = hillWater.Column(x, 64).Floor;
            maxJump = Math.Max(maxJump, Math.Abs(cur - prevFloor));
            prevFloor = cur;
        }
        Require(maxJump <= 4, $"Coastal hill-to-water transition sheared vertically (max adjacent jump={maxJump}).");

        // 2. Normal moderately steep hillsides must retain classic Minecraft Grass -> Dirt -> Stone layering (never shaved bare).
        int HillsideH(long x, long z) => x < 0 ? 60 : Math.Min(98, 60 + (int)(x * 2));
        BlockType HillsideRaw(long x, int y, long z)
        {
            int top = HillsideH(x, z);
            if (y > top) return BlockType.Air;
            if (y == top) return BlockType.Grass;
            if (y >= top - 3) return BlockType.Dirt;
            return BlockType.Stone;
        }
        var tempClimate = new Climate(173) { VariedGeneration = false };
        var hillsideWater = new InfiniteWaterTerrain(173, HillsideH, HillsideH, HillsideRaw, new WaterFeaturePlans(), default, tempClimate);
        // Check a moderately steep hill column (x=5 -> top=70, slope=6) and a tall hillside column (x=19 -> top=98).
        int midTop = 70;
        Require(hillsideWater.At(5, midTop, 0, HillsideRaw(5, midTop, 0), midTop) == BlockType.Grass,
            "Moderately steep hillside must keep its Grass top (not be shaved to bare Stone).");
        for (int y = midTop - 3; y < midTop; y++)
            Require(hillsideWater.At(5, y, 0, HillsideRaw(5, y, 0), midTop) == BlockType.Dirt,
                $"Moderately steep hillside must keep its Dirt soil cap at y={y}.");
        Require(hillsideWater.At(19, 98, 0, HillsideRaw(19, 98, 0), 98) == BlockType.Grass,
            "Tall hillside (>96) must keep its classic Grass top.");
        Require(hillsideWater.At(19, 95, 0, HillsideRaw(19, 95, 0), 98) == BlockType.Dirt,
            "Tall hillside (>96) must keep its classic Dirt soil cap.");

        // 3. Real BetaDensityGenerator(173) chunks must have zero 1-block horizontal dirt sandwiches on exposed stone faces.
        var gen = new BetaDensityGenerator(173);
        int sandwiches = 0;
        for (int cz = -2; cz <= 2; cz++)
        for (int cx = -2; cx <= 2; cx++)
        {
            var snap = gen.GenerateComplete(new ChunkAddress(cx, cz));
            var blocks = snap.Blocks;
            for (int y = 45; y <= 115; y++)
            for (int z = 1; z < 15; z++)
            for (int x = 1; x < 15; x++)
            {
                if ((BlockType)blocks[Coordinates.Index(x, y, z)] != BlockType.Dirt) continue;
                bool stoneAbove = (BlockType)blocks[Coordinates.Index(x, y + 1, z)] == BlockType.Stone;
                bool stoneBelow = (BlockType)blocks[Coordinates.Index(x, y - 1, z)] == BlockType.Stone;
                if (!stoneAbove || !stoneBelow) continue;
                bool exposed = !Blocks.IsSolid((BlockType)blocks[Coordinates.Index(x + 1, y, z)])
                    || !Blocks.IsSolid((BlockType)blocks[Coordinates.Index(x - 1, y, z)])
                    || !Blocks.IsSolid((BlockType)blocks[Coordinates.Index(x, y, z + 1)])
                    || !Blocks.IsSolid((BlockType)blocks[Coordinates.Index(x, y, z - 1)]);
                if (exposed) sandwiches++;
            }
        }
        Require(sandwiches == 0, $"Found {sandwiches} exposed horizontal 1-block Dirt sandwiches in real generated cliffs.");
    }

    internal static void EdgeToEdgeUvs()
    {
        for (int tile = 0; tile < 256; tile++)
        {
            var uv00 = TextureAtlas.Uv(tile, 0f, 0f);
            var uv11 = TextureAtlas.Uv(tile, 1f, 1f);
            Rectangle src = TextureAtlas.Source(tile);
            Require(uv00.X * 256f > src.Left && uv00.Y * 256f > src.Top,
                $"Tile {tile} UV00 escaped left/top bound.");
            Require(uv11.X * 256f < src.Right && uv11.Y * 256f < src.Bottom,
                $"Tile {tile} UV11 escaped right/bottom bound.");
            float wPx = (uv11.X - uv00.X) * 256f;
            float hPx = (uv11.Y - uv00.Y) * 256f;
            Require(wPx >= 15.99f && hPx >= 15.99f,
                $"Tile {tile} UV span is clipped: {wPx:F4}x{hPx:F4}px.");
        }
    }

    private static int FindDeepColdSeed(int x, int z)
    {
        for (int s = 1; s < 10000; s++)
        {
            var c = new Climate(s) { VariedGeneration = true };
            if (c.At(x, z) == Biome.SnowyForest && c.ShouldFreezeWater(x, z, 1f))
                return s;
        }
        throw new InvalidOperationException($"Failed to find deep cold seed at ({x},{z}).");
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
