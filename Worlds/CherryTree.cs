using System;

namespace MDSM.Worlds;

internal static class CherryTree
{
    internal const int Radius = 5;

    private static readonly (int X, int Z)[] Compass8 =
    {
        (1, 0), (1, 1), (0, 1), (-1, 1),
        (-1, 0), (-1, -1), (0, -1), (1, -1)
    };

    internal static bool TryPlace(Point3 root, ulong shape, Func<long, int, long, BlockType> read, Action<long, int, long, BlockType> write, bool growing = false)
    {
        int height = 7 + (int)(shape % 3); // 7..9 blocks to main crown split
        int top = root.Y + height;
        if (root.Y < 0 || top + 5 >= World.Height || !Blocks.SupportsPlant(read(root.X, root.Y, root.Z), growing ? BlockType.Sapling : BlockType.TallGrass))
            return false;

        ulong rng = shape == 0 ? 0x517cc1b727220a95UL : shape ^ 0x434845525259UL;
        ulong Next()
        {
            rng ^= rng >> 12;
            rng ^= rng << 25;
            rng ^= rng >> 27;
            return rng * 0x2545F4914F6CDD1DUL;
        }

        Span<Point3> wood = stackalloc Point3[96];
        Span<Point3> clusterCenters = stackalloc Point3[6];
        Span<int> clusterRadii = stackalloc int[6];
        int logs = 0, clusters = 0;

        bool InBounds(Point3 p) =>
            p.Y >= root.Y && p.Y < World.Height - 1 &&
            Math.Abs(p.X - root.X) <= Radius && Math.Abs(p.Z - root.Z) <= Radius;

        bool AddLog(Point3 p, Span<Point3> buf)
        {
            if (!InBounds(p)) return false;
            for (int i = 0; i < logs; i++)
                if (buf[i] == p) return true;
            if (logs >= buf.Length) return false;
            BlockType existing = read(p.X, p.Y, p.Z);
            if (existing != BlockType.Air && existing != BlockType.Snow && !CherryContent.IsAnyLeaves(existing) && !(growing && WoodContent.IsSapling(existing)))
                return false;
            buf[logs++] = p;
            return true;
        }

        // Flared asymmetric buttress roots (3..4 roots grounded safely on slopes).
        int rootStart = (int)(Next() & 3);
        int rootCount = 3 + (int)(Next() & 1);
        for (int r = 0; r < rootCount; r++)
        {
            var d = World.FacingDirection((rootStart + r) & 3);
            long rx = root.X + d.X, rz = root.Z + d.Z;
            BlockType gAt = read(rx, root.Y, rz);
            BlockType bAt = root.Y > 0 ? read(rx, root.Y - 1, rz) : BlockType.Air;
            if (Blocks.IsSolid(gAt) && !Blocks.Soil(gAt))
            {
                AddLog(new Point3(rx, root.Y + 1, rz), wood);
                if ((Next() & 1) == 0) AddLog(new Point3(rx, root.Y + 2, rz), wood);
            }
            else if (Blocks.IsSolid(bAt) && (gAt == BlockType.Air || gAt == BlockType.Snow))
            {
                if (AddLog(new Point3(rx, root.Y, rz), wood))
                    AddLog(new Point3(rx, root.Y + 1, rz), wood);
            }
        }

        // Taller gently leaning/curved trunk.
        int leanDir = (int)(Next() & 7);
        var lean = Compass8[leanDir];
        int kink1Y = root.Y + 2 + (int)(Next() & 1);
        int kink2Y = height >= 8 ? root.Y + 5 + (int)(Next() & 1) : int.MaxValue;
        long tx = root.X, tz = root.Z;
        Span<Point3> spine = stackalloc Point3[12];
        int spineLen = 0;

        for (int y = root.Y + 1; y <= top; y++)
        {
            if (y == kink1Y)
            {
                if (lean.X != 0 && Math.Abs(tx + lean.X - root.X) <= 2)
                {
                    tx += lean.X;
                    if (!AddLog(new Point3(tx, y - 1, tz), wood)) return false;
                }
                if (lean.Z != 0 && Math.Abs(tz + lean.Z - root.Z) <= 2)
                {
                    tz += lean.Z;
                    if (!AddLog(new Point3(tx, y - 1, tz), wood)) return false;
                }
            }
            else if (y == kink2Y && (Next() & 1) == 0)
            {
                var d = Compass8[(leanDir + ((Next() & 1) == 0 ? 1 : 7)) & 7];
                if (d.X != 0 && Math.Abs(tx + d.X - root.X) <= 2)
                {
                    tx += d.X;
                    if (!AddLog(new Point3(tx, y - 1, tz), wood)) return false;
                }
                if (d.Z != 0 && Math.Abs(tz + d.Z - root.Z) <= 2)
                {
                    tz += d.Z;
                    if (!AddLog(new Point3(tx, y - 1, tz), wood)) return false;
                }
            }
            var tp = new Point3(tx, y, tz);
            if (!AddLog(tp, wood)) return false;
            if (spineLen < spine.Length) spine[spineLen++] = tp;
        }

        // Upper crown blossom cluster centered above trunk top.
        Point3 crownTop = spine[spineLen - 1];
        clusterCenters[clusters] = crownTop + new Point3(0, 1, 0);
        clusterRadii[clusters++] = 2 + (int)(Next() & 1);

        // 3..4 visible spreading wooden branches framing the pink canopy underside.
        int branches = 3 + (int)(Next() & 1);
        int baseAz = (int)(Next() & 7);
        for (int b = 0; b < branches; b++)
        {
            int startIdx = Math.Clamp(spineLen - 3 + (b & 1), 3, spineLen - 1);
            Point3 start = spine[startIdx];
            int dirIdx = (baseAz + (b * 8) / branches + (int)(Next() & 1)) & 7;
            var d = Compass8[dirIdx];
            int reach = 2 + (int)(Next() % 2); // 2..3 horizontal steps (cluster extends another 2 -> fits ±5)
            Point3 cur = start;
            for (int step = 1; step <= reach; step++)
            {
                int nx = (int)cur.X + d.X;
                int nz = (int)cur.Z + d.Z;
                bool rise = step == 1 || (Next() & 1) == 0;
                int ny = cur.Y + (rise ? 1 : 0);
                if (Math.Abs(nx - root.X) > Radius - 2 || Math.Abs(nz - root.Z) > Radius - 2) break;
                if (d.X != 0 && d.Z != 0)
                {
                    var bridge = (Next() & 1) == 0 ? new Point3(nx, cur.Y, cur.Z) : new Point3(cur.X, cur.Y, nz);
                    if (!AddLog(bridge, wood)) break;
                }
                else if (rise)
                {
                    var horiz = new Point3(nx, cur.Y, nz);
                    if (!AddLog(horiz, wood)) break;
                }
                var next = new Point3(nx, ny, nz);
                if (!AddLog(next, wood)) break;
                cur = next;
            }
            if (cur != start && clusters < clusterCenters.Length)
            {
                clusterCenters[clusters] = cur + new Point3(0, 1, 0);
                clusterRadii[clusters++] = 2;
            }
        }

        // Commit validated trunk & branches using Cherry Wood logs.
        BlockType cherryLog = WoodContent.Family(WoodSpecies.Cherry).Log;
        for (int i = 0; i < logs; i++)
            write(wood[i].X, wood[i].Y, wood[i].Z, cherryLog);

        // Write lush overlapping rounded blossom clusters with gentle draping outer fringes.
        int minLeafY = root.Y + 5;
        for (int c = 0; c < clusters; c++)
        {
            Point3 center = clusterCenters[c];
            int rad = clusterRadii[c];
            for (int dy = -1; dy <= 1; dy++)
            for (int dz = -rad; dz <= rad; dz++)
            for (int dx = -rad; dx <= rad; dx++)
            {
                int manh = Math.Abs(dx) + Math.Abs(dz);
                int maxXZ = dy == 1 ? rad : rad + 1;
                if (manh > maxXZ + (rad >= 3 ? 0 : 0) && (Math.Abs(dx) == rad && Math.Abs(dz) == rad)) continue;
                if (dy == 1 && manh > rad + (rad >= 3 ? 1 : 0)) continue;
                if (dy == -1 && dx == 0 && dz == 0) continue;

                Point3 p = new(center.X + dx, center.Y + dy, center.Z + dz);
                if (!InBounds(p) || p.Y < minLeafY) continue;
                if (read(p.X, p.Y, p.Z) == BlockType.Air)
                    write(p.X, p.Y, p.Z, CherryContent.Leaves);

                // Draping blossom petal fringes hanging 1..2 blocks down on scattered outer rim columns.
                bool outer = Math.Max(Math.Abs(dx), Math.Abs(dz)) == rad && manh >= rad;
                if (dy == -1 && outer && (Next() % 3) == 0)
                {
                    int hang = 1 + (int)(Next() & 1);
                    for (int h = 1; h <= hang; h++)
                    {
                        var dp = new Point3(p.X, p.Y - h, p.Z);
                        if (!InBounds(dp) || dp.Y < minLeafY) break;
                        if (read(dp.X, dp.Y, dp.Z) == BlockType.Air)
                            write(dp.X, dp.Y, dp.Z, CherryContent.Leaves);
                        else break;
                    }
                }
            }
        }
        return true;
    }
}
