using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MDSM.Core;
using MDSM.Networking;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.Worlds;

namespace MDSM.UI;

internal sealed partial class MenuController : IDisposable
{
    private readonly SpriteBatch _sprites;
    private MenuPanorama _panorama;
    private MenuTitleLogo _titleLogo;
    private readonly Texture2D _pixel;
    private readonly TextureAtlas _atlas;
    private readonly GameSettings _settings;
    private int _activeSlider = -1;
    private GameState _screen;
    private int _focus;
    private bool _keyboardNavigation;
    private int _selected;
    private int _scroll;
    private int _informationScroll;
    private Point _informationSize;
    private string[] _informationLines = Array.Empty<string>();
    private Point _noticeSize;
    private string[] _noticeLines = Array.Empty<string>();
    private bool _selectAll;
    private Point _mouse;
    private IReadOnlyList<WorldEntry> _worlds = Array.Empty<WorldEntry>();
    private string[] _worldDetails = Array.Empty<string>();
    private string _message = "";
    private bool _messageIsError;
    private double _messageSeconds;
    internal string CurrentMessage => _message;
    public string NameText { get; private set; } = "";
    public string SeedText { get; private set; } = "";
    public WorldSize SelectedSize { get; private set; } = WorldSizes.DefaultCreation;
    public bool SelectedCheats { get; private set; }
    public Difficulty SelectedDifficulty { get; private set; } = Difficulty.Normal;
    public GameMode SelectedMode { get; private set; } = GameMode.Survival;
    public SeasonsMode SelectedSeasons { get; private set; }
    private World _world;
    private bool _isMultiplayerClient;
    private bool _isHosting;
    private int _hostedPort = NetworkOptions.DefaultServerPort;
    private int _hostedPlayerCount;
    private int _hostedMaxPlayers = 8;
    internal bool WorldOptionsEnabled => _world?.AllowCheats == true && !_isMultiplayerClient;

    public void SetWorld(World world, bool isMultiplayerClient = false, bool isHosting = false, int hostedPort = NetworkOptions.DefaultServerPort, int hostedPlayers = 0, int hostedMaxPlayers = 8)
    {
        _world = world;
        _isMultiplayerClient = isMultiplayerClient;
        _isHosting = isHosting;
        _hostedPort = hostedPort;
        _hostedPlayerCount = hostedPlayers;
        _hostedMaxPlayers = hostedMaxPlayers;
    }

    public WorldEntry SelectedWorld => _worlds.Count == 0 ? null : _worlds[_selected];
    public WorldEntry ManagedWorld { get; private set; }

    private readonly record struct Button(string Text, MenuAction Action);
    private static readonly Button[] MainButtons =
    {
        new("SINGLEPLAYER", MenuAction.SelectWorld), new("MULTIPLAYER", MenuAction.OpenMultiplayer),
        new("SETTINGS", MenuAction.OpenSettings), new("EXIT", MenuAction.Exit)
    };
    private static readonly Button[] PauseButtons =
    {
        new("RESUME", MenuAction.Resume), new("SAVE WORLD", MenuAction.Save), new("SAVE AND MAIN MENU", MenuAction.SaveAndReturn),
        new("SETTINGS", MenuAction.OpenSettings)
    };
    private static readonly Button[] InfinitePauseButtons =
    {
        new("RESUME", MenuAction.Resume), new("SAVE WORLD", MenuAction.Save), new("SAVE AND MAIN MENU", MenuAction.SaveAndReturn),
        new("SETTINGS", MenuAction.OpenSettings), new("OPEN TO NETWORK", MenuAction.OpenHostMultiplayer)
    };
    private static readonly Button[] HostingPauseButtons =
    {
        new("RESUME", MenuAction.Resume), new("SAVE WORLD", MenuAction.Save), new("SAVE AND MAIN MENU", MenuAction.SaveAndReturn),
        new("SETTINGS", MenuAction.OpenSettings), new("MULTIPLAYER HOST (ON)", MenuAction.OpenHostMultiplayer)
    };
    private static readonly Button[] ClientPauseButtons =
    {
        new("RESUME", MenuAction.Resume), new("SETTINGS", MenuAction.OpenSettings), new("DISCONNECT", MenuAction.Disconnect)
    };
    private static readonly Button[] DeathButtons = { new("RESPAWN", MenuAction.Respawn), new("MAIN MENU", MenuAction.SaveAndReturn) };
    private static readonly Button[] ClientDeathButtons = { new("RESPAWN", MenuAction.Respawn), new("DISCONNECT", MenuAction.Disconnect) };
    private static readonly Button[] MultiplayerButtons =
    {
        new("CONNECT", MenuAction.ConnectDirect), new("JOIN LAN", MenuAction.ConnectLan),
        new("REFRESH", MenuAction.RefreshLan), new("BACK", MenuAction.Back)
    };
    private static readonly Button[] HostStartButtons = { new("START HOSTING", MenuAction.ToggleHosting), new("BACK", MenuAction.Back) };
    private static readonly Button[] HostStopButtons = { new("STOP HOSTING", MenuAction.ToggleHosting), new("BACK", MenuAction.Back) };
    private static readonly Button[] SleepButtons = { new("Leave bed", MenuAction.LeaveBed) };
    private static readonly Button[] SettingsButtons =
    {
        new("VIDEO SETTINGS", MenuAction.OpenVideoSettings),
        new("SOUND SETTINGS", MenuAction.OpenSoundSettings),
        new("GAMEPLAY / INPUT", MenuAction.OpenGameplaySettings),
        new("CONTROLS", MenuAction.OpenControls),
        new("ABOUT", MenuAction.OpenAbout),
        new("BACK", MenuAction.Back)
    };
    private static readonly int[] SoundFocusOrder = { 0, 4, 1, 2, 3 };
    private static readonly Button[] InformationButtons = { new("BACK", MenuAction.Back) };
    private static readonly Button[] CreateButtons = { new("CREATE", MenuAction.CreateWorld), new("BACK", MenuAction.Back) };
    private static readonly Button[] SelectButtons =
    {
        new("LOAD WORLD", MenuAction.LoadWorld), new("CREATE NEW WORLD", MenuAction.NewWorld),
        new("RENAME WORLD", MenuAction.RenameWorld), new("DELETE WORLD", MenuAction.DeleteWorld),
        new("OPEN SAVES FOLDER", MenuAction.OpenSavesFolder), new("BACK", MenuAction.Back)
    };
    private static readonly Button[] RenameButtons = { new("RENAME", MenuAction.ConfirmRename), new("CANCEL", MenuAction.Back) };
    private static readonly Button[] DeleteButtons = { new("CANCEL", MenuAction.Back), new("DELETE PERMANENTLY", MenuAction.ConfirmDelete) };

    private Button[] Buttons => _screen switch
    {
        GameState.Paused => _isMultiplayerClient ? ClientPauseButtons : _world?.IsInfinite == true ? (_isHosting ? HostingPauseButtons : InfinitePauseButtons) : PauseButtons,
        GameState.Death => _isMultiplayerClient ? ClientDeathButtons : DeathButtons,
        GameState.Sleeping => SleepButtons,
        GameState.Settings => SettingsButtons,
        GameState.VideoSettings or GameState.ShaderSettings or GameState.SoundSettings or GameState.GameplaySettings or GameState.Controls or GameState.About => InformationButtons,
        GameState.WorldCreation => CreateButtons,
        GameState.WorldSelection => SelectButtons,
        GameState.WorldRename => RenameButtons,
        GameState.WorldDeleteConfirmation => DeleteButtons,
        GameState.Multiplayer => MultiplayerButtons,
        GameState.HostMultiplayer => _isHosting ? HostStopButtons : HostStartButtons,
        _ => MainButtons
    };

    private int FocusOffset => _screen == GameState.WorldCreation ? 7
        : _screen == GameState.VideoSettings ? 10
        : _screen == GameState.ShaderSettings ? 6
        : _screen == GameState.SoundSettings ? 5
        : _screen == GameState.GameplaySettings ? 3
        : _screen == GameState.Multiplayer ? 4
        : _screen == GameState.HostMultiplayer ? 4
        : _screen is GameState.WorldSelection or GameState.WorldRename ? 1 : 0;

    public MenuController(GraphicsDevice device, TextureAtlas atlas, GameSettings settings)
    {
        _atlas = atlas;
        _settings = settings;
        _sprites = new SpriteBatch(device);
        _pixel = new Texture2D(device, 1, 1);
        _pixel.SetData(new[] { Color.White });
    }

    public void Open(GameState screen)
    {
        _screen = screen;
        _focus = 0;
        _keyboardNavigation = false;
        _selectAll = false;
        _activeSlider = -1;
        _message = "";
        _informationScroll = 0;
        _informationSize = Point.Zero;
        if (screen == GameState.WorldCreation)
        {
            NameText = "";
            SeedText = "";
            SelectedSize = WorldSizes.DefaultCreation;
            SelectedCheats = false; SelectedDifficulty = Difficulty.Normal; SelectedMode = GameMode.Survival; SelectedSeasons = SeasonsMode.Off;
        }
        if (screen == GameState.WorldRename) NameText = ManagedWorld.Name;
        if (screen == GameState.Multiplayer) OpenMultiplayerScreen();
        if (screen == GameState.HostMultiplayer) OpenHostScreen();
    }

    public void BeginManage(WorldEntry entry) => ManagedWorld = entry;

    public void Message(string text, bool error = false, double seconds = double.PositiveInfinity)
    {
        _message = Wrap(text, 56);
        _messageIsError = error;
        _messageSeconds = seconds;
    }

    public void UpdateMessage(double elapsed)
    {
        _panorama?.Update(elapsed);
        _titleLogo?.Update(elapsed);
        if (double.IsFinite(elapsed) && elapsed > 0 && (_messageSeconds -= elapsed) <= 1e-9) _message = "";
    }

    public void TextInput(char character)
    {
        if (!IsTextField) return;
        if (_screen is GameState.Multiplayer or GameState.HostMultiplayer)
        {
            HandleMultiplayerTextInput(character);
            return;
        }
        string current = _focus == 0 ? NameText : SeedText;
        if (character == '\b')
            current = _selectAll ? "" : current.Length > 0 ? current[..^1] : "";
        else
        {
            if (char.IsControl(character)) return;
            if (_focus == 1 && !(character >= '0' && character <= '9') && !(character == '-' && (_selectAll || current.Length == 0))) return;
            if (_selectAll) current = "";
            if (current.Length >= (_focus == 0 ? WorldSerializer.MaxNameLength : 11)) return;
            current += character;
        }
        if (_focus == 0) NameText = current;
        else SeedText = current;
        _selectAll = false;
        _message = "";
    }

    private bool IsActiveFieldFull()
    {
        if (_selectAll) return false;
        if (_screen == GameState.Multiplayer)
            return _focus == 0 ? PlayerNameText.Length >= 24 : _focus == 2 ? ServerAddressText.Length >= 64 : true;
        if (_screen == GameState.HostMultiplayer)
            return _isHosting || _focus != 0 || HostPortText.Length >= 5;
        return _focus == 0 ? NameText.Length >= WorldSerializer.MaxNameLength : SeedText.Length >= 11;
    }

    public void PasteText(string text)
    {
        if (!IsTextField || string.IsNullOrEmpty(text)) return;
        int scanned = 0;
        foreach (char c in text)
        {
            if (++scanned > 1024 || c is '\r' or '\n' || IsActiveFieldFull()) break;
            if (c >= ' ' && c <= '~') TextInput(c);
        }
    }

    public MenuAction Update(KeyboardState keyboard, KeyboardState previousKeyboard,
        MouseState mouse, MouseState previousMouse, Viewport viewport)
    {
        _mouse = mouse.Position;
        bool Pressed(Keys key) => keyboard.IsKeyDown(key) && previousKeyboard.IsKeyUp(key);
        bool click = mouse.LeftButton == ButtonState.Pressed && previousMouse.LeftButton == ButtonState.Released;
        if (mouse.Position != previousMouse.Position || click) _keyboardNavigation = false;
        if (Pressed(Keys.Tab) || Pressed(Keys.Up) || Pressed(Keys.Down) || Pressed(Keys.Left) || Pressed(Keys.Right)) _keyboardNavigation = true;
        if (Pressed(Keys.Escape))
            return _screen == GameState.Sleeping ? MenuAction.LeaveBed : _screen == GameState.Paused ? MenuAction.Resume
                : _screen is GameState.MainMenu or GameState.Death ? MenuAction.None : MenuAction.Back;
        if (IsTextField && Pressed(Keys.A) && (keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl)))
            _selectAll = true;
        if (IsTextField && Pressed(Keys.V) && (keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl)))
            PasteText(MDSM.Input.ClipboardInput.ReadText());

        if (MenuInformation.IsInformation(_screen))
        {
            EnsureInformation(viewport);
            int rows = MenuInformation.VisibleRows(viewport);
            int movement = -(int)(((long)mouse.ScrollWheelValue - previousMouse.ScrollWheelValue) / 120);
            if (Pressed(Keys.Up)) movement--;
            if (Pressed(Keys.Down)) movement++;
            if (Pressed(Keys.PageUp)) movement -= rows;
            if (Pressed(Keys.PageDown)) movement += rows;
            _informationScroll = Math.Clamp(_informationScroll + movement, 0, Math.Max(0, _informationLines.Length - rows));
            if (Pressed(Keys.Home)) _informationScroll = 0;
            if (Pressed(Keys.End)) _informationScroll = Math.Max(0, _informationLines.Length - rows);
        }

        int direction = Pressed(Keys.Up) ? -1 : Pressed(Keys.Down) ? 1 : 0;
        if (Pressed(Keys.Tab))
            direction = keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift) ? -1 : 1;
        if (direction != 0)
        {
            if (_screen == GameState.WorldSelection && _focus == 0 && !Pressed(Keys.Tab) && _worlds.Count > 0)
            {
                _selected = Math.Clamp(_selected + direction, 0, _worlds.Count - 1);
                EnsureVisible(viewport);
            }
            else
                _focus = (_focus + direction + Buttons.Length + FocusOffset) % (Buttons.Length + FocusOffset);
            _selectAll = false;
        }

        if (SettingsLayout.IsSubMenu(_screen))
        {
            MenuAction subAction = UpdateSettingsSubMenu(keyboard, previousKeyboard, mouse, viewport, click);
            if (subAction != MenuAction.None) return subAction;
            if (Pressed(Keys.Enter) && _focus < FocusOffset) return MenuAction.None;
        }

        if (UpdateWorldScreens(keyboard, previousKeyboard, mouse, previousMouse, viewport, click))
            return MenuAction.None;

        if (_screen is GameState.Multiplayer or GameState.HostMultiplayer)
        {
            MenuAction mpAction = UpdateMultiplayerControls(keyboard, previousKeyboard, mouse, previousMouse, viewport, click);
            if (mpAction != MenuAction.None) return mpAction;
        }

        for (int i = 0; i < Buttons.Length; i++)
            if (click && ButtonBounds(viewport, i).Contains(_mouse))
            {
                _focus = i + FocusOffset;
                return CanActivate(Buttons[i].Action) ? Buttons[i].Action : MenuAction.None;
            }
        if (Pressed(Keys.Enter))
        {
            if (_screen == GameState.WorldCreation && _focus < 2) return MenuAction.CreateWorld;
            if (_screen == GameState.WorldCreation && _focus == 2) { CycleSize(1); return MenuAction.None; }
            if (_screen == GameState.WorldRename && _focus == 0) return MenuAction.ConfirmRename;
            if (_screen == GameState.WorldSelection && _focus == 0)
                return _worlds.Count > 0 ? MenuAction.LoadWorld : MenuAction.None;
            if (_screen == GameState.Multiplayer && _focus is 0 or 2) return MenuAction.ConnectDirect;
            if (_screen == GameState.Multiplayer && _focus == 1)
            {
                _settings.PlayerColor = PlayerColors.Clamp(_settings.PlayerColor + 1);
                return MenuAction.SettingsChanged;
            }
            if (_screen == GameState.Multiplayer && _focus == 3) return _lanGames.Count > 0 ? MenuAction.ConnectLan : MenuAction.None;
            if (_screen == GameState.HostMultiplayer && _focus == 0) return _isHosting ? MenuAction.None : MenuAction.ToggleHosting;
            if (_screen == GameState.HostMultiplayer && _focus == 1)
            {
                _settings.PlayerColor = PlayerColors.Clamp(_settings.PlayerColor + 1);
                return MenuAction.SettingsChanged;
            }
            if (_screen == GameState.HostMultiplayer && _focus is 2 or 3) return MenuAction.None;
            return CanActivate(Buttons[_focus - FocusOffset].Action) ? Buttons[_focus - FocusOffset].Action : MenuAction.None;
        }
        return MenuAction.None;
    }

    private bool IsTextField => (_screen == GameState.WorldCreation && _focus < 2)
        || (_screen == GameState.WorldRename && _focus == 0)
        || (_screen == GameState.Multiplayer && _focus is 0 or 2)
        || (_screen == GameState.HostMultiplayer && _focus == 0 && !_isHosting);

    private bool CanActivate(MenuAction action) => action switch
    {
        MenuAction.LoadWorld or MenuAction.DeleteWorld => _worlds.Count > 0,
        MenuAction.RenameWorld => SelectedWorld != null && SelectedWorld.Error == null,
        MenuAction.ConnectLan => _lanGames.Count > 0,
        MenuAction.ConnectDirect => !string.IsNullOrWhiteSpace(ServerAddressText),
        _ => true
    };

    private Rectangle ButtonBounds(Viewport viewport, int index)
    {
        if (_screen == GameState.Sleeping) return SleepButtonBounds(viewport);
        if (_screen == GameState.WorldCreation) return WorldCreationLayout.Button(viewport, index);
        if (_screen == GameState.Settings) return SettingsLayout.HubButton(viewport, index);
        if (_screen == GameState.VideoSettings) return SettingsLayout.VideoBack(viewport);
        if (_screen == GameState.ShaderSettings) return SettingsLayout.ShaderBack(viewport);
        if (_screen == GameState.SoundSettings) return SettingsLayout.SoundBack(viewport);
        if (_screen == GameState.GameplaySettings) return SettingsLayout.GameplayBack(viewport);
        if (MenuInformation.IsInformation(_screen)) return MenuInformation.Back(viewport);
        if (_screen == GameState.Multiplayer) return MultiplayerButtonBounds(viewport, index);
        if (_screen == GameState.HostMultiplayer) return HostButtonBounds(viewport, index);
        if (_screen is GameState.MainMenu or GameState.Paused or GameState.Death)
        {
            int buttonWidth = Math.Min(380, viewport.Width - 32);
            if (viewport.Height < 400 && _screen != GameState.Death)
            {
                int height = Math.Clamp((viewport.Height - 88) / Buttons.Length - 8, 24, 46);
                return new Rectangle((viewport.Width - buttonWidth) / 2, 64 + index * (height + 8), buttonWidth, height);
            }
            return new Rectangle((viewport.Width - buttonWidth) / 2, viewport.Height / 2 - 50 + index * 58, buttonWidth, 46);
        }
        int width = Math.Min(250, (viewport.Width - 48) / 2);
        if (_screen == GameState.WorldSelection)
        {
            int row = index / 2, column = index % 2;
            if (viewport.Height < 400)
            {
                Rectangle list = ListBounds(viewport);
                int w = (list.Width - 8) / 2;
                return new Rectangle(list.X + column * (w + 8), list.Bottom + 6 + row * 30, w, 26);
            }
            int x = viewport.Width / 2 - width - 8 + column * (width + 16);
            return new Rectangle(x, ListBounds(viewport).Bottom + 16 + row * 54, width, 44);
        }
        int y = _screen == GameState.WorldCreation ? viewport.Height / 2 + 112 : viewport.Height / 2 + 65;
        return new Rectangle(viewport.Width / 2 - width - 8 + index * (width + 16), y, width, 46);
    }

    internal static Rectangle SleepButtonBounds(Viewport viewport)
    {
        int width = Math.Min(380, Math.Max(32, viewport.Width - 32)), height = viewport.Height < 400 ? 32 : 46;
        return new((viewport.Width - width) / 2, viewport.Height - height - 24, width, height);
    }

    public void Draw(Viewport viewport, string worldName = null, float sleepFade = 0)
    {
        int scale = _screen == GameState.WorldCreation ? WorldCreationLayout.Scale(viewport) : viewport.Width >= 900 ? 2 : 1;
        bool backdrop = _screen is not (GameState.Paused or GameState.Death or GameState.Sleeping) && worldName == null;
        if (backdrop) { _panorama ??= new MenuPanorama(_sprites.GraphicsDevice); _panorama.Draw(viewport); }
        _sprites.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
        if (_screen == GameState.Sleeping)
        {
            Fill(new(0, 0, viewport.Width, viewport.Height), Color.Black * Math.Clamp(sleepFade, 0, 1));
            DrawButtons(viewport, scale);
            _sprites.End();
            return;
        }
        if (_screen is GameState.Paused or GameState.Death or GameState.HostMultiplayer
            || (SettingsLayout.IsSettingsScreen(_screen) && worldName != null))
            Fill(new Rectangle(0, 0, viewport.Width, viewport.Height), Color.Black * 0.7f);
        else
        {
            Fill(new Rectangle(0, 0, viewport.Width, viewport.Height), MdsmUiStyle.Edge * .42f);
            for (int band = 0; band < 12; band++)
                Fill(new(0, viewport.Height * band / 12, viewport.Width, viewport.Height * (band + 1) / 12 - viewport.Height * band / 12), Color.Black * (.04f + Math.Abs(band - 5.5f) * .025f));
        }
        string title = _screen switch
        {
            GameState.WorldCreation => "CREATE WORLD",
            GameState.WorldSelection => "SELECT WORLD",
            GameState.WorldRename => "RENAME WORLD",
            GameState.WorldDeleteConfirmation => "DELETE WORLD?",
            GameState.Paused => "PAUSED",
            GameState.Death => "You died!",
            GameState.Settings => "SETTINGS",
            GameState.VideoSettings => "VIDEO SETTINGS",
            GameState.ShaderSettings => "SHADER SETTINGS",
            GameState.SoundSettings => "SOUND SETTINGS",
            GameState.GameplaySettings => "GAMEPLAY / INPUT",
            GameState.Controls => "CONTROLS",
            GameState.About => "ABOUT",
            GameState.Multiplayer => "MULTIPLAYER",
            GameState.HostMultiplayer => "OPEN TO NETWORK",
            _ => "MDSM"
        };
        int titleScale = _screen == GameState.MainMenu ? Math.Clamp(viewport.Width / 100, 6, 12)
            : _screen == GameState.Death && viewport.Width >= 900 ? 5
            : (_screen is GameState.Multiplayer or GameState.HostMultiplayer or GameState.WorldSelection && viewport.Height < 400) ? 2 : 3;
        int titleY = SettingsLayout.IsSettingsScreen(_screen) ? (viewport.Height < 400 ? 8 : 20)
            : _screen == GameState.WorldSelection ? (viewport.Height < 400 ? 10 : 38)
            : _screen == GameState.Multiplayer ? (viewport.Height < 400 ? 8 : 20)
            : _screen == GameState.HostMultiplayer ? (viewport.Height < 400 ? 10 : Math.Max(20, viewport.Height / 2 - 225))
            : _screen == GameState.WorldCreation && viewport.Height < 400 ? 12 : Math.Max(20, viewport.Height / 2 - 210);
        if (_screen == GameState.MainMenu)
        {
            int buttonTop = viewport.Height < 400 ? 64 : viewport.Height / 2 - 50;
            _sprites.End();
            _titleLogo ??= new MenuTitleLogo(_sprites.GraphicsDevice, _atlas);
            _titleLogo.Draw(viewport, buttonTop);
            _sprites.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
        }
        else { Center(title, viewport, titleY + 2, titleScale, MdsmUiStyle.Edge); Center(title, viewport, titleY, titleScale, MdsmUiStyle.Ink); }
        if (_screen == GameState.Paused)
            Center(PixelFont.Fit(worldName ?? "", 44), viewport, viewport.Height / 2 - 140, scale, Color.LightGray);

        if (SettingsLayout.IsSubMenu(_screen)) DrawSettingsSubMenu(viewport, scale);
        if (MenuInformation.IsInformation(_screen))
        {
            EnsureInformation(viewport);
            Rectangle area = MenuInformation.Content(viewport);
            MenuChrome.Control(_sprites, _pixel, area, inset: true);
            Rectangle textArea = MenuInformation.TextArea(viewport);
            int rows = MenuInformation.VisibleRows(viewport);
            for (int row = 0; row < rows && row + _informationScroll < _informationLines.Length; row++)
                Text(_informationLines[row + _informationScroll], textArea.X, textArea.Y + row * MenuInformation.LineHeight(viewport), scale, Color.White);
            if (_informationLines.Length > rows)
                Center("SCROLL: WHEEL / UP / DOWN / PAGE UP / DOWN", viewport, area.Bottom + 8, 1, Color.LightGray);
        }

        DrawWorldScreens(viewport, scale);
        if (_screen == GameState.Multiplayer) DrawMultiplayerScreen(viewport, scale);
        if (_screen == GameState.HostMultiplayer) DrawHostScreen(viewport, scale);

        DrawButtons(viewport, scale);
        if (_message.Length > 0)
        {
            int lines = 1;
            foreach (char character in _message) if (character == '\n') lines++;
            int x = Math.Max(16, viewport.Width / 2 - 168 * scale), y = viewport.Height - 92;
            Fill(new Rectangle(x - 8, y - 8, 336 * scale + 16, lines * 10 * scale + 16), Color.Black * 0.8f);
            Text(_message, x, y, scale, _messageIsError ? new Color(255, 170, 140) : new Color(190, 232, 181));
        }
        _sprites.End();
    }

    private void DrawButtons(Viewport viewport, int scale)
    {
        for (int i = 0; i < Buttons.Length; i++)
        {
            Rectangle bounds = ButtonBounds(viewport, i);
            bool active = CanActivate(Buttons[i].Action);
            MenuChrome.Control(_sprites, _pixel, bounds, bounds.Contains(_mouse), active, keyboardFocus: _keyboardNavigation && _focus == i + FocusOffset);
            int textScale = Math.Clamp((bounds.Width - 12) / Math.Max(1, Buttons[i].Text.Length * 6), 1, scale);
            Text(Buttons[i].Text, bounds.Center.X - Buttons[i].Text.Length * 3 * textScale, bounds.Center.Y - 3 * textScale, textScale, active ? Color.White : Color.Gray);
        }
    }

    private void EnsureInformation(Viewport viewport)
    {
        var size = new Point(viewport.Width, viewport.Height);
        if (_informationSize == size) return;
        _informationSize = size;
        _informationLines = MenuInformation.Lines(_screen, viewport);
        _informationScroll = Math.Clamp(_informationScroll, 0, Math.Max(0, _informationLines.Length - MenuInformation.VisibleRows(viewport)));
    }

    private void Center(string text, Viewport viewport, int y, int scale, Color color) =>
        Text(text, (viewport.Width - text.Length * 6 * scale) / 2, y, scale, color);
    private void Text(string text, int x, int y, int scale, Color color) => PixelFont.Draw(_sprites, _pixel, text, x, y, scale, color);
    private void Fill(Rectangle bounds, Color color) => _sprites.Draw(_pixel, bounds, color);

    private static string Wrap(string text, int width)
    {
        var result = new StringBuilder();
        string remaining = text.Replace('\r', ' ').Replace('\n', ' ');
        for (int line = 0; remaining.Length > 0 && line < 4; line++)
        {
            int count = Math.Min(width, remaining.Length);
            if (count < remaining.Length)
            {
                int space = remaining.LastIndexOf(' ', count - 1, count);
                if (space > 0) count = space;
            }
            result.Append(remaining.AsSpan(0, count));
            remaining = remaining[count..].TrimStart();
            if (remaining.Length > 0) result.Append(line == 3 ? "..." : "\n");
        }
        return result.ToString();
    }

    public void Dispose()
    {
        _panorama?.Dispose();
        _titleLogo?.Dispose();
        _sprites.Dispose();
        _pixel.Dispose();
    }
}
