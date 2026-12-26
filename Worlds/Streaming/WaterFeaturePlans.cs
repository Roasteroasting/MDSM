using System;
using System.Buffers;
using System.Collections.Generic;

namespace MDSM.Worlds.Streaming;

// Immutable coordinate-owned feature plans shared by generation workers. The
// cache stores descriptions, never complete worlds or meshes; misses are pure.
internal sealed class WaterFeaturePlans
{
    private readonly object _gate = new();
    private readonly Dictionary<(long, long, int), object> _plans = new();
    private readonly Queue<(long, long, int)> _order = new();
    private readonly Dictionary<(long, long), int> _heights = new();
    private readonly Queue<(long, long)> _heightOrder = new();
    private readonly Dictionary<ChunkAddress, float[]> _coasts = new();
    private readonly Queue<ChunkAddress> _coastOrder = new();

    internal float CoastDistance(long x, long z, Func<long, int, long, BlockType> raw)
    {
        var address = ChunkAddress.At(x, z);
        float[] distances;
        lock (_gate) _coasts.TryGetValue(address, out distances);
        if (distances == null)
        {
            var built = BuildCoast(address, raw);
            lock (_gate)
            {
                if (!_coasts.TryGetValue(address, out distances))
                {
                    while (_coasts.Count >= 64) _coasts.Remove(_coastOrder.Dequeue());
                    _coasts.Add(address, built);
                    _coastOrder.Enqueue(address);
                    distances = built;
                }
            }
        }
        return distances[Coordinates.Mod16(z) * 16 + Coordinates.Mod16(x)];
    }

    private static float[] BuildCoast(ChunkAddress address, Func<long, int, long, BlockType> raw)
    {
        // Exact squared Euclidean distance transform over a bounded halo. The
        // same nearest shore is considered on either side of a chunk boundary.
        // Test land at the water level, so floating overhangs are not shores.
        const int radius = 36, size = 16 + radius * 2;
        float[] field = ArrayPool<float>.Shared.Rent(size * size);
        Span<float> input = stackalloc float[size], output = stackalloc float[size];
        try
        {
            for (int z = 0; z < size; z++)
            {
                for (int x = 0; x < size; x++)
                    input[x] = Blocks.IsSolid(raw(address.BlockX + x - radius, InfiniteWaterTerrain.Sea, address.BlockZ + z - radius)) ? 0 : 1000000;
                Transform(input, output);
                output.CopyTo(field.AsSpan(z * size, size));
            }
            var result = new float[256];
            for (int x = radius; x < radius + 16; x++)
            {
                for (int z = 0; z < size; z++) input[z] = field[z * size + x];
                Transform(input, output);
                for (int z = radius; z < radius + 16; z++)
                    result[(z - radius) * 16 + x - radius] = Math.Min(radius, MathF.Sqrt(output[z]));
            }
            return result;
        }
        finally
        {
            ArrayPool<float>.Shared.Return(field);
        }
    }

    private static void Transform(ReadOnlySpan<float> input, Span<float> output)
    {
        Span<int> sites = stackalloc int[input.Length];
        Span<double> boundaries = stackalloc double[input.Length + 1];
        int k = 0;
        sites[0] = 0;
        boundaries[0] = double.NegativeInfinity;
        boundaries[1] = double.PositiveInfinity;
        for (int q = 1; q < input.Length; q++)
        {
            double intersection;
            while (true)
            {
                int p = sites[k];
                intersection = ((double)input[q] + q * q - input[p] - p * p) / (2 * (q - p));
                if (intersection > boundaries[k]) break;
                k--;
            }
            sites[++k] = q;
            boundaries[k] = intersection;
            boundaries[k + 1] = double.PositiveInfinity;
        }
        k = 0;
        for (int q = 0; q < input.Length; q++)
        {
            while (boundaries[k + 1] < q) k++;
            int delta = q - sites[k];
            output[q] = delta * delta + input[sites[k]];
        }
    }

    internal int Height(long x, long z, Func<long, long, int> sample)
    {
        lock (_gate) if (_heights.TryGetValue((x, z), out int h)) return h;
        int height = sample(x, z);
        lock (_gate)
        {
            if (_heights.TryGetValue((x, z), out int h)) return h;
            while (_heights.Count >= 8192) _heights.Remove(_heightOrder.Dequeue());
            _heights.Add((x, z), height);
            _heightOrder.Enqueue((x, z));
            return height;
        }
    }

    internal T Get<T>((long, long, int) key, Func<T> build) where T : class
    {
        lock (_gate) if (_plans.TryGetValue(key, out var cached)) return (T)cached;
        T plan = build();
        lock (_gate)
        {
            if (_plans.TryGetValue(key, out var cached)) return (T)cached;
            while (_plans.Count >= 256) _plans.Remove(_order.Dequeue());
            _plans.Add(key, plan);
            _order.Enqueue(key);
            return plan;
        }
    }
}
