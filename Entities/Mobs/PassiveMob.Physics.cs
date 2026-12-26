using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;

namespace MDSM.Entities;

public sealed partial class PassiveMob
{
    // Tiny growable local voxel cache, not a simulation throttle: all AI/physics still run at 120 Hz.
    // Conservative world revision invalidation preserves immediate edits/fluid changes.
    private bool[] _solidCells = new bool[216];
    private int _minX, _minY, _minZ, _maxX, _maxY, _maxZ, _cacheWidth, _cacheDepth;
    private long _cacheOriginX, _cacheOriginZ;

    internal void PushHorizontal(World world, float dx, float dz)
    {
        if (IsDead || !float.IsFinite(dx) || !float.IsFinite(dz)) return;
        MoveAxis(world, dx, 0);
        MoveAxis(world, dz, 2);
    }

    private bool CanWanderHop(World world, Vector3 walking)
    {
        walking.Y = 0;
        if (walking.LengthSquared() < .0001f) return false;
        walking.Normalize();
        Vector3 ahead = Position + walking * .25f;
        BoundingBox probe = new(ahead + new Vector3(-HalfWidth, 0, -HalfWidth), ahead + new Vector3(HalfWidth, Height, HalfWidth));
        bool obstacleFound = false;
        Span<BoundingBox> boxes = stackalloc BoundingBox[9];
        for (int x = Math.Max(world.LocalMinX, (int)MathF.Floor(probe.Min.X)); x <= Math.Min(world.LocalMaxX - 1, (int)MathF.Floor(probe.Max.X)); x++)
        for (int y = Math.Max(world.MinY, (int)MathF.Floor(probe.Min.Y) - 1); y <= Math.Min(world.MaxY - 1, (int)MathF.Floor(probe.Max.Y)); y++)
        for (int z = Math.Max(world.LocalMinZ, (int)MathF.Floor(probe.Min.Z)); z <= Math.Min(world.LocalMaxZ - 1, (int)MathF.Floor(probe.Max.Z)); z++)
        {
            int count = world.BlockBoxes(world.GlobalCell(x, y, z), boxes, true);
            for (int i = 0; i < count; i++)
                if (World.Overlaps(probe, boxes[i]))
                {
                    obstacleFound = true;
                    if (boxes[i].Max.Y > Position.Y + 1.001f) return false;
                }
        }
        if (!obstacleFound) return false; // Finite boundaries are not jumpable obstacles.
        float jSpeed = Species == MobSpecies.MountainGoat ? 8.2f : JumpSpeed;
        float rise = jSpeed * jSpeed / (2 * Gravity);
        BoundingBox overhead = Bounds; overhead.Max.Y += rise;
        if (world.IntersectsSolid(overhead)) return false;
        probe.Min.Y += rise; probe.Max.Y += rise;
        return !world.IntersectsSolid(probe);
    }

    private static float BeforeFace(float face, float offset)
    {
        float position = face - offset;
        return position + offset > face ? MathF.BitDecrement(position) : position;
    }

    private static float AfterFace(float face, float offset)
    {
        float position = face + offset;
        return position - offset < face ? MathF.BitIncrement(position) : position;
    }

    private bool MoveAxis(World world, float amount, int axis)
    {
        if (amount == 0) return false;
        Vector3 next = Position;
        if (axis == 0) next.X = Math.Clamp(next.X + amount, world.LocalMinX + HalfWidth, world.LocalMaxX - HalfWidth);
        else if (axis == 2) next.Z = Math.Clamp(next.Z + amount, world.LocalMinZ + HalfWidth, world.LocalMaxZ - HalfWidth);
        else next.Y += amount;
        BoundingBox bounds = new(next + new Vector3(-HalfWidth, 0, -HalfWidth), next + new Vector3(HalfWidth, Height, HalfWidth));
        Span<BoundingBox> boxes = stackalloc BoundingBox[9];
        CacheCollisionCells(world, bounds);
        bool blocked = axis == 0 ? next.X != Position.X + amount : axis == 2 && next.Z != Position.Z + amount;
        for (int x = Math.Max(world.LocalMinX, (int)MathF.Floor(bounds.Min.X)); x <= Math.Min(world.LocalMaxX - 1, (int)MathF.Floor(bounds.Max.X)); x++)
        for (int y = Math.Max(world.MinY, (int)MathF.Floor(bounds.Min.Y) - 1); y <= Math.Min(world.MaxY - 1, (int)MathF.Floor(bounds.Max.Y)); y++)
        for (int z = Math.Max(world.LocalMinZ, (int)MathF.Floor(bounds.Min.Z)); z <= Math.Min(world.LocalMaxZ - 1, (int)MathF.Floor(bounds.Max.Z)); z++)
        {
            if (!_solidCells[((y - _minY) * _cacheDepth + z - _minZ) * _cacheWidth + x - _minX]) continue;
            int count = world.BlockBoxes(world.GlobalCell(x, y, z), boxes, true);
            for (int box = 0; box < count; box++)
            {
                BoundingBox obstacle = boxes[box];
                if (!World.Overlaps(bounds, obstacle)) continue;
                blocked = true;
                if (axis == 0)
                    next.X = amount > 0
                        ? Math.Clamp(BeforeFace(obstacle.Min.X, HalfWidth), Position.X, next.X)
                        : Math.Clamp(AfterFace(obstacle.Max.X, HalfWidth), next.X, Position.X);
                else if (axis == 2)
                    next.Z = amount > 0
                        ? Math.Clamp(BeforeFace(obstacle.Min.Z, HalfWidth), Position.Z, next.Z)
                        : Math.Clamp(AfterFace(obstacle.Max.Z, HalfWidth), next.Z, Position.Z);
                else
                    next.Y = amount > 0
                        ? Math.Clamp(BeforeFace(obstacle.Min.Y, Height), Position.Y, next.Y)
                        : Math.Clamp(obstacle.Max.Y, next.Y, Position.Y);
                bounds = new(next + new Vector3(-HalfWidth, 0, -HalfWidth), next + new Vector3(HalfWidth, Height, HalfWidth));
            }
        }
        Position = next;
        return blocked;
    }

    private void CacheCollisionCells(World world, BoundingBox bounds)
    {
        int minX = (int)MathF.Floor(bounds.Min.X), minY = (int)MathF.Floor(bounds.Min.Y) - 1, minZ = (int)MathF.Floor(bounds.Min.Z);
        int maxX = (int)MathF.Floor(bounds.Max.X), maxY = (int)MathF.Floor(bounds.Max.Y), maxZ = (int)MathF.Floor(bounds.Max.Z);
        if (_cacheRevision == world.Revision && _cacheOriginX == world.OriginX && _cacheOriginZ == world.OriginZ
            && minX >= _minX && minY >= _minY && minZ >= _minZ
            && maxX <= _maxX && maxY <= _maxY && maxZ <= _maxZ) return;
        _cacheOriginX = world.OriginX; _cacheOriginZ = world.OriginZ;
        _minX = (int)MathF.Floor(bounds.Min.X - .25f); _maxX = (int)MathF.Floor(bounds.Max.X + .25f);
        _minY = (int)MathF.Floor(bounds.Min.Y) - 1; _maxY = (int)MathF.Floor(bounds.Max.Y + .25f);
        _minZ = (int)MathF.Floor(bounds.Min.Z - .25f); _maxZ = (int)MathF.Floor(bounds.Max.Z + .25f);
        _cacheWidth = _maxX - _minX + 1; _cacheDepth = _maxZ - _minZ + 1;
        int needed = _cacheWidth * _cacheDepth * (_maxY - _minY + 1);
        if (_solidCells.Length < needed)
            _solidCells = new bool[Math.Max(needed, _solidCells.Length * 2)];
        int i = 0;
        for (int y = _minY; y <= _maxY; y++)
        for (int z = _minZ; z <= _maxZ; z++)
        for (int x = _minX; x <= _maxX; x++)
            _solidCells[i++] = world.IsSolid(x, y, z);
        _cacheRevision = world.Revision;
    }
}
