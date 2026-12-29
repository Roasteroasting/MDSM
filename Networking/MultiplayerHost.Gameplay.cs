using System;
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

public sealed partial class MultiplayerHost
{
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
            if (peer.Joined && MultiplayerCodec.TryDecodeChunkRequest(packet.Payload.Span, out var req))
                HandleChunkRequest(peer, req);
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
                if (tdx * tdx + tdy * tdy + tdz * tdz > 9.0) return;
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
                    return;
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
            peer.ConnectionId,
            session.World.Seasons.Mode,
            session.World.Seasons.Current,
            session.World.Seasons.Override,
            session.World.Climate.NoiseBiomes);

        EnqueueControl(peer, MessageType.WorldState, MultiplayerCodec.EncodeWorldSnapshot(snapshot));
        SendCorrection(peer);
        SendTowerLights(session.World, peer.ConnectionId);
        peer.InventoryDirty = true;
        peer.ForceHotbarSync = true;
        peer.VitalsDirty = true;

        var hostJoin = new EntityLifecyclePacket(EntityLifecycleKind.PlayerJoined, 0, hostPlayerId, hostName,
            session.Player.AbsolutePosition, session.Camera.Yaw, session.Camera.Pitch, _hostColor);
        EnqueueControl(peer, MessageType.EntityLifecycle, MultiplayerCodec.EncodeEntityLifecycle(hostJoin));

        var peerJoin = new EntityLifecyclePacket(EntityLifecycleKind.PlayerJoined, peer.ConnectionId, peer.PlayerId, peer.Name,
            spawn, yaw, pitch, peer.ColorIndex);
        foreach (var other in _peers.Values)
        {
            if (!other.Joined || other.ConnectionId == peer.ConnectionId) continue;
            var otherJoin = new EntityLifecyclePacket(EntityLifecycleKind.PlayerJoined, other.ConnectionId, other.PlayerId, other.Name,
                other.Player.AbsolutePosition, other.Yaw, other.Pitch, other.ColorIndex);
            EnqueueControl(peer, MessageType.EntityLifecycle, MultiplayerCodec.EncodeEntityLifecycle(otherJoin));
            EnqueueControl(other, MessageType.EntityLifecycle, MultiplayerCodec.EncodeEntityLifecycle(peerJoin));
        }
    }

    public bool HostAttackRemotePlayer(GameSession session, uint targetPeerId)
    {
        if (!PvpEnabled || !_peers.TryGetValue(targetPeerId, out var victimPeer) || !victimPeer.Joined || victimPeer.Player == null || victimPeer.Player.IsDead || victimPeer.Player.Creative)
            return false;
        WorldPosition hostAbs = session.Player.AbsolutePosition;
        WorldPosition victimAbs = victimPeer.Player.AbsolutePosition;
        double eyeY = hostAbs.Y + (session.Player.Crouching ? Player.CrouchingEyeHeight : Player.StandingEyeHeight);
        double dx = hostAbs.X - victimAbs.X, dy = eyeY - (victimAbs.Y + 1.0), dz = hostAbs.Z - victimAbs.Z;
        if (dx * dx + dy * dy + dz * dz > (double)MaximumInteractReach * MaximumInteractReach)
            return false;
        ItemStack tool = session.Inventory.Selected;
        int damage = Math.Max(1, Items.Get(tool.Item).AttackDamage);
        if (!victimPeer.Player.TakeDamage(damage, invulnerability: true, bypassArmor: false, invulnerabilitySeconds: 0.35)) return false;
        int hostY = (int)Math.Floor(session.Player.AbsolutePosition.Y);
        if (!session.Player.Creative && (MiningRules.Wears(tool) || (DepthHeatSystem.IsWoodTool(tool.Item) && DepthHeatSystem.IsHeatedDepth(hostY)))) session.Inventory.WearSelectedAtDepth(hostY);
        if (victimPeer.Visual != null)
            victimPeer.Visual.Flags |= PlayerPoseFlags.Hurt | (victimPeer.Player.IsDead ? PlayerPoseFlags.Dead : PlayerPoseFlags.None);
        if (victimPeer.Player.IsDead) DropPeerDeathInventory(session, victimPeer);
        victimPeer.InventoryDirty = true;
        victimPeer.VitalsDirty = true;
        return true;
    }

    private void HandleBedSleep(GameSession session, RemotePlayerSession peer, BedSleepRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead) return;
        using var originScope = session.World.TemporaryOrigin(peer.Player.AbsolutePosition);
        if (!req.Enter)
        {
            peer.Sleeping = false;
            _sleepElapsed = 0;
            SendSleepState(peer, false, default, "");
            return;
        }
        if (!WithinReach(session.World, peer, req.Cell)) return;
        if (!BedSleepController.CanSleepAt(session, req.Cell, out _, out _, out _, out string error))
        {
            SendSleepState(peer, false, req.Cell, error ?? "");
            return;
        }
        peer.Sleeping = true;
        peer.BedCell = req.Cell;
        int sleeping = CountSleeping(session, out int total);
        string note = sleeping < total ? $"WAITING FOR OTHER PLAYERS ({sleeping}/{total})" : "";
        SendSleepState(peer, true, req.Cell, note);
        if (sleeping < total) _notices.Enqueue($"{peer.Name.ToUpperInvariant()} IS SLEEPING ({sleeping}/{total})");
    }

    private int CountSleeping(GameSession session, out int total)
    {
        total = 1;
        int sleeping = session.Sleep.IsSleeping ? 1 : 0;
        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || peer.Player == null || peer.Player.IsDead) continue;
            total++;
            if (peer.Sleeping) sleeping++;
        }
        return sleeping;
    }

    public bool AllPlayersSleeping(GameSession session)
    {
        int sleeping = CountSleeping(session, out int total);
        return total > 0 && sleeping >= total;
    }

    private void UpdateMultiplayerSleep(GameSession session, double elapsedSeconds)
    {
        if (!double.IsFinite(elapsedSeconds) || elapsedSeconds <= 0) return;
        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || !peer.Sleeping) continue;
            string reason = null;
            if (peer.Player == null || peer.Player.IsDead
                || !BedSleepController.CanSleepAt(session, peer.BedCell, out _, out _, out _, out reason))
            {
                peer.Sleeping = false;
                _sleepElapsed = 0;
                SendSleepState(peer, false, default, reason ?? "");
            }
        }
        int sleeping = CountSleeping(session, out int total);
        if (sleeping == 0) { _sleepElapsed = 0; return; }
        if (!session.World.Time.CanSleep)
        {
            _sleepElapsed = 0;
            foreach (var peer in _peers.Values)
                if (peer.Joined && peer.Sleeping) { peer.Sleeping = false; SendSleepState(peer, false, default, ""); }
            return;
        }
        if (sleeping < total) { _sleepElapsed = 0; return; }
        _sleepElapsed += elapsedSeconds;
        if (_sleepElapsed + 1e-9 < BedSleepController.FadeSeconds) return;
        _sleepElapsed = 0;
        session.World.Time.Sleep();
        if (session.Sleep.IsSleeping) session.Sleep.Cancel(session.Camera);
        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || !peer.Sleeping) continue;
            peer.Sleeping = false;
            SendSleepState(peer, false, default, "");
        }
        BroadcastClock(session);
    }

    private void SendSleepState(RemotePlayerSession peer, bool sleeping, Point3 bedCell, string notice)
        => EnqueueControl(peer, MessageType.WorldState, MultiplayerCodec.EncodeSleepState(new SleepStatePacket(sleeping, bedCell, notice ?? "")));

    internal void SendSystemMessage(RemotePlayerSession peer, string text)
    {
        if (peer == null || !peer.Joined || string.IsNullOrWhiteSpace(text)) return;
        foreach (string rawLine in text.Split('\n'))
        {
            string line = MultiplayerCodec.TruncateUtf8(rawLine.Trim(), 120).Trim();
            if (line.Length == 0) continue;
            EnqueueControl(peer, MessageType.WorldState,
                MultiplayerCodec.EncodeChatBroadcast(new ChatBroadcastPacket("", line)));
        }
    }

    internal bool TeleportPeer(GameSession session, RemotePlayerSession peer, WorldPosition dest, bool allowFluid)
    {
        if (peer?.Player == null || !peer.Joined) return false;
        using var _ = session.World.TemporaryOrigin(dest);
        Point3 footCell = World.GlobalCell(dest);
        if (session.World.IsLoaded(footCell))
        {
            Vector3 local = session.World.LocalPosition(dest);
            var bounds = new BoundingBox(local + new Vector3(-Player.HalfWidth, 0, -Player.HalfWidth),
                local + new Vector3(Player.HalfWidth, Player.BodyHeight, Player.HalfWidth));
            if (session.World.IntersectsSolid(bounds)
                || (!allowFluid && (Water.Intersects(session.World, bounds) || Lava.Intersects(session.World, bounds) || session.World.Fire.Contact(bounds))))
                return false;
        }
        if (peer.Player.InBoat || session.Boats.FindByRiderPeer(peer.ConnectionId) != null)
        {
            session.Boats.DismountRemote(peer.ConnectionId, peer.Player);
            peer.WasInBoat = false;
            peer.BoatMovement = Vector3.Zero;
            peer.BoatCrouch = false;
            BroadcastBoats(session);
        }
        if (peer.Sleeping)
        {
            peer.Sleeping = false;
            SendSleepState(peer, false, default, "");
        }
        peer.Player.SetAbsolute(dest);
        peer.Fall.Reset((float)dest.Y);
        peer.WasGrounded = true;
        peer.TeleportGraceSeconds = 0.35;
        peer.TeleportTarget = dest;
        peer.Visual?.ApplyState(dest, peer.Yaw, peer.Pitch, 0, peer.Flags, default, snap: true);
        SendCorrection(peer);
        return true;
    }

    private void HandlePeerChatOrCommand(GameSession session, string hostName, RemotePlayerSession peer, string text)
    {
        string clean = (text ?? "").Trim();
        if (clean.Length == 0) return;
        if (clean.StartsWith('/'))
        {
            if (!peer.IsOperator)
            {
                SendSystemMessage(peer, "Permission denied: you must be an operator to use commands.");
                return;
            }
            CommandResult result = _remoteCommands.Execute(clean, session, session.Player.Settings, this, hostName, peer);
            SendSystemMessage(peer, result.Message);
            return;
        }
        BroadcastChat(peer.Name, clean);
    }

    private void BroadcastChat(string sender, string text)
    {
        string cleanSender = GameSettings.SanitizePlayerName(sender);
        string cleanText = MultiplayerCodec.TruncateUtf8((text ?? "").Trim(), 120).Trim();
        if (cleanText.Length == 0) return;
        _chatInbox.Enqueue((cleanSender, cleanText));
        byte[] bytes = MultiplayerCodec.EncodeChatBroadcast(new ChatBroadcastPacket(cleanSender, cleanText));
        foreach (var peer in _peers.Values)
            if (peer.Joined) EnqueueControl(peer, MessageType.WorldState, bytes);
    }

    private void UpdatePeerFall(World world, RemotePlayerSession peer, bool clientGrounded)
    {
        if (peer.Player == null || peer.Player.IsDead) return;
        using var _ = world.TemporaryOrigin(peer.Player.AbsolutePosition);
        float feetY = peer.Player.Position.Y;
        bool inFluid = Water.Intersects(world, peer.Player.Bounds) || Lava.Intersects(world, peer.Player.Bounds);
        if (peer.Player.Creative || peer.Player.Flying || inFluid)
        {
            peer.Fall.Reset(feetY);
            peer.WasGrounded = true;
            return;
        }
        bool supported = clientGrounded && HasSolidSupportBelow(world, peer.Player.Bounds);
        if (!supported)
        {
            peer.Fall.Observe(feetY);
            peer.WasGrounded = false;
        }
        else
        {
            if (!peer.WasGrounded)
            {
                int damage = peer.Fall.Land(feetY);
                if (damage > 0) peer.Player.TakeDamage(damage);
            }
            else peer.Fall.Reset(feetY);
            peer.WasGrounded = true;
        }
    }

    private static bool HasSolidSupportBelow(World world, BoundingBox bounds)
    {
        var probe = new BoundingBox(new Vector3(bounds.Min.X, bounds.Min.Y - 0.15f, bounds.Min.Z),
            new Vector3(bounds.Max.X, bounds.Min.Y + 0.02f, bounds.Max.Z));
        return world.IntersectsSolid(probe);
    }

    private void HandleProjectileFire(GameSession session, RemotePlayerSession peer, ProjectileFireRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead) return;
        using var originScope = session.World.TemporaryOrigin(peer.Player.AbsolutePosition);
        peer.Inventory.SelectedSlot = req.HotbarSlot;
        Vector3 localOrigin = session.World.LocalPosition(req.Origin);
        if (Vector3.DistanceSquared(localOrigin, peer.Player.EyePosition) > 9f)
            localOrigin = peer.Player.EyePosition;
        var dir = new Vector3(req.DirX, req.DirY, req.DirZ);
        if (dir.LengthSquared() < 0.0001f) return;
        bool creative = peer.Player.Settings.GameMode == GameMode.Creative;
        bool fired = req.Kind == ProjectileKind.Snowball
            ? session.Projectiles.ThrowSnowball(peer.Inventory, localOrigin, dir, creative, peer.Player)
            : peer.Inventory.Selected.Item == Items.Bow && session.Projectiles.Shoot(peer.Inventory, localOrigin, dir, Math.Clamp(req.Power, 0.1f, 1f), peer.Inventory.Selected.InstanceId, creative, peer.Player);
        if (fired) peer.InventoryDirty = true;
    }

    private void HandleRespawnRequest(GameSession session, RemotePlayerSession peer)
    {
        if (peer.Player == null || !peer.Player.IsDead) return;
        WorldPosition spawn = session.World.IsInfinite ? session.World.InfiniteSpawn : new WorldPosition(session.World.Spawn.X, session.World.Spawn.Y, session.World.Spawn.Z);
        peer.Player.Respawn(session.World);
        peer.Player.SetAbsolute(spawn);
        peer.Fall.Reset((float)spawn.Y);
        peer.WasGrounded = true;
        peer.TouchingCactus = false;
        peer.CactusSeconds = 0;
        peer.LavaSeconds = 0;
        peer.DepthHeat.Reset();
        peer.Sleeping = false;
        peer.WasInBoat = false;
        peer.BoatCrouch = false;
        session.Boats.DismountRemote(peer.ConnectionId, peer.Player);
        peer.LastKnownHealth = peer.Player.HealthValue;
        peer.LastSyncedBreath = peer.Player.Breath.Remaining;
        peer.LastSyncedBurning = 0;
        peer.TeleportGraceSeconds = 0.35;
        peer.TeleportTarget = spawn;
        peer.Visual?.ApplyState(spawn, peer.Yaw, peer.Pitch, 0, PlayerPoseFlags.None, default, snap: true);
        SendVitals(peer, respawned: true, position: spawn);
        peer.InventoryDirty = true;
    }

    private void UpdateRemoteSurvival(GameSession session, double elapsedSeconds)
    {
        if (!double.IsFinite(elapsedSeconds) || elapsedSeconds <= 0) return;
        float dt = (float)Math.Min(elapsedSeconds, 0.1);
        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || peer.Player == null) continue;
            using var originScope = session.World.TemporaryOrigin(peer.Player.AbsolutePosition);
            peer.PlayerSettings.Difficulty = session.Player.Settings.Difficulty;
            peer.Player.Settings = peer.PlayerSettings;
            peer.Player.TickInvulnerability(dt);
            if (peer.TeleportGraceSeconds > 0) peer.TeleportGraceSeconds = Math.Max(0, peer.TeleportGraceSeconds - dt);
            if (peer.KnockbackHoldSeconds > 0) peer.KnockbackHoldSeconds = Math.Max(0, peer.KnockbackHoldSeconds - dt);
            if (peer.AttackCooldown > 0) peer.AttackCooldown = Math.Max(0, peer.AttackCooldown - dt);
            if (peer.Player.InBoat)
            {
                peer.LastBoatSteerAge += dt;
                if (peer.LastBoatSteerAge > 0.25) peer.BoatMovement = Vector3.Zero;
                if (session.Boats.FindByRiderPeer(peer.ConnectionId) == null)
                    peer.Player.InBoat = false;
            }
            if (peer.WasInBoat && !peer.Player.InBoat)
            {
                peer.WasInBoat = false;
                peer.BoatMovement = Vector3.Zero;
                peer.BoatCrouch = false;
                if (!peer.Player.IsDead) SendCorrection(peer);
                BroadcastBoats(session);
            }
            else if (peer.Player.InBoat)
            {
                peer.WasInBoat = true;
            }
            if (peer.Player.IsDead)
            {
                if (peer.Visual != null) peer.Visual.Flags |= PlayerPoseFlags.Dead;
                if (peer.LastKnownHealth > 0)
                {
                    peer.LastKnownHealth = 0;
                    peer.Sleeping = false;
                    session.Boats.DismountRemote(peer.ConnectionId, peer.Player);
                    DropPeerDeathInventory(session, peer);
                    peer.VitalsDirty = true;
                }
                continue;
            }

            if (session.Items.PickupForRemote(peer.Player, peer.Inventory))
                peer.InventoryDirty = true;

            if (peer.Player.Creative)
            {
                peer.Player.Breath.Reset();
                peer.Player.Burning.Reset();
                peer.TouchingCactus = false;
                peer.CactusSeconds = 0;
                peer.LavaSeconds = 0;
                peer.DepthHeat.Reset();
            }
            else
            {
                peer.Player.Breath.Update(peer.Player, session.World, dt);

                if (!EnvironmentalHazards.CactusSideContact(session.World, peer.Player.Bounds))
                {
                    peer.TouchingCactus = false;
                    peer.CactusSeconds = 0;
                }
                else
                {
                    if (!peer.TouchingCactus) peer.Player.TakeDamage(1, false);
                    peer.TouchingCactus = true;
                    peer.CactusSeconds += dt;
                    while (peer.CactusSeconds >= EnvironmentalHazards.CactusDamageInterval - 1e-7 && !peer.Player.IsDead)
                    {
                        peer.CactusSeconds = Math.Max(0, peer.CactusSeconds - EnvironmentalHazards.CactusDamageInterval);
                        peer.Player.TakeDamage(1, false);
                    }
                }

                bool woodArmorIgnite = DepthHeatSystem.IsHeatedDepth(peer.Player.AbsolutePosition.Y) && DepthHeatSystem.HasWoodArmor(peer.Player);
                int burnDamage = peer.Player.Burning.Update(session.World, peer.Player.Bounds, dt, externalIgnite: woodArmorIgnite);
                if (burnDamage > 0) peer.Player.TakeDamage(burnDamage, false);
                DepthHeatSystem.UpdatePlayerHeat(peer.Player, session.World, ref peer.DepthHeat, dt, out bool armorWorn);
                if (armorWorn) peer.InventoryDirty = true;

                if (peer.TeleporterCooldown > 0) peer.TeleporterCooldown = Math.Max(0, peer.TeleporterCooldown - dt);
                if (!peer.Sleeping && !peer.Player.IsDead)
                {
                    WorldPosition pAbs = peer.Player.AbsolutePosition;
                    Point3 underfoot = new((long)Math.Floor(pAbs.X), (int)Math.Floor(pAbs.Y - 0.08), (long)Math.Floor(pAbs.Z));
                    if (peer.TeleporterLatch.HasValue && underfoot != peer.TeleporterLatch.Value)
                        peer.TeleporterLatch = null;
                    double above = pAbs.Y - (underfoot.Y + 1.0);
                    if (peer.TeleporterCooldown <= 0 && !peer.TeleporterLatch.HasValue && above is >= -0.05 and <= 0.25
                        && session.World.IsLoaded(underfoot)
                        && session.World.GetBlock(underfoot.X, underfoot.Y, underfoot.Z) == SubterraneanContent.TeleporterBlock
                        && session.World.Teleporters.TryGetPartner(underfoot, out Point3 partner, out _))
                    {
                        var dest = new WorldPosition(partner.X + 0.5, partner.Y + 1.01, partner.Z + 0.5);
                        if (TeleportPeer(session, peer, dest, allowFluid: true))
                        {
                            peer.TeleporterCooldown = TeleporterController.ArrivalCooldownSeconds;
                            peer.TeleporterLatch = partner;
                        }
                    }
                }

                if (Lava.Intersects(session.World, peer.Player.Bounds))
                {
                    peer.Player.Burning.Restore(new BurningState(BurningStatus.Duration, 0));
                    peer.LavaSeconds += dt;
                    while (peer.LavaSeconds >= 0.5 && !peer.Player.IsDead)
                    {
                        peer.LavaSeconds -= 0.5;
                        peer.Player.TakeDamage(1, false);
                    }
                }
                else peer.LavaSeconds = 0;

                if (peer.Player.AbsolutePosition.Y < session.World.MinY - 12)
                    peer.Player.TakeDamage(4.0, invulnerability: true, bypassArmor: true);
            }

            if (Math.Abs(peer.Player.HealthValue - peer.LastKnownHealth) > 1e-6)
            {
                peer.LastKnownHealth = peer.Player.HealthValue;
                if (peer.Player.IsDead)
                {
                    peer.Sleeping = false;
                    DropPeerDeathInventory(session, peer);
                }
                peer.VitalsDirty = true;
            }
            else if (Math.Abs(peer.Player.Breath.Remaining - peer.LastSyncedBreath) >= 0.25
                || Math.Abs(peer.Player.Burning.Remaining - peer.LastSyncedBurning) >= 0.25)
            {
                peer.VitalsDirty = true;
            }
        }
    }

    private void DropPeerDeathInventory(GameSession session, RemotePlayerSession peer)
    {
        using var originScope = session.World.TemporaryOrigin(peer.Player.AbsolutePosition);
        ReturnPeerInterfaceItems(session, peer);
        Vector3 center = peer.Player.Position + Vector3.Up * 0.5f;
        for (int i = 0; i < Inventory.SlotCount; i++)
        {
            var s = peer.Inventory[i];
            if (s.IsEmpty) continue;
            if (session.Items.TrySpawn(s, center, 0.35f)) peer.Inventory.SetSlot(i, default);
        }
        for (int a = 0; a < Inventory.EquipmentSlotCount; a++)
        {
            var s = peer.Inventory.Equipped(a);
            if (s.IsEmpty) continue;
            if (session.Items.TrySpawn(s, center, 0.35f)) peer.Inventory.SetEquipment(a, default);
        }
        peer.InventoryDirty = true;
    }

    private void SendCorrection(RemotePlayerSession peer)
    {
        var correction = new PlayerCorrectionPacket(peer.LastInputSequence, peer.Player.AbsolutePosition, peer.Player.HealthValue, peer.Player.IsDead);
        EnqueueControl(peer, MessageType.WorldState, MultiplayerCodec.EncodePlayerCorrection(correction));
    }

    private bool SendVitals(RemotePlayerSession peer, bool respawned, WorldPosition position)
    {
        peer.LastSyncedBreath = peer.Player.Breath.Remaining;
        peer.LastSyncedBurning = peer.Player.Burning.Remaining;
        var pkt = new PlayerVitalsPacket(peer.Player.HealthValue, peer.Player.IsDead, (float)peer.Player.Breath.Remaining,
            (float)peer.Player.Burning.Remaining, respawned, position);
        EnqueueControl(peer, MessageType.WorldState, MultiplayerCodec.EncodePlayerVitals(pkt));
        return true;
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
            peer.PlayerSettings.GameMode, session.Player.Settings.Difficulty, session.World.Seasons.Current));
        EnqueueControl(peer, MessageType.WorldState, bytes);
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
}
