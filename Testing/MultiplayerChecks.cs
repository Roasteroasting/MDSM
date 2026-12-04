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
        ("Multiplayer Phase 1-2 codecs, identity settings, remote player persistence, chunk transfer and multi-center streaming", Offline),
        ("Multiplayer Phase 1-2 loopback host and clients join, stream chunks, sync blocks, correct, save and reconnect", Loopback)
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
            var settings = new GameSettings { PlayerName = "  Rusty\tHero  " };
            Guid id = settings.PlayerId;
            Check(id != Guid.Empty && settings.PlayerName == "RustyHero", "Player identity sanitization failed.");
            store.Save(settings);
            var reloaded = store.Load();
            Check(reloaded.PlayerId == id && reloaded.PlayerName == "RustyHero", "Player identity did not round-trip in settings.json.");
            Check(GameSettings.SanitizePlayerName("   ") == "PLAYER", "Blank name did not fall back to PLAYER.");

            // Codec round-trips and bounds rejection
            var join = new PlayerJoinPacket(id, "Alice");
            Check(MultiplayerCodec.TryDecodeJoin(MultiplayerCodec.EncodeJoin(join), out var joinOut) && joinOut.PlayerId == id && joinOut.Name == "Alice", "Join codec failed.");
            Check(!MultiplayerCodec.TryDecodeJoin(new byte[17], out _), "Truncated join accepted.");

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
            aliceInv.SetSlot(0, new ItemStack(Items.FromBlock(BlockType.Stone), 10));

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
                if (peer.Name == "Alice") peer.Inventory.SetSlot(1, new ItemStack(Items.FromBlock(WoodenTrapdoors.Block), 2));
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

            // Apply initial correction to local client players, then move Alice cleanly by 3 blocks.
            var initCorr = alice.TakeCorrection();
            Check(initCorr.HasValue, "Initial player correction was not sent on join.");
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
            using var renderer = new RemotePlayerRenderer(GraphicsDevice);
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
            var atlas = new TextureAtlas(Content);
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
