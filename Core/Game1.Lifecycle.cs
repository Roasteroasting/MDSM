using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using MDSM.Audio;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.UI;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Core;

public partial class Game1
{
    private void HandleMenuAction(MenuAction action)
    {
        if (action != MenuAction.None) _uiSounds.Local(SoundKind.Click);
        try
        {
            switch (action)
            {
                case MenuAction.LeaveBed when State == GameState.Sleeping:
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
                        if (selectedSize == WorldSize.Infinite) return _saves.CreateInfinite(seed, name, allowCheats, difficulty, mode, seasons);
                        var world = World.CreateNew(seed, selectedSize, text => _creationProgress = text, seasons);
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
                    if (_infiniteSave != null && !_saveFinal) _needsFinalCheckpoint = true;
                    _returnAfterSave = true;
                    if (SaveCurrentWorld())
                        ReturnAfterSave();
                    else if (_infiniteSave == null) _returnAfterSave = false;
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
        if (_session != null) _session.Sleep.Cancel(_session.Camera);
        _settings.GameMode = save.World.SavedGameMode ?? GameMode.Survival;
        _settings.Difficulty = save.World.SavedDifficulty;
        var session = new GameSession(id, save);
        session.ApplySettings(_settings);
        Biome startBiome = session.World.Climate.At((int)MathF.Floor(session.Player.Position.X), (int)MathF.Floor(session.Player.Position.Z));
        session.World.Time.InitializeSnowBiome(Climate.IsSnowWeatherBiome(startBiome, (int)MathF.Floor(session.Player.Position.Y), session.World.Seasons.Winter));
        var renderer = _preparingRenderer ?? new WorldRenderer(GraphicsDevice, _atlas, session.World);
        renderer.SmoothLighting = _settings.SmoothLighting;
        renderer.FancyGraphics = _settings.FancyGraphics;
        _preparingRenderer = null;
        _renderer?.Dispose();
        _renderer = renderer;
        _session = session;
        _saves.SetActiveWorld(id);
        ResetSessionTransientState();
        _notice = null;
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
                _preparingRenderer = new WorldRenderer(GraphicsDevice, _atlas, _created.Value.Save.World) { SmoothLighting = _settings.SmoothLighting, FancyGraphics = _settings.FancyGraphics };
            }
            WorldSave preparing = _created.Value.Save;
            if (preparing.World.IsInfinite)
            {
                var w = preparing.World;
                w.ChunkLifecycle.AdoptOwner();
                var target = preparing.Health == 0 ? w.InfiniteSpawn : preparing.ExactPosition ?? w.AbsolutePosition(preparing.PlayerPosition);
                var center = ChunkAddress.At((long)Math.Floor(target.X), (long)Math.Floor(target.Z));
                w.UpdateStreaming(center);
                bool chunksReady = true;
                for (int z = -1; z <= 1; z++) for (int x = -1; x <= 1; x++)
                {
                    long bx = (center.X + x) * 16, bz = (center.Z + z) * 16;
                    if (Coordinates.Valid(bx, bz) && Coordinates.Valid(bx + 15, bz + 15))
                        chunksReady &= w.IsLoaded(new(bx, 0, bz));
                }
                if (w.ChunkLifecycle.Error != null) throw new IOException("Could not load Infinite terrain.", w.ChunkLifecycle.Error);
                if (!chunksReady) { _menu.Message("LOADING NEARBY INFINITE TERRAIN - PLEASE WAIT"); return; }
            }
            var preparingCamera = new Camera
            {
                Position = (preparing.Health == 0 ? preparing.World.Spawn : preparing.PlayerPosition) + Vector3.Up * Player.StandingEyeHeight,
                FieldOfView = _settings.FieldOfView,
                ViewFarPlane = Camera.FarPlaneForRenderDistance(_settings.RenderDistance)
            };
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
            if (_created?.Save.World.ChunkLifecycle is { } lifecycle)
            {
                try { lifecycle.CloseAsync(false).AsTask().GetAwaiter().GetResult(); }
                catch (Exception) { }
            }
            _creation = null; _created = null; _preparingRenderer?.Dispose(); _preparingRenderer = null;
            _menu.Message("WORLD CREATION FAILED: " + exception.Message, true);
        }
    }

    private bool SaveCurrentWorld()
    {
        if (_session == null || IsMultiplayerClient) return true;
        if (_exitCheckpointReady) return true;
        if (_infiniteSave != null) return false;
        if (State == GameState.Sleeping) SetState(GameState.Paused);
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
            if (_session.World.IsInfinite)
            {
                _saveFinal = _returnAfterSave || _exitAfterSave;
                _infiniteSave = _saves.BeginInfiniteSave(_session.Id, _session.Capture());
                _autosaveElapsed = 0; _notice = "SAVING WORLD..."; _noticeSeconds = 3600;
                return false;
            }
            _saves.Save(_session.Id, _session.Capture());
            _autosaveElapsed = 0;
            _notice = "WORLD SAVED";
            _noticeSeconds = 3;
            _menu.Message("WORLD SAVED.", seconds: 3);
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
        try { _session?.CloseStreaming(checkpointIsCurrent: true); }
        catch (Exception e) when (IsStorageError(e))
        {
            _notice = "WORLD CLOSE WARNING: " + e.Message;
            _noticeSeconds = 5;
        }
        _renderer?.Dispose(); _renderer = null;
        ResetSessionTransientState();
        _session = null;
        _saves.SetActiveWorld(null);
        _returnAfterSave = false;
        SetState(GameState.MainMenu);
        _menu.Message("WORLD SAVED.", seconds: 3);
    }

    private void CompleteInfiniteSave()
    {
        if (_infiniteSave == null || !_infiniteSave.IsCompleted) return;
        var operation = _infiniteSave; _infiniteSave = null; bool success = false;
        try { operation.GetAwaiter().GetResult(); success = true; }
        catch (Exception e) when (IsStorageError(e))
        {
            Pause(); _returnAfterSave = _exitAfterSave = false;
            _notice = "WORLD NOT SAVED"; _noticeSeconds = 3;
            _menu.Message("WORLD NOT SAVED. " + e.Message, true);
        }
        finally { _session.World.ChunkLifecycle.FinishCheckpoint(success); }
        if (!success) return;
        if (_needsFinalCheckpoint) { _needsFinalCheckpoint = false; SaveCurrentWorld(); return; }
        _autosaveElapsed = 0; _notice = "WORLD SAVED"; _noticeSeconds = 3; _menu.Message("WORLD SAVED.", seconds: 3);
        if (_returnAfterSave) ReturnAfterSave();
        if (_exitAfterSave) { _exitAfterSave = false; _exitCheckpointReady = true; Exit(); }
    }

    private bool SaveSettings()
    {
        if (!_settingsDirty) return true;
        try { _settingsStore.Save(_settings); _settingsDirty = false; return true; }
        catch (Exception exception) when (IsStorageError(exception))
        {
            _settingsSaveDelay = double.PositiveInfinity;
            _menu.Message("SETTINGS NOT SAVED. " + exception.Message, true);
            return false;
        }
    }

    private void Pause()
    {
        if (State is GameState.Playing or GameState.Inventory or GameState.Sleeping or GameState.Command or GameState.SignEditing or GameState.NametagEditing)
        {
            _pauseReturnState = State == GameState.Inventory ? GameState.Inventory : GameState.Playing;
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
        GameState previousState = State;
        bool leavingBed = previousState == GameState.Sleeping && state != GameState.Sleeping;
        bool leavingCommand = previousState == GameState.Command && state != GameState.Command;
        bool leavingSign = previousState == GameState.SignEditing && state != GameState.SignEditing;
        bool leavingNametag = previousState == GameState.NametagEditing && state != GameState.NametagEditing;
        if (leavingSign) _signEditor?.Close();
        if (leavingNametag) _nametagEditor?.Close();
        if (IsMultiplayerClient && leavingBed) _client?.SendBedSleep(false, default);
        if (IsMultiplayerClient && state != GameState.Playing && _session?.Boats.RidingBoat != null)
            _client?.SendBoatAction(new(BoatActionKind.Steer, _session.Boats.RidingBoat.NetworkId, (byte)_session.Inventory.SelectedSlot, 0, 0, 0, _session.Camera.Yaw, false));
        if (state != GameState.Sleeping && _session != null) _session.Sleep.Cancel(_session.Camera);
        _playerAudio.Reset();
        if (_session != null && state != previousState)
        {
            if (state == GameState.Inventory && previousState != GameState.Paused) _session.Sounds.Local(SoundKind.InventoryOpen);
            else if (previousState == GameState.Inventory && state != GameState.Paused) _session.Sounds.Local(SoundKind.InventoryClose);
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
            _awaitMouseRelease = leavingBed || leavingCommand || leavingSign || leavingNametag || mouse.LeftButton == ButtonState.Pressed || mouse.RightButton == ButtonState.Pressed;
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
            if (state == GameState.Inventory && previousState != GameState.Paused) _inventoryScreen.Open();
            else if (state is not (GameState.Inventory or GameState.Command or GameState.SignEditing or GameState.NametagEditing)) _menu?.Open(state);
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
        if (_session?.World.IsInfinite == true && !_exitCheckpointReady)
        {
            if (_infiniteSave != null && !_saveFinal) _needsFinalCheckpoint = true;
            _exitAfterSave = true;
            SaveCurrentWorld();
            args.Cancel = true;
            _exitCheckpointReady = false;
            base.OnExiting(sender, args);
            return;
        }
        if (_creation != null || _created.HasValue)
        {
            args.Cancel = true;
            _exitCheckpointReady = false;
            _menu.Message("WORLD CREATION IN PROGRESS. PLEASE WAIT.");
            return;
        }
        if (!SaveCurrentWorld() || !SaveSettings())
        {
            args.Cancel = true;
            _exitCheckpointReady = false;
        }
        if (!args.Cancel) ReleaseMouse();
        base.OnExiting(sender, args);
    }

    private void ApplyPresentationSettings()
    {
        if (_graphics.SynchronizeWithVerticalRetrace == _settings.VSync) return;
        _graphics.SynchronizeWithVerticalRetrace = _settings.VSync;
        _graphics.ApplyChanges();
    }

    protected override void UnloadContent()
    {
        StopLanScanner();
        StopHosting();
        _client?.Dispose();
        _client = null;
        _session?.CloseStreaming(checkpointIsCurrent: _exitCheckpointReady);
        try { ReleaseMouse(); } catch (Exception) { }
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
        base.UnloadContent();
    }
}
