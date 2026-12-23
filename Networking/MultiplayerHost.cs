using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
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
    public byte ColorIndex { get; set; }
    public WorldPosition Position { get; set; }
    public WorldPosition TargetPosition { get; set; }
    public float Yaw { get; set; }
    public float TargetYaw { get; set; }
    public float Pitch { get; set; }
    public float TargetPitch { get; set; }
    public float WalkPhase { get; set; }
    public float AnimTime { get; set; }
    public float BodyYaw { get; set; }
    public float WalkBlend { get; set; }
    public float SwingPhase { get; set; }
    public PlayerPoseFlags Flags { get; set; }
    public ItemId HeldItem { get; set; }
    public uint LastTick { get; set; }

    public RemotePlayerVisual(uint peerId, Guid playerId, string name, WorldPosition position, float yaw, float pitch, byte colorIndex = 0)
    {
        PeerId = peerId;
        PlayerId = playerId;
        Name = GameSettings.SanitizePlayerName(name);
        ColorIndex = PlayerColors.Clamp(colorIndex);
        Position = TargetPosition = position;
        Yaw = TargetYaw = BodyYaw = yaw;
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
            Yaw = BodyYaw = yaw;
            Pitch = pitch;
        }
    }

    public void Interpolate(double elapsedSeconds)
    {
        if (!double.IsFinite(elapsedSeconds) || elapsedSeconds <= 0) return;
        float dt = (float)Math.Min(elapsedSeconds, 0.25);
        AnimTime += dt;
        double t = 1.0 - Math.Exp(-18.0 * dt);
        double yt = 1.0 - Math.Exp(-24.0 * dt);
        double dx = TargetPosition.X - Position.X;
        double dz = TargetPosition.Z - Position.Z;
        Position = new(
            Position.X + dx * t,
            Position.Y + (TargetPosition.Y - Position.Y) * t,
            Position.Z + dz * t);
        float dyaw = WrapAngle(TargetYaw - Yaw);
        Yaw = WrapAngle(Yaw + dyaw * (float)yt);
        Pitch += (TargetPitch - Pitch) * (float)yt;

        bool walking = (Flags & PlayerPoseFlags.Walking) != 0;
        float targetWalk = walking ? 1f : 0f;
        WalkBlend += (targetWalk - WalkBlend) * (1f - MathF.Exp(-10f * dt));

        // Body yaw smoothly follows head yaw when moving, or lags up to +-45 deg while turning in place.
        float headDiff = WrapAngle(Yaw - BodyYaw);
        float bodyRate = walking ? 10f : 4.5f;
        if (MathF.Abs(headDiff) > 0.785f)
            BodyYaw = WrapAngle(Yaw - MathF.Sign(headDiff) * 0.785f);
        else if (walking)
            BodyYaw = WrapAngle(BodyYaw + headDiff * (1f - MathF.Exp(-bodyRate * dt)));

        if ((Flags & PlayerPoseFlags.Swinging) != 0)
            SwingPhase = (SwingPhase + dt * 4.2f) % 1f;
        else if (SwingPhase > 0f)
        {
            SwingPhase += dt * 4.2f;
            if (SwingPhase >= 1f) SwingPhase = 0f;
        }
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
    public byte ColorIndex { get; internal set; }
    public bool Joined { get; internal set; }
    public bool IsOperator { get; internal set; }
    public GameSettings PlayerSettings { get; } = new();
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
    internal readonly HashSet<ChunkAddress> SubscribedChunks = new();
    internal readonly HashSet<ChunkAddress> SentChunks = new();
    internal readonly Queue<(ChunkAddress Address, byte[] Data)> PendingSlices = new();
    internal readonly Queue<(ChunkAddress? Chunk, byte[] Data)> PendingWorldState = new();
    internal readonly Queue<(MessageType Type, byte[] Data)> PendingControl = new();
    internal bool InventoryDirty;
    internal bool ForceHotbarSync;
    internal bool VitalsDirty;
    internal bool ClockDirty;
    internal bool ContainerDirty;
    internal bool PendingContainerOpen;
    internal float AttackCooldown;
    internal readonly FallTracker Fall = new();
    internal bool WasGrounded = true;
    internal double CactusSeconds;
    internal bool TouchingCactus;
    internal double LavaSeconds;
    internal double LastKnownHealth = Player.MaximumHealth;
    internal double LastSyncedBreath = BreathMeter.Capacity;
    internal double LastSyncedBurning;
    internal bool Sleeping;
    internal Point3 BedCell;
    internal Vector3 BoatMovement;
    internal bool BoatCrouch;
    internal double LastBoatSteerAge;
    internal bool WasInBoat;
    internal bool HadBoats;
    internal bool HadTnt;
    internal double TeleportGraceSeconds;
    internal WorldPosition TeleportTarget;
    internal double KnockbackHoldSeconds;
    internal readonly HashSet<uint> TrackedEntities = new();
    internal readonly Dictionary<uint, WorldEntitySnapshot> SentEntities = new();
    public ChunkAddress ChunkCenter => Player == null ? new(0, 0) : ChunkAddress.At((long)Math.Floor(Player.AbsolutePosition.X), (long)Math.Floor(Player.AbsolutePosition.Z));

    internal RemotePlayerSession(uint connectionId)
    {
        ConnectionId = connectionId;
        InventoryInteraction = new InventoryInteraction(Inventory);
    }
}

// Authoritative listen-server host session. Runs on the Game1 owner thread alongside an active Infinite GameSession.
public sealed partial class MultiplayerHost : IDisposable
{
    public const double StateBroadcastInterval = 0.05; // 20 Hz
    public const double ClockBroadcastInterval = 1.0;  // 1 Hz
    public const double MaximumMoveDistancePerPacket = 24.0;
    public const int MaximumSubscribedChunks = 512;
    public const int MaximumSlicesPerPeerPerUpdate = 32;
    public const int MaximumWorldStatePerPeerPerUpdate = 64;
    public const float MaximumInteractReach = 6.5f;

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
    private GameSession _attachedSession;
    private readonly Queue<string> _notices = new();
    private readonly Queue<(string Sender, string Text)> _chatInbox = new();
    private readonly WorldCommands _remoteCommands = new();
    private readonly List<Point3> _towerLampsScratch = new();
    private int _lastTowerSourcesVersion = -1;
    private readonly Random _dropRandom = new(173);
    private double _sleepElapsed;
    public bool PvpEnabled { get; set; } = true;
    private World _attachedWorld;
    private double _stateElapsed, _clockElapsed;
    private uint _broadcastTick, _nextTransferId;
    private Difficulty _lastDifficulty;
    private bool _lastWeather;
    private bool _disposed;

    public bool IsRunning => _server.IsRunning;
    public int LocalPort => _server.LocalPort;
    public int PlayerCount => _visuals.Count; // Connected remote players (excluding host)
    public IReadOnlyList<RemotePlayerVisual> RemoteVisuals => _visuals;
    public IReadOnlyDictionary<uint, RemotePlayerSession> Peers => _peers;
    public bool TryDequeueNotice(out string notice) => _notices.TryDequeue(out notice);
    public bool TryDequeueChat(out string sender, out string text)
    {
        if (_chatInbox.TryDequeue(out var msg)) { sender = msg.Sender; text = msg.Text; return true; }
        sender = text = null; return false;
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

    public void FillRemotePassivePlayers(List<(uint PeerId, WorldPosition Position, ItemId HeldItem)> list)
    {
        list.Clear();
        foreach (var peer in _peers.Values)
            if (peer.Joined && peer.Player != null && !peer.Player.IsDead)
                list.Add((peer.ConnectionId, peer.Player.AbsolutePosition, peer.Inventory.Selected.Item));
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
            || session.World.Weather.Active != _lastWeather;
        if (_clockElapsed >= ClockBroadcastInterval || clockDirty)
        {
            _clockElapsed = 0;
            _lastDifficulty = session.Player.Settings.Difficulty;
            _lastWeather = session.World.Weather.Active;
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

    private void OnWorldSignChanged(Point3 cell, string text)
    {
        if (_visuals.Count == 0) return;
        ChunkAddress chunk = ChunkAddress.At(cell.X, cell.Z);
        byte[] encoded = MultiplayerCodec.EncodeSignSync(new SignSyncPacket(cell, text ?? ""));
        foreach (var peer in _peers.Values)
            if (peer.Joined && peer.SentChunks.Contains(chunk))
                EnqueueControl(peer, MessageType.WorldState, encoded);
    }

    private void OnWorldBlockChanged(Point3 cell)
    {
        if (_visuals.Count > 0 && _dirtyBlocks.Count < 32768) _dirtyBlocks.Add(cell);
        foreach (var peer in _peers.Values)
        {
            if (peer.Joined && peer.ContainerCell is Point3 open
                && (open == cell || (open.Y == cell.Y && Math.Abs(open.X - cell.X) + Math.Abs(open.Z - cell.Z) == 1)))
                peer.ContainerDirty = true;
        }
    }

    private void PumpChunkTransfers(World world)
    {
        for (int i = _chunkJobs.Count - 1; i >= 0; i--)
        {
            var job = _chunkJobs[i];
            if (!job.Task.IsCompleted) continue;
            _chunkJobs.RemoveAt(i);
            if (!job.Task.IsCompletedSuccessfully) continue;
            if (_peers.TryGetValue(job.PeerId, out var peer) && peer.Joined && peer.SubscribedChunks.Contains(job.Address))
            {
                foreach (byte[] slice in job.Task.Result) peer.PendingSlices.Enqueue((job.Address, slice));
                peer.SentChunks.Add(job.Address);
                SendChunkSigns(world, peer, job.Address);
            }
        }

        if (_chunkJobs.Count < 4)
        {
            foreach (var peer in _peers.Values)
            {
                if (!peer.Joined || peer.PendingSlices.Count > 128) continue;
                _chunkOrderScratch.Clear();
                foreach (var address in peer.SubscribedChunks)
                {
                    if (peer.SentChunks.Contains(address) || IsCompressing(peer.ConnectionId, address)) continue;
                    if (!world.TryGetChunkAt(address.BlockX, address.BlockZ, out _)) continue;
                    _chunkOrderScratch.Add(address);
                }
                if (_chunkOrderScratch.Count == 0) continue;
                var center = peer.ChunkCenter;
                _chunkOrderScratch.Sort((a, b) =>
                {
                    double adx = (double)a.X - center.X, adz = (double)a.Z - center.Z;
                    double bdx = (double)b.X - center.X, bdz = (double)b.Z - center.Z;
                    return (adx * adx + adz * adz).CompareTo(bdx * bdx + bdz * bdz);
                });
                foreach (var address in _chunkOrderScratch)
                {
                    if (_chunkJobs.Count >= 4) break;
                    if (!world.TryGetChunkAt(address.BlockX, address.BlockZ, out var chunk)) continue;
                    var cloned = chunk.Storage.Clone();
                    uint transferId = ++_nextTransferId;
                    var addr = address;
                    var task = Task.Run(() =>
                    {
                        var (compressed, rawLen) = ChunkWireCodec.Compress(cloned);
                        return ChunkWireCodec.Slice(transferId, addr, compressed, rawLen);
                    });
                    _chunkJobs.Add((peer.ConnectionId, addr, task));
                }
                if (_chunkJobs.Count >= 4) break;
            }
        }

        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined) continue;
            int budget = MaximumSlicesPerPeerPerUpdate;
            while (budget > 0 && peer.PendingSlices.TryPeek(out var next))
            {
                if (!peer.SubscribedChunks.Contains(next.Address))
                {
                    peer.PendingSlices.Dequeue();
                    continue;
                }
                if (!_server.Send(peer.ConnectionId, MessageType.ChunkData, next.Data)) break;
                peer.PendingSlices.Dequeue();
                budget--;
            }
        }
    }

    private bool IsCompressing(uint peerId, ChunkAddress address)
    {
        for (int i = 0; i < _chunkJobs.Count; i++)
            if (_chunkJobs[i].PeerId == peerId && _chunkJobs[i].Address == address) return true;
        return false;
    }

    private void FlushDirtyBlocks(World world)
    {
        if (_dirtyBlocks.Count > 0 && _visuals.Count > 0)
        {
            _dirtyByChunk.Clear();
            foreach (Point3 cell in _dirtyBlocks)
            {
                if (cell.Y < 0 || cell.Y >= World.Height || !world.IsLoaded(cell)) continue;
                ChunkAddress chunk = ChunkAddress.At(cell.X, cell.Z);
                if (!_dirtyByChunk.TryGetValue(chunk, out var list))
                {
                    list = new List<(ushort, RegisteredBlockState)>(8);
                    _dirtyByChunk[chunk] = list;
                }
                int lx = Coordinates.Mod(cell.X, Chunk.Size);
                int lz = Coordinates.Mod(cell.Z, Chunk.Size);
                ushort localIdx = (ushort)((cell.Y * Chunk.Size + lz) * Chunk.Size + lx);
                list.Add((localIdx, world.BlockState(cell)));
            }

            foreach (var (chunk, changes) in _dirtyByChunk)
            {
                if (changes.Count == 0) continue;
                List<byte[]> packets = null;
                byte[] single = null;
                foreach (var peer in _peers.Values)
                {
                    if (!peer.Joined || (!peer.SentChunks.Contains(chunk) && !IsCompressing(peer.ConnectionId, chunk))) continue;
                    if (peer.PendingWorldState.Count >= 2048)
                    {
                        peer.SentChunks.Remove(chunk);
                        continue;
                    }
                    if (changes.Count == 1)
                    {
                        if (single == null)
                        {
                            ushort idx = changes[0].LocalIndex;
                            int lx = idx % Chunk.Size, lz = (idx / Chunk.Size) % Chunk.Size, y = idx / (Chunk.Size * Chunk.Size);
                            single = MultiplayerCodec.EncodeBlockDelta(new BlockDeltaPacket(new Point3(chunk.BlockX + lx, y, chunk.BlockZ + lz), changes[0].State));
                        }
                        peer.PendingWorldState.Enqueue((chunk, single));
                    }
                    else
                    {
                        packets ??= MultiplayerCodec.EncodeBlockDeltaBatches(chunk, changes);
                        for (int p = 0; p < packets.Count; p++)
                            peer.PendingWorldState.Enqueue((chunk, packets[p]));
                    }
                }
            }
            _dirtyByChunk.Clear();
        }
        _dirtyBlocks.Clear();

        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined) continue;
            int budget = MaximumWorldStatePerPeerPerUpdate;
            while (budget > 0 && peer.PendingWorldState.TryPeek(out var item))
            {
                if (item.Chunk is ChunkAddress ch && !peer.SubscribedChunks.Contains(ch))
                {
                    peer.PendingWorldState.Dequeue();
                    continue;
                }
                if (!_server.Send(peer.ConnectionId, MessageType.WorldState, item.Data)) break;
                peer.PendingWorldState.Dequeue();
                budget--;
            }
        }
    }

    private void HandleMessage(GameSession session, Guid hostPlayerId, string hostName, RemotePlayerSession peer, NetworkPacket packet)
    {
        if (packet.Type == MessageType.InteractionRequest)
        {
            ReadOnlySpan<byte> span = packet.Payload.Span;
            if (span.Length == 0) return;
            switch ((InteractionKind)span[0])
            {
                case InteractionKind.PlayerJoin:
                    if (!peer.Joined && MultiplayerCodec.TryDecodeJoin(span, out var join))
                        AdmitPeer(session, hostPlayerId, hostName, peer, join);
                    else if (peer.Joined)
                        _server.Disconnect(peer.ConnectionId);
                    break;
                case InteractionKind.BlockBreak:
                    if (peer.Joined && MultiplayerCodec.TryDecodeBlockBreak(span, out var brk))
                        HandleBlockBreak(session, peer, brk);
                    break;
                case InteractionKind.BlockPlace:
                    if (peer.Joined && MultiplayerCodec.TryDecodeBlockPlace(span, out var plc))
                        HandleBlockPlace(session, peer, plc);
                    break;
                case InteractionKind.BlockUse:
                    if (peer.Joined && MultiplayerCodec.TryDecodeBlockUse(span, out var use))
                        HandleBlockUse(session, peer, use);
                    break;
                case InteractionKind.InventoryAction:
                    if (peer.Joined && MultiplayerCodec.TryDecodeInventoryAction(span, out var invAct))
                        HandleInventoryAction(session, peer, invAct);
                    break;
                case InteractionKind.ContainerOpen:
                    if (peer.Joined && MultiplayerCodec.TryDecodeContainerOpen(span, out var openReq))
                        HandleContainerOpen(session, peer, openReq);
                    break;
                case InteractionKind.EatItem:
                    if (peer.Joined && MultiplayerCodec.TryDecodeEatItem(span, out var eatReq))
                        HandleEatItem(session, peer, eatReq);
                    break;
                case InteractionKind.AttackEntity:
                    if (peer.Joined && MultiplayerCodec.TryDecodeAttackEntity(span, out var atkReq))
                        HandleAttackEntity(session, peer, atkReq);
                    break;
                case InteractionKind.RespawnRequest:
                    if (peer.Joined && MultiplayerCodec.TryDecodeRespawnRequest(span))
                        HandleRespawnRequest(session, peer);
                    break;
                case InteractionKind.DropSelected:
                    if (peer.Joined && MultiplayerCodec.TryDecodeDropSelected(span, out var dropReq))
                        HandleDropSelected(session, peer, dropReq);
                    break;
                case InteractionKind.ProjectileFire:
                    if (peer.Joined && MultiplayerCodec.TryDecodeProjectileFire(span, out var projReq))
                        HandleProjectileFire(session, peer, projReq);
                    break;
                case InteractionKind.InteractEntity:
                    if (peer.Joined && MultiplayerCodec.TryDecodeInteractEntity(span, out var intReq))
                        HandleInteractEntity(session, peer, intReq);
                    break;
                case InteractionKind.BedSleep:
                    if (peer.Joined && MultiplayerCodec.TryDecodeBedSleep(span, out var sleepReq))
                        HandleBedSleep(session, peer, sleepReq);
                    break;
                case InteractionKind.SignEdit:
                    if (peer.Joined && MultiplayerCodec.TryDecodeSignEdit(span, out var signReq))
                        HandleSignEdit(session, peer, signReq);
                    break;
                case InteractionKind.ChatMessage:
                    if (peer.Joined && MultiplayerCodec.TryDecodeChatMessage(span, out var chatReq))
                        HandlePeerChatOrCommand(session, hostName, peer, chatReq.Text);
                    break;
                case InteractionKind.PickBlock:
                    if (peer.Joined && MultiplayerCodec.TryDecodePickBlock(span, out var pickReq))
                        HandlePickBlock(session, peer, pickReq);
                    break;
                case InteractionKind.BoatAction:
                    if (peer.Joined && MultiplayerCodec.TryDecodeBoatAction(span, out var boatReq))
                        HandleBoatAction(session, peer, boatReq);
                    break;
            }
            return;
        }

        if (packet.Type == MessageType.ChunkRequest)
        {
            if (!peer.Joined || !MultiplayerCodec.TryDecodeChunkRequest(packet.Payload.Span, out var req)) return;
            if (req.Action == ChunkRequestAction.Subscribe)
            {
                if (!peer.SubscribedChunks.Contains(req.Address) && peer.SubscribedChunks.Count >= MaximumSubscribedChunks)
                {
                    var center = peer.ChunkCenter;
                    ChunkAddress farthest = default;
                    double bestDist = -1;
                    foreach (var existing in peer.SubscribedChunks)
                    {
                        double edx = (double)existing.X - center.X, edz = (double)existing.Z - center.Z;
                        double d = edx * edx + edz * edz;
                        if (d > bestDist) { bestDist = d; farthest = existing; }
                    }
                    if (bestDist >= 0) { peer.SubscribedChunks.Remove(farthest); peer.SentChunks.Remove(farthest); }
                }
                peer.SubscribedChunks.Add(req.Address);
            }
            else
            {
                peer.SubscribedChunks.Remove(req.Address);
                peer.SentChunks.Remove(req.Address);
            }
            return;
        }

        if (packet.Type == MessageType.PlayerInput)
        {
            if (!peer.Joined || !MultiplayerCodec.TryDecodePlayerInput(packet.Payload.Span, out var input)) return;
            if (input.Sequence <= peer.LastInputSequence && peer.LastInputSequence != 0) return;
            peer.LastInputSequence = input.Sequence;
            if (peer.Player == null || peer.Player.IsDead) return;

            if (peer.TeleportGraceSeconds > 0)
            {
                double tdx = input.Position.X - peer.TeleportTarget.X, tdy = input.Position.Y - peer.TeleportTarget.Y, tdz = input.Position.Z - peer.TeleportTarget.Z;
                if (tdx * tdx + tdy * tdy + tdz * tdz > 9.0)
                    return; // Ignore stale pre-teleport client inputs still in flight.
                peer.TeleportGraceSeconds = 0;
            }
            if (peer.KnockbackHoldSeconds > 0)
            {
                WorldPosition cur = peer.Player.AbsolutePosition;
                double kdx = input.Position.X - cur.X, kdy = input.Position.Y - cur.Y, kdz = input.Position.Z - cur.Z;
                if (kdx * kdx + kdy * kdy + kdz * kdz > 0.04)
                {
                    peer.Yaw = input.Yaw;
                    peer.Pitch = input.Pitch;
                    return; // Ignore stale pre-knockback client positions while correction is in flight.
                }
                peer.KnockbackHoldSeconds = 0;
            }
            PlayerPoseFlags clientFlags = input.Flags & ~(PlayerPoseFlags.Hurt | PlayerPoseFlags.Dead);
            if (!peer.Player.Creative) clientFlags &= ~PlayerPoseFlags.Flying;
            peer.Player.SetFlightEnabled((clientFlags & PlayerPoseFlags.Flying) != 0);
            peer.Yaw = input.Yaw;
            peer.Pitch = input.Pitch;
            peer.WalkPhase = input.WalkPhase;
            peer.Flags = clientFlags;
            peer.HeldItemKey = input.HeldItemKey;
            if (!peer.Player.InBoat)
            {
                WorldPosition current = peer.Player.AbsolutePosition;
                double dx = input.Position.X - current.X, dy = input.Position.Y - current.Y, dz = input.Position.Z - current.Z;
                if (dx * dx + dy * dy + dz * dz > MaximumMoveDistancePerPacket * MaximumMoveDistancePerPacket)
                {
                    SendCorrection(peer);
                    return;
                }
                peer.Player.SetRemotePose(input.Position, (clientFlags & PlayerPoseFlags.Crouching) != 0);
                UpdatePeerFall(session.World, peer, (clientFlags & PlayerPoseFlags.Grounded) != 0);
            }
            ItemId held = !string.IsNullOrEmpty(input.HeldItemKey) && ContentKey.TryCreate(input.HeldItemKey, out ContentKey heldKey) && RuntimeContent.TryItem(heldKey, out var item) ? item : default;
            PlayerPoseFlags authoritativeFlags = clientFlags
                | (peer.Player.HurtSeconds > 0.01f ? PlayerPoseFlags.Hurt : PlayerPoseFlags.None)
                | (peer.Player.IsDead ? PlayerPoseFlags.Dead : PlayerPoseFlags.None);
            peer.Visual?.ApplyState(peer.Player.AbsolutePosition, input.Yaw, input.Pitch, input.WalkPhase, authoritativeFlags, held);
        }
    }

    private bool WithinReach(World world, RemotePlayerSession peer, Point3 cell)
    {
        if (peer.Player == null || !world.IsLoaded(cell)) return false;
        WorldPosition abs = peer.Player.AbsolutePosition;
        double eyeY = abs.Y + (peer.Player.Crouching ? Player.CrouchingEyeHeight : Player.StandingEyeHeight);
        double dx = abs.X - (cell.X + 0.5), dy = eyeY - (cell.Y + 0.5), dz = abs.Z - (cell.Z + 0.5);
        return dx * dx + dy * dy + dz * dz <= (double)MaximumInteractReach * MaximumInteractReach;
    }

    private void HandleBlockBreak(GameSession session, RemotePlayerSession peer, BlockBreakRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead) return;
        World world = session.World;
        if (!WithinReach(world, peer, req.Cell)) return;
        using var _ = world.TemporaryOrigin(peer.Player.AbsolutePosition);
        BlockType block = world.GetBlock(req.Cell.X, req.Cell.Y, req.Cell.Z);
        if (!Blocks.IsRenderable(block) && block != BlockType.Fire) return;
        bool creative = peer.Player.Settings.GameMode == GameMode.Creative;
        bool prevSuppress = world.SuppressSupportDrops;
        world.SuppressSupportDrops = creative;
        try
        {
            HandleBlockBreakCore(session, peer, req, block, creative);
        }
        finally
        {
            world.SuppressSupportDrops = prevSuppress;
        }
    }

    private void HandleBlockBreakCore(GameSession session, RemotePlayerSession peer, BlockBreakRequestPacket req, BlockType block, bool creative)
    {
        World world = session.World;
        ItemStack held = peer.Inventory.Selected;
        if (block == BlockType.Fire)
        {
            world.RemoveHarvestedBlock(req.Cell, session.Items, 0, true);
            return;
        }
        if (creative && !Lava.Fluid(block))
        {
            BlockContainer contents = world.Containers.Get(req.Cell);
            int contentDrops = 0;
            if (contents != null)
                for (int i = 0; i < contents.SlotCount; i++)
                    if (!contents[i].IsEmpty) contentDrops++;
            if (contentDrops > 0 && !session.Items.CanSpawn(contentDrops)) return;
            world.Containers.Detach(req.Cell);
            bool removedCreative = world.RemoveHarvestedBlock(req.Cell, session.Items, contentDrops, creative: true);
            if (!removedCreative) world.Containers.Reattach(contents);
            else
            {
                Vector3 creativeCenter = world.Center(req.Cell);
                world.Sounds?.Block(MDSM.Audio.SoundKind.Break, block, creativeCenter);
                world.Particles.Burst(block, creativeCenter);
                if (contents != null)
                    for (int i = 0; i < contents.SlotCount; i++)
                        if (!contents[i].IsEmpty) session.Items.TrySpawn(contents[i], creativeCenter, 0.35f);
            }
            return;
        }
        if (MiningRules.Seconds(block, held) < 0) return;

        Span<ItemId> loot = stackalloc ItemId[8];
        int lootCount = MiningRules.Drops(block, held, _dropRandom, loot, Blocks.Crop(block) && world.WinterCrop(req.Cell));
        if (GlassConstruction.Shape(block) && Items.Get(held.Item).Tool == ToolKind.GlassCutter)
        { loot[0] = GlassConstruction.Item(block, GlassConstruction.Color(world, req.Cell)); lootCount = 1; }
        if (block == StoneMaterials.Concrete && lootCount > 0) loot[0] = StoneMaterials.Drop(world, req.Cell);
        if (WoolMaterials.Block(block)) { loot[0] = WoolMaterials.Drop(world, req.Cell); lootCount = 1; }
        if (DesertFloraContent.IsFruiting(world, req.Cell) && lootCount < loot.Length) loot[lootCount++] = DesertFloraContent.Tuna;

        BlockContainer container = world.Containers.Get(req.Cell);
        int totalDrops = lootCount;
        if (container != null)
            for (int i = 0; i < container.SlotCount; i++)
                if (!container[i].IsEmpty) totalDrops++;
        if (!session.Items.CanSpawn(totalDrops)) return;

        world.Containers.Detach(req.Cell);
        bool removed = world.RemoveHarvestedBlock(req.Cell, session.Items, totalDrops);
        if (!removed) { world.Containers.Reattach(container); return; }

        Vector3 center = world.Center(req.Cell);
        world.Sounds?.Block(MDSM.Audio.SoundKind.Break, block, center);
        world.Particles.Burst(block, center);
        for (int i = 0; i < lootCount; i++) session.Items.Spawn(loot[i], 1, center);
        if (container != null)
            for (int i = 0; i < container.SlotCount; i++)
                if (!container[i].IsEmpty) session.Items.TrySpawn(container[i], center, 0.35f);

        if (MiningRules.Wears(held)
            || (GlassConstruction.Fragile(block) && Items.Get(held.Item).Tool == ToolKind.GlassCutter)
            || (block is BlockType.Leaves or BlockType.DeadBush && held.Item == Items.Shears))
        {
            peer.Inventory.WearSelected();
            peer.InventoryDirty = true;
        }
    }

    private bool AnyPlayerOverlaps(GameSession session, Point3 cell, BoundingBox box)
    {
        var center = new WorldPosition(cell.X + 0.5, cell.Y + 0.5, cell.Z + 0.5);
        if (HorizontalDistanceSq(session.Player.AbsolutePosition, center) < 16.0 && World.Overlaps(session.Player.Bounds, box)) return true;
        foreach (var other in _peers.Values)
            if (other.Joined && other.Player != null && HorizontalDistanceSq(other.Player.AbsolutePosition, center) < 16.0 && World.Overlaps(other.Player.Bounds, box)) return true;
        return false;
    }

    private void HandleBlockPlace(GameSession session, RemotePlayerSession peer, BlockPlaceRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead) return;
        World world = session.World;
        if (!WithinReach(world, peer, req.Cell)) return;
        using var _ = world.TemporaryOrigin(peer.Player.AbsolutePosition);
        peer.Inventory.SelectedSlot = req.HotbarSlot;
        bool creative = peer.Player.Settings.GameMode == GameMode.Creative;
        if (creative && peer.Inventory.Selected.IsEmpty && !string.IsNullOrEmpty(req.ItemKey)
            && ContentKey.TryCreate(req.ItemKey, out ContentKey creativeKey)
            && RuntimeContent.TryItem(creativeKey, out var creativeItem))
            peer.Inventory.SetSlot(req.HotbarSlot, new ItemStack(creativeItem, 1));
        ItemStack held = peer.Inventory.Selected;
        if (held.IsEmpty) return;

        Vector3? hitPos = req.Normal.Y == 0
            ? world.LocalPosition(req.Cell) + new Vector3(0.5f, req.UpperHalf ? 0.75f : 0.25f, 0.5f)
            : null;
        var hit = new BlockHit(req.Cell, req.Normal, 1f, hitPos);
        Point3 dest = BlockPlacement.PlacementCell(world, hit);
        byte facing = (byte)(((int)MathF.Round(req.Yaw / MathHelper.PiOver2) + 4) % 4);
        Point3 support = new(-req.Normal.X, -req.Normal.Y, -req.Normal.Z);

        // 1. Flint & Steel ignition (primes TNT or ignites fire)
        if (held.Item == Items.FlintAndSteel)
        {
            if (world.GetBlock(req.Cell.X, req.Cell.Y, req.Cell.Z) == TntContent.Block)
            {
                if (session.Tnt.TryPrimeBlock(req.Cell))
                {
                    if (!creative) peer.Inventory.WearSelected();
                    peer.InventoryDirty = true;
                    BroadcastTnt(session);
                }
                return;
            }
            if (world.IsLoaded(hit.PlacementCell) && world.Fire.Ignite(hit.PlacementCell, support))
            {
                if (!creative) peer.Inventory.WearSelected();
                peer.InventoryDirty = true;
            }
            return;
        }

        // 2. Hoe tilling
        if (Items.Get(held.Item).Tool == ToolKind.Hoe)
        {
            if (world.Farming.Till(req.Cell, peer.Inventory, creative)) peer.InventoryDirty = true;
            return;
        }

        // 3. Crops planting (Seeds / Carrot / Potato on farmland)
        if (held.Item == Items.WheatSeeds || ((held.Item == Items.Carrot || held.Item == Items.Potato) && Blocks.Soil(world.GetBlock(req.Cell.X, req.Cell.Y, req.Cell.Z))))
        {
            if (world.Farming.Plant(req.Cell, peer.Inventory, creative)) peer.InventoryDirty = true;
            return;
        }

        // 4. Buckets (scoop water/lava source or pour source)
        if (held.Item == Items.Bucket || held.Item == Items.WaterBucket || held.Item == Items.LavaBucket)
        {
            if (HandleRemoteBucket(world, peer, hit, creative)) peer.InventoryDirty = true;
            return;
        }

        // 5. Beds, Doors, Fence Gates, Torches
        if (Items.TryGetBlock(held.Item, out BlockType special))
        {
            if (special == BlockType.Bed)
            {
                Point3 headCell = hit.PlacementCell + World.BedDirection(facing);
                if (world.IsLoaded(hit.PlacementCell)
                    && !AnyPlayerOverlaps(session, hit.PlacementCell, world.LocalBounds(hit.PlacementCell))
                    && !AnyPlayerOverlaps(session, headCell, world.LocalBounds(headCell))
                    && world.PlaceBed(hit.PlacementCell, facing, peer.Player.Bounds))
                {
                    if (!creative) peer.Inventory.ConsumeSelected();
                    peer.InventoryDirty = true;
                }
                return;
            }
            if (WildlifeContent.IsRug(special))
            {
                byte rugFacing = (byte)(((int)MathF.Round(req.Yaw / MathHelper.PiOver2) + 2) & 3);
                var (rw, rl) = World.RugDimensions(special);
                bool canPlace = true;
                for (int rv = 0; rv < rl && canPlace; rv++)
                for (int ru = 0; ru < rw && canPlace; ru++)
                {
                    Point3 ro = World.RugOffset(rugFacing, ru, rv);
                    Point3 rp = new(dest.X + ro.X, dest.Y, dest.Z + ro.Z);
                    if (!world.IsLoaded(rp) || AnyPlayerOverlaps(session, rp, new(world.LocalPosition(rp), world.LocalPosition(rp) + new Vector3(1, 1f / 16f, 1))))
                        canPlace = false;
                }
                if (canPlace && world.PlaceRug(dest, special, rugFacing, peer.Player.Bounds, support))
                {
                    if (!creative) peer.Inventory.ConsumeSelected();
                    peer.InventoryDirty = true;
                }
                return;
            }
            if (WoodContent.IsDoorLower(special) || WoodContent.IsFenceGate(special) || special == BlockType.Torch)
            {
                Point3 upperDoor = hit.PlacementCell + new Point3(0, 1, 0);
                if (world.IsLoaded(hit.PlacementCell)
                    && (special == BlockType.Torch
                        || (!AnyPlayerOverlaps(session, hit.PlacementCell, world.LocalBounds(hit.PlacementCell))
                            && (!WoodContent.IsDoorLower(special) || !AnyPlayerOverlaps(session, upperDoor, world.LocalBounds(upperDoor)))))
                    && world.PlaceStructure(hit.PlacementCell, special, facing, support, peer.Player.Bounds))
                {
                    if (!creative) peer.Inventory.ConsumeSelected();
                    peer.InventoryDirty = true;
                }
                return;
            }
        }

        // 6. Standard block placement (full blocks, slabs, stairs, glass, trapdoors, chests, machines, etc.)
        if (!world.IsLoaded(dest)) return;
        var destBounds = world.LocalBounds(dest);
        if (Items.TryGetBlock(held.Item, out BlockType placeType) && Blocks.IsSolid(placeType))
        {
            if (AnyPlayerOverlaps(session, dest, destBounds)) return;
            if (placeType == GlassConstruction.Door && AnyPlayerOverlaps(session, dest + new Point3(0, 1, 0), world.LocalBounds(dest + new Point3(0, 1, 0))))
                return;
        }

        if (BlockPlacement.TryPlace(world, peer.Inventory, hit, peer.Player.Bounds, creative, req.Yaw))
            peer.InventoryDirty = true;
    }

    private static bool HandleRemoteBucket(World world, RemotePlayerSession peer, BlockHit hit, bool creative)
    {
        ItemStack held = peer.Inventory.Selected;
        Point3 cell;
        BlockType next;
        ItemId receive;
        if (held.Item == Items.Bucket)
        {
            BlockType b = world.GetBlock(hit.Cell.X, hit.Cell.Y, hit.Cell.Z);
            if (b is not (BlockType.WaterSource or BlockType.LavaSource)) return false;
            cell = hit.Cell;
            next = BlockType.Air;
            receive = b == BlockType.WaterSource ? Items.WaterBucket : Items.LavaBucket;
        }
        else
        {
            cell = hit.PlacementCell;
            if (!world.IsLoaded(cell)) return false;
            BlockType before = world.GetBlock(cell.X, cell.Y, cell.Z);
            if (before is BlockType.WaterSource or BlockType.LavaSource || (before != BlockType.Air && !Lava.Fluid(before) && !Blocks.Get(before).NeedsGrass))
                return false;
            next = held.Item == Items.WaterBucket ? BlockType.WaterSource : BlockType.LavaSource;
            receive = Items.Bucket;
        }
        if (creative) return world.SetBlock(cell.X, cell.Y, cell.Z, next);
        var copy = peer.Inventory.Clone();
        if (copy.Selected.Count == 1) copy.SetSlot(copy.SelectedSlot, new ItemStack(receive, 1));
        else { copy.ConsumeSelected(); if (!copy.Add(new ItemStack(receive, 1)).IsEmpty) return false; }
        if (!world.SetBlock(cell.X, cell.Y, cell.Z, next)) return false;
        for (int i = 0; i < Inventory.SlotCount; i++) peer.Inventory.SetSlot(i, copy[i]);
        return true;
    }

    private void HandleBlockUse(GameSession session, RemotePlayerSession peer, BlockUseRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead) return;
        World world = session.World;
        if (!WithinReach(world, peer, req.Cell)) return;
        using var _ = world.TemporaryOrigin(peer.Player.AbsolutePosition);
        if (WoodContent.IsFence(world.GetBlock(req.Cell.X, req.Cell.Y, req.Cell.Z))
            && session.Mobs.InteractFence(req.Cell, peer.Inventory, session.Items, peer.ConnectionId))
        { peer.InventoryDirty = true; return; }
        if (world.UseVase(req.Cell, peer.Inventory, peer.Player.Settings.GameMode == GameMode.Creative))
        { peer.InventoryDirty = true; return; }
        if (DesertFloraContent.TryHarvest(world, req.Cell, peer.Inventory, session.Items, peer.Player.Settings.GameMode == GameMode.Creative, _dropRandom))
        { peer.InventoryDirty = true; return; }
        if (world.Toggle(req.Cell)) return;
        if (world.ToggleGlass(req.Cell)) return;
        HouseholdElectrical.ToggleSwitch(world, req.Cell);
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
        peer.ColorIndex = PlayerColors.Clamp(join.ColorIndex);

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

        peer.IsOperator = saved?.IsOperator ?? false;
        peer.PlayerSettings.GameMode = saved?.GameMode ?? session.World.SavedGameMode ?? session.Player.Settings.GameMode;
        peer.PlayerSettings.Difficulty = session.Player.Settings.Difficulty;

        peer.Player = new Player(session.World.LocalPosition(spawn), (int)Math.Ceiling(health), peer.Inventory);
        peer.Player.Bind(session.World);
        peer.Player.SetAbsolute(spawn);
        peer.Player.SetFlightEnabled(false);
        peer.Player.RestoreFraction(health);
        peer.LastKnownHealth = peer.Player.HealthValue;
        peer.Fall.Reset((float)spawn.Y);
        peer.Player.Settings = peer.PlayerSettings;
        peer.Yaw = yaw;
        peer.Pitch = pitch;
        peer.Joined = true;
        peer.Visual = new RemotePlayerVisual(peer.ConnectionId, peer.PlayerId, peer.Name, spawn, yaw, pitch, peer.ColorIndex);
        _visuals.Add(peer.Visual);
        _notices.Enqueue($"{peer.Name.ToUpperInvariant()} JOINED THE GAME");

        var weather = session.World.Weather.Capture();
        var weatherCenter = session.World.IsInfinite ? session.World.Weather.Center : new WorldPosition(weather.X, 0, weather.Z);
        var snapshot = new WorldSnapshotPacket(
            session.World.Seed,
            session.World.ChunkLifecycle?.GeneratorVersion ?? BetaDensityGenerator.Version,
            peer.PlayerSettings.GameMode,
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
            session.World.ChunkLifecycle?.GeneratorKey.Value ?? WorldGeneratorRegistry.Beta.Value,
            peer.ConnectionId);

        _server.Send(peer.ConnectionId, MessageType.WorldState, MultiplayerCodec.EncodeWorldSnapshot(snapshot));
        SendCorrection(peer);
        SendTowerLights(session.World, peer.ConnectionId);
        peer.InventoryDirty = true;
        peer.ForceHotbarSync = true;
        peer.VitalsDirty = true;

        // Introduce host (PeerId = 0) and existing remote peers to the joining player.
        var hostJoin = new EntityLifecyclePacket(EntityLifecycleKind.PlayerJoined, 0, hostPlayerId, hostName,
            session.Player.AbsolutePosition, session.Camera.Yaw, session.Camera.Pitch, _hostColor);
        _server.Send(peer.ConnectionId, MessageType.EntityLifecycle, MultiplayerCodec.EncodeEntityLifecycle(hostJoin));

        var peerJoin = new EntityLifecyclePacket(EntityLifecycleKind.PlayerJoined, peer.ConnectionId, peer.PlayerId, peer.Name,
            spawn, yaw, pitch, peer.ColorIndex);
        foreach (var other in _peers.Values)
        {
            if (!other.Joined || other.ConnectionId == peer.ConnectionId) continue;
            var otherJoin = new EntityLifecyclePacket(EntityLifecycleKind.PlayerJoined, other.ConnectionId, other.PlayerId, other.Name,
                other.Player.AbsolutePosition, other.Yaw, other.Pitch, other.ColorIndex);
            _server.Send(peer.ConnectionId, MessageType.EntityLifecycle, MultiplayerCodec.EncodeEntityLifecycle(otherJoin));
            _server.Send(other.ConnectionId, MessageType.EntityLifecycle, MultiplayerCodec.EncodeEntityLifecycle(peerJoin));
        }
    }

    private void SendCorrection(RemotePlayerSession peer)
    {
        var correction = new PlayerCorrectionPacket(peer.LastInputSequence, peer.Player.AbsolutePosition, peer.Player.HealthValue, peer.Player.IsDead);
        EnqueueControl(peer, MessageType.WorldState, MultiplayerCodec.EncodePlayerCorrection(correction));
    }

    private void BroadcastStates(GameSession session, bool hostWalking, float hostWalkPhase, bool hostSwinging)
    {
        if (_visuals.Count == 0) return;
        uint tick = ++_broadcastTick;
        var hostFlags = (session.Player.Crouching ? PlayerPoseFlags.Crouching : PlayerPoseFlags.None)
            | (hostWalking ? PlayerPoseFlags.Walking : PlayerPoseFlags.None)
            | (hostSwinging ? PlayerPoseFlags.Swinging : PlayerPoseFlags.None)
            | (session.Player.Flying ? PlayerPoseFlags.Flying : PlayerPoseFlags.None)
            | (session.Player.Grounded ? PlayerPoseFlags.Grounded : PlayerPoseFlags.None)
            | ((session.Player.InWater || session.Player.InLava) ? PlayerPoseFlags.Swimming : PlayerPoseFlags.None)
            | (session.Player.HurtSeconds > 0.01f ? PlayerPoseFlags.Hurt : PlayerPoseFlags.None)
            | (session.Player.IsDead ? PlayerPoseFlags.Dead : PlayerPoseFlags.None);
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
            var srcFlags = (source.Flags & ~(PlayerPoseFlags.Hurt | PlayerPoseFlags.Dead))
                | (source.Player.HurtSeconds > 0.01f ? PlayerPoseFlags.Hurt : PlayerPoseFlags.None)
                | (source.Player.IsDead ? PlayerPoseFlags.Dead : PlayerPoseFlags.None);
            if (source.Visual != null) source.Visual.Flags = srcFlags;
            byte[] sourceBytes = MultiplayerCodec.EncodeEntityState(new EntityStatePacket(
                tick, source.ConnectionId, source.Player.AbsolutePosition, source.Yaw, source.Pitch, source.WalkPhase, srcFlags, source.HeldItemKey));
            foreach (var recipient in _peers.Values)
            {
                if (!recipient.Joined || recipient.ConnectionId == source.ConnectionId) continue;
                _server.Send(recipient.ConnectionId, MessageType.EntityState, sourceBytes);
            }
        }
    }

    private void SendClockToPeer(GameSession session, RemotePlayerSession peer)
    {
        var weather = session.World.Weather.Capture();
        var center = session.World.IsInfinite ? session.World.Weather.Center : new WorldPosition(weather.X, 0, weather.Z);
        byte[] bytes = MultiplayerCodec.EncodeWorldClock(new WorldClockPacket(
            session.World.Time.Seconds, session.World.Weather.Active, center.X, center.Z, weather.Radius,
            peer.PlayerSettings.GameMode, session.Player.Settings.Difficulty));
        _server.Send(peer.ConnectionId, MessageType.WorldState, bytes);
    }

    private void BroadcastClock(GameSession session)
    {
        if (_visuals.Count == 0) return;
        foreach (var peer in _peers.Values)
            if (peer.Joined)
            {
                peer.ClockDirty = false;
                SendClockToPeer(session, peer);
            }
    }

    private void BroadcastLifecycle(EntityLifecyclePacket packet, uint exceptPeer = uint.MaxValue)
    {
        byte[] bytes = MultiplayerCodec.EncodeEntityLifecycle(packet);
        foreach (var peer in _peers.Values)
            if (peer.Joined && peer.ConnectionId != exceptPeer)
                EnqueueControl(peer, MessageType.EntityLifecycle, bytes);
    }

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
