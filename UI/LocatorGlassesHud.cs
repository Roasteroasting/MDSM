using System;
using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.UI;

public readonly record struct LocatorHudSnapshot(
    string BiomeName,
    int X,
    int Y,
    int Z,
    string ClockText,
    string LayerName,
    bool ShowGearGuidance,
    string RecommendedArmor,
    string RecommendedTool,
    bool InsufficientGearWarning);

/// <summary>
/// Sleek green-and-black bordered visor overlay rendered when Locator Glasses
/// are equipped in the Face slot. Zero per-frame heap allocations during Draw.
/// </summary>
internal sealed class LocatorGlassesHud
{
    private static readonly Color FrameBorder = new(44, 214, 96);
    private static readonly Color FrameGlow = new(18, 92, 42);
    private static readonly Color FrameBg = new(6, 16, 9, 218);
    private static readonly Color TextPrimary = new(116, 255, 146);
    private static readonly Color TextDim = new(68, 178, 98);
    private static readonly Color TextWarn = new(255, 118, 84);

    private readonly char[] _lineBiome = new char[40];
    private readonly char[] _lineCoords = new char[40];
    private readonly char[] _lineClock = new char[24];
    private readonly char[] _lineLayer = new char[32];
    private readonly char[] _lineGear = new char[44];
    private readonly char[] _lineWarn = new char[24];
    private int _lenBiome, _lenCoords, _lenClock, _lenLayer, _lenGear, _lenWarn;
    private bool _showGear, _showWarn;
    private double _refreshElapsed = 1.0;
    private int _lastX = int.MinValue, _lastY = int.MinValue, _lastZ = int.MinValue;
    private int _lastMinute = -1;
    private bool _lastProtected = true;

    /// <summary>
    /// Formats in-game WorldTime seconds (0 = sunrise 6:00 AM, 300 = noon 12:00 PM,
    /// 600 = sunset 6:00 PM, 900 = midnight 12:00 AM) as a 12-hour AM/PM string.
    /// </summary>
    public static string FormatClock12Hour(double worldTimeSeconds)
    {
        Span<char> buf = stackalloc char[10];
        int len = FormatClockInto(worldTimeSeconds, buf);
        return new string(buf[..len]);
    }

    internal static int FormatClockInto(double worldTimeSeconds, Span<char> dest)
    {
        double wrapped = worldTimeSeconds % WorldTime.DaySeconds;
        if (wrapped < 0) wrapped += WorldTime.DaySeconds;
        // Sunrise (0s) = 06:00 (360 minutes). Full 1200s day = 1440 minutes.
        int totalMinutes = (int)Math.Floor(wrapped / WorldTime.DaySeconds * 1440.0 + 0.0001) + 360;
        totalMinutes %= 1440;
        int hour24 = totalMinutes / 60;
        int minute = totalMinutes % 60;
        bool pm = hour24 >= 12;
        int hour12 = hour24 % 12;
        if (hour12 == 0) hour12 = 12;

        int pos = 0;
        hour12.TryFormat(dest[pos..], out int hw, default, CultureInfo.InvariantCulture);
        pos += hw;
        dest[pos++] = ':';
        dest[pos++] = (char)('0' + minute / 10);
        dest[pos++] = (char)('0' + minute % 10);
        dest[pos++] = ' ';
        dest[pos++] = pm ? 'P' : 'A';
        dest[pos++] = 'M';
        return pos;
    }

    public static LocatorHudSnapshot Capture(World world, Inventory inventory, WorldPosition position)
    {
        int x = (int)Math.Floor(position.X);
        int y = (int)Math.Floor(position.Y);
        int z = (int)Math.Floor(position.Z);
        Biome biome = world.Climate.At(x, z);
        var layer = DepthHeatSystem.GetLayerAtY(y);
        bool belowZero = layer.HasHeat;
        bool isProtected = DepthHeatSystem.IsPlayerProtectedAtY(inventory, y);
        return new LocatorHudSnapshot(
            BiomeName: Climate.DisplayName(biome).ToUpperInvariant(),
            X: x, Y: y, Z: z,
            ClockText: FormatClock12Hour(world.Time.Seconds),
            LayerName: DepthHeatSystem.ShortLayerName(layer),
            ShowGearGuidance: belowZero,
            RecommendedArmor: belowZero ? DepthHeatSystem.ShortTierName(layer.MinArmorHeatTier) : "",
            RecommendedTool: belowZero ? DepthHeatSystem.ShortTierName(layer.MinToolHeatTier) : "",
            InsufficientGearWarning: belowZero && !isProtected);
    }

    public void Draw(SpriteBatch sprites, Texture2D pixel, Viewport viewport, World world, Inventory inventory,
        WorldPosition position, double elapsedSeconds, int topOffsetY)
    {
        int x = (int)Math.Floor(position.X);
        int y = (int)Math.Floor(position.Y);
        int z = (int)Math.Floor(position.Z);
        double wrapped = world.Time.Seconds % WorldTime.DaySeconds;
        if (wrapped < 0) wrapped += WorldTime.DaySeconds;
        int minute = ((int)Math.Floor(wrapped / WorldTime.DaySeconds * 1440.0 + 0.0001) + 360) % 1440;
        bool isProtected = DepthHeatSystem.IsPlayerProtectedAtY(inventory, y);

        _refreshElapsed += elapsedSeconds;
        if (_lenBiome == 0 || x != _lastX || y != _lastY || z != _lastZ || minute != _lastMinute || isProtected != _lastProtected || _refreshElapsed >= 0.2)
        {
            _refreshElapsed = 0;
            _lastX = x; _lastY = y; _lastZ = z; _lastMinute = minute; _lastProtected = isProtected;

            Biome biome = world.Climate.At(x, z);
            var layer = DepthHeatSystem.GetLayerAtY(y);

            _lenBiome = 0;
            Append(_lineBiome, ref _lenBiome, "BIOME ");
            AppendUpper(_lineBiome, ref _lenBiome, Climate.DisplayName(biome));

            _lenCoords = 0;
            Append(_lineCoords, ref _lenCoords, "XYZ ");
            AppendInt(_lineCoords, ref _lenCoords, x);
            Append(_lineCoords, ref _lenCoords, ", ");
            AppendInt(_lineCoords, ref _lenCoords, y);
            Append(_lineCoords, ref _lenCoords, ", ");
            AppendInt(_lineCoords, ref _lenCoords, z);

            _lenClock = 0;
            Append(_lineClock, ref _lenClock, "TIME ");
            _lenClock += FormatClockInto(world.Time.Seconds, _lineClock.AsSpan(_lenClock));

            _lenLayer = 0;
            Append(_lineLayer, ref _lenLayer, "LAYER ");
            Append(_lineLayer, ref _lenLayer, DepthHeatSystem.ShortLayerName(layer));

            _showGear = layer.HasHeat;
            _showWarn = layer.HasHeat && !isProtected;
            if (_showGear)
            {
                _lenGear = 0;
                Append(_lineGear, ref _lenGear, "GEAR ");
                Append(_lineGear, ref _lenGear, DepthHeatSystem.ShortTierName(layer.MinArmorHeatTier));
                Append(_lineGear, ref _lenGear, " / ");
                Append(_lineGear, ref _lenGear, DepthHeatSystem.ShortTierName(layer.MinToolHeatTier));
            }
            if (_showWarn)
            {
                _lenWarn = 0;
                Append(_lineWarn, ref _lenWarn, "WARN: LOW GEAR!");
            }
        }

        int maxChars = Math.Max(Math.Max(_lenBiome, _lenCoords), Math.Max(_lenClock, _lenLayer));
        if (_showGear) maxChars = Math.Max(maxChars, _lenGear);
        if (_showWarn) maxChars = Math.Max(maxChars, _lenWarn);

        int scale = viewport.Width >= 1000 ? 2 : 1;
        int lineCount = 4 + (_showGear ? 1 : 0) + (_showWarn ? 1 : 0);
        int lineAdvance = 9 * scale;
        int padX = 5 * scale;
        int padY = 4 * scale;
        int boxW = maxChars * 6 * scale + padX * 2;
        int boxH = lineCount * lineAdvance - 2 * scale + padY * 2;
        int bx = 8;
        int by = Math.Max(8, topOffsetY);

        var outer = new Rectangle(bx, by, boxW, boxH);
        sprites.Draw(pixel, outer, FrameBorder);
        sprites.Draw(pixel, new Rectangle(bx + scale, by + scale, Math.Max(1, boxW - scale * 2), Math.Max(1, boxH - scale * 2)), FrameGlow);
        sprites.Draw(pixel, new Rectangle(bx + scale * 2, by + scale * 2, Math.Max(1, boxW - scale * 4), Math.Max(1, boxH - scale * 4)), FrameBg);

        int tx = bx + padX;
        int ty = by + padY;
        DrawLine(sprites, pixel, _lineBiome.AsSpan(0, _lenBiome), tx, ty, scale, TextPrimary); ty += lineAdvance;
        DrawLine(sprites, pixel, _lineCoords.AsSpan(0, _lenCoords), tx, ty, scale, TextDim); ty += lineAdvance;
        DrawLine(sprites, pixel, _lineClock.AsSpan(0, _lenClock), tx, ty, scale, TextPrimary); ty += lineAdvance;
        DrawLine(sprites, pixel, _lineLayer.AsSpan(0, _lenLayer), tx, ty, scale, _showGear ? TextPrimary : TextDim); ty += lineAdvance;
        if (_showGear)
        {
            DrawLine(sprites, pixel, _lineGear.AsSpan(0, _lenGear), tx, ty, scale, TextDim);
            ty += lineAdvance;
        }
        if (_showWarn)
            DrawLine(sprites, pixel, _lineWarn.AsSpan(0, _lenWarn), tx, ty, scale, TextWarn);
    }

    private static void DrawLine(SpriteBatch sprites, Texture2D pixel, ReadOnlySpan<char> text, int x, int y, int scale, Color color)
    {
        PixelFont.Draw(sprites, pixel, text, x + scale, y + scale, scale, Color.Black * 0.7f);
        PixelFont.Draw(sprites, pixel, text, x, y, scale, color);
    }

    private static void Append(char[] buf, ref int len, string text)
    {
        int copy = Math.Min(text.Length, buf.Length - len);
        if (copy <= 0) return;
        text.AsSpan(0, copy).CopyTo(buf.AsSpan(len));
        len += copy;
    }

    private static void AppendUpper(char[] buf, ref int len, string text)
    {
        int copy = Math.Min(text.Length, buf.Length - len);
        for (int i = 0; i < copy; i++)
            buf[len + i] = char.ToUpperInvariant(text[i]);
        len += copy;
    }

    private static void AppendInt(char[] buf, ref int len, int value)
    {
        if (value.TryFormat(buf.AsSpan(len), out int written, default, CultureInfo.InvariantCulture))
            len += written;
    }
}
