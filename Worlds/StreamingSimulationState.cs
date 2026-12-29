using System;
using System.Linq;
using System.Collections.Generic;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds
{
    public sealed partial class VegetationSimulation
    {
        internal ChunkVegetation CaptureOwned(ChunkAddress a)
        {
            Point3[] leaves=Array.Empty<Point3>();
            if(_naturalByChunk.TryGetValue(a,out var bucket) && bucket.Count>0)
            {
                if(bucket.Compact!=null)leaves=bucket.Compact;
                else{leaves=new Point3[bucket.Set.Count];bucket.Set.CopyTo(leaves);}
            }
            return new(leaves,Timers(_decay,a),Timers(_saplings,a));
        }
        private CellTimer[] Timers(Dictionary<Point3,double> entries,ChunkAddress a)
        {
            if(entries.Count==0)return Array.Empty<CellTimer>();
            List<CellTimer> found=null;
            foreach(var pair in entries)
                if(ChunkGameplay.Owns(a,pair.Key))(found??=new()).Add(new CellTimer(pair.Key,Math.Max(0,pair.Value-_time)));
            return found==null?Array.Empty<CellTimer>():found.ToArray();
        }
        internal void RestoreChunk(ChunkAddress a,ChunkVegetation state,bool verifyBlocks=true)
        {
            if(state.Leaves.Length>0)
            {
                if(!_naturalByChunk.ContainsKey(a))
                {
                    if(!verifyBlocks)
                    {
                        _naturalByChunk[a]=new ChunkLeaves{Compact=state.Leaves};
                        _naturalCount+=state.Leaves.Length;
                    }
                    else
                    {
                        bool allValid=true;
                        for(int i=0;i<state.Leaves.Length;i++)
                        {
                            var p=state.Leaves[i];
                            if(!CherryContent.IsAnyLeaves(world.GetBlock(p.X,p.Y,p.Z))){allValid=false;break;}
                        }
                        if(allValid)
                        {
                            _naturalByChunk[a]=new ChunkLeaves{Compact=state.Leaves};
                            _naturalCount+=state.Leaves.Length;
                        }
                        else
                        {
                            for(int i=0;i<state.Leaves.Length;i++)
                            {
                                var p=state.Leaves[i];
                                if(CherryContent.IsAnyLeaves(world.GetBlock(p.X,p.Y,p.Z)))MarkNatural(p);
                            }
                        }
                    }
                }
                else
                {
                    for(int i=0;i<state.Leaves.Length;i++)
                    {
                        var p=state.Leaves[i];
                        if(!verifyBlocks || CherryContent.IsAnyLeaves(world.GetBlock(p.X,p.Y,p.Z)))MarkNatural(p);
                    }
                }
            }
            foreach(var t in state.Decay){if(!double.IsFinite(t.Remaining)||t.Remaining<0||t.Remaining>MaximumDecay)throw new System.IO.InvalidDataException("Invalid decay timer.");Schedule(_decay,_leafQueue,t.Cell,t.Remaining);}
            foreach(var t in state.Saplings){if(!double.IsFinite(t.Remaining)||t.Remaining<0||t.Remaining>MaximumGrowth)throw new System.IO.InvalidDataException("Invalid growth timer.");Schedule(_saplings,_growthQueue,t.Cell,t.Remaining);}
        }
        internal void DetachChunk(ChunkAddress a)
        {
            if(_naturalByChunk.Remove(a,out var bucket))_naturalCount-=bucket.Count;
            if(_decay.Count>0)
            {
                _detachScratch.Clear();
                foreach(var p in _decay.Keys)if(ChunkGameplay.Owns(a,p))_detachScratch.Add(p);
                if(_detachScratch.Count>0)
                {
                    foreach(var p in _detachScratch)_decay.Remove(p);
                    _leafQueue.Clear();foreach(var p in _decay)_leafQueue.Enqueue(p.Key,p.Value);
                }
            }
            if(_saplings.Count>0)
            {
                _detachScratch.Clear();
                foreach(var p in _saplings.Keys)if(ChunkGameplay.Owns(a,p))_detachScratch.Add(p);
                if(_detachScratch.Count>0)
                {
                    foreach(var p in _detachScratch)_saplings.Remove(p);
                    _growthQueue.Clear();foreach(var p in _saplings)_growthQueue.Enqueue(p.Key,p.Value);
                }
            }
        }
    }
    public sealed partial class FluidSimulation
    {
        internal Point3[] CaptureChunk(ChunkAddress a)
        {
            if(_queue.Count==0)return Array.Empty<Point3>();
            List<(Point3 Element,(double Due,long Order) Priority)> found=null;
            foreach(var item in _queue.UnorderedItems)
                if(ChunkGameplay.Owns(a,item.Element))(found??=new()).Add(item);
            if(found==null)return Array.Empty<Point3>();
            found.Sort((x,y)=>x.Priority.CompareTo(y.Priority));
            var result=new Point3[found.Count];
            for(int i=0;i<found.Count;i++)result[i]=found[i].Element;
            return result;
        }
        internal void RestoreChunk(Point3[] cells){foreach(var p in cells)Enqueue(p);}
        internal void DetachChunk(ChunkAddress a)
        {
            _pendingInitSet.Remove(a);
            if (_queued.Count>0 && _queued.RemoveWhere(p=>ChunkGameplay.Owns(a,p))>0
                && _queue.Count>Math.Max(256,_queued.Count*4))
            {
                var keep=new List<(Point3, (double Due,long Order))>(_queued.Count);
                foreach(var item in _queue.UnorderedItems)
                    if(_queued.Contains(item.Element))keep.Add(item);
                _queue.Clear();
                for(int i=0;i<keep.Count;i++)_queue.Enqueue(keep[i].Item1,keep[i].Item2);
            }
        }
        private bool SectionHasFluid(MDSM.ContentModel.PaletteSection section)
            =>_lava
                ? section.ContainsTypeRange((int)BlockType.LavaSource,(int)BlockType.LavaFalling) || section.ContainsTypeRange((int)BlockType.LavaFalling1,(int)BlockType.LavaFalling7)
                : section.ContainsTypeRange((int)BlockType.WaterSource,(int)BlockType.WaterFalling) || section.ContainsTypeRange((int)BlockType.WaterFalling1,(int)BlockType.WaterFalling7);
        private static bool CanDisplaceBlock(BlockType block)
            =>block==BlockType.Air || (!Blocks.IsSolid(block) && !Water.IsWater(block) && !Lava.IsLava(block)
                && !WoodContent.IsSign(block) && !WoodContent.IsDoor(block) && !WoodContent.IsFenceGate(block)
                && block!=GlassConstruction.Door && block!=GlassConstruction.Trapdoor
                && !WoodenTrapdoors.Is(block) && block!=CoastalContent.Sugarcane);
        internal void InitializeChunk(Chunk chunk)
        {
            bool wet = (_lava ? chunk.LavaCount : chunk.WaterCount) != 0;
            if (wet && _world.IsSimulated(new(chunk.OriginX,0,chunk.OriginZ)))
            {
                for (int s=0; s<8; s++)
                {
                    var section=chunk.Storage.Section(s);
                    if (!SectionHasFluid(section)) continue;
                    var prevSection=s>0?chunk.Storage.Section(s-1):null;
                    var nextSection=s<7?chunk.Storage.Section(s+1):null;
                    int yBase=s*16;
                    bool uniformSource=section.BitsPerCell==0 && section.TypeAt(0)==Source;
                    for (int ly=0; ly<16; ly++)
                    {
                        int y=yBase+ly;
                        for (int z=0; z<Chunk.Size; z++)
                        for (int x=0; x<Chunk.Size; x++)
                        {
                            if (uniformSource && x>0 && x<15 && z>0 && z<15 && ly>0 && ly<15) continue;
                            int local=(ly*16+z)*16+x;
                            BlockType b=uniformSource ? Source : section.TypeAt(local);
                            if (!IsFluid(b)) continue;
                            if (x>0 && x<15 && z>0 && z<15 && y>0 && y<World.Height-1)
                            {
                                BlockType below=ly>0?section.TypeAt(local-256):prevSection.TypeAt((15*16+z)*16+x);
                                BlockType nxm=section.TypeAt(local-1),nxp=section.TypeAt(local+1),nzm=section.TypeAt(local-16),nzp=section.TypeAt(local+16);
                                BlockType above=ly<15?section.TypeAt(local+256):nextSection.TypeAt(z*16+x);
                                if (!IsSource(b)
                                    || CanDisplaceBlock(below)
                                    || CanDisplaceBlock(nxm)
                                    || CanDisplaceBlock(nxp)
                                    || CanDisplaceBlock(nzm)
                                    || CanDisplaceBlock(nzp)
                                    || (_lava && (Water.IsWater(above) || Water.IsWater(below) || Water.IsWater(nxm) || Water.IsWater(nxp) || Water.IsWater(nzm) || Water.IsWater(nzp))))
                                    Enqueue(new(chunk.OriginX+x,y,chunk.OriginZ+z));
                            }
                            else
                            {
                                Wake(new(chunk.OriginX+x,y,chunk.OriginZ+z),b);
                            }
                        }
                    }
                }
            }
            if (!_world.IsInfinite) return;
            // A newly published dry chunk can expose the face of an old wet
            // chunk. Inspect only that face, even when the new chunk is dry.
            foreach (Point3 direction in Horizontal)
            {
                long x=chunk.OriginX+direction.X*Chunk.Size, z=chunk.OriginZ+direction.Z*Chunk.Size;
                if (!_world.IsSimulated(new(x,0,z)) || !_world.TryGetChunkAt(x,z,out var neighbor) || (_lava ? neighbor.LavaCount : neighbor.WaterCount)==0) continue;
                for (int s=0; s<8; s++)
                {
                    var section=neighbor.Storage.Section(s);
                    if (!SectionHasFluid(section)) continue;
                    int yBase=s*16;
                    for (int ly=0; ly<16; ly++)
                    {
                        int y=yBase+ly;
                        for (int along=0; along<Chunk.Size; along++)
                        {
                            int nx=direction.X==0 ? along : direction.X>0 ? 0 : Chunk.Size-1;
                            int nz=direction.Z==0 ? along : direction.Z>0 ? 0 : Chunk.Size-1;
                            BlockType b=section.TypeAt((ly*16+nz)*16+nx);
                            if (IsFluid(b)) Wake(new(x+nx,y,z+nz),b);
                        }
                    }
                }
            }
        }
        internal void EnqueueInitializeSection(CubicSection section)
        {
            if (section == null || !_world.IsInfinite) return;
            var coord = section.Coord;
            bool wet = (_lava ? section.LavaCount : section.WaterCount) > 0;
            bool simulated = _world.IsSimulated(new(section.OriginX, section.OriginY, section.OriginZ));
            if (wet && !simulated)
            {
                _deferredSections.Add(coord);
                return;
            }
            if (!wet)
            {
                // Still enqueue if an adjacent section is wet so its boundary wall springs wake.
                bool neighborWet = false;
                foreach (Point3 dir in Neighbors)
                {
                    var nc = new SectionCoord(coord.X + dir.X, coord.Y + dir.Y, coord.Z + dir.Z);
                    if (_world.TryGetCubicSection(nc, out var ns) && (_lava ? ns.LavaCount : ns.WaterCount) > 0)
                    { neighborWet = true; break; }
                }
                if (!neighborWet) return;
            }
            if (_pendingInitSectionSet.Add(coord))
                _pendingInitSections.Enqueue(coord);
        }

        internal void WakeDeferredSections()
        {
            if (_deferredSections.Count == 0) return;
            List<SectionCoord> promote = null;
            List<SectionCoord> drop = null;
            foreach (var coord in _deferredSections)
            {
                if (!_world.TryGetCubicSection(coord, out var sec) || (_lava ? sec.LavaCount : sec.WaterCount) == 0)
                { (drop ??= new()).Add(coord); continue; }
                if (_world.IsSimulated(new(sec.OriginX, sec.OriginY, sec.OriginZ)))
                    (promote ??= new()).Add(coord);
            }
            if (drop != null) foreach (var c in drop) _deferredSections.Remove(c);
            if (promote != null)
            {
                foreach (var c in promote)
                {
                    _deferredSections.Remove(c);
                    if (_pendingInitSectionSet.Add(c))
                        _pendingInitSections.Enqueue(c);
                }
            }
        }

        internal void DetachSection(SectionCoord coord)
        {
            _pendingInitSectionSet.Remove(coord);
            _deferredSections.Remove(coord);
            if (_queued.Count > 0 && _queued.RemoveWhere(p => ChunkGameplay.OwnsSection(coord, p)) > 0
                && _queue.Count > Math.Max(256, _queued.Count * 4))
            {
                var keep = new List<(Point3, (double Due, long Order))>(_queued.Count);
                foreach (var item in _queue.UnorderedItems)
                    if (_queued.Contains(item.Element)) keep.Add(item);
                _queue.Clear();
                for (int i = 0; i < keep.Count; i++) _queue.Enqueue(keep[i].Item1, keep[i].Item2);
            }
        }

        internal void InitializeSection(CubicSection section)
        {
            if (section == null || !_world.IsInfinite) return;
            var storage = section.Storage;
            bool wet = (_lava ? section.LavaCount : section.WaterCount) > 0;
            bool simulated = _world.IsSimulated(new(section.OriginX, section.OriginY, section.OriginZ));
            if (wet && !simulated)
            {
                _deferredSections.Add(section.Coord);
            }
            else if (wet && SectionHasFluid(storage))
            {
                bool uniformSource = storage.BitsPerCell == 0 && storage.TypeAt(0) == Source;
                for (int ly = 0; ly < 16; ly++)
                {
                    int wy = section.OriginY + ly;
                    for (int lz = 0; lz < 16; lz++)
                    for (int lx = 0; lx < 16; lx++)
                    {
                        if (uniformSource && lx > 0 && lx < 15 && lz > 0 && lz < 15 && ly > 0 && ly < 15) continue;
                        int idx = SectionCoord.LocalIndex(lx, ly, lz);
                        BlockType b = uniformSource ? Source : storage.TypeAt(idx);
                        if (!IsFluid(b)) continue;
                        Wake(new(section.OriginX + lx, wy, section.OriginZ + lz), b);
                    }
                }
            }

            // Wake fluid cells on the shared boundary faces of adjacent resident simulated sections.
            foreach (Point3 dir in Neighbors)
            {
                var nc = new SectionCoord(section.Coord.X + dir.X, section.Coord.Y + dir.Y, section.Coord.Z + dir.Z);
                if (!_world.TryGetCubicSection(nc, out var neighbor)) continue;
                if ((_lava ? neighbor.LavaCount : neighbor.WaterCount) == 0) continue;
                if (!_world.IsSimulated(new(neighbor.OriginX, neighbor.OriginY, neighbor.OriginZ))) continue;
                var nStorage = neighbor.Storage;
                if (!SectionHasFluid(nStorage)) continue;
                int x0 = dir.X > 0 ? 0 : dir.X < 0 ? 15 : 0;
                int x1 = dir.X > 0 ? 0 : dir.X < 0 ? 15 : 15;
                int y0 = dir.Y > 0 ? 0 : dir.Y < 0 ? 15 : 0;
                int y1 = dir.Y > 0 ? 0 : dir.Y < 0 ? 15 : 15;
                int z0 = dir.Z > 0 ? 0 : dir.Z < 0 ? 15 : 0;
                int z1 = dir.Z > 0 ? 0 : dir.Z < 0 ? 15 : 15;
                for (int ly = y0; ly <= y1; ly++)
                for (int lz = z0; lz <= z1; lz++)
                for (int lx = x0; lx <= x1; lx++)
                {
                    BlockType b = nStorage.TypeAt(SectionCoord.LocalIndex(lx, ly, lz));
                    if (IsFluid(b)) Wake(new(neighbor.OriginX + lx, neighbor.OriginY + ly, neighbor.OriginZ + lz), b);
                }
            }
        }

        private void Wake(Point3 cell,BlockType block)
        {
            if (!IsFluid(block)) return;
            if (!IsSource(block) || CanDisplace(cell+Down) || (_lava && Water.IsWater(At(cell+Down)))) { Enqueue(cell); return; }
            foreach (Point3 direction in Horizontal)
            {
                Point3 n=cell+direction;
                if (CanDisplace(n) || (_lava && Water.IsWater(At(n)))) { Enqueue(cell); return; }
            }
            if (_lava && Water.IsWater(At(cell+Up))) Enqueue(cell);
        }
    }
    public sealed partial class FarmingSimulation
    {
        internal CropState[] CaptureChunk(ChunkAddress a)
        {
            if(_crops.Count==0)return Array.Empty<CropState>();
            List<CropState> found=null;
            foreach(var p in _crops)
                if(ChunkGameplay.Owns(a,p.Key))(found??=new()).Add(new CropState(p.Key,RemainingAt(p.Value,_time),p.Value.Interval));
            return found==null?Array.Empty<CropState>():found.ToArray();
        }
        internal Point3[] CaptureHydration(ChunkAddress a)
        {
            if(_hydration.Count==0)return Array.Empty<Point3>();
            List<Point3> found=null;
            foreach(var p in _hydration)
                if(ChunkGameplay.Owns(a,p)&&Blocks.Soil(world.GetBlock(p.X,p.Y,p.Z)))(found??=new()).Add(p);
            return found==null?Array.Empty<Point3>():found.ToArray();
        }
        internal void DetachChunk(ChunkAddress a)
        {
            if(_crops.Count>0)
            {
                bool removed=false;
                foreach(var p in _crops.Keys.Where(p=>ChunkGameplay.Owns(a,p)).ToArray()){_crops.Remove(p);removed=true;}
                if(removed)
                {
                    _growth.Clear();foreach(var p in _crops)
                        if(p.Value.Wet && !Blocks.MatureCrop(world.GetBlock(p.Key.X,p.Key.Y,p.Key.Z)))_growth.Enqueue((p.Key,p.Value.Version),p.Value.Due);
                }
            }
            if(_hydration.Count>0 && _queued.RemoveWhere(p=>ChunkGameplay.Owns(a,p))>0)
            {
                var keep=_hydration.Where(p=>_queued.Contains(p)).ToArray();
                _hydration.Clear();_queued.Clear();foreach(var p in keep)Queue(p);
            }
        }
    }
    public sealed partial class FireSimulation
    {
        internal FireState[] CaptureChunk(ChunkAddress a)
        {
            if(_flames.Count==0)return Array.Empty<FireState>();
            List<FireState> found=null;
            foreach(var p in _flames)
                if(ChunkGameplay.Owns(a,p.Key))(found??=new()).Add(new FireState(p.Key,Math.Max(0,p.Value.Expires-_time),Math.Max(0,p.Value.Due-_time),Attachment(p.Key)));
            return found==null?Array.Empty<FireState>():found.ToArray();
        }
        internal void InitializeSection(CubicSection section)
        {
            if(section==null||section.Coord.Y>=0)return;
            var storage=section.Storage;
            bool anyFlammable=false;
            var palette=storage.StatePalette;
            for(int i=0;i<palette.Count;i++)
            {
                if(Flammable(MDSM.ContentModel.BlockStates.Get(palette[i]).Type)){anyFlammable=true;break;}
            }
            if(!anyFlammable)return;
            for(int ly=0;ly<16;ly++)
            for(int lz=0;lz<16;lz++)
            for(int lx=0;lx<16;lx++)
            {
                BlockType b=storage.TypeAt(SectionCoord.LocalIndex(lx,ly,lz));
                if(Flammable(b))EnqueueHeatFlammable(new(section.OriginX+lx,section.OriginY+ly,section.OriginZ+lz));
            }
        }
        internal FireState[] CaptureSection(SectionCoord coord)
        {
            if(_flames.Count==0)return Array.Empty<FireState>();
            List<FireState> found=null;
            foreach(var p in _flames)
                if(ChunkGameplay.OwnsSection(coord,p.Key))(found??=new()).Add(new FireState(p.Key,Math.Max(0,p.Value.Expires-_time),Math.Max(0,p.Value.Due-_time),Attachment(p.Key)));
            return found==null?Array.Empty<FireState>():found.ToArray();
        }
        internal void DetachSection(SectionCoord coord)
        {
            if(_flames.Count>0)
            {
                bool removed=false;
                foreach(var p in _flames.Keys.Where(p=>ChunkGameplay.OwnsSection(coord,p)).ToArray()){_flames.Remove(p);removed=true;}
                if(removed){_ticks.Clear();foreach(var p in _flames)_ticks.Enqueue((p.Key,p.Value.Version),p.Value.Due);}
            }
            if(_lava.Count>0 && _lavaQueued.RemoveWhere(p=>ChunkGameplay.OwnsSection(coord,p))>0)
            {
                var keep=_lava.Where(p=>_lavaQueued.Contains(p)).ToArray();
                _lava.Clear();_lavaQueued.Clear();foreach(var p in keep){_lava.Enqueue(p);_lavaQueued.Add(p);}
            }
            if(_heatFlammables.Count>0 && _heatQueued.RemoveWhere(p=>ChunkGameplay.OwnsSection(coord,p))>0)
            {
                var keep=new List<(Point3 Cell,double Due)>(_heatQueued.Count);
                foreach(var item in _heatFlammables.UnorderedItems)
                    if(_heatQueued.Contains(item.Element))keep.Add((item.Element,item.Priority));
                _heatFlammables.Clear();
                for(int i=0;i<keep.Count;i++)_heatFlammables.Enqueue(keep[i].Cell,keep[i].Due);
            }
        }
        internal void DetachChunk(ChunkAddress a)
        {
            if(_flames.Count>0)
            {
                bool removed=false;
                foreach(var p in _flames.Keys.Where(p=>ChunkGameplay.Owns(a,p)).ToArray()){_flames.Remove(p);removed=true;}
                if(removed){_ticks.Clear();foreach(var p in _flames)_ticks.Enqueue((p.Key,p.Value.Version),p.Value.Due);}
            }
            if(_lava.Count>0 && _lavaQueued.RemoveWhere(p=>ChunkGameplay.Owns(a,p))>0)
            {
                var keep=_lava.Where(p=>_lavaQueued.Contains(p)).ToArray();
                _lava.Clear();_lavaQueued.Clear();foreach(var p in keep){_lava.Enqueue(p);_lavaQueued.Add(p);}
            }
            if(_heatFlammables.Count>0 && _heatQueued.RemoveWhere(p=>ChunkGameplay.Owns(a,p))>0)
            {
                var keep=new List<(Point3 Cell,double Due)>(_heatQueued.Count);
                foreach(var item in _heatFlammables.UnorderedItems)
                    if(_heatQueued.Contains(item.Element))keep.Add((item.Element,item.Priority));
                _heatFlammables.Clear();
                for(int i=0;i<keep.Count;i++)_heatFlammables.Enqueue(keep[i].Cell,keep[i].Due);
            }
        }
    }
    public sealed partial class FallingBlockSimulation
    {
        internal FallingBlockState[] CaptureActive(ChunkAddress a)
        {
            if(_active.Count==0)return Array.Empty<FallingBlockState>();
            List<FallingBlockState> found=null;
            for(int i=0;i<_active.Count;i++)
            {
                var p=_active[i];
                if(ChunkAddress.At(p.X,p.Z)==a)(found??=new()).Add(p.Capture());
            }
            return found==null?Array.Empty<FallingBlockState>():found.ToArray();
        }
        internal Point3[] CaptureQueued(ChunkAddress a)
        {
            if(_columns.Count==0)return Array.Empty<Point3>();
            List<Point3> found=null;
            foreach(var p in _columns)
                if(ChunkGameplay.Owns(a,p))(found??=new()).Add(p);
            return found==null?Array.Empty<Point3>():found.ToArray();
        }
        internal void RestoreChunk(Point3[] columns,FallingBlockState[] falling)
        {foreach(var p in columns)Enqueue(p);foreach(var s in falling){if(!Blocks.Falls(s.Block)||!double.IsFinite(s.Y)||s.Y<DimensionConfig.Overworld.Bounds.MinY||s.Y>127||!double.IsFinite(s.DownwardSpeed)||s.DownwardSpeed<0||s.DownwardSpeed>TerminalSpeed)throw new System.IO.InvalidDataException("Invalid falling block.");Add(s);}}
        internal void DetachChunk(ChunkAddress a)
        {
            if(_columns.Count>0 && _queued.RemoveWhere(p=>ChunkGameplay.Owns(a,p))>0)
            {
                var columns=_columns.Where(p=>_queued.Contains(p)).ToArray();
                _columns.Clear();_queued.Clear();foreach(var p in columns)Enqueue(p);
            }
            if(_active.Count>0 && _active.RemoveAll(p=>ChunkAddress.At(p.X,p.Z)==a)>0)
            {
                _fallingColumns.Clear();
                for(int i=0;i<_active.Count;i++){var p=_active[i];p.Index=i;var key=new Point3(p.X,0,p.Z);if(!_fallingColumns.TryGetValue(key,out var list))_fallingColumns[key]=list=new();list.Add(p);}
                foreach(var list in _fallingColumns.Values)list.Sort((p,q)=>p.Y.CompareTo(q.Y));
            }
        }
    }
}
