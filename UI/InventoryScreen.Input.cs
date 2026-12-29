using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MDSM.Audio;
using MDSM.ContentModel;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.Persistence;
using MDSM.Worlds;

namespace MDSM.UI;

internal sealed partial class InventoryScreen
{
    public void Update(GameSession session, MouseState mouse, MouseState previous, Viewport viewport, bool shift = false, bool dropPressed = false, double elapsedSeconds = 0, MultiplayerClient remoteClient = null, bool quickDeletePressed = false)
    {
        if (_doubleClickRemaining > 0 && elapsedSeconds > 0 && double.IsFinite(elapsedSeconds))
        {
            _doubleClickRemaining -= elapsedSeconds;
            if (_doubleClickRemaining <= 0) ClearDoubleClick();
        }
        if (quickDeletePressed)
        {
            if (!session.Player.Creative) return;
            EndRightDrag(); ClearDoubleClick();
            if (remoteClient != null)
            {
                SendRemoteQuickDeleteHovered(session, remoteClient, mouse.Position, viewport, _creativeItems);
                return;
            }
            if (TryQuickDeleteHovered(session, mouse.Position, viewport, _creativeItems))
            {
                session.Sounds.Local(SoundKind.InventoryMove);
                Message = "";
            }
            return;
        }
        if (dropPressed)
        {
            EndRightDrag(); ClearDoubleClick();
            if (remoteClient != null)
            {
                SendRemoteDropHovered(session, remoteClient, mouse.Position, viewport, shift, _creativeItems);
                return;
            }
            bool? dropped = TryDropHovered(session, mouse.Position, viewport, shift, _creativeItems);
            if (dropped.HasValue)
            {
                Message = dropped.Value ? "" : "NO ROOM TO DROP ITEMS.";
                if (dropped.Value) session.Sounds.Local(SoundKind.Drop);
            }
            return;
        }
        InventoryInteraction interaction = session.InventoryInteraction;
        bool left = mouse.LeftButton == ButtonState.Pressed && previous.LeftButton == ButtonState.Released;
        bool right = mouse.RightButton == ButtonState.Pressed && previous.RightButton == ButtonState.Released;
        bool rightHeld = mouse.RightButton == ButtonState.Pressed;
        if (!rightHeld || left || interaction.Cursor.IsEmpty) EndRightDrag();
        if (right) ClearDoubleClick();
        bool creative = session.Player.Creative && session.ActiveContainer == null && session.Crafting.Width == 2 && session.Crafting.Station == CraftingStation.Standard;
        if (!creative) SearchFocused = false;
        if (!creative || !_creativeItems || mouse.LeftButton == ButtonState.Released) _scrollGrabOffset = null;
        if (creative && _creativeItems)
        {
            Rectangle track = InventoryLayout.BrowserTrack(viewport);
            int visibleRows = InventoryLayout.BrowserRows(viewport);
            Rectangle thumb = ScrollThumb(track, visibleRows);
            if (left && track.Contains(mouse.Position))
                _scrollGrabOffset = thumb.Contains(mouse.Position) ? mouse.Y - thumb.Top : thumb.Height / 2;
            if (_scrollGrabOffset is int grab)
            {
                EndRightDrag();
                int travel = track.Height - thumb.Height;
                _creativeScroll = travel > 0 ? (int)Math.Round(Math.Clamp((mouse.Y - track.Top - grab) / (double)travel, 0, 1) * MaximumScroll(visibleRows)) : 0;
                return;
            }
        }
        int rows = session.ActiveContainer?.Block == BlockType.Chest ? session.ActiveContainer.SlotCount / 9 : 0;
        if (creative && !_creativeItems && (left || right) && InventoryLayout.CreativeDelete(viewport).Contains(mouse.Position))
        {
            EndRightDrag(); ClearDoubleClick();
            if (remoteClient != null)
            {
                if (!interaction.Cursor.IsEmpty) { remoteClient.SendInventoryAction(new(InventoryActionKind.DeleteCursor)); session.Sounds.Local(SoundKind.InventoryMove); }
                Message = ""; return;
            }
            if (interaction.DeleteCursor()) session.Sounds.Local(SoundKind.InventoryMove);
            Message = ""; return;
        }
        if (left && creative)
            foreach (var tab in CreativeCategories.Tabs)
                if (InventoryLayout.CreativeTab(viewport, tab).Contains(mouse.Position))
                { EndRightDrag(); ClearDoubleClick(); SelectedCategory = tab; SearchFocused = false; Message = ""; Filter(); return; }
        if (left) SearchFocused = creative && SelectedCategory == CreativeCategory.Search && InventoryLayout.BrowserSearch(viewport).Contains(mouse.Position);
        if (creative && SelectedCategory == CreativeCategory.Search && InventoryLayout.BrowserSearch(viewport).Contains(mouse.Position)) return;
        if (creative && _creativeItems && InventoryLayout.Browser(viewport).Contains(mouse.Position) && mouse.Y < InventoryLayout.Slot(viewport, 0, true).Y)
        {
            int browserRows = InventoryLayout.BrowserRows(viewport);
            _creativeScroll = Math.Clamp(_creativeScroll - (mouse.ScrollWheelValue - previous.ScrollWheelValue) / 120, 0, MaximumScroll(browserRows));
            if (left || right)
                for (int slot = 0; slot < browserRows * 9; slot++)
                {
                    int visible = _creativeScroll * 9 + slot;
                    if (visible >= _filteredCount) break;
                    int index = _filtered[visible];
                    if (!InventoryLayout.BrowserSlot(viewport, slot).Contains(mouse.Position)) continue;
                    EndRightDrag(); ClearDoubleClick();
                    if (remoteClient != null)
                    {
                        if (!interaction.Cursor.IsEmpty) { remoteClient.SendInventoryAction(new(InventoryActionKind.DeleteCursor)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return; }
                        if (!left) return;
                        remoteClient.SendInventoryAction(new(InventoryActionKind.CreativeGrant, Flags: (byte)(shift ? 1 : 0), ItemKey: RuntimeContent.Key(CatalogIcons[index].Item).Value));
                        session.Sounds.Local(SoundKind.InventoryMove);
                        Message = "";
                        return;
                    }
                    if (interaction.DeleteCursor()) { session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return; }
                    if (!left) return;
                    int granted = CreativeCatalog.Grant(interaction.Inventory, CatalogIcons[index].Item, shift);
                    if (granted > 0) session.Sounds.Local(SoundKind.InventoryMove);
                    Message = granted == 0 ? "INVENTORY FULL." : "";
                    return;
                }
            return;
        }
        if (_rightDragging)
        {
            TryDragPlace(session, mouse.Position, viewport, creative, rows, remoteClient);
            return;
        }
        if (!left && !right) return;
        CraftingGrid crafting = session.Crafting;
        BlockContainer container = session.ActiveContainer;
        if (right && !left && !interaction.Cursor.IsEmpty)
        {
            if (container == null && crafting.Width == 2 && crafting.Station == CraftingStation.Standard && (!creative || !_creativeItems))
                for (int slot = 0; slot < Inventory.EquipmentSlotCount; slot++)
                    if (InventoryLayout.Equipment(viewport, slot, creative).Contains(mouse.Position))
                    {
                        if (remoteClient != null)
                        {
                            remoteClient.SendInventoryAction(new(InventoryActionKind.Click, 3, (short)slot, 1));
                            session.Sounds.Local(SoundKind.Equip); Message = ""; return;
                        }
                        var before = interaction.Inventory.Equipped(slot); var cursor = interaction.Cursor;
                        interaction.Inventory.ClickEquipment(slot, interaction, true);
                        if (before != interaction.Inventory.Equipped(slot) || cursor != interaction.Cursor) session.Sounds.Local(SoundKind.Equip);
                        Message = ""; return;
                    }
            if (container != null)
                for (int slot = 0; slot < container.SlotCount; slot++)
                    if (InventoryLayout.ContainerSlot(viewport, container.Block, slot, creative, rows).Contains(mouse.Position)
                        && !container.CanInsert(slot, interaction.Cursor))
                    {
                        if (remoteClient != null)
                        {
                            remoteClient.SendInventoryAction(new(InventoryActionKind.Click, 2, (short)slot, 1));
                            session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return;
                        }
                        var before = container[slot]; var cursor = interaction.Cursor;
                        container.Click(slot, interaction, true);
                        if (before != container[slot] || cursor != interaction.Cursor) session.Sounds.Local(SoundKind.InventoryMove);
                        Message = ""; return;
                    }
            if (!creative && container == null && InventoryLayout.Output(viewport, crafting.Width, creative).Contains(mouse.Position))
            {
                if (remoteClient != null)
                {
                    remoteClient.SendInventoryAction(new(InventoryActionKind.CraftOutput, Flags: (byte)(shift ? 1 : 0)));
                    session.Sounds.Local(SoundKind.Craft); Message = ""; return;
                }
                if (shift ? InventoryTransfers.Craft(session) : crafting.TryCraft(interaction)) session.Sounds.Local(SoundKind.Craft);
                Message = ""; return;
            }
            if (TrySingleBundleRightClick(session, mouse.Position, viewport, creative, rows, remoteClient))
                return;
            _rightDragging = true;
            _dragVisited.Clear();
            TryDragPlace(session, mouse.Position, viewport, creative, rows, remoteClient);
            return;
        }
        for (int slot = 0; slot < Inventory.SlotCount; slot++)
            if ((!creative || !_creativeItems || slot < 9) && InventoryLayout.Slot(viewport, slot, creative, rows).Contains(mouse.Position))
            {
                if (shift && left)
                {
                    ClearDoubleClick();
                    if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.ShiftClick, 0, (short)slot)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return; }
                    if (InventoryTransfers.FromPlayer(session, slot)) session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return;
                }
                int captured = slot;
                HandleSlotClick(session, new DragSlot(0, captured), interaction.Inventory[captured], () => interaction.Inventory[captured],
                    () => interaction.Click(captured, right && !left), left, right, creative && _creativeItems, remoteClient);
                return;
            }
        if (container == null && crafting.Width == 2 && crafting.Station == CraftingStation.Standard && (!creative || !_creativeItems))
            for (int slot = 0; slot < Inventory.EquipmentSlotCount; slot++)
                if (InventoryLayout.Equipment(viewport, slot, creative).Contains(mouse.Position))
                {
                    ClearDoubleClick();
                    if (remoteClient != null)
                    {
                        remoteClient.SendInventoryAction(shift && left
                            ? new(InventoryActionKind.ShiftClick, 3, (short)slot)
                            : new(InventoryActionKind.Click, 3, (short)slot, (byte)(right && !left ? 1 : 0)));
                        session.Sounds.Local(SoundKind.Equip); Message = ""; return;
                    }
                    if (shift && left) { if (InventoryTransfers.FromEquipment(session, slot)) session.Sounds.Local(SoundKind.Equip); Message = ""; return; }
                    var before = interaction.Inventory.Equipped(slot); var cursor = interaction.Cursor;
                    interaction.Inventory.ClickEquipment(slot, interaction, right && !left);
                    if (before != interaction.Inventory.Equipped(slot) || cursor != interaction.Cursor) session.Sounds.Local(SoundKind.Equip);
                    Message = ""; return;
                }
        if (container != null)
        {
            if (left && AdvancedProcessing.Machine(container.Block) && container.Block != BlockType.ElectricFurnace && AdvancedProcessing.Choices(container.Block) > 1)
                for (int direction = -1; direction <= 1; direction += 2)
                    if (InventoryLayout.ElectricRecipeButton(viewport, direction).Contains(mouse.Position))
                    {
                        ClearDoubleClick();
                        int choice = AdvancedProcessing.NextChoice(container.Block, container.SelectedRecipe, direction);
                        if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.SelectRecipe, Argument: choice)); Message = ""; return; }
                        Message = container.SelectRecipe(choice) ? "" : "FINISH CURRENT WORK FIRST.";
                        return;
                    }
            for (int slot = 0; slot < container.SlotCount; slot++)
                if (InventoryLayout.ContainerSlot(viewport, container.Block, slot, creative, rows).Contains(mouse.Position))
                {
                    if (shift && left)
                    {
                        ClearDoubleClick();
                        if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.ShiftClick, 2, (short)slot)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return; }
                        if (InventoryTransfers.FromContainer(session, slot)) session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return;
                    }
                    int captured = slot;
                    HandleSlotClick(session, new DragSlot(2, captured), container[captured], () => container[captured],
                        () => container.Click(captured, interaction, right && !left), left, right, false, remoteClient);
                    return;
                }
        }
        else if (!creative)
        {
            for (int slot = 0; slot < crafting.SlotCount; slot++)
                if (InventoryLayout.CraftingSlot(viewport, crafting.Width, slot, creative).Contains(mouse.Position))
                {
                    if (shift && left)
                    {
                        ClearDoubleClick();
                        if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.ShiftClick, 1, (short)slot)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return; }
                        if (InventoryTransfers.FromCrafting(session, slot)) session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return;
                    }
                    int captured = slot;
                    HandleSlotClick(session, new DragSlot(1, captured), crafting[captured], () => crafting[captured],
                        () => crafting.Click(captured, interaction, right && !left), left, right, false, remoteClient);
                    return;
                }
            if (InventoryLayout.Output(viewport, crafting.Width, creative).Contains(mouse.Position))
            {
                ClearDoubleClick();
                if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.CraftOutput, Flags: (byte)(shift ? 1 : 0))); session.Sounds.Local(SoundKind.Craft); Message = ""; return; }
                if (shift ? InventoryTransfers.Craft(session) : crafting.TryCraft(interaction)) session.Sounds.Local(SoundKind.Craft);
                Message = ""; return;
            }
        }
        ClearDoubleClick();
        if (left && !interaction.Cursor.IsEmpty && !InventoryLayout.Panel(viewport, creative, rows).Contains(mouse.Position))
        {
            if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.DropCursor, Flags: 1)); session.Sounds.Local(SoundKind.Drop); Message = ""; return; }
            bool dropped = session.DropCursor();
            Message = dropped ? "" : "NO ROOM TO DROP ITEMS.";
            if (dropped) session.Sounds.Local(SoundKind.Drop);
        }
    }

    private void HandleSlotClick(GameSession session, DragSlot key, ItemStack current, Func<ItemStack> read, Action click, bool left, bool right, bool creativeHotbarOnly, MultiplayerClient remoteClient = null)
    {
        InventoryInteraction interaction = session.InventoryInteraction;
        if (left && !right && _lastLeftClickSlot == key && _doubleClickRemaining > 0
            && (interaction.Cursor.IsEmpty || current.IsEmpty || interaction.Cursor.Compatible(current)))
        {
            ClearDoubleClick();
            if (remoteClient != null)
            {
                remoteClient.SendInventoryAction(new(InventoryActionKind.DoubleClick, key.Region, (short)key.Index, (byte)(creativeHotbarOnly ? 1 : 0)));
                session.Sounds.Local(SoundKind.InventoryMove);
                Message = "";
                return;
            }
            var cursorBefore = interaction.Cursor;
            if (interaction.Cursor.IsEmpty && !current.IsEmpty) click();
            bool collected = InventoryTransfers.CollectToCursor(session, key.Region, creativeHotbarOnly);
            if (collected || interaction.Cursor != cursorBefore) session.Sounds.Local(SoundKind.InventoryMove);
            Message = "";
            return;
        }
        if (remoteClient != null)
        {
            remoteClient.SendInventoryAction(new(InventoryActionKind.Click, key.Region, (short)key.Index, (byte)(right && !left ? 1 : 0)));
            session.Sounds.Local(SoundKind.InventoryMove);
            if (left && !right)
            {
                _lastLeftClickSlot = key;
                _doubleClickRemaining = DoubleClickWindowSeconds;
            }
            else ClearDoubleClick();
            Message = "";
            return;
        }
        var cursor = interaction.Cursor;
        click();
        bool changed = current != read() || cursor != interaction.Cursor;
        if (changed) session.Sounds.Local(SoundKind.InventoryMove);
        if (left && !right && changed && (!interaction.Cursor.IsEmpty || !read().IsEmpty))
        {
            _lastLeftClickSlot = key;
            _doubleClickRemaining = DoubleClickWindowSeconds;
        }
        else ClearDoubleClick();
        Message = "";
    }

    private bool TrySingleBundleRightClick(GameSession session, Point mouse, Viewport viewport, bool creative, int rows, MultiplayerClient remoteClient)
    {
        InventoryInteraction interaction = session.InventoryInteraction;
        bool cursorIsSack = ObsidianSack.IsSack(interaction.Cursor);
        for (int slot = 0; slot < Inventory.SlotCount; slot++)
            if ((!creative || !_creativeItems || slot < 9) && InventoryLayout.Slot(viewport, slot, creative, rows).Contains(mouse))
            {
                if (!cursorIsSack && !ObsidianSack.IsSack(interaction.Inventory[slot])) return false;
                if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.Click, 0, (short)slot, 1)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return true; }
                var before = interaction.Inventory[slot]; var cursor = interaction.Cursor;
                interaction.Click(slot, true);
                if (before != interaction.Inventory[slot] || cursor != interaction.Cursor) session.Sounds.Local(SoundKind.InventoryMove);
                Message = ""; return true;
            }
        BlockContainer container = session.ActiveContainer;
        if (container != null)
        {
            for (int slot = 0; slot < container.SlotCount; slot++)
                if (InventoryLayout.ContainerSlot(viewport, container.Block, slot, creative, rows).Contains(mouse))
                {
                    if (!cursorIsSack && !ObsidianSack.IsSack(container[slot])) return false;
                    if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.Click, 2, (short)slot, 1)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return true; }
                    var before = container[slot]; var cursor = interaction.Cursor;
                    container.Click(slot, interaction, true);
                    if (before != container[slot] || cursor != interaction.Cursor) session.Sounds.Local(SoundKind.InventoryMove);
                    Message = ""; return true;
                }
        }
        else if (!creative)
        {
            CraftingGrid crafting = session.Crafting;
            for (int slot = 0; slot < crafting.SlotCount; slot++)
                if (InventoryLayout.CraftingSlot(viewport, crafting.Width, slot, creative).Contains(mouse))
                {
                    if (!cursorIsSack && !ObsidianSack.IsSack(crafting[slot])) return false;
                    if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.Click, 1, (short)slot, 1)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return true; }
                    var before = crafting[slot]; var cursor = interaction.Cursor;
                    crafting.Click(slot, interaction, true);
                    if (before != crafting[slot] || cursor != interaction.Cursor) session.Sounds.Local(SoundKind.InventoryMove);
                    Message = ""; return true;
                }
        }
        return false;
    }

    private void TryDragPlace(GameSession session, Point mouse, Viewport viewport, bool creative, int rows, MultiplayerClient remoteClient = null)
    {
        InventoryInteraction interaction = session.InventoryInteraction;
        if (interaction.Cursor.IsEmpty) { EndRightDrag(); return; }
        for (int slot = 0; slot < Inventory.SlotCount; slot++)
            if ((!creative || !_creativeItems || slot < 9) && InventoryLayout.Slot(viewport, slot, creative, rows).Contains(mouse))
            {
                if (!_dragVisited.Add(new DragSlot(0, slot))) return;
                if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.Click, 0, (short)slot, 1)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return; }
                var before = interaction.Inventory[slot];
                var cursor = interaction.Cursor;
                interaction.Click(slot, true);
                if (before != interaction.Inventory[slot] || cursor != interaction.Cursor) session.Sounds.Local(SoundKind.InventoryMove);
                Message = "";
                if (interaction.Cursor.IsEmpty) EndRightDrag();
                return;
            }
        BlockContainer container = session.ActiveContainer;
        if (container != null)
        {
            for (int slot = 0; slot < container.SlotCount; slot++)
                if (InventoryLayout.ContainerSlot(viewport, container.Block, slot, creative, rows).Contains(mouse))
                {
                    if (!container.CanInsert(slot, interaction.Cursor)) return;
                    if (!_dragVisited.Add(new DragSlot(2, slot))) return;
                    if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.Click, 2, (short)slot, 1)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return; }
                    var before = container[slot];
                    var cursor = interaction.Cursor;
                    container.Click(slot, interaction, true);
                    if (before != container[slot] || cursor != interaction.Cursor) session.Sounds.Local(SoundKind.InventoryMove);
                    Message = "";
                    if (interaction.Cursor.IsEmpty) EndRightDrag();
                    return;
                }
        }
        else if (!creative)
        {
            CraftingGrid crafting = session.Crafting;
            for (int slot = 0; slot < crafting.SlotCount; slot++)
                if (InventoryLayout.CraftingSlot(viewport, crafting.Width, slot, creative).Contains(mouse))
                {
                    if (!_dragVisited.Add(new DragSlot(1, slot))) return;
                    if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.Click, 1, (short)slot, 1)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return; }
                    var before = crafting[slot];
                    var cursor = interaction.Cursor;
                    crafting.Click(slot, interaction, true);
                    if (before != crafting[slot] || cursor != interaction.Cursor) session.Sounds.Local(SoundKind.InventoryMove);
                    Message = "";
                    if (interaction.Cursor.IsEmpty) EndRightDrag();
                    return;
                }
        }
    }

    private void SendRemoteQuickDeleteHovered(GameSession session, MultiplayerClient client, Point mouse, Viewport viewport, bool creativeItems)
    {
        if (!session.Player.Creative) return;
        if (!session.InventoryInteraction.Cursor.IsEmpty)
        {
            client.SendInventoryAction(new(InventoryActionKind.DeleteCursor));
            session.Sounds.Local(SoundKind.InventoryMove);
            Message = "";
            return;
        }
        bool creative = session.ActiveContainer == null && session.Crafting.Width == 2 && session.Crafting.Station == CraftingStation.Standard;
        int rows = session.ActiveContainer?.Block == BlockType.Chest ? session.ActiveContainer.SlotCount / 9 : 0;
        for (int slot = 0; slot < Inventory.SlotCount; slot++)
            if ((!creative || !creativeItems || slot < 9) && InventoryLayout.Slot(viewport, slot, creative, rows).Contains(mouse))
            {
                if (!session.Inventory[slot].IsEmpty) { client.SendInventoryAction(new(InventoryActionKind.QuickDelete, 0, (short)slot)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; }
                return;
            }
        BlockContainer container = session.ActiveContainer;
        if (container == null && session.Crafting.Width == 2 && session.Crafting.Station == CraftingStation.Standard && (!creative || !creativeItems))
            for (int slot = 0; slot < Inventory.EquipmentSlotCount; slot++)
                if (InventoryLayout.Equipment(viewport, slot, creative).Contains(mouse))
                {
                    if (!session.Inventory.Equipped(slot).IsEmpty) { client.SendInventoryAction(new(InventoryActionKind.QuickDelete, 3, (short)slot)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; }
                    return;
                }
        if (container != null)
        {
            for (int slot = 0; slot < container.SlotCount; slot++)
                if (InventoryLayout.ContainerSlot(viewport, container.Block, slot, creative, rows).Contains(mouse))
                {
                    if (!container[slot].IsEmpty) { client.SendInventoryAction(new(InventoryActionKind.QuickDelete, 2, (short)slot)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; }
                    return;
                }
        }
        else if (!creative)
            for (int slot = 0; slot < session.Crafting.SlotCount; slot++)
                if (InventoryLayout.CraftingSlot(viewport, session.Crafting.Width, slot, creative).Contains(mouse))
                {
                    if (!session.Crafting[slot].IsEmpty) { client.SendInventoryAction(new(InventoryActionKind.QuickDelete, 1, (short)slot)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; }
                    return;
                }
    }

    internal static bool TryQuickDeleteHovered(GameSession session, Point mouse, Viewport viewport, bool creativeItems = false)
    {
        if (!session.Player.Creative) return false;
        if (!session.InventoryInteraction.Cursor.IsEmpty) return session.InventoryInteraction.DeleteCursor();
        bool creative = session.ActiveContainer == null && session.Crafting.Width == 2 && session.Crafting.Station == CraftingStation.Standard;
        int rows = session.ActiveContainer?.Block == BlockType.Chest ? session.ActiveContainer.SlotCount / 9 : 0;
        for (int slot = 0; slot < Inventory.SlotCount; slot++)
            if ((!creative || !creativeItems || slot < 9) && InventoryLayout.Slot(viewport, slot, creative, rows).Contains(mouse))
            {
                if (session.Inventory[slot].IsEmpty) return false;
                session.Inventory.SetSlot(slot, default);
                return true;
            }
        BlockContainer container = session.ActiveContainer;
        if (container == null && session.Crafting.Width == 2 && session.Crafting.Station == CraftingStation.Standard && (!creative || !creativeItems))
            for (int slot = 0; slot < Inventory.EquipmentSlotCount; slot++)
                if (InventoryLayout.Equipment(viewport, slot, creative).Contains(mouse))
                {
                    if (session.Inventory.Equipped(slot).IsEmpty) return false;
                    session.Inventory.SetEquipment(slot, default);
                    return true;
                }
        if (container != null)
        {
            for (int slot = 0; slot < container.SlotCount; slot++)
                if (InventoryLayout.ContainerSlot(viewport, container.Block, slot, creative, rows).Contains(mouse))
                {
                    if (container[slot].IsEmpty) return false;
                    container.SetSlot(slot, default);
                    return true;
                }
        }
        else if (!creative)
            for (int slot = 0; slot < session.Crafting.SlotCount; slot++)
                if (InventoryLayout.CraftingSlot(viewport, session.Crafting.Width, slot, creative).Contains(mouse))
                {
                    if (session.Crafting[slot].IsEmpty) return false;
                    session.Crafting.SetSlot(slot, default);
                    return true;
                }
        return false;
    }

    private void SendRemoteDropHovered(GameSession session, MultiplayerClient client, Point mouse, Viewport viewport, bool wholeStack, bool creativeItems)
    {
        byte flags = (byte)(wholeStack ? 1 : 0);
        if (!session.InventoryInteraction.Cursor.IsEmpty)
        {
            client.SendInventoryAction(new(InventoryActionKind.DropCursor, Flags: flags));
            session.Sounds.Local(SoundKind.Drop);
            return;
        }
        bool creative = session.Player.Creative && session.ActiveContainer == null && session.Crafting.Width == 2 && session.Crafting.Station == CraftingStation.Standard;
        int rows = session.ActiveContainer?.Block == BlockType.Chest ? session.ActiveContainer.SlotCount / 9 : 0;
        for (int slot = 0; slot < Inventory.SlotCount; slot++)
            if ((!creative || !creativeItems || slot < 9) && InventoryLayout.Slot(viewport, slot, creative, rows).Contains(mouse))
            {
                if (!session.Inventory[slot].IsEmpty) { client.SendInventoryAction(new(InventoryActionKind.DropHovered, 0, (short)slot, flags)); session.Sounds.Local(SoundKind.Drop); }
                return;
            }
        BlockContainer container = session.ActiveContainer;
        if (container == null && session.Crafting.Width == 2 && session.Crafting.Station == CraftingStation.Standard && (!creative || !creativeItems))
            for (int slot = 0; slot < Inventory.EquipmentSlotCount; slot++)
                if (InventoryLayout.Equipment(viewport, slot, creative).Contains(mouse))
                {
                    if (!session.Inventory.Equipped(slot).IsEmpty) { client.SendInventoryAction(new(InventoryActionKind.DropHovered, 3, (short)slot, flags)); session.Sounds.Local(SoundKind.Drop); }
                    return;
                }
        if (container != null)
        {
            for (int slot = 0; slot < container.SlotCount; slot++)
                if (InventoryLayout.ContainerSlot(viewport, container.Block, slot, creative, rows).Contains(mouse))
                {
                    if (!container[slot].IsEmpty) { client.SendInventoryAction(new(InventoryActionKind.DropHovered, 2, (short)slot, flags)); session.Sounds.Local(SoundKind.Drop); }
                    return;
                }
        }
        else if (!creative)
            for (int slot = 0; slot < session.Crafting.SlotCount; slot++)
                if (InventoryLayout.CraftingSlot(viewport, session.Crafting.Width, slot, creative).Contains(mouse))
                {
                    if (!session.Crafting[slot].IsEmpty) { client.SendInventoryAction(new(InventoryActionKind.DropHovered, 1, (short)slot, flags)); session.Sounds.Local(SoundKind.Drop); }
                    return;
                }
    }

    internal static bool? TryDropHovered(GameSession session, Point mouse, Viewport viewport, bool wholeStack, bool creativeItems = false)
    {
        if (!session.InventoryInteraction.Cursor.IsEmpty) return session.DropCursor(wholeStack, thrown: true);
        bool creative = session.Player.Creative && session.ActiveContainer == null && session.Crafting.Width == 2 && session.Crafting.Station == CraftingStation.Standard;
        int rows = session.ActiveContainer?.Block == BlockType.Chest ? session.ActiveContainer.SlotCount / 9 : 0;
        bool? Drop(ItemStack stack, out ItemStack remaining)
        {
            remaining = stack;
            return stack.IsEmpty ? null : session.TryDropStack(stack, wholeStack, out remaining);
        }
        for (int slot = 0; slot < Inventory.SlotCount; slot++)
            if ((!creative || !creativeItems || slot < 9) && InventoryLayout.Slot(viewport, slot, creative, rows).Contains(mouse))
            {
                bool? result = Drop(session.Inventory[slot], out var remaining);
                if (result == true) session.Inventory.SetSlot(slot, remaining);
                return result;
            }
        BlockContainer container = session.ActiveContainer;
        if (container == null && session.Crafting.Width == 2 && session.Crafting.Station == CraftingStation.Standard && (!creative || !creativeItems))
            for (int slot = 0; slot < Inventory.EquipmentSlotCount; slot++)
                if (InventoryLayout.Equipment(viewport, slot, creative).Contains(mouse))
                {
                    bool? result = Drop(session.Inventory.Equipped(slot), out var remaining);
                    if (result == true) session.Inventory.SetEquipment(slot, remaining);
                    return result;
                }
        if (container != null)
        {
            for (int slot = 0; slot < container.SlotCount; slot++)
                if (InventoryLayout.ContainerSlot(viewport, container.Block, slot, creative, rows).Contains(mouse))
                {
                    bool? result = Drop(container[slot], out var remaining);
                    if (result == true) container.SetSlot(slot, remaining);
                    return result;
                }
        }
        else if (!creative)
            for (int slot = 0; slot < session.Crafting.SlotCount; slot++)
                if (InventoryLayout.CraftingSlot(viewport, session.Crafting.Width, slot, creative).Contains(mouse))
                {
                    bool? result = Drop(session.Crafting[slot], out var remaining);
                    if (result == true) session.Crafting.SetSlot(slot, remaining);
                    return result;
                }
        return null;
    }
}
