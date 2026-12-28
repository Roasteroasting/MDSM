using System;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Xna.Framework;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Input;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.Worlds;
using MDSM.Worlds.Generation;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class DevFeaturesChecks
{
    private static void Require(bool ok, string msg)
    {
        if (!ok) throw new InvalidOperationException(msg);
    }

    private static void WithTempDir(Action<string> action)
    {
        string parent = Path.GetFullPath(AppContext.BaseDirectory);
        string dir = Path.Combine(parent, ".dev-features-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try { action(dir); }
        finally
        {
            if (Path.GetDirectoryName(Path.GetFullPath(dir)) == Path.TrimEndingDirectorySeparator(parent) && Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
    }

    internal static int Run()
    {
        try
        {
            Fast();
            StreamingFramePacing();
            Console.WriteLine("PASS: Dev/Creative commands, uncapped build height, dynamic lava, water foam, bird water avoidance, and streaming frame pacing.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    internal static void Fast()
    {
        CommandsAndCompletion();
        UncappedUpwardBuildHeight();
        DynamicSubterraneanLava();
        SnowLoggedDeadBush();
        WaterFoamAndBirdAvoidance();
    }

    private static void CommandsAndCompletion() => WithTempDir(dir =>
    {
        var manager = new WorldSaveManager(dir);
        var made = manager.CreateInfinite(173, "DevCmdTest", true, Difficulty.Normal, GameMode.Creative);
        var session = new GameSession(made.Id, made.Save);
        var settings = new GameSettings { GameMode = GameMode.Creative };
        var commands = new WorldCommands();
        var world = session.World;

        try
        {
            // Warm initial 3x3 around origin across y=0..127 and y=-16..-1.
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var focus = new SectionCoord(0, 4, 0);
            while (true)
            {
                world.UpdateSectionStreaming(focus);
                bool ready = true;
                for (int dz = -1; dz <= 1 && ready; dz++)
                for (int dx = -1; dx <= 1 && ready; dx++)
                    ready = world.TryGetChunkAt(dx * 16, dz * 16, out _);
                if (ready) break;
                if (sw.Elapsed.TotalSeconds > 30) throw new TimeoutException("Timed out warming DevCmdTest.");
                Thread.Sleep(1);
            }

            // Tab completion covers all 6 new commands and sub-arguments.
            var top = CommandCompletion.Candidates("/", 1, out _, out _);
            foreach (var name in new[] { "/fullbright", "/gottadigfast", "/noclip", "/gottagofast", "/fill", "/chunkborders" })
                Require(top.Contains(name), $"Missing tab completion for {name}.");
            Require(CommandCompletion.Candidates("/fullbright ", 12, out _, out _).Contains("on"), "Missing /fullbright on completion.");
            Require(CommandCompletion.Candidates("/gottagofast ", 13, out _, out _).Contains("default"), "Missing /gottagofast default completion.");
            Require(CommandCompletion.Candidates("/fill ~ ~ ~ ~ ~ ~ ", 18, out _, out _).Contains("stone"), "Missing /fill stone completion.");

            // /fullbright [on|off] — strictly visual, never modifies actual world light levels!
            var fbOn = commands.Execute("/fullbright on", session, settings);
            Require(fbOn.Success && session.Fullbright, "/fullbright on failed.");
            var darkCell = new Point3(8, 20, 8);
            for (int z = 6; z <= 10; z++)
            for (int y = 18; y <= 22; y++)
            for (int x = 6; x <= 10; x++)
                world.SetBlock(x, y, z, (x == 6 || x == 10 || y == 18 || y == 22 || z == 6 || z == 10) ? BlockType.Stone : BlockType.Air);
            world.Time.Restore(0.75 * WorldTime.DaySeconds);
            Require(world.Lighting.Effective(darkCell) == 0, "Fullbright must NOT alter actual world light level.");
            var fbOff = commands.Execute("/fullbright off", session, settings);
            Require(fbOff.Success && !session.Fullbright, "/fullbright off failed.");

            // /gottadigfast [on|off] — removes Creative break cooldown, leaves Survival untouched.
            Require(commands.Execute("/gottadigfast on", session, settings).Success && session.GottaDigFast, "/gottadigfast on failed.");
            world.SetBlock(8, 20, 8, BlockType.Stone);
            var hit = new BlockHit(new Point3(8, 20, 8), new Point3(0, 1, 0), 2f, new Vector3(8.5f, 20.5f, 8.5f));
            var mining = new MiningController();
            Require(mining.Update(world, session.Items, hit, true, 0.01f, session.Inventory, creative: true, fastCreative: true), "Creative fast dig failed to break block.");
            Require(mining.CooldownRemaining == 0, $"Expected 0 Creative cooldown with GottaDigFast, got {mining.CooldownRemaining}.");
            world.SetBlock(8, 20, 8, BlockType.Dirt);
            Require(mining.Update(world, session.Items, hit, true, 1.5f, session.Inventory, creative: false, fastCreative: true), "Survival break failed.");
            Require(mining.CooldownRemaining > 0.1, "GottaDigFast must NOT remove Survival break cooldown.");
            Require(commands.Execute("/gottadigfast off", session, settings).Success && !session.GottaDigFast, "/gottadigfast off failed.");
            world.SetBlock(8, 20, 8, BlockType.Stone);
            mining = new MiningController();
            Require(mining.Update(world, session.Items, hit, true, 0.01f, session.Inventory, creative: true, fastCreative: false), "Creative normal dig failed.");
            Require(mining.CooldownRemaining > 0.1, "Normal Creative dig should preserve break cooldown.");

            // /noclip [on|off] — lets player fly right through solid stone walls.
            session.Player.SetAbsolute(new WorldPosition(7.5, 19.0, 8.5));
            for (int y = 19; y <= 21; y++)
            for (int z = 7; z <= 9; z++)
                world.SetBlock(9, y, z, BlockType.Stone);
            Require(commands.Execute("/noclip on", session, settings).Success && session.Player.Noclip, "/noclip on failed.");
            for (int i = 0; i < 40; i++)
                session.Player.Update(world, Vector3.UnitX, false, 0.05f);
            Require(session.Player.Position.X > 9.5f, $"Player with /noclip on should pass through stone wall (X={session.Player.Position.X}).");
            Require(commands.Execute("/noclip off", session, settings).Success && !session.Player.Noclip, "/noclip off failed.");
            session.Player.SetAbsolute(new WorldPosition(7.5, 19.0, 8.5));
            for (int i = 0; i < 40; i++)
                session.Player.Update(world, Vector3.UnitX, false, 0.05f);
            Require(session.Player.Position.X < 9.0f, $"Player with /noclip off should be blocked by stone wall (X={session.Player.Position.X}).");

            // /gottagofast validation & Creative fast-flight boost disable.
            Require(!commands.Execute("/gottagofast -2", session, settings).Success, "Negative /gottagofast should be rejected.");
            Require(!commands.Execute("/gottagofast 0", session, settings).Success, "Zero /gottagofast should be rejected.");
            Require(!commands.Execute("/gottagofast abc", session, settings).Success, "Non-numeric /gottagofast should be rejected.");
            Require(commands.Execute("/gottagofast 1.0", session, settings).Success && !session.Player.HasCustomSpeed, "1.0 should match default speed.");
            Require(commands.Execute("/gottagofast 2.5", session, settings).Success && session.Player.HasCustomSpeed && MathF.Abs(session.Player.SpeedMultiplier - 2.5f) < 1e-4f, "2.5 multiplier failed.");

            // Measure displacement with fastFlight=true under custom speed (2.5x) vs default (1x, 3x boost).
            session.Player.SetFlightEnabled(true);
            session.Player.SetAbsolute(new WorldPosition(8.5, 120.0, 8.5));
            session.Player.Update(world, Vector3.UnitX, false, 0.1f, fastFlight: true);
            float customDist = session.Player.Position.X - 8.5f;
            float expectedCustom = Player.MoveSpeed * 2.5f * 0.1f;
            Require(MathF.Abs(customDist - expectedCustom) < 0.02f, $"Expected custom speed {expectedCustom:F3} (fast-flight disabled), got {customDist:F3}.");

            Require(commands.Execute("/gottagofast default", session, settings).Success && !session.Player.HasCustomSpeed, "/gottagofast default failed.");
            session.Player.SetAbsolute(new WorldPosition(8.5, 120.0, 8.5));
            session.Player.Update(world, Vector3.UnitX, false, 0.1f, fastFlight: true);
            float boostedDist = session.Player.Position.X - 8.5f;
            float expectedBoost = Player.MoveSpeed * Player.CreativeFlightBoostMultiplier * 0.1f;
            Require(MathF.Abs(boostedDist - expectedBoost) < 0.02f, $"Expected boosted default flight {expectedBoost:F3}, got {boostedDist:F3}.");

            // /fill across cubic sections (with optional commas AND spaces).
            var fillRes = commands.Execute("/fill 14, 14, 2, 17, 17, 3 stone", session, settings);
            Require(fillRes.Success, $"/fill with commas failed: {fillRes.Message}");
            for (int y = 14; y <= 17; y++)
            for (int z = 2; z <= 3; z++)
            for (int x = 14; x <= 17; x++)
                Require(world.GetBlock(x, y, z) == BlockType.Stone, $"Fill missed ({x},{y},{z}).");
            var clearRes = commands.Execute("/fill 14 14 2 17 17 3 air", session, settings);
            Require(clearRes.Success && world.GetBlock(15, 15, 2) == BlockType.Air, $"/fill air failed: {clearRes.Message}");

            // /chunkborders [on|off]
            Require(commands.Execute("/chunkborders on", session, settings).Success && session.ChunkBorders, "/chunkborders on failed.");
            Require(commands.Execute("/chunkborders off", session, settings).Success && !session.ChunkBorders, "/chunkborders off failed.");
        }
        finally
        {
            session.CloseStreaming(checkpointIsCurrent: true);
        }
    });

    private static void UncappedUpwardBuildHeight() => WithTempDir(dir =>
    {
        var manager = new WorldSaveManager(dir);
        var made = manager.CreateInfinite(173, "SkyBuildTest", true, Difficulty.Normal, GameMode.Creative);
        var session = new GameSession(made.Id, made.Save);
        var world = session.World;

        try
        {
            Require(world.MaxY >= 1_000_000, $"Expected uncapped Infinite MaxY, got {world.MaxY}.");
            foreach (int testY in new[] { 320, 600 })
            {
                var sc = SectionCoord.At(4, testY, 4);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (!world.TryGetCubicSection(sc, out _)
                    || !world.TryGetCubicSection(new(sc.X + 1, sc.Y, sc.Z), out _)
                    || !world.TryGetCubicSection(new(sc.X - 1, sc.Y, sc.Z), out _)
                    || !world.TryGetCubicSection(new(sc.X, sc.Y, sc.Z + 1), out _)
                    || !world.TryGetCubicSection(new(sc.X, sc.Y, sc.Z - 1), out _))
                {
                    world.UpdateSectionStreaming(sc);
                    if (world.ChunkLifecycle?.Error is Exception err) throw err;
                    if (sw.Elapsed.TotalSeconds > 30) throw new TimeoutException($"Timed out streaming upper section at y={testY}.");
                    Thread.Sleep(1);
                }
                Require(world.Contains(4, testY, 4), $"World.Contains rejected y={testY}.");
                Require(world.SetBlock(4, testY, 4, BlockType.Stone), $"SetBlock failed at y={testY}.");
                Require(world.GetBlock(4, testY, 4) == BlockType.Stone, $"GetBlock mismatch at y={testY}.");
                int sampleY = testY + 1;
                byte packed = world.Lighting.Packed(new Point3(4, sampleY, 4));
                int sky = packed >> 4;
                Require(sky == BlockLighting.Maximum, $"Upper sky build at y={sampleY} is underlit (sky={sky}, expected {BlockLighting.Maximum}).");
                var sec = world.TryGetCubicSection(sc, out var s) ? s : throw new Exception("Missing upper section.");
                var builder = new ChunkMeshBuilder();
                var snap = world.SectionMeshSnapshot(sec);
                try
                {
                    snap.PopulateMissingSnapshotHeightmaps();
                    var localCoord = new SectionCoord(0, sc.Y, 0);
                    var page = snap.Lighting.GetSectionPage(localCoord);
                    byte snapPacked = page.At(Coordinates.Mod16(4), sampleY, Coordinates.Mod16(4));
                    int snapSky = snapPacked >> 4;
                    Require(snapSky == BlockLighting.Maximum, $"Upper sky build SectionMeshSnapshot lighting at y={sampleY} is underlit (sky={snapSky}, expected {BlockLighting.Maximum}).");
                    snap.TryGetCubicSection(localCoord, out var localSec);
                    builder.BuildSection(snap, localSec);
                }
                finally { snap.Lighting.ReleaseWorkerScratch(); }
                Require(builder.VertexCount >= 36, $"Expected solid cube geometry at y={testY}, got {builder.VertexCount} verts.");
            }
        }
        finally
        {
            session.CloseStreaming(checkpointIsCurrent: true);
        }
    });

    private static void DynamicSubterraneanLava()
    {
        int shallowLava = 0, shallowAir = 0;
        int midLava = 0, midAir = 0;
        int deepLava = 0, deepAir = 0;
        for (int sz = 0; sz < 6; sz++)
        for (int sx = 0; sx < 6; sx++)
        {
            var shallow = DeepUndergroundGenerator.GenerateSection(173, new SectionCoord(sx, -1, sz), 6);
            var mid = DeepUndergroundGenerator.GenerateSection(173, new SectionCoord(sx, -20, sz), 6); // y = -320..-305
            var deep = DeepUndergroundGenerator.GenerateSection(173, new SectionCoord(sx, -60, sz), 6); // y = -960..-945
            for (int i = 0; i < 4096; i++)
            {
                var sb = shallow.Storage.TypeAt(i);
                if (sb == BlockType.LavaSource) shallowLava++;
                else if (sb == BlockType.Air) shallowAir++;
                var mb = mid.Storage.TypeAt(i);
                if (mb == BlockType.LavaSource) midLava++;
                else if (mb == BlockType.Air) midAir++;
                var db = deep.Storage.TypeAt(i);
                if (db == BlockType.LavaSource) deepLava++;
                else if (db == BlockType.Air) deepAir++;
            }
        }
        Console.WriteLine($"DYNAMIC LAVA: y=-16..-1 air={shallowAir} lava={shallowLava}; y=-320..-305 air={midAir} lava={midLava}; y=-960..-945 air={deepAir} lava={deepLava}");
        Require(deepAir > 0, "Deep y=-960..-945 caves must NOT be 100% blindly flooded with lava.");
        Require(shallowAir > 0, "Shallow underground caves must contain open dry cave air.");
        Require(deepLava > 0 && (midLava > 0 || shallowLava > 0), $"Expected noticeable subterranean lava across underground slices (shallow={shallowLava}, mid={midLava}, deep={deepLava}).");

        // Verify healthy deep lava pool count across a 512x512 area.
        int poolHits = 0;
        for (long z = -256; z <= 256; z += 16)
        for (long x = -256; x <= 256; x += 16)
            if (SubterraneanLavaGenerator.IsInLavaPool(173, x, -950, z)) poolHits++;
        Require(poolHits > 15, $"Expected healthy dynamic deep lava pools across 512x512 area, found {poolHits} hits.");

        // Verify ZERO floating lava pool blocks across stacked multi-section regions (4x3x4).
        int poolLavaChecked = 0;
        int wallSpringsFound = 0;
        for (int sy = -61; sy <= -59; sy++)
        {
            var slices = new CubicSectionSnapshot[4, 4];
            for (int sz = 0; sz < 4; sz++)
            for (int sx = 0; sx < 4; sx++)
                slices[sx, sz] = DeepUndergroundGenerator.GenerateSection(173, new SectionCoord(sx, sy, sz), 6);

            // Check interior y=1..15 against the same section and y=0 against sy-1 if available.
            CubicSectionSnapshot[,] belowSlices = sy > -61 ? new CubicSectionSnapshot[4, 4] : null;
            if (belowSlices != null)
                for (int sz = 0; sz < 4; sz++)
                for (int sx = 0; sx < 4; sx++)
                    belowSlices[sx, sz] = DeepUndergroundGenerator.GenerateSection(173, new SectionCoord(sx, sy - 1, sz), 6);

            for (int sz = 0; sz < 4; sz++)
            for (int sx = 0; sx < 4; sx++)
            {
                var snap = slices[sx, sz];
                for (int ly = 0; ly < 16; ly++)
                for (int lz = 0; lz < 16; lz++)
                for (int lx = 0; lx < 16; lx++)
                {
                    if (snap.Storage.TypeAt(SectionCoord.LocalIndex(lx, ly, lz)) != BlockType.LavaSource) continue;
                    long wx = snap.Coord.BlockX + lx, wz = snap.Coord.BlockZ + lz;
                    int wy = snap.Coord.BlockY + ly;
                    BlockType below;
                    if (ly > 0) below = snap.Storage.TypeAt(SectionCoord.LocalIndex(lx, ly - 1, lz));
                    else if (belowSlices != null) below = belowSlices[sx, sz].Storage.TypeAt(SectionCoord.LocalIndex(lx, 15, lz));
                    else continue;

                    if (SubterraneanLavaGenerator.IsWallSpringCandidate(173, wx, wy, wz))
                    {
                        wallSpringsFound++;
                        continue;
                    }
                    poolLavaChecked++;
                    Require(below != BlockType.Air, $"Floating lava pool block detected at ({wx},{wy},{wz}) with Air directly underneath.");
                }
            }
        }
        Console.WriteLine($"LAVA SUPPORT CHECK: checked={poolLavaChecked} pool blocks (0 floating), wallSprings={wallSpringsFound}");

        // Verify lava face culling and shifted-origin corner height in ChunkMeshBuilder.
        var lavaWorld = new World(173, WorldSize.Normal, false);
        for (int z = 14; z <= 18; z++)
        for (int x = 14; x <= 18; x++)
        {
            lavaWorld.SetBlock(x, 10, z, BlockType.Stone);
            lavaWorld.SetBlock(x, 12, z, BlockType.Stone); // Solid stone ceiling directly above lava.
        }
        // Adjacent lava pair (16,11,16) and (17,11,16), solid stone wall on -X (15,11,16), air on +Z/+X/-Z.
        lavaWorld.SetBlock(15, 11, 16, BlockType.Stone);
        lavaWorld.SetBlock(16, 11, 16, BlockType.LavaSource);
        lavaWorld.SetBlock(17, 11, 16, BlockType.LavaSource);
        lavaWorld.SetBlock(16, 11, 17, BlockType.Air);
        var builder = new ChunkMeshBuilder();
        builder.BuildBlock(lavaWorld, new Point3(16, 11, 16));
        // Visible faces on (16,11,16): +Y (twoSided = 12 verts, ceiling overhang does NOT cull lowered 8/9 top!), +Z (6 verts), -Z (6 verts).
        // Culled faces: -Y (stone floor), -X (stone wall), +X (adjacent lava).
        Require(builder.VertexCount == 24, $"Expected 3 visible faces (24 verts with two-sided top) on lava block next to stone/lava under ceiling, got {builder.VertexCount} verts.");
        bool hasNonZeroHeight = false;
        var verts = builder.Vertices;
        for (int i = 0; i < builder.VertexCount; i++)
            if (verts[i].Position.Y > 11.5f) { hasNonZeroHeight = true; break; }
        Require(hasNonZeroHeight, "Lava block top/side geometry collapsed to zero height.");

        // Verify live deep cubic section wall lava spring wakes and flows downward into cave air.
        WithTempDir(dir =>
        {
            var manager = new WorldSaveManager(dir);
            var made = manager.CreateInfinite(173, "LavaFlowTest", true, Difficulty.Normal, GameMode.Creative);
            var session = new GameSession(made.Id, made.Save);
            var world = session.World;
            try
            {
                var sc = new SectionCoord(0, -10, 0);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (!world.TryGetCubicSection(sc, out _)
                    || !world.TryGetCubicSection(new(1, -10, 0), out _)
                    || !world.TryGetCubicSection(new(-1, -10, 0), out _)
                    || !world.TryGetCubicSection(new(0, -10, 1), out _)
                    || !world.TryGetCubicSection(new(0, -10, -1), out _)
                    || !world.TryGetCubicSection(new(0, -11, 0), out _))
                {
                    world.UpdateSectionStreaming(sc);
                    if (world.ChunkLifecycle?.Error is Exception err) throw err;
                    if (sw.Elapsed.TotalSeconds > 30) throw new TimeoutException("Timed out streaming deep lava section.");
                    Thread.Sleep(1);
                }
                // Carve a small cave chamber and place a wall lava source touching air.
                for (int cy = -158; cy <= -150; cy++)
                for (int cz = 6; cz <= 10; cz++)
                for (int cx = 6; cx <= 10; cx++)
                    world.SetBlock(cx, cy, cz, BlockType.Air);
                world.SetBlock(5, -153, 8, BlockType.Stone);
                world.SetBlock(5, -152, 8, BlockType.Stone);
                world.SetBlock(5, -153, 8, BlockType.LavaSource);
                if (world.TryGetCubicSection(sc, out var liveSec))
                    world.LavaFlow.EnqueueInitializeSection(liveSec);
                for (int i = 0; i < 6; i++)
                    world.LavaFlow.Update(FluidSimulation.TickSeconds * 8.0, 256);
                Require(Lava.IsLava(world.GetBlock(6, -153, 8)), "Deep wall lava source did not flow outward into cave air.");
            }
            finally
            {
                session.CloseStreaming(checkpointIsCurrent: true);
            }
        });
    }

    private static void SnowLoggedDeadBush()
    {
        var world = new World(173, WorldSize.Normal, false);
        for (int z = 14; z <= 18; z++)
        for (int x = 14; x <= 18; x++)
            world.SetBlock(x, 10, z, BlockType.Dirt);

        var builder = new ChunkMeshBuilder();

        // Isolated DeadBush (0 snow neighbors): 2 two-sided cross quads = 24 verts.
        world.SetBlock(16, 11, 16, BlockType.DeadBush);
        builder.BuildBlock(world, new Point3(16, 11, 16));
        Require(builder.VertexCount == 24, $"Expected 24 verts for bare DeadBush, got {builder.VertexCount}.");

        // DeadBush with 1 snow neighbor: still bare (24 verts).
        world.SetBlock(15, 11, 16, BlockType.Snow);
        builder.BuildBlock(world, new Point3(16, 11, 16));
        Require(builder.VertexCount == 24, $"Expected 24 verts for DeadBush with 1 snow neighbor, got {builder.VertexCount}.");

        // DeadBush with 2 cardinal snow neighbors: snow base emitted (+Y top + 2 exposed sides = 18 + 24 cross = 42 verts).
        world.SetBlock(17, 11, 16, BlockType.Snow);
        builder.BuildBlock(world, new Point3(16, 11, 16));
        Require(builder.VertexCount == 42, $"Expected 42 verts (top+2 sides+cross) for DeadBush with 2 snow neighbors, got {builder.VertexCount}.");

        // Adjacent Snow block must cull its horizontal side face facing the snow-logged DeadBush.
        builder.BuildBlock(world, new Point3(15, 11, 16));
        int adjSnowVerts = builder.VertexCount;
        // Normal Snow with 3 open sides + top = 24 verts; facing snow-logged DeadBush on +X culls +X -> 24 - 6 = 18 wait: +Y (1) + 3 open sides (-X,+Z,-Z) = 4 quads = 24 verts.
        Require(adjSnowVerts == 24, $"Expected adjacent Snow block to cull shared side against snow-logged DeadBush (24 verts), got {adjSnowVerts}.");
    }

    private static void WaterFoamAndBirdAvoidance()
    {
        var world = new World(173, WorldSize.Normal, false);
        for (int z = 0; z < 64; z++)
        for (int x = 0; x < 64; x++)
        {
            world.SetBlock(x, 10, z, BlockType.Stone);
            if (x >= 16 && x <= 48 && z >= 16 && z <= 48)
                for (int y = 11; y <= 14; y++)
                    world.SetBlock(x, y, z, BlockType.WaterSource);
        }

        // Player jumping/falling into water triggers zero-allocation surface foam ring buffer.
        var player = new Player(new Vector3(32.5f, 18.5f, 32.5f));
        for (int i = 0; i < 60; i++)
        {
            world.WaterSplashes.Update(1f / 60f);
            player.Update(world, Vector3.Zero, false, 1f / 60f);
        }
        Require(world.WaterSplashes.ActiveCount > 0, "Player falling into water did not add a surface water splash foam ring.");
        var posRad = new Vector4[WaterSplashes.Capacity];
        var meta = new Vector4[WaterSplashes.Capacity];
        world.WaterSplashes.FillShaderUniforms(world.OriginX, world.OriginZ, posRad, meta);
        bool anyUniform = false;
        for (int i = 0; i < posRad.Length; i++)
            if (posRad[i].W > 0.01f && posRad[i].Z > 0.05f) { anyUniform = true; break; }
        Require(anyUniform, "WaterSplashes.FillShaderUniforms produced no active splash ring.");
        world.WaterSplashes.Update(1.2f);
        Require(world.WaterSplashes.ActiveCount == 0, "Water splash foam ring failed to fade out after 1.2s.");

        // Flying bird over water must climb/steer away and NOT enter water over 300 ticks.
        var mobs = new PassiveMobPopulation(world, Array.Empty<MobState>());
        var bird = mobs.TrySummon(MobSpecies.Robin, new Vector3(32.5f, 16.5f, 32.5f));
        Require(bird && mobs.Entities.Count > 0, "Failed to summon Robin for water avoidance check.");
        var robin = mobs.Entities[0];
        robin.StartleToFlight(Vector3.UnitX, world);
        var items = new DroppedItems(world);
        for (int i = 0; i < 300; i++)
        {
            mobs.Update(1f / 60f, new Vector3(0.5f, 11f, 0.5f), new BoundingBox(new(0, 11, 0), new(1, 13, 1)), items, default, null, null, false, false, true);
            Require(robin.Position.Y >= 14.5f, $"Bird flew down into water at Y={robin.Position.Y:F2} (tick {i}).");
        }
    }

    private static void StreamingFramePacing() => WithTempDir(dir =>
    {
        var manager = new WorldSaveManager(dir);
        var made = manager.CreateInfinite(173, "PacingTest", true, Difficulty.Normal, GameMode.Creative);
        var session = new GameSession(made.Id, made.Save);
        var world = session.World;
        try
        {
            session.Player.SetAbsolute(new WorldPosition(8.5, 92.0, 8.5));
            session.Player.SetFlightEnabled(true);
            var warm = System.Diagnostics.Stopwatch.StartNew();
            while (!session.AdvanceStreaming(out _))
            {
                if (warm.Elapsed.TotalSeconds > 30) throw new TimeoutException("Timed out warming PacingTest.");
                Thread.Sleep(1);
            }

            const float dt = 1f / 120f;
            for (int w = 0; w < 5; w++)
            {
                session.AdvanceStreaming(out _);
                world.Time.Advance(dt);
                world.WaterSplashes.Update(dt);
                world.Fluids.Update(dt, 64);
                world.LavaFlow.Update(dt, 32);
                world.Farming.Update(dt);
                world.Gravity.Update(dt);
                world.Containers.Update(dt);
                world.Electricity.Update(dt);
                world.Vegetation.Update(dt, session.Items);
                world.Grass.Update(dt, session.Player.Position);
                world.Weather.TickFreezeMelt(dt, session.Player.Position);
                Thread.Sleep(2);
            }

            const int Frames = 120;
            var ms = new double[Frames];
            for (int f = 0; f < Frames; f++)
            {
                double x = 8.5 + f * 1.1; // Continuous fast movement crossing multiple chunk borders.
                session.Player.SetAbsolute(new WorldPosition(x, 92.0, 8.5));
                session.Camera.Position = session.Player.EyePosition;

                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                session.AdvanceStreaming(out _);
                if (world.ChunkLifecycle?.Error is Exception err) throw err;
                world.Time.Advance(dt);
                world.WaterSplashes.Update(dt);
                world.Fluids.Update(dt, 64);
                world.LavaFlow.Update(dt, 32);
                world.Farming.Update(dt);
                world.Gravity.Update(dt);
                world.Containers.Update(dt);
                world.Electricity.Update(dt);
                world.Vegetation.Update(dt, session.Items);
                world.Grass.Update(dt, session.Player.Position);
                world.Weather.TickFreezeMelt(dt, session.Player.Position);
                var sc = SectionCoord.At((long)Math.Floor(x) + 16, 80, 8);
                if (world.TryGetCubicSection(sc, out var sec))
                {
                    var snap = world.SectionMeshSnapshot(sec);
                    snap.Lighting.ReleaseWorkerScratch();
                }
                ms[f] = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                Thread.Sleep(2);
            }

            Array.Sort(ms);
            double mean = ms.Average(), p95 = ms[(int)(Frames * 0.95)], p99 = ms[(int)(Frames * 0.99)], max = ms[^1];
            Console.WriteLine($"STREAM PACING ({Frames} frames): mean={mean:F3}ms p95={p95:F3}ms p99={p99:F3}ms max={max:F3}ms");
            Require(p95 < 3.5, $"Streaming p95 exceeded 165Hz budget headroom: {p95:F3}ms");
            Require(p99 < 5.5, $"Streaming p99 exceeded 165Hz frame budget: {p99:F3}ms");
        }
        finally
        {
            session.CloseStreaming(checkpointIsCurrent: true);
        }
    });
}
