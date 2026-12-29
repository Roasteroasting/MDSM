using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Inventories;
using MDSM.Rendering;

namespace MDSM.UI;

internal sealed partial class InventoryScreen : IDisposable
{
    private readonly SpriteBatch _sprites;
    private readonly Texture2D _pixel;
    private readonly TextureAtlas _atlas;
    public string Message { get; private set; } = "";
    private ItemStack _hovered, _tooltipStack;
    private ItemTooltips.TooltipContent _tooltip = new("", Array.Empty<string>(), 0);
    private int _creativeScroll;
    public CreativeCategory SelectedCategory { get; private set; } = CreativeCategory.Search;
    private bool _creativeItems => SelectedCategory != CreativeCategory.Inventory;
    private int _menuScale = 1;
    private int? _scrollGrabOffset;
    private readonly record struct DragSlot(byte Region, int Index);
    private bool _rightDragging;
    private readonly HashSet<DragSlot> _dragVisited = new();
    private const double DoubleClickWindowSeconds = 0.15;
    private DragSlot? _lastLeftClickSlot;
    private double _doubleClickRemaining;
    private readonly int[] _filtered = new int[CreativeCatalog.All.Length];
    private int _filteredCount;
    public bool SearchFocused { get; private set; }
    public string SearchText { get; private set; } = "";

    private static readonly ItemStack[] CatalogIcons = CreateCatalogIcons();

    private static ItemStack[] CreateCatalogIcons()
    {
        var icons = new ItemStack[CreativeCatalog.All.Length];
        for (int i = 0; i < icons.Length; i++) icons[i] = new(CreativeCatalog.All[i], 1);
        return icons;
    }

    public InventoryScreen(GraphicsDevice device, TextureAtlas atlas)
    {
        _atlas = atlas;
        _sprites = new SpriteBatch(device);
        _pixel = new Texture2D(device, 1, 1);
        _pixel.SetData(new[] { Color.White });
        Filter();
    }

    public void Open()
    {
        SelectedCategory = CreativeCategory.Search;
        Message = "";
        SearchFocused = false;
        SearchText = "";
        EndRightDrag();
        ClearDoubleClick();
        Filter();
    }

    public void CannotClose() => Message = "MAKE ROOM FOR HELD ITEMS AND INGREDIENTS.";

    private void EndRightDrag() { _rightDragging = false; _dragVisited.Clear(); }
    private void ClearDoubleClick() { _lastLeftClickSlot = null; _doubleClickRemaining = 0; }

    public void PasteSearch(string text)
    {
        if (!SearchFocused || string.IsNullOrEmpty(text) || SearchText.Length >= 32) return;
        string updated = SearchText;
        int scanned = 0;
        foreach (char c in text)
        {
            if (++scanned > 1024 || c is '\r' or '\n') break;
            if (c >= ' ' && c <= '~')
            {
                updated += c;
                if (updated.Length >= 32) break;
            }
        }
        if (updated != SearchText)
        {
            SearchText = updated;
            Filter();
        }
    }

    public void TextInput(char c)
    {
        if (!SearchFocused) return;
        if (c == '\b') { if (SearchText.Length > 0) SearchText = SearchText[..^1]; }
        else if (c >= ' ' && c <= '~' && SearchText.Length < 32) SearchText += c;
        else return;
        Filter();
    }

    private void Filter()
    {
        _filteredCount = 0;
        _creativeScroll = 0;
        _scrollGrabOffset = null;
        for (int i = 0; i < CatalogIcons.Length; i++)
            if (CreativeCategories.Contains(SelectedCategory, CatalogIcons[i].Item)
                && (SelectedCategory != CreativeCategory.Search || CreativeCatalog.Matches(CatalogIcons[i].Item, SearchText)))
                _filtered[_filteredCount++] = i;
    }

    private int MaximumScroll(int visibleRows) => Math.Max(0, (_filteredCount + 8) / 9 - visibleRows);

    private Rectangle ScrollThumb(Rectangle track, int visibleRows)
    {
        int max = MaximumScroll(visibleRows);
        int height = Math.Clamp(track.Height * visibleRows / (visibleRows + max), Math.Min(8, track.Height), track.Height);
        int top = max == 0 ? 0 : (track.Height - height) * _creativeScroll / max;
        return new(track.X, track.Y + top, track.Width, height);
    }

    private void Text(string text, int x, int y, int scale, Color color) => PixelFont.Draw(_sprites, _pixel, text, x, y, scale, color);
    private void Fill(Rectangle rectangle, Color color) => _sprites.Draw(_pixel, rectangle, color);
    public void Dispose() { _sprites.Dispose(); _pixel.Dispose(); }
}
