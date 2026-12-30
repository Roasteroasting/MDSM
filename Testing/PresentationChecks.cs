using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Rendering;
using MDSM.UI;
using MDSM.Worlds;

namespace MDSM.Testing;

internal static class PresentationChecks
{
    public static void SettingsValues()
    {
        var settings = new GameSettings();
        Require(settings.FpsCap == 60 && settings.EffectiveFps == 60 && !settings.UncappedFps && !settings.VSync, "Default timing changed.");
        Require(settings.RenderDistance == 10 && settings.FieldOfView == 75 && settings.MouseSensitivity == 1f && settings.FancyGraphics, "New display/input defaults changed.");
        settings.RenderDistance = 1; Require(settings.RenderDistance == GameSettings.MinimumRenderDistance, "Render distance minimum not clamped.");
        settings.RenderDistance = 99; Require(settings.RenderDistance == GameSettings.MaximumRenderDistance, "Render distance maximum not clamped.");
        settings.FieldOfView = 10; Require(settings.FieldOfView == GameSettings.MinimumFov, "FOV minimum not clamped.");
        settings.FieldOfView = 200; Require(settings.FieldOfView == GameSettings.MaximumFov, "FOV maximum not clamped.");
        settings.MouseSensitivity = 0.01f; Require(settings.MouseSensitivity == GameSettings.MinimumSensitivity, "Sensitivity minimum not clamped.");
        settings.MouseSensitivity = 10f; Require(settings.MouseSensitivity == GameSettings.MaximumSensitivity, "Sensitivity maximum not clamped.");
        settings.MouseSensitivity = float.NaN; Require(settings.MouseSensitivity == GameSettings.DefaultSensitivity, "NaN sensitivity not rejected.");
        // Verify camera sensitivity, FOV, dynamic far plane / fog, and Fast vs Fancy leaves meshing.
        var camA = new Camera { Sensitivity = 1f, FieldOfView = 75, ViewFarPlane = Camera.FarPlaneForRenderDistance(10) };
        var camB = new Camera { Sensitivity = 2f, FieldOfView = 95, ViewFarPlane = Camera.FarPlaneForRenderDistance(16) };
        Require(camA.ViewFarPlane == 160f && camA.FogStart == 80f && camA.FogEnd == 144f, "Default 10-chunk fog/far plane diverged.");
        Require(camB.ViewFarPlane == 256f && camB.FogEnd == 240f && camB.FogStart == 128f, "16-chunk fog/far plane did not scale.");
        camA.Look(100, -40); camB.Look(100, -40);
        Require(MathF.Abs(camB.Yaw - camA.Yaw * 2f) < 1e-4f, "Mouse sensitivity did not scale yaw.");
        Require(camA.Projection(16f / 9f) != camB.Projection(16f / 9f), "FOV/far-plane did not affect projection.");
        var leafWorld = new World(7, WorldSize.Small, false);
        for (int lx = 10; lx <= 12; lx++) for (int ly = 4; ly <= 6; ly++) for (int lz = 10; lz <= 12; lz++) leafWorld.SetBlock(lx, ly, lz, BlockType.Leaves);
        var fancyBuilder = new ChunkMeshBuilder { FancyGraphics = true }; fancyBuilder.Build(leafWorld, leafWorld.GetChunk(0, 0));
        var fastBuilder = new ChunkMeshBuilder { FancyGraphics = false }; fastBuilder.Build(leafWorld, leafWorld.GetChunk(0, 0));
        Require(fastBuilder.VertexCount > 0 && fastBuilder.VertexCount < fancyBuilder.VertexCount, "Fast graphics did not cull internal leaf faces.");
        // Verify live Infinite render distance expansion/shrinking updates lifecycle distances and slot capacity safely.
        string streamDir = Path.Combine(Path.GetFullPath(AppContext.BaseDirectory), ".mdsm-rd-check-" + Guid.NewGuid().ToString("N"));
        try
        {
            var infinite = World.OpenStreamed(173, streamDir, loaded: 6, render: 4, simulation: 4);
            try
            {
                int smallCap = infinite.ChunkSlotCapacity;
                infinite.SetRenderDistance(12);
                Require(infinite.StreamedRenderDistance == 12 && infinite.ChunkLifecycle.LoadedDistance == 14 && infinite.ChunkSlotCapacity > smallCap,
                    "Expanding Infinite render distance did not grow streaming capacity.");
                infinite.SetRenderDistance(6);
                Require(infinite.StreamedRenderDistance == 6 && infinite.ChunkLifecycle.LoadedDistance == 8,
                    "Shrinking Infinite render distance did not update lifecycle bounds.");
            }
            finally { infinite.ChunkLifecycle.CloseAsync(true).AsTask().GetAwaiter().GetResult(); }
        }
        finally { if (Directory.Exists(streamDir)) Directory.Delete(streamDir, true); }
        // Verify menu/unfocused/VSync frame pacing rules.
        Require(FrameLimiter.ResolveTargetFps(settings, inGameplay: true, isActive: true) == 60, "Capped gameplay target mismatch.");
        Require(FrameLimiter.ResolveTargetFps(settings, inGameplay: false, isActive: true) == 60, "Capped menu target mismatch.");
        Require(FrameLimiter.ResolveTargetFps(settings, inGameplay: true, isActive: false) == FrameLimiter.UnfocusedFps, "Unfocused singleplayer cap mismatch.");
        Require(FrameLimiter.ResolveTargetFps(settings, inGameplay: true, isActive: false, multiplayerActive: true) == FrameLimiter.UnfocusedMultiplayerFps, "Unfocused multiplayer cap mismatch.");
        settings.FpsCap = 15;
        Require(FrameLimiter.ResolveTargetFps(settings, inGameplay: true, isActive: false) == 15, "Unfocused pacing exceeded user's lower FPS cap.");
        settings.FpsCap = 165; settings.UncappedFps = true;
        Require(FrameLimiter.ResolveTargetFps(settings, inGameplay: true, isActive: true) == null, "Uncapped active gameplay must remain uncapped.");
        Require(FrameLimiter.ResolveTargetFps(settings, inGameplay: false, isActive: true) == FrameLimiter.MenuUncappedFps, "Uncapped menus must apply menu safeguard cap.");
        Require(FrameLimiter.ResolveTargetFps(settings, inGameplay: false, isActive: false) == FrameLimiter.UnfocusedFps, "Unfocused uncapped window must throttle.");
        settings.VSync = true;
        Require(FrameLimiter.ResolveTargetFps(settings, inGameplay: true, isActive: true) == null, "Active VSync must let swap interval pace frames.");
        Require(FrameLimiter.ResolveTargetFps(settings, inGameplay: true, isActive: false) == FrameLimiter.UnfocusedFps, "Unfocused VSync window must still throttle.");
        settings = new GameSettings();
        settings.FpsCap = int.MinValue; Require(settings.FpsCap == 5, "Minimum is not 5.");
        settings.FpsCap = int.MaxValue; Require(settings.FpsCap == 360, "Maximum is not 360.");
        Rectangle slider = SettingsLayout.Slider(new Viewport(0, 0, 1280, 720));
        for (int value = 5; value <= 360; value++)
        {
            settings.FpsCap = value;
            Require(settings.EffectiveFps == value && SettingsLayout.ValueAt(slider, SettingsLayout.ThumbX(slider, value)) == value,
                "A whole-number slider increment cannot be selected.");
        }
        settings.FpsCap = 144; settings.UncappedFps = true;
        Require(settings.EffectiveFps == null && settings.FpsCap == 144, "Uncapped did not override the cap.");
        settings.FpsCap = 240;
        Require(settings.EffectiveFps == null, "Moving the slider reimposed a cap.");
        settings.UncappedFps = false; Require(settings.EffectiveFps == 240, "Turning uncapped off did not use retained slider value.");
        foreach (Point size in new[] { new Point(320, 240), new Point(640, 480), new Point(1280, 720), new Point(2560, 1080) })
        {
            var viewport = new Viewport(0, 0, size.X, size.Y);
            Rectangle[] hub = { SettingsLayout.HubButton(viewport, 0), SettingsLayout.HubButton(viewport, 1), SettingsLayout.HubButton(viewport, 2), SettingsLayout.HubButton(viewport, 3), SettingsLayout.HubButton(viewport, 4), SettingsLayout.HubButton(viewport, 5) };
            Rectangle[] video = { SettingsLayout.RenderDistance(viewport), SettingsLayout.FieldOfView(viewport), SettingsLayout.Brightness(viewport), SettingsLayout.Slider(viewport), SettingsLayout.GraphicsQuality(viewport), SettingsLayout.SmoothLighting(viewport), SettingsLayout.Toggle(viewport), SettingsLayout.VSync(viewport), SettingsLayout.Bobbing(viewport), SettingsLayout.ShaderSettings(viewport), SettingsLayout.VideoBack(viewport) };
            Rectangle[] shader = { SettingsLayout.SunShadows(viewport), SettingsLayout.EnhancedWater(viewport), SettingsLayout.PostProcessing(viewport), SettingsLayout.RainAtmosphere(viewport), SettingsLayout.PsxFilter(viewport), SettingsLayout.BiomeBlend(viewport), SettingsLayout.ShaderBack(viewport) };
            Rectangle[] sound = { SettingsLayout.Volume(viewport, 0), SettingsLayout.Volume(viewport, 4), SettingsLayout.Volume(viewport, 1), SettingsLayout.Volume(viewport, 2), SettingsLayout.Volume(viewport, 3), SettingsLayout.SoundBack(viewport) };
            Rectangle[] gameplay = { SettingsLayout.Sensitivity(viewport), SettingsLayout.Choice(viewport, 0), SettingsLayout.Choice(viewport, 1), SettingsLayout.GameplayBack(viewport) };
            foreach (Rectangle[] screen in new[] { hub, video, shader, sound, gameplay })
                for (int i = 0; i < screen.Length; i++)
                {
                    Require(screen[i].Left >= 0 && screen[i].Right <= size.X && screen[i].Top >= 22 && screen[i].Bottom <= size.Y, "Settings sub-menu control leaves viewport.");
                    for (int j = 0; j < i; j++) Require(!screen[i].Intersects(screen[j]), "Settings sub-menu controls overlap.");
                }
            Rectangle a = SettingsLayout.Slider(viewport);
            Require(SettingsLayout.ValueAt(a, a.Left - 100) == 5 && SettingsLayout.ValueAt(a, a.Right + 100) == 360, "Slider dragging escaped bounds.");
            Rectangle rd = SettingsLayout.RenderDistance(viewport);
            Require(SettingsLayout.IntValueAt(rd, rd.Left - 100, GameSettings.MinimumRenderDistance, GameSettings.MaximumRenderDistance) == GameSettings.MinimumRenderDistance
                && SettingsLayout.IntValueAt(rd, rd.Right + 100, GameSettings.MinimumRenderDistance, GameSettings.MaximumRenderDistance) == GameSettings.MaximumRenderDistance, "Render distance slider escaped bounds.");
            Rectangle sens = SettingsLayout.Sensitivity(viewport);
            Require(SettingsLayout.SensitivityAt(sens, sens.Left - 100) == GameSettings.MinimumSensitivity
                && SettingsLayout.SensitivityAt(sens, sens.Right + 100) == GameSettings.MaximumSensitivity, "Sensitivity slider escaped bounds.");
        }
    }

    public static void SettingsPersistence()
    {
        string parent = Path.GetFullPath(AppContext.BaseDirectory);
        string root = Path.Combine(parent, ".mdsm-settings-check-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(root, "settings.json");
        try
        {
            var store = new SettingsStore(path);
            Require(store.Load().EffectiveFps == 60 && store.LoadError == null, "Missing settings failed defaults.");
            var settings = new GameSettings { FpsCap = 144, UncappedFps = true, VSync = true, RenderDistance = 14, FieldOfView = 92, MouseSensitivity = 1.75f, FancyGraphics = false };
            store.Save(settings);
            var restarted = new SettingsStore(path).Load();
            Require(restarted.FpsCap == 144 && restarted.UncappedFps && restarted.VSync && restarted.RenderDistance == 14 && restarted.FieldOfView == 92
                && MathF.Abs(restarted.MouseSensitivity - 1.75f) < 1e-4f && !restarted.FancyGraphics, "Application restart lost settings.");
            settings.FpsCap = 240; store.Save(settings); restarted = store.Load();
            Require(restarted.FpsCap == 240 && restarted.EffectiveFps == null, "Uncapped slider value did not persist.");
            foreach (string malformed in new[] { "{", "[]", "null", "{\"FpsCap\":\"bad\"}", new string('x', 4097) })
            {
                File.WriteAllText(path, malformed);
                Require(store.Load().EffectiveFps == 60 && store.LoadError != null, "Invalid settings crashed or bypassed defaults.");
            }
            foreach (int bad in new[] { -300, 0, 999 })
            {
                File.WriteAllText(path, "{\"FpsCap\":" + bad + ",\"UncappedFps\":false}");
                Require(store.Load().FpsCap == Math.Clamp(bad, 5, 360), "Out-of-range settings were not validated.");
            }
            File.WriteAllText(path, "{\"FpsCap\":24.5,\"UncappedFps\":false}");
            Require(store.Load().FpsCap == 60, "Fractional cap accepted.");
            store.Save(settings); byte[] valid = File.ReadAllBytes(path);
            if (OperatingSystem.IsWindows())
            {
                using var locked = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                try { store.Save(new GameSettings()); throw new InvalidOperationException("Locked settings replaced."); }
                catch (IOException) { }
                Require(valid.AsSpan().SequenceEqual(File.ReadAllBytes(path)), "Failed settings write damaged prior preferences.");
            }
        }
        finally
        {
            if (Path.GetDirectoryName(Path.GetFullPath(root)) != Path.TrimEndingDirectorySeparator(parent)) throw new InvalidOperationException("Cleanup escaped root.");
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    public static void SimulationRates()
    {
        Vector3? reference = null; float? peakReference = null; int? healthReference = null;
        var world = new World(0, WorldSize.Small, false);
        for (int z = 10; z < 50; z++) for (int x = 10; x < 50; x++) world.SetBlock(x, 0, z, BlockType.Stone);
        foreach (int fps in new[] { 5, 30, 60, 144, 240, 360, 997 })
        {
            var clock = new SimulationClock(); var player = new Player(new Vector3(20.5f, 14, 20.5f));
            var inventory = new Inventory(); var items = new DroppedItems(world);
            inventory.SetSlot(0,new ItemStack(Items.Tool(ToolTier.Wood,ToolKind.Pickaxe),1));
            items.Spawn(Items.FromBlock(BlockType.Dirt), 40, new Vector3(12, 3, 12), 1);
            items.Spawn(Items.FromBlock(BlockType.Dirt), 40, new Vector3(12.2f, 3, 12), 1);
            var mining = new MiningController(); world.SetBlock(40, 1, 40, BlockType.Stone);
            var hit = new BlockHit(new Point3(40, 1, 40), new Point3(0, 0, 1), 1);
            int ticks = 0; double seconds = 0;
            for (int frame = 0; frame < fps * 4; frame++)
            {
                seconds += 1.0 / fps;
                int steps = clock.Advance(1.0 / fps); ticks += steps;
                for (int step = 0; step < steps; step++)
                {
                    player.Update(world, Vector3.Right, false, (float)SimulationClock.StepSeconds);
                    items.Update(player, inventory, (float)SimulationClock.StepSeconds);
                    mining.Update(world, items, hit, true, (float)SimulationClock.StepSeconds,inventory);
                }
            }
            Require(ticks == 480 && Math.Abs(seconds - 4) < 1e-6, "Render rate changed simulated/autosave time.");
            Require(player.Health == 10 && player.Grounded && world.GetBlock(40, 1, 40) == BlockType.Air,
                "Low/high FPS changed fall or mining behavior.");
            Require(items.Entities.Count == 3 && items.Entities[0].Count == 64 && items.Entities[1].Count == 16
                && items.Entities[0].PickupDelay == 0 && Math.Abs(items.Entities[0].Position.Y - 1.125f) < 0.001f,
                "Item gravity/delay/merging changed with render rate.");
            if (reference.HasValue) Require(player.Position == reference && player.Health == healthReference, "Movement/falling differs across FPS limits.");
            reference = player.Position; healthReference = player.Health;
            player = new Player(new Vector3(20.5f, 1, 20.5f)); player.Update(world, Vector3.Zero, false, (float)SimulationClock.StepSeconds);
            player.Update(world, Vector3.Zero, true, (float)SimulationClock.StepSeconds, true);
            float peak = player.Position.Y; clock.Reset();
            for (int frame = 0; frame < fps; frame++)
                for (int step = clock.Advance(1.0 / fps); step > 0; step--)
                { player.Update(world, Vector3.Zero, false, (float)SimulationClock.StepSeconds, true); peak = Math.Max(peak, player.Position.Y); }
            Require(player.Grounded && player.Health == 20 && peak > 2 && (!peakReference.HasValue || peak == peakReference), "Crouch jump changed with FPS.");
            peakReference = peak;
            var camera = new Camera();
            for (int frame = 0; frame < fps; frame++) camera.Look((frame + 1) * 600 / fps - frame * 600 / fps, 0);
            Require(Math.Abs(camera.Yaw - 1.5f) < 0.0001f, "Mouse look scales with rendered frames.");
            clock.Advance(0.004); clock.Reset(); Require(clock.Advance(0.004) == 0, "Menu transition retained fractional simulation time.");
        }
        Require(Player.StandingEyeHeight - Player.CrouchingEyeHeight > 0 && Player.StandingEyeHeight - Player.CrouchingEyeHeight < 0.15f,
            "Crouch camera difference was not reduced.");
    }

    public static void ViewModels()
    {
        var inventory = new Inventory(); var geometry = new ViewModelGeometry();
        var selection = ViewModelSelection.Select(GameState.Playing, inventory);
        Require(selection.Kind == ViewModelKind.Arm, "Empty hotbar must show the arm.");
        geometry.Build(selection); Require(geometry.VertexCount == 72, "Arm cuboids are missing.");
        foreach (BlockType block in Blocks.Selection)
        {
            inventory.SetSlot(0, new ItemStack(Items.FromBlock(block), 1));
            selection = ViewModelSelection.Select(GameState.Playing, inventory);
            if(Items.IsSprite(inventory.Selected.Item)&&block!=BlockType.Sapling)
            {Require(selection.Kind==ViewModelKind.Sprite,"Portable block must use its item artwork in first person.");geometry.Build(selection);Require(geometry.VertexCount==ItemSpriteGeometry.VertexCount,"Portable sprite is missing.");continue;}
            bool plant = Blocks.Get(block).Shape is BlockShape.Cross or BlockShape.Torch;
            Require(selection.Item == inventory.Selected.Item && selection.Kind == (plant ? ViewModelKind.Plant : ViewModelKind.Cube), "Held item ignores inventory/shape.");
            geometry.Build(selection);int expected=block==BlockType.Torch?36:plant?24:block is BlockType.Door or BlockType.WoodenStairs or BlockType.CobblestoneStairs or BlockType.Sign?72:block==BlockType.FenceGate?180:block==BlockType.Fence?204:36;
            Require(geometry.VertexCount == expected, "Held geometry changed representation.");
            float minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < geometry.VertexCount; i++)
            {
                var vertex = geometry.Vertices[i]; minZ = Math.Min(minZ, vertex.Position.Z); maxZ = Math.Max(maxZ, vertex.Position.Z);
                Require(vertex.TextureCoordinate.X > 0 && vertex.TextureCoordinate.X < 1 && vertex.TextureCoordinate.Y > 0 && vertex.TextureCoordinate.Y < 1,
                    "Model UVs escaped atlas texel centers.");
            }
            float minimumDepth=Blocks.Get(block).Shape is BlockShape.Fence or BlockShape.Gate or BlockShape.Door or BlockShape.Pane or BlockShape.Sign or BlockShape.Torch?.1f:.5f;
            Require(maxZ - minZ > minimumDepth, "Held cube/plant became a flat HUD icon.");
        }
        inventory.SelectedSlot = 1; Require(ViewModelSelection.Select(GameState.Playing, inventory).Kind == ViewModelKind.Arm, "Empty slot did not restore the arm.");
        geometry.Build(ViewModelSelection.Select(GameState.Playing, inventory)); Require(geometry.VertexCount == 72, "Empty slot retained item geometry.");
        inventory.SelectedSlot = 0;
        Require(ViewModelSelection.Select(GameState.Playing, inventory).Item == inventory.Selected.Item, "Returning to an occupied slot lost its item model.");
        foreach (GameState state in Enum.GetValues<GameState>())
            Require(state == GameState.Playing ? ViewModelSelection.Select(state, inventory).Kind != ViewModelKind.Hidden
                : ViewModelSelection.Select(state, inventory).Kind == ViewModelKind.Hidden, "View model leaks into a menu.");
        foreach (Point size in new[] { new Point(320, 240), new Point(640, 480), new Point(1280, 720), new Point(2560, 1080) })
        {
            var viewport = new Viewport(0, 0, size.X, size.Y);
            Rectangle bounds = ViewModelLayout.Bounds(viewport);
            Rectangle arm = ViewModelLayout.Bounds(viewport, true);
            Require(bounds == viewport.Bounds && arm == viewport.Bounds,
                "Both held items and the empty arm must use the full 70° camera viewport, matching Minecraft Beta 1.7.3.");
        }
        // Verify Beta 1.7.3 equip transition, look-lag sway, and swing curves.
        var hand = new FirstPersonHand();
        var camera = new Camera();
        inventory.SetSlot(0, new ItemStack(Items.FromBlock(BlockType.Dirt), 10));
        inventory.SetSlot(1, new ItemStack(Items.Tool(ToolTier.Iron, ToolKind.Pickaxe), 1));
        inventory.SelectedSlot = 0;
        hand.Update(inventory, camera, 1f / 120f);
        Require(hand.EquipProgress(1f) == 1f && hand.EquipTransform(1f) == Matrix.Identity, "Initial equipped item must start at rest.");
        Require(hand.DisplayedSelection(GameState.Playing, inventory).Item == Items.FromBlock(BlockType.Dirt), "Initial displayed item mismatch.");
        // Decrementing the same slot stack must not drop/re-equip the item.
        inventory.SetSlot(0, new ItemStack(Items.FromBlock(BlockType.Dirt), 9));
        hand.Update(inventory, camera, 1f / 120f);
        Require(hand.EquipProgress(1f) == 1f, "Consuming part of a held stack should not trigger an equip swap.");
        // Switching hotbar slot dips the old item down, swaps below 0.1, then raises the new item.
        inventory.SelectedSlot = 1;
        for (int i = 0; i < 6; i++) hand.Update(inventory, camera, 1f / 120f);
        Require(hand.EquipProgress(1f) < 0.7f && hand.EquipProgress(1f) > 0.1f
            && hand.DisplayedSelection(GameState.Playing, inventory).Item == Items.FromBlock(BlockType.Dirt),
            "Equip transition did not keep previous item while dipping down.");
        for (int i = 0; i < 12; i++) hand.Update(inventory, camera, 1f / 120f);
        Require(hand.DisplayedSelection(GameState.Playing, inventory).Item == Items.Tool(ToolTier.Iron, ToolKind.Pickaxe),
            "Equip transition did not swap to the new item at the bottom of the dip.");
        for (int i = 0; i < 30; i++) hand.Update(inventory, camera, 1f / 120f);
        Require(hand.EquipProgress(1f) == 1f && hand.EquipTransform(1f) == Matrix.Identity, "Equip transition did not settle back to rest.");
        // Turning the camera induces bounded look-lag sway that settles back to identity.
        camera.Look(120, -60);
        Matrix sway = hand.LookSway(camera, 1f);
        Require(sway != Matrix.Identity && MathF.Abs(sway.Determinant() - 1f) < 0.001f, "Camera turn did not produce pure look-lag rotation.");
        for (int i = 0; i < 120; i++) hand.Update(inventory, camera, 1f / 120f);
        Require(Vector3.Distance(Vector3.Transform(Vector3.Forward, hand.LookSway(camera, 1f)), Vector3.Forward) < 0.001f,
            "Camera look-lag sway did not damp back to rest.");
        // Beta 1.7.3 swing timing and distinct item vs arm curves.
        var swing = new ViewModelSwing();
        Require(ViewModelSwing.Duration == 0.30f && swing.Transform == Matrix.Identity, "Swing rest/duration mismatch.");
        swing.Trigger();
        swing.Update(0.075f, false); // p = 0.25 -> sin(sqrt(0.25)*PI) = 1.0 (peak)
        Require(ViewModelSwing.ItemRotation(0.25f) != ViewModelSwing.ArmRotation(0.25f)
            && ViewModelSwing.ItemTranslation(0.25f).Translation.X < -0.39f
            && ViewModelSwing.ArmTranslation(0.25f).Translation.Z < -0.25f,
            "Beta 1.7.3 item/arm swing curves do not match expected peaks.");
        Require(swing.InterpolatedProgress(0.5f) > 0f && swing.InterpolatedProgress(0.5f) < swing.Progress,
            "Swing progress interpolation did not smooth between steps.");
    }

    private static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
}
