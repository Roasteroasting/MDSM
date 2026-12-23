using System;

namespace MDSM.Worlds;

internal static class TreeGenerator
{
    private static readonly (int X, int Z)[] Compass8 =
    {
        (1, 0), (1, 1), (0, 1), (-1, 1),
        (-1, 0), (-1, -1), (0, -1), (1, -1)
    };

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
        int height = 5 + (int)(NextRng(ref rng) % 3); // 5..7 compact wind-stunted spruce
        int top = root.Y + height;
        if (root.Y < 0 || top + 2 >= World.Height || !SupportsTree(read(root.X, root.Y, root.Z), false))
            return false;
        for (int y = root.Y + 1; y <= top; y++)
            if (!CanReplace(read(root.X, y, root.Z), false)) return false;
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
                if (r >= 2 && (NextRng(ref rng) % 5) == 0 && Math.Abs(dx) + Math.Abs(dz) >= 2) continue;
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
        int height = 4 + (int)(NextRng(ref rng) % 3); // 4..6 gnarled dry scrub oak
        int top = root.Y + height;
        BlockType ground = read(root.X, root.Y, root.Z);
        if (root.Y < 0 || top + 3 >= World.Height || ground is not (BlockType.Grass or BlockType.Dirt))
            return false;
        long tx = root.X, tz = root.Z;
        var lean = Compass8[(int)(NextRng(ref rng) & 7)];
        Span<Point3> wood = stackalloc Point3[24];
        int logs = 0;
        for (int y = root.Y + 1; y <= top; y++)
        {
            if (y == root.Y + 2 && (NextRng(ref rng) % 2) == 0)
            {
                if (lean.X != 0)
                {
                    tx += lean.X;
                    var br = new Point3(tx, y - 1, tz);
                    if (!CanReplace(read(br.X, br.Y, br.Z), false)) return false;
                    wood[logs++] = br;
                }
                if (lean.Z != 0 && logs < wood.Length - 2)
                {
                    tz += lean.Z;
                    var br = new Point3(tx, y - 1, tz);
                    if (!CanReplace(read(br.X, br.Y, br.Z), false)) return false;
                    wood[logs++] = br;
                }
            }
            var tp = new Point3(tx, y, tz);
            if (!CanReplace(read(tp.X, tp.Y, tp.Z), false) || logs >= wood.Length) return false;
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
                if (dy == 0 && Math.Abs(dx) + Math.Abs(dz) >= 3 && (NextRng(ref rng) % 3) == 0) continue;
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
            WoodSpecies.Willow => BuildWillow(root, shape, fam, read, write, growing),
            WoodSpecies.Spruce => BuildSpruce(root, shape, fam, read, write, growing),
            WoodSpecies.Fir => BuildFir(root, shape, fam, read, write, growing),
            WoodSpecies.Pine => BuildPine(root, shape, fam, read, write, growing),
            WoodSpecies.Larch => BuildLarch(root, shape, fam, read, write, growing),
            _ => false
        };
    }

    private static ulong NextRng(ref ulong rng)
    {
        rng ^= rng >> 12;
        rng ^= rng << 25;
        rng ^= rng >> 27;
        return rng * 0x2545F4914F6CDD1DUL;
    }

    private static bool CanReplace(BlockType existing, bool growing) =>
        existing == BlockType.Air || existing == BlockType.Snow || WoodContent.IsLeaves(existing) || (growing && WoodContent.IsSapling(existing));

    private static bool SupportsTree(BlockType ground, bool growing) =>
        Blocks.SupportsPlant(ground, growing ? BlockType.Sapling : BlockType.TallGrass);

    private static bool BuildBroadleaf(
        Point3 root, ulong shape, WoodFamily fam,
        Func<long, int, long, BlockType> read, Action<long, int, long, BlockType> write,
        bool growing, int radius, int minH, int hSpan, int branchesMin, int branchesSpan,
        int crownRad, bool domed, bool airy, bool roots)
    {
        ulong rng = shape == 0 ? 0x9E3779B97F4A7C15UL : shape ^ (ulong)fam.Species * 0x1B873593UL;
        int height = minH + (int)(NextRng(ref rng) % (ulong)hSpan);
        int top = root.Y + height;
        if (root.Y < 0 || top + crownRad + 3 >= World.Height || !SupportsTree(read(root.X, root.Y, root.Z), growing))
            return false;

        Span<Point3> wood = stackalloc Point3[128];
        Span<Point3> centers = stackalloc Point3[8];
        Span<int> radii = stackalloc int[8];
        int logs = 0, clusters = 0;

        bool InBounds(Point3 p) =>
            p.Y >= root.Y && p.Y < World.Height - 1 &&
            Math.Abs(p.X - root.X) <= radius && Math.Abs(p.Z - root.Z) <= radius;

        bool AddLog(Point3 p, Span<Point3> buf)
        {
            if (!InBounds(p)) return false;
            for (int i = 0; i < logs; i++)
                if (buf[i] == p) return true;
            if (logs >= buf.Length) return false;
            if (!CanReplace(read(p.X, p.Y, p.Z), growing)) return false;
            buf[logs++] = p;
            return true;
        }

        if (roots)
        {
            int rStart = (int)(NextRng(ref rng) & 3);
            int rCount = 2 + (int)(NextRng(ref rng) % 3);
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
        int leanDir = (int)(NextRng(ref rng) & 7);
        var lean = Compass8[leanDir];
        int kinkY = height >= 8 ? root.Y + 4 + (int)(NextRng(ref rng) % 3) : int.MaxValue;
        Span<Point3> spine = stackalloc Point3[20];
        int spineLen = 0;

        for (int y = root.Y + 1; y <= top; y++)
        {
            if (y == kinkY && (NextRng(ref rng) % 3) != 0)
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
        int branchCount = branchesMin + (int)(NextRng(ref rng) % (ulong)branchesSpan);
        int baseAz = (int)(NextRng(ref rng) & 7);
        int minStart = Math.Max(2, spineLen - (airy ? 5 : 4));
        for (int b = 0; b < branchCount; b++)
        {
            int idx = Math.Clamp(minStart + (b * (spineLen - 1 - minStart)) / Math.Max(1, branchCount), 2, spineLen - 1);
            Point3 cur = spine[idx];
            int dirIdx = (baseAz + (b * 8) / branchCount + (int)(NextRng(ref rng) & 1)) & 7;
            var d = Compass8[dirIdx];
            int reach = airy ? 2 + (int)(NextRng(ref rng) % 2) : 1 + (int)(NextRng(ref rng) % 2);
            for (int step = 1; step <= reach; step++)
            {
                long nx = cur.X + d.X;
                long nz = cur.Z + d.Z;
                if (Math.Abs(nx - root.X) > radius - 1 || Math.Abs(nz - root.Z) > radius - 1) break;
                bool rise = step == 1 || (NextRng(ref rng) & 1) == 0;
                int ny = cur.Y + (rise ? 1 : 0);
                if (d.X != 0 && d.Z != 0)
                {
                    var bridge = (NextRng(ref rng) & 1) == 0 ? new Point3(nx, cur.Y, cur.Z) : new Point3(cur.X, cur.Y, nz);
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
                    if (airy && (NextRng(ref rng) % 9) == 0 && distSq > (lr - 0.5f) * (lr - 0.5f)) continue;
                    Point3 p = new(ctr.X + dx, ctr.Y + dy, ctr.Z + dz);
                    if (!InBounds(p) || p.Y < minLeafY) continue;
                    if (read(p.X, p.Y, p.Z) == BlockType.Air)
                        write(p.X, p.Y, p.Z, fam.Leaves);
                }
            }
        }
        return true;
    }

    private static bool BuildWillow(
        Point3 root, ulong shape, WoodFamily fam,
        Func<long, int, long, BlockType> read, Action<long, int, long, BlockType> write, bool growing)
    {
        const int radius = 5;
        ulong rng = shape == 0 ? 0xA5A5A5A55A5A5A5AUL : shape ^ 0x57494C4C4F57UL;
        int height = 7 + (int)(NextRng(ref rng) % 3); // 7..9
        int top = root.Y + height;
        if (root.Y < 0 || top + 4 >= World.Height || !SupportsTree(read(root.X, root.Y, root.Z), growing))
            return false;

        Span<Point3> wood = stackalloc Point3[96];
        Span<Point3> rimDrops = stackalloc Point3[64];
        int logs = 0, drops = 0;

        bool InBounds(Point3 p) =>
            p.Y >= root.Y && p.Y < World.Height - 1 &&
            Math.Abs(p.X - root.X) <= radius && Math.Abs(p.Z - root.Z) <= radius;

        bool AddLog(Point3 p, Span<Point3> buf)
        {
            if (!InBounds(p)) return false;
            for (int i = 0; i < logs; i++)
                if (buf[i] == p) return true;
            if (logs >= buf.Length) return false;
            if (!CanReplace(read(p.X, p.Y, p.Z), growing)) return false;
            buf[logs++] = p;
            return true;
        }

        // Gnarled buttress roots
        for (int r = 0; r < 4; r++)
        {
            if ((NextRng(ref rng) % 4) == 0) continue;
            var d = World.FacingDirection(r);
            long rx = root.X + d.X, rz = root.Z + d.Z;
            if (Blocks.IsSolid(read(rx, root.Y, rz)))
                AddLog(new Point3(rx, root.Y + 1, rz), wood);
            else if (root.Y > 0 && Blocks.IsSolid(read(rx, root.Y - 1, rz)) && CanReplace(read(rx, root.Y, rz), growing))
            {
                if (AddLog(new Point3(rx, root.Y, rz), wood))
                    AddLog(new Point3(rx, root.Y + 1, rz), wood);
            }
        }

        // Slightly leaning stout trunk
        int leanDir = (int)(NextRng(ref rng) & 7);
        var lean = Compass8[leanDir];
        long tx = root.X, tz = root.Z;
        int kinkY = root.Y + 2 + (int)(NextRng(ref rng) % 2);
        for (int y = root.Y + 1; y <= top; y++)
        {
            if (y == kinkY)
            {
                if (lean.X != 0) { tx += lean.X; if (!AddLog(new Point3(tx, y - 1, tz), wood)) return false; }
                if (lean.Z != 0) { tz += lean.Z; if (!AddLog(new Point3(tx, y - 1, tz), wood)) return false; }
            }
            if (!AddLog(new Point3(tx, y, tz), wood)) return false;
        }

        // Wide arching limbs
        int limbs = 4;
        int az = (int)(NextRng(ref rng) & 7);
        for (int b = 0; b < limbs; b++)
        {
            Point3 cur = new(tx, top - 1 - (b & 1), tz);
            var d = Compass8[(az + b * 2) & 7];
            for (int step = 1; step <= 3; step++)
            {
                long nx = cur.X + d.X, nz = cur.Z + d.Z;
                if (Math.Abs(nx - root.X) > radius - 1 || Math.Abs(nz - root.Z) > radius - 1) break;
                int ny = cur.Y + (step == 1 ? 1 : 0);
                if (d.X != 0 && d.Z != 0)
                {
                    var br = (NextRng(ref rng) & 1) == 0 ? new Point3(nx, cur.Y, cur.Z) : new Point3(cur.X, cur.Y, nz);
                    if (!AddLog(br, wood)) break;
                }
                else if (ny > cur.Y)
                {
                    if (!AddLog(new Point3(nx, cur.Y, nz), wood)) break;
                }
                var nxt = new Point3(nx, ny, nz);
                if (!AddLog(nxt, wood)) break;
                cur = nxt;
            }
        }

        for (int i = 0; i < logs; i++)
            write(wood[i].X, wood[i].Y, wood[i].Z, fam.Log);

        // Wide domed canopy + drooping curtains of slender willow leaves
        Point3 crown = new(tx, top, tz);
        for (int dy = -1; dy <= 2; dy++)
        {
            int r = dy == 2 ? 2 : (dy == 1 ? 3 : 4);
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                float d2 = dx * dx + dz * dz;
                if (d2 > (r + 0.2f) * (r + 0.2f)) continue;
                Point3 p = new(crown.X + dx, crown.Y + dy, crown.Z + dz);
                if (!InBounds(p)) continue;
                if (read(p.X, p.Y, p.Z) == BlockType.Air)
                    write(p.X, p.Y, p.Z, fam.Leaves);
                // Mark outer skirt for long weeping curtains (3..6 blocks down)
                if (dy == -1 && d2 >= 6.5f && drops < rimDrops.Length)
                    rimDrops[drops++] = p;
            }
        }

        for (int i = 0; i < drops; i++)
        {
            Point3 start = rimDrops[i];
            if ((NextRng(ref rng) % 3) == 0) continue; // airy vertical curtain gaps so trunk & limbs show through
            int dxR = (int)(start.X - crown.X), dzR = (int)(start.Z - crown.Z);
            if (Math.Abs(dxR) >= 3 && Math.Abs(dzR) >= 3) continue; // round corners so willow drapes naturally
            int length = 2 + (int)(NextRng(ref rng) % 5); // 2..6 varied curtain lengths
            for (int h = 1; h <= length; h++)
            {
                Point3 p = new(start.X, start.Y - h, start.Z);
                if (!InBounds(p) || p.Y <= root.Y + 1) break;
                if (read(p.X, p.Y, p.Z) == BlockType.Air)
                    write(p.X, p.Y, p.Z, fam.Leaves);
                else break;
            }
        }
        return true;
    }

    private static bool BuildSpruce(
        Point3 root, ulong shape, WoodFamily fam,
        Func<long, int, long, BlockType> read, Action<long, int, long, BlockType> write, bool growing)
    {
        const int radius = 3;
        ulong rng = shape == 0 ? 0x535052554345UL : shape ^ 0x535052554345UL;
        int height = 10 + (int)(NextRng(ref rng) % 6); // 10..15 tall spire
        int top = root.Y + height;
        if (root.Y < 0 || top + 3 >= World.Height || !SupportsTree(read(root.X, root.Y, root.Z), growing))
            return false;

        for (int y = root.Y + 1; y <= top; y++)
            if (!CanReplace(read(root.X, y, root.Z), growing)) return false;

        for (int y = root.Y + 1; y <= top; y++)
            write(root.X, y, root.Z, fam.Log);

        // Drooping tiered conifer whorls tapering to a sharp spire tip
        int startY = root.Y + 3 + (int)(NextRng(ref rng) & 1);
        for (int y = startY; y <= top + 2; y++)
        {
            int distFromTop = (top + 2) - y;
            int r;
            if (distFromTop <= 1) r = 0;
            else if (distFromTop == 2) r = 1;
            else if (distFromTop % 2 == 1) r = Math.Min(radius, 1 + distFromTop / 4);
            else r = Math.Min(radius - 1, Math.Max(0, distFromTop / 5));

            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (dx == 0 && dz == 0 && y <= top) continue;
                if (Math.Abs(dx) == r && Math.Abs(dz) == r && r >= 2) continue;
                if (Math.Abs(dx) + Math.Abs(dz) > r + (r >= 2 ? 1 : 0)) continue;
                Point3 p = new(root.X + dx, y, root.Z + dz);
                if (read(p.X, p.Y, p.Z) == BlockType.Air)
                    write(p.X, p.Y, p.Z, fam.Leaves);
                // Drooping outer tips
                if (r >= 2 && (Math.Abs(dx) == r || Math.Abs(dz) == r) && (NextRng(ref rng) & 1) == 0)
                {
                    Point3 tip = new(p.X, p.Y - 1, p.Z);
                    if (tip.Y > root.Y + 2 && read(tip.X, tip.Y, tip.Z) == BlockType.Air)
                        write(tip.X, tip.Y, tip.Z, fam.Leaves);
                }
            }
        }
        return true;
    }

    private static bool BuildFir(
        Point3 root, ulong shape, WoodFamily fam,
        Func<long, int, long, BlockType> read, Action<long, int, long, BlockType> write, bool growing)
    {
        const int radius = 3;
        ulong rng = shape == 0 ? 0x464952545245UL : shape ^ 0x464952545245UL;
        int height = 10 + (int)(NextRng(ref rng) % 5); // 10..14 tall dense pyramid
        int top = root.Y + height;
        if (root.Y < 0 || top + 3 >= World.Height || !SupportsTree(read(root.X, root.Y, root.Z), growing))
            return false;

        for (int y = root.Y + 1; y <= top; y++)
            if (!CanReplace(read(root.X, y, root.Z), growing)) return false;

        for (int y = root.Y + 1; y <= top; y++)
            write(root.X, y, root.Z, fam.Log);

        // Symmetrical dense stepped pyramid showing a clean trunk base
        int startY = root.Y + 3;
        int span = Math.Max(1, top + 1 - startY);
        for (int y = startY; y <= top + 2; y++)
        {
            float frac = (float)(top + 1 - y) / span;
            int r = y >= top + 2 ? 0 : Math.Clamp((int)MathF.Ceiling(frac * radius), 1, radius);
            if (y == top + 1) r = 1;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (dx == 0 && dz == 0 && y <= top) continue;
                if (r >= 2 && Math.Abs(dx) == r && Math.Abs(dz) == r) continue;
                if (r >= 3 && Math.Abs(dx) + Math.Abs(dz) > r + 1) continue;
                if (read(root.X + dx, y, root.Z + dz) == BlockType.Air)
                    write(root.X + dx, y, root.Z + dz, fam.Leaves);
            }
        }
        return true;
    }

    private static bool BuildPine(
        Point3 root, ulong shape, WoodFamily fam,
        Func<long, int, long, BlockType> read, Action<long, int, long, BlockType> write, bool growing)
    {
        const int radius = 4;
        ulong rng = shape == 0 ? 0x50494E455452UL : shape ^ 0x50494E455452UL;
        int height = 11 + (int)(NextRng(ref rng) % 6); // 11..16 tall bare lower trunk
        int top = root.Y + height;
        if (root.Y < 0 || top + 3 >= World.Height || !SupportsTree(read(root.X, root.Y, root.Z), growing))
            return false;

        Span<Point3> wood = stackalloc Point3[48];
        int logs = 0;
        bool AddLog(Point3 p, Span<Point3> buf)
        {
            if (p.Y <= root.Y || p.Y >= World.Height - 1 || Math.Abs(p.X - root.X) > radius || Math.Abs(p.Z - root.Z) > radius)
                return false;
            if (!CanReplace(read(p.X, p.Y, p.Z), growing)) return false;
            for (int i = 0; i < logs; i++) if (buf[i] == p) return true;
            if (logs >= buf.Length) return false;
            buf[logs++] = p;
            return true;
        }

        // Tall gently wandering trunk
        long tx = root.X, tz = root.Z;
        var lean = Compass8[(int)(NextRng(ref rng) & 7)];
        int bendY = root.Y + height / 2;
        for (int y = root.Y + 1; y <= top; y++)
        {
            if (y == bendY && (NextRng(ref rng) % 3) != 0)
            {
                if (lean.X != 0) { tx += lean.X; if (!AddLog(new Point3(tx, y - 1, tz), wood)) return false; }
                if (lean.Z != 0) { tz += lean.Z; if (!AddLog(new Point3(tx, y - 1, tz), wood)) return false; }
            }
            if (!AddLog(new Point3(tx, y, tz), wood)) return false;
        }

        for (int i = 0; i < logs; i++)
            write(wood[i].X, wood[i].Y, wood[i].Z, fam.Log);

        // Tufted umbrella pads clustered near the top 30%
        int padCount = 2 + (int)(NextRng(ref rng) % 2);
        PlaceTuft(new Point3(tx, top + 1, tz), 3);
        int az = (int)(NextRng(ref rng) & 3);
        for (int p = 0; p < padCount; p++)
        {
            var d = World.FacingDirection((az + p * 2) & 3);
            int py = top - 2 - (p == 0 ? 0 : 1);
            Point3 mid = new(tx + d.X, py, tz + d.Z);
            Point3 end = new(tx + d.X * 2, py + 1, tz + d.Z * 2);
            if (CanReplace(read(mid.X, mid.Y, mid.Z), growing)) write(mid.X, mid.Y, mid.Z, fam.Log);
            if (CanReplace(read(end.X, end.Y, end.Z), growing)) write(end.X, end.Y, end.Z, fam.Log);
            PlaceTuft(end, 2);
        }
        return true;

        void PlaceTuft(Point3 ctr, int rad)
        {
            for (int dy = 0; dy <= 1; dy++)
            {
                int r = dy == 1 ? Math.Max(1, rad - 1) : rad;
                for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (dx * dx + dz * dz > r * r + 1) continue;
                    Point3 c = new(ctr.X + dx, ctr.Y + dy, ctr.Z + dz);
                    if (Math.Abs(c.X - root.X) <= radius && Math.Abs(c.Z - root.Z) <= radius && c.Y < World.Height - 1
                        && read(c.X, c.Y, c.Z) == BlockType.Air)
                        write(c.X, c.Y, c.Z, fam.Leaves);
                }
            }
        }
    }

    private static bool BuildLarch(
        Point3 root, ulong shape, WoodFamily fam,
        Func<long, int, long, BlockType> read, Action<long, int, long, BlockType> write, bool growing)
    {
        const int radius = 3;
        ulong rng = shape == 0 ? 0x4C4152434854UL : shape ^ 0x4C4152434854UL;
        int height = 9 + (int)(NextRng(ref rng) % 5); // 9..13 slender airy conifer
        int top = root.Y + height;
        if (root.Y < 0 || top + 2 >= World.Height || !SupportsTree(read(root.X, root.Y, root.Z), growing))
            return false;

        for (int y = root.Y + 1; y <= top; y++)
            if (!CanReplace(read(root.X, y, root.Z), growing)) return false;

        for (int y = root.Y + 1; y <= top; y++)
            write(root.X, y, root.Z, fam.Log);

        // Airy spaced feathery branchlets so reddish-cinnamon bark peeks through
        int startY = root.Y + 3;
        for (int y = startY; y <= top + 1; y += 2)
        {
            int distTop = (top + 1) - y;
            int r = distTop <= 1 ? 1 : (distTop <= 4 ? 2 : radius);
            int rot = ((y - startY) / 2) & 1;
            for (int d = 0; d < 4; d++)
            {
                var dir = World.FacingDirection(d);
                int armLen = Math.Max(1, r - ((d & 1) == rot ? 0 : 1));
                for (int step = 1; step <= armLen; step++)
                {
                    Point3 p = new(root.X + dir.X * step, y, root.Z + dir.Z * step);
                    if (read(p.X, p.Y, p.Z) == BlockType.Air)
                        write(p.X, p.Y, p.Z, fam.Leaves);
                    if (step == 1 && y + 1 <= top + 1 && read(p.X, p.Y + 1, p.Z) == BlockType.Air && (NextRng(ref rng) % 3) != 0)
                        write(p.X, p.Y + 1, p.Z, fam.Leaves);
                }
            }
        }
        if (read(root.X, top + 1, root.Z) == BlockType.Air)
            write(root.X, top + 1, root.Z, fam.Leaves);
        return true;
    }
}
