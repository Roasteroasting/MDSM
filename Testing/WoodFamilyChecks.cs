using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using MDSM.ContentModel;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Rendering;
using MDSM.Worlds;

namespace MDSM.Testing;

internal static class WoodFamilyChecks
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    public static void Run()
    {
        VerifyRegistrationAndTiles();
        VerifyRecipesAndFuel();
        VerifyPlacementInteractionsAndDrops();
        VerifyTreeDistributionAndWinterVariety();
        VerifyYearRoundSnowSparkles();
        VerifyCoastalCropsWithRegisteredTrees();
        VerifyInteriorLeafCullingAndShadows();
    }

    private static void VerifyRegistrationAndTiles()
    {
        Require(WoodContent.Families.Length == 9, $"Expected 9 wood families (Oak + 8 new), got {WoodContent.Families.Length}.");
        var seenTerrain = new HashSet<int>();
        foreach (WoodFamily f in WoodContent.Families)
        {
            Require(Blocks.IsDefined(f.Log) && Blocks.IsDefined(f.Leaves) && Blocks.IsDefined(f.Planks)
                && Blocks.IsDefined(f.Stairs) && Blocks.IsDefined(f.Slab) && Blocks.IsDefined(f.DoubleSlab)
                && Blocks.IsDefined(f.Fence) && Blocks.IsDefined(f.FenceGate) && Blocks.IsDefined(f.Door)
                && Blocks.IsDefined(f.DoorUpper) && Blocks.IsDefined(f.Trapdoor) && Blocks.IsDefined(f.Sign)
                && Blocks.IsDefined(f.Sapling), $"Wood family {f.DisplayName} missing block definitions.");

            Require(Items.IsDefined(f.LogItem) && Items.IsDefined(f.PlanksItem) && Items.IsDefined(f.StairsItem)
                && Items.IsDefined(f.SlabItem) && Items.IsDefined(f.FenceItem) && Items.IsDefined(f.FenceGateItem)
                && Items.IsDefined(f.DoorItem) && Items.IsDefined(f.TrapdoorItem) && Items.IsDefined(f.SignItem)
                && Items.IsDefined(f.SaplingItem), $"Wood family {f.DisplayName} missing item definitions.");

            Require(WoodContent.IsLog(f.Log) && WoodContent.IsLeaves(f.Leaves) && WoodContent.IsPlanks(f.Planks)
                && WoodContent.IsStairs(f.Stairs) && WoodContent.IsSlab(f.Slab) && WoodContent.IsDoubleSlab(f.DoubleSlab)
                && WoodContent.IsFence(f.Fence) && WoodContent.IsFenceGate(f.FenceGate) && WoodContent.IsDoorLower(f.Door)
                && WoodContent.IsDoorUpper(f.DoorUpper) && WoodContent.IsTrapdoor(f.Trapdoor) && WoodContent.IsSign(f.Sign)
                && WoodContent.IsSapling(f.Sapling) && WoodContent.IsFlammable(f.Planks), $"WoodContent predicates failed for {f.DisplayName}.");

            Require(seenTerrain.Add(f.PlankTile), $"Duplicate plank tile {f.PlankTile} on {f.DisplayName}.");
            Require(FireSimulation.Flammable(f.Log) && FireSimulation.Flammable(f.Planks) && FireSimulation.Flammable(f.Leaves),
                $"FireSimulation.Flammable rejected {f.DisplayName}.");
            Require(BlockLighting.Transmission(f.Leaves) == 1, $"Expected light transmission 1 for {f.DisplayName} leaves.");
            Require(WoodContent.SaplingForLeaves(f.Leaves) == f.SaplingItem, $"Leaf->sapling mismatch for {f.DisplayName}.");
            Require(WoodContent.SpeciesForSapling(f.Sapling) == f.Species, $"Sapling->species mismatch for {f.DisplayName}.");
        }
    }

    private static void VerifyRecipesAndFuel()
    {
        foreach (WoodFamily f in WoodContent.Families)
        {
            Require(Smelting.Result(f.LogItem) == Items.Charcoal, $"{f.DisplayName} log did not smelt to Charcoal.");
            Require(Smelting.Fuel(f.LogItem) == 15 && Smelting.Fuel(f.PlanksItem) == 15
                && Smelting.Fuel(f.SlabItem) == 7.5 && Smelting.Fuel(f.SaplingItem) == 7.5,
                $"{f.DisplayName} fuel durations unexpected.");

            // Log -> 4 Planks
            var g1 = new CraftingGrid(2);
            g1.SetSlot(0, new ItemStack(f.LogItem, 1));
            Require(g1.Preview.Item == f.PlanksItem && g1.Preview.Count == 4, $"{f.DisplayName} log->planks recipe missing.");

            // 6 Planks -> 3 Doors (2x3)
            var gDoor = new CraftingGrid(3);
            for (int r = 0; r < 3; r++) for (int c = 0; c < 2; c++)
                gDoor.SetSlot(r * 3 + c, new ItemStack(f.PlanksItem, 1));
            Require(gDoor.Preview.Item == f.DoorItem && gDoor.Preview.Count == 3, $"{f.DisplayName} door recipe missing.");

            // 6 Planks -> 2 Trapdoors (3x2)
            var gTrap = new CraftingGrid(3);
            for (int i = 0; i < 6; i++) gTrap.SetSlot(i, new ItemStack(f.PlanksItem, 1));
            Require(gTrap.Preview.Item == f.TrapdoorItem && gTrap.Preview.Count == 2, $"{f.DisplayName} trapdoor recipe missing.");

            // 3 Planks -> 6 Slabs (3x1)
            var gSlab = new CraftingGrid(3);
            for (int i = 0; i < 3; i++) gSlab.SetSlot(i, new ItemStack(f.PlanksItem, 1));
            Require(gSlab.Preview.Item == f.SlabItem && gSlab.Preview.Count == 6, $"{f.DisplayName} slab recipe missing.");

            // 2x2 Planks -> Crafting Table
            var gTable = new CraftingGrid(2);
            for (int i = 0; i < 4; i++) gTable.SetSlot(i, new ItemStack(f.PlanksItem, 1));
            Require(gTable.Preview.Item == Items.FromBlock(BlockType.CraftingTable), $"{f.DisplayName} crafting table recipe missing.");
        }
    }

    private static void VerifyPlacementInteractionsAndDrops()
    {
        var world = PigChecks.Flat();
        WoodFamily maple = WoodContent.Family(WoodSpecies.Maple);
        WoodFamily spruce = WoodContent.Family(WoodSpecies.Spruce);

        // Double slab join & drop
        var slabCell = new Point3(20, 1, 20);
        Require(world.PlaceBuilding(slabCell, maple.Slab, 0, false, default, new(0, -1, 0)), "Maple bottom slab placement failed.");
        Require(world.PlaceBuilding(slabCell, maple.Slab, 0, true, default, new(0, -1, 0)), "Maple slab join failed.");
        Require(world.GetBlock(slabCell.X, slabCell.Y, slabCell.Z) == maple.DoubleSlab, "Joined maple slab did not become double slab.");
        Span<ItemId> drops = stackalloc ItemId[5];
        int dropCount = MiningRules.Drops(maple.DoubleSlab, new ItemStack(Items.Tool(ToolTier.Iron, ToolKind.Axe), 1), new Random(1), drops);
        Require(dropCount == 2 && drops[0] == maple.SlabItem && drops[1] == maple.SlabItem, "Maple double slab did not drop 2 single slabs.");

        // Door placement, toggle, upper drop
        var doorCell = new Point3(22, 1, 20);
        Require(world.PlaceStructure(doorCell, spruce.Door, 1, new(0, -1, 0), default), "Spruce door placement failed.");
        Require(world.GetBlock(doorCell.X, doorCell.Y + 1, doorCell.Z) == spruce.DoorUpper, "Spruce door upper half missing.");
        Require(world.Toggle(doorCell) && world.Structure(doorCell).Open, "Spruce door toggle failed.");
        Require(MiningRules.Drop(spruce.DoorUpper, default, new Random(1)) == spruce.DoorItem, "Spruce door upper drop mismatch.");

        // Trapdoor toggle
        var trapCell = new Point3(24, 1, 20);
        Require(world.PlaceGlass(trapCell, maple.Trapdoor, 0, 0, default, upper: true), "Maple trapdoor placement failed.");
        Require(world.Toggle(trapCell) && world.Structure(trapCell).Open, "Maple trapdoor toggle failed.");

        // Sign placement and edit
        var signCell = new Point3(26, 1, 20);
        Require(world.PlaceBuilding(signCell, maple.Sign, 0, false, default, new(0, -1, 0)), "Maple sign placement failed.");
        Require(world.EditSign(signCell, "MAPLE SIGN") && world.Signs[signCell] == "MAPLE SIGN", "Maple sign edit failed.");

        // Sapling growth for Cherry produces Cherry Wood logs + Cherry Leaves
        var cherryRoot = new Point3(38, 0, 38);
        var cherryFam = WoodContent.Family(WoodSpecies.Cherry);
        world.SetBlock(cherryRoot.X, cherryRoot.Y, cherryRoot.Z, BlockType.Grass);
        Require(TreeGenerator.TryPlace(WoodSpecies.Cherry, cherryRoot, 12345UL, world.GetBlock, (x, y, z, b) => world.SetBlock(x, y, z, b)),
            "CherryTree failed to place.");
        Require(world.GetBlock(cherryRoot.X, cherryRoot.Y + 1, cherryRoot.Z) == cherryFam.Log,
            "CherryTree trunk did not use Cherry Wood logs!");

        // Conifers keep their species colors in SnowyForest; Larch turns golden in Autumn.
        var snowWorld = World.OpenRemote(173, render: 2, seasons: SeasonsMode.On);
        int sx = 0, sz = 0;
        MDSM.Worlds.Streaming.ChunkAddress sAddr = default;
        bool foundSnow = false;
        for (int cz = -120; cz <= 120 && !foundSnow; cz += 8)
        for (int cx = -120; cx <= 120 && !foundSnow; cx += 8)
        {
            if (snowWorld.Climate.At(cx * 16L + 8, cz * 16L + 8) == Biome.SnowyForest)
            {
                sAddr = new(cx, cz);
                sx = 8;
                sz = 8;
                foundSnow = true;
            }
        }
        Require(foundSnow, "Could not locate SnowyForest column for conifer tint check.");
        var larch = WoodContent.Family(WoodSpecies.Larch);
        var spruceFam = WoodContent.Family(WoodSpecies.Spruce);
        var sPalette = new PaletteChunk();
        sPalette[MDSM.Worlds.Streaming.Coordinates.Index(sx, 10, sz)] = BlockStates.Default(BlockType.Leaves);
        sPalette[MDSM.Worlds.Streaming.Coordinates.Index(sx + 1, 10, sz)] = BlockStates.Default(spruceFam.Leaves);
        sPalette[MDSM.Worlds.Streaming.Coordinates.Index(sx + 2, 10, sz)] = BlockStates.Default(larch.Leaves);
        snowWorld.ApplyRemoteChunk(sAddr, sPalette);
        snowWorld.Seasons.TryOverride(Season.Summer);
        var chunk = snowWorld.GetChunk(sAddr.X, sAddr.Z);
        var snapshot = snowWorld.MeshSnapshot(chunk, false);
        var snapCenter = snapshot.GetChunk(0L, 0L);
        snapCenter.RebuildCaches();
        var mesh = new ChunkMeshBuilder();
        mesh.Build(snapshot, snapCenter);
        int oakTile = Blocks.Get(BlockType.Leaves).SideTile;
        int spruceTile = spruceFam.LeavesTile;
        int larchTile = larch.LeavesTile;
        bool oakWhite = false, spruceWhite = false, larchWhite = false;
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            var v = mesh.Vertices[i];
            if (v.TextureCoordinate.X >= 1f && v.TextureCoordinate.Y >= 32f)
            {
                int t = TileOf(v);
                if (t == oakTile) oakWhite = true;
                else if (t == spruceTile) spruceWhite = true;
                else if (t == larchTile) larchWhite = true;
            }
        }
        Require(oakWhite, "Expected Oak leaves to remain snowy-white in SnowyForest.");
        Require(!spruceWhite, "Spruce needles must not be painted white in SnowyForest.");
        Require(!larchWhite, "Larch needles must not be painted white in SnowyForest Summer.");
        snowWorld.Seasons.TryOverride(Season.Autumn);
        var autSnap = snowWorld.MeshSnapshot(chunk, false);
        var autCenter = autSnap.GetChunk(0L, 0L);
        autCenter.RebuildCaches();
        mesh.FoliageProfile = SeasonProfile.Autumn;
        mesh.Build(autSnap, autCenter);
        bool larchAutumn = false;
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            var v = mesh.Vertices[i];
            if (v.TextureCoordinate.X >= 1f && v.TextureCoordinate.Y >= 32f && TileOf(v) == larchTile)
            {
                larchAutumn = true;
                break;
            }
        }
        Require(larchAutumn, "Expected Larch needles to turn golden-yellow in Autumn even inside SnowyForest.");
        static int TileOf(Microsoft.Xna.Framework.Graphics.VertexPositionColorTexture v)
        {
            float tx = v.TextureCoordinate.X >= 1f ? v.TextureCoordinate.X - MathF.Floor(v.TextureCoordinate.X) : v.TextureCoordinate.X;
            float ty = v.TextureCoordinate.Y >= 1f ? v.TextureCoordinate.Y - MathF.Floor(v.TextureCoordinate.Y) : v.TextureCoordinate.Y;
            return (int)(ty * 16f) * 16 + (int)(tx * 16f);
        }
    }

    private static void VerifyTreeDistributionAndWinterVariety()
    {
        int summerMaple = 0, autumnMaple = 0;
        var autumnSet = new HashSet<WoodSpecies>();
        var coldSet = new HashSet<WoodSpecies>();
        for (ulong i = 1; i <= 1000; i++)
        {
            ulong h = MDSM.Worlds.Streaming.InfiniteFeatures.Hash(173, (long)i * 7, 0, (long)i * 13);
            if (TreeGenerator.ChooseSpecies(Biome.Temperate, Season.Summer, false, h) == WoodSpecies.Maple) summerMaple++;
            WoodSpecies aut = TreeGenerator.ChooseSpecies(Biome.Temperate, Season.Autumn, false, h);
            if (aut == WoodSpecies.Maple) autumnMaple++;
            autumnSet.Add(aut);
            coldSet.Add(TreeGenerator.ChooseSpecies(Biome.SnowyForest, Season.Summer, false, h));
        }
        Require(autumnMaple > summerMaple + 120, $"Expected Autumn maple weighting noticeably higher than Summer ({autumnMaple} vs {summerMaple}).");
        Require(autumnSet.Contains(WoodSpecies.Oak) && autumnSet.Contains(WoodSpecies.Sycamore) && autumnSet.Contains(WoodSpecies.Willow),
            "Autumn temperate forest must still spawn Oak, Sycamore, and Willow alongside Maple.");
        Require(coldSet.Count == 4, $"Expected all 4 cold conifers to spawn, got {coldSet.Count}.");

        var tempWinter = new HashSet<WoodSpecies>();
        var coldWinter = new HashSet<WoodSpecies>();
        for (ulong i = 1; i <= 200; i++)
        {
            ulong h = MDSM.Worlds.Streaming.InfiniteFeatures.Hash(999, (long)i * 11, 0, (long)i * 3);
            tempWinter.Add(TreeGenerator.ChooseWinterSpecies(Biome.Temperate, h));
            coldWinter.Add(TreeGenerator.ChooseWinterSpecies(Biome.SnowyForest, h));
        }
        Require(tempWinter.Count == 5, $"Expected all 5 temperate wood species in Winter bare trees, got {tempWinter.Count}.");
        Require(coldWinter.Count == 4, $"Expected all 4 cold wood species in Winter bare trees, got {coldWinter.Count}.");
    }

    private static void VerifyYearRoundSnowSparkles()
    {
        foreach (SeasonProfile profile in new[] { SeasonProfile.Spring, SeasonProfile.Summer, SeasonProfile.Autumn, SeasonProfile.Winter })
        {
            var wt = new WorldTime();
            wt.Restore(300); // Sunny midday
            wt.ActiveSeason = profile;
            wt.InitializeSnowBiome(true);
            var atmo = WorldAtmosphere.Evaluate(wt, true);
            Require(atmo.SnowSparkle > 0.3f, $"Expected sunny SnowyForest SnowSparkle > 0.3 in {profile}, got {atmo.SnowSparkle}.");

            if (profile != SeasonProfile.Winter)
            {
                wt.InitializeSnowBiome(false);
                var clearTemp = WorldAtmosphere.Evaluate(wt, true);
                Require(clearTemp.SnowSparkle == 0f, $"Expected zero SnowSparkle in snow-free temperate {profile}, got {clearTemp.SnowSparkle}.");
            }
        }
    }

    internal static void RunForestBenchmark()
    {
        var climate = new Climate(173) { VariedGeneration = true, NoiseBiomes = true };
        var probeGen = new MDSM.Worlds.Streaming.BetaDensityGenerator(173);

        // Warm up JIT / static constructors
        probeGen.GenerateComplete(new(0, 0));

        // Find deterministic dense Temperate Forest center (5x5 block)
        int tempCx = 0, tempCz = 0, bestLeaves = -1;
        for (int cz = -16; cz <= 16; cz += 4)
        for (int cx = -16; cx <= 16; cx += 4)
        {
            if (climate.At(cx * 16L + 8, cz * 16L + 8) != Biome.Temperate) continue;
            var snap = probeGen.GenerateComplete(new(cx, cz));
            var data = snap.StateData ?? PaletteChunk.FromLegacy(snap.Blocks);
            int leaves = 0;
            for (int i = 0; i < 32768; i++)
                if (WoodContent.IsLeaves(data.TypeAt(i))) leaves++;
            if (leaves > bestLeaves) { bestLeaves = leaves; tempCx = cx; tempCz = cz; }
        }
        Require(bestLeaves > 0, "Could not locate Temperate forest chunk for benchmark.");

        // Find deterministic Snowy Conifer Forest center (5x5 block)
        int snowCx = 0, snowCz = 0;
        bool foundSnow = false;
        for (int cz = -120; cz <= 120 && !foundSnow; cz += 8)
        for (int cx = -120; cx <= 120 && !foundSnow; cx += 8)
        {
            if (climate.At(cx * 16L + 8, cz * 16L + 8) == Biome.SnowyForest)
            {
                snowCx = cx;
                snowCz = cz;
                foundSnow = true;
            }
        }
        Require(foundSnow, "Could not locate SnowyForest chunk for benchmark.");

        BenchRegion("Temperate Forest", tempCx, tempCz);
        BenchRegion("Snowy Conifer Forest", snowCx, snowCz);

        static void BenchRegion(string label, int centerCx, int centerCz)
        {
            var gen = new MDSM.Worlds.Streaming.BetaDensityGenerator(173);
            var snapshots = new MDSM.Worlds.Streaming.ChunkSnapshot[25];

            long genAlloc0 = GC.GetAllocatedBytesForCurrentThread();
            var genSw = Stopwatch.StartNew();
            int idx = 0;
            for (int dz = -2; dz <= 2; dz++)
            for (int dx = -2; dx <= 2; dx++)
                snapshots[idx++] = gen.GenerateComplete(new(centerCx + dx, centerCz + dz));
            genSw.Stop();
            long genAlloc = GC.GetAllocatedBytesForCurrentThread() - genAlloc0;

            var world = World.OpenRemote(173, render: 4);
            for (int i = 0; i < snapshots.Length; i++)
            {
                var s = snapshots[i];
                world.ApplyRemoteChunk(s.Address, s.StateData ?? PaletteChunk.FromLegacy(s.Blocks));
            }

            var builder = new ChunkMeshBuilder { SmoothLighting = true, FancyGraphics = true };
            // Warm up builder buffers & lighting pages
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                var ch = world.GetChunk(centerCx + dx, centerCz + dz);
                var mSnap = world.MeshSnapshot(ch, true);
                var mCenter = mSnap.GetChunk(0L, 0L);
                mCenter.RebuildCaches();
                builder.Build(mSnap, mCenter);
            }

            const int iterations = 5;
            long totalVerts = 0, totalShadowVerts = 0, totalNonShadowVerts = 0;
            long totalLeafBlocks = 0;
            var centerSnaps = new (World Snap, Chunk Center)[9];
            int cIdx = 0;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                var ch = world.GetChunk(centerCx + dx, centerCz + dz);
                var mSnap = world.MeshSnapshot(ch, true);
                var mCenter = mSnap.GetChunk(0L, 0L);
                mCenter.RebuildCaches();
                centerSnaps[cIdx++] = (mSnap, mCenter);
                for (int i = 0; i < 32768; i++)
                    if (WoodContent.IsLeaves(mCenter.Storage.TypeAt(i))) totalLeafBlocks++;
            }

            long meshAlloc0 = GC.GetAllocatedBytesForCurrentThread();
            var meshSw = Stopwatch.StartNew();
            for (int iter = 0; iter < iterations; iter++)
            {
                for (int i = 0; i < centerSnaps.Length; i++)
                {
                    builder.Build(centerSnaps[i].Snap, centerSnaps[i].Center);
                    if (iter == 0)
                    {
                        totalVerts += builder.VertexCount;
                        for (int v = 0; v < builder.VertexCount; v++)
                        {
                            if (builder.NoShadow[v]) totalNonShadowVerts++;
                            else totalShadowVerts++;
                        }
                    }
                }
            }
            meshSw.Stop();
            long meshAlloc = GC.GetAllocatedBytesForCurrentThread() - meshAlloc0;
            int meshBuilds = iterations * centerSnaps.Length;

            Console.WriteLine(
                $"BENCH [{label}] center=({centerCx},{centerCz}) leaves3x3={totalLeafBlocks} | " +
                $"gen={genSw.Elapsed.TotalMilliseconds:F1}ms ({genSw.Elapsed.TotalMilliseconds / 25.0:F2}ms/chunk, {genAlloc / 25 / 1024.0:F1}KB/chunk) | " +
                $"mesh={meshSw.Elapsed.TotalMilliseconds / meshBuilds:F2}ms/chunk ({meshAlloc / meshBuilds}B/chunk) | " +
                $"verts={totalVerts} shadowVerts={totalShadowVerts} nonShadowVerts={totalNonShadowVerts}");
        }
    }

    private static void VerifyCoastalCropsWithRegisteredTrees()
    {
        var climate = new Climate(173) { VariedGeneration = true, NoiseBiomes = true };
        var gen = new MDSM.Worlds.Streaming.BetaDensityGenerator(173);
        int verified = 0;
        for (int cz = -40; cz <= 40 && verified < 8; cz++)
        for (int cx = -40; cx <= 40 && verified < 8; cx++)
        {
            if (climate.At(cx * 16L + 8, cz * 16L + 8) != Biome.Temperate) continue;
            var snap = gen.GenerateComplete(new(cx, cz));
            if (snap.StateData == null || snap.Metadata == null) continue;
            var meta = MDSM.Persistence.StreamingJson.Decode<MDSM.Worlds.Streaming.ChunkGameplay>(snap.Metadata);
            if (meta.Crops == null || meta.Crops.Length == 0) continue;

            var world = World.OpenRemote(173, render: 2);
            world.ApplyRemoteChunk(snap.Address, snap.StateData);
            foreach (CropState crop in meta.Crops)
            {
                BlockType plant = world.GetBlock(crop.Cell.X, crop.Cell.Y, crop.Cell.Z);
                BlockType soil = world.GetBlock(crop.Cell.X, crop.Cell.Y - 1, crop.Cell.Z);
                Require(Blocks.Crop(plant), $"Crop cell {crop.Cell} has non-crop block {plant} in chunk {snap.Address}.");
                Require(Blocks.Soil(soil), $"Crop cell {crop.Cell} lacks soil underneath (found {soil}) in chunk {snap.Address}.");
            }
            world.Farming.Restore(meta.Crops);
            verified++;
        }
        Require(verified >= 8, $"Expected >= 8 temperate chunks with both registered trees (StateData) and coastal crops, found {verified}.");

        // Verify strict validation rejects invalid crop state again.
        var badWorld = PigChecks.Flat();
        bool threw = false;
        try { badWorld.Farming.Restore(new[] { new CropState(new(5, 1, 5), 150, 200) }); }
        catch (System.IO.InvalidDataException) { threw = true; }
        Require(threw, "FarmingSimulation.Restore did not reject invalid crop state.");
    }

    private static void VerifyInteriorLeafCullingAndShadows()
    {
        var leafWorld = new World(7, WorldSize.Small, false);
        for (int lx = 10; lx <= 14; lx++)
        for (int ly = 10; ly <= 14; ly++)
        for (int lz = 10; lz <= 14; lz++)
            leafWorld.SetBlock(lx, ly, lz, BlockType.Leaves);

        var chunk = leafWorld.GetChunk(0, 0);
        var fancy = new ChunkMeshBuilder { FancyGraphics = true };
        fancy.Build(leafWorld, chunk);
        var fast = new ChunkMeshBuilder { FancyGraphics = false };
        fast.Build(leafWorld, chunk);

        int shadowVerts = 0;
        for (int i = 0; i < fancy.VertexCount; i++)
            if (!fancy.NoShadow[i]) shadowVerts++;

        Require(fancy.VertexCount < 125 * 36, $"Expected Fancy 2-deep interior leaf culling on 5x5x5 canopy, got {fancy.VertexCount} >= {125 * 36}.");
        Require(fast.VertexCount > 0 && fast.VertexCount < fancy.VertexCount,
            $"Expected Fast < Fancy leaf vertices: fast={fast.VertexCount}, fancy={fancy.VertexCount}.");
        Require(shadowVerts > 0 && shadowVerts < fancy.VertexCount,
            $"Expected internal leaf faces excluded from shadow pass: shadow={shadowVerts}, fancy={fancy.VertexCount}.");
    }
}
