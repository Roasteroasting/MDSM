using System;
using MDSM.Entities;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation.Structures;

internal sealed class MossyWatchtowerBuilder : IStructureBuilder
{
    public StructureKind Kind => StructureKind.MossyWatchtower;
    public string Key => "mdsm:mossy_watchtower";
    public string DisplayName => "Mossy Stone Watchtower";

    public bool MatchesBiome(Biome biome) => biome is Biome.WildflowerMeadows or Biome.Temperate;

    public bool TryPlan(StructurePlanContext ctx, long regionX, long regionZ, long anchorX, long anchorZ, Biome biome, ulong hash, out StructureAnchor anchor)
    {
        if (!ctx.TryCheckFootprintDry(anchorX, anchorZ, 4, 4, out int minY, out int maxY)
            || maxY - minY > 4
            || minY < BetaDensityGenerator.SeaLevel
            || maxY > 100)
        {
            anchor = default;
            return false;
        }
        int originY = Math.Max(BetaDensityGenerator.SeaLevel + 1, (minY + maxY + 1) / 2);
        int rotation = (int)((hash >> 16) & 3);
        var origin = new Point3(anchorX, originY, anchorZ);
        var bounds = StructurePlanContext.RotatedBounds(origin, rotation, -6, -18, -6, 6, 20, 7);
        anchor = new(Kind, regionX, regionZ, origin, rotation, hash, biome, bounds);
        return true;
    }

    private static BlockType StoneWall(StructureStampContext ctx, int lx, int ly, int lz)
    {
        double mossChance = ly <= 3 ? 0.50 : ly <= 7 ? 0.34 : 0.22;
        double roll = NoiseMath.Unit(ctx.Hash(lx, ly, lz));
        if (roll < mossChance) return BlockType.MossyCobblestone;
        if (roll < mossChance + 0.14) return BlockType.Stone;
        return BlockType.Cobblestone;
    }

    public void Stamp(StructureStampContext ctx, in StructureAnchor anchor)
    {
        WoodFamily oak = WoodContent.Family(WoodSpecies.Oak);

        // Remove pre-existing natural trees around the tower footprint.
        ctx.ClearNaturalTrees(-6, 1, -6, 6, 20, 7);

        // Ground foundation under entire tower footprint + corner buttresses.
        for (int lz = -3; lz <= 3; lz++)
        for (int lx = -3; lx <= 3; lx++)
            ctx.ExtendFoundation(lx, -1, lz, BlockType.Cobblestone, BlockType.MossyCobblestone, 0.45);

        (int Bx, int Bz)[] buttresses =
        {
            (-4, -3), (4, -3), (-4, 3), (4, 3),
            (-3, -4), (3, -4), (-3, 4), (3, 4)
        };
        foreach (var (bx, bz) in buttresses)
            ctx.ExtendFoundation(bx, -1, bz, BlockType.Cobblestone, BlockType.MossyCobblestone, 0.45);

        // Carve interior shaft (4-block story height up to deck at ly = 12) and doorway approach.
        ctx.CarveAir(-2, 1, -2, 2, 14, 2);
        ctx.CarveAir(-1, 1, 4, 1, 3, 5);

        // Tower floor at ly = 0.
        for (int lz = -3; lz <= 3; lz++)
        for (int lx = -3; lx <= 3; lx++)
            ctx.SetBlock(lx, 0, lz, StoneWall(ctx, lx, 0, lz));

        // Outer stone walls (ly = 1..12) with trim bands at ly = 4 and ly = 8.
        for (int ly = 1; ly <= 12; ly++)
        {
            bool trimBand = ly == 4 || ly == 8;
            for (int lz = -3; lz <= 3; lz++)
            for (int lx = -3; lx <= 3; lx++)
            {
                if (Math.Abs(lx) != 3 && Math.Abs(lz) != 3) continue;
                BlockType mat = trimBand && (Math.Abs(lx) == 3 || Math.Abs(lz) == 3)
                    ? StoneMaterials.SmoothStone
                    : StoneWall(ctx, lx, ly, lz);
                ctx.SetBlock(lx, ly, lz, mat);
            }
        }

        // Stepped corner buttresses rising up the lower shaft.
        foreach (var (bx, bz) in buttresses)
        {
            ctx.SetBlock(bx, 0, bz, StoneWall(ctx, bx, 0, bz));
            ctx.SetBlock(bx, 1, bz, StoneWall(ctx, bx, 1, bz));
            ctx.SetBlock(bx, 2, bz, StoneWall(ctx, bx, 2, bz));
            int stairFacing = bx == -4 ? 1 : bx == 4 ? 3 : bz == -4 ? 2 : 0;
            ctx.SetStairs(bx, 3, bz, BlockType.CobblestoneStairs, stairFacing, false);
        }

        // Arched doorway on south wall (lz = 3) with inverted stair shoulders.
        ctx.CarveAir(0, 1, 3, 0, 2, 3);
        ctx.SetStairs(-1, 2, 3, BlockType.CobblestoneStairs, 3, true);
        ctx.SetStairs(1, 2, 3, BlockType.CobblestoneStairs, 1, true);
        ctx.SetSlab(0, 3, 4, BlockType.CobblestoneSlab, true);

        // Arrow-slit windows on mid levels.
        ctx.SetBlock(0, 6, -3, BlockType.Air);
        ctx.SetBlock(0, 6, 3, BlockType.Air);
        ctx.SetBlock(-3, 6, 0, BlockType.Air);
        ctx.SetBlock(3, 6, 0, BlockType.Air);
        ctx.SetBlock(0, 10, -3, BlockType.Air);
        ctx.SetBlock(-3, 10, 0, BlockType.Air);
        ctx.SetBlock(3, 10, 0, BlockType.Air);

        // Intermediate oak floors at ly = 4 and ly = 8, lookout deck at ly = 12.
        for (int lz = -2; lz <= 2; lz++)
        for (int lx = -2; lx <= 2; lx++)
        {
            ctx.SetBlock(lx, 4, lz, oak.Planks);
            ctx.SetBlock(lx, 8, lz, oak.Planks);
            ctx.SetBlock(lx, 12, lz, oak.Planks);
        }

        // Stairwell openings include entry approach cells so every flight has >= 3 blocks of vertical Air headroom.
        // Flight 1 opening (along west wall lx = -2, entry at (-2, 0, 2)).
        ctx.CarveAir(-2, 4, -1, -2, 4, 2);
        // Flight 2 opening (along north wall lz = -2, entry at (-2, 4, -2)).
        ctx.CarveAir(-2, 8, -2, 1, 8, -2);
        // Flight 3 opening (along east wall lx = 2, entry at (2, 8, -2)).
        ctx.CarveAir(2, 12, -2, 2, 12, 1);

        // Walkable perimeter spiral stairway from ly = 0 to lookout deck (ly = 12).
        // Flight 1: Ground -> Floor 1 (climbing north along west wall).
        ctx.SetStairs(-2, 1, 1, BlockType.CobblestoneStairs, 0, false);
        ctx.SetStairs(-2, 2, 0, BlockType.CobblestoneStairs, 0, false);
        ctx.SetStairs(-2, 3, -1, BlockType.CobblestoneStairs, 0, false);

        // Flight 2: Floor 1 -> Floor 2 (climbing east along north wall).
        ctx.SetStairs(-1, 5, -2, BlockType.CobblestoneStairs, 1, false);
        ctx.SetStairs(0, 6, -2, BlockType.CobblestoneStairs, 1, false);
        ctx.SetStairs(1, 7, -2, BlockType.CobblestoneStairs, 1, false);

        // Flight 3: Floor 2 -> Lookout Deck (climbing south along east wall).
        ctx.SetStairs(2, 9, -1, BlockType.CobblestoneStairs, 2, false);
        ctx.SetStairs(2, 10, 0, BlockType.CobblestoneStairs, 2, false);
        ctx.SetStairs(2, 11, 1, BlockType.CobblestoneStairs, 2, false);

        // Overhanging corbelled parapet at ly = 12..14.
        for (int lz = -4; lz <= 4; lz++)
        for (int lx = -4; lx <= 4; lx++)
        {
            if (Math.Abs(lx) != 4 && Math.Abs(lz) != 4) continue;
            bool corner = Math.Abs(lx) == 4 && Math.Abs(lz) == 4;
            if (!corner)
            {
                int corbelFacing = lx == -4 ? 1 : lx == 4 ? 3 : lz == -4 ? 2 : 0;
                ctx.SetStairs(lx, 12, lz, BlockType.CobblestoneStairs, corbelFacing, true);
            }
            ctx.SetBlock(lx, 13, lz, StoneWall(ctx, lx, 13, lz));
            // Crenellations every second block around the battlement.
            if (((lx + lz) & 1) == 0)
                ctx.SetBlock(lx, 14, lz, StoneWall(ctx, lx, 14, lz));
        }

        // Crumble 1-2 battlement corners deterministically for weathered silhouette.
        int crumbleCount = 1 + (int)((anchor.Hash >> 22) & 1);
        int startCorner = (int)((anchor.Hash >> 24) & 3);
        (int Cx, int Cz)[] corners = { (-4, -4), (4, -4), (4, 4), (-4, 4) };
        for (int i = 0; i < crumbleCount; i++)
        {
            var (cx, cz) = corners[(startCorner + i) & 3];
            int sx = Math.Sign(cx), sz = Math.Sign(cz);
            ctx.SetBlock(cx, 14, cz, BlockType.Air);
            ctx.SetBlock(cx, 13, cz, BlockType.Air);
            ctx.SetBlock(cx - sx, 14, cz, BlockType.Air);
            ctx.SetBlock(cx, 14, cz - sz, BlockType.Air);
            ctx.SetSlab(cx - sx, 13, cz, BlockType.CobblestoneSlab, false);
            ctx.SetSlab(cx - sx, 13, cz - sz, BlockType.CobblestoneSlab, false);
        }

        // Lookout chest at top deck, protected inside parapet.
        ctx.SetChest(-2, 13, -2, 2, StructureKind.MossyWatchtower);

        // Dim interior torches along the stair landings.
        ctx.SetWallTorch(2, 3, -2, 1);
        ctx.SetWallTorch(-2, 7, 2, 3);
        ctx.SetWallTorch(-2, 11, 2, 3);
        ctx.SetFloorTorch(-1, 13, 2);

        // 1-2 hostile guards spawned under solid tower floors so they survive daytime loading.
        MobSpecies guard1 = ((anchor.Hash >> 26) & 1) == 0 ? MobSpecies.Skeleton : MobSpecies.Zombie;
        ctx.AddGuard(0.0, 1.0, -1.0, guard1, 0f);
        if (((anchor.Hash >> 27) & 1) == 0)
        {
            MobSpecies guard2 = guard1 == MobSpecies.Skeleton ? MobSpecies.Zombie : MobSpecies.Skeleton;
            ctx.AddGuard(0.0, 5.0, 1.0, guard2, 1.5f);
        }
    }
}
