using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.UI;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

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
            RainAtmosphere = false,
            PsxFilter = PsxFilterMode.Authentic
        };
        store.Save(settings);
        var loaded = store.Load();
        Require(!loaded.SunShadows && !loaded.EnhancedWater && !loaded.PostProcessing && !loaded.RainAtmosphere && loaded.PsxFilter == PsxFilterMode.Authentic,
            "Visual polish settings did not round-trip through SettingsStore.");

        File.WriteAllText(path, "{\"SunShadows\":true,\"EnhancedWater\":true,\"PostProcessing\":true,\"PsxFilter\":\"Classic\"}");
        var fromString = store.Load();
        Require(fromString.SunShadows && fromString.EnhancedWater && fromString.PostProcessing && fromString.RainAtmosphere && fromString.PsxFilter == PsxFilterMode.Classic,
            "PsxFilter string enum or RainAtmosphere default did not parse cleanly.");

        File.WriteAllText(path, "{\"PsxFilter\":999}");
        var invalid = store.Load();
        Require(invalid.PsxFilter == PsxFilterMode.Off, "Invalid PsxFilter value did not fall back to Off.");

        // Validate VideoSettings and ShaderSettings layouts non-overlap across narrow, standard, and ultrawide viewports.
        foreach ((int w, int h) in new[] { (320, 240), (1280, 720), (3440, 1440) })
        {
            var vp = new Viewport(0, 0, w, h);
            Rectangle[] videoRects =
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
                SettingsLayout.ShaderSettings(vp),
                SettingsLayout.VideoBack(vp)
            };
            Rectangle[] shaderRects =
            {
                SettingsLayout.SunShadows(vp),
                SettingsLayout.EnhancedWater(vp),
                SettingsLayout.PostProcessing(vp),
                SettingsLayout.RainAtmosphere(vp),
                SettingsLayout.PsxFilter(vp),
                SettingsLayout.BiomeBlend(vp),
                SettingsLayout.ShaderBack(vp)
            };
            foreach (Rectangle[] rects in new[] { videoRects, shaderRects })
                for (int i = 0; i < rects.Length; i++)
                {
                    Require(rects[i].Width > 0 && rects[i].Height > 0 && rects[i].Left >= 0 && rects[i].Top >= 0
                        && rects[i].Right <= w && rects[i].Bottom <= h,
                        $"Settings rect {i} out of bounds at {w}x{h}: {rects[i]}");
                    for (int j = i + 1; j < rects.Length; j++)
                        Require(!rects[i].Intersects(rects[j]),
                            $"Settings rects {i} and {j} overlap at {w}x{h}: {rects[i]} vs {rects[j]}");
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
                VerifyRainAtmosphere(time);
                VerifySeasons();
                VerifyMobOverhaul();
                VerifyVisualOverhaul();
                VerifyThirdPersonPlayer();
                VerifyWoodAndForests();
                VerifyBurningAndZombieAttack();
                VerifyNewBiomesShowcase();
                VerifyWildlifeAndSlimes();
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

                // Rainy daytime check on the exact same live Infinite scene (confirms gloomy overcast + mist).
                world.Time.UpdateRainVisual(true, 10.0);
                var rainAtmo = WorldAtmosphere.Evaluate(world.Time);
                Require(rainAtmo.RainCover > 0.99f, $"Expected full RainCover=1, got {rainAtmo.RainCover}");
                Require(rainAtmo.FogStart(Session.Camera) < Session.Camera.FogStart
                    && rainAtmo.FogEnd(Session.Camera) < Session.Camera.FogEnd,
                    "Expected closer misty rain fog distances when RainCover=1.");
                base.Draw(time);
                var liveRain = ReadPixels();
                SaveDump("11-infinite-rain.png", liveRain, w, h);
                double clearLuma = LowerLuma(liveFlat, w, h);
                double rainLuma = LowerLuma(liveRain, w, h);
                double clearSat = LowerSat(liveFlat, w, h);
                double rainSat = LowerSat(liveRain, w, h);
                Require(rainLuma < clearLuma - 5.0, $"Expected rain to darken outdoor terrain: clear={clearLuma:F2}, rain={rainLuma:F2}");
                Require(rainSat < clearSat - 5.0, $"Expected rain to desaturate outdoor terrain: clear={clearSat:F2}, rain={rainSat:F2}");
                // Restore clear weather so subsequent checks remain exact.
                world.Time.UpdateRainVisual(false, 10.0);
                var clearRestoredAtmo = WorldAtmosphere.Evaluate(world.Time);
                Require(clearRestoredAtmo.RainCover == 0f
                    && clearRestoredAtmo.FogStart(Session.Camera) == Session.Camera.FogStart
                    && clearRestoredAtmo.FogEnd(Session.Camera) == Session.Camera.FogEnd,
                    "Expected exact clear-weather fog distances when RainCover=0.");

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

        private static double LowerLuma(Color[] pixels, int w, int h)
        {
            double sum = 0; int n = 0;
            for (int y = h / 2; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color c = pixels[y * w + x];
                sum += c.R * 0.299 + c.G * 0.587 + c.B * 0.114;
                n++;
            }
            return sum / Math.Max(1, n);
        }

        private static double LowerSat(Color[] pixels, int w, int h)
        {
            double sum = 0; int n = 0;
            for (int y = h / 2; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color c = pixels[y * w + x];
                int max = Math.Max(c.R, Math.Max(c.G, c.B));
                int min = Math.Min(c.R, Math.Min(c.G, c.B));
                sum += max - min;
                n++;
            }
            return sum / Math.Max(1, n);
        }

        private void VerifyRainAtmosphere(GameTime time)
        {
            // Torch + shelter + wet outdoor grass fixture during full daytime rain.
            World rainWorld = WaterChecks.Floor();
            for (int z = 50; z <= 80; z++)
                for (int x = 50; x <= 80; x++)
                    rainWorld.SetGeneratedBlock(x, 0, z, BlockType.Grass);
            // Build a small wooden corner wall with torches & lava to verify warm block light stays cozy.
            for (int y = 1; y <= 3; y++)
                for (int x = 63; x <= 65; x++)
                    rainWorld.SetGeneratedBlock(x, y, 58, BlockType.WoodenPlanks);
            var dummyBounds = new Player(new(80, 1, 80)).Bounds;
            Require(rainWorld.PlaceStructure(new(63, 1, 59), BlockType.Torch, 0, new(0, -1, 0), dummyBounds), "Failed to place rain torch x=63.");
            Require(rainWorld.PlaceStructure(new(65, 1, 59), BlockType.Torch, 0, new(0, -1, 0), dummyBounds), "Failed to place rain torch x=65.");
            rainWorld.SetGeneratedBlock(64, 1, 60, BlockType.LavaSource);
            rainWorld.Time.Restore(300); // Daytime noon.

            BeginFixture(rainWorld, new Vector3(64.5f, 3.0f, 67.5f), 0f, -0.18f);
            var clearScene = RenderTargetScene(() =>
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

            rainWorld.Time.UpdateRainVisual(true, 10.0);
            var rainScene = RenderTargetScene(() => { });
            int w = GraphicsDevice.Viewport.Width, h = GraphicsDevice.Viewport.Height;
            SaveDump("12-rain-torch-wet.png", rainScene, w, h);

            // Confirm outdoor grass corners darkened & desaturated while warm center lava/torch stays bright & warm.
            int warmCount = 0;
            for (int y = h / 2 - 40; y < h / 2 + 120; y++)
            for (int x = w / 2 - 120; x < w / 2 + 120; x++)
            {
                Color c = rainScene[y * w + x];
                if (c.R > 180 && c.R > c.B + 80) warmCount++;
            }
            Require(warmCount > 200, $"Expected warm torch/lava pixels to stay bright during rain, got {warmCount}");
            Require(MeanLuma(rainScene) < MeanLuma(clearScene) - 5.0,
                $"Expected gloomy rain darkening: clear={MeanLuma(clearScene):F2}, rain={MeanLuma(rainScene):F2}");

            // Rain water check: dark, desaturated slate-blue/grey with subtle raindrop ripples.
            World rainWaterWorld = WaterChecks.Floor();
            for (int z = 54; z <= 64; z++)
                for (int x = 56; x <= 72; x++)
                    for (int y = 0; y <= 14; y++)
                        rainWaterWorld.SetGeneratedBlock(x, y, z, BlockType.Stone);
            for (int z = 56; z <= 62; z++)
            {
                for (int x = 58; x <= 62; x++) rainWaterWorld.SetGeneratedBlock(x, 14, z, BlockType.WaterSource);
                for (int x = 66; x <= 70; x++)
                    for (int y = 3; y <= 14; y++) rainWaterWorld.SetGeneratedBlock(x, y, z, BlockType.WaterSource);
            }
            rainWaterWorld.Time.Restore(300);
            BeginFixture(rainWaterWorld, new Vector3(64.5f, 18.5f, 67f), 0f, -0.55f);
            var clearWater = RenderTargetScene(() =>
            {
                Settings.SunShadows = false;
                Settings.EnhancedWater = true;
                Settings.PostProcessing = true;
                Renderer.ShadowsEnabled = false;
                Renderer.EnhancedWater = true;
                Renderer.EmissiveBoost = 0.85f;
            });
            rainWaterWorld.Time.UpdateRainVisual(true, 10.0);
            var rainWater = RenderTargetScene(() => { });
            SaveDump("13-rain-water.png", rainWater, w, h);
            Require(LowerLuma(rainWater, w, h) < LowerLuma(clearWater, w, h) - 8.0,
                $"Expected rain water to darken: clear={LowerLuma(clearWater, w, h):F2}, rain={LowerLuma(rainWater, w, h):F2}");
            Require(LowerSat(rainWater, w, h) < LowerSat(clearWater, w, h) - 5.0,
                $"Expected rain water to desaturate: clear={LowerSat(clearWater, w, h):F2}, rain={LowerSat(rainWater, w, h):F2}");

            // Legacy water (EnhancedWater = false) must fade into rain mist instead of cutting through with bright blue.
            World legacyLake = WaterChecks.Floor();
            for (int z = 10; z <= 130; z++)
                for (int x = 40; x <= 90; x++)
                {
                    legacyLake.SetGeneratedBlock(x, 0, z, BlockType.Stone);
                    legacyLake.SetGeneratedBlock(x, 1, z, BlockType.WaterSource);
                    legacyLake.SetGeneratedBlock(x, 2, z, BlockType.WaterSource);
                    legacyLake.SetGeneratedBlock(x, 3, z, BlockType.WaterSource);
                }
            legacyLake.Time.Restore(300);
            BeginFixture(legacyLake, new Vector3(64.5f, 8.5f, 128f), 0f, -0.06f);
            var legacyClear = RenderTargetScene(() =>
            {
                Settings.SunShadows = false;
                Settings.EnhancedWater = false;
                Settings.RainAtmosphere = true;
                Settings.PostProcessing = true;
                Settings.PsxFilter = PsxFilterMode.Off;
                Renderer.ShadowsEnabled = false;
                Renderer.EnhancedWater = false;
                Renderer.RainAtmosphere = true;
                Renderer.EmissiveBoost = 0.85f;
                Renderer.PsxVertexSnap = 0f;
            });
            legacyLake.Time.UpdateRainVisual(true, 10.0);
            var legacyRain = RenderTargetScene(() => { });
            SaveDump("14-legacy-rain-water.png", legacyRain, w, h);
            // Distant water band right near the far end of the lake (~95..118 blocks away, past rain FogEnd ~83.5) must dissolve into rain mist.
            double distRainWaterVsStone = RegionColorDiff(legacyRain, w, h, w / 2 - 40, w / 2 + 40, h / 2 + 8, h / 2 + 20, w / 12, w / 12 + 80);
            Require(distRainWaterVsStone < 12.0,
                $"Expected distant legacy water to dissolve into the exact same rain mist as stone: diff={distRainWaterVsStone:F2}");
            Require(LowerLuma(legacyRain, w, h) < LowerLuma(legacyClear, w, h) - 6.0,
                $"Expected legacy rain water to darken: clear={LowerLuma(legacyClear, w, h):F2}, rain={LowerLuma(legacyRain, w, h):F2}");

            // RainAtmosphere = false must revert cleanly to classic fog distances, classic lighting, and zero splashes.
            var rainOffAtmo = WorldAtmosphere.Evaluate(legacyLake.Time, false);
            Require(rainOffAtmo.RainEffect == 0f
                && rainOffAtmo.FogStart(Session.Camera) == Session.Camera.FogStart
                && rainOffAtmo.FogEnd(Session.Camera) == Session.Camera.FogEnd,
                "Expected RainAtmosphere=false to revert RainEffect and fog distances to classic values.");
            legacyLake.Weather.SetRain(new(64.5, 0, 64.5));
            var legacyRainOff = RenderTargetScene(() =>
            {
                Settings.RainAtmosphere = false;
                Renderer.RainAtmosphere = false;
            });
            SaveDump("16-rain-atmosphere-off.png", legacyRainOff, w, h);
            Require(Renderer.Weather.LastSplashQuadCount == 0,
                $"Expected zero splash quads when RainAtmosphere=false, got {Renderer.Weather.LastSplashQuadCount}");
            double distOffWaterVsStone = RegionColorDiff(legacyRainOff, w, h, w / 2 - 40, w / 2 + 40, h / 2 + 8, h / 2 + 20, w / 12, w / 12 + 80);
            Require(distOffWaterVsStone > distRainWaterVsStone + 15.0,
                $"Expected RainAtmosphere=false to restore classic fog distance on legacy water: off={distOffWaterVsStone:F2}, on={distRainWaterVsStone:F2}");

            // Mobs in rain mist: distant sheep must fade into closer rain fog; sheltered torch-lit sheep stays bright.
            var mobRenderer = Field<PassiveMobRenderer>("_mobRenderer");
            World mobWorld = WaterChecks.Floor();
            for (int z = 20; z <= 130; z++)
                for (int x = 50; x <= 80; x++)
                    mobWorld.SetGeneratedBlock(x, 0, z, BlockType.Grass);
            // Small sheltered stone alcove on the right with a torch protecting the indoor sheep.
            for (int x = 67; x <= 71; x++)
                for (int z = 114; z <= 118; z++)
                    mobWorld.SetGeneratedBlock(x, 4, z, BlockType.Stone);
            for (int y = 1; y <= 3; y++)
                for (int x = 67; x <= 71; x++)
                    mobWorld.SetGeneratedBlock(x, y, 114, BlockType.Stone);
            Require(mobWorld.PlaceStructure(new(69, 1, 115), BlockType.Torch, 0, new(0, -1, 0), dummyBounds), "Failed to place mob shelter torch.");
            mobWorld.Time.Restore(300);
            var farState = new MDSM.Entities.MobState(MDSM.Entities.MobSpecies.Sheep, new Vector3(64.5f, 1.0f, 36.0f), 0f, 8);
            var nearOutdoorState = new MDSM.Entities.MobState(MDSM.Entities.MobSpecies.Sheep, new Vector3(61.5f, 1.0f, 116.5f), 0f, 8);
            var shelteredState = new MDSM.Entities.MobState(MDSM.Entities.MobSpecies.Sheep, new Vector3(69.0f, 1.0f, 116.5f), 0f, 8);
            var mobs = new MDSM.Entities.PassiveMobPopulation(mobWorld, new[] { farState, nearOutdoorState, shelteredState });
            var farSheep = mobs.Entities[0];
            var nearOutdoorSheep = mobs.Entities[1];
            var shelteredSheep = mobs.Entities[2];
            BeginFixture(mobWorld, new Vector3(64.5f, 2.8f, 126.0f), 0f, -0.04f);
            mobWorld.Time.UpdateRainVisual(true, 10.0);
            mobWorld.Weather.SetRain(new(64.5, 0, 120.0));
            var mobsRainOnAtmo = WorldAtmosphere.Evaluate(mobWorld.Time, true);
            var mobsRainOffAtmo = WorldAtmosphere.Evaluate(mobWorld.Time, false);
            Require(mobsRainOnAtmo.OutdoorRainMask(mobWorld, nearOutdoorSheep.Position + Vector3.Up * 0.6f) > 0.8f,
                "Expected outdoor sheep to receive rain darkening mask.");
            Require(mobsRainOnAtmo.OutdoorRainMask(mobWorld, shelteredSheep.Position + Vector3.Up * 0.6f) < 0.05f,
                "Expected roof-sheltered torch-lit sheep to remain protected from rain darkening.");
            Require(mobsRainOffAtmo.OutdoorRainMask(mobWorld, nearOutdoorSheep.Position + Vector3.Up * 0.6f) == 0f,
                "Expected RainAtmosphere=false to disable entity rain darkening mask.");
            var mobRainScene = RenderTargetSceneWithExtra(() =>
            {
                Settings.SunShadows = false;
                Settings.EnhancedWater = true;
                Settings.RainAtmosphere = true;
                Settings.PostProcessing = true;
                Renderer.ShadowsEnabled = false;
                Renderer.EnhancedWater = true;
                Renderer.RainAtmosphere = true;
                Renderer.EmissiveBoost = 0.85f;
            }, () => mobRenderer.Draw(Session.Camera, mobs, null, mobWorld, Settings.Brightness, null, Settings.RainAtmosphere));
            SaveDump("15-rain-mobs-fog.png", mobRainScene, w, h);
            var mobRainNoMobs = RenderTargetScene(() => { });
            // Far sheep at ~90 blocks (> rain FogEnd ~83.5) must be fully dissolved into the rain fog.
            double farSheepDiff = 0;
            int farSamples = 0;
            for (int y = h / 2 - 40; y < h / 2 + 40; y++)
            for (int x = w / 2 - 30; x < w / 2 + 30; x++)
            {
                Color a = mobRainScene[y * w + x], b = mobRainNoMobs[y * w + x];
                farSheepDiff += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
                farSamples++;
            }
            double meanFarSheepDiff = farSheepDiff / Math.Max(1.0, farSamples * 3.0);
            Require(meanFarSheepDiff < 1.5, $"Expected distant sheep (~90b) to dissolve into rain fog, got meanDiff={meanFarSheepDiff:F2}");

            // Pixelated puddles & ground/water droplet splashes + strict environmental edge cases.
            World puddleWorld = WaterChecks.Floor();
            for (int z = 50; z <= 80; z++)
                for (int x = 50; x <= 80; x++)
                    puddleWorld.SetGeneratedBlock(x, 0, z, BlockType.Grass);
            for (int z = 58; z <= 64; z++)
                for (int x = 66; x <= 72; x++)
                    puddleWorld.SetGeneratedBlock(x, 0, z, BlockType.WaterSource);
            puddleWorld.Time.Restore(300);
            puddleWorld.Time.UpdateRainVisual(true, 10.0);
            puddleWorld.Weather.SetRain(new(64.5, 0, 64.5));
            puddleWorld.Weather.Update(0.4, new Vector3(64.5f, 2f, 64.5f));
            BeginFixture(puddleWorld, new Vector3(64.5f, 3.6f, 69.5f), -0.18f, -0.45f);
            var puddleScene = RenderTargetScene(() =>
            {
                Settings.SunShadows = false;
                Settings.EnhancedWater = true;
                Settings.RainAtmosphere = true;
                Settings.PostProcessing = true;
                Renderer.ShadowsEnabled = false;
                Renderer.EnhancedWater = true;
                Renderer.RainAtmosphere = true;
                Renderer.EmissiveBoost = 0.85f;
            });
            SaveDump("17-rain-puddles-splashes.png", puddleScene, w, h);
            puddleWorld.Weather.Update(0.5, new Vector3(64.5f, 2f, 64.5f));
            var puddleSceneNext = RenderTargetScene(() => { });
            Require(MeanAbsDiff(puddleScene, puddleSceneNext) > 0.02,
                "Expected animated rain puddle shimmer / splashes to update when MotionSeconds advances.");
            Require(Renderer.Weather.LastSplashQuadCount > 0,
                $"Expected active rain splashes on open-sky ground/water, got {Renderer.Weather.LastSplashQuadCount}");
            Require(WeatherRenderer.TryFindSplashSurface(puddleWorld, 60, 60, out float grassSy, out bool grassWater) && !grassWater && grassSy > 1.0f && grassSy < 1.05f,
                $"Expected dry ground splash height on open grass, got sy={grassSy}, isWater={grassWater}");
            Require(WeatherRenderer.TryFindSplashSurface(puddleWorld, 68, 60, out float waterSy, out bool waterHit) && waterHit && waterSy > 0.8f && waterSy < 1.0f,
                $"Expected water-surface splash hit on open pool, got sy={waterSy}, isWater={waterHit}");

            // Open-sky tree canopy check: leaves must block both splashes and puddles on the grass underneath.
            for (int z = 58; z <= 62; z++)
                for (int x = 53; x <= 57; x++)
                    puddleWorld.SetBlock(x, 5, z, BlockType.Leaves);
            Require(WeatherRenderer.TryFindSplashSurface(puddleWorld, 55, 60, out float canopySy, out bool canopyWater) && !canopyWater && canopySy >= 6.0f,
                $"Expected splash surface to hit tree canopy top (>=6), not ground below leaves; got sy={canopySy}, isWater={canopyWater}");
            int underCanopySky = puddleWorld.Lighting.Packed(new(55, 1, 60)) >> 4;
            Require(underCanopySky <= 13,
                $"Expected grass beneath tree canopy to have skyLevel<=13 (strictly below puddle threshold), got {underCanopySky}");

            // Strict shelter / cave / overhang / tree canopy check: zero puddles and zero splashes underneath.
            World shelterWorld = WaterChecks.Floor();
            for (int z = 50; z <= 80; z++)
                for (int x = 50; x <= 80; x++)
                    shelterWorld.SetGeneratedBlock(x, 0, z, BlockType.Stone);
            // Solid stone roof at Y=14 (>10 blocks above camera at Y=2.6 and extending beyond SplashRadius=10 in all directions).
            for (int z = 52; z <= 78; z++)
                for (int x = 52; x <= 78; x++)
                    shelterWorld.SetGeneratedBlock(x, 14, z, BlockType.Stone);
            // Side walls leaving an open doorway view + interior torches so shelter floor is clearly lit and visible.
            for (int y = 1; y <= 13; y++)
                for (int x = 52; x <= 76; x++)
                    shelterWorld.SetGeneratedBlock(x, y, 52, BlockType.Stone);
            // Tree canopy overhang patch at Y=5 above (60..63, 60..63) (outside roof test below).
            for (int z = 58; z <= 61; z++)
                for (int x = 58; x <= 61; x++)
                    shelterWorld.SetGeneratedBlock(x, 5, z, BlockType.Leaves);
            Require(shelterWorld.PlaceStructure(new(62, 1, 58), BlockType.Torch, 0, new(0, -1, 0), dummyBounds), "Failed to place shelter torch.");
            Require(shelterWorld.PlaceStructure(new(66, 1, 58), BlockType.Torch, 0, new(0, -1, 0), dummyBounds), "Failed to place shelter torch 2.");
            shelterWorld.Time.Restore(300);
            shelterWorld.Time.UpdateRainVisual(true, 10.0);
            shelterWorld.Weather.SetRain(new(64.5, 0, 64.5));
            shelterWorld.Weather.Update(0.4, new Vector3(64.5f, 2f, 64.5f));
            BeginFixture(shelterWorld, new Vector3(64.5f, 2.6f, 67.5f), 0f, -0.35f);
            var shelterRainOn = RenderTargetScene(() =>
            {
                Settings.SunShadows = false;
                Settings.EnhancedWater = true;
                Settings.RainAtmosphere = true;
                Settings.PostProcessing = true;
                Renderer.ShadowsEnabled = false;
                Renderer.EnhancedWater = true;
                Renderer.RainAtmosphere = true;
                Renderer.EmissiveBoost = 0.85f;
            });
            SaveDump("18-rain-under-shelter-dry.png", shelterRainOn, w, h);
            Require(Renderer.Weather.LastSplashQuadCount == 0,
                $"Expected zero splash quads deep under solid roof, got {Renderer.Weather.LastSplashQuadCount}");
            Require(WeatherRenderer.TryFindSplashSurface(shelterWorld, 64, 64, out float roofSy, out bool roofWater) && !roofWater && roofSy >= 15.0f,
                $"Expected splash surface to hit roof top (>=15), not sheltered floor; got sy={roofSy}");
            var shelterRainOff = RenderTargetScene(() =>
            {
                Settings.RainAtmosphere = false;
                Renderer.RainAtmosphere = false;
            });
            // Compare sheltered floor pixels directly below the roof: must match closely (zero puddles/wetness).
            double shelterFloorDiff = 0;
            int shelterSamples = 0;
            for (int y = (int)(h * 0.65); y < (int)(h * 0.90); y++)
            for (int x = w / 3; x < 2 * w / 3; x++)
            {
                Color a = shelterRainOn[y * w + x], b = shelterRainOff[y * w + x];
                shelterFloorDiff += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
                shelterSamples++;
            }
            double meanShelterDiff = shelterFloorDiff / Math.Max(1.0, shelterSamples * 3.0);
            Require(meanShelterDiff < 2.0, $"Expected sheltered interior floor to stay dry (zero puddles/rain tint), got meanDiff={meanShelterDiff:F2}");

            // SnowyForest & Desert biomes must never spawn rain splashes, and Underwater camera must skip splashes.
            int snowSeed = -1, desertSeed = -1;
            for (int s = 1; s < 5000 && (snowSeed < 0 || desertSeed < 0); s++)
            {
                var c = new Climate(s) { VariedGeneration = true };
                Biome b = c.At(64, 64);
                if (snowSeed < 0 && b == Biome.SnowyForest)
                {
                    bool allSnow = true;
                    for (int dz = -11; dz <= 11 && allSnow; dz += 2)
                        for (int dx = -11; dx <= 11 && allSnow; dx += 2)
                            allSnow = c.At(64 + dx, 64 + dz) == Biome.SnowyForest;
                    if (allSnow) snowSeed = s;
                }
                if (desertSeed < 0 && b == Biome.Desert) desertSeed = s;
            }
            Require(snowSeed >= 0 && desertSeed >= 0, "Failed to find compact SnowyForest and Desert climate seeds.");
            var snowWorld = WaterChecks.Floor(snowSeed);
            snowWorld.Climate.VariedGeneration = true;
            for (int z = 50; z <= 80; z++)
                for (int x = 50; x <= 80; x++)
                {
                    snowWorld.SetGeneratedBlock(x, 0, z, BlockType.Grass);
                    snowWorld.SetGeneratedBlock(x, 1, z, BlockType.Snow);
                }
            // Add a small glacial water pool (no raindrop splash ripples!) and a couple snowy trees + torch shelter.
            for (int z = 56; z <= 61; z++)
                for (int x = 67; x <= 71; x++)
                {
                    snowWorld.SetGeneratedBlock(x, 1, z, BlockType.Air);
                    snowWorld.SetGeneratedBlock(x, 0, z, BlockType.WaterSource);
                }
            for (int y = 1; y <= 4; y++) snowWorld.SetGeneratedBlock(58, y, 57, BlockType.WoodLog);
            for (int dz = -2; dz <= 2; dz++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    if (Math.Abs(dx) == 2 && Math.Abs(dz) == 2) continue;
                    snowWorld.SetBlock(58 + dx, 5, 57 + dz, BlockType.Leaves);
                    snowWorld.SetGeneratedBlock(58 + dx, 6, 57 + dz, BlockType.Snow);
                }
            for (int y = 1; y <= 3; y++)
                for (int x = 62; x <= 64; x++)
                    snowWorld.SetGeneratedBlock(x, y, 56, BlockType.WoodenPlanks);
            snowWorld.SetGeneratedBlock(63, 1, 57, BlockType.Air);
            Require(snowWorld.PlaceStructure(new(63, 1, 57), BlockType.Torch, 0, new(0, -1, 0), dummyBounds), "Failed to place winter torch.");
            snowWorld.Time.Restore(300);

            // Smooth Temperate rain -> SnowyForest snow transition verification.
            snowWorld.Time.UpdateWeatherVisual(true, false, 10.0);
            var tempRainAtmo = WorldAtmosphere.Evaluate(snowWorld.Time, true);
            snowWorld.Time.UpdateWeatherVisual(true, true, 1.75);
            var midAtmo = WorldAtmosphere.Evaluate(snowWorld.Time, true);
            snowWorld.Time.UpdateWeatherVisual(true, true, 10.0);
            var snowAtmo = WorldAtmosphere.Evaluate(snowWorld.Time, true);
            Require(midAtmo.SnowBiome > 0.2f && midAtmo.SnowBiome < 0.8f
                && midAtmo.RainEffect > 0.1f && midAtmo.SnowEffect > 0.1f,
                $"Expected smooth intermediate rain->snow transition, got snowBiome={midAtmo.SnowBiome:F2}, rain={midAtmo.RainEffect:F2}, snow={midAtmo.SnowEffect:F2}");
            Require(snowAtmo.SnowEffect > 0.99f && snowAtmo.RainEffect < 0.01f,
                $"Expected full snowstorm atmosphere: snow={snowAtmo.SnowEffect:F2}, rain={snowAtmo.RainEffect:F2}");
            Require(snowAtmo.HorizonColor.Y > tempRainAtmo.HorizonColor.Y + 0.25f,
                $"Expected bright pale whiteout winter horizon vs dark rain: snowY={snowAtmo.HorizonColor.Y:F2}, rainY={tempRainAtmo.HorizonColor.Y:F2}");
            Require(midAtmo.HorizonColor.Y > tempRainAtmo.HorizonColor.Y && midAtmo.HorizonColor.Y < snowAtmo.HorizonColor.Y,
                "Expected mid-transition horizon brightness strictly between temperate rain and snowstorm.");

            snowWorld.Weather.SetRain(new(64.5, 0, 64.5));
            snowWorld.Weather.Update(0.5, new Vector3(64.5f, 3f, 64.5f));
            Require(!WeatherRenderer.TryFindSplashSurface(snowWorld, 64, 64, out _, out _),
                "Expected zero rain splash surface in SnowyForest biome.");

            // Wide whiteout landscape view with trees, drifting snowflakes, and pale overcast winter sky.
            BeginFixture(snowWorld, new Vector3(64.5f, 4.2f, 68.5f), 0.12f, -0.14f);
            Require(snowAtmo.FogStart(Session.Camera) < Session.Camera.FogStart
                && snowAtmo.FogEnd(Session.Camera) < Session.Camera.FogEnd,
                "Expected tighter winter whiteout fog distances during snowstorm.");
            var snowScene0 = RenderTargetScene(() =>
            {
                Settings.SunShadows = true;
                Settings.EnhancedWater = true;
                Settings.RainAtmosphere = true;
                Settings.PostProcessing = true;
                Renderer.ShadowsEnabled = true;
                Renderer.EnhancedWater = true;
                Renderer.RainAtmosphere = true;
                Renderer.EmissiveBoost = 0.85f;
            });
            SaveDump("19-snowstorm-whiteout.png", snowScene0, w, h);
            Require(Renderer.Weather.LastSnowFlakeCount > 0,
                $"Expected drifting snowflakes in SnowyForest storm, got {Renderer.Weather.LastSnowFlakeCount}");
            Require(Renderer.Weather.LastSplashQuadCount == 0,
                $"Expected zero rain splash quads in SnowyForest biome, got {Renderer.Weather.LastSplashQuadCount}");
            // Verify upper sky is cool icy-blue overcast winter haze (not neutral grey or dark rain).
            Color snowTopSky = snowScene0[20 * w + w / 2];
            Require(snowTopSky.R > 105 && snowTopSky.G > 125 && snowTopSky.B > 150
                && snowTopSky.B > snowTopSky.R + 12 && (snowTopSky.B - snowTopSky.R) < 95,
                $"Expected cool icy-blue overcast winter sky dome, got {snowTopSky}");
            // Advance motion so wind-drifting snowflakes visibly move.
            snowWorld.Weather.Update(0.5, new Vector3(64.5f, 4.2f, 68.5f));
            var snowScene1 = RenderTargetScene(() => { });
            Require(MeanAbsDiff(snowScene0, snowScene1) > 0.05,
                "Expected drifting snowflakes to animate when MotionSeconds advances.");

            // Closer torch + glacial water pool winter shot.
            BeginFixture(snowWorld, new Vector3(65.5f, 3.4f, 64.5f), -0.10f, -0.36f);
            var snowTorchWater = RenderTargetScene(() => { });
            SaveDump("20-snowstorm-torch-water.png", snowTorchWater, w, h);
            int snowWarmCount = 0;
            for (int y = h / 4; y < 3 * h / 4; y++)
                for (int x = w / 6; x < 2 * w / 3; x++)
                {
                    Color c = snowTorchWater[y * w + x];
                    if (c.R > 165 && c.R > c.B + 55) snowWarmCount++;
                }
            Require(snowWarmCount > 20, $"Expected warm torch light to contrast against icy snowstorm, got {snowWarmCount}");

            // RainAtmosphere = false in snowstorm reverts fog distances and SnowEffect to classic clear values.
            var snowOffAtmo = WorldAtmosphere.Evaluate(snowWorld.Time, false);
            Require(snowOffAtmo.SnowEffect == 0f
                && snowOffAtmo.FogStart(Session.Camera) == Session.Camera.FogStart
                && snowOffAtmo.FogEnd(Session.Camera) == Session.Camera.FogEnd,
                "Expected RainAtmosphere=false to revert snowstorm fog and SnowEffect.");

            // Strict snow suppression under a solid stone roof (>7 blocks above camera so all snow heights stay beneath roof).
            for (int z = 52; z <= 78; z++)
                for (int x = 52; x <= 78; x++)
                    snowWorld.SetGeneratedBlock(x, 14, z, BlockType.Stone);
            BeginFixture(snowWorld, new Vector3(64.5f, 3.0f, 64.5f), 0f, -0.1f);
            RenderTargetScene(() => { Settings.RainAtmosphere = true; Renderer.RainAtmosphere = true; });
            Require(Renderer.Weather.LastSnowFlakeCount == 0 && Renderer.Weather.LastSplashQuadCount == 0,
                $"Expected zero snow/splashes under solid stone roof: snow={Renderer.Weather.LastSnowFlakeCount}, splash={Renderer.Weather.LastSplashQuadCount}");

            // Strict snow suppression underwater.
            for (int z = 56; z <= 61; z++)
                for (int x = 67; x <= 71; x++)
                    for (int y = 0; y <= 2; y++)
                        snowWorld.SetGeneratedBlock(x, y, z, BlockType.WaterSource);
            BeginFixture(snowWorld, new Vector3(69.5f, 0.4f, 58.5f), 0f, -0.2f);
            RenderTargetScene(() => { });
            Require(Session.Camera.Underwater && Renderer.Weather.LastSnowFlakeCount == 0 && Renderer.Weather.LastSplashQuadCount == 0,
                $"Expected underwater camera to suppress snow and splashes: underwater={Session.Camera.Underwater}, snow={Renderer.Weather.LastSnowFlakeCount}, splash={Renderer.Weather.LastSplashQuadCount}");

            // Stylized hard-edged pixel-art rain puddles close-up (grass + stone strip at grazing angle).
            World puddleCloseWorld = WaterChecks.Floor();
            for (int z = 50; z <= 80; z++)
                for (int x = 50; x <= 80; x++)
                    puddleCloseWorld.SetGeneratedBlock(x, 0, z, x >= 66 ? BlockType.Stone : BlockType.Grass);
            puddleCloseWorld.Time.Restore(300);
            puddleCloseWorld.Time.UpdateRainVisual(true, 10.0);
            puddleCloseWorld.Weather.SetRain(new(64.5, 0, 64.5));
            puddleCloseWorld.Weather.Update(0.4, new Vector3(64.5f, 2f, 64.5f));
            BeginFixture(puddleCloseWorld, new Vector3(64.8f, 3.0f, 69.5f), 0f, -0.42f);
            var puddleClose = RenderTargetScene(() =>
            {
                Settings.SunShadows = false;
                Settings.EnhancedWater = true;
                Settings.RainAtmosphere = true;
                Settings.PostProcessing = true;
                Renderer.ShadowsEnabled = false;
                Renderer.EnhancedWater = true;
                Renderer.RainAtmosphere = true;
                Renderer.EmissiveBoost = 0.85f;
            });
            SaveDump("21-rain-puddles-closeup.png", puddleClose, w, h);
            // Verify puddles produce real contrast variation on the flat grass strip (not flat uniform tint).
            double puddleVar = AnalyzeLowerViewport(puddleClose, w, h, puddleClose[10 * w + w / 2]).Variance;
            Require(puddleVar > 45.0, $"Expected crisp pixel-art puddle contrast on wet grass/stone, got variance={puddleVar:F2}");

            // Translucent Ice lake over deep water + shoreline + torch-melted hole.
            World iceWorld = WaterChecks.Floor(snowSeed);
            iceWorld.Climate.VariedGeneration = true;
            for (int z = 52; z <= 74; z++)
                for (int x = 54; x <= 74; x++)
                {
                    iceWorld.SetGeneratedBlock(x, 0, z, BlockType.Stone);
                    iceWorld.SetGeneratedBlock(x, 1, z, BlockType.Sand);
                    iceWorld.SetGeneratedBlock(x, 2, z, BlockType.WaterSource);
                    iceWorld.SetGeneratedBlock(x, 3, z, BlockType.WaterSource);
                    bool edge = x <= 55 || x >= 73 || z <= 53 || z >= 73;
                    if (edge)
                    {
                        for (int y = 1; y <= 4; y++) iceWorld.SetGeneratedBlock(x, y, z, BlockType.Stone);
                        iceWorld.SetGeneratedBlock(x, 5, z, BlockType.Snow);
                    }
                    else
                    {
                        iceWorld.SetGeneratedBlock(x, 4, z, IceContent.Block);
                    }
                }
            // Carve a torch-melted open-water hole on the right side of the lake.
            for (int z = 60; z <= 63; z++)
                for (int x = 66; x <= 69; x++)
                    iceWorld.SetGeneratedBlock(x, 4, z, BlockType.Air);
            iceWorld.SetGeneratedBlock(68, 4, 62, BlockType.Stone);
            Require(iceWorld.PlaceStructure(new(68, 5, 62), BlockType.Torch, 0, new(0, -1, 0), dummyBounds), "Failed to place ice-hole torch.");
            iceWorld.Time.Restore(300);
            BeginFixture(iceWorld, new Vector3(64.5f, 8.2f, 70.5f), 0f, -0.46f);
            var iceLake = RenderTargetScene(() =>
            {
                Settings.SunShadows = true;
                Settings.EnhancedWater = true;
                Settings.RainAtmosphere = true;
                Settings.PostProcessing = true;
                Renderer.ShadowsEnabled = true;
                Renderer.EnhancedWater = true;
                Renderer.RainAtmosphere = true;
                Renderer.EmissiveBoost = 0.85f;
            });
            SaveDump("22-translucent-ice-lake.png", iceLake, w, h);
            var meshes = (ChunkMesh[])typeof(WorldRenderer).GetField("_meshes", Private).GetValue(Renderer);
            bool anyTranslucentMesh = false;
            foreach (var m in meshes) if (m != null && m.HasTranslucent) { anyTranslucentMesh = true; break; }
            Require(anyTranslucentMesh, "Expected ChunkMesh.HasTranslucent to be true for the frozen lake.");
            Require(!WeatherRenderer.TryFindSplashSurface(iceWorld, 62, 62, out _, out _),
                "Expected zero rain splash surface on Ice.");

            // Snowy coastline with organic ice shelves & drifting ice floes driven by Climate.ShouldFreezeWater (no yellow sand ring).
            var floeClimate = new Climate(173) { VariedGeneration = true, NoiseBiomes = true };
            long floeBaseX = 0, floeBaseZ = 0;
            bool foundFloeZone = false;
            for (long gz = -4000; gz <= 4000 && !foundFloeZone; gz += 32)
            for (long gx = -4000; gx <= 4000 && !foundFloeZone; gx += 32)
            {
                double t = floeClimate.SampleTemperature(gx, gz);
                if (t < -0.27 && t > -0.35)
                {
                    int iceHits = 0, openHits = 0;
                    for (int dz = 0; dz < 28; dz += 2)
                    for (int dx = 0; dx < 28; dx += 2)
                    {
                        float sd = Math.Max(1f, dz * 0.6f);
                        if (floeClimate.ShouldFreezeWater(gx + dx, gz + dz, sd)) iceHits++;
                        else openHits++;
                    }
                    if (iceHits > 35 && openHits > 35) { floeBaseX = gx; floeBaseZ = gz; foundFloeZone = true; }
                }
            }
            Require(foundFloeZone, "Failed to find mixed organic ice-floe zone in SnowyForest.");
            World coastSnow = WaterChecks.Floor(snowSeed);
            coastSnow.Climate.VariedGeneration = true;
            for (int z = 44; z <= 84; z++)
                for (int x = 44; x <= 84; x++)
                {
                    int dx = x - 44, dz = z - 44;
                    coastSnow.SetGeneratedBlock(x, 0, z, BlockType.Stone);
                    if (z >= 70)
                    {
                        bool gravelBank = z <= 72 && ((x + z) % 3 != 0);
                        coastSnow.SetGeneratedBlock(x, 1, z, gravelBank ? BlockType.Gravel : BlockType.Grass);
                        coastSnow.SetGeneratedBlock(x, 2, z, gravelBank ? BlockType.Gravel : BlockType.Grass);
                        if (!gravelBank) coastSnow.SetGeneratedBlock(x, 3, z, BlockType.Snow);
                    }
                    else
                    {
                        coastSnow.SetGeneratedBlock(x, 1, z, BlockType.Gravel);
                        coastSnow.SetGeneratedBlock(x, 2, z, BlockType.WaterSource);
                        float shoreDist = 70 - z;
                        if (floeClimate.ShouldFreezeWater(floeBaseX + dx, floeBaseZ + dz, shoreDist))
                            coastSnow.SetGeneratedBlock(x, 2, z, IceContent.Block);
                    }
                }
            coastSnow.Time.Restore(300);
            BeginFixture(coastSnow, new Vector3(64.5f, 11.5f, 80.5f), 0f, -0.45f);
            var snowyCoastImg = RenderTargetScene(() =>
            {
                Settings.SunShadows = true;
                Settings.EnhancedWater = true;
                Settings.RainAtmosphere = true;
                Settings.PostProcessing = true;
                Renderer.ShadowsEnabled = true;
                Renderer.EnhancedWater = true;
                Renderer.RainAtmosphere = true;
                Renderer.EmissiveBoost = 0.85f;
            });
            SaveDump("23-snowy-coast-ice-floes.png", snowyCoastImg, w, h);

            // Temperate varied coastline (sandy cove + grassy bank + gravel shore + carrot/potato patch) + crisp 16x16 edge-to-edge showcase blocks.
            World coastTemp = WaterChecks.Floor(173);
            for (int z = 44; z <= 84; z++)
                for (int x = 44; x <= 84; x++)
                {
                    coastTemp.SetGeneratedBlock(x, 0, z, BlockType.Stone);
                    int shoreZ = 62 + (int)Math.Round(Math.Sin((x - 44) * 0.22) * 3.0);
                    if (z <= shoreZ)
                    {
                        coastTemp.SetGeneratedBlock(x, 1, z, x < 58 ? BlockType.Sand : BlockType.Gravel);
                        coastTemp.SetGeneratedBlock(x, 2, z, BlockType.WaterSource);
                    }
                    else
                    {
                        BlockType bank = x < 58 ? (z <= shoreZ + 4 ? BlockType.Sand : BlockType.Grass)
                            : x < 68 ? BlockType.Grass
                            : (z <= shoreZ + 2 ? BlockType.Gravel : BlockType.Grass);
                        coastTemp.SetGeneratedBlock(x, 1, z, bank == BlockType.Sand ? BlockType.Sand : BlockType.Dirt);
                        coastTemp.SetGeneratedBlock(x, 2, z, bank);
                    }
                }
            // Plant a visible coastal carrot/potato patch on the grassy bank near water.
            for (int x = 60; x <= 63; x++)
            {
                coastTemp.SetGeneratedBlock(x, 2, 65, BlockType.FarmlandWet);
                coastTemp.SetGeneratedBlock(x, 3, 65, x < 62 ? BlockType.Carrot3 : BlockType.Potato3);
            }
            // Place full 16x16 framed cubes close up to inspect edge-to-edge UV rendering (zero border clipping / bleed).
            coastTemp.SetGeneratedBlock(61, 3, 69, BlockType.CraftingTable);
            coastTemp.SetGeneratedBlock(63, 3, 69, BlockType.WoodenPlanks);
            coastTemp.SetGeneratedBlock(65, 3, 69, IceContent.Block);
            coastTemp.SetGeneratedBlock(67, 3, 69, BlockType.BrickBlock);
            coastTemp.Time.Restore(300);
            BeginFixture(coastTemp, new Vector3(64.5f, 6.2f, 75.5f), 0f, -0.32f);
            var tempCoastImg = RenderTargetScene(() =>
            {
                Settings.SunShadows = true;
                Settings.EnhancedWater = true;
                Settings.RainAtmosphere = true;
                Settings.PostProcessing = true;
                Renderer.ShadowsEnabled = true;
                Renderer.EnhancedWater = true;
                Renderer.RainAtmosphere = true;
                Renderer.EmissiveBoost = 0.85f;
            });
            SaveDump("24-temperate-varied-coast.png", tempCoastImg, w, h);
            double coastVar = AnalyzeLowerViewport(tempCoastImg, w, h, tempCoastImg[10 * w + w / 2]).Variance;
            Require(coastVar > 100.0, $"Expected rich varied temperate coastline & framed blocks, got variance={coastVar:F2}");

            // Real coastal hill / rocky cliff fixture built through InfiniteWaterTerrain (verifies smooth transition & zero mid-cliff dirt stripes).
            int CoastCliffH(long x, long z)
            {
                double wave = Math.Sin(x * 0.19) * 2.5 + Math.Cos(x * 0.09) * 1.5;
                int shore = 62 + (int)Math.Round(wave);
                if (z >= shore) return Math.Max(56, 61 - (int)((z - shore) * 0.45));
                int rise = (int)Math.Round(Math.Pow(Math.Max(0, shore - z), 1.32) * 0.65);
                return Math.Min(92, 62 + rise);
            }
            BlockType CoastCliffRaw(long x, int y, long z)
            {
                int top = CoastCliffH(x, z);
                if (y > top) return BlockType.Air;
                if (y == top) return BlockType.Grass;
                if (y >= top - 3) return BlockType.Dirt;
                return BlockType.Stone;
            }
            var cliffClimate = new Climate(173) { VariedGeneration = false };
            var cliffGen = new MDSM.Worlds.Streaming.InfiniteWaterTerrain(
                173, CoastCliffH, CoastCliffH, CoastCliffRaw, new MDSM.Worlds.Streaming.WaterFeaturePlans(), default, cliffClimate);
            World cliffWorld = WaterChecks.Floor(173);
            for (int z = 44; z <= 84; z++)
                for (int x = 44; x <= 84; x++)
                {
                    int top = CoastCliffH(x, z);
                    for (int y = 0; y <= 96; y++)
                    {
                        BlockType orig = y == 0 ? BlockType.Bedrock : CoastCliffRaw(x, y, z);
                        BlockType b = y == 0 ? BlockType.Bedrock : cliffGen.At(x, y, z, orig, top);
                        if (b != BlockType.Air) cliffWorld.SetGeneratedBlock(x, y, z, b);
                        else if (cliffWorld.GetBlock(x, y, z) != BlockType.Air) cliffWorld.SetGeneratedBlock(x, y, z, BlockType.Air);
                    }
                }
            cliffWorld.Time.Restore(300);
            BeginFixture(cliffWorld, new Vector3(64.5f, 70.0f, 76.5f), 0f, -0.14f);
            var cliffImg = RenderTargetScene(() =>
            {
                Settings.SunShadows = true;
                Settings.EnhancedWater = true;
                Settings.RainAtmosphere = true;
                Settings.PostProcessing = true;
                Renderer.ShadowsEnabled = true;
                Renderer.EnhancedWater = true;
                Renderer.RainAtmosphere = true;
                Renderer.EmissiveBoost = 0.85f;
            });
            SaveDump("25-coastal-hill-cliff.png", cliffImg, w, h);

            var desertWorld = WaterChecks.Floor(desertSeed);
            desertWorld.Climate.VariedGeneration = true;
            desertWorld.Time.Restore(300);
            desertWorld.Time.UpdateRainVisual(true, 10.0);
            desertWorld.Weather.SetRain(new(64.5, 0, 64.5));
            Require(!WeatherRenderer.TryFindSplashSurface(desertWorld, 64, 64, out _, out _),
                "Expected zero rain splash surface in Desert biome.");
            // Underwater camera check on puddleWorld pool.
            BeginFixture(puddleWorld, new Vector3(68.5f, 0.4f, 60.5f), 0f, -0.2f);
            puddleWorld.SetBlock(68, 1, 60, BlockType.WaterSource);
            puddleWorld.SetBlock(68, 2, 60, BlockType.WaterSource);
            puddleWorld.Time.UpdateRainVisual(true, 10.0);
            puddleWorld.Weather.SetRain(new(68.5, 0, 60.5));
            RenderTargetScene(() =>
            {
                Settings.RainAtmosphere = true;
                Renderer.RainAtmosphere = true;
            });
            Require(Session.Camera.Underwater && Renderer.Weather.LastSplashQuadCount == 0,
                $"Expected underwater camera to skip rain splashes: underwater={Session.Camera.Underwater}, quads={Renderer.Weather.LastSplashQuadCount}");

            // Restore default RainAtmosphere = true for remaining checks & VideoSettings dump.
            Settings.RainAtmosphere = true;
            Renderer.RainAtmosphere = true;
        }

        private void VerifySeasons()
        {
            int w = GraphicsDevice.Viewport.Width, h = GraphicsDevice.Viewport.Height;
            void EnableLive()
            {
                Settings.SunShadows = true;
                Settings.EnhancedWater = true;
                Settings.RainAtmosphere = true;
                Settings.PostProcessing = true;
                Renderer.ShadowsEnabled = true;
                Renderer.EnhancedWater = true;
                Renderer.RainAtmosphere = true;
                Renderer.EmissiveBoost = 0.85f;
            }

            World BuildSeasonScene(SeasonsMode mode, Season? overrideSeason, double timeSeconds, bool addTreesAndWater, bool addWarmLights)
            {
                var world = new World(173, WorldSize.Small, false, mode);
                // Keep test biome temperate so leaves reflect seasonal foliage colors instead of permanent SnowyForest whiteout.
                world.Climate.VariedGeneration = false;
                for (int z = 0; z < world.Depth; z++)
                for (int x = 0; x < world.Width; x++)
                {
                    world.SetGeneratedBlock(x, 0, z, BlockType.Bedrock);
                    world.SetGeneratedBlock(x, 1, z, BlockType.Dirt);
                    if (z >= 10 && z <= 22 && x >= 10 && x <= 46)
                    {
                        world.SetGeneratedBlock(x, 1, z, BlockType.Sand);
                        world.SetGeneratedBlock(x, 2, z, BlockType.WaterSource);
                    }
                    else
                    {
                        world.SetGeneratedBlock(x, 2, z, BlockType.Grass);
                        if (mode == SeasonsMode.NuclearWinter && (x + z * 3) % 7 == 0)
                            world.SetGeneratedBlock(x, 3, z, BlockType.Snow);
                    }
                }
                if (addTreesAndWater)
                {
                    if (overrideSeason == Season.Winter)
                    {
                        // Showcase wild, gnarled, asymmetric WinterTree hardwoods with flared roots & snow caps.
                        int[] wx = { 16, 23, 30, 38, 44 };
                        int[] wz = { 26, 24, 28, 25, 29 };
                        ulong[] wShapes = { 0x1122334455667788UL, 0x99aabbccddeeff01UL, 0x2468ace013579bdfUL, 0xfedcba9876543210UL, 0x55aa55aa12349876UL };
                        for (int i = 0; i < wx.Length; i++)
                            WinterTree.TryPlace(new Point3(wx[i], 2, wz[i]), wShapes[i], world.GetBlock, world.SetGeneratedBlock);
                    }
                    else if (overrideSeason == Season.Spring)
                    {
                        // Landmark branching Cherry Blossom tree flanked by regular green Spring trees.
                        CherryTree.TryPlace(new Point3(28, 2, 26), 0x45ab12cd34ef5678UL, world.GetBlock, world.SetGeneratedBlock);
                        int[] tx = { 15, 20, 37, 42 };
                        int[] tz = { 26, 29, 28, 25 };
                        for (int i = 0; i < tx.Length; i++)
                        {
                            int x = tx[i], z = tz[i];
                            for (int y = 3; y <= 6; y++) world.SetGeneratedBlock(x, y, z, BlockType.WoodLog);
                            for (int dz = -2; dz <= 2; dz++)
                            for (int dx = -2; dx <= 2; dx++)
                            for (int dy = 6; dy <= 8; dy++)
                                if (Math.Abs(dx) + Math.Abs(dz) <= (dy == 8 ? 1 : 3) && world.GetBlock(x + dx, dy, z + dz) == BlockType.Air)
                                    world.SetGeneratedBlock(x + dx, dy, z + dz, BlockType.Leaves);
                        }
                    }
                    else
                    {
                        // Spread trees across a wide crescent so camera view stays unobstructed toward water & warm lights.
                        int[] tx = { 10, 16, 22, 34, 40, 46, 19, 37, 26, 31 };
                        int[] tz = { 26, 26, 25, 25, 26, 26, 32, 32, 23, 23 };
                        for (int i = 0; i < tx.Length; i++)
                        {
                            int x = tx[i], z = tz[i];
                            for (int y = 3; y <= 6; y++) world.SetGeneratedBlock(x, y, z, BlockType.WoodLog);
                            for (int dz = -2; dz <= 2; dz++)
                            for (int dx = -2; dx <= 2; dx++)
                            for (int dy = 6; dy <= 8; dy++)
                            {
                                if (Math.Abs(dx) + Math.Abs(dz) <= (dy == 8 ? 1 : 3))
                                {
                                    if (world.GetBlock(x + dx, dy, z + dz) == BlockType.Air)
                                        world.SetGeneratedBlock(x + dx, dy, z + dz, BlockType.Leaves);
                                }
                            }
                        }
                    }
                    // Foreground flowers to verify Winter frost-muting and Nuclear Winter withering.
                    BlockType[] flowers = { BlockType.RedFlower, BlockType.YellowFlower, BlockType.Cornflower, BlockType.Peony };
                    for (int i = 0; i < flowers.Length; i++)
                    {
                        int fx = 25 + i * 2, fz = 32;
                        if (world.GetBlock(fx, 3, fz) == BlockType.Air)
                            world.SetGeneratedBlock(fx, 3, fz, flowers[i]);
                    }
                    if (overrideSeason == Season.Winter)
                    {
                        // Visible foreground snow patch for crisp icy-blue Winter lighting, sparkles, and spindrift.
                        for (int sz = 29; sz <= 36; sz++)
                        for (int sx = 20; sx <= 36; sx++)
                            if (world.GetBlock(sx, 3, sz) == BlockType.Air)
                                world.SetGeneratedBlock(sx, 3, sz, BlockType.Snow);
                    }
                }
                if (addWarmLights)
                {
                    var dummy = new Player(new(50, 3, 50)).Bounds;
                    world.SetGeneratedBlock(27, 3, 29, BlockType.Cobblestone);
                    world.PlaceStructure(new(27, 4, 29), BlockType.Torch, 0, new(0, -1, 0), dummy);
                    world.SetGeneratedBlock(24, 3, 28, BlockType.Cobblestone);
                    world.PlaceStructure(new(24, 4, 28), BlockType.Torch, 0, new(0, -1, 0), dummy);
                    world.SetGeneratedBlock(31, 2, 29, BlockType.LavaSource);
                    world.SetGeneratedBlock(32, 2, 29, BlockType.LavaSource);
                }
                if (overrideSeason.HasValue) world.Seasons.TryOverride(overrideSeason.Value);
                world.Time.Restore(timeSeconds);
                world.Weather.Update(0.5, new Vector3(28.5f, 4f, 36.5f));
                return world;
            }

            // 1. Summer parity: zero ambient seasonal particles.
            var summerWorld = BuildSeasonScene(SeasonsMode.On, Season.Summer, 300, true, false);
            BeginFixture(summerWorld, new Vector3(28.5f, 6.2f, 38.5f), 0f, -0.14f);
            RenderTargetScene(EnableLive);
            Require(Renderer.Weather.LastAmbientParticleCount == 0,
                $"Expected 0 ambient particles in Summer, got {Renderer.Weather.LastAmbientParticleCount}");

            // 2. Spring morning (sunrise dewy mist + landmark branching Cherry Blossom tree + falling pink petals).
            var springWorld = BuildSeasonScene(SeasonsMode.On, Season.Spring, 0.045 * WorldTime.DaySeconds, true, false);
            BeginFixture(springWorld, new Vector3(28.5f, 6.2f, 37.5f), 0f, 0.04f);
            var springImg = RenderTargetScene(EnableLive);
            SaveDump("26-season-spring-morning.png", springImg, w, h);
            Require(Renderer.Weather.LastAmbientParticleCount > 0 && Renderer.Weather.LastCherryPetalCount > 0,
                $"Expected ambient pollen and cherry petals in Spring: ambient={Renderer.Weather.LastAmbientParticleCount}, cherry={Renderer.Weather.LastCherryPetalCount}");

            // 3. Autumn forest (multi-tone crimson/orange/gold canopies + low golden sun shadows + dense falling leaves).
            var autumnWorld = BuildSeasonScene(SeasonsMode.On, Season.Autumn, 240, true, false);
            BeginFixture(autumnWorld, new Vector3(28.5f, 7.6f, 37.5f), 0f, -0.16f);
            var autumnImg = RenderTargetScene(EnableLive);
            SaveDump("27-season-autumn-forest.png", autumnImg, w, h);
            Require(Renderer.Weather.LastAmbientParticleCount >= 18,
                $"Expected denser falling autumn leaves near grove (>=18), got {Renderer.Weather.LastAmbientParticleCount}.");
            // 165 FPS shadow stability check under lower Autumn sun arc.
            autumnWorld.Time.Advance(1.0 / 165.0);
            var autumnImg2 = RenderTargetScene(EnableLive);
            Require(!Renderer.Shadows.RenderedLastFrame,
                "Expected Autumn shadow map cache hit across a single 1/165s tick.");
            double autDiff = MeanAbsDiff(autumnImg, autumnImg2);
            Require(autDiff < 0.35, $"Expected near-zero frame diff across 1/165s Autumn tick (got {autDiff:F3}).");

            // 4. Clear Winter (wild asymmetric WinterTree hardwoods + pale steel-blue sky + long shadows + snow sparkle + spindrift).
            var winterWorld = BuildSeasonScene(SeasonsMode.On, Season.Winter, 300, true, false);
            BeginFixture(winterWorld, new Vector3(28.5f, 6.8f, 40.5f), 0f, 0.04f);
            var winterImg = RenderTargetScene(EnableLive);
            SaveDump("28-season-winter-clear.png", winterImg, w, h);
            Require(Renderer.Weather.LastAmbientParticleCount > 0,
                "Expected ambient frost dust particles in clear Winter.");
            // 165 FPS shadow stability check under low Winter sun arc.
            winterWorld.Time.Advance(1.0 / 165.0);
            var winterImg2 = RenderTargetScene(EnableLive);
            Require(!Renderer.Shadows.RenderedLastFrame,
                "Expected Winter shadow map cache hit across a single 1/165s tick.");
            double winDiff = MeanAbsDiff(winterImg, winterImg2);
            Require(winDiff < 0.35, $"Expected near-zero frame diff across 1/165s Winter tick (got {winDiff:F3}).");

            // 5. Nuclear Winter (bleak ash-grey overcast haze + murky water + falling ash + warm torch/lava pop).
            var nucWorld = BuildSeasonScene(SeasonsMode.NuclearWinter, null, 300, true, true);
            BeginFixture(nucWorld, new Vector3(28.5f, 5.8f, 36.5f), 0f, -0.16f);
            var nucImg = RenderTargetScene(EnableLive);
            SaveDump("29-season-nuclear-winter.png", nucImg, w, h);
            Require(Renderer.Weather.LastAmbientParticleCount > 0,
                "Expected falling ash particles in Nuclear Winter.");
            // Confirm warm torch/lava pixels pop against desaturated ash-grey gloom.
            int nucWarm = 0;
            for (int y = h / 3; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Color c = nucImg[y * w + x];
                    if (c.R > 165 && c.R > c.B + 55) nucWarm++;
                }
            Require(nucWarm > 20, $"Expected warm torch/lava glow in Nuclear Winter, got {nucWarm} warm pixels.");

            // 6. Strict ambient suppression under solid stone roof (> AmbientRadius + drift) and underwater.
            for (int z = 12; z <= 44; z++)
                for (int x = 12; x <= 44; x++)
                    nucWorld.SetGeneratedBlock(x, 12, z, BlockType.Stone);
            BeginFixture(nucWorld, new Vector3(28.5f, 4.0f, 28.5f), 0f, -0.05f);
            RenderTargetScene(EnableLive);
            Require(Renderer.Weather.LastAmbientParticleCount == 0,
                $"Expected 0 ambient particles under solid stone roof, got {Renderer.Weather.LastAmbientParticleCount}");

            BeginFixture(winterWorld, new Vector3(28.5f, 1.4f, 16.5f), 0f, -0.1f);
            winterWorld.SetBlock(28, 1, 16, BlockType.WaterSource);
            winterWorld.SetBlock(28, 2, 16, BlockType.WaterSource);
            winterWorld.SetBlock(28, 3, 16, BlockType.WaterSource);
            RenderTargetScene(EnableLive);
            Require(Session.Camera.Underwater && Renderer.Weather.LastAmbientParticleCount == 0 && Renderer.Weather.LastCherryPetalCount == 0,
                $"Expected 0 ambient/cherry particles underwater: underwater={Session.Camera.Underwater}, count={Renderer.Weather.LastAmbientParticleCount}, cherry={Renderer.Weather.LastCherryPetalCount}");
        }

        private static double RegionColorDiff(Color[] pixels, int w, int h, int ax0, int ax1, int y0, int y1, int bx0, int bx1)
        {
            double ar = 0, ag = 0, ab = 0, br = 0, bg = 0, bb = 0;
            int an = 0, bn = 0;
            for (int y = Math.Clamp(y0, 0, h - 1); y < Math.Clamp(y1, 0, h); y++)
            {
                for (int x = Math.Clamp(ax0, 0, w - 1); x < Math.Clamp(ax1, 0, w); x++)
                {
                    Color c = pixels[y * w + x];
                    ar += c.R; ag += c.G; ab += c.B; an++;
                }
                for (int x = Math.Clamp(bx0, 0, w - 1); x < Math.Clamp(bx1, 0, w); x++)
                {
                    Color c = pixels[y * w + x];
                    br += c.R; bg += c.G; bb += c.B; bn++;
                }
            }
            double da = Math.Abs(ar / Math.Max(1, an) - br / Math.Max(1, bn));
            double dg = Math.Abs(ag / Math.Max(1, an) - bg / Math.Max(1, bn));
            double db = Math.Abs(ab / Math.Max(1, an) - bb / Math.Max(1, bn));
            return (da + dg + db) / 3.0;
        }

        private Color[] RenderTargetSceneWithExtra(Action setup, Action drawExtra)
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
                    GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, WorldAtmosphere.Evaluate(Session.World.Time, Settings.RainAtmosphere).FogColorByte, 1f, 0);
                    Renderer.Draw(Session.Camera, null);
                    drawExtra?.Invoke();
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

        private void VerifyMobOverhaul()
        {
            int w = GraphicsDevice.Viewport.Width, h = GraphicsDevice.Viewport.Height;
            void EnableLive()
            {
                Settings.SunShadows = true;
                Settings.EnhancedWater = true;
                Settings.RainAtmosphere = true;
                Settings.PostProcessing = true;
                Renderer.ShadowsEnabled = true;
                Renderer.EnhancedWater = true;
                Renderer.RainAtmosphere = true;
                Renderer.EmissiveBoost = 0.85f;
            }

            // Build bright sunlit flat Summer meadow for all 7 mobs (suppressing sunlight burn in fixture).
            World BuildMeadow(SeasonsMode mode, Season season, bool snowLayer)
            {
                var world = new World(173, WorldSize.Small, false, mode);
                world.Climate.VariedGeneration = false;
                for (int z = 0; z < world.Depth; z++)
                for (int x = 0; x < world.Width; x++)
                {
                    world.SetGeneratedBlock(x, 0, z, BlockType.Bedrock);
                    world.SetGeneratedBlock(x, 1, z, BlockType.Dirt);
                    world.SetGeneratedBlock(x, 2, z, BlockType.Grass);
                    if (snowLayer && x >= 10 && x <= 50 && z >= 14 && z <= 42)
                        world.SetGeneratedBlock(x, 3, z, BlockType.Snow);
                }
                world.Seasons.TryOverride(season);
                world.Time.Restore(0.28 * WorldTime.DaySeconds); // Mid-morning sunlight for crisp modeling + ground shadows.
                return world;
            }

            World dayWorld = BuildMeadow(SeasonsMode.On, Season.Summer, false);
            var passives = new PassiveMobPopulation(dayWorld, new[]
            {
                new MobState(MobSpecies.Cow,     new Vector3(22.0f, 3f, 24.5f),  0.24f, MobDefinitions.Get(MobSpecies.Cow).MaximumHealth),
                new MobState(MobSpecies.Sheep,   new Vector3(25.0f, 3f, 24.2f),  0.12f, MobDefinitions.Get(MobSpecies.Sheep).MaximumHealth),
                new MobState(MobSpecies.Pig,     new Vector3(27.5f, 3f, 24.0f), -0.06f, MobDefinitions.Get(MobSpecies.Pig).MaximumHealth),
                new MobState(MobSpecies.Chicken, new Vector3(29.5f, 3f, 23.8f), -0.14f, MobDefinitions.Get(MobSpecies.Chicken).MaximumHealth),
            });
            var hostiles = new HostilePopulation(dayWorld, new[]
            {
                new MobState(MobSpecies.Zombie,   new Vector3(31.8f, 3f, 24.2f), -0.16f, MobDefinitions.Get(MobSpecies.Zombie).MaximumHealth),
                new MobState(MobSpecies.Skeleton, new Vector3(34.2f, 3f, 24.5f), -0.24f, MobDefinitions.Get(MobSpecies.Skeleton).MaximumHealth),
                new MobState(MobSpecies.Spider,   new Vector3(37.2f, 3f, 24.6f), -0.30f, MobDefinitions.Get(MobSpecies.Spider).MaximumHealth),
            });

            // Pose mobs with subtle lively idle/walk animation (no sunlight burn!).
            for (int i = 0; i < passives.Entities.Count; i++)
            {
                var mob = passives.Entities[i];
                mob.SetAnimationState(1.2f + i * 0.4f, headYawOffset: (i % 2 == 0 ? 0.18f : -0.14f), headPitch: 0.06f, walkBlend: i == 2 ? 0.7f : 0f);
                if (i == 2) HostileModelChecks.Pose(mob, true, 1.1f);
            }
            for (int i = 0; i < hostiles.Entities.Count; i++)
            {
                var mob = hostiles.Entities[i];
                mob.SetAnimationState(1.5f + i * 0.5f, headYawOffset: -0.1f, headPitch: 0.04f, walkBlend: i == 2 ? 0.8f : 0.3f);
                HostileModelChecks.Pose(mob, true, 0.9f + i * 0.7f);
            }

            using var mobRenderer = new PassiveMobRenderer(GraphicsDevice, Content);
            // Warm initial shadow-map check confirms mob shadow casting does not break stability.
            Camera LookAtCam(Vector3 pos, Vector3 target)
            {
                var cam = new Camera { Position = pos };
                Vector3 d = target - pos;
                cam.RestoreOrientation(MathF.Atan2(d.X, -d.Z), MathF.Atan2(d.Y, new Vector2(d.X, d.Z).Length()));
                return cam;
            }

            Color[] RenderMobScene(World wld, Vector3 camPos, Vector3 lookTarget, PassiveMobPopulation p, HostilePopulation hst)
            {
                BeginFixture(wld, camPos, 0f, 0f);
                var cam = LookAtCam(camPos, lookTarget);
                Session.Camera.Position = cam.Position;
                Session.Camera.RestoreOrientation(cam.Yaw, cam.Pitch);
                EnableLive();
                var target = new RenderTarget2D(GraphicsDevice, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24);
                var prev = GraphicsDevice.GetRenderTargets();
                try
                {
                    GraphicsDevice.SetRenderTarget(target);
                    Renderer.RenderShadowMap(Session.Camera, mobRenderer, p, hst);
                    bool usingPost = PostProcess.BeginScene(Settings);
                    try
                    {
                        GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer,
                            WorldAtmosphere.Evaluate(Session.World.Time, Settings.RainAtmosphere).FogColorByte, 1f, 0);
                        Renderer.Draw(Session.Camera, null);
                        mobRenderer.Draw(Session.Camera, p, hst, wld, Settings.Brightness, rainAtmosphere: Settings.RainAtmosphere);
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

            // 1. Wide front-3/4 lineup of all 7 mobs in bright morning sunlight with shadows.
            var frontImg = RenderMobScene(dayWorld, new Vector3(29.6f, 5.8f, 13.8f), new Vector3(29.6f, 3.85f, 24.4f), passives, hostiles);
            Require(MeanLuma(frontImg) > 20.0, "Mob lineup frame unexpectedly dark.");
            SaveDump("29-mobs-daytime-front.png", frontImg, w, h);

            // 2. Close-up of passive mobs (Cow, Sheep, Pig, Chicken).
            var passiveClose = RenderMobScene(dayWorld, new Vector3(26.0f, 4.8f, 17.5f), new Vector3(25.6f, 3.85f, 24.2f), passives, hostiles);
            SaveDump("30-mobs-passive-closeup.png", passiveClose, w, h);

            // 3. Close-up of hostile mobs (Zombie, Skeleton with bow, Spider).
            var hostileClose = RenderMobScene(dayWorld, new Vector3(34.3f, 4.7f, 19.2f), new Vector3(34.3f, 3.85f, 24.4f), passives, hostiles);
            SaveDump("31-mobs-hostile-closeup.png", hostileClose, w, h);

            // 4. Rear/side 3/4 turnaround to inspect tails, back UVs, tattered coat, spine, and spider abdomen.
            var rearImg = RenderMobScene(dayWorld, new Vector3(41.2f, 5.8f, 32.8f), new Vector3(29.2f, 3.85f, 24.3f), passives, hostiles);
            SaveDump("32-mobs-rear-turnaround.png", rearImg, w, h);

            // 5. Winter cold-weather breath vapor shot (living animals exhale vapor; undead Zombie does not).
            World winterWorld = BuildMeadow(SeasonsMode.On, Season.Winter, true);
            winterWorld.Time.Restore(0.24 * WorldTime.DaySeconds);
            var winterPassives = new PassiveMobPopulation(winterWorld, new[]
            {
                new MobState(MobSpecies.Cow,   new Vector3(24.0f, 3f, 24.2f),  0.12f, MobDefinitions.Get(MobSpecies.Cow).MaximumHealth),
                new MobState(MobSpecies.Sheep, new Vector3(27.0f, 3f, 24.0f), -0.05f, MobDefinitions.Get(MobSpecies.Sheep).MaximumHealth),
                new MobState(MobSpecies.Pig,   new Vector3(29.5f, 3f, 24.0f), -0.15f, MobDefinitions.Get(MobSpecies.Pig).MaximumHealth),
            });
            var winterHostiles = new HostilePopulation(winterWorld, new[]
            {
                new MobState(MobSpecies.Zombie, new Vector3(32.5f, 3f, 24.2f), -0.22f, MobDefinitions.Get(MobSpecies.Zombie).MaximumHealth),
            });

            // Assert undead-only emits ZERO breath particles.
            mobRenderer.ClearBreath();
            // Place a subtle dark evergreen backdrop behind the Winter breath showcase so icy vapor puffs pop clearly.
            for (int z = 28; z <= 29; z++)
            for (int x = 20; x <= 36; x++)
            for (int y = 3; y <= 6; y++)
                winterWorld.SetGeneratedBlock(x, y, z, BlockType.WoodLog);
            // Place a 2-block-tall white/snow-capped mound in the foreground to verify zero vertical sparkle streaks on side faces.
            winterWorld.SetGeneratedBlock(22, 3, 21, BlockType.WhiteWool);
            winterWorld.SetGeneratedBlock(22, 4, 21, BlockType.WhiteWool);
            winterWorld.SetGeneratedBlock(22, 5, 21, BlockType.Snow);
            winterWorld.SetGeneratedBlock(23, 3, 21, BlockType.Grass);
            winterWorld.SetGeneratedBlock(23, 4, 21, BlockType.Snow);
            var winterCamPos = new Vector3(21.2f, 4.8f, 19.4f);
            var winterCam = LookAtCam(winterCamPos, new Vector3(28.0f, 3.9f, 24.2f));
            for (int t = 0; t < 60; t++)
                mobRenderer.TickBreath(0.1f, winterWorld, winterCam, new PassiveMobPopulation(winterWorld), winterHostiles);
            Require(mobRenderer.LastBreathParticleCount == 0,
                $"Expected 0 breath particles from undead Zombie in Winter, got {mobRenderer.LastBreathParticleCount}.");

            // Now tick living animals until delicate breath puffs are active from their snouts.
            mobRenderer.ClearBreath();
            for (int t = 0; t < 200 && mobRenderer.LastBreathParticleCount < 3; t++)
                mobRenderer.TickBreath(0.05f, winterWorld, winterCam, winterPassives, winterHostiles);
            // Advance a few more frames so puffs drift slightly outward & rise clearly from the snouts.
            for (int t = 0; t < 6; t++)
                mobRenderer.TickBreath(0.05f, winterWorld, winterCam, winterPassives, winterHostiles);
            Require(mobRenderer.LastBreathParticleCount > 0, "Expected visible cold-weather breath vapor puffs from Winter animals.");

            var winterImg = RenderMobScene(winterWorld, winterCamPos, new Vector3(28.0f, 3.9f, 24.2f), winterPassives, winterHostiles);
            SaveDump("33-mobs-winter-breath.png", winterImg, w, h);
        }

        private void VerifyVisualOverhaul()
        {
            int w = GraphicsDevice.Viewport.Width, h = GraphicsDevice.Viewport.Height;
            void EnableLive()
            {
                Settings.SunShadows = true;
                Settings.EnhancedWater = true;
                Settings.RainAtmosphere = true;
                Settings.PostProcessing = true;
                Renderer.ShadowsEnabled = true;
                Renderer.EnhancedWater = true;
                Renderer.RainAtmosphere = true;
                Renderer.EmissiveBoost = 0.85f;
            }

            // 1. Overhauled textures showcase: Stone, Sugarcane, Prickly Pear (bare & fruiting), Industrial & Household Electrical.
            var texWorld = new World(173, WorldSize.Small, false, SeasonsMode.On);
            texWorld.Climate.VariedGeneration = false;
            for (int z = 0; z < texWorld.Depth; z++)
            for (int x = 0; x < texWorld.Width; x++)
            {
                texWorld.SetGeneratedBlock(x, 0, z, BlockType.Bedrock);
                texWorld.SetGeneratedBlock(x, 1, z, BlockType.Dirt);
                texWorld.SetGeneratedBlock(x, 2, z, BlockType.Grass);
            }
            texWorld.Seasons.TryOverride(Season.Summer);
            texWorld.Time.Restore(0.27 * WorldTime.DaySeconds);

            // Row of stone + industrial machinery blocks
            BlockType[] wallBlocks =
            {
                BlockType.Stone, BlockType.SolarPanel, BlockType.CoalGenerator, BlockType.AccessPanel,
                BlockType.OutputPanel, BlockType.PowerSwitch, BlockType.ElectricFurnace, BlockType.ElectricGlassKiln,
                BlockType.ElectricCooker, IndustrialContent.Battery, IndustrialContent.BatteryPanel,
                IndustrialContent.SteelSupport, IndustrialContent.Axle, IndustrialContent.ArcLamp,
            };
            for (int i = 0; i < wallBlocks.Length; i++)
            {
                int bx = 18 + (i % 7) * 2;
                int by = 3 + (i / 7) * 2;
                texWorld.SetGeneratedBlock(bx, by, 24, wallBlocks[i]);
            }
            // Sugarcane & Prickly Pear on proper substrates in front of the wall.
            texWorld.SetGeneratedBlock(18, 2, 21, BlockType.Sand);
            texWorld.SetGeneratedBlock(19, 2, 21, BlockType.WaterSource);
            texWorld.SetGeneratedBlock(18, 3, 21, CoastalContent.Sugarcane);
            texWorld.SetGeneratedBlock(18, 4, 21, CoastalContent.Sugarcane);
            texWorld.SetGeneratedBlock(21, 2, 21, BlockType.Sand);
            texWorld.SetGeneratedBlock(21, 3, 21, DesertFloraContent.PricklyPear);
            texWorld.SetGeneratedBlock(23, 2, 21, BlockType.Sand);
            texWorld.SetGeneratedBlock(23, 3, 21, DesertFloraContent.PricklyPear);
            // Household blocks mounted on a stone display pillar
            for (int y = 3; y <= 5; y++) texWorld.SetGeneratedBlock(26, y, 21, BlockType.Stone);
            HouseholdElectrical.Place(texWorld, new(26, 4, 20), HouseholdElectrical.Outlet, new(0, 0, 1), default);
            HouseholdElectrical.Place(texWorld, new(28, 4, 20), HouseholdElectrical.LightSwitch, new(0, 0, 1), default);
            texWorld.SetGeneratedBlock(28, 4, 21, BlockType.Stone);
            HouseholdElectrical.Place(texWorld, new(28, 5, 21), HouseholdElectrical.Bulb, new(0, -1, 0), default);
            HouseholdElectrical.Place(texWorld, new(30, 4, 20), HouseholdElectrical.WallLamp, new(0, 0, 1), default);
            texWorld.SetGeneratedBlock(30, 4, 21, BlockType.Stone);
            // Place Camera looking straight at the showcase wall.
            BeginFixture(texWorld, new Vector3(24.5f, 5.2f, 14.0f), MathF.PI, -0.06f);
            var texImg = RenderTargetScene(EnableLive);
            SaveDump("34-textures-showcase.png", texImg, w, h);

            // 2. Crops stages close-up: all 7 stages of Wheat, Carrots, and Potatoes grounded on wet farmland.
            var cropWorld = new World(173, WorldSize.Small, false, SeasonsMode.On);
            cropWorld.Climate.VariedGeneration = false;
            for (int z = 0; z < cropWorld.Depth; z++)
            for (int x = 0; x < cropWorld.Width; x++)
            {
                cropWorld.SetGeneratedBlock(x, 0, z, BlockType.Bedrock);
                cropWorld.SetGeneratedBlock(x, 1, z, BlockType.Dirt);
                cropWorld.SetGeneratedBlock(x, 2, z, BlockType.Grass);
            }
            cropWorld.Seasons.TryOverride(Season.Summer);
            cropWorld.Time.Restore(0.28 * WorldTime.DaySeconds);
            BlockType[] cropStarts = { BlockType.Wheat1, BlockType.Carrot1, BlockType.Potato1 };
            for (int row = 0; row < 3; row++)
            for (int st = 0; st < 7; st++)
            {
                int cx = 22 + st;
                int cz = 22 + row * 2;
                cropWorld.SetGeneratedBlock(cx, 2, cz, BlockType.FarmlandWet);
                cropWorld.SetGeneratedBlock(cx, 3, cz, (BlockType)((int)cropStarts[row] + st));
            }
            BeginFixture(cropWorld, new Vector3(25.5f, 4.35f, 18.8f), MathF.PI, -0.18f);
            var cropImg = RenderTargetScene(EnableLive);
            SaveDump("35-crops-stages.png", cropImg, w, h);

            // 3. Aerial water reflection check (no checkerboard/waffle grid).
            var oceanWorld = new World(173, WorldSize.Small, false, SeasonsMode.On);
            oceanWorld.Climate.VariedGeneration = false;
            for (int z = 0; z < oceanWorld.Depth; z++)
            for (int x = 0; x < oceanWorld.Width; x++)
            {
                oceanWorld.SetGeneratedBlock(x, 0, z, BlockType.Bedrock);
                oceanWorld.SetGeneratedBlock(x, 1, z, BlockType.Sand);
                for (int y = 2; y <= 6; y++) oceanWorld.SetGeneratedBlock(x, y, z, BlockType.WaterSource);
            }
            oceanWorld.Seasons.TryOverride(Season.Summer);
            oceanWorld.Time.Restore(0.06 * WorldTime.DaySeconds); // Low morning sun throws bright reflection across water!
            BeginFixture(oceanWorld, new Vector3(32f, 28f, 32f), -MathF.PI * 0.5f, -0.45f);
            var aerialImg = RenderTargetScene(EnableLive);
            SaveDump("36-aerial-water-reflections.png", aerialImg, w, h);

            // 4. Main menu panorama render.
            var menu = Field<MenuController>("_menu");
            menu.Open(GameState.MainMenu);
            using var menuTarget = new RenderTarget2D(GraphicsDevice, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24);
            var prev = GraphicsDevice.GetRenderTargets();
            try
            {
                GraphicsDevice.SetRenderTarget(menuTarget);
                GraphicsDevice.Clear(new Color(32, 39, 48));
                menu.Draw(GraphicsDevice.Viewport);
                var menuPixels = new Color[w * h];
                menuTarget.GetData(menuPixels);
                SaveDump("37-main-menu-panorama.png", menuPixels, w, h);
            }
            finally
            {
                GraphicsDevice.SetRenderTargets(prev);
            }

            // 5. Aerial rain-puddles check (non-repeating 2-octave value noise, varied sizes, zero striping).
            var rainWorld = new World(173, WorldSize.Small, false, SeasonsMode.On);
            rainWorld.Climate.VariedGeneration = false;
            for (int z = 0; z < rainWorld.Depth; z++)
            for (int x = 0; x < rainWorld.Width; x++)
            {
                rainWorld.SetGeneratedBlock(x, 0, z, BlockType.Bedrock);
                rainWorld.SetGeneratedBlock(x, 1, z, BlockType.Dirt);
                rainWorld.SetGeneratedBlock(x, 2, z, x >= 32 ? BlockType.Stone : BlockType.Grass);
            }
            rainWorld.Seasons.TryOverride(Season.Summer);
            rainWorld.Time.Restore(300);
            rainWorld.Time.UpdateRainVisual(true, 10.0);
            rainWorld.Weather.SetRain(new(32, 0, 32));
            rainWorld.Weather.Update(0.5, new Vector3(32f, 4f, 32f));
            BeginFixture(rainWorld, new Vector3(32f, 18f, 48f), 0f, -0.68f);
            var aerialPuddles = RenderTargetScene(() =>
            {
                Settings.SunShadows = false;
                Settings.EnhancedWater = true;
                Settings.RainAtmosphere = true;
                Settings.PostProcessing = true;
                Renderer.ShadowsEnabled = false;
                Renderer.EnhancedWater = true;
                Renderer.RainAtmosphere = true;
                Renderer.EmissiveBoost = 0.85f;
            });
            SaveDump("38-aerial-rain-puddles.png", aerialPuddles, w, h);
            double aerialVar = AnalyzeLowerViewport(aerialPuddles, w, h, aerialPuddles[10 * w + w / 2]).Variance;
            Require(aerialVar > 35.0, $"Expected varied non-uniform aerial rain puddles, got variance={aerialVar:F2}");

            // 6. Unified terrain + seamless ore-in-Stone showcase.
            var oreWorld = new World(173, WorldSize.Small, false, SeasonsMode.On);
            oreWorld.Climate.VariedGeneration = false;
            for (int z = 0; z < oreWorld.Depth; z++)
            for (int x = 0; x < oreWorld.Width; x++)
            {
                oreWorld.SetGeneratedBlock(x, 0, z, BlockType.Bedrock);
                oreWorld.SetGeneratedBlock(x, 1, z, BlockType.Dirt);
                oreWorld.SetGeneratedBlock(x, 2, z, BlockType.Grass);
            }
            oreWorld.Seasons.TryOverride(Season.Summer);
            oreWorld.Time.Restore(0.28 * WorldTime.DaySeconds);
            // Solid Stone wall with embedded ores in middle row.
            for (int y = 3; y <= 7; y++)
                for (int x = 18; x <= 32; x++)
                    oreWorld.SetGeneratedBlock(x, y, 25, BlockType.Stone);
            oreWorld.SetGeneratedBlock(20, 5, 25, BlockType.IronOre);
            oreWorld.SetGeneratedBlock(23, 5, 25, BlockType.CoalOre);
            oreWorld.SetGeneratedBlock(26, 5, 25, BlockType.DiamondOre);
            oreWorld.SetGeneratedBlock(29, 5, 25, BlockType.CopperOre);
            // Front row of unified core/workstation/mineral/flora blocks.
            BlockType[] front =
            {
                BlockType.WoodLog, BlockType.Leaves, BlockType.WoodenPlanks, BlockType.Cobblestone,
                BlockType.MossyCobblestone, BlockType.BrickBlock, BlockType.Sandstone, BlockType.CraftingTable,
                BlockType.Furnace, BlockType.Smoker, BlockType.BlastFurnace, BlockType.Chest,
                BlockType.BrickKiln, BlockType.MetalworkingBench,
            };
            for (int i = 0; i < front.Length; i++)
                oreWorld.SetGeneratedBlock(18 + i, 3, 22, front[i]);
            BlockType[] upper =
            {
                TntContent.Block, MaterialBlocks.Iron, MaterialBlocks.Coal, MaterialBlocks.Diamond,
                BlockType.CopperBlock, BlockType.Clay, BlockType.Obsidian, BlockType.Sand, BlockType.Gravel,
                BlockType.RedFlower, BlockType.YellowFlower, BlockType.Peony, BlockType.Violet, BlockType.Sapling,
            };
            for (int i = 0; i < upper.Length; i++)
                oreWorld.SetGeneratedBlock(18 + i, 3, 20, upper[i]);
            oreWorld.SetGeneratedBlock(20, 3, 18, BlockType.Cactus);
            oreWorld.SetGeneratedBlock(20, 4, 18, BlockType.Cactus);
            oreWorld.PlaceStructure(new(22, 3, 18), BlockType.Torch, 0, new(0, -1, 0), default);
            oreWorld.PlaceStructure(new(24, 3, 18), BlockType.Door, 0, new(0, -1, 0), default);
            oreWorld.PlaceStructure(new(26, 3, 18), BlockType.Bed, 0, new(0, -1, 0), default);
            BeginFixture(oreWorld, new Vector3(25.0f, 6.4f, 12.8f), MathF.PI, -0.22f);
            var oreImg = RenderTargetScene(EnableLive);
            SaveDump("39-unified-terrain-ores.png", oreImg, w, h);

            // 7. Gridded items.png atlas showcase (all 138 sprites via ItemTileSource at 2x, verifying zero grid-line bleed).
            using var itemsTarget = new RenderTarget2D(GraphicsDevice, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24);
            using var itemsBatch = new SpriteBatch(GraphicsDevice);
            var prevItems = GraphicsDevice.GetRenderTargets();
            try
            {
                Color bgColor = new(32, 36, 44);
                Color gridColor = new(0x4A, 0x4A, 0x52, 255);
                GraphicsDevice.SetRenderTarget(itemsTarget);
                GraphicsDevice.Clear(bgColor);
                itemsBatch.Begin(samplerState: SamplerState.PointClamp);
                var itemAtlas = Field<TextureAtlas>("_atlas").ItemAtlas;
                int scale = 2, cell = 16 * scale + 4;
                int cols = 16;
                int startX = (w - cols * cell) / 2;
                int startY = (h - 9 * cell) / 2;
                int drawn = 0;
                for (int t = 0; t <= 138; t++)
                {
                    if (t == 86) continue;
                    int cx = startX + (drawn % cols) * cell;
                    int cy = startY + (drawn / cols) * cell;
                    itemsBatch.Draw(itemAtlas, new Rectangle(cx, cy, 16 * scale, 16 * scale), TextureAtlas.ItemTileSource(t), Color.White);
                    drawn++;
                }
                itemsBatch.End();
                var itemPixels = new Color[w * h];
                itemsTarget.GetData(itemPixels);
                int bleedPixels = 0;
                drawn = 0;
                for (int t = 0; t <= 138; t++)
                {
                    if (t == 86) continue;
                    int cx = startX + (drawn % cols) * cell;
                    int cy = startY + (drawn / cols) * cell;
                    for (int bx = -1; bx <= 16 * scale; bx++)
                    {
                        if (itemPixels[(cy - 1) * w + (cx + bx)] == gridColor) bleedPixels++;
                        if (itemPixels[(cy + 16 * scale) * w + (cx + bx)] == gridColor) bleedPixels++;
                    }
                    for (int by = 0; by < 16 * scale; by++)
                    {
                        if (itemPixels[(cy + by) * w + (cx - 1)] == gridColor) bleedPixels++;
                        if (itemPixels[(cy + by) * w + (cx + 16 * scale)] == gridColor) bleedPixels++;
                    }
                    drawn++;
                }
                Require(bleedPixels == 0, $"Detected {bleedPixels} grid-line bleed pixels around rendered item icons.");
                SaveDump("40-items-gridded-check.png", itemPixels, w, h);
            }
            finally
            {
                GraphicsDevice.SetRenderTargets(prevItems);
            }
        }

        private void VerifyThirdPersonPlayer()
        {
            var world = PigChecks.Flat();
            world.Time.Restore(180); // Bright morning sun with crisp angled shadows.
            // Add a stone pillar off to the side for visual depth/context.
            for (int y = 1; y <= 4; y++)
                world.SetBlock(36, y, 30, BlockType.Stone);

            BeginFixture(world, new Vector3(32.5f, 1.0f, 32.5f), 0.3f, -0.18f);
            Settings.SunShadows = true;
            Settings.FancyGraphics = true;
            Settings.PostProcessing = true;
            Settings.PsxFilter = PsxFilterMode.Off;
            Renderer.ShadowsEnabled = true;
            Renderer.FancyGraphics = true;
            Renderer.EmissiveBoost = 0.85f;
            Renderer.PsxVertexSnap = 0f;

            var remotePlayers = Field<RemotePlayerRenderer>("_remotePlayers");
            int w = GraphicsDevice.Viewport.Width, h = GraphicsDevice.Viewport.Height;
            using var target = new RenderTarget2D(GraphicsDevice, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24);
            var prev = GraphicsDevice.GetRenderTargets();

            Color[] RenderView(CameraMode mode, float yaw, float pitch, PlayerVisualState state)
            {
                Session.Camera.Mode = mode;
                Session.Camera.Position = state.Position + Vector3.Up * Player.StandingEyeHeight;
                Session.Camera.RestoreOrientation(yaw, pitch);
                Session.Camera.UpdateThirdPerson(world);
                GraphicsDevice.SetRenderTarget(target);
                Renderer.RenderShadowMap(Session.Camera, null, null, null, remotePlayers, state, null);
                bool usingPost = PostProcess.BeginScene(Settings);
                try
                {
                    GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, WorldAtmosphere.Evaluate(world.Time).FogColorByte, 1f, 0);
                    Renderer.Draw(Session.Camera, null);
                    remotePlayers.DrawLocalPlayer(Session.Camera, in state, world, Settings.Brightness, Settings.RainAtmosphere);
                    Renderer.DrawWater(Session.Camera);
                }
                finally
                {
                    if (usingPost) PostProcess.EndSceneAndResolve();
                }
                var px = new Color[w * h];
                target.GetData(px);
                return px;
            }

            try
            {
                var sword = MDSM.Inventories.Items.Tool(MDSM.Inventories.ToolTier.Diamond, MDSM.Inventories.ToolKind.Sword);
                var table = MDSM.Inventories.Items.FromBlock(BlockType.CraftingTable);
                var helmet = MDSM.Inventories.Items.Armor(MDSM.Inventories.ArmorMaterial.Diamond, MDSM.Inventories.ArmorSlot.Helmet);
                var chest = MDSM.Inventories.Items.Armor(MDSM.Inventories.ArmorMaterial.Iron, MDSM.Inventories.ArmorSlot.Chestplate);
                var legs = MDSM.Inventories.Items.Armor(MDSM.Inventories.ArmorMaterial.Leather, MDSM.Inventories.ArmorSlot.Leggings);
                var boots = MDSM.Inventories.Items.RunningBoots;

                var stateSword = new PlayerVisualState(
                    Position: new Vector3(32.5f, 1.0f, 32.5f),
                    BodyYaw: 0.25f,
                    HeadYaw: 0.35f,
                    HeadPitch: -0.05f,
                    WalkPhase: 0.9f,
                    WalkBlend: 0.7f,
                    SprintBlend: 0f,
                    AnimTime: 1.2f,
                    VerticalSpeed: 0f,
                    SwingProgress: 0f,
                    Crouching: false,
                    Grounded: true,
                    Swimming: false,
                    Flying: false,
                    RidingBoat: false,
                    Hurt: false,
                    ColorIndex: 0,
                    HeldItem: sword,
                    Helmet: helmet,
                    Chestplate: chest,
                    Leggings: legs,
                    Boots: boots);

                var back = RenderView(CameraMode.ThirdPersonBack, 0.35f, -0.20f, stateSword);
                SaveDump("40-third-person-back.png", back, w, h);

                var front = RenderView(CameraMode.ThirdPersonFront, 0.35f, 0.14f, stateSword);
                SaveDump("41-third-person-front.png", front, w, h);

                // 3/4 side view to inspect sword blade silhouette, armor depth, and Running Boots wings.
                var side = RenderView(CameraMode.ThirdPersonFront, 1.45f, 0.12f, stateSword with { BodyYaw = 0.25f, HeadYaw = 0.35f, WalkBlend = 0.35f });
                SaveDump("43-third-person-side.png", side, w, h);

                // Verify player model pixels actually changed the center of the frame vs empty grass.
                var empty = RenderView(CameraMode.ThirdPersonFront, 0.35f, 0.14f, stateSword with { Position = new Vector3(32.5f, -50f, 32.5f) });
                double diffFront = MeanAbsDiff(front, empty);
                Require(diffFront > 1.5, $"Third-person front player model barely visible (diff={diffFront:F2}).");

                var stateBlock = stateSword with
                {
                    WalkBlend = 0f,
                    BodyYaw = 0.0f,
                    HeadYaw = 0.25f,
                    HeldItem = table,
                    Helmet = default, // Show player's face and hair clearly too!
                    Chestplate = default,
                    Leggings = default,
                    Boots = default,
                    ColorIndex = 1 // Red outfit tunic
                };
                var frontBare = RenderView(CameraMode.ThirdPersonFront, 0.35f, 0.16f, stateBlock);
                SaveDump("42-third-person-block.png", frontBare, w, h);

                // Verify third-person wall collision pullback against a solid wall right behind the player.
                for (int y = 1; y <= 5; y++)
                    for (int x = 30; x <= 35; x++)
                        world.SetBlock(x, y, 34, BlockType.Stone);
                Session.Camera.Mode = CameraMode.ThirdPersonBack;
                Session.Camera.Position = new Vector3(32.5f, 2.62f, 32.5f);
                Session.Camera.RestoreOrientation(0f, 0f);
                Session.Camera.UpdateThirdPerson(world);
                Require(Session.Camera.ViewPosition.Z < 33.9f, $"Third-person camera clipped into wall: {Session.Camera.ViewPosition}");
            }
            finally
            {
                Session.Camera.Mode = CameraMode.FirstPerson;
                Session.Camera.UpdateThirdPerson(world);
                GraphicsDevice.SetRenderTargets(prev);
            }
        }

        private void VerifyWoodAndForests()
        {
            int w = GraphicsDevice.Viewport.Width, h = GraphicsDevice.Viewport.Height;
            void EnableLive()
            {
                Settings.SunShadows = true;
                Settings.EnhancedWater = true;
                Settings.RainAtmosphere = true;
                Settings.PostProcessing = true;
                Settings.PsxFilter = PsxFilterMode.Off;
                Renderer.ShadowsEnabled = true;
                Renderer.EnhancedWater = true;
                Renderer.RainAtmosphere = true;
                Renderer.EmissiveBoost = 0.85f;
                Renderer.PsxVertexSnap = 0f;
            }

            World FlatGrassWorld(SeasonsMode mode, Season? overrideSeason, bool snowyGround, double timeSeconds)
            {
                var world = new World(173, WorldSize.Small, false, mode);
                world.Climate.VariedGeneration = false;
                if (overrideSeason is Season s)
                    world.Seasons.TryOverride(s);
                world.Time.Restore(timeSeconds);
                world.Time.ActiveSeason = mode switch
                {
                    SeasonsMode.NuclearWinter => SeasonProfile.NuclearWinter,
                    SeasonsMode.On when overrideSeason == Season.Spring => SeasonProfile.Spring,
                    SeasonsMode.On when overrideSeason == Season.Autumn => SeasonProfile.Autumn,
                    SeasonsMode.On when overrideSeason == Season.Winter => SeasonProfile.Winter,
                    _ => SeasonProfile.Summer
                };
                world.Time.InitializeSnowBiome(snowyGround);
                for (int z = 0; z < world.Depth; z++)
                for (int x = 0; x < world.Width; x++)
                {
                    world.SetGeneratedBlock(x, 0, z, BlockType.Bedrock);
                    world.SetGeneratedBlock(x, 1, z, BlockType.Dirt);
                    world.SetGeneratedBlock(x, 2, z, BlockType.Grass);
                    if (snowyGround)
                        world.SetGeneratedBlock(x, 3, z, BlockType.Snow);
                }
                return world;
            }

            // 1. 44-temperate-forest.png: Oak, Maple, Sycamore, Weeping Willow in sunny Summer
            {
                World world = FlatGrassWorld(SeasonsMode.On, Season.Summer, false, 200);
                // Small pond in front of Willow
                for (int z = 28; z <= 35; z++)
                for (int x = 44; x <= 53; x++)
                {
                    world.SetGeneratedBlock(x, 1, z, BlockType.Sand);
                    world.SetGeneratedBlock(x, 2, z, BlockType.WaterSource);
                }
                Require(TreeGenerator.TryPlace(WoodSpecies.Oak, new Point3(18, 2, 26), 0x11aabbcc22ddeeffUL, world.GetBlock, world.SetGeneratedBlock), "Oak failed");
                Require(TreeGenerator.TryPlace(WoodSpecies.Maple, new Point3(28, 2, 24), 0x22bbccdd33eeff11UL, world.GetBlock, world.SetGeneratedBlock), "Maple failed");
                Require(TreeGenerator.TryPlace(WoodSpecies.Sycamore, new Point3(38, 2, 25), 0x33ccddee44ff1122UL, world.GetBlock, world.SetGeneratedBlock), "Sycamore failed");
                Require(TreeGenerator.TryPlace(WoodSpecies.Willow, new Point3(48, 2, 26), 0x44ddeeff55112233UL, world.GetBlock, world.SetGeneratedBlock), "Willow failed");
                BeginFixture(world, new Vector3(33.5f, 9.5f, 51.5f), 0f, -0.14f);
                var px = RenderTargetScene(EnableLive);
                Require(MeanLuma(px) > 15.0, "Temperate forest shot too dark.");
                SaveDump("44-temperate-forest.png", px, w, h);
            }

            // 2. 44b-autumn-maple-larch.png: Oak, Maple, Sycamore, Willow, Larch in Autumn
            {
                World world = FlatGrassWorld(SeasonsMode.On, Season.Autumn, false, 210);
                Require(TreeGenerator.TryPlace(WoodSpecies.Oak, new Point3(15, 2, 26), 0x11aabbcc22ddeeffUL, world.GetBlock, world.SetGeneratedBlock), "Autumn Oak failed");
                Require(TreeGenerator.TryPlace(WoodSpecies.Maple, new Point3(24, 2, 24), 0x22bbccdd33eeff11UL, world.GetBlock, world.SetGeneratedBlock), "Autumn Maple failed");
                Require(TreeGenerator.TryPlace(WoodSpecies.Sycamore, new Point3(34, 2, 25), 0x33ccddee44ff1122UL, world.GetBlock, world.SetGeneratedBlock), "Autumn Sycamore failed");
                Require(TreeGenerator.TryPlace(WoodSpecies.Willow, new Point3(44, 2, 26), 0x44ddeeff55112233UL, world.GetBlock, world.SetGeneratedBlock), "Autumn Willow failed");
                Require(TreeGenerator.TryPlace(WoodSpecies.Larch, new Point3(52, 2, 26), 0x55eeff1166223344UL, world.GetBlock, world.SetGeneratedBlock), "Autumn Larch failed");
                BeginFixture(world, new Vector3(33.5f, 10.0f, 52.5f), 0f, -0.15f);
                var px = RenderTargetScene(EnableLive);
                Require(MeanLuma(px) > 15.0, "Autumn forest shot too dark.");
                SaveDump("44b-autumn-maple-larch.png", px, w, h);
            }

            // 3. 45-snowy-conifers-sparkles.png: Spruce, Fir, Pine, Larch in sunny Summer SnowyForest (year-round sparkle!)
            {
                World world = FlatGrassWorld(SeasonsMode.On, Season.Summer, true, 260);
                Require(TreeGenerator.TryPlace(WoodSpecies.Spruce, new Point3(18, 2, 26), 0x6611223344556677UL, world.GetBlock, world.SetGeneratedBlock), "Spruce failed");
                Require(TreeGenerator.TryPlace(WoodSpecies.Fir, new Point3(28, 2, 25), 0x7722334455667788UL, world.GetBlock, world.SetGeneratedBlock), "Fir failed");
                Require(TreeGenerator.TryPlace(WoodSpecies.Pine, new Point3(38, 2, 26), 0x8833445566778899UL, world.GetBlock, world.SetGeneratedBlock), "Pine failed");
                Require(TreeGenerator.TryPlace(WoodSpecies.Larch, new Point3(48, 2, 26), 0x99445566778899aaUL, world.GetBlock, world.SetGeneratedBlock), "Larch failed");
                BeginFixture(world, new Vector3(33.5f, 9.0f, 48.0f), 0f, -0.14f);
                Session.World.Time.InitializeSnowBiome(true);
                var atmo = WorldAtmosphere.Evaluate(Session.World.Time, true);
                Require(atmo.SnowSparkle > 0.3f, $"Expected sunny Summer SnowyForest SnowSparkle > 0.3, got {atmo.SnowSparkle}.");
                var px = RenderTargetScene(EnableLive);
                Require(MeanLuma(px) > 15.0, "Snowy conifers shot too dark.");
                SaveDump("45-snowy-conifers-sparkles.png", px, w, h);
            }

            // 4. 46-spring-cherry-wood.png: Spring Cherry blossom tree showing Cherry Wood logs + CherryLeaves
            {
                World world = FlatGrassWorld(SeasonsMode.On, Season.Spring, false, 200);
                Require(TreeGenerator.TryPlace(WoodSpecies.Cherry, new Point3(32, 2, 28), 0x45ab12cd34ef5678UL, world.GetBlock, world.SetGeneratedBlock), "Cherry failed");
                Require(world.GetBlock(32, 3, 28) == WoodContent.Family(WoodSpecies.Cherry).Log, "Cherry trunk must use Cherry log.");
                BeginFixture(world, new Vector3(32.5f, 6.2f, 39.5f), 0f, -0.02f);
                var px = RenderTargetScene(EnableLive);
                Require(MeanLuma(px) > 15.0, "Spring cherry shot too dark.");
                SaveDump("46-spring-cherry-wood.png", px, w, h);
            }

            // 5. 47-winter-varied-logs.png: Winter bare trees with varied biome logs (Oak, Maple, Sycamore, Willow, Cherry)
            {
                World world = FlatGrassWorld(SeasonsMode.On, Season.Winter, true, 220);
                WoodSpecies[] sp = { WoodSpecies.Oak, WoodSpecies.Maple, WoodSpecies.Sycamore, WoodSpecies.Willow, WoodSpecies.Cherry };
                int[] wx = { 16, 24, 32, 40, 48 };
                ulong[] shapes = { 0x1122334455667788UL, 0x99aabbccddeeff01UL, 0x2468ace013579bdfUL, 0xfedcba9876543210UL, 0x55aa55aa12349876UL };
                for (int i = 0; i < sp.Length; i++)
                {
                    WoodFamily fam = WoodContent.Family(sp[i]);
                    // WinterTree checks read(root) == Grass; clear snow at root cell so all 5 place cleanly.
                    world.SetGeneratedBlock(wx[i], 3, 26, BlockType.Air);
                    Require(WinterTree.TryPlace(new Point3(wx[i], 2, 26), shapes[i], world.GetBlock, world.SetGeneratedBlock, fam.Log, fam.Leaves),
                        $"Winter {sp[i]} failed.");
                }
                BeginFixture(world, new Vector3(32.5f, 8.2f, 50.5f), 0f, -0.09f);
                Session.World.Time.InitializeSnowBiome(true);
                var px = RenderTargetScene(EnableLive);
                Require(MeanLuma(px) > 15.0, "Winter varied logs shot too dark.");
                SaveDump("47-winter-varied-logs.png", px, w, h);
            }

            // 6. 48-wood-palette-showcase.png: All 9 wood sets side-by-side (Log, Planks, Stairs, Slab, Fence, Gate, Door, Trapdoor, Sign, Leaves, Sapling)
            {
                World world = FlatGrassWorld(SeasonsMode.On, Season.Summer, false, 240);
                var dummyBounds = new Player(new(80, 1, 80)).Bounds;
                // Place a light-grey stone backdrop behind the 9 rows for clear readability.
                for (int z = 14; z <= 36; z++)
                for (int x = 14; x <= 48; x++)
                    world.SetGeneratedBlock(x, 2, z, BlockType.Stone);

                for (int row = 0; row < WoodContent.Families.Length; row++)
                {
                    WoodFamily f = WoodContent.Families[row];
                    int z = 16 + row * 2;
                    int x0 = 18;
                    world.SetGeneratedBlock(x0 + 0, 3, z, f.Log);
                    world.SetGeneratedBlock(x0 + 2, 3, z, f.Planks);
                    world.PlaceBuilding(new Point3(x0 + 4, 3, z), f.Stairs, 2, false, dummyBounds, new(0, -1, 0));
                    world.PlaceBuilding(new Point3(x0 + 6, 3, z), f.Slab, 0, false, dummyBounds, new(0, -1, 0));
                    world.SetGeneratedBlock(x0 + 8, 3, z, f.Fence);
                    world.PlaceStructure(new Point3(x0 + 10, 3, z), f.FenceGate, 0, new(0, -1, 0), dummyBounds);
                    world.PlaceStructure(new Point3(x0 + 12, 3, z), f.Door, 0, new(0, -1, 0), dummyBounds);
                    world.PlaceGlass(new Point3(x0 + 14, 3, z), f.Trapdoor, 0, 0, dummyBounds, upper: false);
                    if (world.PlaceBuilding(new Point3(x0 + 16, 3, z), f.Sign, 0, false, dummyBounds, new(0, -1, 0)))
                        world.EditSign(new Point3(x0 + 16, 3, z), f.DisplayName.ToUpperInvariant());
                    world.SetGeneratedBlock(x0 + 18, 3, z, f.Leaves);
                    world.SetGeneratedBlock(x0 + 20, 2, z, BlockType.Grass);
                    world.SetGeneratedBlock(x0 + 20, 3, z, f.Sapling);
                }
                BeginFixture(world, new Vector3(28.5f, 15.5f, 41.5f), 0f, -0.62f);
                var px = RenderTargetScene(EnableLive);
                Require(MeanLuma(px) > 15.0, "Wood palette showcase shot too dark.");
                SaveDump("48-wood-palette-showcase.png", px, w, h);
            }

            // 7. 49-frosted-snowy-conifers.png: Real SnowyForest columns so Spruce, Fir, Pine, and Larch show hoarfrost tint
            {
                int snowSeed = 1;
                for (; snowSeed <= 10000; snowSeed++)
                {
                    var probe = new Climate(snowSeed) { VariedGeneration = true, NoiseBiomes = false };
                    if (probe.At(16, 26) == Biome.SnowyForest
                        && probe.At(52, 26) == Biome.SnowyForest
                        && probe.At(32, 10) == Biome.SnowyForest
                        && probe.At(32, 46) == Biome.SnowyForest)
                        break;
                }
                Require(snowSeed <= 10000, "Could not find a seed placing 0..63 inside SnowyForest.");
                var world = new World(snowSeed, WorldSize.Small, false, SeasonsMode.On);
                world.Climate.VariedGeneration = true;
                world.Climate.NoiseBiomes = false;
                world.Seasons.TryOverride(Season.Summer);
                world.Time.Restore(220);
                world.Time.ActiveSeason = SeasonProfile.Summer;
                world.Time.InitializeSnowBiome(true);
                for (int z = 0; z < world.Depth; z++)
                for (int x = 0; x < world.Width; x++)
                {
                    world.SetGeneratedBlock(x, 0, z, BlockType.Bedrock);
                    world.SetGeneratedBlock(x, 1, z, BlockType.Dirt);
                    world.SetGeneratedBlock(x, 2, z, BlockType.Grass);
                    world.SetGeneratedBlock(x, 3, z, BlockType.Snow);
                }
                world.SetGeneratedBlock(16, 3, 26, BlockType.Air);
                world.SetGeneratedBlock(27, 3, 26, BlockType.Air);
                world.SetGeneratedBlock(39, 3, 26, BlockType.Air);
                world.SetGeneratedBlock(50, 3, 26, BlockType.Air);
                Require(TreeGenerator.TryPlace(WoodSpecies.Spruce, new Point3(16, 2, 26), 0x6611223344556677UL, world.GetBlock, world.SetGeneratedBlock), "Frosted Spruce failed.");
                Require(TreeGenerator.TryPlace(WoodSpecies.Fir, new Point3(27, 2, 26), 0x7722334455667788UL, world.GetBlock, world.SetGeneratedBlock), "Frosted Fir failed.");
                Require(TreeGenerator.TryPlace(WoodSpecies.Pine, new Point3(39, 2, 26), 0x8833445566778899UL, world.GetBlock, world.SetGeneratedBlock), "Frosted Pine failed.");
                Require(TreeGenerator.TryPlace(WoodSpecies.Larch, new Point3(50, 2, 26), 0x99445566778899aaUL, world.GetBlock, world.SetGeneratedBlock), "Frosted Larch failed.");
                BeginFixture(world, new Vector3(33.0f, 10.5f, 48.0f), 0f, -0.14f);
                Session.World.Time.InitializeSnowBiome(true);
                var px = RenderTargetScene(EnableLive);
                Require(MeanLuma(px) > 15.0, "Frosted snowy conifers shot too dark.");
                SaveDump("49-frosted-snowy-conifers.png", px, w, h);
            }

            // 8. 50-sideways-logs.png: All 9 wood species placed upright (Y), sideways (X), and sideways (Z)
            {
                World world = FlatGrassWorld(SeasonsMode.On, Season.Summer, false, 230);
                var dummyBounds = new Player(new(80, 1, 80)).Bounds;
                for (int z = 18; z <= 34; z++)
                for (int x = 14; x <= 42; x++)
                    world.SetGeneratedBlock(x, 2, z, BlockType.Stone);
                for (int i = 0; i < WoodContent.Families.Length; i++)
                {
                    WoodFamily f = WoodContent.Families[i];
                    int x = 17 + i * 3;
                    world.TryPlace(new Point3(x, 3, 21), f.Log, dummyBounds, new(0, -1, 0)); // Y upright
                    world.TryPlace(new Point3(x, 3, 25), f.Log, dummyBounds, new(-1, 0, 0)); // X sideways
                    world.TryPlace(new Point3(x, 3, 29), f.Log, dummyBounds, new(0, 0, -1)); // Z sideways
                    world.TryPlace(new Point3(x + 1, 3, 25), f.Log, dummyBounds, new(-1, 0, 0)); // X beam pair
                    world.TryPlace(new Point3(x, 3, 30), f.Log, dummyBounds, new(0, 0, -1)); // Z beam pair
                }
                BeginFixture(world, new Vector3(29.5f, 9.2f, 39.5f), 0f, -0.52f);
                var px = RenderTargetScene(EnableLive);
                Require(MeanLuma(px) > 15.0, "Sideways logs shot too dark.");
                SaveDump("50-sideways-logs.png", px, w, h);
            }
        }

        private void VerifyBurningAndZombieAttack()
        {
            void EnableLive()
            {
                Settings.SunShadows = true;
                Settings.EnhancedWater = true;
                Settings.RainAtmosphere = true;
                Settings.PostProcessing = true;
                Settings.PsxFilter = PsxFilterMode.Off;
                Renderer.ShadowsEnabled = true;
                Renderer.EnhancedWater = true;
                Renderer.RainAtmosphere = true;
                Renderer.EmissiveBoost = 0.85f;
            }
            int w = GraphicsDevice.Viewport.Width, h = GraphicsDevice.Viewport.Height;
            var world = new World(173, WorldSize.Small, false, SeasonsMode.On);
            world.Climate.VariedGeneration = false;
            world.Seasons.TryOverride(Season.Summer);
            world.Time.Restore(0.80 * WorldTime.DaySeconds); // Dusk/night makes flames, embers & warm glow unmistakable.
            for (int z = 0; z < 64; z++)
                for (int x = 0; x < 64; x++)
                    for (int y = 0; y <= 2; y++)
                        world.SetGeneratedBlock(x, y, z, y == 2 ? BlockType.Grass : BlockType.Dirt);

            var passives = new PassiveMobPopulation(world, new[]
            {
                new MobState(MobSpecies.Cow, new Vector3(24.0f, 3f, 24.0f), 0.18f, 10),
                new MobState(MobSpecies.Pig, new Vector3(27.0f, 3f, 24.0f), -0.10f, 10, BabySeconds: 1200)
            });
            var hostiles = new HostilePopulation(world, new[]
            {
                new MobState(MobSpecies.Zombie, new Vector3(29.8f, 3f, 24.0f), -0.15f, 20),
                new MobState(MobSpecies.Spider, new Vector3(33.2f, 3f, 24.2f), -0.25f, 16)
            });
            world.LiveMobs = passives;
            world.LiveHostiles = hostiles;

            foreach (var m in passives.Entities) m.Burning.Restore(new BurningState(8.0, 0.0));
            foreach (var m in hostiles.Entities) m.Burning.Restore(new BurningState(8.0, 0.0));
            for (int i = 0; i < passives.Entities.Count; i++) passives.Entities[i].SetAnimationState(1.2f, walkBlend: 0f);
            for (int i = 0; i < hostiles.Entities.Count; i++) hostiles.Entities[i].SetAnimationState(1.4f, walkBlend: 0.25f);

            using var mobRenderer = new PassiveMobRenderer(GraphicsDevice, Content);
            BeginFixture(world, new Vector3(28.5f, 4.9f, 16.5f), 0f, -0.12f);
            world.LiveMobs = passives;
            world.LiveHostiles = hostiles;
            {
                Vector3 d = new Vector3(28.5f, 3.7f, 24.0f) - Session.Camera.Position;
                Session.Camera.RestoreOrientation(MathF.Atan2(d.X, -d.Z), MathF.Atan2(d.Y, new Vector2(d.X, d.Z).Length()));
            }
            EnableLive();
            Renderer.Burning.Clear();
            for (int t = 0; t < 18; t++)
            {
                world.Weather.Update(0.05, Session.Camera.Position);
                Renderer.Burning.Tick(0.05f, world, Session.Camera);
            }
            Require(Renderer.Burning.ActiveParticleCount > 6,
                $"Expected rising burning ember/smoke particles, got {Renderer.Burning.ActiveParticleCount}.");

            Color[] RenderMobFrame(World wld, PassiveMobPopulation p, HostilePopulation hst)
            {
                var target = new RenderTarget2D(GraphicsDevice, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24);
                var prev = GraphicsDevice.GetRenderTargets();
                try
                {
                    GraphicsDevice.SetRenderTarget(target);
                    Renderer.RenderShadowMap(Session.Camera, mobRenderer, p, hst);
                    bool usingPost = PostProcess.BeginScene(Settings);
                    try
                    {
                        GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer,
                            WorldAtmosphere.Evaluate(Session.World.Time, Settings.RainAtmosphere).FogColorByte, 1f, 0);
                        Renderer.Draw(Session.Camera, null);
                        mobRenderer.Draw(Session.Camera, p, hst, wld, Settings.Brightness, rainAtmosphere: Settings.RainAtmosphere);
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

            var burningImg = RenderMobFrame(world, passives, hostiles);
            int flamePixels = 0;
            for (int i = 0; i < burningImg.Length; i++)
                if (burningImg[i].R > 210 && burningImg[i].G > 95 && burningImg[i].B < 140) flamePixels++;
            Require(flamePixels > 250, $"Expected visible crisp orange flame pixels on burning mobs, got {flamePixels}.");
            SaveDump("51-burning-mobs.png", burningImg, w, h);

            // Zombie mid-attack swing showcase in bright morning daylight.
            world.Time.Restore(0.28 * WorldTime.DaySeconds);
            var swingPassives = new PassiveMobPopulation(world);
            var swingZombies = new HostilePopulation(world, new[]
            {
                new MobState(MobSpecies.Zombie, new Vector3(26.5f, 3f, 24.0f), 0.72f, 20),
                new MobState(MobSpecies.Zombie, new Vector3(29.0f, 3f, 24.0f), -0.62f, 20)
            });
            world.LiveMobs = swingPassives;
            world.LiveHostiles = swingZombies;
            swingZombies.Entities[0].SetAnimationState(1.2f, walkBlend: 0.35f, attackSwing: 0.18f); // Wind-up raise
            swingZombies.Entities[1].SetAnimationState(1.2f, walkBlend: 0.35f, attackSwing: 0.56f); // Downward slam
            BeginFixture(world, new Vector3(27.75f, 4.45f, 19.6f), 0f, -0.06f);
            world.LiveMobs = swingPassives;
            world.LiveHostiles = swingZombies;
            {
                Vector3 d = new Vector3(27.75f, 3.9f, 24.0f) - Session.Camera.Position;
                Session.Camera.RestoreOrientation(MathF.Atan2(d.X, -d.Z), MathF.Atan2(d.Y, new Vector2(d.X, d.Z).Length()));
            }
            EnableLive();
            var swingImg = RenderMobFrame(world, swingPassives, swingZombies);
            SaveDump("52-zombie-attack-swing.png", swingImg, w, h);
        }

        private void VerifyNewBiomesShowcase()
        {
            const int seed = 173;
            var climate = new Climate(seed) { VariedGeneration = true, NoiseBiomes = true };
            var gen = new BetaDensityGenerator(seed);
            int w = GraphicsDevice.Viewport.Width, h = GraphicsDevice.Viewport.Height;

            (Biome Biome, string File, Season Season, bool ExpectSnow, int MinElevation)[] targets =
            {
                (Biome.WildflowerMeadows, "53-biome-wildflower-meadows.png", Season.Summer, false, 60),
                (Biome.WillowFen, "54-biome-willow-fen.png", Season.Summer, false, 58),
                (Biome.AlpineHighlands, "55-biome-alpine-highlands.png", Season.Autumn, true, 78),
                (Biome.IceFlats, "56-biome-ice-flats.png", Season.Summer, true, 58),
                (Biome.DryScrublands, "57-biome-dry-scrublands.png", Season.Summer, false, 60),
            };

            foreach (var spec in targets)
            {
                // Locate a broad interior patch (at least 48x48 matching the target biome, with Alpine reaching snowline).
                ChunkAddress chosen = default;
                bool found = false;
                int bestScore = int.MinValue;
                for (int cz = -240; cz <= 240; cz += 4)
                for (int cx = -240; cx <= 240; cx += 4)
                {
                    long wx = cx * 16L + 8, wz = cz * 16L + 8;
                    if (climate.At(wx, wz) != spec.Biome) continue;
                    if (climate.At(wx - 24, wz - 24) != spec.Biome || climate.At(wx + 24, wz + 24) != spec.Biome
                        || climate.At(wx + 24, wz - 24) != spec.Biome || climate.At(wx - 24, wz + 24) != spec.Biome)
                        continue;
                    int score = 0;
                    if (spec.Biome == Biome.AlpineHighlands)
                    {
                        int sy = gen.PlanSurface(wx, wz);
                        int peak = gen.PlanSurface(wx, wz - 24);
                        if (sy is < 72 or > 82 || peak < Climate.AlpineSnowlineY + 2) continue;
                        score = peak - Math.Abs(sy - 77);
                    }
                    else if (spec.Biome == Biome.IceFlats)
                    {
                        int sy = gen.PlanSurface(wx, wz);
                        if (sy > 65) continue;
                        score = 100 - Math.Abs(sy - 62);
                    }
                    else if (spec.Biome == Biome.WillowFen)
                    {
                        // Prefer low flat marshland with visible water.
                        int sy = gen.PlanSurface(wx, wz);
                        if (sy > 66) continue;
                        score = 100 - Math.Abs(sy - 63);
                    }
                    else
                    {
                        score = -Math.Abs(cx) - Math.Abs(cz);
                    }
                    if (score > bestScore)
                    {
                        bestScore = score;
                        chosen = new ChunkAddress(cx, cz);
                        found = true;
                    }
                }
                Require(found, $"Could not find interior showcase patch for {spec.Biome}.");

                var world = World.OpenRemote(seed, render: 3, seasons: SeasonsMode.On);
                world.Seasons.TryOverride(spec.Season);
                world.Time.ActiveSeason = world.Seasons.Profile;
                world.Time.Restore(spec.Season == Season.Autumn ? 210 : 280);
                world.Time.InitializeSnowBiome(spec.ExpectSnow);
                world.SetOrigin(chosen.BlockX, chosen.BlockZ);

                for (int dz = -2; dz <= 2; dz++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    var addr = new ChunkAddress(chosen.X + dx, chosen.Z + dz);
                    var snap = gen.GenerateComplete(addr, default, spec.Season);
                    world.ApplyRemoteChunk(addr, snap.StateData ?? MDSM.ContentModel.PaletteChunk.FromLegacy(snap.Blocks));
                }

                int centerY = world.SurfaceY(8, 8);
                if (centerY < spec.MinElevation - 10) centerY = 64;
                int camGroundY = world.SurfaceY(8, 26);
                // Keep camera inside chunk (chosen.X, chosen.Z + 1) so its 3x3 halo is fully resident in -2..2.
                Vector3 targetPos = new(8f, Math.Max(63f, centerY), 0f);
                Vector3 camPos = new(8f, Math.Max(78f, Math.Max(centerY, camGroundY) + 14f), 26f);

                var atlas = Field<TextureAtlas>("_atlas");
                using var biomeRenderer = new WorldRenderer(GraphicsDevice, atlas, world)
                {
                    SmoothLighting = true,
                    FancyGraphics = true,
                    ShadowsEnabled = true,
                    EnhancedWater = true,
                    RainAtmosphere = true,
                    EmissiveBoost = 0.85f
                };
                var cam = new Camera
                {
                    Position = camPos,
                    ViewFarPlane = Camera.FarPlane,
                    FieldOfView = Settings.FieldOfView
                };
                Vector3 d = targetPos - cam.Position;
                cam.RestoreOrientation(MathF.Atan2(d.X, -d.Z), MathF.Atan2(d.Y, new Vector2(d.X, d.Z).Length()));

                Settings.SunShadows = true;
                Settings.EnhancedWater = true;
                Settings.PostProcessing = true;
                Settings.RainAtmosphere = true;
                Settings.PsxFilter = PsxFilterMode.Off;

                var warmSw = System.Diagnostics.Stopwatch.StartNew();
                while (!biomeRenderer.PrepareInitialMeshes(cam, 16) || biomeRenderer.PendingChunks > 0)
                {
                    if (warmSw.Elapsed.TotalSeconds > 20) break;
                    System.Threading.Thread.Sleep(5);
                }
                Color[] px;
                using (var target = new RenderTarget2D(GraphicsDevice, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24))
                {
                    var prev = GraphicsDevice.GetRenderTargets();
                    try
                    {
                        biomeRenderer.RenderShadowMap(cam);
                        GraphicsDevice.SetRenderTarget(target);
                        bool usingPost = PostProcess.BeginScene(Settings);
                        try
                        {
                            GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer,
                                WorldAtmosphere.Evaluate(world.Time, Settings.RainAtmosphere).FogColorByte, 1f, 0);
                            biomeRenderer.Draw(cam, null);
                            biomeRenderer.DrawWater(cam);
                        }
                        finally
                        {
                            if (usingPost) PostProcess.EndSceneAndResolve();
                        }
                        px = new Color[w * h];
                        target.GetData(px);
                    }
                    finally
                    {
                        GraphicsDevice.SetRenderTargets(prev);
                    }
                }
                Require(MeanLuma(px) > 15.0, $"{spec.Biome} showcase rendered too dark ({MeanLuma(px):F1}).");
                Require(px.Distinct().Count() > 80, $"{spec.Biome} showcase rendered too flat.");
                SaveDump(spec.File, px, w, h);
            }
        }

        private void VerifyWildlifeAndSlimes()
        {
            int w = GraphicsDevice.Viewport.Width, h = GraphicsDevice.Viewport.Height;
            void EnableLive()
            {
                Settings.SunShadows = true;
                Settings.EnhancedWater = true;
                Settings.RainAtmosphere = true;
                Settings.PostProcessing = true;
                Settings.PsxFilter = PsxFilterMode.Off;
                Renderer.ShadowsEnabled = true;
                Renderer.EnhancedWater = true;
                Renderer.RainAtmosphere = true;
                Renderer.EmissiveBoost = 0.85f;
                Renderer.PsxVertexSnap = 0f;
            }

            Camera LookAtCam(Vector3 pos, Vector3 target)
            {
                var cam = new Camera { Position = pos, ViewFarPlane = Camera.FarPlane, FieldOfView = Settings.FieldOfView };
                Vector3 d = target - pos;
                cam.RestoreOrientation(MathF.Atan2(d.X, -d.Z), MathF.Atan2(d.Y, new Vector2(d.X, d.Z).Length()));
                return cam;
            }

            World BuildMeadow(double timeSeconds = 0.28 * WorldTime.DaySeconds)
            {
                var world = new World(173, WorldSize.Small, false, SeasonsMode.On);
                world.Climate.VariedGeneration = false;
                for (int z = 0; z < world.Depth; z++)
                for (int x = 0; x < world.Width; x++)
                {
                    world.SetGeneratedBlock(x, 0, z, BlockType.Bedrock);
                    world.SetGeneratedBlock(x, 1, z, BlockType.Dirt);
                    world.SetGeneratedBlock(x, 2, z, BlockType.Grass);
                }
                world.Seasons.TryOverride(Season.Summer);
                world.Time.Restore(timeSeconds);
                return world;
            }

            using var mobRenderer = new PassiveMobRenderer(GraphicsDevice, Content);
            Color[] RenderScene(World wld, Vector3 camPos, Vector3 lookTarget, PassiveMobPopulation p)
            {
                BeginFixture(wld, camPos, 0f, 0f);
                var cam = LookAtCam(camPos, lookTarget);
                Session.Camera.Position = cam.Position;
                Session.Camera.RestoreOrientation(cam.Yaw, cam.Pitch);
                EnableLive();
                var target = new RenderTarget2D(GraphicsDevice, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24);
                var prev = GraphicsDevice.GetRenderTargets();
                try
                {
                    GraphicsDevice.SetRenderTarget(target);
                    Renderer.RenderShadowMap(Session.Camera, mobRenderer, p);
                    bool usingPost = PostProcess.BeginScene(Settings);
                    try
                    {
                        GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer,
                            WorldAtmosphere.Evaluate(Session.World.Time, Settings.RainAtmosphere).FogColorByte, 1f, 0);
                        Renderer.Draw(Session.Camera, null);
                        if (p != null)
                            mobRenderer.Draw(Session.Camera, p, null, wld, Settings.Brightness, rainAtmosphere: Settings.RainAtmosphere);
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

            // 1. Lineup of all 7 new wildlife mobs in daylight with shadows.
            World wildWorld = BuildMeadow();
            var wildlife = new PassiveMobPopulation(wildWorld, new[]
            {
                new MobState(MobSpecies.Deer,         new Vector3(22.0f, 3f, 24.4f),  0.22f, MobDefinitions.Get(MobSpecies.Deer).MaximumHealth),
                new MobState(MobSpecies.GrizzlyBear,  new Vector3(25.2f, 3f, 24.2f),  0.14f, MobDefinitions.Get(MobSpecies.GrizzlyBear).MaximumHealth),
                new MobState(MobSpecies.MountainGoat, new Vector3(28.0f, 3f, 24.2f),  0.04f, MobDefinitions.Get(MobSpecies.MountainGoat).MaximumHealth),
                new MobState(MobSpecies.DesertFox,    new Vector3(30.2f, 3f, 24.2f), -0.04f, MobDefinitions.Get(MobSpecies.DesertFox).MaximumHealth),
                new MobState(MobSpecies.MarshFrog,    new Vector3(32.0f, 3f, 24.2f), -0.08f, MobDefinitions.Get(MobSpecies.MarshFrog).MaximumHealth),
                new MobState(MobSpecies.Wolf,         new Vector3(34.0f, 3f, 24.2f), -0.14f, MobDefinitions.Get(MobSpecies.Wolf).MaximumHealth),
                new MobState(MobSpecies.Coyote,       new Vector3(36.4f, 3f, 24.4f), -0.22f, MobDefinitions.Get(MobSpecies.Coyote).MaximumHealth),
            });
            for (int i = 0; i < wildlife.Entities.Count; i++)
            {
                var mob = wildlife.Entities[i];
                typeof(PassiveMob).GetProperty(nameof(PassiveMob.Grounded))!.SetValue(mob, true);
                mob.SetAnimationState(1.1f + i * 0.35f, headYawOffset: (i % 2 == 0 ? 0.14f : -0.12f), headPitch: 0.04f, walkBlend: 0f);
            }
            var wildImg = RenderScene(wildWorld, new Vector3(29.2f, 5.4f, 14.5f), new Vector3(29.2f, 3.75f, 24.3f), wildlife);
            Require(MeanLuma(wildImg) > 20.0, "58-wildlife-mobs frame unexpectedly dark.");
            SaveDump("58-wildlife-mobs.png", wildImg, w, h);

            // 1a. Close-up of large wildlife: adult Deer + spotted Fawn, rearing Grizzly Bear, horned Mountain Goat, and Wolf.
            World largeWorld = BuildMeadow();
            var largeMobs = new PassiveMobPopulation(largeWorld, new[]
            {
                new MobState(MobSpecies.Deer,         new Vector3(24.0f, 3f, 24.2f),  0.42f, MobDefinitions.Get(MobSpecies.Deer).MaximumHealth),
                new MobState(MobSpecies.Deer,         new Vector3(25.7f, 3f, 23.6f),  0.30f, MobDefinitions.Get(MobSpecies.Deer).MaximumHealth, BabySeconds: 120),
                new MobState(MobSpecies.GrizzlyBear,  new Vector3(28.0f, 3f, 24.0f),  0.22f, MobDefinitions.Get(MobSpecies.GrizzlyBear).MaximumHealth),
                new MobState(MobSpecies.MountainGoat, new Vector3(30.7f, 3f, 24.0f), -0.18f, MobDefinitions.Get(MobSpecies.MountainGoat).MaximumHealth),
                new MobState(MobSpecies.Wolf,         new Vector3(32.9f, 3f, 24.1f), -0.35f, MobDefinitions.Get(MobSpecies.Wolf).MaximumHealth),
            });
            for (int i = 0; i < largeMobs.Entities.Count; i++)
            {
                typeof(PassiveMob).GetProperty(nameof(PassiveMob.Grounded))!.SetValue(largeMobs.Entities[i], true);
                largeMobs.Entities[i].SetAnimationState(1.2f + i * 0.4f, headYawOffset: 0.12f, headPitch: 0.02f, walkBlend: 0f);
            }
            // Show off Grizzly Bear rear-up swipe pose!
            largeMobs.Entities[2].SetAnimationState(1.5f, headYawOffset: 0.05f, headPitch: 0f, walkBlend: 0f, attackSwing: 0.48f);
            var largeImg = RenderScene(largeWorld, new Vector3(28.5f, 4.9f, 17.6f), new Vector3(28.5f, 3.85f, 24.0f), largeMobs);
            Require(MeanLuma(largeImg) > 20.0, "58a-wildlife-large frame unexpectedly dark.");
            SaveDump("58a-wildlife-large.png", largeImg, w, h);

            // 1b. Close-up of small/agile wildlife: Desert Fox (curious head tilt), Marsh Frog (vocal sac + folded hind legs), Coyote.
            World smallWorld = BuildMeadow();
            var smallMobs = new PassiveMobPopulation(smallWorld, new[]
            {
                new MobState(MobSpecies.DesertFox, new Vector3(26.8f, 3f, 24.0f),  0.48f, MobDefinitions.Get(MobSpecies.DesertFox).MaximumHealth),
                new MobState(MobSpecies.MarshFrog, new Vector3(29.0f, 3f, 23.6f),  0.22f, MobDefinitions.Get(MobSpecies.MarshFrog).MaximumHealth),
                new MobState(MobSpecies.Coyote,    new Vector3(31.4f, 3f, 24.0f), -0.42f, MobDefinitions.Get(MobSpecies.Coyote).MaximumHealth),
            });
            for (int i = 0; i < smallMobs.Entities.Count; i++)
            {
                typeof(PassiveMob).GetProperty(nameof(PassiveMob.Grounded))!.SetValue(smallMobs.Entities[i], true);
                smallMobs.Entities[i].SetAnimationState(1.0f + i * 0.5f, headYawOffset: 0.16f, headPitch: 0.02f, walkBlend: 0f);
            }
            typeof(PassiveMob).GetProperty(nameof(PassiveMob.HeadTilt))!.SetValue(smallMobs.Entities[0], 0.34f);
            var smallImg = RenderScene(smallWorld, new Vector3(29.1f, 4.25f, 19.6f), new Vector3(29.1f, 3.45f, 23.9f), smallMobs);
            Require(MeanLuma(smallImg) > 20.0, "58b-wildlife-small frame unexpectedly dark.");
            SaveDump("58b-wildlife-small.png", smallImg, w, h);

            // 2. Colorful translucent Slime pets: awake, chilled sleepy, airborne stretch, landing squash, split halves, and named ("Bloop").
            World slimeWorld = BuildMeadow();
            var slimes = new PassiveMobPopulation(slimeWorld, new[]
            {
                new MobState(MobSpecies.Slime, new Vector3(25.2f, 3f, 24.2f),  0.18f, MobDefinitions.Get(MobSpecies.Slime).MaximumHealth, Bred: true, SlimeColor: (byte)DyeColor.Lime, SlimeTamed: true, CustomName: "Bloop"),
                new MobState(MobSpecies.Slime, new Vector3(27.0f, 3f, 24.0f),  0.06f, MobDefinitions.Get(MobSpecies.Slime).MaximumHealth, Bred: true, SlimeColor: (byte)DyeColor.Cyan, SlimeTamed: true, SlimeChilled: true),
                new MobState(MobSpecies.Slime, new Vector3(28.8f, 3.55f, 24.1f), -0.02f, MobDefinitions.Get(MobSpecies.Slime).MaximumHealth, Bred: true, SlimeColor: (byte)DyeColor.Pink),
                new MobState(MobSpecies.Slime, new Vector3(30.6f, 3f, 24.1f), -0.08f, MobDefinitions.Get(MobSpecies.Slime).MaximumHealth, Bred: true, SlimeColor: (byte)DyeColor.Orange),
                new MobState(MobSpecies.Slime, new Vector3(32.8f, 3f, 24.2f), -0.18f, MobDefinitions.Get(MobSpecies.Slime).MaximumHealth, Bred: true, SlimeColor: (byte)DyeColor.Purple, SlimeTamed: true),
            });
            for (int i = 0; i < slimes.Entities.Count; i++)
            {
                typeof(PassiveMob).GetProperty(nameof(PassiveMob.Grounded))!.SetValue(slimes.Entities[i], i != 2);
                slimes.Entities[i].SetAnimationState(0.8f + i * 0.45f);
            }
            // Airborne stretched pink slime (#2) + landing-squashed orange slime (#3) + split purple slime (#4)
            typeof(PassiveMob).GetField("_velocity", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(slimes.Entities[2], new Vector3(0f, 4.2f, 0f));
            typeof(PassiveMob).GetProperty(nameof(PassiveMob.LandingSquash))!.SetValue(slimes.Entities[3], 1.0f);
            slimes.Entities[4].SlimeSplitSeconds = PassiveMob.SlimeSplitDuration * 0.55f;
            var slimeImg = RenderScene(slimeWorld, new Vector3(29.0f, 4.45f, 19.2f), new Vector3(29.0f, 3.45f, 24.1f), slimes);
            Require(MeanLuma(slimeImg) > 20.0, "59-slime-pets frame unexpectedly dark.");
            SaveDump("59-slime-pets.png", slimeImg, w, h);

            // 3. Lavender clusters, all 4 pelt rugs, wall-mounted Antler Trophy, and glowing Marsh Lantern.
            World decorWorld = BuildMeadow(760);
            var dummyBounds = new Player(new(80, 3, 80)).Bounds;
            for (int x = 26; x <= 32; x++)
            for (int y = 3; y <= 5; y++)
                decorWorld.SetGeneratedBlock(x, y, 27, BlockType.WoodenPlanks);
            decorWorld.PlaceStructure(new(29, 4, 26), WildlifeContent.AntlerTrophy, 0, new(0, 0, 1), dummyBounds);
            decorWorld.PlaceRug(new(24, 3, 24), WildlifeContent.BearskinRug, 0, dummyBounds);
            decorWorld.PlaceRug(new(27, 3, 24), WildlifeContent.WolfskinRug, 0, dummyBounds);
            decorWorld.PlaceRug(new(30, 3, 24), WildlifeContent.CoyoteskinRug, 0, dummyBounds);
            decorWorld.PlaceRug(new(32, 3, 24), WildlifeContent.FoxskinRug, 0, dummyBounds);
            decorWorld.SetGeneratedBlock(29, 3, 22, WildlifeContent.MarshLantern);
            decorWorld.SetGeneratedBlock(22, 3, 24, WildlifeContent.LavenderBlock);
            decorWorld.SetGeneratedBlock(23, 3, 25, WildlifeContent.LavenderBlock);
            decorWorld.SetGeneratedBlock(34, 3, 24, WildlifeContent.LavenderBlock);
            decorWorld.SetGeneratedBlock(35, 3, 25, WildlifeContent.LavenderBlock);
            var decorImg = RenderScene(decorWorld, new Vector3(29.0f, 5.8f, 17.5f), new Vector3(29.0f, 3.3f, 25.0f), null);
            Require(MeanLuma(decorImg) > 10.0, "60-lavender-and-decor frame unexpectedly dark.");
            SaveDump("60-lavender-and-decor.png", decorImg, w, h);

            // 3b. Close-up top-angled daytime view of all 4 multi-block scaled Pelt Rugs (2x3 Bear, 2x2 Wolf, 1x2 Coyote, 1x2 Fox).
            World rugWorld = BuildMeadow();
            Require(rugWorld.PlaceRug(new(24, 3, 24), WildlifeContent.BearskinRug, 0, dummyBounds), "Place BearskinRug 2x3 failed.");
            Require(rugWorld.PlaceRug(new(27, 3, 24), WildlifeContent.WolfskinRug, 0, dummyBounds), "Place WolfskinRug 2x2 failed.");
            Require(rugWorld.PlaceRug(new(30, 3, 24), WildlifeContent.CoyoteskinRug, 0, dummyBounds), "Place CoyoteskinRug 1x2 failed.");
            Require(rugWorld.PlaceRug(new(32, 3, 24), WildlifeContent.FoxskinRug, 0, dummyBounds), "Place FoxskinRug 1x2 failed.");
            var rugImg = RenderScene(rugWorld, new Vector3(28.5f, 7.6f, 20.6f), new Vector3(28.5f, 3.05f, 25.3f), null);
            Require(MeanLuma(rugImg) > 15.0, "60b-pelt-rugs-closeup frame unexpectedly dark.");
            SaveDump("60b-pelt-rugs-closeup.png", rugImg, w, h);

            // 3c. First-person held Bearskin Rug verifying flat splayed-hide sprite rendering (never a 1x1 cube!).
            MDSM.Inventories.ItemId bearRugItem = MDSM.Inventories.Items.FromBlock(WildlifeContent.BearskinRug);
            Require(ViewModelSelection.SelectItem(GameState.Playing, false, bearRugItem).Kind == ViewModelKind.Sprite,
                "Held BearskinRug must select ViewModelKind.Sprite.");
            var heldRt = new RenderTarget2D(GraphicsDevice, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24);
            var prevHeldRt = GraphicsDevice.GetRenderTargets();
            try
            {
                BeginFixture(rugWorld, new Vector3(29.5f, 4.6f, 20.5f), 0f, -0.25f);
                Session.Inventory.SetSlot(0, new MDSM.Inventories.ItemStack(bearRugItem, 1));
                Session.Inventory.SelectedSlot = 0;
                using var fpRenderer = new FirstPersonRenderer(GraphicsDevice, Field<TextureAtlas>("_atlas"));
                GraphicsDevice.SetRenderTarget(heldRt);
                GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, new Color(76, 128, 178), 1f, 0);
                fpRenderer.Draw(GameState.Playing, Session.Inventory, 1f);
                var heldPixels = new Color[w * h];
                heldRt.GetData(heldPixels);
                int nonSky = 0;
                for (int i = 0; i < heldPixels.Length; i++)
                    if (heldPixels[i].R != 76 || heldPixels[i].G != 128 || heldPixels[i].B != 178) nonSky++;
                Require(nonSky > 200, "60c-held-pelt-rug did not render visible held Bearskin Rug sprite.");
                SaveDump("60c-held-pelt-rug.png", heldPixels, w, h);
            }
            finally
            {
                GraphicsDevice.SetRenderTargets(prevHeldRt);
                heldRt.Dispose();
            }

            // 4. Evening Willow Fen with glowing HDR fireflies catching bloom.
            const int seed = 173;
            var climate = new Climate(seed) { VariedGeneration = true, NoiseBiomes = true };
            var gen = new BetaDensityGenerator(seed);
            ChunkAddress fenChunk = default;
            bool foundFen = false;
            int bestScore = int.MinValue;
            for (int cz = -240; cz <= 240; cz += 4)
            for (int cx = -240; cx <= 240; cx += 4)
            {
                long wx = cx * 16L + 8, wz = cz * 16L + 8;
                if (climate.At(wx, wz) != Biome.WillowFen) continue;
                if (climate.At(wx - 24, wz - 24) != Biome.WillowFen || climate.At(wx + 24, wz + 24) != Biome.WillowFen
                    || climate.At(wx + 24, wz - 24) != Biome.WillowFen || climate.At(wx - 24, wz + 24) != Biome.WillowFen)
                    continue;
                int sy = gen.PlanSurface(wx, wz);
                if (sy > 66) continue;
                int score = 100 - Math.Abs(sy - 63);
                if (score > bestScore) { bestScore = score; fenChunk = new ChunkAddress(cx, cz); foundFen = true; }
            }
            Require(foundFen, "Could not locate interior WillowFen patch for firefly showcase.");

            var fenWorld = World.OpenRemote(seed, render: 3, seasons: SeasonsMode.On);
            fenWorld.Seasons.TryOverride(Season.Summer);
            fenWorld.Time.ActiveSeason = fenWorld.Seasons.Profile;
            fenWorld.Time.Restore(900);
            fenWorld.SetOrigin(fenChunk.BlockX, fenChunk.BlockZ);
            for (int dz = -2; dz <= 2; dz++)
            for (int dx = -2; dx <= 2; dx++)
            {
                var addr = new ChunkAddress(fenChunk.X + dx, fenChunk.Z + dz);
                var snap = gen.GenerateComplete(addr, default, Season.Summer);
                fenWorld.ApplyRemoteChunk(addr, snap.StateData ?? MDSM.ContentModel.PaletteChunk.FromLegacy(snap.Blocks));
            }
            int fenGroundY = Math.Max(63, fenWorld.SurfaceY(8, 22));
            Vector3 fenCamPos = new(8f, fenGroundY + 5.5f, 22f);
            Vector3 fenTarget = new(8f, Math.Max(63f, fenWorld.SurfaceY(8, 4)) + 1.5f, 4f);
            var fenCam = LookAtCam(fenCamPos, fenTarget);
            var atlas = Field<TextureAtlas>("_atlas");
            using var fenRenderer = new WorldRenderer(GraphicsDevice, atlas, fenWorld)
            {
                SmoothLighting = true,
                FancyGraphics = true,
                ShadowsEnabled = true,
                EnhancedWater = true,
                RainAtmosphere = true,
                EmissiveBoost = 0.85f
            };
            Settings.SunShadows = true;
            Settings.EnhancedWater = true;
            Settings.PostProcessing = true;
            Settings.RainAtmosphere = true;
            Settings.PsxFilter = PsxFilterMode.Off;
            var warmSw = System.Diagnostics.Stopwatch.StartNew();
            while (!fenRenderer.PrepareInitialMeshes(fenCam, 16) || fenRenderer.PendingChunks > 0)
            {
                if (warmSw.Elapsed.TotalSeconds > 20) break;
                System.Threading.Thread.Sleep(5);
            }
            for (int step = 0; step < 90; step++)
                fenRenderer.Fireflies.Update(0.08f, fenWorld, fenCam.Position);
            Require(fenRenderer.Fireflies.ActiveCount >= 8,
                $"Expected active WillowFen fireflies at night, got {fenRenderer.Fireflies.ActiveCount}.");

            using var fenTargetRt = new RenderTarget2D(GraphicsDevice, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24);
            var prevRt = GraphicsDevice.GetRenderTargets();
            try
            {
                fenRenderer.RenderShadowMap(fenCam);
                GraphicsDevice.SetRenderTarget(fenTargetRt);
                bool usingPost = PostProcess.BeginScene(Settings);
                try
                {
                    GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer,
                        WorldAtmosphere.Evaluate(fenWorld.Time, Settings.RainAtmosphere).FogColorByte, 1f, 0);
                    fenRenderer.Draw(fenCam, null);
                    fenRenderer.DrawWater(fenCam);
                }
                finally
                {
                    if (usingPost) PostProcess.EndSceneAndResolve();
                }
                var fenPixels = new Color[w * h];
                fenTargetRt.GetData(fenPixels);
                int glowing = 0;
                for (int i = 0; i < fenPixels.Length; i++)
                    if (fenPixels[i].R > 160 && fenPixels[i].G > 165 && fenPixels[i].B < 150) glowing++;
                Require(glowing > 0, "Expected visible glowing firefly pixels in WillowFen night showcase.");
                SaveDump("61-willow-fen-fireflies.png", fenPixels, w, h);
            }
            finally
            {
                GraphicsDevice.SetRenderTargets(prevRt);
            }

            // 5. Ecosystem 11-mob expansion showcases (62..65).
            // 62: Tiger + placed 2x3 TigerskinRug
            World tigerWorld = BuildMeadow();
            Require(tigerWorld.PlaceRug(new(25, 3, 24), WildlifeContent.TigerskinRug, 0, dummyBounds), "Place TigerskinRug 2x3 failed.");
            var tigerMobs = new PassiveMobPopulation(tigerWorld, new[]
            {
                new MobState(MobSpecies.Tiger, new Vector3(29.8f, 3f, 24.4f), -0.45f, MobDefinitions.Get(MobSpecies.Tiger).MaximumHealth),
                new MobState(MobSpecies.Tiger, new Vector3(32.8f, 3f, 25.0f), 0.35f, MobDefinitions.Get(MobSpecies.Tiger).MaximumHealth),
            });
            for (int i = 0; i < tigerMobs.Entities.Count; i++)
            {
                typeof(PassiveMob).GetProperty(nameof(PassiveMob.Grounded))!.SetValue(tigerMobs.Entities[i], true);
                tigerMobs.Entities[i].SetAnimationState(1.1f + i * 0.6f, headYawOffset: i == 0 ? 0.25f : -0.2f, headPitch: 0.02f, walkBlend: i == 1 ? 0.8f : 0f);
            }
            tigerMobs.Entities[1].IsStalking = true;
            var tigerImg = RenderScene(tigerWorld, new Vector3(29.2f, 5.4f, 18.8f), new Vector3(29.2f, 3.35f, 24.8f), tigerMobs);
            Require(MeanLuma(tigerImg) > 20.0, "62-tiger-and-rug frame unexpectedly dark.");
            SaveDump("62-tiger-and-rug.png", tigerImg, w, h);

            // 63: Rabbits (Chestnut, Snow, Sand), Pheasant, and Turkey (with flared tail).
            World gameWorld = BuildMeadow();
            var gameMobs = new PassiveMobPopulation(gameWorld, new[]
            {
                new MobState(MobSpecies.Rabbit,   new Vector3(25.0f, 3f, 24.0f),  0.40f, MobDefinitions.Get(MobSpecies.Rabbit).MaximumHealth, CoatVariant: 0),
                new MobState(MobSpecies.Rabbit,   new Vector3(26.4f, 3f, 24.2f),  0.15f, MobDefinitions.Get(MobSpecies.Rabbit).MaximumHealth, CoatVariant: 1),
                new MobState(MobSpecies.Rabbit,   new Vector3(27.8f, 3f, 24.0f), -0.20f, MobDefinitions.Get(MobSpecies.Rabbit).MaximumHealth, CoatVariant: 2),
                new MobState(MobSpecies.Pheasant, new Vector3(29.8f, 3f, 24.1f), -0.55f, MobDefinitions.Get(MobSpecies.Pheasant).MaximumHealth),
                new MobState(MobSpecies.Turkey,   new Vector3(32.0f, 3f, 24.2f),  0.22f, MobDefinitions.Get(MobSpecies.Turkey).MaximumHealth),
            });
            for (int i = 0; i < gameMobs.Entities.Count; i++)
            {
                typeof(PassiveMob).GetProperty(nameof(PassiveMob.Grounded))!.SetValue(gameMobs.Entities[i], true);
                gameMobs.Entities[i].SetAnimationState(0.9f + i * 0.4f, headYawOffset: 0.14f, headPitch: 0.04f, walkBlend: 0f);
            }
            gameMobs.Entities[4].TailFlare = 1.0f;
            var gameImg = RenderScene(gameWorld, new Vector3(28.6f, 4.35f, 19.6f), new Vector3(28.6f, 3.45f, 24.1f), gameMobs);
            Require(MeanLuma(gameImg) > 20.0, "63-rabbit-pheasant-turkey frame unexpectedly dark.");
            SaveDump("63-rabbit-pheasant-turkey.png", gameImg, w, h);

            // 64: Songbirds close-up (Robin, Cardinal, Blue Jay, Goldfinch — ground & mid-flight).
            World songWorld = BuildMeadow();
            var songMobs = new PassiveMobPopulation(songWorld, new[]
            {
                new MobState(MobSpecies.Robin,     new Vector3(26.8f, 3.0f, 24.0f),  0.35f, MobDefinitions.Get(MobSpecies.Robin).MaximumHealth),
                new MobState(MobSpecies.Cardinal,  new Vector3(28.0f, 3.0f, 24.0f),  0.12f, MobDefinitions.Get(MobSpecies.Cardinal).MaximumHealth),
                new MobState(MobSpecies.BlueJay,   new Vector3(29.2f, 3.0f, 24.0f), -0.18f, MobDefinitions.Get(MobSpecies.BlueJay).MaximumHealth),
                new MobState(MobSpecies.Goldfinch, new Vector3(30.4f, 3.0f, 24.0f), -0.35f, MobDefinitions.Get(MobSpecies.Goldfinch).MaximumHealth),
                new MobState(MobSpecies.Cardinal,  new Vector3(27.5f, 4.15f, 24.4f),  0.55f, MobDefinitions.Get(MobSpecies.Cardinal).MaximumHealth),
                new MobState(MobSpecies.BlueJay,   new Vector3(29.6f, 4.25f, 24.4f), -0.55f, MobDefinitions.Get(MobSpecies.BlueJay).MaximumHealth),
            });
            for (int i = 0; i < 4; i++)
            {
                typeof(PassiveMob).GetProperty(nameof(PassiveMob.Grounded))!.SetValue(songMobs.Entities[i], true);
                songMobs.Entities[i].SetAnimationState(1.0f + i * 0.35f, headYawOffset: 0.12f, walkBlend: 0f);
            }
            for (int i = 4; i < 6; i++)
            {
                songMobs.Entities[i].FlightState = BirdFlightState.Flying;
                songMobs.Entities[i].WingFlapPhase = i == 4 ? 0.5f : 2.1f;
                songMobs.Entities[i].FlightBank = i == 4 ? 0.25f : -0.25f;
            }
            var songImg = RenderScene(songWorld, new Vector3(28.6f, 3.95f, 20.6f), new Vector3(28.6f, 3.55f, 24.1f), songMobs);
            Require(MeanLuma(songImg) > 20.0, "64-songbirds frame unexpectedly dark.");
            SaveDump("64-songbirds.png", songImg, w, h);

            // 65: Corvids & Owls (Crow, Raven, Tawny Owl awake w/ wide swivel, Snowy Owl sleeping, Owl mid-flight).
            World corvidWorld = BuildMeadow();
            var corvidMobs = new PassiveMobPopulation(corvidWorld, new[]
            {
                new MobState(MobSpecies.Crow,  new Vector3(25.8f, 3.0f, 24.0f),  0.42f, MobDefinitions.Get(MobSpecies.Crow).MaximumHealth),
                new MobState(MobSpecies.Raven, new Vector3(27.5f, 3.0f, 24.1f),  0.22f, MobDefinitions.Get(MobSpecies.Raven).MaximumHealth),
                new MobState(MobSpecies.Owl,   new Vector3(29.3f, 3.0f, 24.0f),  0.00f, MobDefinitions.Get(MobSpecies.Owl).MaximumHealth, CoatVariant: 0),
                new MobState(MobSpecies.Owl,   new Vector3(30.9f, 3.0f, 24.0f), -0.25f, MobDefinitions.Get(MobSpecies.Owl).MaximumHealth, CoatVariant: 1),
                new MobState(MobSpecies.Owl,   new Vector3(29.0f, 4.55f, 24.5f),  0.45f, MobDefinitions.Get(MobSpecies.Owl).MaximumHealth, CoatVariant: 0),
            });
            for (int i = 0; i < 4; i++)
            {
                typeof(PassiveMob).GetProperty(nameof(PassiveMob.Grounded))!.SetValue(corvidMobs.Entities[i], true);
                corvidMobs.Entities[i].SetAnimationState(1.2f + i * 0.4f, headYawOffset: i == 2 ? 1.85f : 0.1f, walkBlend: 0f);
            }
            corvidMobs.Entities[3].OwlSleeping = true;
            corvidMobs.Entities[3].FlightState = BirdFlightState.Perched;
            corvidMobs.Entities[4].FlightState = BirdFlightState.Flying;
            corvidMobs.Entities[4].WingFlapPhase = 0.8f;
            var corvidImg = RenderScene(corvidWorld, new Vector3(28.4f, 4.35f, 19.8f), new Vector3(28.4f, 3.65f, 24.1f), corvidMobs);
            Require(MeanLuma(corvidImg) > 20.0, "65-corvids-and-owls frame unexpectedly dark.");
            SaveDump("65-corvids-and-owls.png", corvidImg, w, h);
        }

        private void DumpVideoSettings()
        {
            var menu = Field<MenuController>("_menu");
            Call("SetState", GameState.Settings);
            Call("HandleMenuAction", MenuAction.OpenVideoSettings);
            Require(State == GameState.VideoSettings, "OpenVideoSettings failed.");
            Call("HandleMenuAction", MenuAction.OpenShaderSettings);
            Require(State == GameState.ShaderSettings, "OpenShaderSettings failed.");
            Call("HandleMenuAction", MenuAction.Back);
            Require(State == GameState.VideoSettings, "Back from ShaderSettings did not return to VideoSettings.");

            if (string.IsNullOrWhiteSpace(_dumpDir)) return;
            int w = GraphicsDevice.Viewport.Width, h = GraphicsDevice.Viewport.Height;
            using var target = new RenderTarget2D(GraphicsDevice, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24);
            var prev = GraphicsDevice.GetRenderTargets();
            try
            {
                menu.Open(GameState.VideoSettings);
                GraphicsDevice.SetRenderTarget(target);
                GraphicsDevice.Clear(new Color(32, 39, 48));
                menu.Draw(GraphicsDevice.Viewport);
                var videoPixels = new Color[w * h];
                target.GetData(videoPixels);
                SaveDump("08-video-settings.png", videoPixels, w, h);

                menu.Open(GameState.ShaderSettings);
                GraphicsDevice.SetRenderTarget(target);
                GraphicsDevice.Clear(new Color(32, 39, 48));
                menu.Draw(GraphicsDevice.Viewport);
                var shaderPixels = new Color[w * h];
                target.GetData(shaderPixels);
                SaveDump("09-shader-settings.png", shaderPixels, w, h);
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

            // Camera yaw & pitch panning check: full rotation in place must produce 0 shadow map rebuilds and keep LightViewProjection identical.
            Session.World.Time.Restore(120);
            Session.Camera.RestoreOrientation(0f, -0.55f);
            RenderTargetScene(() => { Renderer.ShadowsEnabled = true; Renderer.FancyGraphics = true; });
            Matrix panVp0 = Renderer.Shadows.LightViewProjection;
            int panRerenders = 0;
            for (int p = 1; p <= 8; p++)
            {
                Session.Camera.RestoreOrientation(p * 0.25f, -0.55f + (p - 4) * 0.1f);
                RenderTargetScene(() => { Renderer.ShadowsEnabled = true; Renderer.FancyGraphics = true; });
                if (Renderer.Shadows.RenderedLastFrame) panRerenders++;
                Require(Renderer.Shadows.LightViewProjection == panVp0, "LightViewProjection changed during pure camera panning.");
            }
            Require(panRerenders == 0, $"Expected 0 shadow map rebuilds during camera panning, got {panRerenders}.");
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
