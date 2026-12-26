using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Persistence;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Networking;

// Authoritative listen-server host session. Runs on the Game1 owner thread alongside an active Infinite GameSession.
public sealed partial class MultiplayerHost : IDisposable
{
    public const double StateBroadcastInterval = 0.05; // 20 Hz
    public const double ClockBroadcastInterval = 1.0;  // 1 Hz
    public const double MaximumMoveDistancePerPacket = 24.0;
    public const int MaximumSubscribedChunks = 512;
    public const int MaximumSubscribeDistanceChunks = 24;
    public const int MaximumSlicesPerPeerPerUpdate = 32;
    public const int MaximumWorldStatePerPeerPerUpdate = 64;
    public const float MaximumInteractReach = 6.5f;
    public const double EntityInterestRadius = 64.0;
    public const double EntityDespawnRadius = 72.0;
    public const double ContainerRefreshInterval = 0.15;

    private readonly ListenServer _server;
    private readonly RemotePlayerStore _store;
    private readonly int _maxClients;
    private LanDiscoveryResponder _discoveryResponder;
    private string _discoveryWorldName = "MDSM World";
    private string _discoveryHostName = "HOST";
    private byte _hostColor;
    private GameMode _discoveryGameMode = GameMode.Survival;
    public bool LanDiscoveryEnabled { get; set; } = true;
    public int MaxPlayers => _maxClients + 1;
    private readonly Dictionary<uint, RemotePlayerSession> _peers = new();
    private readonly List<RemotePlayerVisual> _visuals = new();
    private readonly HashSet<Point3> _dirtyBlocks = new();
    private readonly Dictionary<ChunkAddress, List<(ushort LocalIndex, RegisteredBlockState State)>> _dirtyByChunk = new();
    private readonly List<ChunkAddress> _chunkOrderScratch = new();
    private readonly List<(uint PeerId, ChunkAddress Address, Task<List<byte[]>> Task)> _chunkJobs = new();
    private readonly Queue<string> _notices = new();
    private readonly Queue<(string Sender, string Text)> _chatInbox = new();
    private readonly WorldCommands _remoteCommands = new();
    private readonly List<Point3> _towerLampsScratch = new();
    private readonly Random _dropRandom = new(173);
    private readonly HashSet<uint> _liveEntityScratch = new();
    private readonly List<uint> _removeEntityScratch = new();
    private readonly List<RemoteBoatSnapshot> _boatSnapshotScratch = new(22);
    private readonly List<RemoteTntSnapshot> _tntSnapshotScratch = new(24);
    private GameSession _attachedSession;
    private World _attachedWorld;
    private int _lastTowerSourcesVersion = -1;
    private double _sleepElapsed;
    private double _containerRefreshElapsed;
    private double _stateElapsed, _clockElapsed;
    private uint _broadcastTick, _nextTransferId;
    private uint _nextEntityId = MultiplayerCodec.WorldEntityIdStart;
    private Difficulty _lastDifficulty;
    private bool _lastWeather;
    private Season _lastSeason;
    private bool _disposed;

    public bool PvpEnabled { get; set; } = true;
    public bool IsRunning => _server.IsRunning;
    public int LocalPort => _server.LocalPort;
    public int PlayerCount => _visuals.Count;
    public IReadOnlyList<RemotePlayerVisual> RemoteVisuals => _visuals;
    public IReadOnlyDictionary<uint, RemotePlayerSession> Peers => _peers;
    public bool TryDequeueNotice(out string notice) => _notices.TryDequeue(out notice);
    public bool TryDequeueChat(out string sender, out string text)
    {
        if (_chatInbox.TryDequeue(out var msg)) { sender = msg.Sender; text = msg.Text; return true; }
        sender = text = null; return false;
    }

    public MultiplayerHost(NetworkOptions options, RemotePlayerStore store = null)
    {
        _server = new ListenServer(options);
        _maxClients = options.MaximumClients;
        _store = store;
        _server.UnconnectedHandler = HandleUnconnected;
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _server.Start();
        if (LanDiscoveryEnabled && _server.LocalPort != LanDiscovery.DiscoveryPort)
        {
            _discoveryResponder = new LanDiscoveryResponder(HandleUnconnected);
            _discoveryResponder.TryStart(LanDiscovery.DiscoveryPort);
        }
    }

    private byte[] HandleUnconnected(ReadOnlyMemory<byte> datagram)
    {
        if (!LanDiscoveryEnabled || !IsRunning) return null;
        if (!LanDiscovery.TryDecodeQuery(datagram.Span, out var query)) return null;
        byte players = (byte)Math.Clamp(PlayerCount + 1, 1, 255);
        byte max = (byte)Math.Clamp(_maxClients + 1, 2, 255);
        return LanDiscovery.EncodeReply(new DiscoveryReplyPacket(query.Nonce, (ushort)LocalPort, players, max,
            _discoveryGameMode, _discoveryWorldName, _discoveryHostName));
    }

    public void SendHostChat(string hostName, string text)
    {
        string clean = MultiplayerCodec.TruncateUtf8((text ?? "").Trim(), 120).Trim();
        if (clean.Length == 0) return;
        string sender = GameSettings.SanitizePlayerName(hostName);
        BroadcastChat(sender, clean);
    }

    public void FillRemotePlayers(List<Player> players)
    {
        players.Clear();
        foreach (var peer in _peers.Values)
            if (peer.Joined && peer.Player != null) players.Add(peer.Player);
    }

    public void FillRemotePassivePlayers(List<(uint PeerId, WorldPosition Position, MDSM.Inventories.ItemId HeldItem)> list)
    {
        list.Clear();
        foreach (var peer in _peers.Values)
            if (peer.Joined && peer.Player != null && !peer.Player.IsDead)
                list.Add((peer.ConnectionId, peer.Player.AbsolutePosition, peer.Inventory.Selected.Item));
    }

    public void Update(GameSession session, Guid hostPlayerId, string hostName, bool hostWalking, float hostWalkPhase, bool hostSwinging, double elapsedSeconds, byte hostColor = 0)
    {
        if (_disposed || !IsRunning) return;
        byte clampedColor = PlayerColors.Clamp(hostColor);
        bool hostColorChanged = clampedColor != _hostColor;
        _hostColor = clampedColor;
        if (hostColorChanged && _visuals.Count > 0)
        {
            var hostUpdate = new EntityLifecyclePacket(EntityLifecycleKind.PlayerJoined, 0, hostPlayerId, hostName,
                session.Player.AbsolutePosition, session.Camera.Yaw, session.Camera.Pitch, _hostColor);
            BroadcastLifecycle(hostUpdate);
        }
        _discoveryWorldName = session.Name ?? "MDSM World";
        _discoveryHostName = hostName ?? "HOST";
        _discoveryGameMode = session.Player.Settings.GameMode;
        AttachWorld(session.World);
        AttachSession(session);
        _server.Pump();
        _discoveryResponder?.Pump();
        for (int budget = 256; budget > 0 && _server.TryDequeue(out var e); budget--)
            HandleEvent(session, hostPlayerId, hostName, e);

        foreach (var visual in _visuals) visual.Interpolate(elapsedSeconds);
        UpdateRemoteSurvival(session, elapsedSeconds);
        UpdateMultiplayerSleep(session, elapsedSeconds);
        FlushPeerSyncs(session, elapsedSeconds);
        FlushDirtyBlocks(session.World);
        PumpChunkTransfers(session.World);

        if (double.IsFinite(elapsedSeconds) && elapsedSeconds > 0)
        {
            _stateElapsed += elapsedSeconds;
            _clockElapsed += elapsedSeconds;
        }

        if (_visuals.Count > 0 && session.World.Lighting.TowerSourcesVersion != _lastTowerSourcesVersion)
        {
            _lastTowerSourcesVersion = session.World.Lighting.TowerSourcesVersion;
            BroadcastTowerLights(session.World);
        }

        if (_stateElapsed >= StateBroadcastInterval)
        {
            _stateElapsed = 0;
            BroadcastStates(session, hostWalking, hostWalkPhase, hostSwinging);
            ReplicateWorldEntities(session);
            BroadcastBoats(session);
            BroadcastTnt(session);
        }

        bool clockDirty = session.Player.Settings.Difficulty != _lastDifficulty
            || session.World.Weather.Active != _lastWeather
            || session.World.Seasons.Current != _lastSeason;
        if (_clockElapsed >= ClockBroadcastInterval || clockDirty)
        {
            _clockElapsed = 0;
            _lastDifficulty = session.Player.Settings.Difficulty;
            _lastWeather = session.World.Weather.Active;
            _lastSeason = session.World.Seasons.Current;
            BroadcastClock(session);
        }
        else
        {
            foreach (var peer in _peers.Values)
            {
                if (peer.Joined && peer.ClockDirty)
                {
                    peer.ClockDirty = false;
                    SendClockToPeer(session, peer);
                }
            }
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
                        session.Boats.DismountRemote(leaving.ConnectionId, leaving.Player);
                        ReturnPeerInterfaceItems(session, leaving);
                        SavePeer(leaving);
                        RemoveVisual(leaving.ConnectionId);
                        _notices.Enqueue($"{leaving.Name.ToUpperInvariant()} LEFT THE GAME");
                        BroadcastLifecycle(new EntityLifecyclePacket(EntityLifecycleKind.PlayerLeft, leaving.ConnectionId, Guid.Empty, "", default, 0, 0), exceptPeer: leaving.ConnectionId);
                    }
                }
                break;
            case NetworkEventKind.Message:
                if (_peers.TryGetValue(e.ConnectionId, out var peer))
                    HandleMessage(session, hostPlayerId, hostName, peer, e.Packet);
                break;
            case NetworkEventKind.Overflow:
                CleanupAllPeers(session);
                SaveAll();
                AttachSession(null);
                AttachWorld(null);
                _discoveryResponder?.Dispose();
                _discoveryResponder = null;
                _dirtyBlocks.Clear();
                _chunkJobs.Clear();
                _lastTowerSourcesVersion = -1;
                _peers.Clear();
                _visuals.Clear();
                break;
        }
    }

    private void AttachSession(GameSession session)
    {
        if (ReferenceEquals(_attachedSession, session)) return;
        if (_attachedSession != null) _attachedSession.Boats.OnRemoteBoatBroken = null;
        _attachedSession = session;
        if (_attachedSession != null) _attachedSession.Boats.OnRemoteBoatBroken = OnRemoteBoatBroken;
    }

    private void AttachWorld(World world)
    {
        if (ReferenceEquals(_attachedWorld, world)) return;
        if (_attachedWorld != null)
        {
            _attachedWorld.BlockStateChanged -= OnWorldBlockChanged;
            _attachedWorld.SignChanged -= OnWorldSignChanged;
        }
        _attachedWorld = world;
        if (_attachedWorld != null)
        {
            _attachedWorld.BlockStateChanged += OnWorldBlockChanged;
            _attachedWorld.SignChanged += OnWorldSignChanged;
        }
    }

    private void OnRemoteBoatBroken(uint peerId)
    {
        if (!_peers.TryGetValue(peerId, out var peer) || !peer.Joined || peer.Player == null) return;
        peer.Player.InBoat = false;
        peer.WasInBoat = false;
        peer.BoatMovement = Vector3.Zero;
        peer.BoatCrouch = false;
        if (!peer.Player.IsDead) SendCorrection(peer);
    }

    private void CleanupAllPeers(GameSession session)
    {
        if (session == null) return;
        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || peer.Player == null) continue;
            session.Boats.DismountRemote(peer.ConnectionId, peer.Player);
            ReturnPeerInterfaceItems(session, peer);
        }
    }

    internal bool WearRemoteEquipment(Guid id)
    {
        if (id == Guid.Empty) return false;
        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || peer.Player == null) continue;
            if (peer.Inventory.Wear(id) || peer.InventoryInteraction.Wear(id))
            {
                peer.InventoryDirty = true;
                return true;
            }
            for (int i = 0; i < peer.Crafting.SlotCount; i++)
                if (peer.Crafting[i].InstanceId == id)
                {
                    peer.Crafting.SetSlot(i, peer.Crafting[i].Wear());
                    peer.InventoryDirty = true;
                    return true;
                }
        }
        return false;
    }

    private void EnqueueControl(RemotePlayerSession peer, MessageType type, byte[] data)
    {
        if (peer.PendingControl.Count == 0 && _server.Send(peer.ConnectionId, type, data))
            return;
        if (peer.PendingControl.Count < 512)
            peer.PendingControl.Enqueue((type, data));
    }

    private bool WithinReach(World world, RemotePlayerSession peer, Point3 cell)
    {
        if (peer.Player == null || !world.IsLoaded(cell)) return false;
        WorldPosition abs = peer.Player.AbsolutePosition;
        double eyeY = abs.Y + (peer.Player.Crouching ? Player.CrouchingEyeHeight : Player.StandingEyeHeight);
        double dx = abs.X - (cell.X + 0.5), dy = eyeY - (cell.Y + 0.5), dz = abs.Z - (cell.Z + 0.5);
        return dx * dx + dy * dy + dz * dz <= (double)MaximumInteractReach * MaximumInteractReach;
    }

    private static Vector3 HorizontalForward(float yaw) => new(MathF.Sin(yaw), 0, -MathF.Cos(yaw));

    private void RemoveVisual(uint connectionId)
    {
        for (int i = _visuals.Count - 1; i >= 0; i--)
            if (_visuals[i].PeerId == connectionId) { _visuals.RemoveAt(i); break; }
    }

    internal void SavePeerPublic(RemotePlayerSession peer) => SavePeer(peer);

    private void SavePeer(RemotePlayerSession peer)
    {
        if (_store == null || !peer.Joined || peer.Player == null) return;
        try { _store.Save(RemotePlayerStore.Capture(peer.PlayerId, peer.Name, peer.Player, peer.Inventory, peer.Yaw, peer.Pitch, peer.IsOperator, peer.PlayerSettings.GameMode)); }
        catch (Exception) { }
    }

    public void SaveAll()
    {
        foreach (var peer in _peers.Values) SavePeer(peer);
    }

    public void Stop()
    {
        if (_disposed) return;
        CleanupAllPeers(_attachedSession);
        AttachSession(null);
        AttachWorld(null);
        SaveAll();
        _discoveryResponder?.Dispose();
        _discoveryResponder = null;
        _dirtyBlocks.Clear();
        _chunkJobs.Clear();
        _lastTowerSourcesVersion = -1;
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
