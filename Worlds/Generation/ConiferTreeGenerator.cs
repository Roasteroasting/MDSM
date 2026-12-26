using System;

namespace MDSM.Worlds;

/// <summary>
/// Conifer procedural tree builders (spruce, fir, pine, larch).
/// </summary>
internal static class ConiferTreeGenerator
{
    internal static bool BuildSpruce(
        Point3 root, ulong shape, WoodFamily fam,
        Func<long, int, long, BlockType> read, Action<long, int, long, BlockType> write, bool growing)
    {
        const int radius = 3;
        ulong rng = shape == 0 ? 0x535052554345UL : shape ^ 0x535052554345UL;
        int height = 10 + (int)(TreeBuilder.NextRng(ref rng) % 6); // 10..15 tall spire
        int top = root.Y + height;
        if (root.Y < 0 || top + 3 >= World.Height || !TreeBuilder.SupportsTree(read(root.X, root.Y, root.Z), growing))
            return false;

        for (int y = root.Y + 1; y <= top; y++)
            if (!TreeBuilder.CanReplace(read(root.X, y, root.Z), growing)) return false;

        for (int y = root.Y + 1; y <= top; y++)
            write(root.X, y, root.Z, fam.Log);

        // Drooping tiered conifer whorls tapering to a sharp spire tip
        int startY = root.Y + 3 + (int)(TreeBuilder.NextRng(ref rng) & 1);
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
                if (r >= 2 && (Math.Abs(dx) == r || Math.Abs(dz) == r) && (TreeBuilder.NextRng(ref rng) & 1) == 0)
                {
                    Point3 tip = new(p.X, p.Y - 1, p.Z);
                    if (tip.Y > root.Y + 2 && read(tip.X, tip.Y, tip.Z) == BlockType.Air)
                        write(tip.X, tip.Y, tip.Z, fam.Leaves);
                }
            }
        }
        return true;
    }

    internal static bool BuildFir(
        Point3 root, ulong shape, WoodFamily fam,
        Func<long, int, long, BlockType> read, Action<long, int, long, BlockType> write, bool growing)
    {
        const int radius = 3;
        ulong rng = shape == 0 ? 0x464952545245UL : shape ^ 0x464952545245UL;
        int height = 10 + (int)(TreeBuilder.NextRng(ref rng) % 5); // 10..14 tall dense pyramid
        int top = root.Y + height;
        if (root.Y < 0 || top + 3 >= World.Height || !TreeBuilder.SupportsTree(read(root.X, root.Y, root.Z), growing))
            return false;

        for (int y = root.Y + 1; y <= top; y++)
            if (!TreeBuilder.CanReplace(read(root.X, y, root.Z), growing)) return false;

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

    internal static bool BuildPine(
        Point3 root, ulong shape, WoodFamily fam,
        Func<long, int, long, BlockType> read, Action<long, int, long, BlockType> write, bool growing)
    {
        const int radius = 4;
        ulong rng = shape == 0 ? 0x50494E455452UL : shape ^ 0x50494E455452UL;
        int height = 11 + (int)(TreeBuilder.NextRng(ref rng) % 6); // 11..16 tall bare lower trunk
        int top = root.Y + height;
        if (root.Y < 0 || top + 3 >= World.Height || !TreeBuilder.SupportsTree(read(root.X, root.Y, root.Z), growing))
            return false;

        Span<Point3> wood = stackalloc Point3[48];
        int logs = 0;
        bool AddLog(Point3 p, Span<Point3> buf)
        {
            if (p.Y <= root.Y || p.Y >= World.Height - 1 || Math.Abs(p.X - root.X) > radius || Math.Abs(p.Z - root.Z) > radius)
                return false;
            if (!TreeBuilder.CanReplace(read(p.X, p.Y, p.Z), growing)) return false;
            for (int i = 0; i < logs; i++) if (buf[i] == p) return true;
            if (logs >= buf.Length) return false;
            buf[logs++] = p;
            return true;
        }

        // Tall gently wandering trunk
        long tx = root.X, tz = root.Z;
        var lean = TreeBuilder.Compass8[(int)(TreeBuilder.NextRng(ref rng) & 7)];
        int bendY = root.Y + height / 2;
        for (int y = root.Y + 1; y <= top; y++)
        {
            if (y == bendY && (TreeBuilder.NextRng(ref rng) % 3) != 0)
            {
                if (lean.X != 0) { tx += lean.X; if (!AddLog(new Point3(tx, y - 1, tz), wood)) return false; }
                if (lean.Z != 0) { tz += lean.Z; if (!AddLog(new Point3(tx, y - 1, tz), wood)) return false; }
            }
            if (!AddLog(new Point3(tx, y, tz), wood)) return false;
        }

        for (int i = 0; i < logs; i++)
            write(wood[i].X, wood[i].Y, wood[i].Z, fam.Log);

        // Tufted umbrella pads clustered near the top 30%
        int padCount = 2 + (int)(TreeBuilder.NextRng(ref rng) % 2);
        PlaceTuft(new Point3(tx, top + 1, tz), 3);
        int az = (int)(TreeBuilder.NextRng(ref rng) & 3);
        for (int p = 0; p < padCount; p++)
        {
            var d = World.FacingDirection((az + p * 2) & 3);
            int py = top - 2 - (p == 0 ? 0 : 1);
            Point3 mid = new(tx + d.X, py, tz + d.Z);
            Point3 end = new(tx + d.X * 2, py + 1, tz + d.Z * 2);
            if (TreeBuilder.CanReplace(read(mid.X, mid.Y, mid.Z), growing)) write(mid.X, mid.Y, mid.Z, fam.Log);
            if (TreeBuilder.CanReplace(read(end.X, end.Y, end.Z), growing)) write(end.X, end.Y, end.Z, fam.Log);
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

    internal static bool BuildLarch(
        Point3 root, ulong shape, WoodFamily fam,
        Func<long, int, long, BlockType> read, Action<long, int, long, BlockType> write, bool growing)
    {
        const int radius = 3;
        ulong rng = shape == 0 ? 0x4C4152434854UL : shape ^ 0x4C4152434854UL;
        int height = 9 + (int)(TreeBuilder.NextRng(ref rng) % 5); // 9..13 slender airy conifer
        int top = root.Y + height;
        if (root.Y < 0 || top + 2 >= World.Height || !TreeBuilder.SupportsTree(read(root.X, root.Y, root.Z), growing))
            return false;

        for (int y = root.Y + 1; y <= top; y++)
            if (!TreeBuilder.CanReplace(read(root.X, y, root.Z), growing)) return false;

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
                    if (step == 1 && y + 1 <= top + 1 && read(p.X, p.Y + 1, p.Z) == BlockType.Air && (TreeBuilder.NextRng(ref rng) % 3) != 0)
                        write(p.X, p.Y + 1, p.Z, fam.Leaves);
                }
            }
        }
        if (read(root.X, top + 1, root.Z) == BlockType.Air)
            write(root.X, top + 1, root.Z, fam.Leaves);
        return true;
    }
}
