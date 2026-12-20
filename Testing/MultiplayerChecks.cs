using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class MultiplayerChecks
{
    internal static readonly (string Name, Action Check)[] All =
    {
        ("Multiplayer Phase 1-4 codecs, identity, persistence, chunk transfer, multi-center streaming and LAN discovery", Offline),
        ("Multiplayer Phase 1-2 loopback host and clients join, stream chunks, sync blocks, correct, save and reconnect", Loopback),
        ("Multiplayer Phase 3 loopback inventories, shared chest anti-dupe, entity replication, combat, pickup, food and respawn", Phase3Loopback),
        ("Multiplayer Phase 4 loopback LAN discovery query/reply and hostname/address resolution", Phase4LanDiscovery),
        ("Multiplayer loopback full singleplayer parity: hazards, PvP, multi-player AI, mob interactions, sleep, signs, chat, pick-block, machine stats and falling blocks", FullParityLoopback),
        ("Multiplayer loopback playtest fixes: prism model facing, color sync, towers, ops/commands/tp, per-player gamemode, creative bow and Far Lands separation", PlaytestFixesLoopback)
    };

    internal static int Run()
    {
        try
        {
            foreach (var test in All)
            {
                test.Check();
                Console.WriteLine("PASS: " + test.Name);
            }
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }

    internal static int RunGraphics()
    {
        try
        {
            using var game = new AvatarPreview();
            game.Run();
            Check(game.Passed, "Remote player GPU preview did not complete.");
            Console.WriteLine("PASS: Remote player voxel avatar and nametag GPU rendering.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }

    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }

    internal static void Offline()
    {
        // Settings PlayerId / PlayerName persistence & sanitization
        string root = Path.Combine(Path.GetFullPath(AppContext.BaseDirectory), ".mp-offline-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var store = new SettingsStore(Path.Combine(root, "settings.json"));
            var settings = new GameSettings { PlayerName = "  Rusty\tHero  ", PlayerColor = 5 };
            Guid id = settings.PlayerId;
            Check(id != Guid.Empty && settings.PlayerName == "RustyHero" && settings.PlayerColor == 5, "Player identity/color sanitization failed.");
            store.Save(settings);
            var reloaded = store.Load();
            Check(reloaded.PlayerId == id && reloaded.PlayerName == "RustyHero" && reloaded.PlayerColor == 5, "Player identity/color did not round-trip in settings.json.");
            Check(GameSettings.SanitizePlayerName("   ") == "PLAYER", "Blank name did not fall back to PLAYER.");

            // Codec round-trips and bounds rejection
            var join = new PlayerJoinPacket(id, "Alice", 3);
            Check(MultiplayerCodec.TryDecodeJoin(MultiplayerCodec.EncodeJoin(join), out var joinOut) && joinOut.PlayerId == id && joinOut.Name == "Alice" && joinOut.ColorIndex == 3, "Join codec failed.");
            Check(!MultiplayerCodec.TryDecodeJoin(new byte[17], out _), "Truncated join accepted.");
            var towerPkt = new TowerLightsPacket(new[] { new Point3(10, 78, -20), new Point3(12550821, 90, 4) });
            Check(MultiplayerCodec.TryDecodeTowerLights(MultiplayerCodec.EncodeTowerLights(towerPkt), out var towerOut)
                && towerOut.ActiveLamps.Length == 2 && towerOut.ActiveLamps[1] == new Point3(12550821, 90, 4), "TowerLights codec failed.");

            // Verify Blockbench player model (.bbmodel) height, rich cube geometry, and exact camera-facing yaw alignment
            var modelMesh = new CuboidModelBuilder(64, 64);
            foreach (float yaw in new[] { 0f, MathHelper.PiOver2, -MathHelper.PiOver2, MathF.PI })
            {
                modelMesh.Clear();
                var rv = new RemotePlayerVisual(1, id, "Test", new WorldPosition(0, 0, 0), yaw, 0f, 2);
                RemotePlayerRenderer.AppendAvatar(modelMesh, rv, Vector3.Zero);
                Check(modelMesh.Count >= 12 * 36, $"Blockbench player model missing expected cubes ({modelMesh.Count} verts).");
                float minY = float.MaxValue, maxY = float.MinValue;
                Vector3 headSum = Vector3.Zero; int headVerts = 0;
                for (int v = 0; v < modelMesh.Count; v++)
                {
                    Vector3 vp = modelMesh.Vertices[v].Position;
                    if (vp.Y < minY) minY = vp.Y;
                    if (vp.Y > maxY) maxY = vp.Y;
                    if (vp.Y > 1.33f) { headSum += vp; headVerts++; }
                }
                Check(MathF.Abs(minY) < 0.02f && maxY is > 1.78f and < 1.92f, $"Player .bbmodel height unexpected ({minY}..{maxY}).");
                Check(headVerts >= 36, "Player head vertices missing.");
                // Verify head forward offset (-Z in local space rotated by -yaw) aligns with Camera.HorizontalForward
                var testState = RemotePlayerRenderer.FromRemote(rv, Vector3.Zero);
                var bones = new Dictionary<string, Matrix>(StringComparer.Ordinal);
                PlayerModels.AppendPlayer(modelMesh, in testState, bones);
                Check(bones.TryGetValue("head", out Matrix headMat), "Missing head bone matrix.");
                Vector3 headForward = Vector3.TransformNormal(Vector3.Forward, headMat);
                Vector3 expectedForward = new(MathF.Sin(yaw), 0, -MathF.Cos(yaw));
                float dot = Vector3.Dot(Vector3.Normalize(new Vector3(headForward.X, 0, headForward.Z)), expectedForward);
                Check(dot > 0.99f, $"Player head faced the wrong direction for yaw={yaw} (headForward={headForward}, expected={expectedForward}).");
            }

            // Creative bow: infinite arrows without consuming arrows, plus draw-back animation transform
            var bowWorld = PigChecks.Flat();
            var bowInv = Inventory.CreateNewWorld();
            bowInv.SetSlot(0, new ItemStack(Items.Bow, 1));
            var bowProj = new Projectiles(bowWorld);
            var bowCtrl = new BowController();
            bowCtrl.Update(bowInv, bowProj, new Vector3(32.5f, 2.5f, 32.5f), Vector3.Forward, true, 0.5f, creative: true);
            Check(bowCtrl.Power >= 0.49f, "Creative bow refused to draw with 0 arrows.");
            Check(bowCtrl.Update(bowInv, bowProj, new Vector3(32.5f, 2.5f, 32.5f), Vector3.Forward, false, 0.01f, creative: true) && bowProj.Arrows.Count == 1,
                "Creative bow failed to fire with 0 arrows.");
            bowInv.SetSlot(1, new ItemStack(Items.Arrow, 5));
            bowCtrl.Update(bowInv, bowProj, new Vector3(32.5f, 2.5f, 32.5f), Vector3.Forward, true, 0.5f, creative: true);
            Check(bowCtrl.Update(bowInv, bowProj, new Vector3(32.5f, 2.5f, 32.5f), Vector3.Forward, false, 0.01f, creative: true) && bowInv[1].Count == 5,
                "Creative bow consumed arrows from inventory.");
            Matrix drawMat = HeldItemPose.BowDraw(1f, 0.5f);
            Check(drawMat.Translation.Z > 0.1f, "Held bow draw animation did not pull back toward camera.");

            var input = new PlayerInputPacket(42, new WorldPosition(12550824.5, 72.25, -9000.75), 1.25f, -0.4f, 2.5f, PlayerPoseFlags.Walking | PlayerPoseFlags.Swinging, "mdsm:stone");
            Check(MultiplayerCodec.TryDecodePlayerInput(MultiplayerCodec.EncodePlayerInput(input), out var inOut)
                && inOut.Sequence == 42 && inOut.Position == input.Position && inOut.HeldItemKey == "mdsm:stone" && inOut.Flags == input.Flags, "PlayerInput codec failed.");

            var snap = new WorldSnapshotPacket(173, 5, GameMode.Survival, Difficulty.Normal, true, 320.5, true, 128.0, -64.0, 120f, new WorldPosition(10.5, 80, -4.5), "Friends World", "Host", "mdsm:beta");
            Check(MultiplayerCodec.TryDecodeWorldSnapshot(MultiplayerCodec.EncodeWorldSnapshot(snap), out var snapOut)
                && snapOut.Seed == 173 && snapOut.WorldName == "Friends World" && snapOut.HostName == "Host" && snapOut.WeatherActive, "WorldSnapshot codec failed.");

            var clock = new WorldClockPacket(600.0, false, 0, 0, 0, GameMode.Creative, Difficulty.Hard);
            Check(MultiplayerCodec.TryDecodeWorldClock(MultiplayerCodec.EncodeWorldClock(clock), out var clockOut)
                && clockOut.GameMode == GameMode.Creative && clockOut.Difficulty == Difficulty.Hard, "WorldClock codec failed.");

            var corr = new PlayerCorrectionPacket(7, new WorldPosition(1.5, 65, 2.5), 14.5, false);
            Check(MultiplayerCodec.TryDecodePlayerCorrection(MultiplayerCodec.EncodePlayerCorrection(corr), out var corrOut)
                && corrOut.LastSequence == 7 && Math.Abs(corrOut.Health - 14.5) < 1e-9, "PlayerCorrection codec failed.");

            var life = new EntityLifecyclePacket(EntityLifecycleKind.PlayerJoined, 3, id, "Bob", new WorldPosition(5, 70, 5), 0.5f, -0.2f);
            Check(MultiplayerCodec.TryDecodeEntityLifecycle(MultiplayerCodec.EncodeEntityLifecycle(life), out var lifeOut)
                && lifeOut.PeerId == 3 && lifeOut.Name == "Bob", "EntityLifecycle joined codec failed.");
            var left = new EntityLifecyclePacket(EntityLifecycleKind.PlayerLeft, 3, Guid.Empty, "", default, 0, 0);
            Check(MultiplayerCodec.TryDecodeEntityLifecycle(MultiplayerCodec.EncodeEntityLifecycle(left), out var leftOut)
                && leftOut.Kind == EntityLifecycleKind.PlayerLeft && leftOut.PeerId == 3, "EntityLifecycle left codec failed.");

            var state = new EntityStatePacket(99, 3, new WorldPosition(-500.25, 68, 1200.5), -1.1f, 0.3f, 4.2f, PlayerPoseFlags.Crouching, "mdsm:iron_pickaxe");
            Check(MultiplayerCodec.TryDecodeEntityState(MultiplayerCodec.EncodeEntityState(state), out var stateOut)
                && stateOut.Tick == 99 && stateOut.PeerId == 3 && stateOut.HeldItemKey == "mdsm:iron_pickaxe", "EntityState codec failed.");

            // Phase 2 codecs: chunk request, slice, block delta, break/place/use
            var creq = new ChunkRequestPacket(ChunkRequestAction.Subscribe, new ChunkAddress(-3, 5));
            Check(MultiplayerCodec.TryDecodeChunkRequest(MultiplayerCodec.EncodeChunkRequest(creq), out var creqOut)
                && creqOut.Action == ChunkRequestAction.Subscribe && creqOut.Address == new ChunkAddress(-3, 5), "ChunkRequest codec failed.");

            var trapState = new RegisteredBlockState(RuntimeContent.Key(WoodenTrapdoors.Block), new[]
            {
                new KeyValuePair<string, string>("color", "clear"),
                new KeyValuePair<string, string>("facing", "east"),
                new KeyValuePair<string, string>("open", "true"),
                new KeyValuePair<string, string>("half", "top"),
                new KeyValuePair<string, string>("hinge", "left")
            });
            var delta = new BlockDeltaPacket(new Point3(-48, 65, 80), trapState);
            Check(MultiplayerCodec.TryDecodeBlockDelta(MultiplayerCodec.EncodeBlockDelta(delta), out var deltaOut)
                && deltaOut.Cell == delta.Cell && deltaOut.State.Block == trapState.Block && deltaOut.State.Properties["open"] == "true", "BlockDelta codec failed.");

            var brk = new BlockBreakRequestPacket(new Point3(-10, 64, 12));
            Check(MultiplayerCodec.TryDecodeBlockBreak(MultiplayerCodec.EncodeBlockBreak(brk), out var brkOut) && brkOut.Cell == brk.Cell, "BlockBreak codec failed.");
            var plc = new BlockPlaceRequestPacket(new Point3(-10, 64, 12), new Point3(0, 1, 0), 1.5f, 2, "mdsm:cobblestone");
            Check(MultiplayerCodec.TryDecodeBlockPlace(MultiplayerCodec.EncodeBlockPlace(plc), out var plcOut)
                && plcOut.Cell == plc.Cell && plcOut.Normal == plc.Normal && plcOut.HotbarSlot == 2 && plcOut.ItemKey == "mdsm:cobblestone", "BlockPlace codec failed.");
            var use = new BlockUseRequestPacket(new Point3(-10, 65, 12));
            Check(MultiplayerCodec.TryDecodeBlockUse(MultiplayerCodec.EncodeBlockUse(use), out var useOut) && useOut.Cell == use.Cell, "BlockUse codec failed.");

            // Phase 3 codecs: inventory actions, batched inventory/container sync, vitals, entities
            var invAct = new InventoryActionPacket(InventoryActionKind.DoubleClick, 2, 12, 1, 3, "mdsm:coal");
            Check(MultiplayerCodec.TryDecodeInventoryAction(MultiplayerCodec.EncodeInventoryAction(invAct), out var invActOut)
                && invActOut.Kind == invAct.Kind && invActOut.Region == 2 && invActOut.Slot == 12 && invActOut.ItemKey == "mdsm:coal", "InventoryAction codec failed.");

            var openReq = new ContainerOpenRequestPacket(new Point3(12, 64, -8));
            Check(MultiplayerCodec.TryDecodeContainerOpen(MultiplayerCodec.EncodeContainerOpen(openReq), out var openOut) && openOut.Cell == openReq.Cell, "ContainerOpen codec failed.");
            Check(MultiplayerCodec.TryDecodeEatItem(MultiplayerCodec.EncodeEatItem(new EatItemRequestPacket(3)), out var eatOut) && eatOut.HotbarSlot == 3, "EatItem codec failed.");
            Check(MultiplayerCodec.TryDecodeAttackEntity(MultiplayerCodec.EncodeAttackEntity(new AttackEntityRequestPacket(1_000_005, 0)), out var atkOut) && atkOut.EntityId == 1_000_005, "AttackEntity codec failed.");
            Check(MultiplayerCodec.TryDecodeRespawnRequest(MultiplayerCodec.EncodeRespawnRequest()), "RespawnRequest codec failed.");
            Check(MultiplayerCodec.TryDecodeDropSelected(MultiplayerCodec.EncodeDropSelected(new DropSelectedRequestPacket(2, true)), out var dropSelOut) && dropSelOut.WholeStack, "DropSelected codec failed.");
            var fire = new ProjectileFireRequestPacket(ProjectileKind.Arrow, 0, new WorldPosition(10.5, 66.2, -4.5), 0f, 0.2f, -1f, 0.85f);
            Check(MultiplayerCodec.TryDecodeProjectileFire(MultiplayerCodec.EncodeProjectileFire(fire), out var fireOut) && fireOut.Kind == ProjectileKind.Arrow && MathF.Abs(fireOut.Power - 0.85f) < 1e-5f, "ProjectileFire codec failed.");

            // Full 36-slot unique tool inventory splits cleanly into <= MaximumPayloadBytes packets.
            var fullTools = Inventory.CreateNewWorld();
            for (int s = 0; s < Inventory.SlotCount; s++)
                fullTools.SetSlot(s, new ItemStack(Items.Tool(ToolTier.Iron, ToolKind.Pickaxe), 1, 100 + s));
            fullTools.SetEquipment(0, new ItemStack(Items.Armor(ArmorMaterial.Iron, ArmorSlot.Helmet), 1, 150));
            var toolInter = new InventoryInteraction(fullTools);
            toolInter.Click(0, false);
            var toolBatches = MultiplayerCodec.EncodeInventorySyncBatches(fullTools, toolInter, new CraftingGrid(2));
            Check(toolBatches.Count >= 1, "InventorySync batches empty.");
            var rebuiltInv = Inventory.CreateNewWorld();
            bool sawExtras = false;
            foreach (byte[] batch in toolBatches)
            {
                Check(batch.Length <= NetworkProtocol.MaximumPayloadBytes, "InventorySync batch exceeded MTU payload budget.");
                Check(MultiplayerCodec.TryDecodeInventorySync(batch, out var decodedSync), "InventorySync decode failed.");
                for (int i = 0; i < decodedSync.Slots.Length; i++) rebuiltInv.SetSlot(decodedSync.StartSlot + i, decodedSync.Slots[i]);
                if (decodedSync.HasExtras) { sawExtras = true; Check(decodedSync.Cursor == toolInter.Cursor && decodedSync.Armor[0].Durability == 150, "InventorySync extras mismatch."); }
            }
            Check(sawExtras && rebuiltInv[35].Durability == 135, "InventorySync round-trip lost slots or extras.");

            var vitals = new PlayerVitalsPacket(12.5, false, 10f, 3f, true, new WorldPosition(4, 65, 4));
            Check(MultiplayerCodec.TryDecodePlayerVitals(MultiplayerCodec.EncodePlayerVitals(vitals), out var vitOut) && vitOut.Respawned && Math.Abs(vitOut.Health - 12.5) < 1e-9, "PlayerVitals codec failed.");

            var mobSp = new MobSpawnPacket(1_000_001, MobSpecies.Sheep, new WorldPosition(5, 65, 5), 1.2f, 8, WorldEntityFlags.Sheared | WorldEntityFlags.Walking);
            Check(MultiplayerCodec.TryDecodeMobSpawn(MultiplayerCodec.EncodeMobSpawn(mobSp), out var mobSpOut) && mobSpOut.Species == MobSpecies.Sheep && (mobSpOut.Flags & WorldEntityFlags.Sheared) != 0, "MobSpawn codec failed.");
            var dropSp = new DropSpawnPacket(1_000_002, new ItemStack(Items.Coal, 12), new WorldPosition(6, 65, 6), 1.5f);
            Check(MultiplayerCodec.TryDecodeDropSpawn(MultiplayerCodec.EncodeDropSpawn(dropSp), out var dropSpOut) && dropSpOut.Stack == dropSp.Stack, "DropSpawn codec failed.");
            var projSp = new ProjectileSpawnPacket(1_000_003, ProjectileKind.Snowball, false, new WorldPosition(7, 67, 7), 1f, 2f, 3f);
            Check(MultiplayerCodec.TryDecodeProjectileSpawn(MultiplayerCodec.EncodeProjectileSpawn(projSp), out var projSpOut) && projSpOut.Kind == ProjectileKind.Snowball, "ProjectileSpawn codec failed.");
            Check(MultiplayerCodec.TryDecodeEntityRemoved(MultiplayerCodec.EncodeEntityRemoved(1_000_003), out uint remId) && remId == 1_000_003, "EntityRemoved codec failed.");
            var wState = new WorldEntityStatePacket(55, 1_000_001, new WorldPosition(5.5, 65, 5.2), 1.4f, 2.1f, WorldEntityFlags.Hurt, 6, 1);
            Check(MultiplayerCodec.TryDecodeWorldEntityState(MultiplayerCodec.EncodeWorldEntityState(wState), out var wStateOut) && wStateOut.EntityId == 1_000_001 && wStateOut.Health == 6, "WorldEntityState codec failed.");

            // Phase 4 codecs & address parsing
            byte[] qBytes = LanDiscovery.EncodeQuery(new DiscoveryQueryPacket(0x1234ABCD));
            Check(LanDiscovery.TryDecodeQuery(qBytes, out var qOut) && qOut.Nonce == 0x1234ABCD, "DiscoveryQuery codec failed.");
            byte[] rBytes = LanDiscovery.EncodeReply(new DiscoveryReplyPacket(0x1234ABCD, 26950, 2, 8, GameMode.Survival, "Friends LAN", "HostPlayer"));
            Check(LanDiscovery.TryDecodeReply(rBytes, out var rOut) && rOut.ServerPort == 26950 && rOut.WorldName == "Friends LAN" && rOut.HostName == "HostPlayer", "DiscoveryReply codec failed.");
            Check(LanDiscovery.TryParseAddress("192.168.1.42", out string h1, out int p1, out _) && h1 == "192.168.1.42" && p1 == 26950, "Default port parse failed.");
            Check(LanDiscovery.TryParseAddress("play.example.com:27000", out string h2, out int p2, out _) && h2 == "play.example.com" && p2 == 27000, "Hostname:port parse failed.");
            Check(!LanDiscovery.TryParseAddress("127.0.0.1:99999", out _, out _, out _), "Out-of-range port accepted.");
            Check(!LanDiscovery.TryParseAddress("   ", out _, out _, out _), "Blank address accepted.");
            var resolved = LanDiscovery.ResolveAsync("127.0.0.1:26955").GetAwaiter().GetResult();
            Check(resolved.Address.Equals(IPAddress.Loopback) && resolved.Port == 26955, "IPv4 ResolveAsync failed.");
            using (var defaultClient = new MultiplayerClient())
                Check(defaultClient.BindAddress.Equals(IPAddress.Any), "MultiplayerClient must bind IPAddress.Any (0.0.0.0) so LAN and port-forwarded WAN connections work.");

            // ChunkWireCodec compress -> slice -> out-of-order reassembly -> remote world apply/delta/unload
            var sourceChunk = new PaletteChunk();
            int stoneHandle = BlockStates.Default(BlockType.Stone);
            int trapHandle = BlockStates.Intern(trapState);
            for (int y = 0; y < 8; y++)
            for (int z = 0; z < 16; z++)
            for (int x = 0; x < 16; x++)
                sourceChunk[(y * 16 + z) * 16 + x] = stoneHandle;
            sourceChunk[(8 * 16 + 4) * 16 + 3] = trapHandle;

            var (compressed, rawLen) = ChunkWireCodec.Compress(sourceChunk);
            var slices = ChunkWireCodec.Slice(1, new ChunkAddress(-2, -1), compressed, rawLen);
            Check(slices.Count >= 1, "Chunk slicing produced no slices.");
            var reassembler = new ChunkReassembler();
            PaletteChunk decoded = null;
            ChunkAddress decodedAddr = default;
            for (int i = slices.Count - 1; i >= 0; i--) // Reverse order tests out-of-order reassembly
            {
                Check(MultiplayerCodec.TryDecodeChunkSlice(slices[i], out var s), "Chunk slice decode failed.");
                reassembler.Accept(s, out decodedAddr, out decoded);
            }
            Check(decoded != null && decodedAddr == new ChunkAddress(-2, -1), "Chunk reassembly did not complete.");
            var remoteWorld = World.OpenRemote(173, render: 4);
            remoteWorld.ApplyRemoteChunk(decodedAddr, decoded);
            Check(remoteWorld.IsLoaded(new Point3(-32, 0, -16)), "Remote chunk not loaded.");
            Check(remoteWorld.GetBlock(-32 + 3, 8, -16 + 4) == WoodenTrapdoors.Block
                && remoteWorld.BlockState(new Point3(-32 + 3, 8, -16 + 4)).Properties["open"] == "true", "Remote chunk lost registered block state.");
            Check(remoteWorld.ApplyRemoteBlockState(new Point3(-32 + 3, 8, -16 + 4), BlockStates.Get(BlockStates.Default(BlockType.Air)).State), "Remote block delta failed.");
            Check(remoteWorld.GetBlock(-32 + 3, 8, -16 + 4) == BlockType.Air, "Remote block delta did not clear block.");
            Check(remoteWorld.UnloadRemoteChunk(decodedAddr) && !remoteWorld.IsLoaded(new Point3(-32, 0, -16)), "Remote chunk unload failed.");

            // RemotePlayerStore round-trip with keyed items + equipment
            var playerStore = new RemotePlayerStore(root);
            var world = PigChecks.Flat();
            var inv = Inventory.CreateNewWorld();
            inv.SetSlot(0, new ItemStack(Items.FromBlock(BlockType.Cobblestone), 32));
            inv.SetSlot(1, new ItemStack(Items.Tool(ToolTier.Iron, ToolKind.Pickaxe), 1, 180));
            inv.SetEquipment((int)ArmorSlot.Helmet, new ItemStack(Items.Armor(ArmorMaterial.Iron, ArmorSlot.Helmet), 1, 120));
            inv.SelectedSlot = 1;
            var p = new Player(new Vector3(12.5f, 2f, 14.5f), 16, inv);
            p.Bind(world);
            p.RestoreFraction(15.5);
            playerStore.Save(RemotePlayerStore.Capture(id, "Alice", p, inv, 0.75f, -0.25f));
            var loaded = playerStore.Load(id);
            Check(loaded != null && loaded.Name == "Alice" && Math.Abs(loaded.Health - 15.5) < 1e-9 && loaded.SelectedSlot == 1, "RemotePlayerStore fields did not persist.");
            var restoredInv = Inventory.CreateNewWorld();
            RemotePlayerStore.RestoreInventory(restoredInv, loaded);
            Check(restoredInv[0] == new ItemStack(Items.FromBlock(BlockType.Cobblestone), 32)
                && restoredInv[1].Item == Items.Tool(ToolTier.Iron, ToolKind.Pickaxe) && restoredInv[1].Durability == 180
                && restoredInv.Equipped((int)ArmorSlot.Helmet).Durability == 120, "RemotePlayerStore inventory/equipment mismatch.");

            // Multi-center StreamingChunks residency (two separated players stay loaded simultaneously)
            string regions = Path.Combine(root, "regions");
            var chunks = new StreamingChunks(173, regions, loaded: 3, render: 1, simulation: 1);
            try
            {
                var centers = new[] { new ChunkAddress(0, 0), new ChunkAddress(20, 0) };
                var timer = Stopwatch.StartNew();
                while (!(chunks.Ready(0, 0) && chunks.Ready(20 * 16, 0)))
                {
                    chunks.UpdateCenters(centers);
                    if (chunks.Error != null) throw chunks.Error;
                    Check(timer.Elapsed.TotalSeconds < 20, "Multi-center streaming stalled.");
                    Thread.Sleep(2);
                }
                Check(chunks.Ready(0, 0) && chunks.Ready(20 * 16, 0), "Both separated player centers must stay loaded.");
            }
            finally { chunks.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    internal static void Loopback()
    {
        string root = Path.Combine(Path.GetFullPath(AppContext.BaseDirectory), ".mp-loopback-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var hostWorld = PigChecks.Flat();
            hostWorld.Time.Restore(450);
            var hostSave = new WorldSave(hostWorld, "LAN Test World", new Vector3(32.5f, 1f, 32.5f), 0.5f, -0.1f, Inventory.CreateNewWorld());
            var hostSession = new GameSession("lan-test", hostSave);
            hostSession.Inventory.SetSlot(0, new ItemStack(Items.FromBlock(BlockType.WoodenPlanks), 16));

            Guid hostGuid = Guid.NewGuid(), aliceGuid = Guid.NewGuid(), bobGuid = Guid.NewGuid();
            var playerStore = new RemotePlayerStore(root);
            using var host = new MultiplayerHost(new NetworkOptions { BindAddress = IPAddress.Loopback, Port = 0, MaximumClients = 4 }, playerStore);
            host.Start();

            using var alice = new MultiplayerClient { ChunkRadius = 2 };
            using var bob = new MultiplayerClient { ChunkRadius = 2 };
            var aliceRemoteWorld = World.OpenRemote(hostWorld.Seed, render: 4);
            var bobRemoteWorld = World.OpenRemote(hostWorld.Seed, render: 4);
            var endpoint = new IPEndPoint(IPAddress.Loopback, host.LocalPort);
            alice.Connect(endpoint, aliceGuid, "Alice");
            bob.Connect(endpoint, bobGuid, "Bob");

            var alicePlayer = new Player(new Vector3(32.5f, 1f, 32.5f));
            var bobPlayer = new Player(new Vector3(32.5f, 1f, 32.5f));
            var aliceCam = new Camera { Position = alicePlayer.EyePosition };
            var bobCam = new Camera { Position = bobPlayer.EyePosition };
            var aliceInv = Inventory.CreateNewWorld();
            var bobInv = Inventory.CreateNewWorld();

            void PumpUntil(Func<bool> done, string failMessage)
            {
                var sw = Stopwatch.StartNew();
                while (!done())
                {
                    host.Update(hostSession, hostGuid, "Host", true, 1.2f, false, 0.05);
                    alice.Update(alicePlayer, aliceCam, aliceInv, aliceRemoteWorld, true, 0.8f, false, 0.05);
                    bob.Update(bobPlayer, bobCam, bobInv, bobRemoteWorld, false, 0f, false, 0.05);
                    if (sw.Elapsed.TotalSeconds > 10) throw new TimeoutException(failMessage);
                    Thread.Sleep(5);
                }
            }

            // 1. Both friends connect, receive world snapshot, streamed chunks, and see host & each other.
            PumpUntil(() => host.PlayerCount == 2
                && alice.WorldSnapshot.HasValue && bob.WorldSnapshot.HasValue
                && alice.RemoteVisuals.Count == 2 && bob.RemoteVisuals.Count == 2
                && aliceRemoteWorld.IsLoaded(new Point3(32, 0, 32)) && bobRemoteWorld.IsLoaded(new Point3(32, 0, 32)),
                "Clients did not join, receive chunks, and discover host + peer.");

            Check(alice.WorldSnapshot.Value.WorldName == "LAN Test World" && alice.WorldSnapshot.Value.HostName == "Host",
                "World snapshot metadata mismatch.");
            Check(aliceRemoteWorld.GetBlock(32, 0, 32) == BlockType.Grass, "Streamed chunk block did not match host world.");

            // Phase 2: Host block edit replicates to both clients via BlockDelta.
            hostWorld.SetBlock(34, 1, 32, BlockType.Cobblestone);
            PumpUntil(() => aliceRemoteWorld.GetBlock(34, 1, 32) == BlockType.Cobblestone
                && bobRemoteWorld.GetBlock(34, 1, 32) == BlockType.Cobblestone,
                "Host block edit did not replicate to subscribed clients.");

            // Phase 2: Client places a Wooden Trapdoor, toggles it via BlockUse, and breaks it (while distant break is rejected).
            foreach (var peer in host.Peers.Values)
                if (peer.Name == "Alice")
                {
                    peer.Inventory.SetSlot(0, new ItemStack(Items.FromBlock(BlockType.Stone), 10));
                    peer.Inventory.SetSlot(1, new ItemStack(Items.FromBlock(WoodenTrapdoors.Block), 2));
                    peer.Inventory.SelectedSlot = 0;
                    peer.InventoryDirty = true;
                }
            hostWorld.SetBlock(60, 1, 32, BlockType.Stone); // Out of Alice's reach (~28 blocks away)
            Check(alice.SendBlockPlace(new Point3(34, 1, 32), new Point3(0, 1, 0), 0f, 1, Items.FromBlock(WoodenTrapdoors.Block)), "SendBlockPlace failed.");
            PumpUntil(() => hostWorld.GetBlock(34, 2, 32) == WoodenTrapdoors.Block
                && bobRemoteWorld.GetBlock(34, 2, 32) == WoodenTrapdoors.Block,
                "Client block placement did not apply on host and replicate to Bob.");

            Check(alice.SendBlockUse(new Point3(34, 2, 32)), "SendBlockUse failed.");
            PumpUntil(() => hostWorld.BlockState(new Point3(34, 2, 32)).Properties["open"] == "true"
                && bobRemoteWorld.BlockState(new Point3(34, 2, 32)).Properties["open"] == "true",
                "Client BlockUse toggle did not replicate to Bob.");

            Check(alice.SendBlockBreak(new Point3(60, 1, 32)), "Out-of-reach break send failed.");
            Check(alice.SendBlockBreak(new Point3(34, 2, 32)), "In-reach break send failed.");
            PumpUntil(() => hostWorld.GetBlock(34, 2, 32) == BlockType.Air
                && bobRemoteWorld.GetBlock(34, 2, 32) == BlockType.Air,
                "Client BlockBreak did not replicate to Bob.");
            Check(hostWorld.GetBlock(60, 1, 32) == BlockType.Stone, "Host allowed out-of-reach client block break.");

            // Apply initial correction to local client players, re-select Stone on slot 0, then move Alice cleanly by 3 blocks.
            var initCorr = alice.TakeCorrection();
            Check(initCorr.HasValue, "Initial player correction was not sent on join.");
            aliceInv.SelectedSlot = 0;
            alice.SendInventoryAction(new(InventoryActionKind.SelectHotbar, Slot: 0));
            PumpUntil(() => aliceInv.SelectedSlot == 0 && aliceInv.Selected.Item == Items.FromBlock(BlockType.Stone),
                "Alice did not sync back to slot 0 Stone.");
            alicePlayer.SetAbsolute(new WorldPosition(initCorr.Value.Position.X + 3.0, initCorr.Value.Position.Y, initCorr.Value.Position.Z + 2.0));
            aliceCam.Look(10, 0);

            PumpUntil(() =>
            {
                foreach (var v in bob.RemoteVisuals)
                    if (v.Name == "Alice" && Math.Abs(v.TargetPosition.X - alicePlayer.AbsolutePosition.X) < 0.01 && v.HeldItem == Items.FromBlock(BlockType.Stone))
                        return true;
                return false;
            }, "Bob did not receive Alice's updated position and held item.");

            // 2. Oversized teleport attempt triggers authoritative host correction.
            alicePlayer.SetAbsolute(new WorldPosition(initCorr.Value.Position.X + 500.0, 10, initCorr.Value.Position.Z));
            PumpUntil(() => alice.PendingCorrection.HasValue, "Host did not correct illegal client teleport.");
            var snapped = alice.TakeCorrection().Value;
            Check(Math.Abs(snapped.Position.X - (initCorr.Value.Position.X + 3.0)) < 0.1, "Correction did not snap Alice back to last valid position.");

            // 3. Alice disconnects -> Bob receives PlayerLeft, host persists Alice's saved position.
            alice.Disconnect();
            PumpUntil(() => host.PlayerCount == 1 && bob.RemoteVisuals.Count == 1, "Disconnect did not remove Alice from host and Bob.");
            var savedAlice = playerStore.Load(aliceGuid);
            Check(savedAlice != null && Math.Abs(savedAlice.Position.X - (initCorr.Value.Position.X + 3.0)) < 0.1,
                "Host did not persist Alice's position on disconnect.");

            // 4. Alice reconnects and resumes at her saved position.
            using var alice2 = new MultiplayerClient();
            alice2.Connect(endpoint, aliceGuid, "Alice");
            var sw2 = Stopwatch.StartNew();
            while (!(alice2.WorldSnapshot.HasValue && alice2.PendingCorrection.HasValue))
            {
                host.Update(hostSession, hostGuid, "Host", false, 0, false, 0.05);
                bob.Update(bobPlayer, bobCam, bobInv, null, false, 0, false, 0.05);
                alice2.Update(alicePlayer, aliceCam, aliceInv, null, false, 0, false, 0.05);
                if (sw2.Elapsed.TotalSeconds > 8) throw new TimeoutException("Alice reconnect timed out.");
                Thread.Sleep(5);
            }
            Check(Math.Abs(alice2.WorldSnapshot.Value.Spawn.X - (initCorr.Value.Position.X + 3.0)) < 0.1,
                "Reconnected player did not resume at saved coordinates.");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    internal static void Phase3Loopback()
    {
        string root = Path.Combine(Path.GetFullPath(AppContext.BaseDirectory), ".mp-phase3-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var hostWorld = PigChecks.Flat();
            hostWorld.SetBlock(34, 1, 32, BlockType.Chest);
            var hostChest = hostWorld.Containers.Get(new Point3(34, 1, 32));
            hostChest.SetSlot(0, new ItemStack(Items.Coal, 10));

            var hostSave = new WorldSave(hostWorld, "Phase 3 World", new Vector3(32.5f, 1f, 32.5f), 0f, 0f, Inventory.CreateNewWorld());
            var hostSession = new GameSession("phase3-test", hostSave);
            hostSession.Mobs.TrySummon(MobSpecies.Pig, new Vector3(34.5f, 1f, 34.5f));
            hostSession.Items.TrySpawn(new ItemStack(Items.IronIngot, 3), new Vector3(35.5f, 1.25f, 32.5f), 0f);

            Guid hostGuid = Guid.NewGuid(), aliceGuid = Guid.NewGuid(), bobGuid = Guid.NewGuid();
            using var host = new MultiplayerHost(new NetworkOptions { BindAddress = IPAddress.Loopback, Port = 0, MaximumClients = 4, PacketsPerSecond = 512, MaximumQueuedEvents = 1024 });
            host.Start();

            using var alice = new MultiplayerClient { ChunkRadius = 2 };
            using var bob = new MultiplayerClient { ChunkRadius = 2 };
            var endpoint = new IPEndPoint(IPAddress.Loopback, host.LocalPort);
            alice.Connect(endpoint, aliceGuid, "Alice");
            bob.Connect(endpoint, bobGuid, "Bob");

            var aliceWorld = World.OpenRemote(hostWorld.Seed, render: 4);
            var bobWorld = World.OpenRemote(hostWorld.Seed, render: 4);
            var aliceSession = new GameSession("alice-remote", new WorldSave(aliceWorld, "Remote", new Vector3(32.5f, 1f, 32.5f), 0, 0, Inventory.CreateNewWorld()));
            var bobSession = new GameSession("bob-remote", new WorldSave(bobWorld, "Remote", new Vector3(32.5f, 1f, 32.5f), 0, 0, Inventory.CreateNewWorld()));

            void PumpUntil(Func<bool> done, string failMessage)
            {
                var sw = Stopwatch.StartNew();
                while (!done())
                {
                    host.Update(hostSession, hostGuid, "Host", false, 0, false, 0.05);
                    alice.Update(aliceSession.Player, aliceSession.Camera, aliceSession.Inventory, aliceWorld, false, 0, false, 0.05, aliceSession);
                    bob.Update(bobSession.Player, bobSession.Camera, bobSession.Inventory, bobWorld, false, 0, false, 0.05, bobSession);
                    if (sw.Elapsed.TotalSeconds > 10) throw new TimeoutException(failMessage);
                    Thread.Sleep(5);
                }
            }

            // 1. Both connect, receive chunks + replicated Pig + replicated DroppedItem.
            PumpUntil(() => host.PlayerCount == 2
                && aliceWorld.IsLoaded(new Point3(34, 1, 32)) && bobWorld.IsLoaded(new Point3(34, 1, 32))
                && aliceSession.Mobs.Entities.Count == 1 && aliceSession.Items.Entities.Count == 1,
                "Phase 3 clients did not connect or receive replicated mob and dropped item.");

            // 2. Shared chest anti-duplication: both Alice and Bob open the same chest and click slot 0 simultaneously.
            Check(alice.SendContainerOpen(new Point3(34, 1, 32)) && bob.SendContainerOpen(new Point3(34, 1, 32)), "ContainerOpen send failed.");
            PumpUntil(() => aliceSession.ActiveContainer != null && aliceSession.ActiveContainer[0].Count == 10
                && bobSession.ActiveContainer != null && bobSession.ActiveContainer[0].Count == 10,
                "Clients did not receive opened shared chest contents.");

            Check(alice.SendInventoryAction(new(InventoryActionKind.Click, 2, 0, 0)), "Alice chest click failed.");
            Check(bob.SendInventoryAction(new(InventoryActionKind.Click, 2, 0, 0)), "Bob chest click failed.");
            PumpUntil(() => hostChest[0].IsEmpty && aliceSession.ActiveContainer[0].IsEmpty && bobSession.ActiveContainer[0].IsEmpty,
                "Chest slot did not empty on host and both viewers.");

            // Close interfaces so cursor returns to whoever won the race.
            alice.SendInventoryAction(new(InventoryActionKind.CloseInterface));
            bob.SendInventoryAction(new(InventoryActionKind.CloseInterface));
            int CountCoal(Inventory inv, InventoryInteraction inter)
            {
                int total = inter.Cursor.Item == Items.Coal ? inter.Cursor.Count : 0;
                for (int i = 0; i < Inventory.SlotCount; i++) if (inv[i].Item == Items.Coal) total += inv[i].Count;
                return total;
            }
            PumpUntil(() => CountCoal(aliceSession.Inventory, aliceSession.InventoryInteraction) + CountCoal(bobSession.Inventory, bobSession.InventoryInteraction) == 10
                && aliceSession.InventoryInteraction.Cursor.IsEmpty && bobSession.InventoryInteraction.Cursor.IsEmpty,
                "Simultaneous shared chest click duplicated or lost Coal.");

            // 3. Authoritative crafting: give Alice 1 WoodLog, she crafts 4 WoodenPlanks via InventoryAction.
            RemotePlayerSession aliceHostPeer = null;
            foreach (var p in host.Peers.Values) if (p.Name == "Alice") aliceHostPeer = p;
            Check(aliceHostPeer != null, "Alice host peer missing.");
            aliceHostPeer.Inventory.SetSlot(0, new ItemStack(Items.FromBlock(BlockType.WoodLog), 1));
            aliceHostPeer.InventoryDirty = true;
            PumpUntil(() => aliceSession.Inventory[0].Item == Items.FromBlock(BlockType.WoodLog), "Alice did not receive WoodLog sync.");

            alice.SendInventoryAction(new(InventoryActionKind.Click, 0, 0, 0));
            alice.SendInventoryAction(new(InventoryActionKind.Click, 1, 0, 0));
            alice.SendInventoryAction(new(InventoryActionKind.CraftOutput, Flags: 1));
            PumpUntil(() =>
            {
                for (int i = 0; i < Inventory.SlotCount; i++)
                    if (aliceSession.Inventory[i].Item == Items.FromBlock(BlockType.WoodenPlanks) && aliceSession.Inventory[i].Count == 4) return true;
                return false;
            }, "Remote crafting did not produce 4 WoodenPlanks.");

            // 4. Remote item pickup: Alice moves onto the 3 IronIngots and picks them up authoritatively.
            aliceSession.Player.SetAbsolute(new WorldPosition(35.5, 1.0, 32.5));
            PumpUntil(() =>
            {
                for (int i = 0; i < Inventory.SlotCount; i++)
                    if (aliceSession.Inventory[i].Item == Items.IronIngot && aliceSession.Inventory[i].Count == 3) return true;
                return false;
            }, "Remote player did not pick up dropped IronIngots.");

            // 5. Remote combat: Alice attacks replicated Pig until it takes damage and eventually dies.
            uint pigId = aliceSession.Mobs.Entities[0].NetworkId;
            Check(pigId >= MultiplayerCodec.WorldEntityIdStart, "Replicated pig missing NetworkId.");
            aliceHostPeer.Inventory.SetSlot(1, new ItemStack(Items.Tool(ToolTier.Iron, ToolKind.Sword), 1));
            aliceHostPeer.InventoryDirty = true;
            PumpUntil(() => aliceSession.Inventory[1].Item == Items.Tool(ToolTier.Iron, ToolKind.Sword), "Sword sync failed.");
            aliceSession.Player.SetAbsolute(new WorldPosition(34.5, 1.0, 33.5));
            for (int swings = 0; swings < 4 && hostSession.Mobs.Entities.Count > 0; swings++)
            {
                aliceHostPeer.AttackCooldown = 0;
                alice.SendAttackEntity(pigId, 1);
                PumpUntil(() => hostSession.Mobs.Entities.Count == 0 || hostSession.Mobs.Entities[0].Health < 10, "AttackEntity had no effect.");
            }
            PumpUntil(() => hostSession.Mobs.Entities.Count == 0 && aliceSession.Mobs.Entities.Count == 0, "Killed pig did not despawn on client.");

            // 6. Food healing + Death/Respawn sync.
            aliceHostPeer.Player.TakeDamage(6, invulnerability: false, bypassArmor: true);
            aliceHostPeer.Inventory.SetSlot(2, new ItemStack(Items.CookedPorkchop, 1));
            aliceHostPeer.InventoryDirty = true;
            aliceHostPeer.VitalsDirty = true;
            PumpUntil(() => alice.TakeVitals() is { Health: < 15 }, "Damage vitals did not sync to client.");
            alice.SendEatItem(2);
            PumpUntil(() => aliceHostPeer.Player.Health == Player.MaximumHealth && aliceSession.Inventory[2].IsEmpty, "EatItem did not heal and consume food.");

            aliceHostPeer.Player.Kill();
            aliceHostPeer.VitalsDirty = true;
            PumpUntil(() => alice.TakeVitals() is { Dead: true }, "Death vitals did not sync to client.");
            alice.SendRespawn();
            PumpUntil(() => !aliceHostPeer.Player.IsDead && alice.TakeVitals() is { Respawned: true, Dead: false }, "RespawnRequest did not revive remote player.");

            // 7. Polish survival parity: breaking a non-empty chest drops its contents; placing Torch, Hoe till, Wheat Seeds & Bucket pour/scoop work.
            var respawnPos = aliceHostPeer.Player.AbsolutePosition;
            aliceSession.Player.SetAbsolute(respawnPos);
            int rx = (int)Math.Floor(respawnPos.X), rz = (int)Math.Floor(respawnPos.Z);
            PumpUntil(() => aliceWorld.IsLoaded(new Point3(rx + 2, 1, rz)), "Respawn chunks did not load on client.");
            hostWorld.SetBlock(rx + 2, 1, rz, BlockType.Chest);
            hostWorld.Containers.Get(new Point3(rx + 2, 1, rz)).SetSlot(0, new ItemStack(Items.Brick, 5));
            alice.SendBlockBreak(new Point3(rx + 2, 1, rz));
            PumpUntil(() => hostWorld.GetBlock(rx + 2, 1, rz) == BlockType.Air && aliceWorld.GetBlock(rx + 2, 1, rz) == BlockType.Air,
                "Remote break of non-empty chest failed.");
            bool droppedBricks = false;
            foreach (var d in hostSession.Items.Entities) if (d.Item == Items.Brick && d.Count == 5) droppedBricks = true;
            Check(droppedBricks, "Breaking non-empty chest remotely did not drop stored Bricks.");

            aliceHostPeer.Inventory.SetSlot(3, new ItemStack(Items.FromBlock(BlockType.Torch), 2));
            aliceHostPeer.Inventory.SetSlot(4, new ItemStack(Items.Tool(ToolTier.Iron, ToolKind.Hoe), 1));
            aliceHostPeer.Inventory.SetSlot(5, new ItemStack(Items.WheatSeeds, 2));
            aliceHostPeer.Inventory.SetSlot(6, new ItemStack(Items.WaterBucket, 1));
            aliceHostPeer.InventoryDirty = true;
            PumpUntil(() => aliceSession.Inventory[6].Item == Items.WaterBucket, "Survival parity items did not sync.");

            alice.SendBlockPlace(new Point3(rx + 2, 0, rz), new Point3(0, 1, 0), 0f, 3, Items.FromBlock(BlockType.Torch));
            PumpUntil(() => hostWorld.GetBlock(rx + 2, 1, rz) == BlockType.Torch && aliceWorld.GetBlock(rx + 2, 1, rz) == BlockType.Torch, "Remote Torch placement failed.");

            alice.SendBlockPlace(new Point3(rx + 1, 0, rz + 2), new Point3(0, 1, 0), 0f, 4, Items.Tool(ToolTier.Iron, ToolKind.Hoe));
            PumpUntil(() => hostWorld.GetBlock(rx + 1, 0, rz + 2) == BlockType.FarmlandDry, "Remote Hoe tilling failed.");
            alice.SendBlockPlace(new Point3(rx + 1, 0, rz + 2), new Point3(0, 1, 0), 0f, 5, Items.WheatSeeds);
            PumpUntil(() => Blocks.Crop(hostWorld.GetBlock(rx + 1, 1, rz + 2)), "Remote WheatSeeds planting failed.");

            alice.SendBlockPlace(new Point3(rx - 1, 0, rz + 2), new Point3(0, 1, 0), 0f, 6, Items.WaterBucket);
            PumpUntil(() => hostWorld.GetBlock(rx - 1, 1, rz + 2) == BlockType.WaterSource && aliceSession.Inventory[6].Item == Items.Bucket,
                "Remote WaterBucket pour did not place water or return empty Bucket.");
            alice.SendBlockPlace(new Point3(rx - 1, 1, rz + 2), new Point3(0, 1, 0), 0f, 6, Items.Bucket);
            PumpUntil(() => hostWorld.GetBlock(rx - 1, 1, rz + 2) == BlockType.Air && aliceSession.Inventory[6].Item == Items.WaterBucket,
                "Remote Bucket scoop did not collect water source.");

            // Join/leave notice queue works on host.
            bool sawJoinNotice = false;
            while (host.TryDequeueNotice(out string notice))
                if (notice.Contains("JOINED", StringComparison.OrdinalIgnoreCase)) sawJoinNotice = true;
            Check(sawJoinNotice, "Host did not emit player join notice.");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    internal static void Phase4LanDiscovery()
    {
        var hostWorld = PigChecks.Flat();
        var hostSave = new WorldSave(hostWorld, "Cozy LAN World", new Vector3(32.5f, 1f, 32.5f), 0, 0, Inventory.CreateNewWorld());
        var hostSession = new GameSession("lan-disc", hostSave);
        Guid hostGuid = Guid.NewGuid();
        using var host = new MultiplayerHost(new NetworkOptions { BindAddress = IPAddress.Loopback, Port = 0, MaximumClients = 5 }) { LanDiscoveryEnabled = true };
        host.Start();
        using var scanner = new LanDiscoveryScanner(host.LocalPort);
        Check(scanner.Start(), "LanDiscoveryScanner failed to start.");
        scanner.TriggerScan();
        var sw = Stopwatch.StartNew();
        while (scanner.Entries.Count == 0)
        {
            host.Update(hostSession, hostGuid, "HostBob", false, 0, false, 0.02);
            scanner.Update(0.02);
            if (sw.Elapsed.TotalSeconds > 6) throw new TimeoutException("LAN discovery scanner did not find loopback host.");
            Thread.Sleep(5);
        }
        var found = scanner.Entries[0];
        Check(found.WorldName == "Cozy LAN World" && found.HostName == "HostBob"
            && found.Endpoint.Port == host.LocalPort && found.PlayerCount == 1 && found.MaxPlayers == 6,
            $"Unexpected LAN discovery metadata: {found}");
    }

    internal static void FullParityLoopback()
    {
        var hostWorld = PigChecks.Flat();
        hostWorld.AllowCheats = true;
        // Build a small water pool for drowning test, cactus for cactus test, sign, bed, coal generator, and suspended sand for falling blocks.
        for (int z = 30; z <= 32; z++)
        for (int x = 28; x <= 30; x++)
        {
            hostWorld.SetBlock(x, 0, z, BlockType.Stone);
            hostWorld.SetBlock(x, 1, z, BlockType.WaterSource);
            hostWorld.SetBlock(x, 2, z, BlockType.WaterSource);
        }
        hostWorld.SetBlock(36, 0, 32, BlockType.Sand);
        hostWorld.SetBlock(36, 1, 32, BlockType.Cactus);
        hostWorld.SetBlock(36, 2, 32, BlockType.Cactus);
        hostWorld.PlaceBuilding(new Point3(33, 1, 32), BlockType.Sign, 0, false, default, new Point3(0, -1, 0));
        hostWorld.EditSign(new Point3(33, 1, 32), "HOST LINE");
        hostWorld.PlaceBed(new Point3(32, 1, 35), 0, default);
        hostWorld.SetBlock(35, 1, 35, BlockType.CoalGenerator);
        hostWorld.Containers.Get(new Point3(35, 1, 35)).SetSlot(0, new ItemStack(Items.Coal, 4));
        hostWorld.SetBlock(35, 6, 32, BlockType.Sand); // Suspended sand for falling block replication!

        var hostSave = new WorldSave(hostWorld, "Parity World", new Vector3(32.5f, 1f, 32.5f), 0f, 0f, Inventory.CreateNewWorld());
        var hostSession = new GameSession("parity-test", hostSave);
        hostSession.Mobs.TrySummon(MobSpecies.Sheep, new Vector3(34.5f, 1f, 32.5f));
        hostSession.Mobs.TrySummon(MobSpecies.Cow, new Vector3(34.5f, 1f, 33.5f));
        hostSession.Mobs.TrySummon(MobSpecies.Pig, new Vector3(34.5f, 1f, 31.5f));
        hostSession.Hostiles.TrySummon(MobSpecies.Zombie, new Vector3(92.5f, 1f, 32.5f)); // 60 blocks from host, right beside Bob's distant position!

        Guid hostGuid = Guid.NewGuid(), aliceGuid = Guid.NewGuid(), bobGuid = Guid.NewGuid();
        using var host = new MultiplayerHost(new NetworkOptions { BindAddress = IPAddress.Loopback, Port = 0, MaximumClients = 4, PacketsPerSecond = 512, MaximumQueuedEvents = 1024 });
        host.Start();

        using var alice = new MultiplayerClient { ChunkRadius = 2 };
        using var bob = new MultiplayerClient { ChunkRadius = 2 };
        var endpoint = new IPEndPoint(IPAddress.Loopback, host.LocalPort);
        alice.Connect(endpoint, aliceGuid, "Alice");
        bob.Connect(endpoint, bobGuid, "Bob");

        var aliceWorld = World.OpenRemote(hostWorld.Seed, render: 4);
        var bobWorld = World.OpenRemote(hostWorld.Seed, render: 4);
        var aliceSession = new GameSession("alice-p", new WorldSave(aliceWorld, "Remote", new Vector3(32.5f, 1f, 32.5f), 0, 0, Inventory.CreateNewWorld()));
        var bobSession = new GameSession("bob-p", new WorldSave(bobWorld, "Remote", new Vector3(32.5f, 1f, 32.5f), 0, 0, Inventory.CreateNewWorld()));
        var extraPlayers = new List<Player>();

        void PumpUntil(Func<bool> done, string failMessage, bool simHostiles = false, bool simGravity = false)
        {
            var sw = Stopwatch.StartNew();
            while (!done())
            {
                if (simHostiles)
                {
                    host.FillRemotePlayers(extraPlayers);
                    hostSession.Hostiles.Update(0.05f, hostSession.Player, hostSession.Projectiles, hostSession.Mobs, extraPlayers);
                }
                if (simGravity)
                {
                    hostWorld.Electricity.Update(0.05);
                    hostWorld.Gravity.Update(0.05);
                }
                host.Update(hostSession, hostGuid, "Host", false, 0, false, 0.05);
                alice.Update(aliceSession.Player, aliceSession.Camera, aliceSession.Inventory, aliceWorld, false, 0, false, 0.05, aliceSession);
                bob.Update(bobSession.Player, bobSession.Camera, bobSession.Inventory, bobWorld, false, 0, false, 0.05, bobSession);
                if (sw.Elapsed.TotalSeconds > 10) throw new TimeoutException(failMessage);
                Thread.Sleep(4);
            }
        }

        // 1. Connect, verify chunks + initial SignSync + replicated mobs.
        PumpUntil(() => host.PlayerCount == 2
            && aliceWorld.IsLoaded(new Point3(33, 1, 32))
            && aliceWorld.Signs.TryGetValue(new Point3(33, 1, 32), out string s) && s == "HOST LINE"
            && aliceSession.Mobs.Entities.Count == 3,
            "Initial parity join, sign sync, or mob replication failed.");

        RemotePlayerSession alicePeer = null, bobPeer = null;
        foreach (var p in host.Peers.Values) { if (p.Name == "Alice") alicePeer = p; if (p.Name == "Bob") bobPeer = p; }
        Check(alicePeer != null && bobPeer != null, "Missing host peers.");

        // 2. Sign edit by client replicates to host & Bob.
        Check(alice.SendSignEdit(new Point3(33, 1, 32), "ALICE WAS HERE"), "SendSignEdit failed.");
        PumpUntil(() => hostWorld.Signs[new Point3(33, 1, 32)] == "ALICE WAS HERE"
            && bobWorld.Signs.TryGetValue(new Point3(33, 1, 32), out string bs) && bs == "ALICE WAS HERE",
            "Client sign edit did not replicate to host and Bob.");

        // 3. In-game chat (client -> host + peers, and host -> peers).
        Check(alice.SendChatMessage("hello friends"), "SendChatMessage failed.");
        string hostChatText = null, bobChatText = null;
        PumpUntil(() =>
        {
            if (host.TryDequeueChat(out _, out string ht)) hostChatText = ht;
            if (bob.TryDequeueChat(out _, out string bt)) bobChatText = bt;
            return hostChatText == "hello friends" && bobChatText == "hello friends";
        }, "Client chat did not reach host and Bob.");
        host.SendHostChat("Host", "welcome!");
        string aliceChat = null;
        PumpUntil(() => { if (alice.TryDequeueChat(out _, out string at)) aliceChat = at; return aliceChat == "welcome!"; }, "Host chat did not reach Alice.");

        // 4. Mob right-click interactions: Shear Sheep, Milk Cow, Feed Pig (Carrot), Leash Pig.
        alicePeer.Inventory.SetSlot(0, new ItemStack(Items.Shears, 1));
        alicePeer.Inventory.SetSlot(1, new ItemStack(Items.Bucket, 1));
        alicePeer.Inventory.SetSlot(2, new ItemStack(Items.Carrot, 2));
        alicePeer.Inventory.SetSlot(3, new ItemStack(Items.Lead, 1));
        alicePeer.InventoryDirty = true;
        PumpUntil(() => aliceSession.Inventory[3].Item == Items.Lead, "Mob interaction tools did not sync.");

        uint sheepId = 0, cowId = 0, pigId = 0;
        foreach (var m in aliceSession.Mobs.Entities)
        {
            if (m.Species == MobSpecies.Sheep) sheepId = m.NetworkId;
            else if (m.Species == MobSpecies.Cow) cowId = m.NetworkId;
            else if (m.Species == MobSpecies.Pig) pigId = m.NetworkId;
        }
        alice.SendInteractEntity(sheepId, 0);
        alice.SendInteractEntity(cowId, 1);
        alice.SendInteractEntity(pigId, 2);
        alice.SendInteractEntity(pigId, 3);
        PumpUntil(() =>
        {
            var hostSheep = hostSession.Mobs.FindByNetworkId(sheepId);
            var hostPig = hostSession.Mobs.FindByNetworkId(pigId);
            return hostSheep?.Sheared == true
                && aliceSession.Inventory[1].Item == CoastalContent.Milk
                && hostPig?.LoveSeconds > 0
                && hostPig?.Leash.Anchor == LeashAnchor.Player
                && hostPig?.LeashOwnerPeerId == alicePeer.ConnectionId;
        }, "Client shear, milk, breed, or leash interaction failed.");

        // 5. Fall damage, Cactus contact, and Drowning breath depletion on remote player.
        double hpBeforeFall = alicePeer.Player.HealthValue;
        // Move Alice up to Y=8 airborne (not grounded), then land at Y=1 (7 block fall -> 4 damage).
        alicePeer.Player.SetAbsolute(new WorldPosition(32.5, 8.0, 32.5));
        alicePeer.Fall.Reset(8f);
        alicePeer.WasGrounded = false;
        aliceSession.Player.SetAbsolute(new WorldPosition(32.5, 1.0, 32.5));
        // Force Grounded = true by stepping once on flat ground at Y=1.
        aliceSession.Player.Update(aliceWorld, Vector3.Zero, false, 0.05f);
        PumpUntil(() => alicePeer.Player.HealthValue < hpBeforeFall, "Remote fall damage did not trigger on landing.");

        double hpBeforeCactus = alicePeer.Player.HealthValue;
        aliceSession.Player.SetAbsolute(new WorldPosition(35.76, 1.0, 32.5)); // Touching cactus side at X=36.0625 (35.76+0.30=36.06)
        PumpUntil(() => alicePeer.Player.HealthValue < hpBeforeCactus, "Remote cactus side contact did not deal damage.");

        // Submerge Alice's head inside the 2-deep water pool at (29, 1..2, 31) and verify breath depletes.
        aliceSession.Player.SetAbsolute(new WorldPosition(29.5, 1.0, 31.5));
        PumpUntil(() => alicePeer.Player.Breath.Submerged && alicePeer.Player.Breath.Remaining < BreathMeter.Capacity - 0.3,
            "Remote underwater breath meter did not deplete.");
        aliceSession.Player.SetAbsolute(new WorldPosition(32.5, 1.0, 32.5));
        PumpUntil(() => !alicePeer.Player.Breath.Submerged, "Remote breath meter did not reset on surfacing.");

        // 6. PvP combat: Alice hits Host, and Host hits Alice.
        double hostHpBefore = hostSession.Player.HealthValue;
        alice.SendAttackEntity(0, 0); // PeerId 0 = Host
        PumpUntil(() => hostSession.Player.HealthValue < hostHpBefore, "Client PvP attack on host did not deal damage.");
        double aliceHpBeforePvp = alicePeer.Player.HealthValue;
        Check(host.HostAttackRemotePlayer(hostSession, alicePeer.ConnectionId) && alicePeer.Player.HealthValue < aliceHpBeforePvp,
            "Host PvP attack on remote player failed.");

        // 7. Multi-player hostile AI targets Bob 60 blocks away from Host!
        bobPeer.Player.SetAbsolute(new WorldPosition(92.5, 1.0, 33.5));
        bobSession.Player.SetAbsolute(new WorldPosition(92.5, 1.0, 33.5));
        double bobHpBefore = bobPeer.Player.HealthValue;
        PumpUntil(() => bobPeer.Player.HealthValue < bobHpBefore, "Hostile zombie near remote player did not attack remote player.", simHostiles: true);

        // 8. Electrical machine stats sync (CoalGenerator) + Falling block replication (Sand).
        hostWorld.Electricity.Update(0.5);
        alice.SendContainerOpen(new Point3(35, 1, 35));
        PumpUntil(() => alice.GetMachineStats(new Point3(35, 1, 35)) is { Production: > 0 },
            "Client did not receive live CoalGenerator MachineStats.", simGravity: true);
        alice.SendInventoryAction(new(InventoryActionKind.CloseInterface));

        hostWorld.Gravity.Changed(35, 32, BlockType.Sand, BlockType.Sand);
        PumpUntil(() => aliceWorld.Gravity.Active.Count > 0, "Client did not receive falling Sand replication.", simGravity: true);

        // 9. Creative middle-click Pick-Block (per-player Creative mode).
        alicePeer.PlayerSettings.GameMode = GameMode.Creative;
        alicePeer.ClockDirty = true;
        hostWorld.SetBlock(31, 1, 32, BlockType.Cobblestone);
        alice.SendPickBlock(new Point3(31, 1, 32));
        PumpUntil(() => aliceSession.Inventory.Selected.Item == Items.FromBlock(BlockType.Cobblestone),
            "Remote Creative PickBlock did not select Cobblestone.");

        // 10. Multiplayer Bed Sleep consensus (night -> both Alice, Bob & Host sleep -> morning).
        hostWorld.Time.Restore(900); // Night
        bobPeer.Player.SetAbsolute(new WorldPosition(32.5, 1.0, 34.5));
        bobSession.Player.SetAbsolute(new WorldPosition(32.5, 1.0, 34.5));
        alice.SendBedSleep(true, new Point3(32, 1, 35));
        PumpUntil(() => alicePeer.Sleeping && alice.TakeSleepState() is { Sleeping: true }, "Alice could not enter bed.");
        bob.SendBedSleep(true, new Point3(32, 1, 35));
        Check(hostSession.Sleep.TryBegin(hostSession, new BlockHit(new Point3(32, 1, 35), new Point3(0, 1, 0), 1f)), "Host could not enter bed.");
        PumpUntil(() => !hostWorld.Time.CanSleep && !alicePeer.Sleeping && !bobPeer.Sleeping && !hostSession.Sleep.IsSleeping,
            "Multiplayer sleep consensus did not skip night and wake all players.");
    }

    internal static void PlaytestFixesLoopback()
    {
        string root = Path.Combine(Path.GetFullPath(AppContext.BaseDirectory), ".mp-fixes-" + Guid.NewGuid().ToString("N"));
        GameSession hostSession = null;
        try
        {
            Directory.CreateDirectory(root);
            var regions = Path.Combine(root, "regions");
            var hostWorld = World.OpenStreamed(173, regions, loaded: 4, render: 2, simulation: 2);
            hostWorld.AllowCheats = true;
            hostWorld.SavedGameMode = GameMode.Survival;
            hostWorld.InfiniteSpawn = new WorldPosition(8.5, 80.0, 8.5);
            var hostSave = new WorldSave(hostWorld, "FixesWorld", new Vector3(8.5f, 80f, 8.5f), 0f, 0f, Inventory.CreateNewWorld(), ExactPosition: hostWorld.InfiniteSpawn);
            hostSession = new GameSession("fixes", hostSave);
            var hostSettings = new GameSettings { PlayerName = "Host", GameMode = GameMode.Survival, PlayerColor = 4 };
            hostSession.ApplySettings(hostSettings);

            var playerStore = new RemotePlayerStore(root);
            using var host = new MultiplayerHost(new NetworkOptions { BindAddress = IPAddress.Loopback, Port = 0, MaximumClients = 4 }, playerStore) { LanDiscoveryEnabled = false };
            host.Start();
            var ep = new IPEndPoint(IPAddress.Loopback, host.LocalPort);

            using var alice = new MultiplayerClient(new NetworkOptions { BindAddress = IPAddress.Loopback, Port = 0 }) { ChunkRadius = 1 };
            using var bob = new MultiplayerClient(new NetworkOptions { BindAddress = IPAddress.Loopback, Port = 0 }) { ChunkRadius = 1 };
            var aliceId = Guid.NewGuid();
            var bobId = Guid.NewGuid();
            alice.Connect(ep, aliceId, "Alice", colorIndex: 1);
            bob.Connect(ep, bobId, "Bob", colorIndex: 6);

            World aliceWorld = null, bobWorld = null;
            GameSession aliceSession = null, bobSession = null;
            Camera aliceCam = new(), bobCam = new();

            void PumpUntil(Func<bool> done, string failMessage, int timeoutMs = 8000)
            {
                var sw = Stopwatch.StartNew();
                while (!done())
                {
                    if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException(failMessage);
                    hostSession.AdvanceStreaming(out _, host);
                    host.Update(hostSession, hostSettings.PlayerId, hostSettings.PlayerName, false, 0, false, 0.05, hostSettings.PlayerColor);
                    hostSession.Items.Update(hostSession.Player, hostSession.Inventory, 0.05f);
                    alice.Update(aliceSession?.Player, aliceCam, aliceSession?.Inventory, aliceWorld, false, 0, false, 0.05, aliceSession);
                    bob.Update(bobSession?.Player, bobCam, bobSession?.Inventory, bobWorld, false, 0, false, 0.05, bobSession);
                    if (aliceSession == null && alice.WorldSnapshot is WorldSnapshotPacket asnap)
                    {
                        aliceWorld = World.OpenRemote(asnap.Seed, render: 2);
                        aliceSession = new GameSession("a", new WorldSave(aliceWorld, "Remote", aliceWorld.LocalPosition(asnap.Spawn), 0, 0, Inventory.CreateNewWorld(), ExactPosition: asnap.Spawn));
                    }
                    if (bobSession == null && bob.WorldSnapshot is WorldSnapshotPacket bsnap)
                    {
                        bobWorld = World.OpenRemote(bsnap.Seed, render: 2);
                        bobSession = new GameSession("b", new WorldSave(bobWorld, "Remote", bobWorld.LocalPosition(bsnap.Spawn), 0, 0, Inventory.CreateNewWorld(), ExactPosition: bsnap.Spawn));
                    }
                    Thread.Sleep(5);
                }
            }

            PumpUntil(() => host.PlayerCount == 2 && aliceSession != null && bobSession != null
                && alice.RemoteVisuals.Count == 2 && bob.RemoteVisuals.Count == 2
                && hostWorld.IsLoaded(new Point3(8, 80, 8)) && aliceWorld.IsLoaded(new Point3(8, 80, 8)),
                "Clients did not join and load initial chunks.");

            // 1. Color sync across Host, Alice (1=RED), and Bob (6=CYAN).
            RemotePlayerSession alicePeer = null, bobPeer = null;
            foreach (var p in host.Peers.Values) { if (p.PlayerId == aliceId) alicePeer = p; if (p.PlayerId == bobId) bobPeer = p; }
            Check(alicePeer != null && bobPeer != null && alicePeer.ColorIndex == 1 && bobPeer.ColorIndex == 6, "Host did not receive client colors.");
            bool aliceSawHostColor = false, aliceSawBobColor = false;
            foreach (var v in alice.RemoteVisuals)
            {
                if (v.PeerId == 0 && v.ColorIndex == 4) aliceSawHostColor = true;
                if (v.PeerId == bobPeer.ConnectionId && v.ColorIndex == 6) aliceSawBobColor = true;
            }
            Check(aliceSawHostColor && aliceSawBobColor, "Client did not receive Host/peer color indices.");

            // 2. Moonlight Tower lighting sync to client.
            Point3 lampCell = new(8, 95, 8);
            hostWorld.Lighting.SetTower(lampCell, true);
            PumpUntil(() => aliceWorld.Lighting.TowerSourceCount == 1, "Moonlight tower lamp did not sync to client.");
            aliceWorld.Lighting.FlushTowers();
            Check(aliceWorld.Lighting.Effective(new Vector3(8.5f, 94.5f, 8.5f)) > 0, "Client moonlight tower did not illuminate nearby space.");
            hostWorld.Lighting.SetTower(lampCell, false);
            PumpUntil(() => aliceWorld.Lighting.TowerSourceCount == 0, "Deactivated moonlight tower did not sync off to client.");

            // 3. Non-op command rejection (must NOT broadcast into chat!).
            alice.SendChatMessage("/gamemode creative");
            string aliceDenied = null;
            bool leakedToHost = false, leakedToBob = false;
            PumpUntil(() =>
            {
                while (host.TryDequeueChat(out _, out string ht)) if (ht.Contains("/gamemode")) leakedToHost = true;
                while (bob.TryDequeueChat(out _, out string bt)) if (bt.Contains("/gamemode")) leakedToBob = true;
                while (alice.TryDequeueChat(out _, out string at)) if (at.Contains("operator", StringComparison.OrdinalIgnoreCase)) aliceDenied = at;
                return aliceDenied != null;
            }, "Non-op command did not return permission error to sender.");
            Check(!leakedToHost && !leakedToBob && alicePeer.PlayerSettings.GameMode == GameMode.Survival,
                "Non-op command leaked into chat or changed gamemode.");

            // 4. Host /op, per-player vs global /gamemode, /tp player-to-player, and /deop.
            var commands = new WorldCommands();
            Check(commands.Execute("/op Alice", hostSession, hostSettings, host, hostSettings.PlayerName).Success && alicePeer.IsOperator, "/op Alice failed.");
            Check(commands.Execute("/gamemode creative", hostSession, hostSettings, host, hostSettings.PlayerName).Success, "Host /gamemode creative failed.");
            Check(hostSettings.GameMode == GameMode.Creative && alicePeer.PlayerSettings.GameMode == GameMode.Survival && bobPeer.PlayerSettings.GameMode == GameMode.Survival,
                "Host /gamemode creative leaked to other players.");

            Check(commands.Execute("/gamemode creative Alice", hostSession, hostSettings, host, hostSettings.PlayerName).Success, "/gamemode creative Alice failed.");
            PumpUntil(() => alice.LatestClock is { GameMode: GameMode.Creative }, "Alice did not receive Creative gamemode update.");
            Check(bobPeer.PlayerSettings.GameMode == GameMode.Survival, "/gamemode creative Alice leaked to Bob.");

            Check(commands.Execute("/gamemode survival @a", hostSession, hostSettings, host, hostSettings.PlayerName).Success, "/gamemode survival @a failed.");
            PumpUntil(() => alice.LatestClock is { GameMode: GameMode.Survival }, "Global /gamemode survival @a did not reach Alice.");
            Check(hostSettings.GameMode == GameMode.Survival && alicePeer.PlayerSettings.GameMode == GameMode.Survival && bobPeer.PlayerSettings.GameMode == GameMode.Survival,
                "Global /gamemode survival @a did not apply to all players.");

            // Opped Alice runs /tp Bob -> teleports Alice to Bob!
            bobSession.Player.SetAbsolute(new WorldPosition(12.5, 92.0, 12.5));
            PumpUntil(() => Math.Abs(bobPeer.Player.AbsolutePosition.X - 12.5) < 0.01 && Math.Abs(bobPeer.Player.AbsolutePosition.Y - 92.0) < 0.01,
                "Bob position update did not reach host.");
            alice.TakeCorrection(); // clear any old correction
            alice.SendChatMessage("/tp Bob");
            PlayerCorrectionPacket? tpCorr = null;
            PumpUntil(() => (tpCorr = alice.TakeCorrection()).HasValue, "Opped Alice /tp Bob did not teleport Alice.");
            Check(Math.Abs(tpCorr.Value.Position.X - 12.5) < 0.01 && Math.Abs(tpCorr.Value.Position.Y - 92.0) < 0.01,
                $"Opped /tp Bob sent wrong destination: {tpCorr.Value.Position}");

            Check(commands.Execute("/deop Alice", hostSession, hostSettings, host, hostSettings.PlayerName).Success && !alicePeer.IsOperator, "/deop Alice failed.");

            // 5. Consecutive PvP punches at 0.4s cooldown must register 100% of the time (no 0.5s invulnerability overlap!).
            hostSession.Player.SetAbsolute(new WorldPosition(12.5, 92.0, 13.5));
            bobPeer.Player.SetAbsolute(new WorldPosition(12.5, 92.0, 12.5));
            for (int hit = 0; hit < 3; hit++)
            {
                double hpBefore = bobPeer.Player.HealthValue;
                Check(host.HostAttackRemotePlayer(hostSession, bobPeer.ConnectionId), $"Consecutive PvP punch #{hit + 1} failed to register.");
                Check(bobPeer.Player.HealthValue < hpBefore && bobPeer.Player.HurtSeconds > 0, "PvP punch did not deal damage or trigger hurt state.");
                bobPeer.Player.TickInvulnerability(CombatController.AttackCooldown);
            }

            // 6. Far-apart players: Host in Far Lands (X = 12,550,821) while Alice stays at Spawn (X = 8.5)!
            var farPos = new WorldPosition(12550821.5, 96.0, 8.5);
            hostSession.Player.SetAbsolute(farPos);
            alicePeer.Player.SetAbsolute(new WorldPosition(8.5, 95.0, 8.5));
            aliceSession.Player.SetAbsolute(new WorldPosition(8.5, 95.0, 8.5));
            PumpUntil(() => hostWorld.OriginX > 12_500_000 && hostWorld.IsLoaded(new Point3(12550821, 96, 8)) && hostWorld.IsLoaded(new Point3(8, 95, 8)),
                "Host did not stream both Far Lands and Spawn chunks simultaneously.");
            Check(hostWorld.IsSimulated(new Point3(12550821, 96, 8)) && hostWorld.IsSimulated(new Point3(8, 95, 8)),
                "Spawn chunk stopped simulating when Host moved to the Far Lands!");

            // Clear a test spot at Spawn (8, 94..97, 10) and have Alice place + break Cobblestone while Host is at 12.5M!
            Point3 floorCell = new(8, 94, 10);
            Point3 placeCell = new(8, 95, 10);
            hostWorld.SetBlock(floorCell.X, floorCell.Y, floorCell.Z, BlockType.Stone);
            hostWorld.SetBlock(placeCell.X, placeCell.Y, placeCell.Z, BlockType.Air);
            hostWorld.SetBlock(placeCell.X, placeCell.Y + 1, placeCell.Z, BlockType.Air);
            alicePeer.Inventory.SetSlot(0, new ItemStack(Items.FromBlock(BlockType.Cobblestone), 4));
            alicePeer.Inventory.SelectedSlot = 0;
            alice.SendBlockPlace(floorCell, new Point3(0, 1, 0), 0f, 0, Items.FromBlock(BlockType.Cobblestone));
            PumpUntil(() => hostWorld.GetBlock(placeCell.X, placeCell.Y, placeCell.Z) == BlockType.Cobblestone,
                "Friend at Spawn could not place block cleanly while Host was at the Far Lands.");

            // Break the block with a pickaxe and verify dropped item spawns with exact sub-block .5 precision and gets picked up!
            alicePeer.Inventory.SetSlot(1, new ItemStack(Items.Tool(ToolTier.Iron, ToolKind.Pickaxe), 1));
            alicePeer.Inventory.SelectedSlot = 1;
            alicePeer.InventoryDirty = true;
            alicePeer.Player.SetAbsolute(new WorldPosition(8.5, 95.0, 9.5));
            aliceSession.Player.SetAbsolute(new WorldPosition(8.5, 95.0, 9.5));
            alice.SendBlockBreak(placeCell);
            PumpUntil(() => hostWorld.GetBlock(placeCell.X, placeCell.Y, placeCell.Z) == BlockType.Air && alicePeer.Inventory[0].Count == 4,
                "Friend at Spawn failed to break block and pick up exact dropped item while Host was at the Far Lands.");
        }
        finally
        {
            hostSession?.CloseStreaming();
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private sealed class AvatarPreview : Game
    {
        private readonly GraphicsDeviceManager _graphics;
        internal bool Passed;
        internal AvatarPreview()
        {
            _graphics = new(this) { PreferredBackBufferWidth = 1280, PreferredBackBufferHeight = 720 };
            Content.RootDirectory = Path.Combine(AppContext.BaseDirectory, "Content");
            IsFixedTimeStep = false;
        }
        protected override void Draw(GameTime time)
        {
            var atlas = new TextureAtlas(Content);
            using var renderer = new RemotePlayerRenderer(GraphicsDevice, Content, atlas);
            var world = PigChecks.Flat();
            var camera = new Camera { Position = new Vector3(32.5f, 2.4f, 36.2f) };
            camera.RestoreOrientation(0, -0.15f);
            var friend = new RemotePlayerVisual(1, Guid.NewGuid(), "FRIEND", new WorldPosition(32.5, 1.0, 32.5), MathF.PI, 0.1f)
            {
                Flags = PlayerPoseFlags.Walking,
                WalkPhase = 0.8f
            };
            var list = new List<RemotePlayerVisual> { friend };
            Color sky = new(130, 165, 225);
            using var target = new RenderTarget2D(GraphicsDevice, 1280, 720, false, SurfaceFormat.Color, DepthFormat.Depth24);
            GraphicsDevice.SetRenderTarget(target);
            GraphicsDevice.Clear(sky);
            renderer.Draw(camera, list, world, 0.8f, GraphicsDevice.Viewport, drawLabels: true);
            GraphicsDevice.SetRenderTarget(null);
            var pixels = new Color[1280 * 720];
            target.GetData(pixels);
            int avatarPixels = 0, whiteLabelPixels = 0;
            for (int y = 0; y < 720; y++)
            for (int x = 0; x < 1280; x++)
            {
                Color c = pixels[y * 1280 + x];
                if (c != sky) avatarPixels++;
                if (y < 280 && c.R > 240 && c.G > 240 && c.B > 240) whiteLabelPixels++;
            }
            Check(avatarPixels > 4000, $"Remote player avatar barely rendered ({avatarPixels} px).");
            Check(whiteLabelPixels > 40, $"Remote player nametag missing ({whiteLabelPixels} px).");
            using (var png = File.Create(Path.Combine(AppContext.BaseDirectory, "remote-player-avatar.png")))
                target.SaveAsPng(png, 1280, 720);
            // Also verify WorldRenderer renders a World.OpenRemote populated via ApplyRemoteChunk + ApplyRemoteBlockState.
            var remoteWorld = World.OpenRemote(173, render: 2);
            int grass = BlockStates.Default(BlockType.Grass);
            for (int cz = -1; cz <= 1; cz++)
            for (int cx = -1; cx <= 1; cx++)
            {
                var remoteChunk = new PaletteChunk();
                for (int z = 0; z < 16; z++)
                for (int x = 0; x < 16; x++)
                    remoteChunk[(0 * 16 + z) * 16 + x] = grass;
                remoteWorld.ApplyRemoteChunk(new ChunkAddress(cx, cz), remoteChunk);
            }
            remoteWorld.ApplyRemoteBlockState(new Point3(8, 1, 8), BlockStates.Get(BlockStates.Default(BlockType.Cobblestone)).State);
            using var worldRenderer = new WorldRenderer(GraphicsDevice, atlas, remoteWorld);
            var remoteCam = new Camera { Position = new Vector3(8.5f, 3.5f, 13.5f) };
            remoteCam.RestoreOrientation(0, -0.35f);
            var warmTimer = Stopwatch.StartNew();
            while (!worldRenderer.PrepareInitialMeshes(remoteCam))
            {
                Check(warmTimer.Elapsed.TotalSeconds < 15, "Remote world initial mesh preparation stalled.");
                Thread.Sleep(2);
            }
            GraphicsDevice.SetRenderTarget(target);
            GraphicsDevice.Clear(sky);
            worldRenderer.Draw(remoteCam, null);
            renderer.Draw(remoteCam, new List<RemotePlayerVisual> { new(2, Guid.NewGuid(), "GUEST", new WorldPosition(8.5, 2.0, 8.5), MathF.PI, 0f) }, remoteWorld, 0.8f, GraphicsDevice.Viewport, drawLabels: true);
            GraphicsDevice.SetRenderTarget(null);
            target.GetData(pixels);
            int terrainPixels = 0;
            for (int i = 0; i < pixels.Length; i++) if (pixels[i] != sky) terrainPixels++;
            Check(terrainPixels > 10000, "Remote streamed world terrain + avatar did not render.");
            using (var png2 = File.Create(Path.Combine(AppContext.BaseDirectory, "remote-world-terrain.png")))
                target.SaveAsPng(png2, 1280, 720);
            Passed = true;
            Exit();
        }
    }
}
