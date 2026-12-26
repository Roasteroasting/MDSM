using System;

namespace MDSM.Worlds;

internal static class TreeGenerator
{
    private static readonly WoodSpecies[] TemperateWinterSpecies =
    {
        WoodSpecies.Oak, WoodSpecies.Maple, WoodSpecies.Sycamore, WoodSpecies.Willow, WoodSpecies.Cherry
    };

    private static readonly WoodSpecies[] ColdWinterSpecies =
    {
        WoodSpecies.Spruce, WoodSpecies.Fir, WoodSpecies.Pine, WoodSpecies.Larch
    };

    internal static int MaxRadius(WoodSpecies species) => species switch
    {
        WoodSpecies.Sycamore or WoodSpecies.Willow or WoodSpecies.Cherry => 5,
        WoodSpecies.Oak or WoodSpecies.Maple or WoodSpecies.Pine => 4,
        _ => 3
    };

    internal static WoodSpecies ChooseSpecies(Biome biome, Season? season, bool nearWater, ulong hash)
    {
        int roll = (int)((hash >> 32) % 100UL);
        if (biome == Biome.SnowyForest)
        {
            if (roll < 32) return WoodSpecies.Spruce;
            if (roll < 60) return WoodSpecies.Fir;
            if (roll < 82) return WoodSpecies.Pine;
            return WoodSpecies.Larch;
        }
        if (biome == Biome.IceFlats) return WoodSpecies.Spruce;
        if (biome == Biome.AlpineHighlands) return roll < 55 ? WoodSpecies.Pine : WoodSpecies.Larch;
        if (biome == Biome.DryScrublands) return WoodSpecies.Oak;
        if (biome == Biome.WillowFen)
        {
            if (roll < 82) return WoodSpecies.Willow;
            if (roll < 92) return WoodSpecies.Oak;
            return WoodSpecies.Sycamore;
        }
        if (biome == Biome.WildflowerMeadows)
        {
            if (season == Season.Autumn)
            {
                if (roll < 55) return WoodSpecies.Maple;
                if (roll < 80) return WoodSpecies.Sycamore;
                return WoodSpecies.Oak;
            }
            if (roll < 40) return WoodSpecies.Maple;
            if (roll < 70) return WoodSpecies.Sycamore;
            return WoodSpecies.Oak;
        }

        if (nearWater)
        {
            if (roll < 50) return WoodSpecies.Willow;
            if (roll < 68) return WoodSpecies.Oak;
            if (roll < 84) return WoodSpecies.Maple;
            return WoodSpecies.Sycamore;
        }

        if (season == Season.Autumn)
        {
            if (roll < 50) return WoodSpecies.Maple;
            if (roll < 72) return WoodSpecies.Oak;
            if (roll < 88) return WoodSpecies.Sycamore;
            return WoodSpecies.Willow;
        }

        if (roll < 35) return WoodSpecies.Oak;
        if (roll < 60) return WoodSpecies.Maple;
        if (roll < 85) return WoodSpecies.Sycamore;
        return WoodSpecies.Willow;
    }

    internal static WoodSpecies ChooseWinterSpecies(Biome biome, ulong hash)
    {
        if (biome == Biome.IceFlats) return WoodSpecies.Spruce;
        if (biome == Biome.DryScrublands) return WoodSpecies.Oak;
        if (biome == Biome.AlpineHighlands) return ((hash >> 36) & 1UL) == 0 ? WoodSpecies.Pine : WoodSpecies.Larch;
        if (biome == Biome.WillowFen)
        {
            int roll = (int)((hash >> 36) % 10UL);
            return roll < 6 ? WoodSpecies.Willow : roll < 8 ? WoodSpecies.Oak : WoodSpecies.Sycamore;
        }
        if (biome == Biome.WildflowerMeadows)
        {
            return (int)((hash >> 36) % 4UL) switch
            {
                0 => WoodSpecies.Maple,
                1 => WoodSpecies.Sycamore,
                2 => WoodSpecies.Oak,
                _ => WoodSpecies.Cherry
            };
        }
        WoodSpecies[] pool = biome == Biome.SnowyForest ? ColdWinterSpecies : TemperateWinterSpecies;
        return pool[(int)((hash >> 36) % (ulong)pool.Length)];
    }

    internal static bool TryPlaceStuntedSpruce(
        Point3 root, ulong shape,
        Func<long, int, long, BlockType> read,
        Action<long, int, long, BlockType> write)
    {
        WoodFamily fam = WoodContent.Family(WoodSpecies.Spruce);
        ulong rng = shape == 0 ? 0x5354554e544544UL : shape ^ 0x5354554e544544UL;
        int height = 5 + (int)(TreeBuilder.NextRng(ref rng) % 3); // 5..7 compact wind-stunted spruce
        int top = root.Y + height;
        if (root.Y < 0 || top + 2 >= World.Height || !TreeBuilder.SupportsTree(read(root.X, root.Y, root.Z), false))
            return false;
        for (int y = root.Y + 1; y <= top; y++)
            if (!TreeBuilder.CanReplace(read(root.X, y, root.Z), false)) return false;
        for (int y = root.Y + 1; y <= top; y++)
            write(root.X, y, root.Z, fam.Log);
        for (int y = root.Y + 2; y <= top + 1; y++)
        {
            int r = y >= top + 1 ? 0 : (y >= top - 1 ? 1 : 2);
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (dx == 0 && dz == 0 && y <= top) continue;
                if (r >= 2 && Math.Abs(dx) == r && Math.Abs(dz) == r) continue;
                if (r >= 2 && (TreeBuilder.NextRng(ref rng) % 5) == 0 && Math.Abs(dx) + Math.Abs(dz) >= 2) continue;
                if (read(root.X + dx, y, root.Z + dz) == BlockType.Air)
                    write(root.X + dx, y, root.Z + dz, fam.Leaves);
            }
        }
        return true;
    }

    internal static bool TryPlaceScrubOak(
        Point3 root, ulong shape,
        Func<long, int, long, BlockType> read,
        Action<long, int, long, BlockType> write)
    {
        WoodFamily fam = WoodContent.Family(WoodSpecies.Oak);
        ulong rng = shape == 0 ? 0x53435255424fUL : shape ^ 0x53435255424fUL;
        int height = 4 + (int)(TreeBuilder.NextRng(ref rng) % 3); // 4..6 gnarled dry scrub oak
        int top = root.Y + height;
        BlockType ground = read(root.X, root.Y, root.Z);
        if (root.Y < 0 || top + 3 >= World.Height || ground is not (BlockType.Grass or BlockType.Dirt))
            return false;
        long tx = root.X, tz = root.Z;
        var lean = TreeBuilder.Compass8[(int)(TreeBuilder.NextRng(ref rng) & 7)];
        Span<Point3> wood = stackalloc Point3[24];
        int logs = 0;
        for (int y = root.Y + 1; y <= top; y++)
        {
            if (y == root.Y + 2 && (TreeBuilder.NextRng(ref rng) % 2) == 0)
            {
                if (lean.X != 0)
                {
                    tx += lean.X;
                    var br = new Point3(tx, y - 1, tz);
                    if (!TreeBuilder.CanReplace(read(br.X, br.Y, br.Z), false)) return false;
                    wood[logs++] = br;
                }
                if (lean.Z != 0 && logs < wood.Length - 2)
                {
                    tz += lean.Z;
                    var br = new Point3(tx, y - 1, tz);
                    if (!TreeBuilder.CanReplace(read(br.X, br.Y, br.Z), false)) return false;
                    wood[logs++] = br;
                }
            }
            var tp = new Point3(tx, y, tz);
            if (!TreeBuilder.CanReplace(read(tp.X, tp.Y, tp.Z), false) || logs >= wood.Length) return false;
            wood[logs++] = tp;
        }
        for (int i = 0; i < logs; i++) write(wood[i].X, wood[i].Y, wood[i].Z, fam.Log);
        for (int dy = 0; dy <= 1; dy++)
        {
            int r = dy == 0 ? 2 : 1;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (Math.Abs(dx) == 2 && Math.Abs(dz) == 2) continue;
                if (dy == 0 && Math.Abs(dx) + Math.Abs(dz) >= 3 && (TreeBuilder.NextRng(ref rng) % 3) == 0) continue;
                long lx = tx + dx, lz = tz + dz;
                int ly = top + dy;
                if (Math.Abs(lx - root.X) <= 3 && Math.Abs(lz - root.Z) <= 3 && read(lx, ly, lz) == BlockType.Air)
                    write(lx, ly, lz, fam.Leaves);
            }
        }
        return true;
    }

    internal static bool TryPlace(
        WoodSpecies species,
        Point3 root,
        ulong shape,
        Func<long, int, long, BlockType> read,
        Action<long, int, long, BlockType> write,
        bool growing = false)
    {
        if (species == WoodSpecies.Cherry)
            return CherryTree.TryPlace(root, shape, read, write, growing);

        WoodFamily fam = WoodContent.Family(species);
        return species switch
        {
            WoodSpecies.Oak => BuildBroadleaf(root, shape, fam, read, write, growing, radius: 4, minH: 6, hSpan: 4, branchesMin: 2, branchesSpan: 3, crownRad: 2, domed: false, airy: false, roots: false),
            WoodSpecies.Maple => BuildBroadleaf(root, shape, fam, read, write, growing, radius: 4, minH: 7, hSpan: 4, branchesMin: 3, branchesSpan: 2, crownRad: 3, domed: true, airy: false, roots: true),
            WoodSpecies.Sycamore => BuildBroadleaf(root, shape, fam, read, write, growing, radius: 5, minH: 10, hSpan: 5, branchesMin: 3, branchesSpan: 3, crownRad: 2, domed: false, airy: true, roots: true),
            WoodSpecies.Willow => WillowTreeGenerator.BuildWillow(root, shape, fam, read, write, growing),
            WoodSpecies.Spruce => ConiferTreeGenerator.BuildSpruce(root, shape, fam, read, write, growing),
            WoodSpecies.Fir => ConiferTreeGenerator.BuildFir(root, shape, fam, read, write, growing),
            WoodSpecies.Pine => ConiferTreeGenerator.BuildPine(root, shape, fam, read, write, growing),
            WoodSpecies.Larch => ConiferTreeGenerator.BuildLarch(root, shape, fam, read, write, growing),
            _ => false
        };
    }

    private static bool BuildBroadleaf(
        Point3 root, ulong shape, WoodFamily fam,
        Func<long, int, long, BlockType> read, Action<long, int, long, BlockType> write,
        bool growing, int radius, int minH, int hSpan, int branchesMin, int branchesSpan,
        int crownRad, bool domed, bool airy, bool roots)
    {
        ulong rng = shape == 0 ? 0x9E3779B97F4A7C15UL : shape ^ (ulong)fam.Species * 0x1B873593UL;
        int height = minH + (int)(TreeBuilder.NextRng(ref rng) % (ulong)hSpan);
        int top = root.Y + height;
        if (root.Y < 0 || top + crownRad + 3 >= World.Height || !TreeBuilder.SupportsTree(read(root.X, root.Y, root.Z), growing))
            return false;

        Span<Point3> wood = stackalloc Point3[128];
        Span<Point3> centers = stackalloc Point3[8];
        Span<int> radii = stackalloc int[8];
        int logs = 0, clusters = 0;

        bool AddLog(Point3 p, Span<Point3> buf) =>
            TreeBuilder.AddLog(root, p, radius, buf, ref logs, read, growing);

        if (roots)
        {
            int rStart = (int)(TreeBuilder.NextRng(ref rng) & 3);
            int rCount = 2 + (int)(TreeBuilder.NextRng(ref rng) % 3);
            for (int r = 0; r < rCount; r++)
            {
                var d = World.FacingDirection((rStart + r) & 3);
                long rx = root.X + d.X, rz = root.Z + d.Z;
                BlockType g = read(rx, root.Y, rz);
                BlockType b = root.Y > 0 ? read(rx, root.Y - 1, rz) : BlockType.Air;
                if (Blocks.IsSolid(g))
                    AddLog(new Point3(rx, root.Y + 1, rz), wood);
                else if (Blocks.IsSolid(b) && (g == BlockType.Air || g == BlockType.Snow))
                {
                    if (AddLog(new Point3(rx, root.Y, rz), wood))
                        AddLog(new Point3(rx, root.Y + 1, rz), wood);
                }
            }
        }

        // Gently curved trunk spine
        long tx = root.X, tz = root.Z;
        int leanDir = (int)(TreeBuilder.NextRng(ref rng) & 7);
        var lean = TreeBuilder.Compass8[leanDir];
        int kinkY = height >= 8 ? root.Y + 4 + (int)(TreeBuilder.NextRng(ref rng) % 3) : int.MaxValue;
        Span<Point3> spine = stackalloc Point3[20];
        int spineLen = 0;

        for (int y = root.Y + 1; y <= top; y++)
        {
            if (y == kinkY && (TreeBuilder.NextRng(ref rng) % 3) != 0)
            {
                if (lean.X != 0 && Math.Abs(tx + lean.X - root.X) <= 1)
                {
                    tx += lean.X;
                    if (!AddLog(new Point3(tx, y - 1, tz), wood)) return false;
                }
                else if (lean.Z != 0 && Math.Abs(tz + lean.Z - root.Z) <= 1)
                {
                    tz += lean.Z;
                    if (!AddLog(new Point3(tx, y - 1, tz), wood)) return false;
                }
            }
            var tp = new Point3(tx, y, tz);
            if (!AddLog(tp, wood)) return false;
            if (spineLen < spine.Length) spine[spineLen++] = tp;
        }

        // Central upper crown
        centers[clusters] = spine[spineLen - 1] + new Point3(0, domed ? 1 : 0, 0);
        radii[clusters++] = crownRad;

        // Forked ascending branches
        int branchCount = branchesMin + (int)(TreeBuilder.NextRng(ref rng) % (ulong)branchesSpan);
        int baseAz = (int)(TreeBuilder.NextRng(ref rng) & 7);
        int minStart = Math.Max(2, spineLen - (airy ? 5 : 4));
        for (int b = 0; b < branchCount; b++)
        {
            int idx = Math.Clamp(minStart + (b * (spineLen - 1 - minStart)) / Math.Max(1, branchCount), 2, spineLen - 1);
            Point3 cur = spine[idx];
            int dirIdx = (baseAz + (b * 8) / branchCount + (int)(TreeBuilder.NextRng(ref rng) & 1)) & 7;
            var d = TreeBuilder.Compass8[dirIdx];
            int reach = airy ? 2 + (int)(TreeBuilder.NextRng(ref rng) % 2) : 1 + (int)(TreeBuilder.NextRng(ref rng) % 2);
            for (int step = 1; step <= reach; step++)
            {
                long nx = cur.X + d.X;
                long nz = cur.Z + d.Z;
                if (Math.Abs(nx - root.X) > radius - 1 || Math.Abs(nz - root.Z) > radius - 1) break;
                bool rise = step == 1 || (TreeBuilder.NextRng(ref rng) & 1) == 0;
                int ny = cur.Y + (rise ? 1 : 0);
                if (d.X != 0 && d.Z != 0)
                {
                    var bridge = (TreeBuilder.NextRng(ref rng) & 1) == 0 ? new Point3(nx, cur.Y, cur.Z) : new Point3(cur.X, cur.Y, nz);
                    if (!AddLog(bridge, wood)) break;
                }
                else if (rise)
                {
                    var hStep = new Point3(nx, cur.Y, nz);
                    if (!AddLog(hStep, wood)) break;
                }
                var nxt = new Point3(nx, ny, nz);
                if (!AddLog(nxt, wood)) break;
                cur = nxt;
            }
            if (cur != spine[idx] && clusters < centers.Length)
            {
                centers[clusters] = cur + new Point3(0, 1, 0);
                radii[clusters++] = airy ? 2 : Math.Max(1, Math.Min(2, crownRad));
            }
        }

        // Commit wood
        for (int i = 0; i < logs; i++)
            write(wood[i].X, wood[i].Y, wood[i].Z, fam.Log);

        // Organic layered leaf crowns
        int minLeafY = root.Y + Math.Max(3, minH - (airy ? 1 : 2));
        for (int c = 0; c < clusters; c++)
        {
            Point3 ctr = centers[c];
            int r = radii[c];
            int yLo = -1;
            int yHi = 2;
            for (int dy = yLo; dy <= yHi; dy++)
            {
                int lr = dy == yHi ? Math.Max(1, r - 1) : r;
                for (int dz = -lr; dz <= lr; dz++)
                for (int dx = -lr; dx <= lr; dx++)
                {
                    float distSq = dx * dx + dz * dz + (dy > 0 ? dy * dy * (domed ? 1.35f : 1.15f) : dy * dy * 0.9f);
                    float maxDist = (lr + 0.35f) * (lr + 0.35f);
                    if (distSq > maxDist) continue;
                    if (airy && dy == 0 && Math.Abs(dx) == lr && Math.Abs(dz) == lr) continue;
                    if (airy && (TreeBuilder.NextRng(ref rng) % 9) == 0 && distSq > (lr - 0.5f) * (lr - 0.5f)) continue;
                    Point3 p = new(ctr.X + dx, ctr.Y + dy, ctr.Z + dz);
                    if (!TreeBuilder.InBounds(root, p, radius) || p.Y < minLeafY) continue;
                    if (read(p.X, p.Y, p.Z) == BlockType.Air)
                        write(p.X, p.Y, p.Z, fam.Leaves);
                }
            }
        }
        return true;
    }
}
