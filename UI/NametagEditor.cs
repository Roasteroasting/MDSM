using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MDSM.Inventories;
using MDSM.Worlds;

namespace MDSM.UI;

internal sealed class NametagEditor : IDisposable
{
    private readonly SpriteBatch _sprites;
    private readonly Texture2D _pixel;
    private Inventory _inventory;
    private int _slot;
    private string _text = "";

    public NametagEditor(GraphicsDevice device)
    {
        _sprites = new(device);
        _pixel = new(device, 1, 1);
        _pixel.SetData(new[] { Color.White });
    }

    public bool IsOpen => _inventory != null;

    public void Open(Inventory inventory, int slot)
    {
        _inventory = inventory;
        _slot = slot;
        _text = "";
    }

    public void Close()
    {
        _inventory = null;
        _text = "";
    }

    public void TextInput(char c)
    {
        if (_inventory == null) return;
        if (c == '\b')
        {
            if (_text.Length > 0) _text = _text[..^1];
        }
        else if (c >= ' ' && c <= '~' && _text.Length < WildlifeContent.MaxNametagLength)
        {
            _text += c;
        }
    }

    public void Paste(string raw)
    {
        if (_inventory == null || string.IsNullOrEmpty(raw)) return;
        int scanned = 0;
        foreach (char c in raw)
        {
            if (++scanned > 256 || _text.Length >= WildlifeContent.MaxNametagLength) break;
            if (c >= ' ' && c <= '~') _text += c;
        }
    }

    private static Rectangle CancelButton(Viewport v) => new(v.Width / 2 - 124, v.Height / 2 + 24, 118, 28);
    private static Rectangle ConfirmButton(Viewport v) => new(v.Width / 2 + 6, v.Height / 2 + 24, 118, 28);

    public bool Update(KeyboardState keys, KeyboardState previous, MouseState mouse, MouseState old, Viewport v)
    {
        bool Pressed(Keys k) => keys.IsKeyDown(k) && previous.IsKeyUp(k);
        if ((keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl)) && Pressed(Keys.V))
            Paste(MDSM.Input.ClipboardInput.ReadText());
        if (Pressed(Keys.Escape)) { Close(); return true; }

        bool clicked = mouse.LeftButton == ButtonState.Pressed && old.LeftButton == ButtonState.Released;
        if (clicked && CancelButton(v).Contains(mouse.Position)) { Close(); return true; }
        if (Pressed(Keys.Enter) || (clicked && ConfirmButton(v).Contains(mouse.Position)))
        {
            if (Commit()) { Close(); return true; }
            return false;
        }
        return false;
    }

    public bool Commit()
    {
        if (_inventory == null) return false;
        string clean = WildlifeContent.SanitizeCustomName(_text);
        if (string.IsNullOrEmpty(clean)) return false;
        ItemStack current = _inventory[_slot];
        if (current.IsEmpty || current.Item != WildlifeContent.Nametag || current.CustomName != null) return false;
        _inventory.SetSlot(_slot, current.WithCustomName(clean));
        return true;
    }

    public void Draw(Viewport v)
    {
        int scale = v.Width >= 640 ? 2 : 1;
        _sprites.Begin(samplerState: SamplerState.PointClamp);
        _sprites.Draw(_pixel, new Rectangle(0, 0, v.Width, v.Height), Color.Black * 0.65f);
        Rectangle panel = new(v.Width / 2 - 142, v.Height / 2 - 66, 284, 136);
        _sprites.Draw(_pixel, panel, new Color(115, 112, 104));
        _sprites.Draw(_pixel, new Rectangle(panel.X + 2, panel.Y + 2, panel.Width - 4, panel.Height - 4), new Color(46, 44, 40));

        string title = "NAME SLIME TAG";
        PixelFont.Draw(_sprites, _pixel, title, v.Width / 2 - title.Length * 3 * scale, panel.Y + 14, scale, Color.White);

        Rectangle inputBox = new(v.Width / 2 - 124, v.Height / 2 - 16, 248, 26);
        _sprites.Draw(_pixel, inputBox, new Color(140, 136, 126));
        _sprites.Draw(_pixel, new Rectangle(inputBox.X + 2, inputBox.Y + 2, inputBox.Width - 4, inputBox.Height - 4), new Color(24, 24, 28));
        string shown = _text + "_";
        PixelFont.Draw(_sprites, _pixel, shown, inputBox.X + 8, inputBox.Y + 9, 1, Color.White);

        DrawButton(CancelButton(v), "CANCEL", new Color(82, 54, 52));
        bool canWrite = !string.IsNullOrWhiteSpace(_text);
        DrawButton(ConfirmButton(v), "WRITE NAME", canWrite ? new Color(56, 92, 58) : new Color(58, 58, 58));

        PixelFont.Draw(_sprites, _pixel, "MAX 20 CHARS  (LOCKED ONCE WRITTEN)", Math.Max(4, v.Width / 2 - 105), panel.Bottom + 8, 1, Color.LightGray);
        _sprites.End();

        void DrawButton(Rectangle rect, string label, Color fill)
        {
            _sprites.Draw(_pixel, rect, new Color(138, 134, 122));
            _sprites.Draw(_pixel, new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, rect.Height - 4), fill);
            PixelFont.Draw(_sprites, _pixel, label, rect.Center.X - label.Length * 3, rect.Center.Y - 3, 1, Color.White);
        }
    }

    public void Dispose()
    {
        _sprites.Dispose();
        _pixel.Dispose();
    }
}
