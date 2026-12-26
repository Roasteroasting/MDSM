using System;
using System.Collections.Generic;
using MDSM.Worlds.Streaming;

namespace MDSM.Entities;

/// <summary>
/// Zero-allocation 8-block XZ spatial hash grid for fast mob separation,
/// herding, and neighbor queries without O(N^2) scans.
/// </summary>
internal sealed class EntitySpatialGrid
{
    public const int CellShift = 3; // 8-block cells
    public const int CellSize = 1 << CellShift;

    private readonly Dictionary<(long X, long Z), int> _heads = new();
    private int[] _next = Array.Empty<int>();
    private int _count;

    public void Clear(int capacity)
    {
        _heads.Clear();
        _count = 0;
        if (_next.Length < capacity)
            _next = new int[Math.Max(capacity, Math.Max(64, _next.Length * 2))];
    }

    public void Insert(int index, WorldPosition position)
    {
        if (index >= _next.Length)
            Array.Resize(ref _next, Math.Max(index + 1, _next.Length * 2));
        long cx = (long)Math.Floor(position.X) >> CellShift;
        long cz = (long)Math.Floor(position.Z) >> CellShift;
        var key = (cx, cz);
        _next[index] = _heads.TryGetValue(key, out int head) ? head : -1;
        _heads[key] = index;
        if (index + 1 > _count) _count = index + 1;
    }

    public void QueryNeighbors(WorldPosition position, int cellRadius, List<int> results)
    {
        results.Clear();
        long cx = (long)Math.Floor(position.X) >> CellShift;
        long cz = (long)Math.Floor(position.Z) >> CellShift;
        for (long dz = -cellRadius; dz <= cellRadius; dz++)
        for (long dx = -cellRadius; dx <= cellRadius; dx++)
        {
            if (!_heads.TryGetValue((cx + dx, cz + dz), out int idx)) continue;
            while (idx >= 0)
            {
                results.Add(idx);
                idx = _next[idx];
            }
        }
    }
}
