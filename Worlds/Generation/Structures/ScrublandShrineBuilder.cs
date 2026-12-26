using System;
using MDSM.Entities;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation.Structures;

internal sealed class ScrublandShrineBuilder : IStructureBuilder
{
    public StructureKind Kind => StructureKind.ScrublandShrine;
    public string Key => "mdsm:scrubland_shrine";
    public string DisplayName => "Sandstone Shrine";

    public bool MatchesBiome(Biome biome) => biome == Biome.DryScrublands;

    public bool TryPlan(StructurePlanContext ctx, long regionX, long regionZ, long anchorX, long anchorZ, Biome biome, ulong hash, out StructureAnchor anchor)
    {
        if (!ctx.TryCheckFootprintDry(anchorX, anchorZ, 5, 5, out int minY, out int maxY)
            || maxY - minY > 4
            || minY < BetaDensityGenerator.SeaLevel + 1
            || maxY > 104)
        {
            anchor = default;
            return false;
        }
        int originY = Math.Max(BetaDensityGenerator.SeaLevel + 2, (minY + maxY + 1) / 2);
        int rotation = (int)((hash >> 16) & 3);
        var origin = new Point3(anchorX, originY, anchorZ);
        var bounds = StructurePlanContext.RotatedBounds(origin, rotation, -5, -10, -5, 5, 8, 5);
        anchor = new(Kind, regionX, regionZ, origin, rotation, hash, biome, bounds);
        return true;
    }

    private static BlockType RuinStone(StructureStampContext ctx, int lx, int ly, int lz)
    {
        double roll = NoiseMath.Unit(ctx.Hash(lx, ly, lz));
        if (roll < 0.20) return StoneMaterials.SmoothStone;
        if (roll < 0.34) return BlockType.Cobblestone;
        return BlockType.Sandstone;
    }

    public void Stamp(StructureStampContext ctx, in StructureAnchor anchor)
    {
        // Clear surface ruin volume.
        ctx.CarveAir(-4, 1, -4, 4, 7, 4);

        // Surface plaza foundation + weathered sandstone deck (9x9).
        for (int lz = -4; lz <= 4; lz++)
        for (int lx = -4; lx <= 4; lx++)
        {
            ctx.ExtendFoundation(lx, -1, lz, BlockType.Sandstone, BlockType.Cobblestone, 0.22);
            bool rim = Math.Abs(lx) == 4 || Math.Abs(lz) == 4;
            bool corner = Math.Abs(lx) == 4 && Math.Abs(lz) == 4;
            if (corner)
                ctx.SetBlock(lx, 0, lz, BlockType.Sand);
            else if (rim)
                ctx.SetBlock(lx, 0, lz, RuinStone(ctx, lx, 0, lz));
            else
                ctx.SetBlock(lx, 0, lz, ctx.Weathered(lx, 0, lz, BlockType.Sandstone, StoneMaterials.SmoothStone, 0.30));
        }

        // Grand weathered sandstone archway at lz = -2.
        for (int ly = 1; ly <= 5; ly++)
        {
            ctx.SetBlock(-2, ly, -2, RuinStone(ctx, -2, ly, -2));
            ctx.SetBlock(2, ly, -2, RuinStone(ctx, 2, ly, -2));
        }
        ctx.SetStairs(-1, 5, -2, StoneMaterials.SmoothStairs, 3, true);
        ctx.SetStairs(1, 5, -2, StoneMaterials.SmoothStairs, 1, true);
        for (int lx = -2; lx <= 2; lx++)
            ctx.SetBlock(lx, 6, -2, RuinStone(ctx, lx, 6, -2));
        for (int lx = -1; lx <= 1; lx++)
            ctx.SetSlab(lx, 7, -2, StoneMaterials.SmoothSlab, false);

        // 4 broken pillars with deterministic heights framing the plaza.
        (int Px, int Pz)[] pillars = { (-3, -3), (3, -3), (-3, 3), (3, 3) };
        for (int i = 0; i < pillars.Length; i++)
        {
            var (px, pz) = pillars[i];
            int height = 2 + (int)((anchor.Hash >> (20 + i * 2)) % 3);
            for (int ly = 1; ly <= height; ly++)
                ctx.SetBlock(px, ly, pz, RuinStone(ctx, px, ly, pz));
            if (i % 2 == 0)
                ctx.SetSlab(px, height + 1, pz, StoneMaterials.SmoothSlab, false);
        }

        // Scattered dry scrub accents on ruined edges.
        if ((anchor.Hash & 1) == 0) ctx.SetBlock(-4, 1, 2, BlockType.DeadBush);
        if ((anchor.Hash & 2) == 0) ctx.SetBlock(4, 1, -1, BlockType.DeadBush);

        // Underground treasure chamber (7x7, ly = -6..-1) directly beneath plaza.
        for (int ly = -6; ly <= -1; ly++)
        for (int lz = -3; lz <= 3; lz++)
        for (int lx = -3; lx <= 3; lx++)
        {
            bool shell = ly == -6 || ly == -1 || Math.Abs(lx) == 3 || Math.Abs(lz) == 3;
            if (shell)
                ctx.SetBlock(lx, ly, lz, RuinStone(ctx, lx, ly, lz));
            else
                ctx.SetBlock(lx, ly, lz, BlockType.Air);
        }

        // Interior sandstone corner ribs.
        for (int ly = -5; ly <= -2; ly++)
        {
            ctx.SetBlock(-2, ly, -2, StoneMaterials.SmoothStone);
            ctx.SetBlock(2, ly, -2, StoneMaterials.SmoothStone);
        }

        // Crumbling descending stairwell from surface plaza (lz = 3) into vault (lz = -1).
        ctx.CarveAir(0, 0, 1, 0, 1, 3);
        ctx.CarveAir(0, -1, 0, 0, -1, 3);
        ctx.CarveAir(0, -2, 0, 0, -2, 2);
        ctx.CarveAir(0, -3, -1, 0, -3, 1);
        ctx.CarveAir(0, -4, -1, 0, -4, 0);

        ctx.SetStairs(0, -1, 3, StoneMaterials.SmoothStairs, 2, false);
        ctx.SetStairs(0, -2, 2, BlockType.CobblestoneStairs, 2, false);
        ctx.SetStairs(0, -3, 1, StoneMaterials.SmoothStairs, 2, false);
        ctx.SetStairs(0, -4, 0, BlockType.CobblestoneStairs, 2, false);
        ctx.SetStairs(0, -5, -1, StoneMaterials.SmoothStairs, 2, false);

        // Low ruined curbing around the staircase opening.
        ctx.SetSlab(-1, 1, 3, StoneMaterials.SmoothSlab, false);
        ctx.SetSlab(1, 1, 3, StoneMaterials.SmoothSlab, false);

        // Treasure dais and chest inside vault.
        ctx.SetBlock(0, -5, -2, StoneMaterials.SmoothStone);
        ctx.SetChest(0, -4, -2, 2, StructureKind.ScrublandShrine);

        // Dim vault torches and underground Skeleton guard (sheltered under solid vault roof).
        ctx.SetWallTorch(-2, -3, 0, 3);
        ctx.SetWallTorch(2, -3, 0, 1);
        ctx.AddGuard(-1.0, -5.0, 0.0, MobSpecies.Skeleton, 0f);
    }
}
