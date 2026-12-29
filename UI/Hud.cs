using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using MDSM.Gameplay;
using MDSM.Core;
using MDSM.Inventories;
using MDSM.Rendering;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.UI;

public sealed class Hud : IDisposable
{
    private readonly SpriteBatch _sprites;
    private readonly Texture2D _pixel;
    private readonly TextureAtlas _atlas;
    private readonly ClassicHudGraphics _graphics;
    private readonly HotbarItemLabel _selectedLabel = new();
    private readonly LocatorGlassesHud _locatorHud = new();
    private readonly string[] _debugLines = new string[13];
    private readonly (int Start, int Length)[] _noticeLines = new (int, int)[8];
    private readonly char[] _profLine0 = new char[64];
    private readonly char[] _profLine1 = new char[64];
    private readonly char[] _profLine2 = new char[64];
    private int _profLen0, _profLen1, _profLen2;
    private double _fpsElapsed;
    private double _debugElapsed;
    private int _frameCount;
    private int _fps;

    public Hud(GraphicsDevice device, TextureAtlas atlas)
    {
        _sprites = new SpriteBatch(device);
        _pixel = new Texture2D(device, 1, 1);
        _pixel.SetData(new[] { Color.White });
        _atlas = atlas;
        _graphics=new(device);
    }

    public void InvalidateDebug() => _debugElapsed = 0.2;
    public void ResetSelectionLabel() => _selectedLabel.Reset();

    public void Draw(Viewport viewport, Inventory inventory, bool captured, bool showDebug,
        Vector3 playerPosition, World world, GameTime gameTime, string notification = null, float miningProgress = 0,
        int health = Player.MaximumHealth, bool visible = true, WorldRenderer renderer = null, FrameDiagnostics diagnostics = null,
        float bowPower=0,bool creative=false,BreathMeter breath=null,WorldPosition? exactPosition=null,bool bootSprint=false,
        string multiplayerDebug=null, IReadOnlyList<string> playerList=null, IReadOnlyList<(string Text, float Alpha)> chatLines=null,
        IReadOnlyList<MDSM.Entities.BossBarSnapshot> bossBars=null, int chatBottomPadding=0)
    {
        double elapsed = gameTime.ElapsedGameTime.TotalSeconds;
        _selectedLabel.Update(inventory, captured, elapsed);
        UpdateDebug(showDebug && visible, exactPosition??world.AbsolutePosition(playerPosition), world, elapsed, renderer, diagnostics);
        if (!visible) return;
        int width = viewport.Width, height = viewport.Height;
        _sprites.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp,
            DepthStencilState.None, RasterizerState.CullNone);

        int textScale = width >= 900 ? 2 : 1;
        int scale=ClassicHudLayout.Scale(viewport);
        _sprites.Draw(_graphics.Bar,ClassicHudLayout.Bar(viewport),Color.White);
        _sprites.Draw(_graphics.Selection,ClassicHudLayout.Selection(viewport,inventory.SelectedSlot),Color.White);
        for (int i = 0; i < Inventory.HotbarSlots; i++)
        {
            Rectangle bounds = InventoryLayout.HotbarSlot(viewport, i);
            ItemIcons.Draw(_sprites, _atlas, _pixel, inventory[i], bounds,inventory[i].Count>1,scale);
        }
        if (!creative) HealthHud.Draw(_sprites, _pixel, viewport, health);
        ArmorHud.Draw(_sprites,_pixel,viewport,inventory.ArmorPoints);
        if (inventory.Equipped((int)ArmorSlot.Boots).Item==Items.RunningBoots)
        {
            Rectangle indicator=ClassicHudLayout.BootsIndicator(viewport);
            MdsmUiStyle.Frame(_sprites,_pixel,indicator,scale);
            Fill(new(indicator.X+2*scale,indicator.Y+2*scale,4*scale,4*scale),
                bootSprint ? new Color(38,227,94) : new Color(25,29,31));
            Fill(new(indicator.X+3*scale,indicator.Y+2*scale,2*scale,scale),
                bootSprint ? new Color(168,255,179) : new Color(65,73,76));
        }
        if (!creative && breath?.Submerged == true) BreathHud.Draw(_sprites, _pixel, viewport, inventory.ArmorPoints, breath.Bubbles);

        string selectedName = _selectedLabel.Text;
        if (selectedName.Length > 0)
        {
            float alpha = _selectedLabel.Alpha;
            bool hasBoots = inventory.Equipped((int)ArmorSlot.Boots).Item == Items.RunningBoots;
            Rectangle label = ClassicHudLayout.SelectedItemLabel(viewport, selectedName.Length, creative,
                inventory.ArmorPoints, hasBoots, !creative && breath?.Submerged == true, out int labelScale);
            Text(selectedName, label.X + labelScale, label.Y + labelScale, labelScale, Color.Black * (alpha * 0.75f));
            Text(selectedName, label.X, label.Y, labelScale, Color.White * alpha);
        }

        // Bow draw feedback uses the first-person held bow pull-back animation;
        // world crack overlays provide mining feedback, as in Beta.

        int locatorTopY = 8;
        if (!string.IsNullOrEmpty(notification))
        {
            int max = ClassicHudLayout.NotificationMaxChars(viewport, textScale);
            int lineCount = 0, maxChars = 1, pos = 0, total = notification.Length;
            while (pos < total && lineCount < _noticeLines.Length)
            {
                while (pos < total && notification[pos] == ' ') pos++;
                if (pos >= total) break;
                int count = Math.Min(max, total - pos);
                if (pos + count < total)
                {
                    int space = notification.AsSpan(pos, count).LastIndexOf(' ');
                    if (space > 0) count = space;
                }
                int len = count;
                while (len > 0 && notification[pos + len - 1] == ' ') len--;
                if (len > 0)
                {
                    _noticeLines[lineCount++] = (pos, len);
                    if (len > maxChars) maxChars = len;
                }
                pos += count;
            }
            if (lineCount > 0)
            {
                Rectangle box = ClassicHudLayout.NotificationBox(viewport, maxChars, lineCount, out Point origin, out int noticeScale);
                locatorTopY = box.Bottom + 6;
                MdsmUiStyle.Frame(_sprites, _pixel, box, noticeScale);
                Fill(new Rectangle(box.X + 2 * noticeScale, box.Y + 2 * noticeScale, 2 * noticeScale, Math.Max(1, box.Height - 4 * noticeScale)), MdsmUiStyle.Accent);
                for (int i = 0; i < lineCount; i++)
                {
                    var (start, len) = _noticeLines[i];
                    ReadOnlySpan<char> line = notification.AsSpan(start, len);
                    int ly = origin.Y + i * 10 * noticeScale;
                    PixelFont.Draw(_sprites, _pixel, line, origin.X + noticeScale, ly + noticeScale, noticeScale, Color.Black * 0.55f);
                    PixelFont.Draw(_sprites, _pixel, line, origin.X, ly, noticeScale, MdsmUiStyle.Ink);
                }
            }
        }

        if (inventory.Equipped((int)ArmorSlot.Face).Item == SubterraneanContent.LocatorGlasses)
            _locatorHud.Draw(_sprites, _pixel, viewport, world, inventory, exactPosition ?? world.AbsolutePosition(playerPosition), elapsed, locatorTopY);

        if (showDebug)
        {
            int extra = string.IsNullOrEmpty(multiplayerDebug) ? 0 : 1;
            int panelWidth = 260 * textScale;
            int panelX = Math.Max(8, width - panelWidth - 8);
            int panelY = width >= 900 ? 8 : 56;
            int totalRows = _debugLines.Length + 3 + extra;
            Fill(new Rectangle(panelX, panelY, panelWidth, (10 + 11 * totalRows) * textScale), Color.Black * 0.65f);
            for (int i = 0; i < _debugLines.Length; i++)
                Text(_debugLines[i], panelX + 6, panelY + 6 + i * 11 * textScale, textScale, Color.White);
            int profY = panelY + 6 + _debugLines.Length * 11 * textScale;
            PixelFont.Draw(_sprites, _pixel, _profLine0.AsSpan(0, _profLen0), panelX + 6, profY, textScale, new Color(255, 224, 150));
            PixelFont.Draw(_sprites, _pixel, _profLine1.AsSpan(0, _profLen1), panelX + 6, profY + 11 * textScale, textScale, new Color(255, 224, 150));
            PixelFont.Draw(_sprites, _pixel, _profLine2.AsSpan(0, _profLen2), panelX + 6, profY + 22 * textScale, textScale, new Color(170, 225, 255));
            if (extra > 0)
                Text(PixelFont.Fit(multiplayerDebug, Math.Max(8, (panelWidth - 12) / (6 * textScale))),
                    panelX + 6, profY + 33 * textScale, textScale, new Color(170, 238, 165));
        }

        if (playerList is { Count: > 0 })
        {
            int listScale = width >= 900 ? 2 : 1;
            int maxLen = 14;
            for (int i = 0; i < playerList.Count; i++) maxLen = Math.Max(maxLen, playerList[i].Length);
            int boxW = Math.Min(width - 24, (maxLen * 6 + 16) * listScale);
            int lineH = 10 * listScale;
            int boxH = (playerList.Count * lineH) + 12 * listScale;
            int boxX = (width - boxW) / 2;
            int boxY = 12 * listScale;
            Fill(new Rectangle(boxX, boxY, boxW, boxH), Color.Black * 0.78f);
            int maxChars = Math.Max(8, (boxW - 12 * listScale) / (6 * listScale));
            for (int i = 0; i < playerList.Count; i++)
                Text(PixelFont.Fit(playerList[i], maxChars), boxX + 6 * listScale, boxY + 6 * listScale + i * lineH,
                    listScale, i == 0 ? new Color(190, 232, 181) : Color.White);
        }

        if (bossBars is { Count: > 0 })
            BossBarWidget.Draw(_sprites, _pixel, viewport, bossBars);

        if (chatLines is { Count: > 0 })
        {
            int chatScale = width >= 900 ? 2 : 1;
            int lineH = 10 * chatScale;
            int maxW = Math.Min(width - 24, 340 * chatScale);
            int maxChars = Math.Max(12, (maxW - 10 * chatScale) / (6 * chatScale));
            int bottomY = Math.Max(lineH * chatLines.Count + 12, height - 56 * chatScale - Math.Max(0, chatBottomPadding));
            for (int i = 0; i < chatLines.Count; i++)
            {
                var (line, alpha) = chatLines[i];
                if (alpha <= 0.01f || string.IsNullOrEmpty(line)) continue;
                string fit = PixelFont.Fit(line, maxChars);
                int y = bottomY - (chatLines.Count - i) * lineH;
                int w = fit.Length * 6 * chatScale + 8 * chatScale;
                Fill(new Rectangle(8, y - 2 * chatScale, w, lineH), Color.Black * (0.55f * alpha));
                Text(fit, 12, y, chatScale, Color.White * alpha);
            }
        }

        _sprites.End();
        if(captured)
        {
            _sprites.Begin(blendState:_graphics.CrosshairBlend,samplerState:SamplerState.PointClamp,depthStencilState:DepthStencilState.None,rasterizerState:RasterizerState.CullNone);
            int cx=viewport.X+width/2,cy=viewport.Y+height/2;
            Fill(new(cx-4*scale,cy,9*scale,scale),Color.White);
            Fill(new(cx,cy-4*scale,scale,4*scale),Color.White);
            Fill(new(cx,cy+scale,scale,4*scale),Color.White);
            _sprites.End();
        }
    }

    private void UpdateDebug(bool visible, WorldPosition position, World world, double elapsed, WorldRenderer renderer, FrameDiagnostics diagnostics)
    {
        _frameCount++;
        _fpsElapsed += elapsed;
        _debugElapsed += elapsed;
        if (_fpsElapsed >= 0.5)
        {
            _fps = (int)Math.Round(_frameCount / _fpsElapsed);
            _fpsElapsed = 0;
            _frameCount = 0;
        }

        // Cache formatted strings: normal frames do not allocate HUD text.
        if (!visible || (_debugLines[0] != null && _debugElapsed < 0.2))
            return;
        _debugElapsed = 0;
        _debugLines[0] = FormattableString.Invariant($"X {position.X:0.0} Y {position.Y:0.0} Z {position.Z:0.0}");
        _debugLines[1] = $"CHUNK {ChunkAddress.At((long)Math.Floor(position.X),(long)Math.Floor(position.Z))}";
        _debugLines[2] = $"FPS {_fps}";
        _debugLines[3] = $"SEED {world.Seed}";
        _debugLines[4] = $"CHUNKS {world.ChunkCount}";
        _debugLines[5] = world.Size.Dimensions();
        _debugLines[6] = $"MESH {renderer?.MeshedChunks ?? 0} GPU {renderer?.GpuChunks ?? 0} DRAW {renderer?.VisibleChunks ?? 0}";
        _debugLines[7] = $"EST VB {((renderer?.BufferBytes ?? 0) + (diagnostics?.DynamicBufferBytes ?? 0)) / 1048576.0:0.0} MIB";
        _debugLines[8] = $"DRAWS {diagnostics?.DrawCalls ?? 0} TRIS {diagnostics?.Triangles ?? 0}";
        _debugLines[9] = $"CPU U {diagnostics?.UpdateMilliseconds ?? 0:0.0} D {diagnostics?.DrawMilliseconds ?? 0:0.0} MS";
        _debugLines[10] = $"MOBS {diagnostics?.Mobs ?? 0} ITEMS {diagnostics?.Items ?? 0} FALL {diagnostics?.FallingBlocks ?? 0}";
        _debugLines[11] = $"ALLOC {diagnostics?.AllocatedBytes ?? 0} B WATER {renderer?.Water.CachedFaces ?? 0} FACES";
        _debugLines[12] = $"BIOME {Climate.DisplayName(world.Climate.At((long)Math.Floor(position.X), (long)Math.Floor(position.Z)))}";
        FormatProfileLines(diagnostics);
    }

    private void FormatProfileLines(FrameDiagnostics d)
    {
        int len = 0;
        AppendText(_profLine0, ref len, "D SH "); AppendDec1(_profLine0, ref len, d?.ShadowMilliseconds ?? 0);
        AppendText(_profLine0, ref len, " TR "); AppendDec1(_profLine0, ref len, d?.TerrainMilliseconds ?? 0);
        AppendText(_profLine0, ref len, " WA "); AppendDec1(_profLine0, ref len, d?.WaterMilliseconds ?? 0);
        AppendText(_profLine0, ref len, " MB "); AppendDec1(_profLine0, ref len, d?.MobsMilliseconds ?? 0);
        _profLen0 = len;

        len = 0;
        AppendText(_profLine1, ref len, "D PT "); AppendDec1(_profLine1, ref len, d?.ParticlesMilliseconds ?? 0);
        AppendText(_profLine1, ref len, " PP "); AppendDec1(_profLine1, ref len, d?.PostMilliseconds ?? 0);
        AppendText(_profLine1, ref len, " UI "); AppendDec1(_profLine1, ref len, d?.UiMilliseconds ?? 0);
        AppendText(_profLine1, ref len, " SHR "); AppendInt(_profLine1, ref len, d?.ShadowRebuildsPerSec ?? 0);
        AppendText(_profLine1, ref len, "/S");
        _profLen1 = len;

        len = 0;
        AppendText(_profLine2, ref len, "CH "); AppendInt(_profLine2, ref len, d?.ChunksDrawn ?? 0);
        AppendText(_profLine2, ref len, " MOB "); AppendInt(_profLine2, ref len, d?.PassiveMobs ?? 0);
        AppendText(_profLine2, ref len, "/"); AppendInt(_profLine2, ref len, d?.BirdMobs ?? 0);
        AppendText(_profLine2, ref len, "/"); AppendInt(_profLine2, ref len, d?.HostileMobs ?? 0);
        AppendText(_profLine2, ref len, " DRW "); AppendInt(_profLine2, ref len, d?.MobsDrawn ?? 0);
        AppendText(_profLine2, ref len, " DC "); AppendInt(_profLine2, ref len, d?.MobDrawCalls ?? 0);
        _profLen2 = len;
    }

    private static void AppendText(char[] buf, ref int len, string text)
    {
        int copy = Math.Min(text.Length, buf.Length - len);
        if (copy <= 0) return;
        text.AsSpan(0, copy).CopyTo(buf.AsSpan(len));
        len += copy;
    }

    private static void AppendInt(char[] buf, ref int len, int value)
    {
        if (value.TryFormat(buf.AsSpan(len), out int written, default, System.Globalization.CultureInfo.InvariantCulture))
            len += written;
    }

    private static void AppendDec1(char[] buf, ref int len, double value)
    {
        if (value.TryFormat(buf.AsSpan(len), out int written, "0.0", System.Globalization.CultureInfo.InvariantCulture))
            len += written;
    }

    private void Fill(Rectangle rectangle, Color color) => _sprites.Draw(_pixel, rectangle, color);

    private void Text(string text, int x, int y, int scale, Color color) =>
        PixelFont.Draw(_sprites, _pixel, text, x, y, scale, color);

    public void Dispose()
    {
        _sprites.Dispose();
        _graphics.Dispose();
        _pixel.Dispose();
    }
}

internal sealed class HotbarItemLabel
{
    public const double DisplaySeconds = 2.0;
    public const double FadeSeconds = 0.5;
    private bool _initialized;
    private int _lastSlot;
    private ItemId _lastItem;
    private string _lastCustomName;
    private string _text = "";
    private double _remaining;

    public string Text => _remaining > 0 ? _text : "";
    public float Alpha => _remaining <= 0 ? 0f : _remaining >= FadeSeconds ? 1f : (float)(_remaining / FadeSeconds);

    public void Reset()
    {
        _initialized = false;
        _lastSlot = 0;
        _lastItem = default;
        _lastCustomName = null;
        _text = "";
        _remaining = 0;
    }

    public void Update(Inventory inventory, bool active, double elapsedSeconds)
    {
        ItemStack selected = inventory.Selected;
        int slot = inventory.SelectedSlot;
        ItemId item = selected.IsEmpty ? default : selected.Item;
        string customName = selected.IsEmpty ? null : selected.CustomName;
        if (!active || !_initialized)
        {
            _initialized = true;
            _lastSlot = slot;
            _lastItem = item;
            _lastCustomName = customName;
            _text = "";
            _remaining = 0;
            return;
        }
        if (slot != _lastSlot || item != _lastItem || customName != _lastCustomName)
        {
            _lastSlot = slot;
            _lastItem = item;
            _lastCustomName = customName;
            if (!selected.IsEmpty && Items.IsDefined(item))
            {
                _text = selected.CustomName != null ? $"NAMETAG: {selected.CustomName}" : Items.Name(item);
                _remaining = DisplaySeconds;
            }
            else
            {
                _text = "";
                _remaining = 0;
            }
            return;
        }
        if (_remaining > 0 && elapsedSeconds > 0 && double.IsFinite(elapsedSeconds))
        {
            _remaining = Math.Max(0, _remaining - elapsedSeconds);
            if (_remaining <= 0) _text = "";
        }
    }
}
