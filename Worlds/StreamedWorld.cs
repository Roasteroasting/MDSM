using System;
using System.Collections.Generic;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds;

public sealed partial class World
{
    public long OriginX {get;private set;}
    public long OriginZ {get;private set;}
    internal WorldPosition InfiniteSpawn {get;set;}=new(.5,100,.5);
    public Microsoft.Xna.Framework.Vector3 Center(Point3 p)=>LocalPosition(p)+new Microsoft.Xna.Framework.Vector3(.5f);
    public int LocalMinX=>IsInfinite?(int)Math.Max(int.MinValue+16,-Coordinates.MaximumBlock-OriginX):0;
    public int LocalMinZ=>IsInfinite?(int)Math.Max(int.MinValue+16,-Coordinates.MaximumBlock-OriginZ):0;
    public int LocalMaxX=>IsInfinite?(int)Math.Min(int.MaxValue-16,Coordinates.MaximumBlock-OriginX):Width;
    public int LocalMaxZ=>IsInfinite?(int)Math.Min(int.MaxValue-16,Coordinates.MaximumBlock-OriginZ):Depth;
    public WorldPosition AbsolutePosition(Microsoft.Xna.Framework.Vector3 local)=>new(OriginX+(double)local.X,local.Y,OriginZ+(double)local.Z);
    public Microsoft.Xna.Framework.Vector3 LocalPosition(WorldPosition absolute)=>new((float)(absolute.X-OriginX),(float)absolute.Y,(float)(absolute.Z-OriginZ));
    public Microsoft.Xna.Framework.Vector3 LocalPosition(Point3 cell)=>new(cell.X-OriginX,cell.Y,cell.Z-OriginZ);
    public Point3 GlobalCell(int localX,int y,int localZ)=>new(OriginX+localX,y,OriginZ+localZ);
    public Point3 GlobalCell(Microsoft.Xna.Framework.Vector3 local)=>GlobalCell((int)MathF.Floor(local.X),(int)MathF.Floor(local.Y),(int)MathF.Floor(local.Z));
    public static Point3 GlobalCell(WorldPosition absolute)=>new((long)Math.Floor(absolute.X),(int)Math.Floor(absolute.Y),(long)Math.Floor(absolute.Z));
    internal void SetOrigin(long x,long z)
    {if(!IsInfinite && (x!=0||z!=0))throw new InvalidOperationException("Finite coordinates have no moving frame.");OriginX=x;OriginZ=z;Climate.OriginX=x;Climate.OriginZ=z;}
    internal readonly struct OriginScope : IDisposable
    {
        private readonly World _world;
        private readonly long _ox, _oz;
        private readonly bool _restore, _prevSounds, _prevParticles;
        internal OriginScope(World world, long targetX, long targetZ)
        {
            _world = world;
            _ox = world.OriginX;
            _oz = world.OriginZ;
            _prevSounds = world.Sounds?.Suppressed ?? false;
            _prevParticles = world.Particles.Suppressed;
            if (world.IsInfinite && (Math.Abs(targetX - _ox) > 512 || Math.Abs(targetZ - _oz) > 512))
            {
                long nx = Coordinates.FloorDiv(targetX, 16) * 16;
                long nz = Coordinates.FloorDiv(targetZ, 16) * 16;
                world.SetOrigin(nx, nz);
                if (world.Sounds != null) world.Sounds.Suppressed = true;
                world.Particles.Suppressed = true;
                _restore = true;
            }
            else _restore = false;
        }
        public void Dispose()
        {
            if (!_restore) return;
            _world.SetOrigin(_ox, _oz);
            if (_world.Sounds != null) _world.Sounds.Suppressed = _prevSounds;
            _world.Particles.Suppressed = _prevParticles;
        }
    }
    internal OriginScope TemporaryOrigin(WorldPosition target) => new(this, (long)Math.Floor(target.X), (long)Math.Floor(target.Z));
    internal OriginScope TemporaryOrigin(Point3 cell) => new(this, cell.X, cell.Z);
    // Integer actor coordinates are local to the floating frame; Point3/Int64
    // APIs are absolute. Finite worlds have origin zero, preserving their API.
    public BlockType GetBlock(int x,int y,int z)=>GetBlock(OriginX+x,y,OriginZ+z);
    public bool SetBlock(int x,int y,int z,BlockType block)=>SetBlock(OriginX+x,y,OriginZ+z,block);
    public bool Contains(int x,int y,int z)=>Contains(OriginX+x,y,OriginZ+z);
    public int SurfaceY(int x,int z)=>SurfaceY(OriginX+x,OriginZ+z);
    public bool IsSolid(int x,int y,int z)=>IsSolid(OriginX+x,y,OriginZ+z);
    public Chunk GetChunk(int x,int z)=>GetChunk(Streaming.Coordinates.FloorDiv(OriginX,16)+x,Streaming.Coordinates.FloorDiv(OriginZ,16)+z);
    internal bool TryGetLocalChunk(int x,int z,out Chunk chunk)=>TryGetChunkAt(OriginX+(long)x*16,OriginZ+(long)z*16,out chunk);
    private readonly Dictionary<ChunkAddress,Chunk> _resident;
    private readonly Dictionary<SectionCoord,CubicSection> _residentSections = new();
    internal ColumnHeightmapCache Heightmaps { get; private set; }
    internal int LoadedSectionCount => _residentSections.Count;
    internal IReadOnlyCollection<CubicSection> LoadedSections => _residentSections.Values;
    internal int SectionVersion { get; private set; }
    internal bool TryGetCubicSection(SectionCoord coord, out CubicSection section) => _residentSections.TryGetValue(coord, out section);
    internal void MarkSectionDirty(SectionCoord coord)
    {
        if (_residentSections.TryGetValue(coord, out var sec))
        {
            sec.MarkDirty();
            sec.MarkWaterDirty();
        }
    }
    private Chunk[] _residentChunks=Array.Empty<Chunk>();
    private int _residentCount;
    private bool _residentsDirty;
    internal int ResidentVersion {get;private set;}
    private ReadOnlySpan<Chunk> EnsureResidentArray()
    {
        if(_residentsDirty)
        {
            _residentCount=_resident.Count;
            if(_residentCount>_residentChunks.Length)Array.Resize(ref _residentChunks,Math.Max(_residentCount,_residentChunks.Length==0?64:_residentChunks.Length*2));
            if(_residentCount>0)_resident.Values.CopyTo(_residentChunks,0);
            if(_residentCount<_residentChunks.Length)Array.Clear(_residentChunks,_residentCount,_residentChunks.Length-_residentCount);
            _residentsDirty=false;
        }
        return _residentChunks.AsSpan(0,_residentCount);
    }
    internal StreamingChunks ChunkLifecycle {get;private set;}
    public bool IsRemote {get;private set;}
    private int _remoteRenderDistance=10;
    internal int StreamedRenderDistance=>ChunkLifecycle?.RenderDistance??_remoteRenderDistance;
    internal void SetRenderDistance(int render)
    {
        int clamped = Math.Clamp(render, 4, 16);
        if (ChunkLifecycle != null) { ChunkLifecycle.SetRenderDistance(clamped); RefreshSimulationWindow(); }
        else if (IsRemote) _remoteRenderDistance = clamped;
        if (IsInfinite && _slots != null && _slots.Length < ChunkSlotCapacity)
            Array.Resize(ref _slots, ChunkSlotCapacity);
    }
    internal int ChunkSlotCapacity=>IsInfinite?Math.Max(_slots?.Length??0,ChunkLifecycle?.MaximumResident??9):ChunkCount;
    private Chunk[] _slots;
    internal Chunk ChunkAtSlot(int index)=>IsInfinite?(_slots!=null&&index>=0&&index<_slots.Length?_slots[index]:null):_chunks[index];
    internal Microsoft.Xna.Framework.BoundingBox RelativeBounds(Chunk chunk)
    {var p=new Microsoft.Xna.Framework.Vector3(chunk.OriginX-OriginX,0,chunk.OriginZ-OriginZ);return new(p,p+new Microsoft.Xna.Framework.Vector3(16,128,16));}
    public Microsoft.Xna.Framework.BoundingBox LocalBounds(Point3 cell)
    {var p=LocalPosition(cell);return new(p,p+Microsoft.Xna.Framework.Vector3.One);}
    internal static World OpenStreamed(int seed,string regions,int loaded=12,int render=10,int simulation=6,int generatorVersion=BetaDensityGenerator.Version,SeasonsMode seasons=SeasonsMode.Off,MDSM.ContentModel.ContentKey? generatorKey=null)
    {
        var world=new World(seed,WorldSize.Infinite,false,seasons);
        world.Climate.VariedGeneration=true;
        world.Climate.NoiseBiomes=generatorVersion>=5;
        world.ChunkLifecycle=new StreamingChunks(seed,regions,loaded,render,simulation,generatorVersion,generatorKey){Seasons=world.Seasons};
        world._slots=new Chunk[world.ChunkSlotCapacity];
        world.ChunkLifecycle.Published=world.Publish;
        world.ChunkLifecycle.Retiring=world.Retire;
        world.ChunkLifecycle.Capturing=r=>ChunkGameplay.Encode(world.CaptureGameplay(r.Address));
        world.ChunkLifecycle.CapturingState=r=>world.CaptureGameplay(r.Address);
        world.ChunkLifecycle.PreparingRetirement=world.PrepareRetirement;
        world.ChunkLifecycle.PreparingRetirementState=world.PrepareRetirementState;
        world.ChunkLifecycle.IsChunkSimulated=a=>world.IsSimulated(new(a.BlockX,0,a.BlockZ));
        world.ChunkLifecycle.Resuming=r=>{world.RestoreGameplay(r.Address,r.FrozenState??ChunkGameplay.Decode(r.FrozenMetadata),true);world.Structures.IndexChunk(world._resident[r.Address]);world.Electricity.Publish(world._resident[r.Address]);};
        if (world.ChunkLifecycle.Sections != null)
        {
            world.ChunkLifecycle.Sections.PublishedSection = world.PublishSection;
            world.ChunkLifecycle.Sections.RetiringSection = world.RetireSection;
            world.ChunkLifecycle.Sections.CapturingSectionState = r => world.CaptureSectionGameplay(r.Coord);
            world.ChunkLifecycle.Sections.PreparingSectionRetirementState = r => { var s = world.CaptureSectionGameplay(r.Coord); world.DetachSectionGameplay(r.Coord); return s; };
            world.ChunkLifecycle.Sections.ResumingSection = r => { if (r.FrozenState != null) world.RestoreSectionGameplay(r.Coord, r.FrozenState); };
        }
        return world;
    }
    public bool IsLoaded(Point3 cell)=>!IsInfinite?Contains(cell.X,cell.Y,cell.Z):_residentSections.ContainsKey(SectionCoord.At(cell.X,cell.Y,cell.Z));
    internal void MountSurfaceSections(Chunk chunk, CubicSection.CacheSummary[] sectionCaches = null)
    {
        int sectionCount = chunk.Storage.SectionCount;
        for (int sy = 0; sy < sectionCount; sy++)
        {
            var coord = new SectionCoord(chunk.X, sy, chunk.Z);
            var storage = chunk.Storage.Section(sy);
            if (_residentSections.TryGetValue(coord, out var existing))
            {
                existing.ShareStorage(storage);
                if (sectionCaches != null && sy < sectionCaches.Length) existing.ApplyCaches(in sectionCaches[sy]);
                else existing.RebuildCaches();
            }
            else
            {
                var sec = new CubicSection(coord, storage);
                if (sectionCaches != null && sy < sectionCaches.Length) sec.ApplyCaches(in sectionCaches[sy]);
                else sec.RebuildCaches();
                _residentSections[coord] = sec;
            }
            SectionVersion++;
        }
        for (int sy = 0; sy < sectionCount; sy++)
        {
            var c = new SectionCoord(chunk.X, sy, chunk.Z);
            var sec = _residentSections[c];
            bool hasOpen = !sec.IsCompletelyOpaque;
            void DirtyIfExposed(SectionCoord n)
            {
                if (hasOpen || (_residentSections.TryGetValue(n, out var ns) && !ns.IsCompletelyOpaque))
                    MarkSectionDirty(n);
            }
            DirtyIfExposed(new(c.X - 1, c.Y, c.Z));
            DirtyIfExposed(new(c.X + 1, c.Y, c.Z));
            DirtyIfExposed(new(c.X, c.Y, c.Z - 1));
            DirtyIfExposed(new(c.X, c.Y, c.Z + 1));
            if (sy == 0) DirtyIfExposed(new(c.X, -1, c.Z));
            if (sy == sectionCount - 1) DirtyIfExposed(new(c.X, sectionCount, c.Z));
            if (hasOpen || sec.HasEmitters) Lighting.InvalidateSection(c);
        }
    }
    private void UnmountSurfaceSections(ChunkAddress address)
    {
        for (int sy = 0; sy < Height / 16; sy++)
        {
            var c = new SectionCoord(address.X, sy, address.Z);
            if (_residentSections.Remove(c, out var removed))
            {
                SectionVersion++;
                if (!removed.IsCompletelyOpaque || removed.HasEmitters)
                    Lighting.InvalidateSection(c);
            }
        }
    }
    internal bool TryGetChunkAt(long x,long z,out Chunk chunk)
    {
        if(IsInfinite)return _resident.TryGetValue(ChunkAddress.At(x,z),out chunk);
        if(x<0 || x>=Width || z<0 || z>=Depth){chunk=null;return false;}
        chunk=GetChunk(x/16,z/16);return true;
    }
    private void Publish(StreamingChunks.Resident resident)
    {
        ChunkGameplay state=resident.DecodedMetadata;
        if(state==null && resident.Metadata!=null)
        {
            state=ChunkGameplay.Decode(resident.Metadata);
            ChunkGameplay.Validate(resident.Address,state);
        }
        var chunk=new Chunk(resident.Address.X,resident.Address.Z,resident.Storage);
        if(_slots.Length<ChunkSlotCapacity)Array.Resize(ref _slots,ChunkSlotCapacity);
        chunk.Slot=Array.FindIndex(_slots,c=>c==null);
        if(chunk.Slot<0){chunk.Slot=_slots.Length;Array.Resize(ref _slots,Math.Max(_slots.Length*2,chunk.Slot+1));}
        _slots[chunk.Slot]=chunk;
        if(resident.Caches is Chunk.CacheSummary caches)chunk.ApplyCaches(in caches);else chunk.RebuildCaches();
        _resident.Add(resident.Address,chunk);RefreshResidents();
        MountSurfaceSections(chunk, resident.SectionCaches);
        Heightmaps?.ApplyLoadedColumn(chunk);
        Shelters.Invalidate(resident.Address);
        try{if(state!=null)RestoreGameplay(resident.Address,state,true);Structures.IndexChunk(chunk);Fluids.EnqueueInitialize(chunk);LavaFlow.EnqueueInitialize(chunk);Farming.InitializeChunk(chunk);}
        catch{DetachGameplay(resident.Address,true);UnmountSurfaceSections(resident.Address);_resident.Remove(resident.Address);_slots[chunk.Slot]=null;RefreshResidents();throw;}
        Electricity.Publish(chunk);
        Revision++;
        Lighting.Invalidate(new(chunk.OriginX,64,chunk.OriginZ));
    }
    private void Retire(StreamingChunks.Resident resident)
    {if(_resident.Remove(resident.Address,out var chunk)){UnmountSurfaceSections(resident.Address);_slots[chunk.Slot]=null;}RefreshResidents();Shelters.Invalidate(resident.Address);Revision++;Lighting.Invalidate(new(resident.Address.BlockX,64,resident.Address.BlockZ));}
    private void RefreshResidents()
    {_residentsDirty=true;ResidentVersion++;}
    internal static World OpenRemote(int seed,int render=10,SeasonsMode seasons=SeasonsMode.Off,Season currentSeason=Season.Spring,Season? seasonOverride=null,bool noiseBiomes=true)
    {
        var world=new World(seed,WorldSize.Infinite,false,seasons);
        world.IsRemote=true;
        world._remoteRenderDistance=Math.Clamp(render,2,16);
        world.Climate.VariedGeneration=true;
        world.Climate.NoiseBiomes=noiseBiomes;
        if(seasons==SeasonsMode.On)
        {
            if(seasonOverride.HasValue&&Enum.IsDefined(seasonOverride.Value))world.Seasons.RestoreOverride(seasonOverride);
            else world.Seasons.ApplyRemote(currentSeason);
        }
        int side=2*(world._remoteRenderDistance+2)+1;
        world._slots=new Chunk[Math.Max(625,side*side)];
        return world;
    }
    internal void ApplyRemoteChunk(ChunkAddress address,MDSM.ContentModel.PaletteChunk storage)
    {
        if(!IsRemote)throw new InvalidOperationException("Remote chunks can only be applied to a remote world.");
        if(_resident.TryGetValue(address,out var existing))
        {
            DetachRemoteChunkMetadata(address);
            existing.ShareStorage(storage);existing.RebuildCaches();existing.MarkDirty();existing.MarkWaterDirty();
            MountSurfaceSections(existing);
            Heightmaps?.ApplyLoadedColumn(existing);
            Structures.IndexChunk(existing);
        }
        else
        {
            var chunk=new Chunk(address.X,address.Z);
            int slot=Array.FindIndex(_slots,c=>c==null);
            if(slot<0){slot=_slots.Length;Array.Resize(ref _slots,Math.Max(_slots.Length*2,slot+1));}
            chunk.Slot=slot;_slots[slot]=chunk;
            chunk.ShareStorage(storage);chunk.RebuildCaches();_resident.Add(address,chunk);RefreshResidents();
            MountSurfaceSections(chunk);
            Heightmaps?.ApplyLoadedColumn(chunk);
            Structures.IndexChunk(chunk);
        }
        for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++)
            if((dx!=0||dz!=0)&&TryGetChunkAt((address.X+dx)*16,(address.Z+dz)*16,out var n)){n.MarkDirty();n.MarkWaterDirty();}
        Shelters.Invalidate(address);
        Revision++;
        Lighting.Invalidate(new(address.BlockX,64,address.BlockZ));
        Lighting.TowerTerrainChanged();
    }
    internal bool UnloadRemoteChunk(ChunkAddress address)
    {
        if(!IsRemote||!_resident.Remove(address,out var chunk))return false;
        DetachRemoteChunkMetadata(address);
        UnmountSurfaceSections(address);
        _slots[chunk.Slot]=null;RefreshResidents();
        Shelters.Invalidate(address);Revision++;
        Lighting.Invalidate(new(address.BlockX,64,address.BlockZ));
        Lighting.TowerTerrainChanged();
        return true;
    }
    private void DetachRemoteChunkMetadata(ChunkAddress address)
    {
        var removeStructures = new List<Point3>();
        foreach (var p in Structures.Keys) if (ChunkGameplay.Owns(address, p)) removeStructures.Add(p);
        foreach (var p in removeStructures) { Torches.Remove(p); Structures.Detach(p); }
        var removeSigns = new List<Point3>();
        foreach (var p in Signs.Keys) if (ChunkGameplay.Owns(address, p)) removeSigns.Add(p);
        foreach (var p in removeSigns) Signs.Remove(p);
        var removeContainers = new List<Point3>();
        foreach (var p in Containers.Entries.Keys) if (ChunkGameplay.Owns(address, p)) removeContainers.Add(p);
        foreach (var p in removeContainers) Containers.Detach(p);
    }
    internal bool ApplyRemoteBlockState(Point3 cell,MDSM.ContentModel.RegisteredBlockState state)
    {
        if(!IsRemote||cell.Y<MinY||cell.Y>=MaxY)return false;
        var sc=SectionCoord.At(cell.X,cell.Y,cell.Z);
        if(!_residentSections.TryGetValue(sc,out var section))return false;
        int handle=MDSM.ContentModel.BlockStates.Intern(state);
        var entry=MDSM.ContentModel.BlockStates.Get(handle);
        long chunkX=sc.X,chunkZ=sc.Z;
        int localX=Streaming.Coordinates.Mod16(cell.X),localY=cell.Y&15,localZ=Streaming.Coordinates.Mod16(cell.Z);
        BlockType previous=section.GetBlock(localX,localY,localZ);
        if(!section.SetStateHandle(localX,localY,localZ,handle))return false;
        if(cell.Y>=0 && TryGetChunkAt(cell.X,cell.Z,out var chunk))
        {
            chunk.SyncCellMetadata(localX,cell.Y,localZ,previous,entry.Type);
            chunk.MarkDirty();chunk.MarkWaterDirty();
            if(localX==0)MarkDirty(chunkX-1,chunkZ);if(localX==Chunk.Size-1)MarkDirty(chunkX+1,chunkZ);
            if(localZ==0)MarkDirty(chunkX,chunkZ-1);if(localZ==Chunk.Size-1)MarkDirty(chunkX,chunkZ+1);
            for(long cz=chunkZ-(localZ==0?1:0);cz<=chunkZ+(localZ==Chunk.Size-1?1:0);cz++)
            for(long cx=chunkX-(localX==0?1:0);cx<=chunkX+(localX==Chunk.Size-1?1:0);cx++)
                if(TryGetChunkAt(cx*16,cz*16,out var neighbor))neighbor.MarkWaterDirty();
        }
        if(Water.IsWater(previous)||Water.IsWater(entry.Type)||Lava.IsLava(previous)||Lava.IsLava(entry.Type))section.MarkWaterDirty();
        if(localX==0)MarkSectionDirty(new(sc.X-1,sc.Y,sc.Z));
        if(localX==15)MarkSectionDirty(new(sc.X+1,sc.Y,sc.Z));
        if(localZ==0)MarkSectionDirty(new(sc.X,sc.Y,sc.Z-1));
        if(localZ==15)MarkSectionDirty(new(sc.X,sc.Y,sc.Z+1));
        if(localY==0)MarkSectionDirty(new(sc.X,sc.Y-1,sc.Z));
        if(localY==15)MarkSectionDirty(new(sc.X,sc.Y+1,sc.Z));
        Heightmaps?.NotifyBlockChanged(cell,entry.Type,this);
        Structures.IndexCell(cell,entry);
        Lighting.Changed(cell,previous,entry.Type);
        Lighting.TowerTerrainChanged(cell);
        Shelters.Invalidate(new(chunkX,chunkZ));
        Revision++;
        return true;
    }
    private void PublishSection(CubicSectionStream.SectionResident resident)
    {
        var section = new CubicSection(resident.Coord, resident.Storage);
        if (resident.Caches is CubicSection.CacheSummary caches) section.ApplyCaches(in caches);
        else section.RebuildCaches();
        _residentSections.Add(resident.Coord, section);
        SectionVersion++;
        if (resident.Coord.Y >= Height / 16 && !section.IsEmptyAir)
            Heightmaps?.ApplyLoadedUpperSection(section);
        try
        {
            if (resident.DecodedMetadata != null && !resident.DecodedMetadata.IsEmpty)
                RestoreSectionGameplay(resident.Coord, resident.DecodedMetadata);
            Structures.IndexSection(section);
            Electricity.PublishSection(section);
            Fluids.EnqueueInitializeSection(section);
            LavaFlow.EnqueueInitializeSection(section);
            Fire.InitializeSection(section);
        }
        catch { DetachSectionGameplay(resident.Coord); _residentSections.Remove(resident.Coord); SectionVersion++; throw; }
        // Neighbor face-sharing invalidation only when at least one side can expose a face.
        var c = resident.Coord;
        bool hasOpen = !section.IsCompletelyOpaque;
        bool hasLight = hasOpen || section.HasEmitters;
        void DirtyIfExposed(SectionCoord n)
        {
            if (hasOpen || (_residentSections.TryGetValue(n, out var ns) && !ns.IsCompletelyOpaque))
                MarkSectionDirty(n);
        }
        DirtyIfExposed(new(c.X - 1, c.Y, c.Z));
        DirtyIfExposed(new(c.X + 1, c.Y, c.Z));
        DirtyIfExposed(new(c.X, c.Y, c.Z - 1));
        DirtyIfExposed(new(c.X, c.Y, c.Z + 1));
        DirtyIfExposed(new(c.X, c.Y - 1, c.Z));
        DirtyIfExposed(new(c.X, c.Y + 1, c.Z));
        Revision++;
        if (hasLight) Lighting.InvalidateSection(c);
        if (c.Y >= Height / 16)
        {
            Lighting.InvalidateSection(new(c.X, c.Y - 1, c.Z));
            if (!section.IsEmptyAir)
            {
                MarkSectionDirty(c);
                MarkSectionDirty(new(c.X, c.Y - 1, c.Z));
                MarkSectionDirty(new(c.X, c.Y + 1, c.Z));
            }
        }
    }
    private void RetireSection(CubicSectionStream.SectionResident resident)
    {
        Fluids.DetachSection(resident.Coord);
        LavaFlow.DetachSection(resident.Coord);
        Fire.DetachSection(resident.Coord);
        Electricity.DetachSection(resident.Coord);
        if (_residentSections.Remove(resident.Coord, out var removed))
        {
            SectionVersion++;
            Revision++;
            if (!removed.IsCompletelyOpaque || removed.HasEmitters)
                Lighting.InvalidateSection(resident.Coord);
        }
    }
    internal void UpdateStreaming(ChunkAddress center){if(ChunkLifecycle==null)return;ChunkLifecycle.Update(center);RefreshSimulationWindow();}
    internal void UpdateSectionStreaming(SectionCoord center){if(ChunkLifecycle==null)return;ChunkLifecycle.UpdateSection(center);RefreshSimulationWindow();}
    internal void UpdateStreamingCenters(ReadOnlySpan<ChunkAddress> centers){if(ChunkLifecycle==null)return;ChunkLifecycle.UpdateCenters(centers);RefreshSimulationWindow();}
    internal void UpdateSectionStreamingCenters(ReadOnlySpan<SectionCoord> centers){if(ChunkLifecycle==null)return;ChunkLifecycle.UpdateSectionCenters(centers);RefreshSimulationWindow();}
    internal void MarkStreamedDirty(long chunkX,long chunkZ)=>ChunkLifecycle?.Dirty(new(chunkX,chunkZ));
    internal void MarkStreamedDirty(SectionCoord coord)=>ChunkLifecycle?.Sections?.MarkDirty(coord);
    internal void MarkStreamedDirty(Point3 cell)
    {
        if (cell.Y < 0 || cell.Y >= Height) MarkStreamedDirty(SectionCoord.At(cell.X, cell.Y, cell.Z));
        else MarkStreamedDirty(Coordinates.FloorDiv16(cell.X), Coordinates.FloorDiv16(cell.Z));
    }
}
