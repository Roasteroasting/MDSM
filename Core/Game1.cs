using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MDSM.Audio;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Input;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.UI;
using MDSM.Worlds;

namespace MDSM.Core;

public partial class Game1 : Game
{
    private const double AutosaveInterval = 5 * 60;
    private readonly GraphicsDeviceManager _graphics;
    private readonly WorldSaveManager _saves;
    private readonly SettingsStore _settingsStore;
    private readonly GameSettings _settings;
    private readonly FrameLimiter _frameLimiter = new();
    private readonly GlFramePacer _framePacer = new();
    private readonly SimulationClock _simulationClock = new();
    private readonly FrameDiagnostics _diagnostics = new();
    private double _lastUiMilliseconds;
    private readonly PresentationInput _presentation = new();
    private readonly ScreenshotCapture _screenshots;
    private bool _pendingJump, _settingsDirty;
    private double _settingsSaveDelay;
    private GameState _settingsReturnState = GameState.MainMenu;
    private GameState _pauseReturnState = GameState.Playing;
    private GameSession _session;
    private TextureAtlas _atlas;
    private PostProcessPipeline _postProcess;
    private WorldRenderer _renderer;
    private Hud _hud;
    private MenuController _menu;
    private InventoryScreen _inventoryScreen;
    private CommandBar _commandBar;
    private SignEditor _signEditor;
    private NametagEditor _nametagEditor;
    private Action<Player, int, Vector3> _wildlifeHitTargetPlayer;
    private Func<uint, (Player Player, Vector3 Movement, bool Crouch)> _hostBoatInput;
    private Action<Guid> _hostProjectileWear;
    private Action<Player, ProjectileKind> _hostProjectileHit;
    private Action<Player> _hostTntHit;
    private readonly WorldCommands _commands = new();
    private FirstPersonRenderer _firstPerson;
    private PassiveMobRenderer _mobRenderer;
    private ProjectileRenderer _projectileRenderer;
    private BoatRenderer _boatRenderer;
    private TntRenderer _tntRenderer;
    private RemotePlayerRenderer _remotePlayers;
    private MultiplayerHost _host;
    private MultiplayerClient _client;
    internal bool IsHosting => _host?.IsRunning == true;
    internal bool IsMultiplayerClient => _client?.IsRunning == true;
    internal IReadOnlyList<RemotePlayerVisual> ActiveRemotePlayers => IsHosting ? _host.RemoteVisuals : IsMultiplayerClient ? _client.RemoteVisuals : null;
    private AudioManager _audio;
    private WorldSoundtrack _soundtrack;
    private readonly SoundEvents _uiSounds = new();
    private readonly PlayerAudio _playerAudio = new();
    private KeyboardState _previousKeyboard;
    private MouseState _previousMouse;
    private bool _previousBack;
    private BlockHit? _selection;
    private MouseLookInput _mouseLook;
    private Point _menuCursor;
    private bool _awaitMouseRelease;
    private readonly HotbarScroll _hotbarScroll = new();
    private readonly CreativeFlightInput _creativeFlight = new();
    private double _autosaveElapsed;
    private float _fallingInterpolation = 1;
    private double _noticeSeconds;
    private string _notice;
    private Task<(string Id, WorldSave Save)> _creation;
    private (string Id, WorldSave Save)? _created;
    private WorldRenderer _preparingRenderer;
    private volatile string _creationProgress;
    private Task _infiniteSave;
    private bool _returnAfterSave, _exitAfterSave, _exitCheckpointReady, _saveFinal, _needsFinalCheckpoint;
    public GameState State { get; private set; } = GameState.MainMenu;

    public Game1() : this(new WorldSaveManager()) { }

    public Game1(WorldSaveManager saves, SettingsStore settingsStore = null)
    {
        _saves = saves ?? throw new ArgumentNullException(nameof(saves));
        _screenshots = new ScreenshotCapture(Path.Combine(Path.GetDirectoryName(_saves.RootDirectory), "screenshots"));
        _settingsStore = settingsStore ?? new SettingsStore(Path.Combine(Path.GetDirectoryName(_saves.RootDirectory), "settings.json"));
        _settings = _settingsStore.Load();
        IsFixedTimeStep = false;
        InactiveSleepTime = TimeSpan.Zero;
        _graphics = new GraphicsDeviceManager(this)
        {
            GraphicsProfile = GraphicsProfile.HiDef,
            PreferredBackBufferWidth = 1280,
            PreferredBackBufferHeight = 720,
            PreferredDepthStencilFormat = DepthFormat.Depth24,
            SynchronizeWithVerticalRetrace = _settings.VSync
        };
        Content.RootDirectory = "Content";
        Window.Title = "MDSM";
        Window.AllowUserResizing = true;
        Window.ClientSizeChanged += (_, _) => _mouseLook?.DiscardMotion();
        Window.TextInput += (_, e) => TextInput(e.Character);
        Deactivated += (_, _) => Pause();
    }

    private void TextInput(char character)
    {
        if (!IsActive) return;
        if (State is GameState.WorldCreation or GameState.WorldRename or GameState.Multiplayer or GameState.HostMultiplayer) _menu?.TextInput(character);
        else if (State == GameState.Command) _commandBar?.Input.TextInput(character);
        else if (State == GameState.Inventory && _session?.Player.Creative == true) _inventoryScreen?.TextInput(character);
        else if (State == GameState.SignEditing) _signEditor?.TextInput(character);
        else if (State == GameState.NametagEditing) _nametagEditor?.TextInput(character);
    }

    protected override void LoadContent()
    {
        _audio = new AudioManager(Content.RootDirectory, _settings);
        _soundtrack = new WorldSoundtrack(Content.RootDirectory, _settings);
        _atlas = new TextureAtlas(Content);
        _postProcess = new PostProcessPipeline(GraphicsDevice, _atlas.PostProcessEffect);
        _hud = new Hud(GraphicsDevice, _atlas);
        _menu = new MenuController(GraphicsDevice, _atlas, _settings);
        _inventoryScreen = new InventoryScreen(GraphicsDevice, _atlas);
        _commandBar = new CommandBar(GraphicsDevice);
        _signEditor = new SignEditor(GraphicsDevice);
        _nametagEditor = new NametagEditor(GraphicsDevice);
        _wildlifeHitTargetPlayer = OnWildlifeHitTargetPlayer;
        _hostBoatInput = peerId => _host?.GetRemoteBoatInput(peerId) ?? (null, Vector3.Zero, false);
        _hostProjectileWear = id => { _session?.ProjectileWear(id); _host?.WearRemoteEquipment(id); };
        _hostProjectileHit = (victim, kind) => { if (_session != null) _host?.NotifyProjectileHitPlayer(_session, victim, kind); };
        _hostTntHit = victim => { if (_session != null) _host?.NotifyProjectileHitPlayer(_session, victim, ProjectileKind.Arrow); };
        _firstPerson = new FirstPersonRenderer(GraphicsDevice, _atlas);
        _mobRenderer = new PassiveMobRenderer(GraphicsDevice, Content);
        _projectileRenderer = new ProjectileRenderer(GraphicsDevice, _atlas);
        _boatRenderer = new BoatRenderer(GraphicsDevice, _atlas);
        _tntRenderer = new TntRenderer(GraphicsDevice, _atlas);
        _remotePlayers = new RemotePlayerRenderer(GraphicsDevice, Content, _atlas);
        _mouseLook = new MouseLookInput();
        _previousKeyboard = Keyboard.GetState();
        _previousMouse = Mouse.GetState();
        SetState(GameState.MainMenu);
        if (_settingsStore.LoadError != null) _menu.Message(_settingsStore.LoadError, true);
    }

    private void ResetSessionTransientState()
    {
        _chatFeed.Clear();
        _commandBar?.Reset();
        _remoteMiningTarget = null;
        _remoteMiningElapsed = 0;
        _remoteMiningDuration = 0;
        _remoteMiningHitSound = 0;
        _remoteMiningSlot = -1;
        _remoteBreakCooldown = 0;
        _remoteAttackCooldown = 0;
        _remoteBowDraw = 0;
        _remoteBowSoundPlayed = false;
        _remoteBoatSteerElapsed = 0;
        _remoteBoatLastCrouch = false;
        _pendingSignEditCell = null;
        _showPlayerList = false;
        _audio?.StopAll();
        _playerAudio.Reset();
        _hud?.InvalidateDebug();
        _hud?.ResetSelectionLabel();
        _session?.Bosses.Clear();
        _selection = null;
        _autosaveElapsed = 0;
    }

    protected override void Update(GameTime gameTime)
    {
        long start = Stopwatch.GetTimestamp(), allocations = GC.GetAllocatedBytesForCurrentThread();
        KeyboardState keyboard = Keyboard.GetState();
        MouseState mouse = Mouse.GetState();
        bool back = GamePad.GetState(PlayerIndex.One).Buttons.Back == ButtonState.Pressed;
        Point lookDelta = _mouseLook.ReadDelta();
        GameTime simTime = gameTime.ElapsedGameTime.TotalSeconds > 0.25
            ? new GameTime(gameTime.TotalGameTime, TimeSpan.FromSeconds(0.25))
            : gameTime;
        _session?.World.Seasons.Tick(simTime.ElapsedGameTime.TotalSeconds);
        ProcessInput(keyboard, mouse, back, simTime, lookDelta);
        double elapsed = gameTime.ElapsedGameTime.TotalSeconds;
        bool playing = State is GameState.Playing or GameState.Inventory or GameState.Command or GameState.SignEditing or GameState.NametagEditing or GameState.Sleeping;
        bool raining = _session != null && _session.World.Weather.RainAt(_session.Player.Position);
        bool precipitating = _session != null && _session.World.Weather.Precipitation(_session.Player.Position);
        Biome playerBiome = _session != null
            ? _session.World.Climate.At((int)MathF.Floor(_session.Player.Position.X), (int)MathF.Floor(_session.Player.Position.Z))
            : Biome.Temperate;
        int playerY = _session != null ? (int)MathF.Floor(_session.Player.Position.Y) : 64;
        bool snowyWeather = _session != null && Climate.IsSnowWeatherBiome(playerBiome, playerY, _session.World.Seasons.Winter);
        if (playing && IsActive) _session?.World.Time.UpdateWeatherVisual(precipitating, snowyWeather, elapsed);
        _soundtrack.Update(elapsed, _session != null, playing, raining, IsActive);
        _audio.Update(elapsed, _uiSounds, _session?.Sounds,
            _session?.Camera.Position ?? Vector3.Zero, _session?.Camera.Right ?? Vector3.Right, playing, IsActive);
        base.Update(gameTime);
        _diagnostics.Update(start, GC.GetAllocatedBytesForCurrentThread() - allocations);
    }

    private void OnWildlifeHitTargetPlayer(Player target, int damage, Vector3 source)
    {
        if (_session == null) return;
        if (target == null || ReferenceEquals(target, _session.Player))
        {
            if (_session.Player == null || _session.Player.IsDead || _session.Player.Creative) return;
            if (_session.Player.TakeDamage(damage, true))
            {
                Vector3 away = _session.Player.Position - source; away.Y = 0;
                if (away.LengthSquared() > 0.001f) { away.Normalize(); _session.Player.ApplyProjectileKnockback(_session.World, away, 0.55f, 3.8f); }
                _session.Sounds.Local(SoundKind.PlayerHurt);
            }
        }
        else if (IsHosting)
        {
            _host.NotifyWildlifeHitPlayer(_session, target, damage, source);
        }
    }

    internal void StopHosting()
    {
        _host?.Dispose();
        _host = null;
        RefreshMenuWorldStatus();
    }

    private void ShowSleepNotice()
    {
        string notice = _session.Sleep.TakeNotice();
        if (notice != null) { _notice = notice; _noticeSeconds = 3; }
    }

    private bool Pressed(KeyboardState keyboard, Keys key) => keyboard.IsKeyDown(key) && _previousKeyboard.IsKeyUp(key);

    private void RememberInput(KeyboardState keyboard, MouseState mouse)
    {
        _previousKeyboard = keyboard;
        _previousMouse = mouse;
    }

    private static bool IsStorageError(Exception exception) =>
        exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException
            or System.ComponentModel.Win32Exception or System.Security.SecurityException;
}
