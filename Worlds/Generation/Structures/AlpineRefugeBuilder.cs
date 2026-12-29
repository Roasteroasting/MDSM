using System;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation.Structures;

internal sealed class AlpineRefugeBuilder : IStructureBuilder
{
    public StructureKind Kind => StructureKind.AlpineRefuge;
    public string Key => "mdsm:alpine_refuge";
    public string DisplayName => "Alpine Mountain Refuge";

    public bool MatchesBiome(Biome biome) => biome is Biome.AlpineHighlands or Biome.IceFlats;

    public bool TryPlan(StructurePlanContext ctx, long regionX, long regionZ, long anchorX, long anchorZ, Biome biome, ulong hash, out StructureAnchor anchor)
    {
        // Slope-tolerant rocky shelter (maxSlope <= 7).
        if (!ctx.TryCheckFootprintDry(anchorX, anchorZ, 4, 4, out int minY, out int maxY)
            || maxY - minY > 7
            || minY < BetaDensityGenerator.SeaLevel
            || maxY > 108)
        {
            anchor = default;
            return false;
        }
        int originY = Math.Max(BetaDensityGenerator.SeaLevel + 1, (minY + maxY * 2) / 3);
        int rotation = (int)((hash >> 16) & 3);
        var origin = new Point3(anchorX, originY, anchorZ);
        var bounds = StructurePlanContext.RotatedBounds(origin, rotation, -6, -18, -5, 5, 15, 6);
        anchor = new(Kind, regionX, regionZ, origin, rotation, hash, biome, bounds);
        return true;
    }

    private static WoodFamily PickWood(Biome biome, ulong hash)
    {
        if (biome == Biome.IceFlats) return WoodContent.Family(WoodSpecies.Spruce);
        return (hash & 1) == 0
            ? WoodContent.Family(WoodSpecies.Pine)
            : WoodContent.Family(WoodSpecies.Larch);
    }

    public void Stamp(StructureStampContext ctx, in StructureAnchor anchor)
    {
        WoodFamily wood = PickWood(anchor.Biome, anchor.Hash >> 4);

        // Remove pre-existing natural trees over shelter and cairn footprint.
        ctx.ClearNaturalTrees(-6, 1, -5, 5, 15, 6);

        // Carve shelter volume and entrance approach cleanly into rocky slopes.
        ctx.CarveAir(-3, 1, -3, 3, 6, 2);
        ctx.CarveAir(-1, 1, 3, 1, 3, 4);

        // Retaining stone foundation extending downhill.
        for (int lz = -3; lz <= 2; lz++)
        for (int lx = -3; lx <= 3; lx++)
            ctx.ExtendFoundation(lx, -1, lz, BlockType.Cobblestone, BlockType.Stone, 0.45);
        for (int lx = -1; lx <= 1; lx++)
        {
            ctx.ExtendFoundation(lx, -1, 3, BlockType.Cobblestone, BlockType.Stone, 0.45);
            ctx.SetBlock(lx, 0, 3, ctx.Weathered(lx, 0, 3, BlockType.Cobblestone, BlockType.Stone, 0.4));
        }

        // Shelter plank floor.
        ctx.Fill(-3, 0, -3, 3, 0, 2, wood.Planks);

        // Sturdy lower stone walls (ly = 1).
        for (int lx = -3; lx <= 3; lx++)
        {
            ctx.SetBlock(lx, 1, -3, ctx.Weathered(lx, 1, -3, BlockType.Stone, BlockType.Cobblestone, 0.45));
            ctx.SetBlock(lx, 1, 2, ctx.Weathered(lx, 1, 2, BlockType.Stone, BlockType.Cobblestone, 0.45));
        }
        for (int lz = -2; lz <= 1; lz++)
        {
            ctx.SetBlock(-3, 1, lz, ctx.Weathered(-3, 1, lz, BlockType.Stone, BlockType.Cobblestone, 0.45));
            ctx.SetBlock(3, 1, lz, ctx.Weathered(3, 1, lz, BlockType.Stone, BlockType.Cobblestone, 0.45));
        }

        // Upper conifer timber walls (ly = 2..3) and log corner posts.
        for (int ly = 2; ly <= 3; ly++)
        {
            for (int lx = -2; lx <= 2; lx++)
            {
                ctx.SetBlock(lx, ly, -3, wood.Planks);
                ctx.SetBlock(lx, ly, 2, wood.Planks);
            }
            for (int lz = -2; lz <= 1; lz++)
            {
                ctx.SetBlock(-3, ly, lz, wood.Planks);
                ctx.SetBlock(3, ly, lz, wood.Planks);
            }
        }
        for (int ly = 1; ly <= 3; ly++)
        {
            ctx.SetLog(-3, ly, -3, wood.Log, 0);
            ctx.SetLog(3, ly, -3, wood.Log, 0);
            ctx.SetLog(-3, ly, 2, wood.Log, 0);
            ctx.SetLog(3, ly, 2, wood.Log, 0);
        }

        // Front and back gable fills (running along Z).
        for (int endZ = -3; endZ <= 2; endZ += 5)
        {
            for (int lx = -2; lx <= 2; lx++) ctx.SetBlock(lx, 4, endZ, wood.Planks);
            for (int lx = -1; lx <= 1; lx++) ctx.SetBlock(lx, 5, endZ, wood.Planks);
            ctx.SetBlock(0, 6, endZ, wood.Planks);
        }

        // Snow-shedding pitched conifer roof (slopes east and west, lowest eaves at ly = 3 above all windows).
        for (int lz = -4; lz <= 3; lz++)
        {
            ctx.SetStairs(-4, 3, lz, wood.Stairs, 1, false);
            ctx.SetStairs(-3, 4, lz, wood.Stairs, 1, false);
            ctx.SetStairs(-2, 5, lz, wood.Stairs, 1, false);
            ctx.SetStairs(-1, 6, lz, wood.Stairs, 1, false);
            ctx.SetBlock(0, 6, lz, wood.Planks);
            ctx.SetSlab(0, 7, lz, wood.Slab, false);
            ctx.SetStairs(1, 6, lz, wood.Stairs, 3, false);
            ctx.SetStairs(2, 5, lz, wood.Stairs, 3, false);
            ctx.SetStairs(3, 4, lz, wood.Stairs, 3, false);
            ctx.SetStairs(4, 3, lz, wood.Stairs, 3, false);
        }

        // Cobblestone chimney on east side (solid masonry cleanly piercing raised roof).
        for (int ly = 0; ly <= 6; ly++)
        for (int lz = -1; lz <= 0; lz++)
        {
            ctx.SetBlock(3, ly, lz, ctx.Weathered(3, ly, lz, BlockType.Cobblestone, BlockType.Stone, 0.35));
            if (ly <= 5)
                ctx.SetBlock(4, ly, lz, ctx.Weathered(4, ly, lz, BlockType.Cobblestone, BlockType.Stone, 0.35));
        }
        ctx.SetBlock(4, 6, -1, BlockType.Cobblestone);
        ctx.SetBlock(4, 7, -1, BlockType.Cobblestone);
        ctx.SetSlab(4, 8, -1, StoneMaterials.StoneSlab, false);

        // Windows & recessed south door (keep Air directly outside every window).
        ctx.SetBlock(-3, 2, -1, BlockType.GlassPane);
        ctx.SetBlock(-4, 2, -1, BlockType.Air);
        ctx.SetBlock(0, 2, -3, BlockType.GlassPane);
        ctx.SetBlock(0, 2, -4, BlockType.Air);
        ctx.CarveAir(-2, 1, -2, 2, 4, 1);
        ctx.SetDoor(0, 1, 2, wood, 2, rightHinge: false, open: false);

        // Entry & interior torches.
        ctx.SetWallTorch(1, 2, 3, 0);
        ctx.SetWallTorch(-2, 2, 0, 3);

        // Interior shelter props: warm furnace hearth, chest, crafting table, wolfskin rug.
        ctx.SetFurnace(2, 1, -1, 3, BlockType.Furnace, fuelCount: 5);
        ctx.SetChest(-2, 1, -2, 2, StructureKind.AlpineRefuge);
        ctx.SetOrientedBlock(-2, 1, -1, BlockType.CraftingTable, 1);
        ctx.SetPeltRug(-1, 1, 0, WildlifeContent.WolfskinRug, 0);

        // Stone trail cairn beacon outside front-left of shelter.
        for (int lz = 2; lz <= 4; lz++)
        for (int lx = -5; lx <= -3; lx++)
        {
            if (Math.Abs(lx + 4) == 1 && Math.Abs(lz - 3) == 1) continue;
            ctx.ExtendFoundation(lx, -1, lz, BlockType.Cobblestone, BlockType.Stone, 0.5);
            ctx.SetBlock(lx, 0, lz, ctx.Weathered(lx, 0, lz, BlockType.Cobblestone, BlockType.Stone, 0.45));
        }
        ctx.SetBlock(-4, 1, 3, BlockType.Cobblestone);
        ctx.SetSlab(-5, 1, 3, BlockType.CobblestoneSlab, false);
        ctx.SetSlab(-4, 1, 4, StoneMaterials.StoneSlab, false);
        ctx.SetBlock(-4, 2, 3, BlockType.Stone);
        ctx.SetBlock(-4, 3, 3, BlockType.Cobblestone);
        ctx.SetFloorTorch(-4, 4, 3);
    }
}
