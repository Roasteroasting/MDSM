using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MDSM.Persistence;

namespace MDSM.Worlds.Streaming;

internal sealed record ChunkSnapshot(ChunkAddress Address,int GeneratorVersion,byte[] Blocks,bool FromDisk=false,byte[] Metadata=null,MDSM.ContentModel.PaletteChunk StateData=null,Chunk.CacheSummary? Caches=null,ChunkGameplay DecodedMetadata=null,CubicSection.CacheSummary[] SectionCaches=null)
{
    private byte[] _blocks = Blocks;
    public byte[] Blocks { get => _blocks ??= StateData == null ? null : MaterializeLegacy(StateData); init => _blocks = value; }
    internal BlockType BlockAt(int index) => StateData != null ? StateData.TypeAt(index) : (BlockType)_blocks[index];
    internal int StateAt(int index) => StateData != null ? StateData[index] : MDSM.ContentModel.BlockStates.Default((BlockType)_blocks[index]);
    private static byte[] MaterializeLegacy(MDSM.ContentModel.PaletteChunk states)
    {
        var legacy = new byte[32768];
        for (int i = 0; i < 32768; i++) legacy[i] = checked((byte)MDSM.ContentModel.BlockStates.Get(states[i]).Type);
        return legacy;
    }
    internal byte[] Encode()
    {
        var states=StateData??MDSM.ContentModel.PaletteChunk.FromLegacy(_blocks);
        using var data=new MemoryStream(8192);using var writer=new BinaryWriter(data);
        writer.Write(3);writer.Write(GeneratorVersion);writer.Write(Address.X);writer.Write(Address.Z);writer.Write(32768);
        for(int i=0;i<8;i++)MDSM.ContentModel.RegisteredPaletteCodec.Write(data,states.Section(i),id=>MDSM.ContentModel.BlockStates.Get(id).State);
        writer.Write(Metadata?.Length??0);if(Metadata!=null)writer.Write(Metadata);return data.ToArray();
    }
    internal static ChunkSnapshot Decode(ChunkAddress expected,byte[] bytes)
    {
        using var reader=new BinaryReader(new MemoryStream(bytes,false));
        int schema=reader.ReadInt32();if(schema is <1 or >3)throw new InvalidDataException("Unsupported chunk snapshot schema.");
        int generator=reader.ReadInt32();var address=new ChunkAddress(reader.ReadInt64(),reader.ReadInt64());int length=reader.ReadInt32();
        if(generator<1 || address!=expected || length!=32768)throw new InvalidDataException("Invalid chunk identity/generator/length.");
        byte[] blocks=null;MDSM.ContentModel.PaletteChunk states=null;
        if(schema<3){blocks=reader.ReadBytes(length);if(blocks.Length!=length)throw new InvalidDataException("Truncated chunk.");foreach(byte block in blocks)if(block>241)throw new InvalidDataException("Invalid legacy chunk block ID.");}
        else
        {
            var sections=new MDSM.ContentModel.PaletteSection[8];
            for(int i=0;i<8;i++)sections[i]=MDSM.ContentModel.RegisteredPaletteCodec.Read(reader.BaseStream,MDSM.ContentModel.BlockStates.Intern);
            states=MDSM.ContentModel.PaletteChunk.FromSections(sections);
        }
        byte[] metadata=null;if(schema>=2){int count=reader.ReadInt32();if(count<0 || count>ChunkRegionStore.MaximumPayload || reader.BaseStream.Length-reader.BaseStream.Position!=count)throw new InvalidDataException("Invalid chunk metadata length.");if(count>0)metadata=reader.ReadBytes(count);}
        if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new InvalidDataException("Unexpected chunk snapshot tail.");
        return new(address,generator,blocks,true,metadata,states);
    }
}

// Owner-thread coordinator. Workers own immutable snapshots only. No graphics
// operations are allowed here; the renderer consumes revision-tagged snapshots.
internal sealed class StreamingChunks : IAsyncDisposable
{
    internal sealed class Resident
    {
        internal readonly ChunkAddress Address;
        internal readonly MDSM.ContentModel.PaletteChunk Storage;
        internal readonly Chunk.CacheSummary? Caches;
        internal readonly CubicSection.CacheSummary[] SectionCaches;
        internal byte[] Blocks {get{var bytes=new byte[32768];for(int i=0;i<bytes.Length;i++)bytes[i]=checked((byte)MDSM.ContentModel.BlockStates.Get(Storage[i]).Type);return bytes;}}
        internal BlockType BlockAt(int index) => Storage.TypeAt(index);
        internal readonly byte[] Metadata;
        internal readonly ChunkGameplay DecodedMetadata;
        internal ChunkGameplay FrozenState;
        internal byte[] FrozenMetadata;
        internal byte[] SavedMetadata;
        internal bool Persisted;
        internal long Revision,SavedRevision;
        internal bool Dirty=>Revision!=SavedRevision;
        internal Resident(ChunkSnapshot snapshot, bool seasonalGeneration)
        {
            Address=snapshot.Address;
            Storage=snapshot.StateData??MDSM.ContentModel.PaletteChunk.FromLegacy(snapshot.Blocks);
            Caches=snapshot.Caches;
            SectionCaches=snapshot.SectionCaches;
            Metadata=snapshot.Metadata;
            DecodedMetadata=snapshot.DecodedMetadata;
            SavedMetadata=snapshot.Metadata;
            Persisted=snapshot.FromDisk;
            // Untouched deterministic chunks regenerate identically; seasonal worlds persist generated trees once.
            SavedRevision=(snapshot.FromDisk || !seasonalGeneration)?0:-1;
        }
    }
    private sealed record Loading(ChunkAddress Address,Task<ChunkSnapshot> Task,CancellationTokenSource Cancellation);
    private sealed record Saving(Resident Chunk,long Revision,Task Task);
    private readonly Dictionary<ChunkAddress,Resident> _loaded=new();
    private readonly List<Loading> _loading=new();
    private readonly List<Saving> _saving=new();
    private readonly HashSet<ChunkAddress> _failed=new();
    private readonly List<ChunkAddress> _evictions=new();
    private readonly List<(Resident Chunk,long Revision,byte[] Metadata)> _checkpointCaptured=new();
    private static readonly byte[] EmptyGameplayEncoded=ChunkGameplay.Encode(ChunkGameplay.Empty);
    private readonly ChunkRegionStore _store;
    private readonly IChunkGenerator _generator;
    private int _owner=Environment.CurrentManagedThreadId;
    internal void AdoptOwner(){if(_disposed)throw new ObjectDisposedException(nameof(StreamingChunks));_owner=Environment.CurrentManagedThreadId;Sections?.AdoptOwner();}
    private ChunkAddress? _center;
    private ChunkAddress[] _centers=Array.Empty<ChunkAddress>();
    private int _centersRevision;
    private readonly DesiredComparer _desiredComparer=new();
    private HashSet<ChunkAddress> _wanted=new();
    private sealed class DesiredComparer : IComparer<ChunkAddress>
    {
        public ChunkAddress[] Centers=Array.Empty<ChunkAddress>();
        public int Compare(ChunkAddress a,ChunkAddress b)
        {
            double bestA=double.PositiveInfinity,bestB=double.PositiveInfinity;
            var centers=Centers;
            for(int c=0;c<centers.Length;c++)
            {
                var o=centers[c];
                double dax=(double)a.X-o.X,daz=(double)a.Z-o.Z,da=dax*dax+daz*daz;if(da<bestA)bestA=da;
                double dbx=(double)b.X-o.X,dbz=(double)b.Z-o.Z,db=dbx*dbx+dbz*dbz;if(db<bestB)bestB=db;
            }
            return bestA.CompareTo(bestB);
        }
    }
    private int _residentLimit;
    private bool _disposed;
    private bool _checkpointBusy;
    private bool _desiredDirty;
    private bool _shrinking;
    private readonly List<ChunkAddress> _desiredScratch=new();
    private readonly int _configuredSimulationDistance;
    internal int LoadedDistance {get;private set;}
    internal int RenderDistance {get;private set;}
    internal int SimulationDistance {get;private set;}
    internal const int MaximumWorkers=4;
    internal const int MaximumSaveWorkers=2;
    internal int LoadingCount=>_loading.Count;
    internal int SavingCount=>_saving.Count;
    internal int MaximumResident=>_residentLimit;
    internal int Count=>_loaded.Count;
    internal int InFlight=>_loading.Count+_saving.Count;
    internal Exception Error {get;private set;}
    internal int ErrorVersion {get;private set;}
    private void RecordError(Exception e){Error=e;ErrorVersion++;}
    internal bool HasFailed(ChunkAddress address){Owner();return _failed.Contains(address);}
    internal bool HasFailed(SectionCoord coord){Owner();return coord.Y<0||coord.Y>=8?(Sections!=null&&Sections.HasFailed(coord)):_failed.Contains(coord.Column);}
    internal void ClearTransientLoadErrors(){Owner();_failed.RemoveWhere(a=>!_loaded.ContainsKey(a));Sections?.ClearTransientLoadErrors();if(_failed.Count==0&&(Sections==null||Sections.Error==null))Error=null;}
    internal CubicSectionStream Sections {get;}
    private SectionCoord[] _sectionCenters=Array.Empty<SectionCoord>();
    internal ReadOnlySpan<SectionCoord> SectionCenters=>_sectionCenters;
    internal Action<Resident> Published,Retiring;
    internal Func<Resident,byte[]> Capturing;
    internal Func<Resident,ChunkGameplay> CapturingState;
    internal Func<Resident,byte[]> PreparingRetirement;
    internal Func<Resident,ChunkGameplay> PreparingRetirementState;
    internal Func<ChunkAddress,bool> IsChunkSimulated;
    internal Action<Resident> Resuming;
    internal SeasonManager Seasons { get; set; }
    internal ChunkAddress? Center=>_center;
    internal ReadOnlySpan<ChunkAddress> Centers=>_centers;
    internal int CentersRevision=>_centersRevision;
    internal void Dirty(ChunkAddress address){Owner();if(_loaded.TryGetValue(address,out var chunk))chunk.Revision++;}
    internal int GeneratorVersion=>_generator.GenerationVersion;
    internal IChunkGenerator Generator=>_generator;
    internal MDSM.ContentModel.ContentKey GeneratorKey=>_generator.Key;
    internal StreamingChunks(int seed,string directory,int loaded=12,int render=10,int simulation=6,int generatorVersion=BetaDensityGenerator.Version,MDSM.ContentModel.ContentKey? generatorKey=null)
    {
        if(loaded is <2 or >32 || render<0 || simulation<0 || render>loaded-2 || simulation>loaded-2)throw new ArgumentOutOfRangeException(nameof(loaded));
        LoadedDistance=loaded;RenderDistance=render;_configuredSimulationDistance=simulation;SimulationDistance=simulation;
        _residentLimit=(2*LoadedDistance+1)*(2*LoadedDistance+1);
        _store=new(directory);_generator=WorldGeneratorRegistry.Create(generatorKey??WorldGeneratorRegistry.Beta,seed,generatorVersion);
        Sections=new CubicSectionStream(seed,directory,generatorVersion,(_generator as BetaDensityGenerator)?.SurfaceClimate);
    }
    private void Owner(){if(Environment.CurrentManagedThreadId!=_owner)throw new InvalidOperationException("Chunk lifecycle must run on its owner thread.");ObjectDisposedException.ThrowIf(_disposed,this);}
    internal bool TryGet(ChunkAddress address,out Resident resident){Owner();return _loaded.TryGetValue(address,out resident);}
    internal bool Ready(long x,long z){Owner();return _loaded.ContainsKey(ChunkAddress.At(x,z));}
    internal bool IsWanted(ChunkAddress address)=>_wanted.Contains(address) && !_failed.Contains(address);
    // Missing chunks are explicitly solid to collision, never silently ordinary Air.
    internal bool Solid(long x,int y,long z)
    {
        Owner();if(y<0)return true;if(y>=128)return false;
        if(!_loaded.TryGetValue(ChunkAddress.At(x,z),out var chunk))return true;
        return Worlds.Blocks.IsSolid(MDSM.ContentModel.BlockStates.Get(chunk.Storage[Coordinates.Index(Coordinates.Mod(x,16),y,Coordinates.Mod(z,16))]).Type);
    }
    internal bool Set(long x,int y,long z,BlockType block)
    {
        Owner();if((uint)y>=128 || !Worlds.Blocks.IsDefined(block)||!_loaded.TryGetValue(ChunkAddress.At(x,z),out var chunk))return false;
        int index=Coordinates.Index(Coordinates.Mod(x,16),y,Coordinates.Mod(z,16));if(MDSM.ContentModel.BlockStates.Get(chunk.Storage[index]).Type==block)return false;
        chunk.Storage[index]=MDSM.ContentModel.BlockStates.Default(block);chunk.Revision++;return true;
    }
    internal void RetryFailures(){Owner();_failed.Clear();Sections?.RetryFailures();Error=null;}
    internal bool SetRenderDistance(int render)
    {
        Owner();
        int clamped = Math.Clamp(render, 2, 16);
        int loaded = Math.Clamp(clamped + 2, 4, 32);
        if (RenderDistance == clamped && LoadedDistance == loaded) return false;
        RenderDistance = clamped;
        LoadedDistance = loaded;
        SimulationDistance = Math.Min(_configuredSimulationDistance, Math.Max(0, LoadedDistance - 2));
        int nextLimit = (2 * LoadedDistance + 1) * (2 * LoadedDistance + 1);
        if (_loaded.Count > nextLimit) _shrinking = true;
        _residentLimit = Math.Max(_residentLimit, nextLimit);
        _desiredDirty = true;
        _centersRevision++;
        return true;
    }
    internal void UpdateSection(SectionCoord center) => UpdateSectionCenters(System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpan(ref center, 1));
    internal void UpdateSectionCenters(ReadOnlySpan<SectionCoord> centers)
    {
        Owner();
        if (centers.IsEmpty) throw new ArgumentException("At least one section center is required.", nameof(centers));
        if (_checkpointBusy) return;
        _sectionCenters = centers.ToArray();
        Sections?.UpdateCenters(centers, LoadedDistance);
        if (Sections?.Error != null && Error == null) RecordError(Sections.Error);

        // Include surface 2D columns for centers within vertical load range of y=0..127 (up to y~640 for Alpine views).
        int surfaceCount = 0;
        for (int i = 0; i < centers.Length; i++)
            if (centers[i].Y + CubicSectionStream.VerticalLoadedRadius >= 0 && centers[i].Y <= 40) surfaceCount++;

        if (surfaceCount == 0)
        {
            // All players are deep underground: clear surface _wanted so surface columns save & unload!
            if (_wanted.Count > 0 || _centers.Length > 0)
            {
                _desiredDirty = false;
                _centers = Array.Empty<ChunkAddress>();
                _center = null;
                _centersRevision++;
                _wanted.Clear();
                _desiredScratch.Clear();
                _failed.RemoveWhere(a => !_loaded.ContainsKey(a));
                if (_failed.Count == 0 && (Sections == null || Sections.Error == null) && Error != null) Error = null;
                foreach (var job in _loading) job.Cancellation.Cancel();
            }
            PumpSurfaceLifecycle();
            return;
        }

        var surfaceCenters = new ChunkAddress[surfaceCount];
        int w = 0;
        for (int i = 0; i < centers.Length; i++)
            if (centers[i].Y + CubicSectionStream.VerticalLoadedRadius >= 0 && centers[i].Y <= 40)
                surfaceCenters[w++] = centers[i].Column;
        bool sectionChanged = !_sectionCenters.AsSpan().SequenceEqual(centers);
        _sectionCenters = centers.ToArray();
        if (sectionChanged) _centersRevision++;
        UpdateCentersCore(surfaceCenters);
    }

    internal void Update(ChunkAddress center) => UpdateCenters(System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpan(ref center, 1));
    internal void UpdateCenters(ReadOnlySpan<ChunkAddress> centers)
    {
        Owner();
        if (_sectionCenters.Length > 0)
        {
            _sectionCenters = Array.Empty<SectionCoord>();
            _centersRevision++;
        }
        UpdateCentersCore(centers);
    }

    private void UpdateCentersCore(ReadOnlySpan<ChunkAddress> centers)
    {
        Owner();
        if(centers.IsEmpty)throw new ArgumentException("At least one chunk center is required.",nameof(centers));
        for(int i=0;i<centers.Length;i++)Coordinates.Validate(centers[i]);
        if(_checkpointBusy)return;
        if(_desiredDirty || !centers.SequenceEqual(_centers))
        {
            _desiredDirty=false;
            _centers=centers.ToArray();_center=centers[0];_centersRevision++;
            _wanted.Clear();
            int remoteRadius=Math.Min(LoadedDistance,8);
            for(int c=0;c<centers.Length;c++)
            {
                ChunkAddress origin=centers[c];
                int radius=c==0?LoadedDistance:remoteRadius;
                for(int z=-radius;z<=radius;z++)for(int x=-radius;x<=radius;x++)
                {var at=new ChunkAddress(origin.X+x,origin.Z+z);if(Coordinates.Valid(at.BlockX,at.BlockZ)&&Coordinates.Valid(at.BlockX+15,at.BlockZ+15))_wanted.Add(at);}
            }
            _desiredScratch.Clear();
            foreach(var a in _wanted)_desiredScratch.Add(a);
            _desiredComparer.Centers=_centers;
            _desiredScratch.Sort(_desiredComparer);
            _residentLimit=centers.Length==1?(2*LoadedDistance+1)*(2*LoadedDistance+1):Math.Max((2*LoadedDistance+1)*(2*LoadedDistance+1),_desiredScratch.Count+64);
            _failed.RemoveWhere(a=>!_wanted.Contains(a)&&!_loaded.ContainsKey(a));
            if(_failed.Count==0 && Error!=null)Error=null;
            foreach(var job in _loading)if(!_wanted.Contains(job.Address))job.Cancellation.Cancel();
        }
        PumpSurfaceLifecycle();
    }
    private void PumpSurfaceLifecycle()
    {
        long updateStart=Stopwatch.GetTimestamp();
        if(_shrinking && _loaded.Count<=MaximumResident)_shrinking=false;
        int wantedLoaded=0;
        if(_shrinking)foreach(var key in _loaded.Keys)if(_wanted.Contains(key))wantedLoaded++;
        bool liveStream=_loaded.Count>=9;
        int publishedCount=0;
        for(int i=_loading.Count-1;i>=0;i--)
        {
            var job=_loading[i];if(!job.Task.IsCompleted)continue;
            if(liveStream && publishedCount>0 && (publishedCount>=3 || Stopwatch.GetElapsedTime(updateStart).TotalMilliseconds>=0.8))break;
            try
            {
                var snapshot=job.Task.GetAwaiter().GetResult();
                bool room=_shrinking?wantedLoaded<MaximumResident:_loaded.Count<MaximumResident;
                if(_wanted.Contains(job.Address)&&!_loaded.ContainsKey(job.Address)&&room)
                {
                    var resident=new Resident(snapshot,Seasons!=null&&Seasons.Mode!=SeasonsMode.Off);
                    _loaded.Add(job.Address,resident);
                    try{Published?.Invoke(resident);}
                    catch{_loaded.Remove(job.Address);throw;}
                    publishedCount++;if(_shrinking)wantedLoaded++;
                }
            }
            catch(OperationCanceledException){}
            catch(Exception e){RecordError(e);_failed.Add(job.Address);}
            job.Cancellation.Dispose();_loading.RemoveAt(i);
        }
        for(int i=_saving.Count-1;i>=0;i--)
        {
            var job=_saving[i];if(!job.Task.IsCompleted)continue;
            try{job.Task.GetAwaiter().GetResult();job.Chunk.SavedRevision=job.Revision;}
            catch(Exception e){RecordError(e);_failed.Add(job.Chunk.Address);}
            _saving.RemoveAt(i);
        }
        _evictions.Clear();
        int captures=0;
        int captureLimit=_shrinking?8:2;
        foreach(var pair in _loaded)
        {
            if(_wanted.Contains(pair.Key))
            {
                if(pair.Value.FrozenState!=null || pair.Value.FrozenMetadata!=null){Resuming?.Invoke(pair.Value);pair.Value.FrozenState=null;pair.Value.FrozenMetadata=null;pair.Value.Revision++;}
                continue;
            }
            if((PreparingRetirementState!=null || PreparingRetirement!=null || CapturingState!=null || Capturing!=null) && pair.Value.FrozenState==null && pair.Value.FrozenMetadata==null)
            {
                if(captures>=captureLimit)continue;
                if(PreparingRetirementState!=null)pair.Value.FrozenState=PreparingRetirementState(pair.Value);
                else if(PreparingRetirement!=null)pair.Value.FrozenMetadata=PreparingRetirement(pair.Value);
                else if(CapturingState!=null)pair.Value.FrozenState=CapturingState(pair.Value);
                else pair.Value.FrozenMetadata=Capturing(pair.Value);
                if(!pair.Value.Dirty)
                {
                    byte[] encodedFrozen=pair.Value.FrozenMetadata??(pair.Value.FrozenState!=null?ChunkGameplay.Encode(pair.Value.FrozenState):null);
                    if(!MetadataEqual(encodedFrozen,pair.Value.SavedMetadata))
                    {
                        pair.Value.FrozenMetadata=encodedFrozen;
                        pair.Value.Revision++;
                    }
                }
                captures++;
            }
            if(pair.Value.Dirty)
            {
                // Writes must not monopolize the generation/read workers. Flight
                // continually retires a strip of chunks; sharing the two slots
                // let that entire strip drain before any new terrain could load.
                if(_saving.Count<MaximumSaveWorkers && !_failed.Contains(pair.Key) && !IsSaving(pair.Value))Save(pair.Value);
            }
            else if(!IsSaving(pair.Value))_evictions.Add(pair.Key);
        }
        int evicted=0;
        foreach(var address in _evictions)
        {
            if(liveStream && !_shrinking && evicted>0 && (evicted>=4 || Stopwatch.GetElapsedTime(updateStart).TotalMilliseconds>=0.5))break;
            Retiring?.Invoke(_loaded[address]);_loaded.Remove(address);evicted++;
        }
        foreach(var address in _desiredScratch)
        {
            int activeCount=_shrinking?wantedLoaded:_loaded.Count;
            if(_loading.Count>=MaximumWorkers || activeCount+_loading.Count>=MaximumResident)break;
            if(_loaded.ContainsKey(address)||IsLoading(address)||_failed.Contains(address))continue;
            var cancellation=new CancellationTokenSource();var token=cancellation.Token;
            Season? season=Seasons!=null && Seasons.Mode!=SeasonsMode.Off?Seasons.Current:null;
            async Task<ChunkSnapshot> Load()
            {
                byte[] stored=await _store.ReadAsync(address,token).ConfigureAwait(false);
                if(stored!=null)
                {
                    var snapshot=await Task.Run(()=>
                    {
                        var decoded=ChunkSnapshot.Decode(address,stored);
                        var states=decoded.StateData??MDSM.ContentModel.PaletteChunk.FromLegacy(decoded.Blocks);
                        ChunkGameplay meta=decoded.Metadata==null?null:ChunkGameplay.Decode(decoded.Metadata);
                        if(meta!=null)ChunkGameplay.Validate(address,meta);
                        return decoded with{StateData=states,Caches=Chunk.ComputeCaches(states),SectionCaches=ComputeSectionCaches(states),DecodedMetadata=meta};
                    },token).ConfigureAwait(false);
                    if(snapshot.GeneratorVersion!=GeneratorVersion)throw new InvalidDataException("Chunk generator does not match world manifest.");
                    return snapshot;
                }
                return await Task.Run(()=>
                {
                    var generated=_generator.GenerateComplete(address,token,season);
                    var states=generated.StateData??MDSM.ContentModel.PaletteChunk.FromLegacy(generated.Blocks);
                    ChunkGameplay meta=generated.DecodedMetadata??(generated.Metadata==null?null:ChunkGameplay.Decode(generated.Metadata));
                    if(meta!=null)ChunkGameplay.Validate(address,meta);
                    return generated with{StateData=states,Caches=Chunk.ComputeCaches(states),SectionCaches=ComputeSectionCaches(states),DecodedMetadata=meta};
                },token).ConfigureAwait(false);
            }
            _loading.Add(new(address,Load(),cancellation));
        }
    }
    private static CubicSection.CacheSummary[] ComputeSectionCaches(MDSM.ContentModel.PaletteChunk states)
    {
        int count=states.SectionCount;
        var result=new CubicSection.CacheSummary[count];
        for(int sy=0;sy<count;sy++)result[sy]=CubicSection.ComputeCaches(states.Section(sy));
        return result;
    }
    private bool IsSaving(Resident chunk){foreach(var job in _saving)if(job.Chunk==chunk)return true;return false;}
    private bool IsLoading(ChunkAddress address){foreach(var job in _loading)if(job.Address==address)return true;return false;}
    private void Save(Resident chunk)
    {
        var frozenState=chunk.FrozenState;
        var frozenMeta=chunk.FrozenMetadata;
        var fallbackMeta=chunk.Metadata;
        var capturedState=frozenState==null && frozenMeta==null ? CapturingState?.Invoke(chunk) : null;
        var capturedMeta=frozenState==null && frozenMeta==null && capturedState==null ? Capturing?.Invoke(chunk) : null;
        var storage=chunk.Storage.CloneReadOnly();
        var address=chunk.Address;
        int generatorVersion=GeneratorVersion;
        long revision=chunk.Revision;
        _saving.Add(new(chunk,revision,Task.Run(async()=>
        {
            byte[] meta=frozenMeta??(frozenState!=null?ChunkGameplay.Encode(frozenState):capturedMeta??(capturedState!=null?ChunkGameplay.Encode(capturedState):fallbackMeta));
            var snapshot=new ChunkSnapshot(address,generatorVersion,null,Metadata:meta,StateData:storage);
            await _store.WriteAsync(snapshot.Address,snapshot.Encode()).ConfigureAwait(false);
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
    internal List<ChunkSnapshot> CaptureCheckpoint()
    {
        Owner();_checkpointBusy=true;_checkpointCaptured.Clear();
        var snapshots=new List<ChunkSnapshot>();
        foreach(var r in _loaded.Values)
        {
            if(!r.Dirty && r.FrozenState==null && r.FrozenMetadata==null && IsChunkSimulated!=null && !IsChunkSimulated(r.Address))
                continue;
            byte[] meta=r.FrozenMetadata??(r.FrozenState!=null?ChunkGameplay.Encode(r.FrozenState):null)??(CapturingState!=null?ChunkGameplay.Encode(CapturingState(r)):null)??Capturing?.Invoke(r)??r.Metadata;
            if(!r.Dirty && MetadataEqual(meta,r.SavedMetadata))
                continue;
            _checkpointCaptured.Add((r,r.Revision,meta));
            snapshots.Add(new(r.Address,GeneratorVersion,null,Metadata:meta,StateData:r.Storage.CloneReadOnly()));
        }
        return snapshots;
    }
    internal async Task WriteCheckpointAsync(List<ChunkSnapshot> snapshots)
    {foreach(var job in _saving)await job.Task.ConfigureAwait(false);foreach(var batch in snapshots.Chunk(ChunkRegionStore.MaximumWriteBatch))await _store.WriteBatchAsync(batch.Select(s=>(s.Address,s.Encode())).ToArray()).ConfigureAwait(false);}
    internal async Task WriteCheckpointEncodedAsync((ChunkAddress Address,byte[] Payload)[] records)
    {foreach(var job in _saving)await job.Task.ConfigureAwait(false);if(records.Length>0)await _store.WriteCheckpointRegionsAsync(records).ConfigureAwait(false);}
    internal async Task WaitWritesAsync(){foreach(var job in _saving)await job.Task.ConfigureAwait(false);}
    internal void FinishCheckpoint(bool success)
    {
        Owner();
        for(int i=_saving.Count-1;i>=0;i--)
        {
            var job=_saving[i];
            if(!job.Task.IsCompleted)continue;
            if(job.Task.IsCompletedSuccessfully)job.Chunk.SavedRevision=job.Revision;
            else if(job.Task.Exception!=null){RecordError(job.Task.Exception.GetBaseException());_failed.Add(job.Chunk.Address);}
            _saving.RemoveAt(i);
        }
        if(success)
        {
            for(int i=0;i<_checkpointCaptured.Count;i++)
            {
                var entry=_checkpointCaptured[i];
                if(entry.Chunk.Revision==entry.Revision)entry.Chunk.SavedRevision=entry.Revision;
                entry.Chunk.SavedMetadata=entry.Metadata;
                entry.Chunk.Persisted=true;
            }
            Error=null;_failed.Clear();
        }
        _checkpointCaptured.Clear();
        Sections?.FinishCheckpoint(success);
        // Failed prepared checkpoints must be recovered before more eviction
        // writes; retrying Save captures current ownership and replays the plan.
        _checkpointBusy=!success;
    }
    public ValueTask DisposeAsync()=>CloseAsync(false);
    internal async ValueTask CloseAsync(bool checkpointIsCurrent)
    {
        Owner();_disposed=true;
        foreach(var job in _loading)job.Cancellation.Cancel();
        var errors=new List<Exception>();
        var pending=new List<(ChunkAddress Address,byte[] Bytes)>();
        foreach(var chunk in _loaded.Values)if(!checkpointIsCurrent)
        {
            if(!chunk.Dirty && chunk.FrozenState==null && chunk.FrozenMetadata==null && IsChunkSimulated!=null && !IsChunkSimulated(chunk.Address))continue;
            try
            {
                byte[] meta=chunk.FrozenMetadata??(chunk.FrozenState!=null?ChunkGameplay.Encode(chunk.FrozenState):null)??(CapturingState!=null?ChunkGameplay.Encode(CapturingState(chunk)):null)??Capturing?.Invoke(chunk)??chunk.Metadata;
                if(!chunk.Dirty && MetadataEqual(meta,chunk.SavedMetadata))continue;
                pending.Add((chunk.Address,new ChunkSnapshot(chunk.Address,GeneratorVersion,null,Metadata:meta,StateData:chunk.Storage.CloneReadOnly()).Encode()));
            }
            catch(Exception e){errors.Add(e);}
        }
        ValueTask? sectionsClose=null;
        if(Sections!=null)
            try{sectionsClose=Sections.CloseAsync(checkpointIsCurrent, finalize: false);}catch(Exception e){errors.Add(e);}
        try
        {
            foreach(var job in _loading)try{await job.Task.ConfigureAwait(false);}catch(OperationCanceledException){}catch(Exception e){errors.Add(e);}finally{job.Cancellation.Dispose();}
            foreach(var job in _saving)try{await job.Task.ConfigureAwait(false);job.Chunk.SavedRevision=job.Revision;}catch(Exception e){errors.Add(e);}
            // Commit each touched region once with one durable flush instead of re-opening per 64-chunk batch.
            if(pending.Count>0)
                try{await _store.WriteCheckpointRegionsAsync(pending.ToArray()).ConfigureAwait(false);}catch(Exception e){errors.Add(e);}
            if(sectionsClose.HasValue)
                try{await sectionsClose.Value.ConfigureAwait(false);}catch(Exception e){errors.Add(e);}
        }
        finally{_loading.Clear();_saving.Clear();}
        if(errors.Count>0)
        {
            // A failed Save-and-Exit must leave the session recoverable. The
            // caller can fix storage and retry instead of losing dirty blocks.
            _disposed=false;Sections?.Reopen();Error=new AggregateException("Chunk shutdown could not complete all operations.",errors);throw Error;
        }
        Sections?.FinalizeClose();
        _store.Dispose();_loaded.Clear();
    }
}
