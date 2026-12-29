using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Input;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.Rendering;
using MDSM.UI;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class ArchitectureRefactorChecks
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class TestBossBehavior : IBossBehavior
    {
        public string Title => "TEST TITAN";
        public int Phase => 2;
        public uint AccentColorRgba => 0xCC3355FF;
        public int SpawnCalls, TickCalls, DeathCalls;
        public void OnSpawn(PassiveMob boss) => SpawnCalls++;
        public void OnTick(PassiveMob boss, float dt) => TickCalls++;
        public void OnDamaged(PassiveMob boss, int amount, DamageSource source) { }
        public void OnDeath(PassiveMob boss) => DeathCalls++;
        public ReadOnlySpan<HitboxPart> GetHitboxParts(PassiveMob boss) => ReadOnlySpan<HitboxPart>.Empty;
    }

    public static int Run()
    {
        try
        {
            CheckAll();
            Console.WriteLine("PASS: Architecture refactor invariants (Phases 1-6).");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    public static void CheckAll()
    {
        CheckCubicAndStorage();
        CheckTerrainAndBiomes();
        CheckEntitiesAndBossSeams();
        CheckRenderingRigs();
        CheckNetworkingFixes();
        CheckCoreUiAndGameplayFixes();
    }

    private static void CheckCubicAndStorage()
    {
        var ow = DimensionConfig.Overworld;
        Require(ow.Bounds.MinY <= -1_048_576 && ow.Bounds.BuildMinY <= -1_048_576 && ow.Bounds.MaxY >= 1_048_576 && ow.Bounds.BuildMaxY >= 1_048_576 && ow.Bounds.SectionCount == ((ow.Bounds.MaxY - ow.Bounds.MinY) >> 4) && ow.CubicStreaming, "Unexpected Overworld DimensionConfig bounds.");
        Require(DimensionConfig.LegacyOverworld.Bounds.MinY == 0 && DimensionConfig.LegacyOverworld.Bounds.MaxY == World.Height && !DimensionConfig.LegacyOverworld.CubicStreaming, "Unexpected LegacyOverworld DimensionConfig bounds.");
        Require(DimensionRegistry.TryGet(DimensionConfig.OverworldId, out var resolved) && ReferenceEquals(resolved, ow), "Overworld dimension missing from DimensionRegistry.");

        var chunk = new PaletteChunk();
        Require(chunk.SectionCount == 8, "PaletteChunk.SectionCount mismatch.");
        int stone = BlockStates.Default(BlockType.Stone);
        int grass = BlockStates.Default(BlockType.Grass);
        chunk[0] = stone;
        var roClone = chunk.CloneReadOnly();
        Require(roClone[0] == stone, "CloneReadOnly did not preserve cell data.");
        roClone[0] = grass;
        Require(chunk[0] == stone && roClone[0] == grass, "CloneReadOnly write mutated source chunk.");
        chunk[1] = grass;
        Require(roClone[1] == BlockStates.Default(BlockType.Air), "Source chunk write mutated CloneReadOnly copy.");

        Require(Coordinates.FloorDiv(-1, 16) == -1 && Coordinates.Mod(-1, 16) == 15, "Signed negative floor division/mod incorrect.");
        Require(Coordinates.FloorDiv(-17, 16) == -2 && Coordinates.Mod(-17, 16) == 15, "Signed multi-chunk floor division/mod incorrect.");
        Require(SectionCoord.At(-1, 33, -17) == new SectionCoord(-1, 2, -2), "SectionCoord.At signed math incorrect.");
    }

    private static void CheckTerrainAndBiomes()
    {
        foreach (Biome biome in Enum.GetValues<Biome>())
        {
            var def = BiomeRegistry.Get(biome);
            Require(def != null && def.Id == biome && !string.IsNullOrWhiteSpace(def.DisplayName), $"BiomeRegistry missing valid entry for {biome}.");
        }

        int ran = 0;
        var pipeline = new ComposableChunkGenerator()
            .Add(new TestStage("A", () => ran += 1))
            .Add(new TestStage("B", () => ran += 10));
        pipeline.Run(new GenerationContext(173, new ChunkAddress(0, 0), DimensionConfig.Overworld, System.Threading.CancellationToken.None));
        Require(ran == 11, "ComposableChunkGenerator did not run stages in order.");
    }

    private sealed class TestStage(string name, Action run) : IChunkGenerationStage
    {
        public string Name => name;
        public void Execute(GenerationContext context) => run();
    }

    private static void CheckEntitiesAndBossSeams()
    {
        foreach (MobSpecies sp in Enum.GetValues<MobSpecies>())
        {
            Require(MobRegistry.TryGet(sp, out var arch) && arch.Species == sp, $"MobRegistry missing species {sp}.");
            if (sp >= MobSpecies.Deer && sp <= MobSpecies.Owl)
                Require(!MobDefinitions.IsHostile(sp), $"Wildlife species {sp} should not be classified as hostile.");
        }
        Require(MobDefinitions.IsHostile(MobSpecies.Zombie) && MobDefinitions.IsHostile(MobSpecies.Skeleton) && MobDefinitions.IsHostile(MobSpecies.Spider),
            "Core hostiles must report IsHostile=true.");

        var grid = new EntitySpatialGrid();
        grid.Clear(4);
        grid.Insert(0, new WorldPosition(1.0, 64, 1.0));
        grid.Insert(1, new WorldPosition(4.0, 64, 2.0));
        grid.Insert(2, new WorldPosition(120.0, 64, 120.0));
        var nearby = new List<int>();
        grid.QueryNeighbors(new WorldPosition(2.0, 64, 1.5), 1, nearby);
        Require(nearby.Contains(0) && nearby.Contains(1) && !nearby.Contains(2), "EntitySpatialGrid neighbor query mismatch.");

        var bossMob = new PassiveMob(new MobState(MobSpecies.Zombie, new Vector3(16.5f, 1f, 16.5f), 0f, MobDefinitions.Get(MobSpecies.Zombie).MaximumHealth, Id: Guid.NewGuid()), 1);
        var behavior = new TestBossBehavior();
        var tracker = new BossEncounterTracker();
        tracker.Register(bossMob, behavior);
        Require(behavior.SpawnCalls == 1 && tracker.ActiveCount == 1, "Boss registration did not invoke OnSpawn.");
        tracker.Tick(0.05f);
        Require(behavior.TickCalls == 1, "BossEncounterTracker.Tick did not invoke OnTick.");
        var bars = tracker.ActiveBars();
        Require(bars.Count == 1 && bars[0].Title == "TEST TITAN" && bars[0].Phase == 2, "BossEncounterTracker.ActiveBars mismatch.");
        bossMob.Damage(bossMob.Health, Vector3.Zero, knockback: false, creativeAttacker: false);
        tracker.Tick(0.05f);
        Require(behavior.DeathCalls == 1 && tracker.ActiveCount == 0, "BossEncounterTracker did not clean up dead boss and invoke OnDeath.");
    }

    private static void CheckRenderingRigs()
    {
        var allSpecies = Enum.GetValues<MobSpecies>();
        var pose = new MobPose();
        foreach (MobSpecies sp in allSpecies)
        {
            var model = PassiveMobModels.GetModel(sp);
            Require(model.BoneCount > 0 && model.Cubes.Count > 0, $"{sp} rig failed to compile bones/cubes.");
            pose.Bind(model);
            var mob = new PassiveMob(new MobState(sp, new Vector3(0.5f, 1f, 0.5f), 0f, MobDefinitions.Get(sp).MaximumHealth), 1);
            MobAnimator.PopulatePose(mob, pose);
        }
    }

    private static void CheckNetworkingFixes()
    {
        // 1. 13-byte DiscoveryReply (1-char world + 1-char host => 13 payload bytes).
        byte[] replyBytes = LanDiscovery.EncodeReply(new DiscoveryReplyPacket(42u, 26950, 1, 8, GameMode.Survival, "A", "B"));
        Require(replyBytes.Length == NetworkProtocol.HeaderBytes + 13, $"Expected 13-byte DiscoveryReply payload, got {replyBytes.Length - NetworkProtocol.HeaderBytes}.");
        Require(NetworkProtocol.TryDecode(replyBytes, out var frame) && frame.Type == MessageType.DiscoveryReply, "13-byte DiscoveryReply rejected by NetworkProtocol.");
        Require(LanDiscovery.TryDecodeReply(replyBytes, out var decodedReply) && decodedReply.WorldName == "A" && decodedReply.HostName == "B", "13-byte DiscoveryReply failed to decode.");

        // 2. WorldSnapshot & WorldClock season/biome round-trip + legacy shorter payload compatibility.
        var snap = new WorldSnapshotPacket(173, 5, GameMode.Creative, Difficulty.Hard, true, 120.0, true, 10.0, 20.0, 64f,
            new WorldPosition(8.5, 80, 8.5), "Test", "Host", WorldGeneratorRegistry.Beta.Value, 7u,
            SeasonsMode.On, Season.Autumn, Season.Winter, false);
        byte[] snapBytes = MultiplayerCodec.EncodeWorldSnapshot(snap);
        Require(MultiplayerCodec.TryDecodeWorldSnapshot(snapBytes, out var snapOut)
            && snapOut.AssignedPeerId == 7u && snapOut.Seasons == SeasonsMode.On
            && snapOut.CurrentSeason == Season.Autumn && snapOut.SeasonOverride == Season.Winter && !snapOut.NoiseBiomes,
            "WorldSnapshot v3 season/biome round-trip failed.");
        // Strip trailing 4 season/biome bytes -> legacy v2 snapshot must still decode.
        Require(MultiplayerCodec.TryDecodeWorldSnapshot(snapBytes.AsSpan(0, snapBytes.Length - 4), out var legacySnap)
            && legacySnap.AssignedPeerId == 7u && legacySnap.Seasons == SeasonsMode.Off && legacySnap.NoiseBiomes,
            "Legacy WorldSnapshot v2 failed to decode.");

        byte[] clockBytes = MultiplayerCodec.EncodeWorldClock(new WorldClockPacket(60.0, true, 1.0, 2.0, 48f, GameMode.Survival, Difficulty.Normal, Season.Winter));
        Require(clockBytes.Length == 33, "Expected 33-byte extended WorldClock.");
        Require(MultiplayerCodec.TryDecodeWorldClock(clockBytes, out var clockOut) && clockOut.CurrentSeason == Season.Winter, "Extended WorldClock round-trip failed.");
        Require(MultiplayerCodec.TryDecodeWorldClock(clockBytes.AsSpan(0, 32), out var legacyClock) && legacyClock.CurrentSeason == Season.Spring, "Legacy 32-byte WorldClock failed to decode.");

        // 3. WriteStack/TryReadStack nametag CustomName round-trip + InventorySync oversized extras splitting without overflow.
        var inv = Inventory.CreateNewWorld();
        var inter = new InventoryInteraction(inv);
        var namedTag = new ItemStack(WildlifeContent.Nametag, 1, 0, Guid.Empty, "SIR_HOPKINS");
        inv.SetSlot(0, namedTag);
        for (int s = 1; s < Inventory.SlotCount; s++)
            inv.SetSlot(s, new ItemStack(Items.Tool(ToolTier.Diamond, ToolKind.Pickaxe), 1, 100, Guid.NewGuid(), "LONG_PICKAXE_NAME_01"));
        var craft = new CraftingGrid(3);
        for (int i = 0; i < craft.SlotCount; i++)
            craft.SetSlot(i, new ItemStack(Items.Tool(ToolTier.Diamond, ToolKind.Pickaxe), 1, 100, Guid.NewGuid(), "LONG_CRAFT_NAME_0001"));
        inter.SetCursor(new ItemStack(Items.Tool(ToolTier.Iron, ToolKind.Sword), 1, 50, Guid.NewGuid(), "LONG_CURSOR_NAME_001"));
        for (int a = 0; a < 4; a++)
            inv.SetEquipment(a, new ItemStack(Items.Armor(ArmorMaterial.Diamond, (ArmorSlot)a), 1, 100, Guid.NewGuid(), "LONG_ARMOR_NAME_0001"));
        var batches = MultiplayerCodec.EncodeInventorySyncBatches(inv, inter, craft, forceSelectedSlot: true);
        Require(batches.Count >= 2, $"Expected InventorySync with large extras to split into multiple packets (got {batches.Count}).");
        foreach (byte[] batch in batches)
        {
            Require(batch.Length <= NetworkProtocol.MaximumPayloadBytes, $"InventorySync batch exceeded MTU payload ({batch.Length}).");
            Require(MultiplayerCodec.TryDecodeInventorySync(batch, out _), "InventorySync batch failed to decode.");
        }
        bool sawCustomName = false;
        foreach (byte[] batch in batches)
            if (MultiplayerCodec.TryDecodeInventorySync(batch, out var parsed))
                for (int i = 0; i < parsed.Slots.Length; i++)
                    if (parsed.StartSlot + i == 0 && parsed.Slots[i].CustomName == "SIR_HOPKINS")
                        sawCustomName = true;
        Require(sawCustomName, "InventorySync dropped ItemStack.CustomName.");
    }

    private static void CheckCoreUiAndGameplayFixes()
    {
        // 1. All 9 new PixelFont glyphs have ink.
        foreach (char ch in "~\\#$&*^{}")
        {
            bool anyInk = false;
            for (int r = 0; r < 7 && !anyInk; r++)
            for (int c = 0; c < 5 && !anyInk; c++)
                anyInk |= PixelFont.Ink(ch, r, c);
            Require(anyInk, $"PixelFont missing glyph ink for '{ch}'.");
        }

        // 2. CraftingGrid.Preview dirty cache invalidates on SetSlot and returns matching output.
        var grid = new CraftingGrid(2);
        Require(grid.Preview.IsEmpty, "Empty crafting grid preview must be empty.");
        grid.SetSlot(0, new ItemStack(Items.FromBlock(BlockType.WoodLog), 1));
        Require(grid.Preview.Item == Items.FromBlock(BlockType.WoodenPlanks) && grid.Preview.Count == 4, "CraftingGrid.Preview did not update after SetSlot.");
        grid.SetSlot(0, default);
        Require(grid.Preview.IsEmpty, "CraftingGrid.Preview did not invalidate when cleared.");

        // 3. CommandCompletion: uppercase @E, type=tnt, type=boat, quoted token.
        var killTypes = CommandCompletion.Candidates("/kill @E type=", 15, out _, out _);
        Require(Array.IndexOf(killTypes, "type=tnt") >= 0 && Array.IndexOf(killTypes, "type=boat") >= 0,
            "CommandCompletion missing type=tnt/type=boat or case-insensitive @E.");
        var quoted = CommandCompletion.Candidates("/locate biome \"wil", 18, out _, out _);
        Require(Array.IndexOf(quoted, "willow_fen") >= 0, "CommandCompletion failed on quoted token prefix.");

        // 4. BedSleepController.Reframe & PlayerVisualTracker.Reframe.
        var sleep = new BedSleepController();
        sleep.Reframe(new Vector3(16, 0, -32));
        Require(sleep.ReturnCameraPosition == new Vector3(16, 0, -32), "BedSleepController.Reframe did not shift ReturnCameraPosition.");

        var visual = new PlayerVisualTracker();
        visual.Reset(new Vector3(10, 5, 10), 0f);
        visual.Reframe(new Vector3(-16, 0, 16));
        var dummyPlayer = new Player(new Vector3(-6, 5, 26));
        visual.Update(dummyPlayer, new Camera(), 0.05f);
        Require(visual.WalkBlend < 0.01f, "PlayerVisualTracker.Reframe caused phantom walking speed.");

        // 5. BreathHud offset: 0 (no armor), 10 (1..20 armor), 20 (>20 armor).
        var vp = new Microsoft.Xna.Framework.Graphics.Viewport(0, 0, 1280, 720);
        int scale = ClassicHudLayout.Scale(vp);
        int armorY = ClassicHudLayout.Armor(vp).Y;
        Require(BreathHud.Bounds(vp, 0).Y == armorY, "BreathHud offset for 0 armor should be 0.");
        Require(BreathHud.Bounds(vp, 10).Y == armorY - 10 * scale, "BreathHud offset for 10 armor should be 10*scale.");
        Require(BreathHud.Bounds(vp, 22).Y == armorY - 20 * scale, "BreathHud offset for 22 armor should be 20*scale.");
    }
}
