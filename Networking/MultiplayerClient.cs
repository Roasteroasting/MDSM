using System;
using System.Collections.Generic;
using System.Net;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Networking;

// Owner-thread client session for connecting to a MultiplayerHost over LAN or IP:port.
public sealed class MultiplayerClient : IDisposable
{
    public const double InputSendInterval = 0.05; // 20 Hz

    private readonly NetworkClient _client;
    private readonly Dictionary<uint, RemotePlayerVisual> _remoteByPeer = new();
    private readonly List<RemotePlayerVisual> _visuals = new();
    private Guid _playerId;
    private string _playerName = "PLAYER";
    private uint _inputSequence;
    private double _inputElapsed;
    private bool _disposed;

    public bool IsRunning => _client.IsRunning;
    public bool IsConnected => _client.ConnectedCount > 0;
    public uint LocalPeerId { get; private set; }
    public WorldSnapshotPacket? WorldSnapshot { get; private set; }
    public WorldClockPacket? LatestClock { get; private set; }
    public PlayerCorrectionPacket? PendingCorrection { get; private set; }
    public string DisconnectedReason { get; private set; }
    public IReadOnlyList<RemotePlayerVisual> RemoteVisuals => _visuals;

    public MultiplayerClient(NetworkOptions options = null)
    {
        _client = new NetworkClient(options ?? new NetworkOptions { Port = 0 });
    }

    public void Connect(IPEndPoint endpoint, Guid playerId, string playerName)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (playerId == Guid.Empty) throw new ArgumentException("PlayerId cannot be empty.", nameof(playerId));
        _playerId = playerId;
        _playerName = GameSettings.SanitizePlayerName(playerName);
        DisconnectedReason = null;
        WorldSnapshot = null;
        LatestClock = null;
        PendingCorrection = null;
        _remoteByPeer.Clear();
        _visuals.Clear();
        if (!_client.IsRunning) _client.Start();
        _client.Connect(endpoint);
    }

    public PlayerCorrectionPacket? TakeCorrection()
    {
        var value = PendingCorrection;
        PendingCorrection = null;
        return value;
    }

    public void Update(Player localPlayer, Camera camera, Inventory localInventory, World localWorld,
        bool walking, float walkPhase, bool swinging, double elapsedSeconds)
    {
        if (_disposed || !IsRunning) return;
        _client.Pump();
        for (int budget = 64; budget > 0 && _client.TryDequeue(out var e); budget--)
            HandleEvent(localWorld, e);

        foreach (var visual in _visuals) visual.Interpolate(elapsedSeconds);

        if (IsConnected && WorldSnapshot.HasValue && localPlayer != null && camera != null)
        {
            if (double.IsFinite(elapsedSeconds) && elapsedSeconds > 0) _inputElapsed += elapsedSeconds;
            if (_inputElapsed >= InputSendInterval)
            {
                _inputElapsed = 0;
                var flags = (localPlayer.Crouching ? PlayerPoseFlags.Crouching : PlayerPoseFlags.None)
                    | (walking ? PlayerPoseFlags.Walking : PlayerPoseFlags.None)
                    | (swinging ? PlayerPoseFlags.Swinging : PlayerPoseFlags.None)
                    | (localPlayer.Flying ? PlayerPoseFlags.Flying : PlayerPoseFlags.None);
                string held = localInventory != null && !localInventory.Selected.IsEmpty
                    ? RuntimeContent.Key(localInventory.Selected.Item).Value : "";
                var packet = new PlayerInputPacket(++_inputSequence, localPlayer.AbsolutePosition,
                    camera.Yaw, camera.Pitch, walkPhase, flags, held);
                _client.Send(LocalPeerId, MessageType.PlayerInput, MultiplayerCodec.EncodePlayerInput(packet));
            }
        }
    }

    private void HandleEvent(World localWorld, NetworkEvent e)
    {
        switch (e.Kind)
        {
            case NetworkEventKind.Connected:
                LocalPeerId = e.ConnectionId;
                _client.Send(LocalPeerId, MessageType.InteractionRequest,
                    MultiplayerCodec.EncodeJoin(new PlayerJoinPacket(_playerId, _playerName)));
                break;
            case NetworkEventKind.Disconnected:
            case NetworkEventKind.Overflow:
                DisconnectedReason = string.IsNullOrEmpty(e.Detail) ? "Disconnected from server." : e.Detail;
                LocalPeerId = 0;
                _remoteByPeer.Clear();
                _visuals.Clear();
                break;
            case NetworkEventKind.Message:
                HandleMessage(localWorld, e.Packet);
                break;
        }
    }

    private void HandleMessage(World localWorld, NetworkPacket packet)
    {
        ReadOnlySpan<byte> span = packet.Payload.Span;
        switch (packet.Type)
        {
            case MessageType.WorldState:
                if (span.Length == 0) return;
                switch ((WorldStateKind)span[0])
                {
                    case WorldStateKind.Snapshot:
                        if (MultiplayerCodec.TryDecodeWorldSnapshot(span, out var snap))
                        {
                            WorldSnapshot = snap;
                            ApplyClock(localWorld, snap.TimeOfDay, snap.WeatherActive, snap.WeatherX, snap.WeatherZ, snap.WeatherRadius, snap.GameMode, snap.Difficulty);
                        }
                        break;
                    case WorldStateKind.ClockAndWeather:
                        if (MultiplayerCodec.TryDecodeWorldClock(span, out var clock))
                        {
                            LatestClock = clock;
                            ApplyClock(localWorld, clock.TimeOfDay, clock.WeatherActive, clock.WeatherX, clock.WeatherZ, clock.WeatherRadius, clock.GameMode, clock.Difficulty);
                        }
                        break;
                    case WorldStateKind.PlayerCorrection:
                        if (MultiplayerCodec.TryDecodePlayerCorrection(span, out var correction))
                            PendingCorrection = correction;
                        break;
                }
                break;

            case MessageType.EntityLifecycle:
                if (!MultiplayerCodec.TryDecodeEntityLifecycle(span, out var life)) return;
                if (life.Kind == EntityLifecycleKind.PlayerJoined && life.PeerId != LocalPeerId)
                {
                    if (_remoteByPeer.TryGetValue(life.PeerId, out var existing))
                    {
                        existing.Name = life.Name;
                        existing.ApplyState(life.Position, life.Yaw, life.Pitch, 0, PlayerPoseFlags.None, default, snap: true);
                    }
                    else
                    {
                        var visual = new RemotePlayerVisual(life.PeerId, life.PlayerId, life.Name, life.Position, life.Yaw, life.Pitch);
                        _remoteByPeer[life.PeerId] = visual;
                        _visuals.Add(visual);
                    }
                }
                else if (life.Kind == EntityLifecycleKind.PlayerLeft)
                {
                    if (_remoteByPeer.Remove(life.PeerId, out var removed))
                        _visuals.Remove(removed);
                }
                break;

            case MessageType.EntityState:
                if (!MultiplayerCodec.TryDecodeEntityState(span, out var state) || state.PeerId == LocalPeerId) return;
                if (!_remoteByPeer.TryGetValue(state.PeerId, out var target)) return;
                if (state.Tick <= target.LastTick && target.LastTick != 0) return;
                target.LastTick = state.Tick;
                ItemId held = !string.IsNullOrEmpty(state.HeldItemKey) && RuntimeContent.TryItem(new ContentKey(state.HeldItemKey), out var item) ? item : default;
                target.ApplyState(state.Position, state.Yaw, state.Pitch, state.WalkPhase, state.Flags, held);
                break;
        }
    }

    private static void ApplyClock(World world, double timeOfDay, bool weatherActive, double weatherX, double weatherZ, float weatherRadius, GameMode mode, Difficulty difficulty)
    {
        if (world == null) return;
        world.Time.Restore(timeOfDay);
        world.SavedGameMode = mode;
        world.SavedDifficulty = difficulty;
        var current = world.Weather.Capture();
        double remaining = weatherActive ? Math.Max(current.Remaining, 30.0) : 0;
        float lx = world.IsInfinite ? (float)(weatherX - world.OriginX) : (float)weatherX;
        float lz = world.IsInfinite ? (float)(weatherZ - world.OriginZ) : (float)weatherZ;
        world.Weather.Restore(current with { Remaining = remaining, X = lx, Z = lz, Radius = weatherRadius });
        if (world.IsInfinite) world.Weather.RestoreCenter(new WorldPosition(weatherX, 0, weatherZ));
    }

    public void Disconnect()
    {
        if (_disposed) return;
        if (LocalPeerId != 0 && IsConnected) _client.Disconnect(LocalPeerId);
        _client.Stop();
        LocalPeerId = 0;
        _remoteByPeer.Clear();
        _visuals.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        Disconnect();
        _client.Dispose();
        _disposed = true;
    }
}
