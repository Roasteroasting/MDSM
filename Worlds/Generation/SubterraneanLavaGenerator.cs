using System;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation;

/// <summary>
/// Deterministic, section-safe subterranean lava pool and wall-spring generator
/// replacing the legacy global y &lt; 10 / y &lt;= -944 flood sheets.
/// </summary>
internal static class SubterraneanLavaGenerator
{
    private const int CellX = 36;
    private const int CellY = 48;
    private const int CellZ = 36;
    private const int MaxSurfaceY = 24;
    private const int MinSpringY = -990;
    private const int MaxSpringY = 20;

    internal readonly struct LavaPool
    {
        public readonly double CenterX, CenterZ, InvRxSq, InvRzSq;
        public readonly int SurfaceY, MinY, CellY;
        public LavaPool(double centerX, double centerZ, int surfaceY, int minY, double invRxSq, double invRzSq, int cellY)
        {
            CenterX = centerX; CenterZ = centerZ; SurfaceY = surfaceY; MinY = minY;
            InvRxSq = invRxSq; InvRzSq = invRzSq; CellY = cellY;
        }
    }

    internal static int CollectPoolsForBox(int seed, long minX, int minY, long minZ, long maxX, int maxY, long maxZ, Span<LavaPool> buffer)
    {
        if (minY > MaxSurfaceY || maxY <= DeepUndergroundGenerator.BedrockFloorY + 6 || buffer.IsEmpty)
            return 0;

        long bx0 = Coordinates.FloorDiv(minX, CellX) - 1;
        long bx1 = Coordinates.FloorDiv(maxX, CellX) + 1;
        int by0 = (int)Coordinates.FloorDiv(minY, CellY) - 1;
        int by1 = (int)Coordinates.FloorDiv(maxY, CellY) + 1;
        long bz0 = Coordinates.FloorDiv(minZ, CellZ) - 1;
        long bz1 = Coordinates.FloorDiv(maxZ, CellZ) + 1;

        int count = 0;
        for (int cy = by0; cy <= by1; cy++)
        {
            int cellMinY = cy * CellY;
            if (cellMinY > MaxSurfaceY || cellMinY + CellY <= DeepUndergroundGenerator.BedrockFloorY + 6)
                continue;
            double midY = cellMinY + CellY * 0.5;
            double depthT = Math.Clamp((MaxSurfaceY - midY) / 1040.0, 0.0, 1.0);
            double chance = midY >= 0 ? 0.12 : 0.24 + 0.38 * Math.Pow(depthT, 0.85);
            int minPoolDepth = midY >= 0 ? 2 : midY > -256 ? 2 : 3;
            int extraDepth = midY >= 0 ? 2 : midY > -256 ? 2 : 3;
            double minRad = midY >= 0 ? 4.5 : midY > -256 ? 6.0 : 8.0;
            double extraRad = midY >= 0 ? 4.5 : midY > -256 ? 6.0 : 8.0;

            for (long cz = bz0; cz <= bz1; cz++)
            for (long cx = bx0; cx <= bx1; cx++)
            {
                ulong h = NoiseMath.Hash(seed ^ 0x4c415650, cx, cy, cz);
                if (NoiseMath.Unit(h) >= chance) continue;

                ulong h2 = NoiseMath.Hash(seed ^ 0x4c415632, cx, cy, cz);
                ulong h3 = NoiseMath.Hash(seed ^ 0x4c415633, cx, cy, cz);

                double centerX = cx * CellX + 8 + NoiseMath.Unit(h >> 7) * (CellX - 16);
                double centerZ = cz * CellZ + 8 + NoiseMath.Unit(h >> 19) * (CellZ - 16);
                int surfaceY = cellMinY + 8 + (int)(NoiseMath.Unit(h2) * (CellY - 16));
                if (surfaceY > MaxSurfaceY) surfaceY = MaxSurfaceY;
                int poolDepth = minPoolDepth + (int)(NoiseMath.Unit(h2 >> 17) * (extraDepth + 1));
                int poolMinY = Math.Max(DeepUndergroundGenerator.BedrockFloorY + 7, surfaceY - poolDepth);
                if (surfaceY < minY || poolMinY > maxY) continue;

                double rx = minRad + NoiseMath.Unit(h3) * extraRad;
                double rz = minRad + NoiseMath.Unit(h3 >> 17) * extraRad;
                double maxRx = rx * 1.12, maxRz = rz * 1.12;
                if (centerX + maxRx < minX || centerX - maxRx > maxX || centerZ + maxRz < minZ || centerZ - maxRz > maxZ)
                    continue;

                if (count < buffer.Length)
                    buffer[count++] = new LavaPool(centerX, centerZ, surfaceY, poolMinY, 1.0 / (rx * rx), 1.0 / (rz * rz), cy);
            }
        }
        return count;
    }

    internal static bool IsInPool(int seed, in LavaPool p, long wx, int wy, long wz)
    {
        if (wy > p.SurfaceY || wy < p.MinY) return false;
        double dx = wx - p.CenterX, dz = wz - p.CenterZ;
        double distSq = dx * dx * p.InvRxSq + dz * dz * p.InvRzSq;
        if (distSq > 1.25) return false;
        double warp = NoiseMath.Noise(seed ^ 0x4c415750, wx / 10.0, p.CellY * 3.1, wz / 10.0) * 0.22;
        return distSq + warp < 1.0;
    }

    internal static bool IsInAnyPool(int seed, ReadOnlySpan<LavaPool> pools, long wx, int wy, long wz)
    {
        if (pools.IsEmpty || wy > MaxSurfaceY || wy <= DeepUndergroundGenerator.BedrockFloorY + 6)
            return false;
        for (int i = 0; i < pools.Length; i++)
            if (IsInPool(seed, in pools[i], wx, wy, wz))
                return true;
        return false;
    }

    internal static bool IsInLavaPool(int seed, long wx, int wy, long wz)
    {
        if (wy > MaxSurfaceY || wy <= DeepUndergroundGenerator.BedrockFloorY + 6)
            return false;
        Span<LavaPool> pools = stackalloc LavaPool[16];
        int count = CollectPoolsForBox(seed, wx, wy, wz, wx, wy, wz, pools);
        return count > 0 && IsInAnyPool(seed, pools[..count], wx, wy, wz);
    }

    /// <summary>
    /// Verifies that a carved cell inside a lava pool rests over solid rock/bedrock (never floating in mid-air)
    /// and is contained monotonically by solid rims on all 4 cardinal sides so lava cannot spill over an open drop.
    /// </summary>
    internal static bool IsSupportedPoolCell(
        int seed,
        ReadOnlySpan<LavaPool> pools,
        long wx,
        int wy,
        long wz,
        Func<long, int, long, bool> isCarved)
    {
        if (pools.IsEmpty || wy > MaxSurfaceY || wy <= DeepUndergroundGenerator.BedrockFloorY + 6)
            return false;
        for (int i = 0; i < pools.Length; i++)
        {
            ref readonly var p = ref pools[i];
            if (!IsInPool(seed, in p, wx, wy, wz)) continue;
            int floorY = int.MinValue;
            for (int fy = wy - 1; fy >= p.MinY - 1; fy--)
            {
                if (!isCarved(wx, fy, wz)) { floorY = fy; break; }
            }
            if (floorY == int.MinValue) continue;

            bool contained = true;
            for (int cy = floorY + 1; cy <= wy && contained; cy++)
            {
                if ((!IsInPool(seed, in p, wx + 1, cy, wz) && isCarved(wx + 1, cy, wz) && isCarved(wx + 1, cy - 1, wz))
                    || (!IsInPool(seed, in p, wx - 1, cy, wz) && isCarved(wx - 1, cy, wz) && isCarved(wx - 1, cy - 1, wz))
                    || (!IsInPool(seed, in p, wx, cy, wz + 1) && isCarved(wx, cy, wz + 1) && isCarved(wx, cy - 1, wz + 1))
                    || (!IsInPool(seed, in p, wx, cy, wz - 1) && isCarved(wx, cy, wz - 1) && isCarved(wx, cy - 1, wz - 1)))
                    contained = false;
            }
            if (contained) return true;
        }
        return false;
    }

    /// <summary>
    /// Zero-allocation overload of <see cref="IsSupportedPoolCell"/> backed by a padded cave mask array.
    /// </summary>
    internal static bool IsSupportedPoolCell(
        int seed,
        ReadOnlySpan<LavaPool> pools,
        long wx,
        int wy,
        long wz,
        byte[] mask,
        long maskMinX,
        int maskMinY,
        long maskMinZ,
        int dim)
    {
        if (pools.IsEmpty || wy > MaxSurfaceY || wy <= DeepUndergroundGenerator.BedrockFloorY + 6)
            return false;

        int mx = (int)(wx - maskMinX);
        int mz = (int)(wz - maskMinZ);
        int dim2 = dim * dim;

        bool CarvedAt(long cx, int cy, long cz, int cmx, int cmz)
        {
            if (cy <= DeepUndergroundGenerator.BedrockFloorY) return false;
            int cmy = cy - maskMinY;
            if ((uint)cmx >= (uint)dim || (uint)cmy >= (uint)dim || (uint)cmz >= (uint)dim)
                return false;
            if (mask[cmy * dim2 + cmz * dim + cmx] == 0) return false;
            return cy > DeepUndergroundGenerator.BedrockRampTopY || !DeepUndergroundGenerator.IsBedrock(seed, cx, cy, cz);
        }

        for (int i = 0; i < pools.Length; i++)
        {
            ref readonly var p = ref pools[i];
            if (!IsInPool(seed, in p, wx, wy, wz)) continue;
            int floorY = int.MinValue;
            for (int fy = wy - 1; fy >= p.MinY - 1; fy--)
            {
                if (!CarvedAt(wx, fy, wz, mx, mz)) { floorY = fy; break; }
            }
            if (floorY == int.MinValue) continue;

            bool contained = true;
            for (int cy = floorY + 1; cy <= wy && contained; cy++)
            {
                if ((!IsInPool(seed, in p, wx + 1, cy, wz) && CarvedAt(wx + 1, cy, wz, mx + 1, mz) && CarvedAt(wx + 1, cy - 1, wz, mx + 1, mz))
                    || (!IsInPool(seed, in p, wx - 1, cy, wz) && CarvedAt(wx - 1, cy, wz, mx - 1, mz) && CarvedAt(wx - 1, cy - 1, wz, mx - 1, mz))
                    || (!IsInPool(seed, in p, wx, cy, wz + 1) && CarvedAt(wx, cy, wz + 1, mx, mz + 1) && CarvedAt(wx, cy - 1, wz + 1, mx, mz + 1))
                    || (!IsInPool(seed, in p, wx, cy, wz - 1) && CarvedAt(wx, cy, wz - 1, mx, mz - 1) && CarvedAt(wx, cy - 1, wz - 1, mx, mz - 1)))
                    contained = false;
            }
            if (contained) return true;
        }
        return false;
    }

    internal static bool IsWallSpringCandidate(int seed, long wx, int wy, long wz)
    {
        if (wy < MinSpringY || wy > MaxSpringY) return false;
        double depthT = Math.Clamp((MaxSpringY - wy) / 1010.0, 0.0, 1.0);
        double rate = 0.00055 + 0.00145 * depthT;
        ulong h = NoiseMath.Hash(seed ^ 0x4c535052, wx, wy, wz);
        return NoiseMath.Unit(h) < rate;
    }

    internal static bool ShouldPlaceWallSpring(
        int seed,
        long wx,
        int wy,
        long wz,
        Func<long, int, long, bool> isCarved,
        Func<long, int, long, bool> isStone)
    {
        if (!IsWallSpringCandidate(seed, wx, wy, wz)) return false;
        if (!isStone(wx, wy, wz) || !isStone(wx, wy + 1, wz)) return false;

        // Require at least one horizontal neighbor to be carved cave air with air below it
        // so the spring spills cleanly as a lava fall into a cavern.
        if (isCarved(wx + 1, wy, wz) && isCarved(wx + 1, wy - 1, wz)) return true;
        if (isCarved(wx - 1, wy, wz) && isCarved(wx - 1, wy - 1, wz)) return true;
        if (isCarved(wx, wy, wz + 1) && isCarved(wx, wy - 1, wz + 1)) return true;
        if (isCarved(wx, wy, wz - 1) && isCarved(wx, wy - 1, wz - 1)) return true;
        return false;
    }
}
