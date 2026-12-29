using System;
using System.Collections.Generic;

namespace MDSM.Worlds;

public readonly record struct TeleporterPairRecord(Guid PairId, Point3? PosA, Point3? PosB);

/// <summary>
/// World-level persistent registry mapping each crafted teleporter PairId to up to two placed world cells.
/// Teleporters from different PairIds never link to one another.
/// </summary>
public sealed class TeleporterRegistry
{
    private readonly Dictionary<Guid, (Point3? A, Point3? B)> _pairs = new();
    private readonly Dictionary<Point3, Guid> _byCell = new();

    public int PairCount => _pairs.Count;
    public int PlacedCount => _byCell.Count;

    public void RegisterPlaced(Point3 cell, Guid pairId)
    {
        if (pairId == Guid.Empty) pairId = Guid.NewGuid();

        // Remove any previous registration occupying this exact cell.
        if (_byCell.TryGetValue(cell, out Guid previousId))
            UnregisterCellOnly(cell, previousId);

        _byCell[cell] = pairId;
        if (!_pairs.TryGetValue(pairId, out var ends))
        {
            _pairs[pairId] = (cell, null);
            return;
        }
        if (ends.A == cell || ends.B == cell) return;
        if (!ends.A.HasValue) _pairs[pairId] = (cell, ends.B);
        else if (!ends.B.HasValue) _pairs[pairId] = (ends.A, cell);
        else
        {
            // Keep pair size capped at 2 by replacing slot B cleanly if a duplicate is force-placed.
            _byCell.Remove(ends.B.Value);
            _pairs[pairId] = (ends.A, cell);
        }
    }

    public bool UnregisterBroken(Point3 cell, out Guid pairId)
    {
        if (!_byCell.TryGetValue(cell, out pairId))
            return false;
        UnregisterCellOnly(cell, pairId);
        return true;
    }

    private void UnregisterCellOnly(Point3 cell, Guid pairId)
    {
        _byCell.Remove(cell);
        if (!_pairs.TryGetValue(pairId, out var ends)) return;
        Point3? a = ends.A == cell ? null : ends.A;
        Point3? b = ends.B == cell ? null : ends.B;
        if (!a.HasValue && !b.HasValue) _pairs.Remove(pairId);
        else _pairs[pairId] = (a, b);
    }

    public bool TryGetPairId(Point3 cell, out Guid pairId)
        => _byCell.TryGetValue(cell, out pairId);

    public bool TryGetPartner(Point3 cell, out Point3 partner, out Guid pairId)
    {
        partner = default;
        if (!_byCell.TryGetValue(cell, out pairId)) return false;
        if (!_pairs.TryGetValue(pairId, out var ends)) return false;
        if (ends.A == cell && ends.B.HasValue) { partner = ends.B.Value; return true; }
        if (ends.B == cell && ends.A.HasValue) { partner = ends.A.Value; return true; }
        return false;
    }

    public TeleporterPairRecord[] Capture()
    {
        if (_pairs.Count == 0) return Array.Empty<TeleporterPairRecord>();
        var list = new TeleporterPairRecord[_pairs.Count];
        int i = 0;
        foreach (var (id, ends) in _pairs)
            list[i++] = new TeleporterPairRecord(id, ends.A, ends.B);
        return list;
    }

    public void Restore(ReadOnlySpan<TeleporterPairRecord> records)
    {
        _pairs.Clear();
        _byCell.Clear();
        for (int i = 0; i < records.Length; i++)
        {
            var r = records[i];
            if (r.PairId == Guid.Empty) continue;
            Point3? a = r.PosA;
            Point3? b = r.PosB;
            if (!a.HasValue && !b.HasValue) continue;
            if (a.HasValue && b.HasValue && a.Value == b.Value) b = null;
            _pairs[r.PairId] = (a, b);
            if (a.HasValue) _byCell[a.Value] = r.PairId;
            if (b.HasValue) _byCell[b.Value] = r.PairId;
        }
    }
}
