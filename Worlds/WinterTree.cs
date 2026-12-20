using System;

namespace MDSM.Worlds;

internal static class WinterTree
{
    internal const int Radius = 4;

    private static readonly (int X, int Z)[] Compass8 =
    {
        (1, 0), (1, 1), (0, 1), (-1, 1),
        (-1, 0), (-1, -1), (0, -1), (1, -1)
    };

    internal static bool TryPlace(Point3 root, ulong shape, Func<long, int, long, BlockType> read, Action<long, int, long, BlockType> write, BlockType logBlock = BlockType.WoodLog, BlockType leafBlock = BlockType.Leaves)
    {
        int height = 8 + (int)(shape % 5); // 8..12 blocks tall
        int top = root.Y + height;
        if (root.Y < 0 || top + 2 >= World.Height || read(root.X, root.Y, root.Z) != BlockType.Grass) return false;

        ulong rng = shape == 0 ? 0x9e3779b97f4a7c15UL : shape;
        ulong Next()
        {
            rng ^= rng >> 12;
            rng ^= rng << 25;
            rng ^= rng >> 27;
            return rng * 0x2545F4914F6CDD1DUL;
        }

        Span<Point3> wood = stackalloc Point3[96];
        Span<Point3> leaves = stackalloc Point3[4];
        Span<Point3> snowCandidates = stackalloc Point3[48];
        int logs = 0, foliage = 0, snowCount = 0;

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
            if (existing != BlockType.Air && existing != BlockType.Snow) return false;
            buf[logs++] = p;
            return true;
        }

        // Flared grounded buttress roots (2..4 asymmetric roots, never floating on slopes).
        int rootDirStart = (int)(Next() & 3);
        int rootCount = 2 + (int)(Next() % 3);
        for (int r = 0; r < rootCount; r++)
        {
            int dirIdx = (rootDirStart + r + (r == 2 ? (int)(Next() & 1) : 0)) & 3;
            var d = World.FacingDirection(dirIdx);
            long rx = root.X + d.X, rz = root.Z + d.Z;
            BlockType groundAt = read(rx, root.Y, rz);
            BlockType belowAt = root.Y > 0 ? read(rx, root.Y - 1, rz) : BlockType.Air;
            if (Blocks.IsSolid(groundAt))
            {
                AddLog(new Point3(rx, root.Y + 1, rz), wood);
                if ((Next() & 3) == 0) AddLog(new Point3(rx, root.Y + 2, rz), wood);
            }
            else if (Blocks.IsSolid(belowAt) && (groundAt == BlockType.Air || groundAt == BlockType.Snow))
            {
                if (AddLog(new Point3(rx, root.Y, rz), wood))
                    AddLog(new Point3(rx, root.Y + 1, rz), wood);
            }
        }

        // Organic slightly leaning/curved trunk (continuous elbows, never disconnected).
        int leanDir = (int)(Next() & 7);
        var lean = Compass8[leanDir];
        int kink1Y = root.Y + 3 + (int)(Next() & 1);
        int kink2Y = height >= 10 ? root.Y + 6 + (int)(Next() & 1) : int.MaxValue;
        long tx = root.X, tz = root.Z;
        Span<Point3> trunkSpine = stackalloc Point3[16];
        int spineLen = 0;

        for (int y = root.Y + 1; y <= top; y++)
        {
            if (y == kink1Y && (Next() % 5) != 0)
            {
                // Connected elbow step before rising.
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
                int driftIdx = (leanDir + ((Next() & 1) == 0 ? 1 : 7)) & 7;
                var d = Compass8[driftIdx];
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
            if (spineLen < trunkSpine.Length) trunkSpine[spineLen++] = tp;
        }

        // Multi-tiered reaching primary branches with secondary forked twigs.
        int primaryCount = 3 + (int)(Next() % 3); // 3..5 limbs
        int baseAzimuth = (int)(Next() & 7);
        for (int b = 0; b < primaryCount; b++)
        {
            int tierMin = Math.Max(0, 3);
            int tierMax = Math.Max(tierMin, spineLen - 2);
            int tierIdx = spineLen > 4
                ? tierMin + ((b * (tierMax - tierMin + 1)) / primaryCount)
                : Math.Max(0, spineLen - 2);
            tierIdx = Math.Clamp(tierIdx, 0, Math.Max(0, spineLen - 1));
            Point3 start = trunkSpine[tierIdx];

            int dirIdx = (baseAzimuth + (b * 8) / primaryCount + (int)(Next() & 1)) & 7;
            var d = Compass8[dirIdx];
            int reach = b < primaryCount - 1 ? 2 + (int)(Next() % 3) : 2 + (int)(Next() & 1); // 2..4 blocks

            Point3 cur = start;
            Point3 mid = start;
            bool climbed = false;
            for (int step = 1; step <= reach; step++)
            {
                int nx = (int)cur.X + d.X;
                int nz = (int)cur.Z + d.Z;
                int ny = cur.Y;
                if (Math.Abs(nx - root.X) > Radius || Math.Abs(nz - root.Z) > Radius) break;
                // Keep limbs gnarly and face-connected (no floating diagonal corner-only blocks).
                bool climb = step >= 2 && (step == 2 || (Next() % 3) != 0);
                if (climb)
                {
                    ny++;
                    climbed = true;
                }
                if (d.X != 0 && d.Z != 0)
                {
                    // Face-adjacent bridge before diagonal move.
                    var bridge = (Next() & 1) == 0 ? new Point3(nx, cur.Y, cur.Z) : new Point3(cur.X, cur.Y, nz);
                    if (!AddLog(bridge, wood)) break;
                    if (cur.Y >= root.Y + 4 && snowCount < snowCandidates.Length)
                        snowCandidates[snowCount++] = bridge;
                }
                else if (climb)
                {
                    // Face-adjacent horizontal anchor before stepping up.
                    var horiz = new Point3(nx, cur.Y, nz);
                    if (!AddLog(horiz, wood)) break;
                    if (cur.Y >= root.Y + 4 && snowCount < snowCandidates.Length)
                        snowCandidates[snowCount++] = horiz;
                }
                var next = new Point3(nx, ny, nz);
                if (!AddLog(next, wood)) break;
                if (ny >= root.Y + 4 && snowCount < snowCandidates.Length && ny == cur.Y)
                    snowCandidates[snowCount++] = next;
                cur = next;
                if (step == 2) mid = cur;
            }
            if (!climbed && cur != start)
            {
                var tipUp = cur + new Point3(0, 1, 0);
                if (AddLog(tipUp, wood)) cur = tipUp;
            }

            // Secondary fork twig branching off mid-bough at an angle and upward (face-connected).
            if (mid != start && mid != cur && (Next() & 1) == 0)
            {
                var fd = World.FacingDirection((dirIdx / 2 + ((Next() & 1) == 0 ? 1 : 3)) & 3);
                var fork1 = new Point3(mid.X + fd.X, mid.Y, mid.Z + fd.Z);
                if (AddLog(fork1, wood))
                {
                    if (fork1.Y >= root.Y + 4 && snowCount < snowCandidates.Length)
                        snowCandidates[snowCount++] = fork1;
                    var forkTip = fork1 + new Point3(0, 1, 0);
                    if ((Next() & 1) == 0 && AddLog(forkTip, wood) && foliage < leaves.Length && (Next() % 3) == 0)
                        leaves[foliage++] = forkTip + new Point3(0, 1, 0);
                }
            }

            // Sparse individual frost-dusted leaf clusters at occasional branch tips (max 4 total).
            if (cur != start && foliage < leaves.Length && (Next() % 3) == 0)
                leaves[foliage++] = cur + new Point3(0, 1, 0);
        }

        // Asymmetric forked crown (2..3 sweeping upper prongs, face-connected).
        if (spineLen > 0)
        {
            Point3 crownBase = trunkSpine[spineLen - 1];
            int prongs = 2 + (int)(Next() & 1);
            int crownAz = (int)(Next() & 3);
            for (int c = 0; c < prongs; c++)
            {
                var cd = World.FacingDirection((crownAz + c + (c == 2 ? 1 : 0)) & 3);
                var p1 = new Point3(crownBase.X + cd.X, crownBase.Y, crownBase.Z + cd.Z);
                if (!AddLog(p1, wood)) continue;
                if (p1.Y >= root.Y + 4 && snowCount < snowCandidates.Length)
                    snowCandidates[snowCount++] = p1;
                if (c == 0 || (Next() & 1) == 0)
                {
                    var p2 = p1 + new Point3(0, 1, 0);
                    if (AddLog(p2, wood) && foliage < leaves.Length && (Next() & 3) == 0)
                        leaves[foliage++] = p2 + new Point3(0, 1, 0);
                }
            }
        }

        // Commit validated logs.
        for (int i = 0; i < logs; i++)
            write(wood[i].X, wood[i].Y, wood[i].Z, logBlock);

        // Commit sparse leaves.
        for (int i = 0; i < foliage; i++)
        {
            var lp = leaves[i];
            if (InBounds(lp) && read(lp.X, lp.Y, lp.Z) == BlockType.Air)
                write(lp.X, lp.Y, lp.Z, leafBlock);
        }

        // Snow caps on ~65% of exposed horizontal upper bough logs.
        for (int i = 0; i < snowCount; i++)
        {
            var sp = snowCandidates[i];
            var above = sp + new Point3(0, 1, 0);
            if (!InBounds(above) || (Next() % 100) >= 65) continue;
            if (read(above.X, above.Y, above.Z) == BlockType.Air)
                write(above.X, above.Y, above.Z, BlockType.Snow);
        }
        return true;
    }
}
