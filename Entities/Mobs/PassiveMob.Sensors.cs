using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;

namespace MDSM.Entities;

public sealed partial class PassiveMob
{
    private static readonly float[] SafeAngleOffsets = { 0.61f, -0.61f, 1.22f, -1.22f, 1.83f, -1.83f, 2.44f, -2.44f, MathHelper.Pi };
    private static readonly float[] AwayAngleOffsets = { 1.13f, -1.13f, 2.18f, -2.18f, 2.62f, -2.62f, MathHelper.Pi };
    private static readonly float[] SteerDeflectOffsets = { 0.61f, -0.61f, 1.22f, -1.22f, 1.83f, -1.83f };

    private static bool IsCellDaylit(World world, int localX, int y, int localZ)
    {
        Point3 cell = world.GlobalCell(localX, y, localZ);
        if (world.SurfaceY(cell.X, cell.Z) <= y) return true;
        if (!HostilePopulation.HasTrueRoofAbove(world, cell.X, y + 1, cell.Z)) return true;
        byte packed = world.Lighting.PackedForRendering(new Vector3(localX + 0.5f, y + 0.1f, localZ + 0.5f));
        return (packed >> 4) >= 6;
    }

    internal bool IsShelteredFromDaylight(World world)
    {
        int cx = (int)MathF.Floor(Position.X);
        int cy = (int)MathF.Floor(Position.Y + 0.05f);
        int cz = (int)MathF.Floor(Position.Z);
        if (cy < world.MinY || cy >= world.MaxY) return false;
        return !IsCellDaylit(world, cx, cy, cz);
    }

    internal bool IsDirectionSafe(World world, Vector3 direction, float lookAhead, bool allowDeepWater, bool avoidDaylight = false)
    {
        direction.Y = 0;
        float lenSq = direction.LengthSquared();
        if (lenSq < 0.000001f) return true;
        direction /= MathF.Sqrt(lenSq);

        float nearProbe = HalfWidth + 0.25f;
        if (!IsProbeSafe(world, Position + direction * nearProbe, allowDeepWater, avoidDaylight)) return false;
        if (lookAhead > nearProbe + 0.05f)
        {
            float distance = nearProbe + 0.5f;
            while (distance < lookAhead - 0.05f)
            {
                if (!IsProbeSafe(world, Position + direction * distance, allowDeepWater, avoidDaylight)) return false;
                distance += 0.5f;
            }
            if (!IsProbeSafe(world, Position + direction * lookAhead, allowDeepWater, avoidDaylight)) return false;
        }
        return true;
    }

    private bool IsProbeSafe(World world, Vector3 probe, bool allowDeepWater, bool avoidDaylight = false)
    {
        if (probe.X < world.LocalMinX || probe.X >= world.LocalMaxX || probe.Z < world.LocalMinZ || probe.Z >= world.LocalMaxZ)
            return false;

        int cx = (int)MathF.Floor(probe.X);
        int cz = (int)MathF.Floor(probe.Z);
        int feetY = (int)MathF.Floor(Position.Y + 0.05f);
        if (feetY < world.MinY || feetY >= world.MaxY) return false;

        bool fireImmune = HasImmunity(MobImmunities.Fire) && HasImmunity(MobImmunities.Lava);
        BlockType atFeet = world.GetBlock(cx, feetY, cz);
        if (!fireImmune && (atFeet == BlockType.Fire || Lava.IsLava(atFeet))) return false;
        if (feetY + 1 < world.MaxY && !fireImmune)
        {
            BlockType atHead = world.GetBlock(cx, feetY + 1, cz);
            if (atHead == BlockType.Fire || Lava.IsLava(atHead)) return false;
        }

        // A solid cell at feet height is a step-up or wall (blocked separately by obstacle logic),
        // safe unless topped with fire or lava (or stepping directly into daylight for cave hostiles).
        if (world.IsSolid(cx, feetY, cz))
        {
            if (avoidDaylight && feetY + 1 < world.MaxY && !world.IsSolid(cx, feetY + 1, cz)
                && IsCellDaylit(world, cx, feetY + 1, cz))
                return false;
            return true;
        }
        if (avoidDaylight && IsCellDaylit(world, cx, feetY, cz))
            return false;

        int maxDrop = Species == MobSpecies.MountainGoat ? 8 : 3;
        int minDropY = Math.Max(world.MinY, feetY - maxDrop - 1);
        for (int y = feetY - 1; y >= minDropY; y--)
        {
            BlockType block = world.GetBlock(cx, y, cz);
            if (!fireImmune && (block == BlockType.Fire || Lava.IsLava(block))) return false;
            if (Water.IsWater(block) || (HasImmunity(MobImmunities.Lava) && Lava.IsLava(block)))
            {
                if (!allowDeepWater && Species is not (MobSpecies.MarshFrog or MobSpecies.Slime) && y > world.MinY && Water.IsWater(world.GetBlock(cx, y - 1, cz)))
                    return false;
                return true;
            }
            if (world.IsSolid(cx, y, cz))
            {
                if (Species == MobSpecies.Slime && feetY >= 0 && y + 1 < 0)
                    return false;
                if (avoidDaylight && y + 1 < world.MaxY && IsCellDaylit(world, cx, y + 1, cz))
                    return false;
                return true; // Drop distance <= maxDrop.
            }
        }
        return false; // Drop exceeds maxDrop or void.
    }

    internal bool IsHorizontallyBlocked(World world, Vector3 direction, float probeDistance, bool includeOneBlock = false)
    {
        direction.Y = 0;
        float lenSq = direction.LengthSquared();
        if (lenSq < 0.000001f) return false;
        direction /= MathF.Sqrt(lenSq);

        Vector3 next = Position + direction * probeDistance;
        if (next.X - HalfWidth < world.LocalMinX || next.X + HalfWidth > world.LocalMaxX
            || next.Z - HalfWidth < world.LocalMinZ || next.Z + HalfWidth > world.LocalMaxZ)
            return true;

        BoundingBox probe = new(next + new Vector3(-HalfWidth, 0, -HalfWidth), next + new Vector3(HalfWidth, Height, HalfWidth));
        Span<BoundingBox> boxes = stackalloc BoundingBox[9];
        int minX = Math.Max(world.LocalMinX, (int)MathF.Floor(probe.Min.X));
        int maxX = Math.Min(world.LocalMaxX - 1, (int)MathF.Floor(probe.Max.X));
        int minY = Math.Max(world.MinY, (int)MathF.Floor(probe.Min.Y));
        int maxY = Math.Min(world.MaxY - 1, (int)MathF.Floor(probe.Max.Y));
        int minZ = Math.Max(world.LocalMinZ, (int)MathF.Floor(probe.Min.Z));
        int maxZ = Math.Min(world.LocalMaxZ - 1, (int)MathF.Floor(probe.Max.Z));
        for (int x = minX; x <= maxX; x++)
        for (int y = minY; y <= maxY; y++)
        for (int z = minZ; z <= maxZ; z++)
        {
            if (!world.IsSolid(x, y, z)) continue;
            int count = world.BlockBoxes(world.GlobalCell(x, y, z), boxes, true);
            for (int i = 0; i < count; i++)
                if (World.Overlaps(probe, boxes[i]) && (includeOneBlock || boxes[i].Max.Y > Position.Y + 1.001f))
                    return true;
        }
        return false;
    }

    private bool IsInDangerCell(World world)
    {
        int cx = (int)MathF.Floor(Position.X);
        int cz = (int)MathF.Floor(Position.Z);
        int feetY = (int)MathF.Floor(Position.Y + 0.05f);
        if (feetY < world.MinY || feetY >= world.MaxY) return false;
        BlockType feet = world.GetBlock(cx, feetY, cz);
        if (feet == BlockType.Fire || Lava.IsLava(feet)) return true;
        if (feetY + 1 < world.MaxY)
        {
            BlockType head = world.GetBlock(cx, feetY + 1, cz);
            if (head == BlockType.Fire || Lava.IsLava(head)) return true;
        }
        return false;
    }

    private bool TryChooseSafeDirection(World world, Vector3 preferred, float lookAhead, bool allowDeepWater, out Vector3 safeDir, bool requireAway = false, bool avoidDaylight = false)
    {
        preferred.Y = 0;
        if (preferred.LengthSquared() < 0.000001f)
            preferred = new Vector3(-MathF.Sin(Yaw), 0, -MathF.Cos(Yaw));
        float baseYaw = MathF.Atan2(-preferred.X, -preferred.Z);
        float sign = _random.Next(2) == 0 ? 1f : -1f;
        float[] offsets = requireAway ? AwayAngleOffsets : SafeAngleOffsets;
        for (int i = 0; i < offsets.Length; i++)
        {
            float angle = baseYaw + offsets[i] * sign;
            Vector3 candidate = new(-MathF.Sin(angle), 0, -MathF.Cos(angle));
            if (requireAway && MathF.Abs(offsets[i]) < MathHelper.PiOver2
                && IsHorizontallyBlocked(world, candidate, HalfWidth + 0.5f, includeOneBlock: true))
                continue;
            if (!IsDirectionSafe(world, candidate, lookAhead, allowDeepWater, avoidDaylight))
                continue;
            safeDir = candidate;
            return true;
        }
        safeDir = Vector3.Zero;
        return false;
    }
}
