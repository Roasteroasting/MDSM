using System;
using System.Collections.Generic;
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
}
