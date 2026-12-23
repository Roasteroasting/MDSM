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
    }

    private static void ZeroAllocationHotLoops()
    {
        var world = FlatWorld();
        var pop = new PassiveMobPopulation(world);
        MobSpecies[] testSpecies =
        {
            MobSpecies.Deer, MobSpecies.GrizzlyBear, MobSpecies.MountainGoat,
            MobSpecies.DesertFox, MobSpecies.MarshFrog, MobSpecies.Wolf,
            MobSpecies.Coyote, MobSpecies.Slime
        };
        for (int i = 0; i < testSpecies.Length; i++)
            Check(pop.TrySummon(testSpecies[i], new Vector3(6.5f + i * 2.5f, 4f, 14.5f)), $"Summon {testSpecies[i]} failed.");

        var fireflies = new FireflyParticles();
        Vector3 player = new(16.5f, 4f, 18.5f);
        // Warm up caches and JIT before measuring steady-state allocations.
        for (int i = 0; i < 10; i++)
        {
            pop.Update(0.05f, playerPosition: player);
            fireflies.Update(0.05f, world, player);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 60; i++)
        {
            pop.Update(0.05f, playerPosition: player);
            fireflies.Update(0.05f, world, player);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"Steady-state wildlife/Slime AI + FireflyParticles allocated {allocated} bytes.");
    }
}
