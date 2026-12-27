using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MDSM.ContentModel;
using MDSM.Persistence;
using MDSM.Worlds.Generation;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds;

/// <summary>
/// Bounded asynchronous 3D streaming lifecycle for deep negative-Y cubic sections (cy &lt; 0).
/// Keeps surface columns untouched when players stay above ground, and streams strictly
/// within [cy - VerticalLoadedRadius, cy + VerticalLoadedRadius] when underground.
/// </summary>
internal sealed class CubicSectionStream : IAsyncDisposable
{
    internal const int VerticalLoadedRadius = 4;
    internal const int VerticalRenderRadius = 3;
    internal const int VerticalSimulationRadius = 3;
    internal const int MinSectionY = -64; // y = -1024
    internal const int MaxDeepSectionY = -1; // y = -16..-1
    internal const int MinUpperSectionY = World.Height / 16; // 8 (y = 128)
    internal const int MaxSectionY = (1_048_576 / 16) - 1;

    internal sealed class SectionResident
    {
        public SectionCoord Coord { get; }
        public PaletteSection Storage { get; }
        public CubicSection.CacheSummary? Caches { get; }
        public ChunkGameplay DecodedMetadata { get; }
        public byte[] Metadata { get; }
        public byte[] SavedMetadata { get; set; }
        public ChunkGameplay FrozenState { get; set; }
        public long Revision { get; set; } = 1;
        public long SavedRevision { get; set; }
        public bool Dirty => Revision != SavedRevision;

        internal SectionResident(CubicSectionSnapshot snapshot)
        {
            Coord = snapshot.Coord;
            Storage = snapshot.Storage;
            DecodedMetadata = snapshot.DecodedMetadata ?? ChunkGameplay.Empty;
            Metadata = snapshot.Metadata;
            SavedMetadata = snapshot.Metadata;
            SavedRevision = 1;
            Caches = CubicSection.ComputeCaches(Storage);
        }
    }

    private sealed record Loading(SectionCoord Coord, Task<CubicSectionSnapshot> Task, CancellationTokenSource Cancellation);
    private sealed record Saving(SectionResident Resident, long Revision, Task Task);

    private sealed class DistanceComparer : IComparer<SectionCoord>
    {
        public SectionCoord[] Centers = Array.Empty<SectionCoord>();
        public int Compare(SectionCoord a, SectionCoord b)
        {
            long da = MinDistSq(a), db = MinDistSq(b);
            int cmp = da.CompareTo(db);
            if (cmp != 0) return cmp;
            cmp = a.Y.CompareTo(b.Y);
            if (cmp != 0) return cmp;
            cmp = a.X.CompareTo(b.X);
            return cmp != 0 ? cmp : a.Z.CompareTo(b.Z);
        }
        private long MinDistSq(SectionCoord s)
        {
            long best = long.MaxValue;
            for (int i = 0; i < Centers.Length; i++)
            {
                long dx = s.X - Centers[i].X;
                long dy = s.Y - Centers[i].Y;
                long dz = s.Z - Centers[i].Z;
                long d = dx * dx + dy * dy + dz * dz;
                if (dx == 0 && dz == 0 && dy >= -2 && dy <= 0)
                    d -= 10000; // Always stream the column directly beneath the player first.
                if (d < best) best = d;
            }
            return best;
        }
    }

    private int _owner = Environment.CurrentManagedThreadId;
    internal void AdoptOwner() { ObjectDisposedException.ThrowIf(_disposed, this); _owner = Environment.CurrentManagedThreadId; }
    private readonly int _seed;
    private readonly int _generatorVersion;
    private readonly Climate _climate;
    private readonly SectionRegionStore _store;
    private readonly Dictionary<SectionCoord, SectionResident> _loaded = new();
    private readonly HashSet<SectionCoord> _wanted = new();
    private readonly HashSet<SectionCoord> _failed = new();
    private readonly List<SectionCoord> _desiredScratch = new();
    private readonly List<SectionCoord> _evictions = new();
    private readonly List<Loading> _loading = new();
    private readonly List<Saving> _saving = new();
    private readonly List<(SectionResident Resident, long Revision, byte[] Metadata)> _checkpointCaptured = new();
    private static readonly byte[] EmptyGameplayEncoded = ChunkGameplay.Encode(ChunkGameplay.Empty);
    private readonly DistanceComparer _comparer = new();
    private SectionCoord[] _centers = Array.Empty<SectionCoord>();
    private bool _disposed;

    internal int LoadedCount => _loaded.Count;
    internal Exception Error { get; private set; }
    internal int ErrorVersion { get; private set; }
    internal int MaximumWorkers { get; set; } = 4;
    internal int MaximumSaveWorkers { get; set; } = 2;

    internal Action<SectionResident> PublishedSection;
    internal Action<SectionResident> RetiringSection;
    internal Func<SectionResident, ChunkGameplay> CapturingSectionState;
    internal Func<SectionResident, ChunkGameplay> PreparingSectionRetirementState;
    internal Action<SectionResident> ResumingSection;

    internal CubicSectionStream(int seed, string regionsDirectory, int generatorVersion, Climate climate = null)
    {
        _seed = seed;
        _generatorVersion = generatorVersion;
        _climate = climate;
        _store = new SectionRegionStore(regionsDirectory);
    }

    private void Owner()
    {
        if (Environment.CurrentManagedThreadId != _owner)
            throw new InvalidOperationException("Cubic section stream must run on its owner thread.");
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    private void RecordError(Exception e)
    {
        Error = e;
        ErrorVersion++;
    }

    internal bool HasFailed(SectionCoord coord)
    {
        Owner();
        return _failed.Contains(coord);
    }

    internal bool TryGet(SectionCoord coord, out SectionResident resident)
    {
        Owner();
        return _loaded.TryGetValue(coord, out resident);
    }

    internal bool Ready(SectionCoord coord)
    {
        Owner();
        return _loaded.ContainsKey(coord);
    }

    internal void MarkDirty(SectionCoord coord)
    {
        Owner();
        if (_loaded.TryGetValue(coord, out var r)) r.Revision++;
    }

    internal void ClearTransientLoadErrors()
    {
        Owner();
        _failed.RemoveWhere(c => !_loaded.ContainsKey(c));
        if (_failed.Count == 0) Error = null;
    }

    internal void RetryFailures()
    {
        Owner();
        _failed.Clear();
        Error = null;
    }

    internal void UpdateCenters(ReadOnlySpan<SectionCoord> centers, int loadedHorizontalDistance)
    {
        Owner();
        if (_disposed) return;

        bool changed = centers.Length != _centers.Length;
        if (!changed)
        {
            for (int i = 0; i < centers.Length; i++)
                if (centers[i] != _centers[i]) { changed = true; break; }
        }

        if (changed)
        {
            _centers = centers.ToArray();
            _wanted.Clear();
            int baseH = Math.Clamp(loadedHorizontalDistance, 2, 5);
            for (int c = 0; c < _centers.Length; c++)
            {
                var center = _centers[c];
                int yLo = Math.Max(MinSectionY, center.Y - VerticalLoadedRadius);
                int yHi = Math.Min(MaxSectionY, center.Y + VerticalLoadedRadius);
                int hrNear = c == 0 ? baseH : Math.Min(baseH, 4);
                int hrFar = Math.Min(hrNear, 3);
                for (int sy = yLo; sy <= yHi; sy++)
                {
                    if (sy >= 0 && sy < MinUpperSectionY) continue; // Surface 0..7 owned by StreamingChunks.
                    int hr = Math.Abs(sy - center.Y) <= 2 ? hrNear : hrFar;
                    for (long sz = center.Z - hr; sz <= center.Z + hr; sz++)
                    for (long sx = center.X - hr; sx <= center.X + hr; sx++)
                    {
                        long bx = sx * 16, bz = sz * 16;
                        if (Coordinates.Valid(bx, bz) && Coordinates.Valid(bx + 15, bz + 15))
                            _wanted.Add(new SectionCoord(sx, sy, sz));
                    }
                }
                // Stream visible Alpine mountain peaks above y=128 whenever near surface elevation.
                if (_generatorVersion >= 6 && _climate != null && center.Y >= -2 && center.Y <= 36)
                {
                    int hrMtn = c == 0 ? baseH : Math.Min(baseH, 4);
                    for (long sz = center.Z - hrMtn; sz <= center.Z + hrMtn; sz++)
                    for (long sx = center.X - hrMtn; sx <= center.X + hrMtn; sx++)
                    {
                        long bx = sx * 16, bz = sz * 16;
                        if (!Coordinates.Valid(bx, bz) || !Coordinates.Valid(bx + 15, bz + 15)) continue;
                        int peakY = AlpineMountainGenerator.MaxColumnPeakY(_seed, _climate, sx, sz);
                        if (peakY < World.Height) continue;
                        int topSy = Math.Min(31, (peakY >> 4) + 1);
                        for (int sy = MinUpperSectionY; sy <= topSy; sy++)
                            _wanted.Add(new SectionCoord(sx, sy, sz));
                    }
                }
            }

            _desiredScratch.Clear();
            foreach (var w in _wanted) _desiredScratch.Add(w);
            _comparer.Centers = _centers;
            _desiredScratch.Sort(_comparer);

            _failed.RemoveWhere(c => !_wanted.Contains(c) && !_loaded.ContainsKey(c));
            if (_failed.Count == 0 && Error != null) Error = null;
            for (int i = 0; i < _loading.Count; i++)
                if (!_wanted.Contains(_loading[i].Coord)) _loading[i].Cancellation.Cancel();
        }

        long updateStart = Stopwatch.GetTimestamp();
        int published = 0;
        for (int i = _loading.Count - 1; i >= 0; i--)
        {
            var job = _loading[i];
            if (!job.Task.IsCompleted) continue;
            if (published > 0 && (published >= 4 || Stopwatch.GetElapsedTime(updateStart).TotalMilliseconds >= 0.8)) break;
            try
            {
                var snapshot = job.Task.GetAwaiter().GetResult();
                if (_wanted.Contains(job.Coord) && !_loaded.ContainsKey(job.Coord))
                {
                    var resident = new SectionResident(snapshot);
                    _loaded.Add(job.Coord, resident);
                    try { PublishedSection?.Invoke(resident); }
                    catch { _loaded.Remove(job.Coord); throw; }
                    published++;
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { RecordError(e); _failed.Add(job.Coord); }
            job.Cancellation.Dispose();
            _loading.RemoveAt(i);
        }

        for (int i = _saving.Count - 1; i >= 0; i--)
        {
            var job = _saving[i];
            if (!job.Task.IsCompleted) continue;
            try { job.Task.GetAwaiter().GetResult(); job.Resident.SavedRevision = job.Revision; }
            catch (Exception e) { RecordError(e); _failed.Add(job.Resident.Coord); }
            _saving.RemoveAt(i);
        }

        _evictions.Clear();
        int captures = 0;
        foreach (var pair in _loaded)
        {
            if (_wanted.Contains(pair.Key))
            {
                if (pair.Value.FrozenState != null)
                {
                    ResumingSection?.Invoke(pair.Value);
                    pair.Value.FrozenState = null;
                }
                continue;
            }
            if (pair.Value.FrozenState == null && captures < 4)
            {
                pair.Value.FrozenState = PreparingSectionRetirementState?.Invoke(pair.Value) ?? ChunkGameplay.Empty;
                captures++;
            }
            if (pair.Value.Dirty)
            {
                if (_saving.Count < MaximumSaveWorkers && !_failed.Contains(pair.Key) && !IsSaving(pair.Value))
                    Save(pair.Value);
            }
            else if (!IsSaving(pair.Value))
                _evictions.Add(pair.Key);
        }

        int evicted = 0;
        foreach (var coord in _evictions)
        {
            if (evicted > 0 && (evicted >= 8 || Stopwatch.GetElapsedTime(updateStart).TotalMilliseconds >= 0.5)) break;
            RetiringSection?.Invoke(_loaded[coord]);
            _loaded.Remove(coord);
            evicted++;
        }

        for (int i = 0; i < _desiredScratch.Count; i++)
        {
            if (_loading.Count >= MaximumWorkers) break;
            var coord = _desiredScratch[i];
            if (_loaded.ContainsKey(coord) || IsLoading(coord) || _failed.Contains(coord)) continue;
            var cts = new CancellationTokenSource();
            var token = cts.Token;
            async Task<CubicSectionSnapshot> Load()
            {
                byte[] stored = await _store.ReadAsync(coord, token).ConfigureAwait(false);
                if (stored != null)
                    return await Task.Run(() => CubicSectionSnapshot.Decode(coord, stored), token).ConfigureAwait(false);
                if (coord.Y >= MinUpperSectionY)
                    return await Task.Run(() => AlpineMountainGenerator.GenerateUpperSection(_seed, coord, _climate, _generatorVersion, token), token).ConfigureAwait(false);
                return await Task.Run(() => DeepUndergroundGenerator.GenerateSection(_seed, coord, _generatorVersion, token), token).ConfigureAwait(false);
            }
            _loading.Add(new(coord, Load(), cts));
        }
    }

    private bool IsSaving(SectionResident r)
    {
        for (int i = 0; i < _saving.Count; i++) if (_saving[i].Resident == r) return true;
        return false;
    }

    private bool IsLoading(SectionCoord c)
    {
        for (int i = 0; i < _loading.Count; i++) if (_loading[i].Coord == c) return true;
        return false;
    }

    private void Save(SectionResident r)
    {
        var storage = r.Storage.CloneReadOnly();
        var frozen = r.FrozenState;
        var captured = frozen == null ? CapturingSectionState?.Invoke(r) : null;
        var coord = r.Coord;
        long rev = r.Revision;
        int genVer = _generatorVersion;
        _saving.Add(new(r, rev, Task.Run(async () =>
        {
            var meta = frozen ?? captured ?? ChunkGameplay.Empty;
            byte[] metaBytes = meta.IsEmpty ? null : ChunkGameplay.Encode(meta);
            var payload = new CubicSectionSnapshot(coord, genVer, storage, metaBytes, meta).Encode();
            await _store.WriteBatchAsync(new[] { (coord, payload) }).ConfigureAwait(false);
        })));
    }

    private static bool MetadataEqual(byte[] a, byte[] b)
    {
        bool aEmpty = a == null || a.Length == 0 || a.AsSpan().SequenceEqual(EmptyGameplayEncoded);
        bool bEmpty = b == null || b.Length == 0 || b.AsSpan().SequenceEqual(EmptyGameplayEncoded);
        if (aEmpty && bEmpty) return true;
        if (aEmpty || bEmpty) return false;
        return a.AsSpan().SequenceEqual(b);
    }

    internal List<(SectionCoord Coord, byte[] Payload)> CaptureCheckpoint()
    {
        Owner();
        _checkpointCaptured.Clear();
        var encoded = new List<(SectionCoord Coord, byte[] Payload)>();
        foreach (var r in _loaded.Values)
        {
            var meta = r.FrozenState ?? CapturingSectionState?.Invoke(r) ?? ChunkGameplay.Empty;
            byte[] metaBytes = meta.IsEmpty ? null : ChunkGameplay.Encode(meta);
            if (!r.Dirty && MetadataEqual(metaBytes, r.SavedMetadata))
                continue;
            _checkpointCaptured.Add((r, r.Revision, metaBytes));
            byte[] payload = new CubicSectionSnapshot(r.Coord, _generatorVersion, r.Storage.CloneReadOnly(), metaBytes, meta).Encode();
            encoded.Add((r.Coord, payload));
        }
        return encoded;
    }

    internal async Task WriteCheckpointEncodedAsync((SectionCoord Coord, byte[] Payload)[] encoded)
    {
        for (int i = 0; i < _saving.Count; i++)
            await _saving[i].Task.ConfigureAwait(false);
        if (encoded == null || encoded.Length == 0) return;
        for (int offset = 0; offset < encoded.Length; offset += SectionRegionStore.MaximumWriteBatch)
        {
            int count = Math.Min(SectionRegionStore.MaximumWriteBatch, encoded.Length - offset);
            if (offset == 0 && count == encoded.Length)
                await _store.WriteBatchAsync(encoded).ConfigureAwait(false);
            else
            {
                var slice = new (SectionCoord Coord, byte[] Payload)[count];
                Array.Copy(encoded, offset, slice, 0, count);
                await _store.WriteBatchAsync(slice).ConfigureAwait(false);
            }
        }
    }

    internal void FinishCheckpoint(bool committed)
    {
        Owner();
        for (int i = _saving.Count - 1; i >= 0; i--)
        {
            var job = _saving[i];
            if (!job.Task.IsCompleted) continue;
            if (job.Task.IsCompletedSuccessfully) job.Resident.SavedRevision = job.Revision;
            else if (job.Task.Exception != null) { RecordError(job.Task.Exception.GetBaseException()); _failed.Add(job.Resident.Coord); }
            _saving.RemoveAt(i);
        }
        if (committed)
        {
            for (int i = 0; i < _checkpointCaptured.Count; i++)
            {
                var entry = _checkpointCaptured[i];
                if (entry.Resident.Revision == entry.Revision) entry.Resident.SavedRevision = entry.Revision;
                entry.Resident.SavedMetadata = entry.Metadata;
            }
        }
        _checkpointCaptured.Clear();
    }

    public ValueTask DisposeAsync() => CloseAsync(false);

    internal void Reopen() => _disposed = false;

    internal void FinalizeClose()
    {
        _disposed = true;
        _store.Dispose();
        _loaded.Clear();
    }

    internal async ValueTask CloseAsync(bool checkpointIsCurrent, bool finalize = true)
    {
        Owner();
        _disposed = true;
        for (int i = 0; i < _loading.Count; i++) _loading[i].Cancellation.Cancel();
        var errors = new List<Exception>();
        var pending = new List<(SectionCoord Coord, byte[] Payload)>();
        if (!checkpointIsCurrent)
        {
            foreach (var r in _loaded.Values)
            {
                if (!r.Dirty && r.FrozenState == null) continue;
                try
                {
                    var meta = r.FrozenState ?? CapturingSectionState?.Invoke(r) ?? ChunkGameplay.Empty;
                    byte[] metaBytes = meta.IsEmpty ? null : ChunkGameplay.Encode(meta);
                    var payload = new CubicSectionSnapshot(r.Coord, _generatorVersion, r.Storage.CloneReadOnly(), metaBytes, meta).Encode();
                    pending.Add((r.Coord, payload));
                }
                catch (Exception e) { errors.Add(e); }
            }
        }
        try
        {
            for (int i = 0; i < _loading.Count; i++)
            {
                try { await _loading[i].Task.ConfigureAwait(false); }
                catch (OperationCanceledException) { }
                catch (Exception e) { errors.Add(e); }
                finally { _loading[i].Cancellation.Dispose(); }
            }
            for (int i = 0; i < _saving.Count; i++)
            {
                try { await _saving[i].Task.ConfigureAwait(false); _saving[i].Resident.SavedRevision = _saving[i].Revision; }
                catch (Exception e) { errors.Add(e); }
            }
            if (pending.Count > 0)
            {
                try { await _store.WriteBatchAsync(pending.ToArray()).ConfigureAwait(false); }
                catch (Exception e) { errors.Add(e); }
            }
        }
        finally { _loading.Clear(); _saving.Clear(); }
        if (errors.Count > 0)
        {
            _disposed = false;
            Error = new AggregateException("Cubic section shutdown could not complete all operations.", errors);
            throw Error;
        }
        if (finalize)
            FinalizeClose();
    }
}
