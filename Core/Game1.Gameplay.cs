using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using MDSM.Audio;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Input;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.UI;
using MDSM.Worlds;

namespace MDSM.Core;

public partial class Game1
{
    private void ProcessInput(KeyboardState keyboard, MouseState mouse, bool back, GameTime gameTime, Point lookDelta)
    {
        CompleteInfiniteSave();
        if (_infiniteSave != null && (_returnAfterSave || _exitAfterSave)) { RememberInput(keyboard, mouse); return; }
        _menu.UpdateMessage(gameTime.ElapsedGameTime.TotalSeconds);
        if ((_noticeSeconds -= gameTime.ElapsedGameTime.TotalSeconds) <= 0) _notice = null;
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
            Exit();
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
                    if (!opened) _inventoryScreen.CannotClose();
                }
            }
            else
            {
                UpdateGameplay(keyboard, mouse, gameTime, lookDelta);
            }
        }
        else if (State == GameState.SignEditing)
        {
            if (UpdateInterfaceWorld(gameTime) && State == GameState.SignEditing)
                if (_signEditor.Update(keyboard, _previousKeyboard, mouse, _previousMouse, GraphicsDevice.Viewport)) SetState(GameState.Playing);
        }
        else if (State == GameState.NametagEditing)
        {
            if (UpdateInterfaceWorld(gameTime) && State == GameState.NametagEditing)
                if (_nametagEditor.Update(keyboard, _previousKeyboard, mouse, _previousMouse, GraphicsDevice.Viewport)) SetState(GameState.Playing);
        }
        else if (State == GameState.Command)
        {
            if (_session.PendingTeleport.HasValue)
            {
                bool ready = _session.AdvanceStreaming(out bool reframed);
                if (reframed) { _playerAudio.Reset(); _audio.StopAll(); }
                if (ready)
                {
                    _hud.InvalidateDebug(); var destination = _session.Player.AbsolutePosition;
                    _commandBar.Show(new(true, FormattableString.Invariant($"Teleported to {destination.X} {destination.Y} {destination.Z}.")));
                }
                else if (!_session.PendingTeleport.HasValue) _commandBar.Show(new(false, _session.StreamingNotice));
            }
            if (UpdateInterfaceWorld(gameTime) && State == GameState.Command)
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
                            SetState(GameState.Playing);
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
        else if (State == GameState.Sleeping)
        {
            if (IsHosting || IsMultiplayerClient) UpdateInterfaceWorld(gameTime);
            MenuAction sleepAction = Pressed(keyboard, Keys.E) ? MenuAction.LeaveBed : _menu.Update(keyboard, _previousKeyboard, mouse, _previousMouse, GraphicsDevice.Viewport);
            if (sleepAction == MenuAction.LeaveBed) HandleMenuAction(sleepAction);
            else if (IsMultiplayerClient)
                _session.Sleep.UpdateRemoteFade(gameTime.ElapsedGameTime.TotalSeconds);
            else
            {
                if (!IsHosting || _host.PlayerCount == 0 || _host.AllPlayersSleeping(_session))
                    _session.Sleep.Update(_session, gameTime.ElapsedGameTime.TotalSeconds);
                ShowSleepNotice();
                if (!_session.Sleep.IsSleeping) SetState(GameState.Playing);
            }
        }
        else if (State == GameState.Inventory)
        {
            if (UpdateInterfaceWorld(gameTime) && State == GameState.Inventory)
            {
                if ((!_inventoryScreen.SearchFocused && Pressed(keyboard, Keys.E)) || Pressed(keyboard, Keys.Escape))
                {
                    if (IsMultiplayerClient)
                    {
                        _client.SendInventoryAction(new(InventoryActionKind.CloseInterface));
                        _session.CloseInterface();
                        SetState(GameState.Playing);
                    }
                    else if (_session.TryReturnInterfaceItems()) { _session.CloseInterface(); SetState(GameState.Playing); }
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
        _creativeFlight.Update(keyboard, _previousKeyboard, player.Creative || player.Noclip, gameTime.ElapsedGameTime.TotalSeconds);
        player.SetFlightEnabled(_creativeFlight.Flying || player.Noclip);
        if (Pressed(keyboard, Keys.LeftAlt)) player.ToggleBootSprint();
        if (_creativeFlight.FlightChanged) _pendingJump = false;
        camera.Look(lookDelta.X, lookDelta.Y);
        if (!PrepareWorldSimulation()) return;
        _session.Sounds.SetListener(camera.Position);
        Vector3 movement = Vector3.Zero;
        if (keyboard.IsKeyDown(Keys.W)) movement += camera.HorizontalForward;
        if (keyboard.IsKeyDown(Keys.S)) movement -= camera.HorizontalForward;
        if (keyboard.IsKeyDown(Keys.D)) movement += camera.Right;
        if (keyboard.IsKeyDown(Keys.A)) movement -= camera.Right;
        int oldSlot = _session.Inventory.SelectedSlot;
        _hotbarScroll.Apply(_session.Inventory, (long)mouse.ScrollWheelValue - _previousMouse.ScrollWheelValue);
        for (int i = 0; i < Inventory.HotbarSlots; i++)
            if (Pressed(keyboard, (Keys)((int)Keys.D1 + i)) || Pressed(keyboard, (Keys)((int)Keys.NumPad1 + i)))
                _session.Inventory.SelectedSlot = i;
        if (oldSlot != _session.Inventory.SelectedSlot)
        {
            _session.Mining.Reset(); _session.Bow.Cancel();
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
        if (!_awaitMouseRelease && mouse.MiddleButton == ButtonState.Pressed && _previousMouse.MiddleButton == ButtonState.Released && player.Creative)
        {
            BlockHit? pickHit = BlockRaycaster.Cast(world, camera.Position, camera.Forward, includeFluids: false);
            if (IsMultiplayerClient)
            {
                if (pickHit is BlockHit ph) { _client.SendPickBlock(ph.Cell); _session.Mining.Reset(); _session.Bow.Cancel(); }
            }
            else if (ExplorationTools.Pick(_session, pickHit)) { _session.Mining.Reset(); _session.Bow.Cancel(); }
            else { _notice = "CANNOT PICK BLOCK: NO ITEM OR NO INVENTORY SPACE."; _noticeSeconds = 3; }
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
        if (!_creativeFlight.FlightChanged) _pendingJump |= Pressed(keyboard, Keys.Space);
        uint? hostAimPeer = IsHosting ? FindAimedRemotePlayer() : null;
        if (hostAimPeer.HasValue) _selection = null;
        if (!AdvanceWorldSimulation(gameTime, movement, repeatJump, keyboard.IsKeyDown(Keys.LeftShift), spaceHeld, _creativeFlight.FastFlight, held && !hostAimPeer.HasValue)) return;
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
                    _session.Sounds.At(CombatController.AttackSound(_session.Inventory.Selected.Item), camera.Position);
                    _remoteAttackCooldown = CombatController.CooldownFor(_session.Inventory.Selected.Item);
                }
            }
        }
        string equipmentNotice = _session.TakeEquipmentNotice();
        if (equipmentNotice != null) { _notice = equipmentNotice; _noticeSeconds = 3; }
        _selection = BlockRaycaster.Cast(world, camera.Position, camera.Forward);
        bool placeOnFunctional = (keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift)) && !_session.Inventory.Selected.IsEmpty;
        if (!_awaitMouseRelease && mouse.RightButton == ButtonState.Pressed && _previousMouse.RightButton == ButtonState.Released
            && _session.Inventory.Selected.Item == Items.MortarAndPestle)
        {
            bool opened = _session.TryOpenCrafting(2, CraftingStation.Mortar);
            SetState(GameState.Inventory);
            if (!opened) _inventoryScreen.CannotClose();
            return;
        }
        if (!_awaitMouseRelease && mouse.RightButton == ButtonState.Pressed && _previousMouse.RightButton == ButtonState.Released
            && !placeOnFunctional && _selection is BlockHit sign && WoodContent.IsSign(world.GetBlock(sign.Cell.X, sign.Cell.Y, sign.Cell.Z)))
        { _signEditor.Open(world, sign.Cell); SetState(GameState.SignEditing); return; }
        if (!_awaitMouseRelease && mouse.RightButton == ButtonState.Pressed && _previousMouse.RightButton == ButtonState.Released
            && _session.Inventory.Selected.Item == WildlifeContent.Nametag && string.IsNullOrEmpty(_session.Inventory.Selected.CustomName))
        { _nametagEditor.Open(_session.Inventory, _session.Inventory.SelectedSlot); SetState(GameState.NametagEditing); return; }
        if (!_awaitMouseRelease && mouse.RightButton == ButtonState.Pressed && _previousMouse.RightButton == ButtonState.Released && SurvivalInteractions.BeforeBlocks(_session)) return;
        if (!_awaitMouseRelease && mouse.RightButton == ButtonState.Pressed && _previousMouse.RightButton == ButtonState.Released
            && _session.Inventory.Selected.Item == Items.Shears)
        {
            PassiveMob target = EntityRaycaster.Cast(world, _session.Mobs, camera.Position, camera.Forward);
            if (target?.Species == MobSpecies.Sheep) { _session.Mobs.TryShear(target, _session.Inventory, _session.Items); return; }
        }
        if (!_awaitMouseRelease && mouse.RightButton == ButtonState.Pressed && _previousMouse.RightButton == ButtonState.Released
            && !placeOnFunctional && _selection is BlockHit tableHit && (world.GetBlock(tableHit.Cell.X, tableHit.Cell.Y, tableHit.Cell.Z) is BlockType.CraftingTable or BlockType.MetalworkingBench
                || (BlockEntities.HasState(world.GetBlock(tableHit.Cell.X, tableHit.Cell.Y, tableHit.Cell.Z)) && !GlassProcessing.IsVase(world.GetBlock(tableHit.Cell.X, tableHit.Cell.Y, tableHit.Cell.Z)))))
        {
            bool opened = world.GetBlock(tableHit.Cell.X, tableHit.Cell.Y, tableHit.Cell.Z) is BlockType.CraftingTable or BlockType.MetalworkingBench
                ? _session.TryOpenCraftingTable(tableHit) : _session.TryOpenContainer(tableHit);
            SetState(GameState.Inventory);
            if (!opened) _inventoryScreen.CannotClose();
            return;
        }
        if (!_awaitMouseRelease)
        {
            if (mouse.RightButton == ButtonState.Pressed && _previousMouse.RightButton == ButtonState.Released && SurvivalInteractions.Use(_session, _selection, placeOnFunctional))
            {
                ShowSleepNotice();
                if (_session.Sleep.IsSleeping) SetState(GameState.Sleeping);
                return;
            }
            _session.Bow.Update(_session.Inventory, _session.Projectiles, camera.Position, camera.Forward, mouse.RightButton == ButtonState.Pressed, (float)gameTime.ElapsedGameTime.TotalSeconds, player.Creative, player);
            ItemUse.TryConsume(player, _session.Inventory, mouse.RightButton == ButtonState.Pressed,
                _previousMouse.RightButton == ButtonState.Pressed);
            if (player.IsDead) { EnterDeath(); return; }
        }
        if (_selection is BlockHit hit)
        {
            bool rightPressed = mouse.RightButton == ButtonState.Pressed;
            bool rightEdge = rightPressed && _previousMouse.RightButton == ButtonState.Released;
            bool allowFastPlace = player.Creative && _session.GottaDigFast;
            if (!_awaitMouseRelease && !held && (rightEdge || (allowFastPlace && rightPressed)) && hit.HasPlacementFace)
            {
                Point3 placedCell = BlockPlacement.PlacementCell(world, hit);
                if (BlockPlacement.TryPlace(world, _session.Inventory, hit, player.Bounds, player.Creative, camera.Yaw))
                {
                    _session.Swing.Trigger();
                    if (rightEdge && WoodContent.IsSign(world.GetBlock(placedCell.X, placedCell.Y, placedCell.Z)))
                    { _signEditor.Open(world, placedCell); SetState(GameState.SignEditing); return; }
                }
            }
            _selection = BlockRaycaster.Cast(world, camera.Position, camera.Forward);
        }
        if ((IsHosting && FindAimedRemotePlayer().HasValue) || EntityRaycaster.Cast(world, _session.Mobs, camera.Position, camera.Forward, hostiles: _session.Hostiles) != null || _session.Boats.Raycast(camera.Position, camera.Forward) != null) _selection = null;
    }

    private bool PrepareWorldSimulation()
    {
        if (!_session.World.IsInfinite) return true;
        bool ready = _session.AdvanceStreaming(out bool reframed, _host);
        if (reframed) { _playerAudio.Reset(); _audio.StopAll(); }
        if (!ready) { _notice = _session.StreamingNotice; _noticeSeconds = 1; }
        else if (_session.ConsumeStreamingWarning(out string warning)) { _notice = warning; _noticeSeconds = 6; }
        return ready;
    }

    private bool UpdateInterfaceWorld(GameTime gameTime)
    {
        if (!PrepareWorldSimulation()) return true;
        _pendingJump = false;
        _session.Sounds.SetListener(_session.Camera.Position);
        return AdvanceWorldSimulation(gameTime, Vector3.Zero, false, false, false, false, false);
    }

    private bool AdvanceWorldSimulation(GameTime gameTime, Vector3 movement, bool jump, bool crouch, bool swimUp, bool fastFlight, bool held)
    {
        GameState simulatedState = State;
        var world = _session.World;
        var player = _session.Player;
        var camera = _session.Camera;
        double elapsed = gameTime.ElapsedGameTime.TotalSeconds;
        int steps = _simulationClock.Advance(elapsed);
        int fluidBudget = FluidSimulation.MaximumUpdatesPerFrame;
        for (int i = 0; i < steps; i++)
        {
            const float dt = (float)SimulationClock.StepSeconds;
            _session.Swing.Update(dt, held);
            world.Time.Advance(dt);
            world.Weather.Update(dt, player.Position);
            world.Particles.Update(world, dt);
            world.WaterSplashes.Update(dt);
            world.Fire.Update(dt);
            world.Fire.UpdatePresentation(camera.Position, dt);
            bool hasHostPeers = IsHosting && _host.PlayerCount > 0;
            if (_session.Boats.RidingBoat != null && !IsMultiplayerClient)
            {
                _session.Boats.Update(dt, player, movement, crouch, _session.Items, player.Creative, hasHostPeers ? _hostBoatInput : null);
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
                    _session.Boats.Update(dt, player, Vector3.Zero, false, _session.Items, player.Creative, hasHostPeers ? _hostBoatInput : null);
            }
            _session.Bobbing.Update(player, _settings.ViewBobbing, dt, world);
            _session.Hand.Update(_session.Inventory, camera, dt);
            _session.PlayerVisual.Update(player, camera, dt);
            _playerAudio.Update(player, world, dt);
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
            world.Fluids.Update(dt, Math.Min(64, fluidBudget));
            fluidBudget -= world.Fluids.LastProcessedCount;
            world.LavaFlow.Update(dt, Math.Min(32, fluidBudget));
            fluidBudget -= world.LavaFlow.LastProcessedCount;
            world.Farming.Update(dt);
            world.Gravity.Update(dt);
            world.Containers.Update(dt);
            world.Electricity.Update(dt);
            world.Vegetation.Update(dt, _session.Items);
            world.Grass.Update(dt, player.Position);
            world.Weather.TickFreezeMelt(dt, player.Position);
            if (player.GoatHornCooldown > 0f) player.GoatHornCooldown = Math.Max(0f, player.GoatHornCooldown - dt);
            if (hasHostPeers)
            {
                _host.FillRemotePlayers(_hostRemotePlayers);
                _host.FillRemotePassivePlayers(_hostRemotePassivePlayers);
                _session.Mobs.Update(dt, player.Position, player.Bounds, _session.Items, _session.Inventory.Selected.Item, _hostRemotePassivePlayers, null, player.Crouching, player.BootSprintActive, player.Creative, _hostRemotePlayers, _wildlifeHitTargetPlayer);
                _session.Combat.Update(world, _session.Mobs, _session.Items, _session.Mining,
                    camera.Position, camera.Forward, _selection, held, dt, _session.Inventory, _session.Hostiles, player.Creative, _session.Boats, player, _session.GottaDigFast);
                _session.Hostiles.Update(dt, player, _session.Projectiles, _session.Mobs, _hostRemotePlayers);
                _session.Projectiles.Update(dt, _session.Mobs, _session.Items, _hostProjectileWear, _session.Hostiles, player, _hostRemotePlayers,
                    pvpEnabled: _host.PvpEnabled, onPlayerHit: _hostProjectileHit);
                _session.Tnt.Update(dt, _session.Items, player, _hostRemotePlayers, _session.Mobs, _session.Hostiles, _session.Boats, _hostTntHit);
            }
            else
            {
                _session.Mobs.Update(dt, player.Position, player.Bounds, _session.Items, _session.Inventory.Selected.Item, null, null, player.Crouching, player.BootSprintActive, player.Creative, null, _wildlifeHitTargetPlayer);
                _session.Combat.Update(world, _session.Mobs, _session.Items, _session.Mining,
                    camera.Position, camera.Forward, _selection, held, dt, _session.Inventory, _session.Hostiles, player.Creative, _session.Boats, player, _session.GottaDigFast);
                _session.Hostiles.Update(dt, player, _session.Projectiles, _session.Mobs);
                _session.Projectiles.Update(dt, _session.Mobs, _session.Items, _session.ProjectileWear, _session.Hostiles, player);
                _session.Tnt.Update(dt, _session.Items, player, null, _session.Mobs, _session.Hostiles, _session.Boats);
            }
            _session.Bosses.Tick(dt);
            if (!IsMultiplayerClient)
                player.ResolveMobCollisions(world, _session.Mobs, _session.Hostiles, dt);
            _session.Items.Update(player, _session.Inventory, dt);
            _session.Hazards.Update(_session, dt);
            if (!IsMultiplayerClient && _session.Teleporters.Update(_session, dt) && _session.PendingTeleport.HasValue)
            {
                _notice = "TELEPORTING...";
                _noticeSeconds = 1;
            }
            if (player.IsDead) { EnterDeath(); return false; }
        }
        _fallingInterpolation = _simulationClock.Fraction;
        if (IsMultiplayerClient) return State == simulatedState;
        _autosaveElapsed += elapsed;
        if (_autosaveElapsed >= AutosaveInterval)
        {
            bool ready = _session.InventoryInteraction.Cursor.IsEmpty;
            for (int i = 0; i < _session.Crafting.SlotCount && ready; i++) ready = _session.Crafting[i].IsEmpty;
            if (ready) SaveCurrentWorld();
        }
        return State == simulatedState;
    }
}
