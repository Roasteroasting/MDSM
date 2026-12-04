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
        ("Multiplayer Phase 1 codecs, identity settings, remote player persistence and multi-center streaming", Offline),
        ("Multiplayer Phase 1 loopback host and two clients join, sync, correct, save and reconnect", Loopback)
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

            using var alice = new MultiplayerClient();
            using var bob = new MultiplayerClient();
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
                    alice.Update(alicePlayer, aliceCam, aliceInv, null, true, 0.8f, false, 0.05);
                    bob.Update(bobPlayer, bobCam, bobInv, null, false, 0f, false, 0.05);
                    if (sw.Elapsed.TotalSeconds > 8) throw new TimeoutException(failMessage);
                    Thread.Sleep(5);
                }
            }

            // 1. Both friends connect, receive world snapshot + see host & each other.
            PumpUntil(() => host.PlayerCount == 2
                && alice.WorldSnapshot.HasValue && bob.WorldSnapshot.HasValue
                && alice.RemoteVisuals.Count == 2 && bob.RemoteVisuals.Count == 2,
                "Clients did not join and discover host + peer.");

            Check(alice.WorldSnapshot.Value.WorldName == "LAN Test World" && alice.WorldSnapshot.Value.HostName == "Host",
                "World snapshot metadata mismatch.");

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
            Passed = true;
            Exit();
        }
    }
}
