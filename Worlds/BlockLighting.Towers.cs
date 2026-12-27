using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MDSM.ContentModel;
using MDSM.Worlds.Streaming;
namespace MDSM.Worlds;

public sealed partial class BlockLighting
{
    // The tower uses the ordinary six-neighbor block-light paths and opaque
    // barriers. Intermediate strength counts remaining range; quantizing it
    // across 14 levels gives one level of falloff per radius/14 open cells.
    private readonly HashSet<Point3> _towerSources=new();
    private Dictionary<ChunkAddress,byte[]> _towerPages=new();
    private byte[] _towerSnapshot;
    private int _towerRevision,_towerRadius=-1,_towerSourcesVersion;
    private bool _towerDirty;
    private CancellationTokenSource _towerCancel;
    private Task<TowerResult> _towerJob;
    private sealed record TowerResult(int Revision,Dictionary<ChunkAddress,byte[]> Pages,HashSet<ChunkAddress> Changed);
    private sealed record TowerChunk(ChunkAddress Address,PaletteChunk Storage,HashSet<int> OpenRim);
    public bool TowerReady=>!_towerDirty&&_towerJob==null;
    internal int TowerLitChunks=>_towerPages.Count;
    internal int TowerSourcesVersion=>_towerSourcesVersion;
    internal int TowerSourceCount=>_towerSources.Count;
    internal void CopyTowerSources(List<Point3> output)
    {
        output.Clear();
        foreach(var lamp in _towerSources) output.Add(lamp);
    }
    internal void SyncRemoteTowers(ReadOnlySpan<Point3> activeLamps)
    {
        bool changed = false;
        if (_towerSources.Count > 0)
        {
            var toRemove = new List<Point3>();
            foreach (var existing in _towerSources)
            {
                bool found = false;
                for (int i = 0; i < activeLamps.Length; i++)
                    if (activeLamps[i] == existing) { found = true; break; }
                if (!found) toRemove.Add(existing);
            }
            for (int i = 0; i < toRemove.Count; i++)
            {
                _towerSources.Remove(toRemove[i]);
                Invalidate(toRemove[i]);
                changed = true;
            }
        }
        for (int i = 0; i < activeLamps.Length; i++)
        {
            if (_towerSources.Add(activeLamps[i]))
            {
                Invalidate(activeLamps[i]);
                changed = true;
            }
        }
        if (changed) { _towerSourcesVersion++; DirtyTowers(clear: true); }
    }
    internal void SetTower(Point3 lamp,bool active)
    {
        if(active?_towerSources.Add(lamp):_towerSources.Remove(lamp)){
            _towerSourcesVersion++;Invalidate(lamp);DirtyTowers(clear:true);
        }
    }
    internal void TowerTerrainChanged()=>DirtyTowers(clear:false);
    internal void TowerTerrainChanged(Point3 cell,int margin=0)
    {
        if(_towerSources.Count==0)return;
        int range=(_towerRadius>0?_towerRadius:Math.Clamp(IndustrialBalance.TowerRadius,16,224))+24+margin;
        foreach(var s in _towerSources)
            if(Math.Abs(cell.X-s.X)<=range&&Math.Abs(cell.Z-s.Z)<=range){DirtyTowers(clear:false);return;}
    }
    internal void DisposeTowers()
    {
        var cancel=_towerCancel;_towerCancel=null;_towerJob=null;
        if(cancel!=null){try{cancel.Cancel();}catch{}cancel.Dispose();}
    }
    private void DirtyTowers(bool clear)
    {
        if(_towerSources.Count==0&&_towerPages.Count==0&&_towerJob==null)return;
        _towerRevision++;_towerDirty=true;_towerCancel?.Cancel();
        if(clear&&_towerPages.Count>0){InvalidateTowerPages(_towerPages.Keys);_towerPages=new();}
    }
    internal void UpdateTowers()
    {
        int radius=Math.Clamp(IndustrialBalance.TowerRadius,16,224);
        if(radius!=_towerRadius){_towerRadius=radius;DirtyTowers(clear:true);}
        if(_towerJob?.IsCompleted==true){
            var job=_towerJob;_towerJob=null;_towerCancel.Dispose();_towerCancel=null;
            try{var result=job.GetAwaiter().GetResult();if(result.Revision==_towerRevision){_towerPages=result.Pages;InvalidateTowerPages(result.Changed);}}
            catch(OperationCanceledException){}
        }
        if(_towerJob!=null||!_towerDirty)return;
        _towerDirty=false;
        if(_towerSources.Count==0){if(_towerPages.Count>0)InvalidateTowerPages(_towerPages.Keys);_towerPages=new();return;}
        var sources=_towerSources.ToArray();var chunks=new List<TowerChunk>();
        foreach(var chunk in _world.Chunks){
            bool near=false;foreach(var s in sources)if(Math.Abs(chunk.OriginX+8-s.X)<=radius+24&&Math.Abs(chunk.OriginZ+8-s.Z)<=radius+24){near=true;break;}
            if(!near)continue;
            chunks.Add(new(new(chunk.X,chunk.Z),chunk.Storage.CloneReadOnly(),_world.Industry.RimIndices(chunk)));
        }
        int revision=_towerRevision;var previous=_towerPages;_towerCancel=new();var token=_towerCancel.Token;
        _towerJob=Task.Run(()=>BuildTowerField(chunks,sources,radius,revision,previous,token),token);
    }
    internal void FlushTowers()
    {
        for(int i=0;i<8;i++){
            UpdateTowers();if(_towerJob==null)return;
            try{_towerJob.GetAwaiter().GetResult();}catch(OperationCanceledException){}
        }
        UpdateTowers();
    }
    private void InvalidateTowerPages(IEnumerable<ChunkAddress> changed)
    {
        var affected=new HashSet<ChunkAddress>();
        foreach(var a in changed)for(int z=-1;z<=1;z++)for(int x=-1;x<=1;x++)affected.Add(new(a.X+x,a.Z+z));
        foreach(var a in affected)
        {
            if(_pages.TryGetValue(a,out var page))page.Value.Dirty=true;
            if(_world.TryGetChunkAt(a.BlockX,a.BlockZ,out var c)){c.MarkDirty();c.MarkWaterDirty();}
            if(_world.IsInfinite)
            {
                for(int sy=0;sy<World.Height/16;sy++)
                {
                    var sc=new SectionCoord(a.X,sy,a.Z);
                    lock(_secGate){if(_sectionPages.TryGetValue(sc,out var sNode))sNode.Value.Dirty=true;}
                    _world.MarkSectionDirty(sc);
                }
            }
        }
        _warming=false;
    }
    private static TowerResult BuildTowerField(List<TowerChunk> chunks,Point3[] sources,int radius,int revision,Dictionary<ChunkAddress,byte[]> previous,CancellationToken token)
    {
        if(chunks.Count==0)return new(revision,new(),new(previous.Keys));
        // Address chunks independently: resident islands can be arbitrarily far
        // apart. Never allocate a rectangular array spanning world coordinates.
        var indices=new Dictionary<ChunkAddress,int>();var fields=new byte[chunks.Count][];
        var neighbors=new int[chunks.Count,4];var offsets=new[]{new ChunkAddress(-1,0),new(1,0),new(0,-1),new(0,1)};
        for(int k=0;k<chunks.Count;k++)indices.Add(chunks[k].Address,k);
        try{
            for(int k=0;k<chunks.Count;k++){
                token.ThrowIfCancellationRequested();var c=chunks[k];var data=fields[k]=ArrayPool<byte>.Shared.Rent(Chunk.BlockCount);
                for(int j=0;j<4;j++)neighbors[k,j]=indices.GetValueOrDefault(new(c.Address.X+offsets[j].X,c.Address.Z+offsets[j].Z),-1);
                for(int i=0;i<Chunk.BlockCount;i++)data[i]=Transmission(c.Storage.TypeAt(i))<16||c.OpenRim?.Contains(i)==true?(byte)0:(byte)255;
            }
            var queue=new Queue<int>(16384);byte strength=(byte)radius;
            var levels=new byte[256];
            for(int remaining=1;remaining<=radius;remaining++)levels[remaining]=(byte)((remaining*Maximum+radius-1)/radius);
            foreach(var source in sources){
                if(source.Y<0||source.Y>=World.Height||!indices.TryGetValue(ChunkAddress.At(source.X,source.Z),out int k))continue;
                int local=(source.Y*16+Coordinates.Mod(source.Z,16))*16+Coordinates.Mod(source.X,16);
                if(fields[k][local]==strength)continue;fields[k][local]=strength;queue.Enqueue(k*Chunk.BlockCount+local);
            }
            int visited=0;
            while(queue.TryDequeue(out int index)){
                if((++visited&4095)==0)token.ThrowIfCancellationRequested();int k=index/Chunk.BlockCount,i=index%Chunk.BlockCount;
                int next=fields[k][i]-1;if(next<=0)continue;int x=i%16,z=i/16%16,y=i/256;
                Visit(x>0?k:neighbors[k,0],x>0?i-1:i+15);Visit(x<15?k:neighbors[k,1],x<15?i+1:i-15);
                Visit(z>0?k:neighbors[k,2],z>0?i-16:i+240);Visit(z<15?k:neighbors[k,3],z<15?i+16:i-240);
                if(y>0)Visit(k,i-256);if(y+1<World.Height)Visit(k,i+256);
                void Visit(int chunk,int cell){if(chunk<0||fields[chunk][cell]!=0)return;fields[chunk][cell]=(byte)next;if(next>1)queue.Enqueue(chunk*Chunk.BlockCount+cell);}
            }
            var pages=new Dictionary<ChunkAddress,byte[]>();var changed=new HashSet<ChunkAddress>(previous.Keys);
            for(int k=0;k<chunks.Count;k++){
                token.ThrowIfCancellationRequested();var c=chunks[k];var field=fields[k];previous.TryGetValue(c.Address,out var old);bool different=false,lit=false;
                for(int i=0;i<Chunk.BlockCount;i++){
                    byte level=levels[field[i]];
                    lit|=level>0;different|=level!=(old?[i]??0);
                }
                if(!different){changed.Remove(c.Address);if(old!=null)pages[c.Address]=old;continue;}
                changed.Add(c.Address);if(!lit)continue;var data=new byte[Chunk.BlockCount];
                for(int i=0;i<Chunk.BlockCount;i++){data[i]=levels[field[i]];}
                pages[c.Address]=data;
            }
            return new(revision,pages,changed);
        }finally{foreach(var data in fields)if(data!=null)ArrayPool<byte>.Shared.Return(data);}
    }
    private int TowerLevel(Point3 p)
    {return p.Y>=0&&p.Y<World.Height&&_towerPages.TryGetValue(ChunkAddress.At(p.X,p.Z),out var data)?data[(p.Y*16+Coordinates.Mod(p.Z,16))*16+Coordinates.Mod(p.X,16)]:0;}
    private void MergeTowerSectionPage(SectionPage page)
    {
        if (page.Coord.Y < 0) return;
        if (_towerSnapshot != null && page.Coord.X == 0 && page.Coord.Z == 0)
        {
            for (int py = 0; py < SectionPageSide; py++)
            {
                int wy = page.Coord.BlockY + py - 1;
                if ((uint)wy >= World.Height) continue;
                int srcY = wy * PageSide * PageSide;
                int dstY = py * SectionPageSide * SectionPageSide;
                for (int pz = 0; pz < SectionPageSide; pz++)
                {
                    int srcRow = srcY + pz * PageSide;
                    int dstRow = dstY + pz * SectionPageSide;
                    for (int px = 0; px < SectionPageSide; px++)
                    {
                        byte t = _towerSnapshot[srcRow + px];
                        if (t == 0) continue;
                        int idx = dstRow + px;
                        page.Data[idx] = (byte)((page.Data[idx] & 240) | Math.Max(page.Data[idx] & 15, t));
                    }
                }
            }
            return;
        }
        if (_towerPages.Count == 0) return;
        for (int pz = 0; pz < SectionPageSide; pz++)
        for (int px = 0; px < SectionPageSide; px++)
        {
            long wx = page.Coord.BlockX + px - 1, wz = page.Coord.BlockZ + pz - 1;
            if (!_towerPages.TryGetValue(ChunkAddress.At(wx, wz), out var data)) continue;
            int col = Coordinates.Mod16(wz) * 16 + Coordinates.Mod16(wx);
            for (int py = 0; py < SectionPageSide; py++)
            {
                int wy = page.Coord.BlockY + py - 1;
                if ((uint)wy >= World.Height) continue;
                byte t = data[wy * 256 + col];
                if (t == 0) continue;
                int idx = (py * SectionPageSide + pz) * SectionPageSide + px;
                page.Data[idx] = (byte)((page.Data[idx] & 240) | Math.Max(page.Data[idx] & 15, t));
            }
        }
    }
    private void MergeTowerPage(Page page)
    {
        if(_towerSnapshot!=null&&page.X==0&&page.Z==0){for(int i=0;i<page.Data.Length;i++)page.Data[i]=(byte)((page.Data[i]&240)|Math.Max(page.Data[i]&15,_towerSnapshot[i]));return;}
        if(_towerPages.Count==0)return;
        for(int z=0;z<PageSide;z++)for(int x=0;x<PageSide;x++){
            long wx=page.X+x-1,wz=page.Z+z-1;if(!_towerPages.TryGetValue(ChunkAddress.At(wx,wz),out var data))continue;
            int col=Coordinates.Mod(wz,16)*16+Coordinates.Mod(wx,16);
            for(int y=0;y<World.Height;y++){int i=(y*PageSide+z)*PageSide+x;page.Data[i]=(byte)((page.Data[i]&240)|Math.Max(page.Data[i]&15,data[y*256+col]));}
        }
    }
    internal void CopyTowers(BlockLighting source,Point3 origin)
    {
        foreach(var s in source._towerSources)if(s.X>=origin.X-16&&s.X<origin.X+32&&s.Z>=origin.Z-16&&s.Z<origin.Z+32)_towerSources.Add(new(s.X-origin.X,s.Y,s.Z-origin.Z));
        if(source._towerPages.Count==0)return;_towerSnapshot=new byte[PageSide*PageSide*World.Height];
        for(int z=0;z<PageSide;z++)for(int x=0;x<PageSide;x++){
            long wx=origin.X+x-1,wz=origin.Z+z-1;if(!source._towerPages.TryGetValue(ChunkAddress.At(wx,wz),out var data))continue;
            int col=Coordinates.Mod(wz,16)*16+Coordinates.Mod(wx,16);for(int y=0;y<World.Height;y++)_towerSnapshot[(y*PageSide+z)*PageSide+x]=data[y*256+col];
        }
    }
}
