using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using MDSM.ContentModel;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Rendering;
using MDSM.Worlds;
using MDSM.Worlds.Generation;
using MDSM.Worlds.Streaming;
using Microsoft.Xna.Framework;

namespace MDSM.Testing;

internal static class GeologicalRockChecks
{
    private static void Require(bool ok, string msg)
    {
        if (!ok) throw new InvalidOperationException(msg);
    }

    internal static int Run()
    {
        try
        {
            Fast();
            Console.WriteLine("PASS: Geological rock families, drops, AnyStone crafting tag, strata worldgen, contiguity, lava-basalt shells, plutons and ore host integration.");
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
        DropsCraftingAndDoubleSlabs();
        DistributionAndContiguity();
        AlpineHighlandsGeology();
        OreHostTextureVariants();
        OresAndDeterminism();
    }

    private static void DropsCraftingAndDoubleSlabs()
    {
        var rawRocks = new[] { RockContent.Limestone, RockContent.Slate, RockContent.Granite, RockContent.Basalt, RockContent.Marble };
        var stoneTagRocks = new[] { BlockType.Cobblestone, BlockType.Stone, RockContent.Limestone, RockContent.Slate, RockContent.Granite, RockContent.Basalt, RockContent.Marble };
        var pickaxe = new ItemStack(Items.Tool(ToolTier.Wood, ToolKind.Pickaxe), 1);
        var rng = new Random(12345);
        Span<ItemId> dropBuf = stackalloc ItemId[4];

        // 1. All 5 raw rocks drop themselves when mined with a wooden pickaxe.
        foreach (var raw in rawRocks)
        {
            Require(RockContent.IsNaturalHostRock(raw), $"{raw} should be a natural host rock.");
            Require(MiningRules.Harvests(raw, pickaxe), $"{raw} should be harvestable with a wooden pickaxe.");
            int n = MiningRules.Drops(raw, pickaxe, rng, dropBuf);
            Require(n == 1 && dropBuf[0] == Items.FromBlock(raw), $"{raw} must drop itself (got count={n}).");
        }

        // 2. Shared stone tag works for Furnace, Blast Furnace, Stone Pickaxe, Stone Sword, Stone Helmet (including mixed!).
        foreach (var r in stoneTagRocks)
        {
            var ri = Items.FromBlock(r);

            var furn = new CraftingGrid(3);
            foreach (int slot in new[] { 0, 1, 2, 3, 5, 6, 7, 8 })
                furn.SetSlot(slot, new ItemStack(ri, 1));
            Require(furn.Preview.Item == Items.FromBlock(BlockType.Furnace) && furn.Preview.Count == 1,
                $"Furnace recipe failed with {r}.");

            var pick = new CraftingGrid(3);
            pick.SetSlot(0, new ItemStack(ri, 1));
            pick.SetSlot(1, new ItemStack(ri, 1));
            pick.SetSlot(2, new ItemStack(ri, 1));
            pick.SetSlot(4, new ItemStack(Items.Stick, 1));
            pick.SetSlot(7, new ItemStack(Items.Stick, 1));
            Require(pick.Preview.Item == Items.Tool(ToolTier.Stone, ToolKind.Pickaxe) && pick.Preview.Count == 1,
                $"Stone Pickaxe recipe failed with {r}.");

            var sword = new CraftingGrid(3);
            sword.SetSlot(1, new ItemStack(ri, 1));
            sword.SetSlot(4, new ItemStack(ri, 1));
            sword.SetSlot(7, new ItemStack(Items.Stick, 1));
            Require(sword.Preview.Item == Items.Tool(ToolTier.Stone, ToolKind.Sword) && sword.Preview.Count == 1,
                $"Stone Sword recipe failed with {r}.");

            var helm = new CraftingGrid(3);
            foreach (int slot in new[] { 0, 1, 2, 3, 5 })
                helm.SetSlot(slot, new ItemStack(ri, 1));
            Require(helm.Preview.Item == Items.Armor(ArmorMaterial.Stone, ArmorSlot.Helmet) && helm.Preview.Count == 1,
                $"Stone Helmet recipe failed with {r}.");

            var blast = new CraftingGrid(3);
            blast.SetSlot(0, new ItemStack(Items.IronIngot, 1));
            blast.SetSlot(1, new ItemStack(Items.IronIngot, 1));
            blast.SetSlot(2, new ItemStack(Items.IronIngot, 1));
            blast.SetSlot(3, new ItemStack(Items.IronIngot, 1));
            blast.SetSlot(4, new ItemStack(Items.FromBlock(BlockType.Furnace), 1));
            blast.SetSlot(5, new ItemStack(Items.IronIngot, 1));
            blast.SetSlot(6, new ItemStack(ri, 1));
            blast.SetSlot(7, new ItemStack(ri, 1));
            blast.SetSlot(8, new ItemStack(ri, 1));
            Require(blast.Preview.Item == Items.FromBlock(BlockType.BlastFurnace) && blast.Preview.Count == 1,
                $"Blast Furnace recipe failed with {r}.");
        }

        // Mixed rock types in a single Furnace recipe.
        var mixed = new CraftingGrid(3);
        int[] ring = { 0, 1, 2, 3, 5, 6, 7, 8 };
        for (int i = 0; i < ring.Length; i++)
            mixed.SetSlot(ring[i], new ItemStack(Items.FromBlock(stoneTagRocks[i % stoneTagRocks.Length]), 1));
        Require(mixed.Preview.Item == Items.FromBlock(BlockType.Furnace), "Mixed AnyStone Furnace recipe failed.");

        // 3. Decorative recipes: 2x2 raw -> 4 crafted, 3x1 crafted -> 6 slab, both L-mirrors crafted -> 4 stairs; NO raw slabs/stairs.
        var away = new BoundingBox(new Vector3(100, 100, 100), new Vector3(101, 101, 101));
        var world = new World(1, WorldSize.Small, false);
        foreach (var f in RockContent.Families)
        {
            var rawI = Items.FromBlock(f.Raw);
            var craftedI = Items.FromBlock(f.Crafted);
            var slabI = Items.FromBlock(f.Slab);
            var stairsI = Items.FromBlock(f.Stairs);

            var g2 = new CraftingGrid(2);
            for (int i = 0; i < 4; i++) g2.SetSlot(i, new ItemStack(rawI, 1));
            Require(g2.Preview == new ItemStack(craftedI, 4), $"2x2 crafted recipe failed for {f.Raw}.");

            var gSlab = new CraftingGrid(3);
            gSlab.SetSlot(0, new ItemStack(craftedI, 1));
            gSlab.SetSlot(1, new ItemStack(craftedI, 1));
            gSlab.SetSlot(2, new ItemStack(craftedI, 1));
            Require(gSlab.Preview == new ItemStack(slabI, 6), $"Slab recipe failed for {f.Crafted}.");

            var gRawSlab = new CraftingGrid(3);
            gRawSlab.SetSlot(0, new ItemStack(rawI, 1));
            gRawSlab.SetSlot(1, new ItemStack(rawI, 1));
            gRawSlab.SetSlot(2, new ItemStack(rawI, 1));
            Require(gRawSlab.Preview.IsEmpty, $"Raw rock {f.Raw} must NOT craft into a slab.");

            var gStairsL = new CraftingGrid(2);
            gStairsL.SetSlot(0, new ItemStack(craftedI, 1));
            gStairsL.SetSlot(2, new ItemStack(craftedI, 1));
            gStairsL.SetSlot(3, new ItemStack(craftedI, 1));
            Require(gStairsL.Preview == new ItemStack(stairsI, 4), $"Stairs L-left recipe failed for {f.Crafted}.");

            var gStairsR = new CraftingGrid(2);
            gStairsR.SetSlot(1, new ItemStack(craftedI, 1));
            gStairsR.SetSlot(2, new ItemStack(craftedI, 1));
            gStairsR.SetSlot(3, new ItemStack(craftedI, 1));
            Require(gStairsR.Preview == new ItemStack(stairsI, 4), $"Stairs L-right recipe failed for {f.Crafted}.");

            // Double slab joining, drops, and pick-block.
            var p = new Point3(16, 10, 16);
            world.SetBlock(p.X, p.Y, p.Z, BlockType.Air);
            world.SetBlock(p.X, p.Y - 1, p.Z, BlockType.Stone);
            Require(world.PlaceBuilding(p, f.Slab, 0, false, away, new Point3(0, -1, 0)), $"Failed to place bottom {f.Slab}.");
            Require(world.PlaceBuilding(p, f.Slab, 0, true, away, new Point3(0, -1, 0)), $"Failed to join double {f.Slab}.");
            Require(world.GetBlock(p.X, p.Y, p.Z) == f.DoubleSlab, $"Expected {f.DoubleSlab} after joining.");
            int dn = MiningRules.Drops(f.DoubleSlab, pickaxe, rng, dropBuf);
            Require(dn == 2 && dropBuf[0] == slabI && dropBuf[1] == slabI, $"Double slab {f.DoubleSlab} must drop 2x {f.Slab}.");

            var inv = new Inventory();
            var hit = new BlockHit(p, new Point3(0, 1, 0), 2f, world.Center(p));
            Require(ExplorationTools.Pick(world, inv, true, hit) && inv[inv.SelectedSlot].Item == slabI,
                $"Pick-block on {f.DoubleSlab} must return {f.Slab}.");
        }
    }

    private static void DistributionAndContiguity()
    {
        const int seed = 173;
        var counts = new Dictionary<BlockType, long>();
        void Inc(BlockType b) => counts[b] = counts.GetValueOrDefault(b) + 1;

        var emptyLenses = ReadOnlySpan<GeologicalRockResolver.MarbleLens>.Empty;
        long abyssTotal = 0, abyssBasalt = 0;
        long midTotal = 0, midSlate = 0;
        int shallowLimestone = 0;
        int exposedCliffLimestone = 0;
        int granitePlutonCores = 0;

        // 1. Broad multi-province column sample across 4000x4000 blocks (uniform depth grid -944..-48 step 64).
        int[] sampleYs = { -944, -880, -816, -752, -688, -624, -560, -496, -432, -368, -304, -240, -176, -112, -48, 16, 48, 72 };
        Span<GeologicalRockResolver.MarbleLens> lensBuf = stackalloc GeologicalRockResolver.MarbleLens[24];
        for (long wz = -2000; wz <= 2000; wz += 64)
        for (long wx = -2000; wx <= 2000; wx += 64)
        {
            var col = GeologicalRockResolver.ComputeColumn(seed, wx, wz);
            if (col.HasPluton && col.PlutonRadialU < 0.25f)
            {
                var core = GeologicalRockResolver.ResolveVoxel(seed, in col, wx, (int)Math.Floor(col.PlutonDomeCapY - 20), wz, GeologicalRockResolver.NoLava, emptyLenses);
                if (core == RockContent.Granite) granitePlutonCores++;
            }
            foreach (int wy in sampleYs)
            {
                int lc = wy is <= -40 and >= -470
                    ? GeologicalRockResolver.CollectMarbleLenses(seed, wx, wy, wz, wx, wy, wz, lensBuf)
                    : 0;
                var rock = GeologicalRockResolver.ResolveVoxel(seed, in col, wx, wy, wz, GeologicalRockResolver.NoLava, lensBuf[..lc]);
                if (wy < 0) Inc(rock);
                if (wy <= -820) { abyssTotal++; if (rock == RockContent.Basalt) abyssBasalt++; }
                if (wy is >= -650 and <= -360) { midTotal++; if (rock == RockContent.Slate) midSlate++; }
                if (wy is -112 or -48 && rock == RockContent.Limestone) shallowLimestone++;
                if (wy == 72 && rock == RockContent.Limestone) exposedCliffLimestone++;
            }
        }

        // 2. Real generated deep cubic sections across multiple provinces & depths for contiguity, lava-basalt shells, and ores.
        long secHostTotal = 0;
        long secSingletons = 0;
        long lavaNeighborsChecked = 0;
        long lavaBasaltNeighbors = 0;
        var deepCounts = new Dictionary<BlockType, long>();
        var oresByHost = new Dictionary<BlockType, int>();
        var testCoords = new List<(long sx, int sy, long sz)>();

        // Sample 4x4 clusters spread across provinces (0, 64, 128 chunks away -> 0, 1024, 2048 blocks).
        long[] origins = { 0, 64, 128 };
        int[] sectionYs = { -58, -52, -32, -20, -12, -5, -1 }; // -928..-16
        foreach (long ox in origins)
        foreach (int sy in sectionYs)
        {
            for (long dz = 0; dz < 2; dz++)
            for (long dx = 0; dx < 2; dx++)
            {
                var coord = new SectionCoord(ox + dx, sy, ox + dz);
                var snap = DeepUndergroundGenerator.GenerateSection(seed, coord, 6);
                var st = snap.Storage;
                for (int ly = 0; ly < 16; ly++)
                for (int lz = 0; lz < 16; lz++)
                for (int lx = 0; lx < 16; lx++)
                {
                    int idx = SectionCoord.LocalIndex(lx, ly, lz);
                    BlockType b = st.TypeAt(idx);
                    if (RockContent.IsNaturalHostRock(b))
                    {
                        deepCounts[b] = deepCounts.GetValueOrDefault(b) + 1;
                        secHostTotal++;
                        if (lx > 0 && lx < 15 && ly > 0 && ly < 15 && lz > 0 && lz < 15)
                        {
                            bool match = st.TypeAt(SectionCoord.LocalIndex(lx + 1, ly, lz)) == b
                                || st.TypeAt(SectionCoord.LocalIndex(lx - 1, ly, lz)) == b
                                || st.TypeAt(SectionCoord.LocalIndex(lx, ly + 1, lz)) == b
                                || st.TypeAt(SectionCoord.LocalIndex(lx, ly - 1, lz)) == b
                                || st.TypeAt(SectionCoord.LocalIndex(lx, ly, lz + 1)) == b
                                || st.TypeAt(SectionCoord.LocalIndex(lx, ly, lz - 1)) == b;
                            if (!match) secSingletons++;
                        }
                    }
                    else if (b == BlockType.LavaSource)
                    {
                        // Verify neighboring host rock around lava is Basalt!
                        foreach (var d in new[] { (1, 0, 0), (-1, 0, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) })
                        {
                            int nx = lx + d.Item1, ny = ly + d.Item2, nz = lz + d.Item3;
                            if ((uint)nx >= 16 || (uint)ny >= 16 || (uint)nz >= 16) continue;
                            BlockType nb = st.TypeAt(SectionCoord.LocalIndex(nx, ny, nz));
                            if (!RockContent.IsNaturalHostRock(nb)) continue;
                            lavaNeighborsChecked++;
                            if (nb == RockContent.Basalt) lavaBasaltNeighbors++;
                        }
                    }
                    else if (b is BlockType.CoalOre or BlockType.CopperOre or BlockType.IronOre or BlockType.DiamondOre)
                    {
                        foreach (var d in new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) })
                        {
                            int nx = lx + d.Item1, ny = ly + d.Item2, nz = lz + d.Item3;
                            if ((uint)nx >= 16 || (uint)ny >= 16 || (uint)nz >= 16) continue;
                            BlockType nb = st.TypeAt(SectionCoord.LocalIndex(nx, ny, nz));
                            if (RockContent.IsNaturalHostRock(nb))
                                oresByHost[nb] = oresByHost.GetValueOrDefault(nb) + 1;
                        }
                    }
                }
            }
        }

        double totalUnderground = counts.Values.Sum();
        double marblePct = counts.GetValueOrDefault(RockContent.Marble) * 100.0 / Math.Max(1, totalUnderground);
        double deepMarblePct = deepCounts.GetValueOrDefault(RockContent.Marble) * 100.0 / Math.Max(1, secHostTotal);
        double abyssBasaltPct = abyssBasalt * 100.0 / Math.Max(1, abyssTotal);
        double midSlatePct = midSlate * 100.0 / Math.Max(1, midTotal);
        double singletonPct = secSingletons * 100.0 / Math.Max(1, secHostTotal);

        Console.WriteLine($"GEOLOGY PROVINCE SAMPLE (underground): " +
            $"Stone={counts.GetValueOrDefault(BlockType.Stone)} " +
            $"Lime={counts.GetValueOrDefault(RockContent.Limestone)} " +
            $"Slate={counts.GetValueOrDefault(RockContent.Slate)} " +
            $"Granite={counts.GetValueOrDefault(RockContent.Granite)} " +
            $"Basalt={counts.GetValueOrDefault(RockContent.Basalt)} " +
            $"Marble={counts.GetValueOrDefault(RockContent.Marble)} ({marblePct:F2}%)");
        Console.WriteLine($"GEOLOGY DEEP SECTIONS: " +
            $"Stone={deepCounts.GetValueOrDefault(BlockType.Stone)} " +
            $"Lime={deepCounts.GetValueOrDefault(RockContent.Limestone)} " +
            $"Slate={deepCounts.GetValueOrDefault(RockContent.Slate)} " +
            $"Granite={deepCounts.GetValueOrDefault(RockContent.Granite)} " +
            $"Basalt={deepCounts.GetValueOrDefault(RockContent.Basalt)} " +
            $"Marble={deepCounts.GetValueOrDefault(RockContent.Marble)} ({deepMarblePct:F2}%) " +
            $"singleton={singletonPct:F3}% lavaBasalt={lavaBasaltNeighbors}/{lavaNeighborsChecked}");
        Console.WriteLine($"GEOLOGY METRICS: abyssBasalt={abyssBasaltPct:F1}% midSlate={midSlatePct:F1}% shallowLime={shallowLimestone} cliffLime={exposedCliffLimestone} graniteCores={granitePlutonCores}");
        Console.WriteLine($"GEOLOGY ORES BY HOST: " + string.Join(", ", oresByHost.Select(kv => $"{kv.Key}={kv.Value}")));

        foreach (var rock in new[] { BlockType.Stone, RockContent.Limestone, RockContent.Slate, RockContent.Granite, RockContent.Basalt, RockContent.Marble })
            Require(counts.GetValueOrDefault(rock) > 0, $"Rock {rock} never generated in multi-province sample.");

        double granitePct = counts.GetValueOrDefault(RockContent.Granite) * 100.0 / Math.Max(1, totalUnderground);
        Require(marblePct >= 0.8 && marblePct <= 4.5, $"Marble underground proportion out of rare target (got {marblePct:F2}%, expected 0.8%..4.5%).");
        Require(granitePct >= 1.5, $"Granite underground proportion too sparse (got {granitePct:F2}%, expected >= 1.5%).");
        Require(deepMarblePct < 5.0, $"Marble in deep sections exceeded 5% (got {deepMarblePct:F2}%).");
        Require(abyssBasaltPct > 85.0, $"Abyssal depths (y <= -820) must be dominated by Basalt (got {abyssBasaltPct:F1}%).");
        Require(midSlatePct > 45.0, $"Mid-deep depths (-650..-360) should be strongly Slate-bearing (got {midSlatePct:F1}%).");
        Require(shallowLimestone > 0 && exposedCliffLimestone > 0, "Limestone must appear shallow and on exposed y >= 0 cliffs.");
        Require(granitePlutonCores > 0, "Expected contiguous Granite pluton cores in multi-province sample.");
        Require(singletonPct < 1.0, $"Isolated single-block rock rate too high ({singletonPct:F3}% >= 1.0%); indicates salt-and-pepper dithering.");
        if (lavaNeighborsChecked > 0)
            Require(lavaBasaltNeighbors == lavaNeighborsChecked, $"Lava-contact host rock must be Basalt ({lavaBasaltNeighbors}/{lavaNeighborsChecked}).");

        // Verify a Granite pluton core is truly contiguous (solid Granite, not Swiss cheese).
        bool foundSolidPluton = false;
        for (long wz = -2000; wz <= 2000 && !foundSolidPluton; wz += 64)
        for (long wx = -2000; wx <= 2000 && !foundSolidPluton; wx += 64)
        {
            var col = GeologicalRockResolver.ComputeColumn(seed, wx, wz);
            if (!col.HasPluton || col.PlutonRadialU > 0.25f) continue;
            int cy = (int)Math.Floor(col.PlutonDomeCapY - 24);
            int solidCount = 0;
            for (int dy = -2; dy <= 2; dy++)
            for (int dz = -2; dz <= 2; dz++)
            for (int dx = -2; dx <= 2; dx++)
            {
                var c2 = GeologicalRockResolver.ComputeColumn(seed, wx + dx, wz + dz);
                if (GeologicalRockResolver.ResolveVoxel(seed, in c2, wx + dx, cy + dy, wz + dz, GeologicalRockResolver.NoLava, emptyLenses) == RockContent.Granite)
                    solidCount++;
            }
            if (solidCount == 125) foundSolidPluton = true;
        }
        Require(foundSolidPluton, "Expected at least one solid 5x5x5 Granite pluton core.");

        // Verify exposed Limestone cliffs appear in generated surface chunks (y >= 0).
        var gen = new BetaDensityGenerator(seed, 6);
        bool foundSurfaceLimestone = false;
        for (long wz = -2000; wz <= 2000 && !foundSurfaceLimestone; wz += 128)
        for (long wx = -2000; wx <= 2000 && !foundSurfaceLimestone; wx += 128)
        {
            var col = GeologicalRockResolver.ComputeColumn(seed, wx, wz);
            if (col.SedimentaryWeight < 0.9f || gen.SurfaceClimate.At(wx, wz) == Biome.AlpineHighlands) continue;
            var chunk = gen.GenerateComplete(ChunkAddress.At(wx, wz));
            for (int i = 0; i < 32768; i++)
            {
                if (chunk.BlockAt(i) == RockContent.Limestone) { foundSurfaceLimestone = true; break; }
            }
        }
        Require(foundSurfaceLimestone, "Expected Sedimentary Basin surface chunk to contain Limestone.");
    }

    private static void AlpineHighlandsGeology()
    {
        const int seed = 173;
        var gen = new BetaDensityGenerator(seed, 6);
        var climate = gen.SurfaceClimate;
        var alpineChunks = new List<ChunkAddress>();
        var seen = new HashSet<ChunkAddress>();

        for (long wz = -4096; wz <= 4096 && alpineChunks.Count < 16; wz += 64)
        for (long wx = -4096; wx <= 4096 && alpineChunks.Count < 16; wx += 64)
        {
            if (climate.At(wx, wz) != Biome.AlpineHighlands) continue;
            var addr = ChunkAddress.At(wx, wz);
            if (seen.Add(addr)) alpineChunks.Add(addr);
        }
        Require(alpineChunks.Count >= 12, $"Expected at least 12 distinct AlpineHighlands chunks, found {alpineChunks.Count}.");

        long limestoneCount = 0;
        long totalAll = 0;
        long totalHigh = 0;
        long highHostChecked = 0;
        long highSingletons = 0;
        var allCounts = new Dictionary<BlockType, long>();
        var highCounts = new Dictionary<BlockType, long>();

        foreach (var addr in alpineChunks)
        {
            var chunk = gen.GenerateComplete(addr);
            bool[] isAlpine = new bool[256];
            for (int lz = 0; lz < 16; lz++)
            for (int lx = 0; lx < 16; lx++)
                isAlpine[lz * 16 + lx] = climate.At(addr.BlockX + lx, addr.BlockZ + lz) == Biome.AlpineHighlands;

            for (int lz = 0; lz < 16; lz++)
            for (int lx = 0; lx < 16; lx++)
            {
                if (!isAlpine[lz * 16 + lx]) continue;
                for (int y = 0; y < 128; y++)
                {
                    BlockType b = chunk.BlockAt(Coordinates.Index(lx, y, lz));
                    if (b == RockContent.Limestone) limestoneCount++;
                    if (!RockContent.IsNaturalHostRock(b)) continue;
                    totalAll++;
                    allCounts[b] = allCounts.GetValueOrDefault(b) + 1;
                    if (y >= 64)
                    {
                        totalHigh++;
                        highCounts[b] = highCounts.GetValueOrDefault(b) + 1;
                        if (lx > 0 && lx < 15 && lz > 0 && lz < 15 && y > 64 && y < 127)
                        {
                            highHostChecked++;
                            bool match = chunk.BlockAt(Coordinates.Index(lx + 1, y, lz)) == b
                                || chunk.BlockAt(Coordinates.Index(lx - 1, y, lz)) == b
                                || chunk.BlockAt(Coordinates.Index(lx, y + 1, lz)) == b
                                || chunk.BlockAt(Coordinates.Index(lx, y - 1, lz)) == b
                                || chunk.BlockAt(Coordinates.Index(lx, y, lz + 1)) == b
                                || chunk.BlockAt(Coordinates.Index(lx, y, lz - 1)) == b;
                            if (!match) highSingletons++;
                        }
                    }
                }
            }
        }

        double singletonPct = highSingletons * 100.0 / Math.Max(1, highHostChecked);
        Console.WriteLine($"ALPINE GEOLOGY ({alpineChunks.Count} chunks): Limestone={limestoneCount} " +
            $"All(Stone={allCounts.GetValueOrDefault(BlockType.Stone)}, Slate={allCounts.GetValueOrDefault(RockContent.Slate)}, Granite={allCounts.GetValueOrDefault(RockContent.Granite)}, Basalt={allCounts.GetValueOrDefault(RockContent.Basalt)}) " +
            $"HighY>=64(Stone={highCounts.GetValueOrDefault(BlockType.Stone)}, Slate={highCounts.GetValueOrDefault(RockContent.Slate)}, Granite={highCounts.GetValueOrDefault(RockContent.Granite)}, Basalt={highCounts.GetValueOrDefault(RockContent.Basalt)}) " +
            $"singleton={singletonPct:F3}%");

        Require(limestoneCount == 0, $"AlpineHighlands must contain 0 Limestone (found {limestoneCount}).");
        Require(totalAll > 0 && totalHigh > 0, "Expected AlpineHighlands host rock both overall and at y >= 64.");
        foreach (var rock in new[] { RockContent.Slate, RockContent.Granite, RockContent.Basalt, BlockType.Stone })
        {
            long ac = allCounts.GetValueOrDefault(rock);
            long hc = highCounts.GetValueOrDefault(rock);
            Require(ac > 0 && hc > 0, $"AlpineHighlands missing {rock} (all={ac}, highY>=64={hc}).");
            double shareAll = ac * 100.0 / totalAll;
            double shareHigh = hc * 100.0 / totalHigh;
            Require(shareAll <= 75.0, $"AlpineHighlands rock {rock} dominates too much overall ({shareAll:F1}% > 75%).");
            Require(shareHigh <= 75.0, $"AlpineHighlands rock {rock} dominates too much at y >= 64 ({shareHigh:F1}% > 75%).");
        }
        Require(singletonPct < 1.0, $"AlpineHighlands singleton rate too high ({singletonPct:F3}% >= 1.0%).");
    }

    private static void OreHostTextureVariants()
    {
        // 1. Verify all 20 registered ore-host variant aliases, tiles, and pages.
        (BlockType Ore, BlockType Host, int Tile, int Page, string Key)[] expected =
        {
            (BlockType.IronOre, RockContent.Limestone, 252, 0, "mdsm:block/limestone_iron_ore/side"),
            (BlockType.IronOre, RockContent.Slate,     253, 0, "mdsm:block/slate_iron_ore/side"),
            (BlockType.IronOre, RockContent.Granite,   254, 0, "mdsm:block/granite_iron_ore/side"),
            (BlockType.IronOre, RockContent.Basalt,    255, 0, "mdsm:block/basalt_iron_ore/side"),
            (BlockType.IronOre, RockContent.Marble,    256, 1, "mdsm:block/marble_iron_ore/side"),

            (BlockType.CoalOre, RockContent.Limestone, 257, 1, "mdsm:block/limestone_coal_ore/side"),
            (BlockType.CoalOre, RockContent.Slate,     258, 1, "mdsm:block/slate_coal_ore/side"),
            (BlockType.CoalOre, RockContent.Granite,   259, 1, "mdsm:block/granite_coal_ore/side"),
            (BlockType.CoalOre, RockContent.Basalt,    260, 1, "mdsm:block/basalt_coal_ore/side"),
            (BlockType.CoalOre, RockContent.Marble,    261, 1, "mdsm:block/marble_coal_ore/side"),

            (BlockType.DiamondOre, RockContent.Limestone, 262, 1, "mdsm:block/limestone_diamond_ore/side"),
            (BlockType.DiamondOre, RockContent.Slate,     263, 1, "mdsm:block/slate_diamond_ore/side"),
            (BlockType.DiamondOre, RockContent.Granite,   264, 1, "mdsm:block/granite_diamond_ore/side"),
            (BlockType.DiamondOre, RockContent.Basalt,    265, 1, "mdsm:block/basalt_diamond_ore/side"),
            (BlockType.DiamondOre, RockContent.Marble,    266, 1, "mdsm:block/marble_diamond_ore/side"),

            (BlockType.CopperOre, RockContent.Limestone, 267, 1, "mdsm:block/limestone_copper_ore/side"),
            (BlockType.CopperOre, RockContent.Slate,     268, 1, "mdsm:block/slate_copper_ore/side"),
            (BlockType.CopperOre, RockContent.Granite,   269, 1, "mdsm:block/granite_copper_ore/side"),
            (BlockType.CopperOre, RockContent.Basalt,    270, 1, "mdsm:block/basalt_copper_ore/side"),
            (BlockType.CopperOre, RockContent.Marble,    271, 1, "mdsm:block/marble_copper_ore/side"),
        };
        foreach (var e in expected)
        {
            Require(RockContent.OreTileForHost(e.Ore, e.Host) == e.Tile, $"Mapping mismatch for {e.Ore} in {e.Host}.");
            Require(TextureRegistries.Terrain.Resolve(new(e.Key)) == e.Tile, $"Alias mismatch for {e.Key}.");
            Require(TextureRegistries.Terrain.Region(e.Tile).Page == e.Page, $"Page mismatch for tile {e.Tile}.");
        }
        Require(RockContent.OreTileForHost(BlockType.IronOre, BlockType.Stone) == Blocks.Get(BlockType.IronOre).SideTile, "Stone fallback failed.");
        Require(RockContent.OreTileForHost(BlockType.CoalOre, BlockType.Dirt) == Blocks.Get(BlockType.CoalOre).SideTile, "Non-rock fallback failed.");

        static void FillNeighbors(World w, Point3 center, Func<int, int, int, BlockType> pick)
        {
            for (int dy = -1; dy <= 1; dy++)
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0 && dz == 0) continue;
                w.SetBlock(center.X + dx, center.Y + dy, center.Z + dz, pick(dx, dy, dz));
            }
        }

        static void AssertOreQuadMatchesTile(ChunkMeshBuilder builder, int expectedTile, string label)
        {
            int expectedPage = TextureRegistries.Terrain.Region(expectedTile).Page;
            Require(builder.VertexCount >= 6, $"{label}: expected emitted ore geometry, got {builder.VertexCount} verts.");
            Require(builder.TexturePages[0] == expectedPage, $"{label}: expected page {expectedPage}, got {builder.TexturePages[0]}.");
            Require(builder.HasMultiPageTextures == (expectedPage != 0), $"{label}: HasMultiPageTextures mismatch.");
            var r = TextureRegistries.Terrain.Region(expectedTile);
            float uMin = r.Pixels.X / (float)r.Width, uMax = r.Pixels.Right / (float)r.Width;
            float vMin = r.Pixels.Y / (float)r.Height, vMax = r.Pixels.Bottom / (float)r.Height;
            for (int i = 0; i < builder.VertexCount; i++)
            {
                var uv = builder.Vertices[i].TextureCoordinate;
                Require(uv.X >= uMin && uv.X <= uMax && uv.Y >= vMin && uv.Y <= vMax,
                    $"{label}: UV ({uv.X:F4},{uv.Y:F4}) outside tile {expectedTile} bounds [{uMin:F4}..{uMax:F4}]x[{vMin:F4}..{vMax:F4}].");
            }
        }

        var world = new World(1, WorldSize.Small, false);
        var builder = new ChunkMeshBuilder { SmoothLighting = false };

        // 2. Exact requested scenario: 14 non-rock/ore + 7 Granite + 5 Slate -> Granite Coal Ore (259, page 1).
        var c1 = new Point3(8, 20, 8);
        world.SetBlock(c1.X, c1.Y, c1.Z, BlockType.CoalOre);
        BlockType[] nonRocks = { BlockType.Air, BlockType.Dirt, BlockType.Gravel, BlockType.IronOre, BlockType.Bedrock, BlockType.WaterSource };
        int nIdx = 0;
        FillNeighbors(world, c1, (dx, dy, dz) =>
        {
            int k = nIdx++;
            if (k < 7) return RockContent.Granite;
            if (k < 12) return RockContent.Slate;
            return nonRocks[(k - 12) % nonRocks.Length]; // Starts with Air so face is exposed!
        });
        builder.BuildBlock(world, c1);
        AssertOreQuadMatchesTile(builder, 259, "14 non-rock + 7 Granite + 5 Slate");

        // 3. Zero natural rocks -> default Stone Diamond Ore (21, page 0).
        var c2 = new Point3(16, 20, 8);
        world.SetBlock(c2.X, c2.Y, c2.Z, BlockType.DiamondOre);
        nIdx = 0;
        FillNeighbors(world, c2, (_, _, _) => nonRocks[(nIdx++) % nonRocks.Length]);
        builder.BuildBlock(world, c2);
        AssertOreQuadMatchesTile(builder, Blocks.Get(BlockType.DiamondOre).SideTile, "0 natural rock fallback");

        // 4a. Tie-break by 6-cardinal face-adjacent neighbors: 4 Slate (1 cardinal + 3 corners) vs 4 Basalt (3 cardinal + 1 corner) -> Basalt Copper Ore (270).
        var c3 = new Point3(24, 20, 8);
        world.SetBlock(c3.X, c3.Y, c3.Z, BlockType.CopperOre);
        FillNeighbors(world, c3, (dx, dy, dz) =>
        {
            if (dx == 1 && dy == 0 && dz == 0) return RockContent.Slate;
            if (dx == 1 && dy == 1 && dz == 1) return RockContent.Slate;
            if (dx == -1 && dy == 1 && dz == 1) return RockContent.Slate;
            if (dx == 1 && dy == -1 && dz == 1) return RockContent.Slate;
            if (dx == -1 && dy == 0 && dz == 0) return RockContent.Basalt;
            if (dx == 0 && dy == 1 && dz == 0) return RockContent.Basalt;
            if (dx == 0 && dy == -1 && dz == 0) return RockContent.Basalt;
            if (dx == -1 && dy == -1 && dz == -1) return RockContent.Basalt;
            return BlockType.Air;
        });
        builder.BuildBlock(world, c3);
        AssertOreQuadMatchesTile(builder, 270, "Cardinal tie-break Basalt over Slate");

        // 4b. Exact tie on both 26-neighbor and 6-cardinal counts (2 cardinal Limestone vs 2 cardinal Marble) -> deterministic Limestone Iron Ore (252).
        var c4 = new Point3(32, 20, 8);
        world.SetBlock(c4.X, c4.Y, c4.Z, BlockType.IronOre);
        FillNeighbors(world, c4, (dx, dy, dz) =>
        {
            if ((dx == 1 || dx == -1) && dy == 0 && dz == 0) return RockContent.Limestone;
            if (dx == 0 && dy == 0 && (dz == 1 || dz == -1)) return RockContent.Marble;
            return BlockType.Air;
        });
        builder.BuildBlock(world, c4);
        AssertOreQuadMatchesTile(builder, 252, "Deterministic exact tie Limestone over Marble");

        // 5. Inventory/held/drop AppendCube remains default Stone ore texture (page 0).
        builder.Clear();
        builder.AppendCube(BlockType.CoalOre, Vector3.Zero);
        AssertOreQuadMatchesTile(builder, Blocks.Get(BlockType.CoalOre).SideTile, "AppendCube default Stone Coal Ore");

        // 6. Cross-section boundary sampling via real Infinite SectionMeshSnapshot (local 15,0,15 reading Marble in neighbors).
        string parent = Path.GetFullPath(AppContext.BaseDirectory);
        string dir = Path.Combine(parent, ".ore-variant-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        World streamed = null;
        try
        {
            streamed = World.OpenStreamed(173, Path.Combine(dir, "regions"), loaded: 2, render: 0, simulation: 0, generatorVersion: 6);
            var centerCoord = new SectionCoord(0, -10, 0);
            var sw = Stopwatch.StartNew();
            while (!streamed.TryGetCubicSection(centerCoord, out _)
                || !streamed.TryGetCubicSection(new(1, -10, 0), out _)
                || !streamed.TryGetCubicSection(new(0, -11, 0), out _)
                || !streamed.TryGetCubicSection(new(0, -10, 1), out _)
                || !streamed.TryGetCubicSection(new(1, -11, 1), out _))
            {
                streamed.UpdateSectionStreaming(centerCoord);
                if (streamed.ChunkLifecycle?.Error is Exception err) throw err;
                if (sw.Elapsed.TotalSeconds > 30) throw new TimeoutException("Timed out streaming sections for ore boundary test.");
                Thread.Sleep(1);
            }

            Point3 oreCell = new(15, centerCoord.BlockY, 15);
            streamed.SetBlock(oreCell.X, oreCell.Y, oreCell.Z, BlockType.IronOre);
            for (int dy = -1; dy <= 1; dy++)
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0 && dz == 0) continue;
                long wx = oreCell.X + dx, wz = oreCell.Z + dz;
                int wy = oreCell.Y + dy;
                // Place Marble strictly across the section boundaries (+X, -Y, +Z) and Air inside same section to expose face!
                bool acrossBoundary = wx >= 16 || wy < centerCoord.BlockY || wz >= 16;
                streamed.SetBlock(wx, wy, wz, acrossBoundary ? RockContent.Marble : BlockType.Air);
            }

            streamed.TryGetCubicSection(centerCoord, out var sec);
            var snap = streamed.SectionMeshSnapshot(sec);
            try
            {
                snap.PopulateMissingSnapshotHeightmaps();
                var localCoord = new SectionCoord(0, centerCoord.Y, 0);
                snap.TryGetCubicSection(localCoord, out var localSec);
                builder.BuildSection(snap, localSec);
            }
            finally { snap.Lighting.ReleaseWorkerScratch(); }

            // Find the emitted IronOre face facing -X from (15, centerY, 15) — its vertices sit at X=15, Y in [centerY..centerY+1], Z in [15..16].
            var marbleIron = TextureRegistries.Terrain.Region(256);
            float muMin = marbleIron.Pixels.X / (float)marbleIron.Width, muMax = marbleIron.Pixels.Right / (float)marbleIron.Width;
            float mvMin = marbleIron.Pixels.Y / (float)marbleIron.Height, mvMax = marbleIron.Pixels.Bottom / (float)marbleIron.Height;
            int foundOreVerts = 0;
            for (int i = 0; i < builder.VertexCount; i++)
            {
                var p = builder.Vertices[i].Position;
                if (MathF.Abs(p.X - 15f) < 0.01f && p.Y >= oreCell.Y - 0.01f && p.Y <= oreCell.Y + 1.01f && p.Z >= 15f - 0.01f && p.Z <= 16f + 0.01f)
                {
                    if (builder.TexturePages[i] == 1)
                    {
                        var uv = builder.Vertices[i].TextureCoordinate;
                        if (uv.X >= muMin && uv.X <= muMax && uv.Y >= mvMin && uv.Y <= mvMax)
                            foundOreVerts++;
                    }
                }
            }
            Require(builder.HasMultiPageTextures && foundOreVerts >= 6,
                $"Cross-section ore at (15,{oreCell.Y},15) failed to resolve Marble Iron Ore (256, page 1); foundOreVerts={foundOreVerts}.");
        }
        finally
        {
            streamed?.ChunkLifecycle?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            if (Path.GetDirectoryName(Path.GetFullPath(dir)) == Path.TrimEndingDirectorySeparator(parent) && Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
    }

    private static void OresAndDeterminism()
    {
        const int seed = 173;
        // Verify OreDistribution places ores inside ALL 5 new host rocks (via synthetic uniform host-rock sections).
        var newRocks = new[] { RockContent.Limestone, RockContent.Slate, RockContent.Granite, RockContent.Basalt, RockContent.Marble };
        foreach (var host in newRocks)
        {
            var coord = new SectionCoord(2, -12, 2); // y = -192..-177 (Iron + Copper bands)
            int placed = 0;
            OreDistribution.GenerateSectionOres(
                seed,
                coord,
                (_, _, _) => RockContent.IsNaturalHostRock(host),
                (_, _, _, ore) =>
                {
                    if (ore is BlockType.IronOre or BlockType.CopperOre or BlockType.CoalOre or BlockType.DiamondOre)
                        placed++;
                });
            Require(placed > 0, $"Expected OreDistribution to place ores inside {host}.");
        }

        // Verify deterministic order-independent generation across adjacent deep sections.
        var cA = new SectionCoord(5, -18, -3);
        var cB = new SectionCoord(6, -18, -3);
        var a1 = DeepUndergroundGenerator.GenerateSection(seed, cA, 6);
        var b1 = DeepUndergroundGenerator.GenerateSection(seed, cB, 6);
        var b2 = DeepUndergroundGenerator.GenerateSection(seed, cB, 6);
        var a2 = DeepUndergroundGenerator.GenerateSection(seed, cA, 6);
        for (int i = 0; i < PaletteSection.CellCount; i++)
        {
            Require(a1.Storage[i] == a2.Storage[i], "Section A geological generation is non-deterministic.");
            Require(b1.Storage[i] == b2.Storage[i], "Section B geological generation is non-deterministic.");
        }
    }
}
