using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MDSM.Core;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.Worlds;

namespace MDSM.Testing;

internal static class WaterGraphicsChecks
{
    public static int Run()
    {
        string parent = Path.GetFullPath(AppContext.BaseDirectory);
        string root = Path.Combine(parent, ".mdsm-water-check-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var game = new CheckGame(root); game.Run();
            Require(game.Verified, "Water graphics checks did not complete.");
            Console.WriteLine("PASS: Water GPU alpha/depth/state, unchanged opaque pass, repeated F1/F2/F3 frames, PNG pixels/resizing, and swimming input.");
            return 0;
        }
        catch (Exception exception) { Console.Error.WriteLine(exception); return 1; }
        finally
        {
            if (Path.GetDirectoryName(Path.GetFullPath(root)) != Path.TrimEndingDirectorySeparator(parent)) throw new InvalidOperationException("Cleanup escaped root.");
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

    private sealed class CheckGame : Game1
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private readonly string _root;
        private readonly List<(string File, Color[] Pixels, int Width, int Height)> _shots = new();
        private int _frame = -1;
        private bool _resizeRequested;
        private Color[] _visible, _hidden, _resized;
        private readonly WorldSaveManager _store;
        public bool Verified { get; private set; }
        private T Field<T>(string name) => (T)typeof(Game1).GetField(name, Private).GetValue(this);
        private object Call(string name, params object[] args) => typeof(Game1).GetMethod(name, Private).Invoke(this, args);
        private void WarmRenderer() => RenderingPerformanceChecks.Warm(Field<WorldRenderer>("_renderer"), Session.Camera);
        private GameSession Session => Field<GameSession>("_session");
        public CheckGame(string root) : this(root, new WorldSaveManager(Path.Combine(root, "Worlds"))) { }
        private CheckGame(string root, WorldSaveManager store) : base(store, new SettingsStore(Path.Combine(root, "settings.json")))
        { _root = root; _store = store; Content.RootDirectory = Path.Combine(AppContext.BaseDirectory, "Content"); }
        protected override void Update(GameTime time) { }
        private void Input(float elapsed = 0, params Keys[] keys) => Call("ProcessInput", new KeyboardState(keys), default(MouseState), false,
            new GameTime(TimeSpan.Zero, TimeSpan.FromSeconds(elapsed)), Point.Zero);
        private void Press(Keys key) { Input(); Input(keys: new[] { key }); }
        private Color[] Pixels()
        {
            var pixels = new Color[GraphicsDevice.Viewport.Width * GraphicsDevice.Viewport.Height]; GraphicsDevice.GetBackBufferData(pixels); return pixels;
        }
        protected override void Draw(GameTime time)
        {
            Require(IsActive, "Water graphics window lost focus.");
            _frame++;
            // Present before reading back pixels so the initial SDL resize can reach the drawable.
            if (_frame == 0) { base.Draw(time); return; }
            bool capture = _frame is 1 or 2 or 4 or 6 or 7 or 8 or 11;
            switch (_frame)
            {
                case 1:
                    VerifyGpu();
                    World world = WaterChecks.Floor();
                    for (int z = 55; z <= 66; z++) for (int x = 58; x <= 70; x++)
                    for (int y = 1; y <= 3; y++) world.SetGeneratedBlock(x, y, z, BlockType.WaterSource);
                    var inventory = new Inventory(); inventory.SetSlot(0, new ItemStack(Items.FromBlock(BlockType.Grass), 64)); // Explicit held-item rendering fixture.
                    var save = new WorldSave(world, "Water runtime", new Vector3(64.5f, 3, 70.5f), 0, -0.3f, inventory);
                    Call("BeginWorld", _store.Create(save), save); WarmRenderer(); break;
                case 2: Press(Keys.F1); break;
                case 5: Press(Keys.F1); break;
                case 6: Press(Keys.F3); break;
                case 7: Press(Keys.F1); break;
                case 8 when !_resizeRequested:
                    var graphics = Field<GraphicsDeviceManager>("_graphics");
                    graphics.PreferredBackBufferWidth = 801; graphics.PreferredBackBufferHeight = 603; graphics.ApplyChanges();
                    _resizeRequested = true;
                    _frame--;
                    base.Draw(time);
                    return;
                case 10:
                    foreach (var shot in _shots)
                    {
                        using var stream = File.OpenRead(shot.File); using var png = Texture2D.FromStream(GraphicsDevice, stream);
                        var data = new Color[shot.Width * shot.Height]; png.GetData(data);
                        Require(png.Width == shot.Width && png.Height == shot.Height && data.AsSpan().SequenceEqual(shot.Pixels), "Water PNG dimensions/orientation/pixels differ from final frame.");
                    }
                    // Decode only after consecutive-frame comparisons: texture readback can mask a stale GL binding.
                    World wet = WaterChecks.Floor();
                    for (int z = 60; z <= 70; z++) for (int x = 60; x <= 70; x++) for (int y = 1; y <= 5; y++) wet.SetGeneratedBlock(x, y, z, BlockType.WaterSource);
                    var swimSave = new WorldSave(wet, "Swimming input", new Vector3(64.5f, 1, 64.5f), 0, 0);
                    Call("BeginWorld", _store.Create(swimSave), swimSave); WarmRenderer();
                    for (int i = 0; i < 120; i++) Input(1f / 60, Keys.Space);
                    Require(Session.Player.Position.Y > 5 && Session.Player.Health == 20, "Held Space input did not swim upward.");
                    break;
                case 11:
                    // InfiniteWaterChecks covers natural generation. Use a stable basin for the graphics checks.
                    World lake = WaterChecks.Floor();
                    lake.SetGeneratedBlock(64, 0, 70, BlockType.Bedrock);
                    for (int z = 55; z <= 66; z++) for (int x = 58; x <= 70; x++)
                    {
                        bool bank = x is 58 or 70 || z is 55 or 66;
                        for (int y = 1; y <= 3; y++)
                            lake.SetGeneratedBlock(x, y, z, bank ? BlockType.Sand : BlockType.WaterSource);
                    }
                    var lakeSave = new WorldSave(lake, "Lake graphics fixture", new Vector3(64.5f, 8f, 70.5f), 0, -0.6f);
                    Call("BeginWorld", _store.Create(lakeSave), lakeSave); WarmRenderer(); break;
                case 12:
                    var reloaded = _store.Load(Session.Id); Require(reloaded.World.GetBlock((int)Session.Player.Position.X, 0, (int)Session.Player.Position.Z) == BlockType.Bedrock,
                        "Lake fixture save changed bedrock.");
                    Verified = true; Exit(); break;
            }
            if (capture) Press(Keys.F2);
            base.Draw(time);
            if (_frame == 1) _visible = Pixels();
            if (_frame == 2) { _hidden = Pixels(); Require(!_hidden.AsSpan().SequenceEqual(_visible), "F1 failed to hide the HUD over water."); }
            if (_frame is 3 or 4 or 7) Require(Pixels().AsSpan().SequenceEqual(_hidden), "Water/terrain changed after HUD-hidden screenshot.");
            if (_frame == 5) Require(Pixels().AsSpan().SequenceEqual(_visible), "Restoring HUD changed water/held rendering.");
            if (_frame == 8) _resized = Pixels();
            if (_frame == 9) Require(Pixels().AsSpan().SequenceEqual(_resized), "Resized water screenshot corrupted following frame.");
            if (capture)
            {
                string[] files = Directory.GetFiles(Path.Combine(_root, "screenshots"), "*.png"); Array.Sort(files, StringComparer.Ordinal);
                Require(files.Length == _shots.Count + 1, "F2 missed or repeated a water screenshot.");
                _shots.Add((files[^1], Pixels(), GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height));
            }
            if (_frame == 12)
            {
                var shot = _shots[^1]; using var stream = File.OpenRead(shot.File); using var png = Texture2D.FromStream(GraphicsDevice, stream);
                var data = new Color[shot.Width * shot.Height]; png.GetData(data);
                Require(data.AsSpan().SequenceEqual(shot.Pixels), "Lake screenshot differs from composed frame.");
            }
        }

        private void VerifyGpu()
        {
            var world = WaterChecks.Floor();
            for (int z = 10; z <= 20; z++) for (int x = 10; x <= 20; x++) world.SetGeneratedBlock(x, 1, z, BlockType.WaterSource);
            TextureAtlas atlas = Field<TextureAtlas>("_atlas");
            using var renderer = new WaterRenderer(GraphicsDevice, atlas, world);
            using var terrain = new WorldRenderer(GraphicsDevice, atlas, world);
            using var target = new RenderTarget2D(GraphicsDevice, 320, 240, false, SurfaceFormat.Color, DepthFormat.Depth24);
            var camera = new Camera { Position = new Vector3(15.5f, 4, 22) }; camera.RestoreOrientation(0, -0.5f);
            Color[] Draw(Color background, bool opaque, bool water)
            {
                GraphicsDevice.SetRenderTarget(target); GraphicsDevice.Clear(background);
                if (opaque)
                {
                    RenderingPerformanceChecks.Warm(terrain, camera);
                    terrain.Draw(camera, null);
                }
                GraphicsDevice.BlendState = BlendState.AlphaBlend; GraphicsDevice.DepthStencilState = DepthStencilState.Default;
                GraphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise; GraphicsDevice.SamplerStates[0] = SamplerState.LinearClamp;
                GraphicsDevice.Textures[0] = atlas.Texture;
                if (water) renderer.Draw(camera);
                Require(GraphicsDevice.BlendState == BlendState.AlphaBlend && GraphicsDevice.DepthStencilState == DepthStencilState.Default
                    && GraphicsDevice.RasterizerState == RasterizerState.CullCounterClockwise && GraphicsDevice.SamplerStates[0] == SamplerState.LinearClamp
                    && GraphicsDevice.Textures[0] == atlas.Texture && GraphicsDevice.Viewport.Width == 320, "Water pass leaked graphics state.");
                GraphicsDevice.SetRenderTarget(null); var pixels = new Color[320 * 240]; target.GetData(pixels);
                // Test-only render-target readback has the same native GL binding side effect as PNG encoding.
                GraphicsDevice.Textures[0] = null; GraphicsDevice.Textures[0] = atlas.Texture;
                return pixels;
            }
            Color[] black = Draw(Color.Black, false, true), white = Draw(Color.White, false, true);
            int middle = 120 * 320 + 160;
            int alphaDifference = white[middle].R - black[middle].R;
            Require(black[middle].B > black[middle].R && alphaDifference > 90 && alphaDifference < 130,
                $"Water is not blue and translucent with the expected alpha: black={black[middle]}, white={white[middle]}, alphaDiff={alphaDifference}.");
            Color[] ground = Draw(Color.CornflowerBlue, true, false), composed = Draw(Color.CornflowerBlue, true, true);
            Color source = black[middle], bed = ground[middle], pixel = composed[middle];
            Vector3 expected = source.ToVector3() + bed.ToVector3() * (alphaDifference / 255f);
            Require(pixel != bed && Vector3.Distance(pixel.ToVector3(), expected) < 4f / 255f,
                $"Water did not blend over its visible lake bed: {bed} became {pixel} instead of {new Color(expected)}.");
            for (int x = 10; x <= 20; x++) for (int y = 1; y <= 5; y++) world.SetBlock(x, y, 21, BlockType.Stone);
            camera.Position = new Vector3(15.5f, 4, 24); // Keep the foreground face beyond the camera's near plane.
            Color[] wall = Draw(Color.CornflowerBlue, true, false), behind = Draw(Color.CornflowerBlue, true, true);
            Require(wall[middle] == behind[middle], $"Water rendered through an opaque foreground wall: {wall[middle]} versus {behind[middle]}.");
            // A transparent pass must not occlude later geometry through depth writes.
            for (int x = 10; x <= 20; x++) for (int y = 1; y <= 5; y++) world.SetBlock(x, y, 21, BlockType.Air);
            camera.Position = new Vector3(15.5f, 4, 22);
            Color[] floor = Draw(Color.Black, true, false);
            GraphicsDevice.SetRenderTarget(target); GraphicsDevice.Clear(Color.Black); renderer.Draw(camera);
            GraphicsDevice.BlendState = BlendState.Opaque; GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            terrain.Draw(camera, null); GraphicsDevice.SetRenderTarget(null);
            var after = new Color[320 * 240]; target.GetData(after);
            Require(after[middle] == floor[middle], "Water pass wrote depth and occluded the later lake bed.");

            // Clean voxel water & surface foam rings (EnhancedWater = true).
            renderer.EnhancedWater = true;
            world.Time.Restore(300); // Noon overhead sun — must NOT produce a giant white glare oval.
            camera.Position = new Vector3(15.5f, 10f, 18.5f);
            camera.RestoreOrientation(0f, -1.15f);
            Color[] calm = Draw(Color.CornflowerBlue, true, true);
            int glarePixels = 0;
            for (int y = 40; y < 200; y++)
                for (int x = 60; x < 260; x++)
                {
                    Color c = calm[y * 320 + x];
                    if (c.R > 235 && c.G > 235 && c.B > 235) glarePixels++;
                }
            Require(glarePixels < 20, $"Enhanced voxel water produced excessive overhead white specular glare ({glarePixels} pixels).");

            // Check open-water interior has NO repeating bright polka-dot blob clusters.
            double interiorSum = 0;
            int interiorN = 0;
            for (int y = 95; y < 145; y++)
                for (int x = 135; x < 185; x++)
                {
                    Color c = calm[y * 320 + x];
                    interiorSum += c.R * 0.299 + c.G * 0.587 + c.B * 0.114;
                    interiorN++;
                }
            double interiorMean = interiorSum / Math.Max(1, interiorN);
            int brightBlobPixels = 0;
            for (int y = 95; y < 145; y++)
                for (int x = 135; x < 185; x++)
                {
                    Color c = calm[y * 320 + x];
                    double lum = c.R * 0.299 + c.G * 0.587 + c.B * 0.114;
                    if (lum > interiorMean + 55.0) brightBlobPixels++;
                }
            Console.WriteLine($"WATER BLOB CHECK: interiorMean={interiorMean:F1}, brightBlobPixels={brightBlobPixels}");
            Require(brightBlobPixels <= 8, $"Enhanced water interior contains repeating bright blob artifacts ({brightBlobPixels} pixels).");

            world.WaterSplashes.Add(15.5, 1.875f, 15.5, 1.2f);
            world.WaterSplashes.Update(0.18f);
            Color[] splashed = Draw(Color.CornflowerBlue, true, true);
            DumpWater("water-calm-overhead.png", calm, 320, 240);
            DumpWater("water-splash-overhead.png", splashed, 320, 240);
            int foamDiff = 0;
            for (int y = 20; y < 220; y++)
                for (int x = 40; x < 280; x++)
                {
                    int idx = y * 320 + x;
                    int dl = (splashed[idx].R + splashed[idx].G + splashed[idx].B) - (calm[idx].R + calm[idx].G + calm[idx].B);
                    if (dl > 90) foamDiff++;
                }
            var scInfo = typeof(WaterRenderer).GetField("_sceneCapture", Private)?.GetValue(renderer) as GlSceneCapture;
            Console.WriteLine($"WATER FOAM CHECK: glarePixels={glarePixels}, foamRingPixels={foamDiff}, hasColor={scInfo?.HasSceneColor}, hasDepth={scInfo?.HasSceneDepth}");
            world.WaterSplashes.Clear();

            // Verify real pixelated Screen-Space Reflections (SSR) of lakeside trees AND crisp shoreline foam!
            var ssrWorld = WaterChecks.Floor();
            for (int z = 8; z <= 21; z++)
                for (int x = 8; x <= 22; x++)
                {
                    bool waterCell = x >= 10 && x <= 20 && z >= 10 && z <= 20;
                    if (waterCell)
                    {
                        ssrWorld.SetGeneratedBlock(x, 1, z, BlockType.Sand);
                        ssrWorld.SetGeneratedBlock(x, 2, z, BlockType.WaterSource);
                        ssrWorld.SetGeneratedBlock(x, 3, z, BlockType.WaterSource);
                    }
                    else
                    {
                        ssrWorld.SetGeneratedBlock(x, 1, z, BlockType.Grass);
                        ssrWorld.SetGeneratedBlock(x, 2, z, BlockType.Grass);
                        ssrWorld.SetGeneratedBlock(x, 3, z, BlockType.Grass);
                    }
                }
            ssrWorld.Time.Restore(300);
            using var ssrWater = new WaterRenderer(GraphicsDevice, atlas, ssrWorld);
            using var ssrTerrain = new WorldRenderer(GraphicsDevice, atlas, ssrWorld);
            ssrWater.EnhancedWater = true;
            var ssrCam = new Camera { Position = new Vector3(15.5f, 5.4f, 22.8f) };
            ssrCam.RestoreOrientation(0f, -0.22f);

            Color[] DrawSsr(bool withWater = true)
            {
                GraphicsDevice.SetRenderTarget(target);
                GraphicsDevice.Clear(new Color(143, 190, 232));
                RenderingPerformanceChecks.Warm(ssrTerrain, ssrCam);
                ssrTerrain.Draw(ssrCam, null);
                if (withWater) ssrWater.Draw(ssrCam);
                GraphicsDevice.SetRenderTarget(null);
                var px = new Color[320 * 240];
                target.GetData(px);
                GraphicsDevice.Textures[0] = null;
                GraphicsDevice.Textures[0] = atlas.Texture;
                return px;
            }

            Color[] openSkyWater = DrawSsr(true);
            Color[] noWaterOpen = DrawSsr(false);
            DumpWater("water-ssr-open.png", openSkyWater, 320, 240);

            // Check crisp shoreline foam edge along all visible water-bank seams (left, right, far banks).
            int shoreFoamPixels = 0;
            for (int y = 90; y < 225; y++)
                for (int x = 0; x < 320; x++)
                {
                    int idx = y * 320 + x;
                    Color wCol = openSkyWater[idx];
                    Color bgCol = noWaterOpen[idx];
                    bool isWaterPx = wCol != bgCol;
                    if (isWaterPx && wCol.R > 195 && wCol.G > 210 && wCol.B > 220)
                        shoreFoamPixels++;
                }
            Console.WriteLine($"WATER SHORELINE CHECK: shoreFoamPixels={shoreFoamPixels}");

            // Now build bright lakeside oak trees behind the far bank (z=9) — water mesh itself is UNCHANGED.
            for (int x = 13; x <= 18; x++)
                for (int y = 4; y <= 12; y++)
                    ssrWorld.SetBlock(x, y, 9, y <= 7 && x is 15 or 16 ? BlockType.WoodLog : BlockType.Leaves);
            // Warm once then verify ZERO per-frame heap allocations across steady-state SSR draws.
            Color[] treeWater = DrawSsr(true);
            DumpWater("water-ssr-trees.png", treeWater, 320, 240);

            // Measure water pixels strictly below the far shoreline (water surface only, same water mesh!).
            double ssrTreeDiff = 0;
            int ssrWaterPx = 0;
            double treeGreenDelta = 0;
            for (int y = 135; y < 225; y++)
                for (int x = 100; x < 220; x++)
                {
                    int idx = y * 320 + x;
                    Color a = openSkyWater[idx];
                    Color b = treeWater[idx];
                    Color bg = noWaterOpen[idx];
                    if (a == bg) continue; // Only compare actual water surface pixels.
                    ssrTreeDiff += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
                    treeGreenDelta += (b.G - b.B) - (a.G - a.B);
                    ssrWaterPx++;
                }
            ssrTreeDiff /= Math.Max(1, ssrWaterPx * 3);
            treeGreenDelta /= Math.Max(1, ssrWaterPx);
            Console.WriteLine($"WATER SSR CHECK: waterPx={ssrWaterPx}, treeMeanDiff={ssrTreeDiff:F2}, treeGreenShift={treeGreenDelta:F2}");
            Require(foamDiff >= 25, $"Expected crisp white surface foam ring pixels on water surface, got {foamDiff}.");
            Require(shoreFoamPixels >= 100, $"Expected crisp white shoreline foam edge along water-bank seam, got {shoreFoamPixels}.");
            Require(ssrWaterPx >= 500 && ssrTreeDiff > 3.5, $"Expected real mirrored SSR pixels from lakeside trees on water surface (waterPx={ssrWaterPx}, diff={ssrTreeDiff:F2}).");

            // Steady-state zero per-frame heap allocation check for EnhancedWater SSR draw.
            GraphicsDevice.SetRenderTarget(target);
            ssrWater.Draw(ssrCam);
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 5; i++) ssrWater.Draw(ssrCam);
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            GraphicsDevice.SetRenderTarget(null);
            long allocPerFrame = allocAfter - allocBefore;
            Console.WriteLine($"WATER ALLOC CHECK: 5 steady-state SSR draws allocated {allocPerFrame} bytes");
            Require(allocPerFrame == 0, $"Expected zero heap allocations during steady-state SSR water draw, got {allocPerFrame} bytes.");

            // Verify angled water differs cleanly from flat non-enhanced water.
            ssrWater.EnhancedWater = false;
            Color[] flatWater = DrawSsr(true);
            ssrWater.EnhancedWater = true;
            Color[] reflWater = DrawSsr(true);
            double reflDiff = 0;
            int reflSamples = 0;
            for (int y = 135; y < 210; y++)
                for (int x = 80; x < 240; x++)
                {
                    int idx = y * 320 + x;
                    reflDiff += Math.Abs(reflWater[idx].R - flatWater[idx].R)
                              + Math.Abs(reflWater[idx].G - flatWater[idx].G)
                              + Math.Abs(reflWater[idx].B - flatWater[idx].B);
                    reflSamples++;
                }
            reflDiff /= Math.Max(1, reflSamples * 3);
            Console.WriteLine($"WATER REFLECTION CHECK: angledMeanDiff={reflDiff:F2}");
            Require(reflDiff > 2.0, $"Expected visible SSR water difference vs flat water, got diff={reflDiff:F2}.");
            VerifyBiomeWaterGpuBlending(atlas, target);
            renderer.EnhancedWater = false;
        }

        private void VerifyBiomeWaterGpuBlending(TextureAtlas atlas, RenderTarget2D target)
        {
            var climate = new Climate(173) { VariedGeneration = true, NoiseBiomes = true };
            MDSM.Worlds.Streaming.ChunkAddress leftAddr = default;
            bool fenOnLeft = false, found = false;
            for (int cz = -160; cz <= 160 && !found; cz++)
            for (int cx = -160; cx <= 160 && !found; cx++)
            {
                Biome b0 = climate.At(cx * 16L + 15, cz * 16L + 8);
                Biome b1 = climate.At((cx + 1) * 16L, cz * 16L + 8);
                if (b0 == Biome.WillowFen && b1 == Biome.Temperate) { leftAddr = new(cx, cz); fenOnLeft = true; found = true; }
                else if (b0 == Biome.Temperate && b1 == Biome.WillowFen) { leftAddr = new(cx, cz); fenOnLeft = false; found = true; }
            }
            Require(found, "Could not find a real WillowFen<->Temperate border for GPU water biome check.");

            var remote = World.OpenRemote(173, render: 3, seasons: SeasonsMode.On);
            remote.Seasons.TryOverride(Season.Summer);
            remote.Time.Restore(300);

            MDSM.ContentModel.PaletteChunk MakeBasin()
            {
                var pal = new MDSM.ContentModel.PaletteChunk();
                for (int z = 2; z <= 13; z++)
                for (int x = 0; x < 16; x++)
                {
                    pal[MDSM.Worlds.Streaming.Coordinates.Index(x, 0, z)] = MDSM.ContentModel.BlockStates.Default(BlockType.Sand);
                    pal[MDSM.Worlds.Streaming.Coordinates.Index(x, 1, z)] = MDSM.ContentModel.BlockStates.Default(BlockType.WaterSource);
                    pal[MDSM.Worlds.Streaming.Coordinates.Index(x, 2, z)] = MDSM.ContentModel.BlockStates.Default(BlockType.WaterSource);
                }
                return pal;
            }

            remote.ApplyRemoteChunk(leftAddr, MakeBasin());
            remote.ApplyRemoteChunk(new MDSM.Worlds.Streaming.ChunkAddress(leftAddr.X + 1, leftAddr.Z), MakeBasin());

            using var water = new WaterRenderer(GraphicsDevice, atlas, remote);
            // Look straight down across the chunk border spanning WillowFen and Temperate.
            float borderX = (leftAddr.X + 1) * 16f - remote.OriginX;
            float centerZ = leftAddr.Z * 16f + 8f - remote.OriginZ;
            var cam = new Camera { Position = new Vector3(borderX, 18f, centerZ) };
            cam.RestoreOrientation(0f, -1.52f);

            void CheckPass(bool enhanced)
            {
                water.EnhancedWater = enhanced;
                GraphicsDevice.SetRenderTarget(target);
                GraphicsDevice.Clear(Color.Magenta);
                water.Draw(cam);
                GraphicsDevice.SetRenderTarget(null);
                var px = new Color[320 * 240];
                target.GetData(px);
                GraphicsDevice.Textures[0] = null;
                GraphicsDevice.Textures[0] = atlas.Texture;

                double AvgGb(int x0, int x1)
                {
                    double sum = 0; int n = 0;
                    for (int y = 90; y < 150; y++)
                    for (int x = x0; x < x1; x++)
                    {
                        Color c = px[y * 320 + x];
                        if (c.R == 255 && c.G == 0 && c.B == 255) continue;
                        sum += c.G - c.B;
                        n++;
                    }
                    Require(n > 100, $"Biome water check lacked rendered pixels in band [{x0}..{x1}) (enhanced={enhanced}, n={n}).");
                    return sum / n;
                }

                double leftGb = AvgGb(30, 85);
                double midGb = AvgGb(140, 180);
                double rightGb = AvgGb(235, 290);
                double fenGb = fenOnLeft ? leftGb : rightGb;
                double tempGb = fenOnLeft ? rightGb : leftGb;
                Console.WriteLine($"BIOME WATER GPU CHECK (enhanced={enhanced}): fen(G-B)={fenGb:F2}, mid(G-B)={midGb:F2}, temp(G-B)={tempGb:F2}");
                Require(fenGb - tempGb > 20.0, $"Expected WillowFen water visibly greener than Temperate on GPU (enhanced={enhanced}): fen={fenGb:F2}, temp={tempGb:F2}.");
                double lo = Math.Min(leftGb, rightGb), hi = Math.Max(leftGb, rightGb);
                Require(midGb > lo + 3.0 && midGb < hi - 3.0, $"Expected border water pixel hue smoothly between biomes (enhanced={enhanced}): left={leftGb:F2}, mid={midGb:F2}, right={rightGb:F2}.");
            }

            CheckPass(enhanced: false);
            CheckPass(enhanced: true);
        }

        private void DumpWater(string name, Color[] pixels, int width, int height)
        {
            string dir = Environment.GetEnvironmentVariable("MDSM_WATER_DUMP_DIR");
            if (string.IsNullOrWhiteSpace(dir)) return;
            Directory.CreateDirectory(dir);
            using var tex = new Texture2D(GraphicsDevice, width, height);
            tex.SetData(pixels);
            using var stream = File.Create(Path.Combine(dir, name));
            tex.SaveAsPng(stream, width, height);
        }
    }
}
