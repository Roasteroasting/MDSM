using System;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation.Structures;

internal sealed class TrappersCabinBuilder : IStructureBuilder
{
    public StructureKind Kind => StructureKind.TrappersCabin;
    public string Key => "mdsm:trappers_cabin";
    public string DisplayName => "Abandoned Trapper's Cabin";

    public bool MatchesBiome(Biome biome) => biome is Biome.Temperate or Biome.SnowyForest;

    public bool TryPlan(StructurePlanContext ctx, long regionX, long regionZ, long anchorX, long anchorZ, Biome biome, ulong hash, out StructureAnchor anchor)
    {
        if (!ctx.TryCheckFootprintDry(anchorX, anchorZ, 5, 5, out int minY, out int maxY)
            || maxY - minY > 4
            || minY < BetaDensityGenerator.SeaLevel
            || maxY > 104)
        {
            anchor = default;
            return false;
        }
        int originY = Math.Max(BetaDensityGenerator.SeaLevel + 1, (minY + maxY + 1) / 2);
        int rotation = (int)((hash >> 16) & 3);
        var origin = new Point3(anchorX, originY, anchorZ);
        var bounds = StructurePlanContext.RotatedBounds(origin, rotation, -6, -18, -5, 7, 16, 8);
        anchor = new(Kind, regionX, regionZ, origin, rotation, hash, biome, bounds);
        return true;
    }

    private static WoodFamily PickWood(Biome biome, ulong hash)
    {
        if (biome == Biome.SnowyForest)
        {
            return (hash & 3) switch
            {
                0 => WoodContent.Family(WoodSpecies.Spruce),
                1 => WoodContent.Family(WoodSpecies.Fir),
                2 => WoodContent.Family(WoodSpecies.Pine),
                _ => WoodContent.Family(WoodSpecies.Larch)
            };
        }
        return (hash % 3) switch
        {
            0 => WoodContent.Family(WoodSpecies.Oak),
            1 => WoodContent.Family(WoodSpecies.Maple),
            _ => WoodContent.Family(WoodSpecies.Sycamore)
        };
    }

    public void Stamp(StructureStampContext ctx, in StructureAnchor anchor)
    {
        WoodFamily wood = PickWood(anchor.Biome, anchor.Hash >> 4);

        // Remove pre-existing natural trees over the footprint so no floating bark/canopies remain.
        ctx.ClearNaturalTrees(-6, 1, -5, 7, 16, 8);

        // Carve clear interior, roof space, porch, and doorway approach.
        ctx.CarveAir(-4, 1, -3, 4, 6, 3);
        ctx.CarveAir(-2, 1, 4, 2, 4, 6);

        // Stone/cobblestone foundation extending cleanly into slopes.
        for (int lz = -3; lz <= 3; lz++)
        for (int lx = -4; lx <= 4; lx++)
            ctx.ExtendFoundation(lx, -1, lz, BlockType.Cobblestone, BlockType.MossyCobblestone, 0.25);

        // Chimney foundation.
        for (int lz = -1; lz <= 1; lz++)
            ctx.ExtendFoundation(5, -1, lz, BlockType.Cobblestone, BlockType.MossyCobblestone, 0.3);

        // Porch floor & corner post grounding.
        for (int lx = -2; lx <= 2; lx++)
        {
            ctx.ExtendFoundation(lx, -1, 4, BlockType.Cobblestone, BlockType.MossyCobblestone, 0.2);
            ctx.SetBlock(lx, 0, 4, wood.Planks);
            ctx.SetBlock(lx, 0, 5, wood.Planks);
        }
        ctx.ExtendFoundation(-2, -1, 5, BlockType.Cobblestone, BlockType.MossyCobblestone, 0.25);
        ctx.ExtendFoundation(2, -1, 5, BlockType.Cobblestone, BlockType.MossyCobblestone, 0.25);

        // Cabin plank floor.
        ctx.Fill(-4, 0, -3, 4, 0, 3, wood.Planks);

        // Side & back walls (planks).
        for (int ly = 1; ly <= 3; ly++)
        {
            for (int lx = -3; lx <= 3; lx++)
            {
                ctx.SetBlock(lx, ly, -3, wood.Planks);
                ctx.SetBlock(lx, ly, 3, wood.Planks);
            }
            for (int lz = -2; lz <= 2; lz++)
            {
                ctx.SetBlock(-4, ly, lz, wood.Planks);
                ctx.SetBlock(4, ly, lz, wood.Planks);
            }
        }

        // Log corner posts.
        for (int ly = 0; ly <= 4; ly++)
        {
            ctx.SetLog(-4, ly, -3, wood.Log, 0);
            ctx.SetLog(4, ly, -3, wood.Log, 0);
            ctx.SetLog(-4, ly, 3, wood.Log, 0);
            ctx.SetLog(4, ly, 3, wood.Log, 0);
        }

        // Front porch posts & fence rails.
        ctx.SetBlock(-2, 1, 5, wood.Fence);
        ctx.SetBlock(-2, 2, 5, wood.Fence);
        ctx.SetBlock(2, 1, 5, wood.Fence);
        ctx.SetBlock(2, 2, 5, wood.Fence);
        ctx.SetBlock(-1, 1, 5, wood.Fence);
        ctx.SetBlock(1, 1, 5, wood.Fence);
        ctx.SetStairs(0, 0, 6, wood.Stairs, 0, false);

        // Glass pane windows with rustic wooden slab sills and unobstructed exterior Air.
        ctx.SetBlock(-4, 2, 0, BlockType.GlassPane);
        ctx.SetBlock(-4, 2, -1, BlockType.GlassPane);
        ctx.SetBlock(-2, 2, -3, BlockType.GlassPane);
        ctx.SetBlock(2, 2, -3, BlockType.GlassPane);
        ctx.SetBlock(-2, 2, 3, BlockType.GlassPane);
        ctx.SetBlock(2, 2, 3, BlockType.GlassPane);
        ctx.SetBlock(-5, 2, 0, BlockType.Air);
        ctx.SetBlock(-5, 2, -1, BlockType.Air);
        ctx.SetBlock(-2, 2, -4, BlockType.Air);
        ctx.SetBlock(2, 2, -4, BlockType.Air);
        ctx.SetSlab(-5, 1, 0, wood.Slab, true);
        ctx.SetSlab(-5, 1, -1, wood.Slab, true);
        ctx.SetSlab(-2, 1, -4, wood.Slab, true);
        ctx.SetSlab(2, 1, -4, wood.Slab, true);

        // Gable triangles on west (lx=-4) and east (lx=4) walls.
        for (int endX = -4; endX <= 4; endX += 8)
        {
            for (int lz = -2; lz <= 2; lz++) ctx.SetBlock(endX, 4, lz, wood.Planks);
            for (int lz = -1; lz <= 1; lz++) ctx.SetBlock(endX, 5, lz, wood.Planks);
            ctx.SetLog(endX, 6, 0, wood.Log, 1);
        }

        // Pitched overhanging roof running along X (slopes face north and south).
        for (int lx = -5; lx <= 5; lx++)
        {
            ctx.SetStairs(lx, 3, -4, wood.Stairs, 2, false);
            ctx.SetStairs(lx, 4, -3, wood.Stairs, 2, false);
            ctx.SetStairs(lx, 5, -2, wood.Stairs, 2, false);
            ctx.SetStairs(lx, 6, -1, wood.Stairs, 2, false);
            ctx.SetBlock(lx, 6, 0, wood.Planks);
            ctx.SetSlab(lx, 7, 0, wood.Slab, false);
            ctx.SetStairs(lx, 6, 1, wood.Stairs, 0, false);
            ctx.SetStairs(lx, 5, 2, wood.Stairs, 0, false);
            ctx.SetStairs(lx, 4, 3, wood.Stairs, 0, false);
            ctx.SetStairs(lx, 3, 4, wood.Stairs, 0, false);
        }

        // Front porch canopy extension.
        for (int lx = -2; lx <= 2; lx++)
            ctx.SetSlab(lx, 3, 5, wood.Slab, false);

        // Stone hearth & chimney on east wall.
        for (int ly = 0; ly <= 4; ly++)
        for (int lz = -1; lz <= 1; lz++)
        {
            ctx.SetBlock(4, ly, lz, ctx.Weathered(4, ly, lz, BlockType.Cobblestone, BlockType.MossyCobblestone, 0.25));
            ctx.SetBlock(5, ly, lz, ctx.Weathered(5, ly, lz, BlockType.Cobblestone, BlockType.MossyCobblestone, 0.25));
        }
        ctx.SetBlock(4, 2, 0, BlockType.Air); // Hearth recess above furnace.
        for (int ly = 5; ly <= 8; ly++)
            ctx.SetBlock(5, ly, 0, ctx.Weathered(5, ly, 0, BlockType.Cobblestone, BlockType.Stone, 0.35));
        ctx.SetSlab(5, 9, 0, BlockType.CobblestoneSlab, false);

        // Re-carve interior headroom cleanly after roof/gable passes.
        ctx.CarveAir(-3, 1, -2, 3, 4, 2);
        ctx.CarveAir(-2, 1, -1, 2, 5, 1);

        // Front doorway facing south onto porch.
        ctx.SetDoor(0, 1, 3, wood, 2, rightHinge: false, open: false);

        // Interior & porch props.
        ctx.SetFurnace(4, 1, 0, 3, BlockType.Furnace, fuelCount: 4);
        ctx.SetOrientedBlock(-3, 1, -2, BlockType.CraftingTable, 2);
        ctx.SetSlab(-2, 1, -2, wood.Slab, true); // Rustic work table.
        ctx.SetChest(-3, 1, 1, 1, StructureKind.TrappersCabin);

        // Wall antler trophy opposite hearth and warm torches (kept off glass panes & window exteriors).
        ctx.SetWallTrophy(0, 3, -2, 0);
        ctx.SetWallTorch(3, 2, -2, 1);
        ctx.SetWallTorch(-3, 2, -2, 3);
        ctx.SetWallTorch(-1, 2, 4, 0);
        ctx.SetWallTorch(1, 2, 4, 0);

        // 65% chance to lay down a multi-block Bearskin (2x3) or Wolfskin (2x2) rug.
        ulong rugRoll = (anchor.Hash >> 20) % 100;
        if (rugRoll < 65)
        {
            if (rugRoll < 35)
                ctx.SetPeltRug(0, 1, -1, WildlifeContent.BearskinRug, 0);
            else
                ctx.SetPeltRug(0, 1, -1, WildlifeContent.WolfskinRug, 0);
        }
    }
}
