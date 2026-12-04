using System;
using System.Collections.Generic;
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

internal readonly record struct WorldEntitySnapshot(WorldPosition Position, float Yaw, float WalkPhase, WorldEntityFlags Flags, short Health, byte Count);

public sealed partial class MultiplayerHost
{
    public const double EntityInterestRadius = 64.0;
    public const double EntityDespawnRadius = 72.0;
    public const double ContainerRefreshInterval = 0.15;

    private uint _nextEntityId = MultiplayerCodec.WorldEntityIdStart;
    private double _containerRefreshElapsed;
    private readonly HashSet<uint> _liveEntityScratch = new();
    private readonly List<uint> _removeEntityScratch = new();

    private uint AllocateEntityId() => _nextEntityId < uint.MaxValue ? _nextEntityId++ : MultiplayerCodec.WorldEntityIdStart;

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

    private static Vector3 HorizontalForward(float yaw) => new(-MathF.Sin(yaw), 0, -MathF.Cos(yaw));

    private void NotifyContainerViewers(World world, Point3 cell)
    {
        BlockContainer target = world.Containers.View(cell);
        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || !peer.ContainerCell.HasValue) continue;
            BlockContainer peerView = world.Containers.View(peer.ContainerCell.Value);
            if (ReferenceEquals(peerView, target) || peer.ContainerCell.Value == cell)
                peer.ContainerDirty = true;
        }
    }

    private void ReturnPeerInterfaceItems(GameSession session, RemotePlayerSession peer)
    {
        if (peer.Player == null) return;
        Vector3 forward = HorizontalForward(peer.Yaw);
        if (!peer.InventoryInteraction.TryReturnCursor()
            && DropPlacement.TryFind(session.World, peer.Player, forward, !peer.Player.IsDead, out Vector3 cursorPos))
            peer.InventoryInteraction.TryDropCursor(session.Items, cursorPos, DroppedItems.DeliberatePickupDelay);

        for (int i = 0; i < peer.Crafting.SlotCount; i++)
        {
            ItemStack stack = peer.Crafting[i];
            if (stack.IsEmpty) continue;
            ItemStack remaining = peer.Inventory.Add(stack);
            peer.Crafting.SetSlot(i, remaining);
            if (!remaining.IsEmpty && DropPlacement.TryFind(session.World, peer.Player, forward, !peer.Player.IsDead, out Vector3 pos)
                && session.Items.TrySpawn(remaining, pos, DroppedItems.DeliberatePickupDelay))
                peer.Crafting.SetSlot(i, default);
        }
        peer.ContainerCell = null;
        peer.Crafting = new CraftingGrid(2);
    }

    private void HandleContainerOpen(GameSession session, RemotePlayerSession peer, ContainerOpenRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead || !WithinReach(session.World, peer, req.Cell)) return;
        BlockType block = session.World.GetBlock(req.Cell.X, req.Cell.Y, req.Cell.Z);
        if (block is BlockType.CraftingTable or BlockType.MetalworkingBench)
        {
            ReturnPeerInterfaceItems(session, peer);
            peer.Crafting = new CraftingGrid(3, block == BlockType.MetalworkingBench ? CraftingStation.Metalworking : CraftingStation.Standard);
            peer.InventoryDirty = true;
            return;
        }
        if (!BlockEntities.HasState(block) || GlassProcessing.IsVase(block)) return;
        ReturnPeerInterfaceItems(session, peer);
        session.World.Containers.Get(req.Cell);
        peer.ContainerCell = req.Cell;
        peer.PendingContainerOpen = true;
        peer.ContainerDirty = true;
        peer.InventoryDirty = true;
    }

    private void HandleInventoryAction(GameSession session, RemotePlayerSession peer, InventoryActionPacket action)
    {
        if (peer.Player == null || peer.Player.IsDead) return;
        Inventory inv = peer.Inventory;
        InventoryInteraction interaction = peer.InventoryInteraction;
        BlockContainer container = peer.ContainerCell.HasValue ? session.World.Containers.View(peer.ContainerCell.Value) : null;
        if (peer.ContainerCell.HasValue && container == null)
        {
            SendContainerClose(peer, peer.ContainerCell.Value);
            peer.ContainerCell = null;
        }

        bool creative = peer.Player.Settings.GameMode == GameMode.Creative;
        bool touchedContainer = false;

        switch (action.Kind)
        {
            case InventoryActionKind.SelectHotbar:
                if (action.Slot >= 0 && action.Slot < Inventory.HotbarSlots)
                {
                    inv.SelectedSlot = action.Slot;
                    peer.InventoryDirty = true;
                }
                break;

            case InventoryActionKind.OpenCrafting:
                byte width = action.Region is 2 or 3 ? action.Region : (byte)2;
                var station = Enum.IsDefined((CraftingStation)action.Flags) ? (CraftingStation)action.Flags : CraftingStation.Standard;
                ReturnPeerInterfaceItems(session, peer);
                peer.Crafting = new CraftingGrid(width, station);
                peer.InventoryDirty = true;
                break;

            case InventoryActionKind.CloseInterface:
                ReturnPeerInterfaceItems(session, peer);
                peer.InventoryDirty = true;
                break;

            case InventoryActionKind.Click:
            {
                bool right = (action.Flags & 1) != 0;
                if (action.Region == 0 && action.Slot >= 0 && action.Slot < Inventory.SlotCount)
                    interaction.Click(action.Slot, right);
                else if (action.Region == 1 && container == null && action.Slot >= 0 && action.Slot < peer.Crafting.SlotCount)
                    peer.Crafting.Click(action.Slot, interaction, right);
                else if (action.Region == 2 && container != null && action.Slot >= 0 && action.Slot < container.SlotCount)
                {
                    container.Click(action.Slot, interaction, right);
                    touchedContainer = true;
                }
                else if (action.Region == 3 && container == null && action.Slot >= 0 && action.Slot < 4)
                    inv.ClickEquipment(action.Slot, interaction, right);
                peer.InventoryDirty = true;
                break;
            }

            case InventoryActionKind.ShiftClick:
                if (action.Region == 0 && action.Slot >= 0 && action.Slot < Inventory.SlotCount)
                {
                    InventoryTransfers.FromPlayer(inv, interaction, peer.Crafting, container, action.Slot);
                    touchedContainer = container != null;
                }
                else if (action.Region == 1 && container == null && action.Slot >= 0 && action.Slot < peer.Crafting.SlotCount)
                    InventoryTransfers.FromCrafting(inv, interaction, peer.Crafting, action.Slot);
                else if (action.Region == 2 && container != null && action.Slot >= 0 && action.Slot < container.SlotCount)
                {
                    InventoryTransfers.FromContainer(inv, interaction, container, action.Slot);
                    touchedContainer = true;
                }
                else if (action.Region == 3 && container == null && action.Slot >= 0 && action.Slot < 4)
                    InventoryTransfers.FromEquipment(inv, interaction, action.Slot);
                else if (action.Region == 4 && container == null)
                    InventoryTransfers.Craft(inv, interaction, peer.Crafting);
                peer.InventoryDirty = true;
                break;

            case InventoryActionKind.DoubleClick:
            {
                bool hotbarOnly = (action.Flags & 1) != 0;
                if (interaction.Cursor.IsEmpty)
                {
                    if (action.Region == 0 && action.Slot >= 0 && action.Slot < Inventory.SlotCount && !inv[action.Slot].IsEmpty)
                        interaction.Click(action.Slot, false);
                    else if (action.Region == 1 && container == null && action.Slot >= 0 && action.Slot < peer.Crafting.SlotCount && !peer.Crafting[action.Slot].IsEmpty)
                        peer.Crafting.Click(action.Slot, interaction, false);
                    else if (action.Region == 2 && container != null && action.Slot >= 0 && action.Slot < container.SlotCount && !container[action.Slot].IsEmpty)
                    {
                        container.Click(action.Slot, interaction, false);
                        touchedContainer = true;
                    }
                }
                if (!interaction.Cursor.IsEmpty)
                {
                    InventoryTransfers.CollectToCursor(inv, interaction, peer.Crafting, container, action.Region, hotbarOnly);
                    if (container != null) touchedContainer = true;
                }
                peer.InventoryDirty = true;
                break;
            }

            case InventoryActionKind.CraftOutput:
                if (container == null)
                {
                    bool shift = (action.Flags & 1) != 0;
                    if (shift) InventoryTransfers.Craft(inv, interaction, peer.Crafting);
                    else peer.Crafting.TryCraft(interaction);
                    peer.InventoryDirty = true;
                }
                break;

            case InventoryActionKind.DropCursor:
            {
                bool whole = (action.Flags & 1) != 0;
                if (!interaction.Cursor.IsEmpty && DropPlacement.TryFind(session.World, peer.Player, HorizontalForward(peer.Yaw), true, out Vector3 dropPos))
                {
                    Vector3 toss = HorizontalForward(peer.Yaw) * 4.5f + Vector3.Up * 1.4f;
                    interaction.TryDropCursor(session.Items, dropPos, DroppedItems.DeliberatePickupDelay, whole, toss);
                    peer.InventoryDirty = true;
                }
                break;
            }

            case InventoryActionKind.DropHovered:
            {
                bool whole = (action.Flags & 1) != 0;
                if (!interaction.Cursor.IsEmpty)
                {
                    if (DropPlacement.TryFind(session.World, peer.Player, HorizontalForward(peer.Yaw), true, out Vector3 pos))
                        interaction.TryDropCursor(session.Items, pos, DroppedItems.DeliberatePickupDelay, whole, HorizontalForward(peer.Yaw) * 4.5f + Vector3.Up * 1.4f);
                }
                else
                {
                    ItemStack stack = action.Region switch
                    {
                        0 when action.Slot >= 0 && action.Slot < Inventory.SlotCount => inv[action.Slot],
                        1 when container == null && action.Slot >= 0 && action.Slot < peer.Crafting.SlotCount => peer.Crafting[action.Slot],
                        2 when container != null && action.Slot >= 0 && action.Slot < container.SlotCount => container[action.Slot],
                        3 when container == null && action.Slot >= 0 && action.Slot < 4 => inv.Equipped(action.Slot),
                        _ => default
                    };
                    if (!stack.IsEmpty && TryDropPeerStack(session, peer, stack, whole, out ItemStack remaining))
                    {
                        if (action.Region == 0) inv.SetSlot(action.Slot, remaining);
                        else if (action.Region == 1) peer.Crafting.SetSlot(action.Slot, remaining);
                        else if (action.Region == 2) { container.SetSlot(action.Slot, remaining); touchedContainer = true; }
                        else if (action.Region == 3) inv.SetEquipment(action.Slot, remaining);
                    }
                }
                peer.InventoryDirty = true;
                break;
            }

            case InventoryActionKind.CreativeGrant:
                if (creative && !string.IsNullOrEmpty(action.ItemKey) && RuntimeContent.TryItem(new ContentKey(action.ItemKey), out ItemId grantItem))
                {
                    CreativeCatalog.Grant(inv, grantItem, (action.Flags & 1) != 0);
                    peer.InventoryDirty = true;
                }
                break;

            case InventoryActionKind.DeleteCursor:
                if (creative)
                {
                    interaction.DeleteCursor();
                    peer.InventoryDirty = true;
                }
                break;

            case InventoryActionKind.SelectRecipe:
                if (container != null && AdvancedProcessing.Machine(container.Block))
                {
                    container.SelectRecipe(action.Argument);
                    touchedContainer = true;
                }
                break;
        }

        if (touchedContainer && peer.ContainerCell.HasValue)
            NotifyContainerViewers(session.World, peer.ContainerCell.Value);
    }

    private bool TryDropPeerStack(GameSession session, RemotePlayerSession peer, ItemStack stack, bool whole, out ItemStack remaining)
    {
        remaining = stack;
        if (stack.IsEmpty) return false;
        int amount = whole ? stack.Count : 1;
        Vector3 forward = HorizontalForward(peer.Yaw);
        if (!DropPlacement.TryFind(session.World, peer.Player, forward, true, out Vector3 pos)) return false;
        Vector3 toss = forward * 4.5f + Vector3.Up * 1.4f;
        if (!session.Items.TrySpawn(stack.WithCount(amount), pos, DroppedItems.DeliberatePickupDelay, toss)) return false;
        remaining = stack.WithCount(stack.Count - amount);
        return true;
    }

    private void HandleDropSelected(GameSession session, RemotePlayerSession peer, DropSelectedRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead) return;
        peer.Inventory.SelectedSlot = req.HotbarSlot;
        ItemStack stack = peer.Inventory[req.HotbarSlot];
        if (TryDropPeerStack(session, peer, stack, req.WholeStack, out ItemStack remaining))
        {
            peer.Inventory.SetSlot(req.HotbarSlot, remaining);
            peer.InventoryDirty = true;
        }
    }

    private void HandleEatItem(GameSession session, RemotePlayerSession peer, EatItemRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead) return;
        peer.Inventory.SelectedSlot = req.HotbarSlot;
        if (ItemUse.TryConsume(peer.Player, peer.Inventory, true, false))
        {
            peer.InventoryDirty = true;
            peer.VitalsDirty = true;
        }
    }

    private void HandleAttackEntity(GameSession session, RemotePlayerSession peer, AttackEntityRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead || peer.AttackCooldown > 0) return;
        peer.Inventory.SelectedSlot = req.HotbarSlot;
        PassiveMob target = session.Mobs.FindByNetworkId(req.EntityId) ?? session.Hostiles.FindByNetworkId(req.EntityId);
        if (target == null || target.IsDead) return;

        Vector3 eye = peer.Player.EyePosition;
        if (Vector3.DistanceSquared(eye, target.Position + Vector3.Up * (target.Definition.Height * 0.5f)) > MaximumInteractReach * MaximumInteractReach)
            return;

        ItemStack tool = peer.Inventory.Selected;
        int damage = Items.Get(tool.Item).AttackDamage;
        bool creative = peer.Player.Settings.GameMode == GameMode.Creative;
        bool hit = (int)target.Species >= 4
            ? session.Hostiles.Hit(target, damage > 0 ? damage : _dropRandom.Next(1, 3), eye, session.Items)
            : damage > 0 ? session.Mobs.Hit(target, damage, eye, session.Items) : session.Mobs.Punch(target, eye, session.Items);
        if (hit)
        {
            peer.AttackCooldown = CombatController.AttackCooldown;
            if (!creative && MiningRules.Wears(tool))
            {
                peer.Inventory.WearSelected();
                peer.InventoryDirty = true;
            }
        }
    }

    private void HandleProjectileFire(GameSession session, RemotePlayerSession peer, ProjectileFireRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead) return;
        peer.Inventory.SelectedSlot = req.HotbarSlot;
        Vector3 localOrigin = session.World.LocalPosition(req.Origin);
        if (Vector3.DistanceSquared(localOrigin, peer.Player.EyePosition) > 9f)
            localOrigin = peer.Player.EyePosition;
        var dir = new Vector3(req.DirX, req.DirY, req.DirZ);
        if (dir.LengthSquared() < 0.0001f) return;
        bool creative = peer.Player.Settings.GameMode == GameMode.Creative;
        bool fired = req.Kind == ProjectileKind.Snowball
            ? session.Projectiles.ThrowSnowball(peer.Inventory, localOrigin, dir, creative)
            : peer.Inventory.Selected.Item == Items.Bow && session.Projectiles.Shoot(peer.Inventory, localOrigin, dir, Math.Clamp(req.Power, 0.1f, 1f), peer.Inventory.Selected.InstanceId);
        if (fired) peer.InventoryDirty = true;
    }

    private void HandleRespawnRequest(GameSession session, RemotePlayerSession peer)
    {
        if (peer.Player == null || !peer.Player.IsDead) return;
        WorldPosition spawn = session.World.IsInfinite ? session.World.InfiniteSpawn : new WorldPosition(session.World.Spawn.X, session.World.Spawn.Y, session.World.Spawn.Z);
        peer.Player.Respawn(session.World);
        peer.Player.SetAbsolute(spawn);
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
            peer.Player.Settings = session.Player.Settings;
            if (peer.AttackCooldown > 0) peer.AttackCooldown = Math.Max(0, peer.AttackCooldown - dt);
            if (peer.Player.IsDead) continue;

            // Pickup nearby dropped items for this remote player.
            if (session.Items.PickupForRemote(peer.Player, peer.Inventory))
                peer.InventoryDirty = true;

            double beforeHealth = peer.Player.HealthValue;
            // Basic survival hazard checks for remote players (lava/fire/void/hostile proximity).
            if (!peer.Player.Creative)
            {
                if (peer.Player.AbsolutePosition.Y < -12)
                    peer.Player.TakeDamage(4.0, invulnerability: true, bypassArmor: true);
                else if (Lava.Intersects(session.World, peer.Player.Bounds))
                    peer.Player.TakeDamage(4.0, invulnerability: true, bypassArmor: false);
                else if (session.Player.Settings.Difficulty != Difficulty.Peaceful)
                {
                    foreach (var hostile in session.Hostiles.Entities)
                    {
                        if (hostile.IsDead) continue;
                        if (Vector3.DistanceSquared(hostile.Position, peer.Player.Position) < 2.25f)
                        {
                            peer.Player.TakeDamage(hostile.Species == MobSpecies.Zombie ? 3 : hostile.Species == MobSpecies.Spider ? 2 : 1);
                            break;
                        }
                    }
                }
            }

            if (Math.Abs(peer.Player.HealthValue - beforeHealth) > 1e-6)
            {
                if (peer.Player.IsDead) DropPeerDeathInventory(session, peer);
                peer.VitalsDirty = true;
            }
        }
    }

    private void DropPeerDeathInventory(GameSession session, RemotePlayerSession peer)
    {
        ReturnPeerInterfaceItems(session, peer);
        Vector3 center = peer.Player.Position + Vector3.Up * 0.5f;
        for (int i = 0; i < Inventory.SlotCount; i++)
        {
            var s = peer.Inventory[i];
            if (s.IsEmpty) continue;
            if (session.Items.TrySpawn(s, center, 0.35f)) peer.Inventory.SetSlot(i, default);
        }
        for (int a = 0; a < 4; a++)
        {
            var s = peer.Inventory.Equipped(a);
            if (s.IsEmpty) continue;
            if (session.Items.TrySpawn(s, center, 0.35f)) peer.Inventory.SetEquipment(a, default);
        }
        peer.InventoryDirty = true;
    }

    private void FlushPeerSyncs(GameSession session, double elapsedSeconds)
    {
        if (double.IsFinite(elapsedSeconds) && elapsedSeconds > 0)
            _containerRefreshElapsed += elapsedSeconds;
        bool periodicContainerRefresh = _containerRefreshElapsed >= ContainerRefreshInterval;
        if (periodicContainerRefresh) _containerRefreshElapsed = 0;

        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || peer.Player == null) continue;

            if (peer.InventoryDirty)
            {
                var batches = MultiplayerCodec.EncodeInventorySyncBatches(peer.Inventory, peer.InventoryInteraction, peer.Crafting);
                bool allSent = true;
                foreach (byte[] batch in batches)
                    if (!_server.Send(peer.ConnectionId, MessageType.WorldState, batch)) { allSent = false; break; }
                if (allSent) peer.InventoryDirty = false;
            }

            if (peer.VitalsDirty)
            {
                if (SendVitals(peer, respawned: false, position: peer.Player.AbsolutePosition))
                    peer.VitalsDirty = false;
            }

            if (peer.ContainerCell is Point3 cell)
            {
                BlockContainer container = session.World.Containers.View(cell);
                if (container == null || !WithinReach(session.World, peer, cell))
                {
                    SendContainerClose(peer, cell);
                    peer.ContainerCell = null;
                    peer.ContainerDirty = false;
                    peer.PendingContainerOpen = false;
                }
                else if (peer.ContainerDirty || periodicContainerRefresh)
                {
                    var batches = MultiplayerCodec.EncodeContainerSyncBatches(container, peer.PendingContainerOpen);
                    bool allSent = true;
                    foreach (byte[] batch in batches)
                        if (!_server.Send(peer.ConnectionId, MessageType.WorldState, batch)) { allSent = false; break; }
                    if (allSent)
                    {
                        peer.ContainerDirty = false;
                        peer.PendingContainerOpen = false;
                    }
                }
            }
        }
    }

    private bool SendVitals(RemotePlayerSession peer, bool respawned, WorldPosition position)
    {
        var pkt = new PlayerVitalsPacket(peer.Player.HealthValue, peer.Player.IsDead, (float)peer.Player.Breath.Remaining,
            (float)peer.Player.Burning.Remaining, respawned, position);
        return _server.Send(peer.ConnectionId, MessageType.WorldState, MultiplayerCodec.EncodePlayerVitals(pkt));
    }

    private void SendContainerClose(RemotePlayerSession peer, Point3 cell)
        => _server.Send(peer.ConnectionId, MessageType.WorldState, MultiplayerCodec.EncodeContainerClose(new ContainerClosePacket(cell)));

    private void ReplicateWorldEntities(GameSession session)
    {
        if (_visuals.Count == 0) return;
        uint tick = _broadcastTick;

        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || peer.Player == null) continue;
            WorldPosition center = peer.Player.AbsolutePosition;
            _liveEntityScratch.Clear();

            // 1. Passive mobs
            for (int i = 0; i < session.Mobs.Entities.Count; i++)
                SyncMobToPeer(peer, session.Mobs.Entities[i], hostile: false, center, tick);

            // 2. Hostile mobs
            for (int i = 0; i < session.Hostiles.Entities.Count; i++)
                SyncMobToPeer(peer, session.Hostiles.Entities[i], hostile: true, center, tick);

            // 3. Dropped items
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
                    if (_server.Send(peer.ConnectionId, MessageType.EntityLifecycle,
                        MultiplayerCodec.EncodeDropSpawn(new DropSpawnPacket(id, drop.Stack, pos, phase))))
                    {
                        peer.TrackedEntities.Add(id);
                        peer.SentEntities[id] = new(pos, 0, phase, WorldEntityFlags.None, 0, (byte)Math.Clamp(drop.Count, 1, 64));
                    }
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

            // 4. Projectiles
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
                    if (_server.Send(peer.ConnectionId, MessageType.EntityLifecycle,
                        MultiplayerCodec.EncodeProjectileSpawn(new ProjectileSpawnPacket(id, arrow.Kind, arrow.Hostile, pos, arrow.Velocity.X, arrow.Velocity.Y, arrow.Velocity.Z))))
                    {
                        peer.TrackedEntities.Add(id);
                        peer.SentEntities[id] = new(pos, 0, 0, WorldEntityFlags.None, 0, 1);
                    }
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

            // 5. Despawn removed or out-of-range entities
            _removeEntityScratch.Clear();
            foreach (uint trackedId in peer.TrackedEntities)
                if (!_liveEntityScratch.Contains(trackedId)) _removeEntityScratch.Add(trackedId);
            foreach (uint removeId in _removeEntityScratch)
            {
                if (_server.Send(peer.ConnectionId, MessageType.EntityLifecycle, MultiplayerCodec.EncodeEntityRemoved(removeId)))
                {
                    peer.TrackedEntities.Remove(removeId);
                    peer.SentEntities.Remove(removeId);
                }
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
            | (hostile ? WorldEntityFlags.Hostile : WorldEntityFlags.None);
        short health = (short)Math.Clamp(mob.Health, 0, short.MaxValue);

        if (!tracked)
        {
            if (_server.Send(peer.ConnectionId, MessageType.EntityLifecycle,
                MultiplayerCodec.EncodeMobSpawn(new MobSpawnPacket(id, mob.Species, pos, mob.Yaw, health, flags))))
            {
                peer.TrackedEntities.Add(id);
                peer.SentEntities[id] = new(pos, mob.Yaw, mob.WalkPhase, flags, health, 1);
            }
        }
        else
        {
            var snap = new WorldEntitySnapshot(pos, mob.Yaw, mob.WalkPhase, flags, health, 1);
            if (!peer.SentEntities.TryGetValue(id, out var prev) || MobChanged(prev, snap))
            {
                if (_server.Send(peer.ConnectionId, MessageType.EntityState,
                    MultiplayerCodec.EncodeWorldEntityState(new WorldEntityStatePacket(tick, id, pos, mob.Yaw, mob.WalkPhase, flags, health, 1))))
                    peer.SentEntities[id] = snap;
            }
        }
    }

    private static bool MobChanged(WorldEntitySnapshot prev, WorldEntitySnapshot next)
        => DistanceSq(prev.Position, next.Position) > 0.0025
        || MathF.Abs(prev.Yaw - next.Yaw) > 0.04f
        || prev.Flags != next.Flags
        || prev.Health != next.Health;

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
}
