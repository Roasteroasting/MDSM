using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Microsoft.Xna.Framework;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class DepthHeatChecks
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    public static int Run()
    {
        try
        {
            Fast();
            Console.WriteLine("PASS: Depth/heat engine, environmental hazards, flammable ignition, dropped item burning, machine overheating, and slime pet AI.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    public static void Fast()
    {
        LayerBoundariesAndMetadata();
        WoodToolAndArmorPenalties();
        ArmorHeatProtectionDotDurabilityAndPartialMitigation();
        ToolDurabilityScaling();
        FlammableBlocksBelowZero();
        DroppedItemBurningAndHeatProofHook();
        PoweredMachineOverheatVsNonPoweredStations();
        SlimePetAiAndHeatImmunity();
    }

    private static void WithTempDir(Action<string> action)
    {
        string parent = Path.GetFullPath(AppContext.BaseDirectory);
        string path = Path.Combine(parent, ".depth-heat-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try { action(path); }
        finally
        {
            if (Path.GetDirectoryName(Path.GetFullPath(path)) != Path.TrimEndingDirectorySeparator(parent))
                throw new InvalidOperationException("Unsafe depth-heat test cleanup path.");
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
                throw new TimeoutException($"Section streaming stalled at {center}.");
            Thread.Sleep(1);
        } while (!done());
    }

    private static void EquipFullArmor(Inventory inv, ArmorMaterial material)
    {
        inv.SetEquipment((int)ArmorSlot.Helmet, new ItemStack(Items.Armor(material, ArmorSlot.Helmet), 1));
        inv.SetEquipment((int)ArmorSlot.Chestplate, new ItemStack(Items.Armor(material, ArmorSlot.Chestplate), 1));
        inv.SetEquipment((int)ArmorSlot.Leggings, new ItemStack(Items.Armor(material, ArmorSlot.Leggings), 1));
        inv.SetEquipment((int)ArmorSlot.Boots, new ItemStack(Items.Armor(material, ArmorSlot.Boots), 1));
    }

    private static int TotalArmorDurability(Inventory inv)
    {
        int total = 0;
        for (int i = 0; i < 4; i++)
            if (!inv.Equipped(i).IsEmpty) total += inv.Equipped(i).Durability;
        return total;
    }

    private static GameSession CreateStreamedSession(string dir, SectionCoord center, GameMode mode = GameMode.Survival)
    {
        var world = World.OpenStreamed(173, Path.Combine(dir, "regions"), loaded: 2, render: 0, simulation: 0, generatorVersion: 6);
        world.SetOrigin(0, 0);
        world.SavedGameMode = mode;
        world.SavedDifficulty = Difficulty.Normal;
        PumpSection(world, center, () => world.IsLoaded(new Point3(center.BlockX + 4, center.BlockY + 4, center.BlockZ + 4)));
        var save = new WorldSave(world, "DepthHeat", new Vector3(center.BlockX + 4.5f, center.BlockY + 4f, center.BlockZ + 4.5f), 0f, 0f, new Inventory());
        var session = new GameSession("dh-test", save);
        session.ApplySettings(new GameSettings { GameMode = mode, Difficulty = Difficulty.Normal });
        return session;
    }

    private static void LayerBoundariesAndMetadata()
    {
        Require(DepthHeatSystem.Layers.Count == 9, $"Expected 9 depth layers, got {DepthHeatSystem.Layers.Count}.");

        var cases = new (int Y, string Name, bool HasHeat, HeatTier MinArmor, HeatTier MinTool, float BurnSeconds)[]
        {
            (64,    "Surface / Crust",    false, HeatTier.None,                   HeatTier.None,                   float.PositiveInfinity),
            (0,     "Surface / Crust",    false, HeatTier.None,                   HeatTier.None,                   float.PositiveInfinity),
            (-1,    "Mantle Layer 1",     true,  HeatTier.Iron,                   HeatTier.Stone,                  30f),
            (-127,  "Mantle Layer 1",     true,  HeatTier.Iron,                   HeatTier.Stone,                  30f),
            (-128,  "Mantle Layer 2",     true,  HeatTier.Diamond,                HeatTier.Iron,                   20f),
            (-255,  "Mantle Layer 2",     true,  HeatTier.Diamond,                HeatTier.Iron,                   20f),
            (-256,  "Mantle Layer 3",     true,  HeatTier.Obsidian,               HeatTier.Diamond,                10f),
            (-383,  "Mantle Layer 3",     true,  HeatTier.Obsidian,               HeatTier.Diamond,                10f),
            (-384,  "Mantle Layer 4",     true,  HeatTier.Titanium,               HeatTier.Obsidian,               5f),
            (-511,  "Mantle Layer 4",     true,  HeatTier.Titanium,               HeatTier.Obsidian,               5f),
            (-512,  "Mantle Layer 5",     true,  HeatTier.HardenedSteel,          HeatTier.Titanium,               3f),
            (-639,  "Mantle Layer 5",     true,  HeatTier.HardenedSteel,          HeatTier.Titanium,               3f),
            (-640,  "Outer Core Layer 1", true,  HeatTier.Tantalum,               HeatTier.HardenedSteel,          1f),
            (-767,  "Outer Core Layer 1", true,  HeatTier.Tantalum,               HeatTier.HardenedSteel,          1f),
            (-768,  "Outer Core Layer 2", true,  HeatTier.TungstenCarbide,        HeatTier.Tantalum,               0f),
            (-895,  "Outer Core Layer 2", true,  HeatTier.TungstenCarbide,        HeatTier.Tantalum,               0f),
            (-896,  "Inner Core",         true,  HeatTier.TantalumHafniumCarbide, HeatTier.TantalumHafniumCarbide, 0f),
            (-1024, "Inner Core",         true,  HeatTier.TantalumHafniumCarbide, HeatTier.TantalumHafniumCarbide, 0f),
            (-1500, "Inner Core",         true,  HeatTier.TantalumHafniumCarbide, HeatTier.TantalumHafniumCarbide, 0f),
        };

        foreach (var c in cases)
        {
            var layer = DepthHeatSystem.GetLayerAtY(c.Y);
            Require(layer.Name == c.Name, $"Y={c.Y} name mismatch: got '{layer.Name}', expected '{c.Name}'.");
            Require(layer.HasHeat == c.HasHeat, $"Y={c.Y} HasHeat mismatch.");
            Require(layer.MinArmorHeatTier == c.MinArmor, $"Y={c.Y} MinArmor mismatch: got {layer.MinArmorHeatTier}, expected {c.MinArmor}.");
            Require(layer.MinToolHeatTier == c.MinTool, $"Y={c.Y} MinTool mismatch: got {layer.MinToolHeatTier}, expected {c.MinTool}.");
            Require(float.IsPositiveInfinity(c.BurnSeconds) ? float.IsPositiveInfinity(layer.ItemBurnSeconds) : MathF.Abs(layer.ItemBurnSeconds - c.BurnSeconds) < 1e-4f,
                $"Y={c.Y} ItemBurnSeconds mismatch: got {layer.ItemBurnSeconds}, expected {c.BurnSeconds}.");
        }

        // Visual intensity ramp: 0 at y >= 0, monotonically increasing to 1 at y <= -1024.
        Require(DepthHeatSystem.GetHeatVisualIntensity(64) == 0f, "Surface visual intensity must be 0.");
        Require(DepthHeatSystem.GetHeatVisualIntensity(0) == 0f, "y=0 visual intensity must be 0.");
        float prev = 0f;
        foreach (int y in new[] { -1, -8, -16, -24, -64, -128, -256, -512, -768, -1024 })
        {
            float v = DepthHeatSystem.GetHeatVisualIntensity(y);
            Require(v > prev && v <= 1f, $"Visual intensity not strictly increasing at y={y}: {prev} -> {v}.");
            prev = v;
        }
        Require(MathF.Abs(DepthHeatSystem.GetHeatVisualIntensity(-1024) - 1f) < 1e-5f, "Visual intensity at y=-1024 must be 1.");
        Require(MathF.Abs(DepthHeatSystem.GetHeatVisualIntensity(-1500) - 1f) < 1e-5f, "Visual intensity below -1024 must clamp to 1.");

        // Item HeatTier mappings.
        Require(DepthHeatSystem.GetItemHeatTier(Items.Tool(ToolTier.Wood, ToolKind.Pickaxe)) == HeatTier.Wood, "Wood pickaxe HeatTier.");
        Require(DepthHeatSystem.GetItemHeatTier(Items.Tool(ToolTier.Stone, ToolKind.Axe)) == HeatTier.Stone, "Stone axe HeatTier.");
        Require(DepthHeatSystem.GetItemHeatTier(Items.Tool(ToolTier.Iron, ToolKind.Sword)) == HeatTier.Iron, "Iron sword HeatTier.");
        Require(DepthHeatSystem.GetItemHeatTier(Items.Tool(ToolTier.Diamond, ToolKind.Shovel)) == HeatTier.Diamond, "Diamond shovel HeatTier.");
        Require(DepthHeatSystem.GetItemHeatTier(Items.Tool(ToolTier.Obsidian, ToolKind.Hoe)) == HeatTier.Obsidian, "Obsidian hoe HeatTier.");
        Require(DepthHeatSystem.GetItemHeatTier(Items.Shears) == HeatTier.Iron, "Shears HeatTier.");
        Require(DepthHeatSystem.GetItemHeatTier(Items.FlintAndSteel) == HeatTier.Iron, "Flint and Steel HeatTier.");
        Require(DepthHeatSystem.GetItemHeatTier(GlassConstruction.Cutter) == HeatTier.Iron, "Glass Cutter HeatTier.");
        Require(DepthHeatSystem.GetItemHeatTier(Items.Bow) == HeatTier.None, "Bow must not have Wood HeatTier.");
        Require(DepthHeatSystem.GetItemHeatTier(Items.RunningBoots) == HeatTier.Iron, "Running Boots must inherit Iron HeatTier.");
        Require(DepthHeatSystem.GetItemHeatTier(Items.Armor(ArmorMaterial.Leather, ArmorSlot.Helmet)) == HeatTier.None, "Leather helmet HeatTier.");
        Require(DepthHeatSystem.GetItemHeatTier(Items.Armor(ArmorMaterial.Wood, ArmorSlot.Chestplate)) == HeatTier.Wood, "Wood chestplate HeatTier.");
        Require(DepthHeatSystem.GetItemHeatTier(Items.Armor(ArmorMaterial.Stone, ArmorSlot.Leggings)) == HeatTier.Stone, "Stone leggings HeatTier.");
        Require(DepthHeatSystem.GetItemHeatTier(Items.Armor(ArmorMaterial.Iron, ArmorSlot.Boots)) == HeatTier.Iron, "Iron boots HeatTier.");
        Require(DepthHeatSystem.GetItemHeatTier(Items.Armor(ArmorMaterial.Diamond, ArmorSlot.Helmet)) == HeatTier.Diamond, "Diamond helmet HeatTier.");
        Require(DepthHeatSystem.GetItemHeatTier(Items.Armor(ArmorMaterial.Obsidian, ArmorSlot.Chestplate)) == HeatTier.Obsidian, "Obsidian chestplate HeatTier.");
        Require(DepthHeatSystem.GetItemHeatTier(WildlifeContent.FurCoat) == HeatTier.None, "Fur coat HeatTier.");
        Require(DepthHeatSystem.GetItemHeatTier(WildlifeContent.DesertBoots) == HeatTier.None, "Desert boots HeatTier.");
        Require(DepthHeatSystem.IsWoodTool(Items.Tool(ToolTier.Wood, ToolKind.Pickaxe)), "IsWoodTool true for wooden pickaxe.");
        Require(!DepthHeatSystem.IsWoodTool(Items.Bow), "IsWoodTool false for bow.");
        Require(DepthHeatSystem.IsWoodArmor(Items.Armor(ArmorMaterial.Wood, ArmorSlot.Boots)), "IsWoodArmor true for wood boots.");
        Require(!DepthHeatSystem.IsWoodArmor(Items.Armor(ArmorMaterial.Iron, ArmorSlot.Boots)), "IsWoodArmor false for iron boots.");
    }

    private static void WoodToolAndArmorPenalties() => WithTempDir(dir =>
    {
        // Wood tools break instantly on use below y = 0 via WearSelectedAtDepth, MiningController, CombatController, and FarmingSimulation.Till.
        foreach (ToolKind kind in new[] { ToolKind.Pickaxe, ToolKind.Axe, ToolKind.Sword, ToolKind.Shovel, ToolKind.Hoe })
        {
            var inv = new Inventory();
            ItemId broken = default;
            inv.EquipmentBroken += id => broken = id;
            var tool = Items.Tool(ToolTier.Wood, kind);
            inv.SetSlot(0, new ItemStack(tool, 1));
            inv.WearSelectedAtDepth(5);
            Require(!inv.Selected.IsEmpty && inv.Selected.Durability == Items.Get(tool).Durability - 1,
                $"Above y=0 {kind} should only lose 1 durability.");
            Require(broken == default, $"Above y=0 {kind} should not break.");

            inv.WearSelectedAtDepth(-1);
            Require(inv.Selected.IsEmpty && broken == tool, $"Below y=0 {kind} must break instantly and raise EquipmentBroken.");
        }

        var session = CreateStreamedSession(dir, new SectionCoord(0, -1, 0));
        try
        {
            var world = session.World;
            // Clear a tiny room at y = -10.
            for (int x = 2; x <= 8; x++)
            for (int z = 2; z <= 8; z++)
            {
                world.SetBlock(x, -11, z, BlockType.Stone);
                for (int y = -10; y <= -8; y++) world.SetBlock(x, y, z, BlockType.Air);
            }

            // MiningController with wooden pickaxe & wooden hoe below y = 0.
            foreach (ToolKind kind in new[] { ToolKind.Pickaxe, ToolKind.Hoe })
            {
                world.SetBlock(4, -10, 4, BlockType.Dirt);
                var mining = new MiningController(1);
                var inv = new Inventory();
                inv.SetSlot(0, new ItemStack(Items.Tool(ToolTier.Wood, kind), 1));
                var hit = new BlockHit(new Point3(4, -10, 4), new Point3(0, 1, 0), 2f);
                bool broke = false;
                for (int i = 0; i < 120 && !broke; i++)
                    broke = mining.Update(world, session.Items, hit, true, 0.05f, inv, false);
                Require(broke && inv.Selected.IsEmpty, $"Mining below y=0 with wooden {kind} did not break tool instantly.");
            }

            // CombatController with wooden sword below y = 0.
            world.SetBlock(5, -10, 5, BlockType.Air);
            var mobs = new PassiveMobPopulation(world);
            Require(mobs.TrySummon(MobSpecies.Pig, new Vector3(5.5f, -10f, 5.5f)), "Failed to summon pig.");
            var combat = new CombatController();
            var combatInv = new Inventory();
            combatInv.SetSlot(0, new ItemStack(Items.Tool(ToolTier.Wood, ToolKind.Sword), 1));
            session.Player.SetAbsolute(new WorldPosition(5.5, -10.0, 3.5));
            Vector3 toPig = (new Vector3(5.5f, -9.5f, 5.5f) - session.Player.EyePosition);
            combat.Update(world, mobs, session.Items, new MiningController(1),
                session.Player.EyePosition, toPig, null, true, 0.05f, combatInv, player: session.Player);
            Require(combat.Target != null, "Combat raycast missed the test pig.");
            Require(combatInv.Selected.IsEmpty, "Combat below y=0 with wooden sword did not break it instantly.");

            // FarmingSimulation.Till with wooden hoe below y = 0.
            world.SetBlock(6, -10, 6, BlockType.Dirt);
            world.SetBlock(6, -9, 6, BlockType.Air);
            var hoeInv = new Inventory();
            hoeInv.SetSlot(0, new ItemStack(Items.Tool(ToolTier.Wood, ToolKind.Hoe), 1));
            Require(world.Farming.Till(new Point3(6, -10, 6), hoeInv, false), "Till below y=0 failed.");
            Require(hoeInv.Selected.IsEmpty, "Tilling below y=0 with wooden hoe did not break it instantly.");

            // Wood armor ignites player below y = 0 (any single piece).
            foreach (ArmorSlot slot in new[] { ArmorSlot.Helmet, ArmorSlot.Chestplate, ArmorSlot.Leggings, ArmorSlot.Boots })
            {
                for (int s = 0; s < 4; s++) session.Inventory.SetEquipment(s, default);
                session.Inventory.SetEquipment((int)slot, new ItemStack(Items.Armor(ArmorMaterial.Wood, slot), 1));
                session.Player.Burning.Reset();
                session.Player.SetAbsolute(new WorldPosition(4.5, -10.0, 4.5));
                session.Hazards.Update(session, 0.05f);
                Require(session.Player.Burning.Remaining > 0, $"Wearing Wood {slot} below y=0 did not ignite player.");

                // Above y = 0 should not ignite.
                session.Player.Burning.Reset();
                session.Player.SetAbsolute(new WorldPosition(4.5, 5.0, 4.5));
                session.Hazards.Update(session, 0.05f);
                Require(session.Player.Burning.Remaining == 0, $"Wearing Wood {slot} above y=0 must not ignite player.");
            }

            // Creative mode ignores Wood armor ignition.
            session.ApplySettings(new GameSettings { GameMode = GameMode.Creative, Difficulty = Difficulty.Normal });
            session.Player.SetAbsolute(new WorldPosition(4.5, -10.0, 4.5));
            session.Hazards.Update(session, 0.5f);
            Require(session.Player.Burning.Remaining == 0, "Creative player should not ignite from Wood armor.");
        }
        finally
        {
            session.World.ChunkLifecycle?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    });

    private static void ArmorHeatProtectionDotDurabilityAndPartialMitigation() => WithTempDir(dir =>
    {
        var session = CreateStreamedSession(dir, new SectionCoord(0, -10, 0)); // y = -160..-145
        try
        {
            var world = session.World;

            // Clear small chambers to avoid solid/water contact.
            void ClearAt(int y)
            {
                for (int x = 3; x <= 6; x++)
                for (int z = 3; z <= 6; z++)
                for (int dy = -1; dy <= 3; dy++)
                    world.SetBlock(x, y + dy, z, dy == -1 ? BlockType.Stone : BlockType.Air);
            }

            // 1. Full Iron in Mantle Layer 1 (y = -50): protected, 0 damage, 0 durability drain.
            var ironInv = new Inventory();
            EquipFullArmor(ironInv, ArmorMaterial.Iron);
            var ironPlayer = new Player(new Vector3(4.5f, -50f, 4.5f), Player.MaximumHealth, ironInv);
            ironPlayer.Bind(world);
            Require(DepthHeatSystem.IsPlayerProtectedAtY(ironPlayer, -50), "Full Iron must protect in Mantle Layer 1.");
            var tracker = default(DepthHeatTracker);
            int ironBefore = TotalArmorDurability(ironInv);
            DepthHeatSystem.UpdatePlayerHeat(ironPlayer, world, ref tracker, 10.0, out bool worn);
            Require(!worn && ironPlayer.HealthValue == Player.MaximumHealth && TotalArmorDurability(ironInv) == ironBefore,
                "Full Iron in Mantle Layer 1 should take 0 heat damage and 0 durability drain.");

            // 2. Missing 1 Iron piece in Mantle Layer 1: unprotected, takes DoT & drain, less than unarmored.
            var partialInv = new Inventory();
            EquipFullArmor(partialInv, ArmorMaterial.Iron);
            partialInv.SetEquipment((int)ArmorSlot.Helmet, default);
            var partialPlayer = new Player(new Vector3(4.5f, -50f, 4.5f), Player.MaximumHealth, partialInv);
            partialPlayer.Bind(world);
            Require(!DepthHeatSystem.IsPlayerProtectedAtY(partialPlayer, -50), "Missing helmet must leave player unprotected in Mantle Layer 1.");
            var unarmoredPlayer = new Player(new Vector3(4.5f, -50f, 4.5f), Player.MaximumHealth, new Inventory());
            unarmoredPlayer.Bind(world);
            var tPartial = default(DepthHeatTracker);
            var tUnarmored = default(DepthHeatTracker);
            int partialDurBefore = TotalArmorDurability(partialInv);
            DepthHeatSystem.UpdatePlayerHeat(partialPlayer, world, ref tPartial, 6.0, out bool partialWorn);
            DepthHeatSystem.UpdatePlayerHeat(unarmoredPlayer, world, ref tUnarmored, 6.0, out _);
            double partialDmg = Player.MaximumHealth - partialPlayer.HealthValue;
            double unarmoredDmg = Player.MaximumHealth - unarmoredPlayer.HealthValue;
            Require(partialDmg > 0 && unarmoredDmg > 0, "Unprotected players must take heat DoT.");
            Require(partialDmg < unarmoredDmg, $"Partial Iron ({partialDmg:F2}) should hurt less than unarmored ({unarmoredDmg:F2}).");
            Require(partialWorn && TotalArmorDurability(partialInv) < partialDurBefore, "Insufficient armor must lose durability over time.");

            // 3. Full Iron in Mantle Layer 2 (y = -150, requires Diamond): unprotected, partial mitigation vs unarmored.
            ClearAt(-150);
            var ironM2Inv = new Inventory();
            EquipFullArmor(ironM2Inv, ArmorMaterial.Iron);
            var ironM2 = new Player(new Vector3(4.5f, -150f, 4.5f), Player.MaximumHealth, ironM2Inv);
            ironM2.Bind(world);
            var nakedM2 = new Player(new Vector3(4.5f, -150f, 4.5f), Player.MaximumHealth, new Inventory());
            nakedM2.Bind(world);
            Require(!DepthHeatSystem.IsPlayerProtectedAtY(ironM2, -150), "Iron must be insufficient in Mantle Layer 2.");
            var tIronM2 = default(DepthHeatTracker);
            var tNakedM2 = default(DepthHeatTracker);
            int ironM2DurBefore = TotalArmorDurability(ironM2Inv);
            DepthHeatSystem.UpdatePlayerHeat(ironM2, world, ref tIronM2, 4.0, out bool ironM2Worn);
            DepthHeatSystem.UpdatePlayerHeat(nakedM2, world, ref tNakedM2, 4.0, out _);
            double ironM2Dmg = Player.MaximumHealth - ironM2.HealthValue;
            double nakedM2Dmg = Player.MaximumHealth - nakedM2.HealthValue;
            Require(ironM2Dmg > 0 && ironM2Dmg < nakedM2Dmg * 0.75,
                $"Full Iron in Mantle Layer 2 ({ironM2Dmg:F2}) should mitigate substantially vs unarmored ({nakedM2Dmg:F2}).");
            Require(ironM2Worn && TotalArmorDurability(ironM2Inv) < ironM2DurBefore, "Full Iron in Mantle Layer 2 must drain durability.");

            // 4. Full Diamond in Mantle Layer 2: protected.
            var diaInv = new Inventory();
            EquipFullArmor(diaInv, ArmorMaterial.Diamond);
            var diaPlayer = new Player(new Vector3(4.5f, -150f, 4.5f), Player.MaximumHealth, diaInv);
            diaPlayer.Bind(world);
            var tDia = default(DepthHeatTracker);
            int diaDurBefore = TotalArmorDurability(diaInv);
            DepthHeatSystem.UpdatePlayerHeat(diaPlayer, world, ref tDia, 10.0, out bool diaWorn);
            Require(!diaWorn && diaPlayer.HealthValue == Player.MaximumHealth && TotalArmorDurability(diaInv) == diaDurBefore,
                "Full Diamond in Mantle Layer 2 must be protected.");

            // 5. Full Obsidian in Mantle Layer 3 (protected) vs Mantle Layer 4 (unprotected, mitigated).
            var obsInv = new Inventory();
            EquipFullArmor(obsInv, ArmorMaterial.Obsidian);
            var obsPlayer = new Player(new Vector3(4.5f, -300f, 4.5f), Player.MaximumHealth, obsInv);
            obsPlayer.Bind(world);
            Require(DepthHeatSystem.IsPlayerProtectedAtY(obsPlayer, -300), "Full Obsidian must protect in Mantle Layer 3.");
            Require(!DepthHeatSystem.IsPlayerProtectedAtY(obsPlayer, -400), "Full Obsidian must be insufficient in Mantle Layer 4.");
            var m4Layer = DepthHeatSystem.GetLayerAtY(-400);
            double obsDmg = DepthHeatSystem.ComputeHeatDamage(obsPlayer, m4Layer);
            double rawDmg = DepthHeatSystem.ComputeHeatDamage(new Player(Vector3.Zero, Player.MaximumHealth, new Inventory()), m4Layer);
            Require(obsDmg > 0 && obsDmg < rawDmg, "Obsidian in Mantle Layer 4 should partially mitigate damage.");

            // 6. Creative & invulnerable players take 0 damage and 0 drain at y = -900.
            var creativeInv = new Inventory();
            EquipFullArmor(creativeInv, ArmorMaterial.Iron);
            var creativePlayer = new Player(new Vector3(4.5f, -900f, 4.5f), Player.MaximumHealth, creativeInv)
            {
                Settings = new GameSettings { GameMode = GameMode.Creative }
            };
            creativePlayer.Bind(world);
            var tCreative = default(DepthHeatTracker);
            int creativeDurBefore = TotalArmorDurability(creativeInv);
            DepthHeatSystem.UpdatePlayerHeat(creativePlayer, world, ref tCreative, 10.0, out bool creativeWorn);
            Require(!creativeWorn && creativePlayer.HealthValue == Player.MaximumHealth && TotalArmorDurability(creativeInv) == creativeDurBefore,
                "Creative player must take 0 heat damage and 0 armor drain.");

            var invulnInv = new Inventory();
            EquipFullArmor(invulnInv, ArmorMaterial.Iron);
            var invulnPlayer = new Player(new Vector3(4.5f, -900f, 4.5f), Player.MaximumHealth, invulnInv);
            invulnPlayer.Bind(world);
            invulnPlayer.TakeDamage(0.01, invulnerability: true, bypassArmor: true, invulnerabilitySeconds: 5.0);
            double hpAfterHit = invulnPlayer.HealthValue;
            int invulnDurBefore = TotalArmorDurability(invulnInv);
            var tInvuln = default(DepthHeatTracker);
            DepthHeatSystem.UpdatePlayerHeat(invulnPlayer, world, ref tInvuln, 10.0, out bool invulnWorn);
            Require(!invulnWorn && invulnPlayer.HealthValue == hpAfterHit && TotalArmorDurability(invulnInv) == invulnDurBefore,
                "Invulnerable player must take 0 heat damage and 0 armor drain.");
        }
        finally
        {
            session.World.ChunkLifecycle?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    });

    private static void ToolDurabilityScaling() => WithTempDir(dir =>
    {
        ItemId stonePick = Items.Tool(ToolTier.Stone, ToolKind.Pickaxe);
        ItemId ironPick = Items.Tool(ToolTier.Iron, ToolKind.Pickaxe);
        ItemId obsidianPick = Items.Tool(ToolTier.Obsidian, ToolKind.Pickaxe);

        Require(DepthHeatSystem.GetToolDurabilityMultiplier(stonePick, 10) == 1, "Surface multiplier must be 1.");
        Require(DepthHeatSystem.GetToolDurabilityMultiplier(stonePick, -50) == 1, "Stone in Mantle 1 (min Stone) must be 1x.");
        Require(DepthHeatSystem.GetToolDurabilityMultiplier(stonePick, -150) == 2, "Stone in Mantle 2 (1 below Iron) must be 2x.");
        Require(DepthHeatSystem.GetToolDurabilityMultiplier(stonePick, -300) == 4, "Stone in Mantle 3 (2 below Diamond) must be 4x.");
        Require(DepthHeatSystem.GetToolDurabilityMultiplier(stonePick, -400) == 6, "Stone in Mantle 4 (3 below Obsidian) must be 6x.");
        Require(DepthHeatSystem.GetToolDurabilityMultiplier(ironPick, -300) == 2, "Iron in Mantle 3 (1 below Diamond) must be 2x.");
        Require(DepthHeatSystem.GetToolDurabilityMultiplier(ironPick, -400) == 4, "Iron in Mantle 4 (2 below Obsidian) must be 4x.");
        Require(DepthHeatSystem.GetToolDurabilityMultiplier(ironPick, -550) == 6, "Iron in Mantle 5 (3 below Titanium) must be 6x.");
        Require(DepthHeatSystem.GetToolDurabilityMultiplier(obsidianPick, -950) == 10, "Obsidian in Inner Core (5 below THC) must be 10x.");

        // Live MiningController verification at y = -150 (2x), -300 (4x), -400 (6x).
        var session = CreateStreamedSession(dir, new SectionCoord(0, -10, 0));
        try
        {
            var world = session.World;
            foreach (var (y, expectedLoss) in new[] { (-150, 2), (-300, 4), (-400, 6) })
            {
                PumpSection(world, SectionCoord.At(4, y, 4), () => world.IsLoaded(new Point3(4, y, 4)));
                world.SetBlock(4, y, 4, BlockType.Dirt);
                var mining = new MiningController(1);
                var inv = new Inventory();
                inv.SetSlot(0, new ItemStack(stonePick, 1));
                int before = inv.Selected.Durability;
                var hit = new BlockHit(new Point3(4, y, 4), new Point3(0, 1, 0), 2f);
                bool broke = false;
                for (int i = 0; i < 60 && !broke; i++)
                    broke = mining.Update(world, session.Items, hit, true, 0.05f, inv, false);
                Require(broke, $"Failed to mine dirt at y={y}.");
                Require(before - inv.Selected.Durability == expectedLoss,
                    $"Stone pickaxe at y={y} lost {before - inv.Selected.Durability} durability instead of {expectedLoss}.");
            }
        }
        finally
        {
            session.World.ChunkLifecycle?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    });

    private static void FlammableBlocksBelowZero() => WithTempDir(dir =>
    {
        var session = CreateStreamedSession(dir, new SectionCoord(0, -1, 0));
        try
        {
            var world = session.World;
            // Clear a large non-flammable stone chamber at y = -12..-8.
            for (int x = 1; x <= 14; x++)
            for (int z = 1; z <= 14; z++)
            for (int y = -12; y <= -8; y++)
                world.SetBlock(x, y, z, y == -12 ? BlockType.Stone : BlockType.Air);

            // Place flammable test blocks spaced apart with air on top.
            var flammables = new (Point3 Cell, BlockType Block)[]
            {
                (new Point3(3, -11, 3), BlockType.WoodenPlanks),
                (new Point3(7, -11, 3), BlockType.WoodLog),
                (new Point3(11, -11, 3), WoodContent.Families[0].Leaves),
                (new Point3(3, -11, 7), BlockType.WhiteWool),
            };
            foreach (var (cell, block) in flammables)
                world.SetBlock(cell.X, cell.Y, cell.Z, block);

            // Also place a non-flammable stone block at y = -11.
            var stoneCell = new Point3(11, -11, 11);
            world.SetBlock(stoneCell.X, stoneCell.Y, stoneCell.Z, BlockType.Stone);

            // Tick fire simulation enough for heat ignition delay (0.5s).
            for (int i = 0; i < 12; i++) world.Fire.Update(0.1);

            foreach (var (cell, block) in flammables)
            {
                bool hasFire = world.GetBlock(cell.X, cell.Y + 1, cell.Z) == BlockType.Fire
                    || world.GetBlock(cell.X + 1, cell.Y, cell.Z) == BlockType.Fire
                    || world.GetBlock(cell.X - 1, cell.Y, cell.Z) == BlockType.Fire
                    || world.GetBlock(cell.X, cell.Y, cell.Z + 1) == BlockType.Fire
                    || world.GetBlock(cell.X, cell.Y, cell.Z - 1) == BlockType.Fire;
                Require(hasFire, $"Flammable block {block} at y={cell.Y} did not catch fire below y=0.");
            }
            Require(world.GetBlock(stoneCell.X, stoneCell.Y + 1, stoneCell.Z) != BlockType.Fire,
                "Non-flammable Stone caught fire below y=0.");

            // Surface planks must not auto-ignite.
            PumpSection(world, new SectionCoord(0, 0, 0), () => world.IsLoaded(new Point3(4, 10, 4)));
            for (int x = 3; x <= 5; x++)
            for (int z = 3; z <= 5; z++)
            for (int y = 9; y <= 12; y++)
                world.SetBlock(x, y, z, y == 9 ? BlockType.Stone : BlockType.Air);
            world.SetBlock(4, 10, 4, BlockType.WoodenPlanks);
            for (int i = 0; i < 20; i++) world.Fire.Update(0.1);
            Require(world.GetBlock(4, 11, 4) != BlockType.Fire, "Surface WoodenPlanks auto-ignited above y=0.");
        }
        finally
        {
            session.World.ChunkLifecycle?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    });

    private static void DroppedItemBurningAndHeatProofHook() => WithTempDir(dir =>
    {
        var session = CreateStreamedSession(dir, new SectionCoord(0, -1, 0));
        try
        {
            var world = session.World;
            var items = session.Items;
            var player = new Player(new Vector3(100f, 100f, 100f));
            var inv = new Inventory();

            Require(!DepthHeatSystem.IsHeatProofItem(new ItemStack(Items.Diamond, 1)), "Diamond should not be heat-proof by default.");
            Require(!DepthHeatSystem.IsHeatProofItem(new ItemStack(Items.FromBlock(BlockType.Obsidian), 1)), "Obsidian should not be heat-proof by default.");

            void SetupFloor(int y)
            {
                PumpSection(world, SectionCoord.At(4, y, 4), () => world.IsLoaded(new Point3(4, y, 4)) && world.IsLoaded(new Point3(4, y - 1, 4)));
                for (int x = 2; x <= 6; x++)
                for (int z = 2; z <= 6; z++)
                {
                    world.SetBlock(x, y - 1, z, BlockType.Stone);
                    world.SetBlock(x, y, z, BlockType.Air);
                    world.SetBlock(x, y + 1, z, BlockType.Air);
                }
            }

            // Helper to simulate ticks safely (items clamp each Update step to <= 0.1s).
            void Advance(double seconds)
            {
                int steps = (int)Math.Ceiling(seconds / 0.1);
                float dt = (float)(seconds / steps);
                for (int i = 0; i < steps; i++)
                    items.Update(player, inv, dt);
            }

            // Surface (y = 10): survives 60s.
            SetupFloor(10);
            items.RemoveAll();
            items.Spawn(Items.Diamond, 1, new Vector3(4.5f, 10.5f, 4.5f));
            Advance(60.0);
            Require(items.Entities.Count == 1, "Surface item burned unexpectedly.");

            // Mantle Layer 1 (y = -50, 30s).
            SetupFloor(-50);
            items.RemoveAll();
            items.Spawn(Items.Diamond, 1, new Vector3(4.5f, -49.5f, 4.5f));
            Advance(29.0);
            Require(items.Entities.Count == 1, "Mantle Layer 1 item burned before 30s.");
            Advance(1.5);
            Require(items.Entities.Count == 0, "Mantle Layer 1 item did not burn at 30s.");
            bool sawParticle = false;
            foreach (var p in world.Particles.Active) if (p.Life > 0 && (p.Spark || p.Smoke)) { sawParticle = true; break; }
            Require(sawParticle, "Burned item did not emit burn puff particles.");

            // Mantle Layer 2 (y = -150, 20s).
            SetupFloor(-150);
            items.RemoveAll();
            items.Spawn(Items.Diamond, 1, new Vector3(4.5f, -149.5f, 4.5f));
            Advance(19.0);
            Require(items.Entities.Count == 1, "Mantle Layer 2 item burned before 20s.");
            Advance(1.5);
            Require(items.Entities.Count == 0, "Mantle Layer 2 item did not burn at 20s.");

            // Outer Core Layer 1 (y = -700, 1s).
            SetupFloor(-700);
            items.RemoveAll();
            items.Spawn(Items.Diamond, 1, new Vector3(4.5f, -699.5f, 4.5f));
            Advance(0.5);
            Require(items.Entities.Count == 1, "Outer Core Layer 1 item burned before 1s.");
            Advance(0.6);
            Require(items.Entities.Count == 0, "Outer Core Layer 1 item did not burn at 1s.");

            // Outer Core Layer 2 (y = -768, 0s instant) and Inner Core (y = -950, 0s instant).
            foreach (int instantY in new[] { -768, -950 })
            {
                SetupFloor(instantY);
                items.RemoveAll();
                items.Spawn(Items.FromBlock(BlockType.Stone), 1, new Vector3(4.5f, instantY + 0.1f, 4.5f));
                Require(items.Entities.Count == 0, $"Item at y={instantY} did not burn instantly on spawn.");
            }

            // IsHeatProofItem hook bypass (simulating Phase 3 Obsidian Sacks).
            items.HeatProofCheck = stack => stack.Item == Items.Diamond;
            try
            {
                foreach (int instantY in new[] { -768, -950 })
                {
                    SetupFloor(instantY);
                    items.RemoveAll();
                    items.Spawn(Items.Diamond, 1, new Vector3(4.5f, instantY + 0.1f, 4.5f));
                    items.Spawn(Items.FromBlock(BlockType.Stone), 1, new Vector3(4.5f, instantY + 0.1f, 4.5f));
                    Advance(15.0);
                    Require(items.Entities.Count == 1 && items.Entities[0].Item == Items.Diamond,
                        $"Heat-proof item did not survive at y={instantY} (or non-proof item survived).");
                }
            }
            finally
            {
                items.HeatProofCheck = null;
            }
        }
        finally
        {
            session.World.ChunkLifecycle?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    });

    private static void PoweredMachineOverheatVsNonPoweredStations() => WithTempDir(dir =>
    {
        var session = CreateStreamedSession(dir, new SectionCoord(0, -1, 0));
        try
        {
            var world = session.World;

            // Deep powered machines (y = -10).
            foreach (var b in new[] { BlockType.ElectricFurnace, BlockType.ElectricGlassKiln, BlockType.ElectricCooker })
            {
                var p = new Point3(4, -10, 4);
                world.SetBlock(p.X, p.Y, p.Z, b);
                var c = world.Containers.Get(p);
                Require(c.IsOverheated, $"{b} at y=-10 must report IsOverheated.");
                Require(DepthHeatSystem.GetMachineOverheatBanner(c) == DepthHeatSystem.OverheatedStatus,
                    $"{b} overheat banner mismatch.");
                var input = b == BlockType.ElectricFurnace ? Items.FromBlock(BlockType.IronOre)
                    : b == BlockType.ElectricGlassKiln ? Items.FromBlock(BlockType.Glass)
                    : Items.RawPorkchop;
                c.SetSlot(0, new ItemStack(input, Math.Min(4, Items.StackLimit(input))));
                Require(c.RequestedWatts == 0, $"{b} must request 0 W when overheated.");
                c.ReceivePower(2500, 10.0);
                Require(c.Progress == 0 && c.AllocatedWatts == 0, $"{b} must not process when overheated.");
                world.Containers.Detach(p);
                world.SetBlock(p.X, p.Y, p.Z, BlockType.Air);
            }

            // Coal generator at y = -10 burns no fuel and generates 0 W.
            var genPos = new Point3(5, -10, 5);
            world.SetBlock(genPos.X, genPos.Y, genPos.Z, BlockType.CoalGenerator);
            var gen = world.Containers.Get(genPos);
            gen.SetSlot(0, new ItemStack(Items.Coal, 4));
            Require(gen.IsOverheated, "CoalGenerator at y=-10 must be overheated.");
            Require(gen.Generate(5.0) == 0 && gen[0].Count == 4 && gen.Burn == 0,
                "Overheated CoalGenerator must not burn coal or generate power.");

            // Other powered block types.
            foreach (var powered in new[] { BlockType.SolarPanel, IndustrialContent.Axle, IndustrialContent.Battery, IndustrialContent.TowerBase, HouseholdElectrical.Bulb })
            {
                Require(DepthHeatSystem.IsMachineOverheated(powered, -10), $"{powered} should be overheated at y=-10.");
                Require(!DepthHeatSystem.IsMachineOverheated(powered, 10), $"{powered} should not be overheated at y=10.");
            }

            // Non-powered regular Furnace still works below y = 0.
            var furPos = new Point3(6, -10, 6);
            world.SetBlock(furPos.X, furPos.Y, furPos.Z, BlockType.Furnace);
            var fur = world.Containers.Get(furPos);
            Require(!fur.IsOverheated && DepthHeatSystem.GetMachineOverheatBanner(fur) == null,
                "Regular Furnace must not overheat below y=0.");
            fur.SetSlot(0, new ItemStack(Items.FromBlock(BlockType.IronOre), 1));
            fur.SetSlot(1, new ItemStack(Items.Coal, 1));
            fur.Update(12.0);
            Require(fur[2].Item == Items.IronIngot && fur[2].Count == 1,
                "Regular Furnace failed to smelt Iron Ore below y=0.");

            // Surface ElectricFurnace still works normally.
            PumpSection(world, new SectionCoord(0, 0, 0), () => world.IsLoaded(new Point3(4, 10, 4)));
            var surfFurPos = new Point3(4, 10, 4);
            world.SetBlock(surfFurPos.X, surfFurPos.Y, surfFurPos.Z, BlockType.ElectricFurnace);
            var surfFur = world.Containers.Get(surfFurPos);
            Require(!surfFur.IsOverheated && DepthHeatSystem.GetMachineOverheatBanner(surfFur) == null,
                "Surface ElectricFurnace must not overheat.");
            surfFur.SetSlot(0, new ItemStack(Items.FromBlock(BlockType.IronOre), 1));
            surfFur.ReceivePower(2000, 3.0);
            Require(surfFur[4].Item == Items.IronIngot && surfFur[4].Count == 1,
                "Surface ElectricFurnace failed to smelt when powered.");
        }
        finally
        {
            session.World.ChunkLifecycle?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    });

    private static void SlimePetAiAndHeatImmunity() => WithTempDir(dir =>
    {
        var session = CreateStreamedSession(dir, new SectionCoord(0, 0, 0));
        try
        {
            var world = session.World;
            // Flat surface platform at y = 4..5 (above y = 0).
            for (int x = 0; x <= 30; x++)
            for (int z = 0; z <= 12; z++)
            {
                world.SetBlock(x, 4, z, BlockType.Stone);
                for (int y = 5; y <= 8; y++) world.SetBlock(x, y, z, BlockType.Air);
            }

            // Load a second platform nearby at x = 25 (still inside loaded area).
            PumpSection(world, new SectionCoord(1, 0, 0), () => world.IsLoaded(new Point3(25, 5, 5)));
            for (int x = 16; x <= 30; x++)
            for (int z = 0; z <= 12; z++)
            {
                world.SetBlock(x, 4, z, BlockType.Stone);
                for (int y = 5; y <= 8; y++) world.SetBlock(x, y, z, BlockType.Air);
            }

            var mobs = session.Mobs;
            Require(mobs.TrySummon(MobSpecies.Slime, new Vector3(4.5f, 5f, 5.5f)), "Failed to summon Slime.");
            var slime = mobs.Entities[^1];
            slime.SlimeTamed = true;
            slime.SlimeChilled = false;
            Require(slime.HasImmunity(MobImmunities.Heat) && slime.HasImmunity(MobImmunities.Fire),
                "Slime must have Heat and Fire immunities.");

            // Owner descends below y = 0 (distance > 18 blocks).
            Vector3 deepOwner = new(4.5f, -20f, 5.5f);
            for (int i = 0; i < 10; i++)
                mobs.Update(0.05f, playerPosition: deepOwner, items: session.Items);
            Require(slime.Position.Y >= 0f && Vector3.Distance(slime.Position, new Vector3(4.5f, 5f, 5.5f)) < 4f,
                $"Tamed Slime must wait above y=0 instead of following/teleporting below y=0 (pos={slime.Position}).");

            // Owner returns above y = 0 (far away horizontally > 18 blocks): Slime resumes teleporting.
            Vector3 surfaceOwner = new(26.5f, 5f, 5.5f);
            mobs.Update(0.05f, playerPosition: surfaceOwner, items: session.Items);
            Require(slime.Position.Y >= 0f && Vector3.Distance(slime.Position, surfaceOwner) < 6f,
                $"Tamed Slime did not resume teleporting once owner returned above y=0 (pos={slime.Position}).");

            // Slime at y = 0 must treat a drop into y < 0 as unsafe.
            PumpSection(world, new SectionCoord(0, -1, 0), () => world.IsLoaded(new Point3(4, -3, 4)));
            for (int x = 3; x <= 7; x++)
            for (int z = 3; z <= 7; z++)
            {
                world.SetBlock(x, -1, z, BlockType.Stone);
                world.SetBlock(x, 0, z, BlockType.Air);
                world.SetBlock(x, 1, z, BlockType.Air);
            }
            // Carve a 3-block shaft at x = 6 down to y = -3.
            for (int y = -3; y <= 0; y++) world.SetBlock(6, y, 5, BlockType.Air);
            world.SetBlock(6, -4, 5, BlockType.Stone);
            var edgeSlime = new PassiveMob(new MobState(MobSpecies.Slime, new Vector3(4.5f, 0f, 5.5f), 0f, MobDefinitions.Get(MobSpecies.Slime).MaximumHealth, Bred: true), 99);
            edgeSlime.Bind(world);
            Require(!edgeSlime.IsDirectionSafe(world, Vector3.UnitX, 2.0f, false),
                "Slime at y=0 must refuse to drop into heated depth below y=0.");

            // Slime placed directly at y = -500 takes 0 heat damage.
            PumpSection(world, new SectionCoord(0, -32, 0), () => world.IsLoaded(new Point3(4, -500, 4)));
            var deepSlime = slime;
            deepSlime.SetAbsolute(new WorldPosition(4.5, -500.0, 5.5));
            int hpBefore = deepSlime.Health;
            for (int i = 0; i < 40; i++)
                session.Hazards.Update(session, 0.25f);
            Require(deepSlime.Health == hpBefore && deepSlime.Burning.Remaining == 0,
                $"Slime placed at y=-500 took heat/fire damage (hp {hpBefore}->{deepSlime.Health}, burn={deepSlime.Burning.Remaining}).");
        }
        finally
        {
            session.World.ChunkLifecycle?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    });
}
