using System;

namespace MDSM.Worlds;

/// <summary>
/// Procedural willow tree generator with buttress roots, arching limbs, and weeping curtains.
/// </summary>
internal static class WillowTreeGenerator
{
    internal static bool BuildWillow(
        Point3 root, ulong shape, WoodFamily fam,
        Func<long, int, long, BlockType> read, Action<long, int, long, BlockType> write, bool growing)
    {
        const int radius = 5;
        ulong rng = shape == 0 ? 0xA5A5A5A55A5A5A5AUL : shape ^ 0x57494C4C4F57UL;
        int height = 7 + (int)(TreeBuilder.NextRng(ref rng) % 3); // 7..9
        int top = root.Y + height;
        if (root.Y < 0 || top + 4 >= World.Height || !TreeBuilder.SupportsTree(read(root.X, root.Y, root.Z), growing))
            return false;

        Span<Point3> wood = stackalloc Point3[96];
        Span<Point3> rimDrops = stackalloc Point3[64];
        int logs = 0, drops = 0;

        bool AddLog(Point3 p, Span<Point3> buf) =>
            TreeBuilder.AddLog(root, p, radius, buf, ref logs, read, growing);

        // Gnarled buttress roots
        for (int r = 0; r < 4; r++)
        {
            if ((TreeBuilder.NextRng(ref rng) % 4) == 0) continue;
            var d = World.FacingDirection(r);
            long rx = root.X + d.X, rz = root.Z + d.Z;
            if (Blocks.IsSolid(read(rx, root.Y, rz)))
                AddLog(new Point3(rx, root.Y + 1, rz), wood);
            else if (root.Y > 0 && Blocks.IsSolid(read(rx, root.Y - 1, rz)) && TreeBuilder.CanReplace(read(rx, root.Y, rz), growing))
            {
                if (AddLog(new Point3(rx, root.Y, rz), wood))
                    AddLog(new Point3(rx, root.Y + 1, rz), wood);
            }
        }

        // Slightly leaning stout trunk
        int leanDir = (int)(TreeBuilder.NextRng(ref rng) & 7);
        var lean = TreeBuilder.Compass8[leanDir];
        long tx = root.X, tz = root.Z;
        int kinkY = root.Y + 2 + (int)(TreeBuilder.NextRng(ref rng) % 2);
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
        int az = (int)(TreeBuilder.NextRng(ref rng) & 7);
        for (int b = 0; b < limbs; b++)
        {
            Point3 cur = new(tx, top - 1 - (b & 1), tz);
            var d = TreeBuilder.Compass8[(az + b * 2) & 7];
            for (int step = 1; step <= 3; step++)
            {
                long nx = cur.X + d.X, nz = cur.Z + d.Z;
                if (Math.Abs(nx - root.X) > radius - 1 || Math.Abs(nz - root.Z) > radius - 1) break;
                int ny = cur.Y + (step == 1 ? 1 : 0);
                if (d.X != 0 && d.Z != 0)
                {
                    var br = (TreeBuilder.NextRng(ref rng) & 1) == 0 ? new Point3(nx, cur.Y, cur.Z) : new Point3(cur.X, cur.Y, nz);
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
                if (!TreeBuilder.InBounds(root, p, radius)) continue;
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
            if ((TreeBuilder.NextRng(ref rng) % 3) == 0) continue; // airy vertical curtain gaps so trunk & limbs show through
            int dxR = (int)(start.X - crown.X), dzR = (int)(start.Z - crown.Z);
            if (Math.Abs(dxR) >= 3 && Math.Abs(dzR) >= 3) continue; // round corners so willow drapes naturally
            int length = 2 + (int)(TreeBuilder.NextRng(ref rng) % 5); // 2..6 varied curtain lengths
            for (int h = 1; h <= length; h++)
            {
                Point3 p = new(start.X, start.Y - h, start.Z);
                if (!TreeBuilder.InBounds(root, p, radius) || p.Y <= root.Y + 1) break;
                if (read(p.X, p.Y, p.Z) == BlockType.Air)
                    write(p.X, p.Y, p.Z, fam.Leaves);
                else break;
            }
        }
        return true;
    }
}
