using System;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds;

/// <summary>
/// Pure deterministic hash and value-noise primitives shared by terrain,
/// climate, biome painting, and feature generation.
/// </summary>
internal static class NoiseMath
{
    internal static ulong Hash(int seed, long x, long y, long z)
    {
        ulong value = unchecked((ulong)x * 0x9e3779b97f4a7c15UL
            ^ (ulong)z * 0xbf58476d1ce4e5b9UL
            ^ (ulong)y * 0x94d049bb133111ebUL
            ^ (uint)seed);
        value = (value ^ (value >> 30)) * 0xbf58476d1ce4e5b9UL;
        value = (value ^ (value >> 27)) * 0x94d049bb133111ebUL;
        return value ^ (value >> 31);
    }

    internal static double Unit(ulong value) => (value >> 11) * (1.0 / (1UL << 53));

    internal static double Noise(int seed, double x, double y, double z)
    {
        long ix = (long)Math.Floor(x);
        long iy = (long)Math.Floor(y);
        long iz = (long)Math.Floor(z);
        double fx = x - ix;
        double fy = y - iy;
        double fz = z - iz;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        fz = fz * fz * (3 - 2 * fz);
        double At(int dx, int dy, int dz) => Unit(Hash(seed, ix + dx, iy + dy, iz + dz)) * 2 - 1;
        double P(int dy) => LegacyPerlin.Lerp(
            LegacyPerlin.Lerp(At(0, dy, 0), At(1, dy, 0), fx),
            LegacyPerlin.Lerp(At(0, dy, 1), At(1, dy, 1), fx), fz);
        return LegacyPerlin.Lerp(P(0), P(1), fy);
    }

    internal static double Smooth(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    internal static double Mix(double a, double b, double t) => a + (b - a) * t;
}
