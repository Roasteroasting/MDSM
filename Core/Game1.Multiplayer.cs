using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using MDSM.Audio;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Core;

public partial class Game1
{
    private LanDiscoveryScanner _lanScanner;
    private Task<IPEndPoint> _resolvingEndpoint;
    private bool _connectingClient;
    private float _remoteAttackCooldown;
    private float _remoteMiningElapsed;
    private Point3? _remoteMiningTarget;
    private BlockType _remoteMiningBlock;
    private float _remoteBowDraw;

    internal void StartHosting(IPAddress bindAddress, int port = NetworkOptions.DefaultServerPort, int maxClients = 8, bool lanDiscovery = true)
    {
        if (_session == null || !_session.World.IsInfinite)
            throw new InvalidOperationException("Hosting requires an active Infinite world.");
        StopHosting();
        var store = new RemotePlayerStore(Path.Combine(_saves.RootDirectory, _session.Id));
        _host = new MultiplayerHost(new NetworkOptions
        {
            BindAddress = bindAddress ?? IPAddress.Any,
            Port = port,
            MaximumClients = Math.Clamp(maxClients, 1, 16),
            PacketsPerSecond = 512,
            MaximumQueuedEvents = 1024
        }, store) { LanDiscoveryEnabled = lanDiscovery };
        _host.Start();
        RefreshMenuWorldStatus();
    }

    private void RefreshMenuWorldStatus()
    {
        _menu?.SetWorld(_session?.World, IsMultiplayerClient, IsHosting,
            IsHosting ? _host.LocalPort : NetworkOptions.DefaultServerPort,
            IsHosting ? _host.PlayerCount : 0,
            IsHosting ? _host.MaxPlayers : 8);
    }

    private void StartLanScanner()
    {
        if (_lanScanner != null) return;
        _lanScanner = new LanDiscoveryScanner();
        if (_lanScanner.Start()) _lanScanner.TriggerScan();
        _menu?.SetLanGames(_lanScanner.Entries);
    }

    private void StopLanScanner()
    {
        if (_lanScanner == null) return;
        _lanScanner.Dispose();
        _lanScanner = null;
        _menu?.SetLanGames(Array.Empty<LanGameEntry>());
    }

    private void ToggleHostingFromMenu()
    {
        if (IsHosting)
        {
            StopHosting();
            RefreshMenuWorldStatus();
            _menu.Message("MULTIPLAYER HOSTING STOPPED.", seconds: 4);
            return;
        }
        if (!int.TryParse(_menu.HostPortText, NumberStyles.None, CultureInfo.InvariantCulture, out int port) || port < 1024 || port > 65535)
        {
            _menu.Message("UDP PORT MUST BE BETWEEN 1024 AND 65535.", error: true);
            return;
        }
        try
        {
            StartHosting(IPAddress.Any, port, Math.Clamp(_menu.HostMaxPlayers - 1, 1, 7), _menu.HostLanBroadcast);
            _menu.Message($"HOSTING ON UDP PORT {port}.", seconds: 4);
        }
        catch (Exception ex)
        {
            _menu.Message("COULD NOT START HOSTING: " + ex.Message, error: true);
        }
    }

    private void BeginClientConnect(string addressText)
    {
        string sanitized = GameSettings.SanitizePlayerName(_menu.PlayerNameText);
        if (_settings.PlayerName != sanitized)
        {
            _settings.PlayerName = sanitized;
            _settingsDirty = true;
            SaveSettings();
        }
        if (!LanDiscovery.TryParseAddress(addressText, out _, out _, out string parseError))
        {
            _menu.Message(parseError, error: true);
            return;
        }
        CancelPendingConnect();
        _menu.Message("RESOLVING SERVER ADDRESS...");
        _resolvingEndpoint = LanDiscovery.ResolveAsync(addressText);
    }

    private void CancelPendingConnect()
    {
        _resolvingEndpoint = null;
        _connectingClient = false;
        if (_session == null && _client != null)
        {
            _client.Dispose();
            _client = null;
        }
    }

    private void UpdateMultiplayerLifecycle(double elapsedSeconds)
    {
        if (State == GameState.Multiplayer && _lanScanner != null)
        {
            _lanScanner.Update(elapsedSeconds);
            _menu.SetLanGames(_lanScanner.Entries);
        }

        if (_resolvingEndpoint != null && _resolvingEndpoint.IsCompleted)
        {
            var task = _resolvingEndpoint;
            _resolvingEndpoint = null;
            try
            {
                IPEndPoint endpoint = task.GetAwaiter().GetResult();
                _client?.Dispose();
                _client = new MultiplayerClient();
                _client.Connect(endpoint, _settings.PlayerId, _settings.PlayerName);
                _connectingClient = true;
                _menu.Message($"CONNECTING TO {endpoint}...");
            }
            catch (Exception ex)
            {
                _menu.Message("CONNECT FAILED: " + ex.Message, error: true);
            }
        }

        if (_connectingClient && _client != null && _session == null)
        {
            _client.Update(null, null, null, null, false, 0, false, elapsedSeconds);
            if (_client.DisconnectedReason != null)
            {
                string reason = _client.DisconnectedReason;
                _client.Dispose();
                _client = null;
                _connectingClient = false;
                _menu.Message("CONNECTION FAILED: " + reason, error: true);
            }
            else if (_client.WorldSnapshot is WorldSnapshotPacket snap)
            {
                _connectingClient = false;
                BeginRemoteWorld(snap);
            }
        }
    }

    internal void BeginRemoteWorld(WorldSnapshotPacket snapshot)
    {
        StopLanScanner();
        StopHosting();
        _creativeFlight.Reset();
        _session?.CloseStreaming();
        if (_session != null) _session.Sleep.Cancel(_session.Camera);

        var world = World.OpenRemote(snapshot.Seed);
        world.AllowCheats = snapshot.AllowCheats;
        world.SavedGameMode = snapshot.GameMode;
        world.SavedDifficulty = snapshot.Difficulty;
        world.Time.Restore(snapshot.TimeOfDay);
        var weather = world.Weather.Capture();
        world.Weather.Restore(weather with { Remaining = snapshot.WeatherActive ? 60 : 0, Radius = snapshot.WeatherRadius });
        world.Weather.RestoreCenter(new WorldPosition(snapshot.WeatherX, 0, snapshot.WeatherZ));

        long ox = Coordinates.FloorDiv((long)Math.Floor(snapshot.Spawn.X), 16) * 16;
        long oz = Coordinates.FloorDiv((long)Math.Floor(snapshot.Spawn.Z), 16) * 16;
        world.SetOrigin(ox, oz);

        _settings.GameMode = snapshot.GameMode;
        _settings.Difficulty = snapshot.Difficulty;

        var save = new WorldSave(world, string.IsNullOrWhiteSpace(snapshot.WorldName) ? "Remote World" : snapshot.WorldName,
            world.LocalPosition(snapshot.Spawn), 0, 0, Inventory.CreateNewWorld(), ExactPosition: snapshot.Spawn);
        var session = new GameSession("remote", save);
        session.ApplySettings(_settings);

        var renderer = new WorldRenderer(GraphicsDevice, _atlas, world) { SmoothLighting = _settings.SmoothLighting };
        _renderer?.Dispose();
        _renderer = renderer;
        _session = session;
        _audio?.StopAll();
        _playerAudio.Reset();
        _hud.InvalidateDebug();
        _hud.ResetSelectionLabel();
        _selection = null;
        _notice = $"CONNECTED TO {snapshot.HostName}";
        _noticeSeconds = 3;
        _commandBar.Reset();
        _autosaveElapsed = 0;
        _remoteMiningTarget = null;
        _remoteMiningElapsed = 0;
        _remoteAttackCooldown = 0;
        _remoteBowDraw = 0;
        SetState(GameState.Playing);
    }

    private void PumpActiveClient(double elapsedSeconds)
    {
        _client.Update(_session.Player, _session.Camera, _session.Inventory, _session.World,
            _session.Bobbing.IsWalking, _session.Bobbing.WalkPhase, _session.Swing.Active, elapsedSeconds, _session);

        if (_client.DisconnectedReason != null)
        {
            DisconnectFromServer(_client.DisconnectedReason);
            return;
        }

        if (_client.LatestClock is WorldClockPacket clock)
        {
            if (_settings.GameMode != clock.GameMode || _settings.Difficulty != clock.Difficulty)
            {
                _settings.GameMode = clock.GameMode;
                _settings.Difficulty = clock.Difficulty;
                _session.ApplySettings(_settings);
            }
        }

        if (_client.TakeCorrection() is PlayerCorrectionPacket corr)
        {
            _session.Player.SetAbsolute(corr.Position);
            _session.Player.RestoreFraction(corr.Health);
            _session.Camera.Position = _session.Player.EyePosition;
            if (corr.Dead && State != GameState.Death) SetState(GameState.Death);
        }

        if (_client.TakeVitals() is PlayerVitalsPacket vitals)
        {
            _session.Player.RestoreFraction(vitals.Health);
            _session.Player.Breath.RestoreRemote(vitals.Breath);
            if (vitals.Respawned)
            {
                _session.Player.SetAbsolute(vitals.Position);
                _session.Camera.Position = _session.Player.EyePosition;
                if (State == GameState.Death) SetState(GameState.Playing);
            }
            else if (vitals.Dead && State != GameState.Death)
            {
                SetState(GameState.Death);
            }
        }

        if (_client.TakeContainerOpen().HasValue && State == GameState.Playing)
            SetState(GameState.Inventory);
        if (_client.TakeContainerClose().HasValue && State == GameState.Inventory && _session.ContainerCell == null)
            SetState(GameState.Playing);
    }

    private void UpdateRemoteGameplayInteractions(KeyboardState keyboard, MouseState mouse, GameTime gameTime, bool held)
    {
        float dt = (float)Math.Clamp(gameTime.ElapsedGameTime.TotalSeconds, 0, 0.1);
        _remoteAttackCooldown = Math.Max(0, _remoteAttackCooldown - dt);

        World world = _session.World;
        Camera camera = _session.Camera;
        Player player = _session.Player;
        byte slot = (byte)_session.Inventory.SelectedSlot;
        ItemStack selected = _session.Inventory.Selected;

        // 1. Left-click: attack mob or mine block on host.
        PassiveMob aimMob = EntityRaycaster.Cast(world, _session.Mobs, camera.Position, camera.Forward, hostiles: _session.Hostiles);
        if (aimMob != null)
        {
            _selection = null;
            _remoteMiningTarget = null;
            _remoteMiningElapsed = 0;
            if (held && _remoteAttackCooldown <= 0 && aimMob.NetworkId >= MultiplayerCodec.WorldEntityIdStart)
            {
                _client.SendAttackEntity(aimMob.NetworkId, slot);
                _session.Swing.Trigger();
                _session.Sounds.At(SoundKind.Swing, camera.Position);
                _remoteAttackCooldown = CombatController.AttackCooldown;
            }
        }
        else if (held && _selection is BlockHit mineHit)
        {
            BlockType block = world.GetBlock(mineHit.Cell.X, mineHit.Cell.Y, mineHit.Cell.Z);
            if (player.Creative && Blocks.IsRenderable(block))
            {
                if (_remoteMiningTarget != mineHit.Cell || _remoteMiningElapsed >= (float)MiningController.BreakCooldownSeconds)
                {
                    _client.SendBlockBreak(mineHit.Cell);
                    _session.Swing.Trigger();
                    _remoteMiningTarget = mineHit.Cell;
                    _remoteMiningElapsed = 0;
                }
                else _remoteMiningElapsed += dt;
            }
            else
            {
                float seconds = MiningRules.Seconds(block, selected);
                if (Blocks.IsRenderable(block) && seconds >= 0)
                {
                    if (_remoteMiningTarget != mineHit.Cell || _remoteMiningBlock != block)
                    {
                        _remoteMiningTarget = mineHit.Cell;
                        _remoteMiningBlock = block;
                        _remoteMiningElapsed = 0;
                    }
                    _remoteMiningElapsed += dt;
                    if (seconds == 0 || _remoteMiningElapsed >= seconds)
                    {
                        _client.SendBlockBreak(mineHit.Cell);
                        _remoteMiningTarget = null;
                        _remoteMiningElapsed = 0;
                    }
                }
                else { _remoteMiningTarget = null; _remoteMiningElapsed = 0; }
            }
        }
        else
        {
            _remoteMiningTarget = null;
            _remoteMiningElapsed = 0;
        }

        // 2. Bow draw/release on client.
        bool rightHeld = !_awaitMouseRelease && mouse.RightButton == ButtonState.Pressed;
        bool rightPressed = rightHeld && _previousMouse.RightButton == ButtonState.Released;
        if (selected.Item == Items.Bow)
        {
            if (rightHeld) _remoteBowDraw = Math.Min(1f, _remoteBowDraw + dt);
            else if (_remoteBowDraw >= 0.1f)
            {
                _client.SendProjectileFire(ProjectileKind.Arrow, slot, world.AbsolutePosition(camera.Position), camera.Forward, _remoteBowDraw);
                _remoteBowDraw = 0;
            }
            else _remoteBowDraw = 0;
        }
        else _remoteBowDraw = 0;

        if (!rightPressed) return;

        bool placeOnFunctional = (keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift)) && !selected.IsEmpty;

        // 3. Mortar & Pestle handheld station.
        if (selected.Item == Items.MortarAndPestle)
        {
            _client.SendInventoryAction(new(InventoryActionKind.OpenCrafting, 2, Flags: (byte)CraftingStation.Mortar));
            _session.TryOpenCrafting(2, CraftingStation.Mortar);
            SetState(GameState.Inventory);
            return;
        }

        // 4. Container / Crafting Table / Metalworking Bench open request.
        if (!placeOnFunctional && _selection is BlockHit openHit)
        {
            BlockType targetBlock = world.GetBlock(openHit.Cell.X, openHit.Cell.Y, openHit.Cell.Z);
            if (targetBlock is BlockType.CraftingTable or BlockType.MetalworkingBench)
            {
                _client.SendContainerOpen(openHit.Cell);
                _session.TryOpenCraftingTable(openHit);
                SetState(GameState.Inventory);
                return;
            }
            if (BlockEntities.HasState(targetBlock) && !GlassProcessing.IsVase(targetBlock))
            {
                _client.SendContainerOpen(openHit.Cell);
                return;
            }
        }

        // 5. Snowball throw.
        if (selected.Item == Items.Snowball)
        {
            _client.SendProjectileFire(ProjectileKind.Snowball, slot, world.AbsolutePosition(camera.Position), camera.Forward, 1f);
            _session.Swing.Trigger();
            return;
        }

        // 6. Food consumption.
        if (!selected.IsEmpty && Items.Get(selected.Item).FoodHealing > 0 && !player.Creative && player.Health < Player.MaximumHealth)
        {
            _client.SendEatItem(slot);
            return;
        }

        // 7. Interactive blocks (doors, trapdoors, gates, switches, glass).
        if (!placeOnFunctional && _selection is BlockHit useHit)
        {
            BlockType useBlock = world.GetBlock(useHit.Cell.X, useHit.Cell.Y, useHit.Cell.Z);
            if (useBlock is BlockType.Door or BlockType.FenceGate
                || WoodenTrapdoors.Is(useBlock) || GlassConstruction.Shape(useBlock) || useBlock == HouseholdElectrical.LightSwitch)
            {
                _client.SendBlockUse(useHit.Cell);
                _session.Swing.Trigger();
                return;
            }
        }

        // 8. Block placement.
        if (!held && _selection is BlockHit placeHit && placeHit.HasPlacementFace && !selected.IsEmpty)
        {
            _client.SendBlockPlace(placeHit.Cell, placeHit.Normal, camera.Yaw, slot, selected.Item);
            _session.Swing.Trigger();
        }
    }

    internal void DisconnectFromServer(string message)
    {
        _connectingClient = false;
        _resolvingEndpoint = null;
        _client?.Dispose();
        _client = null;
        _renderer?.Dispose();
        _renderer = null;
        _session?.CloseStreaming();
        _session = null;
        _selection = null;
        _notice = null;
        if (message != null)
        {
            SetState(GameState.Multiplayer);
            _menu.Message(message, error: !message.StartsWith("DISCONNECTED", StringComparison.OrdinalIgnoreCase), seconds: 6);
        }
    }
}
