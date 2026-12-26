using System;

namespace MDSM.Worlds;

/// <summary>
/// Shared 64-bit-coordinate helpers for procedural tree generators.
/// </summary>
internal static class TreeBuilder
{
    internal static readonly (int X, int Z)[] Compass8 =
    {
        (1, 0), (1, 1), (0, 1), (-1, 1),
        (-1, 0), (-1, -1), (0, -1), (1, -1)
    };

    internal static ulong NextRng(ref ulong rng)
    {
        rng ^= rng >> 12;
        rng ^= rng << 25;
        rng ^= rng >> 27;
        return rng * 0x2545F4914F6CDD1DUL;
    }

    internal static bool CanReplace(BlockType existing, bool growing) =>
        existing == BlockType.Air
        || existing == BlockType.Snow
        || WoodContent.IsLeaves(existing)
        || (growing && WoodContent.IsSapling(existing));

    internal static bool CanReplaceStrict(BlockType existing) =>
        existing == BlockType.Air || existing == BlockType.Snow;

    internal static bool SupportsTree(BlockType ground, bool growing) =>
        Blocks.SupportsPlant(ground, growing ? BlockType.Sapling : BlockType.TallGrass);

    internal static bool InBounds(Point3 root, Point3 p, int radius) =>
        p.Y >= root.Y && p.Y < World.Height - 1
        && Math.Abs(p.X - root.X) <= radius
        && Math.Abs(p.Z - root.Z) <= radius;

    internal static bool AddLog(
        Point3 root,
        Point3 p,
        int radius,
        Span<Point3> buf,
        ref int logs,
        Func<long, int, long, BlockType> read,
        bool growing,
        bool allowLeaves = true,
        Func<BlockType, bool> extraReplaceable = null)
    {
        if (!InBounds(root, p, radius)) return false;
        for (int i = 0; i < logs; i++)
            if (buf[i] == p) return true;
        if (logs >= buf.Length) return false;
        BlockType existing = read(p.X, p.Y, p.Z);
        bool ok = existing == BlockType.Air
            || existing == BlockType.Snow
            || (allowLeaves && WoodContent.IsLeaves(existing))
            || (growing && WoodContent.IsSapling(existing))
            || (extraReplaceable != null && extraReplaceable(existing));
        if (!ok) return false;
        buf[logs++] = p;
        return true;
    }
}
