using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MDSM.Core;
using MDSM.Networking;

namespace MDSM.UI;

internal sealed partial class MenuController
{
    private IReadOnlyList<LanGameEntry> _lanGames = Array.Empty<LanGameEntry>();
    private int _selectedLan;
    private int _lanScroll;
    private int _lastLanClickRow = -1;
    private long _lastLanClickTicks;
    private string _cachedLanIp = "127.0.0.1";

    public string PlayerNameText { get; private set; } = "PLAYER";
    public string ServerAddressText { get; private set; } = $"127.0.0.1:{NetworkOptions.DefaultServerPort}";
    public string HostPortText { get; private set; } = NetworkOptions.DefaultServerPort.ToString(CultureInfo.InvariantCulture);
    public int HostMaxPlayers { get; private set; } = 8;
    public bool HostLanBroadcast { get; private set; } = true;
    public LanGameEntry SelectedLanGame => _lanGames.Count == 0 || _selectedLan >= _lanGames.Count ? null : _lanGames[_selectedLan];

    public void SetLanGames(IReadOnlyList<LanGameEntry> games)
    {
        _lanGames = games ?? Array.Empty<LanGameEntry>();
        if (_lanGames.Count == 0) _selectedLan = _lanScroll = 0;
        else _selectedLan = Math.Clamp(_selectedLan, 0, _lanGames.Count - 1);
    }

    private void OpenMultiplayerScreen()
    {
        PlayerNameText = GameSettings.SanitizePlayerName(_settings.PlayerName);
        if (string.IsNullOrWhiteSpace(ServerAddressText))
            ServerAddressText = $"127.0.0.1:{NetworkOptions.DefaultServerPort}";
        _selectedLan = 0;
        _lanScroll = 0;
        _focus = 2; // Focus Server Address by default for quick direct connect.
    }

    private void OpenHostScreen()
    {
        _cachedLanIp = LanDiscovery.GetLocalLanIpv4();
        if (_isHosting)
        {
            HostPortText = _hostedPort.ToString(CultureInfo.InvariantCulture);
            HostMaxPlayers = Math.Clamp(_hostedMaxPlayers, 2, 8);
        }
        else if (string.IsNullOrWhiteSpace(HostPortText))
        {
            HostPortText = NetworkOptions.DefaultServerPort.ToString(CultureInfo.InvariantCulture);
        }
    }

    private void HandleMultiplayerTextInput(char character)
    {
        if (_screen == GameState.Multiplayer)
        {
            if (_focus is not (0 or 2)) return;
            string current = _focus == 0 ? PlayerNameText : ServerAddressText;
            int maxLen = _focus == 0 ? 24 : 64;
            if (character == '\b')
                current = _selectAll ? "" : current.Length > 0 ? current[..^1] : "";
            else
            {
                if (char.IsControl(character) || character < ' ' || character > '~') return;
                if (_selectAll) current = "";
                if (current.Length >= maxLen) return;
                current += character;
            }
            if (_focus == 0) PlayerNameText = current;
            else ServerAddressText = current;
            _selectAll = false;
            _message = "";
        }
        else if (_screen == GameState.HostMultiplayer && _focus == 0 && !_isHosting)
        {
            string current = HostPortText;
            if (character == '\b')
                current = _selectAll ? "" : current.Length > 0 ? current[..^1] : "";
            else
            {
                if (character < '0' || character > '9') return;
                if (_selectAll) current = "";
                if (current.Length >= 5) return;
                current += character;
            }
            HostPortText = current;
            _selectAll = false;
            _message = "";
        }
    }

    private MenuAction UpdateMultiplayerControls(KeyboardState keyboard, KeyboardState previousKeyboard,
        MouseState mouse, MouseState previousMouse, Viewport viewport, bool click)
    {
        bool Pressed(Keys key) => keyboard.IsKeyDown(key) && previousKeyboard.IsKeyUp(key);
        if (_screen == GameState.Multiplayer)
        {
            if (click && MultiplayerFieldBounds(viewport, 0).Contains(_mouse))
            { _focus = 0; _selectAll = false; return MenuAction.None; }
            if (click && MultiplayerFieldBounds(viewport, 1).Contains(_mouse))
            { _focus = 2; _selectAll = false; return MenuAction.None; }

            // Model color swatch row (focus index 1)
            for (int c = 0; c < PlayerColors.Count; c++)
            {
                if (click && MultiplayerColorSwatchBounds(viewport, c).Contains(_mouse))
                {
                    _focus = 1;
                    _selectAll = false;
                    _settings.PlayerColor = (byte)c;
                    return MenuAction.SettingsChanged;
                }
            }
            if (_focus == 1)
            {
                if (Pressed(Keys.Left)) { _settings.PlayerColor = PlayerColors.Clamp(_settings.PlayerColor - 1); return MenuAction.SettingsChanged; }
                if (Pressed(Keys.Right) || Pressed(Keys.Space)) { _settings.PlayerColor = PlayerColors.Clamp(_settings.PlayerColor + 1); return MenuAction.SettingsChanged; }
            }

            Rectangle list = MultiplayerListBounds(viewport);
            int rowHeight = viewport.Height < 400 ? 26 : 40;
            int rows = Math.Max(1, list.Height / rowHeight);
            _lanScroll = Math.Clamp(_lanScroll, 0, Math.Max(0, _lanGames.Count - rows));
            if (list.Contains(_mouse))
            {
                _lanScroll = Math.Clamp(_lanScroll - (mouse.ScrollWheelValue - previousMouse.ScrollWheelValue) / 120,
                    0, Math.Max(0, _lanGames.Count - rows));
                int row = (_mouse.Y - list.Y) / rowHeight + _lanScroll;
                if (click && row >= 0 && row < _lanGames.Count)
                {
                    long now = System.Diagnostics.Stopwatch.GetTimestamp();
                    bool doubleClick = _lastLanClickRow == row && _lastLanClickTicks != 0
                        && System.Diagnostics.Stopwatch.GetElapsedTime(_lastLanClickTicks, now).TotalSeconds <= 0.35;
                    _lastLanClickRow = row;
                    _lastLanClickTicks = now;
                    _selectedLan = row;
                    _focus = 3;
                    ServerAddressText = _lanGames[row].Endpoint.ToString();
                    _message = "";
                    if (doubleClick) return MenuAction.ConnectLan;
                }
            }
            if (_focus == 3 && _lanGames.Count > 0)
            {
                if (Pressed(Keys.Left)) _selectedLan = Math.Max(0, _selectedLan - 1);
                if (Pressed(Keys.Right)) _selectedLan = Math.Min(_lanGames.Count - 1, _selectedLan + 1);
                _lanScroll = Math.Clamp(_lanScroll, Math.Max(0, _selectedLan - rows + 1), _selectedLan);
            }
            return MenuAction.None;
        }

        if (_screen == GameState.HostMultiplayer)
        {
            if (click && HostControlBounds(viewport, 0).Contains(_mouse) && !_isHosting)
            { _focus = 0; _selectAll = false; return MenuAction.None; }

            // Host player color swatch row (focus index 1)
            for (int c = 0; c < PlayerColors.Count; c++)
            {
                if (click && HostColorSwatchBounds(viewport, c).Contains(_mouse))
                {
                    _focus = 1;
                    _selectAll = false;
                    _settings.PlayerColor = (byte)c;
                    return MenuAction.SettingsChanged;
                }
            }
            if (_focus == 1)
            {
                if (Pressed(Keys.Left)) { _settings.PlayerColor = PlayerColors.Clamp(_settings.PlayerColor - 1); return MenuAction.SettingsChanged; }
                if (Pressed(Keys.Right) || Pressed(Keys.Space)) { _settings.PlayerColor = PlayerColors.Clamp(_settings.PlayerColor + 1); return MenuAction.SettingsChanged; }
            }

            if (!_isHosting)
            {
                bool clickedMax = click && HostControlBounds(viewport, 2).Contains(_mouse);
                if (clickedMax) _focus = 2;
                if (clickedMax || (_focus == 2 && (Pressed(Keys.Right) || Pressed(Keys.Space) || Pressed(Keys.Enter))))
                    HostMaxPlayers = HostMaxPlayers >= 8 ? 2 : HostMaxPlayers + 1;
                else if (_focus == 2 && Pressed(Keys.Left))
                    HostMaxPlayers = HostMaxPlayers <= 2 ? 8 : HostMaxPlayers - 1;
            }

            bool clickedLan = click && HostControlBounds(viewport, 3).Contains(_mouse);
            if (clickedLan) _focus = 3;
            if (clickedLan || (_focus == 3 && (Pressed(Keys.Left) || Pressed(Keys.Right) || Pressed(Keys.Space) || Pressed(Keys.Enter))))
                HostLanBroadcast = !HostLanBroadcast;
        }
        return MenuAction.None;
    }

    private static Rectangle MultiplayerFieldBounds(Viewport v, int index)
    {
        bool compact = v.Height < 400;
        int w = Math.Min(compact ? 300 : 600, v.Width - 20);
        int x = (v.Width - w) / 2;
        if (compact) return index == 0 ? new(x, 28, w, 20) : new(x, 82, w, 20);
        return index == 0 ? new(x, 68, w, 32) : new(x, 168, w, 32);
    }

    private static Rectangle MultiplayerColorRowBounds(Viewport v)
    {
        bool compact = v.Height < 400;
        int w = Math.Min(compact ? 300 : 600, v.Width - 20);
        int x = (v.Width - w) / 2;
        if (compact) return new(x, 58, w, 16);
        return new(x, 120, w, 28);
    }

    private static Rectangle MultiplayerColorSwatchBounds(Viewport v, int index)
    {
        Rectangle row = MultiplayerColorRowBounds(v);
        int gap = v.Height < 400 ? 4 : 8;
        int count = PlayerColors.Count;
        int swatchW = Math.Max(12, (row.Width - gap * (count - 1)) / count);
        return new(row.X + index * (swatchW + gap), row.Y, swatchW, row.Height);
    }

    private static Rectangle MultiplayerListBounds(Viewport v)
    {
        bool compact = v.Height < 400;
        int w = Math.Min(compact ? 300 : 600, v.Width - 20);
        int x = (v.Width - w) / 2;
        if (compact) return new(x, 114, w, Math.Max(36, v.Height - 182));
        return new(x, 224, w, Math.Clamp(v.Height - 360, 84, 230));
    }

    private static Rectangle MultiplayerButtonBounds(Viewport v, int index)
    {
        bool compact = v.Height < 400;
        Rectangle list = MultiplayerListBounds(v);
        int w = (list.Width - (compact ? 8 : 16)) / 2;
        int h = compact ? 24 : 40;
        int row = index / 2, col = index % 2;
        int gapX = compact ? 8 : 16, gapY = compact ? 4 : 8;
        int top = list.Bottom + (compact ? 6 : 14);
        return new(list.X + col * (w + gapX), top + row * (h + gapY), w, h);
    }

    private static Rectangle HostStatusBounds(Viewport v)
    {
        bool compact = v.Height < 400;
        int w = Math.Min(compact ? 300 : 560, v.Width - 20);
        int x = (v.Width - w) / 2;
        if (compact) return new(x, 26, w, 34);
        int titleY = Math.Max(20, v.Height / 2 - 225);
        return new(x, titleY + 38, w, 58);
    }

    private static Rectangle HostControlBounds(Viewport v, int index)
    {
        bool compact = v.Height < 400;
        Rectangle status = HostStatusBounds(v);
        if (compact)
        {
            return index switch
            {
                0 => new(status.X, status.Bottom + 12, status.Width, 20),
                1 => new(status.X, status.Bottom + 46, status.Width, 16),
                2 => new(status.X, status.Bottom + 68, status.Width, 22),
                _ => new(status.X, status.Bottom + 96, status.Width, 22)
            };
        }
        return index switch
        {
            0 => new(status.X, status.Bottom + 24, status.Width, 36),
            1 => new(status.X, status.Bottom + 84, status.Width, 28),
            2 => new(status.X, status.Bottom + 124, status.Width, 36),
            _ => new(status.X, status.Bottom + 170, status.Width, 36)
        };
    }

    internal static Rectangle HostColorSwatchBounds(Viewport v, int index)
    {
        Rectangle row = HostControlBounds(v, 1);
        int gap = v.Height < 400 ? 4 : 8;
        int count = PlayerColors.Count;
        int swatchW = Math.Max(12, (row.Width - gap * (count - 1)) / count);
        return new(row.X + index * (swatchW + gap), row.Y, swatchW, row.Height);
    }

    private static Rectangle HostButtonBounds(Viewport v, int index)
    {
        bool compact = v.Height < 400;
        Rectangle last = HostControlBounds(v, 3);
        int gap = compact ? 8 : 16;
        int w = (last.Width - gap) / 2;
        int h = compact ? 24 : 42;
        int top = last.Bottom + (compact ? 8 : 18);
        return new(last.X + index * (w + gap), top, w, h);
    }

    private const string MultiplayerDisclaimer = "MULTIPLAYER IS IN EARLY DEVELOPMENT; EXPECT BUGS.";

    private void DrawMultiplayerDisclaimer(Viewport viewport, int anchorBottom)
    {
        bool compact = viewport.Height < 400;
        int scale = !compact && viewport.Width >= MultiplayerDisclaimer.Length * 6 * 2 + 32 ? 2 : 1;
        string text = PixelFont.Fit(MultiplayerDisclaimer, Math.Max(8, (viewport.Width - 16) / (6 * scale)));
        int textW = text.Length * 6 * scale;
        int textH = 7 * scale;
        int padY = compact ? 1 : 5;
        int padX = compact ? 4 : 8;
        int boxH = textH + padY * 2;
        int y = Math.Min(anchorBottom + (compact ? 2 : 10), Math.Max(0, viewport.Height - boxH));
        var panel = new Rectangle((viewport.Width - textW) / 2 - padX, y, textW + padX * 2, boxH);
        Fill(panel, Color.Black * 0.65f);
        Text(text, (viewport.Width - textW) / 2, y + padY, scale, new Color(220, 203, 151));
    }

    private void DrawMultiplayerScreen(Viewport viewport, int scale)
    {
        bool compact = viewport.Height < 400;
        int fieldScale = compact ? 1 : scale;
        DrawCustomField(MultiplayerFieldBounds(viewport, 0), 0, "PLAYER NAME", PlayerNameText, "PLAYER", fieldScale, editable: true);

        Rectangle colorRow = MultiplayerColorRowBounds(viewport);
        string colorLabel = $"PLAYER COLOR: {PlayerColors.Name(_settings.PlayerColor)}";
        Text(colorLabel, colorRow.X, colorRow.Y - (compact ? 9 : 16), compact ? 1 : Math.Min(scale, 2), _focus == 1 && _keyboardNavigation ? Color.Yellow : Color.LightGray);
        for (int c = 0; c < PlayerColors.Count; c++)
        {
            Rectangle sw = MultiplayerColorSwatchBounds(viewport, c);
            bool selected = _settings.PlayerColor == c;
            bool hovered = sw.Contains(_mouse);
            Color border = selected ? Color.White : hovered ? Color.LightGray : new Color(35, 35, 35);
            Fill(sw, border);
            int pad = selected ? (compact ? 2 : 3) : 1;
            Fill(new Rectangle(sw.X + pad, sw.Y + pad, Math.Max(1, sw.Width - pad * 2), Math.Max(1, sw.Height - pad * 2)), PlayerColors.Get((byte)c));
        }

        DrawCustomField(MultiplayerFieldBounds(viewport, 1), 2, "SERVER ADDRESS (IP OR HOST:PORT)", ServerAddressText, "127.0.0.1:26950", fieldScale, editable: true);

        Rectangle list = MultiplayerListBounds(viewport);
        Text("LAN WORLDS", list.X, list.Y - (compact ? 9 : 18), compact ? 1 : Math.Min(scale, 2), Color.LightGray);
        MenuChrome.Control(_sprites, _pixel, list, inset: true, keyboardFocus: _keyboardNavigation && _focus == 3);
        int rowHeight = compact ? 26 : 40;
        int rows = Math.Max(1, list.Height / rowHeight);
        if (_lanGames.Count == 0)
        {
            string empty = "SCANNING LOCAL NETWORK...";
            int s = Math.Min(fieldScale, Math.Max(1, (list.Width - 16) / (empty.Length * 6)));
            Text(empty, list.Center.X - empty.Length * 3 * s, list.Center.Y - 3 * s, s, Color.LightGray);
        }
        else for (int row = 0; row < rows && row + _lanScroll < _lanGames.Count; row++)
        {
            int idx = row + _lanScroll;
            var entry = _lanGames[idx];
            var bounds = new Rectangle(list.X + 2, list.Y + row * rowHeight + 2, list.Width - 4, rowHeight - 4);
            MenuChrome.Control(_sprites, _pixel, bounds, bounds.Contains(_mouse), keyboardFocus: idx == _selectedLan);
            string top = $"{entry.WorldName} ({entry.HostName})";
            string detail = $"{entry.Endpoint}  {entry.PlayerCount}/{entry.MaxPlayers}  {entry.GameMode}";
            int maxChars = Math.Max(8, (bounds.Width - 12) / 6);
            Text(PixelFont.Fit(top, maxChars), bounds.X + 6, bounds.Y + (compact ? 3 : 6), 1, Color.White);
            Text(PixelFont.Fit(detail, maxChars), bounds.X + 6, bounds.Y + (compact ? 14 : 22), 1, Color.LightGoldenrodYellow);
        }
        DrawMultiplayerDisclaimer(viewport, MultiplayerButtonBounds(viewport, 3).Bottom);
    }

    private void DrawHostScreen(Viewport viewport, int scale)
    {
        bool compact = viewport.Height < 400;
        int textScale = compact ? 1 : scale;
        Rectangle status = HostStatusBounds(viewport);
        MenuChrome.Control(_sprites, _pixel, status, inset: true);

        string line1 = _isHosting
            ? $"HOSTING: {_cachedLanIp}:{_hostedPort} ({_hostedPlayerCount + 1}/{_hostedMaxPlayers} PLAYERS)"
            : $"NOT HOSTING  (LOCAL IP: {_cachedLanIp})";
        string line2 = _isHosting
            ? $"LAN FRIENDS: {_cachedLanIp}:{_hostedPort} | INTERNET: PORT FORWARD UDP {_hostedPort}"
            : "LAN FRIENDS JOIN BY IP OR BROWSER | INTERNET: PORT FORWARD UDP PORT";
        int chars = Math.Max(12, (status.Width - 12) / 6);
        Text(PixelFont.Fit(line1, chars), status.X + 6, status.Y + (compact ? 5 : 12), 1, _isHosting ? new Color(170, 238, 165) : Color.White);
        Text(PixelFont.Fit(line2, chars), status.X + 6, status.Y + (compact ? 19 : 34), 1, Color.LightGray);

        DrawCustomField(HostControlBounds(viewport, 0), 0, "UDP PORT (1024-65535)", HostPortText, "26950", textScale, editable: !_isHosting);

        Rectangle colorRow = HostControlBounds(viewport, 1);
        string colorLabel = $"PLAYER COLOR: {PlayerColors.Name(_settings.PlayerColor)}";
        Text(colorLabel, colorRow.X, colorRow.Y - (compact ? 9 : 16), compact ? 1 : Math.Min(scale, 2), _focus == 1 && _keyboardNavigation ? Color.Yellow : Color.LightGray);
        for (int c = 0; c < PlayerColors.Count; c++)
        {
            Rectangle sw = HostColorSwatchBounds(viewport, c);
            bool selected = _settings.PlayerColor == c;
            bool hovered = sw.Contains(_mouse);
            Color border = selected ? Color.White : hovered ? Color.LightGray : new Color(35, 35, 35);
            Fill(sw, border);
            int pad = selected ? (compact ? 2 : 3) : 1;
            Fill(new Rectangle(sw.X + pad, sw.Y + pad, Math.Max(1, sw.Width - pad * 2), Math.Max(1, sw.Height - pad * 2)), PlayerColors.Get((byte)c));
        }

        Rectangle maxBounds = HostControlBounds(viewport, 2);
        MenuChrome.Control(_sprites, _pixel, maxBounds, maxBounds.Contains(_mouse), enabled: !_isHosting, keyboardFocus: _keyboardNavigation && _focus == 2);
        string maxLabel = $"MAX PLAYERS: {HostMaxPlayers}";
        int maxScale = Math.Clamp((maxBounds.Width - 16) / Math.Max(1, maxLabel.Length * 6), 1, textScale);
        Text(maxLabel, maxBounds.Center.X - maxLabel.Length * 3 * maxScale, maxBounds.Center.Y - 3 * maxScale, maxScale, !_isHosting ? Color.White : Color.Gray);

        Rectangle lanBounds = HostControlBounds(viewport, 3);
        MenuChrome.Control(_sprites, _pixel, lanBounds, lanBounds.Contains(_mouse), enabled: true, keyboardFocus: _keyboardNavigation && _focus == 3);
        string lanLabel = $"LAN BROADCAST: {(HostLanBroadcast ? "ON" : "OFF")}";
        int lanScale = Math.Clamp((lanBounds.Width - 16) / Math.Max(1, lanLabel.Length * 6), 1, textScale);
        Text(lanLabel, lanBounds.Center.X - lanLabel.Length * 3 * lanScale, lanBounds.Center.Y - 3 * lanScale, lanScale, Color.White);
        DrawMultiplayerDisclaimer(viewport, HostButtonBounds(viewport, 1).Bottom);
    }

    private void DrawCustomField(Rectangle bounds, int focusIndex, string label, string value, string placeholder, int scale, bool editable)
    {
        Text(label, bounds.X, bounds.Y - (bounds.Height < 28 ? 9 : 18), bounds.Height < 28 ? 1 : Math.Min(scale, 2), Color.LightGray);
        MenuChrome.Control(_sprites, _pixel, bounds, bounds.Contains(_mouse), enabled: editable, inset: true, keyboardFocus: _keyboardNavigation && _focus == focusIndex);
        if (_selectAll && _focus == focusIndex && editable)
            Fill(new Rectangle(bounds.X + 6, bounds.Y + 4, bounds.Width - 12, bounds.Height - 8), new Color(55, 75, 100));
        int textScale = Math.Clamp((bounds.Height - 8) / 7, 1, scale);
        string display = value.Length == 0 ? placeholder : value;
        display = PixelFont.Fit(display, Math.Max(4, (bounds.Width - 20) / (6 * textScale)));
        Text(display, bounds.X + 8, bounds.Center.Y - 3 * textScale, textScale, !editable ? Color.Gray : value.Length == 0 ? Color.Gray : Color.White);
        if (_focus == focusIndex && editable)
            Fill(new Rectangle(bounds.X + 8 + (value.Length == 0 ? 0 : display.Length) * 6 * textScale, bounds.Center.Y - 5 * textScale, Math.Max(1, textScale), 10 * textScale), Color.White);
    }
}
