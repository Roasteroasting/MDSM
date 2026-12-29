using System;
using Microsoft.Xna.Framework;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Worlds;

namespace MDSM.Networking;

public sealed partial class MultiplayerHost
{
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
                else if (action.Region == 3 && container == null && action.Slot >= 0 && action.Slot < Inventory.EquipmentSlotCount)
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
                else if (action.Region == 3 && container == null && action.Slot >= 0 && action.Slot < Inventory.EquipmentSlotCount)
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
                        3 when container == null && action.Slot >= 0 && action.Slot < Inventory.EquipmentSlotCount => inv.Equipped(action.Slot),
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
                    else if (action.Region == 3 && container == null && action.Slot >= 0 && action.Slot < Inventory.EquipmentSlotCount)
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

    private void HandlePickBlock(GameSession session, RemotePlayerSession peer, PickBlockRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead || !peer.Player.Creative || !WithinReach(session.World, peer, req.Cell)) return;
        if (ExplorationTools.Pick(session.World, peer.Inventory, true, new BlockHit(req.Cell, default, 1f)))
        {
            peer.InventoryDirty = true;
            peer.ForceHotbarSync = true;
        }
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
                else
                {
                    bool shouldRefresh = peer.ContainerDirty || (periodicContainerRefresh && container.Block != BlockType.Chest);
                    if (shouldRefresh)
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
        EnqueueControl(peer, MessageType.WorldState, MultiplayerCodec.EncodeMachineStats(pkt));
    }

    private void SendContainerClose(RemotePlayerSession peer, Point3 cell)
        => EnqueueControl(peer, MessageType.WorldState, MultiplayerCodec.EncodeContainerClose(new ContainerClosePacket(cell)));
}
