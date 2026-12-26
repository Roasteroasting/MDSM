using System;
using System.Collections.Generic;
using System.Net;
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

// Owner-thread client session for connecting to a MultiplayerHost over LAN or IP:port.
public sealed partial class MultiplayerClient : IDisposable
{
    public const double InputSendInterval = 0.05; // 20 Hz
    public const int MaximumSubscribeRequestsPerUpdate = 12;
    public const int MaximumUnsubscribeRequestsPerUpdate = 32;

    private readonly NetworkClient _client;
    private readonly Dictionary<uint, RemotePlayerVisual> _remoteByPeer = new();
    private readonly List<RemotePlayerVisual> _visuals = new();
    private readonly HashSet<ChunkAddress> _subscribed = new();
    private readonly List<ChunkAddress> _desiredScratch = new();
    private readonly List<ChunkAddress> _unsubscribeScratch = new();
    private readonly ChunkReassembler _reassembler = new();
    private readonly Dictionary<uint, byte> _worldEntityKinds = new(); // 1=passive, 2=hostile, 3=drop, 4=projectile, 5=falling
    private readonly Dictionary<uint, ItemStack> _dropStacks = new();
    private readonly Dictionary<uint, (ProjectileKind Kind, bool Hostile, Vector3 Vel)> _projectileMeta = new();
    private readonly Dictionary<uint, MobSpecies> _mobSpecies = new();
    private readonly Dictionary<uint, BlockType> _fallingBlocks = new();
    private readonly Dictionary<uint, uint> _worldEntityLastTick = new();
    private readonly Queue<string> _notices = new();
    private readonly Queue<(string Sender, string Text)> _chatInbox = new();
    private readonly Dictionary<Point3, MachineStatsPacket> _machineStats = new();
    private readonly Dictionary<Point3, string> _pendingSigns = new();
    private readonly Dictionary<ChunkAddress, List<BlockDeltaPacket>> _pendingDeltas = new();
    private Point3[] _remoteTowerLamps = Array.Empty<Point3>();
    private bool _remoteTowerLampsDirty;
    private SleepStatePacket? _pendingSleep;
    private Guid _playerId;
    private string _playerName = "PLAYER";
    private byte _playerColor;
    private uint _inputSequence;
    private double _inputElapsed;
    private int _chunkRadius = 6;
    private int _lastInventoryTotal = -1;
    private bool _disposed;

    public int ChunkRadius { get => _chunkRadius; set => _chunkRadius = Math.Clamp(value, 1, 8); }
    public int SubscribedChunkCount => _subscribed.Count;
    public int ReceivedChunks { get; private set; }
    public int ReceivedBlockDeltas { get; private set; }
    public int ReceivedInventorySyncs { get; private set; }
    public int ReceivedContainerSyncs { get; private set; }
    public bool IsRunning => _client.IsRunning;
    public bool IsConnected => _client.ConnectedCount > 0;
    public IPAddress BindAddress => _client.BindAddress;
    public uint LocalPeerId { get; private set; }
    public uint ServerPeerId { get; private set; }
    public WorldSnapshotPacket? WorldSnapshot { get; private set; }
    public WorldClockPacket? LatestClock { get; private set; }
    public PlayerCorrectionPacket? PendingCorrection { get; private set; }
    public PlayerVitalsPacket? PendingVitals { get; private set; }
    public Point3? PendingContainerOpen { get; private set; }
    public Point3? PendingContainerClose { get; private set; }
    public bool PendingPickupSound { get; private set; }
    public string DisconnectedReason { get; private set; }
    public IReadOnlyList<RemotePlayerVisual> RemoteVisuals => _visuals;
    public bool TryDequeueNotice(out string notice) => _notices.TryDequeue(out notice);
    public bool TryDequeueChat(out string sender, out string text)
    {
        if (_chatInbox.TryDequeue(out var msg)) { sender = msg.Sender; text = msg.Text; return true; }
        sender = text = null; return false;
    }
    public SleepStatePacket? TakeSleepState() { var v = _pendingSleep; _pendingSleep = null; return v; }
    public MachineStatsPacket? GetMachineStats(Point3 cell) => _machineStats.TryGetValue(cell, out var s) ? s : null;
    public bool TakePickupSound() { bool v = PendingPickupSound; PendingPickupSound = false; return v; }

    public MultiplayerClient(NetworkOptions options = null)
    {
        _client = new NetworkClient(options ?? new NetworkOptions
        {
            BindAddress = IPAddress.Any,
            Port = 0,
            PacketsPerSecond = 2048,
            MaximumQueuedEvents = 4096,
            PacketsPerPump = 256
        });
    }

    public void Connect(IPEndPoint endpoint, Guid playerId, string playerName, byte colorIndex = 0)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (playerId == Guid.Empty) throw new ArgumentException("PlayerId cannot be empty.", nameof(playerId));
        _playerId = playerId;
        _playerName = GameSettings.SanitizePlayerName(playerName);
        _playerColor = PlayerColors.Clamp(colorIndex);
        DisconnectedReason = null;
        WorldSnapshot = null;
        LatestClock = null;
        PendingCorrection = null;
        PendingVitals = null;
        PendingContainerOpen = null;
        PendingContainerClose = null;
        _remoteByPeer.Clear();
        _visuals.Clear();
        _subscribed.Clear();
        _reassembler.Clear();
        ClearWorldEntities();
        ReceivedChunks = 0;
        ReceivedBlockDeltas = 0;
        ReceivedInventorySyncs = 0;
        ReceivedContainerSyncs = 0;
        if (!_client.IsRunning) _client.Start();
        _client.Connect(endpoint);
    }

    private void ClearWorldEntities()
    {
        _worldEntityKinds.Clear();
        _dropStacks.Clear();
        _projectileMeta.Clear();
        _mobSpecies.Clear();
        _fallingBlocks.Clear();
        _worldEntityLastTick.Clear();
        _notices.Clear();
        _chatInbox.Clear();
        _machineStats.Clear();
        _pendingSigns.Clear();
        _pendingDeltas.Clear();
        _remoteTowerLamps = Array.Empty<Point3>();
        _remoteTowerLampsDirty = false;
        _pendingSleep = null;
        _lastInventoryTotal = -1;
        PendingPickupSound = false;
    }

    public bool SendBlockBreak(Point3 cell)
    {
        if (!IsConnected || !WorldSnapshot.HasValue) return false;
        return _client.Send(LocalPeerId, MessageType.InteractionRequest, MultiplayerCodec.EncodeBlockBreak(new BlockBreakRequestPacket(cell)));
    }

    public bool SendBlockPlace(Point3 cell, Point3 normal, float yaw, byte hotbarSlot, ItemId item, bool upperHalf = false)
    {
        if (!IsConnected || !WorldSnapshot.HasValue) return false;
        string key = item != default && Items.IsDefined(item) ? RuntimeContent.Key(item).Value : "";
        return _client.Send(LocalPeerId, MessageType.InteractionRequest,
            MultiplayerCodec.EncodeBlockPlace(new BlockPlaceRequestPacket(cell, normal, yaw, hotbarSlot, key, upperHalf)));
    }

    public bool SendBlockUse(Point3 cell)
    {
        if (!IsConnected || !WorldSnapshot.HasValue) return false;
        return _client.Send(LocalPeerId, MessageType.InteractionRequest, MultiplayerCodec.EncodeBlockUse(new BlockUseRequestPacket(cell)));
    }

    public bool SendInventoryAction(InventoryActionPacket action)
    {
        if (!IsConnected || !WorldSnapshot.HasValue) return false;
        return _client.Send(LocalPeerId, MessageType.InteractionRequest, MultiplayerCodec.EncodeInventoryAction(action));
    }

    public bool SendContainerOpen(Point3 cell)
    {
        if (!IsConnected || !WorldSnapshot.HasValue) return false;
        return _client.Send(LocalPeerId, MessageType.InteractionRequest, MultiplayerCodec.EncodeContainerOpen(new ContainerOpenRequestPacket(cell)));
    }

    public bool SendEatItem(byte hotbarSlot)
    {
        if (!IsConnected || !WorldSnapshot.HasValue) return false;
        return _client.Send(LocalPeerId, MessageType.InteractionRequest, MultiplayerCodec.EncodeEatItem(new EatItemRequestPacket(hotbarSlot)));
    }

    public bool SendAttackEntity(uint entityId, byte hotbarSlot)
    {
        if (!IsConnected || !WorldSnapshot.HasValue) return false;
        return _client.Send(LocalPeerId, MessageType.InteractionRequest, MultiplayerCodec.EncodeAttackEntity(new AttackEntityRequestPacket(entityId, hotbarSlot)));
    }

    public bool SendInteractEntity(uint entityId, byte hotbarSlot)
    {
        if (!IsConnected || !WorldSnapshot.HasValue || entityId < MultiplayerCodec.WorldEntityIdStart) return false;
        return _client.Send(LocalPeerId, MessageType.InteractionRequest, MultiplayerCodec.EncodeInteractEntity(new InteractEntityRequestPacket(entityId, hotbarSlot)));
    }

    public void SendBoatAction(BoatActionRequestPacket packet)
    {
        if (!IsConnected || !WorldSnapshot.HasValue) return;
        _client.Send(LocalPeerId, MessageType.InteractionRequest, MultiplayerCodec.EncodeBoatAction(packet));
    }

    public bool SendBedSleep(bool enter, Point3 cell)
    {
        if (!IsConnected || !WorldSnapshot.HasValue) return false;
        return _client.Send(LocalPeerId, MessageType.InteractionRequest, MultiplayerCodec.EncodeBedSleep(new BedSleepRequestPacket(enter, cell)));
    }

    public bool SendSignEdit(Point3 cell, string text)
    {
        if (!IsConnected || !WorldSnapshot.HasValue) return false;
        string safe = MultiplayerCodec.TruncateUtf8(text ?? "", 128);
        return _client.Send(LocalPeerId, MessageType.InteractionRequest, MultiplayerCodec.EncodeSignEdit(new SignEditRequestPacket(cell, safe)));
    }

    public bool SendChatMessage(string text)
    {
        if (!IsConnected || !WorldSnapshot.HasValue || string.IsNullOrWhiteSpace(text)) return false;
        string clean = MultiplayerCodec.TruncateUtf8(text.Trim(), 120).Trim();
        if (clean.Length == 0) return false;
        return _client.Send(LocalPeerId, MessageType.InteractionRequest, MultiplayerCodec.EncodeChatMessage(new ChatMessageRequestPacket(clean)));
    }

    public bool SendPickBlock(Point3 cell)
    {
        if (!IsConnected || !WorldSnapshot.HasValue) return false;
        return _client.Send(LocalPeerId, MessageType.InteractionRequest, MultiplayerCodec.EncodePickBlock(new PickBlockRequestPacket(cell)));
    }

    public bool SendRespawn()
    {
        if (!IsConnected || !WorldSnapshot.HasValue) return false;
        return _client.Send(LocalPeerId, MessageType.InteractionRequest, MultiplayerCodec.EncodeRespawnRequest());
    }

    public bool SendDropSelected(byte hotbarSlot, bool wholeStack)
    {
        if (!IsConnected || !WorldSnapshot.HasValue) return false;
        return _client.Send(LocalPeerId, MessageType.InteractionRequest, MultiplayerCodec.EncodeDropSelected(new DropSelectedRequestPacket(hotbarSlot, wholeStack)));
    }

    public bool SendProjectileFire(ProjectileKind kind, byte hotbarSlot, WorldPosition origin, Vector3 direction, float power)
    {
        if (!IsConnected || !WorldSnapshot.HasValue) return false;
        return _client.Send(LocalPeerId, MessageType.InteractionRequest,
            MultiplayerCodec.EncodeProjectileFire(new ProjectileFireRequestPacket(kind, hotbarSlot, origin, direction.X, direction.Y, direction.Z, Math.Clamp(power, 0f, 1f))));
    }

    public PlayerCorrectionPacket? TakeCorrection()
    {
        var value = PendingCorrection;
        PendingCorrection = null;
        return value;
    }

    public PlayerVitalsPacket? TakeVitals()
    {
        var value = PendingVitals;
        PendingVitals = null;
        return value;
    }

    public Point3? TakeContainerOpen()
    {
        var value = PendingContainerOpen;
        PendingContainerOpen = null;
        return value;
    }

    public Point3? TakeContainerClose()
    {
        var value = PendingContainerClose;
        PendingContainerClose = null;
        return value;
    }

    public void Update(Player localPlayer, Camera camera, Inventory localInventory, World localWorld,
        bool walking, float walkPhase, bool swinging, double elapsedSeconds, GameSession session = null)
    {
        if (_disposed || !IsRunning) return;
        _client.Pump();
        for (int budget = 512; budget > 0 && _client.TryDequeue(out var e); budget--)
        {
            bool hadSnapshot = WorldSnapshot.HasValue;
            HandleEvent(localWorld, localInventory, session, e);
            if (!hadSnapshot && WorldSnapshot.HasValue && session == null) break;
        }

        foreach (var visual in _visuals) visual.Interpolate(elapsedSeconds);

        if (_remoteTowerLampsDirty && localWorld?.IsRemote == true)
        {
            localWorld.Lighting.SyncRemoteTowers(_remoteTowerLamps);
            _remoteTowerLampsDirty = false;
        }

        if (IsConnected && WorldSnapshot.HasValue && localPlayer != null && camera != null)
        {
            UpdateChunkSubscriptions(localPlayer.AbsolutePosition, localWorld);
            if (double.IsFinite(elapsedSeconds) && elapsedSeconds > 0) _inputElapsed += elapsedSeconds;
            if (_inputElapsed >= InputSendInterval)
            {
                _inputElapsed = 0;
                var flags = (localPlayer.Crouching ? PlayerPoseFlags.Crouching : PlayerPoseFlags.None)
                    | (walking ? PlayerPoseFlags.Walking : PlayerPoseFlags.None)
                    | (swinging ? PlayerPoseFlags.Swinging : PlayerPoseFlags.None)
                    | (localPlayer.Flying ? PlayerPoseFlags.Flying : PlayerPoseFlags.None)
                    | (localPlayer.Grounded ? PlayerPoseFlags.Grounded : PlayerPoseFlags.None)
                    | ((localPlayer.InWater || localPlayer.InLava) ? PlayerPoseFlags.Swimming : PlayerPoseFlags.None);
                string held = localInventory != null && !localInventory.Selected.IsEmpty
                    ? RuntimeContent.Key(localInventory.Selected.Item).Value : "";
                var packet = new PlayerInputPacket(++_inputSequence, localPlayer.AbsolutePosition,
                    camera.Yaw, camera.Pitch, walkPhase, flags, held);
                _client.Send(LocalPeerId, MessageType.PlayerInput, MultiplayerCodec.EncodePlayerInput(packet));
            }
        }
    }

    private void UpdateChunkSubscriptions(WorldPosition position, World localWorld)
    {
        var center = ChunkAddress.At((long)Math.Floor(position.X), (long)Math.Floor(position.Z));
        int keep = _chunkRadius + 1;
        _desiredScratch.Clear();
        for (int dz = -_chunkRadius; dz <= _chunkRadius; dz++)
        for (int dx = -_chunkRadius; dx <= _chunkRadius; dx++)
        {
            var addr = new ChunkAddress(center.X + dx, center.Z + dz);
            if (!_subscribed.Contains(addr) && Coordinates.Valid(addr.BlockX, addr.BlockZ) && Coordinates.Valid(addr.BlockX + 15, addr.BlockZ + 15))
                _desiredScratch.Add(addr);
        }
        if (_desiredScratch.Count > 0)
        {
            _desiredScratch.Sort((a, b) =>
            {
                double adx = (double)a.X - center.X, adz = (double)a.Z - center.Z;
                double bdx = (double)b.X - center.X, bdz = (double)b.Z - center.Z;
                return (adx * adx + adz * adz).CompareTo(bdx * bdx + bdz * bdz);
            });
            int sent = 0;
            foreach (var addr in _desiredScratch)
            {
                if (sent >= MaximumSubscribeRequestsPerUpdate) break;
                if (!_client.Send(LocalPeerId, MessageType.ChunkRequest, MultiplayerCodec.EncodeChunkRequest(new(ChunkRequestAction.Subscribe, addr))))
                    break;
                _subscribed.Add(addr);
                sent++;
            }
        }

        _unsubscribeScratch.Clear();
        foreach (var addr in _subscribed)
            if (Math.Abs(addr.X - center.X) > keep || Math.Abs(addr.Z - center.Z) > keep)
                _unsubscribeScratch.Add(addr);
        int unsubSent = 0;
        foreach (var addr in _unsubscribeScratch)
        {
            if (unsubSent >= MaximumUnsubscribeRequestsPerUpdate) break;
            if (!_client.Send(LocalPeerId, MessageType.ChunkRequest, MultiplayerCodec.EncodeChunkRequest(new(ChunkRequestAction.Unsubscribe, addr))))
                break;
            _subscribed.Remove(addr);
            _reassembler.Cancel(addr);
            _pendingDeltas.Remove(addr);
            PruneChunkMetadata(addr);
            if (localWorld?.IsRemote == true) localWorld.UnloadRemoteChunk(addr);
            unsubSent++;
        }
    }

    public void Disconnect()
    {
        if (_disposed) return;
        if (LocalPeerId != 0 && IsConnected) _client.Disconnect(LocalPeerId);
        _client.Stop();
        LocalPeerId = 0;
        _remoteByPeer.Clear();
        _visuals.Clear();
        _subscribed.Clear();
        _reassembler.Clear();
        ClearWorldEntities();
    }

    public void Dispose()
    {
        if (_disposed) return;
        Disconnect();
        _client.Dispose();
        _disposed = true;
    }
}
