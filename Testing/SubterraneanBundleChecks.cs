using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.UI;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class SubterraneanBundleChecks
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException("SubterraneanBundle: " + message);
    }

    public static int Run()
    {
        RunCore();
        return 0;
    }

    public static void RunCore()
    {
        ObsidianSackMechanics();
        ObsidianSackHeatImmunityAndPersistence();
        FaceSlotAndLocatorGlasses();
        InventoryLayoutNonOverlap();
        WillowFenFairies();
        PairedTeleporters();
        InfiniteRoundTripAndVerticalTeleporter();
        Console.WriteLine("PASS: Obsidian Sacks, Face slot, Locator Glasses HUD, Willow Fen Fairies, and Paired Teleporters.");
    }

    private static void ObsidianSackMechanics()
    {
        var sack = new ItemStack(SubterraneanContent.ObsidianSack, 1);
        Check(ObsidianSack.IsSack(sack), "ObsidianSack.IsSack failed.");
        Check(ObsidianSack.UsedWeight(sack) == 0, "New sack must be empty.");
        Check(SackContents.ItemWeight(Items.FromBlock(BlockType.Stone)) == 1, "64-stack item weight should be 1.");
        Check(SackContents.ItemWeight(Items.Snowball) == 4, "16-stack item weight should be 4.");
        Check(SackContents.ItemWeight(SubterraneanContent.TeleporterItem) == 32, "2-stack item weight should be 32.");
        Check(SackContents.ItemWeight(Items.Tool(ToolTier.Iron, ToolKind.Pickaxe)) == 64, "Unstackable weight should be 64.");

        // Insert mixed items up to exact 64 weight: 10 stone (10) + 10 snowballs (40) + 20 dirt (20 -> only 14 fit!)
        Check(ObsidianSack.TryInsert(sack, new(Items.FromBlock(BlockType.Stone), 10), out sack, out var rem), "Insert stone failed.");
        Check(rem.IsEmpty && ObsidianSack.UsedWeight(sack) == 10, "Stone weight mismatch.");
        Check(ObsidianSack.TryInsert(sack, new(Items.Snowball, 10), out sack, out rem), "Insert snowballs failed.");
        Check(rem.IsEmpty && ObsidianSack.UsedWeight(sack) == 50, "Snowball weight mismatch.");
        Check(ObsidianSack.TryInsert(sack, new(Items.FromBlock(BlockType.Dirt), 20), out sack, out rem), "Partial insert dirt failed.");
        Check(ObsidianSack.UsedWeight(sack) == 64 && rem.Count == 6 && rem.Item == Items.FromBlock(BlockType.Dirt), $"Expected 6 dirt remainder, got {rem.Count}.");

        // Full sack rejects more items.
        Check(!ObsidianSack.CanInsert(sack, new(Items.Coal, 1)), "Full sack accepted extra coal.");

        // No nesting Obsidian Sacks inside Obsidian Sacks.
        var emptySack = new ItemStack(SubterraneanContent.ObsidianSack, 1);
        Check(!ObsidianSack.CanInsert(emptySack, sack), "Nested sack should be rejected.");
        Check(!ObsidianSack.TryInsert(emptySack, emptySack, out _, out _), "Self-nesting sack should be rejected.");

        // LIFO extraction returns Dirt (14) -> Snowballs (10) -> Stone (10).
        Check(ObsidianSack.TryExtractTop(sack, out var ext1, out sack) && ext1.Item == Items.FromBlock(BlockType.Dirt) && ext1.Count == 14, "LIFO extract 1 failed.");
        Check(ObsidianSack.TryExtractTop(sack, out var ext2, out sack) && ext2.Item == Items.Snowball && ext2.Count == 10, "LIFO extract 2 failed.");
        Check(ObsidianSack.TryExtractTop(sack, out var ext3, out sack) && ext3.Item == Items.FromBlock(BlockType.Stone) && ext3.Count == 10, "LIFO extract 3 failed.");
        Check(sack.Sack == null && ObsidianSack.UsedWeight(sack) == 0, "Emptied sack should have null contents.");

        // Inventory right-click insert & extract via InventoryInteraction.ClickStack.
        var inv = new Inventory();
        var ui = new InventoryInteraction(inv);
        inv.SetSlot(0, new(SubterraneanContent.ObsidianSack, 1));
        inv.SetSlot(1, new(Items.Diamond, 5));
        ui.Click(1, false); // Pick up 5 diamonds
        ui.Click(0, true);  // Right-click onto sack -> insert diamonds
        Check(ui.Cursor.IsEmpty && ObsidianSack.UsedWeight(inv[0]) == 5, "Right-click insert into sack failed.");
        ui.Click(0, true);  // Right-click empty cursor onto sack -> extract diamonds
        Check(ui.Cursor.Item == Items.Diamond && ui.Cursor.Count == 5 && ObsidianSack.UsedWeight(inv[0]) == 0, "Right-click extract from sack failed.");

        // Tooltip reports space & contents.
        Check(ObsidianSack.TryInsert(inv[0], new(Items.Diamond, 5), out var filled, out _), "Re-insert diamonds failed.");
        var tip = ItemTooltips.Build(filled);
        Check(tip.Details.Any(l => l.Contains("5/64")) && tip.Details.Any(l => l.Contains("5X DIAMOND")), "Sack tooltip missing capacity or contents.");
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

    private static string NewTempDir(string tag)
    {
        string dir = Path.GetFullPath(Path.Combine("obj", "verification", $"subbundle-{tag}-{Guid.NewGuid():N}"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void SafeDeleteTempDir(string dir)
    {
        try
        {
            if (Directory.Exists(dir) && (File.GetAttributes(dir) & FileAttributes.ReparsePoint) == 0)
                Directory.Delete(dir, true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void ObsidianSackHeatImmunityAndPersistence()
    {
        var pick = new ItemStack(Items.Tool(ToolTier.Diamond, ToolKind.Pickaxe), 1, durability: 777);
        var sack = new ItemStack(SubterraneanContent.ObsidianSack, 1);
        Check(ObsidianSack.TryInsert(sack, pick, out sack, out _), "Insert pickaxe into sack failed.");
        Check(DepthHeatSystem.IsHeatProofItem(sack) && Items.LavaResistant(sack.Item), "Obsidian Sack must be heat-proof and lava-resistant.");

        // Dropped Obsidian Sack survives indefinitely at y = -896 (Inner Core instant-burn layer).
        string dir = NewTempDir("sack-heat");
        GameSession heatSession = null;
        try
        {
            var world = World.OpenStreamed(173, Path.Combine(dir, "regions"), loaded: 2, render: 0, simulation: 0, generatorVersion: 6);
            world.SetOrigin(0, 0);
            world.SavedGameMode = GameMode.Survival;
            world.SavedDifficulty = Difficulty.Normal;
            var center = SectionCoord.At(20, -899, 20);
            PumpSection(world, center, () => world.IsLoaded(new Point3(20, -899, 20)) && world.IsLoaded(new Point3(20, -900, 20)));
            for (int x = 18; x <= 22; x++)
            for (int z = 18; z <= 22; z++)
            {
                world.SetBlock(x, -900, z, BlockType.Stone);
                world.SetBlock(x, -899, z, BlockType.Air);
            }
            heatSession = new GameSession("dh-sack", new(world, "SackHeat", new(20.5f, -899f, 20.5f), 0f, 0f, new Inventory()));
            var drops = heatSession.Items;
            var farPlayer = new Player(new(30, -890, 30));
            var emptyInv = new Inventory();

            // Normal item burns instantly at y = -899 (Inner Core, <= -896).
            Check(drops.TrySpawn(new(Items.Coal, 1), new(20.5f, -899f, 20.5f), DroppedItems.DeliberatePickupDelay), "Spawn coal failed.");
            Check(drops.Entities.Count == 0, "Normal coal should burn instantly at y = -899.");

            // Obsidian Sack survives spawn and repeated updates at y = -899.
            Check(drops.TrySpawn(sack, new(20.5f, -899f, 20.5f), DroppedItems.DeliberatePickupDelay), "Spawn sack failed.");
            for (int i = 0; i < 60; i++) drops.Update(farPlayer, emptyInv, 0.5f);
            Check(drops.Entities.Count == 1 && drops.Entities[0].Stack == sack, "Obsidian Sack burned or lost contents at y = -899.");
        }
        finally
        {
            heatSession?.CloseStreaming();
            SafeDeleteTempDir(dir);
        }

        var inv = new Inventory();
        inv.SetSlot(0, sack);
        var chestPick = new ItemStack(Items.Tool(ToolTier.Iron, ToolKind.Sword), 1, durability: 123);
        var chestSack = new ItemStack(SubterraneanContent.ObsidianSack, 1);
        Check(ObsidianSack.TryInsert(chestSack, chestPick, out chestSack, out _), "Insert sword into chest sack failed.");
        var regWorld = PigChecks.Flat();
        regWorld.SetBlock(20, 1, 20, BlockType.Chest);
        regWorld.Containers.Get(new(20, 1, 20)).SetSlot(0, chestSack);
        var save = new WorldSave(regWorld, "SackSave", new(10.5f, 1f, 10.5f), 0f, 0f, inv, new[] { new DroppedItemState(SubterraneanContent.ObsidianSack, 1, new(12.5f, 1.2f, 12.5f), 0, 0, Sack: SackContents.FromEntries(new[] { new ItemStack(Items.Coal, 7) })) });
        using var ms = new MemoryStream();
        WorldSerializer.WriteRegistered(ms, save);
        ms.Position = 0;
        var loaded = WorldSerializer.ReadRegistered(ms);
        Check(loaded.Inventory[0] == sack, "Inventory sack did not round-trip in Registered save.");
        Check(loaded.Inventory[0].Sack[0].Durability == 777 && loaded.Inventory[0].Sack[0].InstanceId == pick.InstanceId, "Nested tool metadata lost in Registered save.");
        Check(loaded.World.Containers.Get(new(20, 1, 20))[0] == chestSack, "Chest sack did not round-trip in Registered save.");
        Check(loaded.DroppedItems[0].Sack[0].Item == Items.Coal && loaded.DroppedItems[0].Sack[0].Count == 7, "Dropped sack did not round-trip.");

        // RemotePlayerStore + MultiplayerCodec round-trip.
        var encoded = RemotePlayerStore.EncodeStack(sack);
        var decoded = RemotePlayerStore.DecodeStack(encoded);
        Check(decoded == sack, "RemotePlayerStore sack round-trip mismatch.");

        var netMs = new MemoryStream();
        using (var bw = new BinaryWriter(netMs)) MultiplayerCodec.WriteStack(bw, sack);
        int off = 0;
        Check(MultiplayerCodec.TryReadStack(netMs.ToArray(), ref off, out var netStack) && netStack == sack, "MultiplayerCodec sack round-trip mismatch.");
    }

    private static void FaceSlotAndLocatorGlasses()
    {
        var inv = new Inventory();
        var glasses = new ItemStack(SubterraneanContent.LocatorGlasses, 1);
        inv.SetSlot(0, glasses);
        Check(inv.TryEquipSelectedArmor(), "TryEquipSelectedArmor failed for Locator Glasses.");
        Check(inv.Equipped((int)ArmorSlot.Face) == glasses && inv[0].IsEmpty, "Locator Glasses did not move to Face slot.");

        // Reject non-Face item in Face slot.
        bool rejected = false;
        try { inv.SetEquipment((int)ArmorSlot.Face, new(Items.Armor(ArmorMaterial.Iron, ArmorSlot.Helmet), 1)); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected, "Face slot accepted non-Face item.");

        // Face slot does NOT break full-set THC fall damage immunity or heat protection.
        foreach (var slot in new[] { ArmorSlot.Helmet, ArmorSlot.Chestplate, ArmorSlot.Leggings, ArmorSlot.Boots })
            inv.SetEquipment((int)slot, new(Items.Armor(ArmorMaterial.TantalumHafniumCarbide, slot), 1));
        Check(inv.HasFullFallDamageImmunity, "Locator Glasses broke full-set THC fall damage immunity.");
        Check(DepthHeatSystem.GetEffectiveArmorHeatTier(inv) == HeatTier.TantalumHafniumCarbide, "Locator Glasses affected effective armor heat tier.");
        Check(DepthHeatSystem.IsPlayerProtectedAtY(inv, -950), "Full THC + Locator Glasses should be protected in Inner Core.");

        // Shift-click unequip/re-equip Face slot.
        var ui = new InventoryInteraction(inv);
        var craft = new CraftingGrid(2);
        Check(InventoryTransfers.FromEquipment(inv, ui, (int)ArmorSlot.Face) && inv.Equipped((int)ArmorSlot.Face).IsEmpty, "Shift-click unequip Face failed.");
        int foundSlot = -1;
        for (int i = 0; i < Inventory.SlotCount; i++) if (inv[i] == glasses) { foundSlot = i; break; }
        Check(foundSlot >= 0 && InventoryTransfers.FromPlayer(inv, ui, craft, null, foundSlot) && inv.Equipped((int)ArmorSlot.Face) == glasses, "Shift-click re-equip Face failed.");

        // Death drops include Face slot.
        var flat = PigChecks.Flat();
        var session = new GameSession("face-death", new(flat, "FaceDeath", new(20.5f, 1f, 20.5f), 0f, 0f, inv));
        session.Player.TakeDamage(100, invulnerability: false, bypassArmor: true);
        Check(session.HandleDeath() && session.Inventory.Equipped((int)ArmorSlot.Face).IsEmpty, "Face slot did not drop on death.");
        Check(session.Items.Entities.Any(e => e.Item == SubterraneanContent.LocatorGlasses), "Locator Glasses entity missing after death.");

        // Registered save round-trip preserves Face slot.
        var regInv = new Inventory();
        regInv.SetEquipment((int)ArmorSlot.Face, glasses);
        using var ms = new MemoryStream();
        WorldSerializer.WriteRegistered(ms, new(flat, "FaceSave", new(20.5f, 1f, 20.5f), 0f, 0f, regInv));
        ms.Position = 0;
        var restored = WorldSerializer.ReadRegistered(ms);
        Check(restored.Inventory.Equipped((int)ArmorSlot.Face) == glasses, "Face slot did not persist in Registered save.");

        // 12-hour AM/PM clock formatting.
        Check(LocatorGlassesHud.FormatClock12Hour(0) == "6:00 AM", "0s should be 6:00 AM.");
        Check(LocatorGlassesHud.FormatClock12Hour(300) == "12:00 PM", "300s should be 12:00 PM.");
        Check(LocatorGlassesHud.FormatClock12Hour(600) == "6:00 PM", "600s should be 6:00 PM.");
        Check(LocatorGlassesHud.FormatClock12Hour(900) == "12:00 AM", "900s should be 12:00 AM.");

        // LocatorHudSnapshot surface vs deep gear guidance + warning.
        var hudWorld = new World(42, WorldSize.Small, false);
        hudWorld.Time.Restore(300);
        var surfaceSnap = LocatorGlassesHud.Capture(hudWorld, new Inventory(), new WorldPosition(12.4, 64.0, -5.2));
        Check(surfaceSnap.X == 12 && surfaceSnap.Y == 64 && surfaceSnap.Z == -6, "Locator coords mismatch.");
        Check(surfaceSnap.ClockText == "12:00 PM" && surfaceSnap.LayerName == "SURFACE", "Surface snapshot clock/layer mismatch.");
        Check(!surfaceSnap.ShowGearGuidance && !surfaceSnap.InsufficientGearWarning, "Surface should not show gear warning.");

        var deepWarn = LocatorGlassesHud.Capture(hudWorld, new Inventory(), new WorldPosition(12.4, -300.0, 5.0));
        Check(deepWarn.LayerName == "MANTLE 3" && deepWarn.ShowGearGuidance && deepWarn.InsufficientGearWarning, "Unarmored player at y=-300 should trigger warning.");
        Check(deepWarn.RecommendedArmor == "OBSIDIAN" && deepWarn.RecommendedTool == "DIAMOND", "Mantle 3 gear guidance mismatch.");

        var deepSafeInv = new Inventory();
        foreach (var slot in new[] { ArmorSlot.Helmet, ArmorSlot.Chestplate, ArmorSlot.Leggings, ArmorSlot.Boots })
            deepSafeInv.SetEquipment((int)slot, new(Items.Armor(ArmorMaterial.Obsidian, slot), 1));
        var deepSafe = LocatorGlassesHud.Capture(hudWorld, deepSafeInv, new WorldPosition(12.4, -300.0, 5.0));
        Check(deepSafe.ShowGearGuidance && !deepSafe.InsufficientGearWarning, "Obsidian armor at y=-300 should clear warning.");
    }

    private static void InventoryLayoutNonOverlap()
    {
        var vp = new Viewport(0, 0, 1280, 720);
        foreach (bool creative in new[] { false, true })
        {
            var preview = InventoryLayout.PlayerPreview(vp, creative);
            Check(preview.Width > 20 && preview.Height > 30, "PlayerPreview collapsed.");
            for (int s = 0; s < Inventory.EquipmentSlotCount; s++)
            {
                var eq = InventoryLayout.Equipment(vp, s, creative);
                Check(!eq.Intersects(preview), $"Equipment slot {s} overlaps PlayerPreview (creative={creative}).");
                for (int s2 = s + 1; s2 < Inventory.EquipmentSlotCount; s2++)
                    Check(!eq.Intersects(InventoryLayout.Equipment(vp, s2, creative)), $"Equipment slots {s} and {s2} overlap.");
            }
            if (!creative)
            {
                for (int c = 0; c < 4; c++)
                    Check(!InventoryLayout.Equipment(vp, (int)ArmorSlot.Face, false).Intersects(InventoryLayout.CraftingSlot(vp, 2, c, false)), "Face slot overlaps 2x2 crafting grid.");
            }
            for (int i = 0; i < Inventory.SlotCount; i++)
            {
                var slotRect = InventoryLayout.Slot(vp, i, creative);
                Check(!slotRect.Intersects(preview), $"Inventory slot {i} overlaps PlayerPreview (creative={creative}).");
            }
        }
    }

    private static void WillowFenFairies()
    {
        foreach (Biome b in Enum.GetValues<Biome>())
            Check(PassiveMobPopulation.BiomeAllows(MobSpecies.Fairy, b) == (b == Biome.WillowFen),
                $"Fairy biome rule wrong for {b}.");

        var arch = MobRegistry.Get(MobSpecies.Fairy);
        Check(arch.Faction == MobFaction.Passive && arch.Locomotion == MobLocomotion.Flyer && arch.HasImmunity(MobImmunities.Fall), "Fairy archetype metadata mismatch.");

        // Peaceful AI never aggros or attacks even when hit/crowded.
        var flat = PigChecks.Flat();
        var pop = new PassiveMobPopulation(flat);
        Check(pop.TrySummon(MobSpecies.Fairy, new(20.5f, 3.5f, 20.5f)), "Summon fairy failed.");
        var fairy = pop.Entities[0];
        var drops = new DroppedItems(flat);
        var player = new Player(new(20.5f, 1f, 21.5f));
        for (int i = 0; i < 40; i++)
        {
            pop.Update(0.05f, player.Position, player.Bounds, drops, onPlayerHit: (_, _) => throw new InvalidOperationException("Fairy attacked player!"));
        }
        Check(!fairy.IsAggro && fairy.FlightState == BirdFlightState.Flying && fairy.Position.Y >= 1.5f, "Fairy should remain peaceful and airborne.");

        // Killing fairy drops 2..4 Fairy Dust every time.
        for (int trial = 0; trial < 25; trial++)
        {
            var tWorld = PigChecks.Flat();
            var tPop = new PassiveMobPopulation(tWorld);
            var tDrops = new DroppedItems(tWorld);
            Check(tPop.TrySummon(MobSpecies.Fairy, new(15.5f + (trial % 5), 3f, 15.5f)), "Trial summon failed.");
            var f = tPop.Entities[0];
            Check(tPop.Hit(f, 100, new(15.5f, 3f, 16.5f), tDrops), "Killing fairy failed.");
            int dust = tDrops.Entities.Where(e => e.Item == SubterraneanContent.FairyDust).Sum(e => e.Count);
            Check(dust is >= 2 and <= 4, $"Fairy dropped {dust} Fairy Dust (expected 2..4).");
        }
    }

    private static void PairedTeleporters()
    {
        // Metalworking Bench recipe yields 2 bound Teleporters sharing a PairId.
        var grid = new CraftingGrid(3, CraftingStation.Metalworking);
        grid.SetSlot(0, new(Items.CopperWire, 1));
        grid.SetSlot(1, new(IndustrialContent.SteelIngot, 1));
        grid.SetSlot(2, new(Items.CopperWire, 1));
        grid.SetSlot(3, new(IndustrialContent.SteelIngot, 1));
        grid.SetSlot(4, new(SubterraneanContent.FairyDust, 1));
        grid.SetSlot(5, new(IndustrialContent.SteelIngot, 1));
        grid.SetSlot(6, new(Items.CopperWire, 1));
        grid.SetSlot(7, new(IndustrialContent.SteelIngot, 1));
        grid.SetSlot(8, new(Items.CopperWire, 1));

        var inv = new Inventory();
        var ui = new InventoryInteraction(inv);
        Check(grid.TryCraft(ui), "Paired teleporter craft 1 failed.");
        var pairA = ui.Cursor;
        Check(pairA.Item == SubterraneanContent.TeleporterItem && pairA.Count == 2 && pairA.PairId != Guid.Empty, "Pair A invalid.");
        inv.SetSlot(0, pairA); ui.SetCursor(default);

        // Craft a second pair -> MUST have a distinct PairId and NOT stack with Pair A.
        for (int i = 0; i < 9; i++)
            grid.SetSlot(i, i is 0 or 2 or 6 or 8 ? new(Items.CopperWire, 1) : i == 4 ? new(SubterraneanContent.FairyDust, 1) : new(IndustrialContent.SteelIngot, 1));
        Check(grid.TryCraft(ui), "Paired teleporter craft 2 failed.");
        var pairB = ui.Cursor;
        Check(pairB.PairId != Guid.Empty && pairB.PairId != pairA.PairId, "Different crafted pairs reused PairId.");
        Check(!pairA.Compatible(pairB), "Teleporters from different pairs must not stack.");
        Check(inv.Add(pairB).IsEmpty && inv[0].PairId == pairA.PairId && inv[1].PairId == pairB.PairId, "Inventory merged different teleporter pairs.");
        Check(ItemTooltips.Build(pairA).Details.Any(l => l.Contains("#" + SubterraneanContent.ShortPairTag(pairA.PairId))), "Teleporter tooltip missing pair tag.");

        // Place both teleporters of Pair A; verify bare-hand break preserves PairId.
        var flat = PigChecks.Flat();
        var session = new GameSession("tele-test", new(flat, "TeleTest", new(10.5f, 1f, 10.5f), 0f, 0f));
        var posA = new Point3(12, 1, 10);
        var posB = new Point3(30, 1, 30);
        session.Inventory.SetSlot(0, pairA);
        session.Inventory.SelectedSlot = 0;
        Check(BlockPlacement.TryPlace(flat, session.Inventory, posA, session.Player.Bounds), "Place A failed.");
        Check(BlockPlacement.TryPlace(flat, session.Inventory, posB, session.Player.Bounds), "Place B failed.");
        Check(flat.Teleporters.TryGetPartner(posA, out var partnerOfA, out var regIdA) && partnerOfA == posB && regIdA == pairA.PairId, "Registry A->B mismatch.");
        Check(flat.Teleporters.TryGetPartner(posB, out var partnerOfB, out _) && partnerOfB == posA, "Registry B->A mismatch.");

        // Pad shape, collision, selection hitbox, top-support, and non-stretched side UV assertions.
        var tpDef = Blocks.Get(SubterraneanContent.TeleporterBlock);
        Check(tpDef.Shape == BlockShape.Pad && tpDef.Solid && !tpDef.Opaque, "TeleporterBlock should be a solid non-opaque Pad.");
        Span<BoundingBox> padBoxes = stackalloc BoundingBox[4];
        int colCount = flat.BlockBoxes(posA, padBoxes, collision: true);
        Check(colCount == 1 && MathF.Abs((padBoxes[0].Max.Y - padBoxes[0].Min.Y) - SubterraneanContent.TeleporterPadHeight) < 1e-5f,
            $"Teleporter collision box height expected {SubterraneanContent.TeleporterPadHeight}, got count={colCount}.");
        int selCount = flat.BlockBoxes(posA, padBoxes, collision: false);
        Check(selCount == 1 && MathF.Abs((padBoxes[0].Max.Y - padBoxes[0].Min.Y) - SubterraneanContent.TeleporterPadHeight) < 1e-5f,
            $"Teleporter selection box height expected {SubterraneanContent.TeleporterPadHeight}, got count={selCount}.");
        Check(!flat.SupportsVoxelTop(posA), "Teleporter pad must not claim full-voxel top support.");

        var meshBuilder = new ChunkMeshBuilder();
        meshBuilder.BuildBlock(flat, posA);
        Check(meshBuilder.VertexCount > 0, "Teleporter placed mesh is empty.");
        float wMinY = float.MaxValue, wMaxY = float.MinValue;
        int wSideTris = 0;
        for (int i = 0; i < meshBuilder.VertexCount; i += 3)
        {
            float y0 = meshBuilder.Vertices[i].Position.Y, y1 = meshBuilder.Vertices[i + 1].Position.Y, y2 = meshBuilder.Vertices[i + 2].Position.Y;
            float triMinY = MathF.Min(y0, MathF.Min(y1, y2)), triMaxY = MathF.Max(y0, MathF.Max(y1, y2));
            wMinY = MathF.Min(wMinY, triMinY); wMaxY = MathF.Max(wMaxY, triMaxY);
            if (triMaxY - triMinY > 0.05f)
            {
                wSideTris++;
                float v0 = meshBuilder.Vertices[i].TextureCoordinate.Y, v1 = meshBuilder.Vertices[i + 1].TextureCoordinate.Y, v2 = meshBuilder.Vertices[i + 2].TextureCoordinate.Y;
                float vSpan = MathF.Max(v0, MathF.Max(v1, v2)) - MathF.Min(v0, MathF.Min(v1, v2));
                Check(vSpan <= (SubterraneanContent.TeleporterPadTexels / 256f) + 0.001f, $"Placed teleporter side UV stretched (vSpan={vSpan}).");
            }
        }
        Check(MathF.Abs((wMaxY - wMinY) - SubterraneanContent.TeleporterPadHeight) < 1e-5f && wSideTris > 0,
            $"Placed teleporter mesh height mismatch ({wMaxY - wMinY}, sideTris={wSideTris}).");

        meshBuilder.AppendInventoryItem(SubterraneanContent.TeleporterBlock);
        Check(meshBuilder.VertexCount > 0, "Teleporter inventory mesh is empty.");
        float iMinY = float.MaxValue, iMaxY = float.MinValue;
        int iSideTris = 0;
        for (int i = 0; i < meshBuilder.VertexCount; i += 3)
        {
            float y0 = meshBuilder.Vertices[i].Position.Y, y1 = meshBuilder.Vertices[i + 1].Position.Y, y2 = meshBuilder.Vertices[i + 2].Position.Y;
            float triMinY = MathF.Min(y0, MathF.Min(y1, y2)), triMaxY = MathF.Max(y0, MathF.Max(y1, y2));
            iMinY = MathF.Min(iMinY, triMinY); iMaxY = MathF.Max(iMaxY, triMaxY);
            if (triMaxY - triMinY > 0.05f)
            {
                iSideTris++;
                float v0 = meshBuilder.Vertices[i].TextureCoordinate.Y, v1 = meshBuilder.Vertices[i + 1].TextureCoordinate.Y, v2 = meshBuilder.Vertices[i + 2].TextureCoordinate.Y;
                float vSpan = MathF.Max(v0, MathF.Max(v1, v2)) - MathF.Min(v0, MathF.Min(v1, v2));
                Check(vSpan <= (SubterraneanContent.TeleporterPadTexels / 256f) + 0.001f, $"Inventory teleporter side UV stretched (vSpan={vSpan}).");
            }
        }
        Check(MathF.Abs((iMaxY - iMinY) - SubterraneanContent.TeleporterPadHeight) < 1e-5f && iSideTris > 0,
            $"Inventory teleporter mesh height mismatch ({iMaxY - iMinY}, sideTris={iSideTris}).");

        // Normal 2-block-tall room ceiling at posB.Y + 2 must still allow teleport arrival onto the 3/16 pad.
        flat.SetBlock(posB.X, posB.Y + 1, posB.Z, BlockType.Air);
        flat.SetBlock(posB.X, posB.Y + 2, posB.Z, BlockType.Stone);

        // Standing in midair above the pad at old full-block height must NOT trigger teleportation.
        session.Player.SetAbsolute(new WorldPosition(posA.X + 0.5, posA.Y + 1.01, posA.Z + 0.5));
        Check(!session.Teleporters.Update(session, 0.05), "Midair above teleporter pad should not trigger teleport.");

        // Bare-hand step-to-teleport A -> B with anti-ping-pong latch.
        session.Player.SetAbsolute(TeleporterController.ArrivalPosition(posA));
        Check(session.Teleporters.Update(session, 0.05), "Step on A did not teleport to B.");
        var expectedB = TeleporterController.ArrivalPosition(posB);
        Check(Math.Abs(session.Player.Position.X - expectedB.X) < 0.01 && Math.Abs(session.Player.Position.Y - expectedB.Y) < 0.01 && Math.Abs(session.Player.Position.Z - expectedB.Z) < 0.01, "Player did not land on B pad.");

        // Staying on B for > cooldown MUST NOT ping-pong back to A!
        Check(!session.Teleporters.Update(session, 2.0), "Player ping-ponged while still standing on B.");
        // Step off B, then step back onto B -> teleports to A.
        session.Player.SetAbsolute(new WorldPosition(posB.X + 2.5, posB.Y + SubterraneanContent.TeleporterPadHeight + 0.01, posB.Z + 0.5));
        Check(!session.Teleporters.Update(session, 0.05), "Stepping off B should only unlatch.");
        session.Player.SetAbsolute(TeleporterController.ArrivalPosition(posB));
        Check(session.Teleporters.Update(session, 0.05), "Step back onto B did not teleport to A.");
        Check(Math.Abs(session.Player.Position.X - (posA.X + 0.5f)) < 0.01f, "Player did not return to A.");

        // Persistence round-trip preserves TeleporterRegistry.
        using var ms = new MemoryStream();
        WorldSerializer.WriteRegistered(ms, session.Capture());
        ms.Position = 0;
        var reloaded = WorldSerializer.ReadRegistered(ms);
        Check(reloaded.World.Teleporters.TryGetPartner(posA, out var reloadedPartner, out var reloadedId) && reloadedPartner == posB && reloadedId == pairA.PairId, "Teleporter registry lost on save/load.");

        // Bare-hand break always drops Teleporter preserving exact PairId.
        Check(MiningRules.Harvests(SubterraneanContent.TeleporterBlock, default) && MiningRules.Seconds(SubterraneanContent.TeleporterBlock, default) <= 1.0f, "Teleporter should break quickly by bare hand.");
        var mining = new MiningController(1);
        var breakInv = new Inventory();
        var hitA = new BlockHit(posA, new Point3(0, 1, 0), 1f);
        bool broke = false;
        for (int i = 0; i < 40 && !broke; i++) broke = mining.Update(flat, session.Items, hitA, true, 0.05f, breakInv);
        Check(broke, "Bare-hand mining did not break teleporter.");
        var dropped = session.Items.Entities.LastOrDefault(e => e.Item == SubterraneanContent.TeleporterItem);
        Check(dropped != null && dropped.PairId == pairA.PairId, "Broken teleporter did not preserve PairId.");
        Check(!flat.Teleporters.TryGetPairId(posA, out _), "Broken teleporter remained in registry.");
    }

    private static void InfiniteRoundTripAndVerticalTeleporter()
    {
        string dir = NewTempDir("inf-tele");
        GameSession session = null;
        GameSession reloaded = null;
        try
        {
            var world = World.OpenStreamed(173, Path.Combine(dir, "regions"), loaded: 2, render: 0, simulation: 0, generatorVersion: 6);
            world.SetOrigin(0, 0);
            world.SavedGameMode = GameMode.Survival;
            world.SavedDifficulty = Difficulty.Normal;

            var surfCell = new Point3(8, 64, 8);
            var deepCell = new Point3(8, -401, 8); // Floor section boundary (-401 is ceiling of section -26; feet land at -399.99 in section -25)
            PumpSection(world, SectionCoord.At(surfCell.X, surfCell.Y, surfCell.Z), () => world.IsLoaded(surfCell));
            Check(world.SetBlock(surfCell.X, surfCell.Y, surfCell.Z, SubterraneanContent.TeleporterBlock), "SetBlock surf teleporter failed.");
            world.SetBlock(surfCell.X, surfCell.Y + 1, surfCell.Z, BlockType.Air);
            world.SetBlock(surfCell.X, surfCell.Y + 2, surfCell.Z, BlockType.Air);

            PumpSection(world, SectionCoord.At(deepCell.X, deepCell.Y + 1, deepCell.Z), () => world.IsLoaded(deepCell) && world.IsLoaded(new Point3(deepCell.X, deepCell.Y + 2, deepCell.Z)));
            Check(world.SetBlock(deepCell.X, deepCell.Y, deepCell.Z, SubterraneanContent.TeleporterBlock), "SetBlock deep teleporter failed.");
            Check(world.SetBlock(deepCell.X, deepCell.Y + 1, deepCell.Z, BlockType.Air), "Clear deep headroom 1 failed.");
            Check(world.SetBlock(deepCell.X, deepCell.Y + 2, deepCell.Z, BlockType.Air), "Clear deep headroom 2 failed.");

            var pairId = Guid.NewGuid();
            world.Teleporters.RegisterPlaced(surfCell, pairId);
            world.Teleporters.RegisterPlaced(deepCell, pairId);

            var sack = new ItemStack(SubterraneanContent.ObsidianSack, 1);
            Check(ObsidianSack.TryInsert(sack, new(Items.Diamond, 3), out sack, out _), "Fill sack for Infinite save failed.");
            var glasses = new ItemStack(SubterraneanContent.LocatorGlasses, 1);
            var inv = new Inventory();
            inv.SetSlot(0, sack);
            inv.SetEquipment((int)ArmorSlot.Face, glasses);

            var surfArrival = TeleporterController.ArrivalPosition(surfCell);
            session = new GameSession("inf-save", new(world, "InfSub", new((float)surfArrival.X, (float)surfArrival.Y, (float)surfArrival.Z), 0f, 0f, inv));
            InfiniteWorldPersistence.Save(dir, session.Capture());
            session.CloseStreaming(checkpointIsCurrent: true);
            session = null;

            var loadedSave = InfiniteWorldPersistence.Load(dir);
            reloaded = new GameSession("inf-reload", loadedSave);
            Check(reloaded.Inventory[0] == sack, "Infinite save lost Obsidian Sack contents.");
            Check(reloaded.Inventory.Equipped((int)ArmorSlot.Face) == glasses, "Infinite save lost Face slot Locator Glasses.");
            Check(reloaded.World.Teleporters.TryGetPartner(surfCell, out var partner, out var gotId) && partner == deepCell && gotId == pairId, "Infinite save lost TeleporterRegistry.");

            // Ensure surface section is loaded, step onto surface teleporter, and stream down to deep y = -401 across section boundary.
            PumpSection(reloaded.World, SectionCoord.At(surfCell.X, surfCell.Y, surfCell.Z), () => reloaded.World.IsLoaded(surfCell));
            reloaded.Player.SetAbsolute(surfArrival);
            var surfBlock = reloaded.World.GetBlock(surfCell.X, surfCell.Y, surfCell.Z);
            bool tpUpdated = reloaded.Teleporters.Update(reloaded, 0.05);
            Check(tpUpdated && reloaded.PendingTeleport.HasValue,
                $"Infinite step-on teleporter did not queue PendingTeleport (surfBlock={surfBlock}, tpUpdated={tpUpdated}, pending={reloaded.PendingTeleport}, minY={reloaded.World.MinY}, maxY={reloaded.World.MaxY}, playerY={reloaded.Player.AbsolutePosition.Y}, contains={reloaded.World.Contains(surfCell.X, surfCell.Y, surfCell.Z)}, partnerOk={reloaded.World.Teleporters.TryGetPartner(surfCell, out var dp, out _)}:{dp}).");

            var sw = Stopwatch.StartNew();
            while (reloaded.PendingTeleport.HasValue)
            {
                reloaded.AdvanceStreaming(out _);
                if (sw.Elapsed.TotalSeconds > 30)
                    throw new TimeoutException("Vertical Infinite teleporter streaming timed out.");
                Thread.Sleep(1);
            }
            var deepArrival = TeleporterController.ArrivalPosition(deepCell);
            Check(reloaded.World.GetBlock(deepCell.X, deepCell.Y, deepCell.Z) == SubterraneanContent.TeleporterBlock, "Destination teleporter section not loaded on arrival.");
            Check(Math.Abs(reloaded.Player.AbsolutePosition.Y - deepArrival.Y) < 0.05, $"Player arrived at unexpected Y {reloaded.Player.AbsolutePosition.Y}.");
            Check(reloaded.Teleporters.LatchedCell == deepCell, "Arrival anti-ping-pong latch not armed on deep partner.");
        }
        finally
        {
            session?.CloseStreaming();
            reloaded?.CloseStreaming();
            SafeDeleteTempDir(dir);
        }
    }
}
