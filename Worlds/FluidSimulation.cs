using System;
using System.Collections.Generic;
using MDSM.Audio;
using Microsoft.Xna.Framework;

namespace MDSM.Worlds;

// Beta's still/flowing distinction lives in the scheduled frontier. Settled
// cells keep their depth byte and sleep until a neighboring block changes.
public sealed partial class FluidSimulation
{
    public const double TickSeconds = 0.25;
    public const int MaximumUpdatesPerTick = 2048;
    internal const int MaximumUpdatesPerFrame = 256;
    private const int NoDrop = 1000;
    private static readonly Point3 Down = new(0,-1,0);
    private static readonly Point3 Up = new(0,1,0);
    internal static ReadOnlySpan<Point3> Horizontal => Neighbors.AsSpan(0,4);
    private static readonly Point3[] Neighbors = { new(-1,0,0), new(1,0,0), new(0,0,-1), new(0,0,1), new(0,1,0), new(0,-1,0) };

    private readonly World _world;
    private readonly bool _lava;
    private readonly PriorityQueue<Point3,(double Due,long Order)> _queue = new();
    private readonly HashSet<Point3> _queued = new();
    private readonly Queue<Chunk> _pendingInit = new();
    private readonly HashSet<Streaming.ChunkAddress> _pendingInitSet = new();
    private readonly Queue<Streaming.SectionCoord> _pendingInitSections = new();
    private readonly HashSet<Streaming.SectionCoord> _pendingInitSectionSet = new();
    private readonly HashSet<Streaming.SectionCoord> _deferredSections = new();
    private double _clock;
    private double? _scheduledTime;
    private long _order;
    private double _nextWaterSound;
    private Point3? _audible;
    private float _nearestSound;
    public int PendingCount => _queued.Count;
    public int LastProcessedCount { get; private set; }
    private double Interval => _lava ? 1.5 : TickSeconds;
    private int DropSearchDistance => _lava ? 2 : 4;

    internal FluidSimulation(World world,bool lava=false)
    {
        _world=world; _lava=lava;
    }

    private void Enqueue(Point3 cell)
    {
        if (!_world.Contains(cell.X,cell.Y,cell.Z) || !_world.IsSimulated(cell) || !_queued.Add(cell)) return;
        double baseTime = _scheduledTime.HasValue ? Math.Max(_scheduledTime.Value, _clock - Interval) : _clock;
        _queue.Enqueue(cell,(baseTime+Interval,_order++));
    }

    private BlockType At(Point3 p) => _world.GetBlock(p.X,p.Y,p.Z);
    private BlockType Source => _lava ? BlockType.LavaSource : BlockType.WaterSource;
    private bool IsFluid(BlockType block) => _lava ? Lava.IsLava(block) : Water.IsWater(block);
    private bool IsSource(BlockType block) => block == Source;
    private int Decay(BlockType block) => !IsFluid(block) ? -1 : _lava ? Lava.Decay(block) : Water.Decay(block);
    private BlockType FromDecay(int decay) => decay <= 8 ? (BlockType)((int)Source+decay)
        : (BlockType)((int)(_lava ? BlockType.LavaFalling1 : BlockType.WaterFalling1)+decay-9);

    internal void Changed(Point3 cell, BlockType current)
    {
        if (IsFluid(current)) Enqueue(cell);
        foreach (Point3 offset in Neighbors)
        {
            Point3 neighbor = cell + offset;
            if (IsFluid(At(neighbor))) Enqueue(neighbor);
        }
        // When terrain changes (e.g., digging a drop-off hole or placing a wall),
        // wake nearby fluid cells within slope-search range so existing streams
        // immediately re-evaluate their shortest route.
        if (!IsFluid(current))
        {
            int range = DropSearchDistance;
            long minCx = Streaming.Coordinates.FloorDiv16(cell.X - range), maxCx = Streaming.Coordinates.FloorDiv16(cell.X + range);
            long minCz = Streaming.Coordinates.FloorDiv16(cell.Z - range), maxCz = Streaming.Coordinates.FloorDiv16(cell.Z + range);
            bool anyFluid = false;
            if (_world.IsInfinite)
            {
                int minSy = cell.Y >> 4;
                int maxSy = (cell.Y + 1) >> 4;
                for (int sy = minSy; sy <= maxSy && !anyFluid; sy++)
                for (long cz = minCz; cz <= maxCz && !anyFluid; cz++)
                for (long cx = minCx; cx <= maxCx; cx++)
                    if (_world.TryGetCubicSection(new Streaming.SectionCoord(cx, sy, cz), out var sec) && (_lava ? sec.LavaCount : sec.WaterCount) > 0)
                    { anyFluid = true; break; }
            }
            else
            {
                for (long cz = minCz; cz <= maxCz && !anyFluid; cz++)
                for (long cx = minCx; cx <= maxCx; cx++)
                    if (_world.TryGetChunkAt(cx * 16, cz * 16, out var c) && (_lava ? c.LavaCount : c.WaterCount) > 0)
                    { anyFluid = true; break; }
            }
            if (!anyFluid) return;
            for (int dy = 0; dy <= 1; dy++)
            for (int dz = -range; dz <= range; dz++)
            {
                int rem = range - Math.Abs(dz);
                for (int dx = -rem; dx <= rem; dx++)
                {
                    if (dx == 0 && dz == 0 && dy == 0) continue;
                    Point3 near = new(cell.X + dx, cell.Y + dy, cell.Z + dz);
                    if (IsFluid(At(near))) Enqueue(near);
                }
            }
        }
    }

    public void Initialize()
    {
        _queue.Clear();
        _queued.Clear();
        _clock=0;
        _nextWaterSound=0;
        foreach (Chunk chunk in _world.Chunks) InitializeChunk(chunk);
    }

    internal void EnqueueInitialize(Chunk chunk)
    {
        if (chunk == null) return;
        if (!_world.IsInfinite) { InitializeChunk(chunk); return; }
        if (_pendingInitSet.Add(new Streaming.ChunkAddress(chunk.X, chunk.Z)))
            _pendingInit.Enqueue(chunk);
    }

    private void ProcessPendingInit(double budgetMs)
    {
        if (_pendingInit.Count == 0 && _pendingInitSections.Count == 0) return;
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        int done = 0;
        while (_pendingInit.Count > 0 && done < 2)
        {
            var chunk = _pendingInit.Dequeue();
            var addr = new Streaming.ChunkAddress(chunk.X, chunk.Z);
            if (!_pendingInitSet.Remove(addr)) continue;
            if (!_world.TryGetChunkAt(chunk.OriginX, chunk.OriginZ, out var live) || !ReferenceEquals(live, chunk)) continue;
            InitializeChunk(chunk);
            done++;
            if (System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds >= budgetMs) return;
        }
        int secDone = 0;
        while (_pendingInitSections.Count > 0 && secDone < 4)
        {
            var coord = _pendingInitSections.Dequeue();
            if (!_pendingInitSectionSet.Remove(coord)) continue;
            if (!_world.TryGetCubicSection(coord, out var live)) continue;
            InitializeSection(live);
            secDone++;
            if (System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds >= budgetMs) return;
        }
    }

    public void Update(double elapsed)
        => Update(elapsed, _lava ? 512 : MaximumUpdatesPerTick);

    internal void Update(double elapsed,int budget)
    {
        LastProcessedCount=0;
        if (!double.IsFinite(elapsed) || elapsed <= 0) return;
        ProcessPendingInit(0.5);
        _clock += elapsed;
        if (budget>0) ProcessDue(budget);
    }

    public void Tick() => Update(Interval);

    private void ProcessDue(int budget)
    {
        if (!_queue.TryPeek(out _,out var first) || first.Due>_clock+1e-9) return;
        budget = Math.Min(_queue.Count,budget);
        _audible=null; _nearestSound=12*12;
        while (LastProcessedCount < budget && _queue.TryPeek(out Point3 cell,out var next) && next.Due <= _clock+1e-9)
        {
            _queue.Dequeue();
            if (!_queued.Remove(cell)) continue;
            LastProcessedCount++;
            if (!_world.IsSimulated(cell) || !IsFluid(At(cell))) continue;
            // Don't interpret a missing upstream chunk or downhill route as air.
            if (!NeighborhoodLoaded(cell)) { Enqueue(cell); continue; }
            _scheduledTime=next.Due;
            try { Step(cell); }
            finally { _scheduledTime=null; }
        }
        if (_audible.HasValue)
        {
            _world.Sounds?.At(SoundKind.WaterFlow,_world.Center(_audible.Value),.4f);
            _nextWaterSound=_clock+TickSeconds;
        }
    }

    private bool NeighborhoodLoaded(Point3 cell)
    {
        if (!_world.IsInfinite) return true;
        if (cell.Y > _world.MinY && !_world.IsLoaded(new(cell.X, cell.Y - 1, cell.Z))) return false;
        // A Beta flow search can look four steps beyond the first side cell.
        for (long z=cell.Z-5; z<=cell.Z+5; z+=10)
        for (long x=cell.X-5; x<=cell.X+5; x+=10)
        {
            long px=Math.Clamp(x,-Streaming.Coordinates.MaximumBlock,Streaming.Coordinates.MaximumBlock-1);
            long pz=Math.Clamp(z,-Streaming.Coordinates.MaximumBlock,Streaming.Coordinates.MaximumBlock-1);
            if (!_world.IsLoaded(new(px,cell.Y,pz))) return false;
        }
        return true;
    }

    private bool BlocksFlow(Point3 cell)
    {
        if (!_world.Contains(cell.X,cell.Y,cell.Z)) return true;
        BlockType block=At(cell);
        return Blocks.IsSolid(block)
            || WoodContent.IsSign(block) || WoodContent.IsDoor(block) || WoodContent.IsFenceGate(block)
            || block == GlassConstruction.Door || block == GlassConstruction.Trapdoor
            || WoodenTrapdoors.Is(block) || block == CoastalContent.Sugarcane;
    }

    private bool CanDisplace(Point3 cell)
    {
        if (BlocksFlow(cell)) return false;
        BlockType block=At(cell);
        return !IsFluid(block) && !Lava.IsLava(block) && !Water.IsWater(block);
    }

    private bool CanSpreadInto(Point3 cell, int lateral)
    {
        if (CanDisplace(cell)) return true;
        BlockType block = At(cell);
        if (!IsFluid(block) || IsSource(block)) return false;
        int current = Decay(block);
        return current < 8 && current > lateral;
    }

    private void Step(Point3 cell)
    {
        if (_lava && _world.HardenLava(cell)) return;
        int decay=Decay(At(cell));
        Point3 below=cell+Down;
        if (decay>0)
        {
            int best=8, sources=0;
            foreach (Point3 direction in Horizontal)
            {
                int neighbor=Decay(At(cell+direction));
                if (neighbor<0) continue;
                if (neighbor==0) sources++;
                best=Math.Min(best,neighbor>=8 ? 0 : neighbor);
            }
            int next=best+(_lava ? 2 : 1);
            if (next>=8) next=-1;
            int above=Decay(At(cell+Up));
            if (above>=0) next=above|8;
            // Modern Minecraft infinite water: 2+ adjacent sources over solid ground OR another water source.
            BlockType belowBlock = At(below);
            if (!_lava && sources>=2 && (Blocks.IsSolid(belowBlock) || belowBlock==BlockType.WaterSource)) next=0;
            if (next!=decay)
            {
                bool receding = next < 0 || (decay < 8 && next > decay) || (decay >= 8 && next < 8);
                if (!Set(cell,next<0 ? BlockType.Air : FromDecay(next))) return;
                decay=Decay(At(cell)); // Contact can harden lava during the block update.
                if (decay<0 || receding) return;
            }
        }

        // Lava flowing downward into water turns the water into Stone (Minecraft behavior).
        if (_lava && Water.IsWater(At(below)))
        {
            if (_world.SetBlock(below.X, below.Y, below.Z, BlockType.Stone))
                _world.Sounds?.At(SoundKind.Fizz, _world.Center(below));
            return;
        }

        if (CanDisplace(below))
        {
            Set(below,FromDecay(decay|8),dislodge:true);
            return;
        }
        if (IsFluid(At(below)) && !IsSource(At(below)) && Decay(At(below)) < 8)
        {
            Set(below,FromDecay(decay|8));
            return;
        }

        int lateral=decay>=8 ? 1 : decay+(_lava ? 2 : 1);
        if (lateral>7 || (decay!=0 && !BlocksFlow(below))) return;
        Spread(cell,lateral);
    }

    private void Spread(Point3 cell,int decay)
    {
        bool canSpread=false;
        foreach (Point3 direction in Horizontal) canSpread |= CanSpreadInto(cell+direction, decay);
        if (!canSpread) return;
        Span<int> costs=stackalloc int[4];
        int best=NoDrop;
        for (int i=0;i<4;i++)
        {
            Point3 neighbor=cell+Neighbors[i];
            costs[i]=BlocksFlow(neighbor) || IsSource(At(neighbor)) ? NoDrop
                : !BlocksFlow(neighbor+Down) ? 0 : DropCostBfs(neighbor, cell);
            best=Math.Min(best,costs[i]);
        }
        for (int i=0;i<4;i++)
        {
            Point3 neighbor=cell+Neighbors[i];
            if (costs[i]==best && CanSpreadInto(neighbor, decay))
                Set(neighbor,FromDecay(decay),dislodge:CanDisplace(neighbor));
        }
    }

    // Allocation-free iterative BFS finding exact shortest horizontal distance to a drop-off.
    private int DropCostBfs(Point3 start, Point3 origin)
    {
        int maxDist = DropSearchDistance;
        // Grid offsets in [-maxDist..+maxDist] around start (at most 9x9 = 81 cells).
        int side = maxDist * 2 + 1;
        Span<bool> visited = stackalloc bool[side * side];
        Span<int> qx = stackalloc int[side * side];
        Span<int> qz = stackalloc int[side * side];
        Span<int> qd = stackalloc int[side * side];
        int head = 0, tail = 0;
        visited[maxDist * side + maxDist] = true;
        int ox0 = (int)(origin.X - start.X), oz0 = (int)(origin.Z - start.Z);
        if (Math.Abs(ox0) <= maxDist && Math.Abs(oz0) <= maxDist)
            visited[(oz0 + maxDist) * side + (ox0 + maxDist)] = true;
        qx[tail] = 0; qz[tail] = 0; qd[tail] = 0; tail++;

        while (head < tail)
        {
            int ox = qx[head], oz = qz[head], dist = qd[head];
            head++;
            if (dist >= maxDist) continue;
            int nextDist = dist + 1;
            for (int d = 0; d < 4; d++)
            {
                int nx = ox + (int)Neighbors[d].X;
                int nz = oz + (int)Neighbors[d].Z;
                if (Math.Abs(nx) > maxDist || Math.Abs(nz) > maxDist) continue;
                int idx = (nz + maxDist) * side + (nx + maxDist);
                if (visited[idx]) continue;
                visited[idx] = true;
                Point3 step = new(start.X + nx, start.Y, start.Z + nz);
                if (BlocksFlow(step) || IsSource(At(step))) continue;
                if (!BlocksFlow(step + Down)) return nextDist;
                if (nextDist < maxDist)
                {
                    qx[tail] = nx; qz[tail] = nz; qd[tail] = nextDist; tail++;
                }
            }
        }
        return NoDrop;
    }

    private bool Set(Point3 cell,BlockType block,bool dislodge=false)
    {
        bool changed = dislodge ? _world.SpreadFluid(cell,block,_lava) : _world.SetBlock(cell.X,cell.Y,cell.Z,block);
        if (!changed) return false;
        if (!_lava && _world.Sounds!=null && _clock>=_nextWaterSound)
        {
            float distance=Vector3.DistanceSquared(_world.Center(cell),_world.Sounds.Listener);
            if (distance<_nearestSound) { _nearestSound=distance; _audible=cell; }
        }
        return true;
    }
}
