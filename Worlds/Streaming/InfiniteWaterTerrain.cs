using System;
using System.Collections.Generic;
using System.Threading;

namespace MDSM.Worlds.Streaming;

internal enum NaturalWater { None, Sea, Pond, Lake, River }
internal readonly record struct WaterColumn(int Original, int Floor, int Level, NaturalWater Kind)
{
    internal bool Wet => Level >= 0 && Floor < Level;
}

// The single water geometry/material stage for generator v3. Reads immutable
// pre-feature density terrain; never sees structures or another chunk's edits.
internal sealed class InfiniteWaterTerrain(
    int seed,
    Func<long, long, int> surface,
    Func<long, long, int> planSurface,
    Func<long, int, long, BlockType> raw,
    WaterFeaturePlans shared,
    CancellationToken cancellation,
    Climate surfaceClimate = null,
    Climate basinClimate = null,
    BetaDensityGenerator.FeatureScratch scratch = null)
{
    internal const int Sea = BetaDensityGenerator.SeaLevel - 1;
    // Basin suitability retains its original climate inputs. The versioned
    // surface climate only controls materials, including the desert filler.
    private readonly Climate _climate = basinClimate ?? new(seed) { VariedGeneration = true };
    private readonly Dictionary<(long, long), WaterColumn> _columns = scratch?.WaterColumns ?? new();
    private readonly Dictionary<(long, long), BlockType> _materials = scratch?.WaterMaterials ?? new();
    private readonly Dictionary<(long, long, int), Basin> _basins = scratch?.WaterBasins ?? new();
    private readonly Dictionary<(long, long, int), River> _rivers = scratch?.WaterRivers ?? new();
    private readonly record struct Node(long X, long Z, int Height);
    internal sealed record Basin(long X, long Z, double Rx, double Rz, int Level, int Depth, bool Valid);
    internal sealed record River(double[] X, double[] Z, bool Valid, double MinX = 0, double MaxX = 0, double MinZ = 0, double MaxZ = 0);

    private static double Noise(int seed, double x, double z) => NoiseMath.Noise(seed, x, 0, z);
    private static double Smooth(double t) => NoiseMath.Smooth(t);
    private static double Mix(double a, double b, double t) => NoiseMath.Mix(a, b, t);
    private int PlanHeight(long x, long z) => shared.Height(x, z, planSurface);

    internal WaterColumn Column(long x, long z)
    {
        if (_columns.TryGetValue((x, z), out var cached)) return cached;
        var column = ComputeColumn(x, z);
        _columns.Add((x, z), column);
        return column;
    }

    private WaterColumn ComputeColumn(long x, long z)
    {
        int top = surface(x, z);
        var result = new WaterColumn(top, top, -1, NaturalWater.None);
        // Preserve all high 3D formations, including Far Lands pillars. Excavate
        // only lowland surface caps; no density changes or deep void filling.
        if (top is >= 45 and <= 96)
        {
            if (top < Sea)
            {
                double coast = Smooth(shared.CoastDistance(x, z, raw) / 36.0);
                int extra = (int)Math.Round(coast * (7 + 3 * (Noise(seed ^ 0x53454142, x / 64.0, z / 64.0) + 1)));
                result = new(top, Math.Max(42, top - extra), Sea, NaturalWater.Sea);
            }
            // Major basins first; smaller ponds and river channels remain
            // independent candidates, merged by their actual bed/level only.
            if (!result.Wet || result.Floor > Sea - 9) ApplyBasins(512, 3);
            if (!result.Wet || result.Floor > Sea - 4) ApplyBasins(128, 4);
            if (!result.Wet || result.Floor > Sea - 3) ApplyRivers();
            if (!result.Wet && top >= Sea && top <= Sea + 4 && (surfaceClimate ?? _climate).At(x, z) == Biome.WillowFen)
            {
                Climate fenClimate = surfaceClimate ?? _climate;
                double fenEdge = Smooth((fenClimate.SampleMoisture(x, z) - 0.18) / 0.08) * Smooth((0.12 - fenClimate.SampleElevation(x, z)) / 0.06);
                if (fenEdge > 0.05)
                {
                    double topFade = 1.0 - Smooth((top - Sea) / 3.0);
                    double marsh = (Noise(seed ^ 0x46454e50, x / 18.0, z / 18.0) * 0.65 + Noise(seed ^ 0x46454e44, x / 7.5, z / 7.5) * 0.35) * fenEdge * topFade;
                    if (marsh > 0.22 && top <= Sea + 3)
                    {
                        int bed = marsh > 0.44 ? Sea - 2 : Sea - 1;
                        Merge(bed, Sea, NaturalWater.Pond);
                    }
                    else if (marsh > 0.08 && top <= Sea + 3)
                    {
                        int bank = Math.Min(result.Floor, Sea + (marsh > 0.16 ? 0 : 1));
                        if (bank < result.Floor) result = new(top, bank, -1, NaturalWater.Pond);
                    }
                }
            }
            if (result.Floor < top && (!Blocks.IsSolid(raw(x, result.Floor, z)) || !Blocks.IsSolid(raw(x, result.Floor - 1, z))))
                result = new(top, top, top < Sea ? Sea : -1, top < Sea ? NaturalWater.Sea : NaturalWater.None);
        }
        return result;

        void Merge(int bed, int level, NaturalWater kind)
        {
            // Feature intersections share the lower existing water surface; a
            // low column must never be filled up into a perched lake or river.
            if (result.Level >= 0 && result.Level != level) return;
            if (bed < result.Floor) result = new(top, bed, level, kind);
        }

        void ApplyBasins(int spacing, int kind)
        {
            long gx = Coordinates.FloorDiv(x, spacing), gz = Coordinates.FloorDiv(z, spacing);
            for (long az = gz - 1; az <= gz + 1; az++)
            for (long ax = gx - 1; ax <= gx + 1; ax++)
            {
                var key = (ax, az, kind);
                ulong h = NoiseMath.Hash(seed ^ (kind == 3 ? 0x4c414b45 : 0x504f4e44), ax, 0, az);
                if (h % 100 >= (kind == 3 ? 55UL : 65UL)) continue;
                long cx = ax * spacing + spacing / 4 + (long)((h >> 8) % (ulong)(spacing / 2));
                long cz = az * spacing + spacing / 4 + (long)((h >> 20) % (ulong)(spacing / 2));
                double rx = kind == 3 ? 32 + (h >> 32) % 20 : 7 + (h >> 32) % 6;
                double rz = kind == 3 ? 28 + (h >> 40) % 20 : 7 + (h >> 40) % 5;
                if (Math.Abs(x - cx) > rx * 1.3 || Math.Abs(z - cz) > rz * 1.3) continue;
                if (!_basins.TryGetValue(key, out var basin))
                    basin = RememberBasin(key, cx, cz, rx, rz, kind);
                if (!basin.Valid) continue;
                // Smoothly taper basin excavation into rising hills so shorelines
                // descend naturally instead of shearing into vertical stone walls.
                if (top > basin.Level + 11) continue;
                double hillWeight = 1.0 - Smooth((top - (basin.Level + 1)) / 10.0);
                double dx = (x - cx) / rx, dz = (z - cz) / rz;
                double q = 1 - dx * dx - dz * dz + .14 * Noise(seed ^ 0x53484f52, x / (kind == 3 ? 24.0 : 10), z / (kind == 3 ? 24.0 : 10));
                if (q < -.6) continue;
                if (q <= 0)
                {
                    if (!result.Wet && (result.Level < 0 || result.Level == basin.Level))
                    {
                        int bank = (int)Math.Round(Mix(top, basin.Level, Smooth((q + .6) / .6) * hillWeight));
                        if (bank <= result.Floor) result = new(top, bank, basin.Level, kind == 3 ? NaturalWater.Lake : NaturalWater.Pond);
                    }
                    continue;
                }
                int targetBed = basin.Level - (int)Math.Round(basin.Depth * Smooth(q));
                int blended = (int)Math.Round(Mix(top, targetBed, hillWeight));
                if (blended < basin.Level)
                    Merge(blended, basin.Level, kind == 3 ? NaturalWater.Lake : NaturalWater.Pond);
                else if (!result.Wet && (result.Level < 0 || result.Level == basin.Level) && blended <= result.Floor)
                    result = new(top, blended, basin.Level, kind == 3 ? NaturalWater.Lake : NaturalWater.Pond);
            }
        }

        void ApplyRivers()
        {
            const double maxReach = 14.0;
            if (top > Sea + 10) return;
            long gx = Coordinates.FloorDiv(x, 192), gz = Coordinates.FloorDiv(z, 192);
            for (long az = gz - 1; az <= gz + 1; az++)
            for (long ax = gx - 1; ax <= gx + 1; ax++)
            for (int axis = 0; axis < 2; axis++)
            {
                var key = (ax, az, axis);
                if (!_rivers.TryGetValue(key, out var river))
                    river = RememberRiver(key, ax, az, axis);
                if (!river.Valid) continue;
                if (x < river.MinX - maxReach || x > river.MaxX + maxReach
                    || z < river.MinZ - maxReach || z > river.MaxZ + maxReach)
                    continue;
                double distance = double.MaxValue;
                for (int i = 1; i < river.X.Length; i++)
                {
                    double dx = river.X[i] - river.X[i - 1], dz = river.Z[i] - river.Z[i - 1];
                    double t = Math.Clamp(((x - river.X[i - 1]) * dx + (z - river.Z[i - 1]) * dz) / (dx * dx + dz * dz), 0, 1);
                    double px = x - river.X[i - 1] - t * dx, pz = z - river.Z[i - 1] - t * dz;
                    distance = Math.Min(distance, Math.Sqrt(px * px + pz * pz));
                }
                double width = 3.2 + 1.0 * Noise(seed ^ 0x57494454, x / 48.0, z / 48.0);
                if (distance > width + 9) continue;
                double hillWeight = 1.0 - Smooth((top - (Sea + 1)) / 9.0);
                if (distance < width)
                {
                    int targetBed = Sea - 1 - (int)Math.Round(2 * Smooth(1 - distance / width));
                    int blended = (int)Math.Round(Mix(top, targetBed, hillWeight));
                    if (blended < Sea) Merge(blended, Sea, NaturalWater.River);
                    else if (!result.Wet && blended < result.Floor) result = new(top, blended, -1, NaturalWater.River);
                }
                else if (!result.Wet)
                {
                    int bank = (int)Math.Round(Mix(top, Sea + 1, (1.0 - Smooth((distance - width) / 9.0)) * hillWeight));
                    if (bank < result.Floor) result = new(top, bank, -1, NaturalWater.River);
                }
            }
        }
    }

    // Keep cache-miss factories outside hot column loops: captured loop locals
    // otherwise allocate closure objects even when the plan is already cached.
    private Basin RememberBasin((long, long, int) key, long x, long z, double rx, double rz, int kind)
    {
        var plan = shared.Get(key, () => BuildBasin(x, z, rx, rz, kind));
        _basins.Add(key, plan);
        return plan;
    }

    private River RememberRiver((long, long, int) key, long x, long z, int axis)
    {
        var plan = shared.Get(key, () => BuildRiver(x, z, axis));
        _rivers.Add(key, plan);
        return plan;
    }

    private Basin BuildBasin(long x, long z, double rx, double rz, int kind)
    {
        cancellation.ThrowIfCancellationRequested();
        int top = PlanHeight(x, z), min = 128, max = 0;
        // A sampled containing rim sets the level, not the center height. This
        // rejects perched/flooded plains and keeps the excavation cap shallow.
        for (int i = 0; i < 24; i++)
        {
            double a = i * Math.PI / 12;
            int y = PlanHeight(x + (long)Math.Round(Math.Cos(a) * rx * 1.2), z + (long)Math.Round(Math.Sin(a) * rz * 1.2));
            min = Math.Min(min, y);
            max = Math.Max(max, y);
        }
        int level = Math.Min(top - 1, min - 1);
        bool valid = top is >= 61 and <= 83 && min >= 60 && max - min <= (kind == 3 ? 13 : 8) && top - level <= 5
            && _climate.At(x, z) != Biome.Desert && (Math.Abs(x) > 16 || Math.Abs(z) > 16);
        // Lowland basins join sea-level water without creating competing levels.
        if (level < Sea) level = Sea;
        if (level > Sea)
        {
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                if (PlanHeight(x + (long)(dx * rx * .55), z + (long)(dz * rz * .55)) < Sea) level = Sea;
        }
        return new(x, z, rx, rz, level, kind == 3 ? 8 : 3, valid);
    }

    private River BuildRiver(long ax, long az, int axis)
    {
        cancellation.ThrowIfCancellationRequested();
        Node a = GetNode(ax, az), b = GetNode(ax + (axis == 0 ? 1 : 0), az + (axis == 1 ? 1 : 0));
        if (a.Height > Sea + 3 || b.Height > Sea + 3) return new(Array.Empty<double>(), Array.Empty<double>(), false);
        Span<double> bestXs = stackalloc double[17], bestZs = stackalloc double[17];
        Span<double> xs = stackalloc double[17], zs = stackalloc double[17];
        bool hasBest = false;
        int bestMax = int.MaxValue;
        double length = Math.Sqrt((b.X - a.X) * (double)(b.X - a.X) + (b.Z - a.Z) * (double)(b.Z - a.Z));
        // Try three gentle bends, favoring the broad lowland contour. Acceptance
        // belongs to the WHOLE link, so hills cannot chop it into trench pieces.
        for (int bi = 0; bi < 3; bi++)
        {
            int bend = bi == 0 ? -32 : bi == 1 ? 0 : 32;
            int max = 0, min = 128;
            for (int i = 0; i < 17; i++)
            {
                double t = i / 16.0, wave = Math.Sin(t * Math.PI) * bend + Math.Sin(t * Math.PI * 2) * 8;
                xs[i] = Mix(a.X, b.X, t) - (b.Z - a.Z) / length * wave;
                zs[i] = Mix(a.Z, b.Z, t) + (b.X - a.X) / length * wave;
                int y = PlanHeight((long)Math.Round(xs[i]), (long)Math.Round(zs[i]));
                max = Math.Max(max, y);
                min = Math.Min(min, y);
            }
            if (max < bestMax && max - min <= 16) { bestMax = max; xs.CopyTo(bestXs); zs.CopyTo(bestZs); hasBest = true; }
        }
        bool valid = hasBest && bestMax <= Sea + 4;
        if (valid)
        {
            // Check the winning corridor at block-scale intervals, including
            // its width. Reject the entire link if a hidden ridge would split
            // it; do not clip individual high columns into disconnected pools.
            for (int i = 1; i < 17 && valid; i++)
            {
                double dx = bestXs[i] - bestXs[i - 1], dz = bestZs[i] - bestZs[i - 1], segLen = Math.Sqrt(dx * dx + dz * dz);
                int steps = (int)Math.Ceiling(segLen / 3);
                for (int step = 0; step <= steps && valid; step++)
                for (int side = -1; side <= 1; side++)
                {
                    double t = step / (double)steps;
                    long x = (long)Math.Round(Mix(bestXs[i - 1], bestXs[i], t) - dz / segLen * side * 4);
                    long z = (long)Math.Round(Mix(bestZs[i - 1], bestZs[i], t) + dx / segLen * side * 4);
                    if (PlanHeight(x, z) > Sea + 4) { valid = false; break; }
                }
            }
        }
        if (!valid) return new(Array.Empty<double>(), Array.Empty<double>(), false);
        double minX = bestXs[0], maxX = bestXs[0], minZ = bestZs[0], maxZ = bestZs[0];
        for (int i = 1; i < bestXs.Length; i++)
        {
            if (bestXs[i] < minX) minX = bestXs[i];
            if (bestXs[i] > maxX) maxX = bestXs[i];
            if (bestZs[i] < minZ) minZ = bestZs[i];
            if (bestZs[i] > maxZ) maxZ = bestZs[i];
        }
        return new(bestXs.ToArray(), bestZs.ToArray(), true, minX, maxX, minZ, maxZ);

        Node GetNode(long nx, long nz)
        {
            var plan = shared.Get((nx, nz, 5), () =>
            {
                ulong h = NoiseMath.Hash(seed ^ 0x52495652, nx, 0, nz);
                long x = nx * 192 + 48 + (long)((h >> 8) % 96);
                long z = nz * 192 + 48 + (long)((h >> 24) % 96);
                int y = PlanHeight(x, z);
                long bx = x, bz = z;
                for (int i = 0; i < 4; i++)
                {
                    long px = x + (i % 2 == 0 ? 24 : -24);
                    long pz = z + (i < 2 ? 24 : -24);
                    int py = PlanHeight(px, pz);
                    if (py < y) { y = py; bx = px; bz = pz; }
                }
                return new Basin(bx, bz, 0, 0, y, 0, true);
            });
            return new(plan.X, plan.Z, plan.Level);
        }
    }

    internal BlockType At(long x, int y, long z, BlockType original, int top = -1)
    {
        if (y < 40) return original;
        if (top < 0) top = surface(x, z);
        // Water only edits a bounded surface cap. Cave wetness probes below
        // that cap must not initialize expensive remote surface feature plans.
        if (y < top - 16) return original;
        if (top is < 45 or > 96)
        {
            Biome highBiome = (surfaceClimate ?? _climate).At(x, z);
            if (highBiome == Biome.AlpineHighlands && top > 96 && y >= top - 3 && original is (BlockType.Grass or BlockType.Dirt))
                return Noise(seed ^ 0x414c5053, x / 14.0, z / 14.0) > 0.55 ? BlockType.Gravel : BlockType.Stone;
            if (highBiome != Biome.Desert) return original;
            if (raw(x, top, z) is not (BlockType.Grass or BlockType.Dirt)) return original;
            if (y >= top - 2 && original is (BlockType.Grass or BlockType.Dirt)) return BlockType.Sand;
            return y < top - 2 && original is (BlockType.Stone or BlockType.Dirt)
                ? SandstoneSurface.Layer(seed, x, z, top - 3 - y) ? BlockType.Sandstone : BlockType.Stone : original;
        }
        WaterColumn c = Column(x, z);
        if (y > c.Floor && y <= Math.Max(c.Original, c.Level)) return y <= c.Level ? BlockType.WaterSource : BlockType.Air;
        if (y > c.Floor || y < c.Floor - 5 || !Blocks.IsSolid(original)) return original;
        if (!_materials.TryGetValue((x, z), out var material))
        {
            material = BiomeSurfacePainter.SelectMaterial(seed, x, z, c, surfaceClimate ?? _climate, Column, raw);
            _materials.Add((x, z), material);
        }
        if (y < c.Floor - 2)
        {
            if (material == BlockType.Sand && original is (BlockType.Stone or BlockType.Dirt))
                return SandstoneSurface.Layer(seed, x, z, c.Floor - 3 - y) ? BlockType.Sandstone : BlockType.Stone;
            if (material == BlockType.Stone && original == BlockType.Dirt)
                return BlockType.Stone;
            return original;
        }
        if (y == c.Floor) return material;
        return material == BlockType.Stone ? BlockType.Stone
            : material == BlockType.Sand ? BlockType.Sand
            : material == BlockType.Sandstone ? BlockType.Sandstone
            : BlockType.Dirt;
    }
}
