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

    private static Vector3 HorizontalForward(float yaw) => new(MathF.Sin(yaw), 0, -MathF.Cos(yaw));

    private void NotifyContainerViewers(World world, Point3 cell)
    {
        BlockContainer target = world.Containers.View(cell);
        Point3 targetCell = target?.Cell ?? cell;
        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || !peer.ContainerCell.HasValue) continue;
            BlockContainer peerView = world.Containers.View(peer.ContainerCell.Value);
            if (peer.ContainerCell.Value == targetCell || peer.ContainerCell.Value == cell || (peerView != null && peerView.Cell == targetCell))
                peer.ContainerDirty = true;
        }
    }

    private void ReturnPeerInterfaceItems(GameSession session, RemotePlayerSession peer)
    {
        if (peer.Player == null) return;
        using var originScope = session.World.TemporaryOrigin(peer.Player.AbsolutePosition);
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
        BlockContainer opened = session.World.Containers.View(req.Cell) ?? session.World.Containers.Get(req.Cell);
        peer.ContainerCell = opened?.Cell ?? req.Cell;
        peer.PendingContainerOpen = true;
        peer.ContainerDirty = true;
        peer.InventoryDirty = true;
    }

    private void HandleInventoryAction(GameSession session, RemotePlayerSession peer, InventoryActionPacket action)
    {
        if (peer.Player == null || peer.Player.IsDead) return;
        using var originScope = session.World.TemporaryOrigin(peer.Player.AbsolutePosition);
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
                    inv.SelectedSlot = action.Slot;
                break;

            case InventoryActionKind.OpenCrafting:
            {
                var requestedStation = Enum.IsDefined((CraftingStation)action.Flags) ? (CraftingStation)action.Flags : CraftingStation.Standard;
                CraftingStation station = requestedStation == CraftingStation.Mortar && inv.Selected.Item == Items.MortarAndPestle
                    ? CraftingStation.Mortar
                    : CraftingStation.Standard;
                ReturnPeerInterfaceItems(session, peer);
                peer.Crafting = new CraftingGrid(2, station);
                peer.InventoryDirty = true;
                break;
            }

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
                if (creative && !string.IsNullOrEmpty(action.ItemKey) && ContentKey.TryCreate(action.ItemKey, out ContentKey grantKey) && RuntimeContent.TryItem(grantKey, out ItemId grantItem))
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

            case InventoryActionKind.QuickDelete:
                if (creative)
                {
                    if (!interaction.Cursor.IsEmpty)
                        interaction.DeleteCursor();
                    else if (action.Region == 0 && action.Slot >= 0 && action.Slot < Inventory.SlotCount)
                        inv.SetSlot(action.Slot, default);
                    else if (action.Region == 1 && container == null && action.Slot >= 0 && action.Slot < peer.Crafting.SlotCount)
                        peer.Crafting.SetSlot(action.Slot, default);
                    else if (action.Region == 2 && container != null && action.Slot >= 0 && action.Slot < container.SlotCount)
                    {
                        container.SetSlot(action.Slot, default);
                        touchedContainer = true;
                    }
                    else if (action.Region == 3 && container == null && action.Slot >= 0 && action.Slot < 4)
                        inv.SetEquipment(action.Slot, default);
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

            case InventoryActionKind.EquipSelected:
                if (action.Slot >= 0 && action.Slot < Inventory.HotbarSlots)
                {
                    inv.SelectedSlot = action.Slot;
                    if (inv.TryEquipSelectedArmor()) peer.InventoryDirty = true;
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
        using var originScope = session.World.TemporaryOrigin(peer.Player.AbsolutePosition);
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
        using var originScope = session.World.TemporaryOrigin(peer.Player.AbsolutePosition);
        peer.Inventory.SelectedSlot = req.HotbarSlot;
        ItemStack tool = peer.Inventory.Selected;
        int damage = Items.Get(tool.Item).AttackDamage;
        bool creative = peer.Player.Settings.GameMode == GameMode.Creative;

        // PvP: EntityId < WorldEntityIdStart targets host (0) or another peer (> 0).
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
                peer.AttackCooldown = CombatController.AttackCooldown;
                if (!creative && MiningRules.Wears(tool)) { peer.Inventory.WearSelected(); peer.InventoryDirty = true; }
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
        if (!session.Player.Creative && MiningRules.Wears(tool)) session.Inventory.WearSelected();
        if (victimPeer.Visual != null)
            victimPeer.Visual.Flags |= PlayerPoseFlags.Hurt | (victimPeer.Player.IsDead ? PlayerPoseFlags.Dead : PlayerPoseFlags.None);
        if (victimPeer.Player.IsDead) DropPeerDeathInventory(session, victimPeer);
        victimPeer.InventoryDirty = true;
        victimPeer.VitalsDirty = true;
        return true;
    }

    internal void NotifyProjectileHitPlayer(GameSession session, Player victim, ProjectileKind kind)
    {
        if (victim == null || ReferenceEquals(victim, session.Player)) return;
        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || !ReferenceEquals(peer.Player, victim)) continue;
            if (peer.Visual != null)
            {
                peer.Visual.Flags |= PlayerPoseFlags.Hurt | (peer.Player.IsDead ? PlayerPoseFlags.Dead : PlayerPoseFlags.None);
            }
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
        if (held == Items.Shears && target.Species == MobSpecies.Sheep)
        {
            if (session.Mobs.TryShear(target, peer.Inventory, session.Items)) peer.InventoryDirty = true;
            return;
        }
        if (held == Items.Bucket && target.Species == MobSpecies.Cow)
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

    private void HandleSignEdit(GameSession session, RemotePlayerSession peer, SignEditRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead || !WithinReach(session.World, peer, req.Cell)) return;
        if (session.World.GetBlock(req.Cell.X, req.Cell.Y, req.Cell.Z) != BlockType.Sign) return;
        if (!World.ValidSignText(req.Text)) return;
        session.World.EditSign(req.Cell, req.Text);
    }

    private void SendChunkSigns(World world, RemotePlayerSession peer, ChunkAddress chunk)
    {
        foreach (var pair in world.Signs)
        {
            if (string.IsNullOrEmpty(pair.Value)) continue;
            if (ChunkAddress.At(pair.Key.X, pair.Key.Z) == chunk)
                EnqueueControl(peer, MessageType.WorldState, MultiplayerCodec.EncodeSignSync(new SignSyncPacket(pair.Key, pair.Value)));
        }
    }

    internal void SendSystemMessage(RemotePlayerSession peer, string text)
    {
        if (peer == null || !peer.Joined || string.IsNullOrWhiteSpace(text)) return;
        foreach (string rawLine in text.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0) continue;
            if (line.Length > 120) line = line[..120];
            _server.Send(peer.ConnectionId, MessageType.WorldState,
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
        string cleanText = (text ?? "").Trim();
        if (cleanText.Length == 0) return;
        if (cleanText.Length > 120) cleanText = cleanText[..120];
        _chatInbox.Enqueue((cleanSender, cleanText));
        byte[] bytes = MultiplayerCodec.EncodeChatBroadcast(new ChatBroadcastPacket(cleanSender, cleanText));
        foreach (var peer in _peers.Values)
            if (peer.Joined) _server.Send(peer.ConnectionId, MessageType.WorldState, bytes);
    }

    private void HandlePickBlock(GameSession session, RemotePlayerSession peer, PickBlockRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead || !peer.Player.Creative || !WithinReach(session.World, peer, req.Cell)) return;
        if (ExplorationTools.Pick(session.World, peer.Inventory, true, new BlockHit(req.Cell, default, 1f)))
        {
            peer.InventoryDirty = true;
            peer.ForceHotbarSync = true;
        }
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

            // Pickup nearby dropped items for this remote player.
            if (session.Items.PickupForRemote(peer.Player, peer.Inventory))
                peer.InventoryDirty = true;

            // Full environmental hazards matching singleplayer (breath/drowning, fire/burning, cactus, lava, void).
            if (peer.Player.Creative)
            {
                peer.Player.Breath.Reset();
                peer.Player.Burning.Reset();
                peer.TouchingCactus = false;
                peer.CactusSeconds = 0;
                peer.LavaSeconds = 0;
            }
            else
            {
                // 1. Underwater breath & drowning
                peer.Player.Breath.Update(peer.Player, session.World, dt);

                // 2. Cactus side-contact timed damage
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

                // 3. Fire & burning
                int burnDamage = peer.Player.Burning.Update(session.World, peer.Player.Bounds, dt);
                if (burnDamage > 0) peer.Player.TakeDamage(burnDamage, false);

                // 4. Lava contact (2 damage/sec + ignition)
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

                // 5. Void damage
                if (peer.Player.AbsolutePosition.Y < -12)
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
            using var originScope = session.World.TemporaryOrigin(peer.Player.AbsolutePosition);

            int ctrlBudget = 32;
            while (ctrlBudget > 0 && peer.PendingControl.TryPeek(out var ctrl))
            {
                if (!_server.Send(peer.ConnectionId, ctrl.Type, ctrl.Data)) break;
                peer.PendingControl.Dequeue();
                ctrlBudget--;
            }

            if (peer.InventoryDirty)
            {
                var batches = MultiplayerCodec.EncodeInventorySyncBatches(peer.Inventory, peer.InventoryInteraction, peer.Crafting, peer.ForceHotbarSync);
                bool allSent = true;
                foreach (byte[] batch in batches)
                    if (!_server.Send(peer.ConnectionId, MessageType.WorldState, batch)) { allSent = false; break; }
                if (allSent) { peer.InventoryDirty = false; peer.ForceHotbarSync = false; }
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
                    ReturnPeerInterfaceItems(session, peer);
                    peer.InventoryDirty = true;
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
                        SendMachineStatsIfApplicable(session.World, peer, container);
                        peer.ContainerDirty = false;
                        peer.PendingContainerOpen = false;
                    }
                }
            }
        }
    }

    private void SendMachineStatsIfApplicable(World world, RemotePlayerSession peer, BlockContainer container)
    {
        BlockType b = container.Block;
        bool relevant = b is BlockType.CoalGenerator or BlockType.AccessPanel or BlockType.OutputPanel
            || AdvancedProcessing.Machine(b) || IndustrialContent.Controller(b) || IndustrialContent.Storage(b);
        if (!relevant) return;
        var stats = world.Electricity.Statistics(container.Cell);
        double supply = AdvancedProcessing.Machine(b) ? world.Electricity.SupplyAt(container.Cell, container.MaximumWatts)
            : IndustrialContent.Controller(b) && b != IndustrialContent.Axle ? world.Electricity.SupplyAt(container.Cell, IndustrialBalance.TowerWatts) : 0;
        double allocated = AdvancedProcessing.Machine(b) ? container.AllocatedWatts : 0;
        double flow = b == IndustrialContent.Battery ? container.BatteryFlowWatts : 0;
        double cap = b == IndustrialContent.Battery ? IndustrialBalance.Capacity : 0;
        int batCount = 0;
        bool ready = false;
        string status = "";
        if (b == IndustrialContent.BatteryPanel)
        {
            var bank = world.Electricity.BankAt(container.Cell);
            status = bank?.Status ?? "NOT READY";
            ready = bank?.Ready == true;
            batCount = bank?.Count ?? 0;
            cap = bank?.CapacityWh ?? 0;
            flow = bank?.FlowWatts ?? 0;
            supply = bank?.OutputWatts ?? 0;
            allocated = bank?.EnergyWh ?? 0;
        }
        else if (IndustrialContent.Controller(b))
        {
            ready = world.Industry.At(container.Cell)?.Complete == true;
            status = ready ? "READY" : "NOT READY";
        }
        var pkt = new MachineStatsPacket(container.Cell, stats.Production, stats.Consumption, stats.Available, stats.Requested,
            stats.Sources, stats.Outputs, stats.Consumers, supply, allocated, flow, cap, batCount, ready, status);
        _server.Send(peer.ConnectionId, MessageType.WorldState, MultiplayerCodec.EncodeMachineStats(pkt));
    }

    private bool SendVitals(RemotePlayerSession peer, bool respawned, WorldPosition position)
    {
        peer.LastSyncedBreath = peer.Player.Breath.Remaining;
        peer.LastSyncedBurning = peer.Player.Burning.Remaining;
        var pkt = new PlayerVitalsPacket(peer.Player.HealthValue, peer.Player.IsDead, (float)peer.Player.Breath.Remaining,
            (float)peer.Player.Burning.Remaining, respawned, position);
        return _server.Send(peer.ConnectionId, MessageType.WorldState, MultiplayerCodec.EncodePlayerVitals(pkt));
    }

    private void SendTowerLights(World world, uint peerId)
    {
        world.Lighting.CopyTowerSources(_towerLampsScratch);
        byte[] bytes = MultiplayerCodec.EncodeTowerLights(new TowerLightsPacket(_towerLampsScratch.ToArray()));
        if (_peers.TryGetValue(peerId, out var peer)) EnqueueControl(peer, MessageType.WorldState, bytes);
        else _server.Send(peerId, MessageType.WorldState, bytes);
    }

    private void BroadcastTowerLights(World world)
    {
        if (_visuals.Count == 0) return;
        world.Lighting.CopyTowerSources(_towerLampsScratch);
        byte[] bytes = MultiplayerCodec.EncodeTowerLights(new TowerLightsPacket(_towerLampsScratch.ToArray()));
        foreach (var peer in _peers.Values)
            if (peer.Joined) EnqueueControl(peer, MessageType.WorldState, bytes);
    }

    private void SendContainerClose(RemotePlayerSession peer, Point3 cell)
        => EnqueueControl(peer, MessageType.WorldState, MultiplayerCodec.EncodeContainerClose(new ContainerClosePacket(cell)));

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

            // 5. Falling blocks (sand/gravel/etc.)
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
                    if (_server.Send(peer.ConnectionId, MessageType.EntityLifecycle,
                        MultiplayerCodec.EncodeFallingSpawn(new FallingSpawnPacket(id, RuntimeContent.Key(fb.Block).Value, pos))))
                    {
                        peer.TrackedEntities.Add(id);
                        peer.SentEntities[id] = new(pos, 0, 0, WorldEntityFlags.None, 0, 1);
                    }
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

            // 6. Despawn removed or out-of-range entities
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
                        peer.AttackCooldown = CombatController.AttackCooldown;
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
        var list = new List<RemoteBoatSnapshot>(Math.Min(all.Count, 22));
        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || peer.Player == null) continue;
            list.Clear();
            WorldPosition center = peer.Player.AbsolutePosition;
            for (int i = 0; i < all.Count && list.Count < 22; i++)
            {
                var b = all[i];
                if (b.Broken || !MultiplayerCodec.ValidPosition(b.AbsolutePosition)) continue;
                if (HorizontalDistanceSq(center, b.AbsolutePosition) > 128.0 * 128.0 && b.RiderPeerId != peer.ConnectionId) continue;
                uint rider = b.HasLocalRider ? uint.MaxValue : b.RiderPeerId;
                list.Add(new(b.NetworkId, b.AbsolutePosition, b.Yaw, b.DamageTaken, b.HurtTime, rider));
            }
            if (list.Count == 0 && !peer.HadBoats) continue;
            if (_server.Send(peer.ConnectionId, MessageType.WorldState, MultiplayerCodec.EncodeBoatStates(list.ToArray())))
                peer.HadBoats = list.Count > 0;
        }
    }

    private void BroadcastTnt(GameSession session)
    {
        if (_peers.Count == 0) return;
        var all = session.Tnt.Active;
        var list = new List<RemoteTntSnapshot>(Math.Min(all.Count, 24));
        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || peer.Player == null) continue;
            list.Clear();
            WorldPosition center = peer.Player.AbsolutePosition;
            for (int i = 0; i < all.Count && list.Count < 24; i++)
            {
                var t = all[i];
                if (t.Detonated || !MultiplayerCodec.ValidPosition(t.AbsolutePosition)) continue;
                if (HorizontalDistanceSq(center, t.AbsolutePosition) > 128.0 * 128.0) continue;
                list.Add(new(t.NetworkId, t.AbsolutePosition, t.FuseSeconds));
            }
            if (list.Count == 0 && !peer.HadTnt) continue;
            if (_server.Send(peer.ConnectionId, MessageType.WorldState, MultiplayerCodec.EncodeTntStates(list.ToArray())))
                peer.HadTnt = list.Count > 0;
        }
    }
}
