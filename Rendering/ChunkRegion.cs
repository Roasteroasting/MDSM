using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

// Residency is independent of block storage. The extra rings prefetch and prevent boundary churn.
internal sealed class ChunkRegion
{
    private readonly World _world;
    private bool[] _present;
    private int _x = int.MinValue, _z, _radius;
    private long _streamX = long.MinValue, _streamZ;
    private int _streamRadius = -1, _streamResidentVersion = -1;
    public List<int> Indices { get; } = new();
    public List<int> Removed { get; } = new();
    public int Version { get; private set; }
    public int Radius => _radius;
    public int MaximumCount => (2 * (_radius + 2) + 1) * (2 * (_radius + 2) + 1);
    private Chunk[] _known;
    public ChunkRegion(World world) { _world = world; _present = new bool[world.ChunkSlotCapacity];_known=new Chunk[_present.Length]; }
    public bool Contains(int index) => index >= 0 && index < _present.Length && _present[index];
    private void EnsureCapacity(int capacity)
    {
        if (capacity <= _present.Length) return;
        Array.Resize(ref _present, capacity);
        Array.Resize(ref _known, capacity);
    }
    public bool Update(Vector3 position, float aspect, float farPlane = Camera.FarPlane, float fieldOfView = 75f)
    {
        if(_world.IsInfinite)return UpdateStreamed(position);
        int x = Math.Clamp((int)MathF.Floor(position.X / Chunk.Size), 0, _world.ChunksX - 1);
        int z = Math.Clamp((int)MathF.Floor(position.Z / Chunk.Size), 0, _world.ChunksZ - 1);
        // A sphere enclosing the far frustum corners also covers all camera elevations/directions.
        float tangent = MathF.Tan(MathHelper.ToRadians(Math.Clamp(fieldOfView, 50f, 110f)) / 2);
        int radius = (int)MathF.Ceiling(farPlane * MathF.Sqrt(1 + tangent * tangent * (1 + aspect * aspect)) / Chunk.Size) + 2;
        if (x == _x && z == _z && radius == _radius) return false;
        _x = x; _z = z; _radius = radius; Removed.Clear();
        int keep = radius + 2;
        for (int i = Indices.Count - 1; i >= 0; i--)
        {
            int index = Indices[i], dx = index % _world.ChunksX - x, dz = index / _world.ChunksX - z;
            if (dx * dx + dz * dz <= keep * keep) continue;
            _present[index] = false; Removed.Add(index); Indices.RemoveAt(i);
        }
        for (int cz = Math.Max(0, z - radius); cz <= Math.Min(_world.ChunksZ - 1, z + radius); cz++)
        for (int cx = Math.Max(0, x - radius); cx <= Math.Min(_world.ChunksX - 1, x + radius); cx++)
        {
            int dx = cx - x, dz = cz - z, index = cz * _world.ChunksX + cx;
            if (dx * dx + dz * dz > radius * radius || _present[index]) continue;
            _present[index] = true; Indices.Add(index);
        }
        Version++;
        return true;
    }
    private bool UpdateStreamed(Vector3 position)
    {
        var center=_world.AbsolutePosition(position);
        long x=MDSM.Worlds.Streaming.Coordinates.FloorDiv((long)Math.Floor(center.X),16),z=MDSM.Worlds.Streaming.Coordinates.FloorDiv((long)Math.Floor(center.Z),16);
        int radius=_world.StreamedRenderDistance;
        int residentVersion=_world.ResidentVersion;
        if(x==_streamX && z==_streamZ && radius==_streamRadius && residentVersion==_streamResidentVersion)
        {
            Removed.Clear();
            return false;
        }
        _streamX=x;_streamZ=z;_streamRadius=radius;_streamResidentVersion=residentVersion;
        Removed.Clear();bool changed=false;
        EnsureCapacity(_world.ChunkSlotCapacity);
        _radius=radius;
        for(int i=Indices.Count-1;i>=0;i--)
        {
            int slot=Indices[i];var c=_world.ChunkAtSlot(slot);
            // Keep one extra GPU ring. Reversing across a chunk boundary reuses
            // its previous geometry while the wider loaded ring owns the blocks.
            if(c==_known[slot] && c!=null && Math.Abs(c.X-x)<=_radius+1 && Math.Abs(c.Z-z)<=_radius+1)continue;
            _present[slot]=false;Removed.Add(slot);Indices.RemoveAt(i);_known[slot]=null;changed=true;
        }
        foreach(var c in _world.Chunks)if(!_present[c.Slot] && Math.Abs(c.X-x)<=_radius && Math.Abs(c.Z-z)<=_radius)
        {_present[c.Slot]=true;_known[c.Slot]=c;Indices.Add(c.Slot);changed=true;}
        if(changed)Version++;return changed;
    }
}
