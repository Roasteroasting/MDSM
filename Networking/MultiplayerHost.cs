using System;
using System.Collections.Generic;
using System.Net;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Networking;

// Visual state shared by both host and client renderers for displaying other players.
public sealed class RemotePlayerVisual
{
    public uint PeerId { get; }
    public Guid PlayerId { get; }
    public string Name { get; set; }
    public WorldPosition Position { get; set; }
    public WorldPosition TargetPosition { get; set; }
    public float Yaw { get; set; }
    public float TargetYaw { get; set; }
    public float Pitch { get; set; }
    public float TargetPitch { get; set; }
    public float WalkPhase { get; set; }
    public PlayerPoseFlags Flags { get; set; }
    public ItemId HeldItem { get; set; }
    public uint LastTick { get; set; }

    public RemotePlayerVisual(uint peerId, Guid playerId, string name, WorldPosition position, float yaw, float pitch)
    {
        PeerId = peerId;
        PlayerId = playerId;
        Name = GameSettings.SanitizePlayerName(name);
        Position = TargetPosition = position;
        Yaw = TargetYaw = yaw;
        Pitch = TargetPitch = pitch;
    }

    public void ApplyState(WorldPosition position, float yaw, float pitch, float walkPhase, PlayerPoseFlags flags, ItemId heldItem, bool snap = false)
    {
        TargetPosition = position;
        TargetYaw = yaw;
        TargetPitch = pitch;
        WalkPhase = walkPhase;
        Flags = flags;
        HeldItem = heldItem;
        if (snap || DistanceSquared(Position, position) > 64.0)
        {
            Position = position;
            Yaw = yaw;
            Pitch = pitch;
        }
    }

    public void Interpolate(double elapsedSeconds)
    {
        if (!double.IsFinite(elapsedSeconds) || elapsedSeconds <= 0) return;
        double t = 1.0 - Math.Exp(-18.0 * Math.Min(elapsedSeconds, 0.25));
        Position = new(
            Position.X + (TargetPosition.X - Position.X) * t,
            Position.Y + (TargetPosition.Y - Position.Y) * t,
            Position.Z + (TargetPosition.Z - Position.Z) * t);
        float dyaw = WrapAngle(TargetYaw - Yaw);
        Yaw = WrapAngle(Yaw + dyaw * (float)t);
        Pitch += (TargetPitch - Pitch) * (float)t;
    }

    private static double DistanceSquared(WorldPosition a, WorldPosition b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }

    private static float WrapAngle(float angle)
    {
        while (angle > MathF.PI) angle -= MathF.Tau;
        while (angle < -MathF.PI) angle += MathF.Tau;
        return angle;
    }
}

public sealed class RemotePlayerSession
{
    public uint ConnectionId { get; }
    public Guid PlayerId { get; internal set; }
    public string Name { get; internal set; } = "PLAYER";
    public bool Joined { get; internal set; }
    public Player Player { get; internal set; }
    public Inventory Inventory { get; } = Inventory.CreateNewWorld();
    public InventoryInteraction InventoryInteraction { get; }
    public CraftingGrid Crafting { get; internal set; } = new(2);
    public Point3? ContainerCell { get; internal set; }
    public MiningController Mining { get; } = new();
    public CombatController Combat { get; } = new();
    public BowController Bow { get; } = new();
    public float Yaw { get; internal set; }
    public float Pitch { get; internal set; }
    public float WalkPhase { get; internal set; }
    public PlayerPoseFlags Flags { get; internal set; }
    public string HeldItemKey { get; internal set; } = "";
    public uint LastInputSequence { get; internal set; }
    public RemotePlayerVisual Visual { get; internal set; }
    public ChunkAddress ChunkCenter => Player == null ? new(0, 0) : ChunkAddress.At((long)Math.Floor(Player.AbsolutePosition.X), (long)Math.Floor(Player.AbsolutePosition.Z));

    internal RemotePlayerSession(uint connectionId)
    {
        ConnectionId = connectionId;
        InventoryInteraction = new InventoryInteraction(Inventory);
    }
}

// Authoritative listen-server host session. Runs on the Game1 owner thread alongside an active Infinite GameSession.
public sealed class MultiplayerHost : IDisposable
{
    public const double StateBroadcastInterval = 0.05; // 20 Hz
    public const double ClockBroadcastInterval = 1.0;  // 1 Hz
    public const double MaximumMoveDistancePerPacket = 24.0;

    private readonly ListenServer _server;
    private readonly RemotePlayerStore _store;
    private readonly Dictionary<uint, RemotePlayerSession> _peers = new();
    private readonly List<RemotePlayerVisual> _visuals = new();
    private double _stateElapsed, _clockElapsed;
    private uint _broadcastTick;
    private GameMode _lastMode;
    private Difficulty _lastDifficulty;
    private bool _lastWeather;
    private bool _disposed;

    public bool IsRunning => _server.IsRunning;
    public int LocalPort => _server.LocalPort;
    public int PlayerCount => _visuals.Count; // Connected remote players (excluding host)
    public IReadOnlyList<RemotePlayerVisual> RemoteVisuals => _visuals;
    public IReadOnlyDictionary<uint, RemotePlayerSession> Peers => _peers;

    public MultiplayerHost(NetworkOptions options, RemotePlayerStore store = null)
    {
        _server = new ListenServer(options);
        _store = store;
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _server.Start();
    }

    public void FillChunkCenters(ChunkAddress hostCenter, List<ChunkAddress> output)
    {
        output.Clear();
        output.Add(hostCenter);
        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || peer.Player == null) continue;
            var center = peer.ChunkCenter;
            if (!output.Contains(center)) output.Add(center);
        }
    }

    public void Update(GameSession session, Guid hostPlayerId, string hostName, bool hostWalking, float hostWalkPhase, bool hostSwinging, double elapsedSeconds)
    {
        if (_disposed || !IsRunning) return;
        _server.Pump();
        for (int budget = 64; budget > 0 && _server.TryDequeue(out var e); budget--)
            HandleEvent(session, hostPlayerId, hostName, e);

        foreach (var visual in _visuals) visual.Interpolate(elapsedSeconds);

        if (double.IsFinite(elapsedSeconds) && elapsedSeconds > 0)
        {
            _stateElapsed += elapsedSeconds;
            _clockElapsed += elapsedSeconds;
        }

        if (_stateElapsed >= StateBroadcastInterval)
        {
            _stateElapsed = 0;
            BroadcastStates(session, hostWalking, hostWalkPhase, hostSwinging);
        }

        bool clockDirty = session.Player.Settings.GameMode != _lastMode
            || session.Player.Settings.Difficulty != _lastDifficulty
            || session.World.Weather.Active != _lastWeather;
        if (_clockElapsed >= ClockBroadcastInterval || clockDirty)
        {
            _clockElapsed = 0;
            _lastMode = session.Player.Settings.GameMode;
            _lastDifficulty = session.Player.Settings.Difficulty;
            _lastWeather = session.World.Weather.Active;
            BroadcastClock(session);
        }
    }

    private void HandleEvent(GameSession session, Guid hostPlayerId, string hostName, NetworkEvent e)
    {
        switch (e.Kind)
        {
            case NetworkEventKind.Connected:
                _peers[e.ConnectionId] = new RemotePlayerSession(e.ConnectionId);
                break;
            case NetworkEventKind.Disconnected:
                if (_peers.Remove(e.ConnectionId, out var leaving))
                {
                    if (leaving.Joined)
                    {
                        SavePeer(leaving);
                        RemoveVisual(leaving.ConnectionId);
                        BroadcastLifecycle(new EntityLifecyclePacket(EntityLifecycleKind.PlayerLeft, leaving.ConnectionId, Guid.Empty, "", default, 0, 0), exceptPeer: leaving.ConnectionId);
                    }
                }
                break;
            case NetworkEventKind.Message:
                if (_peers.TryGetValue(e.ConnectionId, out var peer))
                    HandleMessage(session, hostPlayerId, hostName, peer, e.Packet);
                break;
            case NetworkEventKind.Overflow:
                SaveAll();
                _peers.Clear();
                _visuals.Clear();
                break;
        }
    }

    private void HandleMessage(GameSession session, Guid hostPlayerId, string hostName, RemotePlayerSession peer, NetworkPacket packet)
    {
        if (packet.Type == MessageType.InteractionRequest)
        {
            if (!peer.Joined && MultiplayerCodec.TryDecodeJoin(packet.Payload.Span, out var join))
                AdmitPeer(session, hostPlayerId, hostName, peer, join);
            else if (peer.Joined && packet.Payload.Length > 0 && packet.Payload.Span[0] == (byte)InteractionKind.PlayerJoin)
                _server.Disconnect(peer.ConnectionId);
            return;
        }

        if (packet.Type == MessageType.PlayerInput)
        {
            if (!peer.Joined || !MultiplayerCodec.TryDecodePlayerInput(packet.Payload.Span, out var input)) return;
            if (input.Sequence <= peer.LastInputSequence && peer.LastInputSequence != 0) return;
            peer.LastInputSequence = input.Sequence;

            WorldPosition current = peer.Player.AbsolutePosition;
            double dx = input.Position.X - current.X, dy = input.Position.Y - current.Y, dz = input.Position.Z - current.Z;
            if (dx * dx + dy * dy + dz * dz > MaximumMoveDistancePerPacket * MaximumMoveDistancePerPacket)
            {
                SendCorrection(peer);
                return;
            }
            peer.Player.SetAbsolute(input.Position);
            peer.Yaw = input.Yaw;
            peer.Pitch = input.Pitch;
            peer.WalkPhase = input.WalkPhase;
            peer.Flags = input.Flags;
            peer.HeldItemKey = input.HeldItemKey;
            ItemId held = !string.IsNullOrEmpty(input.HeldItemKey) && RuntimeContent.TryItem(new ContentKey(input.HeldItemKey), out var item) ? item : default;
            peer.Visual?.ApplyState(input.Position, input.Yaw, input.Pitch, input.WalkPhase, input.Flags, held);
        }
    }

    private void AdmitPeer(GameSession session, Guid hostPlayerId, string hostName, RemotePlayerSession peer, PlayerJoinPacket join)
    {
        if (join.PlayerId == Guid.Empty || join.PlayerId == hostPlayerId)
        {
            _server.Disconnect(peer.ConnectionId);
            return;
        }
        foreach (var existing in _peers.Values)
            if (existing.Joined && existing.PlayerId == join.PlayerId)
            {
                _server.Disconnect(peer.ConnectionId);
                return;
            }

        peer.PlayerId = join.PlayerId;
        peer.Name = GameSettings.SanitizePlayerName(join.Name);

        WorldPosition spawn = session.World.IsInfinite ? session.World.InfiniteSpawn : session.Player.AbsolutePosition;
        float yaw = 0, pitch = 0;
        double health = Player.MaximumHealth;

        RemotePlayerRecord saved = null;
        if (_store != null)
        {
            try { saved = _store.Load(join.PlayerId); }
            catch (Exception) { saved = null; }
        }
        if (saved != null)
        {
            spawn = saved.Position;
            yaw = saved.Yaw;
            pitch = saved.Pitch;
            health = saved.Health;
            RemotePlayerStore.RestoreInventory(peer.Inventory, saved);
        }

        peer.Player = new Player(session.World.LocalPosition(spawn), (int)Math.Ceiling(health), peer.Inventory);
        peer.Player.Bind(session.World);
        peer.Player.SetAbsolute(spawn);
        peer.Player.RestoreFraction(health);
        peer.Player.Settings = session.Player.Settings;
        peer.Yaw = yaw;
        peer.Pitch = pitch;
        peer.Joined = true;
        peer.Visual = new RemotePlayerVisual(peer.ConnectionId, peer.PlayerId, peer.Name, spawn, yaw, pitch);
        _visuals.Add(peer.Visual);

        var weather = session.World.Weather.Capture();
        var weatherCenter = session.World.IsInfinite ? session.World.Weather.Center : new WorldPosition(weather.X, 0, weather.Z);
        var snapshot = new WorldSnapshotPacket(
            session.World.Seed,
            session.World.ChunkLifecycle?.GeneratorVersion ?? BetaDensityGenerator.Version,
            session.Player.Settings.GameMode,
            session.Player.Settings.Difficulty,
            session.World.AllowCheats,
            session.World.Time.Seconds,
            session.World.Weather.Active,
            weatherCenter.X,
            weatherCenter.Z,
            weather.Radius,
            spawn,
            session.Name,
            hostName,
            session.World.ChunkLifecycle?.GeneratorKey.Value ?? WorldGeneratorRegistry.Beta.Value);

        _server.Send(peer.ConnectionId, MessageType.WorldState, MultiplayerCodec.EncodeWorldSnapshot(snapshot));
        SendCorrection(peer);

        // Introduce host (PeerId = 0) and existing remote peers to the joining player.
        var hostJoin = new EntityLifecyclePacket(EntityLifecycleKind.PlayerJoined, 0, hostPlayerId, hostName,
            session.Player.AbsolutePosition, session.Camera.Yaw, session.Camera.Pitch);
        _server.Send(peer.ConnectionId, MessageType.EntityLifecycle, MultiplayerCodec.EncodeEntityLifecycle(hostJoin));

        var peerJoin = new EntityLifecyclePacket(EntityLifecycleKind.PlayerJoined, peer.ConnectionId, peer.PlayerId, peer.Name,
            spawn, yaw, pitch);
        foreach (var other in _peers.Values)
        {
            if (!other.Joined || other.ConnectionId == peer.ConnectionId) continue;
            var otherJoin = new EntityLifecyclePacket(EntityLifecycleKind.PlayerJoined, other.ConnectionId, other.PlayerId, other.Name,
                other.Player.AbsolutePosition, other.Yaw, other.Pitch);
            _server.Send(peer.ConnectionId, MessageType.EntityLifecycle, MultiplayerCodec.EncodeEntityLifecycle(otherJoin));
            _server.Send(other.ConnectionId, MessageType.EntityLifecycle, MultiplayerCodec.EncodeEntityLifecycle(peerJoin));
        }
    }

    private void SendCorrection(RemotePlayerSession peer)
    {
        var correction = new PlayerCorrectionPacket(peer.LastInputSequence, peer.Player.AbsolutePosition, peer.Player.HealthValue, peer.Player.IsDead);
        _server.Send(peer.ConnectionId, MessageType.WorldState, MultiplayerCodec.EncodePlayerCorrection(correction));
    }

    private void BroadcastStates(GameSession session, bool hostWalking, float hostWalkPhase, bool hostSwinging)
    {
        if (_visuals.Count == 0) return;
        uint tick = ++_broadcastTick;
        var hostFlags = (session.Player.Crouching ? PlayerPoseFlags.Crouching : PlayerPoseFlags.None)
            | (hostWalking ? PlayerPoseFlags.Walking : PlayerPoseFlags.None)
            | (hostSwinging ? PlayerPoseFlags.Swinging : PlayerPoseFlags.None)
            | (session.Player.Flying ? PlayerPoseFlags.Flying : PlayerPoseFlags.None);
        string hostHeld = session.Inventory.Selected.IsEmpty ? "" : RuntimeContent.Key(session.Inventory.Selected.Item).Value;
        byte[] hostBytes = MultiplayerCodec.EncodeEntityState(new EntityStatePacket(
            tick, 0, session.Player.AbsolutePosition, session.Camera.Yaw, session.Camera.Pitch, hostWalkPhase, hostFlags, hostHeld));

        foreach (var recipient in _peers.Values)
        {
            if (!recipient.Joined) continue;
            _server.Send(recipient.ConnectionId, MessageType.EntityState, hostBytes);
        }

        foreach (var source in _peers.Values)
        {
            if (!source.Joined || source.Player == null) continue;
            byte[] sourceBytes = MultiplayerCodec.EncodeEntityState(new EntityStatePacket(
                tick, source.ConnectionId, source.Player.AbsolutePosition, source.Yaw, source.Pitch, source.WalkPhase, source.Flags, source.HeldItemKey));
            foreach (var recipient in _peers.Values)
            {
                if (!recipient.Joined || recipient.ConnectionId == source.ConnectionId) continue;
                _server.Send(recipient.ConnectionId, MessageType.EntityState, sourceBytes);
            }
        }
    }

    private void BroadcastClock(GameSession session)
    {
        if (_visuals.Count == 0) return;
        var weather = session.World.Weather.Capture();
        var center = session.World.IsInfinite ? session.World.Weather.Center : new WorldPosition(weather.X, 0, weather.Z);
        byte[] bytes = MultiplayerCodec.EncodeWorldClock(new WorldClockPacket(
            session.World.Time.Seconds, session.World.Weather.Active, center.X, center.Z, weather.Radius,
            session.Player.Settings.GameMode, session.Player.Settings.Difficulty));
        foreach (var peer in _peers.Values)
            if (peer.Joined) _server.Send(peer.ConnectionId, MessageType.WorldState, bytes);
    }

    private void BroadcastLifecycle(EntityLifecyclePacket packet, uint exceptPeer = uint.MaxValue)
    {
        byte[] bytes = MultiplayerCodec.EncodeEntityLifecycle(packet);
        foreach (var peer in _peers.Values)
            if (peer.Joined && peer.ConnectionId != exceptPeer)
                _server.Send(peer.ConnectionId, MessageType.EntityLifecycle, bytes);
    }

    private void RemoveVisual(uint connectionId)
    {
        for (int i = _visuals.Count - 1; i >= 0; i--)
            if (_visuals[i].PeerId == connectionId) { _visuals.RemoveAt(i); break; }
    }

    private void SavePeer(RemotePlayerSession peer)
    {
        if (_store == null || !peer.Joined || peer.Player == null) return;
        try { _store.Save(RemotePlayerStore.Capture(peer.PlayerId, peer.Name, peer.Player, peer.Inventory, peer.Yaw, peer.Pitch)); }
        catch (Exception) { }
    }

    public void SaveAll()
    {
        foreach (var peer in _peers.Values) SavePeer(peer);
    }

    public void Stop()
    {
        if (_disposed) return;
        SaveAll();
        _peers.Clear();
        _visuals.Clear();
        _server.Stop();
    }

    public void Dispose()
    {
        if (_disposed) return;
        Stop();
        _server.Dispose();
        _disposed = true;
    }
}
