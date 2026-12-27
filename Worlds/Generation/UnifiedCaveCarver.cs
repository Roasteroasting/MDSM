using System;
using System.Threading;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation;

/// <summary>
/// Unified Beta-style 3D seeded worm/tunnel cave carver spanning the deep underground
/// (y = -1018 .. -1) on deterministic 16x64x16 origin bands. Produces winding tunnels,
/// occasional compact junction rooms, 2-way branches, and flat walkable floors (dy &gt; -0.7)
/// matching <see cref="InfiniteCaves"/> without giant 3D cheese domes.
/// </summary>
internal static class UnifiedCaveCarver
{
    private const int BandHeight = 64;
    private const int MinBand = -16; // -1024
    private const int MaxBand = -1;  // -64 .. -1
    private const int MinCarveY = DeepUndergroundGenerator.BedrockFloorY + 7; // -1017 (> -1018)
    private const int MaxCarveY = -1;
    private const int OwnerRadiusChunks = 7;

    // Java-style 48-bit LCG matching InfiniteCaves.CaveRandom for zero-allocation deterministic walks.
    private struct CaveRandom
    {
        private ulong _state;
        internal CaveRandom(int seed) => _state = ((ulong)(long)seed ^ 0x5DEECE66DUL) & ((1UL << 48) - 1);
        private int Bits(int bits)
        {
            _state = (_state * 0x5DEECE66DUL + 11) & ((1UL << 48) - 1);
            return (int)(_state >> (48 - bits));
        }
        internal int Next() => Bits(31);
        internal int Next(int bound)
        {
            if (bound <= 0) throw new ArgumentOutOfRangeException(nameof(bound));
            if ((bound & -bound) == bound) return (int)((bound * (long)Bits(31)) >> 31);
            int bits, value;
            do { bits = Bits(31); value = bits % bound; } while (unchecked(bits - value + (bound - 1)) < 0);
            return value;
        }
        internal double NextDouble() => (((long)Bits(26) << 27) + Bits(27)) * (1.0 / (1L << 53));
    }

    internal static bool IsCarved(int seed, long wx, int wy, long wz)
    {
        if (wy < MinCarveY || wy > MaxCarveY) return false;
        byte[] single = new byte[1];
        CarveBox(seed, wx, wy, wz, 1, 1, 1, single);
        return single[0] != 0;
    }

    /// <summary>
    /// Marks carved cave cells (mask value = 1) inside the inclusive-min box
    /// [minX .. minX+dimX-1, minY .. minY+dimY-1, minZ .. minZ+dimZ-1].
    /// </summary>
    internal static void CarveBox(
        int seed,
        long minX, int minY, long minZ,
        int dimX, int dimY, int dimZ,
        byte[] mask,
        CancellationToken token = default)
    {
        long maxX = minX + dimX - 1;
        int maxY = minY + dimY - 1;
        long maxZ = minZ + dimZ - 1;
        if (maxY < MinCarveY || minY > MaxCarveY) return;

        long minOwnerX = Coordinates.FloorDiv16(minX) - OwnerRadiusChunks;
        long maxOwnerX = Coordinates.FloorDiv16(maxX) + OwnerRadiusChunks;
        long minOwnerZ = Coordinates.FloorDiv16(minZ) - OwnerRadiusChunks;
        long maxOwnerZ = Coordinates.FloorDiv16(maxZ) + OwnerRadiusChunks;
        int minBand = Math.Max(MinBand, (int)Coordinates.FloorDiv(minY, BandHeight) - 1);
        int maxBand = Math.Min(MaxBand, (int)Coordinates.FloorDiv(maxY, BandHeight) + 1);

        int seedSalt = seed ^ 0x554E4943;
        int slice = dimX * dimZ;

        for (int by = minBand; by <= maxBand; by++)
        {
            int bandBaseY = by * BandHeight;
            for (long oz = minOwnerZ; oz <= maxOwnerZ; oz++)
            for (long ox = minOwnerX; ox <= maxOwnerX; ox++)
            {
                token.ThrowIfCancellationRequested();
                var r = new CaveRandom(unchecked((int)InfiniteFeatures.Hash(seedSalt, ox * 341873128712L + by * 132897987541L, by, oz)));
                int count = r.Next(r.Next(r.Next(24) + 1) + 1);
                if (r.Next(14) != 0) continue;

                for (int i = 0; i < count; i++)
                {
                    long x = ox * 16 + r.Next(16);
                    double y = bandBaseY + r.Next(BandHeight);
                    long z = oz * 16 + r.Next(16);

                    int tunnels = 1;
                    if (r.Next(4) == 0)
                    {
                        Sphere(x, y, z, 1.0 + r.NextDouble() * 4.5, 0.5);
                        tunnels += r.Next(3);
                    }
                    for (int j = 0; j < tunnels; j++)
                    {
                        double yaw = r.NextDouble() * Math.PI * 2.0;
                        double pitch = (r.NextDouble() - 0.5) * 0.25;
                        double size = r.NextDouble() * 2.0 + r.NextDouble();
                        int length = 72 + r.Next(25);
                        Walk(x, y, z, yaw, pitch, size, 0, length, r.Next(), true);
                    }
                }
            }
        }

        void Walk(double x, double y, double z, double yaw, double pitch, double size, int start, int length, int seedValue, bool branch)
        {
            var r = new CaveRandom(seedValue);
            double dyaw = 0, dpitch = 0;
            int split = r.Next(length / 2) + length / 4;
            bool steep = r.Next(6) == 0;
            double maxReachPad = 14.0;

            for (int step = start; step < length; step++)
            {
                // Tight remaining-reach early exit for non-intersecting worms.
                double rem = (length - step) + maxReachPad;
                if (x + rem < minX || x - rem > maxX || z + rem < minZ || z - rem > maxZ || y + rem < minY || y - rem > maxY)
                {
                    // Even if we leave range now, only a branch could rarely curve back, which is bounded by rem.
                    if (!branch || step > split) return;
                }

                double radius = 1.5 + Math.Sin(step * Math.PI / length) * size;
                x += Math.Cos(yaw) * Math.Cos(pitch);
                y += Math.Sin(pitch);
                z += Math.Sin(yaw) * Math.Cos(pitch);
                pitch *= steep ? 0.92 : 0.7;
                pitch += dpitch * 0.1;
                yaw += dyaw * 0.1;
                dpitch *= 0.9;
                dyaw *= 0.75;
                dpitch += (r.NextDouble() - r.NextDouble()) * r.NextDouble() * 2.0;
                dyaw += (r.NextDouble() - r.NextDouble()) * r.NextDouble() * 4.0;

                if (branch && step == split && size > 1.0)
                {
                    Walk(x, y, z, yaw - Math.PI / 2.0, pitch / 3.0, 0.5 + r.NextDouble() * 0.5, step, length, r.Next(), false);
                    Walk(x, y, z, yaw + Math.PI / 2.0, pitch / 3.0, 0.5 + r.NextDouble() * 0.5, step, length, r.Next(), false);
                    return;
                }
                if (r.Next(4) != 0) Sphere(x, y, z, radius, 1.0);
            }
        }

        void Sphere(double x, double y, double z, double radius, double verticalScale)
        {
            double vRad = radius * verticalScale;
            if (x + radius < minX || x - radius > maxX + 1 || z + radius < minZ || z - radius > maxZ + 1 || y + vRad < minY || y - vRad > maxY + 1)
                return;

            int loY = Math.Max(MinCarveY, Math.Max(minY, (int)Math.Floor(y - vRad)));
            int hiY = Math.Min(MaxCarveY, Math.Min(maxY, (int)Math.Ceiling(y + vRad)));
            if (loY > hiY) return;

            long loX = Math.Max(minX, (long)Math.Floor(x - radius));
            long hiX = Math.Min(maxX, (long)Math.Ceiling(x + radius));
            long loZ = Math.Max(minZ, (long)Math.Floor(z - radius));
            long hiZ = Math.Min(maxZ, (long)Math.Ceiling(z + radius));

            double invR = 1.0 / radius;
            double invVR = 1.0 / vRad;

            for (int py = loY; py <= hiY; py++)
            {
                double dy = (py + 0.5 - y) * invVR;
                if (dy <= -0.7 || dy >= 1.0) continue;
                double dy2 = dy * dy;
                int yOff = (py - minY) * slice;
                for (long pz = loZ; pz <= hiZ; pz++)
                {
                    double dz = (pz + 0.5 - z) * invR;
                    double dyz2 = dy2 + dz * dz;
                    if (dyz2 >= 1.0) continue;
                    int zOff = yOff + (int)(pz - minZ) * dimX;
                    for (long px = loX; px <= hiX; px++)
                    {
                        double dx = (px + 0.5 - x) * invR;
                        if (dyz2 + dx * dx >= 1.0) continue;
                        mask[zOff + (int)(px - minX)] = 1;
                    }
                }
            }
        }
    }
}
