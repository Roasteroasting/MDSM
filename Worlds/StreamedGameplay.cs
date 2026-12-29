using System;
using System.Collections.Generic;
using System.Linq;
using MDSM.Entities;
using MDSM.Persistence;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds;

public sealed partial class World
{
    private readonly Dictionary<ChunkAddress,ChunkGameplay> _sleeping;
    private int _simulationResidentVersion=-1;
    private int _simulationCentersRevision=-1;
    internal Projectiles LiveProjectiles {get;set;}
    internal BoatCollection LiveBoats {get;set;}
    internal TntCollection LiveTnt {get;set;}
    internal bool IsSimulated(Point3 p)
    {
        if(!IsInfinite)return true;
        if(ChunkLifecycle==null || !IsLoaded(p))return false;
        int radius=ChunkLifecycle.SimulationDistance;
        var secCenters=ChunkLifecycle.SectionCenters;
        if(secCenters.Length>0)
        {
            var sc=SectionCoord.At(p.X,p.Y,p.Z);
            for(int i=0;i<secCenters.Length;i++)
                if(Math.Abs(sc.X-secCenters[i].X)<=radius && Math.Abs(sc.Z-secCenters[i].Z)<=radius
                    && (p.Y>=0 || Math.Abs(sc.Y-secCenters[i].Y)<=CubicSectionStream.VerticalSimulationRadius))
                    return true;
            return false;
        }
        var a=ChunkAddress.At(p.X,p.Z);
        var centers=ChunkLifecycle.Centers;
        for(int i=0;i<centers.Length;i++)
            if(Math.Abs(a.X-centers[i].X)<=radius && Math.Abs(a.Z-centers[i].Z)<=radius)return true;
        return false;
    }
    internal ChunkGameplay CaptureSectionGameplay(SectionCoord sc)
    {
        BlockEntityState[] containers = Array.Empty<BlockEntityState>();
        if (Containers.Entries.Count > 0 || Containers.Unknown.Count > 0)
        {
            List<BlockEntityState> found = null;
            foreach (var c in Containers.Entries.Values) if (ChunkGameplay.OwnsSection(sc, c.Cell)) (found ??= new()).Add(c.Capture());
            foreach (var c in Containers.Unknown.Values) if (ChunkGameplay.OwnsSection(sc, c.Cell)) (found ??= new()).Add(c);
            if (found != null) containers = found.ToArray();
        }
        SignState[] signs = Array.Empty<SignState>();
        if (Signs.Count > 0)
        {
            List<SignState> found = null;
            foreach (var s in Signs) if (ChunkGameplay.OwnsSection(sc, s.Key)) (found ??= new()).Add(new SignState(s.Key, s.Value));
            if (found != null) signs = found.ToArray();
        }
        LocatedMob[] passive = Array.Empty<LocatedMob>();
        if (LiveMobs != null && LiveMobs.Entities.Count > 0)
        {
            List<LocatedMob> found = null;
            foreach (var m in LiveMobs.CaptureChunk(sc.Column)) if (ChunkGameplay.OwnsSection(sc, m.Position)) (found ??= new()).Add(m);
            if (found != null) passive = found.ToArray();
        }
        LocatedMob[] hostile = Array.Empty<LocatedMob>();
        if (LiveHostiles != null && LiveHostiles.Entities.Count > 0)
        {
            List<LocatedMob> found = null;
            foreach (var m in LiveHostiles.CaptureChunk(sc.Column)) if (ChunkGameplay.OwnsSection(sc, m.Position)) (found ??= new()).Add(m);
            if (found != null) hostile = found.ToArray();
        }
        LocatedDrop[] drops = Array.Empty<LocatedDrop>();
        if (LiveDrops != null && LiveDrops.Entities.Count > 0)
        {
            List<LocatedDrop> found = null;
            foreach (var d in LiveDrops.CaptureChunk(sc.Column)) if (ChunkGameplay.OwnsSection(sc, d.Position)) (found ??= new()).Add(d);
            if (found != null) drops = found.ToArray();
        }
        FireState[] fire = Fire.CaptureSection(sc);
        if (containers.Length == 0 && signs.Length == 0 && passive.Length == 0 && hostile.Length == 0 && drops.Length == 0 && fire.Length == 0)
            return ChunkGameplay.Empty;
        return new ChunkGameplay { Containers = containers, Signs = signs, Passive = passive, Hostile = hostile, Drops = drops, Fire = fire };
    }
    internal void RestoreSectionGameplay(SectionCoord sc, ChunkGameplay state)
    {
        if (state == null || state.IsEmpty) return;
        if (SavedDifficulty == MDSM.Core.Difficulty.Peaceful && state.Hostile.Length > 0)
            state = state with { Hostile = Array.Empty<LocatedMob>() };
        foreach (var s in state.Signs) if (ValidSignText(s.Text)) Signs[s.Cell] = s.Text;
        if (state.Containers.Length > 0) Containers.Restore(state.Containers);
        if (state.Fire.Length > 0) Fire.Restore(state.Fire);
        if (state.Passive.Length > 0) LiveMobs?.AttachChunk(state.Passive, Array.Empty<MobRespawnState>());
        if (state.Hostile.Length > 0) LiveHostiles?.AttachChunk(state.Hostile);
        if (state.Drops.Length > 0) LiveDrops?.AttachChunk(state.Drops);
    }
    internal void DetachSectionGameplay(SectionCoord sc)
    {
        Fluids.DetachSection(sc);
        LavaFlow.DetachSection(sc);
        Fire.DetachSection(sc);
        Electricity.DetachSection(sc);
        if (Structures.Count > 0)
        {
            List<Point3> remove = null;
            foreach (var p in Structures.Keys) if (ChunkGameplay.OwnsSection(sc, p)) (remove ??= new()).Add(p);
            if (remove != null) foreach (var p in remove) { Torches.Remove(p); Structures.Detach(p); }
        }
        if (Signs.Count > 0)
        {
            List<Point3> remove = null;
            foreach (var p in Signs.Keys) if (ChunkGameplay.OwnsSection(sc, p)) (remove ??= new()).Add(p);
            if (remove != null) foreach (var p in remove) Signs.Remove(p);
        }
        if (Containers.Entries.Count > 0)
        {
            List<Point3> remove = null;
            foreach (var p in Containers.Entries.Keys) if (ChunkGameplay.OwnsSection(sc, p)) (remove ??= new()).Add(p);
            if (remove != null) foreach (var p in remove) Containers.Detach(p);
        }
        if (Containers.Unknown.Count > 0)
        {
            List<Point3> remove = null;
            foreach (var p in Containers.Unknown.Keys) if (ChunkGameplay.OwnsSection(sc, p)) (remove ??= new()).Add(p);
            if (remove != null) foreach (var p in remove) Containers.Unknown.Remove(p);
        }
    }
    internal ChunkGameplay CaptureGameplay(ChunkAddress a)
    {
        var veg=Vegetation.CaptureOwned(a);var crops=Farming.CaptureChunk(a);
        var hydration=Farming.CaptureHydration(a);var fire=Fire.CaptureChunk(a);
        var water=Fluids.CaptureChunk(a);var lava=LavaFlow.CaptureChunk(a);
        var gravity=Gravity.CaptureQueued(a);var falling=Gravity.CaptureActive(a);
        var passive=LiveMobs?.CaptureChunk(a)??Array.Empty<LocatedMob>();
        var hostile=LiveHostiles?.CaptureChunk(a)??Array.Empty<LocatedMob>();
        var drops=LiveDrops?.CaptureChunk(a)??Array.Empty<LocatedDrop>();
        var arrows=LiveProjectiles?.CaptureChunk(a)??Array.Empty<LocatedArrow>();
        var boats=LiveBoats?.CaptureChunk(a)??Array.Empty<LocatedBoat>();
        var respawns=LiveMobs?.CapturePending(a)??Array.Empty<MobRespawnState>();
        var signs=Array.Empty<SignState>();
        if(Signs.Count>0)
        {
            List<SignState> found=null;
            foreach(var s in Signs)if(ChunkGameplay.Owns(a,s.Key))(found??=new()).Add(new SignState(s.Key,s.Value));
            if(found!=null)signs=found.ToArray();
        }
        var containers=Array.Empty<BlockEntityState>();
        if(Containers.Entries.Count>0 || Containers.Unknown.Count>0)
        {
            List<BlockEntityState> found=null;
            foreach(var c in Containers.Entries.Values)if(ChunkGameplay.Owns(a,c.Cell))(found??=new()).Add(c.Capture());
            foreach(var c in Containers.Unknown.Values)if(ChunkGameplay.Owns(a,c.Cell)&&GetBlock(c.Cell.X,c.Cell.Y,c.Cell.Z)==c.Block)(found??=new()).Add(c);
            if(found!=null)containers=found.ToArray();
        }
        bool liveEmpty=veg.Leaves.Length==0 && veg.Decay.Length==0 && veg.Saplings.Length==0
            && crops.Length==0 && hydration.Length==0 && fire.Length==0
            && water.Length==0 && lava.Length==0 && gravity.Length==0 && falling.Length==0
            && passive.Length==0 && hostile.Length==0 && drops.Length==0 && arrows.Length==0
            && boats.Length==0 && respawns.Length==0 && signs.Length==0 && containers.Length==0;
        if(_sleeping.TryGetValue(a,out var frozen))
        {
            if(liveEmpty)
            {
                if(frozen.IsEmpty)return ChunkGameplay.Empty;
                if(signs.Length==0 && containers.Length==0 && frozen.Structures.Length==0 && frozen.Signs.Length==0 && frozen.Containers.Length==0)return frozen;
                return frozen with{Structures=Array.Empty<StructureState>(),Signs=signs,Containers=containers};
            }
            if(frozen.IsEmpty)
            {
                return new ChunkGameplay
                {
                    Vegetation=veg,Crops=crops,Hydration=hydration,Fire=fire,Water=water,Lava=lava,
                    Gravity=gravity,Falling=falling,Passive=passive,Hostile=hostile,Drops=drops,
                    Arrows=arrows,Boats=boats,Respawns=respawns,Structures=Array.Empty<StructureState>(),
                    Signs=signs,Containers=containers
                };
            }
            return frozen with
            {
                Passive=frozen.Passive.Concat(passive).ToArray(),Hostile=frozen.Hostile.Concat(hostile).ToArray(),Drops=frozen.Drops.Concat(drops).ToArray(),Arrows=frozen.Arrows.Concat(arrows).ToArray(),Boats=(frozen.Boats??Array.Empty<LocatedBoat>()).Concat(boats).ToArray(),
                Respawns=frozen.Respawns.Concat(respawns).ToArray(),Water=frozen.Water.Concat(water).Distinct().ToArray(),Lava=frozen.Lava.Concat(lava).Distinct().ToArray(),Gravity=frozen.Gravity.Concat(gravity).Distinct().ToArray(),Falling=frozen.Falling.Concat(falling).ToArray(),
                Vegetation=new(frozen.Vegetation.Leaves.Concat(veg.Leaves).Distinct().ToArray(),frozen.Vegetation.Decay.Concat(veg.Decay).DistinctBy(p=>p.Cell).ToArray(),frozen.Vegetation.Saplings.Concat(veg.Saplings).DistinctBy(p=>p.Cell).ToArray()),
                Crops=frozen.Crops.Concat(crops).DistinctBy(p=>p.Cell).ToArray(),Hydration=frozen.Hydration.Concat(hydration).Distinct().ToArray(),Fire=frozen.Fire.Concat(fire).DistinctBy(p=>p.Cell).ToArray(),
                Structures=Array.Empty<StructureState>(),Signs=signs,Containers=containers
            };
        }
        if(liveEmpty)return ChunkGameplay.Empty;
        return new ChunkGameplay
        {
            Vegetation=veg,Crops=crops,Hydration=hydration,Fire=fire,Water=water,Lava=lava,
            Gravity=gravity,Falling=falling,Passive=passive,Hostile=hostile,Drops=drops,
            Arrows=arrows,Boats=boats,Respawns=respawns,Structures=Array.Empty<StructureState>(),
            Signs=signs,Containers=containers
        };
    }
    internal void RestoreGameplay(ChunkAddress a,ChunkGameplay state,bool statics,bool validate=true)
    {
        if(SavedDifficulty==MDSM.Core.Difficulty.Peaceful && state.Hostile.Length>0)state=state with{Hostile=Array.Empty<LocatedMob>()};
        if(validate)ChunkGameplay.Validate(a,state);
        if(statics && !state.IsEmpty)
        {
            foreach(var s in state.Structures)
            {
                var block=GetBlock(s.Cell.X,s.Cell.Y,s.Cell.Z);
                if(!Contains(s.Cell.X,s.Cell.Y,s.Cell.Z)||s.Facing>15||block==BlockType.Air
                    || Blocks.HasPlacementOrientation(block)&&!ValidPlacementOrientation(block,s))
                    throw new System.IO.InvalidDataException("Invalid structure.");
                Structures.Add(s.Cell,s);
                if(block==BlockType.Torch)Torches.Add(s.Cell);
            }
            foreach(var s in state.Signs){if(!ValidSignText(s.Text))throw new System.IO.InvalidDataException("Invalid sign.");Signs.Add(s.Cell,s.Text);}
            Containers.Restore(state.Containers);
        }
        if(IsInfinite && (LiveMobs==null || !IsSimulated(new(a.BlockX,0,a.BlockZ)))){_sleeping[a]=state;return;}
        if(!state.IsEmpty)
        {
            Vegetation.RestoreChunk(a,state.Vegetation,verifyBlocks:validate);Farming.Restore(state.Crops);Farming.RestoreHydration(state.Hydration);Fire.Restore(state.Fire);
            Fluids.RestoreChunk(state.Water);LavaFlow.RestoreChunk(state.Lava);Gravity.RestoreChunk(state.Gravity,state.Falling);
            LiveMobs?.AttachChunk(state.Passive,state.Respawns);LiveHostiles?.AttachChunk(state.Hostile);LiveDrops?.AttachChunk(state.Drops);LiveProjectiles?.AttachChunk(state.Arrows);LiveBoats?.AttachChunk(state.Boats);
        }
        if(TryGetChunkAt(a.BlockX,a.BlockZ,out var caneChunk))CheckCaneChunk(caneChunk);
    }
    internal void ClearDormantHostiles()
    {foreach(var a in _sleeping.Keys.ToArray())if(_sleeping[a].Hostile.Length>0)_sleeping[a]=_sleeping[a] with{Hostile=Array.Empty<LocatedMob>()};}
    // A neighbor's fluid/fire/support update can touch a dormant boundary cell.
    // Its frozen timers must not resurrect vegetation/fire that no longer exists.
    private void ReconcileDormantBlock(Point3 cell,BlockType before,BlockType after)
    {
        var a=ChunkAddress.At(cell.X,cell.Z);if(!_sleeping.TryGetValue(a,out var state))return;
        if(Blocks.Crop(before)&&!Blocks.Crop(after))state=state with{Crops=state.Crops.Where(s=>s.Cell!=cell).ToArray()};
        if(before==BlockType.Fire&&after!=BlockType.Fire)state=state with{Fire=state.Fire.Where(s=>s.Cell!=cell).ToArray()};
        if(WoodContent.IsLeaves(before)||WoodContent.IsLeaves(after)||WoodContent.IsSapling(before)&&before!=after||before==CoastalContent.Sugarcane&&after!=CoastalContent.Sugarcane||before==DesertFloraContent.PricklyPear&&after!=DesertFloraContent.PricklyPear)
            state=state with{Vegetation=new(state.Vegetation.Leaves.Where(p=>p!=cell).ToArray(),state.Vegetation.Decay.Where(t=>t.Cell!=cell).ToArray(),state.Vegetation.Saplings.Where(t=>t.Cell!=cell).ToArray())};
        _sleeping[a]=state;
    }
    private void DetachGameplay(ChunkAddress a,bool statics)
    {
        Vegetation.DetachChunk(a);Farming.DetachChunk(a);Fire.DetachChunk(a);Fluids.DetachChunk(a);LavaFlow.DetachChunk(a);Gravity.DetachChunk(a);
        LiveMobs?.DetachChunk(a);LiveHostiles?.DetachChunk(a);LiveDrops?.DetachChunk(a);LiveProjectiles?.DetachChunk(a);LiveBoats?.DetachChunk(a);LiveTnt?.DetachChunk(a);
        if(statics)
        {
            Electricity.Detach(a);
            if(Structures.Count>0)foreach(var p in Structures.Keys.Where(p=>ChunkGameplay.Owns(a,p)).ToArray()){Torches.Remove(p);Structures.Detach(p);}
            if(Signs.Count>0)foreach(var p in Signs.Keys.Where(p=>ChunkGameplay.Owns(a,p)).ToArray())Signs.Remove(p);
            if(Containers.Entries.Count>0)foreach(var p in Containers.Entries.Keys.Where(p=>ChunkGameplay.Owns(a,p)).ToArray())Containers.Detach(p);
            if(Containers.Unknown.Count>0)foreach(var p in Containers.Unknown.Keys.Where(p=>ChunkGameplay.Owns(a,p)).ToArray())Containers.Unknown.Remove(p);
            _sleeping.Remove(a);
        }
    }
    internal FireAttachment DormantFireAttachment(Point3 cell)
    {if(_sleeping!=null&&_sleeping.TryGetValue(ChunkAddress.At(cell.X,cell.Z),out var state))foreach(var flame in state.Fire)if(flame.Cell==cell)return flame.Attachment;return FireAttachment.Automatic;}
    private byte[] PrepareRetirement(StreamingChunks.Resident resident)
    {var state=CaptureGameplay(resident.Address);DetachGameplay(resident.Address,true);return ChunkGameplay.Encode(state);}
    private ChunkGameplay PrepareRetirementState(StreamingChunks.Resident resident)
    {var state=CaptureGameplay(resident.Address);DetachGameplay(resident.Address,true);return state;}
    internal void RefreshSimulationWindow()
    {
        if(!IsInfinite || LiveMobs==null || ChunkLifecycle==null)return;
        // Publication/retirement replaces the resident array; walking across a
        // chunk boundary changes Center. Time-slice wake/sleep transitions so a
        // border crossing never spikes the main thread past a 165Hz frame budget.
        if(_simulationResidentVersion==ResidentVersion&&_simulationCentersRevision==ChunkLifecycle.CentersRevision)return;
        Fluids.WakeDeferredSections();
        LavaFlow.WakeDeferredSections();
        long start=System.Diagnostics.Stopwatch.GetTimestamp();
        int changed=0;
        bool remaining=false;
        Electricity.Invalidate();
        foreach(var chunk in Chunks)
        {
            var a=new ChunkAddress(chunk.X,chunk.Z);
            if(ChunkLifecycle.TryGet(a,out var resident) && (resident.FrozenState!=null || resident.FrozenMetadata!=null))continue;
            bool active=IsSimulated(new(chunk.OriginX,0,chunk.OriginZ));
            bool isSleeping=_sleeping.ContainsKey(a);
            if(active==!isSleeping)continue;
            if(changed>=2 || (changed>0 && System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds>=0.45))
            {remaining=true;break;}
            if(active && isSleeping)
            {
                var frozen = _sleeping[a];
                _sleeping.Remove(a);
                RestoreGameplay(a,frozen,false,validate:false);
                Fluids.EnqueueInitialize(chunk);LavaFlow.EnqueueInitialize(chunk);
            }
            else
            {
                var snapshot=CaptureGameplay(a);
                DetachGameplay(a,false);
                _sleeping[a]=snapshot;
            }
            changed++;
        }
        if(!remaining)
        {_simulationResidentVersion=ResidentVersion;_simulationCentersRevision=ChunkLifecycle.CentersRevision;}
    }
}
