using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.Rendering;
using MDSM.UI;
using MDSM.Worlds;

namespace MDSM.Core;

public partial class Game1
{
    protected override void EndDraw()
    {
        base.EndDraw();
        if (!_settings.VSync)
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
            _session.Camera.PresentationTransform = State == GameState.Playing && _settings.ViewBobbing ? _session.Bobbing.Transform(_simulationClock.Fraction) : Matrix.Identity;
            _session.Camera.PresentationOffset = Camera.PrecisionOffset(_session.World.AbsolutePosition(_session.Camera.Position), _settings.LegacyVisualPrecision);
            _session.Camera.UpdateThirdPerson(_session.World);
            _renderer.Brightness = _settings.Brightness;
            _renderer.Fullbright = _session.Fullbright;
            _renderer.ShowChunkBorders = _session.ChunkBorders;
            float entityBrightness = _session.Fullbright ? MDSM.Rendering.WorldRenderer.FullbrightBrightness : _settings.Brightness;
            _renderer.SmoothLighting = _settings.SmoothLighting;
            _renderer.FancyGraphics = _settings.FancyGraphics;
            _renderer.BiomeBlendRadius = _settings.BiomeBlendRadius;
            _renderer.ShadowsEnabled = _settings.SunShadows;
            _renderer.EnhancedWater = _settings.EnhancedWater;
            _renderer.RainAtmosphere = _settings.RainAtmosphere;
            bool hdrBloom = _settings.PostProcessing && _postProcess.SupportsHdr;
            _renderer.EmissiveBoost = hdrBloom ? 0.85f : 0f;
            _renderer.PsxVertexSnap = PostProcessPipeline.PsxVertexSnap(_settings.PsxFilter);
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
                    Boots: _session.Inventory.Equipped((int)ArmorSlot.Boots).Item,
                    Face: _session.Inventory.Equipped((int)ArmorSlot.Face).Item);
            }
            IReadOnlyList<RemotePlayerVisual> activeRemotes = ActiveRemotePlayers;
            long tShadow0 = Stopwatch.GetTimestamp();
            _renderer.RenderShadowMap(_session.Camera, _mobRenderer, _session.Mobs, _session.Hostiles, _remotePlayers, localPlayerVisual, activeRemotes);
            double shadowMs = Stopwatch.GetElapsedTime(tShadow0).TotalMilliseconds;
            long tPost0 = Stopwatch.GetTimestamp();
            float depthHeat = DepthHeatSystem.GetHeatVisualIntensity(_session.Player.Position.Y);
            bool usingPost = _postProcess.BeginScene(_settings, depthHeat);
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
                _mobRenderer.Draw(_session.Camera, _session.Mobs, _session.Hostiles, _session.World, entityBrightness,
                    _session.Player.Position + new Vector3(0, 1.28f, 0) + _session.Camera.Right * .22f, _settings.RainAtmosphere);
                if (localPlayerVisual.HasValue)
                    _remotePlayers.DrawLocalPlayer(_session.Camera, localPlayerVisual.Value, _session.World, entityBrightness, _settings.RainAtmosphere);
                if (activeRemotes is { Count: > 0 } remotes)
                    _remotePlayers.Draw(_session.Camera, remotes, _session.World, entityBrightness, GraphicsDevice.Viewport, _presentation.HudVisible, _settings.RainAtmosphere);
                _projectileRenderer.Draw(_session.Camera, _session.Projectiles, _session.World, entityBrightness, _settings.RainAtmosphere);
                _boatRenderer.Draw(_session.Camera, _session.Boats, _session.World, entityBrightness, _settings.RainAtmosphere);
                _tntRenderer.Draw(_session.Camera, _session.Tnt, _session.World, entityBrightness, _settings.RainAtmosphere);
                mobsMs = Stopwatch.GetElapsedTime(tMobs0).TotalMilliseconds;
                _renderer.DrawWater(_session.Camera);
                waterMs = _renderer.LastWaterMilliseconds;
                particlesMs = _renderer.LastParticlesMilliseconds;
                int birdCount = 0;
                var passiveEntities = _session.Mobs.Entities;
                for (int i = 0; i < passiveEntities.Count; i++)
                    if (MobDefinitions.IsFlyingBird(passiveEntities[i].Species)) birdCount++;
                _diagnostics.Mobs = passiveEntities.Count + _session.Hostiles.Entities.Count;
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
                if (_presentation.HudVisible && State == GameState.Playing && !_session.Camera.IsThirdPerson)
                {
                    float alpha = _simulationClock.Fraction;
                    _firstPerson.Draw(State, _session.Inventory,
                        BlockLighting.Visibility(_session.World.Lighting.ForRendering(_session.Camera.Position), entityBrightness),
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
            int chatBottomPadding = State == GameState.Command ? (GraphicsDevice.Viewport.Width >= 900 ? 44 : 26) : 0;
            _hud.Draw(GraphicsDevice.Viewport, _session.Inventory, State == GameState.Playing, _presentation.DebugEnabled,
                _session.Player.Position, _session.World, gameTime, State == GameState.Playing ? _notice : null, hudProgress,
                _session.Player.Health, _presentation.HudVisible && State != GameState.Sleeping, _renderer, _diagnostics, hudBowPower,
                _session.Player.Creative, _session.Player.Breath, _session.Player.AbsolutePosition, _session.Player.BootSprintActive,
                _presentation.DebugEnabled ? MultiplayerDebugLine() : null, _showPlayerList ? BuildPlayerListOverlay() : null,
                (IsHosting || IsMultiplayerClient) && State is GameState.Playing or GameState.Command ? BuildChatOverlay() : null,
                _session.Bosses.ActiveBars(), chatBottomPadding);
            if (State == GameState.Inventory)
                _inventoryScreen.Draw(_session, Mouse.GetState(), GraphicsDevice.Viewport,
                    IsMultiplayerClient && _session.ActiveContainer != null ? _client.GetMachineStats(_session.ActiveContainer.Cell) : null,
                    _remotePlayers, _settings.PlayerColor);
            if (State is GameState.Paused or GameState.HostMultiplayer or GameState.Death || SettingsLayout.IsSettingsScreen(State))
                _menu.Draw(GraphicsDevice.Viewport, _session.Name);
            if (State == GameState.Sleeping) _menu.Draw(GraphicsDevice.Viewport, _session.Name, _session.Sleep.Fade);
            if (State == GameState.Command) _commandBar.Draw(GraphicsDevice.Viewport);
            if (State == GameState.SignEditing) _signEditor.Draw(GraphicsDevice.Viewport);
            if (State == GameState.NametagEditing) _nametagEditor.Draw(GraphicsDevice.Viewport);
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
}
