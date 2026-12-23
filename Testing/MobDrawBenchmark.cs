using System;
using System.Collections.Generic;
using System.Diagnostics;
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
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class MobDrawBenchmark
{
    public static int Run()
    {
        string parent = Path.GetFullPath(AppContext.BaseDirectory);
        string root = Path.Combine(parent, ".mdsm-mob-bench-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var game = new BenchGame(root);
            game.Run();
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
        finally
        {
            if (Path.GetDirectoryName(Path.GetFullPath(root)) != Path.TrimEndingDirectorySeparator(parent))
                throw new InvalidOperationException("Unsafe cleanup path.");
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private sealed class BenchGame : Game1
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly string _root;
        private bool _ran;

        private T Field<T>(string name) => (T)typeof(Game1).GetField(name, Private).GetValue(this);

        public BenchGame(string root)
            : base(new WorldSaveManager(Path.Combine(root, "Worlds")), new SettingsStore(Path.Combine(root, "settings.json")))
        {
            _root = root;
            Content.RootDirectory = Path.Combine(AppContext.BaseDirectory, "Content");
        }

        protected override void Update(GameTime gameTime) { }

        protected override void Draw(GameTime gameTime)
        {
            if (_ran) { Exit(); return; }
            _ran = true;

            const int seed = 173;
            var climate = new Climate(seed) { VariedGeneration = true, NoiseBiomes = true };
            var gen = new BetaDensityGenerator(seed);
            ChunkAddress center = new(-8, 8);
            int bestLeaves = -1;
            for (int cz = -40; cz <= 40; cz += 4)
            for (int cx = -40; cx <= 40; cx += 4)
            {
                long wx = cx * 16L + 8, wz = cz * 16L + 8;
                Biome b = climate.At(wx, wz);
                if (b is not (Biome.Temperate or Biome.SnowyForest)) continue;
                var snap = gen.GenerateComplete(new ChunkAddress(cx, cz), default, Season.Summer);
                int leaves = 0;
                var blocks = snap.Blocks;
                for (int i = 0; i < blocks.Length; i++)
                    if (WoodContent.IsLeaves((BlockType)blocks[i])) leaves++;
                if (leaves > bestLeaves) { bestLeaves = leaves; center = new ChunkAddress(cx, cz); }
            }

            var world = World.OpenRemote(seed, render: 4, seasons: SeasonsMode.On);
            world.Seasons.TryOverride(Season.Summer);
            world.Time.ActiveSeason = world.Seasons.Profile;
            world.Time.Restore(300);
            world.SetOrigin(center.BlockX, center.BlockZ);
            int totalLeaves = 0;
            for (int dz = -4; dz <= 4; dz++)
            for (int dx = -4; dx <= 4; dx++)
            {
                var addr = new ChunkAddress(center.X + dx, center.Z + dz);
                var snap = gen.GenerateComplete(addr, default, Season.Summer);
                if (snap.Blocks != null)
                {
                    for (int i = 0; i < snap.Blocks.Length; i++)
                        if (WoodContent.IsLeaves((BlockType)snap.Blocks[i])) totalLeaves++;
                }
                world.ApplyRemoteChunk(addr, snap.StateData ?? MDSM.ContentModel.PaletteChunk.FromLegacy(snap.Blocks));
            }

            int groundY = Math.Max(63, world.SurfaceY(8, 8));
            var camera = new Camera { Position = new Vector3(8.5f, groundY + 4.5f, 8.5f) };
            camera.RestoreOrientation(0f, -0.15f);

            var settings = Field<GameSettings>("_settings");
            settings.SunShadows = true;
            settings.EnhancedWater = true;
            settings.PostProcessing = true;
            settings.RainAtmosphere = true;
            settings.PsxFilter = PsxFilterMode.Off;

            var atlas = Field<TextureAtlas>("_atlas");
            var mobRenderer = Field<PassiveMobRenderer>("_mobRenderer");
            var postProcess = Field<PostProcessPipeline>("_postProcess");

            using var renderer = new WorldRenderer(GraphicsDevice, atlas, world)
            {
                SmoothLighting = true,
                FancyGraphics = true,
                ShadowsEnabled = true,
                EnhancedWater = true,
                RainAtmosphere = true,
                EmissiveBoost = 0.0f
            };

            var warmSw = Stopwatch.StartNew();
            while (!renderer.PrepareInitialMeshes(camera, 24) || renderer.PendingChunks > 0)
            {
                if (warmSw.Elapsed.TotalSeconds > 30) break;
                System.Threading.Thread.Sleep(5);
            }

            // Populate realistic dense-forest mix: ~96 passive (incl. 36 flying birds) + 8 hostiles spread across 9x9 chunks (-64..80 around center).
            var passive = new PassiveMobPopulation(world);
            var hostiles = new HostilePopulation(world);
            var rng = new Random(9001);
            MobSpecies[] birdPool =
            {
                MobSpecies.Robin, MobSpecies.Cardinal, MobSpecies.BlueJay, MobSpecies.Goldfinch,
                MobSpecies.Crow, MobSpecies.Raven, MobSpecies.Owl
            };
            MobSpecies[] groundPool =
            {
                MobSpecies.Rabbit, MobSpecies.Deer, MobSpecies.Tiger, MobSpecies.GrizzlyBear,
                MobSpecies.Wolf, MobSpecies.Pheasant, MobSpecies.Turkey, MobSpecies.Cow,
                MobSpecies.Sheep, MobSpecies.Pig, MobSpecies.Chicken, MobSpecies.Slime
            };
            for (int i = 0; i < 36; i++)
            {
                MobSpecies sp = birdPool[i % birdPool.Length];
                float lx = 8f + (rng.NextSingle() - 0.5f) * 100f;
                float lz = 8f + (rng.NextSingle() - 0.5f) * 100f;
                int sy = Math.Max(63, world.SurfaceY((int)MathF.Floor(lx), (int)MathF.Floor(lz)));
                float ly = sy + 6f + rng.NextSingle() * 8f;
                passive.TrySummon(sp, new Vector3(lx, ly, lz));
                passive.Entities[^1].FlightState = BirdFlightState.Flying;
            }
            for (int i = 0; i < 60; i++)
            {
                MobSpecies sp = groundPool[i % groundPool.Length];
                float lx = 8f + (rng.NextSingle() - 0.5f) * 112f;
                float lz = 8f + (rng.NextSingle() - 0.5f) * 112f;
                int sy = Math.Max(63, world.SurfaceY((int)MathF.Floor(lx), (int)MathF.Floor(lz)));
                passive.TrySummon(sp, new Vector3(lx, sy + 1f, lz));
            }
            for (int i = 0; i < 8; i++)
            {
                MobSpecies sp = (MobSpecies)(4 + (i % 3));
                float lx = 8f + (rng.NextSingle() - 0.5f) * 56f;
                float lz = 8f + (rng.NextSingle() - 0.5f) * 56f;
                int sy = Math.Max(63, world.SurfaceY((int)MathF.Floor(lx), (int)MathF.Floor(lz)));
                hostiles.TrySummon(sp, new Vector3(lx, sy + 1f, lz));
            }

            // Warmup 5 frames.
            for (int f = 0; f < 5; f++)
            {
                passive.Update(0.016f, camera.Position, playerCreative: false);
                renderer.RenderShadowMap(camera, mobRenderer, passive, hostiles);
                bool p = postProcess.BeginScene(settings);
                GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.CornflowerBlue, 1f, 0);
                renderer.Draw(camera, null);
                mobRenderer.Draw(camera, passive, hostiles, world, settings.Brightness, null, settings.RainAtmosphere);
                renderer.DrawWater(camera);
                if (p) postProcess.EndSceneAndResolve();
            }

            const int frames = 60;
            double[] tShadow = new double[frames];
            double[] tTerrain = new double[frames];
            double[] tMobs = new double[frames];
            double[] tWater = new double[frames];
            double[] tPost = new double[frames];
            double[] tTotal = new double[frames];
            double[] tPrep = new double[frames];
            int shadowRendered = 0, shadowStaticRendered = 0, shadowPanRendered = 0;

            var scratchBuilder = new CuboidModelBuilder(128, 64);
            var breathCpu = new MobBreathParticles(GraphicsDevice);
            var lightFrustum = new BoundingFrustum(Matrix.Identity);

            for (int f = 0; f < frames; f++)
            {
                // Half stationary (tests shadow caching), half panning camera.
                if (f >= frames / 2)
                {
                    float ang = (f - frames / 2) * 0.045f;
                    camera.RestoreOrientation(ang, -0.15f);
                }
                passive.Update(0.016f, camera.Position, playerCreative: false);

                // Measure pure CPU-side MobPrep separately.
                var prepSw = Stopwatch.StartNew();
                breathCpu.Update(0.016f, world, camera.Position, passive, hostiles);
                lightFrustum.Matrix = camera.View * camera.Projection(GraphicsDevice.Viewport.AspectRatio);
                scratchBuilder.Clear();
                for (int i = 0; i < passive.Entities.Count; i++)
                    if (lightFrustum.Intersects(passive.Entities[i].RenderBounds))
                        PassiveMobModels.Append(scratchBuilder, passive.Entities[i]);
                prepSw.Stop();
                tPrep[f] = prepSw.Elapsed.TotalMilliseconds;

                var totalSw = Stopwatch.StartNew();

                var sw = Stopwatch.StartNew();
                renderer.RenderShadowMap(camera, mobRenderer, passive, hostiles);
                sw.Stop();
                tShadow[f] = sw.Elapsed.TotalMilliseconds;
                if (renderer.Shadows.RenderedLastFrame)
                {
                    shadowRendered++;
                    if (f < frames / 2) shadowStaticRendered++;
                    else shadowPanRendered++;
                }

                sw.Restart();
                bool usingPost = postProcess.BeginScene(settings);
                double postStart = sw.Elapsed.TotalMilliseconds;

                sw.Restart();
                GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, WorldAtmosphere.Evaluate(world.Time, settings.RainAtmosphere).FogColorByte, 1f, 0);
                renderer.Draw(camera, null);
                sw.Stop();
                tTerrain[f] = sw.Elapsed.TotalMilliseconds;

                sw.Restart();
                mobRenderer.Draw(camera, passive, hostiles, world, settings.Brightness, null, settings.RainAtmosphere);
                sw.Stop();
                tMobs[f] = sw.Elapsed.TotalMilliseconds;

                sw.Restart();
                renderer.DrawWater(camera);
                sw.Stop();
                tWater[f] = sw.Elapsed.TotalMilliseconds;

                sw.Restart();
                if (usingPost) postProcess.EndSceneAndResolve();
                sw.Stop();
                tPost[f] = postStart + sw.Elapsed.TotalMilliseconds;

                totalSw.Stop();
                tTotal[f] = totalSw.Elapsed.TotalMilliseconds;
            }

            breathCpu.Dispose();

            static (double mean, double p95) Stats(double[] arr)
            {
                var s = arr.OrderBy(x => x).ToArray();
                int idx = Math.Min(s.Length - 1, (int)Math.Ceiling(s.Length * 0.95) - 1);
                return (s.Average(), s[idx]);
            }

            Console.WriteLine($"=== Dense Forest Mob Draw Benchmark (center={center.X},{center.Z} leaves={totalLeaves} passive={passive.Entities.Count} hostiles={hostiles.Entities.Count} meshes={renderer.MeshedChunks} frames={frames}) ===");
            Console.WriteLine($"  ShadowMap:   mean={Stats(tShadow).mean:F2} ms  p95={Stats(tShadow).p95:F2} ms  (rendered={shadowRendered}/{frames} = {100.0 * shadowRendered / frames:F0}%, static={shadowStaticRendered}/{frames/2}, pan={shadowPanRendered}/{frames/2})");
            Console.WriteLine($"  Terrain:     mean={Stats(tTerrain).mean:F2} ms  p95={Stats(tTerrain).p95:F2} ms");
            Console.WriteLine($"  Mobs:        mean={Stats(tMobs).mean:F2} ms  p95={Stats(tMobs).p95:F2} ms");
            Console.WriteLine($"  Water+Atmo:  mean={Stats(tWater).mean:F2} ms  p95={Stats(tWater).p95:F2} ms");
            Console.WriteLine($"  PostProcess: mean={Stats(tPost).mean:F2} ms  p95={Stats(tPost).p95:F2} ms");
            Console.WriteLine($"  Total Draw:  mean={Stats(tTotal).mean:F2} ms  p95={Stats(tTotal).p95:F2} ms");
            Console.WriteLine($"  MobPrep CPU: mean={Stats(tPrep).mean:F2} ms  p95={Stats(tPrep).p95:F2} ms");
            Console.WriteLine($"  MobStats:    drawCalls={mobRenderer.LastDrawCalls} vbUploads={mobRenderer.LastVbUploads} drawn={mobRenderer.LastDrawnMobs} shadowMobs={mobRenderer.LastShadowMobs}");
            Exit();
        }
    }
}
