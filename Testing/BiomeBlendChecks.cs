using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Rendering;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class BiomeBlendChecks
{
    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    internal static int Run()
    {
        try
        {
            Fast();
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
        VerifyDistinctBiomeWaterPalette();
        VerifyMonotonicBorderGradients();
        VerifyChunkBorderContinuityAndBitExactness();
        VerifyOffModeExactMatch();
        VerifySettingsClampingAndPersistence();
        VerifyZeroAllocSteadyState();
        VerifyEndToEndChunkBorderMeshContinuity();
        VerifyWillowFenToTemperateWaterMeshBorder();
        Console.WriteLine("PASS: 2D separable biome color blending (grass, foliage, water), distinct water palette, monotonic 2R gradients, chunk-border continuity, R=0 exact match, settings persistence, and zero allocation.");
    }

    private static float Luminance(Color c) => 0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B;

    private static Color DecodeRgb565FromUv(Vector2 uv)
    {
        if (uv.X < 1f) return Color.White;
        int packedX = (int)MathF.Floor(uv.X);
        int packedY = (int)MathF.Floor(uv.Y);
        int r5 = (packedX - 1) / 64;
        int g6 = (packedX - 1) - r5 * 64;
        int b5 = packedY % 32;
        return new Color((r5 * 255 + 15) / 31, (g6 * 255 + 31) / 63, (b5 * 255 + 15) / 31, 255);
    }

    private static void VerifyDistinctBiomeWaterPalette()
    {
        Color fen = BiomeColorBlender.RawWaterTint(Biome.WillowFen);
        Color temp = BiomeColorBlender.RawWaterTint(Biome.Temperate);
        Color meadow = BiomeColorBlender.RawWaterTint(Biome.WildflowerMeadows);
        Color desert = BiomeColorBlender.RawWaterTint(Biome.Desert);
        Color scrub = BiomeColorBlender.RawWaterTint(Biome.DryScrublands);
        Color alpine = BiomeColorBlender.RawWaterTint(Biome.AlpineHighlands);
        Color snowy = BiomeColorBlender.RawWaterTint(Biome.SnowyForest);
        Color ice = BiomeColorBlender.RawWaterTint(Biome.IceFlats);

        Require(fen.G > fen.B && fen.G > fen.R, $"WillowFen water should be olive-teal (G>B>R), got {fen}.");
        Require(temp.B > temp.G && temp.G > temp.R, $"Temperate water should be classic blue (B>G>R), got {temp}.");
        Require(meadow.B > meadow.G && meadow.G >= temp.G, $"WildflowerMeadows water should be clear sunlit blue, got {meadow}.");
        Require(desert.G > temp.G + 30 && Math.Abs(desert.B - desert.G) <= 25, $"Desert water should be warm turquoise, got {desert}.");
        Require(scrub.G > temp.G + 20 && Math.Abs(scrub.B - scrub.G) <= 25, $"DryScrublands water should be warm savanna turquoise, got {scrub}.");
        foreach (var (name, c) in new[] { ("AlpineHighlands", alpine), ("SnowyForest", snowy), ("IceFlats", ice) })
            Require(c.B > c.G * 1.9f && c.G < temp.G, $"{name} water should be deep crisp icy indigo-blue, got {c}.");

        // Flat non-varied worlds must keep Color.White identity so legacy/flat fixtures stay untinted.
        var flatClimate = new Climate(173) { VariedGeneration = false };
        var blender = new BiomeColorBlender();
        blender.PrepareWater(flatClimate, 0, 0, 5);
        Require(blender.GetWaterTint(8, 8) == Color.White, "Non-varied climate water must stay Color.White.");
    }

    private static void VerifyWillowFenToTemperateWaterMeshBorder()
    {
        var climate = new Climate(173) { VariedGeneration = true, NoiseBiomes = true };
        ChunkAddress fenAddr = default;
        bool found = false;
        for (int cz = -160; cz <= 160 && !found; cz++)
        for (int cx = -160; cx <= 160 && !found; cx++)
        {
            Biome b0 = climate.At(cx * 16L + 15, cz * 16L + 8);
            Biome b1 = climate.At((cx + 1) * 16L, cz * 16L + 8);
            if ((b0 == Biome.WillowFen && b1 == Biome.Temperate) || (b0 == Biome.Temperate && b1 == Biome.WillowFen))
            {
                fenAddr = new ChunkAddress(cx, cz);
                found = true;
            }
        }
        Require(found, "Could not locate a real WillowFen<->Temperate border on seed 173.");
        ChunkAddress rightAddr = new ChunkAddress(fenAddr.X + 1, fenAddr.Z);
        var remote = World.OpenRemote(173, render: 3, seasons: SeasonsMode.On);
        PaletteChunk MakeWater()
        {
            var pal = new PaletteChunk();
            for (int lx = 0; lx < 16; lx++)
                pal[Coordinates.Index(lx, 10, 8)] = BlockStates.Default(BlockType.WaterSource);
            return pal;
        }
        remote.ApplyRemoteChunk(fenAddr, MakeWater());
        remote.ApplyRemoteChunk(rightAddr, MakeWater());
        remote.TryGetCubicSection(new SectionCoord(fenAddr.X, 0, fenAddr.Z), out var leftSec);
        remote.TryGetCubicSection(new SectionCoord(rightAddr.X, 0, rightAddr.Z), out var rightSec);
        var leftTints = SampleWaterTints(remote, leftSec, zRow: 8);
        var rightTints = SampleWaterTints(remote, rightSec, zRow: 8);
        AssertClose("WillowFen<->Temperate Water seam", leftTints[15], rightTints[0], maxDelta: 10);
        // Far ends across the 32-block span must have clearly distinct hue shifts (olive-teal vs natural blue).
        int leftGb = leftTints[0].G - leftTints[0].B;
        int rightGb = rightTints[15].G - rightTints[15].B;
        Require(Math.Abs(leftGb - rightGb) >= 60,
            $"Expected distinct WillowFen vs Temperate water hues across border: left={leftTints[0]} (G-B={leftGb}), right={rightTints[15]} (G-B={rightGb}).");
    }

    private static void VerifyMonotonicBorderGradients()
    {
        var blender = new BiomeColorBlender();
        (Biome Left, Biome Right)[] pairs =
        {
            (Biome.DryScrublands, Biome.Temperate),
            (Biome.Desert, Biome.WillowFen),
            (Biome.WildflowerMeadows, Biome.AlpineHighlands),
            (Biome.IceFlats, Biome.Temperate),
        };

        foreach (int radius in new[] { 2, GameSettings.DefaultBiomeBlend, GameSettings.MaximumBiomeBlend })
        {
            foreach (var (left, right) in pairs)
            {
                // Sharp vertical border right at x = 16 across infinite Z.
                Biome Sampler(long x, long z) => x < 16 ? left : right;

                var grassLine = new Color[32];
                var foliageLine = new Color[32];
                var waterLine = new Color[32];

                blender.PrepareAll(Sampler, 0, 0, SeasonProfile.Summer, radius);
                for (int lx = 0; lx < 16; lx++)
                {
                    grassLine[lx] = blender.GetGrassColor(lx, 8);
                    foliageLine[lx] = blender.GetFoliageTint(lx, 8);
                    waterLine[lx] = blender.GetWaterTint(lx, 8);
                }

                blender.PrepareAll(Sampler, 16, 0, SeasonProfile.Summer, radius);
                for (int lx = 0; lx < 16; lx++)
                {
                    grassLine[16 + lx] = blender.GetGrassColor(lx, 8);
                    foliageLine[16 + lx] = blender.GetFoliageTint(lx, 8);
                    waterLine[16 + lx] = blender.GetWaterTint(lx, 8);
                }

                AssertGradient($"Grass({left}->{right}, R={radius})", grassLine,
                    BiomeColorBlender.RawGrassColor(left, SeasonProfile.Summer),
                    BiomeColorBlender.RawGrassColor(right, SeasonProfile.Summer), radius);
                AssertGradient($"Foliage({left}->{right}, R={radius})", foliageLine,
                    BiomeColorBlender.RawFoliageTint(left, SeasonProfile.Summer),
                    BiomeColorBlender.RawFoliageTint(right, SeasonProfile.Summer), radius);
                AssertGradient($"Water({left}->{right}, R={radius})", waterLine,
                    BiomeColorBlender.RawWaterTint(left),
                    BiomeColorBlender.RawWaterTint(right), radius);
            }
        }
    }

    private static void AssertGradient(string label, Color[] line, Color leftExpected, Color rightExpected, int radius)
    {
        // Far outside the 2R transition band must be exact endpoint colors.
        int leftPureEnd = 16 - radius - 1;
        int rightPureStart = 16 + radius;
        for (int x = 0; x <= leftPureEnd; x++)
            Require(line[x] == leftExpected, $"{label}: x={x} expected pure left {leftExpected}, got {line[x]}.");
        for (int x = rightPureStart; x < 32; x++)
            Require(line[x] == rightExpected, $"{label}: x={x} expected pure right {rightExpected}, got {line[x]}.");

        // Every RGB channel must step monotonically from leftExpected to rightExpected with uniform steps in linear light.
        double linStepR = Math.Abs(Math.Pow(rightExpected.R / 255.0, 2.2) - Math.Pow(leftExpected.R / 255.0, 2.2)) / (2 * radius + 1);
        double linStepG = Math.Abs(Math.Pow(rightExpected.G / 255.0, 2.2) - Math.Pow(leftExpected.G / 255.0, 2.2)) / (2 * radius + 1);
        double linStepB = Math.Abs(Math.Pow(rightExpected.B / 255.0, 2.2) - Math.Pow(leftExpected.B / 255.0, 2.2)) / (2 * radius + 1);
        double maxAllowedLinJump = Math.Max(linStepR, Math.Max(linStepG, linStepB)) + 0.015;

        int dirR = Math.Sign(rightExpected.R - leftExpected.R);
        int dirG = Math.Sign(rightExpected.G - leftExpected.G);
        int dirB = Math.Sign(rightExpected.B - leftExpected.B);
        float minLum = Math.Min(Luminance(leftExpected), Luminance(rightExpected)) - 2f;

        for (int x = 1; x < 32; x++)
        {
            Color prev = line[x - 1], cur = line[x];
            if (dirR != 0) Require((cur.R - prev.R) * dirR >= 0, $"{label}: non-monotonic R at x={x}: {prev.R}->{cur.R}.");
            if (dirG != 0) Require((cur.G - prev.G) * dirG >= 0, $"{label}: non-monotonic G at x={x}: {prev.G}->{cur.G}.");
            if (dirB != 0) Require((cur.B - prev.B) * dirB >= 0, $"{label}: non-monotonic B at x={x}: {prev.B}->{cur.B}.");

            double dLin = Math.Max(
                Math.Abs(Math.Pow(cur.R / 255.0, 2.2) - Math.Pow(prev.R / 255.0, 2.2)),
                Math.Max(
                    Math.Abs(Math.Pow(cur.G / 255.0, 2.2) - Math.Pow(prev.G / 255.0, 2.2)),
                    Math.Abs(Math.Pow(cur.B / 255.0, 2.2) - Math.Pow(prev.B / 255.0, 2.2))));
            Require(dLin <= maxAllowedLinJump, $"{label}: linear step jump={dLin:F4} (max={maxAllowedLinJump:F4}) at x={x}: {prev}->{cur}.");
            Require(Luminance(cur) >= minLum, $"{label}: muddy dark luminance dip at x={x}: lum={Luminance(cur):F1} < {minLum:F1} ({cur}).");
        }
    }

    private static void VerifyChunkBorderContinuityAndBitExactness()
    {
        var blender = new BiomeColorBlender();
        Biome Sampler(long x, long z) => (x < 16 && z < 16) ? Biome.DryScrublands
            : (x >= 16 && z < 16) ? Biome.WillowFen
            : (x < 16 && z >= 16) ? Biome.IceFlats
            : Biome.WildflowerMeadows;

        // Evaluate chunk (0,0) and chunk (1,0) separately, then verify a window shifted across the seam matches bit-for-bit.
        var c00 = new Color[3 * 16];
        var c10 = new Color[3 * 16];
        blender.PrepareAll(Sampler, 0, 0, SeasonProfile.Summer, 5);
        for (int lz = 0; lz < 16; lz++)
        {
            c00[lz * 3] = blender.GetGrassColor(15, lz);
            c00[lz * 3 + 1] = blender.GetFoliageTint(15, lz);
            c00[lz * 3 + 2] = blender.GetWaterTint(15, lz);
        }

        blender.PrepareAll(Sampler, 16, 0, SeasonProfile.Summer, 5);
        for (int lz = 0; lz < 16; lz++)
        {
            c10[lz * 3] = blender.GetGrassColor(0, lz);
            c10[lz * 3 + 1] = blender.GetFoliageTint(0, lz);
            c10[lz * 3 + 2] = blender.GetWaterTint(0, lz);
        }

        blender.PrepareAll(Sampler, 8, 0, SeasonProfile.Summer, 5);
        for (int lz = 0; lz < 16; lz++)
        {
            Require(blender.GetGrassColor(7, lz) == c00[lz * 3] && blender.GetGrassColor(8, lz) == c10[lz * 3],
                $"Grass chunk seam mismatch at lz={lz}.");
            Require(blender.GetFoliageTint(7, lz) == c00[lz * 3 + 1] && blender.GetFoliageTint(8, lz) == c10[lz * 3 + 1],
                $"Foliage chunk seam mismatch at lz={lz}.");
            Require(blender.GetWaterTint(7, lz) == c00[lz * 3 + 2] && blender.GetWaterTint(8, lz) == c10[lz * 3 + 2],
                $"Water chunk seam mismatch at lz={lz}.");
        }
    }

    private static void VerifyOffModeExactMatch()
    {
        var blender = new BiomeColorBlender();
        Biome Sampler(long x, long z) => x < 16 ? Biome.DryScrublands : Biome.Temperate;

        blender.PrepareAll(Sampler, 0, 0, SeasonProfile.Summer, 0);
        Require(ChunkMeshBuilder.TryBiomeGrassTint(Biome.DryScrublands, SeasonProfile.Summer, out Color dryExpected, out _),
            "DryScrublands Summer grass tint missing.");
        Require(blender.TryGetGrassTint(15, 8, out Color dryActual) && dryActual == dryExpected,
            $"R=0 DryScrublands grass mismatch: expected {dryExpected}, got {dryActual}.");
        Require(blender.GetFoliageTint(15, 8) == BiomeColorBlender.RawFoliageTint(Biome.DryScrublands, SeasonProfile.Summer),
            "R=0 DryScrublands foliage mismatch.");
        Require(blender.GetWaterTint(15, 8) == BiomeColorBlender.RawWaterTint(Biome.DryScrublands),
            "R=0 DryScrublands water mismatch.");

        blender.PrepareAll(Sampler, 16, 0, SeasonProfile.Summer, 0);
        Require(!blender.TryGetGrassTint(0, 8, out _),
            "R=0 Temperate grass must remain un-tinted (TryGetGrassTint == false).");
        Require(blender.GetFoliageTint(0, 8) == Color.White,
            "R=0 Temperate foliage must remain Color.White.");
        Require(blender.GetWaterTint(0, 8) == BiomeColorBlender.RawWaterTint(Biome.Temperate),
            "R=0 Temperate water must match RawWaterTint(Biome.Temperate).");
    }

    private static void VerifySettingsClampingAndPersistence()
    {
        var settings = new GameSettings();
        Require(settings.BiomeBlendRadius == GameSettings.DefaultBiomeBlend && settings.BiomeBlendRadius == 5,
            $"Expected default BiomeBlendRadius=5, got {settings.BiomeBlendRadius}.");
        settings.BiomeBlendRadius = -3;
        Require(settings.BiomeBlendRadius == 0, "BiomeBlendRadius failed lower clamp.");
        settings.BiomeBlendRadius = 99;
        Require(settings.BiomeBlendRadius == 7, "BiomeBlendRadius failed upper clamp.");

        string parent = Path.GetFullPath(AppContext.BaseDirectory);
        string root = Path.Combine(parent, ".mdsm-blend-settings-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(Path.Combine(root, "settings.json"));
            settings.BiomeBlendRadius = 3;
            store.Save(settings);
            var loaded = store.Load();
            Require(loaded.BiomeBlendRadius == 3, $"BiomeBlendRadius did not round-trip: got {loaded.BiomeBlendRadius}.");

            File.WriteAllText(store.FilePath, "{\"BiomeBlendRadius\":0}");
            Require(store.Load().BiomeBlendRadius == 0, "BiomeBlendRadius=0 did not persist.");
        }
        finally
        {
            if (Directory.Exists(root) && Path.GetDirectoryName(Path.GetFullPath(root)) == Path.TrimEndingDirectorySeparator(parent))
                Directory.Delete(root, true);
        }
    }

    private static void VerifyZeroAllocSteadyState()
    {
        var climate = new Climate(173) { VariedGeneration = true, NoiseBiomes = true };
        var blender = new BiomeColorBlender();
        // Warmup.
        blender.PrepareTerrain(climate, 0, 0, SeasonProfile.Summer, 5);
        blender.PrepareWater(climate, 0, 0, 5);

        long before = GC.GetAllocatedBytesForCurrentThread();
        int acc = 0;
        for (int i = 0; i < 40; i++)
        {
            blender.PrepareTerrain(climate, i * 16L, -i * 16L, SeasonProfile.Summer, 5);
            acc += blender.GetGrassColor(8, 8).R + blender.GetFoliageTint(8, 8).G;
            blender.PrepareWater(climate, i * 16L, -i * 16L, 5);
            acc += blender.GetWaterTint(8, 8).B;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Require(allocated == 0 && acc > 0, $"BiomeColorBlender allocated {allocated} bytes in steady state.");
    }

    private static void VerifyEndToEndChunkBorderMeshContinuity()
    {
        // Locate a real X-adjacent chunk border where biome changes across cx:15 -> cx+1:0.
        var climate = new Climate(173) { VariedGeneration = true, NoiseBiomes = true };
        ChunkAddress leftAddr = default;
        bool found = false;
        for (int cz = -80; cz <= 80 && !found; cz += 2)
        for (int cx = -80; cx <= 80 && !found; cx += 2)
        {
            Biome b0 = climate.At(cx * 16L + 15, cz * 16L + 8);
            Biome b1 = climate.At((cx + 1) * 16L, cz * 16L + 8);
            if (b0 == b1) continue;
            // Prefer borders with distinct grass/water colors (exclude Temperate-only or identical Winter pairs).
            if (BiomeColorBlender.RawGrassColor(b0, SeasonProfile.Summer) == BiomeColorBlender.RawGrassColor(b1, SeasonProfile.Summer)) continue;
            if (BiomeColorBlender.RawWaterTint(b0) == BiomeColorBlender.RawWaterTint(b1)) continue;
            if (BiomeColorBlender.RawFoliageTint(b0, SeasonProfile.Summer) == BiomeColorBlender.RawFoliageTint(b1, SeasonProfile.Summer)) continue;
            leftAddr = new ChunkAddress(cx, cz);
            found = true;
        }
        Require(found, "Could not locate a real biome border between adjacent chunks on seed 173.");

        ChunkAddress rightAddr = new ChunkAddress(leftAddr.X + 1, leftAddr.Z);
        var remote = World.OpenRemote(173, render: 3, seasons: SeasonsMode.On);
        remote.Seasons.TryOverride(Season.Summer);

        // Place Grass (y=10, z=8), TallGrass (y=11, z=8), Leaves (y=10, z=10), and Water (y=10, z=12) across x=0..15 in both chunks.
        PaletteChunk MakeStrip()
        {
            var pal = new PaletteChunk();
            for (int lx = 0; lx < 16; lx++)
            {
                pal[Coordinates.Index(lx, 10, 8)] = BlockStates.Default(BlockType.Grass);
                pal[Coordinates.Index(lx, 11, 8)] = BlockStates.Default(BlockType.TallGrass);
                pal[Coordinates.Index(lx, 10, 10)] = BlockStates.Default(BlockType.Leaves);
                pal[Coordinates.Index(lx, 10, 12)] = BlockStates.Default(BlockType.WaterSource);
            }
            return pal;
        }
        remote.ApplyRemoteChunk(leftAddr, MakeStrip());
        remote.ApplyRemoteChunk(rightAddr, MakeStrip());

        var builder = new ChunkMeshBuilder { FoliageProfile = SeasonProfile.Summer, BiomeBlendRadius = 5 };
        var leftSecCoord = new SectionCoord(leftAddr.X, 0, leftAddr.Z);
        var rightSecCoord = new SectionCoord(rightAddr.X, 0, rightAddr.Z);
        bool gotLeft = remote.TryGetCubicSection(leftSecCoord, out var leftSec);
        bool gotRight = remote.TryGetCubicSection(rightSecCoord, out var rightSec);
        Require(gotLeft && gotRight,
            "Failed to fetch cubic sections for real biome border mesh check.");

        var leftGrass = SampleGrassAndLeafTints(remote, leftSec, builder, out var leftLeaf);
        var rightGrass = SampleGrassAndLeafTints(remote, rightSec, builder, out var rightLeaf);
        var leftWater = SampleWaterTints(remote, leftSec, zRow: 12);
        var rightWater = SampleWaterTints(remote, rightSec, zRow: 12);

        // RGB565 quantization can differ by at most ~8 per channel (1 LSB step in 5-bit R/B).
        AssertClose("RealMesh Grass seam", leftGrass[15], rightGrass[0], maxDelta: 10);
        AssertClose("RealMesh Leaf seam", leftLeaf[15], rightLeaf[0], maxDelta: 10);
        AssertClose("RealMesh Water seam", leftWater[15], rightWater[0], maxDelta: 10);
    }

    private static Color[] SampleGrassAndLeafTints(World remote, CubicSection section, ChunkMeshBuilder builder, out Color[] leafTints)
    {
        var grassTints = new Color[16];
        leafTints = new Color[16];
        var snap = remote.SectionMeshSnapshot(section);
        snap.TryGetCubicSection(new SectionCoord(0, section.Coord.Y, 0), out var center);
        builder.BuildSection(snap, center);
        for (int i = 0; i + 5 < builder.VertexCount; i += 6)
        {
            var v0 = builder.Vertices[i];
            var v1 = builder.Vertices[i + 1];
            var v2 = builder.Vertices[i + 2];
            Vector3 normal = Vector3.Cross(v1.Position - v0.Position, v2.Position - v0.Position);
            if (normal.Y <= 0.5f && (MathF.Abs(v0.Position.Y - 11f) > 0.1f)) continue;
            float avgX = (v0.Position.X + v1.Position.X + v2.Position.X + builder.Vertices[i + 3].Position.X + builder.Vertices[i + 4].Position.X + builder.Vertices[i + 5].Position.X) / 6f;
            float avgZ = (v0.Position.Z + v1.Position.Z + v2.Position.Z + builder.Vertices[i + 3].Position.Z + builder.Vertices[i + 4].Position.Z + builder.Vertices[i + 5].Position.Z) / 6f;
            int lx = Math.Clamp((int)MathF.Floor(avgX), 0, 15);
            int lz = Math.Clamp((int)MathF.Floor(avgZ), 0, 15);
            Color c = DecodeRgb565FromUv(v0.TextureCoordinate);
            if (lz == 8 && MathF.Abs(v0.Position.Y - 11f) < 0.05f) grassTints[lx] = c;
            else if (lz == 10 && MathF.Abs(v0.Position.Y - 11f) < 0.05f) leafTints[lx] = c;
        }
        return grassTints;
    }

    private static Color[] SampleWaterTints(World remote, CubicSection section, int zRow)
    {
        var waterTints = new Color[16];
        var snap = remote.SectionMeshSnapshot(section);
        snap.TryGetCubicSection(new SectionCoord(0, section.Coord.Y, 0), out var center);
        var faces = new List<WaterFace>();
        WaterMeshBuilder.BuildSection(snap, center, faces, 5);
        var verts = new Microsoft.Xna.Framework.Graphics.VertexPositionColorTexture[6];
        foreach (var f in faces)
        {
            if (f.Shade < 0.95f) continue; // top face only
            int lx = Math.Clamp((int)MathF.Floor(f.Center.X), 0, 15);
            int lz = Math.Clamp((int)MathF.Floor(f.Center.Z), 0, 15);
            if (lz != zRow) continue;
            f.CopyTo(verts, 0);
            waterTints[lx] = DecodeRgb565FromUv(verts[0].TextureCoordinate);
        }
        return waterTints;
    }

    private static void AssertClose(string label, Color a, Color b, int maxDelta)
    {
        int d = Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));
        Require(d <= maxDelta, $"{label}: seam jump {d} > {maxDelta} ({a} vs {b}).");
    }
}
