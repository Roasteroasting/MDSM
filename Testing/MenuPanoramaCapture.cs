using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Core;
using MDSM.Gameplay;
using MDSM.Rendering;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

// Development-only capture: actual world rendering with modern shaders, smooth lighting, shadows, water & subtle PSX filter.
internal static class MenuPanoramaCapture
{
    private readonly record struct ScoutResult(int Seed, Vector3 Eye, Biome Biome, float Score, int Wet, int Relief, int Trees, int Biomes);

    internal static int Run()
    {
        try { using var game = new Capture(); game.Run(); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }

    private sealed class Capture : Game
    {
        internal Capture()
        {
            _ = new GraphicsDeviceManager(this)
            {
                PreferredBackBufferWidth = 1024,
                PreferredBackBufferHeight = 1024,
                SynchronizeWithVerticalRetrace = false,
                GraphicsProfile = GraphicsProfile.HiDef,
            };
            Content.RootDirectory = Path.Combine(AppContext.BaseDirectory, "Content");
            IsFixedTimeStep = false;
        }

        protected override void Draw(GameTime time)
        {
            string parent = Path.GetFullPath(AppContext.BaseDirectory);
            ScoutResult chosen = ChooseScenicSpot(parent);
            Console.WriteLine($"Chosen panorama spot: seed={chosen.Seed}, biome={chosen.Biome}, eye={chosen.Eye}, score={chosen.Score:F1} (wet={chosen.Wet}, relief={chosen.Relief}, trees={chosen.Trees}, biomes={chosen.Biomes})");

            string root = Path.Combine(parent, ".panorama-" + Guid.NewGuid().ToString("N"));
            var world = World.OpenStreamed(chosen.Seed, root, loaded: 14, render: 12, simulation: 0);
            try { CaptureWorld(world, chosen); }
            finally
            {
                world.ChunkLifecycle.CloseAsync(checkpointIsCurrent: true).AsTask().GetAwaiter().GetResult();
                DeleteTempDir(root, parent);
            }
            Exit();
        }

        private static ScoutResult ChooseScenicSpot(string parent)
        {
            string seedEnv = Environment.GetEnvironmentVariable("MDSM_PANORAMA_SEED");
            string posEnv = Environment.GetEnvironmentVariable("MDSM_PANORAMA_POS");
            if (!string.IsNullOrWhiteSpace(seedEnv) && int.TryParse(seedEnv, NumberStyles.Integer, CultureInfo.InvariantCulture, out int forcedSeed))
            {
                if (!string.IsNullOrWhiteSpace(posEnv))
                {
                    string[] parts = posEnv.Split(',');
                    if (parts.Length == 3
                        && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float px)
                        && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float py)
                        && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float pz))
                    {
                        var eye = new Vector3(px, py, pz);
                        string forcedRoot = Path.Combine(parent, ".panorama-scout-" + Guid.NewGuid().ToString("N"));
                        var forcedWorld = World.OpenStreamed(forcedSeed, forcedRoot, loaded: 7, render: 5, simulation: 0);
                        try
                        {
                            var biome = forcedWorld.Climate.At((int)MathF.Floor(px), (int)MathF.Floor(pz));
                            return new ScoutResult(forcedSeed, eye, biome, 0f, 0, 0, 0, 1);
                        }
                        finally
                        {
                            forcedWorld.ChunkLifecycle.CloseAsync(checkpointIsCurrent: true).AsTask().GetAwaiter().GetResult();
                            DeleteTempDir(forcedRoot, parent);
                        }
                    }
                }
                return ScoutSeed(parent, forcedSeed);
            }

            const int candidateCount = 6;
            ScoutResult best = default;
            bool hasBest = false;
            var used = new HashSet<int>();
            for (int i = 0; i < candidateCount; i++)
            {
                int seed;
                do { seed = Random.Shared.Next(10_000, 999_999); } while (!used.Add(seed));
                ScoutResult candidate = ScoutSeed(parent, seed);
                Console.WriteLine($"  Scout {i + 1}/{candidateCount}: seed={candidate.Seed}, biome={candidate.Biome}, eye={candidate.Eye}, score={candidate.Score:F1} (wet={candidate.Wet}, relief={candidate.Relief}, trees={candidate.Trees}, biomes={candidate.Biomes})");
                if (!hasBest || candidate.Score > best.Score)
                {
                    best = candidate;
                    hasBest = true;
                }
            }
            return best;
        }

        private static ScoutResult ScoutSeed(string parent, int seed)
        {
            string root = Path.Combine(parent, ".panorama-scout-" + Guid.NewGuid().ToString("N"));
            var world = World.OpenStreamed(seed, root, loaded: 8, render: 6, simulation: 0);
            try
            {
                world.Seasons.TryOverride(Season.Summer);
                LoadArea(world, new(0, 0), 7);

                var best = new ScoutResult(seed, new Vector3(0.5f, Math.Max(78, world.SurfaceY(0, 0) + 12.5f), 0.5f), world.Climate.At(0, 0), float.MinValue, 0, 0, 0, 1);
                var biomeSet = new HashSet<Biome>();

                for (int z = -72; z <= 72; z += 6)
                for (int x = -72; x <= 72; x += 6)
                {
                    int h = world.SurfaceY(x, z);
                    if (h < 60 || h > 94) continue;

                    // Elevate well above surrounding tree canopies so every cube face shows an expansive vista,
                    // glistening water, shadows, and 12-chunk horizon depth instead of leaves in the camera.
                    int localMaxCanopy = h;
                    for (int oz = -14; oz <= 14; oz += 2)
                    for (int ox = -14; ox <= 14; ox += 2)
                    {
                        if (ox * ox + oz * oz > 196) continue;
                        int sy = world.SurfaceY(x + ox, z + oz);
                        if (sy > localMaxCanopy) localMaxCanopy = sy;
                        for (int oy = Math.Max(localMaxCanopy + 1, sy + 1); oy <= Math.Min(126, sy + 12); oy++)
                        {
                            BlockType b = world.GetBlock(x + ox, oy, z + oz);
                            if (Blocks.IsSolid(b) || WoodContent.IsLeaves(b) || CherryContent.IsAnyLeaves(b))
                                if (oy > localMaxCanopy) localMaxCanopy = oy;
                        }
                    }

                    float eyeY = Math.Max(h + 14.5f, localMaxCanopy + 7.5f);
                    if (eyeY > 106.5f) continue;

                    int wet = 0, trees = 0, flowers = 0, minY = int.MaxValue, maxY = int.MinValue;
                    int nearWet = 0;
                    biomeSet.Clear();
                    var leafTypes = new HashSet<BlockType>();

                    for (int dz = -64; dz <= 64; dz += 8)
                    for (int dx = -64; dx <= 64; dx += 8)
                    {
                        int sx = x + dx, sz = z + dz;
                        int y = world.SurfaceY(sx, sz);
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                        biomeSet.Add(world.Climate.At(sx, sz));

                        BlockType above = world.GetBlock(sx, y + 1, sz);
                        BlockType top = world.GetBlock(sx, y, sz);
                        bool isWet = Water.IsWater(above) || Water.IsWater(top);
                        if (isWet)
                        {
                            wet++;
                            if (dx * dx + dz * dz <= 40 * 40) nearWet++;
                        }
                        if (WoodContent.IsLeaves(top) || CherryContent.IsAnyLeaves(top))
                        {
                            trees++;
                            leafTypes.Add(top);
                        }
                        if (Blocks.Flower(above) || above == WildlifeContent.LavenderBlock) flowers++;
                    }

                    int relief = maxY - minY;
                    if (wet < 18 || nearWet < 6 || relief < 22) continue;

                    // Reward scenic lake/coast/valley ratios (visible open water showing EnhancedWater shader!),
                    // dramatic peaks/ridges, multi-tree diversity, wildflowers & multi-biome vistas.
                    float waterScore = Math.Min(wet, 75) * 2.8f + Math.Min(nearWet, 28) * 3.8f - Math.Max(0, wet - 115) * 2.2f;
                    float reliefScore = Math.Min(relief, 62) * 3.4f;
                    float treeScore = Math.Min(trees, 48) * 2.1f + leafTypes.Count * 16f;
                    float flowerScore = Math.Min(flowers, 16) * 2.2f;
                    float biomeScore = (biomeSet.Count - 1) * 22f;
                    float elevBonus = eyeY is >= 80f and <= 102f ? 18f : 0f;
                    Biome centerBiome = world.Climate.At(x, z);
                    float centerBonus = centerBiome is Biome.AlpineHighlands or Biome.WildflowerMeadows or Biome.WillowFen or Biome.Temperate ? 14f : 0f;
                    float score = waterScore + reliefScore + treeScore + flowerScore + biomeScore + elevBonus + centerBonus - new Vector2(x, z).Length() * 0.03f;

                    if (score > best.Score)
                        best = new ScoutResult(seed, new Vector3(x + 0.5f, eyeY, z + 0.5f), centerBiome, score, wet, relief, trees, biomeSet.Count);
                }

                // Fallback if seed has extreme water or flat terrain (still pick highest dry vantage).
                if (best.Score == float.MinValue)
                {
                    int h = world.SurfaceY(0, 0);
                    best = best with { Eye = new Vector3(0.5f, Math.Clamp(h + 14.5f, 76.5f, 100.5f), 0.5f), Score = -1000f };
                }
                return best;
            }
            finally
            {
                world.ChunkLifecycle.CloseAsync(checkpointIsCurrent: true).AsTask().GetAwaiter().GetResult();
                DeleteTempDir(root, parent);
            }
        }

        private void CaptureWorld(World world, ScoutResult chosen)
        {
            world.Seasons.TryOverride(Season.Summer);
            // Choose golden morning sunlight cleanly elevated with shadows & well away from cubemap 45° corners.
            double chosenPhase = ChooseGoldenSunPhase(world.Time);
            world.Time.Restore(chosenPhase * WorldTime.DaySeconds);
            world.Weather.Restore(world.Weather.Capture() with { Remaining = 0, UntilNext = 480, MotionSeconds = 12.5 });

            Vector3 position = chosen.Eye;
            world.SetRenderDistance(12);
            LoadArea(world, world.AbsolutePosition(position).Chunk, 13);
            Console.WriteLine($"Panorama capture: seed={world.Seed}, eye={position}, phase={chosenPhase:F3}, sunDir={world.Time.SunDirection}");

            var settings = new GameSettings
            {
                RenderDistance = 12,
                SmoothLighting = true,
                FancyGraphics = true,
                SunShadows = true,
                EnhancedWater = true,
                RainAtmosphere = true,
                PostProcessing = true,
                PsxFilter = PsxFilterMode.Subtle,
                Brightness = 0.55f,
            };

            using var atlas = new TextureAtlas(Content);
            using var postProcess = new PostProcessPipeline(GraphicsDevice, Content.Load<Effect>("Effects/PostProcess"));
            using var renderer = new WorldRenderer(GraphicsDevice, atlas, world)
            {
                SmoothLighting = settings.SmoothLighting,
                FancyGraphics = settings.FancyGraphics,
                ShadowsEnabled = settings.SunShadows,
                EnhancedWater = settings.EnhancedWater,
                RainAtmosphere = settings.RainAtmosphere,
                EmissiveBoost = postProcess.SupportsHdr ? 0.85f : 0f,
                PsxVertexSnap = PostProcessPipeline.PsxVertexSnap(settings.PsxFilter),
                Brightness = settings.Brightness,
            };

            var camera = new Camera
            {
                Position = position,
                FieldOfView = 90,
                ViewFarPlane = Camera.FarPlaneForRenderDistance(12),
            };

            // Prepare every visible cubic section across all 6 cube face orientations so zero holes exist.
            var started = Stopwatch.StartNew();
            int stablePasses = 0;
            int sweepFace = 0;
            while (stablePasses < 6)
            {
                camera.PresentationTransform = Matrix.Identity;
                camera.PresentationTransform = Matrix.Invert(camera.View) * Matrix.CreateLookAt(position, position + MenuPanorama.Directions[sweepFace], MenuPanorama.Up(sweepFace));
                renderer.Prepare(camera, budget: 32, initial: true);
                sweepFace = (sweepFace + 1) % 6;
                if (renderer.PendingChunks == 0)
                    stablePasses++;
                else
                    stablePasses = 0;
                if (started.Elapsed.TotalMinutes > 4) throw new TimeoutException("Panorama meshes did not finish within 4 minutes.");
                Thread.Sleep(1);
            }
            Console.WriteLine($"All panorama meshes built in {started.Elapsed.TotalSeconds:F1}s (gpuSections={renderer.GpuChunks}, vertexCount={renderer.VertexCount}).");

            string output = Path.GetFullPath("Content/UI/Panorama");
            Directory.CreateDirectory(output);
            using var target = new RenderTarget2D(GraphicsDevice, 1024, 1024, false, SurfaceFormat.Color, DepthFormat.Depth24);
            var atmo = WorldAtmosphere.Evaluate(world.Time, settings.RainAtmosphere);

            for (int face = 0; face < 6; face++)
            {
                camera.PresentationTransform = Matrix.Identity;
                camera.PresentationTransform = Matrix.Invert(camera.View) * Matrix.CreateLookAt(position, position + MenuPanorama.Directions[face], MenuPanorama.Up(face));
                GraphicsDevice.SetRenderTarget(target);
                renderer.RenderShadowMap(camera);
                bool usingPost = postProcess.BeginScene(settings);
                try
                {
                    GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, atmo.FogColorByte, 1f, 0);
                    renderer.Draw(camera, null);
                    renderer.DrawWater(camera);
                }
                finally
                {
                    if (usingPost) postProcess.EndSceneAndResolve();
                }
                GraphicsDevice.SetRenderTarget(null);
                using var file = File.Create(Path.Combine(output, face + ".png"));
                target.SaveAsPng(file, 1024, 1024);
                GraphicsDevice.Textures[0] = null;
                GraphicsDevice.Textures[0] = atlas.Texture;
            }

            File.WriteAllText(Path.Combine(output, "capture.txt"),
                $"Generated in-game panorama (RenderDistance=12, FancyGraphics=true, SmoothLighting=true, SunShadows=true, EnhancedWater=true, PostProcessing=true, RainAtmosphere=true, PsxFilter=Subtle). Infinite world seed {world.Seed}, biome {chosen.Biome}, eye {position}, time {world.Time.Seconds:F0}s (phase {chosenPhase:F3}), 1024x1024 per face. Direction order -Z,+X,+Z,-X,+Y,-Y. Regenerate with --capture-menu-panorama from the project root.\n");
            Console.WriteLine("PASS: Six modern world-rendered panorama faces captured at " + output);
        }

        private static double ChooseGoldenSunPhase(WorldTime time)
        {
            // Sweep morning (0.04..0.18) and golden late afternoon (0.32..0.46) for long dramatic shadows
            // (sunDir.Y in 0.30..0.52) with the sun sitting cleanly inside a single cube face away from 45° corners.
            double bestPhase = 0.095;
            float bestScore = float.MinValue;
            for (double p = 0.03; p <= 0.48; p += 0.005)
            {
                Vector3 dir = WorldTime.Direction(p, SeasonProfile.Summer);
                if (dir.Y < 0.28f || dir.Y > 0.54f) continue;
                float ax = MathF.Abs(dir.X), ay = MathF.Abs(dir.Y), az = MathF.Abs(dir.Z);
                float maxAxis = MathF.Max(ax, MathF.Max(ay, az));
                float midAxis = ax + ay + az - maxAxis - MathF.Min(ax, MathF.Min(ay, az));
                float faceMargin = maxAxis - midAxis;
                float elevScore = 1f - MathF.Abs(dir.Y - 0.38f) * 3.0f;
                // Gentle preference for warm golden late-afternoon or crisp golden morning sun.
                float score = faceMargin * 2.5f + elevScore;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestPhase = p;
                }
            }
            return bestPhase;
        }

        private static void LoadArea(World world, ChunkAddress center, int radius)
        {
            var started = Stopwatch.StartNew();
            while (true)
            {
                world.UpdateStreaming(center);
                if (world.ChunkLifecycle.Error is Exception error) throw new IOException("Panorama terrain failed to load.", error);
                bool ready = true;
                for (int z = -radius; z <= radius && ready; z++)
                for (int x = -radius; x <= radius && ready; x++)
                    ready = world.IsLoaded(new(center.BlockX + x * Chunk.Size, 0, center.BlockZ + z * Chunk.Size));
                if (ready) return;
                if (started.Elapsed.TotalSeconds > 240) throw new TimeoutException("Panorama terrain did not finish.");
                Thread.Sleep(1);
            }
        }

        private static void DeleteTempDir(string root, string parent)
        {
            if (Directory.Exists(root) && Path.GetDirectoryName(Path.GetFullPath(root)) == Path.TrimEndingDirectorySeparator(parent))
                Directory.Delete(root, true);
        }
    }
}
