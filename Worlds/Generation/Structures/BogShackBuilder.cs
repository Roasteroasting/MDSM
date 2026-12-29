using System;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation.Structures;

internal sealed class BogShackBuilder : IStructureBuilder
{
    public StructureKind Kind => StructureKind.BogShack;
    public string Key => "mdsm:bog_shack";
    public string DisplayName => "Stilted Bog Shack";

    public bool MatchesBiome(Biome biome) => biome == Biome.WillowFen;

    public bool TryPlan(StructurePlanContext ctx, long regionX, long regionZ, long anchorX, long anchorZ, Biome biome, ulong hash, out StructureAnchor anchor)
    {
        // Water-friendly: accepts shallow marsh water (depth <= 6) or low fen shoreline.
        int minBed = int.MaxValue, maxBed = int.MinValue;
        int maxWater = BetaDensityGenerator.SeaLevel;
        bool anyWet = false;
        long[] xs = { anchorX, anchorX - 4, anchorX + 4, anchorX - 4, anchorX + 4 };
        long[] zs = { anchorZ, anchorZ - 4, anchorZ - 4, anchorZ + 4, anchorZ + 6 };
        for (int i = 0; i < 5; i++)
        {
            var water = ctx.WaterProfile(xs[i], zs[i]);
            if (water.Wet)
            {
                anyWet = true;
                int depth = water.Level - water.Floor;
                if (depth > 6) { anchor = default; return false; }
                if (water.Level > maxWater) maxWater = water.Level;
                if (water.Floor < minBed) minBed = water.Floor;
                if (water.Floor > maxBed) maxBed = water.Floor;
            }
            else
            {
                int y = ctx.SurfaceY(xs[i], zs[i]);
                if (y < BetaDensityGenerator.SeaLevel - 4 || y > BetaDensityGenerator.SeaLevel + 4)
                {
                    anchor = default;
                    return false;
                }
                if (y < minBed) minBed = y;
                if (y > maxBed) maxBed = y;
            }
        }
        if (maxBed - minBed > 6) { anchor = default; return false; }

        int deckY = anyWet ? Math.Max(maxWater + 2, maxBed + 1) : Math.Max(BetaDensityGenerator.SeaLevel + 2, maxBed + 1);
        if (deckY > 70) { anchor = default; return false; }

        int rotation = (int)((hash >> 16) & 3);
        var origin = new Point3(anchorX, deckY, anchorZ);
        var bounds = StructurePlanContext.RotatedBounds(origin, rotation, -5, -18, -5, 5, 16, 9);
        anchor = new(Kind, regionX, regionZ, origin, rotation, hash, biome, bounds);
        return true;
    }

    public void Stamp(StructureStampContext ctx, in StructureAnchor anchor)
    {
        WoodFamily willow = WoodContent.Family(WoodSpecies.Willow);

        // Remove pre-existing natural trees over the hut/deck/dock footprint.
        ctx.ClearNaturalTrees(-5, 1, -5, 5, 16, 9);

        // Clear hut, deck, and dock airspace.
        ctx.CarveAir(-3, 1, -3, 3, 6, 7);

        // Extend willow log stilts down through marsh water and embed into the bed.
        (int Sx, int Sz)[] stilts =
        {
            (-3, -3), (0, -3), (3, -3),
            (-3, 0),           (3, 0),
            (-3, 3),           (3, 3),
            (-1, 5),           (1, 5),
            (-1, 7),           (1, 7)
        };
        foreach (var (sx, sz) in stilts)
            ctx.ExtendStilt(sx, -1, sz, willow.Log, maxDepth: 16);

        // Raised plank deck (7x7) and dock walkway extending out over the fen (3x4).
        ctx.Fill(-3, 0, -3, 3, 0, 3, willow.Planks);
        ctx.Fill(-1, 0, 4, 1, 0, 7, willow.Planks);

        // Deck & dock fence railings (leave doorway & dock path clear).
        for (int lx = -3; lx <= 3; lx++)
        {
            if (Math.Abs(lx) >= 2)
                ctx.SetBlock(lx, 1, 3, willow.Fence);
            ctx.SetBlock(lx, 1, -3, willow.Fence);
        }
        for (int lz = -2; lz <= 2; lz++)
        {
            ctx.SetBlock(-3, 1, lz, willow.Fence);
            ctx.SetBlock(3, 1, lz, willow.Fence);
        }
        ctx.SetBlock(-1, 1, 5, willow.Fence);
        ctx.SetBlock(1, 1, 5, willow.Fence);
        ctx.SetBlock(-1, 1, 7, willow.Fence);
        ctx.SetBlock(1, 1, 7, willow.Fence);

        // Hut walls (5x5) with log corner posts.
        for (int ly = 1; ly <= 3; ly++)
        {
            for (int lx = -2; lx <= 2; lx++)
            {
                ctx.SetBlock(lx, ly, -2, willow.Planks);
                ctx.SetBlock(lx, ly, 2, willow.Planks);
            }
            for (int lz = -1; lz <= 1; lz++)
            {
                ctx.SetBlock(-2, ly, lz, willow.Planks);
                ctx.SetBlock(2, ly, lz, willow.Planks);
            }
        }
        for (int ly = 0; ly <= 3; ly++)
        {
            ctx.SetLog(-2, ly, -2, willow.Log, 0);
            ctx.SetLog(2, ly, -2, willow.Log, 0);
            ctx.SetLog(-2, ly, 2, willow.Log, 0);
            ctx.SetLog(2, ly, 2, willow.Log, 0);
        }

        // Gable ends along north/south walls.
        for (int endZ = -2; endZ <= 2; endZ += 4)
        {
            for (int lx = -1; lx <= 1; lx++) ctx.SetBlock(lx, 4, endZ, willow.Planks);
            ctx.SetBlock(0, 5, endZ, willow.Planks);
        }

        // Overhanging pitched willow roof running along Z (slopes east/west).
        for (int lz = -3; lz <= 3; lz++)
        {
            ctx.SetStairs(-3, 3, lz, willow.Stairs, 1, false);
            ctx.SetStairs(-2, 4, lz, willow.Stairs, 1, false);
            ctx.SetStairs(-1, 5, lz, willow.Stairs, 1, false);
            ctx.SetBlock(0, 5, lz, willow.Planks);
            ctx.SetSlab(0, 6, lz, willow.Slab, false);
            ctx.SetStairs(1, 5, lz, willow.Stairs, 3, false);
            ctx.SetStairs(2, 4, lz, willow.Stairs, 3, false);
            ctx.SetStairs(3, 3, lz, willow.Stairs, 3, false);
        }

        // Side windows (unobstructed exterior Air) and doorway.
        ctx.SetBlock(-2, 2, 0, BlockType.GlassPane);
        ctx.SetBlock(-3, 2, 0, BlockType.Air);
        ctx.SetBlock(2, 2, 0, BlockType.GlassPane);
        ctx.SetBlock(3, 2, 0, BlockType.Air);
        ctx.SetBlock(0, 2, -2, BlockType.GlassPane);
        ctx.SetBlock(0, 2, -3, BlockType.Air);
        ctx.SetDoor(0, 1, 2, willow, 2, rightHinge: false, open: false);

        // Warm marsh lanterns on dock & porch posts.
        ctx.SetBlock(1, 2, 7, WildlifeContent.MarshLantern);
        ctx.SetBlock(-2, 2, 3, WildlifeContent.MarshLantern);
        ctx.SetWallTorch(2, 2, 3, 0);

        // Re-carve interior space cleanly.
        ctx.CarveAir(-1, 1, -1, 1, 4, 1);

        // Interior props: marsh loot chest, crafting table, smoker, and interior torch.
        ctx.SetChest(-1, 1, -1, 2, StructureKind.BogShack);
        ctx.SetOrientedBlock(1, 1, -1, BlockType.CraftingTable, 2);
        ctx.SetFurnace(1, 1, 0, 3, BlockType.Smoker, fuelCount: 3);
        ctx.SetWallTorch(-1, 2, 1, 3);
    }
}
