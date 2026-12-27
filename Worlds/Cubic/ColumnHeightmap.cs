using System;
using System.Collections.Generic;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds;

/// <summary>
/// Lightweight 2D per-column heightmap recording the highest opaque and solid Y coordinates.
/// Lets deep cubic sections (e.g. y = -512) determine skylight cover in O(1) without
/// loading every section above them to the sky.
/// </summary>
internal sealed class ColumnHeightmap
{
    private readonly short[] _occluderTopY = new short[Chunk.Size * Chunk.Size];
    private readonly short[] _solidTopY = new short[Chunk.Size * Chunk.Size];

    internal ChunkAddress Column { get; }
    internal bool ExactFromLoadedColumn { get; private set; }

    internal ColumnHeightmap(ChunkAddress column)
    {
        Column = column;
        Array.Fill(_occluderTopY, short.MinValue);
        Array.Fill(_solidTopY, short.MinValue);
    }

    internal int OccluderY(int lx, int lz)
    {
        short y = _occluderTopY[((lz & 15) << 4) | (lx & 15)];
        return y == short.MinValue ? int.MinValue : y;
    }

    internal int SolidY(int lx, int lz)
    {
        short y = _solidTopY[((lz & 15) << 4) | (lx & 15)];
        return y == short.MinValue ? int.MinValue : y;
    }

    internal bool IsUnderOpaqueCover(int lx, int y, int lz) => OccluderY(lx, lz) > y;

    internal void PopulateFromPlan(BetaDensityGenerator terrain)
    {
        long ox = Column.BlockX, oz = Column.BlockZ;
        for (int lz = 0; lz < 16; lz++)
        for (int lx = 0; lx < 16; lx++)
        {
            int sy = Math.Clamp(terrain.PlanSurface(ox + lx, oz + lz), 0, World.Height - 1);
            int idx = (lz << 4) | lx;
            _solidTopY[idx] = (short)sy;
            _occluderTopY[idx] = (short)sy;
        }
        ExactFromLoadedColumn = false;
    }

    internal void UpdateFromSurfaceChunk(Chunk chunk)
    {
        for (int lz = 0; lz < 16; lz++)
        for (int lx = 0; lx < 16; lx++)
        {
            int idx = (lz << 4) | lx;
            int topSolid = chunk.SurfaceY(lx, lz);
            _solidTopY[idx] = topSolid < 0 ? short.MinValue : (short)topSolid;
            int occ = short.MinValue;
            for (int y = Math.Min(World.Height - 1, Math.Max(0, topSolid + 1)); y >= 0; y--)
            {
                if (Blocks.IsOpaque(chunk.GetBlock(lx, y, lz)))
                {
                    occ = y;
                    break;
                }
            }
            _occluderTopY[idx] = (short)occ;
        }
        ExactFromLoadedColumn = true;
    }

    internal void OnBlockChanged(int lx, int y, int lz, BlockType next, World world)
    {
        int idx = ((lz & 15) << 4) | (lx & 15);
        long wx = Column.BlockX + (lx & 15), wz = Column.BlockZ + (lz & 15);
        bool solid = Blocks.IsSolid(next);
        bool opaque = Blocks.IsOpaque(next);

        if (solid)
        {
            if (y > _solidTopY[idx]) _solidTopY[idx] = (short)y;
        }
        else if (_solidTopY[idx] == y)
        {
            int scan = y - 1;
            while (scan >= world.MinY && world.IsLoaded(new(wx, scan, wz)) && !Blocks.IsSolid(world.GetBlock(wx, scan, wz)))
                scan--;
            _solidTopY[idx] = scan < world.MinY ? short.MinValue : (short)scan;
        }

        if (opaque)
        {
            if (y > _occluderTopY[idx]) _occluderTopY[idx] = (short)y;
        }
        else if (_occluderTopY[idx] == y)
        {
            int scan = y - 1;
            while (scan >= world.MinY && world.IsLoaded(new(wx, scan, wz)) && !Blocks.IsOpaque(world.GetBlock(wx, scan, wz)))
                scan--;
            _occluderTopY[idx] = scan < world.MinY ? short.MinValue : (short)scan;
        }
    }
}

/// <summary>Thread-safe bounded LRU cache of per-column surface/occluder heightmaps.</summary>
internal sealed class ColumnHeightmapCache
{
    private const int Capacity = 2048;
    private readonly object _gate = new();
    private readonly Dictionary<ChunkAddress, LinkedListNode<ColumnHeightmap>> _map = new();
    private readonly LinkedList<ColumnHeightmap> _lru = new();

    internal bool TryGet(ChunkAddress column, out ColumnHeightmap map)
    {
        lock (_gate)
        {
            if (_map.TryGetValue(column, out var node))
            {
                _lru.Remove(node);
                _lru.AddFirst(node);
                map = node.Value;
                return true;
            }
            map = null;
            return false;
        }
    }

    internal ColumnHeightmap GetOrCompute(ChunkAddress column, BetaDensityGenerator terrain)
    {
        if (TryGet(column, out var existing)) return existing;
        var created = new ColumnHeightmap(column);
        if (terrain != null) created.PopulateFromPlan(terrain);
        lock (_gate)
        {
            if (_map.TryGetValue(column, out var node)) return node.Value;
            var newNode = _lru.AddFirst(created);
            _map.Add(column, newNode);
            while (_lru.Count > Capacity)
            {
                var tail = _lru.Last;
                _lru.RemoveLast();
                _map.Remove(tail.Value.Column);
            }
            return created;
        }
    }

    internal void ApplyLoadedColumn(Chunk chunk)
    {
        var column = new ChunkAddress(chunk.X, chunk.Z);
        ColumnHeightmap map;
        lock (_gate)
        {
            if (!_map.TryGetValue(column, out var node))
            {
                map = new ColumnHeightmap(column);
                node = _lru.AddFirst(map);
                _map.Add(column, node);
                while (_lru.Count > Capacity)
                {
                    var tail = _lru.Last;
                    _lru.RemoveLast();
                    _map.Remove(tail.Value.Column);
                }
            }
            else
            {
                _lru.Remove(node);
                _lru.AddFirst(node);
                map = node.Value;
            }
        }
        map.UpdateFromSurfaceChunk(chunk);
    }

    internal void NotifyBlockChanged(Point3 cell, BlockType next, World world)
    {
        var column = ChunkAddress.At(cell.X, cell.Z);
        if (TryGet(column, out var map))
            map.OnBlockChanged(Coordinates.Mod16(cell.X), cell.Y, Coordinates.Mod16(cell.Z), next, world);
    }

    internal void SetForSnapshot(ChunkAddress column, ColumnHeightmap map)
    {
        lock (_gate)
        {
            if (_map.TryGetValue(column, out var existing))
            {
                _lru.Remove(existing);
                _map.Remove(column);
            }
            _map.Add(column, _lru.AddFirst(map));
        }
    }
}
