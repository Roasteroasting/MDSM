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
            Console.WriteLine("PASS: Dev/Creative commands, uncapped build height, tall Alpine mountains, dynamic lava, water foam, bird water avoidance, and streaming frame pacing.");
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
        TallAlpineMountains();
        DynamicSubterraneanLava();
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
                    || !world.TryGetCubicSection(new(sc.X - 1, sc.Y, sc.Z), out _))
                {
                    world.UpdateSectionStreaming(sc);
                    if (world.ChunkLifecycle?.Error is Exception err) throw err;
                    if (sw.Elapsed.TotalSeconds > 30) throw new TimeoutException($"Timed out streaming upper section at y={testY}.");
                    Thread.Sleep(1);
                }
                Require(world.Contains(4, testY, 4), $"World.Contains rejected y={testY}.");
                Require(world.SetBlock(4, testY, 4, BlockType.Stone), $"SetBlock failed at y={testY}.");
                Require(world.GetBlock(4, testY, 4) == BlockType.Stone, $"GetBlock mismatch at y={testY}.");
                var sec = world.TryGetCubicSection(sc, out var s) ? s : throw new Exception("Missing upper section.");
                var builder = new ChunkMeshBuilder();
                var snap = world.SectionMeshSnapshot(sec);
                try
                {
                    snap.TryGetCubicSection(new SectionCoord(0, sc.Y, 0), out var localSec);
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

    private static void TallAlpineMountains()
    {
        int maxAlpinePeak = 0;
        int maxNonAlpinePeak = 0;
        foreach (int seed in new[] { 173, -907, 4242 })
        {
            var climate = new Climate(seed) { VariedGeneration = true, NoiseBiomes = true };
            for (long z = -2400; z <= 2400; z += 48)
            for (long x = -2400; x <= 2400; x += 48)
            {
                Biome b = climate.At(x, z);
                int h = AlpineMountainGenerator.PlanHeight(seed, climate, x, z);
                if (b == Biome.AlpineHighlands)
                {
                    if (h > maxAlpinePeak) maxAlpinePeak = h;
                }
                else if (b is Biome.Desert or Biome.Temperate)
                {
                    if (h > maxNonAlpinePeak) maxNonAlpinePeak = h;
                }
            }
        }
        Console.WriteLine($"ALPINE PEAKS: maxAlpine={maxAlpinePeak}, maxNonAlpine={maxNonAlpinePeak}");
        Require(maxAlpinePeak >= 300 && maxAlpinePeak <= 452, $"Expected tall Alpine peaks in ~300–448 range, got {maxAlpinePeak}.");
        Require(maxNonAlpinePeak < 220, $"Non-alpine biomes should not spike to tall mountain heights (got {maxNonAlpinePeak}).");

        // Confirm vertical continuity across y=127 -> 128 (zero floating shear) AND steep-slope Stone painting!
        var testClimate = new Climate(173) { VariedGeneration = true, NoiseBiomes = true };
        var terrainGen = new BetaDensityGenerator(173, BetaDensityGenerator.Version);
        long bestX = 0, bestZ = 0; int bestY = 0;
        for (long z = -2400; z <= 2400; z += 48)
        for (long x = -2400; x <= 2400; x += 48)
        {
            if (testClimate.At(x, z) != Biome.AlpineHighlands) continue;
            int h = AlpineMountainGenerator.PlanHeight(173, testClimate, x, z);
            if (h > bestY) { bestY = h; bestX = x; bestZ = z; }
        }
        Require(bestY >= 200, $"Expected tall Alpine peak >= 200 on seed 173, got {bestY}.");

        var peakCol = ChunkAddress.At(bestX, bestZ);
        var surfaceSnap = terrainGen.GenerateComplete(peakCol);
        var upperCoord = new SectionCoord(peakCol.X, World.Height / 16, peakCol.Z); // cy = 8 (y = 128..143)
        var upperSnap = AlpineMountainGenerator.GenerateUpperSection(173, upperCoord, testClimate, 6);
        int seamChecked = 0;
        for (int lz = 0; lz < 16; lz++)
        for (int lx = 0; lx < 16; lx++)
        {
            var above = upperSnap.Storage.TypeAt(SectionCoord.LocalIndex(lx, 0, lz)); // y = 128
            if (!Blocks.IsSolid(above)) continue;
            seamChecked++;
            for (int sy = 124; sy <= 127; sy++)
            {
                var below = surfaceSnap.BlockAt(Coordinates.Index(lx, sy, lz));
                Require(Blocks.IsSolid(below), $"Floating mountain shear at ({peakCol.BlockX + lx},{sy},{peakCol.BlockZ + lz}): y=128 is {above} but y={sy} is {below}.");
            }
        }
        Require(seamChecked > 0, $"Expected solid y=128 rock at peak column {peakCol} (bestY={bestY}).");

        var summitCoord = SectionCoord.At(bestX, bestY, bestZ);
        var summitSnap = AlpineMountainGenerator.GenerateUpperSection(173, summitCoord, testClimate, 6);
        bool hasSolid = false;
        for (int i = 0; i < 4096; i++)
            if (summitSnap.Storage.TypeAt(i) is BlockType.Stone or BlockType.Grass or BlockType.Snow) { hasSolid = true; break; }
        Require(hasSolid, $"Alpine summit section {summitCoord} (planY={bestY}) contained no solid rock or snow.");

        // Slope-based painting: steep cliffs must NEVER be painted Dirt, Grass, or Snow.
        Require(AlpineMountainGenerator.PaintColumnBlock(173, 0, 180, 0, 180, slope1: 3, slope2: 6, snowline: 142, talusNoise: 0.1, out var cliffBlock)
            && cliffBlock == BlockType.Stone, $"Steep high cliff painted as {cliffBlock}, expected Stone.");
        Require(!AlpineMountainGenerator.PaintColumnBlock(173, 0, 181, 0, 180, slope1: 3, slope2: 6, snowline: 142, talusNoise: 0.1, out var cliffSnow)
            && cliffSnow == BlockType.Air, $"Steep high cliff got snow cap {cliffSnow}, expected Air.");
        Require(AlpineMountainGenerator.PaintColumnBlock(173, 0, 110, 0, 110, slope1: 3, slope2: 6, snowline: 142, talusNoise: 0.0, out var lowerCliff)
            && lowerCliff == BlockType.Stone, $"Steep lower cliff painted as {lowerCliff}, expected Stone.");

        // Alpine material variety across the 4 altitude zones (no monotonous grey/white zebra stripes).
        var seenAlpine = new System.Collections.Generic.HashSet<BlockType>();
        for (int z = -200; z <= 200; z += 4)
        for (int x = -200; x <= 200; x += 4)
        {
            double talus = NoiseMath.Noise(173 ^ 0x54414c55, x / 18.0, 0.0, z / 18.0);
            foreach (int h in new[] { 90, 145, 210, 260 })
            {
                if (AlpineMountainGenerator.PaintColumnBlock(173, x, h, z, h, slope1: 1, slope2: 2, snowline: 142, talus, out var b))
                    seenAlpine.Add(b);
                if (AlpineMountainGenerator.PaintColumnBlock(173, x, h + 1, z, h, slope1: 1, slope2: 2, snowline: 142, talus, out var cap))
                    seenAlpine.Add(cap);
                if (AlpineMountainGenerator.PaintColumnBlock(173, x, h, z, h, slope1: 2, slope2: 4, snowline: 142, talus, out var scree))
                    seenAlpine.Add(scree);
            }
        }
        Require(seenAlpine.Contains(BlockType.Grass) && seenAlpine.Contains(BlockType.Dirt)
            && seenAlpine.Contains(BlockType.Stone) && seenAlpine.Contains(BlockType.Gravel)
            && seenAlpine.Contains(BlockType.Cobblestone) && seenAlpine.Contains(BlockType.MossyCobblestone)
            && seenAlpine.Contains(BlockType.Snow) && seenAlpine.Contains(IceContent.Block),
            $"Alpine Highlands missing natural material variety: {string.Join(", ", seenAlpine)}.");

        // Verify exposed Alpine mountain summit above y=128 gets FULL skylight (14) even with upper sky sections unloaded!
        WithTempDir(dir =>
        {
            var manager = new WorldSaveManager(dir);
            var made = manager.CreateInfinite(173, "AlpineSkyLight", true, Difficulty.Normal, GameMode.Creative);
            var session = new GameSession(made.Id, made.Save);
            var world = session.World;
            try
            {
                var sc = SectionCoord.At(bestX, bestY, bestZ);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (!world.TryGetCubicSection(sc, out _)
                    || !world.TryGetCubicSection(new(sc.X + 1, sc.Y, sc.Z), out _)
                    || !world.TryGetCubicSection(new(sc.X - 1, sc.Y, sc.Z), out _)
                    || !world.TryGetCubicSection(new(sc.X, sc.Y, sc.Z + 1), out _)
                    || !world.TryGetCubicSection(new(sc.X, sc.Y, sc.Z - 1), out _))
                {
                    world.UpdateSectionStreaming(sc);
                    if (world.ChunkLifecycle?.Error is Exception err) throw err;
                    if (sw.Elapsed.TotalSeconds > 30) throw new TimeoutException("Timed out streaming Alpine summit for skylight check.");
                    Thread.Sleep(1);
                }
                int sampleY = bestY + 2;
                var sampleCell = new Point3(bestX, sampleY, bestZ);
                byte packed = world.Lighting.Packed(sampleCell);
                int sky = packed >> 4;
                Console.WriteLine($"ALPINE SUMMIT SKYLIGHT: ({bestX},{sampleY},{bestZ}) sky={sky}/14");
                Require(sky == BlockLighting.Maximum, $"Alpine summit above y=128 is underlit/pitch-black (sky={sky}, expected {BlockLighting.Maximum}).");

                // Also verify SectionMeshSnapshot worker lighting page yields full skylight=14 at the summit.
                var summitSection = world.TryGetCubicSection(sc, out var liveSec) ? liveSec : throw new Exception("Missing live summit section.");
                var snap = world.SectionMeshSnapshot(summitSection);
                try
                {
                    snap.PopulateMissingSnapshotHeightmaps();
                    var localCoord = new SectionCoord(0, sc.Y, 0);
                    var page = snap.Lighting.GetSectionPage(localCoord);
                    int ly = Math.Clamp(sampleY - sc.BlockY, 0, 15);
                    byte snapPacked = page.At(Coordinates.Mod16(bestX), sc.BlockY + ly, Coordinates.Mod16(bestZ));
                    int snapSky = snapPacked >> 4;
                    Require(snapSky == BlockLighting.Maximum, $"Alpine summit SectionMeshSnapshot lighting underlit (sky={snapSky}, expected {BlockLighting.Maximum}).");
                }
                finally { snap.Lighting.ReleaseWorkerScratch(); }
            }
            finally
            {
                session.CloseStreaming(checkpointIsCurrent: true);
            }
        });
    }

    private static void DynamicSubterraneanLava()
    {
        int shallowLava = 0, shallowAir = 0;
        int deepLava = 0, deepAir = 0;
        for (int sz = 0; sz < 4; sz++)
        for (int sx = 0; sx < 4; sx++)
        {
            var shallow = DeepUndergroundGenerator.GenerateSection(173, new SectionCoord(sx, -1, sz), 6);
            var deep = DeepUndergroundGenerator.GenerateSection(173, new SectionCoord(sx, -60, sz), 6); // y = -960..-945
            for (int i = 0; i < 4096; i++)
            {
                var sb = shallow.Storage.TypeAt(i);
                if (sb == BlockType.LavaSource) shallowLava++;
                else if (sb == BlockType.Air) shallowAir++;
                var db = deep.Storage.TypeAt(i);
                if (db == BlockType.LavaSource) deepLava++;
                else if (db == BlockType.Air) deepAir++;
            }
        }
        Console.WriteLine($"DYNAMIC LAVA: y=-16..-1 air={shallowAir} lava={shallowLava}; y=-960..-945 air={deepAir} lava={deepLava}");
        Require(deepAir > 0, "Deep y=-960..-945 caves must NOT be 100% blindly flooded with lava.");
        Require(shallowAir > 0, "Shallow underground caves must contain open dry cave air.");
        // Check across a wider sample that lava pools genuinely exist dynamically in the deep underground.
        int poolHits = 0;
        for (long z = -256; z <= 256; z += 16)
        for (long x = -256; x <= 256; x += 16)
            if (SubterraneanLavaGenerator.IsInLavaPool(173, x, -950, z)) poolHits++;
        Require(poolHits > 5, $"Expected dynamic deep lava pools across 512x512 area, found {poolHits} hits.");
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
