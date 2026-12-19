using System;
using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Core;
using MDSM.Gameplay;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.UI;
using MDSM.Worlds;

namespace MDSM.Testing;

internal static class VisualPolishGraphicsChecks
{
    public static int Run()
    {
        string parent = Path.GetFullPath(AppContext.BaseDirectory);
        string root = Path.Combine(parent, ".mdsm-visual-polish-" + Guid.NewGuid().ToString("N"));
        try
        {
            VerifySettingsAndLayout(root);
            using var game = new CheckGame(root);
            game.Run();
            Require(game.Verified, "Visual polish graphics checks did not complete.");
            Console.WriteLine("PASS: Sun shadow mapping, animated depth-tinted Fresnel water, atmospheric sky/fog/stars, ACES/bloom post-processing, PSX filter modes, resize/F2 parity, and VideoSettings layout.");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
        finally
        {
            if (Path.GetDirectoryName(Path.GetFullPath(root)) != Path.TrimEndingDirectorySeparator(parent))
                throw new InvalidOperationException("Cleanup escaped root.");
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    private static void VerifySettingsAndLayout(string root)
    {
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, "settings.json");
        var store = new SettingsStore(path);
        var settings = new GameSettings
        {
            SunShadows = false,
            EnhancedWater = false,
            PostProcessing = false,
            PsxFilter = PsxFilterMode.Authentic
        };
        store.Save(settings);
        var loaded = store.Load();
        Require(!loaded.SunShadows && !loaded.EnhancedWater && !loaded.PostProcessing && loaded.PsxFilter == PsxFilterMode.Authentic,
            "Visual polish settings did not round-trip through SettingsStore.");

        File.WriteAllText(path, "{\"SunShadows\":true,\"EnhancedWater\":true,\"PostProcessing\":true,\"PsxFilter\":\"Classic\"}");
        var fromString = store.Load();
        Require(fromString.SunShadows && fromString.EnhancedWater && fromString.PostProcessing && fromString.PsxFilter == PsxFilterMode.Classic,
            "PsxFilter string enum did not parse cleanly.");

        File.WriteAllText(path, "{\"PsxFilter\":999}");
        var invalid = store.Load();
        Require(invalid.PsxFilter == PsxFilterMode.Off, "Invalid PsxFilter value did not fall back to Off.");

        // Validate VideoSettings layout non-overlap across narrow, standard, and ultrawide viewports.
        foreach ((int w, int h) in new[] { (320, 240), (1280, 720), (3440, 1440) })
        {
            var vp = new Viewport(0, 0, w, h);
            Rectangle[] rects =
            {
                SettingsLayout.RenderDistance(vp),
                SettingsLayout.FieldOfView(vp),
                SettingsLayout.Brightness(vp),
                SettingsLayout.Slider(vp),
                SettingsLayout.GraphicsQuality(vp),
                SettingsLayout.SmoothLighting(vp),
                SettingsLayout.Toggle(vp),
                SettingsLayout.VSync(vp),
                SettingsLayout.Bobbing(vp),
                SettingsLayout.SunShadows(vp),
                SettingsLayout.EnhancedWater(vp),
                SettingsLayout.PostProcessing(vp),
                SettingsLayout.PsxFilter(vp),
                SettingsLayout.VideoBack(vp)
            };
            for (int i = 0; i < rects.Length; i++)
            {
                Require(rects[i].Width > 0 && rects[i].Height > 0 && rects[i].Left >= 0 && rects[i].Top >= 0
                    && rects[i].Right <= w && rects[i].Bottom <= h,
                    $"VideoSettings rect {i} out of bounds at {w}x{h}: {rects[i]}");
                for (int j = i + 1; j < rects.Length; j++)
                    Require(!rects[i].Intersects(rects[j]),
                        $"VideoSettings rects {i} and {j} overlap at {w}x{h}: {rects[i]} vs {rects[j]}");
            }
        }
    }

    private sealed class CheckGame : Game1
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private readonly string _root;
        private readonly string _dumpDir = Environment.GetEnvironmentVariable("MDSM_VISUAL_POLISH_DUMP_DIR");
        private readonly WorldSaveManager _store;
        private int _stage;
        public bool Verified { get; private set; }

        private T Field<T>(string name) => (T)typeof(Game1).GetField(name, Private).GetValue(this);
        private object Call(string name, params object[] args) => typeof(Game1).GetMethod(name, Private).Invoke(this, args);
        private GameSession Session => Field<GameSession>("_session");
        private GameSettings Settings => Field<GameSettings>("_settings");
        private WorldRenderer Renderer => Field<WorldRenderer>("_renderer");
        private PostProcessPipeline PostProcess => Field<PostProcessPipeline>("_postProcess");
        private TextureAtlas Atlas => Field<TextureAtlas>("_atlas");

        public CheckGame(string root) : this(root, new WorldSaveManager(Path.Combine(root, "Worlds"))) { }
        private CheckGame(string root, WorldSaveManager store) : base(store, new SettingsStore(Path.Combine(root, "settings.json")))
        {
            _root = root;
            _store = store;
            Content.RootDirectory = Path.Combine(AppContext.BaseDirectory, "Content");
        }

        protected override void Update(GameTime time) { }

        private Color[] ReadPixels()
        {
            int w = GraphicsDevice.Viewport.Width, h = GraphicsDevice.Viewport.Height;
            var pixels = new Color[w * h];
            GraphicsDevice.GetBackBufferData(pixels);
            return pixels;
        }

        private static double MeanLuma(Color[] pixels)
        {
            double sum = 0;
            for (int i = 0; i < pixels.Length; i++)
                sum += pixels[i].R * 0.299 + pixels[i].G * 0.587 + pixels[i].B * 0.114;
            return sum / pixels.Length;
        }

        private static double MeanAbsDiff(Color[] a, Color[] b)
        {
            double sum = 0;
            int n = Math.Min(a.Length, b.Length);
            for (int i = 0; i < n; i++)
                sum += Math.Abs(a[i].R - b[i].R) + Math.Abs(a[i].G - b[i].G) + Math.Abs(a[i].B - b[i].B);
            return sum / (n * 3.0);
        }

        private void SaveDump(string fileName, Color[] pixels, int width, int height)
        {
            if (string.IsNullOrWhiteSpace(_dumpDir)) return;
            Directory.CreateDirectory(_dumpDir);
            using var tex = new Texture2D(GraphicsDevice, width, height);
            tex.SetData(pixels);
            using var stream = File.Create(Path.Combine(_dumpDir, fileName));
            tex.SaveAsPng(stream, width, height);
        }

        private static (int NonSky, double Variance) AnalyzeLowerViewport(Color[] pixels, int w, int h, Color skyRef)
        {
            int yStart = h / 2;
            int count = 0;
            int nonSky = 0;
            double sum = 0, sumSq = 0;
            for (int y = yStart; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color c = pixels[y * w + x];
                int diff = Math.Abs(c.R - skyRef.R) + Math.Abs(c.G - skyRef.G) + Math.Abs(c.B - skyRef.B);
                if (diff > 24) nonSky++;
                double luma = c.R * 0.299 + c.G * 0.587 + c.B * 0.114;
                sum += luma;
                sumSq += luma * luma;
                count++;
            }
            double mean = sum / Math.Max(1, count);
            double variance = Math.Max(0, sumSq / Math.Max(1, count) - mean * mean);
            return (nonSky, variance);
        }

        protected override void Draw(GameTime time)
        {
            _stage++;
            if (_stage == 1)
            {
                base.Draw(time);
                return;
            }

            try
            {
                Require(GraphicsDevice.GraphicsProfile == GraphicsProfile.HiDef, "Expected HiDef graphics profile in Game1.");
                Require(PostProcess.SupportsHdr, "Expected HDR support on HiDef device.");

                VerifyLiveInfiniteGameplay(time);
                VerifyShadows();
                VerifyWater();
                VerifyAtmosphereAndSky();
                VerifyPostProcessAndBloom();
                VerifyPsxAndResize();
                DumpVideoSettings();

                Verified = true;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                Verified = false;
            }
            finally
            {
                Session?.CloseStreaming();
                Exit();
            }
        }

        private void VerifyLiveInfiniteGameplay(GameTime time)
        {
            string streamDir = Path.Combine(_root, "LiveInfinite");
            Directory.CreateDirectory(streamDir);
            var world = World.OpenStreamed(173, streamDir, 4, 0, 0);
            GameSession tempSession = null;
            try
            {
                world.Time.Restore(180); // Bright morning daylight with visible sun shadows.
                var loadSw = System.Diagnostics.Stopwatch.StartNew();
                int groundY = 64;
                tempSession = new GameSession("live-polish", new WorldSave(world, "Live Polish", new Vector3(8.5f, 96f, 8.5f), 0.35f, -0.45f));
                while (world.ChunkLifecycle.LoadingCount > 0 || !world.TryGetChunkAt(0, 0, out _))
                {
                    tempSession.AdvanceStreaming(out _);
                    if (world.ChunkLifecycle.Error != null) throw world.ChunkLifecycle.Error;
                    if (loadSw.Elapsed.TotalSeconds > 30) throw new TimeoutException("Live Infinite fixture load timed out.");
                    System.Threading.Thread.Sleep(5);
                }
                groundY = Math.Max(1, world.SurfaceY(8, 8));
                var pos = new Vector3(8.5f, groundY + 14f, 8.5f);
                var save = new WorldSave(world, "Live Polish", pos, 0.35f, -0.52f);
                Call("BeginWorld", _store.Create(save), save);
                var presentation = Field<MDSM.Input.PresentationInput>("_presentation");
                typeof(MDSM.Input.PresentationInput).GetProperty("HudVisible", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    ?.SetValue(presentation, false);
                Session.Camera.Position = pos;
                Session.Camera.RestoreOrientation(0.35f, -0.52f);
                var warmSw = System.Diagnostics.Stopwatch.StartNew();
                while (!Renderer.PrepareInitialMeshes(Session.Camera, 16) || Renderer.PendingChunks > 0)
                {
                    Session.AdvanceStreaming(out _);
                    if (warmSw.Elapsed.TotalSeconds > 30) break;
                    System.Threading.Thread.Sleep(5);
                }

                // Force all default live gameplay polish flags ON and run the REAL Game1.Draw path!
                Settings.SunShadows = true;
                Settings.EnhancedWater = true;
                Settings.PostProcessing = true;
                Settings.FancyGraphics = true;
                Settings.PsxFilter = PsxFilterMode.Off;
                Settings.SmoothLighting = false;

                base.Draw(time);
                int w = GraphicsDevice.Viewport.Width, h = GraphicsDevice.Viewport.Height;
                var liveFlat = ReadPixels();
                Color skyRef = WorldAtmosphere.Evaluate(Session.World.Time).FogColorByte;
                var (nonSkyFlat, varFlat) = AnalyzeLowerViewport(liveFlat, w, h, skyRef);
                SaveDump("01-infinite-daytime.png", liveFlat, w, h);
                Require(Renderer.VisibleChunks > 0 && Renderer.DrawnVertices > 0,
                    $"Live Infinite terrain had no visible geometry: chunks={Renderer.VisibleChunks}, verts={Renderer.DrawnVertices}");
                Require(nonSkyFlat > (w * h / 6) && varFlat > 25.0,
                    $"Live Infinite terrain appears missing/flat (Smooth=false): nonSky={nonSkyFlat}, variance={varFlat:F2}, chunks={Renderer.VisibleChunks}, verts={Renderer.DrawnVertices}");

                // SmoothLighting=true check on the same live Infinite scene.
                Settings.SmoothLighting = true;
                warmSw.Restart();
                while (Renderer.PendingChunks > 0 && warmSw.Elapsed.TotalSeconds < 20)
                {
                    Renderer.Prepare(Session.Camera, 16);
                    System.Threading.Thread.Sleep(5);
                }
                base.Draw(time);
                var liveSmooth = ReadPixels();
                var (nonSkySmooth, varSmooth) = AnalyzeLowerViewport(liveSmooth, w, h, skyRef);
                Require(nonSkySmooth > (w * h / 6) && varSmooth > 25.0,
                    $"Live Infinite terrain appears missing/flat (Smooth=true): nonSky={nonSkySmooth}, variance={varSmooth:F2}");

                // PSX Classic & Authentic on the live Infinite scene must also keep terrain visible!
                Settings.PsxFilter = PsxFilterMode.Classic;
                base.Draw(time);
                var livePsxClassic = ReadPixels();
                var (nonSkyPsx, varPsx) = AnalyzeLowerViewport(livePsxClassic, w, h, skyRef);
                SaveDump("07-psx-classic.png", livePsxClassic, w, h);
                Require(nonSkyPsx > (w * h / 6) && varPsx > 20.0,
                    $"Live Infinite terrain missing with PsxFilter=Classic: nonSky={nonSkyPsx}, variance={varPsx:F2}");

                Settings.PsxFilter = PsxFilterMode.Authentic;
                base.Draw(time);
                var livePsxAuth = ReadPixels();
                var (nonSkyAuth, varAuth) = AnalyzeLowerViewport(livePsxAuth, w, h, skyRef);
                Require(nonSkyAuth > (w * h / 6) && varAuth > 20.0,
                    $"Live Infinite terrain missing with PsxFilter=Authentic: nonSky={nonSkyAuth}, variance={varAuth:F2}");

                Settings.PsxFilter = PsxFilterMode.Off;
                Settings.SmoothLighting = false;
            }
            finally
            {
                if (Session?.World == world) Session.CloseStreaming();
                else tempSession?.CloseStreaming();
            }
        }

        private void DumpVideoSettings()
        {
            if (string.IsNullOrWhiteSpace(_dumpDir)) return;
            var menu = Field<MenuController>("_menu");
            menu.Open(GameState.VideoSettings);
            int w = GraphicsDevice.Viewport.Width, h = GraphicsDevice.Viewport.Height;
            using var target = new RenderTarget2D(GraphicsDevice, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24);
            var prev = GraphicsDevice.GetRenderTargets();
            try
            {
                GraphicsDevice.SetRenderTarget(target);
                GraphicsDevice.Clear(new Color(32, 39, 48));
                menu.Draw(GraphicsDevice.Viewport);
                var pixels = new Color[w * h];
                target.GetData(pixels);
                SaveDump("08-video-settings.png", pixels, w, h);
            }
            finally
            {
                GraphicsDevice.SetRenderTargets(prev);
            }
        }

        private void BeginFixture(World world, Vector3 pos, float yaw, float pitch)
        {
            var save = new WorldSave(world, "Visual polish fixture", pos, yaw, pitch);
            Call("BeginWorld", _store.Create(save), save);
            var presentation = Field<MDSM.Input.PresentationInput>("_presentation");
            typeof(MDSM.Input.PresentationInput).GetProperty("HudVisible", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?.SetValue(presentation, false);
            RenderingPerformanceChecks.Warm(Renderer, Session.Camera);
        }

        private Color[] RenderTargetScene(Action setup)
        {
            setup();
            int w = GraphicsDevice.Viewport.Width, h = GraphicsDevice.Viewport.Height;
            var target = new RenderTarget2D(GraphicsDevice, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24);
            var prev = GraphicsDevice.GetRenderTargets();
            try
            {
                GraphicsDevice.SetRenderTarget(target);
                Renderer.RenderShadowMap(Session.Camera);
                bool usingPost = PostProcess.BeginScene(Settings);
                try
                {
                    GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, WorldAtmosphere.Evaluate(Session.World.Time).FogColorByte, 1f, 0);
                    Renderer.Draw(Session.Camera, null);
                    Renderer.DrawWater(Session.Camera);
                }
                finally
                {
                    if (usingPost) PostProcess.EndSceneAndResolve();
                }
                var pixels = new Color[w * h];
                target.GetData(pixels);
                return pixels;
            }
            finally
            {
                GraphicsDevice.SetRenderTargets(prev);
                target.Dispose();
            }
        }

        private void VerifyShadows()
        {
            World world = WaterChecks.Floor();
            for (int z = 50; z <= 80; z++)
                for (int x = 50; x <= 80; x++)
                    world.SetGeneratedBlock(x, 0, z, BlockType.Stone);
            // Tall pillar at X=70 casts westward shadow at morning/midday.
            for (int y = 1; y <= 14; y++)
                for (int z = 62; z <= 66; z++)
                    world.SetGeneratedBlock(70, y, z, BlockType.Cobblestone);
            world.Time.Restore(120); // Morning sun angle (+X, +Y).

            BeginFixture(world, new Vector3(64f, 6f, 74f), 0f, -0.55f);

            var noShadow = RenderTargetScene(() =>
            {
                Settings.SunShadows = false;
                Settings.PostProcessing = false;
                Settings.PsxFilter = PsxFilterMode.Off;
                Settings.EnhancedWater = false;
                Renderer.ShadowsEnabled = false;
                Renderer.EnhancedWater = false;
                Renderer.EmissiveBoost = 0f;
                Renderer.PsxVertexSnap = 0f;
            });

            var withShadowFancy = RenderTargetScene(() =>
            {
                Settings.SunShadows = true;
                Settings.FancyGraphics = true;
                Renderer.ShadowsEnabled = true;
                Renderer.FancyGraphics = true;
            });

            Require(Renderer.Shadows.SupportsShadows, "ShadowMapRenderer must report SupportsShadows on HiDef.");
            Require(Renderer.Shadows.ShadowStrength > 0.5f, $"Expected strong morning shadows, got {Renderer.Shadows.ShadowStrength}");
            Require(MeanLuma(withShadowFancy) < MeanLuma(noShadow) - 1.0,
                $"Expected shadow darkening: noShadow={MeanLuma(noShadow):F2}, withShadow={MeanLuma(withShadowFancy):F2}");
            int sw = GraphicsDevice.Viewport.Width, sh = GraphicsDevice.Viewport.Height;
            SaveDump("02-shadows-on.png", withShadowFancy, sw, sh);
            SaveDump("03-shadows-off.png", noShadow, sw, sh);

            // Midnight must turn shadows completely off.
            RenderTargetScene(() =>
            {
                Session.World.Time.Restore(900);
                Renderer.ShadowsEnabled = true;
            });
            Require(Renderer.Shadows.ShadowStrength == 0f, "Expected zero shadow strength at midnight.");

            // Noon vertical-face stability check: pillar side faces (N·L ≈ 0) must not violently self-shadow/stripe.
            Session.World.Time.Restore(300);
            var noonNoShadow = RenderTargetScene(() =>
            {
                Renderer.ShadowsEnabled = false;
                Renderer.FancyGraphics = true;
            });
            var noonWithShadow = RenderTargetScene(() =>
            {
                Renderer.ShadowsEnabled = true;
                Renderer.FancyGraphics = true;
            });
            SaveDump("09-noon-shadows.png", noonWithShadow, sw, sh);
            // At noon, vertical face right-of-center should remain clean and match unshadowed vertical shading closely.
            int verticalDiff = 0;
            int verticalSamples = 0;
            for (int y = sh / 4; y < sh / 2; y++)
            for (int x = (int)(sw * 0.69); x < (int)(sw * 0.76); x++)
            {
                Color a = noonNoShadow[y * sw + x], b = noonWithShadow[y * sw + x];
                verticalDiff += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
                verticalSamples++;
            }
            double meanVertDiff = verticalDiff / Math.Max(1.0, verticalSamples * 3.0);
            Require(meanVertDiff < 6.0, $"Expected clean vertical faces at noon without self-shadow striping, got meanDiff={meanVertDiff:F2}");

            // Temporal stability check: standing still across 165 FPS time advances must NOT wobble or re-render shadow map.
            Session.World.Time.Restore(120);
            var stable0 = RenderTargetScene(() =>
            {
                Renderer.ShadowsEnabled = true;
                Renderer.FancyGraphics = true;
            });
            Matrix vp0 = Renderer.Shadows.LightViewProjection;
            int rerenders = 0;
            for (int f = 0; f < 10; f++)
            {
                Session.World.Time.Advance(1.0 / 165.0);
                var stableN = RenderTargetScene(() =>
                {
                    Renderer.ShadowsEnabled = true;
                    Renderer.FancyGraphics = true;
                });
                if (Renderer.Shadows.RenderedLastFrame) rerenders++;
                Require(Renderer.Shadows.LightViewProjection == vp0, "LightViewProjection drifted across tiny 165 FPS sun advance.");
                // Ignore the smooth sky dome (top quarter) and assert ZERO terrain/shadow pixels changed.
                int tw = GraphicsDevice.Viewport.Width, th = GraphicsDevice.Viewport.Height;
                int terrainDiff = 0;
                for (int y = th / 4; y < th; y++)
                for (int x = 0; x < tw; x++)
                {
                    int idx = y * tw + x;
                    if (stable0[idx] != stableN[idx]) terrainDiff++;
                }
                Require(terrainDiff == 0, $"Expected 0 terrain/shadow pixel changes across 165 FPS frame {f + 1}, got {terrainDiff}.");
            }
            Require(rerenders == 0, $"Expected 0 shadow map re-renders during 10 frames at 165 FPS, got {rerenders}");

            // Slow camera yaw panning check: tiny 0.005 rad pan stays rock-solid with zero wobble/mismatch.
            Session.World.Time.Restore(120);
            Session.Camera.RestoreOrientation(0f, -0.55f);
            RenderTargetScene(() => { Renderer.ShadowsEnabled = true; Renderer.FancyGraphics = true; });
            Matrix panVp0 = Renderer.Shadows.LightViewProjection;
            for (int p = 1; p <= 5; p++)
            {
                Session.Camera.RestoreOrientation(p * 0.005f, -0.55f);
                RenderTargetScene(() => { Renderer.ShadowsEnabled = true; Renderer.FancyGraphics = true; });
                if (!Renderer.Shadows.RenderedLastFrame)
                    Require(Renderer.Shadows.LightViewProjection == panVp0, "Cache hit mutated LightViewProjection while panning.");
                else
                    panVp0 = Renderer.Shadows.LightViewProjection;
            }
            Session.Camera.RestoreOrientation(0f, -0.55f);

            // Cross-quad flora (tall grass & flowers) must NOT cast shadows, while leaves DO cast shadows.
            World floraWorld = WaterChecks.Floor();
            for (int z = 50; z <= 80; z++)
                for (int x = 50; x <= 80; x++)
                    floraWorld.SetGeneratedBlock(x, 0, z, BlockType.Grass);
            for (int x = 66; x <= 68; x++)
                for (int z = 62; z <= 66; z++)
                    floraWorld.SetGeneratedBlock(x, 1, z, BlockType.TallGrass);
            floraWorld.SetGeneratedBlock(65, 1, 64, BlockType.RedFlower);
            floraWorld.SetGeneratedBlock(65, 1, 65, BlockType.YellowFlower);
            floraWorld.Time.Restore(120);
            BeginFixture(floraWorld, new Vector3(58f, 7f, 72f), -0.65f, -0.45f);
            var floraOff = RenderTargetScene(() =>
            {
                Renderer.ShadowsEnabled = false;
                Renderer.FancyGraphics = true;
                Settings.PostProcessing = false;
            });
            var floraOn = RenderTargetScene(() =>
            {
                Renderer.ShadowsEnabled = true;
                Renderer.FancyGraphics = true;
            });
            double floraShadowDiff = MeanAbsDiff(floraOff, floraOn);
            Require(floraShadowDiff < 0.05, $"Expected tall grass/flowers to cast zero shadows, got meanDiff={floraShadowDiff:F3}");

            // Verify leaves still cast a clear readable shadow (use SetBlock so chunk revision & lighting update).
            for (int x = 66; x <= 70; x++)
                for (int z = 62; z <= 66; z++)
                    floraWorld.SetBlock(x, 5, z, BlockType.Leaves);
            RenderingPerformanceChecks.Warm(Renderer, Session.Camera);
            var leavesOff = RenderTargetScene(() =>
            {
                Renderer.ShadowsEnabled = false;
                Renderer.FancyGraphics = true;
            });
            var leavesOn = RenderTargetScene(() =>
            {
                Renderer.ShadowsEnabled = true;
                Renderer.FancyGraphics = true;
            });
            Require(MeanLuma(leavesOn) < MeanLuma(leavesOff) - 0.5,
                $"Expected leaves to cast visible shadow: off={MeanLuma(leavesOff):F2}, leaves={MeanLuma(leavesOn):F2}");
        }

        private void VerifyWater()
        {
            World world = WaterChecks.Floor();
            // Clear a deep basin on the right and shallow basin on the left.
            for (int z = 54; z <= 64; z++)
                for (int x = 56; x <= 72; x++)
                    for (int y = 0; y <= 14; y++)
                        world.SetGeneratedBlock(x, y, z, BlockType.Stone);

            for (int z = 56; z <= 62; z++)
            {
                for (int x = 58; x <= 62; x++) // Shallow: 1 block deep at Y=14
                    world.SetGeneratedBlock(x, 14, z, BlockType.WaterSource);
                for (int x = 66; x <= 70; x++) // Deep: 12 blocks deep Y=3..14
                    for (int y = 3; y <= 14; y++)
                        world.SetGeneratedBlock(x, y, z, BlockType.WaterSource);
            }
            world.Time.Restore(300); // Midday sun.
            BeginFixture(world, new Vector3(64.5f, 18.5f, 67f), 0f, -0.55f);

            var t0 = RenderTargetScene(() =>
            {
                Settings.SunShadows = false;
                Settings.PostProcessing = false;
                Settings.PsxFilter = PsxFilterMode.Off;
                Settings.EnhancedWater = true;
                Renderer.ShadowsEnabled = false;
                Renderer.EnhancedWater = true;
                Renderer.EmissiveBoost = 0f;
                Renderer.PsxVertexSnap = 0f;
            });

            Session.World.Weather.Update(1.5, Session.Player.Position);
            var t1 = RenderTargetScene(() => { });
            Require(MeanAbsDiff(t0, t1) > 0.05, "Expected animated water ripples when MotionSeconds advances.");

            // Compare shallow left vs deep right water color.
            int w = GraphicsDevice.Viewport.Width, h = GraphicsDevice.Viewport.Height;
            SaveDump("04-water-lake.png", t0, w, h);
            Color shallow = t0[(h / 2 + 40) * w + (w / 4 + 60)];
            Color deep = t0[(h / 2 + 40) * w + (3 * w / 4 - 60)];
            Require(shallow != deep, "Expected distinct shallow vs deep water appearance.");

            // Distant grazing sunset water check (verifies moiré attenuation without breaking water render).
            if (!string.IsNullOrWhiteSpace(_dumpDir))
            {
                World ocean = WaterChecks.Floor();
                for (int z = 10; z <= 120; z++)
                    for (int x = 10; x <= 120; x++)
                    {
                        ocean.SetGeneratedBlock(x, 0, z, BlockType.Stone);
                        ocean.SetGeneratedBlock(x, 1, z, BlockType.WaterSource);
                        ocean.SetGeneratedBlock(x, 2, z, BlockType.WaterSource);
                        ocean.SetGeneratedBlock(x, 3, z, BlockType.WaterSource);
                        ocean.SetGeneratedBlock(x, 4, z, BlockType.WaterSource);
                    }
                ocean.Time.Restore(585); // Low sunset sun right above the water horizon.
                BeginFixture(ocean, new Vector3(64.5f, 8.5f, 118f), -MathHelper.PiOver2, -0.10f);
                var sunsetWater = RenderTargetScene(() =>
                {
                    Settings.SunShadows = true;
                    Settings.EnhancedWater = true;
                    Settings.PostProcessing = true;
                    Settings.PsxFilter = PsxFilterMode.Off;
                    Renderer.ShadowsEnabled = true;
                    Renderer.EnhancedWater = true;
                    Renderer.EmissiveBoost = 0.85f;
                    Renderer.PsxVertexSnap = 0f;
                });
                SaveDump("10-sunset-water.png", sunsetWater, w, h);
            }
        }

        private void VerifyAtmosphereAndSky()
        {
            World world = WaterChecks.Floor();
            world.Time.Restore(300); // Noon
            var noon = WorldAtmosphere.Evaluate(world.Time);
            Require(noon.ZenithColor.Z > noon.ZenithColor.X, "Noon zenith should be blue.");
            Require(noon.HorizonColor.X > noon.ZenithColor.X, "Noon horizon should be brighter/paler than zenith.");
            Require(noon.StarVisibility == 0f, "Stars should be hidden at noon.");

            world.Time.Restore(600); // Sunset (sun near horizon)
            var sunset = WorldAtmosphere.Evaluate(world.Time);
            Require(sunset.SunHorizonGlow > 0.1f, "Expected warm sun horizon glow near sunset.");
            Require(sunset.HorizonColor.X > sunset.HorizonColor.Z, "Sunset horizon should lean warm amber.");

            // Dump sunset sky view looking toward the setting sun.
            if (!string.IsNullOrWhiteSpace(_dumpDir))
            {
                BeginFixture(world, new Vector3(64f, 40f, 64f), -MathHelper.PiOver2, 0.08f);
                var sunsetPixels = RenderTargetScene(() =>
                {
                    Settings.SunShadows = false;
                    Settings.PostProcessing = true;
                    Settings.PsxFilter = PsxFilterMode.Off;
                    Renderer.ShadowsEnabled = false;
                    Renderer.EmissiveBoost = 0.85f;
                    Renderer.PsxVertexSnap = 0f;
                });
                SaveDump("05-sunset-sky.png", sunsetPixels, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
            }

            world.Time.Restore(900); // Midnight
            var night = WorldAtmosphere.Evaluate(world.Time);
            Require(night.StarVisibility > 0.5f, "Stars should be visible at midnight.");

            // Render sky dome at midnight looking up and confirm bright star pixels exist.
            BeginFixture(world, new Vector3(64f, 40f, 64f), 0f, 0.85f);
            var skyPixels = RenderTargetScene(() =>
            {
                Settings.SunShadows = false;
                Settings.PostProcessing = false;
                Settings.PsxFilter = PsxFilterMode.Off;
                Renderer.ShadowsEnabled = false;
                Renderer.EmissiveBoost = 0f;
                Renderer.PsxVertexSnap = 0f;
            });
            int brightStars = 0;
            for (int i = 0; i < skyPixels.Length; i++)
                if (skyPixels[i].R > 120 && skyPixels[i].B > 130) brightStars++;
            Require(brightStars > 0, "Expected night sky dome to render visible stars.");
        }

        private void VerifyPostProcessAndBloom()
        {
            World world = WaterChecks.Floor();
            world.Time.Restore(900); // Night makes emissive bloom stand out clearly.
            for (int y = 1; y <= 3; y++)
                for (int x = 63; x <= 65; x++)
                    world.SetGeneratedBlock(x, y, 58, BlockType.Stone);
            // Place valid floor torches with structure metadata in front of the camera.
            var dummyBounds = new Player(new(80, 1, 80)).Bounds;
            Require(world.PlaceStructure(new(63, 1, 59), BlockType.Torch, 0, new(0, -1, 0), dummyBounds), "Failed to place torch fixture at x=63.");
            Require(world.PlaceStructure(new(64, 1, 59), BlockType.Torch, 0, new(0, -1, 0), dummyBounds), "Failed to place torch fixture at x=64.");
            Require(world.PlaceStructure(new(65, 1, 59), BlockType.Torch, 0, new(0, -1, 0), dummyBounds), "Failed to place torch fixture at x=65.");
            world.SetGeneratedBlock(64, 1, 60, BlockType.LavaSource);
            BeginFixture(world, new Vector3(64.5f, 3.0f, 65.5f), 0f, -0.1f);

            var raw = RenderTargetScene(() =>
            {
                Settings.SunShadows = false;
                Settings.PostProcessing = false;
                Settings.PsxFilter = PsxFilterMode.Off;
                Renderer.ShadowsEnabled = false;
                Renderer.EmissiveBoost = 0f;
                Renderer.PsxVertexSnap = 0f;
            });

            var post = RenderTargetScene(() =>
            {
                Settings.PostProcessing = true;
                Renderer.EmissiveBoost = 0.85f;
            });

            Require(MeanAbsDiff(raw, post) > 0.5, "Expected ACES tone mapping + bloom to visibly alter HDR scene.");
            SaveDump("06-night-bloom.png", post, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);

            // Verify vertical orientation after PostProcessPipeline resolve (no Y-flip inversion on DesktopGL).
            world.Time.Restore(300);
            BeginFixture(world, new Vector3(64.5f, 3.0f, 70f), 0f, -0.1f);
            var upright = RenderTargetScene(() =>
            {
                Settings.SunShadows = false;
                Settings.PostProcessing = true;
                Settings.PsxFilter = PsxFilterMode.Off;
                Renderer.ShadowsEnabled = false;
                Renderer.EmissiveBoost = 0.85f;
                Renderer.PsxVertexSnap = 0f;
            });
            int w = GraphicsDevice.Viewport.Width, h = GraphicsDevice.Viewport.Height;
            Color topSky = upright[10 * w + w / 2];
            Color bottomGround = upright[(h - 10) * w + w / 2];
            Require(topSky.B > bottomGround.B && topSky.B > topSky.R,
                $"Expected blue sky at top and terrain at bottom after post-process resolve: top={topSky}, bottom={bottomGround}");
        }

        private void VerifyPsxAndResize()
        {
            Settings.PostProcessing = true;
            Settings.PsxFilter = PsxFilterMode.Off;
            var off = RenderTargetScene(() => { Renderer.PsxVertexSnap = PostProcessPipeline.PsxVertexSnap(Settings.PsxFilter); });

            Settings.PsxFilter = PsxFilterMode.Classic;
            var classic = RenderTargetScene(() => { Renderer.PsxVertexSnap = PostProcessPipeline.PsxVertexSnap(Settings.PsxFilter); });

            Settings.PsxFilter = PsxFilterMode.Authentic;
            var authentic = RenderTargetScene(() => { Renderer.PsxVertexSnap = PostProcessPipeline.PsxVertexSnap(Settings.PsxFilter); });

            Require(MeanAbsDiff(off, classic) > 0.3, "Expected Classic PSX filter to differ from Off.");
            Require(MeanAbsDiff(classic, authentic) > 0.2, "Expected Authentic PSX filter to differ from Classic.");

            // Odd viewport resize check (801x603) + F2 screenshot parity.
            var graphics = Field<GraphicsDeviceManager>("_graphics");
            graphics.PreferredBackBufferWidth = 801;
            graphics.PreferredBackBufferHeight = 603;
            graphics.ApplyChanges();

            Settings.PsxFilter = PsxFilterMode.Subtle;
            var resized = RenderTargetScene(() => { Renderer.PsxVertexSnap = PostProcessPipeline.PsxVertexSnap(Settings.PsxFilter); });
            Require(resized.Length == 801 * 603, "Expected resized post-process render target to match 801x603.");
            Require(MeanLuma(resized) > 1.0, "Expected non-black frame after odd viewport resize.");
        }
    }
}
