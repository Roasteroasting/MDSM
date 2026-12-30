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
        VerifyDisplayNamesAndDirtGrassUnification();
        VerifySidewaysLogsAllNineSpecies();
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
        // Verify finalized Oak display names while preserving save keys.
        Require(Blocks.Get(BlockType.WoodenPlanks).Name == "OAK PLANKS", "Expected OAK PLANKS display name.");
        Require(Blocks.Get(BlockType.WoodenStairs).Name == "OAK STAIRS", "Expected OAK STAIRS display name.");
        Require(Blocks.Get(BlockType.WoodenSlab).Name == "OAK SLAB", "Expected OAK SLAB display name.");
        Require(Blocks.Get(BlockType.DoubleWoodenSlab).Name == "DOUBLE OAK SLAB", "Expected DOUBLE OAK SLAB display name.");
        Require(Blocks.Get(BlockType.Door).Name == "OAK DOOR" && Blocks.Get(BlockType.DoorUpper).Name == "OAK DOOR", "Expected OAK DOOR display name.");
        Require(Blocks.Get(BlockType.Sign).Name == "OAK SIGN", "Expected OAK SIGN display name.");
        Require(Blocks.Get(BlockType.Fence).Name == "OAK FENCE", "Expected OAK FENCE display name.");
        Require(Blocks.Get(BlockType.FenceGate).Name == "OAK FENCE GATE", "Expected OAK FENCE GATE display name.");
        Require(Blocks.Get(WoodenTrapdoors.Block).Name == "OAK TRAPDOOR" && Items.Get(Items.FromBlock(WoodenTrapdoors.Block)).Name == "OAK TRAPDOOR", "Expected OAK TRAPDOOR display name.");
        Require(RuntimeContent.Key(BlockType.WoodenPlanks).Value == "mdsm:wooden_planks", "Oak planks save key changed!");
        Require(RuntimeContent.Key(WoodenTrapdoors.Block).Value == "mdsm:wooden_trapdoor", "Oak trapdoor save key changed!");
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

            // Both 2x2 L-shapes -> 4 Stairs
            var gStairL = new CraftingGrid(2);
            gStairL.SetSlot(0, new ItemStack(f.PlanksItem, 1));
            gStairL.SetSlot(2, new ItemStack(f.PlanksItem, 1));
            gStairL.SetSlot(3, new ItemStack(f.PlanksItem, 1));
            Require(gStairL.Preview.Item == f.StairsItem && gStairL.Preview.Count == 4, $"{f.DisplayName} stairs (L) recipe missing.");
            var gStairR = new CraftingGrid(2);
            gStairR.SetSlot(1, new ItemStack(f.PlanksItem, 1));
            gStairR.SetSlot(2, new ItemStack(f.PlanksItem, 1));
            gStairR.SetSlot(3, new ItemStack(f.PlanksItem, 1));
            Require(gStairR.Preview.Item == f.StairsItem && gStairR.Preview.Count == 4, $"{f.DisplayName} stairs (R) recipe missing.");

            // 6 Planks + Stick -> 3 Signs
            var gSign = new CraftingGrid(3);
            for (int i = 0; i < 6; i++) gSign.SetSlot(i, new ItemStack(f.PlanksItem, 1));
            gSign.SetSlot(7, new ItemStack(Items.Stick, 1));
            Require(gSign.Preview.Item == f.SignItem && gSign.Preview.Count == 3, $"{f.DisplayName} sign recipe missing.");

            // P S P / P S P -> 3 Fences
            var gFence = new CraftingGrid(3);
            gFence.SetSlot(0, new ItemStack(f.PlanksItem, 1)); gFence.SetSlot(1, new ItemStack(Items.Stick, 1)); gFence.SetSlot(2, new ItemStack(f.PlanksItem, 1));
            gFence.SetSlot(3, new ItemStack(f.PlanksItem, 1)); gFence.SetSlot(4, new ItemStack(Items.Stick, 1)); gFence.SetSlot(5, new ItemStack(f.PlanksItem, 1));
            Require(gFence.Preview.Item == f.FenceItem && gFence.Preview.Count == 3, $"{f.DisplayName} fence recipe missing.");

            // S P S / S P S -> 1 Fence Gate
            var gGate = new CraftingGrid(3);
            gGate.SetSlot(0, new ItemStack(Items.Stick, 1)); gGate.SetSlot(1, new ItemStack(f.PlanksItem, 1)); gGate.SetSlot(2, new ItemStack(Items.Stick, 1));
            gGate.SetSlot(3, new ItemStack(Items.Stick, 1)); gGate.SetSlot(4, new ItemStack(f.PlanksItem, 1)); gGate.SetSlot(5, new ItemStack(Items.Stick, 1));
            Require(gGate.Preview.Item == f.FenceGateItem && gGate.Preview.Count == 1, $"{f.DisplayName} fence gate recipe missing.");

            // 2x2 Planks -> Crafting Table
            var gTable = new CraftingGrid(2);
            for (int i = 0; i < 4; i++) gTable.SetSlot(i, new ItemStack(f.PlanksItem, 1));
            Require(gTable.Preview.Item == Items.FromBlock(BlockType.CraftingTable), $"{f.DisplayName} crafting table recipe missing.");
        }
        // Mixed wood planks/logs work in generic wooden recipes (sticks, chest, boat, bowl, crafting table, smoker).
        ItemId oakP = WoodContent.Family(WoodSpecies.Oak).PlanksItem;
        ItemId mapleP = WoodContent.Family(WoodSpecies.Maple).PlanksItem;
        ItemId pineP = WoodContent.Family(WoodSpecies.Pine).PlanksItem;
        var gMixStick = new CraftingGrid(2);
        gMixStick.SetSlot(0, new ItemStack(oakP, 1)); gMixStick.SetSlot(2, new ItemStack(mapleP, 1));
        Require(gMixStick.Preview.Item == Items.Stick && gMixStick.Preview.Count == 4, "Mixed planks failed to craft sticks.");
        var gMixTable = new CraftingGrid(2);
        gMixTable.SetSlot(0, new ItemStack(oakP, 1)); gMixTable.SetSlot(1, new ItemStack(mapleP, 1));
        gMixTable.SetSlot(2, new ItemStack(pineP, 1)); gMixTable.SetSlot(3, new ItemStack(mapleP, 1));
        Require(gMixTable.Preview.Item == Items.FromBlock(BlockType.CraftingTable), "Mixed planks failed to craft crafting table.");
        var gMixBowl = new CraftingGrid(3);
        gMixBowl.SetSlot(0, new ItemStack(oakP, 1)); gMixBowl.SetSlot(2, new ItemStack(mapleP, 1)); gMixBowl.SetSlot(4, new ItemStack(pineP, 1));
        Require(gMixBowl.Preview.Item == PotatoContent.Bowl && gMixBowl.Preview.Count == 3, "Mixed planks failed to craft bowls.");
        var gMixBoat = new CraftingGrid(3);
        gMixBoat.SetSlot(0, new ItemStack(oakP, 1)); gMixBoat.SetSlot(2, new ItemStack(mapleP, 1));
        gMixBoat.SetSlot(3, new ItemStack(pineP, 1)); gMixBoat.SetSlot(4, new ItemStack(oakP, 1)); gMixBoat.SetSlot(5, new ItemStack(mapleP, 1));
        Require(gMixBoat.Preview.Item == MDSM.Entities.BoatContent.WoodenBoat, "Mixed planks failed to craft wooden boat.");
        var gMixSmoker = new CraftingGrid(3);
        gMixSmoker.SetSlot(1, new ItemStack(WoodContent.Family(WoodSpecies.Oak).LogItem, 1));
        gMixSmoker.SetSlot(3, new ItemStack(WoodContent.Family(WoodSpecies.Maple).LogItem, 1));
        gMixSmoker.SetSlot(4, new ItemStack(Items.FromBlock(BlockType.Furnace), 1));
        gMixSmoker.SetSlot(5, new ItemStack(WoodContent.Family(WoodSpecies.Pine).LogItem, 1));
        gMixSmoker.SetSlot(7, new ItemStack(WoodContent.Family(WoodSpecies.Spruce).LogItem, 1));
        Require(gMixSmoker.Preview.Item == Items.FromBlock(BlockType.Smoker), "Mixed logs failed to craft smoker.");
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
        var firFam = WoodContent.Family(WoodSpecies.Fir);
        var sPalette = new PaletteChunk();
        sPalette[MDSM.Worlds.Streaming.Coordinates.Index(sx, 10, sz)] = BlockStates.Default(BlockType.Leaves);
        sPalette[MDSM.Worlds.Streaming.Coordinates.Index(sx + 1, 10, sz)] = BlockStates.Default(spruceFam.Leaves);
        sPalette[MDSM.Worlds.Streaming.Coordinates.Index(sx + 2, 10, sz)] = BlockStates.Default(larch.Leaves);
        sPalette[MDSM.Worlds.Streaming.Coordinates.Index(sx + 3, 10, sz)] = BlockStates.Default(firFam.Leaves);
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
        int firTile = firFam.LeavesTile;
        bool oakWhite = false, spruceSideFrost = false, spruceTopFrost = false, larchFrost = false, firFrost = false, larchBadMode = false;
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            var v = mesh.Vertices[i];
            if (v.TextureCoordinate.X >= 1f)
            {
                int rawMode = (int)MathF.Floor(v.TextureCoordinate.Y / 32f);
                int mode = rawMode & 3;
                float fracU = v.TextureCoordinate.X - MathF.Floor(v.TextureCoordinate.X);
                int t = TileOf(v);
                Require((rawMode & 4) != 0, $"Expected noPuddle bit set on leaf tile {t}.");
                if (t == oakTile && mode == 1) oakWhite = true;
                else if (t == spruceTile)
                {
                    if (mode == 2) spruceSideFrost = true;
                    else if (mode == 3) spruceTopFrost = true;
                    else larchBadMode = true;
                }
                else if (t == larchTile)
                {
                    Require(fracU >= 15f / 16f - 0.001f, $"Larch col-15 packed UV wrapped! fracU={fracU}");
                    if (mode is 2 or 3) larchFrost = true;
                    else larchBadMode = true;
                }
                else if (t == firTile)
                {
                    Require(fracU >= 15f / 16f - 0.001f, $"Fir col-15 packed UV wrapped! fracU={fracU}");
                    if (mode is 2 or 3) firFrost = true;
                    else larchBadMode = true;
                }
            }
        }
        Require(!oakWhite, "Oak leaves must stay natural green (not mode 1 snowy-white) in SnowyForest.");
        Require(spruceSideFrost && spruceTopFrost, "Expected Spruce needles to use hoarfrost modes 2 (side) and 3 (top) in SnowyForest.");
        Require(larchFrost && firFrost && !larchBadMode, "Expected Larch and Fir needles to use hoarfrost modes 2/3 in SnowyForest Summer without UV wrapping.");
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
            if (v.TextureCoordinate.X >= 1f)
            {
                int rawMode = (int)MathF.Floor(v.TextureCoordinate.Y / 32f);
                if ((rawMode & 3) == 1 && (rawMode & 4) != 0 && TileOf(v) == larchTile)
                {
                    larchAutumn = true;
                    break;
                }
            }
        }
        Require(larchAutumn, "Expected Larch needles to turn golden-yellow (mode 1 with light frost) in Autumn SnowyForest.");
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

    private static void VerifyDisplayNamesAndDirtGrassUnification()
    {
        // Display-name cleanups with frozen save keys preserved.
        Require(Blocks.Get(BlockType.WoodLog).Name == "OAK LOG", $"Expected OAK LOG, got {Blocks.Get(BlockType.WoodLog).Name}.");
        Require(Blocks.Get(BlockType.Leaves).Name == "OAK LEAVES", $"Expected OAK LEAVES, got {Blocks.Get(BlockType.Leaves).Name}.");
        Require(Blocks.Get(BlockType.Sapling).Name == "OAK SAPLING", $"Expected OAK SAPLING, got {Blocks.Get(BlockType.Sapling).Name}.");
        Require(Blocks.Get(BlockType.RedFlower).Name == "ROSE", $"Expected ROSE, got {Blocks.Get(BlockType.RedFlower).Name}.");
        Require(Blocks.Get(BlockType.YellowFlower).Name == "DANDELION", $"Expected DANDELION, got {Blocks.Get(BlockType.YellowFlower).Name}.");
        Require(BuiltInContent.BlockKey(BlockType.WoodLog).Value == "mdsm:wood_log", "WoodLog save key changed.");
        Require(BuiltInContent.BlockKey(BlockType.Leaves).Value == "mdsm:leaves", "Leaves save key changed.");
        Require(BuiltInContent.BlockKey(BlockType.Sapling).Value == "mdsm:sapling", "Sapling save key changed.");
        Require(BuiltInContent.BlockKey(BlockType.RedFlower).Value == "mdsm:red_flower", "RedFlower save key changed.");
        Require(BuiltInContent.BlockKey(BlockType.YellowFlower).Value == "mdsm:yellow_flower", "YellowFlower save key changed.");
        Require(BuiltInContent.BlockKey(BlockType.Grass).Value == "mdsm:grass", "Grass legacy save key changed.");
        Require(BuiltInContent.BlockKey(BlockType.Dirt).Value == "mdsm:dirt", "Dirt save key changed.");

        // Unified mdsm:dirt[grass=true/false] state migration and validation.
        var defaultMeta = new StructureState(default, 0, false, new(0, -1, 0));
        var grassState = BuiltInContent.Migrate(BlockType.Grass, defaultMeta);
        var dirtState = BuiltInContent.Migrate(BlockType.Dirt, defaultMeta);
        Require(grassState.Block.Value == "mdsm:dirt" && grassState.Properties["grass"] == "true", "Grass did not migrate to mdsm:dirt[grass=true].");
        Require(dirtState.Block.Value == "mdsm:dirt" && dirtState.Properties["grass"] == "false", "Dirt did not migrate to mdsm:dirt[grass=false].");
        Require(BlockStates.Intern(new(new("mdsm:grass"), Array.Empty<KeyValuePair<string, string>>())) == BlockStates.Default(BlockType.Grass),
            "Legacy mdsm:grass did not intern to Grass handle.");
        Require(BlockStates.Intern(new(new("mdsm:dirt"), Array.Empty<KeyValuePair<string, string>>())) == BlockStates.Default(BlockType.Dirt),
            "Bare mdsm:dirt did not intern to Dirt handle.");
        Require(BlockStates.Get(BlockStates.Default(BlockType.Grass)).State.Equals(grassState), "Grass default handle lost unified state.");
        Require(BlockStates.Get(BlockStates.Default(BlockType.Dirt)).State.Equals(dirtState), "Dirt default handle lost unified state.");
        bool invalidThrew = false;
        try { BlockStates.Intern(new(new("mdsm:dirt"), new[] { new KeyValuePair<string, string>("grass", "maybe") })); }
        catch (ArgumentException) { invalidThrew = true; }
        Require(invalidThrew, "Invalid grass property value was accepted.");

        // Strict TallGrass foliage isolation.
        var tallState = BuiltInContent.Migrate(BlockType.TallGrass, defaultMeta);
        Require(tallState.Block.Value == "mdsm:tall_grass" && !tallState.Properties.ContainsKey("grass"),
            "TallGrass must stay completely isolated from mdsm:dirt.");
        Require(BuiltInContent.BlockKey(BlockType.DoubleTallGrassLower).Value != "mdsm:dirt"
            && BuiltInContent.BlockKey(BlockType.DoubleTallGrassUpper).Value != "mdsm:dirt",
            "DoubleTallGrass must stay completely isolated from mdsm:dirt.");

        // Mining drop Dirt + Creative pick-block Grass.
        Require(MiningRules.Drop(BlockType.Grass, default, new Random(1)) == Items.FromBlock(BlockType.Dirt),
            "Mining Grass must drop Dirt.");
        var pickWorld = PigChecks.Flat();
        pickWorld.SetBlock(10, 1, 10, BlockType.Grass);
        var inv = new Inventory();
        Require(ExplorationTools.Pick(pickWorld, inv, true, new BlockHit(new(10, 1, 10), new(0, 1, 0), 2))
            && inv.Selected.Item == Items.FromBlock(BlockType.Grass), "Creative pick-block on Grass did not select Grass.");

        // GrassSimulation: covered revert, snow persistence, lit spread, dark non-spread.
        var simWorld = new World(42, WorldSize.Small, false);
        for (int z = 8; z <= 16; z++)
        for (int x = 8; x <= 16; x++)
            simWorld.SetBlock(x, 1, z, BlockType.Dirt);
        simWorld.Time.Restore(200);
        // 1) Covered grass reverts to Dirt.
        simWorld.SetBlock(10, 1, 10, BlockType.Grass);
        simWorld.SetBlock(10, 2, 10, BlockType.Stone);
        Require(simWorld.Grass.TickCell(new(10, 1, 10)) && simWorld.GetBlock(10, 1, 10) == BlockType.Dirt,
            "Covered Grass did not revert to Dirt.");
        // 2) Snow layer does NOT revert Grass.
        simWorld.SetBlock(11, 1, 11, BlockType.Grass);
        simWorld.SetBlock(11, 2, 11, BlockType.Snow);
        simWorld.Grass.TickCell(new(11, 1, 11));
        Require(simWorld.GetBlock(11, 1, 11) == BlockType.Grass, "Snow-layered Grass must not revert to Dirt.");
        // 3) Lit Grass spreads to adjacent open Dirt.
        var spreadCenter = new Point3(13, 1, 13);
        simWorld.SetBlock(spreadCenter.X, spreadCenter.Y, spreadCenter.Z, BlockType.Grass);
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
            if (dx != 0 || dz != 0) simWorld.SetBlock(spreadCenter.X + dx, spreadCenter.Y, spreadCenter.Z + dz, BlockType.Dirt);
        simWorld.Lighting.FlushChanges();
        bool spread = false;
        for (int i = 0; i < 16 && !spread; i++) spread = simWorld.Grass.TickCell(spreadCenter);
        Require(spread, "Lit Grass did not spread to any adjacent open Dirt block.");
        // 4) Unlit Grass inside a sealed dark chamber does not spread.
        var darkWorld = new World(43, WorldSize.Small, false);
        for (int z = 9; z <= 15; z++)
        for (int x = 9; x <= 15; x++)
        {
            darkWorld.SetBlock(x, 0, z, BlockType.Stone);
            darkWorld.SetBlock(x, 1, z, BlockType.Dirt);
            darkWorld.SetBlock(x, 4, z, BlockType.Stone);
            if (x is 9 or 15 || z is 9 or 15)
            {
                darkWorld.SetBlock(x, 2, z, BlockType.Stone);
                darkWorld.SetBlock(x, 3, z, BlockType.Stone);
            }
        }
        darkWorld.Time.Restore(200);
        darkWorld.SetBlock(12, 1, 12, BlockType.Grass);
        darkWorld.Lighting.FlushChanges();
        Require(darkWorld.Lighting.Effective(new Point3(12, 2, 12)) < 9, "Sealed dark chamber was unexpectedly bright.");
        for (int i = 0; i < 16; i++)
            Require(!darkWorld.Grass.TickCell(new(12, 1, 12)), "Dark Grass unexpectedly spread.");
    }

    private static void VerifySidewaysLogsAllNineSpecies()
    {
        var away = new Player(new(90, 20, 90)).Bounds;
        foreach (WoodFamily fam in WoodContent.Families)
        {
            var world = PigChecks.Flat();
            var py = new Point3(16, 1, 16);
            var px = new Point3(18, 1, 16);
            var pz = new Point3(20, 1, 16);
            Require(world.TryPlace(py, fam.Log, away, new(0, -1, 0)), $"{fam.DisplayName} upright log placement failed.");
            Require(world.TryPlace(px, fam.Log, away, new(-1, 0, 0)), $"{fam.DisplayName} X-axis log placement failed.");
            Require(world.TryPlace(pz, fam.Log, away, new(0, 0, -1)), $"{fam.DisplayName} Z-axis log placement failed.");
            Require(world.Structure(py).Facing == 0 && world.Structure(px).Facing == 1 && world.Structure(pz).Facing == 2,
                $"{fam.DisplayName} log facing metadata mismatch.");

            // Registered state round-trip for axis="y", "x", "z".
            for (byte f = 0; f <= 2; f++)
            {
                var migrated = BuiltInContent.Migrate(fam.Log, new(default, f, false, new(0, -1, 0)));
                string expectedAxis = f switch { 0 => "y", 1 => "x", _ => "z" };
                Require(migrated.Properties["axis"] == expectedAxis, $"{fam.DisplayName} axis migration mismatch for facing {f}.");
                int handle = BlockStates.Intern(migrated);
                Require(BlockStates.Get(handle).Facing == f && BlockStates.Get(handle).Type == fam.Log,
                    $"{fam.DisplayName} axis round-trip failed for {expectedAxis}.");
            }

            // Tree worldgen still produces upright logs (facing 0).
            var treeWorld = PigChecks.Flat();
            var root = new Point3(28, 0, 28);
            treeWorld.SetBlock(root.X, root.Y, root.Z, BlockType.Grass);
            if (fam.Species != WoodSpecies.Cherry)
            {
                Require(TreeGenerator.TryPlace(fam.Species, root, 0x2233445566778899UL, treeWorld.GetBlock, (x, y, z, b) => treeWorld.SetBlock(x, y, z, b)),
                    $"{fam.DisplayName} tree gen failed.");
                Require(treeWorld.GetBlock(root.X, root.Y + 1, root.Z) == fam.Log && treeWorld.Structure(new(root.X, root.Y + 1, root.Z)).Facing == 0,
                    $"{fam.DisplayName} generated non-upright trunk log.");
            }
            // Verify mesh UV rotation differs between upright Y and sideways X/Z logs.
            var singleY = new ChunkMeshBuilder();
            var singleX = new ChunkMeshBuilder();
            var singleZ = new ChunkMeshBuilder();
            singleY.BuildBlock(world, py);
            singleX.BuildBlock(world, px);
            singleZ.BuildBlock(world, pz);
            bool xDiff = false, zDiff = false;
            for (int i = 0; i < Math.Min(singleY.VertexCount, singleX.VertexCount); i++)
                if (singleY.Vertices[i].TextureCoordinate != singleX.Vertices[i].TextureCoordinate) { xDiff = true; break; }
            for (int i = 0; i < Math.Min(singleY.VertexCount, singleZ.VertexCount); i++)
                if (singleY.Vertices[i].TextureCoordinate != singleZ.Vertices[i].TextureCoordinate) { zDiff = true; break; }
            Require(xDiff && zDiff, $"{fam.DisplayName} sideways logs did not rotate UVs.");
        }
    }
}
