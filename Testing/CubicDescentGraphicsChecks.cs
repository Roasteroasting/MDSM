using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Core;
using MDSM.Gameplay;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class CubicDescentGraphicsChecks
{
    internal static int Run()
    {
        try
        {
            using var game = new DescentGraphicsGame();
            game.Run();
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private sealed class DescentGraphicsGame : Game
    {
        private const int Width = 640;
        private const int Height = 360;

        internal DescentGraphicsGame()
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
            string parent = Path.GetFullPath(AppContext.BaseDirectory);
            string tempRoot = Path.Combine(parent, ".cubic-gpu-descent-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            GameSession session = null;
            try
            {
                var manager = new WorldSaveManager(tempRoot);
                var made = manager.CreateInfinite(173, "Cubic GPU Descent", true, Difficulty.Normal, GameMode.Creative);
                session = new GameSession(made.Id, made.Save);
                var world = session.World;
                world.Time.Restore(0.25 * WorldTime.DaySeconds);

                using var atlas = new TextureAtlas(Content);
                using var target = new RenderTarget2D(GraphicsDevice, Width, Height, false, SurfaceFormat.Color, DepthFormat.Depth24);
                var renderer = new WorldRenderer(GraphicsDevice, atlas, world)
                {
                    SmoothLighting = true,
                    FancyGraphics = true,
                    ShadowsEnabled = true,
                    EnhancedWater = true,
                    RainAtmosphere = true,
                    Brightness = 0.5f
                };

                try
                {
                    session.Player.SetAbsolute(new WorldPosition(4.5, 80.0, 4.5));
                    session.Player.SetFlightEnabled(true);
                    session.Camera.Position = session.Player.EyePosition;
                    session.Camera.Look(0, -120); // Look slightly downward while descending.

                    var warmSw = Stopwatch.StartNew();
                    while (!session.AdvanceStreaming(out _))
                    {
                        if (warmSw.Elapsed.TotalSeconds > 30) throw new TimeoutException("GPU descent warm-up stalled.");
                        Thread.Sleep(1);
                    }

                    var updateMs = new List<double>(1200);
                    var drawMs = new List<double>(1200);
                    bool sawZeroChunks = false;
                    int maxMeshes = 0;
                    long maxCubicBytes = 0;
                    int maxSections = 0;

                    // Descend y = 80 -> -1024 at fast Creative-flight speed (~1 block/frame over ~1104 frames).
                    const float dt = 1f / 60f;
                    double y = 80.0;
                    int frames = 0;

                    int shadowRebuilds = 0;
                    int maxPending = 0;
                    while (y > -1024.0)
                    {
                        y = Math.Max(-1024.0, y - 1.0);
                        session.Player.SetAbsolute(new WorldPosition(4.5, y, 4.5));
                        session.Camera.Position = session.Player.EyePosition;

                        long tu = Stopwatch.GetTimestamp();
                        session.AdvanceStreaming(out _);
                        if (world.ChunkLifecycle?.Error is Exception err) throw err;
                        world.Time.Advance(dt);
                        world.Weather.Update(dt, session.Player.Position);
                        world.Weather.TickFreezeMelt(dt, session.Player.Position);
                        world.Fluids.Update(dt, 32);
                        world.LavaFlow.Update(dt, 16);
                        world.Grass.Update(dt, session.Player.Position);
                        session.Hostiles.Update(dt, session.Player, session.Projectiles, session.Mobs);
                        session.Player.Update(world, Vector3.Zero, false, dt);
                        updateMs.Add(Stopwatch.GetElapsedTime(tu).TotalMilliseconds);

                        long td = Stopwatch.GetTimestamp();
                        GraphicsDevice.SetRenderTarget(target);
                        renderer.RenderShadowMap(session.Camera);
                        if (renderer.Shadows.RenderedLastFrame) shadowRebuilds++;
                        GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Black, 1f, 0);
                        renderer.Draw(session.Camera, null);
                        renderer.DrawWater(session.Camera);
                        GraphicsDevice.SetRenderTarget(null);
                        drawMs.Add(Stopwatch.GetElapsedTime(td).TotalMilliseconds);

                        if (world.ChunkCount == 0 && y < -80) sawZeroChunks = true;
                        if (renderer.CubicMeshCount > maxMeshes) maxMeshes = renderer.CubicMeshCount;
                        if (renderer.CubicBufferBytes > maxCubicBytes) maxCubicBytes = renderer.CubicBufferBytes;
                        if (world.LoadedSectionCount > maxSections) maxSections = world.LoadedSectionCount;
                        if (renderer.PendingChunks > maxPending) maxPending = renderer.PendingChunks;
                        frames++;
                    }

                    updateMs.Sort();
                    drawMs.Sort();
                    Console.WriteLine($"DESCENT GPU ({frames} frames, y=80 -> -1024, endChunks={world.ChunkCount}, maxSections={maxSections}, maxCubicMeshes={maxMeshes}, maxPending={maxPending}, shadowRebuilds={shadowRebuilds}/{frames}, maxCubicBufferMB={maxCubicBytes / (1024.0 * 1024.0):F2}):");
                    Console.WriteLine($"  Update ms: mean={updateMs.Average():F3} p95={updateMs[(int)(updateMs.Count * 0.95)]:F3} max={updateMs[^1]:F3}");
                    Console.WriteLine($"  Draw   ms: mean={drawMs.Average():F3} p95={drawMs[(int)(drawMs.Count * 0.95)]:F3} max={drawMs[^1]:F3}");

                    if (!sawZeroChunks)
                        throw new InvalidOperationException("Surface columns never unloaded to ChunkCount == 0 during GPU descent.");
                    if (maxCubicBytes > 64L * 1024 * 1024)
                        throw new InvalidOperationException($"Cubic GPU buffers exceeded 64 MB cap ({maxCubicBytes} bytes).");
                    if (shadowRebuilds > frames * 0.25)
                        throw new InvalidOperationException($"Shadow map rebuilt too frequently during streaming ({shadowRebuilds}/{frames}).");
                    if (maxPending > 1500)
                        throw new InvalidOperationException($"Runaway mesh backlog detected during streaming (maxPending={maxPending}).");

                    VerifySealedCaveOcclusion(session, renderer, target);
                }
                finally
                {
                    renderer.Dispose();
                }

                if (renderer.CubicBufferBytes != 0 || renderer.CubicMeshCount != 0 || renderer.RetiringCubicCount != 0)
                    throw new InvalidOperationException($"GPU buffer leak on Dispose: bytes={renderer.CubicBufferBytes}, meshes={renderer.CubicMeshCount}, retiring={renderer.RetiringCubicCount}.");

                Console.WriteLine("PASS: Headless GPU vertical-descent stress test (y=80 -> -1024, ChunkCount==0 verified, zero GPU leaks).");
            }
            finally
            {
                session?.CloseStreaming(checkpointIsCurrent: true);
                if (Path.GetDirectoryName(Path.GetFullPath(tempRoot)) != Path.TrimEndingDirectorySeparator(parent))
                    throw new InvalidOperationException("Unsafe GPU descent cleanup path.");
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
                Exit();
            }
        }

        private void VerifySealedCaveOcclusion(GameSession session, WorldRenderer renderer, RenderTarget2D target)
        {
            var world = session.World;
            world.Time.Restore(0.25 * WorldTime.DaySeconds); // Bright blue daytime skybox active.

            // Stream 3x3x3 around y = -128 (SectionCoord 0, -8, 0).
            var focus = new MDSM.Worlds.Streaming.SectionCoord(0, -8, 0);
            var sw = Stopwatch.StartNew();
            while (true)
            {
                world.UpdateSectionStreaming(focus);
                if (world.ChunkLifecycle?.Error is Exception err) throw err;
                bool ready = true;
                for (int dy = -1; dy <= 1 && ready; dy++)
                for (int dz = -1; dz <= 1 && ready; dz++)
                for (int dx = -1; dx <= 1 && ready; dx++)
                    ready = world.TryGetCubicSection(new MDSM.Worlds.Streaming.SectionCoord(dx, -8 + dy, dz), out _);
                if (ready) break;
                if (sw.Elapsed.TotalSeconds > 30) throw new TimeoutException("Timed out streaming sealed-cave sections at y=-128.");
                Thread.Sleep(1);
            }

            // Carve a sealed 10x6x10 room spanning section boundaries x=15/16, y=-128/-129, z=15/16.
            for (int z = 10; z <= 21; z++)
            for (int y = -132; y <= -125; y++)
            for (int x = 10; x <= 21; x++)
            {
                bool inner = x >= 11 && x <= 20 && y >= -131 && y <= -126 && z >= 11 && z <= 20;
                world.SetBlock(x, y, z, inner ? BlockType.Air : BlockType.Stone);
            }
            // Brightly light the interior walls with wall-attached torches + non-full props.
            var emptyBounds = new BoundingBox(new Vector3(100, 100, 100), new Vector3(101, 101, 101));
            world.PlaceStructure(new Point3(11, -129, 15), BlockType.Torch, 0, new Point3(-1, 0, 0), emptyBounds);
            world.PlaceStructure(new Point3(20, -129, 15), BlockType.Torch, 0, new Point3(1, 0, 0), emptyBounds);
            world.PlaceStructure(new Point3(15, -129, 11), BlockType.Torch, 0, new Point3(0, 0, -1), emptyBounds);
            world.PlaceStructure(new Point3(15, -129, 20), BlockType.Torch, 0, new Point3(0, 0, 1), emptyBounds);
            world.SetBlock(13, -132, 14, BlockType.Grass);
            world.SetBlock(13, -131, 14, BlockType.RedFlower);
            world.PlaceBed(new Point3(17, -131, 13), 0, emptyBounds);
            world.PlaceBuilding(new Point3(14, -131, 13), BlockType.Sign, 0, false, emptyBounds, new Point3(0, -1, 0));
            world.EditSign(new Point3(14, -131, 13), "DEEP CAVE");

            session.Player.SetAbsolute(new MDSM.Worlds.Streaming.WorldPosition(15.5, -128.5, 15.5));
            session.Camera.Position = world.LocalPosition(new MDSM.Worlds.Streaming.WorldPosition(15.5, -128.5, 15.5));

            // Pump renderer draws until background worker section meshes settle.
            var settleSw = Stopwatch.StartNew();
            for (int i = 0; i < 120; i++)
            {
                GraphicsDevice.SetRenderTarget(target);
                GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.CornflowerBlue, 1f, 0);
                renderer.Draw(session.Camera, null);
                GraphicsDevice.SetRenderTarget(null);
                if (renderer.PendingChunks == 0 && i >= 10) break;
                if (settleSw.Elapsed.TotalSeconds > 15) break;
                Thread.Sleep(5);
            }

            var directions = new (string Name, float Yaw, float Pitch)[]
            {
                ("+X", MathHelper.PiOver2, 0f),
                ("-X", -MathHelper.PiOver2, 0f),
                ("-Z", 0f, 0f),
                ("+Z", MathHelper.Pi, 0f),
                ("+Y", 0f, Camera.PitchLimit),
                ("-Y", 0f, -Camera.PitchLimit),
            };

            var pixels = new Color[Width * Height];
            foreach (var dir in directions)
            {
                session.Camera.RestoreOrientation(dir.Yaw, dir.Pitch);
                GraphicsDevice.SetRenderTarget(target);
                GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.CornflowerBlue, 1f, 0);
                renderer.Draw(session.Camera, null);
                GraphicsDevice.SetRenderTarget(null);

                target.GetData(pixels);
                int skyBlueLeaks = 0;
                double lumSum = 0;
                for (int i = 0; i < pixels.Length; i++)
                {
                    var p = pixels[i];
                    if (p.B > p.R + 25 && p.B > 120) skyBlueLeaks++;
                    lumSum += (0.299 * p.R + 0.587 * p.G + 0.114 * p.B);
                }
                double meanLum = lumSum / pixels.Length;
                Console.WriteLine($"CAVE OCCLUSION {dir.Name}: skyBlueLeaks={skyBlueLeaks}, meanLum={meanLum:F2}, visibleCubic={renderer.VisibleCubicSections}");
                if (skyBlueLeaks > 0)
                    throw new InvalidOperationException($"Skybox leaked through solid rock walls looking {dir.Name} ({skyBlueLeaks} sky-blue pixels).");
                if (meanLum < 8.0)
                    throw new InvalidOperationException($"Sealed cave wall looking {dir.Name} rendered nearly black (meanLum={meanLum:F2}).");
            }
            Console.WriteLine("PASS: Sealed cave occlusion verified in all 6 cardinal directions (zero skybox leaks across section boundaries).");

            // Verify /fullbright boosts dark cave luminance significantly while actual world light stays 0.
            var darkCheck = new Point3(15, -130, 15);
            // Carve a dark isolated pocket at (26, -130, 15) with zero torches.
            for (int z = 24; z <= 28; z++)
            for (int y = -132; y <= -128; y++)
            for (int x = 14; x <= 18; x++)
                world.SetBlock(x, y, z, (x == 14 || x == 18 || y == -132 || y == -128 || z == 24 || z == 28) ? BlockType.Stone : BlockType.Air);
            world.Lighting.InvalidateSection(SectionCoord.At(16, -130, 26));
            int darkEff = world.Lighting.Effective(new Point3(16, -130, 26));
            session.Player.SetAbsolute(new MDSM.Worlds.Streaming.WorldPosition(16.5, -130.5, 26.5));
            session.Camera.Position = world.LocalPosition(new MDSM.Worlds.Streaming.WorldPosition(16.5, -130.5, 26.5));
            session.Camera.RestoreOrientation(0f, 0f);
            for (int i = 0; i < 40; i++)
            {
                GraphicsDevice.SetRenderTarget(target);
                GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Black, 1f, 0);
                renderer.Fullbright = false;
                renderer.Draw(session.Camera, null);
                GraphicsDevice.SetRenderTarget(null);
            }
            target.GetData(pixels);
            double normLum = pixels.Average(p => 0.299 * p.R + 0.587 * p.G + 0.114 * p.B);

            renderer.Fullbright = true;
            GraphicsDevice.SetRenderTarget(target);
            GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Black, 1f, 0);
            renderer.Draw(session.Camera, null);
            GraphicsDevice.SetRenderTarget(null);
            target.GetData(pixels);
            double fbLum = pixels.Average(p => 0.299 * p.R + 0.587 * p.G + 0.114 * p.B);
            renderer.Fullbright = false;
            Console.WriteLine($"FULLBRIGHT CHECK: darkWorldLight={darkEff}, normLum={normLum:F2}, fullbrightLum={fbLum:F2}");
            if (fbLum <= normLum + 20.0)
                throw new InvalidOperationException($"Fullbright did not significantly brighten dark cave (norm={normLum:F2}, fb={fbLum:F2}).");
            if (world.Lighting.Effective(new Point3(16, -130, 26)) != darkEff)
                throw new InvalidOperationException("Fullbright mutated world light levels!");

            // Verify /chunkborders overlay renders crisp wireframe cyan/gold pixels cleanly.
            // Position inside the open sealed chamber looking at the exposed (x=16, y=-128, z=16) section corner.
            session.Player.SetAbsolute(new MDSM.Worlds.Streaming.WorldPosition(14.0, -129.5, 14.0));
            session.Camera.Position = world.LocalPosition(new MDSM.Worlds.Streaming.WorldPosition(14.0, -129.5, 14.0));
            session.Camera.RestoreOrientation(-3f * MathHelper.PiOver4, 0.488f);
            renderer.ShowChunkBorders = true;
            GraphicsDevice.SetRenderTarget(target);
            GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Black, 1f, 0);
            renderer.Draw(session.Camera, null);
            GraphicsDevice.SetRenderTarget(null);
            renderer.ShowChunkBorders = false;
            target.GetData(pixels);
            int borderPixels = pixels.Count(p => (p.G > 190 && p.B > 210 && p.R < 110) || (p.R > 210 && p.G > 180 && p.B < 100));
            Console.WriteLine($"CHUNKBORDERS CHECK: highlightedPixels={borderPixels}");
            if (borderPixels < 10)
                throw new InvalidOperationException($"Chunk borders overlay rendered too few wireframe pixels ({borderPixels}).");
        }
    }
}
