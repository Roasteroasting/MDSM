using System;
using System.Diagnostics;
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

// Development-only capture: actual world rendering with modern shaders, smooth lighting, shadows & water.
internal static class MenuPanoramaCapture
{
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
            int seed = 173;
            Console.WriteLine("Generating Infinite panorama terrain, seed " + seed);
            string parent = Path.GetFullPath(AppContext.BaseDirectory);
            string root = Path.Combine(parent, ".panorama-" + Guid.NewGuid().ToString("N"));
            var world = World.OpenStreamed(seed, root, simulation: 0);
            try { CaptureWorld(world); }
            finally
            {
                world.ChunkLifecycle.CloseAsync(checkpointIsCurrent: true).AsTask().GetAwaiter().GetResult();
                if (Directory.Exists(root) && Path.GetDirectoryName(root) == Path.TrimEndingDirectorySeparator(parent))
                    Directory.Delete(root, true);
            }
            Exit();
        }

        private void CaptureWorld(World world)
        {
            // Golden clear Summer mid-morning for warm sunlight, crisp shadows, blue sky, and sparkling water.
            world.Time.Restore(0.22 * WorldTime.DaySeconds);
            world.Seasons.TryOverride(Season.Summer);

            LoadArea(world, new(0, 0), 7);
            Vector3 position = new(0.5f, Math.Max(74, world.SurfaceY(0, 0) + 10), 0.5f);
            float best = float.MinValue;
            for (int z = -72; z <= 72; z += 4)
            for (int x = -72; x <= 72; x += 4)
            {
                int h = world.SurfaceY(x, z);
                if (h < 58 || h > 104 || Water.IsWater(world.GetBlock(x, h + 1, z))) continue;
                int wet = 0, relief = 0, trees = 0;
                for (int dz = -32; dz <= 32; dz += 8)
                for (int dx = -32; dx <= 32; dx += 8)
                {
                    int y = world.SurfaceY(x + dx, z + dz);
                    if (Water.IsWater(world.GetBlock(x + dx, y + 1, z + dz))) wet++;
                    BlockType top = world.GetBlock(x + dx, y, z + dz);
                    if (top is BlockType.Leaves) trees++;
                    relief += Math.Abs(y - h);
                }
                if (wet < 4) continue;
                float score = wet * 4.5f + trees * 2.0f + Math.Min(relief, 800) * 0.04f - new Vector2(x, z).Length() * 0.03f;
                if (score > best)
                {
                    best = score;
                    position = new(x + 0.5f, h + 10.5f, z + 0.5f);
                }
            }

            LoadArea(world, world.AbsolutePosition(position).Chunk, world.ChunkLifecycle.RenderDistance + 1);
            Console.WriteLine($"Panorama eye {position}, seed {world.Seed}");

            var settings = new GameSettings
            {
                SmoothLighting = true,
                FancyGraphics = true,
                SunShadows = true,
                EnhancedWater = true,
                RainAtmosphere = true,
                PostProcessing = true,
                PsxFilter = PsxFilterMode.Off,
                Brightness = 0.55f,
            };

            using var atlas = new TextureAtlas(Content);
            using var renderer = new WorldRenderer(GraphicsDevice, atlas, world)
            {
                SmoothLighting = true,
                FancyGraphics = true,
                ShadowsEnabled = true,
                EnhancedWater = true,
                RainAtmosphere = true,
                EmissiveBoost = 0f, // ACES tone map active with zero cross-seam bloom spill on cubemap borders.
                Brightness = settings.Brightness,
            };
            using var postProcess = new PostProcessPipeline(GraphicsDevice, Content.Load<Effect>("Effects/PostProcess"));

            var camera = new Camera { Position = position, FieldOfView = 90 };
            var started = Stopwatch.StartNew();
            while (true)
            {
                renderer.Prepare(camera, budget: 24, initial: true);
                if (renderer.PendingChunks == 0) break;
                if (started.Elapsed.TotalMinutes > 3) throw new TimeoutException("Panorama meshes did not finish.");
                Thread.Sleep(1);
            }

            string output = Path.GetFullPath("Content/UI/Panorama");
            Directory.CreateDirectory(output);
            using var target = new RenderTarget2D(GraphicsDevice, 1024, 1024, false, SurfaceFormat.Color, DepthFormat.Depth24);
            var atmo = WorldAtmosphere.Evaluate(world.Time, true);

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
                $"Generated in-game panorama (modern shaders, smooth lighting, sun shadows, enhanced water, ACES). Infinite world seed {world.Seed}, eye {position}, time {world.Time.Seconds:F0}s, 1024x1024 per face. Direction order -Z,+X,+Z,-X,+Y,-Y. Regenerate with --capture-menu-panorama from the project root.\n");
            Console.WriteLine("PASS: Six modern world-rendered panorama faces captured at " + output);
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
                if (started.Elapsed.TotalSeconds > 180) throw new TimeoutException("Panorama terrain did not finish.");
                Thread.Sleep(1);
            }
        }
    }
}
