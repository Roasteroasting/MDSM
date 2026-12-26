using System;
using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Inventories;
using MDSM.Rendering;

namespace MDSM.UI;

internal static class ItemIcons
{
    private static readonly string[] Counts = CreateCounts();

    private static string[] CreateCounts()
    {
        var values = new string[65];
        for (int i = 1; i < values.Length; i++) values[i] = i.ToString(CultureInfo.InvariantCulture);
        return values;
    }

    public static void Draw(SpriteBatch sprites, TextureAtlas atlas, Texture2D pixel, ItemStack stack, Rectangle bounds, bool showCount = true, int? guiScale = null, int? iconInset = null)
    {
        if (stack.IsEmpty || !Items.IsDefined(stack.Item)) return;
        int inset = iconInset ?? (guiScale.HasValue ? 2 * guiScale.Value : Math.Max(3, bounds.Width / 6));
        int side = Math.Max(1, Math.Min(bounds.Width, bounds.Height) - inset * 2);
        Rectangle icon = new(bounds.Center.X - side / 2, bounds.Center.Y - side / 2, side, side);
        if (atlas.Icons.IsModel(stack.Item))
            sprites.Draw(atlas.Icons.ModelTexture(stack.Item), icon, atlas.Icons.ModelSource(stack.Item), Color.White);
        else
        {
            Rectangle source = atlas.Icons.SpriteSource(stack.Item, atlas.ItemSource(stack.Item));
            int width = Math.Max(1, (int)MathF.Round(side * source.Width / 16f));
            int height = Math.Max(1, (int)MathF.Round(side * source.Height / 16f));
            sprites.Draw(atlas.ItemTexture(stack.Item), new Rectangle(icon.Center.X - width / 2, icon.Center.Y - height / 2, width, height), source, PortableBlockSprites.Tint(stack.Item));
        }
        string count = Counts[stack.Count];
        int scale = guiScale ?? (bounds.Width >= 42 ? 2 : 1);
        int x = bounds.Right - 3 - count.Length * 6 * scale, y = bounds.Bottom - 3 - 7 * scale;
        if (showCount && stack.Limit > 1)
        {
            PixelFont.Draw(sprites, pixel, count, x + 1, y + 1, scale, Color.Black);
            PixelFont.Draw(sprites, pixel, count, x, y, scale, Color.White);
        }
        int maximum = Items.Get(stack.Item).Durability;
        if (maximum > 0 && stack.Durability < maximum)
        {
            float fraction = stack.Durability / (float)maximum;
            var bar = new Rectangle(bounds.X + 3, bounds.Bottom - 4, bounds.Width - 6, 3);
            sprites.Draw(pixel, bar, Color.Black);
            sprites.Draw(pixel, new Rectangle(bar.X, bar.Y, Math.Max(1, (int)(bar.Width * fraction)), 2), new Color(1 - fraction, fraction, 0));
        }
    }
}
