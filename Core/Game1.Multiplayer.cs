using System;
using System.Collections.Generic;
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
    private float _remoteBreakCooldown;
    private float _remoteMiningElapsed;
    private float _remoteMiningDuration;
    private float _remoteMiningHitSound;
    private Point3? _remoteMiningTarget;
    private BlockType _remoteMiningBlock;
    private int _remoteMiningSlot = -1;
    private ItemId _remoteMiningTool;
    private float _remoteBowDraw;
    private bool _remoteBowSoundPlayed;
    private float _remoteBoatSteerElapsed;
    private bool _remoteBoatLastCrouch;
    private bool _showPlayerList;
    private Point3? _pendingSignEditCell;
    private readonly List<string> _playerListScratch = new();
    private readonly List<Player> _hostRemotePlayers = new();
    private readonly List<(uint PeerId, WorldPosition Position, ItemId HeldItem)> _hostRemotePassivePlayers = new();
    private readonly List<(string Text, double Remaining)> _chatFeed = new();
    private readonly List<(string Text, float Alpha)> _chatOverlayScratch = new();
    private string _cachedHostLanIp = "127.0.0.1";

    private void PushChatLine(string sender, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        string formatted = string.IsNullOrWhiteSpace(sender) ? text.Trim() : $"<{sender}> {text.Trim()}";
        _chatFeed.Add((formatted, 10.0));
        while (_chatFeed.Count > 6) _chatFeed.RemoveAt(0);
    }

    private void TickChatFeed(double elapsedSeconds)
    {
        if (_chatFeed.Count == 0 || !double.IsFinite(elapsedSeconds) || elapsedSeconds <= 0) return;
        for (int i = _chatFeed.Count - 1; i >= 0; i--)
        {
            double next = _chatFeed[i].Remaining - elapsedSeconds;
            if (next <= 0) _chatFeed.RemoveAt(i);
            else _chatFeed[i] = (_chatFeed[i].Text, next);
        }
    }

    private IReadOnlyList<(string Text, float Alpha)> BuildChatOverlay()
    {
        _chatOverlayScratch.Clear();
        for (int i = 0; i < _chatFeed.Count; i++)
        {
            float alpha = State == GameState.Command ? 1f : (float)Math.Clamp(_chatFeed[i].Remaining / 2.0, 0, 1);
            _chatOverlayScratch.Add((_chatFeed[i].Text, alpha));
        }
        return _chatOverlayScratch;
    }

    private uint? FindAimedRemotePlayer()
    {
        var remotes = ActiveRemotePlayers;
        if (remotes == null || remotes.Count == 0 || _session == null) return null;
        World world = _session.World;
        Camera cam = _session.Camera;
        Vector3 dir = cam.Forward;
        if (dir.LengthSquared() < 0.00001f) return null;
        dir.Normalize();
        float limit = BlockRaycaster.Cast(world, cam.Position, dir, BlockRaycaster.Reach, solidOnly: true)?.Distance ?? BlockRaycaster.Reach + 0.001f;
        var ray = new Ray(cam.Position, dir);
        const float hitHalf = Player.HalfWidth + 0.12f; // 0.42f matching 2-block prism + combat hit border
        const float hitHeight = 2.05f;
        uint? best = null;
        for (int i = 0; i < remotes.Count; i++)
        {
            var r = remotes[i];
            if ((r.Flags & PlayerPoseFlags.Dead) != 0) continue;
            Vector3 feet = world.LocalPosition(r.Position);
            var box = new BoundingBox(feet + new Vector3(-hitHalf, -0.05f, -hitHalf), feet + new Vector3(hitHalf, hitHeight, hitHalf));
            float? hit = ray.Intersects(box);
            if (!hit.HasValue)
            {
                Vector3 targetFeet = world.LocalPosition(r.TargetPosition);
                var targetBox = new BoundingBox(targetFeet + new Vector3(-hitHalf, -0.05f, -hitHalf), targetFeet + new Vector3(hitHalf, hitHeight, hitHalf));
                hit = ray.Intersects(targetBox);
            }
            if (hit.HasValue && hit.Value <= BlockRaycaster.Reach && hit.Value < limit)
            {
                limit = hit.Value;
                best = r.PeerId;
            }
        }
        return best;
    }

    private float RemoteMiningProgress => _session?.Player.Creative == true ? 0f
        : _remoteMiningTarget.HasValue && _remoteMiningDuration > 0
            ? Math.Clamp(_remoteMiningElapsed / _remoteMiningDuration, 0f, 1f) : 0f;

    private string MultiplayerDebugLine()
    {
        if (IsHosting) return $"MP HOST :{_host.LocalPort} ({_host.PlayerCount + 1}/{_host.MaxPlayers}P)";
        if (IsMultiplayerClient) return $"MP CLIENT ({_client.RemoteVisuals.Count + 1}P, CHUNKS {_client.ReceivedChunks})";
        return null;
    }

    private IReadOnlyList<string> BuildPlayerListOverlay()
    {
        _playerListScratch.Clear();
        if (IsHosting)
        {
            _playerListScratch.Add($"PLAYERS ({_host.PlayerCount + 1}/{_host.MaxPlayers})  {_cachedHostLanIp}:{_host.LocalPort}");
            _playerListScratch.Add($"{_settings.PlayerName} [HOST]");
            foreach (var v in _host.RemoteVisuals)
            {
                bool isOp = _host.Peers.TryGetValue(v.PeerId, out var p) && p.IsOperator;
                _playerListScratch.Add(isOp ? $"{v.Name} [OP]" : v.Name);
            }
        }
        else if (IsMultiplayerClient)
        {
            int count = _client.RemoteVisuals.Count + 1;
            _playerListScratch.Add($"PLAYERS ({count})  {_client.WorldSnapshot?.WorldName ?? "REMOTE"}");
            _playerListScratch.Add($"{_settings.PlayerName} (YOU)");
            foreach (var v in _client.RemoteVisuals)
                _playerListScratch.Add(v.PeerId == 0 ? $"{v.Name} [HOST]" : v.Name);
        }
        return _playerListScratch;
    }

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
            PacketsPerSecond = 2048,
            MaximumQueuedEvents = 4096,
            PacketsPerPump = 256
        }, store) { LanDiscoveryEnabled = lanDiscovery };
        _host.Start();
        _cachedHostLanIp = LanDiscovery.GetLocalLanIpv4();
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
                _client = new MultiplayerClient { ChunkRadius = Math.Clamp(_settings.RenderDistance, 4, 8) };
                _client.Connect(endpoint, _settings.PlayerId, _settings.PlayerName, _settings.PlayerColor);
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

        var world = World.OpenRemote(snapshot.Seed, seasons: snapshot.Seasons, currentSeason: snapshot.CurrentSeason,
            seasonOverride: snapshot.SeasonOverride, noiseBiomes: snapshot.NoiseBiomes);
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
        Biome startBiome = session.World.Climate.At((int)MathF.Floor(session.Player.Position.X), (int)MathF.Floor(session.Player.Position.Z));
        session.World.Time.InitializeSnowBiome(Climate.IsSnowWeatherBiome(startBiome, (int)MathF.Floor(session.Player.Position.Y), session.World.Seasons.Winter));
        session.PlayerVisual.Reset(session.Player.Position, session.Camera.Yaw);

        var renderer = new WorldRenderer(GraphicsDevice, _atlas, world) { SmoothLighting = _settings.SmoothLighting, FancyGraphics = _settings.FancyGraphics };
        _renderer?.Dispose();
        _renderer = renderer;
        _session = session;
        ResetSessionTransientState();
        _notice = $"CONNECTED TO {snapshot.HostName}";
        _noticeSeconds = 3;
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
            if (_session.Boats.RidingBoat != null)
            {
                var boatPos = _session.Boats.RidingBoat.AbsolutePosition;
                double bdx = corr.Position.X - boatPos.X, bdy = corr.Position.Y - boatPos.Y, bdz = corr.Position.Z - boatPos.Z;
                if (_remoteBoatLastCrouch || bdx * bdx + bdy * bdy + bdz * bdz > 2.25)
                    _session.Boats.ClearRemoteRide(_session.Player);
            }
            _session.Player.SetAbsolute(corr.Position);
            _session.Player.RestoreFraction(corr.Health);
            _session.AdvanceStreaming(out bool corrReframed);
            if (corrReframed) { _playerAudio.Reset(); _audio.StopAll(); }
            _session.Camera.Position = _session.Player.EyePosition;
            if (corr.Dead && State != GameState.Death) SetState(GameState.Death);
        }

        if (_client.TakeVitals() is PlayerVitalsPacket vitals)
        {
            double before = _session.Player.HealthValue;
            _session.Player.RestoreFraction(vitals.Health);
            _session.Player.Breath.RestoreRemote(vitals.Breath);
            if (vitals.BurningSeconds > 0.01f)
                _session.Player.Burning.Restore(new BurningState(Math.Clamp(vitals.BurningSeconds, 0, BurningStatus.Duration), 0));
            else _session.Player.Burning.Reset();
            if (!vitals.Respawned && vitals.Health < before - 1e-4)
                _session.Sounds.Local(vitals.Dead ? SoundKind.PlayerDeath : SoundKind.PlayerHurt);
            if (vitals.Respawned)
            {
                _session.Player.SetAbsolute(vitals.Position);
                _session.AdvanceStreaming(out bool respawnReframed);
                if (respawnReframed) { _playerAudio.Reset(); _audio.StopAll(); }
                _session.Camera.Position = _session.Player.EyePosition;
                if (State == GameState.Death) SetState(GameState.Playing);
            }
            else if (vitals.Dead && State != GameState.Death)
            {
                SetState(GameState.Death);
            }
        }

        if (_client.TakeSleepState() is SleepStatePacket sleep)
        {
            if (!string.IsNullOrEmpty(sleep.Notice)) { _notice = sleep.Notice; _noticeSeconds = 4; }
            if (sleep.Sleeping)
            {
                _session.Sleep.EnterRemote(_session, sleep.BedCell);
                if (State != GameState.Sleeping) SetState(GameState.Sleeping);
            }
            else if (State == GameState.Sleeping)
            {
                _session.Sleep.Cancel(_session.Camera);
                SetState(GameState.Playing);
            }
        }

        if (_client.TakePickupSound())
            _session.Sounds.Local(SoundKind.Pickup);

        if (_client.TryDequeueNotice(out string clientNotice))
        {
            _notice = clientNotice;
            _noticeSeconds = 4;
        }

        while (_client.TryDequeueChat(out string sender, out string text))
            PushChatLine(sender, text);

        if (_pendingSignEditCell is Point3 signCell && State == GameState.Playing
            && WoodContent.IsSign(_session.World.GetBlock(signCell.X, signCell.Y, signCell.Z)))
        {
            _pendingSignEditCell = null;
            _signEditor.Open(_session.World, signCell, (c, t) => _client.SendSignEdit(c, t));
            SetState(GameState.SignEditing);
        }

        if (_client.TakeContainerOpen() is Point3 openCell && State == GameState.Playing)
        {
            if (_session.World.GetBlock(openCell.X, openCell.Y, openCell.Z) == BlockType.Chest)
                _session.Sounds.At(SoundKind.ChestOpen, _session.World.Center(openCell));
            SetState(GameState.Inventory);
        }
        if (_client.TakeContainerClose() is Point3 closeCell && State == GameState.Inventory && _session.ContainerCell == null)
        {
            _session.Sounds.At(SoundKind.ChestClose, _session.World.Center(closeCell));
            SetState(GameState.Playing);
        }
    }

    private void UpdateRemoteGameplayInteractions(KeyboardState keyboard, MouseState mouse, GameTime gameTime, bool held)
    {
        float dt = (float)Math.Clamp(gameTime.ElapsedGameTime.TotalSeconds, 0, 0.1);
        _remoteAttackCooldown = Math.Max(0, _remoteAttackCooldown - dt);
        _remoteBreakCooldown = Math.Max(0, _remoteBreakCooldown - dt);

        World world = _session.World;
        Camera camera = _session.Camera;
        Player player = _session.Player;
        byte slot = (byte)_session.Inventory.SelectedSlot;
        ItemStack selected = _session.Inventory.Selected;

        // 1. Left-click: PvP attack remote player, attack mob, or mine block on host.
        uint? aimPeer = FindAimedRemotePlayer();
        PassiveMob aimMob = aimPeer.HasValue ? null : EntityRaycaster.Cast(world, _session.Mobs, camera.Position, camera.Forward, hostiles: _session.Hostiles);
        if (_session.Boats.RidingBoat != null)
        {
            bool dismountKey = keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift);
            _remoteBoatSteerElapsed += dt;
            if (_remoteBoatSteerElapsed >= 0.05f || (dismountKey && !_remoteBoatLastCrouch))
            {
                _remoteBoatSteerElapsed = 0;
                Vector3 move = Vector3.Zero;
                if (keyboard.IsKeyDown(Keys.W)) move += camera.HorizontalForward;
                if (keyboard.IsKeyDown(Keys.S)) move -= camera.HorizontalForward;
                if (keyboard.IsKeyDown(Keys.D)) move += camera.Right;
                if (keyboard.IsKeyDown(Keys.A)) move -= camera.Right;
                if (move.LengthSquared() > 1f) move.Normalize();
                _client.SendBoatAction(new(BoatActionKind.Steer, _session.Boats.RidingBoat.NetworkId, slot,
                    move.X, 0, move.Z, camera.Yaw, dismountKey));
            }
            _remoteBoatLastCrouch = dismountKey;
        }
        else
        {
            _remoteBoatSteerElapsed = 0;
            _remoteBoatLastCrouch = false;
        }

        Boat aimBoat = aimPeer.HasValue || aimMob != null ? null : _session.Boats.Raycast(camera.Position, camera.Forward, ignore: _session.Boats.RidingBoat);
        if (aimPeer.HasValue)
        {
            _selection = null;
            _remoteMiningTarget = null;
            _remoteMiningElapsed = 0;
            _remoteMiningDuration = 0;
            if (held && _remoteAttackCooldown <= 0)
            {
                _client.SendAttackEntity(aimPeer.Value, slot);
                _session.Swing.Trigger();
                _session.Sounds.At(CombatController.AttackSound(_session.Inventory.Selected.Item), camera.Position);
                _remoteAttackCooldown = CombatController.CooldownFor(_session.Inventory.Selected.Item);
            }
        }
        else if (aimMob != null)
        {
            _selection = null;
            _remoteMiningTarget = null;
            _remoteMiningElapsed = 0;
            if (held && _remoteAttackCooldown <= 0 && aimMob.NetworkId >= MultiplayerCodec.WorldEntityIdStart)
            {
                _client.SendAttackEntity(aimMob.NetworkId, slot);
                _session.Swing.Trigger();
                _session.Sounds.At(CombatController.AttackSound(_session.Inventory.Selected.Item), camera.Position);
                _remoteAttackCooldown = CombatController.CooldownFor(_session.Inventory.Selected.Item);
            }
        }
        else if (aimBoat != null)
        {
            _selection = null;
            _remoteMiningTarget = null;
            _remoteMiningElapsed = 0;
            if (held && _remoteAttackCooldown <= 0 && aimBoat.NetworkId > 0)
            {
                _client.SendBoatAction(new(BoatActionKind.Hit, aimBoat.NetworkId, slot, 0, 0, 0, camera.Yaw));
                _session.Swing.Trigger();
                _session.Sounds.At(CombatController.AttackSound(_session.Inventory.Selected.Item), camera.Position);
                _remoteAttackCooldown = CombatController.CooldownFor(_session.Inventory.Selected.Item);
            }
        }
        else if (held && _selection is BlockHit mineHit)
        {
            BlockType block = world.GetBlock(mineHit.Cell.X, mineHit.Cell.Y, mineHit.Cell.Z);
            if (player.Creative)
            {
                _remoteMiningTarget = null;
                _remoteMiningElapsed = 0;
                _remoteMiningDuration = 0;
                if (_remoteBreakCooldown <= 0 && ((Blocks.IsRenderable(block) && !Lava.Fluid(block)) || block == BlockType.Fire))
                {
                    _client.SendBlockBreak(mineHit.Cell);
                    _session.Swing.Trigger();
                    _remoteBreakCooldown = (float)MiningController.BreakCooldownSeconds;
                }
            }
            else if (_remoteBreakCooldown <= 0)
            {
                float seconds = block == BlockType.Fire ? 0f : MiningRules.Seconds(block, selected);
                if ((Blocks.IsRenderable(block) || block == BlockType.Fire) && seconds >= 0)
                {
                    if (_remoteMiningTarget != mineHit.Cell || _remoteMiningBlock != block
                        || _remoteMiningSlot != slot || _remoteMiningTool != selected.Item)
                    {
                        _remoteMiningTarget = mineHit.Cell;
                        _remoteMiningBlock = block;
                        _remoteMiningSlot = slot;
                        _remoteMiningTool = selected.Item;
                        _remoteMiningElapsed = 0;
                        _remoteMiningDuration = seconds;
                        _remoteMiningHitSound = 0;
                    }
                    if (seconds > 0 && (_remoteMiningHitSound -= dt) <= 0)
                    {
                        world.Sounds?.Block(SoundKind.Hit, block, world.Center(mineHit.Cell));
                        _remoteMiningHitSound = 0.22f;
                    }
                    _remoteMiningElapsed += dt;
                    if (seconds == 0 || _remoteMiningElapsed >= seconds)
                    {
                        _client.SendBlockBreak(mineHit.Cell);
                        _remoteMiningTarget = null;
                        _remoteMiningElapsed = 0;
                        _remoteMiningDuration = 0;
                        _remoteBreakCooldown = (float)MiningController.BreakCooldownSeconds;
                    }
                }
                else { _remoteMiningTarget = null; _remoteMiningElapsed = 0; _remoteMiningDuration = 0; }
            }
            else
            {
                _remoteMiningTarget = null;
                _remoteMiningElapsed = 0;
                _remoteMiningDuration = 0;
            }
        }
        else
        {
            _remoteMiningTarget = null;
            _remoteMiningElapsed = 0;
            _remoteMiningDuration = 0;
        }

        // 2. Bow draw/release on client.
        bool rightHeld = !_awaitMouseRelease && mouse.RightButton == ButtonState.Pressed;
        bool rightPressed = rightHeld && _previousMouse.RightButton == ButtonState.Released;
        if (selected.Item == Items.Bow)
        {
            bool hasAmmo = player.Creative;
            for (int i = 0; !hasAmmo && i < Inventory.SlotCount; i++)
                if (_session.Inventory[i].Item == Items.Arrow && !_session.Inventory[i].IsEmpty) hasAmmo = true;
            if (!hasAmmo)
            {
                _remoteBowDraw = 0;
                _remoteBowSoundPlayed = false;
            }
            else if (rightHeld)
            {
                if (!_remoteBowSoundPlayed) { _session.Sounds.At(SoundKind.BowDraw, camera.Position); _remoteBowSoundPlayed = true; }
                _remoteBowDraw = Math.Min(1f, _remoteBowDraw + dt);
            }
            else if (_remoteBowDraw >= 0.1f)
            {
                _client.SendProjectileFire(ProjectileKind.Arrow, slot, world.AbsolutePosition(camera.Position), camera.Forward, _remoteBowDraw);
                _session.Sounds.At(SoundKind.BowShoot, camera.Position);
                _remoteBowDraw = 0;
                _remoteBowSoundPlayed = false;
            }
            else { _remoteBowDraw = 0; _remoteBowSoundPlayed = false; }
        }
        else { _remoteBowDraw = 0; _remoteBowSoundPlayed = false; }

        if (!rightPressed) return;

        bool placeOnFunctional = (keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift)) && !selected.IsEmpty;

        // 3. Mortar & Pestle handheld station.
        Boat interactBoat = _session.Boats.Raycast(camera.Position, camera.Forward);
        if (interactBoat != null && interactBoat.NetworkId > 0)
        {
            _client.SendBoatAction(new(BoatActionKind.ToggleMount, interactBoat.NetworkId, slot, 0, 0, 0, camera.Yaw));
            return;
        }
        if (selected.Item == BoatContent.WoodenBoat)
        {
            _client.SendBoatAction(new(BoatActionKind.Place, 0, slot, camera.Forward.X, camera.Forward.Y, camera.Forward.Z, camera.Yaw));
            _session.Swing.Trigger();
            return;
        }
        if (selected.Item == Items.MortarAndPestle)
        {
            _client.SendInventoryAction(new(InventoryActionKind.OpenCrafting, 2, Flags: (byte)CraftingStation.Mortar));
            _session.TryOpenCrafting(2, CraftingStation.Mortar);
            SetState(GameState.Inventory);
            return;
        }

        // 3b. Sign editing when right-clicking an existing Sign.
        if (!placeOnFunctional && _selection is BlockHit signHit && WoodContent.IsSign(world.GetBlock(signHit.Cell.X, signHit.Cell.Y, signHit.Cell.Z)))
        {
            _signEditor.Open(world, signHit.Cell, (c, t) => _client.SendSignEdit(c, t));
            SetState(GameState.SignEditing);
            return;
        }

        // 3c. Passive mob interactions (shearing sheep, milking cows, feeding/breeding, leashing/unleashing).
        PassiveMob interactMob = EntityRaycaster.Cast(world, _session.Mobs, camera.Position, camera.Forward);
        if (interactMob != null && interactMob.NetworkId >= MultiplayerCodec.WorldEntityIdStart)
        {
            bool canInteract = (selected.Item == Items.Shears && interactMob.Species == MobSpecies.Sheep)
                || (selected.Item == Items.Bucket && interactMob.Species is MobSpecies.Cow or MobSpecies.MountainGoat)
                || (interactMob.Species == MobSpecies.Slime && (selected.Item == CoastalContent.Sugar || selected.Item == WildlifeContent.Lavender || (selected.Item == WildlifeContent.Nametag && !string.IsNullOrEmpty(selected.CustomName))))
                || (interactMob.Species == MobSpecies.DesertFox && interactMob.MouthItem != default && selected.Item != Items.Lead)
                || (PassiveMobPopulation.IsBreedingFood(selected.Item) && PassiveMobPopulation.BreedingFood(interactMob.Species, selected.Item))
                || selected.Item == Items.Lead
                || selected.IsEmpty;
            if (canInteract)
            {
                _client.SendInteractEntity(interactMob.NetworkId, slot);
                _session.Swing.Trigger();
                return;
            }
        }

        // 3d. Bed sleep request.
        if (!placeOnFunctional && _selection is BlockHit bedHit && Blocks.Bed(world.GetBlock(bedHit.Cell.X, bedHit.Cell.Y, bedHit.Cell.Z)))
        {
            _client.SendBedSleep(true, bedHit.Cell);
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

        // 6. Interactive blocks (doors including upper half, trapdoors, gates, switches, glass, vases, fence leash posts).
        if (!placeOnFunctional && _selection is BlockHit useHit)
        {
            BlockType useBlock = world.GetBlock(useHit.Cell.X, useHit.Cell.Y, useHit.Cell.Z);
            bool fenceLeash = WoodContent.IsFence(useBlock) && (selected.IsEmpty || selected.Item == Items.Lead);
            if (WoodContent.IsDoor(useBlock) || WoodContent.IsFenceGate(useBlock) || useBlock == BlockType.PowerSwitch || fenceLeash
                || WoodenTrapdoors.Is(useBlock) || useBlock == GlassConstruction.Door || useBlock == GlassConstruction.Trapdoor || useBlock == HouseholdElectrical.LightSwitch
                || GlassProcessing.IsVase(useBlock) || DesertFloraContent.IsFruiting(world, useHit.Cell))
            {
                _client.SendBlockUse(useHit.Cell);
                _session.Swing.Trigger();
                return;
            }
        }

        // 7. Food consumption (skip if planting Carrot/Potato on tilled farmland, matching singleplayer).
        bool plantingFoodOnSoil = _selection is BlockHit cropHit && (selected.Item == Items.Carrot || selected.Item == Items.Potato)
            && Blocks.Soil(world.GetBlock(cropHit.Cell.X, cropHit.Cell.Y, cropHit.Cell.Z));
        if (!plantingFoodOnSoil && !selected.IsEmpty && !player.Creative
            && (selected.Item == Items.RottenFlesh || (Items.Get(selected.Item).FoodHealing > 0 && player.HealthValue < Player.MaximumHealth)))
        {
            _client.SendEatItem(slot);
            return;
        }

        // 7b. Wearable armor right-click quick-equip.
        if (!selected.IsEmpty && Items.Get(selected.Item).Armor is >= ArmorSlot.Helmet and <= ArmorSlot.Boots)
        {
            _client.SendInventoryAction(new(InventoryActionKind.EquipSelected, Slot: slot));
            _session.Sounds.Local(SoundKind.Equip);
            return;
        }

        // 8. Empty bucket fluid scoop raycast.
        if (!held && selected.Item == Items.Bucket)
        {
            BlockHit? fluidHit = BlockRaycaster.Cast(world, camera.Position, camera.Forward, includeFluids: true);
            if (fluidHit is BlockHit fh && world.GetBlock(fh.Cell.X, fh.Cell.Y, fh.Cell.Z) is BlockType fluidBlock and (BlockType.WaterSource or BlockType.LavaSource))
            {
                _client.SendBlockPlace(fh.Cell, fh.Normal.X != 0 || fh.Normal.Y != 0 || fh.Normal.Z != 0 ? fh.Normal : new Point3(0, 1, 0), camera.Yaw, slot, selected.Item);
                _session.Swing.Trigger();
                _session.Sounds.At(fluidBlock == BlockType.LavaSource ? SoundKind.LavaScoop : SoundKind.Scoop, world.Center(fh.Cell));
                return;
            }
        }

        // 9. Block placement / tools (torch, door, bed, hoe, seeds, bucket pour, flint & steel, sign, full blocks).
        if (!held && _selection is BlockHit placeHit && placeHit.HasPlacementFace && !selected.IsEmpty)
        {
            if (Items.TryGetBlock(selected.Item, out BlockType placeBlock) && WoodContent.IsSign(placeBlock))
                _pendingSignEditCell = BlockPlacement.PlacementCell(world, placeHit);
            bool upperHalf = placeHit.Position is Vector3 hp && hp.Y - MathF.Floor(hp.Y) > 0.5f;
            _client.SendBlockPlace(placeHit.Cell, placeHit.Normal, camera.Yaw, slot, selected.Item, upperHalf);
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
        ResetSessionTransientState();
        _session = null;
        _notice = null;
        if (message != null)
        {
            SetState(GameState.Multiplayer);
            _menu.Message(message, error: !message.StartsWith("DISCONNECTED", StringComparison.OrdinalIgnoreCase), seconds: 6);
        }
    }
}
