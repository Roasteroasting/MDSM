using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.Persistence;
using MDSM.Worlds;

namespace MDSM.UI;

internal sealed partial class InventoryScreen
{
    private void DrawOverheatBanner(Viewport viewport, int x, int y, int width, bool twoLine)
    {
        int height = twoLine ? 22 : 12;
        Rectangle outer = InventoryLayout.At(viewport, false, x, y, width, height);
        int edge = _menuScale;
        Fill(outer, new Color(165, 38, 28));
        Fill(new Rectangle(outer.X + edge, outer.Y + edge, Math.Max(1, outer.Width - edge * 2), Math.Max(1, outer.Height - edge * 2)), new Color(72, 16, 14));
        Color ink = new(255, 200, 120);
        if (twoLine)
        {
            const string line1 = "OVERHEATED";
            const string line2 = "TOO DEEP";
            int tx1 = outer.X + (outer.Width - line1.Length * 6 * _menuScale) / 2;
            int tx2 = outer.X + (outer.Width - line2.Length * 6 * _menuScale) / 2;
            int ty1 = outer.Y + 3 * _menuScale;
            int ty2 = outer.Y + 12 * _menuScale;
            Text(line1, tx1, ty1, _menuScale, ink);
            Text(line2, tx2, ty2, _menuScale, ink);
        }
        else
        {
            string text = MDSM.Gameplay.DepthHeatSystem.OverheatedStatus;
            int tx = outer.X + (outer.Width - text.Length * 6 * _menuScale) / 2;
            int ty = outer.Y + (outer.Height - 7 * _menuScale) / 2;
            Text(text, tx, ty, _menuScale, ink);
        }
    }

    private void DrawElectrical(GameSession session, BlockContainer container, Viewport viewport, MachineStatsPacket? remoteStats = null)
    {
        double prod, cons, avail, req;
        int sources, outputs, consumers;
        if (remoteStats is MachineStatsPacket rs)
        { prod = rs.Production; cons = rs.Consumption; avail = rs.Available; req = rs.Requested; sources = rs.Sources; outputs = rs.Outputs; consumers = rs.Consumers; }
        else
        { var stats = session.World.Electricity.Statistics(container.Cell); prod = stats.Production; cons = stats.Consumption; avail = stats.Available; req = stats.Requested; sources = stats.Sources; outputs = stats.Outputs; consumers = stats.Consumers; }
        bool generator = container.Block == BlockType.CoalGenerator;
        int x = generator ? 33 : 7;
        void Label(string text, int y, Color color)
        { var at = InventoryLayout.At(viewport, false, x, y, 138, 8); Text(text, at.X, at.Y, _menuScale, color); }
        if (container.IsOverheated)
        {
            DrawOverheatBanner(viewport, generator ? 31 : 7, 17, generator ? 138 : 162, twoLine: false);
            if (generator)
            {
                double reserves = container.Burn + (container[0].IsEmpty ? 0 : container[0].Count * ElectricalBalance.CoalBurnSeconds * Smelting.CoalUnits(container[0].Item));
                Label("PROD 0 W", 33, MdsmUiStyle.Light);
                Label($"FUEL {reserves:0} S", 45, MdsmUiStyle.Ink);
                int width = (int)(136 * container.Burn / Math.Max(1, container.BurnTotal));
                Fill(InventoryLayout.At(viewport, false, 33, 64, 136, 3), MdsmUiStyle.Inset);
                if (width > 0) Fill(InventoryLayout.At(viewport, false, 33, 64, width, 3), Color.OrangeRed);
            }
            else
            {
                Label("PROD " + ElectricalBalance.Power(prod), 33, MdsmUiStyle.Light);
                Label("USED " + ElectricalBalance.Power(cons), 44, MdsmUiStyle.Light);
                Label($"{sources} SOURCES / {outputs} OUT", 55, MdsmUiStyle.Light);
            }
            return;
        }
        Label("PROD " + ElectricalBalance.Power(prod), 19, MdsmUiStyle.Ink);
        Label("USED " + ElectricalBalance.Power(cons), 30, MdsmUiStyle.Ink);
        Label("FREE " + ElectricalBalance.Power(avail), 41, MdsmUiStyle.Accent);
        if (generator)
        {
            double reserves = container.Burn + (container[0].IsEmpty ? 0 : container[0].Count * ElectricalBalance.CoalBurnSeconds * Smelting.CoalUnits(container[0].Item));
            Label($"FUEL {reserves:0} S", 52, MdsmUiStyle.Ink);
            int width = (int)(136 * container.Burn / Math.Max(1, container.BurnTotal));
            Fill(InventoryLayout.At(viewport, false, 33, 64, 136, 3), MdsmUiStyle.Inset);
            if (width > 0) Fill(InventoryLayout.At(viewport, false, 33, 64, width, 3), Color.OrangeRed);
        }
        else
        {
            Label($"{sources} SOURCES / {outputs} OUT", 52, MdsmUiStyle.Ink);
            Label($"{consumers} LOADS / " + ElectricalBalance.Power(req), 63, MdsmUiStyle.Ink);
        }
    }

    public void Draw(GameSession session, MouseState mouse, Viewport viewport, MachineStatsPacket? remoteStats = null, MDSM.Rendering.RemotePlayerRenderer playerRenderer = null, byte playerColor = 0)
    {
        _hovered = default;
        bool creative = session.Player.Creative && session.ActiveContainer == null && session.Crafting.Width == 2 && session.Crafting.Station == CraftingStation.Standard;
        int rows = session.ActiveContainer?.Block == BlockType.Chest ? session.ActiveContainer.SlotCount / 9 : 0;
        InventoryInteraction interaction = session.InventoryInteraction;
        CraftingGrid crafting = session.Crafting;
        BlockContainer container = session.ActiveContainer;
        _sprites.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
        Fill(new Rectangle(0, 0, viewport.Width, viewport.Height), Color.Black * 0.6f);
        _menuScale = Math.Max(1, (int)Math.Round(InventoryLayout.SlotSize(viewport, creative, rows) / 18.0));
        Rectangle panel = InventoryLayout.Panel(viewport, creative, rows);
        if (creative)
        {
            MdsmUiStyle.Frame(_sprites, _pixel, InventoryLayout.At(viewport, true, 0, 29, 195, 133), _menuScale);
            DrawCreativeTabs(viewport, mouse);
            var title = InventoryLayout.At(viewport, true, 8, 34, 160, 9);
            Text(SelectedCategory == CreativeCategory.Inventory ? "PACK" : CreativeCategories.Name(SelectedCategory), title.X, title.Y, _menuScale, MdsmUiStyle.Ink);
        }
        else
        {
            MdsmUiStyle.Frame(_sprites, _pixel, panel, _menuScale);
            string title = container != null ? (container.Block == BlockType.Chest ? (rows == 6 ? "LARGE CHEST" : "CHEST") : Blocks.Get(container.Block).Name)
                : crafting.Station switch { CraftingStation.Mortar => "MORTAR AND PESTLE", CraftingStation.Metalworking => "METALWORKING BENCH", _ => crafting.Width == 3 ? "WORKBENCH" : "PACK" };
            var heading = InventoryLayout.At(viewport, false, container == null && crafting.Width == 2 && crafting.Station == CraftingStation.Standard ? 31 : 7, 6, 140, 9, rows);
            Text(title, heading.X, heading.Y, _menuScale, MdsmUiStyle.Ink);
            if (container == null)
            {
                var caption = InventoryLayout.At(viewport, false, crafting.Width == 2 ? 90 : 29, crafting.Width == 2 ? 17 : 6, 80, 8);
                if (crafting.Width == 2) Text(crafting.Station == CraftingStation.Mortar ? "GRIND / MIX" : "ASSEMBLE", caption.X, caption.Y, _menuScale, MdsmUiStyle.Accent);
                MdsmUiStyle.Arrow(_sprites, _pixel, InventoryLayout.Arrow(viewport, crafting.Width), MdsmUiStyle.Accent);
            }
            else if (Smelting.Machine(container.Block)) MdsmUiStyle.Arrow(_sprites, _pixel, InventoryLayout.At(viewport, false, 79, 35, 24, 17), MdsmUiStyle.Light);
            if (container != null || crafting.Width == 3)
            {
                var captionPack = InventoryLayout.At(viewport, false, container?.Block == BlockType.ElectricCooker ? 65 : 7, (rows > 0 ? 74 + (rows - 3) * 18 : 73), 100, 8, rows);
                Text("INVENTORY", captionPack.X, captionPack.Y, _menuScale, MdsmUiStyle.Light);
            }
        }
        if (!creative && container == null)
        {
            for (int slot = 0; slot < crafting.SlotCount; slot++) DrawSlot(crafting[slot], InventoryLayout.CraftingSlot(viewport, crafting.Width, slot), mouse, false);
            DrawSlot(crafting.Preview, InventoryLayout.Output(viewport, crafting.Width), mouse, false);
        }
        bool showPlayerPreview = container == null && (!creative || !_creativeItems) && crafting.Width == 2 && crafting.Station == CraftingStation.Standard;
        if (showPlayerPreview)
        {
            Rectangle preview = InventoryLayout.PlayerPreview(viewport, creative);
            int edge = _menuScale;
            Fill(preview, MdsmUiStyle.Edge);
            Fill(new(preview.X + edge, preview.Y + edge, Math.Max(1, preview.Width - edge), Math.Max(1, preview.Height - edge)), MdsmUiStyle.Light);
            Fill(new(preview.X + edge, preview.Y + edge, Math.Max(1, preview.Width - edge * 2), Math.Max(1, preview.Height - edge * 2)), new Color(18, 22, 26));
            for (int slot = 0; slot < Inventory.EquipmentSlotCount; slot++)
            {
                var bounds = InventoryLayout.Equipment(viewport, slot, creative);
                var stack = interaction.Inventory.Equipped(slot);
                DrawSlot(stack, bounds, mouse, false);
                if (stack.IsEmpty) Text(slot switch { 0 => "H", 1 => "C", 2 => "L", 3 => "B", _ => "F" }, bounds.Center.X - 3 * _menuScale, bounds.Center.Y - 3 * _menuScale, _menuScale, MdsmUiStyle.Light);
            }
        }
        if (container != null)
        {
            for (int slot = 0; slot < container.SlotCount; slot++) DrawSlot(container[slot], InventoryLayout.ContainerSlot(viewport, container.Block, slot, false, rows), mouse, false);
            if (IndustrialContent.Controller(container.Block) || IndustrialContent.Storage(container.Block)) DrawIndustrial(session, container, viewport, remoteStats);
            if (AdvancedProcessing.Machine(container.Block)) DrawElectricMachine(session, container, viewport, remoteStats);
            if (container.Block is BlockType.CoalGenerator or BlockType.AccessPanel or BlockType.OutputPanel)
                DrawElectrical(session, container, viewport, remoteStats);
            if (Smelting.Machine(container.Block))
            {
                int progress = (int)(24 * container.Progress / Smelting.Seconds);
                for (int x = 0; x < progress; x++) for (int y = 0; y < 17; y++)
                    if (x < 15 ? y >= 6 && y <= 10 : Math.Abs(y - 8) <= 23 - x) Fill(InventoryLayout.At(viewport, false, 79 + x, 35 + y, 1, 1), Color.White);
                int lit = (int)(12 * container.Burn / Math.Max(1, container.BurnTotal));
                for (int y = 12 - lit; y < 12; y++) for (int x = 0; x < 12; x++)
                    if (Math.Abs(x - 5.5f) < (y < 5 ? y * .65f + 1 : 5.5f)) Fill(InventoryLayout.At(viewport, false, 56 + x, 38 + y, 1, 1), y > 7 && x > 3 && x < 8 ? Color.Yellow : Color.OrangeRed);
            }
        }
        for (int slot = 0; slot < 36; slot++)
            if (!creative || !_creativeItems || slot < 9)
                DrawSlot(interaction.Inventory[slot], InventoryLayout.Slot(viewport, slot, creative, rows), mouse, false);
        if (creative)
        {
            if (!_creativeItems)
            {
                Rectangle trash = InventoryLayout.CreativeDelete(viewport);
                int edge = _menuScale;
                Fill(trash, new Color(23, 13, 12));
                Fill(new(trash.X + edge, trash.Y + edge, trash.Width - edge, trash.Height - edge), new Color(140, 63, 39));
                Fill(new(trash.X + edge, trash.Y + edge, trash.Width - edge * 2, trash.Height - edge * 2), new Color(67, 17, 5));
                if (trash.Contains(mouse.Position)) Fill(trash, Color.White * .15f);
                for (int n = -3; n <= 3; n++)
                {
                    Fill(new(trash.Center.X + n * edge, trash.Center.Y + n * edge, edge, edge), new Color(180, 71, 35));
                    Fill(new(trash.Center.X + n * edge, trash.Center.Y - n * edge, edge, edge), new Color(180, 71, 35));
                }
            }
            if (_creativeItems)
            {
                if (SelectedCategory == CreativeCategory.Search)
                {
                    Rectangle search = InventoryLayout.BrowserSearch(viewport);
                    Fill(search, SearchFocused ? MdsmUiStyle.Light : MdsmUiStyle.Inset);
                    Text(PixelFont.Fit(SearchText.Length == 0 ? "SEARCH..." : SearchText.ToUpperInvariant(), Math.Max(1, (search.Width - 4 * _menuScale) / (6 * _menuScale))), search.X + 2 * _menuScale, search.Center.Y - 7 * _menuScale / 2, _menuScale, Color.White);
                }
                int browserRows = InventoryLayout.BrowserRows(viewport);
                _creativeScroll = Math.Clamp(_creativeScroll, 0, MaximumScroll(browserRows));
                var track = InventoryLayout.BrowserTrack(viewport);
                Fill(track, MdsmUiStyle.Inset);
                MdsmUiStyle.ScrollThumb(_sprites, _pixel, ScrollThumb(track, browserRows), _menuScale);
                for (int slot = 0; slot < browserRows * 9; slot++)
                {
                    int visible = _creativeScroll * 9 + slot;
                    var bounds = InventoryLayout.BrowserSlot(viewport, slot);
                    Fill(bounds, MdsmUiStyle.Inset);
                    DrawSlot(visible < _filteredCount ? CatalogIcons[_filtered[visible]] : default, bounds, mouse, false, true);
                }
            }
        }
        if (Message.Length > 0) Text(PixelFont.Fit(Message, Math.Max(1, (viewport.Width - 16) / 6)), 8, viewport.Height - 12, 1, Color.Salmon);
        if (showPlayerPreview && playerRenderer != null)
        {
            _sprites.End();
            Rectangle preview = InventoryLayout.PlayerPreview(viewport, creative);
            int pad = _menuScale;
            Rectangle innerPreview = new(preview.X + pad, preview.Y + pad, Math.Max(1, preview.Width - pad * 2), Math.Max(1, preview.Height - pad * 2));
            var previewState = new MDSM.Rendering.PlayerVisualState(
                Position: Vector3.Zero, BodyYaw: 0f, HeadYaw: 0f, HeadPitch: 0f,
                WalkPhase: 0f, WalkBlend: 0f, SprintBlend: 0f, AnimTime: session.PlayerVisual.AnimTime,
                VerticalSpeed: 0f, SwingProgress: 0f,
                Crouching: false, Grounded: true, Swimming: false, Flying: false, RidingBoat: false, Hurt: false,
                ColorIndex: playerColor,
                HeldItem: default,
                Helmet: interaction.Inventory.Equipped((int)ArmorSlot.Helmet).Item,
                Chestplate: interaction.Inventory.Equipped((int)ArmorSlot.Chestplate).Item,
                Leggings: interaction.Inventory.Equipped((int)ArmorSlot.Leggings).Item,
                Boots: interaction.Inventory.Equipped((int)ArmorSlot.Boots).Item,
                Face: interaction.Inventory.Equipped((int)ArmorSlot.Face).Item);
            playerRenderer.DrawInventoryPreview(innerPreview, in previewState, mouse, viewport);
            _sprites.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
        }
        if (interaction.Cursor.IsEmpty && !_hovered.IsEmpty)
        {
            if (_tooltipStack != _hovered)
            {
                _tooltipStack = _hovered;
                _tooltip = ItemTooltips.Build(_hovered);
            }
            int lineCount = 1 + (_tooltip.Details?.Length ?? 0);
            Rectangle box = InventoryLayout.Tooltip(viewport, mouse.Position, _tooltip.MaxCharacters, lineCount, InventoryLayout.TooltipScale(_menuScale), out Point origin, out int tooltipScale);
            Fill(box, new Color(56, 76, 120, 235));
            Rectangle inner = new(box.X + 1, box.Y + 1, Math.Max(1, box.Width - 2), Math.Max(1, box.Height - 2));
            Fill(inner, Color.Black * .92f);
            Text(_tooltip.Title, origin.X, origin.Y, tooltipScale, Color.White);
            var details = _tooltip.Details;
            for (int i = 0; i < details.Length; i++)
                Text(details[i], origin.X, origin.Y + (i + 1) * InventoryLayout.TooltipLineAdvance * tooltipScale, tooltipScale, ItemTooltips.DetailColor);
        }
        ItemIcons.Draw(_sprites, _atlas, _pixel, interaction.Cursor, new Rectangle(mouse.X + 8, mouse.Y + 8, 42, 42));
        _sprites.End();
    }

    private void DrawSlot(ItemStack stack, Rectangle bounds, MouseState mouse, bool selected, bool catalog = false, bool frame = true)
    {
        if (bounds.Contains(mouse.Position) && !stack.IsEmpty) _hovered = stack;
        if (frame)
        {
            Fill(bounds, MdsmUiStyle.Edge);
            int edge = _menuScale;
            Fill(new(bounds.X + edge, bounds.Y + edge, bounds.Width - edge, bounds.Height - edge), MdsmUiStyle.Light);
            Fill(new(bounds.X + edge, bounds.Y + edge, bounds.Width - edge * 2, bounds.Height - edge * 2), MdsmUiStyle.Inset);
        }
        if (bounds.Contains(mouse.Position)) Fill(bounds, Color.White * .22f);
        ItemIcons.Draw(_sprites, _atlas, _pixel, stack, bounds, !catalog && stack.Count > 1, _menuScale, Math.Max(1, (bounds.Width - 16 * _menuScale) / 2));
    }
}
