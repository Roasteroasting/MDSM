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
    private uint AllocateEntityId()
    {
        uint start = _nextEntityId;
        for (int tries = 0; tries < 4096; tries++)
        {
            uint candidate = _nextEntityId < uint.MaxValue ? _nextEntityId++ : MultiplayerCodec.WorldEntityIdStart;
            if (candidate < MultiplayerCodec.WorldEntityIdStart) candidate = MultiplayerCodec.WorldEntityIdStart;
            if (_attachedSession == null || !IsEntityIdLive(_attachedSession, candidate))
                return candidate;
            if (_nextEntityId == start) break;
        }
        return _nextEntityId < uint.MaxValue ? _nextEntityId++ : MultiplayerCodec.WorldEntityIdStart;
    }

    private static bool IsEntityIdLive(GameSession session, uint id)
    {
        if (session.Mobs.FindByNetworkId(id) != null) return true;
        if (session.Hostiles.FindByNetworkId(id) != null) return true;
        var drops = session.Items.Entities;
        for (int i = 0; i < drops.Count; i++) if (drops[i].NetworkId == id) return true;
        var arrows = session.Projectiles.Arrows;
        for (int i = 0; i < arrows.Count; i++) if (session.Projectiles.GetNetworkId(i) == id) return true;
        var falling = session.World.Gravity.Active;
        for (int i = 0; i < falling.Count; i++) if (falling[i].NetworkId == id) return true;
        return false;
    }

    private uint EnsureMobId(PassiveMob mob)
    {
        if (mob.NetworkId < MultiplayerCodec.WorldEntityIdStart) mob.NetworkId = AllocateEntityId();
        return mob.NetworkId;
    }

    private uint EnsureDropId(DroppedItem drop)
    {
        if (drop.NetworkId < MultiplayerCodec.WorldEntityIdStart) drop.NetworkId = AllocateEntityId();
        return drop.NetworkId;
    }

    private uint EnsureProjectileId(Projectiles projectiles, int index)
    {
        uint id = projectiles.GetNetworkId(index);
        if (id < MultiplayerCodec.WorldEntityIdStart)
        {
            id = AllocateEntityId();
            projectiles.SetNetworkId(index, id);
        }
        return id;
    }

    private void HandleAttackEntity(GameSession session, RemotePlayerSession peer, AttackEntityRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead || peer.AttackCooldown > 0) return;
        using var originScope = session.World.TemporaryOrigin(peer.Player.AbsolutePosition);
        peer.Inventory.SelectedSlot = req.HotbarSlot;
        ItemStack tool = peer.Inventory.Selected;
        int damage = Items.Get(tool.Item).AttackDamage;
        bool creative = peer.Player.Settings.GameMode == GameMode.Creative;

        if (req.EntityId < MultiplayerCodec.WorldEntityIdStart)
        {
            if (!PvpEnabled || req.EntityId == peer.ConnectionId) return;
            Player victim = null;
            RemotePlayerSession victimPeer = null;
            if (req.EntityId == 0) victim = session.Player;
            else if (_peers.TryGetValue(req.EntityId, out var found) && found.Joined) { victimPeer = found; victim = found.Player; }
            if (victim == null || victim.IsDead || victim.Creative) return;
            WorldPosition attackerAbs = peer.Player.AbsolutePosition;
            WorldPosition victimAbs = victim.AbsolutePosition;
            double eyeY = attackerAbs.Y + (peer.Player.Crouching ? Player.CrouchingEyeHeight : Player.StandingEyeHeight);
            double dx = attackerAbs.X - victimAbs.X, dy = eyeY - (victimAbs.Y + 1.0), dz = attackerAbs.Z - victimAbs.Z;
            if (dx * dx + dy * dy + dz * dz > (double)MaximumInteractReach * MaximumInteractReach) return;
            int hitDamage = damage > 0 ? damage : 1;
            if (victim.TakeDamage(hitDamage, invulnerability: true, bypassArmor: false, invulnerabilitySeconds: 0.35))
            {
                peer.AttackCooldown = CombatController.CooldownFor(tool.Item);
                int peerY = (int)Math.Floor(peer.Player.AbsolutePosition.Y);
                if (!creative && (MiningRules.Wears(tool) || (DepthHeatSystem.IsWoodTool(tool.Item) && DepthHeatSystem.IsHeatedDepth(peerY)))) { peer.Inventory.WearSelectedAtDepth(peerY); peer.InventoryDirty = true; }
                if (victimPeer != null)
                {
                    if (victimPeer.Visual != null)
                        victimPeer.Visual.Flags |= PlayerPoseFlags.Hurt | (victimPeer.Player.IsDead ? PlayerPoseFlags.Dead : PlayerPoseFlags.None);
                    if (victimPeer.Player.IsDead) DropPeerDeathInventory(session, victimPeer);
                    victimPeer.InventoryDirty = true;
                    victimPeer.VitalsDirty = true;
                }
            }
            return;
        }

        PassiveMob target = session.Mobs.FindByNetworkId(req.EntityId) ?? session.Hostiles.FindByNetworkId(req.EntityId);
        if (target == null || target.IsDead) return;

        Vector3 eye = peer.Player.EyePosition;
        if (Vector3.DistanceSquared(eye, target.Position + Vector3.Up * (target.Definition.Height * 0.5f)) > MaximumInteractReach * MaximumInteractReach)
            return;

        bool hit = MobDefinitions.IsHostile(target.Species)
            ? session.Hostiles.Hit(target, damage > 0 ? damage : _dropRandom.Next(1, 3), eye, session.Items)
            : damage > 0 ? session.Mobs.Hit(target, damage, eye, session.Items, true, creative) : session.Mobs.Punch(target, eye, session.Items, creative);
        if (hit)
        {
            float igniteSeconds = Items.Get(tool.Item).IgniteSeconds;
            if (igniteSeconds > 0f && !target.IsDead && !target.HasImmunity(MobImmunities.Fire))
                target.Burning.Ignite(igniteSeconds);
            peer.AttackCooldown = CombatController.CooldownFor(tool.Item);
            int peerY = (int)Math.Floor(peer.Player.AbsolutePosition.Y);
            if (!creative && (MiningRules.Wears(tool) || (DepthHeatSystem.IsWoodTool(tool.Item) && DepthHeatSystem.IsHeatedDepth(peerY))))
            {
                peer.Inventory.WearSelectedAtDepth(peerY);
                peer.InventoryDirty = true;
            }
        }
    }

    internal void NotifyProjectileHitPlayer(GameSession session, Player victim, ProjectileKind kind)
    {
        if (victim == null || ReferenceEquals(victim, session.Player)) return;
        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || !ReferenceEquals(peer.Player, victim)) continue;
            if (peer.Visual != null)
                peer.Visual.Flags |= PlayerPoseFlags.Hurt | (peer.Player.IsDead ? PlayerPoseFlags.Dead : PlayerPoseFlags.None);
            if (peer.Player.IsDead)
            {
                peer.LastKnownHealth = 0;
                peer.Sleeping = false;
                DropPeerDeathInventory(session, peer);
                peer.InventoryDirty = true;
            }
            else if (kind == ProjectileKind.Arrow)
            {
                peer.LastKnownHealth = peer.Player.HealthValue;
                peer.InventoryDirty = true;
            }
            peer.VitalsDirty = true;
            if (!peer.Player.IsDead && !peer.Player.InBoat)
            {
                peer.KnockbackHoldSeconds = 0.18;
                SendCorrection(peer);
            }
            break;
        }
    }

    internal void NotifyWildlifeHitPlayer(GameSession session, Player victim, int damage, Vector3 origin)
    {
        if (victim == null || victim.IsDead || victim.Creative || ReferenceEquals(victim, session.Player)) return;
        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || !ReferenceEquals(peer.Player, victim)) continue;
            if (!victim.TakeDamage(damage, true)) break;
            if (!victim.InBoat)
            {
                Vector3 push = victim.Position - origin;
                push.Y = 0;
                if (push.LengthSquared() > 0.0001f) push = Vector3.Normalize(push);
                victim.ApplyProjectileKnockback(session.World, push, 0.45f, 3.2f);
                peer.KnockbackHoldSeconds = 0.18;
                SendCorrection(peer);
            }
            if (peer.Visual != null)
                peer.Visual.Flags |= PlayerPoseFlags.Hurt | (victim.IsDead ? PlayerPoseFlags.Dead : PlayerPoseFlags.None);
            if (victim.IsDead)
            {
                peer.LastKnownHealth = 0;
                peer.Sleeping = false;
                DropPeerDeathInventory(session, peer);
            }
            else peer.LastKnownHealth = victim.HealthValue;
            peer.InventoryDirty = true;
            peer.VitalsDirty = true;
            break;
        }
    }

    private void HandleInteractEntity(GameSession session, RemotePlayerSession peer, InteractEntityRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead) return;
        using var originScope = session.World.TemporaryOrigin(peer.Player.AbsolutePosition);
        peer.Inventory.SelectedSlot = req.HotbarSlot;
        PassiveMob target = session.Mobs.FindByNetworkId(req.EntityId);
        if (target == null || target.IsDead) return;
        if (Vector3.DistanceSquared(peer.Player.EyePosition, target.Position + Vector3.Up * (target.Definition.Height * 0.5f)) > MaximumInteractReach * MaximumInteractReach)
            return;

        ItemId held = peer.Inventory.Selected.Item;
        bool creative = peer.Player.Settings.GameMode == GameMode.Creative;
        if (target.Species == MobSpecies.Slime && session.Mobs.TryInteractSlime(target, peer.Inventory, creative))
        {
            peer.InventoryDirty = true;
            return;
        }
        if (target.Species == MobSpecies.DesertFox && target.MouthItem != default && held != Items.Lead)
        {
            if (session.Mobs.TryTakeFoxItem(target, peer.Inventory, session.Items)) peer.InventoryDirty = true;
            return;
        }
        if (held == Items.Shears && target.Species == MobSpecies.Sheep)
        {
            if (session.Mobs.TryShear(target, peer.Inventory, session.Items)) peer.InventoryDirty = true;
            return;
        }
        if (held == Items.Bucket && target.Species is MobSpecies.Cow or MobSpecies.MountainGoat)
        {
            if (session.Mobs.TryMilk(target, peer.Inventory)) peer.InventoryDirty = true;
            return;
        }
        if (PassiveMobPopulation.IsBreedingFood(held) && PassiveMobPopulation.BreedingFood(target.Species, held))
        {
            if (session.Mobs.Feed(target, peer.Inventory)) peer.InventoryDirty = true;
            return;
        }
        if (held == Items.Lead || held == default)
        {
            if (target.Leash.OwnsLead)
            {
                if (session.Mobs.TryUnleash(target, peer.Inventory, session.Items)) peer.InventoryDirty = true;
            }
            else if (held == Items.Lead && session.Mobs.TryLeash(target, peer.Inventory, peer.ConnectionId))
            {
                peer.InventoryDirty = true;
            }
        }
    }

    private void ReplicateWorldEntities(GameSession session)
    {
        if (_visuals.Count == 0) return;
        uint tick = _broadcastTick;

        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || peer.Player == null) continue;
            using var originScope = session.World.TemporaryOrigin(peer.Player.AbsolutePosition);
            WorldPosition center = peer.Player.AbsolutePosition;
            _liveEntityScratch.Clear();

            for (int i = 0; i < session.Mobs.Entities.Count; i++)
                SyncMobToPeer(peer, session.Mobs.Entities[i], hostile: false, center, tick);

            for (int i = 0; i < session.Hostiles.Entities.Count; i++)
                SyncMobToPeer(peer, session.Hostiles.Entities[i], hostile: true, center, tick);

            for (int i = 0; i < session.Items.Entities.Count; i++)
            {
                var drop = session.Items.Entities[i];
                if (drop.Count <= 0) continue;
                WorldPosition pos = drop.AbsolutePosition;
                double distSq = HorizontalDistanceSq(pos, center);
                uint id = EnsureDropId(drop);
                bool tracked = peer.TrackedEntities.Contains(id);
                if (distSq > (tracked ? EntityDespawnRadius * EntityDespawnRadius : EntityInterestRadius * EntityInterestRadius)) continue;
                _liveEntityScratch.Add(id);
                float phase = drop.RenderPhase(1f);
                if (!tracked)
                {
                    EnqueueControl(peer, MessageType.EntityLifecycle,
                        MultiplayerCodec.EncodeDropSpawn(new DropSpawnPacket(id, drop.Stack, pos, phase)));
                    peer.TrackedEntities.Add(id);
                    peer.SentEntities[id] = new(pos, 0, phase, WorldEntityFlags.None, 0, (byte)Math.Clamp(drop.Count, 1, 64));
                }
                else
                {
                    var snap = new WorldEntitySnapshot(pos, 0, phase, WorldEntityFlags.None, 0, (byte)Math.Clamp(drop.Count, 1, 64));
                    if (!peer.SentEntities.TryGetValue(id, out var prev) || DropChanged(prev, snap))
                    {
                        if (_server.Send(peer.ConnectionId, MessageType.EntityState,
                            MultiplayerCodec.EncodeWorldEntityState(new WorldEntityStatePacket(tick, id, pos, 0, phase, WorldEntityFlags.None, 0, snap.Count))))
                            peer.SentEntities[id] = snap;
                    }
                }
            }

            for (int i = 0; i < session.Projectiles.Arrows.Count; i++)
            {
                var arrow = session.Projectiles.Arrows[i];
                WorldPosition pos = arrow.Global ?? session.World.AbsolutePosition(arrow.Position);
                double distSq = HorizontalDistanceSq(pos, center);
                uint id = EnsureProjectileId(session.Projectiles, i);
                bool tracked = peer.TrackedEntities.Contains(id);
                if (distSq > (tracked ? EntityDespawnRadius * EntityDespawnRadius : EntityInterestRadius * EntityInterestRadius)) continue;
                _liveEntityScratch.Add(id);
                if (!tracked)
                {
                    EnqueueControl(peer, MessageType.EntityLifecycle,
                        MultiplayerCodec.EncodeProjectileSpawn(new ProjectileSpawnPacket(id, arrow.Kind, arrow.Hostile, pos, arrow.Velocity.X, arrow.Velocity.Y, arrow.Velocity.Z)));
                    peer.TrackedEntities.Add(id);
                    peer.SentEntities[id] = new(pos, 0, 0, WorldEntityFlags.None, 0, 1);
                }
                else
                {
                    var snap = new WorldEntitySnapshot(pos, 0, 0, WorldEntityFlags.None, 0, 1);
                    if (!peer.SentEntities.TryGetValue(id, out var prev) || DistanceSq(prev.Position, pos) > 0.01)
                    {
                        if (_server.Send(peer.ConnectionId, MessageType.EntityState,
                            MultiplayerCodec.EncodeWorldEntityState(new WorldEntityStatePacket(tick, id, pos, 0, 0, WorldEntityFlags.None, 0, 1))))
                            peer.SentEntities[id] = snap;
                    }
                }
            }

            for (int i = 0; i < session.World.Gravity.Active.Count; i++)
            {
                var fb = session.World.Gravity.Active[i];
                var pos = new WorldPosition(fb.X + 0.5, fb.Y, fb.Z + 0.5);
                double distSq = HorizontalDistanceSq(pos, center);
                if (fb.NetworkId < MultiplayerCodec.WorldEntityIdStart) fb.NetworkId = AllocateEntityId();
                uint id = fb.NetworkId;
                bool tracked = peer.TrackedEntities.Contains(id);
                if (distSq > (tracked ? EntityDespawnRadius * EntityDespawnRadius : EntityInterestRadius * EntityInterestRadius)) continue;
                _liveEntityScratch.Add(id);
                if (!tracked)
                {
                    EnqueueControl(peer, MessageType.EntityLifecycle,
                        MultiplayerCodec.EncodeFallingSpawn(new FallingSpawnPacket(id, RuntimeContent.Key(fb.Block).Value, pos)));
                    peer.TrackedEntities.Add(id);
                    peer.SentEntities[id] = new(pos, 0, 0, WorldEntityFlags.None, 0, 1);
                }
                else
                {
                    var snap = new WorldEntitySnapshot(pos, 0, 0, WorldEntityFlags.None, 0, 1);
                    if (!peer.SentEntities.TryGetValue(id, out var prev) || DistanceSq(prev.Position, pos) > 0.0025)
                    {
                        if (_server.Send(peer.ConnectionId, MessageType.EntityState,
                            MultiplayerCodec.EncodeWorldEntityState(new WorldEntityStatePacket(tick, id, pos, 0, 0, WorldEntityFlags.None, 0, 1))))
                            peer.SentEntities[id] = snap;
                    }
                }
            }

            _removeEntityScratch.Clear();
            foreach (uint trackedId in peer.TrackedEntities)
                if (!_liveEntityScratch.Contains(trackedId)) _removeEntityScratch.Add(trackedId);
            foreach (uint removeId in _removeEntityScratch)
            {
                EnqueueControl(peer, MessageType.EntityLifecycle, MultiplayerCodec.EncodeEntityRemoved(removeId));
                peer.TrackedEntities.Remove(removeId);
                peer.SentEntities.Remove(removeId);
            }
        }
    }

    private void SyncMobToPeer(RemotePlayerSession peer, PassiveMob mob, bool hostile, WorldPosition center, uint tick)
    {
        if (mob.IsDead) return;
        WorldPosition pos = mob.AbsolutePosition;
        double distSq = HorizontalDistanceSq(pos, center);
        uint id = EnsureMobId(mob);
        bool tracked = peer.TrackedEntities.Contains(id);
        if (distSq > (tracked ? EntityDespawnRadius * EntityDespawnRadius : EntityInterestRadius * EntityInterestRadius)) return;
        _liveEntityScratch.Add(id);

        var flags = (mob.Walking ? WorldEntityFlags.Walking : WorldEntityFlags.None)
            | (mob.HurtSeconds > 0.01f ? WorldEntityFlags.Hurt : WorldEntityFlags.None)
            | (mob.Sheared ? WorldEntityFlags.Sheared : WorldEntityFlags.None)
            | (mob.Baby ? WorldEntityFlags.Baby : WorldEntityFlags.None)
            | (mob.DiscontentSeconds > 0.01f ? WorldEntityFlags.Discontent : WorldEntityFlags.None)
            | (hostile ? WorldEntityFlags.Hostile : WorldEntityFlags.None);
        short health = (short)Math.Clamp(mob.Health, 0, short.MaxValue);
        byte meta = mob.Species == MobSpecies.DesertFox ? PassiveMob.EncodeFoxMouthItem(mob.MouthItem) : (byte)1;

        if (!tracked)
        {
            EnqueueControl(peer, MessageType.EntityLifecycle,
                MultiplayerCodec.EncodeMobSpawn(new MobSpawnPacket(id, mob.Species, pos, mob.Yaw, health, flags)));
            peer.TrackedEntities.Add(id);
            peer.SentEntities[id] = new(pos, mob.Yaw, mob.WalkPhase, flags, health, meta);
            if (meta != 1)
                _server.Send(peer.ConnectionId, MessageType.EntityState,
                    MultiplayerCodec.EncodeWorldEntityState(new WorldEntityStatePacket(tick, id, pos, mob.Yaw, mob.WalkPhase, flags, health, meta)));
        }
        else
        {
            var snap = new WorldEntitySnapshot(pos, mob.Yaw, mob.WalkPhase, flags, health, meta);
            if (!peer.SentEntities.TryGetValue(id, out var prev) || MobChanged(prev, snap))
            {
                if (_server.Send(peer.ConnectionId, MessageType.EntityState,
                    MultiplayerCodec.EncodeWorldEntityState(new WorldEntityStatePacket(tick, id, pos, mob.Yaw, mob.WalkPhase, flags, health, meta))))
                    peer.SentEntities[id] = snap;
            }
        }
    }

    private static bool MobChanged(WorldEntitySnapshot prev, WorldEntitySnapshot next)
        => DistanceSq(prev.Position, next.Position) > 0.0025
        || MathF.Abs(prev.Yaw - next.Yaw) > 0.04f
        || prev.Flags != next.Flags
        || prev.Health != next.Health
        || prev.Count != next.Count;

    private static bool DropChanged(WorldEntitySnapshot prev, WorldEntitySnapshot next)
        => DistanceSq(prev.Position, next.Position) > 0.0025 || prev.Count != next.Count;

    private static double HorizontalDistanceSq(WorldPosition a, WorldPosition b)
    {
        double dx = a.X - b.X, dz = a.Z - b.Z;
        return dx * dx + dz * dz;
    }

    private static double DistanceSq(WorldPosition a, WorldPosition b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }

    internal (Player Player, Vector3 Movement, bool Crouch) GetRemoteBoatInput(uint peerId)
    {
        if (_peers.TryGetValue(peerId, out var peer) && peer.Joined && peer.Player != null)
            return (peer.Player, peer.BoatMovement, peer.BoatCrouch);
        return (null, Vector3.Zero, false);
    }

    private void HandleBoatAction(GameSession session, RemotePlayerSession peer, BoatActionRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead) return;
        peer.Inventory.SelectedSlot = req.HotbarSlot;
        using var originScope = session.World.TemporaryOrigin(peer.Player.AbsolutePosition);
        switch (req.Kind)
        {
            case BoatActionKind.Place:
                if (peer.Inventory.Selected.Item != BoatContent.WoodenBoat) return;
                Vector3 dir = new(req.X, req.Y, req.Z);
                if (dir.LengthSquared() < 0.0001f) return;
                dir.Normalize();
                if (session.Boats.TryPlace(peer.Inventory, peer.Player.EyePosition, dir, req.Yaw, peer.Player.Creative, out _))
                {
                    peer.InventoryDirty = true;
                    BroadcastBoats(session);
                }
                break;
            case BoatActionKind.ToggleMount:
                Boat target = session.Boats.FindByNetworkId(req.BoatId);
                if (target != null && Vector3.DistanceSquared(peer.Player.EyePosition, target.Position) <= MaximumInteractReach * MaximumInteractReach)
                {
                    bool wasInBoat = peer.Player.InBoat;
                    if (session.Boats.TryToggleRemoteRider(peer.ConnectionId, peer.Player, target))
                    {
                        peer.BoatMovement = Vector3.Zero;
                        peer.BoatCrouch = false;
                        peer.WasInBoat = peer.Player.InBoat;
                        if (wasInBoat && !peer.Player.InBoat) SendCorrection(peer);
                        BroadcastBoats(session);
                    }
                }
                break;
            case BoatActionKind.Hit:
                if (peer.AttackCooldown > 0) return;
                Boat hitBoat = session.Boats.FindByNetworkId(req.BoatId);
                if (hitBoat != null && Vector3.DistanceSquared(peer.Player.EyePosition, hitBoat.Position) <= MaximumInteractReach * MaximumInteractReach)
                {
                    if (session.Boats.TryHit(hitBoat, session.Items, peer.Inventory.Selected, peer.Player.Creative, session.Player))
                    {
                        peer.AttackCooldown = CombatController.CooldownFor(peer.Inventory.Selected.Item);
                        BroadcastBoats(session);
                    }
                }
                break;
            case BoatActionKind.Steer:
                if (!peer.Player.InBoat) break;
                peer.BoatMovement = new Vector3(Math.Clamp(req.X, -1f, 1f), 0, Math.Clamp(req.Z, -1f, 1f));
                peer.BoatCrouch |= req.Flag;
                peer.LastBoatSteerAge = 0;
                break;
        }
    }

    private void BroadcastBoats(GameSession session)
    {
        if (_peers.Count == 0) return;
        var all = session.Boats.Entities;
        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || peer.Player == null) continue;
            _boatSnapshotScratch.Clear();
            WorldPosition center = peer.Player.AbsolutePosition;
            for (int i = 0; i < all.Count && _boatSnapshotScratch.Count < 22; i++)
            {
                var b = all[i];
                if (b.Broken || !MultiplayerCodec.ValidPosition(b.AbsolutePosition)) continue;
                if (HorizontalDistanceSq(center, b.AbsolutePosition) > 128.0 * 128.0 && b.RiderPeerId != peer.ConnectionId) continue;
                uint rider = b.HasLocalRider ? uint.MaxValue : b.RiderPeerId;
                _boatSnapshotScratch.Add(new(b.NetworkId, b.AbsolutePosition, b.Yaw, b.DamageTaken, b.HurtTime, rider));
            }
            if (_boatSnapshotScratch.Count == 0 && !peer.HadBoats) continue;
            if (_server.Send(peer.ConnectionId, MessageType.WorldState, MultiplayerCodec.EncodeBoatStates(_boatSnapshotScratch.ToArray())))
                peer.HadBoats = _boatSnapshotScratch.Count > 0;
        }
    }

    private void BroadcastTnt(GameSession session)
    {
        if (_peers.Count == 0) return;
        var all = session.Tnt.Active;
        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || peer.Player == null) continue;
            _tntSnapshotScratch.Clear();
            WorldPosition center = peer.Player.AbsolutePosition;
            for (int i = 0; i < all.Count && _tntSnapshotScratch.Count < 24; i++)
            {
                var t = all[i];
                if (t.Detonated || !MultiplayerCodec.ValidPosition(t.AbsolutePosition)) continue;
                if (HorizontalDistanceSq(center, t.AbsolutePosition) > 128.0 * 128.0) continue;
                _tntSnapshotScratch.Add(new(t.NetworkId, t.AbsolutePosition, t.FuseSeconds));
            }
            if (_tntSnapshotScratch.Count == 0 && !peer.HadTnt) continue;
            if (_server.Send(peer.ConnectionId, MessageType.WorldState, MultiplayerCodec.EncodeTntStates(_tntSnapshotScratch.ToArray())))
                peer.HadTnt = _tntSnapshotScratch.Count > 0;
        }
    }
}
