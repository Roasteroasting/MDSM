using Microsoft.Xna.Framework;
using MDSM.Audio;

namespace MDSM.Worlds;

public sealed partial class World
{
    public static (int Width, int Length) RugDimensions(BlockType block)
    {
        if (block == WildlifeContent.BearskinRug || block == WildlifeContent.TigerskinRug) return (2, 3);
        if (block == WildlifeContent.WolfskinRug) return (2, 2);
        if (block == WildlifeContent.CoyoteskinRug || block == WildlifeContent.FoxskinRug) return (1, 2);
        return (1, 1);
    }

    public static Point3 RugOffset(byte facing, int u, int v) => (facing & 3) switch
    {
        0 => new(u, 0, v),
        1 => new(-v, 0, u),
        2 => new(-u, 0, -v),
        _ => new(v, 0, -u)
    };

    internal bool TryGetRugAnchor(Point3 cell, BlockType block, out Point3 anchor, out byte facing, out int u, out int v)
    {
        anchor = cell; facing = 0; u = 0; v = 0;
        if (!WildlifeContent.IsRug(block)) return false;
        StructureState s = Structure(cell);
        if (s.Support.Y != 0) return false; // Legacy 1x1 rug
        (int w, int l) = RugDimensions(block);
        if (s.Support.X < 0 || s.Support.X >= w || s.Support.Z < 0 || s.Support.Z >= l) return false;
        u = (int)s.Support.X;
        v = (int)s.Support.Z;
        facing = (byte)(s.Facing & 3);
        Point3 off = RugOffset(facing, u, v);
        anchor = new(cell.X - off.X, cell.Y, cell.Z - off.Z);
        return true;
    }

    private bool _rugEdit;

    public bool PlaceRug(Point3 anchor, BlockType block, byte facing, BoundingBox player, Point3? support = null)
    {
        if (!WildlifeContent.IsRug(block)) return false;
        if (support is { Y: > 0 }) return false;
        (int width, int length) = RugDimensions(block);
        byte dir = (byte)(facing & 3);
        if (Structures.Count + width * length > 65536) return false;
        for (int v = 0; v < length; v++)
        for (int u = 0; u < width; u++)
        {
            Point3 off = RugOffset(dir, u, v);
            Point3 p = new(anchor.X + off.X, anchor.Y, anchor.Z + off.Z);
            if (!Contains(p.X, p.Y, p.Z)
                || !Blocks.ReplaceableBySolid(GetBlock(p.X, p.Y, p.Z))
                || !SupportsVoxelTop(new(p.X, p.Y - 1, p.Z))
                || Overlaps(new(LocalPosition(p), LocalPosition(p) + new Vector3(1f, 1f / 16f, 1f)), player)
                || PlacementBlockedByMobs(p, block)
                || Gravity.Intersects(LocalBounds(p)))
                return false;
        }
        _rugEdit = true;
        int placed = 0;
        try
        {
            for (int v = 0; v < length; v++)
            for (int u = 0; u < width; u++)
            {
                Point3 off = RugOffset(dir, u, v);
                Point3 p = new(anchor.X + off.X, anchor.Y, anchor.Z + off.Z);
                if (!SetBlock(p.X, p.Y, p.Z, block))
                {
                    int rolled = 0;
                    for (int rv = 0; rv < length && rolled < placed; rv++)
                    for (int ru = 0; ru < width && rolled < placed; ru++, rolled++)
                    {
                        Point3 ro = RugOffset(dir, ru, rv);
                        Point3 rp = new(anchor.X + ro.X, anchor.Y, anchor.Z + ro.Z);
                        SetBlock(rp.X, rp.Y, rp.Z, BlockType.Air);
                        Structures.Remove(rp);
                    }
                    return false;
                }
                Structures[p] = new(p, dir, false, new(u, 0, v));
                placed++;
            }
        }
        finally { _rugEdit = false; }
        for (int v = 0; v < length; v++)
        for (int u = 0; u < width; u++)
        {
            Point3 off = RugOffset(dir, u, v);
            DirtyDetail(new(anchor.X + off.X, anchor.Y, anchor.Z + off.Z));
        }
        Sounds?.Block(SoundKind.Place, block, Center(anchor));
        return true;
    }

    private void RugChanged(Point3 cell, BlockType previous, BlockType next)
    {
        if (!_rugEdit && WildlifeContent.IsRug(previous)
            && TryGetRugAnchor(cell, previous, out Point3 anchor, out byte facing, out _, out _))
        {
            (int w, int l) = RugDimensions(previous);
            _rugEdit = true;
            try
            {
                for (int v = 0; v < l; v++)
                for (int u = 0; u < w; u++)
                {
                    Point3 off = RugOffset(facing, u, v);
                    Point3 sib = new(anchor.X + off.X, anchor.Y, anchor.Z + off.Z);
                    if (sib == cell) continue;
                    if (GetBlock(sib.X, sib.Y, sib.Z) == previous
                        && TryGetRugAnchor(sib, previous, out Point3 sibAnchor, out _, out _, out _)
                        && sibAnchor == anchor)
                    {
                        SetBlock(sib.X, sib.Y, sib.Z, BlockType.Air);
                        Structures.Remove(sib);
                    }
                }
            }
            finally { _rugEdit = false; }
        }
        if (WildlifeContent.IsRug(previous) && !WildlifeContent.IsRug(next))
            Structures.Remove(cell);
        if (!SupportsVoxelTop(cell) && WildlifeContent.IsRug(GetBlock(cell.X, cell.Y + 1, cell.Z)))
            SetBlock(cell.X, cell.Y + 1, cell.Z, BlockType.Air);
    }
}
