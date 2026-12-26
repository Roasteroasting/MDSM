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
using MDSM.Worlds.Generation.Structures;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class StructureShowcaseChecks
{
    internal static int Run()
    {
        try
        {
            using var game = new CaptureGame();
            game.Run();
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private sealed class CaptureGame : Game
    {
        private const int Width = 1280;
        private const int Height = 720;

        internal CaptureGame()
        {
            _ = new GraphicsDeviceManager(this)
            {
                PreferredBackBufferWidth = Width,
                PreferredBackBufferHeight = Height,
                SynchronizeWithVerticalRetrace = false,
                GraphicsProfile = GraphicsProfile.HiDef
            };
            Content.RootDirectory = Path.Combine(AppContext.BaseDirectory, "Content");
            IsFixedTimeStep = false;
        }

        protected override void Draw(GameTime gameTime)
        {
            const int seed = 173;
            var found = StructureGenerationChecks.FindAllStructures(seed, 28);
            string outputDir = Path.GetFullPath(AppContext.BaseDirectory);
            string parent = Path.GetFullPath(AppContext.BaseDirectory);
            string tempRoot = Path.Combine(parent, ".mdsm-struct-showcase-" + Guid.NewGuid().ToString("N"));

            var shots = new (StructureKind Kind, string FileName, float LocalEyeX, float LocalEyeY, float LocalEyeZ, float LookY)[]
            {
                (StructureKind.TrappersCabin, "structure_1_trappers_cabin.png", 10.5f, 5.5f, 13.5f, 2.5f),
                (StructureKind.MossyWatchtower, "structure_2_mossy_watchtower.png", 12.5f, 9.0f, 16.5f, 6.2f),
                (StructureKind.BogShack, "structure_3_bog_shack.png", 10.5f, 4.8f, 14.5f, 2.2f),
                (StructureKind.ScrublandShrine, "structure_4_scrubland_shrine.png", 9.5f, 5.5f, 12.5f, 1.5f),
                (StructureKind.AlpineRefuge, "structure_5_alpine_refuge.png", -11.5f, 5.2f, 12.5f, 2.2f)
            };

            var settings = new GameSettings
            {
                SmoothLighting = true,
                FancyGraphics = true,
                SunShadows = true,
                EnhancedWater = true,
                RainAtmosphere = true,
                PostProcessing = true,
                PsxFilter = PsxFilterMode.Off,
                Brightness = 0.58f
            };

            try
            {
                using var atlas = new TextureAtlas(Content);
                using var postProcess = new PostProcessPipeline(GraphicsDevice, Content.Load<Effect>("Effects/PostProcess"));
                using var target = new RenderTarget2D(GraphicsDevice, Width, Height, false, SurfaceFormat.Color, DepthFormat.Depth24);

                foreach (var shot in shots)
                {
                    if (!found.TryGetValue(shot.Kind, out var anchor))
                    {
                        Console.WriteLine($"SKIP: {shot.Kind} not found.");
                        continue;
                    }
                    string worldDir = Path.Combine(tempRoot, shot.Kind.ToString());
                    var world = World.OpenStreamed(seed, worldDir, loaded: 5, render: 3, simulation: 0);
                    try
                    {
                        long originX = Coordinates.FloorDiv(anchor.Origin.X, 16) * 16;
                        long originZ = Coordinates.FloorDiv(anchor.Origin.Z, 16) * 16;
                        world.SetOrigin(originX, originZ);
                        world.Time.Restore(0.22 * WorldTime.DaySeconds);
                        world.Seasons.TryOverride(Season.Summer);

                        LoadArea(world, ChunkAddress.At(anchor.Origin.X, anchor.Origin.Z), world.ChunkLifecycle.RenderDistance + 1);

                        using var renderer = new WorldRenderer(GraphicsDevice, atlas, world)
                        {
                            SmoothLighting = true,
                            FancyGraphics = true,
                            ShadowsEnabled = true,
                            EnhancedWater = true,
                            RainAtmosphere = true,
                            EmissiveBoost = 0f,
                            Brightness = settings.Brightness
                        };

                        Vector3 localTarget = new(anchor.Origin.X - originX + 0.5f, anchor.Origin.Y + shot.LookY, anchor.Origin.Z - originZ + 0.5f);
                        Vector3 localEye = PickClearCameraEye(world, originX, originZ, anchor, shot.LocalEyeX, shot.LocalEyeY, shot.LocalEyeZ, localTarget);

                        var camera = new Camera { Position = localEye, FieldOfView = 70f };
                        camera.PresentationTransform = Matrix.Identity;
                        camera.PresentationTransform = Matrix.Invert(camera.View) * Matrix.CreateLookAt(localEye, localTarget, Vector3.Up);

                        var centerChunk = ChunkAddress.At(anchor.Origin.X, anchor.Origin.Z);
                        var sw = Stopwatch.StartNew();
                        while (true)
                        {
                            world.UpdateStreaming(centerChunk);
                            renderer.Prepare(camera, budget: 24, initial: true);
                            if (renderer.PendingChunks == 0) break;
                            if (sw.Elapsed.TotalSeconds > 120) throw new TimeoutException($"Meshes timed out for {shot.Kind} (pending={renderer.PendingChunks}).");
                            Thread.Sleep(1);
                        }

                        var atmo = WorldAtmosphere.Evaluate(world.Time, true);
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

                        string filePath = Path.Combine(outputDir, shot.FileName);
                        using (var fs = File.Create(filePath))
                            target.SaveAsPng(fs, Width, Height);
                        GraphicsDevice.Textures[0] = null;
                        GraphicsDevice.Textures[0] = atlas.Texture;

                        Console.WriteLine($"CAPTURED: {shot.FileName} ({shot.Kind} at {anchor.Origin}, biome={anchor.Biome}, rot={anchor.Rotation})");
                    }
                    finally
                    {
                        world.ChunkLifecycle.CloseAsync(checkpointIsCurrent: true).AsTask().GetAwaiter().GetResult();
                    }
                }
            }
            finally
            {
                if (Path.GetDirectoryName(Path.GetFullPath(tempRoot)) == Path.TrimEndingDirectorySeparator(parent) && Directory.Exists(tempRoot))
                    Directory.Delete(tempRoot, true);
            }

            Console.WriteLine("PASS: Overworld structure showcase screenshots captured.");
            Exit();
        }

        private static Vector3 PickClearCameraEye(
            World world, long originX, long originZ, StructureAnchor anchor,
            float baseX, float baseY, float baseZ, Vector3 target)
        {
            float dist = MathF.Sqrt(baseX * baseX + baseZ * baseZ);
            (float X, float Z)[] candidates =
            {
                (baseX, baseZ),
                (-baseX, baseZ),
                (baseX * 0.75f, baseZ * 0.85f),
                (-baseX * 0.75f, baseZ * 0.85f),
                (baseZ, baseX),
                (-baseZ, baseX),
                (0f, dist * 0.9f),
                (baseX * 0.85f, -baseZ * 0.85f)
            };
            float[] heights = { baseY, baseY + 2.5f, baseY + 5.0f };
            Vector3 bestEye = default;
            int bestBlocked = int.MaxValue;
            foreach (float hy in heights)
            foreach (var (cx, cz) in candidates)
            {
                RotateLocal(cx, cz, anchor.Rotation, out float rx, out float rz);
                Vector3 eye = new(anchor.Origin.X - originX + 0.5f + rx, anchor.Origin.Y + hy, anchor.Origin.Z - originZ + 0.5f + rz);
                int blocked = 0;
                // Avoid placing camera inside a block or tree canopy.
                for (int dy = -1; dy <= 1; dy++)
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    BlockType b = world.GetBlock((int)MathF.Floor(eye.X) + dx, (int)MathF.Floor(eye.Y) + dy, (int)MathF.Floor(eye.Z) + dz);
                    if (b != BlockType.Air && b != BlockType.Snow) blocked += (dx == 0 && dy == 0 && dz == 0) ? 10 : 1;
                }
                // Score obstructions along the first 75% of the line of sight before reaching the structure itself.
                for (int step = 1; step <= 18; step++)
                {
                    float t = step / 24f;
                    Vector3 p = Vector3.Lerp(eye, target, t);
                    BlockType b = world.GetBlock((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z));
                    if (WoodContent.IsLeaves(b) || CherryContent.IsAnyLeaves(b) || WoodContent.IsLog(b) || Blocks.IsSolid(b))
                        blocked += 3;
                }
                if (blocked < bestBlocked)
                {
                    bestBlocked = blocked;
                    bestEye = eye;
                    if (blocked == 0) return eye;
                }
            }
            return bestEye;
        }

        private static void RotateLocal(float lx, float lz, int rotation, out float rx, out float rz)
        {
            switch (rotation & 3)
            {
                case 0: rx = lx; rz = lz; break;
                case 1: rx = -lz; rz = lx; break;
                case 2: rx = -lx; rz = -lz; break;
                default: rx = lz; rz = -lx; break;
            }
        }

        private static void LoadArea(World world, ChunkAddress center, int radius)
        {
            var sw = Stopwatch.StartNew();
            while (true)
            {
                world.UpdateStreaming(center);
                if (world.ChunkLifecycle.Error is Exception err) throw new IOException("Showcase terrain failed.", err);
                bool ready = true;
                for (int dz = -radius; dz <= radius && ready; dz++)
                for (int dx = -radius; dx <= radius && ready; dx++)
                    ready = world.IsLoaded(new(center.BlockX + dx * Chunk.Size, 0, center.BlockZ + dz * Chunk.Size));
                if (ready) return;
                if (sw.Elapsed.TotalSeconds > 60) throw new TimeoutException("Showcase terrain timed out.");
                Thread.Sleep(1);
            }
        }
    }
}
