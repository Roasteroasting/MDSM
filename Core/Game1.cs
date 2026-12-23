using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

using MDSM.Gameplay;
using MDSM.Entities;
using MDSM.Input;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.UI;
using MDSM.Worlds;
using MDSM.Audio;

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
    private Action<int, Vector3> _wildlifeHitPlayer;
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
    private readonly SoundEvents _uiSounds=new();
    private readonly PlayerAudio _playerAudio=new();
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
    private bool _returnAfterSave,_exitAfterSave,_exitCheckpointReady,_saveFinal,_needsFinalCheckpoint;
    public GameState State { get; private set; } = GameState.MainMenu;

    public Game1() : this(new WorldSaveManager()) { }

    public Game1(WorldSaveManager saves, SettingsStore settingsStore = null)
    {
        _saves = saves ?? throw new ArgumentNullException(nameof(saves));
        _screenshots = new ScreenshotCapture(Path.Combine(Path.GetDirectoryName(_saves.RootDirectory), "screenshots"));
        _settingsStore = settingsStore ?? new SettingsStore(Path.Combine(Path.GetDirectoryName(_saves.RootDirectory), "settings.json"));
        _settings = _settingsStore.Load();
        IsFixedTimeStep = false; // Rendering is paced separately; gameplay uses SimulationClock.
        InactiveSleepTime = TimeSpan.Zero; // Unfocused pacing is handled explicitly by FrameLimiter.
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
        Window.TextInput += (_, e) =>
        {
            TextInput(e.Character);
        };
        Deactivated += (_, _) => Pause();
    }

    private void TextInput(char character)
    {
        if (!IsActive) return;
        if (State is GameState.WorldCreation or GameState.WorldRename or GameState.Multiplayer or GameState.HostMultiplayer) _menu?.TextInput(character);
        else if (State == GameState.Command) _commandBar?.Input.TextInput(character);
        else if(State==GameState.Inventory && _session?.Player.Creative==true)_inventoryScreen?.TextInput(character);
        else if(State==GameState.SignEditing)_signEditor?.TextInput(character);
        else if(State==GameState.NametagEditing)_nametagEditor?.TextInput(character);
    }

    protected override void LoadContent()
    {
        _audio=new AudioManager(Content.RootDirectory,_settings);
        _soundtrack=new WorldSoundtrack(Content.RootDirectory,_settings);
        _atlas = new TextureAtlas(Content);
        _postProcess = new PostProcessPipeline(GraphicsDevice, _atlas.PostProcessEffect);
        _hud = new Hud(GraphicsDevice, _atlas);
        _menu = new MenuController(GraphicsDevice, _atlas, _settings);
        _inventoryScreen = new InventoryScreen(GraphicsDevice, _atlas);
        _commandBar = new CommandBar(GraphicsDevice);
        _signEditor=new SignEditor(GraphicsDevice);
        _nametagEditor=new NametagEditor(GraphicsDevice);
        _wildlifeHitPlayer=OnWildlifeHitPlayer;
        _firstPerson = new FirstPersonRenderer(GraphicsDevice, _atlas);
        _mobRenderer = new PassiveMobRenderer(GraphicsDevice, Content);
        _projectileRenderer=new ProjectileRenderer(GraphicsDevice,_atlas);
        _boatRenderer=new BoatRenderer(GraphicsDevice,_atlas);
        _tntRenderer=new TntRenderer(GraphicsDevice,_atlas);
        _remotePlayers = new RemotePlayerRenderer(GraphicsDevice, Content, _atlas);
        _mouseLook = new MouseLookInput();
        _previousKeyboard = Keyboard.GetState();
        _previousMouse = Mouse.GetState();
        SetState(GameState.MainMenu);
        if (_settingsStore.LoadError != null) _menu.Message(_settingsStore.LoadError, true);
    }

    protected override void Update(GameTime gameTime)
    {
        long start = Stopwatch.GetTimestamp(), allocations = GC.GetAllocatedBytesForCurrentThread();
        KeyboardState keyboard = Keyboard.GetState();
        MouseState mouse = Mouse.GetState();
        bool back = GamePad.GetState(PlayerIndex.One).Buttons.Back == ButtonState.Pressed;
        Point lookDelta = _mouseLook.ReadDelta();
        _session?.World.Seasons.Tick(gameTime.ElapsedGameTime.TotalSeconds);
        ProcessInput(keyboard, mouse, back, gameTime, lookDelta);
        double elapsed = gameTime.ElapsedGameTime.TotalSeconds;
        bool playing = State is GameState.Playing or GameState.Inventory or GameState.Command or GameState.SignEditing or GameState.NametagEditing;
        bool raining = _session != null && _session.World.Weather.RainAt(_session.Player.Position);
        bool precipitating = _session != null && _session.World.Weather.Precipitation(_session.Player.Position);
        Biome playerBiome = _session != null
            ? _session.World.Climate.At((int)MathF.Floor(_session.Player.Position.X), (int)MathF.Floor(_session.Player.Position.Z))
            : Biome.Temperate;
        int playerY = _session != null ? (int)MathF.Floor(_session.Player.Position.Y) : 64;
        bool snowyWeather = _session != null && Climate.IsSnowWeatherBiome(playerBiome, playerY, _session.World.Seasons.Winter);
        if (playing && IsActive) _session?.World.Time.UpdateWeatherVisual(precipitating, snowyWeather, elapsed);
        _soundtrack.Update(elapsed, _session != null, playing, raining, IsActive);
        _audio.Update(elapsed,_uiSounds,_session?.Sounds,
            _session?.Camera.Position??Vector3.Zero,_session?.Camera.Right??Vector3.Right,playing,IsActive);
        base.Update(gameTime);
        _diagnostics.Update(start, GC.GetAllocatedBytesForCurrentThread() - allocations);
    }

    private void ProcessInput(KeyboardState keyboard, MouseState mouse, bool back, GameTime gameTime, Point lookDelta)
    {
        CompleteInfiniteSave();
        if(_infiniteSave!=null&&(_returnAfterSave||_exitAfterSave)){RememberInput(keyboard,mouse);return;}
        _menu.UpdateMessage(gameTime.ElapsedGameTime.TotalSeconds);
        if((_noticeSeconds-=gameTime.ElapsedGameTime.TotalSeconds)<=0)_notice=null;
        _presentation.Update(keyboard, _previousKeyboard, IsActive, _session != null);
        if (_creation != null || _created.HasValue)
        {
            CompleteWorldCreation(); RememberInput(keyboard, mouse); return;
        }
        UpdateMultiplayerLifecycle(gameTime.ElapsedGameTime.TotalSeconds);
        if (_session?.Player.IsDead == true && State != GameState.Death)
        {
            EnterDeath(); RememberInput(keyboard, mouse); return;
        }
        bool quit = Pressed(keyboard, Keys.F10) || (back && !_previousBack);
        _previousBack = back;
        if (quit)
        {
            Exit(); // OnExiting saves and can cancel a failed exit.
            RememberInput(keyboard, mouse);
            return;
        }

        if (!IsActive)
        {
            Pause();
            if ((IsHosting || IsMultiplayerClient) && _session != null)
                UpdateInterfaceWorld(gameTime);
        }
        else if (State == GameState.Playing)
        {
            if (Pressed(keyboard, Keys.Escape))
                Pause();
            else if (Pressed(keyboard, Keys.T))
            {
                if (_session.World.AllowCheats || IsHosting || IsMultiplayerClient) { _commandBar.Open(); SetState(GameState.Command); }
                else { _notice = "COMMANDS ARE DISABLED FOR THIS WORLD."; _noticeSeconds = 3; }
            }
            else if (Pressed(keyboard, Keys.E))
            {
                if (IsMultiplayerClient)
                {
                    _client.SendInventoryAction(new(InventoryActionKind.OpenCrafting, 2, Flags: (byte)CraftingStation.Standard));
                    _session.TryOpenCrafting(2);
                    SetState(GameState.Inventory);
                }
                else
                {
                    bool opened = _session.TryOpenCrafting(2);
                    SetState(GameState.Inventory);
                    if (!opened) _inventoryScreen.CannotClose(); // Retained ingredients remain accessible after exceptional death/drop failures.
                }
            }
            else
            {
                UpdateGameplay(keyboard, mouse, gameTime, lookDelta);
            }
        }
        else if(State==GameState.SignEditing)
        {
            if(UpdateInterfaceWorld(gameTime) && State==GameState.SignEditing)
                if(_signEditor.Update(keyboard,_previousKeyboard,mouse,_previousMouse,GraphicsDevice.Viewport))SetState(GameState.Playing);
        }
        else if(State==GameState.NametagEditing)
        {
            if(UpdateInterfaceWorld(gameTime) && State==GameState.NametagEditing)
                if(_nametagEditor.Update(keyboard,_previousKeyboard,mouse,_previousMouse,GraphicsDevice.Viewport))SetState(GameState.Playing);
        }
        else if (State == GameState.Command)
        {
            // Teleports still need asynchronous terrain publication before physics
            // can resume at the destination, even while the command bar is open.
            if(_session.PendingTeleport.HasValue)
            {
                bool ready=_session.AdvanceStreaming(out bool reframed);
                if(reframed){_playerAudio.Reset();_audio.StopAll();}
                if(ready)
                {
                    _hud.InvalidateDebug();var destination=_session.Player.AbsolutePosition;
                    _commandBar.Show(new(true,FormattableString.Invariant($"Teleported to {destination.X} {destination.Y} {destination.Z}.")));
                }
                else if(!_session.PendingTeleport.HasValue)_commandBar.Show(new(false,_session.StreamingNotice));
            }
            if(UpdateInterfaceWorld(gameTime) && State==GameState.Command)
            {
                _commandBar.Input.Update(keyboard, _previousKeyboard);
                if (Pressed(keyboard, Keys.Escape)) SetState(GameState.Playing);
                else if (Pressed(keyboard, Keys.Enter))
                {
                    string submitted = _commandBar.Input.Submit();
                    if (IsMultiplayerClient)
                    {
                        if (!string.IsNullOrWhiteSpace(submitted)) _client.SendChatMessage(submitted);
                        SetState(GameState.Playing);
                    }
                    else if (IsHosting)
                    {
                        if (string.IsNullOrWhiteSpace(submitted))
                        {
                            SetState(GameState.Playing);
                        }
                        else if (!submitted.TrimStart().StartsWith('/'))
                        {
                            _host.SendHostChat(_settings.PlayerName, submitted);
                            SetState(GameState.Playing);
                        }
                        else
                        {
                            CommandResult result = _commands.Execute(submitted, _session, _settings, _host, _settings.PlayerName);
                            _commandBar.Show(result);
                            if (result.SettingsChanged) { _settingsDirty = true; _settingsSaveDelay = .5; }
                            if (_session.Player.IsDead) EnterDeath();
                        }
                    }
                    else if (_session.World.AllowCheats)
                    {
                        CommandResult result = _commands.Execute(submitted, _session, _settings);
                        _commandBar.Show(result);
                        if (result.SettingsChanged) { _settingsDirty = true; _settingsSaveDelay = .5; }
                        if (_session.Player.IsDead) EnterDeath();
                    }
                    else
                    {
                        _commandBar.Show(new(false, "COMMANDS ARE DISABLED FOR THIS WORLD."));
                    }
                }
            }
        }
        else if(State==GameState.Sleeping)
        {
            if (IsHosting || IsMultiplayerClient) UpdateInterfaceWorld(gameTime);
            MenuAction sleepAction=Pressed(keyboard,Keys.E)?MenuAction.LeaveBed:_menu.Update(keyboard,_previousKeyboard,mouse,_previousMouse,GraphicsDevice.Viewport);
            if(sleepAction==MenuAction.LeaveBed)HandleMenuAction(sleepAction);
            else if (IsMultiplayerClient)
            {
                _session.Sleep.UpdateRemoteFade(gameTime.ElapsedGameTime.TotalSeconds);
            }
            else
            {
                if (!IsHosting || _host.PlayerCount == 0 || _host.AllPlayersSleeping(_session))
                    _session.Sleep.Update(_session, gameTime.ElapsedGameTime.TotalSeconds);
                ShowSleepNotice();
                if(!_session.Sleep.IsSleeping)SetState(GameState.Playing);
            }
        }
        else if (State == GameState.Inventory)
        {
            if(UpdateInterfaceWorld(gameTime) && State==GameState.Inventory)
            {
                if (!_inventoryScreen.SearchFocused && Pressed(keyboard, Keys.E) || Pressed(keyboard, Keys.Escape))
                {
                    if (IsMultiplayerClient)
                    {
                        _client.SendInventoryAction(new(InventoryActionKind.CloseInterface));
                        _session.CloseInterface();
                        SetState(GameState.Playing);
                    }
                    else if (_session.TryReturnInterfaceItems()) { _session.CloseInterface();SetState(GameState.Playing); }
                    else _inventoryScreen.CannotClose();
                }
                else
                {
                    if (_session.Player.Creative && _inventoryScreen.SearchFocused && Pressed(keyboard, Keys.V)
                        && (keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl)))
                        _inventoryScreen.PasteSearch(ClipboardInput.ReadText());
                    bool invShift = keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift);
                    _inventoryScreen.Update(_session, mouse, _previousMouse, GraphicsDevice.Viewport,
                        invShift, !_inventoryScreen.SearchFocused && Pressed(keyboard, Keys.Q),
                        gameTime.ElapsedGameTime.TotalSeconds, IsMultiplayerClient ? _client : null,
                        !_inventoryScreen.SearchFocused && invShift && Pressed(keyboard, Keys.X));
                }
            }
        }
        else
        {
            if ((IsHosting || IsMultiplayerClient) && _session != null
                && (State is GameState.Paused or GameState.Death or GameState.HostMultiplayer || SettingsLayout.IsSettingsScreen(State)))
                UpdateInterfaceWorld(gameTime);
            HandleMenuAction(_menu.Update(keyboard, _previousKeyboard, mouse, _previousMouse, GraphicsDevice.Viewport));
        }

        if (IsHosting && _session != null)
        {
            _host.LanDiscoveryEnabled = _menu.HostLanBroadcast;
            _host.Update(_session, _settings.PlayerId, _settings.PlayerName, _session.Bobbing.IsWalking, _session.Bobbing.WalkPhase, _session.Swing.Active, gameTime.ElapsedGameTime.TotalSeconds, _settings.PlayerColor);
            if (_host.TryDequeueNotice(out string hostNotice)) { _notice = hostNotice; _noticeSeconds = 4; }
            while (_host.TryDequeueChat(out string sender, out string text)) PushChatLine(sender, text);
            RefreshMenuWorldStatus();
        }
        if (IsMultiplayerClient && _session != null)
            PumpActiveClient(gameTime.ElapsedGameTime.TotalSeconds);
        TickChatFeed(gameTime.ElapsedGameTime.TotalSeconds);
        _showPlayerList = State == GameState.Playing && (IsHosting || IsMultiplayerClient) && keyboard.IsKeyDown(Keys.Tab);

        if (_settingsDirty && (_settingsSaveDelay -= gameTime.ElapsedGameTime.TotalSeconds) <= 0) SaveSettings();
        RememberInput(keyboard, mouse);
    }

    private void UpdateGameplay(KeyboardState keyboard, MouseState mouse, GameTime gameTime, Point lookDelta)
    {
        Camera camera = _session.Camera;
        Player player = _session.Player;
        World world = _session.World;
        _creativeFlight.Update(keyboard,_previousKeyboard,player.Creative,gameTime.ElapsedGameTime.TotalSeconds);
        player.SetFlightEnabled(_creativeFlight.Flying);
        if (Pressed(keyboard,Keys.LeftAlt)) player.ToggleBootSprint();
        if(_creativeFlight.FlightChanged)_pendingJump=false;
        if(!PrepareWorldSimulation())return;
        camera.Look(lookDelta.X, lookDelta.Y);
        _session.Sounds.SetListener(camera.Position);
        Vector3 movement = Vector3.Zero;
        if (keyboard.IsKeyDown(Keys.W)) movement += camera.HorizontalForward;
        if (keyboard.IsKeyDown(Keys.S)) movement -= camera.HorizontalForward;
        if (keyboard.IsKeyDown(Keys.D)) movement += camera.Right;
        if (keyboard.IsKeyDown(Keys.A)) movement -= camera.Right;
        int oldSlot=_session.Inventory.SelectedSlot;
        _hotbarScroll.Apply(_session.Inventory, (long)mouse.ScrollWheelValue - _previousMouse.ScrollWheelValue);
        for (int i = 0; i < Inventory.HotbarSlots; i++)
            if (keyboard.IsKeyDown((Keys)((int)Keys.D1 + i)) || keyboard.IsKeyDown((Keys)((int)Keys.NumPad1 + i)))
                _session.Inventory.SelectedSlot = i;
        if(oldSlot!=_session.Inventory.SelectedSlot)
        {
            _session.Mining.Reset();_session.Bow.Cancel();
            if (IsMultiplayerClient) _client.SendInventoryAction(new(InventoryActionKind.SelectHotbar, Slot: (short)_session.Inventory.SelectedSlot));
        }
        if (Pressed(keyboard, Keys.F5)) camera.CycleMode();
        if (Pressed(keyboard, Keys.Q))
        {
            bool whole = keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift);
            if (IsMultiplayerClient)
            {
                if (!_session.Inventory.Selected.IsEmpty)
                {
                    _client.SendDropSelected((byte)_session.Inventory.SelectedSlot, whole);
                    _session.Mining.Reset(); _session.Bow.Cancel();
                    _session.Sounds.Local(SoundKind.Drop);
                }
            }
            else if (_session.DropSelected(whole))
            {
                _session.Mining.Reset(); _session.Bow.Cancel();
                _session.Sounds.Local(SoundKind.Drop);
            }
        }
        _selection = BlockRaycaster.Cast(world, camera.Position, camera.Forward);
        if(!_awaitMouseRelease && mouse.MiddleButton==ButtonState.Pressed && _previousMouse.MiddleButton==ButtonState.Released && player.Creative)
        {
            BlockHit? pickHit = BlockRaycaster.Cast(world, camera.Position, camera.Forward, includeFluids: false);
            if (IsMultiplayerClient)
            {
                if (pickHit is BlockHit ph) { _client.SendPickBlock(ph.Cell); _session.Mining.Reset(); _session.Bow.Cancel(); }
            }
            else if(ExplorationTools.Pick(_session,pickHit)){_session.Mining.Reset();_session.Bow.Cancel();}
            else {_notice="CANNOT PICK BLOCK: NO ITEM OR NO INVENTORY SPACE.";_noticeSeconds=3;}
        }
        bool held = mouse.LeftButton == ButtonState.Pressed;
        if (_awaitMouseRelease)
        {
            if (mouse.LeftButton == ButtonState.Released && mouse.RightButton == ButtonState.Released) _awaitMouseRelease = false;
            held = false;
        }
        if (!held || _session.Mining.Target != _selection?.Cell) _session.Mining.Reset();
        bool spaceHeld = keyboard.IsKeyDown(Keys.Space);
        bool repeatJump = spaceHeld && !_creativeFlight.FlightChanged;
        if(!_creativeFlight.FlightChanged)_pendingJump |= Pressed(keyboard, Keys.Space);
        uint? hostAimPeer = IsHosting ? FindAimedRemotePlayer() : null;
        if (hostAimPeer.HasValue) _selection = null;
        if(!AdvanceWorldSimulation(gameTime,movement,repeatJump,keyboard.IsKeyDown(Keys.LeftShift),spaceHeld,_creativeFlight.FastFlight,held && !hostAimPeer.HasValue))return;
        if (IsMultiplayerClient)
        {
            UpdateRemoteGameplayInteractions(keyboard, mouse, gameTime, held);
            return;
        }
        if (IsHosting)
        {
            _remoteAttackCooldown = Math.Max(0, _remoteAttackCooldown - (float)Math.Clamp(gameTime.ElapsedGameTime.TotalSeconds, 0, 0.1));
            uint? pvpPeer = FindAimedRemotePlayer();
            if (pvpPeer.HasValue) _selection = null;
            if (held && _remoteAttackCooldown <= 0 && pvpPeer.HasValue)
            {
                if (_host.HostAttackRemotePlayer(_session, pvpPeer.Value))
                {
                    _session.Swing.Trigger();
                    _session.Sounds.At(SoundKind.Swing, camera.Position);
                    _remoteAttackCooldown = CombatController.AttackCooldown;
                }
            }
        }
        string equipmentNotice=_session.TakeEquipmentNotice();
        if(equipmentNotice!=null){_notice=equipmentNotice;_noticeSeconds=3;}
        _selection = BlockRaycaster.Cast(world, camera.Position, camera.Forward);
        bool placeOnFunctional=(keyboard.IsKeyDown(Keys.LeftShift)||keyboard.IsKeyDown(Keys.RightShift))&&!_session.Inventory.Selected.IsEmpty;
        // Entity interaction takes priority; holding shears never falls through to placement/food.
        if (!_awaitMouseRelease && mouse.RightButton==ButtonState.Pressed && _previousMouse.RightButton==ButtonState.Released
            && _session.Inventory.Selected.Item==Items.MortarAndPestle)
        {
            bool opened=_session.TryOpenCrafting(2,CraftingStation.Mortar);
            SetState(GameState.Inventory);
            if (!opened) _inventoryScreen.CannotClose();
            return;
        }
        if(!_awaitMouseRelease && mouse.RightButton==ButtonState.Pressed && _previousMouse.RightButton==ButtonState.Released
            && !placeOnFunctional && _selection is BlockHit sign && WoodContent.IsSign(world.GetBlock(sign.Cell.X,sign.Cell.Y,sign.Cell.Z)))
        {_signEditor.Open(world,sign.Cell);SetState(GameState.SignEditing);return;}
        if(!_awaitMouseRelease && mouse.RightButton==ButtonState.Pressed && _previousMouse.RightButton==ButtonState.Released
            && _session.Inventory.Selected.Item==WildlifeContent.Nametag && string.IsNullOrEmpty(_session.Inventory.Selected.CustomName))
        {_nametagEditor.Open(_session.Inventory,_session.Inventory.SelectedSlot);SetState(GameState.NametagEditing);return;}
        if(!_awaitMouseRelease && mouse.RightButton==ButtonState.Pressed && _previousMouse.RightButton==ButtonState.Released && SurvivalInteractions.BeforeBlocks(_session))return;
        if(!_awaitMouseRelease && mouse.RightButton==ButtonState.Pressed && _previousMouse.RightButton==ButtonState.Released
            && _session.Inventory.Selected.Item==Items.Shears)
        {
            PassiveMob target=EntityRaycaster.Cast(world,_session.Mobs,camera.Position,camera.Forward);
            if(target?.Species==MobSpecies.Sheep){_session.Mobs.TryShear(target,_session.Inventory,_session.Items);return;}
        }
        if (!_awaitMouseRelease && mouse.RightButton == ButtonState.Pressed && _previousMouse.RightButton == ButtonState.Released
            && !placeOnFunctional && _selection is BlockHit tableHit && (world.GetBlock(tableHit.Cell.X, tableHit.Cell.Y, tableHit.Cell.Z) is BlockType.CraftingTable or BlockType.MetalworkingBench
                || BlockEntities.HasState(world.GetBlock(tableHit.Cell.X,tableHit.Cell.Y,tableHit.Cell.Z)) && !GlassProcessing.IsVase(world.GetBlock(tableHit.Cell.X,tableHit.Cell.Y,tableHit.Cell.Z))))
        {
            bool opened = world.GetBlock(tableHit.Cell.X,tableHit.Cell.Y,tableHit.Cell.Z) is BlockType.CraftingTable or BlockType.MetalworkingBench
                ?_session.TryOpenCraftingTable(tableHit):_session.TryOpenContainer(tableHit);
            SetState(GameState.Inventory);
            if (!opened) _inventoryScreen.CannotClose();
            return;
        }
        if (!_awaitMouseRelease)
        {
            if(mouse.RightButton==ButtonState.Pressed && _previousMouse.RightButton==ButtonState.Released && SurvivalInteractions.Use(_session,_selection,placeOnFunctional))
            {
                ShowSleepNotice();
                if(_session.Sleep.IsSleeping)SetState(GameState.Sleeping);
                return;
            }
            _session.Bow.Update(_session.Inventory,_session.Projectiles,camera.Position,camera.Forward,mouse.RightButton==ButtonState.Pressed,(float)gameTime.ElapsedGameTime.TotalSeconds,player.Creative,player);
            ItemUse.TryConsume(player, _session.Inventory, mouse.RightButton == ButtonState.Pressed,
                _previousMouse.RightButton == ButtonState.Pressed);
            if(player.IsDead){EnterDeath();return;}
        }
        if (_selection is BlockHit hit)
        {
            if (!_awaitMouseRelease && !held && mouse.RightButton == ButtonState.Pressed
                && _previousMouse.RightButton == ButtonState.Released && hit.HasPlacementFace)
            {
                Point3 placedCell=BlockPlacement.PlacementCell(world,hit);
                if(BlockPlacement.TryPlace(world, _session.Inventory, hit, player.Bounds,player.Creative,camera.Yaw))
                {
                    _session.Swing.Trigger();
                    if(WoodContent.IsSign(world.GetBlock(placedCell.X,placedCell.Y,placedCell.Z)))
                    {_signEditor.Open(world,placedCell);SetState(GameState.SignEditing);return;}
                }
            }
            _selection = BlockRaycaster.Cast(world, camera.Position, camera.Forward);
        }
        if ((IsHosting && FindAimedRemotePlayer().HasValue) || EntityRaycaster.Cast(world, _session.Mobs, camera.Position, camera.Forward,hostiles:_session.Hostiles) != null || _session.Boats.Raycast(camera.Position, camera.Forward) != null) _selection = null;
    }

    private bool PrepareWorldSimulation()
    {
        if(!_session.World.IsInfinite)return true;
        bool ready=_session.AdvanceStreaming(out bool reframed, _host);
        if(reframed){_playerAudio.Reset();_audio.StopAll();}
        if(!ready){_notice=_session.StreamingNotice;_noticeSeconds=1;}
        return ready;
    }

    internal void StopHosting()
    {
        _host?.Dispose();
        _host = null;
        RefreshMenuWorldStatus();
    }

    private bool UpdateInterfaceWorld(GameTime gameTime)
    {
        if(!PrepareWorldSimulation())return true;
        _pendingJump=false;
        _session.Sounds.SetListener(_session.Camera.Position);
        return AdvanceWorldSimulation(gameTime,Vector3.Zero,false,false,false,false,false);
    }

    // Identical fixed-step world/physics updates for gameplay and live interfaces.
    // Interfaces supply neutral controls; their mouse/keyboard events stay in UI.
    private bool AdvanceWorldSimulation(GameTime gameTime,Vector3 movement,bool jump,bool crouch,bool swimUp,bool fastFlight,bool held)
    {
        GameState simulatedState=State;
        var world=_session.World;var player=_session.Player;var camera=_session.Camera;
        int steps = _simulationClock.Advance(gameTime.ElapsedGameTime.TotalSeconds);
        int fluidBudget = FluidSimulation.MaximumUpdatesPerFrame;
        for (int i = 0; i < steps; i++)
        {
            const float dt = (float)SimulationClock.StepSeconds;
            _session.Swing.Update(dt,held);
            world.Time.Advance(dt);
            world.Weather.Update(dt,player.Position);
            world.Particles.Update(world,dt);
            world.Fire.Update(dt);
            world.Fire.UpdatePresentation(camera.Position,dt);
            if (_session.Boats.RidingBoat != null && !IsMultiplayerClient)
            {
                _session.Boats.Update(dt, player, movement, crouch, _session.Items, player.Creative,
                    IsHosting && _host.PlayerCount > 0 ? _host.GetRemoteBoatInput : null);
            }
            else if (IsMultiplayerClient && _session.Boats.RidingBoat != null)
            {
                _session.Boats.TickRemoteInterpolation(dt, player);
                player.TickInvulnerability(dt);
            }
            else
            {
                player.Update(world, movement, _pendingJump || jump, dt, crouch, swimUp, fastFlight);
                if (!IsMultiplayerClient)
                    _session.Boats.Update(dt, player, Vector3.Zero, false, _session.Items, player.Creative,
                        IsHosting && _host.PlayerCount > 0 ? _host.GetRemoteBoatInput : null);
            }
            _session.Bobbing.Update(player,_settings.ViewBobbing,dt,world);
            _session.Hand.Update(_session.Inventory,camera,dt);
            _session.PlayerVisual.Update(player,camera,dt);
            _playerAudio.Update(player,world,dt);
            _pendingJump = false;
            camera.Position = player.EyePosition;
            if (player.IsDead) { EnterDeath(); return false; }
            _selection = BlockRaycaster.Cast(world, camera.Position, camera.Forward);
            if (IsMultiplayerClient)
            {
                _session.Items.TickRemoteVisuals(dt);
                _session.Mobs.TickRemoteInterpolation(dt);
                _session.Hostiles.TickRemoteInterpolation(dt);
                if (_session.Boats.RidingBoat == null) _session.Boats.TickRemoteInterpolation(dt, player);
                _session.Tnt.TickRemoteInterpolation(dt);
                continue;
            }
            world.Fluids.Update(dt,Math.Min(64,fluidBudget));
            fluidBudget-=world.Fluids.LastProcessedCount;
            world.LavaFlow.Update(dt,Math.Min(32,fluidBudget));
            fluidBudget-=world.LavaFlow.LastProcessedCount;
            world.Farming.Update(dt);
            world.Gravity.Update(dt);
            world.Containers.Update(dt);
            world.Electricity.Update(dt);
            world.Vegetation.Update(dt,_session.Items);
            world.Grass.Update(dt,player.Position);
            world.Weather.TickFreezeMelt(dt,player.Position);
            if (player.GoatHornCooldown > 0f) player.GoatHornCooldown = Math.Max(0f, player.GoatHornCooldown - dt);
            if (IsHosting && _host.PlayerCount > 0)
            {
                _host.FillRemotePlayers(_hostRemotePlayers);
                _host.FillRemotePassivePlayers(_hostRemotePassivePlayers);
                _session.Mobs.Update(dt, player.Position, player.Bounds, _session.Items, _session.Inventory.Selected.Item, _hostRemotePassivePlayers, _wildlifeHitPlayer, player.Crouching, player.BootSprintActive, player.Creative, _hostRemotePlayers);
                _session.Combat.Update(world, _session.Mobs, _session.Items, _session.Mining,
                    camera.Position, camera.Forward, _selection, held, dt, _session.Inventory, _session.Hostiles, player.Creative, _session.Boats, player);
                _session.Hostiles.Update(dt, player, _session.Projectiles, _session.Mobs, _hostRemotePlayers);
                _session.Projectiles.Update(dt, _session.Mobs, _session.Items, id => { _session.ProjectileWear(id); _host.WearRemoteEquipment(id); }, _session.Hostiles, player, _hostRemotePlayers,
                    pvpEnabled: _host.PvpEnabled, onPlayerHit: (victim, kind) => _host.NotifyProjectileHitPlayer(_session, victim, kind));
                _session.Tnt.Update(dt, _session.Items, player, _hostRemotePlayers, _session.Mobs, _session.Hostiles, _session.Boats,
                    victim => _host.NotifyProjectileHitPlayer(_session, victim, ProjectileKind.Arrow));
            }
            else
            {
                _session.Mobs.Update(dt, player.Position, player.Bounds, _session.Items,_session.Inventory.Selected.Item, null, _wildlifeHitPlayer, player.Crouching, player.BootSprintActive, player.Creative);
                _session.Combat.Update(world, _session.Mobs, _session.Items, _session.Mining,
                    camera.Position, camera.Forward, _selection, held, dt,_session.Inventory,_session.Hostiles,player.Creative,_session.Boats,player);
                _session.Hostiles.Update(dt,player,_session.Projectiles,_session.Mobs);
                _session.Projectiles.Update(dt,_session.Mobs,_session.Items,_session.ProjectileWear,_session.Hostiles,player);
                _session.Tnt.Update(dt,_session.Items,player,null,_session.Mobs,_session.Hostiles,_session.Boats);
            }
            if (!IsMultiplayerClient)
                player.ResolveMobCollisions(world, _session.Mobs, _session.Hostiles, dt);
            _session.Items.Update(player, _session.Inventory, dt);
            _session.Hazards.Update(_session,dt);
            if(player.IsDead){EnterDeath();return false;}
        }
        _fallingInterpolation = _simulationClock.Fraction;
        if (IsMultiplayerClient) return State == simulatedState;
        _autosaveElapsed+=gameTime.ElapsedGameTime.TotalSeconds;
        if(_autosaveElapsed>=AutosaveInterval)
        {
            // Saving returns interface-owned stacks. Defer it while the player is
            // arranging a recipe or holding a stack, so autosave cannot clear UI.
            bool ready=_session.InventoryInteraction.Cursor.IsEmpty;
            for(int i=0;i<_session.Crafting.SlotCount&&ready;i++)ready=_session.Crafting[i].IsEmpty;
            if(ready)SaveCurrentWorld();
        }
        return State==simulatedState;
    }

    private void HandleMenuAction(MenuAction action)
    {
        if(action!=MenuAction.None)_uiSounds.Local(SoundKind.Click);
        try
        {
            switch (action)
            {
                case MenuAction.LeaveBed when State==GameState.Sleeping:
                    if (IsMultiplayerClient) _client.SendBedSleep(false, default);
                    SetState(GameState.Playing);
                    break;
                case MenuAction.NewWorld:
                    SetState(GameState.WorldCreation);
                    break;
                case MenuAction.SelectWorld:
                    RefreshWorlds();
                    break;
                case MenuAction.OpenMultiplayer:
                    SetState(GameState.Multiplayer);
                    break;
                case MenuAction.RefreshLan:
                    _lanScanner?.TriggerScan();
                    _menu.Message("SCANNING LOCAL NETWORK...", seconds: 2);
                    break;
                case MenuAction.ConnectDirect:
                    BeginClientConnect(_menu.ServerAddressText);
                    break;
                case MenuAction.ConnectLan:
                    if (_menu.SelectedLanGame is LanGameEntry lanEntry)
                        BeginClientConnect(lanEntry.Endpoint.ToString());
                    break;
                case MenuAction.OpenHostMultiplayer when State == GameState.Paused && _session?.World.IsInfinite == true && !IsMultiplayerClient:
                    SetState(GameState.HostMultiplayer);
                    break;
                case MenuAction.ToggleHosting when State == GameState.HostMultiplayer:
                    ToggleHostingFromMenu();
                    break;
                case MenuAction.Disconnect when IsMultiplayerClient:
                    DisconnectFromServer("DISCONNECTED FROM SERVER.");
                    break;
                case MenuAction.CreateWorld:
                    string name = WorldSerializer.ValidateName(_menu.NameText);
                    int seed;
                    if (string.IsNullOrWhiteSpace(_menu.SeedText)) seed = Random.Shared.Next();
                    else if (!int.TryParse(_menu.SeedText, NumberStyles.Integer, CultureInfo.InvariantCulture, out seed))
                        throw new ArgumentException("Seed must be a signed 32-bit integer, or blank for a random seed.");
                    if (_creation != null || _created.HasValue) break;
                    WorldSize selectedSize = _menu.SelectedSize;
                    bool allowCheats = _menu.SelectedCheats;
                    Difficulty difficulty = _menu.SelectedDifficulty;
                    GameMode mode = _menu.SelectedMode;
                    SeasonsMode seasons = _menu.SelectedSeasons;
                    _creationProgress = "ALLOCATING WORLD";
                    _creation = Task.Run(() =>
                    {
                        if(selectedSize==WorldSize.Infinite)return _saves.CreateInfinite(seed,name,allowCheats,difficulty,mode,seasons);
                        var world = World.CreateNew(seed, selectedSize, text => _creationProgress = text,seasons);
                        world.AllowCheats = allowCheats; world.SavedDifficulty = difficulty; world.SavedGameMode = mode;
                        _creationProgress = "POPULATING PASSIVE MOBS";
                        var camera = new Camera();
                        var population = new PassiveMobPopulation(world, PassiveMobPopulation.Generate(world));
                        var save = new WorldSave(world, name, world.Spawn, camera.Yaw, camera.Pitch, Inventory.CreateNewWorld(),
                            Pigs: population.CapturePigs(), Mobs: population.CaptureOthers(), Population: population.CapturePopulation());
                        _creationProgress = "SAVING INITIAL WORLD";
                        return (_saves.Create(save), save);
                    });
                    break;
                case MenuAction.LoadWorld:
                    WorldEntry entry = _menu.SelectedWorld;
                    if (entry != null)
                    {
                        _creationProgress = "LOADING WORLD";
                        _creation = Task.Run(() => (entry.Id, _saves.Load(entry.Id)));
                    }
                    break;
                case MenuAction.RenameWorld:
                case MenuAction.DeleteWorld:
                    if (_menu.SelectedWorld is WorldEntry selected)
                    {
                        _menu.BeginManage(selected);
                        SetState(action == MenuAction.RenameWorld ? GameState.WorldRename : GameState.WorldDeleteConfirmation);
                    }
                    break;
                case MenuAction.ConfirmRename when State == GameState.WorldRename:
                    string renamedId = _menu.ManagedWorld.Id;
                    _saves.Rename(renamedId, _menu.NameText);
                    RefreshWorlds(renamedId);
                    _menu.Message("WORLD RENAMED.");
                    break;
                case MenuAction.ConfirmDelete when State == GameState.WorldDeleteConfirmation:
                    _saves.Delete(_menu.ManagedWorld.Id);
                    RefreshWorlds();
                    _menu.Message("WORLD DELETED PERMANENTLY.");
                    break;
                case MenuAction.OpenSavesFolder:
                    _saves.OpenSavesFolder();
                    break;
                case MenuAction.OpenSettings when State is GameState.MainMenu or GameState.Paused:
                    _settingsReturnState = State;
                    SetState(GameState.Settings);
                    break;
                case MenuAction.OpenVideoSettings when State == GameState.Settings:
                    SetState(GameState.VideoSettings);
                    break;
                case MenuAction.OpenShaderSettings when State == GameState.VideoSettings:
                    SetState(GameState.ShaderSettings);
                    break;
                case MenuAction.OpenSoundSettings when State == GameState.Settings:
                    SetState(GameState.SoundSettings);
                    break;
                case MenuAction.OpenGameplaySettings when State == GameState.Settings:
                    SetState(GameState.GameplaySettings);
                    break;
                case MenuAction.SettingsChanged:
                    ApplyPresentationSettings();
                    _session?.ApplySettings(_settings);
                    if (_client != null) _client.ChunkRadius = Math.Clamp(_settings.RenderDistance, 4, 8);
                    _settingsDirty = true;
                    _settingsSaveDelay = 0.5;
                    break;
                case MenuAction.OpenControls when State == GameState.Settings:
                    SetState(GameState.Controls);
                    break;
                case MenuAction.OpenAbout when State == GameState.Settings:
                    SetState(GameState.About);
                    break;
                case MenuAction.Back:
                    if (State == GameState.ShaderSettings)
                    {
                        bool savedShader = SaveSettings();
                        SetState(GameState.VideoSettings);
                        if (!savedShader) _menu.Message("SETTINGS NOT SAVED. CHANGES STILL APPLY THIS SESSION.", true);
                    }
                    else if (State is GameState.VideoSettings or GameState.SoundSettings or GameState.GameplaySettings or GameState.Controls or GameState.About)
                    {
                        bool savedSub = SaveSettings();
                        SetState(GameState.Settings);
                        if (!savedSub) _menu.Message("SETTINGS NOT SAVED. CHANGES STILL APPLY THIS SESSION.", true);
                    }
                    else if (State == GameState.Settings)
                    {
                        bool savedSettings = SaveSettings();
                        SetState(_settingsReturnState);
                        if (!savedSettings) _menu.Message("SETTINGS NOT SAVED. CHANGES STILL APPLY THIS SESSION.", true);
                    }
                    else if (State == GameState.HostMultiplayer) SetState(GameState.Paused);
                    else if (State == GameState.Multiplayer) { SaveSettings(); CancelPendingConnect(); SetState(GameState.MainMenu); }
                    else if (State == GameState.WorldCreation) RefreshWorlds();
                    else if (State is GameState.WorldRename or GameState.WorldDeleteConfirmation)
                        RefreshWorlds(_menu.ManagedWorld.Id);
                    else SetState(GameState.MainMenu);
                    break;
                case MenuAction.Resume:
                    SetState(_pauseReturnState);
                    break;
                case MenuAction.Respawn when State == GameState.Death:
                    if (IsMultiplayerClient)
                    {
                        _client.SendRespawn();
                        break;
                    }
                    _session.Respawn();
                    SetState(_session.InventoryInteraction.Cursor.IsEmpty ? GameState.Playing : GameState.Inventory);
                    if (_session.UndroppedDeathItems)
                    {
                        _notice = "SOME ITEMS COULD NOT DROP AND WERE RETAINED";
                        _noticeSeconds = 6;
                    }
                    break;
                case MenuAction.Save:
                    SaveCurrentWorld();
                    break;
                case MenuAction.SaveAndReturn:
                    if(_infiniteSave!=null&&!_saveFinal)_needsFinalCheckpoint=true;
                    _returnAfterSave=true;
                    if (SaveCurrentWorld())
                    {
                        ReturnAfterSave();
                    }
                    else if(_infiniteSave==null)_returnAfterSave=false;
                    break;
                case MenuAction.Exit:
                    Exit();
                    break;
            }
        }
        catch (Exception exception) when (IsStorageError(exception))
        {
            _menu.Message(exception.Message, true);
        }
    }

    private void RefreshWorlds(string selectedId = null)
    {
        SetState(GameState.WorldSelection);
        _menu.SetWorlds(Array.Empty<WorldEntry>());
        _menu.SetWorlds(_saves.ListWorlds(), selectedId);
    }

    private void BeginWorld(string id, WorldSave save)
    {
        _creativeFlight.Reset();
        _session?.CloseStreaming();
        if(_session!=null)_session.Sleep.Cancel(_session.Camera);
        _settings.GameMode = save.World.SavedGameMode ?? GameMode.Survival;
        _settings.Difficulty = save.World.SavedDifficulty;
        var session = new GameSession(id, save);
        session.ApplySettings(_settings);
        Biome startBiome = session.World.Climate.At((int)MathF.Floor(session.Player.Position.X), (int)MathF.Floor(session.Player.Position.Z));
        session.World.Time.InitializeSnowBiome(Climate.IsSnowWeatherBiome(startBiome, (int)MathF.Floor(session.Player.Position.Y), session.World.Seasons.Winter));
        var renderer = _preparingRenderer ?? new WorldRenderer(GraphicsDevice, _atlas, session.World);
        renderer.SmoothLighting=_settings.SmoothLighting;
        renderer.FancyGraphics=_settings.FancyGraphics;
        _preparingRenderer = null;
        _renderer?.Dispose();
        _renderer = renderer;
        _session = session;
        _audio?.StopAll();_playerAudio.Reset();
        _saves.SetActiveWorld(id);
        _hud.InvalidateDebug();
        _hud.ResetSelectionLabel();
        _selection = null;
        _notice = null;
        _commandBar.Reset();
        _autosaveElapsed = 0;
        session.Camera.Mode = CameraMode.FirstPerson;
        session.PlayerVisual.Reset(session.Player.Position, session.Camera.Yaw);
        SetState(GameState.Playing);
    }

    private void CompleteWorldCreation()
    {
        try
        {
            if (_creation != null)
            {
                _menu.Message(_creationProgress + " - PLEASE WAIT");
                if (!_creation.IsCompleted) return;
                var task = _creation; _creation = null;
                _created = task.GetAwaiter().GetResult();
                if (_created.Value.Save.World.IsInfinite) _created.Value.Save.World.ChunkLifecycle.AdoptOwner();
                _created.Value.Save.World.SetRenderDistance(_settings.RenderDistance);
                _preparingRenderer = new WorldRenderer(GraphicsDevice, _atlas, _created.Value.Save.World){SmoothLighting=_settings.SmoothLighting,FancyGraphics=_settings.FancyGraphics};
            }
            WorldSave preparing = _created.Value.Save;
            if(preparing.World.IsInfinite)
            {
                var w=preparing.World;w.ChunkLifecycle.AdoptOwner();var target=preparing.Health==0?w.InfiniteSpawn:preparing.ExactPosition??w.AbsolutePosition(preparing.PlayerPosition);
                var center=MDSM.Worlds.Streaming.ChunkAddress.At((long)Math.Floor(target.X),(long)Math.Floor(target.Z));w.UpdateStreaming(center);bool chunksReady=true;
                for(int z=-1;z<=1;z++)for(int x=-1;x<=1;x++){long bx=(center.X+x)*16,bz=(center.Z+z)*16;if(MDSM.Worlds.Streaming.Coordinates.Valid(bx,bz)&&MDSM.Worlds.Streaming.Coordinates.Valid(bx+15,bz+15))chunksReady&=w.IsLoaded(new(bx,0,bz));}
                if(w.ChunkLifecycle.Error!=null)throw new IOException("Could not load Infinite terrain.",w.ChunkLifecycle.Error);
                if(!chunksReady){_menu.Message("LOADING NEARBY INFINITE TERRAIN - PLEASE WAIT");return;}
            }
            var preparingCamera = new Camera { Position = (preparing.Health == 0 ? preparing.World.Spawn : preparing.PlayerPosition)
                + Vector3.Up * Player.StandingEyeHeight, FieldOfView = _settings.FieldOfView, ViewFarPlane = Camera.FarPlaneForRenderDistance(_settings.RenderDistance) };
            preparingCamera.RestoreOrientation(preparing.Yaw, preparing.Pitch);
            if (!_preparingRenderer.PrepareInitialMeshes(preparingCamera))
            {
                _menu.Message($"BUILDING NEARBY MESHES {_preparingRenderer.MeshedChunks}/{_preparingRenderer.ResidentChunks}");
                return;
            }
            var ready = _created.Value; _created = null; BeginWorld(ready.Id, ready.Save);
        }
        catch (Exception exception) when (IsStorageError(exception) || exception is OutOfMemoryException or InvalidOperationException)
        {
            _creation = null; _created = null; _preparingRenderer?.Dispose(); _preparingRenderer = null;
            _menu.Message("WORLD CREATION FAILED: " + exception.Message, true);
        }
    }

    private bool SaveCurrentWorld()
    {
        if (_session == null || IsMultiplayerClient) return true;
        if(_exitCheckpointReady)return true;
        if(_infiniteSave!=null)return false;
        if(State==GameState.Sleeping)SetState(GameState.Paused);
        if (_session.Player.IsDead) EnterDeath();
        if (!_session.TryReturnInterfaceItems())
        {
            if (_session.Player.IsDead) _menu.Message("ITEMS COULD NOT DROP. RESPAWN TO ORGANIZE RETAINED ITEMS BEFORE SAVING.", true);
            else { SetState(GameState.Inventory); _inventoryScreen.CannotClose(); }
            return false;
        }
        try
        {
            _host?.SaveAll();
            if(_session.World.IsInfinite)
            {
                _saveFinal=_returnAfterSave||_exitAfterSave;_infiniteSave=_saves.BeginInfiniteSave(_session.Id,_session.Capture());_autosaveElapsed=0;_notice="SAVING WORLD...";_noticeSeconds=3600;return false;
            }
            _saves.Save(_session.Id, _session.Capture());
            _autosaveElapsed = 0;
            _notice = "WORLD SAVED";
            _noticeSeconds = 3;
            _menu.Message("WORLD SAVED.",seconds:3);
            return true;
        }
        catch (Exception exception) when (IsStorageError(exception))
        {
            _autosaveElapsed = 0;
            if (_session.Player.IsDead) SetState(GameState.Death);
            else if (State == GameState.Inventory) SetState(GameState.Paused);
            else Pause();
            _menu.Message("WORLD NOT SAVED. " + exception.Message, true);
            return false;
        }
    }
    private void ReturnAfterSave()
    {
        StopHosting();
        _client?.Dispose(); _client = null;
        _session.CloseStreaming(checkpointIsCurrent:true);_renderer.Dispose();_renderer=null;_session=null;_saves.SetActiveWorld(null);_selection=null;
        _returnAfterSave=false;SetState(GameState.MainMenu);_menu.Message("WORLD SAVED.",seconds:3);
    }
    private void CompleteInfiniteSave()
    {
        if(_infiniteSave==null||!_infiniteSave.IsCompleted)return;
        var operation=_infiniteSave;_infiniteSave=null;bool success=false;
        try{operation.GetAwaiter().GetResult();success=true;}
        catch(Exception e)when(IsStorageError(e)){Pause();_returnAfterSave=_exitAfterSave=false;_notice="WORLD NOT SAVED";_noticeSeconds=3;_menu.Message("WORLD NOT SAVED. "+e.Message,true);}
        finally{_session.World.ChunkLifecycle.FinishCheckpoint(success);}
        if(!success)return;
        if(_needsFinalCheckpoint){_needsFinalCheckpoint=false;SaveCurrentWorld();return;}
        _autosaveElapsed=0;_notice="WORLD SAVED";_noticeSeconds=3;_menu.Message("WORLD SAVED.",seconds:3);
        if(_returnAfterSave)ReturnAfterSave();
        if(_exitAfterSave){_exitAfterSave=false;_exitCheckpointReady=true;Exit();}
    }

    private static bool IsStorageError(Exception exception) =>
        exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException
            or System.ComponentModel.Win32Exception or System.Security.SecurityException;

    private bool SaveSettings()
    {
        if (!_settingsDirty) return true;
        try { _settingsStore.Save(_settings); _settingsDirty = false; return true; }
        catch (Exception exception) when (IsStorageError(exception))
        {
            _settingsSaveDelay = double.PositiveInfinity; // Retry on Back/exit or another edit, not every frame.
            _menu.Message("SETTINGS NOT SAVED. " + exception.Message, true);
            return false;
        }
    }

    private void OnWildlifeHitPlayer(int damage, Vector3 source)
    {
        if (_session?.Player == null || _session.Player.IsDead || _session.Player.Creative) return;
        if (_session.Player.TakeDamage(damage, true))
        {
            Vector3 away = _session.Player.Position - source; away.Y = 0;
            if (away.LengthSquared() > 0.001f) { away.Normalize(); _session.Player.ApplyProjectileKnockback(_session.World, away, 0.55f, 3.8f); }
            _session.Sounds.Local(SoundKind.PlayerHurt);
        }
    }
    private void Pause()
    {
        if (State is GameState.Playing or GameState.Inventory or GameState.Sleeping or GameState.Command or GameState.SignEditing or GameState.NametagEditing)
        {
            _pauseReturnState=State==GameState.Inventory?GameState.Inventory:GameState.Playing;
            SetState(GameState.Paused);
        }
        else ReleaseMouse();
    }

    private void EnterDeath()
    {
        _session.Sleep.Cancel(_session.Camera);
        bool first = !IsMultiplayerClient && _session.HandleDeath();
        bool entering = State != GameState.Death;
        if (State != GameState.Death) SetState(GameState.Death);
        _selection = null;
        if ((first || entering) && _session.UndroppedDeathItems)
            _menu.Message("SOME ITEMS COULD NOT BE DROPPED AND WERE RETAINED. RESPAWN TO RECOVER THEM.", true);
    }

    private void SetState(GameState state)
    {
        _creativeFlight.CancelSpaceTap();
        bool leavingBed=State==GameState.Sleeping && state!=GameState.Sleeping;
        bool leavingCommand=State==GameState.Command && state!=GameState.Command;
        bool leavingSign=State==GameState.SignEditing && state!=GameState.SignEditing;
        bool leavingNametag=State==GameState.NametagEditing && state!=GameState.NametagEditing;
        if(leavingSign)_signEditor?.Close();
        if(leavingNametag)_nametagEditor?.Close();
        if(IsMultiplayerClient && leavingBed)_client?.SendBedSleep(false, default);
        if(IsMultiplayerClient && state!=GameState.Playing && _session?.Boats.RidingBoat!=null)
            _client?.SendBoatAction(new(BoatActionKind.Steer, _session.Boats.RidingBoat.NetworkId, (byte)_session.Inventory.SelectedSlot, 0, 0, 0, _session.Camera.Yaw, false));
        if(state!=GameState.Sleeping && _session!=null)_session.Sleep.Cancel(_session.Camera);
        _playerAudio.Reset();
        if(_session!=null && state!=State)
        {
            if(state==GameState.Inventory)_session.Sounds.Local(SoundKind.InventoryOpen);
            else if(State==GameState.Inventory)_session.Sounds.Local(SoundKind.InventoryClose);
        }
        _session?.Mining.Reset();
        _remoteMiningTarget = null;
        _remoteMiningElapsed = 0;
        _remoteMiningDuration = 0;
        _session?.Bow.Cancel();
        _session?.Bobbing.Reset();
        _session?.Swing.Reset();
        _session?.Hand.Reset();
        _simulationClock.Reset();
        _pendingJump = false;
        _hotbarScroll.Reset();
        if (state == GameState.Sleeping && _session != null) _session.Camera.Mode = CameraMode.FirstPerson;
        if (state is not (GameState.Playing or GameState.Sleeping) && _session != null)
        {
            _session.Player.StopCrouching();
            _session.Camera.Position = _session.Player.EyePosition;
        }
        State = state;
        RefreshMenuWorldStatus();
        if (state == GameState.Multiplayer) StartLanScanner();
        else StopLanScanner();
        if (_session == null) { _settings.GameMode = GameMode.Survival; _settings.Difficulty = Difficulty.Normal; }
        if (state == GameState.Playing)
        {
            MouseState mouse = Mouse.GetState();
            _awaitMouseRelease = leavingBed || leavingCommand || leavingSign || mouse.LeftButton == ButtonState.Pressed || mouse.RightButton == ButtonState.Pressed;
            if (IsActive && !_mouseLook.Captured)
            {
                _menuCursor = mouse.Position;
                try { _mouseLook.SetCaptured(true); }
                catch (InvalidOperationException exception)
                {
                    State = GameState.Paused;
                    IsMouseVisible = true;
                    _menu.Open(GameState.Paused);
                    _menu.Message(exception.Message, true);
                    return;
                }
            }
            IsMouseVisible = !IsActive;
        }
        else
        {
            ReleaseMouse();
            if (state == GameState.Inventory) _inventoryScreen.Open();
            else if (state is not (GameState.Command or GameState.SignEditing or GameState.NametagEditing)) _menu?.Open(state);
        }
    }

    private void ReleaseMouse()
    {
        if (_mouseLook?.Captured == true)
        {
            _mouseLook.SetCaptured(false);
            Mouse.SetPosition(Math.Clamp(_menuCursor.X, 0, Math.Max(0, GraphicsDevice.Viewport.Width - 1)),
                Math.Clamp(_menuCursor.Y, 0, Math.Max(0, GraphicsDevice.Viewport.Height - 1)));
        }
        IsMouseVisible = true;
    }

    private void ShowSleepNotice()
    {
        string notice=_session.Sleep.TakeNotice();
        if(notice!=null){_notice=notice;_noticeSeconds=3;}
    }

    private bool Pressed(KeyboardState keyboard, Keys key) => keyboard.IsKeyDown(key) && _previousKeyboard.IsKeyUp(key);
    private void RememberInput(KeyboardState keyboard, MouseState mouse)
    {
        _previousKeyboard = keyboard;
        _previousMouse = mouse;
    }

    protected override void OnExiting(object sender, ExitingEventArgs args)
    {
        if (IsMultiplayerClient)
        {
            DisconnectFromServer(null);
            SaveSettings();
            ReleaseMouse();
            base.OnExiting(sender, args);
            return;
        }
        if(_session?.World.IsInfinite==true&&!_exitCheckpointReady)
        {
            if(_infiniteSave!=null&&!_saveFinal)_needsFinalCheckpoint=true;
            _exitAfterSave=true;SaveCurrentWorld();args.Cancel=true;base.OnExiting(sender,args);return;
        }
        if (_creation != null || _created.HasValue)
        {
            args.Cancel = true; _menu.Message("WORLD CREATION IN PROGRESS. PLEASE WAIT."); return;
        }
        if (!SaveCurrentWorld() || !SaveSettings()) args.Cancel = true;
        if (!args.Cancel) ReleaseMouse();
        base.OnExiting(sender, args);
    }

    private void ApplyPresentationSettings()
    {
        if (_graphics.SynchronizeWithVerticalRetrace == _settings.VSync) return;
        _graphics.SynchronizeWithVerticalRetrace = _settings.VSync;
        _graphics.ApplyChanges();
    }

    protected override void EndDraw()
    {
        base.EndDraw();
        _framePacer.EndFrame();
        bool inGameplay = _creation != null || _created.HasValue
            || (_session != null && State is GameState.Playing or GameState.Inventory or GameState.Command or GameState.SignEditing or GameState.NametagEditing or GameState.Sleeping);
        _frameLimiter.Wait(_settings, inGameplay, IsActive, IsHosting || IsMultiplayerClient);
    }

    protected override void Draw(GameTime gameTime)
    {
        long start = Stopwatch.GetTimestamp(), allocations = GC.GetAllocatedBytesForCurrentThread();
        if (GraphicsDevice.Viewport.Width <= 0 || GraphicsDevice.Viewport.Height <= 0) return;
        if (_session != null)
        {
            _session.Camera.PresentationTransform=State==GameState.Playing&&_settings.ViewBobbing?_session.Bobbing.Transform(_simulationClock.Fraction):Matrix.Identity;
            _session.Camera.PresentationOffset=Camera.PrecisionOffset(_session.World.AbsolutePosition(_session.Camera.Position),_settings.LegacyVisualPrecision);
            _session.Camera.UpdateThirdPerson(_session.World);
            _renderer.Brightness=_settings.Brightness;
            _renderer.SmoothLighting=_settings.SmoothLighting;
            _renderer.FancyGraphics=_settings.FancyGraphics;
            _renderer.ShadowsEnabled=_settings.SunShadows;
            _renderer.EnhancedWater=_settings.EnhancedWater;
            _renderer.RainAtmosphere=_settings.RainAtmosphere;
            bool hdrBloom=_settings.PostProcessing && _postProcess.SupportsHdr;
            _renderer.EmissiveBoost=hdrBloom?0.85f:0f;
            _renderer.PsxVertexSnap=PostProcessPipeline.PsxVertexSnap(_settings.PsxFilter);
            PlayerVisualState? localPlayerVisual = null;
            if (_session.Camera.IsThirdPerson && !_session.Player.IsDead)
            {
                float visAlpha = _simulationClock.Fraction;
                localPlayerVisual = new PlayerVisualState(
                    Position: _session.Player.Position,
                    BodyYaw: _session.PlayerVisual.BodyYaw,
                    HeadYaw: _session.Camera.Yaw,
                    HeadPitch: _session.Camera.Pitch,
                    WalkPhase: _session.PlayerVisual.WalkPhase,
                    WalkBlend: _session.PlayerVisual.WalkBlend,
                    SprintBlend: _session.PlayerVisual.SprintBlend,
                    AnimTime: _session.PlayerVisual.AnimTime,
                    VerticalSpeed: _session.Player.Velocity.Y,
                    SwingProgress: _session.Swing.InterpolatedProgress(visAlpha),
                    Crouching: _session.Player.Crouching,
                    Grounded: _session.Player.Grounded,
                    Swimming: _session.Player.InWater || _session.Player.InLava,
                    Flying: _session.Player.Flying,
                    RidingBoat: _session.Player.InBoat,
                    Hurt: _session.Player.HurtSeconds > 0.01f,
                    ColorIndex: _settings.PlayerColor,
                    HeldItem: _session.Inventory.Selected.Item,
                    Helmet: _session.Inventory.Equipped((int)ArmorSlot.Helmet).Item,
                    Chestplate: _session.Inventory.Equipped((int)ArmorSlot.Chestplate).Item,
                    Leggings: _session.Inventory.Equipped((int)ArmorSlot.Leggings).Item,
                    Boots: _session.Inventory.Equipped((int)ArmorSlot.Boots).Item);
            }
            IReadOnlyList<RemotePlayerVisual> activeRemotes = ActiveRemotePlayers;
            long tShadow0 = Stopwatch.GetTimestamp();
            _renderer.RenderShadowMap(_session.Camera, _mobRenderer, _session.Mobs, _session.Hostiles, _remotePlayers, localPlayerVisual, activeRemotes);
            double shadowMs = Stopwatch.GetElapsedTime(tShadow0).TotalMilliseconds;
            long tPost0 = Stopwatch.GetTimestamp();
            bool usingPost=_postProcess.BeginScene(_settings);
            double postMs = Stopwatch.GetElapsedTime(tPost0).TotalMilliseconds;
            double terrainMs = 0, mobsMs = 0, waterMs = 0, particlesMs = 0;
            try
            {
                long tTerrain0 = Stopwatch.GetTimestamp();
                GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, WorldAtmosphere.Evaluate(_session.World.Time, _settings.RainAtmosphere).FogColorByte, 1f, 0);
                float progress = State == GameState.Playing ? (IsMultiplayerClient ? RemoteMiningProgress : _session.Mining.Progress) : 0;
                Point3? miningCell = State == GameState.Playing
                    ? (IsMultiplayerClient ? (_remoteMiningTarget == _selection?.Cell ? _remoteMiningTarget : null) : (_session.Mining.Target == _selection?.Cell ? _session.Mining.Target : null))
                    : null;
                _renderer.Draw(_session.Camera, State == GameState.Playing && _presentation.HudVisible ? _selection : null, _session.Items, progress, _fallingInterpolation, miningCell);
                terrainMs = Stopwatch.GetElapsedTime(tTerrain0).TotalMilliseconds;
                long tMobs0 = Stopwatch.GetTimestamp();
                _mobRenderer.Draw(_session.Camera, _session.Mobs,_session.Hostiles,_session.World,_settings.Brightness,
                    _session.Player.Position+new Vector3(0,1.28f,0)+_session.Camera.Right*.22f,_settings.RainAtmosphere);
                if (localPlayerVisual.HasValue)
                    _remotePlayers.DrawLocalPlayer(_session.Camera, localPlayerVisual.Value, _session.World, _settings.Brightness, _settings.RainAtmosphere);
                if (activeRemotes is { Count: > 0 } remotes)
                    _remotePlayers.Draw(_session.Camera, remotes, _session.World, _settings.Brightness, GraphicsDevice.Viewport, _presentation.HudVisible, _settings.RainAtmosphere);
                _projectileRenderer.Draw(_session.Camera,_session.Projectiles,_session.World,_settings.Brightness,_settings.RainAtmosphere);
                _boatRenderer.Draw(_session.Camera,_session.Boats,_session.World,_settings.Brightness,_settings.RainAtmosphere);
                _tntRenderer.Draw(_session.Camera,_session.Tnt,_session.World,_settings.Brightness,_settings.RainAtmosphere);
                mobsMs = Stopwatch.GetElapsedTime(tMobs0).TotalMilliseconds;
                _renderer.DrawWater(_session.Camera);
                waterMs = _renderer.LastWaterMilliseconds;
                particlesMs = _renderer.LastParticlesMilliseconds;
                int birdCount = 0;
                var passiveEntities = _session.Mobs.Entities;
                for (int i = 0; i < passiveEntities.Count; i++)
                    if (MobDefinitions.IsFlyingBird(passiveEntities[i].Species)) birdCount++;
                _diagnostics.Mobs = passiveEntities.Count+_session.Hostiles.Entities.Count;
                _diagnostics.PassiveMobs = passiveEntities.Count;
                _diagnostics.BirdMobs = birdCount;
                _diagnostics.HostileMobs = _session.Hostiles.Entities.Count;
                _diagnostics.MobsDrawn = _mobRenderer.LastDrawnMobs;
                _diagnostics.MobDrawCalls = _mobRenderer.LastDrawCalls;
                _diagnostics.ChunksDrawn = _renderer.VisibleChunks;
                _diagnostics.Items = _session.Items.Entities.Count;
                _diagnostics.FallingBlocks = _session.World.Gravity.Active.Count;
                _diagnostics.DynamicBufferBytes = _renderer.DynamicBufferBytes + _mobRenderer.BufferBytes;
                float bowPower = IsMultiplayerClient ? _remoteBowDraw : _session.Bow.Power;
                if (_presentation.HudVisible && State==GameState.Playing && !_session.Camera.IsThirdPerson)
                {
                    float alpha = _simulationClock.Fraction;
                    _firstPerson.Draw(State, _session.Inventory,
                        BlockLighting.Visibility(_session.World.Lighting.ForRendering(_session.Camera.Position),_settings.Brightness),
                        walkingBob: _session.Camera.PresentationTransform,
                        equip: _session.Hand.EquipTransform(alpha),
                        bowPower: bowPower,
                        animationTime: (float)gameTime.TotalGameTime.TotalSeconds,
                        swingProgress: _session.Swing.InterpolatedProgress(alpha),
                        lookSway: _session.Hand.LookSway(_session.Camera, alpha),
                        selectionOverride: _session.Hand.DisplayedSelection(State, _session.Inventory));
                }
                long tUw0 = Stopwatch.GetTimestamp();
                _renderer.DrawUnderwater(_session.Camera);
                waterMs += Stopwatch.GetElapsedTime(tUw0).TotalMilliseconds;
            }
            finally
            {
                if (usingPost)
                {
                    long tPost1 = Stopwatch.GetTimestamp();
                    _postProcess.EndSceneAndResolve();
                    postMs += Stopwatch.GetElapsedTime(tPost1).TotalMilliseconds;
                }
            }
            _diagnostics.RecordDrawBreakdown(shadowMs, terrainMs, waterMs, mobsMs, particlesMs, postMs, _lastUiMilliseconds,
                _renderer.Shadows.RenderedLastFrame, Stopwatch.GetTimestamp());
            long tUi0 = Stopwatch.GetTimestamp();
            float hudProgress = State == GameState.Playing ? (IsMultiplayerClient ? RemoteMiningProgress : _session.Mining.Progress) : 0;
            float hudBowPower = IsMultiplayerClient ? _remoteBowDraw : _session.Bow.Power;
            _hud.Draw(GraphicsDevice.Viewport, _session.Inventory, State == GameState.Playing, _presentation.DebugEnabled,
                _session.Player.Position, _session.World, gameTime, State == GameState.Playing ? _notice : null, hudProgress,
                _session.Player.Health, _presentation.HudVisible && State!=GameState.Sleeping, _renderer, _diagnostics, hudBowPower,
                _session.Player.Creative, _session.Player.Breath, _session.Player.AbsolutePosition, _session.Player.BootSprintActive,
                MultiplayerDebugLine(), _showPlayerList ? BuildPlayerListOverlay() : null,
                (IsHosting || IsMultiplayerClient) && State is GameState.Playing or GameState.Command ? BuildChatOverlay() : null);
            if (State == GameState.Inventory)
                _inventoryScreen.Draw(_session, Mouse.GetState(), GraphicsDevice.Viewport,
                    IsMultiplayerClient && _session.ActiveContainer != null ? _client.GetMachineStats(_session.ActiveContainer.Cell) : null);
            if (State is GameState.Paused or GameState.HostMultiplayer or GameState.Death || SettingsLayout.IsSettingsScreen(State))
                _menu.Draw(GraphicsDevice.Viewport, _session.Name);
            if(State==GameState.Sleeping)_menu.Draw(GraphicsDevice.Viewport,_session.Name,_session.Sleep.Fade);
            if(State==GameState.Command)_commandBar.Draw(GraphicsDevice.Viewport);
            if(State==GameState.SignEditing)_signEditor.Draw(GraphicsDevice.Viewport);
            if(State==GameState.NametagEditing)_nametagEditor.Draw(GraphicsDevice.Viewport);
            _lastUiMilliseconds = Stopwatch.GetElapsedTime(tUi0).TotalMilliseconds;
        }
        else
        {
            GraphicsDevice.Clear(new Color(32, 39, 48));
            _menu.Draw(GraphicsDevice.Viewport);
        }
        base.Draw(gameTime);
        if (_presentation.TakeScreenshotRequest())
        {
            try { _screenshots.Capture(GraphicsDevice); }
            catch (Exception exception) when (IsStorageError(exception) || exception is InvalidOperationException)
            {
                string message = "SCREENSHOT NOT SAVED. " + exception.Message;
                _menu.Message(message, true);
                _notice = message;
                _noticeSeconds = 8;
                Console.Error.WriteLine(message);
            }
        }
        _diagnostics.DrawCalls = (int)GraphicsDevice.Metrics.DrawCount;
        _diagnostics.Triangles = GraphicsDevice.Metrics.PrimitiveCount;
        _diagnostics.Draw(start, GC.GetAllocatedBytesForCurrentThread() - allocations);
    }

    protected override void UnloadContent()
    {
        StopLanScanner();
        StopHosting();
        _client?.Dispose();
        _client = null;
        _session?.CloseStreaming(checkpointIsCurrent:_exitCheckpointReady);
        ReleaseMouse();
        _mouseLook?.Dispose();
        _mouseLook = null;
        _renderer?.Dispose();
        _renderer = null;
        _saves.SetActiveWorld(null);
        _menu?.Dispose();
        _inventoryScreen?.Dispose();
        _commandBar?.Dispose();
        _signEditor?.Dispose();
        _nametagEditor?.Dispose();
        _hud?.Dispose();
        _firstPerson?.Dispose();
        _mobRenderer?.Dispose();
        _remotePlayers?.Dispose();
        _projectileRenderer?.Dispose();
        _boatRenderer?.Dispose();
        _tntRenderer?.Dispose();
        _framePacer.Dispose();
        _soundtrack?.Dispose();
        _audio?.Dispose();
        _postProcess?.Dispose();
        _postProcess = null;
        _atlas?.Dispose();
        // The game's ContentManager owns and disposes the shared terrain texture.
        base.UnloadContent();
    }
}
