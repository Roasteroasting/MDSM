using System;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation;

/// <summary>
/// Deterministic, section-safe subterranean lava pool and wall-spring generator
/// replacing the legacy global y &lt; 10 / y &lt;= -944 flood sheets.
/// </summary>
internal static class SubterraneanLavaGenerator
{
    private const int CellX = 48;
    private const int CellY = 64;
    private const int CellZ = 48;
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
            double midY = cellMinY + 32.0;
            double depthT = Math.Clamp((MaxSurfaceY - midY) / 1040.0, 0.0, 1.0);
            double chance = midY >= 0 ? 0.035 : 0.09 + 0.33 * Math.Pow(depthT, 0.9);
            int minPoolDepth = midY >= 0 ? 2 : midY > -256 ? 3 : midY > -768 ? 4 : 5;
            int extraDepth = midY >= 0 ? 2 : midY > -256 ? 3 : midY > -768 ? 4 : 6;
            double minRad = midY >= 0 ? 4.0 : midY > -256 ? 7.0 : midY > -768 ? 10.0 : 14.0;
            double extraRad = midY >= 0 ? 4.0 : midY > -256 ? 6.0 : midY > -768 ? 8.0 : 8.0;

            for (long cz = bz0; cz <= bz1; cz++)
            for (long cx = bx0; cx <= bx1; cx++)
            {
                ulong h = NoiseMath.Hash(seed ^ 0x4c415650, cx, cy, cz);
                if (NoiseMath.Unit(h) >= chance) continue;

                ulong h2 = NoiseMath.Hash(seed ^ 0x4c415632, cx, cy, cz);
                ulong h3 = NoiseMath.Hash(seed ^ 0x4c415633, cx, cy, cz);

                double centerX = cx * CellX + 10 + NoiseMath.Unit(h >> 7) * (CellX - 20);
                double centerZ = cz * CellZ + 10 + NoiseMath.Unit(h >> 19) * (CellZ - 20);
                int surfaceY = cellMinY + 12 + (int)(NoiseMath.Unit(h2) * (CellY - 24));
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

    internal static bool IsInAnyPool(int seed, ReadOnlySpan<LavaPool> pools, long wx, int wy, long wz)
    {
        if (pools.IsEmpty || wy > MaxSurfaceY || wy <= DeepUndergroundGenerator.BedrockFloorY + 6)
            return false;
        for (int i = 0; i < pools.Length; i++)
        {
            ref readonly var p = ref pools[i];
            if (wy > p.SurfaceY || wy < p.MinY) continue;
            double dx = wx - p.CenterX, dz = wz - p.CenterZ;
            double distSq = dx * dx * p.InvRxSq + dz * dz * p.InvRzSq;
            if (distSq > 1.25) continue;
            double warp = NoiseMath.Noise(seed ^ 0x4c415750, wx / 10.0, p.CellY * 3.1, wz / 10.0) * 0.22;
            if (distSq + warp < 1.0)
                return true;
        }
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

    internal static bool IsWallSpringCandidate(int seed, long wx, int wy, long wz)
    {
        if (wy < MinSpringY || wy > MaxSpringY) return false;
        double depthT = Math.Clamp((MaxSpringY - wy) / 1010.0, 0.0, 1.0);
        double rate = 0.00014 + 0.00028 * depthT;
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
