using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.UI;
using MDSM.Worlds;

namespace MDSM.Testing;

internal static class WildlifeAndSlimeChecks
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    public static void Run()
    {
        ContentAndDrops();
        BiomeSpawning();
        RecipesAndSmelting();
        SlimePetLifecycle();
        WildlifeBehaviors();
        SaveCompatibilityAndRoundTrip();
        HopOnlyLocomotionAndWalkCalibration();
        CreativeModeIgnoreChecks();
        MultiBlockPeltRugChecks();
        Ecosystem11Checks();
        BirdPerchAndFlightQualityChecks();
        DesertBootsAndBirdRangeChecks();
        NuggetsAndDesertFoxMouthChecks();
        ZeroAllocationHotLoops();
    }

    private static World FlatWorld(BlockType ground = BlockType.Grass)
    {
        var world = new World(4242, WorldSize.Small, false);
        world.Climate.VariedGeneration = false;
        for (int z = 0; z < 48; z++)
        for (int x = 0; x < 48; x++)
        {
            world.SetBlock(x, 0, z, BlockType.Bedrock);
            world.SetBlock(x, 1, z, BlockType.Stone);
            world.SetBlock(x, 2, z, BlockType.Dirt);
            world.SetBlock(x, 3, z, ground);
        }
        return world;
    }

    private static void ContentAndDrops()
    {
        // Lavender yields 1-4 items with empty hand or any tool.
        var rng = new Random(123);
        Span<ItemId> drops = stackalloc ItemId[8];
        bool saw1 = false, saw4 = false;
        foreach (ItemStack held in new[] { default(ItemStack), new ItemStack(Items.Tool(ToolTier.Iron, ToolKind.Pickaxe), 1), new ItemStack(Items.Shears, 1) })
        {
            for (int i = 0; i < 64; i++)
            {
                int n = MiningRules.Drops(WildlifeContent.LavenderBlock, held, rng, drops);
                Check(n is >= 1 and <= 4, $"Lavender dropped {n} items instead of 1..4.");
                if (n == 1) saw1 = true;
                if (n == 4) saw4 = true;
                for (int j = 0; j < n; j++) Check(drops[j] == WildlifeContent.Lavender, "Lavender dropped wrong item.");
            }
        }
        Check(saw1 && saw4, "Lavender drop range never covered both 1 and 4.");

        // Meat drops & distinctness between MarshSlime item and Slime pet mob.
        Check(MeatContent.Drop(MobSpecies.Deer) == WildlifeContent.RawVenison, "Deer meat drop mismatch.");
        Check(MeatContent.Drop(MobSpecies.GrizzlyBear) == WildlifeContent.RawBearMeat, "Bear meat drop mismatch.");
        Check(MeatContent.Drop(MobSpecies.MountainGoat) == WildlifeContent.RawChevon, "Goat meat drop mismatch.");
        Check(MeatContent.Drop(MobSpecies.MarshFrog) == WildlifeContent.RawFrogLegs, "Frog meat drop mismatch.");
        Check(MobDefinitions.Get(MobSpecies.MarshFrog).Drop == WildlifeContent.MarshSlime, "Frog must drop MarshSlime.");
        Check(MobDefinitions.Get(MobSpecies.Slime).Drop == default, "Slime pet must have no death drop.");
        Check(MobDefinitions.IsSlime(MobSpecies.Slime) && !MobDefinitions.IsSlime(MobSpecies.MarshFrog), "MarshFrog and Slime must stay strictly distinct.");
        Check(MobDefinitions.Get(MobSpecies.Deer).Drop == WildlifeContent.DeerAntler, "Deer antler drop mismatch.");
        Check(MobDefinitions.Get(MobSpecies.GrizzlyBear).Drop == WildlifeContent.BearPelt, "Bear pelt drop mismatch.");
        Check(MobDefinitions.Get(MobSpecies.MountainGoat).Drop == WildlifeContent.GoatHorn, "Goat horn drop mismatch.");
        Check(MobDefinitions.Get(MobSpecies.DesertFox).Drop == WildlifeContent.FoxPelt, "Fox pelt drop mismatch.");
        Check(MobDefinitions.Get(MobSpecies.Wolf).Drop == WildlifeContent.WolfPelt, "Wolf pelt drop mismatch.");
        Check(MobDefinitions.Get(MobSpecies.Coyote).Drop == WildlifeContent.CoyotePelt, "Coyote pelt drop mismatch.");
        var lightWorld = FlatWorld();
        Check(lightWorld.Lighting.Emission(default, WildlifeContent.MarshLantern) == 14, "Marsh lantern must emit light level 14.");

        // Confirm dungeon loot table can produce Nametags.
        bool sawNametag = false;
        var dungeonWorld = new World(4242, WorldSize.Small, false);
        for (int z = 12; z <= 28; z++)
        for (int x = 12; x <= 28; x++)
        for (int y = 0; y <= 16; y++)
            dungeonWorld.SetGeneratedBlock(x, y, z, y == 0 ? BlockType.Bedrock : BlockType.Stone);
        for (int seed = 0; seed < 40 && !sawNametag; seed++)
        {
            var center = new Point3(20, 6, 20);
            for (int z = -2; z <= 2; z++)
            for (int x = -2; x <= 2; x++)
            for (int y = 0; y < 5; y++)
                dungeonWorld.SetGeneratedBlock(center.X + x, center.Y + y, center.Z + z, BlockType.Air);
            dungeonWorld.SetGeneratedBlock(center.X + 4, center.Y, center.Z, BlockType.Air);
            dungeonWorld.SetGeneratedBlock(center.X + 4, center.Y + 1, center.Z, BlockType.Air);
            // Reset room contents before each attempt.
            for (int z = -3; z <= 3; z++)
            for (int x = -3; x <= 3; x++)
            for (int y = -1; y <= 5; y++)
            {
                bool wall = y == -1 || y == 5 || Math.Abs(x) == 3 || Math.Abs(z) == 3;
                if (wall) dungeonWorld.SetGeneratedBlock(center.X + x, center.Y + y, center.Z + z, BlockType.Stone);
            }
            var r = new Random(seed * 7919);
            if (!DungeonGenerator.TryRoom(dungeonWorld, center, r)) continue;
            foreach (var container in dungeonWorld.Containers.Entries.Values)
            {
                for (int s = 0; s < container.SlotCount; s++)
                    if (container[s].Item == WildlifeContent.Nametag) sawNametag = true;
            }
            // Clear chests so next seed can try again cleanly.
            foreach (var cell in dungeonWorld.Containers.Entries.Keys.ToArray())
            {
                dungeonWorld.Containers.Detach(cell);
                dungeonWorld.SetGeneratedBlock(cell.X, cell.Y, cell.Z, BlockType.Air);
            }
        }
        Check(sawNametag, "Dungeon loot chests never generated a Nametag.");
    }

    private static void BiomeSpawning()
    {
        Check(PassiveMobPopulation.BiomeAllows(MobSpecies.Deer, Biome.Temperate)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.Deer, Biome.WildflowerMeadows)
            && !PassiveMobPopulation.BiomeAllows(MobSpecies.Deer, Biome.Desert), "Deer biome rules wrong.");
        Check(PassiveMobPopulation.BiomeAllows(MobSpecies.GrizzlyBear, Biome.SnowyForest)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.GrizzlyBear, Biome.AlpineHighlands)
            && !PassiveMobPopulation.BiomeAllows(MobSpecies.GrizzlyBear, Biome.Temperate), "Bear biome rules wrong.");
        Check(PassiveMobPopulation.BiomeAllows(MobSpecies.MountainGoat, Biome.AlpineHighlands)
            && !PassiveMobPopulation.BiomeAllows(MobSpecies.MountainGoat, Biome.WillowFen), "Goat biome rules wrong.");
        Check(PassiveMobPopulation.BiomeAllows(MobSpecies.DesertFox, Biome.Desert)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.DesertFox, Biome.DryScrublands)
            && !PassiveMobPopulation.BiomeAllows(MobSpecies.DesertFox, Biome.SnowyForest), "Fox biome rules wrong.");
        Check(PassiveMobPopulation.BiomeAllows(MobSpecies.MarshFrog, Biome.WillowFen)
            && !PassiveMobPopulation.BiomeAllows(MobSpecies.MarshFrog, Biome.Desert), "Frog biome rules wrong.");
        Check(PassiveMobPopulation.BiomeAllows(MobSpecies.Slime, Biome.WillowFen)
            && !PassiveMobPopulation.BiomeAllows(MobSpecies.Slime, Biome.Temperate)
            && !PassiveMobPopulation.BiomeAllows(MobSpecies.Slime, Biome.Desert), "Slime must spawn only in WillowFen.");
        Check(PassiveMobPopulation.BiomeAllows(MobSpecies.Wolf, Biome.SnowyForest)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.Wolf, Biome.Temperate)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.Wolf, Biome.AlpineHighlands)
            && !PassiveMobPopulation.BiomeAllows(MobSpecies.Wolf, Biome.Desert), "Wolf biome rules wrong.");
        Check(PassiveMobPopulation.BiomeAllows(MobSpecies.Coyote, Biome.DryScrublands)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.Coyote, Biome.Desert)
            && !PassiveMobPopulation.BiomeAllows(MobSpecies.Coyote, Biome.SnowyForest), "Coyote biome rules wrong.");
    }

    private static void RecipesAndSmelting()
    {
        // Smelting raw wildlife meats in both Furnace and Smoker.
        var pairs = new[]
        {
            (WildlifeContent.RawVenison, WildlifeContent.CookedVenison),
            (WildlifeContent.RawBearMeat, WildlifeContent.CookedBearSteak),
            (WildlifeContent.RawChevon, WildlifeContent.CookedChevon),
            (WildlifeContent.RawFrogLegs, WildlifeContent.CookedFrogLegs),
        };
        foreach (var (raw, cooked) in pairs)
        {
            Check(Smelting.Result(raw, BlockType.Furnace) == cooked, $"Furnace failed to smelt {Items.Name(raw)}.");
            Check(Smelting.Result(raw, BlockType.Smoker) == cooked, $"Smoker failed to smelt {Items.Name(raw)}.");
        }

        // Paper (3 horizontal sugarcane)
        var g = new CraftingGrid(3, CraftingStation.Standard);
        g.SetSlot(0, new(CoastalContent.Cane, 1));
        g.SetSlot(1, new(CoastalContent.Cane, 1));
        g.SetSlot(2, new(CoastalContent.Cane, 1));
        Check(g.Preview.Item == WildlifeContent.Paper && g.Preview.Count == 3, "Paper recipe failed.");

        // Nametag (1 Iron Ingot + 1 Paper, works in 2x2 grid)
        var g2 = new CraftingGrid(2, CraftingStation.Standard);
        g2.SetSlot(0, new(Items.IronIngot, 1));
        g2.SetSlot(3, new(WildlifeContent.Paper, 1));
        Check(g2.Preview.Item == WildlifeContent.Nametag && g2.Preview.Count == 1, "Nametag recipe failed.");

        // Antler trophy (Antler + Planks + Antler)
        g = new CraftingGrid(3, CraftingStation.Standard);
        g.SetSlot(0, new(WildlifeContent.DeerAntler, 1));
        g.SetSlot(1, new(Items.FromBlock(BlockType.WoodenPlanks), 1));
        g.SetSlot(2, new(WildlifeContent.DeerAntler, 1));
        Check(g.Preview.Item == WildlifeContent.AntlerTrophyItem, "Antler Trophy recipe failed.");

        // Bone meal (Standard & Mortar)
        g2 = new CraftingGrid(2, CraftingStation.Standard);
        g2.SetSlot(0, new(WildlifeContent.DeerAntler, 1));
        Check(g2.Preview.Item == WildlifeContent.BoneMeal && g2.Preview.Count == 3, "Antler standard Bone Meal failed.");
        var gm = new CraftingGrid(2, CraftingStation.Mortar);
        gm.SetSlot(0, new(WildlifeContent.DeerAntler, 1));
        Check(gm.Preview.Item == WildlifeContent.BoneMeal && gm.Preview.Count == 4, "Antler mortar Bone Meal failed.");

        // Copper nuggets <-> Copper ingot
        g2 = new CraftingGrid(2, CraftingStation.Standard);
        g2.SetSlot(0, new(Items.CopperIngot, 1));
        Check(g2.Preview.Item == WildlifeContent.CopperNugget && g2.Preview.Count == 9, "Copper ingot -> 9 nuggets failed.");
        g = new CraftingGrid(3, CraftingStation.Standard);
        for (int i = 0; i < 9; i++) g.SetSlot(i, new(WildlifeContent.CopperNugget, 1));
        Check(g.Preview.Item == Items.CopperIngot && g.Preview.Count == 1, "9 copper nuggets -> ingot failed.");

        // Marsh Lantern & Marsh Slime Lead
        g2 = new CraftingGrid(2, CraftingStation.Standard);
        g2.SetSlot(0, new(WildlifeContent.MarshSlime, 1));
        g2.SetSlot(1, new(Items.FromBlock(BlockType.Torch), 1));
        g2.SetSlot(2, new(Items.Stick, 1));
        g2.SetSlot(3, new(Items.Stick, 1));
        Check(g2.Preview.Item == Items.FromBlock(WildlifeContent.MarshLantern), "Marsh Lantern recipe failed.");

        g = new CraftingGrid(3, CraftingStation.Standard);
        g.SetSlot(0, new(Items.String, 1));
        g.SetSlot(1, new(Items.String, 1));
        g.SetSlot(3, new(Items.String, 1));
        g.SetSlot(4, new(WildlifeContent.MarshSlime, 1));
        g.SetSlot(8, new(Items.String, 1));
        Check(g.Preview.Item == Items.Lead && g.Preview.Count == 2, "Marsh Slime Lead recipe failed.");

        // Rugs, pelt -> leather, Fur Boots, Fur Coat, Desert Boots
        foreach (var (pelt, rug) in new[]
        {
            (WildlifeContent.BearPelt, WildlifeContent.BearskinRug),
            (WildlifeContent.FoxPelt, WildlifeContent.FoxskinRug),
            (WildlifeContent.WolfPelt, WildlifeContent.WolfskinRug),
            (WildlifeContent.CoyotePelt, WildlifeContent.CoyoteskinRug),
        })
        {
            g2 = new CraftingGrid(2, CraftingStation.Standard);
            g2.SetSlot(0, new(pelt, 1));
            g2.SetSlot(1, new(pelt, 1));
            Check(g2.Preview.Item == Items.FromBlock(rug), $"{Items.Name(pelt)} rug recipe failed.");
        }
        g2 = new CraftingGrid(2, CraftingStation.Standard);
        g2.SetSlot(0, new(WildlifeContent.BearPelt, 1));
        Check(g2.Preview.Item == Items.Leather && g2.Preview.Count == 2, "Bear pelt -> leather failed.");

        g = new CraftingGrid(3, CraftingStation.Standard);
        g.SetSlot(0, new(WildlifeContent.BearPelt, 1)); g.SetSlot(2, new(WildlifeContent.BearPelt, 1));
        g.SetSlot(3, new(Items.Leather, 1)); g.SetSlot(5, new(Items.Leather, 1));
        Check(g.Preview.Item == WildlifeContent.FurBoots, "Fur Boots recipe failed.");

        g = new CraftingGrid(3, CraftingStation.Standard);
        for (int i = 0; i < 9; i++) if (i != 1) g.SetSlot(i, new(WildlifeContent.WolfPelt, 1));
        Check(g.Preview.Item == WildlifeContent.FurCoat, "Fur Coat recipe failed.");

        g = new CraftingGrid(3, CraftingStation.Standard);
        g.SetSlot(0, new(WildlifeContent.FoxPelt, 1)); g.SetSlot(2, new(WildlifeContent.FoxPelt, 1));
        g.SetSlot(3, new(Items.Leather, 1)); g.SetSlot(5, new(Items.Leather, 1));
        Check(g.Preview.Item == WildlifeContent.DesertBoots, "Desert Boots recipe failed.");
    }

    private static void SlimePetLifecycle()
    {
        var world = FlatWorld();
        var pop = new PassiveMobPopulation(world);
        var drops = new DroppedItems(world);
        Check(pop.TrySummon(MobSpecies.Slime, new Vector3(10.5f, 4f, 10.5f), slimeColor: 9), "Failed to summon Slime.");
        PassiveMob slime = pop.Entities[0];
        Check(slime.SlimeColor == 9 && !slime.SlimeTamed && !slime.SlimeChilled, "Initial Slime state wrong.");

        // Invincible split-merge: hitting unsplit splits it; hitting while split fails; never dies or drops.
        Check(pop.Hit(slime, 999, new Vector3(9, 4, 10), drops), "First Slime hit should trigger split.");
        Check(slime.IsSlimeSplit && !slime.IsDead && slime.Health == slime.Definition.MaximumHealth, "Slime must survive and split.");
        Check(!pop.Hit(slime, 999, new Vector3(9, 4, 10), drops), "Split Slime halves must not be hittable.");
        Check(drops.Entities.Count == 0, "Slime must not drop anything when hit.");
        for (int i = 0; i < 80; i++) pop.Update(0.05f);
        Check(!slime.IsSlimeSplit, "Split Slime halves did not merge back together.");

        // Fire & lava immunity + buoyancy on water & lava.
        var lavaWorld = FlatWorld(BlockType.LavaSource);
        var lavaPop = new PassiveMobPopulation(lavaWorld);
        Check(lavaPop.TrySummon(MobSpecies.Slime, new Vector3(10.5f, 4f, 10.5f), slimeColor: 3), "Failed to summon lava Slime.");
        PassiveMob lavaSlime = lavaPop.Entities[0];
        lavaSlime.Burning.Restore(new BurningState(5.0, 0.0));
        for (int i = 0; i < 60; i++) lavaPop.Update(0.05f);
        Check(!lavaSlime.IsDead && lavaSlime.Burning.Remaining == 0.0 && lavaSlime.Position.Y >= 2.8f,
            $"Slime must be fire/lava immune and buoyant (Y={lavaSlime.Position.Y}, dead={lavaSlime.IsDead}, burning={lavaSlime.Burning.Remaining}).");

        // Sugar tame -> Lavender chill -> Sugar wake.
        var inv = new Inventory();
        inv.SetSlot(0, new(CoastalContent.Sugar, 2));
        inv.SetSlot(1, new(WildlifeContent.Lavender, 1));
        inv.SelectedSlot = 0;
        Check(pop.TryInteractSlime(slime, inv), "Sugar should tame Slime.");
        Check(slime.SlimeTamed && !slime.SlimeChilled && inv[0].Count == 1, "Tame state or Sugar consumption wrong.");
        inv.SelectedSlot = 1;
        Check(pop.TryInteractSlime(slime, inv), "Lavender should chill tamed Slime.");
        Check(slime.SlimeChilled && inv[1].IsEmpty, "Chill state or Lavender consumption wrong.");
        inv.SelectedSlot = 0;
        Check(pop.TryInteractSlime(slime, inv), "Sugar should wake chilled Slime.");
        Check(!slime.SlimeChilled && inv[0].IsEmpty, "Wake state or Sugar consumption wrong.");

        // Auto-teleport when owner is > 18 blocks away.
        Vector3 farOwner = new(29.5f, 4f, 29.5f);
        pop.Update(0.05f, playerPosition: farOwner);
        Check(Vector3.Distance(slime.Position, farOwner) < 10f, "Tamed Slime did not teleport to far owner.");

        // Nametag sanitization, locked naming, and applying to Slime.
        Check(WildlifeContent.SanitizeCustomName("  Bloop\nBad  ") == null, "Control characters should be rejected.");
        Check(WildlifeContent.SanitizeCustomName("  Bloop 12345678901234567890  ") == "Bloop 12345678901234", "SanitizeCustomName trim/length cap failed.");
        var namedTag = new ItemStack(WildlifeContent.Nametag, 1).WithCustomName("Gooey");
        Check(namedTag.CustomName == "Gooey", "Nametag WithCustomName failed.");
        inv.SetSlot(2, namedTag);
        inv.SelectedSlot = 2;
        Check(pop.TryInteractSlime(slime, inv), "Named Nametag should name Slime.");
        Check(slime.CustomName == "Gooey" && inv[2].IsEmpty, "Slime name or Nametag consumption wrong.");
        // Re-naming works with a fresh named tag.
        inv.SetSlot(2, new ItemStack(WildlifeContent.Nametag, 1).WithCustomName("Mossy"));
        Check(pop.TryInteractSlime(slime, inv) && slime.CustomName == "Mossy", "Slime renaming failed.");

        // Hotbar label reacts immediately to CustomName change.
        var label = new HotbarItemLabel();
        inv.SetSlot(3, new ItemStack(WildlifeContent.Nametag, 1));
        inv.SelectedSlot = 3;
        label.Update(inv, true, 0.05);
        label.Update(inv, true, 0.05);
        inv.SetSlot(3, inv[3].WithCustomName("Puddle"));
        label.Update(inv, true, 0.05);
        Check(label.Text == "NAMETAG: Puddle", $"Hotbar label did not refresh for named Nametag (got '{label.Text}').");
    }

    private static void WildlifeBehaviors()
    {
        var world = FlatWorld();
        var pop = new PassiveMobPopulation(world);
        var drops = new DroppedItems(world);

        // Deer skittishness vs. crouching / holding Wheat.
        Check(pop.TrySummon(MobSpecies.Deer, new Vector3(12.5f, 4f, 12.5f)), "Summon Deer failed.");
        PassiveMob deer = pop.Entities[0];
        pop.Update(0.05f, playerPosition: new Vector3(16.5f, 4f, 12.5f), playerCrouching: true);
        Check(!deer.IsPanicking, "Deer should not flee from crouching player.");
        pop.Update(0.05f, playerPosition: new Vector3(16.5f, 4f, 12.5f), heldItem: Items.Wheat);
        Check(!deer.IsPanicking, "Deer should not flee when player holds Wheat.");
        pop.Update(0.05f, playerPosition: new Vector3(16.5f, 4f, 12.5f), playerCrouching: false);
        Check(deer.IsPanicking, "Deer should bolt when non-crouching player approaches empty-handed.");

        // Grizzly Bear aggro on crowd & damage.
        Check(pop.TrySummon(MobSpecies.GrizzlyBear, new Vector3(20.5f, 4f, 20.5f)), "Summon Bear failed.");
        PassiveMob bear = pop.Entities[1];
        Check(!bear.IsAggro, "Bear must start peaceful.");
        for (int i = 0; i < 65; i++) pop.Update(0.05f, playerPosition: new Vector3(22.5f, 4f, 20.5f));
        Check(bear.IsAggro, "Bear must turn hostile when crowded.");

        // Wolf & Coyote start skittish, turn aggro when struck, cannot be tamed.
        Check(pop.TrySummon(MobSpecies.Wolf, new Vector3(6.5f, 4f, 6.5f)), "Summon Wolf failed.");
        PassiveMob wolf = pop.Entities[2];
        Check(!wolf.IsAggro && !PassiveMobPopulation.BreedingFood(MobSpecies.Wolf, Items.Bone), "Wolf must be wild only.");
        Check(pop.Hit(wolf, 1, new Vector3(5, 4, 6), drops) && wolf.IsAggro, "Struck Wolf must turn hostile.");

        // Mountain Goat: cliff drop tolerance (8 blocks), milking, and horn snapping on Stone.
        world.SetBlock(14, 4, 8, BlockType.Stone);
        world.SetBlock(14, 5, 8, BlockType.Stone);
        world.LiveDrops = drops;
        Check(pop.TrySummon(MobSpecies.MountainGoat, new Vector3(12.5f, 4f, 8.5f)), "Summon Goat failed.");
        PassiveMob goat = pop.Entities[3];
        var inv = new Inventory();
        inv.SetSlot(0, new ItemStack(Items.Bucket, 1));
        inv.SelectedSlot = 0;
        Check(pop.TryMilk(goat, inv) && inv[0].Item == CoastalContent.Milk, "Mountain Goat must be milkable.");
        goat.StartCharge(new Vector3(1, 0, 0));
        for (int i = 0; i < 40 && goat.HornsRemaining == 2; i++) pop.Update(0.05f);
        Check(goat.HornsRemaining == 1 && drops.Entities.Any(d => d.Stack.Item == WildlifeContent.GoatHorn),
            "Charging Goat slamming Stone must snap a horn drop.");
        world.LiveDrops = null;

        // Verify 8-block drop safety on a cliff ledge.
        var cliffWorld = new World(99, WorldSize.Small, false);
        for (int z = 0; z < 16; z++) for (int x = 0; x < 16; x++)
        {
            cliffWorld.SetBlock(x, 0, z, BlockType.Bedrock);
            cliffWorld.SetBlock(x, 1, z, BlockType.Stone);
            if (x < 8) for (int y = 2; y <= 8; y++) cliffWorld.SetBlock(x, y, z, BlockType.Stone);
        }
        var cliffGoat = new PassiveMob(new MobState(MobSpecies.MountainGoat, new Vector3(7.5f, 9f, 7.5f), 0f, 10), 1);
        var cliffSheep = new PassiveMob(new MobState(MobSpecies.Sheep, new Vector3(7.5f, 9f, 7.5f), 0f, 10), 1);
        Check(cliffGoat.IsDirectionSafe(cliffWorld, Vector3.UnitX, 1.0f, allowDeepWater: false), "Goat should tolerate a 7-block drop.");
        Check(!cliffSheep.IsDirectionSafe(cliffWorld, Vector3.UnitX, 1.0f, allowDeepWater: false), "Sheep must not walk off a 7-block drop.");
    }

    private static void SaveCompatibilityAndRoundTrip()
    {
        // Legacy 4-slot MobPopulationState remains valid when living counts match.
        var legacyPop = new MobPopulationState(new[] { 1, 2, 1, 3 }, Array.Empty<MobRespawnState>());
        var legacyLiving = new int[MobDefinitions.TotalSpeciesCount];
        legacyLiving[0] = 1; legacyLiving[1] = 2; legacyLiving[2] = 1; legacyLiving[3] = 3;
        legacyPop.Validate(legacyLiving);

        // Full 15-species MobState JSON round-trip preserves Slime & Goat fields.
        var slimeState = new MobState(MobSpecies.Slime, new Vector3(5.5f, 4f, 6.5f), 0.25f, 12,
            Bred: true, SlimeColor: 13, SlimeTamed: true, SlimeChilled: true, CustomName: "Dewdrop");
        var goatState = new MobState(MobSpecies.MountainGoat, new Vector3(8.5f, 4f, 9.5f), -0.5f, 10,
            Bred: true, HornsRemaining: 1);
        byte[] json = StreamingJson.Encode(new[] { slimeState, goatState });
        MobState[] decoded = StreamingJson.Decode<MobState[]>(json);
        Check(decoded[0].SlimeColor == 13 && decoded[0].SlimeTamed && decoded[0].SlimeChilled && decoded[0].CustomName == "Dewdrop",
            "Slime MobState round-trip lost metadata.");
        Check(decoded[1].HornsRemaining == 1, "Mountain Goat HornsRemaining round-trip failed.");

        // ItemStack.CustomName JSON round-trip.
        var stack = new ItemStack(WildlifeContent.Nametag, 1).WithCustomName("Wiggles");
        byte[] stackJson = StreamingJson.Encode(stack);
        ItemStack decodedStack = StreamingJson.Decode<ItemStack>(stackJson);
        Check(decodedStack.CustomName == "Wiggles", "ItemStack.CustomName round-trip failed.");

        // Wall-mounted AntlerTrophy preserves Support orientation immediately and in block state palette.
        var trophyWorld = FlatWorld();
        trophyWorld.SetBlock(10, 4, 11, BlockType.WoodenPlanks);
        var dummyBounds = new Player(new(30, 4, 30)).Bounds;
        Check(trophyWorld.PlaceStructure(new(10, 4, 10), WildlifeContent.AntlerTrophy, 0, new(0, 0, 1), dummyBounds),
            "Failed to mount AntlerTrophy on wooden plank wall.");
        Check(trophyWorld.Structure(new(10, 4, 10)).Support == new Point3(0, 0, 1),
            $"AntlerTrophy lost wall Support orientation (got {trophyWorld.Structure(new(10, 4, 10)).Support}).");

        // All 4 pelt rugs use flat sprites in hand/inventory/drops and support placement facing orientation.
        BlockType[] rugs = { WildlifeContent.BearskinRug, WildlifeContent.FoxskinRug, WildlifeContent.WolfskinRug, WildlifeContent.CoyoteskinRug };
        foreach (BlockType rug in rugs)
        {
            ItemId rugItem = Items.FromBlock(rug);
            Check(Items.IsSprite(rugItem), $"{rug} item must be a flat sprite, not a 3D cube.");
            var sel = ViewModelSelection.SelectItem(MDSM.Core.GameState.Playing, false, rugItem);
            Check(sel.Kind == ViewModelKind.Sprite, $"{rug} held ViewModelKind expected Sprite, got {sel.Kind}.");
            Check(Blocks.HasPlacementOrientation(rug), $"{rug} must support placement facing orientation.");
        }
        // Verify fallback AppendItem also emits thin carpet geometry (cropped 1px side strips), never a 1x1 cube.
        var rugBuilder = new ChunkMeshBuilder();
        rugBuilder.AppendItem(WildlifeContent.BearskinRug, Vector3.Zero);
        float maxY = float.NegativeInfinity, minY = float.PositiveInfinity;
        for (int i = 0; i < rugBuilder.VertexCount; i++)
        {
            float py = rugBuilder.Vertices[i].Position.Y;
            if (py < minY) minY = py;
            if (py > maxY) maxY = py;
        }
        Check((maxY - minY) < MDSM.Entities.DroppedItem.Radius * 0.5f, $"AppendItem for BearskinRug was too tall ({maxY - minY}).");
    }

    private static void HopOnlyLocomotionAndWalkCalibration()
    {
        // Calibrated stride ratios: heavy Bear < long-legged Deer < nimble Fox; Frog/Slime = 0.
        Check(PassiveMob.WalkPhasePerBlock(MobSpecies.GrizzlyBear, false) < PassiveMob.WalkPhasePerBlock(MobSpecies.Deer, false),
            "Grizzly Bear stride rate should be slower than Deer.");
        Check(PassiveMob.WalkPhasePerBlock(MobSpecies.Deer, false) < PassiveMob.WalkPhasePerBlock(MobSpecies.DesertFox, false),
            "Deer stride rate should be slower than Desert Fox.");
        Check(PassiveMob.WalkPhasePerBlock(MobSpecies.MarshFrog, false) == 0f && PassiveMob.WalkPhasePerBlock(MobSpecies.Slime, false) == 0f,
            "MarshFrog and Slime must have zero ground walk-cycle phase rate.");

        var world = FlatWorld();
        var frog = new PassiveMob(new MobState(MobSpecies.MarshFrog, new Vector3(12.5f, 4f, 12.5f), 0f, 6), 11);
        var slime = new PassiveMob(new MobState(MobSpecies.Slime, new Vector3(16.5f, 4f, 12.5f), 0f, 10), 22);
        frog.Bind(world); slime.Bind(world);
        // Settle onto ground.
        for (int i = 0; i < 10; i++) { frog.Update(world, 0.05f, Vector3.Zero); slime.Update(world, 0.05f, Vector3.Zero); }
        Check(frog.Grounded && slime.Grounded, "Frog and Slime must settle grounded on flat world.");

        // Force a ground pause and steer horizontally: must NOT walk/slide while grounded!
        var pauseField = typeof(PassiveMob).GetField("_hopPauseSeconds", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        pauseField.SetValue(frog, 0.6f);
        pauseField.SetValue(slime, 0.6f);
        Vector3 frogStart = frog.Position, slimeStart = slime.Position;
        for (int i = 0; i < 8; i++)
        {
            frog.Update(world, 0.05f, Vector3.UnitX);
            slime.Update(world, 0.05f, Vector3.UnitX);
        }
        Check(frog.Grounded && MathF.Abs(frog.Position.X - frogStart.X) < 0.001f && !frog.Walking && frog.WalkPhase == 0f,
            $"Grounded MarshFrog walked/slid horizontally during pause: {frogStart.X} -> {frog.Position.X}");
        Check(slime.Grounded && MathF.Abs(slime.Position.X - slimeStart.X) < 0.001f && !slime.Walking && slime.WalkPhase == 0f,
            $"Grounded Slime walked/slid horizontally during pause: {slimeStart.X} -> {slime.Position.X}");

        // Continue steering until hop launches: movement must happen through the air!
        bool frogAirMoved = false, slimeAirMoved = false;
        for (int i = 0; i < 20; i++)
        {
            frog.Update(world, 0.05f, Vector3.UnitX);
            slime.Update(world, 0.05f, Vector3.UnitX);
            if (!frog.Grounded && frog.Position.X - frogStart.X > 0.1f) frogAirMoved = true;
            if (!slime.Grounded && slime.Position.X - slimeStart.X > 0.1f) slimeAirMoved = true;
        }
        Check(frogAirMoved, "MarshFrog must move horizontally via airborne hop impulse.");
        Check(slimeAirMoved, "Slime must move horizontally via airborne hop impulse.");

        // Verify MarshFrog still swims normally in water.
        for (int z = 6; z <= 10; z++) for (int x = 20; x <= 28; x++)
        { world.SetBlock(x, 3, z, BlockType.WaterSource); world.SetBlock(x, 2, z, BlockType.WaterSource); }
        var swimFrog = new PassiveMob(new MobState(MobSpecies.MarshFrog, new Vector3(22.5f, 3.2f, 8.5f), 0f, 6), 33);
        swimFrog.Bind(world);
        float swimStartX = swimFrog.Position.X;
        for (int i = 0; i < 15; i++) swimFrog.Update(world, 0.05f, Vector3.UnitX);
        Check(swimFrog.IsSwimming && swimFrog.Position.X - swimStartX > 0.3f,
            "MarshFrog must still swim horizontally in water.");

        // Verify both Slime and MarshFrog can hop onto a full 1-block ledge even from flush contact.
        var ledgeWorld = FlatWorld();
        for (int z = 10; z <= 18; z++)
        for (int x = 14; x <= 18; x++)
            ledgeWorld.SetBlock(x, 4, z, BlockType.Stone);
        var ledgeSlime = new PassiveMob(new MobState(MobSpecies.Slime, new Vector3(13.5f, 4f, 12.5f), 0f, 10), 44);
        var ledgeFrog = new PassiveMob(new MobState(MobSpecies.MarshFrog, new Vector3(13.5f, 4f, 15.5f), 0f, 6), 55);
        ledgeSlime.Bind(ledgeWorld); ledgeFrog.Bind(ledgeWorld);
        for (int i = 0; i < 60; i++)
        {
            ledgeSlime.Update(ledgeWorld, 0.05f, Vector3.UnitX);
            ledgeFrog.Update(ledgeWorld, 0.05f, Vector3.UnitX);
        }
        Check(ledgeSlime.Position.Y >= 4.99f && ledgeSlime.Position.X > 14f,
            $"Slime failed to hop onto 1-block ledge: pos={ledgeSlime.Position}");
        Check(ledgeFrog.Position.Y >= 4.99f && ledgeFrog.Position.X > 14f,
            $"MarshFrog failed to hop onto 1-block ledge: pos={ledgeFrog.Position}");
    }

    private static void CreativeModeIgnoreChecks()
    {
        var world = FlatWorld();
        var drops = new DroppedItems(world);
        var pop = new PassiveMobPopulation(world);
        var hostiles = new HostilePopulation(world);
        var arrows = new Projectiles(world);
        Vector3 playerPos = new(16.5f, 4f, 16.5f);

        // Hostiles ignore Creative player (Zombie, Skeleton, Spider).
        var creativeSettings = new MDSM.Core.GameSettings { GameMode = MDSM.Core.GameMode.Creative, Difficulty = MDSM.Core.Difficulty.Normal };
        var creativePlayer = new Player(playerPos) { Settings = creativeSettings };
        Check(hostiles.TrySummon(MobSpecies.Zombie, new Vector3(19.5f, 4f, 16.5f)), "Summon Zombie failed.");
        Check(hostiles.TrySummon(MobSpecies.Skeleton, new Vector3(20.5f, 4f, 17.5f)), "Summon Skeleton failed.");
        Check(hostiles.TrySummon(MobSpecies.Spider, new Vector3(19.5f, 4f, 15.5f)), "Summon Spider failed.");
        for (int i = 0; i < 20; i++) hostiles.Update(0.05f, creativePlayer, arrows, pop);
        for (int i = 0; i < hostiles.Entities.Count; i++)
            Check(hostiles.Entities[i].AttackSwingProgress == 0f, "Hostile swung at Creative player.");
        Check(arrows.Arrows.Count == 0, "Skeleton shot at Creative player.");

        // Wildlife ignore Creative player (Deer, Bear, Goat, Fox, Wolf, Coyote).
        Check(pop.TrySummon(MobSpecies.Deer, new Vector3(19.5f, 4f, 16.5f)), "Summon Deer failed.");
        Check(pop.TrySummon(MobSpecies.GrizzlyBear, new Vector3(18.0f, 4f, 16.5f)), "Summon Bear failed.");
        Check(pop.TrySummon(MobSpecies.MountainGoat, new Vector3(20.5f, 4f, 16.5f)), "Summon Goat failed.");
        Check(pop.TrySummon(MobSpecies.DesertFox, new Vector3(18.5f, 4f, 15.5f)), "Summon Fox failed.");
        Check(pop.TrySummon(MobSpecies.Wolf, new Vector3(19.0f, 4f, 17.5f)), "Summon Wolf failed.");
        Check(pop.TrySummon(MobSpecies.Coyote, new Vector3(19.0f, 4f, 15.0f)), "Summon Coyote failed.");
        Check(pop.TrySummon(MobSpecies.Slime, new Vector3(3.5f, 4f, 3.5f)), "Summon Slime failed.");
        PassiveMob deer = pop.Entities[0], bear = pop.Entities[1], goat = pop.Entities[2],
            fox = pop.Entities[3], wolf = pop.Entities[4], coyote = pop.Entities[5], slime = pop.Entities[6];
        slime.SlimeTamed = true;

        int hitsTaken = 0;
        for (int i = 0; i < 70; i++)
            pop.Update(0.05f, playerPos, creativePlayer.Bounds, drops, default, null, (_, _) => hitsTaken++, false, true, playerCreative: true);

        Check(!deer.IsPanicking, "Deer must not flee from Creative player.");
        Check(!fox.IsPanicking, "DesertFox must not flee from Creative player.");
        Check(!wolf.IsPanicking && !wolf.IsAggro, "Wolf must ignore Creative player.");
        Check(!coyote.IsPanicking && !coyote.IsAggro, "Coyote must ignore Creative player.");
        Check(!bear.IsAggro && bear.CrowdSeconds == 0f, "GrizzlyBear must not crowd-aggro Creative player.");
        Check(!goat.IsCharging && !goat.IsChargeWindingUp, "MountainGoat must not charge Creative player.");
        Check(hitsTaken == 0, "Creative player must not be hit by wildlife.");
        Check(Vector3.Distance(slime.Position, playerPos) < 10f, "Tamed Slime pet must still follow/teleport to Creative owner.");

        // Hitting Bear/Wolf/Coyote/Goat in Creative must NOT trigger aggro or charge.
        pop.Hit(bear, 1, playerPos, drops, true, creativeAttacker: true);
        pop.Hit(wolf, 1, playerPos, drops, true, creativeAttacker: true);
        pop.Hit(coyote, 1, playerPos, drops, true, creativeAttacker: true);
        pop.Hit(goat, 1, playerPos, drops, true, creativeAttacker: true);
        Check(!bear.IsAggro && !wolf.IsAggro && !coyote.IsAggro && !goat.IsChargeWindingUp && !goat.IsCharging,
            "Creative hits must not provoke wildlife aggro or goat charge.");

        // Switching from Survival -> Creative immediately drops active aggro, charge, and flee!
        bear.AggroSeconds = 12f;
        goat.StartCharge(Vector3.UnitX);
        deer.ForcePanic(Vector3.UnitX, 4f);
        pop.Update(0.05f, playerPos, creativePlayer.Bounds, drops, default, null, (_, _) => hitsTaken++, false, false, playerCreative: true);
        Check(!bear.IsAggro && !goat.IsChargeWindingUp && !goat.IsCharging && !deer.IsPanicking,
            "Switching to Creative must immediately drop active Bear aggro, Goat charge, and Deer panic.");
    }

    private static void MultiBlockPeltRugChecks()
    {
        var world = FlatWorld();
        var drops = new DroppedItems(world);
        var dummyBounds = new Player(new(30, 4, 30)).Bounds;

        // Placement footprints across all 4 species and facings.
        var specs = new (BlockType Rug, int W, int L)[]
        {
            (WildlifeContent.BearskinRug, 2, 3),
            (WildlifeContent.WolfskinRug, 2, 2),
            (WildlifeContent.CoyoteskinRug, 1, 2),
            (WildlifeContent.FoxskinRug, 1, 2),
        };
        int baseX = 6;
        foreach (var (rug, rw, rl) in specs)
        {
            var anchor = new Point3(baseX, 4, 8);
            Check(world.PlaceRug(anchor, rug, 0, dummyBounds), $"Failed to place {rug} ({rw}x{rl}).");
            for (int v = 0; v < rl; v++)
            for (int u = 0; u < rw; u++)
            {
                Point3 p = anchor + World.RugOffset(0, u, v);
                Check(world.GetBlock(p.X, p.Y, p.Z) == rug, $"{rug} missing footprint cell ({u},{v}).");
                Check(world.TryGetRugAnchor(p, rug, out Point3 gotAnchor, out byte gotFacing, out int gu, out int gv)
                    && gotAnchor == anchor && gotFacing == 0 && gu == u && gv == v,
                    $"{rug} footprint metadata mismatch at ({u},{v}).");
            }
            // BuildBlock verifies seamless mesh generation for each tile.
            var mesh = new ChunkMeshBuilder();
            mesh.BuildBlock(world, anchor);
            Check(mesh.VertexCount > 0, $"{rug} anchor emitted 0 vertices.");
            baseX += 4;
        }

        // Obstruction & missing support reject placement cleanly without leaving partial blocks.
        var blockedAnchor = new Point3(6, 4, 16);
        world.SetBlock(7, 4, 18, BlockType.Stone);
        Check(!world.PlaceRug(blockedAnchor, WildlifeContent.BearskinRug, 0, dummyBounds), "Obstructed BearskinRug placement should fail.");
        Check(world.GetBlock(6, 4, 16) == BlockType.Air, "Failed BearskinRug placement left partial block.");
        world.SetBlock(7, 4, 18, BlockType.Air);
        world.SetBlock(7, 3, 18, BlockType.Air);
        Check(!world.PlaceRug(blockedAnchor, WildlifeContent.BearskinRug, 0, dummyBounds), "Unsupported BearskinRug placement should fail.");
        Check(world.GetBlock(6, 4, 16) == BlockType.Air, "Unsupported BearskinRug placement left partial block.");
        world.SetBlock(7, 3, 18, BlockType.Grass);

        // Breaking ANY non-anchor tile removes ALL tiles and drops EXACTLY 1 item!
        var bearCell = new Point3(7, 4, 10); // (1,2) non-anchor corner of BearskinRug at (6,4,8)
        var miner = new MiningController(seed: 1);
        var inv = new Inventory();
        for (int t = 0; t < 20; t++)
            if (miner.Update(world, drops, new BlockHit(bearCell, new Point3(0, 1, 0), 1f), true, 0.05f, inv, creative: false)) break;
        for (int v = 0; v < 3; v++)
        for (int u = 0; u < 2; u++)
            Check(world.GetBlock(6 + u, 4, 8 + v) == BlockType.Air, $"BearskinRug sibling ({u},{v}) remained after breaking corner.");
        int bearDrops = drops.Entities.Count(d => d.Stack.Item == Items.FromBlock(WildlifeContent.BearskinRug));
        Check(bearDrops == 1, $"Expected exactly 1 BearskinRug drop, got {bearDrops}.");

        // Breaking supporting floor block beneath a non-anchor tile removes entire WolfskinRug & drops EXACTLY 1 item!
        Check(world.RemoveHarvestedBlock(new Point3(11, 3, 9), drops, 0, creative: false), "Failed to break floor under WolfskinRug.");
        for (int v = 0; v < 2; v++)
        for (int u = 0; u < 2; u++)
            Check(world.GetBlock(10 + u, 4, 8 + v) == BlockType.Air, $"WolfskinRug sibling ({u},{v}) remained after floor break.");
        int wolfDrops = drops.Entities.Count(d => d.Stack.Item == Items.FromBlock(WildlifeContent.WolfskinRug));
        Check(wolfDrops == 1, $"Expected exactly 1 WolfskinRug drop after floor break, got {wolfDrops}.");

        // Creative break removes entire CoyoteskinRug with 0 drops.
        var coyoteDropsBefore = drops.Entities.Count(d => d.Stack.Item == Items.FromBlock(WildlifeContent.CoyoteskinRug));
        miner.Reset();
        var coyoteTail = new Point3(14, 4, 9);
        for (int t = 0; t < 10; t++)
            if (miner.Update(world, drops, new BlockHit(coyoteTail, new Point3(0, 1, 0), 1f), true, 0.2f, inv, creative: true)) break;
        Check(world.GetBlock(14, 4, 8) == BlockType.Air && world.GetBlock(14, 4, 9) == BlockType.Air, "Creative break left partial CoyoteskinRug.");
        Check(drops.Entities.Count(d => d.Stack.Item == Items.FromBlock(WildlifeContent.CoyoteskinRug)) == coyoteDropsBefore, "Creative break should drop 0 rugs.");

        // Registered block-state migration round-trip preserves (facing, u, v) AND handles legacy 1x1 rugs.
        var placedState = world.Structure(new Point3(18, 4, 9)); // Foxskin (0,1)
        var reg = MDSM.ContentModel.BuiltInContent.Migrate(WildlifeContent.FoxskinRug, placedState);
        int handle = MDSM.ContentModel.BlockStates.Intern(reg);
        var back = MDSM.ContentModel.BlockStates.Get(handle);
        Check(back.Type == WildlifeContent.FoxskinRug && back.Facing == 0 && back.Support == new Point3(0, 0, 1),
            $"Multi-block rug state round-trip lost metadata: {back}");
        var legacyCell = new Point3(24, 4, 24);
        world.SetBlock(legacyCell.X, legacyCell.Y, legacyCell.Z, WildlifeContent.BearskinRug);
        world.Structures[legacyCell] = new(legacyCell, 2, false, new(0, -1, 0));
        var legacyMesh = new ChunkMeshBuilder();
        legacyMesh.BuildBlock(world, legacyCell);
        Check(legacyMesh.VertexCount > 0, "Legacy 1x1 rug failed to mesh cleanly.");
    }

    private static void Ecosystem11Checks()
    {
        // 1. Biome spawning + Rabbit/Owl coat variants.
        Check(PassiveMobPopulation.BiomeAllows(MobSpecies.Tiger, Biome.Temperate)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.Tiger, Biome.WillowFen)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.Tiger, Biome.DryScrublands)
            && !PassiveMobPopulation.BiomeAllows(MobSpecies.Tiger, Biome.IceFlats), "Tiger biome rules wrong.");
        Check(PassiveMobPopulation.BiomeAllows(MobSpecies.Rabbit, Biome.IceFlats)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.Rabbit, Biome.SnowyForest)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.Rabbit, Biome.DryScrublands), "Rabbit biome rules wrong.");
        Check(PassiveMobPopulation.BiomeAllows(MobSpecies.Pheasant, Biome.WildflowerMeadows)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.Turkey, Biome.WillowFen)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.Robin, Biome.Temperate)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.Cardinal, Biome.SnowyForest)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.BlueJay, Biome.AlpineHighlands)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.Goldfinch, Biome.DryScrublands)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.Crow, Biome.WildflowerMeadows)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.Raven, Biome.IceFlats) == false
            && PassiveMobPopulation.BiomeAllows(MobSpecies.Raven, Biome.SnowyForest)
            && PassiveMobPopulation.BiomeAllows(MobSpecies.Owl, Biome.SnowyForest), "Bird biome rules wrong.");
        Check(PassiveMobPopulation.SelectCoatVariant(MobSpecies.Rabbit, Biome.Temperate) == 0
            && PassiveMobPopulation.SelectCoatVariant(MobSpecies.Rabbit, Biome.SnowyForest) == 1
            && PassiveMobPopulation.SelectCoatVariant(MobSpecies.Rabbit, Biome.IceFlats) == 1
            && PassiveMobPopulation.SelectCoatVariant(MobSpecies.Rabbit, Biome.DryScrublands) == 2,
            "Rabbit coat variant selection wrong.");
        Check(PassiveMobPopulation.SelectCoatVariant(MobSpecies.Owl, Biome.Temperate) == 0
            && PassiveMobPopulation.SelectCoatVariant(MobSpecies.Owl, Biome.SnowyForest) == 1
            && PassiveMobPopulation.SelectCoatVariant(MobSpecies.Owl, Biome.AlpineHighlands) == 1,
            "Owl coat variant selection wrong.");

        // 2. Rabbit walk/scamper + springy hop.
        var world = FlatWorld();
        var rabbit = new PassiveMob(new MobState(MobSpecies.Rabbit, new Vector3(12.5f, 4f, 12.5f), 0f, 4), 7);
        bool sawWalk = false, sawHop = false;
        for (int i = 0; i < 60; i++)
        {
            rabbit.Update(world, 0.05f, Vector3.UnitX);
            if (rabbit.Walking && rabbit.WalkPhase > 0f) sawWalk = true;
            if (!rabbit.Grounded || rabbit.VelocityY > 0.5f) sawHop = true;
        }
        Check(sawWalk && sawHop, $"Rabbit must both walk/scamper and hop (sawWalk={sawWalk}, sawHop={sawHop}).");

        // 3. Bird flight/perch transitions & game-bird flutter-glide.
        var birdWorld = FlatWorld();
        birdWorld.SetBlock(22, 4, 12, BlockType.WoodLog);
        birdWorld.SetBlock(22, 5, 12, BlockType.WoodLog);
        for (int dx = -1; dx <= 1; dx++)
        for (int dz = -1; dz <= 1; dz++)
            birdWorld.SetBlock(22 + dx, 6, 12 + dz, BlockType.Leaves);
        var robin = new PassiveMob(new MobState(MobSpecies.Robin, new Vector3(12.5f, 4f, 12.5f), 0f, 4), 11);
        robin.StartleToFlight(Vector3.UnitX, birdWorld);
        Check(robin.FlightState == BirdFlightState.Flying, "Robin did not enter Flying state on startle.");
        bool leftStart = false, reachedPerchOrGround = false;
        for (int i = 0; i < 300; i++)
        {
            robin.Update(birdWorld, 0.05f);
            if (robin.Position.Y > 4.5f) leftStart = true;
            if (i > 5 && robin.FlightState == BirdFlightState.Perched) { reachedPerchOrGround = true; break; }
        }
        Check(leftStart && reachedPerchOrGround, $"Robin flight/perch cycle failed (leftStart={leftStart}, settled={reachedPerchOrGround}, pos={robin.Position}, state={robin.FlightState}).");

        var pheasant = new PassiveMob(new MobState(MobSpecies.Pheasant, new Vector3(12.5f, 4f, 18.5f), 0f, 6), 13);
        pheasant.StartFlutterGlide(Vector3.UnitX);
        Check(pheasant.FlightState == BirdFlightState.FlutterGlide, "Pheasant did not enter FlutterGlide.");
        for (int i = 0; i < 80 && pheasant.FlightState == BirdFlightState.FlutterGlide; i++)
            pheasant.Update(birdWorld, 0.05f);
        Check(pheasant.FlightState == BirdFlightState.Ground, "Pheasant did not land from FlutterGlide.");

        // 4. Owl daytime roosting vs nocturnal wake/flight & wide ±135° head swivel.
        var owlWorld = FlatWorld();
        owlWorld.SetBlock(14, 4, 14, BlockType.WoodLog);
        owlWorld.SetBlock(14, 5, 14, BlockType.WoodLog);
        owlWorld.SetBlock(14, 6, 14, BlockType.Leaves);
        owlWorld.Time.Restore(300); // Bright midday
        var owl = new PassiveMob(new MobState(MobSpecies.Owl, new Vector3(14.5f, 7f, 14.5f), 0f, 8), 19);
        owl.FlightState = BirdFlightState.Perched;
        owl.Update(owlWorld, 0.05f);
        Check(owl.OwlSleeping, "Owl should sleep while perched during daytime.");
        owlWorld.Time.Restore(1000); // Deep night
        bool owlWoke = false;
        for (int i = 0; i < 200; i++)
        {
            owl.Update(owlWorld, 0.05f);
            if (!owl.OwlSleeping) { owlWoke = true; break; }
        }
        Check(owlWoke, "Owl did not wake up at night.");
        for (int i = 0; i < 60; i++) owl.UpdateHeadTracking(0.05f, new Vector3(17.5f, 8.2f, 17.5f));
        Check(MathF.Abs(owl.HeadYawOffset) > 1.2f && MathF.Abs(owl.HeadYawOffset) <= 2.351f,
            $"Owl wide perched head swivel failed (got {owl.HeadYawOffset}).");

        // 5. Tiger ambush stalk + aggro/pounce (7 damage).
        var tigerWorld = FlatWorld();
        var tigerPop = new PassiveMobPopulation(tigerWorld);
        Check(tigerPop.TrySummon(MobSpecies.Tiger, new Vector3(10.5f, 4f, 10.5f)), "Summon Tiger failed.");
        var tiger = tigerPop.Entities[0];
        tigerPop.Update(0.05f, playerPosition: new Vector3(16.5f, 4f, 10.5f), playerCreative: false);
        Check(tiger.IsStalking && !tiger.IsAggro, "Tiger should stalk survival player at ~6 blocks.");
        int dmgTaken = 0;
        for (int i = 0; i < 40 && dmgTaken == 0; i++)
            tigerPop.Update(0.05f, playerPosition: new Vector3(12.0f, 4f, 10.5f), playerCreative: false, onPlayerHit: (d, _) => dmgTaken += d);
        Check(tiger.IsAggro && dmgTaken == 7, $"Tiger aggro/pounce damage expected 7, got {dmgTaken} (aggro={tiger.IsAggro}).");

        // 6. Strict Creative-mode ignore across ALL 11 new species.
        MobSpecies[] all11 =
        {
            MobSpecies.Tiger, MobSpecies.Rabbit, MobSpecies.Pheasant, MobSpecies.Turkey,
            MobSpecies.Robin, MobSpecies.Cardinal, MobSpecies.BlueJay, MobSpecies.Goldfinch,
            MobSpecies.Crow, MobSpecies.Raven, MobSpecies.Owl
        };
        var creativeWorld = FlatWorld();
        var creativePop = new PassiveMobPopulation(creativeWorld);
        for (int i = 0; i < all11.Length; i++)
            Check(creativePop.TrySummon(all11[i], new Vector3(10.5f + (i % 4) * 3f, 4f, 10.5f + (i / 4) * 3f)), $"Summon {all11[i]} failed.");
        int creativeHits = 0;
        for (int t = 0; t < 20; t++)
            creativePop.Update(0.05f, playerPosition: new Vector3(11.5f, 4f, 10.5f), playerSprinting: true, playerCreative: true, onPlayerHit: (d, _) => creativeHits += d);
        Check(creativeHits == 0, "New species damaged a Creative player.");
        for (int i = 0; i < creativePop.Entities.Count; i++)
        {
            var m = creativePop.Entities[i];
            Check(!m.IsAggro && !m.IsStalking && !m.IsPanicking && m.FlightState == BirdFlightState.Ground,
                $"{m.Species} reacted to Creative player (aggro={m.IsAggro}, stalk={m.IsStalking}, panic={m.IsPanicking}, flight={m.FlightState}).");
        }
        // Creative hit does not aggro Tiger or startle Robin.
        var cTiger = creativePop.Entities[0];
        var cRobin = creativePop.Entities[4];
        cTiger.Damage(1, Vector3.UnitX, knockback: false, creativeAttacker: true);
        cRobin.Damage(1, Vector3.UnitX, knockback: false, creativeAttacker: true);
        Check(!cTiger.IsAggro, "Creative attack aggroed Tiger.");
        Check(cRobin.FlightState == BirdFlightState.Ground, "Creative attack startled Robin.");

        // 7. Drops, smelting, AnyFeather & new crafting recipes.
        Check(Smelting.Result(WildlifeContent.RawRabbit, BlockType.Furnace) == WildlifeContent.CookedRabbit
            && Smelting.Result(WildlifeContent.RawPheasant, BlockType.Smoker) == WildlifeContent.CookedPheasant
            && Smelting.Result(WildlifeContent.RawTurkey, BlockType.Furnace) == WildlifeContent.RoastTurkey,
            "New game meat smelting failed.");
        Check(MeatContent.Drop(MobSpecies.Rabbit) == WildlifeContent.RawRabbit
            && MeatContent.Drop(MobSpecies.Pheasant) == WildlifeContent.RawPheasant
            && MeatContent.Drop(MobSpecies.Turkey) == WildlifeContent.RawTurkey,
            "New meat drop mapping wrong.");
        // AnyFeather: Arrow + RunningBoots accept OwlFeather / CrimsonFeather / BlueJayFeather.
        var arrowGrid = new CraftingGrid(3, CraftingStation.Standard);
        arrowGrid.SetSlot(1, new(Items.Flint, 1));
        arrowGrid.SetSlot(4, new(Items.Stick, 1));
        arrowGrid.SetSlot(7, new(WildlifeContent.OwlFeather, 1));
        Check(arrowGrid.Preview.Item == Items.Arrow, "Arrow recipe rejected OwlFeather.");
        // CrimsonFeather -> Red Dye
        var dyeGrid = new CraftingGrid(2, CraftingStation.Standard);
        dyeGrid.SetSlot(0, new(WildlifeContent.CrimsonFeather, 1));
        Check(dyeGrid.Preview.Item == Items.Dye(DyeColor.Red), "CrimsonFeather -> Red Dye failed.");
        // TigerFang -> BoneMeal
        var fangGrid = new CraftingGrid(2, CraftingStation.Standard);
        fangGrid.SetSlot(0, new(WildlifeContent.TigerFang, 1));
        Check(fangGrid.Preview.Item == WildlifeContent.BoneMeal && fangGrid.Preview.Count == 2, "TigerFang -> BoneMeal failed.");
        // RabbitPelt -> Leather
        var rabGrid = new CraftingGrid(2, CraftingStation.Standard);
        rabGrid.SetSlot(0, new(WildlifeContent.RabbitPelt, 1));
        Check(rabGrid.Preview.Item == Items.Leather && rabGrid.Preview.Count == 1, "RabbitPelt -> Leather failed.");
        // TigerPelt -> TigerskinRug (2x1) & Leather (1x1)
        var tRugGrid = new CraftingGrid(2, CraftingStation.Standard);
        tRugGrid.SetSlot(0, new(WildlifeContent.TigerPelt, 1));
        tRugGrid.SetSlot(1, new(WildlifeContent.TigerPelt, 1));
        Check(tRugGrid.Preview.Item == Items.FromBlock(WildlifeContent.TigerskinRug), "TigerPelt -> TigerskinRug failed.");
        var tLeatherGrid = new CraftingGrid(2, CraftingStation.Standard);
        tLeatherGrid.SetSlot(0, new(WildlifeContent.TigerPelt, 1));
        Check(tLeatherGrid.Preview.Item == Items.Leather && tLeatherGrid.Preview.Count == 2, "TigerPelt -> 2 Leather failed.");
        // FurBoots accepts RabbitPelt + Leather
        var bootGrid = new CraftingGrid(3, CraftingStation.Standard);
        bootGrid.SetSlot(0, new(WildlifeContent.RabbitPelt, 1));
        bootGrid.SetSlot(2, new(WildlifeContent.RabbitPelt, 1));
        bootGrid.SetSlot(3, new(Items.Leather, 1));
        bootGrid.SetSlot(5, new(Items.Leather, 1));
        Check(bootGrid.Preview.Item == WildlifeContent.FurBoots, "RabbitPelt + Leather -> FurBoots failed.");

        // 8. 2x3 TigerskinRug placement, obstruction/support reject, non-anchor break -> 1 drop, creative -> 0 drops, state round-trip.
        var rugWorld = FlatWorld();
        var drops = new DroppedItems(rugWorld);
        var dummyBounds = new Player(new(40, 4, 40)).Bounds;
        Check(rugWorld.PlaceRug(new(10, 4, 10), WildlifeContent.TigerskinRug, 0, dummyBounds), "Place 2x3 TigerskinRug failed.");
        for (int v = 0; v < 3; v++)
        for (int u = 0; u < 2; u++)
            Check(rugWorld.GetBlock(10 + u, 4, 10 + v) == WildlifeContent.TigerskinRug, $"TigerskinRug missing tile ({u},{v}).");
        rugWorld.SetBlock(15, 4, 12, BlockType.Stone);
        Check(!rugWorld.PlaceRug(new(14, 4, 10), WildlifeContent.TigerskinRug, 0, dummyBounds), "Obstructed TigerskinRug should fail.");
        var rugMiner = new MiningController(seed: 3);
        var rugInv = new Inventory();
        for (int t = 0; t < 20; t++)
            if (rugMiner.Update(rugWorld, drops, new BlockHit(new(11, 4, 12), new(0, 1, 0), 1f), true, 0.05f, rugInv, creative: false)) break;
        for (int v = 0; v < 3; v++)
        for (int u = 0; u < 2; u++)
            Check(rugWorld.GetBlock(10 + u, 4, 10 + v) == BlockType.Air, $"TigerskinRug sibling ({u},{v}) remained.");
        Check(drops.Entities.Count(d => d.Stack.Item == Items.FromBlock(WildlifeContent.TigerskinRug)) == 1,
            "Breaking 2x3 TigerskinRug must drop exactly 1 item.");
        Check(rugWorld.PlaceRug(new(20, 4, 10), WildlifeContent.TigerskinRug, 0, dummyBounds), "Re-place TigerskinRug failed.");
        rugMiner.Reset();
        for (int t = 0; t < 10; t++)
            if (rugMiner.Update(rugWorld, drops, new BlockHit(new(21, 4, 12), new(0, 1, 0), 1f), true, 0.2f, rugInv, creative: true)) break;
        Check(rugWorld.GetBlock(20, 4, 10) == BlockType.Air && drops.Entities.Count(d => d.Stack.Item == Items.FromBlock(WildlifeContent.TigerskinRug)) == 1,
            "Creative TigerskinRug break left blocks or dropped an item.");

        // 9. Legacy 15-species MobPopulationState + CoatVariant JSON round-trip.
        var pop15 = new MobPopulationState(new int[MobDefinitions.LegacyWildlifeCount], Array.Empty<MobRespawnState>());
        pop15.Validate(new int[MobDefinitions.TotalSpeciesCount]);
        var sandRabbit = new MobState(MobSpecies.Rabbit, new Vector3(4.5f, 3f, 4.5f), 0.1f, 4, Bred: true, CoatVariant: 2);
        var snowyOwl = new MobState(MobSpecies.Owl, new Vector3(7.5f, 6f, 7.5f), -0.2f, 8, Bred: true, CoatVariant: 1);
        var decoded = StreamingJson.Decode<MobState[]>(StreamingJson.Encode(new[] { sandRabbit, snowyOwl }));
        Check(decoded[0].CoatVariant == 2 && decoded[1].CoatVariant == 1, "MobState.CoatVariant JSON round-trip failed.");
    }

    private static void BirdPerchAndFlightQualityChecks()
    {
        // 1. Open-top perch validation rejects enclosed leaf pockets and accepts open canopy crowns.
        var perchWorld = FlatWorld();
        // Enclosed pocket at (10, 6, 10): leaf seat with leaves blocking 3 cardinal neighbors at y+1.
        perchWorld.SetBlock(10, 6, 10, BlockType.Leaves);
        perchWorld.SetBlock(11, 7, 10, BlockType.Leaves);
        perchWorld.SetBlock(9, 7, 10, BlockType.Leaves);
        perchWorld.SetBlock(10, 7, 11, BlockType.Leaves);
        Check(!PassiveMob.IsValidOpenPerch(perchWorld, 10, 6, 10, 5f), "Leaf pocket with only 1 open cardinal neighbor must be rejected.");
        // Open one more side -> 2 open neighbors -> accepted!
        perchWorld.SetBlock(10, 7, 11, BlockType.Air);
        Check(PassiveMob.IsValidOpenPerch(perchWorld, 10, 6, 10, 5f), "Perch with 2 open cardinal neighbors and 2 air above must be accepted.");
        // Block y+2 directly above -> rejected!
        perchWorld.SetBlock(10, 8, 10, BlockType.Leaves);
        Check(!PassiveMob.IsValidOpenPerch(perchWorld, 10, 6, 10, 5f), "Perch with leaf at y+2 must be rejected.");

        // 2. Bird placed inside a dense multi-layer canopy escapes upward into clear air without getting wedged.
        var canopyWorld = FlatWorld();
        for (int dx = -2; dx <= 2; dx++)
        for (int dz = -2; dz <= 2; dz++)
        for (int y = 6; y <= 9; y++)
            canopyWorld.SetBlock(16 + dx, y, 16 + dz, BlockType.Leaves);
        var trappedBird = new PassiveMob(new MobState(MobSpecies.Cardinal, new Vector3(16.5f, 7.2f, 16.5f), 0f, 4), 101);
        trappedBird.FlightState = BirdFlightState.Flying;
        for (int i = 0; i < 120; i++)
            trappedBird.Update(canopyWorld, 0.05f);
        int bx = (int)MathF.Floor(trappedBird.Position.X);
        int by = (int)MathF.Floor(trappedBird.Position.Y + 0.05f);
        int bz = (int)MathF.Floor(trappedBird.Position.Z);
        Check(!WoodContent.IsLeaves(canopyWorld.GetBlock(bx, by, bz)) && !canopyWorld.IsSolid(bx, by, bz),
            $"Bird remained stuck inside leaves/solid at ({bx},{by},{bz}) pos={trappedBird.Position}.");
        Check(trappedBird.Position.Y >= 9.9f, $"Bird did not climb above dense canopy (Y={trappedBird.Position.Y}).");

        // 3. Songbirds, Corvids, and Owls in a forested world spend the vast majority of time perched or flying.
        var forestWorld = FlatWorld();
        forestWorld.Time.Restore(300); // Daytime
        int[] treeXs = { 12, 22, 32, 16, 28 };
        int[] treeZs = { 12, 14, 16, 28, 30 };
        for (int t = 0; t < treeXs.Length; t++)
        {
            int tx = treeXs[t], tz = treeZs[t];
            for (int y = 4; y <= 8; y++) forestWorld.SetBlock(tx, y, tz, BlockType.WoodLog);
            for (int dx = -2; dx <= 2; dx++)
            for (int dz = -2; dz <= 2; dz++)
            {
                forestWorld.SetBlock(tx + dx, 8, tz + dz, BlockType.Leaves);
                if (Math.Abs(dx) <= 1 && Math.Abs(dz) <= 1) forestWorld.SetBlock(tx + dx, 9, tz + dz, BlockType.Leaves);
            }
        }
        MobSpecies[] flyers = { MobSpecies.Robin, MobSpecies.Cardinal, MobSpecies.BlueJay, MobSpecies.Goldfinch, MobSpecies.Crow, MobSpecies.Raven, MobSpecies.Owl };
        for (int s = 0; s < flyers.Length; s++)
        {
            MobSpecies sp = flyers[s];
            int startX = treeXs[s % treeXs.Length];
            int startZ = treeZs[s % treeZs.Length];
            var bird = new PassiveMob(new MobState(sp, new Vector3(startX + 0.5f, 10.0f, startZ + 0.5f), 0f, MobDefinitions.Get(sp).MaximumHealth), 200 + s * 31);
            int airOrPerch = 0;
            const int ticks = 600; // 30s
            for (int i = 0; i < ticks; i++)
            {
                bird.Update(forestWorld, 0.05f);
                if (bird.FlightState is BirdFlightState.Perched or BirdFlightState.Flying) airOrPerch++;
            }
            double ratio = airOrPerch / (double)ticks;
            double minRatio = sp is MobSpecies.Raven or MobSpecies.Owl ? 0.90 : 0.75;
            Check(ratio >= minRatio, $"{sp} spent only {ratio:P0} perched/flying (expected >= {minRatio:P0}).");
        }
    }

    private static void ZeroAllocationHotLoops()
    {
        var world = FlatWorld();
        var pop = new PassiveMobPopulation(world);
        MobSpecies[] testSpecies =
        {
            MobSpecies.Deer, MobSpecies.GrizzlyBear, MobSpecies.MountainGoat,
            MobSpecies.DesertFox, MobSpecies.MarshFrog, MobSpecies.Wolf,
            MobSpecies.Coyote, MobSpecies.Slime,
            MobSpecies.Tiger, MobSpecies.Rabbit, MobSpecies.Pheasant, MobSpecies.Turkey,
            MobSpecies.Robin, MobSpecies.Cardinal, MobSpecies.BlueJay, MobSpecies.Goldfinch,
            MobSpecies.Crow, MobSpecies.Raven, MobSpecies.Owl
        };
        for (int i = 0; i < testSpecies.Length; i++)
            Check(pop.TrySummon(testSpecies[i], new Vector3(4.5f + (i % 7) * 3.0f, 4f, 10.5f + (i / 7) * 3.5f)), $"Summon {testSpecies[i]} failed.");

        var fireflies = new FireflyParticles();
        var meshBuilder = new CuboidModelBuilder(128, 64);
        Vector3 player = new(16.5f, 4f, 18.5f);
        // Warm up caches, timers, flight/perch transitions, and JIT before measuring steady-state allocations.
        for (int i = 0; i < 120; i++)
        {
            pop.Update(0.05f, playerPosition: player);
            fireflies.Update(0.05f, world, player);
            meshBuilder.Clear();
            for (int m = 0; m < pop.Entities.Count; m++)
                PassiveMobModels.Append(meshBuilder, pop.Entities[m]);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 120; i++)
        {
            pop.Update(0.05f, playerPosition: player);
            fireflies.Update(0.05f, world, player);
            meshBuilder.Clear();
            for (int m = 0; m < pop.Entities.Count; m++)
                PassiveMobModels.Append(meshBuilder, pop.Entities[m]);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"Steady-state wildlife/Slime AI + Animator + Model Append + FireflyParticles allocated {allocated} bytes.");
    }

    private static void DesertBootsAndBirdRangeChecks()
    {
        // 1. Desert Boots speed boost on sand and sand-derived blocks (and zero boost on stone/grass or while crouching).
        static float MeasureTopSpeed(BlockType surface, ItemId boots, bool crouch = false, bool jumpAfterAccel = false)
        {
            var world = FlatWorld(surface);
            var inv = new Inventory();
            if (boots != default) inv.SetEquipment((int)ArmorSlot.Boots, new ItemStack(boots, 1));
            var player = new Player(new Vector3(4.5f, 4f, 24.5f), equipment: inv);
            // Settle onto ground first.
            for (int i = 0; i < 10; i++) player.Update(world, Vector3.Zero, false, 1f / 120f, crouch: crouch);
            // Accelerate along +X.
            for (int i = 0; i < 40; i++) player.Update(world, Vector3.UnitX, false, 1f / 120f, crouch: crouch);
            if (!jumpAfterAccel) return player.Velocity.X;
            // Jump off sand/surface and verify airborne momentum does not immediately collapse.
            player.Update(world, Vector3.UnitX, true, 1f / 120f, crouch: crouch);
            for (int i = 0; i < 10; i++) player.Update(world, Vector3.UnitX, false, 1f / 120f, crouch: crouch);
            return player.Velocity.X;
        }

        float expectedDesert = Player.MoveSpeed * Player.DesertBootsMultiplier;
        float expectedRunning = Player.MoveSpeed * Player.SprintMultiplier;
        Check(expectedDesert > expectedRunning + 1.0f, "Desert Boots multiplier must noticeably exceed Running Boots.");

        foreach (BlockType sandSurface in new[] { BlockType.Sand, BlockType.Sandstone, BlockType.Glass, BlockType.GlassSlab })
        {
            float desertSpeed = MeasureTopSpeed(sandSurface, WildlifeContent.DesertBoots);
            Check(desertSpeed >= expectedDesert - 0.1f, $"Desert Boots speed on {sandSurface} too low: {desertSpeed:F3} < {expectedDesert - 0.1f:F3}.");
        }

        foreach (BlockType normalSurface in new[] { BlockType.Stone, BlockType.Grass })
        {
            float desertOnNormal = MeasureTopSpeed(normalSurface, WildlifeContent.DesertBoots);
            Check(desertOnNormal <= Player.MoveSpeed + 0.05f, $"Desert Boots should not boost speed on {normalSurface}: {desertOnNormal:F3}.");
        }

        float crouchedOnSand = MeasureTopSpeed(BlockType.Sand, WildlifeContent.DesertBoots, crouch: true);
        Check(crouchedOnSand <= Player.MoveSpeed * 0.4f, $"Crouching on Sand should disable Desert Boots boost: {crouchedOnSand:F3}.");

        float airborneOnSand = MeasureTopSpeed(BlockType.Sand, WildlifeContent.DesertBoots, jumpAfterAccel: true);
        Check(airborneOnSand >= expectedDesert - 0.25f, $"Jumping off Sand should preserve Desert Boots momentum: {airborneOnSand:F3}.");

        // 2. Flying birds continue simulating past the old 32-block cutoff (e.g. 64 blocks away), while ground animals stay throttled.
        var birdWorld = new World(777, WorldSize.Small, false);
        birdWorld.Climate.VariedGeneration = false;
        for (int z = 0; z < 96; z++)
        for (int x = 0; x < 96; x++)
        {
            birdWorld.SetBlock(x, 0, z, BlockType.Bedrock);
            for (int y = 1; y < 4; y++) birdWorld.SetBlock(x, y, z, BlockType.Dirt);
        }
        var pop = new PassiveMobPopulation(birdWorld);
        Check(pop.TrySummon(MobSpecies.Crow, new Vector3(72.5f, 12f, 8.5f)), "Failed to summon Crow.");
        Check(pop.TrySummon(MobSpecies.Pig, new Vector3(72.5f, 4f, 10.5f)), "Failed to summon Pig.");
        PassiveMob crow = pop.Entities.Single(m => m.Species == MobSpecies.Crow);
        PassiveMob pig = pop.Entities.Single(m => m.Species == MobSpecies.Pig);
        crow.StartleToFlight(Vector3.UnitZ, birdWorld);
        Vector3 crowStart = crow.Position;
        Vector3 pigStart = pig.Position;
        Vector3 farPlayer = new(8.5f, 4f, 8.5f); // 64 blocks away from both mobs

        for (int i = 0; i < 30; i++)
            pop.Update(0.05f, playerPosition: farPlayer);

        Check(Vector3.Distance(crow.Position, crowStart) > 0.5f,
            $"Flying Crow at 64 blocks froze in midair (moved only {Vector3.Distance(crow.Position, crowStart):F3}m).");
        Check(Vector3.Distance(pig.Position, pigStart) < 0.01f,
            $"Ground Pig at 64 blocks should remain outside DefaultActiveRange (32m), moved {Vector3.Distance(pig.Position, pigStart):F3}m.");
    }

    private static void NuggetsAndDesertFoxMouthChecks()
    {
        // 1. Bidirectional 9:1 crafting recipes for Iron, Diamond, and Tungsten Nuggets.
        foreach (var (nugget, ingot, name) in new[]
        {
            (WildlifeContent.IronNugget, Items.IronIngot, "Iron"),
            (WildlifeContent.DiamondNugget, Items.Diamond, "Diamond"),
            (WildlifeContent.TungstenNugget, DeepContent.TungstenCarbideIngot, "Tungsten")
        })
        {
            var g2 = new CraftingGrid(2, CraftingStation.Standard);
            g2.SetSlot(0, new(ingot, 1));
            Check(g2.Preview.Item == nugget && g2.Preview.Count == 9, $"{name} ingot -> 9 nuggets failed.");
            var g3 = new CraftingGrid(3, CraftingStation.Standard);
            for (int i = 0; i < 9; i++) g3.SetSlot(i, new(nugget, 1));
            Check(g3.Preview.Item == ingot && g3.Preview.Count == 1, $"9 {name} nuggets -> ingot failed.");
        }

        // 2. Weighted Desert Fox mouth-item loot table (strictly Copper > Iron > Diamond > Tungsten).
        var rng = new Random(173173);
        var counts = new Dictionary<ItemId, int>();
        for (int i = 0; i < 20_000; i++)
        {
            var rolled = PassiveMobPopulation.RollDesertFoxMouthItem(rng);
            Check(PassiveMob.IsValidFoxMouthItem(rolled), $"Invalid fox mouth item rolled: {rolled}");
            Check(Items.IsSprite(rolled), $"Fox mouth item must have a sprite: {rolled}");
            counts[rolled] = counts.GetValueOrDefault(rolled) + 1;
        }
        int cFlint = counts.GetValueOrDefault(Items.Flint);
        int cBone = counts.GetValueOrDefault(Items.Bone);
        int cCopper = counts.GetValueOrDefault(WildlifeContent.CopperNugget);
        int cIron = counts.GetValueOrDefault(WildlifeContent.IronNugget);
        int cDiamond = counts.GetValueOrDefault(WildlifeContent.DiamondNugget);
        int cTungsten = counts.GetValueOrDefault(WildlifeContent.TungstenNugget);
        Check(cFlint > 0 && cBone > 0 && cCopper > cIron && cIron > cDiamond && cDiamond > cTungsten && cTungsten > 0,
            $"Desert fox nugget rarity order invalid: Flint={cFlint}, Bone={cBone}, Cu={cCopper}, Fe={cIron}, Dia={cDiamond}, W={cTungsten}");

        // 3. Compact multiplayer mouth-item encoding round-trips all 6 items + empty.
        foreach (var it in new[] { default, Items.Flint, Items.Bone, WildlifeContent.CopperNugget, WildlifeContent.IronNugget, WildlifeContent.DiamondNugget, WildlifeContent.TungstenNugget })
            Check(PassiveMob.DecodeFoxMouthItem(PassiveMob.EncodeFoxMouthItem(it)) == it, $"Fox mouth encoding mismatch for {it}");

        // 4. Right-click TryTakeFoxItem transfers item, emits FoxGrumble, sets discontent, spawns anger marks, never aggros.
        var world = FlatWorld(BlockType.Sand);
        var sounds = new MDSM.Audio.SoundEvents();
        world.Sounds = sounds;
        var pop = new PassiveMobPopulation(world);
        var drops = new DroppedItems(world);
        Check(pop.TrySummon(MobSpecies.DesertFox, new Vector3(12.5f, 4f, 12.5f)), "Summon DesertFox failed.");
        var fox = pop.Entities[0];
        fox.MouthItem = WildlifeContent.TungstenNugget;
        var inv = new Inventory();
        Check(pop.TryTakeFoxItem(fox, inv, drops), "TryTakeFoxItem failed.");
        Check(fox.MouthItem == default, "Fox MouthItem was not cleared after taking.");
        Check(inv[0].Item == WildlifeContent.TungstenNugget && inv[0].Count == 1, "Taken fox item did not enter inventory.");
        Check(fox.DiscontentSeconds > 0f && !fox.IsAggro, "Taking fox item should make fox discontented without aggro.");
        bool sawGrumble = false;
        while (sounds.TryDequeue(out var ev))
            if (MDSM.Audio.SoundCatalog.Groups[ev.Group].Kind == MDSM.Audio.SoundKind.FoxGrumble) sawGrumble = true;
        Check(sawGrumble, "Taking fox item did not emit FoxGrumble SFX.");

        // 5. FoxDiscontentParticles spawns active anger-vein marks while DiscontentSeconds > 0.
        var marks = new FoxDiscontentParticles();
        for (int i = 0; i < 6; i++) marks.Update(0.08f, fox.Position + Vector3.UnitZ * 3f, pop);
        Check(marks.ActiveCount > 0, "FoxDiscontentParticles did not spawn anger marks for discontented fox.");

        // 6. Full inventory drops taken item safely on ground.
        fox.MouthItem = WildlifeContent.DiamondNugget;
        for (int i = 0; i < Inventory.SlotCount; i++) inv.SetSlot(i, new(Items.Stick, 64));
        Check(pop.TryTakeFoxItem(fox, inv, drops), "TryTakeFoxItem failed with full inventory.");
        Check(drops.Entities.Any(d => d.Item == WildlifeContent.DiamondNugget), "Full inventory did not drop taken fox item.");

        // 7. Killing empty-mouth fox drops no bonus nuggets/flint/bones; holding item drops exact held item.
        int beforeDrops = drops.Entities.Count;
        Check(pop.Hit(fox, 100, fox.Position + Vector3.UnitX, drops), "Kill empty-mouth fox failed.");
        Check(drops.Entities.Skip(beforeDrops).All(d => !PassiveMob.IsValidFoxMouthItem(d.Item)),
            "Empty-mouth DesertFox should not drop bonus scavenged items.");

        Check(pop.TrySummon(MobSpecies.DesertFox, new Vector3(14.5f, 4f, 12.5f)), "Summon second DesertFox failed.");
        var fox2 = pop.Entities[^1];
        fox2.MouthItem = WildlifeContent.IronNugget;

        // 8. AppendFoxMouthItem emits 12 finite vertices near snout for both Page 0 and Page 1 items.
        var mesh = new CuboidModelBuilder(TextureAtlas.ItemAtlasSize, TextureAtlas.ItemAtlasSize);
        foreach (var testItem in new[] { WildlifeContent.CopperNugget, WildlifeContent.TungstenNugget })
        {
            fox2.MouthItem = testItem;
            mesh.Clear();
            PassiveMobModels.AppendFoxMouthItem(mesh, fox2);
            Check(mesh.Count == ItemSpriteGeometry.VertexCount, $"Expected {ItemSpriteGeometry.VertexCount} mouth vertices for {testItem}, got {mesh.Count}.");
            for (int v = 0; v < mesh.Count; v++)
            {
                var p = mesh.Vertices[v].Position;
                Check(float.IsFinite(p.LengthSquared()) && Vector3.Distance(p, fox2.Position) < 1.5f,
                    $"Mouth item vertex out of bounds: {p}");
            }
        }

        // 9. Persistence round-trip preserves MouthItem via MobState/StreamingJson.
        fox2.MouthItem = WildlifeContent.IronNugget;
        var cap = fox2.CaptureState();
        Check(cap.MouthItem == WildlifeContent.IronNugget, "CaptureState dropped fox MouthItem.");
        byte[] json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new[] { cap }, MDSM.Persistence.StreamingJson.Options);
        var restored = System.Text.Json.JsonSerializer.Deserialize<MobState[]>(json, MDSM.Persistence.StreamingJson.Options);
        Check(restored != null && restored.Length == 1 && restored[0].MouthItem == WildlifeContent.IronNugget,
            "StreamingJson lost fox MouthItem.");

        // Killing fox2 while holding IronNugget drops that exact item and clears MouthItem.
        beforeDrops = drops.Entities.Count;
        Check(pop.Hit(fox2, 100, fox2.Position + Vector3.UnitX, drops), "Kill fox2 failed.");
        Check(drops.Entities.Skip(beforeDrops).Count(d => d.Item == WildlifeContent.IronNugget) == 1,
            "Killing DesertFox holding IronNugget did not drop exact mouth item.");
        Check(fox2.MouthItem == default, "Killed fox MouthItem was not cleared.");
    }
}
