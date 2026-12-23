using System;
using System.Collections.Generic;
using System.Net;
using Microsoft.Xna.Framework;
using MDSM.Audio;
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
public sealed class MultiplayerClient : IDisposable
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
        // 1. Always subscribe to the nearest desired chunks FIRST (especially the 3x3 around a teleport target)
        // so players never stall waiting for old out-of-range unsubscribes to drain.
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

        // 2. Pace out-of-range Unsubscribes cleanly so teleports never burst 169 packets in a single frame.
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

    private void HandleEvent(World localWorld, Inventory localInventory, GameSession session, NetworkEvent e)
    {
        switch (e.Kind)
        {
            case NetworkEventKind.Connected:
                LocalPeerId = e.ConnectionId;
                _client.Send(LocalPeerId, MessageType.InteractionRequest,
                    MultiplayerCodec.EncodeJoin(new PlayerJoinPacket(_playerId, _playerName, _playerColor)));
                break;
            case NetworkEventKind.Disconnected:
            case NetworkEventKind.Overflow:
                DisconnectedReason = string.IsNullOrEmpty(e.Detail) ? "Disconnected from server." : e.Detail;
                LocalPeerId = 0;
                ServerPeerId = 0;
                _remoteByPeer.Clear();
                _visuals.Clear();
                _subscribed.Clear();
                _reassembler.Clear();
                ClearWorldEntities();
                break;
            case NetworkEventKind.Message:
                HandleMessage(localWorld, localInventory, session, e.Packet);
                break;
        }
    }

    private void HandleMessage(World localWorld, Inventory localInventory, GameSession session, NetworkPacket packet)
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
                            if (snap.AssignedPeerId != 0) ServerPeerId = snap.AssignedPeerId;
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
                    case WorldStateKind.BlockDelta:
                        if (MultiplayerCodec.TryDecodeBlockDelta(span, out var delta))
                        {
                            ReceivedBlockDeltas++;
                            ApplyRemoteBlockDelta(localWorld, session, delta, playEffects: true);
                        }
                        break;
                    case WorldStateKind.BlockDeltaBatch:
                        if (MultiplayerCodec.TryDecodeBlockDeltaBatch(span, out var batchDeltas))
                        {
                            bool playEffects = batchDeltas.Length <= 8;
                            for (int d = 0; d < batchDeltas.Length; d++)
                            {
                                ReceivedBlockDeltas++;
                                ApplyRemoteBlockDelta(localWorld, session, batchDeltas[d], playEffects);
                            }
                        }
                        break;
                    case WorldStateKind.InventorySync:
                        if (MultiplayerCodec.TryDecodeInventorySync(span, out var invSync))
                        {
                            ReceivedInventorySyncs++;
                            ApplyInventorySync(localInventory ?? session?.Inventory, session, invSync);
                        }
                        break;
                    case WorldStateKind.ContainerSync:
                        if (MultiplayerCodec.TryDecodeContainerSync(span, out var contSync))
                        {
                            ReceivedContainerSyncs++;
                            ApplyContainerSync(localWorld ?? session?.World, session, contSync);
                        }
                        break;
                    case WorldStateKind.ContainerClose:
                        if (MultiplayerCodec.TryDecodeContainerClose(span, out var contClose))
                        {
                            PendingContainerClose = contClose.Cell;
                            if (session?.ContainerCell == contClose.Cell) session.SetRemoteContainer(null);
                        }
                        break;
                    case WorldStateKind.PlayerVitals:
                        if (MultiplayerCodec.TryDecodePlayerVitals(span, out var vitals))
                            PendingVitals = vitals;
                        break;
                    case WorldStateKind.SleepState:
                        if (MultiplayerCodec.TryDecodeSleepState(span, out var sleep))
                            _pendingSleep = sleep;
                        break;
                    case WorldStateKind.SignSync:
                        if (MultiplayerCodec.TryDecodeSignSync(span, out var signSync))
                        {
                            World w = localWorld ?? session?.World;
                            if (w == null || !w.EditSign(signSync.Cell, signSync.Text))
                                _pendingSigns[signSync.Cell] = signSync.Text;
                            else
                                _pendingSigns.Remove(signSync.Cell);
                        }
                        break;
                    case WorldStateKind.ChatBroadcast:
                        if (MultiplayerCodec.TryDecodeChatBroadcast(span, out var chat))
                            _chatInbox.Enqueue((chat.Sender, chat.Text));
                        break;
                    case WorldStateKind.MachineStats:
                        if (MultiplayerCodec.TryDecodeMachineStats(span, out var mStats))
                            _machineStats[mStats.Cell] = mStats;
                        break;
                    case WorldStateKind.TowerLights:
                        if (MultiplayerCodec.TryDecodeTowerLights(span, out var towers))
                        {
                            _remoteTowerLamps = towers.ActiveLamps;
                            World tw = localWorld ?? session?.World;
                            if (tw?.IsRemote == true)
                            {
                                tw.Lighting.SyncRemoteTowers(_remoteTowerLamps);
                                _remoteTowerLampsDirty = false;
                            }
                            else _remoteTowerLampsDirty = true;
                        }
                        break;
                    case WorldStateKind.BoatStates:
                        if (MultiplayerCodec.TryDecodeBoatStates(span, out var boatSnapshots) && session != null)
                            session.Boats.SyncRemoteBoats(boatSnapshots, ServerPeerId != 0 ? ServerPeerId : LocalPeerId, session.Player);
                        break;
                    case WorldStateKind.TntStates:
                        if (MultiplayerCodec.TryDecodeTntStates(span, out var tntSnapshots) && session != null)
                            session.Tnt.SyncRemote(tntSnapshots);
                        break;
                }
                break;

            case MessageType.ChunkData:
                if (!MultiplayerCodec.TryDecodeChunkSlice(span, out var slice)) return;
                if (!_subscribed.Contains(slice.Address)) return;
                if (_reassembler.Accept(slice, out var completedAddr, out var storage))
                {
                    ReceivedChunks++;
                    if (localWorld?.IsRemote == true)
                    {
                        localWorld.ApplyRemoteChunk(completedAddr, storage);
                        FlushPendingDeltas(localWorld, session, completedAddr);
                        FlushPendingSigns(localWorld, completedAddr);
                    }
                }
                break;

            case MessageType.EntityLifecycle:
                if (span.Length == 0) return;
                switch ((EntityLifecycleKind)span[0])
                {
                    case EntityLifecycleKind.PlayerJoined:
                    case EntityLifecycleKind.PlayerLeft:
                        if (!MultiplayerCodec.TryDecodeEntityLifecycle(span, out var life)) return;
                        uint selfPeerId = ServerPeerId != 0 ? ServerPeerId : LocalPeerId;
                        if (life.Kind == EntityLifecycleKind.PlayerJoined && life.PeerId != selfPeerId)
                        {
                            if (_remoteByPeer.TryGetValue(life.PeerId, out var existing))
                            {
                                existing.Name = life.Name;
                                existing.ColorIndex = life.ColorIndex;
                                existing.ApplyState(life.Position, life.Yaw, life.Pitch, 0, PlayerPoseFlags.None, default, snap: true);
                            }
                            else
                            {
                                var visual = new RemotePlayerVisual(life.PeerId, life.PlayerId, life.Name, life.Position, life.Yaw, life.Pitch, life.ColorIndex);
                                _remoteByPeer[life.PeerId] = visual;
                                _visuals.Add(visual);
                                if (life.PeerId != 0 && session != null)
                                    _notices.Enqueue($"{visual.Name.ToUpperInvariant()} JOINED THE GAME");
                            }
                        }
                        else if (life.Kind == EntityLifecycleKind.PlayerLeft)
                        {
                            if (_remoteByPeer.Remove(life.PeerId, out var removed))
                            {
                                _visuals.Remove(removed);
                                _notices.Enqueue($"{removed.Name.ToUpperInvariant()} LEFT THE GAME");
                            }
                        }
                        break;
                    case EntityLifecycleKind.MobSpawned:
                        if (MultiplayerCodec.TryDecodeMobSpawn(span, out var mobSpawn))
                        {
                            bool hostile = MobDefinitions.IsHostile(mobSpawn.Species) || (mobSpawn.Flags & WorldEntityFlags.Hostile) != 0;
                            _worldEntityKinds[mobSpawn.EntityId] = hostile ? (byte)2 : (byte)1;
                            _mobSpecies[mobSpawn.EntityId] = mobSpawn.Species;
                            if (session != null)
                            {
                                if (hostile)
                                    session.Hostiles.UpsertRemote(mobSpawn.EntityId, mobSpawn.Species, mobSpawn.Position, mobSpawn.Yaw, 0,
                                        (mobSpawn.Flags & WorldEntityFlags.Walking) != 0, (mobSpawn.Flags & WorldEntityFlags.Hurt) != 0, mobSpawn.Health);
                                else
                                    session.Mobs.UpsertRemote(mobSpawn.EntityId, mobSpawn.Species, mobSpawn.Position, mobSpawn.Yaw, 0,
                                        (mobSpawn.Flags & WorldEntityFlags.Walking) != 0, (mobSpawn.Flags & WorldEntityFlags.Hurt) != 0,
                                        (mobSpawn.Flags & WorldEntityFlags.Sheared) != 0, (mobSpawn.Flags & WorldEntityFlags.Baby) != 0, mobSpawn.Health);
                            }
                        }
                        break;
                    case EntityLifecycleKind.DropSpawned:
                        if (MultiplayerCodec.TryDecodeDropSpawn(span, out var dropSpawn))
                        {
                            _worldEntityKinds[dropSpawn.EntityId] = 3;
                            _dropStacks[dropSpawn.EntityId] = dropSpawn.Stack;
                            session?.Items.UpsertRemote(dropSpawn.EntityId, dropSpawn.Stack, dropSpawn.Position, dropSpawn.Phase);
                        }
                        break;
                    case EntityLifecycleKind.ProjectileSpawned:
                        if (MultiplayerCodec.TryDecodeProjectileSpawn(span, out var projSpawn))
                        {
                            _worldEntityKinds[projSpawn.EntityId] = 4;
                            var vel = new Vector3(projSpawn.VelX, projSpawn.VelY, projSpawn.VelZ);
                            _projectileMeta[projSpawn.EntityId] = (projSpawn.Kind, projSpawn.Hostile, vel);
                            session?.Projectiles.UpsertRemote(projSpawn.EntityId, projSpawn.Kind, projSpawn.Position, vel, projSpawn.Hostile);
                        }
                        break;
                    case EntityLifecycleKind.FallingSpawned:
                        if (MultiplayerCodec.TryDecodeFallingSpawn(span, out var fallSpawn)
                            && ContentKey.TryCreate(fallSpawn.BlockKey, out ContentKey fbKey)
                            && RuntimeContent.TryBlock(fbKey, out BlockType fbType))
                        {
                            _worldEntityKinds[fallSpawn.EntityId] = 5;
                            _fallingBlocks[fallSpawn.EntityId] = fbType;
                            (localWorld ?? session?.World)?.Gravity.UpsertRemote(fallSpawn.EntityId, fbType,
                                (long)Math.Floor(fallSpawn.Position.X), fallSpawn.Position.Y, (long)Math.Floor(fallSpawn.Position.Z));
                        }
                        break;
                    case EntityLifecycleKind.EntityRemoved:
                        if (MultiplayerCodec.TryDecodeEntityRemoved(span, out uint removedId))
                        {
                            if (_worldEntityKinds.Remove(removedId, out byte kind))
                            {
                                _dropStacks.Remove(removedId);
                                _projectileMeta.Remove(removedId);
                                _mobSpecies.Remove(removedId);
                                _fallingBlocks.Remove(removedId);
                                _worldEntityLastTick.Remove(removedId);
                                if (session != null)
                                {
                                    if (kind == 1) session.Mobs.RemoveRemote(removedId);
                                    else if (kind == 2) session.Hostiles.RemoveRemote(removedId);
                                    else if (kind == 3) session.Items.RemoveRemote(removedId);
                                    else if (kind == 4) session.Projectiles.RemoveRemote(removedId);
                                    else if (kind == 5) session.World.Gravity.RemoveRemote(removedId);
                                }
                            }
                        }
                        break;
                }
                break;

            case MessageType.EntityState:
                if (span.Length == 44 && MultiplayerCodec.TryDecodeWorldEntityState(span, out var worldEnt))
                {
                    if (_worldEntityLastTick.TryGetValue(worldEnt.EntityId, out uint last) && worldEnt.Tick <= last && last != 0) return;
                    _worldEntityLastTick[worldEnt.EntityId] = worldEnt.Tick;
                    if (session != null && _worldEntityKinds.TryGetValue(worldEnt.EntityId, out byte kind))
                    {
                        if (kind == 1 && _mobSpecies.TryGetValue(worldEnt.EntityId, out var passiveSp))
                            session.Mobs.UpsertRemote(worldEnt.EntityId, passiveSp, worldEnt.Position, worldEnt.Yaw, worldEnt.WalkPhase,
                                (worldEnt.Flags & WorldEntityFlags.Walking) != 0, (worldEnt.Flags & WorldEntityFlags.Hurt) != 0,
                                (worldEnt.Flags & WorldEntityFlags.Sheared) != 0, (worldEnt.Flags & WorldEntityFlags.Baby) != 0, worldEnt.Health);
                        else if (kind == 2 && _mobSpecies.TryGetValue(worldEnt.EntityId, out var hostileSp))
                            session.Hostiles.UpsertRemote(worldEnt.EntityId, hostileSp, worldEnt.Position, worldEnt.Yaw, worldEnt.WalkPhase,
                                (worldEnt.Flags & WorldEntityFlags.Walking) != 0, (worldEnt.Flags & WorldEntityFlags.Hurt) != 0, worldEnt.Health);
                        else if (kind == 3 && _dropStacks.TryGetValue(worldEnt.EntityId, out var dropStack))
                        {
                            var updated = dropStack.WithCount(Math.Clamp((int)worldEnt.Count, 1, dropStack.Limit));
                            _dropStacks[worldEnt.EntityId] = updated;
                            session.Items.UpsertRemote(worldEnt.EntityId, updated, worldEnt.Position, worldEnt.WalkPhase);
                        }
                        else if (kind == 4 && _projectileMeta.TryGetValue(worldEnt.EntityId, out var meta))
                            session.Projectiles.UpsertRemote(worldEnt.EntityId, meta.Kind, worldEnt.Position, meta.Vel, meta.Hostile);
                        else if (kind == 5 && _fallingBlocks.TryGetValue(worldEnt.EntityId, out var fb))
                            session.World.Gravity.UpsertRemote(worldEnt.EntityId, fb,
                                (long)Math.Floor(worldEnt.Position.X), worldEnt.Position.Y, (long)Math.Floor(worldEnt.Position.Z));
                    }
                    return;
                }
                if (!MultiplayerCodec.TryDecodeEntityState(span, out var state) || state.PeerId == LocalPeerId) return;
                if (!_remoteByPeer.TryGetValue(state.PeerId, out var target)) return;
                if (state.Tick <= target.LastTick && target.LastTick != 0) return;
                target.LastTick = state.Tick;
                ItemId held = !string.IsNullOrEmpty(state.HeldItemKey) && ContentKey.TryCreate(state.HeldItemKey, out ContentKey heldKey) && RuntimeContent.TryItem(heldKey, out var item) ? item : default;
                target.ApplyState(state.Position, state.Yaw, state.Pitch, state.WalkPhase, state.Flags, held);
                break;
        }
    }

    private void ApplyRemoteBlockDelta(World localWorld, GameSession session, BlockDeltaPacket delta, bool playEffects)
    {
        if (localWorld?.IsRemote != true) return;
        if (!localWorld.IsLoaded(delta.Cell))
        {
            ChunkAddress chunk = ChunkAddress.At(delta.Cell.X, delta.Cell.Z);
            if (_subscribed.Contains(chunk))
            {
                if (!_pendingDeltas.TryGetValue(chunk, out var list))
                {
                    if (_pendingDeltas.Count >= 128) return;
                    list = new List<BlockDeltaPacket>(8);
                    _pendingDeltas[chunk] = list;
                }
                if (list.Count < 1024) list.Add(delta);
            }
            return;
        }
        BlockType before = localWorld.GetBlock(delta.Cell.X, delta.Cell.Y, delta.Cell.Z);
        if (!localWorld.ApplyRemoteBlockState(delta.Cell, delta.State) || session == null || !playEffects) return;
        BlockType after = localWorld.GetBlock(delta.Cell.X, delta.Cell.Y, delta.Cell.Z);
        Vector3 center = localWorld.Center(delta.Cell);
        if (before != after)
        {
            if (after == BlockType.Air && Blocks.IsRenderable(before))
            {
                localWorld.Sounds?.Block(SoundKind.Break, before, center);
                localWorld.Particles.Burst(before, center);
            }
            else if (before == BlockType.Air && Blocks.IsRenderable(after))
                localWorld.Sounds?.Block(SoundKind.Place, after, center);
        }
        else if (WoodContent.IsDoor(after) || WoodContent.IsFenceGate(after) || WoodenTrapdoors.Is(after) || after == GlassConstruction.Door || after == GlassConstruction.Trapdoor)
        {
            bool open = localWorld.Structure(delta.Cell).Open;
            SoundKind kind = WoodContent.IsFenceGate(after) ? (open ? SoundKind.GateOpen : SoundKind.GateClose) : (open ? SoundKind.DoorOpen : SoundKind.DoorClose);
            localWorld.Sounds?.At(kind, center);
        }
    }

    private void FlushPendingDeltas(World world, GameSession session, ChunkAddress chunk)
    {
        if (!_pendingDeltas.Remove(chunk, out var list)) return;
        for (int i = 0; i < list.Count; i++)
            ApplyRemoteBlockDelta(world, session, list[i], playEffects: false);
    }

    private void PruneChunkMetadata(ChunkAddress chunk)
    {
        if (_pendingSigns.Count > 0)
        {
            List<Point3> remove = null;
            foreach (var key in _pendingSigns.Keys)
                if (ChunkAddress.At(key.X, key.Z) == chunk) (remove ??= new()).Add(key);
            if (remove != null) foreach (var cell in remove) _pendingSigns.Remove(cell);
        }
        if (_machineStats.Count > 0)
        {
            List<Point3> remove = null;
            foreach (var key in _machineStats.Keys)
                if (ChunkAddress.At(key.X, key.Z) == chunk) (remove ??= new()).Add(key);
            if (remove != null) foreach (var cell in remove) _machineStats.Remove(cell);
        }
    }

    private void FlushPendingSigns(World world, ChunkAddress chunk)
    {
        if (_pendingSigns.Count == 0) return;
        List<Point3> applied = null;
        foreach (var pair in _pendingSigns)
        {
            if (ChunkAddress.At(pair.Key.X, pair.Key.Z) != chunk) continue;
            if (world.EditSign(pair.Key, pair.Value))
            {
                applied ??= new();
                applied.Add(pair.Key);
            }
        }
        if (applied != null) foreach (var cell in applied) _pendingSigns.Remove(cell);
    }

    private void ApplyInventorySync(Inventory inv, GameSession session, InventorySyncPacket sync)
    {
        if (inv == null) return;
        for (int i = 0; i < sync.Slots.Length; i++)
            inv.SetSlot(sync.StartSlot + i, sync.Slots[i]);
        if (!sync.HasExtras) return;
        // Apply host SelectedSlot only on explicit server-driven changes (initial join restore or Creative PickBlock);
        // during normal gameplay the client owns SelectedSlot so scroll-wheel changes never rubberband.
        if (sync.ForceSelectedSlot)
            inv.SelectedSlot = sync.SelectedSlot;
        if (sync.Armor != null)
            for (int a = 0; a < Math.Min(4, sync.Armor.Length); a++)
                inv.SetEquipment(a, sync.Armor[a]);
        if (session != null)
        {
            session.InventoryInteraction.SetCursor(sync.Cursor);
            session.SetRemoteCrafting(sync.CraftWidth, (CraftingStation)sync.CraftStation);
            if (sync.CraftingSlots != null)
                for (int c = 0; c < Math.Min(session.Crafting.SlotCount, sync.CraftingSlots.Length); c++)
                    session.Crafting.SetSlot(c, sync.CraftingSlots[c]);
        }
        int total = sync.Cursor.Count;
        for (int i = 0; i < Inventory.SlotCount; i++) total += inv[i].Count;
        if (_lastInventoryTotal >= 0 && total > _lastInventoryTotal && session?.ActiveContainer == null && sync.Cursor.IsEmpty)
            PendingPickupSound = true;
        _lastInventoryTotal = total;
    }

    private void ApplyContainerSync(World world, GameSession session, ContainerSyncPacket sync)
    {
        if (world == null) return;
        if (ContentKey.TryCreate(sync.BlockKey, out ContentKey blockKey) && RuntimeContent.TryBlock(blockKey, out BlockType block) && world.IsLoaded(sync.Cell) && world.GetBlock(sync.Cell.X, sync.Cell.Y, sync.Cell.Z) != block)
            world.ApplyRemoteBlockState(sync.Cell, new RegisteredBlockState(blockKey));
        BlockContainer container = world.Containers.View(sync.Cell) ?? world.Containers.Get(sync.Cell);
        if (container == null) return;
        for (int i = 0; i < sync.Slots.Length && sync.StartSlot + i < container.SlotCount; i++)
            container.SetSlot(sync.StartSlot + i, sync.Slots[i]);
        container.ApplyRemoteTimers(sync.Progress, sync.Burn, sync.BurnTotal, sync.SelectedRecipe, sync.EnergyWh);
        if (sync.OpenWindow)
        {
            session?.SetRemoteContainer(sync.Cell);
            PendingContainerOpen = sync.Cell;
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
