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
    internal string CurrentMessage=>_message;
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
    private static readonly Button[] SleepButtons = { new("Leave bed",MenuAction.LeaveBed) };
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
    // Cancel has initial keyboard focus. Deletion always requires a separate explicit action.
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
        : _screen == GameState.ShaderSettings ? 5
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
            SelectedCheats = false; SelectedDifficulty = Difficulty.Normal; SelectedMode = GameMode.Survival; SelectedSeasons=SeasonsMode.Off;
        }
        if (screen == GameState.WorldRename) NameText = ManagedWorld.Name;
        if (screen == GameState.Multiplayer) OpenMultiplayerScreen();
        if (screen == GameState.HostMultiplayer) OpenHostScreen();
    }

    public void BeginManage(WorldEntry entry) => ManagedWorld = entry;

    public void SetWorlds(IReadOnlyList<WorldEntry> worlds, string selectedId = null)
    {
        _worlds = worlds;
        _worldDetails = new string[worlds.Count];
        _selected = _scroll = 0;
        for (int i = 0; i < worlds.Count; i++)
        {
            if (worlds[i].Id == selectedId) _selected = i;
            WorldSize size = worlds[i].Size ?? WorldSize.Normal;
            _worldDetails[i] = worlds[i].Error == null
                ?  $"{size.Dimensions()} / SEED {worlds[i].Seed} / {worlds[i].ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}"
                : "UNAVAILABLE - SELECT LOAD FOR DETAILS";
        }
        _scroll = _selected;
    }

    public void Message(string text, bool error = false,double seconds=double.PositiveInfinity)
    {
        _message = Wrap(text, 56);
        _messageIsError = error;
        _messageSeconds=seconds;
    }
    public void UpdateMessage(double elapsed)
    {_panorama?.Update(elapsed);if(double.IsFinite(elapsed) && elapsed>0 && (_messageSeconds-=elapsed)<=1e-9)_message="";}

    public void TextInput(char character)
    {
        if (!IsTextField)
            return;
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
        if(mouse.Position!=previousMouse.Position || click)_keyboardNavigation=false;
        if(Pressed(Keys.Tab)||Pressed(Keys.Up)||Pressed(Keys.Down)||Pressed(Keys.Left)||Pressed(Keys.Right))_keyboardNavigation=true;
        if (Pressed(Keys.Escape))
            return _screen==GameState.Sleeping?MenuAction.LeaveBed:_screen == GameState.Paused ? MenuAction.Resume
                : _screen is GameState.MainMenu or GameState.Death ? MenuAction.None : MenuAction.Back;
        if (IsTextField && Pressed(Keys.A)
            && (keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl)))
            _selectAll = true;
        if (IsTextField && Pressed(Keys.V)
            && (keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl)))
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

        if (click && (_screen is GameState.WorldCreation or GameState.WorldRename))
            for (int i = 0; i < (_screen == GameState.WorldCreation ? 3 : 1); i++)
                if (FieldBounds(viewport, i).Contains(_mouse))
                {
                    _focus = i; _selectAll = false;
                    if (i == 2) CycleSize(1);
                }
        if (_screen == GameState.WorldCreation && _focus == 2)
        {
            if (Pressed(Keys.Left)) CycleSize(-1);
            if (Pressed(Keys.Right)) CycleSize(1);
        }
        if (_screen == GameState.WorldCreation)
        {
            for (int option=0;option<4;option++)
                if (click && WorldCreationLayout.Option(viewport,option).Contains(_mouse))
                { _focus=option+3; CycleCreationOption(option,1); return MenuAction.None; }
            if (_focus is >=3 and <7)
            {
                if (Pressed(Keys.Left)) CycleCreationOption(_focus-3,-1);
                if (Pressed(Keys.Right)||Pressed(Keys.Space)||Pressed(Keys.Enter)) CycleCreationOption(_focus-3,1);
                if (Pressed(Keys.Enter)) return MenuAction.None;
            }
        }
        if (_screen == GameState.WorldSelection)
        {
            Rectangle area = ListBounds(viewport);
            int rows = area.Height / 60;
            _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _worlds.Count - rows));
            if (area.Contains(_mouse))
            {
                _scroll = Math.Clamp(_scroll - (mouse.ScrollWheelValue - previousMouse.ScrollWheelValue) / 120,
                    0, Math.Max(0, _worlds.Count - rows));
                int row = (_mouse.Y - area.Y) / 60 + _scroll;
                if (click && row < _worlds.Count) { _selected = row; _focus = 0; _message = ""; }
            }
        }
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
            if (_screen == GameState.HostMultiplayer && _focus == 0) return MenuAction.ToggleHosting;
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
    private void CycleSize(int direction) => SelectedSize = WorldSizes.NextCreation(SelectedSize,direction);
    private void CycleCreationOption(int option,int direction)
    {
        if(option==0)SelectedCheats=!SelectedCheats;
        else if(option==1)SelectedDifficulty=(Difficulty)(((int)SelectedDifficulty+direction+4)%4);
        else if(option==2)SelectedMode=(GameMode)(((int)SelectedMode+direction+2)%2);
        else SelectedSeasons=(SeasonsMode)(((int)SelectedSeasons+direction+3)%3);
    }
    private bool CanActivate(MenuAction action) => action switch
    {
        MenuAction.LoadWorld or MenuAction.DeleteWorld => _worlds.Count > 0,
        MenuAction.RenameWorld => SelectedWorld != null && SelectedWorld.Error == null,
        MenuAction.ConnectLan => _lanGames.Count > 0,
        MenuAction.ConnectDirect => !string.IsNullOrWhiteSpace(ServerAddressText),
        _ => true
    };

    private void EnsureVisible(Viewport viewport)
    {
        int rows = ListBounds(viewport).Height / 60;
        _scroll = Math.Clamp(_scroll, Math.Max(0, _selected - rows + 1), _selected);
    }

    private static Rectangle ListBounds(Viewport viewport) => viewport.Height < 400
        ? new(Math.Max(10, (viewport.Width - 300) / 2), 42, Math.Min(300, viewport.Width - 20), Math.Max(60, viewport.Height - 150))
        : new(Math.Max(16, (viewport.Width - 620) / 2), 110, Math.Min(620, viewport.Width - 32),
            Math.Max(60, Math.Min(360, (viewport.Height - 390) / 60 * 60)));

    private Rectangle FieldBounds(Viewport viewport, int index) => _screen == GameState.WorldCreation ? WorldCreationLayout.Field(viewport, index) :
        new((viewport.Width - Math.Min(520, viewport.Width - 32)) / 2, viewport.Height / 2 - 110 + index * 70,
            Math.Min(520, viewport.Width - 32), 42);

    private Rectangle ButtonBounds(Viewport viewport, int index)
    {
        if(_screen==GameState.Sleeping)return SleepButtonBounds(viewport);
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
        int width=Math.Min(380,Math.Max(32,viewport.Width-32)),height=viewport.Height<400?32:46;
        return new((viewport.Width-width)/2,viewport.Height-height-24,width,height);
    }

    public void Draw(Viewport viewport, string worldName = null,float sleepFade=0)
    {
        int scale = _screen == GameState.WorldCreation ? WorldCreationLayout.Scale(viewport) : viewport.Width >= 900 ? 2 : 1;
        bool backdrop = _screen is not (GameState.Paused or GameState.Death or GameState.Sleeping) && worldName == null;
        if(backdrop){_panorama ??= new MenuPanorama(_sprites.GraphicsDevice);_panorama.Draw(viewport);}
        _sprites.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp,
            DepthStencilState.None, RasterizerState.CullNone);
        if(_screen==GameState.Sleeping)
        {
            Fill(new(0,0,viewport.Width,viewport.Height),Color.Black*Math.Clamp(sleepFade,0,1));
            if (_screen == GameState.Multiplayer) DrawMultiplayerScreen(viewport, scale);
        if (_screen == GameState.HostMultiplayer) DrawHostScreen(viewport, scale);

        DrawButtons(viewport,scale);_sprites.End();return;
        }
        if (_screen is GameState.Paused or GameState.Death or GameState.HostMultiplayer
            || (SettingsLayout.IsSettingsScreen(_screen) && worldName != null))
            Fill(new Rectangle(0, 0, viewport.Width, viewport.Height), Color.Black * 0.7f);
        else
        {
            Fill(new Rectangle(0, 0, viewport.Width, viewport.Height), MdsmUiStyle.Edge * .42f);
            // A subtle curtain keeps text readable without obscuring the landscape.
            for(int band=0;band<12;band++)
                Fill(new(0,viewport.Height*band/12,viewport.Width,viewport.Height*(band+1)/12-viewport.Height*band/12),Color.Black*(.04f+Math.Abs(band-5.5f)*.025f));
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
        if(_screen==GameState.MainMenu)MenuChrome.Logo(_sprites,_pixel,viewport,titleY);
        else { Center(title, viewport, titleY + 2, titleScale, MdsmUiStyle.Edge); Center(title, viewport, titleY, titleScale, MdsmUiStyle.Ink); }
        if (_screen == GameState.Paused)
            Center(PixelFont.Fit(worldName ?? "", 44), viewport, viewport.Height / 2 - 140, scale, Color.LightGray);

        if (SettingsLayout.IsSubMenu(_screen))
            DrawSettingsSubMenu(viewport, scale);

        if (MenuInformation.IsInformation(_screen))
        {
            EnsureInformation(viewport);
            Rectangle area = MenuInformation.Content(viewport);
            MenuChrome.Control(_sprites,_pixel,area,inset:true);
            Rectangle textArea = MenuInformation.TextArea(viewport);
            int rows = MenuInformation.VisibleRows(viewport);
            for (int row = 0; row < rows && row + _informationScroll < _informationLines.Length; row++)
                Text(_informationLines[row + _informationScroll], textArea.X,
                    textArea.Y + row * MenuInformation.LineHeight(viewport), scale, Color.White);
            if (_informationLines.Length > rows)
                Center("SCROLL: WHEEL / UP / DOWN / PAGE UP / DOWN", viewport, area.Bottom + 8, 1, Color.LightGray);
        }

        if (_screen == GameState.WorldCreation)
        {
            DrawField(viewport, 0, "WORLD NAME", NameText, "ENTER A NAME", scale);
            DrawField(viewport, 1, "SEED (OPTIONAL)", SeedText, "RANDOM", scale);
            DrawField(viewport, 2, "WORLD SIZE - CLICK OR LEFT/RIGHT",
                SelectedSize.Dimensions(), "", scale);
            for(int option=0;option<4;option++)
            {
                Rectangle bounds=WorldCreationLayout.Option(viewport,option);
                string label=option==0?"ALLOW CHEATS":option==1?"DIFFICULTY":option==2?"GAMEMODE":"SEASONS";
                string value=option switch
                {
                    0=>SelectedCheats?"ON":"OFF",1=>SelectedDifficulty.ToString(),2=>SelectedMode.ToString(),
                    _=>SelectedSeasons==SeasonsMode.NuclearWinter?"Nuclear Winter":SelectedSeasons.ToString()
                };
                MenuChrome.Control(_sprites,_pixel,bounds,bounds.Contains(_mouse),keyboardFocus:_keyboardNavigation&&_focus==option+3);
                Text(label,bounds.Center.X-label.Length*3*scale,bounds.Center.Y-8*scale,scale,Color.LightGray);
                Text(value,bounds.Center.X-value.Length*3*scale,bounds.Center.Y+2*scale,scale,Color.White);
            }
            DrawSeasonsWarning(viewport, scale);
            if (WorldCreationLayout.NoticeVisible(_screen, SelectedSize))
            {
                var size = new Point(viewport.Width, viewport.Height);
                if (_noticeSize != size) { _noticeSize = size; _noticeLines = WorldCreationLayout.Lines(viewport); }
                Rectangle panel = WorldCreationLayout.Notice(viewport);
                Fill(panel, Color.Black * .6f);
                for (int row = 0; row < _noticeLines.Length; row++)
                    Text(_noticeLines[row], panel.X + 8, panel.Y + 6 + row * 10 * WorldCreationLayout.NoticeScale(viewport),
                        WorldCreationLayout.NoticeScale(viewport), new Color(220, 203, 151));
            }
        }
        if (_screen == GameState.WorldRename)
        {
            Center(PixelFont.Fit(ManagedWorld.Name, 48), viewport, viewport.Height / 2 - 160, scale, Color.LightGray);
            DrawField(viewport, 0, "NEW WORLD NAME", NameText, "ENTER A NAME", scale);
        }
        if (_screen == GameState.WorldDeleteConfirmation)
        {
            Center("PERMANENTLY DELETE THIS WORLD?", viewport, viewport.Height / 2 - 110, scale, Color.White);
            Center(ManagedWorld.Name, viewport, viewport.Height / 2 - 65, scale, Color.LightGoldenrodYellow);
            Center("THIS CANNOT BE UNDONE.", viewport, viewport.Height / 2 - 20, scale, Color.Salmon);
        }
        if (_screen == GameState.WorldSelection)
        {
            Rectangle area = ListBounds(viewport);
            MenuChrome.Control(_sprites,_pixel,area,inset:true);
            int rows = area.Height / 60;
            if (_worlds.Count == 0) Center("NO SAVED WORLDS YET", viewport, area.Y + 22, scale, Color.LightGray);
            for (int row = 0; row < rows && row + _scroll < _worlds.Count; row++)
            {
                int index = row + _scroll;
                var bounds = new Rectangle(area.X + 2, area.Y + row * 60 + 2, area.Width - 4, 56);
                MenuChrome.Control(_sprites,_pixel,bounds,bounds.Contains(_mouse),keyboardFocus:index==_selected);
                Text(PixelFont.Fit(_worlds[index].Name, (bounds.Width - 16) / (6 * scale)), bounds.X + 8, bounds.Y + 8, scale, Color.White);
                Text(PixelFont.Fit(_worldDetails[index], (bounds.Width - 16) / 6), bounds.X + 8, bounds.Y + 35, 1,
                    _worlds[index].Error == null ? Color.LightGray : Color.Salmon);
            }
        }

        if (_screen == GameState.Multiplayer) DrawMultiplayerScreen(viewport, scale);
        if (_screen == GameState.HostMultiplayer) DrawHostScreen(viewport, scale);

        DrawButtons(viewport,scale);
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

    private void DrawSeasonsWarning(Viewport viewport, int scale)
    {
        Rectangle icon = WorldCreationLayout.SeasonsWarningIcon(viewport);
        bool hovered = icon.Contains(_mouse);
        Color gold = hovered ? Color.LightGoldenrodYellow : MdsmUiStyle.Accent;
        int triangleHeight = icon.Height - 3;
        for (int row = 0; row < triangleHeight; row++)
        {
            int halfWidth = row * (icon.Width / 2 - 1) / (triangleHeight - 1);
            Fill(new(icon.Center.X - halfWidth, icon.Top + 1 + row, 2 * halfWidth + 1, 1), gold);
        }
        Fill(new(icon.Center.X - 1, icon.Top + 5, 2, icon.Height - 13), MdsmUiStyle.Edge);
        Fill(new(icon.Center.X - 1, icon.Bottom - 6, 2, 2), MdsmUiStyle.Edge);

        if (!hovered) return;
        Rectangle tooltip = WorldCreationLayout.SeasonsTooltip(viewport);
        MenuChrome.Control(_sprites, _pixel, tooltip, inset: true);
        Text(WorldCreationLayout.SeasonsWarning, tooltip.X + 6, tooltip.Y + 4, scale, Color.White);
    }

    private MenuAction UpdateSettingsSubMenu(KeyboardState keyboard, KeyboardState previousKeyboard, MouseState mouse, Viewport viewport, bool click)
    {
        bool Pressed(Keys key) => keyboard.IsKeyDown(key) && previousKeyboard.IsKeyUp(key);
        if (mouse.LeftButton == ButtonState.Released) _activeSlider = -1;

        if (_screen == GameState.VideoSettings)
        {
            int oldRd = _settings.RenderDistance, oldFov = _settings.FieldOfView, oldCap = _settings.FpsCap;
            float oldBrightness = _settings.Brightness;
            bool oldFancy = _settings.FancyGraphics, oldSmooth = _settings.SmoothLighting,
                oldUncapped = _settings.UncappedFps, oldVSync = _settings.VSync, oldBobbing = _settings.ViewBobbing;

            Rectangle rdSlider = SettingsLayout.RenderDistance(viewport);
            if (click && rdSlider.Contains(_mouse)) { _focus = 0; _activeSlider = 0; }
            if (_activeSlider == 0) _settings.RenderDistance = SettingsLayout.IntValueAt(rdSlider, _mouse.X, GameSettings.MinimumRenderDistance, GameSettings.MaximumRenderDistance);
            if (_focus == 0)
            {
                if (Pressed(Keys.Left)) _settings.RenderDistance--;
                if (Pressed(Keys.Right)) _settings.RenderDistance++;
                if (Pressed(Keys.Home)) _settings.RenderDistance = GameSettings.MinimumRenderDistance;
                if (Pressed(Keys.End)) _settings.RenderDistance = GameSettings.MaximumRenderDistance;
            }

            Rectangle fovSlider = SettingsLayout.FieldOfView(viewport);
            if (click && fovSlider.Contains(_mouse)) { _focus = 1; _activeSlider = 1; }
            if (_activeSlider == 1) _settings.FieldOfView = SettingsLayout.IntValueAt(fovSlider, _mouse.X, GameSettings.MinimumFov, GameSettings.MaximumFov);
            if (_focus == 1)
            {
                if (Pressed(Keys.Left)) _settings.FieldOfView--;
                if (Pressed(Keys.Right)) _settings.FieldOfView++;
                if (Pressed(Keys.Home)) _settings.FieldOfView = GameSettings.MinimumFov;
                if (Pressed(Keys.End)) _settings.FieldOfView = GameSettings.MaximumFov;
            }

            Rectangle brightSlider = SettingsLayout.Brightness(viewport);
            if (click && brightSlider.Contains(_mouse)) { _focus = 2; _activeSlider = 2; }
            if (_activeSlider == 2) _settings.Brightness = SoundSettingsLayout.ValueAt(brightSlider, _mouse.X);
            if (_focus == 2)
            {
                if (Pressed(Keys.Left)) _settings.Brightness -= 0.01f;
                if (Pressed(Keys.Right)) _settings.Brightness += 0.01f;
                if (Pressed(Keys.Home)) _settings.Brightness = 0f;
                if (Pressed(Keys.End)) _settings.Brightness = 1f;
            }

            Rectangle fpsSlider = SettingsLayout.Slider(viewport);
            if (click && fpsSlider.Contains(_mouse)) { _focus = 3; _activeSlider = 3; }
            if (_activeSlider == 3) _settings.FpsCap = SettingsLayout.ValueAt(fpsSlider, _mouse.X);
            if (_focus == 3)
            {
                if (Pressed(Keys.Left)) _settings.FpsCap--;
                if (Pressed(Keys.Right)) _settings.FpsCap++;
                if (Pressed(Keys.Home)) _settings.FpsCap = GameSettings.MinimumFps;
                if (Pressed(Keys.End)) _settings.FpsCap = GameSettings.MaximumFps;
            }

            if (click && SettingsLayout.GraphicsQuality(viewport).Contains(_mouse)) { _focus = 4; _settings.FancyGraphics = !_settings.FancyGraphics; }
            else if (_focus == 4 && (Pressed(Keys.Space) || Pressed(Keys.Enter) || Pressed(Keys.Left) || Pressed(Keys.Right))) _settings.FancyGraphics = !_settings.FancyGraphics;

            if (click && SettingsLayout.SmoothLighting(viewport).Contains(_mouse)) { _focus = 5; _settings.SmoothLighting = !_settings.SmoothLighting; }
            else if (_focus == 5 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) _settings.SmoothLighting = !_settings.SmoothLighting;

            if (click && SettingsLayout.Toggle(viewport).Contains(_mouse)) { _focus = 6; _settings.UncappedFps = !_settings.UncappedFps; }
            else if (_focus == 6 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) _settings.UncappedFps = !_settings.UncappedFps;

            if (click && SettingsLayout.VSync(viewport).Contains(_mouse)) { _focus = 7; _settings.VSync = !_settings.VSync; }
            else if (_focus == 7 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) _settings.VSync = !_settings.VSync;

            if (click && SettingsLayout.Bobbing(viewport).Contains(_mouse)) { _focus = 8; _settings.ViewBobbing = !_settings.ViewBobbing; }
            else if (_focus == 8 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) _settings.ViewBobbing = !_settings.ViewBobbing;

            if (click && SettingsLayout.ShaderSettings(viewport).Contains(_mouse)) { _focus = 9; return MenuAction.OpenShaderSettings; }
            if (_focus == 9 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) return MenuAction.OpenShaderSettings;

            if (oldRd != _settings.RenderDistance || oldFov != _settings.FieldOfView || oldBrightness != _settings.Brightness
                || oldCap != _settings.FpsCap || oldFancy != _settings.FancyGraphics || oldSmooth != _settings.SmoothLighting
                || oldUncapped != _settings.UncappedFps || oldVSync != _settings.VSync || oldBobbing != _settings.ViewBobbing)
                return MenuAction.SettingsChanged;
            return MenuAction.None;
        }

        if (_screen == GameState.ShaderSettings)
        {
            bool oldSunShadows = _settings.SunShadows, oldWater = _settings.EnhancedWater,
                oldPost = _settings.PostProcessing, oldRainAtmo = _settings.RainAtmosphere;
            PsxFilterMode oldPsx = _settings.PsxFilter;

            if (click && SettingsLayout.SunShadows(viewport).Contains(_mouse)) { _focus = 0; _settings.SunShadows = !_settings.SunShadows; }
            else if (_focus == 0 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) _settings.SunShadows = !_settings.SunShadows;

            if (click && SettingsLayout.EnhancedWater(viewport).Contains(_mouse)) { _focus = 1; _settings.EnhancedWater = !_settings.EnhancedWater; }
            else if (_focus == 1 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) _settings.EnhancedWater = !_settings.EnhancedWater;

            if (click && SettingsLayout.PostProcessing(viewport).Contains(_mouse)) { _focus = 2; _settings.PostProcessing = !_settings.PostProcessing; }
            else if (_focus == 2 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) _settings.PostProcessing = !_settings.PostProcessing;

            if (click && SettingsLayout.RainAtmosphere(viewport).Contains(_mouse)) { _focus = 3; _settings.RainAtmosphere = !_settings.RainAtmosphere; }
            else if (_focus == 3 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) _settings.RainAtmosphere = !_settings.RainAtmosphere;

            if (click && SettingsLayout.PsxFilter(viewport).Contains(_mouse)) { _focus = 4; _settings.PsxFilter = (PsxFilterMode)(((int)_settings.PsxFilter + 1) % 4); }
            else if (_focus == 4)
            {
                if (Pressed(Keys.Left)) _settings.PsxFilter = (PsxFilterMode)(((int)_settings.PsxFilter + 3) % 4);
                else if (Pressed(Keys.Right) || Pressed(Keys.Space) || Pressed(Keys.Enter)) _settings.PsxFilter = (PsxFilterMode)(((int)_settings.PsxFilter + 1) % 4);
            }

            if (oldSunShadows != _settings.SunShadows || oldWater != _settings.EnhancedWater
                || oldPost != _settings.PostProcessing || oldPsx != _settings.PsxFilter || oldRainAtmo != _settings.RainAtmosphere)
                return MenuAction.SettingsChanged;
            return MenuAction.None;
        }

        if (_screen == GameState.SoundSettings)
        {
            bool changed = false;
            for (int slot = 0; slot < SoundFocusOrder.Length; slot++)
            {
                int index = SoundFocusOrder[slot];
                Rectangle slider = SettingsLayout.Volume(viewport, index);
                float before = SoundSettingsLayout.Get(_settings, index);
                if (click && slider.Contains(_mouse)) { _focus = slot; _activeSlider = slot; }
                float value = before;
                if (_activeSlider == slot) value = SoundSettingsLayout.ValueAt(slider, _mouse.X);
                if (_focus == slot)
                {
                    if (Pressed(Keys.Left)) value -= 0.01f;
                    if (Pressed(Keys.Right)) value += 0.01f;
                    if (Pressed(Keys.Home)) value = 0f;
                    if (Pressed(Keys.End)) value = 1f;
                }
                SoundSettingsLayout.Set(_settings, index, value);
                changed |= before != SoundSettingsLayout.Get(_settings, index);
            }
            return changed ? MenuAction.SettingsChanged : MenuAction.None;
        }

        if (_screen == GameState.GameplaySettings)
        {
            float oldSensitivity = _settings.MouseSensitivity;
            Difficulty oldDifficulty = _settings.Difficulty;
            GameMode oldMode = _settings.GameMode;

            Rectangle sensSlider = SettingsLayout.Sensitivity(viewport);
            if (click && sensSlider.Contains(_mouse)) { _focus = 0; _activeSlider = 0; }
            if (_activeSlider == 0) _settings.MouseSensitivity = SettingsLayout.SensitivityAt(sensSlider, _mouse.X);
            if (_focus == 0)
            {
                if (Pressed(Keys.Left)) _settings.MouseSensitivity = MathF.Round((_settings.MouseSensitivity - 0.05f) * 100f) / 100f;
                if (Pressed(Keys.Right)) _settings.MouseSensitivity = MathF.Round((_settings.MouseSensitivity + 0.05f) * 100f) / 100f;
                if (Pressed(Keys.Home)) _settings.MouseSensitivity = GameSettings.MinimumSensitivity;
                if (Pressed(Keys.End)) _settings.MouseSensitivity = GameSettings.MaximumSensitivity;
            }

            for (int option = 0; option < 2; option++)
            {
                int focus = option + 1;
                bool clicked = click && SettingsLayout.Choice(viewport, option).Contains(_mouse);
                if (clicked) _focus = focus;
                int change = clicked || _focus == focus && (Pressed(Keys.Enter) || Pressed(Keys.Space) || Pressed(Keys.Right)) ? 1
                    : _focus == focus && Pressed(Keys.Left) ? -1 : 0;
                if (change == 0 || !WorldOptionsEnabled) continue;
                if (option == 0) _settings.Difficulty = (Difficulty)(((int)_settings.Difficulty + change + 4) % 4);
                else _settings.GameMode = (GameMode)(((int)_settings.GameMode + change + 2) % 2);
            }

            if (oldSensitivity != _settings.MouseSensitivity || oldDifficulty != _settings.Difficulty || oldMode != _settings.GameMode)
                return MenuAction.SettingsChanged;
        }
        return MenuAction.None;
    }

    private void DrawSettingsSubMenu(Viewport viewport, int scale)
    {
        if (_screen == GameState.VideoSettings)
        {
            Rectangle rdBounds = SettingsLayout.RenderDistance(viewport);
            string rdLabel = rdBounds.Width >= 180 ? $"RENDER DISTANCE: {_settings.RenderDistance} CHUNKS" : $"RENDER DIST: {_settings.RenderDistance}";
            DrawSlider(rdBounds, rdLabel,
                (_settings.RenderDistance - GameSettings.MinimumRenderDistance) / (float)(GameSettings.MaximumRenderDistance - GameSettings.MinimumRenderDistance), 0);
            DrawSlider(SettingsLayout.FieldOfView(viewport), $"FOV: {_settings.FieldOfView}",
                (_settings.FieldOfView - GameSettings.MinimumFov) / (float)(GameSettings.MaximumFov - GameSettings.MinimumFov), 1);
            DrawSlider(SettingsLayout.Brightness(viewport), $"BRIGHTNESS: {MathF.Round(_settings.Brightness * 100)}%", _settings.Brightness, 2);
            DrawSlider(SettingsLayout.Slider(viewport), $"FPS CAP: {_settings.FpsCap}",
                (_settings.FpsCap - GameSettings.MinimumFps) / (float)(GameSettings.MaximumFps - GameSettings.MinimumFps), 3);
            Choice(SettingsLayout.GraphicsQuality(viewport), _settings.FancyGraphics ? "GRAPHICS: FANCY" : "GRAPHICS: FAST", 4);
            Choice(SettingsLayout.SmoothLighting(viewport), "SMOOTH LIGHTING", 5, _settings.SmoothLighting);
            Choice(SettingsLayout.Toggle(viewport), "UNCAPPED FPS", 6, _settings.UncappedFps);
            Choice(SettingsLayout.VSync(viewport), "VSYNC", 7, _settings.VSync);
            Choice(SettingsLayout.Bobbing(viewport), "VIEW BOBBING", 8, _settings.ViewBobbing);
            Choice(SettingsLayout.ShaderSettings(viewport), "SHADER SETTINGS", 9);
        }
        else if (_screen == GameState.ShaderSettings)
        {
            Choice(SettingsLayout.SunShadows(viewport), "SUN SHADOWS", 0, _settings.SunShadows);
            Choice(SettingsLayout.EnhancedWater(viewport), "WATER SHADER", 1, _settings.EnhancedWater);
            Choice(SettingsLayout.PostProcessing(viewport), "BLOOM / TONEMAP", 2, _settings.PostProcessing);
            Choice(SettingsLayout.RainAtmosphere(viewport), "WEATHER ATMOSPHERE", 3, _settings.RainAtmosphere);
            Choice(SettingsLayout.PsxFilter(viewport), $"PSX FILTER: {_settings.PsxFilter.ToString().ToUpperInvariant()}", 4);
        }
        else if (_screen == GameState.SoundSettings)
        {
            for (int slot = 0; slot < SoundFocusOrder.Length; slot++)
            {
                int index = SoundFocusOrder[slot];
                float value = SoundSettingsLayout.Get(_settings, index);
                DrawSlider(SettingsLayout.Volume(viewport, index), $"{SoundSettingsLayout.Labels[index]}: {MathF.Round(value * 100)}%", value, slot);
            }
        }
        else if (_screen == GameState.GameplaySettings)
        {
            DrawSlider(SettingsLayout.Sensitivity(viewport), $"MOUSE SENSITIVITY: {MathF.Round(_settings.MouseSensitivity * 100)}%",
                SettingsLayout.SensitivityFraction(_settings.MouseSensitivity), 0);
            Choice(SettingsLayout.Choice(viewport, 0), $"DIFFICULTY: {_settings.Difficulty}", 1, enabled: WorldOptionsEnabled);
            Choice(SettingsLayout.Choice(viewport, 1), $"MODE: {_settings.GameMode}", 2, enabled: WorldOptionsEnabled);
        }

        void Choice(Rectangle bounds, string label, int focus, bool? checkedValue = null, bool enabled = true)
        {
            MenuChrome.Control(_sprites, _pixel, bounds, bounds.Contains(_mouse), enabled, keyboardFocus: _keyboardNavigation && _focus == focus);
            int indent = checkedValue.HasValue ? 26 : 6;
            int textScale = Math.Clamp((bounds.Width - indent - 6) / Math.Max(1, label.Length * 6), 1, scale);
            if (checkedValue.HasValue)
            {
                Fill(new(bounds.X + 6, bounds.Center.Y - 6, 12, 12), Color.LightGray);
                Fill(new(bounds.X + 8, bounds.Center.Y - 4, 8, 8), checkedValue.Value ? MdsmUiStyle.Accent : MdsmUiStyle.Inset);
            }
            int x = checkedValue.HasValue ? bounds.X + indent : bounds.Center.X - label.Length * 3 * textScale;
            Text(label, x, bounds.Center.Y - 3 * textScale, textScale, enabled ? Color.White : Color.Gray);
        }

        void DrawSlider(Rectangle bounds, string label, float value, int focus)
        {
            MenuChrome.Control(_sprites, _pixel, bounds, bounds.Contains(_mouse), inset: true, keyboardFocus: _keyboardNavigation && _focus == focus);
            Fill(new(bounds.X + 8, bounds.Center.Y - 2, bounds.Width - 16, 4), MdsmUiStyle.Edge);
            int thumb = bounds.Left + 8 + (int)MathF.Round(Math.Clamp(value, 0f, 1f) * (bounds.Width - 17));
            Fill(new(thumb - 5, bounds.Y + 3, 11, bounds.Height - 6), MdsmUiStyle.Light);
            Fill(new(thumb - 2, bounds.Y + 5, 4, 2), MdsmUiStyle.Accent);
            int textScale = Math.Clamp((bounds.Width - 16) / Math.Max(1, label.Length * 6), 1, scale);
            Text(label, bounds.Center.X - label.Length * 3 * textScale, bounds.Center.Y - 3 * textScale, textScale, Color.White);
        }
    }

    private void DrawButtons(Viewport viewport,int scale)
    {
        for(int i=0;i<Buttons.Length;i++)
        {
            Rectangle bounds=ButtonBounds(viewport,i);bool active=CanActivate(Buttons[i].Action);
            MenuChrome.Control(_sprites,_pixel,bounds,bounds.Contains(_mouse),active,keyboardFocus:_keyboardNavigation&&_focus==i+FocusOffset);
            int textScale=Math.Clamp((bounds.Width-12)/Math.Max(1,Buttons[i].Text.Length*6),1,scale);
            Text(Buttons[i].Text,bounds.Center.X-Buttons[i].Text.Length*3*textScale,bounds.Center.Y-3*textScale,textScale,active?Color.White:Color.Gray);
        }
    }

    private void DrawField(Viewport viewport, int index, string label, string value, string placeholder, int scale)
    {
        Rectangle bounds = FieldBounds(viewport, index);
        Text(label, bounds.X, bounds.Y - (bounds.Height < 30 ? 9 : 22), scale, Color.LightGray);
        MenuChrome.Control(_sprites,_pixel,bounds,bounds.Contains(_mouse),inset:true,keyboardFocus:_keyboardNavigation&&_focus==index);
        if (_selectAll && _focus == index)
            Fill(new Rectangle(bounds.X + 7, bounds.Y + 8, bounds.Width - 14, bounds.Height - 16), new Color(55, 75, 100));
        string display = value.Length == 0 ? placeholder : value;
        display = PixelFont.Fit(display, (bounds.Width - 28) / (6 * scale));
        Text(display, bounds.X + 8, bounds.Y + (bounds.Height < 30 ? 7 : 13), scale, value.Length == 0 ? Color.Gray : Color.White);
        if (_focus == index && index < 2)
            Fill(new Rectangle(bounds.X + 8 + (value.Length == 0 ? 0 : display.Length) * 6 * scale, bounds.Y + (bounds.Height < 30 ? 5 : 10), scale, bounds.Height < 30 ? 12 : 18), Color.White);
    }

    private void EnsureInformation(Viewport viewport)
    {
        var size = new Point(viewport.Width, viewport.Height);
        if (_informationSize == size) return;
        _informationSize = size;
        _informationLines = MenuInformation.Lines(_screen, viewport);
        _informationScroll = Math.Clamp(_informationScroll, 0,
            Math.Max(0, _informationLines.Length - MenuInformation.VisibleRows(viewport)));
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
        _sprites.Dispose();
        _pixel.Dispose();
    }
}
