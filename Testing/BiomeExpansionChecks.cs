using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using MDSM.ContentModel;
using MDSM.Entities;
using MDSM.Rendering;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class BiomeExpansionChecks
{
    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        VerifyEnumCompatibilityAndZeroAlloc();
        VerifyAllEightBiomesAndContinuity();
        VerifyGeneratedBiomeFeatures();
        VerifySeasonalTintsWeatherAndSparkle();
        VerifyChunkSaveRoundTrip();
        Console.WriteLine("PASS: 8-biome climate, terrain, flora, seasonal tints, weather, SnowSparkle, and save round-trip.");
    }

    private static void VerifyEnumCompatibilityAndZeroAlloc()
    {
        Require((int)Biome.Temperate == 0 && (int)Biome.Desert == 1 && (int)Biome.SnowyForest == 2,
            "Existing Biome enum values changed!");
        Require(Enum.GetValues<Biome>().Length == 8, "Expected 8 total biomes.");
        foreach (Biome b in Enum.GetValues<Biome>())
            Require(!string.IsNullOrWhiteSpace(Climate.DisplayName(b)), $"Missing display name for {b}.");

        var climate = new Climate(173) { VariedGeneration = true, NoiseBiomes = true };
        _ = climate.At(12, 34); // warmup
        long before = GC.GetAllocatedBytesForCurrentThread();
        int acc = 0;
        for (int z = 0; z < 100; z++)
        for (int x = 0; x < 100; x++)
            acc += (int)climate.At(x * 13L, z * 17L);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Require(allocated == 0 && acc >= 0, $"Climate.At allocated {allocated} bytes over 10,000 queries.");
    }

    private static void VerifyAllEightBiomesAndContinuity()
    {
        foreach (int seed in new[] { 173, -907, 16 })
        {
            var climate = new Climate(seed) { VariedGeneration = true, NoiseBiomes = true };
            var counts = new int[8];
            int sameNeighbor = 0;
            for (long z = -6000; z < 6000; z += 127)
            for (long x = -6000; x < 6000; x += 139)
            {
                Biome b = climate.At(x, z);
                counts[(int)b]++;
                if (climate.At(x + 1, z) == b) sameNeighbor++;
            }
            int total = counts.Sum();
            for (int i = 0; i < counts.Length; i++)
            {
                double pct = 100.0 * counts[i] / total;
                Require(counts[i] > total / 50,
                    $"Biome {(Biome)i} underrepresented on seed {seed}: {counts[i]}/{total} ({pct:F2}%). Counts={string.Join(", ", counts)}");
            }
            Require(sameNeighbor > total * 0.96,
                $"Biome transitions too noisy on seed {seed}: continuity={100.0 * sameNeighbor / total:F2}%.");
        }
    }

    private static ChunkAddress FindBiomeChunk(Climate climate, Biome target, int maxChunks = 160, bool requireAllCorners = false)
    {
        for (int r = 0; r <= maxChunks; r += 2)
        for (int cz = -r; cz <= r; cz += 2)
        for (int cx = -r; cx <= r; cx += 2)
        {
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) != r) continue;
            long wx = cx * 16L + 8, wz = cz * 16L + 8;
            if (climate.At(wx, wz) != target) continue;
            if (requireAllCorners)
            {
                if (climate.At(cx * 16L, cz * 16L) != target) continue;
                if (climate.At(cx * 16L + 15, cz * 16L) != target) continue;
                if (climate.At(cx * 16L, cz * 16L + 15) != target) continue;
                if (climate.At(cx * 16L + 15, cz * 16L + 15) != target) continue;
            }
            return new ChunkAddress(cx, cz);
        }
        throw new InvalidOperationException($"Could not locate chunk for biome {target}.");
    }

    private static void VerifyGeneratedBiomeFeatures()
    {
        const int seed = 173;
        var climate = new Climate(seed) { VariedGeneration = true, NoiseBiomes = true };
        var gen = new BetaDensityGenerator(seed);

        // 1. WildflowerMeadows: abundant wildflowers & sparse trees.
        {
            int flowers = 0, logs = 0, chunks = 0;
            for (long cz = -160; cz <= 160 && chunks < 8; cz += 4)
            for (long cx = -160; cx <= 160 && chunks < 8; cx += 4)
            {
                if (climate.At(cx * 16 + 8, cz * 16 + 8) != Biome.WildflowerMeadows) continue;
                var snap = gen.GenerateComplete(new(cx, cz));
                var sd = snap.StateData ?? PaletteChunk.FromLegacy(snap.Blocks);
                for (int i = 0; i < Chunk.BlockCount; i++)
                {
                    BlockType bt = sd.TypeAt(i);
                    if (Blocks.Flower(bt)) flowers++;
                    else if (WoodContent.IsLog(bt)) logs++;
                }
                chunks++;
            }
            Require(chunks >= 6 && flowers > chunks * 12,
                $"WildflowerMeadows lacked abundant wildflowers: chunks={chunks}, flowers={flowers}.");
            Require(logs < chunks * 18,
                $"WildflowerMeadows had too many trees: chunks={chunks}, logs={logs}.");
        }

        // 2. WillowFen: shallow water/marsh pools, clay/dirt banks, sugarcane, and willow logs/leaves.
        {
            int water = 0, clay = 0, cane = 0, willowLogs = 0, willowLeaves = 0, chunks = 0;
            BlockType wLog = WoodContent.Family(WoodSpecies.Willow).Log;
            BlockType wLeaves = WoodContent.Family(WoodSpecies.Willow).Leaves;
            for (long cz = -200; cz <= 200 && chunks < 14; cz += 3)
            for (long cx = -200; cx <= 200 && chunks < 14; cx += 3)
            {
                if (climate.At(cx * 16 + 8, cz * 16 + 8) != Biome.WillowFen) continue;
                var snap = gen.GenerateComplete(new(cx, cz));
                var sd = snap.StateData ?? PaletteChunk.FromLegacy(snap.Blocks);
                for (int i = 0; i < Chunk.BlockCount; i++)
                {
                    BlockType bt = sd.TypeAt(i);
                    if (Water.IsWater(bt)) water++;
                    else if (bt == BlockType.Clay) clay++;
                    else if (bt == CoastalContent.Sugarcane) cane++;
                    else if (bt == wLog) willowLogs++;
                    else if (bt == wLeaves) willowLeaves++;
                }
                chunks++;
            }
            Require(chunks >= 8 && water > 0 && clay > 0 && (cane > 0) && (willowLogs > 0 || willowLeaves > 0),
                $"WillowFen missing signature features: chunks={chunks}, water={water}, clay={clay}, cane={cane}, wLogs={willowLogs}, wLeaves={willowLeaves}.");
        }

        // 3. AlpineHighlands: stone/gravel slopes, permanent snow caps above snowline, Pine/Larch below snowline.
        {
            int stone = 0, snow = 0, conifers = 0, chunks = 0;
            BlockType pineLog = WoodContent.Family(WoodSpecies.Pine).Log;
            BlockType larchLog = WoodContent.Family(WoodSpecies.Larch).Log;
            BlockType pineLeaves = WoodContent.Family(WoodSpecies.Pine).Leaves;
            BlockType larchLeaves = WoodContent.Family(WoodSpecies.Larch).Leaves;
            for (long cz = -220; cz <= 220 && chunks < 16; cz += 3)
            for (long cx = -220; cx <= 220 && chunks < 16; cx += 3)
            {
                if (climate.At(cx * 16 + 8, cz * 16 + 8) != Biome.AlpineHighlands) continue;
                var snap = gen.GenerateComplete(new(cx, cz));
                var sd = snap.StateData ?? PaletteChunk.FromLegacy(snap.Blocks);
                for (int y = 0; y < 128; y++)
                for (int z = 0; z < 16; z++)
                for (int x = 0; x < 16; x++)
                {
                    BlockType bt = sd.TypeAt(Coordinates.Index(x, y, z));
                    if (bt == BlockType.Snow && y >= Climate.AlpineSnowlineY - 4) snow++;
                    else if ((RockContent.IsNaturalHostRock(bt) || bt == BlockType.Gravel) && y >= 70) stone++;
                    else if (bt == pineLog || bt == larchLog || bt == pineLeaves || bt == larchLeaves) conifers++;
                }
                chunks++;
            }
            Require(chunks >= 8 && stone > 200 && snow > 20 && conifers > 0,
                $"AlpineHighlands missing features: chunks={chunks}, stone={stone}, snow={snow}, conifers={conifers}.");
        }

        // 4. IceFlats: snow blanket and frozen Ice sheets, sparse trees.
        {
            int ice = 0, snow = 0, logs = 0, chunks = 0;
            for (long cz = -260; cz <= 260 && chunks < 16; cz += 3)
            for (long cx = -260; cx <= 260 && chunks < 16; cx += 3)
            {
                if (climate.At(cx * 16 + 8, cz * 16 + 8) != Biome.IceFlats) continue;
                var snap = gen.GenerateComplete(new(cx, cz));
                var sd = snap.StateData ?? PaletteChunk.FromLegacy(snap.Blocks);
                for (int i = 0; i < Chunk.BlockCount; i++)
                {
                    BlockType bt = sd.TypeAt(i);
                    if (IceContent.IsIce(bt)) ice++;
                    else if (bt == BlockType.Snow) snow++;
                    else if (WoodContent.IsLog(bt)) logs++;
                }
                chunks++;
            }
            Require(chunks >= 8 && snow > chunks * 100 && ice > 0 && logs < chunks * 10,
                $"IceFlats missing features or too forested: chunks={chunks}, snow={snow}, ice={ice}, logs={logs}.");
        }

        // 5. DryScrublands: patchy grass/dirt/sand/sandstone outcrops and dry flora.
        {
            int grass = 0, dirt = 0, sand = 0, sandstone = 0, dryFlora = 0, chunks = 0;
            for (long cz = -220; cz <= 220 && chunks < 14; cz += 3)
            for (long cx = -220; cx <= 220 && chunks < 14; cx += 3)
            {
                if (climate.At(cx * 16 + 8, cz * 16 + 8) != Biome.DryScrublands) continue;
                var snap = gen.GenerateComplete(new(cx, cz));
                var sd = snap.StateData ?? PaletteChunk.FromLegacy(snap.Blocks);
                for (int i = 0; i < Chunk.BlockCount; i++)
                {
                    BlockType bt = sd.TypeAt(i);
                    if (bt == BlockType.Grass) grass++;
                    else if (bt == BlockType.Dirt) dirt++;
                    else if (bt == BlockType.Sand) sand++;
                    else if (bt == BlockType.Sandstone) sandstone++;
                    else if (bt == BlockType.DeadBush || bt == DesertFloraContent.Brittlebush || bt == DesertFloraContent.DesertMarigold) dryFlora++;
                }
                chunks++;
            }
            Require(chunks >= 8 && grass > 0 && dirt > 0 && sand > 0 && sandstone > 0 && dryFlora > 0,
                $"DryScrublands missing signature mix: chunks={chunks}, grass={grass}, dirt={dirt}, sand={sand}, sandstone={sandstone}, dryFlora={dryFlora}.");
        }
    }

    private static void VerifySeasonalTintsWeatherAndSparkle()
    {
        // Grass tints per biome & season (DryScrublands stays warm golden-tan year-round).
        Require(ChunkMeshBuilder.TryBiomeGrassTint(Biome.DryScrublands, SeasonProfile.Summer, out Color drySum, out _)
            && drySum.R > drySum.G && drySum.G > drySum.B,
            "DryScrublands Summer grass must be warm golden-olive, not emerald green.");
        Require(ChunkMeshBuilder.TryBiomeGrassTint(Biome.DryScrublands, SeasonProfile.Spring, out Color drySpr, out _)
            && drySpr.R > drySpr.G,
            "DryScrublands Spring grass must stay warm/dry.");
        Require(ChunkMeshBuilder.TryBiomeGrassTint(Biome.WillowFen, SeasonProfile.Summer, out Color fenSum, out _)
            && fenSum.G > fenSum.R,
            "WillowFen Summer grass must be rich marsh green.");
        Require(ChunkMeshBuilder.TryBiomeGrassTint(Biome.WildflowerMeadows, SeasonProfile.Summer, out Color mdwSum, out _)
            && mdwSum.G > mdwSum.R && mdwSum.G > fenSum.G,
            "WildflowerMeadows Summer grass must be brighter sunlit green than WillowFen.");
        Require(!ChunkMeshBuilder.TryBiomeGrassTint(Biome.Temperate, SeasonProfile.Summer, out _, out _),
            "Temperate Summer grass must remain untouched.");

        // Precipitation & cold breath rules across all 8 biomes.
        Require(Climate.IsSnowWeatherBiome(Biome.IceFlats, 64, false), "IceFlats must snow year-round.");
        Require(Climate.IsSnowWeatherBiome(Biome.SnowyForest, 64, false), "SnowyForest must snow year-round.");
        Require(Climate.IsSnowWeatherBiome(Biome.AlpineHighlands, Climate.AlpineSnowlineY + 2, false),
            "High AlpineHighlands must snow year-round.");
        Require(!Climate.IsSnowWeatherBiome(Biome.AlpineHighlands, 66, false),
            "Lower AlpineHighlands should rain in Summer.");
        Require(Climate.IsSnowWeatherBiome(Biome.AlpineHighlands, 66, true),
            "Lower AlpineHighlands should snow in Winter.");
        Require(!Climate.IsSnowWeatherBiome(Biome.WillowFen, 63, false) && Climate.IsSnowWeatherBiome(Biome.WillowFen, 63, true),
            "WillowFen should rain Spring-Autumn and snow in Winter.");
        Require(!Climate.IsSnowWeatherBiome(Biome.WildflowerMeadows, 66, false) && Climate.IsSnowWeatherBiome(Biome.WildflowerMeadows, 66, true),
            "WildflowerMeadows should rain Spring-Autumn and snow in Winter.");
        Require(!Climate.IsSnowWeatherBiome(Biome.Desert, 66, true), "Desert must never snow.");

        Require(Climate.IsColdBreathBiome(Biome.IceFlats, 64)
            && Climate.IsColdBreathBiome(Biome.AlpineHighlands, Climate.AlpineSnowlineY)
            && !Climate.IsColdBreathBiome(Biome.WildflowerMeadows, 66),
            "Cold breath biome checks incorrect.");

        // Year-round sunny SnowSparkle on IceFlats and high AlpineHighlands in Summer.
        var wt = new WorldTime { ActiveSeason = SeasonProfile.Summer };
        wt.Restore(0.25 * WorldTime.DaySeconds);
        wt.UpdateRainVisual(false, 10.0);
        wt.InitializeSnowBiome(Climate.IsSnowWeatherBiome(Biome.IceFlats, 64, false));
        var iceAtmo = WorldAtmosphere.Evaluate(wt, true);
        Require(iceAtmo.SnowSparkle > 0.3f, $"Expected sunny year-round SnowSparkle in IceFlats Summer, got {iceAtmo.SnowSparkle}.");

        wt.InitializeSnowBiome(Climate.IsSnowWeatherBiome(Biome.AlpineHighlands, Climate.AlpineSnowlineY, false));
        var alpineAtmo = WorldAtmosphere.Evaluate(wt, true);
        Require(alpineAtmo.SnowSparkle > 0.3f, $"Expected sunny year-round SnowSparkle above Alpine snowline in Summer, got {alpineAtmo.SnowSparkle}.");

        wt.InitializeSnowBiome(Climate.IsSnowWeatherBiome(Biome.DryScrublands, 66, false));
        var scrubAtmo = WorldAtmosphere.Evaluate(wt, true);
        Require(scrubAtmo.SnowSparkle < 0.01f, "DryScrublands Summer must not sparkle with snow.");

        // Verify ChunkMeshBuilder packs RGB565 grass top (mode 1) and two-layer side (untinted dirt tile 2 + tinted overlay tile 212 mode 0).
        var climate = new Climate(173) { VariedGeneration = true, NoiseBiomes = true };
        ChunkAddress scrubAddr = FindBiomeChunk(climate, Biome.DryScrublands, 200, requireAllCorners: true);
        var remote = World.OpenRemote(173, render: 2, seasons: SeasonsMode.On);
        var pal = new PaletteChunk();
        pal[Coordinates.Index(8, 10, 8)] = BlockStates.Default(BlockType.Grass);
        remote.ApplyRemoteChunk(scrubAddr, pal);
        remote.Seasons.TryOverride(Season.Summer);
        var chunk = remote.GetChunk(scrubAddr.X, scrubAddr.Z);
        var snap = remote.MeshSnapshot(chunk, false);
        var center = snap.GetChunk(0L, 0L);
        center.RebuildCaches();
        var mesh = new ChunkMeshBuilder { FoliageProfile = SeasonProfile.Summer };
        mesh.Build(snap, center);
        bool sawTopMode1 = false, sawDirtBase = false, sawOverlayMode0 = false, badOverlayMode = false;
        int topPackedX = -1, topBlue = -1, overlayPackedX = -1, overlayBlue = -1;
        for (int i = 0; i + 5 < mesh.VertexCount; i += 6)
        {
            var v0 = mesh.Vertices[i];
            float avgU = 0f, avgV = 0f;
            for (int k = 0; k < 6; k++)
            {
                var uv = mesh.Vertices[i + k].TextureCoordinate;
                avgU += uv.X - MathF.Floor(uv.X);
                avgV += uv.Y - MathF.Floor(uv.Y);
            }
            avgU /= 6f;
            avgV /= 6f;
            int tile = (int)(avgV * 16f) * 16 + (int)(avgU * 16f);
            if (tile == 2 && v0.TextureCoordinate.X < 1f) sawDirtBase = true;
            if (v0.TextureCoordinate.X < 1f) continue;
            int packedX = (int)MathF.Floor(v0.TextureCoordinate.X);
            int packedY = (int)MathF.Floor(v0.TextureCoordinate.Y);
            int rawMode = packedY / 32;
            int tintMode = rawMode & 3;
            int blue = packedY - rawMode * 32;
            if (tile == 0 && tintMode == 1) { sawTopMode1 = true; topPackedX = packedX; topBlue = blue; }
            if (tile == Blocks.GrassSideOverlayTile)
            {
                if (tintMode == 0) { sawOverlayMode0 = true; overlayPackedX = packedX; overlayBlue = blue; }
                else badOverlayMode = true;
            }
        }
        Require(sawTopMode1 && sawDirtBase && sawOverlayMode0 && !badOverlayMode,
            $"DryScrublands two-layer grass side wrong: topMode1={sawTopMode1}, dirtBase={sawDirtBase}, overlayMode0={sawOverlayMode0}, badOverlayMode={badOverlayMode}.");
        Require(topPackedX == overlayPackedX && topBlue == overlayBlue,
            $"DryScrublands grass side overlay tint mismatch vs top: top=({topPackedX},{topBlue}), overlay=({overlayPackedX},{overlayBlue}).");

        // Alpine Autumn Larch golden recolor check (verifies tintMode == 1 and noPuddle bit set).
        ChunkAddress alpineAddr = FindBiomeChunk(climate, Biome.AlpineHighlands, 240, requireAllCorners: true);
        var larch = WoodContent.Family(WoodSpecies.Larch);
        var aPal = new PaletteChunk();
        aPal[Coordinates.Index(8, 70, 8)] = BlockStates.Default(larch.Leaves);
        remote.ApplyRemoteChunk(alpineAddr, aPal);
        remote.Seasons.TryOverride(Season.Autumn);
        var aSnap = remote.MeshSnapshot(remote.GetChunk(alpineAddr.X, alpineAddr.Z), false);
        var aCenter = aSnap.GetChunk(0L, 0L);
        aCenter.RebuildCaches();
        mesh.FoliageProfile = SeasonProfile.Autumn;
        mesh.Build(aSnap, aCenter);
        bool larchAutumn = false, larchNoPuddle = false;
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            var v = mesh.Vertices[i];
            if (v.TextureCoordinate.X >= 1f)
            {
                int rawMode = (int)MathF.Floor(v.TextureCoordinate.Y / 32f);
                if ((rawMode & 3) == 1) larchAutumn = true;
                if ((rawMode & 4) != 0) larchNoPuddle = true;
            }
        }
        Require(larchAutumn && larchNoPuddle, $"Expected AlpineHighlands Larch leaves golden (mode 1) + noPuddle: autumn={larchAutumn}, noPuddle={larchNoPuddle}.");

        // Alpine conifer frost consistency check: tall column spanning across snowline must never slice mid-tree.
        var pine = WoodContent.Family(WoodSpecies.Pine);
        var pPal = new PaletteChunk();
        pPal[Coordinates.Index(8, 70, 8)] = BlockStates.Default(BlockType.Grass);
        for (int ly = 75; ly <= 92; ly++)
            pPal[Coordinates.Index(8, ly, 8)] = BlockStates.Default(pine.Leaves);
        remote.ApplyRemoteChunk(alpineAddr, pPal);
        remote.Seasons.TryOverride(Season.Summer);
        var pSnap = remote.MeshSnapshot(remote.GetChunk(alpineAddr.X, alpineAddr.Z), false);
        var pCenter = pSnap.GetChunk(0L, 0L);
        pCenter.RebuildCaches();
        mesh.FoliageProfile = SeasonProfile.Summer;
        mesh.Build(pSnap, pCenter);
        int pineSideModes = 0;
        for (int i = 0; i + 5 < mesh.VertexCount; i += 6)
        {
            var v0 = mesh.Vertices[i];
            if (v0.TextureCoordinate.X < 1f) continue;
            float u = v0.TextureCoordinate.X - MathF.Floor(v0.TextureCoordinate.X);
            float v = v0.TextureCoordinate.Y - MathF.Floor(v0.TextureCoordinate.Y);
            int tile = (int)(v * 16f) * 16 + (int)(u * 16f);
            if (tile != pine.LeavesTile) continue;
            int rawMode = (int)MathF.Floor(v0.TextureCoordinate.Y / 32f);
            Require((rawMode & 4) != 0, "Expected noPuddle bit on Alpine Pine leaves.");
            int tintMode = rawMode & 3;
            if (tintMode == 2) pineSideModes |= 1;
            else if (tintMode == 0) pineSideModes |= 2;
        }
        Require(pineSideModes == 1, $"Expected uniform frosted mode across Alpine Pine spanning snowline, got mask {pineSideModes}.");

        // WillowFen sugarcane validity check: zero dropped items from invalid soil.
        var fenAddr = FindBiomeChunk(climate, Biome.WillowFen, 240);
        var fenGen = new BetaDensityGenerator(173);
        int caneTotal = 0;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            var addr = new ChunkAddress(fenAddr.X + dx, fenAddr.Z + dz);
            var fSnap = fenGen.GenerateComplete(addr);
            var sd = fSnap.StateData ?? PaletteChunk.FromLegacy(fSnap.Blocks);
            for (int y = 1; y < 127; y++)
            for (int z = 0; z < 16; z++)
            for (int x = 0; x < 16; x++)
            {
                if (sd.TypeAt(Coordinates.Index(x, y, z)) != CoastalContent.Sugarcane) continue;
                caneTotal++;
                BlockType below = sd.TypeAt(Coordinates.Index(x, y - 1, z));
                Require(Blocks.SupportsPlant(below, CoastalContent.Sugarcane),
                    $"WillowFen sugarcane at {addr} ({x},{y},{z}) rests on invalid soil {below}!");
            }
        }
        // Also verify /locate biome works for all 8 biomes and tab-completion lists them.
        var cmdWorld = World.OpenRemote(173, render: 2, seasons: SeasonsMode.On);
        cmdWorld.AllowCheats = true;
        var cmdSession = new MDSM.Persistence.GameSession("locate-biome", new MDSM.Persistence.WorldSave(cmdWorld, "Locate", new(16.5f, 10f, 16.5f), 0, 0));
        var commands = new MDSM.Gameplay.WorldCommands();
        var cmdSettings = new MDSM.Core.GameSettings();
        foreach (string key in Climate.BiomeKeys)
        {
            Require(Climate.TryParseBiome(key, out Biome parsed), $"TryParseBiome failed for {key}.");
            var res = commands.Execute($"/locate biome {key}", cmdSession, cmdSettings);
            Require(res.Success && res.Message.Contains(Climate.DisplayName(parsed)), $"/locate biome {key} failed: {res.Message}");
        }
        Require(!commands.Execute("/locate biome nonexistent_biome", cmdSession, cmdSettings).Success, "Invalid /locate biome should fail.");
        var loc1 = MDSM.Input.CommandCompletion.Candidates("/locate b", 9, out _, out _);
        Require(loc1.Contains("biome"), "CommandCompletion missing 'biome' after /locate.");
        var loc2 = MDSM.Input.CommandCompletion.Candidates("/locate biome w", 15, out _, out _);
        Require(loc2.Contains("wildflower_meadows") && loc2.Contains("willow_fen"), "CommandCompletion missing meadow/fen after /locate biome w.");
    }

    private static void VerifyChunkSaveRoundTrip()
    {
        var climate = new Climate(173) { VariedGeneration = true, NoiseBiomes = true };
        var gen = new BetaDensityGenerator(173);
        foreach (Biome b in new[] { Biome.WildflowerMeadows, Biome.WillowFen, Biome.AlpineHighlands, Biome.IceFlats, Biome.DryScrublands })
        {
            ChunkAddress addr = FindBiomeChunk(climate, b, 240);
            var snap = gen.GenerateComplete(addr);
            byte[] encoded = snap.Encode();
            var decoded = ChunkSnapshot.Decode(addr, encoded);
            Require(decoded.StateData != null && decoded.Address == addr,
                $"Chunk round-trip failed for biome {b} at {addr}.");
            for (int i = 0; i < Chunk.BlockCount; i += 31)
                Require(decoded.StateData[i] == (snap.StateData ?? PaletteChunk.FromLegacy(snap.Blocks))[i],
                    $"Block mismatch after round-trip in {b} at index {i}.");
        }
    }
}
