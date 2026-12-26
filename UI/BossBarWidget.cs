using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Entities;

namespace MDSM.UI;

/// <summary>
/// Retro HUD boss bar widget. Draws nothing (zero allocations) when no boss encounter is active.
/// </summary>
internal static class BossBarWidget
{
    public static void Draw(SpriteBatch sprites, Texture2D pixel, Viewport viewport, IReadOnlyList<BossBarSnapshot> bars)
    {
        if (bars == null || bars.Count == 0) return;
        int scale = viewport.Width >= 900 ? 2 : 1;
        int barWidth = Math.Min(viewport.Width - 32, 182 * scale);
        int barHeight = 5 * scale;
        int x = viewport.X + (viewport.Width - barWidth) / 2;
        int y = viewport.Y + 8 * scale;
        int maxShown = Math.Min(bars.Count, 3);
        int maxChars = Math.Max(8, barWidth / (6 * scale));

        for (int i = 0; i < maxShown; i++)
        {
            BossBarSnapshot bar = bars[i];
            string title = PixelFont.Fit((bar.Title ?? "BOSS").ToUpperInvariant(), maxChars);
            int titleX = viewport.X + (viewport.Width - title.Length * 6 * scale) / 2;
            PixelFont.Draw(sprites, pixel, title, titleX + scale, y + scale, scale, Color.Black * 0.8f);
            PixelFont.Draw(sprites, pixel, title, titleX, y, scale, Color.White);

            int fillY = y + 9 * scale;
            Rectangle outer = new(x - scale, fillY - scale, barWidth + 2 * scale, barHeight + 2 * scale);
            sprites.Draw(pixel, outer, Color.Black * 0.85f);
            Rectangle track = new(x, fillY, barWidth, barHeight);
            sprites.Draw(pixel, track, MdsmUiStyle.Inset);

            uint rgba = bar.AccentColorRgba;
            Color accent = rgba == 0
                ? new Color(185, 52, 68)
                : new Color((byte)((rgba >> 24) & 0xFF), (byte)((rgba >> 16) & 0xFF), (byte)((rgba >> 8) & 0xFF), (byte)(rgba & 0xFF));
            int filled = (int)MathF.Round(barWidth * bar.Fraction);
            if (filled > 0)
            {
                sprites.Draw(pixel, new Rectangle(x, fillY, filled, barHeight), accent);
                sprites.Draw(pixel, new Rectangle(x, fillY, filled, scale), Color.Lerp(accent, Color.White, 0.3f));
            }
            y += 19 * scale;
        }
    }
}
