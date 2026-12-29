using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Inventories;
using MDSM.Worlds;

namespace MDSM.UI;

internal static class InventoryLayout
{
    private static float Scale(Viewport v, bool creative, int rows = 0)
    {
        float value = Math.Min((v.Width - 16f) / (creative ? 195 : 176),
            (v.Height - 16f) / (creative ? 192 : (rows > 0 ? 167 : 166) + Math.Max(0, rows - 3) * 18));
        return value >= 1 ? Math.Min(ClassicHudLayout.Scale(v), MathF.Floor(value)) : Math.Max(.5f, value);
    }

    public static int SlotSize(Viewport v, bool creative = false, int rows = 0) => (int)MathF.Round(18 * Scale(v, creative, rows));

    public static Rectangle Panel(Viewport v, bool creative = false, int rows = 0)
    {
        float s = Scale(v, creative, rows);
        int w = (int)(s * (creative ? 195 : 176));
        int h = (int)(s * (creative ? 192 : (rows > 0 ? 167 : 166) + Math.Max(0, rows - 3) * 18));
        return new(v.X + (v.Width - w) / 2, v.Y + (v.Height - h) / 2, w, h);
    }

    internal static Rectangle At(Viewport v, bool creative, int x, int y, int w, int h, int rows = 0)
    {
        var p = Panel(v, creative, rows);
        float s = Scale(v, creative, rows);
        return new(p.X + (int)MathF.Round(x * s), p.Y + (int)MathF.Round(y * s), (int)MathF.Round(w * s), (int)MathF.Round(h * s));
    }

    public static Rectangle Slot(Viewport v, int slot, bool creative = false, int rows = 0)
    {
        int extra = Math.Max(0, rows - 3) * 18;
        return At(v, creative, (creative ? 8 : 7) + slot % 9 * 18,
            slot < 9 ? (creative ? 139 : rows > 0 ? 142 : 141) + extra : (creative ? 81 : rows > 0 ? 84 : 83) + (slot - 9) / 9 * 18 + extra,
            18, 18, rows);
    }

    public static Rectangle CraftingSlot(Viewport v, int width, int slot, bool creative = false) =>
        At(v, creative, (width == 2 ? 90 : 29) + slot % width * 18, (width == 2 ? 28 : 16) + slot / width * 18, 18, 18);

    public static Rectangle Output(Viewport v, int width, bool creative = false) =>
        At(v, creative, width == 2 ? 146 : 119, width == 2 ? 38 : 30, width == 2 ? 18 : 26, width == 2 ? 18 : 26);

    public static Rectangle Arrow(Viewport v, int width, bool creative = false) =>
        At(v, creative, width == 2 ? 128 : 90, width == 2 ? 40 : 35, width == 2 ? 16 : 22, 14);

    public static Rectangle ContainerSlot(Viewport v, BlockType block, int slot, bool creative = false, int rows = 0)
        => block == BlockType.ElectricFurnace ? At(v, creative, slot < 4 ? 7 + slot % 2 * 18 : 130 + (slot - 4) % 2 * 18, 24 + (slot % 4 / 2) * 18, 18, 18) :
        block == BlockType.ElectricGlassKiln ? At(v, creative, slot == 0 ? 7 : 151, 39, 18, 18) :
        block == BlockType.ElectricCooker ? At(v, creative, slot < 3 ? 7 : 151, 25 + slot % 3 * 18, 18, 18) :
        block == BlockType.CoalGenerator ? At(v, creative, 7, 26, 18, 18) :
        block == BlockType.Chest ? At(v, creative, 7 + slot % 9 * 18, 17 + slot / 9 * 18, 18, 18, rows) :
        At(v, creative, slot == 2 ? 111 : 55, slot == 0 ? 16 : slot == 1 ? 52 : 30, slot == 2 ? 26 : 18, slot == 2 ? 26 : 18);

    internal static Rectangle ElectricRecipeButton(Viewport v, int direction) => At(v, false, direction < 0 ? 7 : 157, 16, 12, 12);

    public static Rectangle HotbarSlot(Viewport viewport, int slot) => ClassicHudLayout.Slot(viewport, slot);

    public static Rectangle Equipment(Viewport v, int slot, bool creative = false) =>
        slot == (int)ArmorSlot.Face
            ? (creative ? At(v, true, 127, 33, 18, 18) : At(v, false, 70, 16, 18, 18))
            : (creative ? At(v, true, slot < 2 ? 53 : 107, slot % 2 == 0 ? 33 : 60, 18, 18) : At(v, false, 7, 7 + slot * 18, 18, 18));

    public static Rectangle PlayerPreview(Viewport v, bool creative = false) =>
        creative ? At(v, true, 73, 33, 32, 45) : At(v, false, 27, 16, 42, 63);

    public static Rectangle Browser(Viewport v) => Panel(v, true);
    public static Rectangle BrowserSearch(Viewport v) => At(v, true, 80, 32, 89, 11);
    internal static Rectangle CreativeDelete(Viewport v) => At(v, true, 173, 139, 18, 18);

    internal static Rectangle BrowserTrack(Viewport v)
    {
        var track = At(v, true, 174, 45, 12, 112);
        track.X = (int)MathF.Round((BrowserSlot(v, 8).Right + Panel(v, true).Right - track.Width) / 2f);
        return track;
    }

    public static int BrowserRows(Viewport v) => 5;
    public static Rectangle BrowserSlot(Viewport v, int slot) => At(v, true, 8 + slot % 9 * 18, 45 + slot / 9 * 18, 18, 18);
    internal static Rectangle CreativeTab(Viewport v, bool items) => CreativeTab(v, items ? CreativeCategory.Search : CreativeCategory.Inventory);

    internal static Rectangle CreativeTab(Viewport v, CreativeCategory tab)
    {
        int index = (int)tab;
        return At(v, true, 8 + (index < 6 ? index : index - 6) * 26, index < 6 ? 2 : 162, 24, 29);
    }

    internal const int TooltipLineAdvance = 9;
    internal static int TooltipScale(int menuScale) => Math.Max(1, (menuScale + 1) / 2);

    internal static Rectangle Tooltip(Viewport v, Point mouse, int characters, int scale, out Point textOrigin, out int textScale)
        => Tooltip(v, mouse, characters, 1, scale, out textOrigin, out textScale);

    internal static Rectangle Tooltip(Viewport v, Point mouse, int maxCharacters, int lineCount, int scale, out Point textOrigin, out int textScale)
    {
        lineCount = Math.Max(1, lineCount);
        int textHeightUnits = 7 + (lineCount - 1) * TooltipLineAdvance;
        int s = Math.Max(1, scale);
        while (s > 1 && (maxCharacters * 6 * s + 6 * s + 4 > v.Width || textHeightUnits * s + 4 * s + 4 > v.Height)) s--;
        int padX = 3 * s, padY = 2 * s;
        int width = maxCharacters * 6 * s + padX * 2;
        int height = textHeightUnits * s + padY * 2;
        int x = Math.Clamp(mouse.X + 8 * s - padX, 2, Math.Max(2, v.Width - width - 2));
        int y = Math.Clamp(mouse.Y - height - 4 * s, 2, Math.Max(2, v.Height - height - 2));
        textOrigin = new(x + padX, y + padY);
        textScale = s;
        return new(x, y, width, height);
    }
}
