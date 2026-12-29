using System;
using System.Collections.Generic;
using System.Linq;
using MDSM.Worlds.Streaming;
namespace MDSM.Worlds;

// Resident, reconstructible multiblock metadata. Reverse dependencies make edits
// O(affected controllers); the simulation never searches nearby terrain on a tick.
public sealed class IndustrialStructures(World world)
{
    public sealed class Structure(Point3 cell,BlockType block)
    {
        public Point3 Cell {get;}=cell;
        public BlockType Block {get;}=block;
        public bool Complete {get;internal set;}
        public bool Wet {get;internal set;}
        public bool East {get;internal set;}
        public double Watts {get;internal set;}
        public double Rotation {get;internal set;}
        internal double LastMotion;
        internal bool Running;
        public string Status {get;internal set;}="INCOMPLETE STRUCTURE";
        internal readonly HashSet<Point3> Watches=new();
        internal readonly HashSet<Point3> Rim=new();
        internal Point3 Lamp=>Cell+new Point3(0,14,0);
    }
    private readonly Dictionary<Point3,Structure> _structures=new();
    private readonly Dictionary<Point3,HashSet<Point3>> _watchers=new();
    private readonly Dictionary<ChunkAddress,HashSet<Point3>> _watchedChunks=new();
    private readonly HashSet<Point3> _dirty=new(),_rim=new();
    private readonly Dictionary<Point3,(Point3 Center,bool East)> _rimParts=new();
    private readonly Dictionary<ChunkAddress,HashSet<Point3>> _rimChunks=new();
    public IEnumerable<Structure> Entries=>_structures.Values;
    public int Validations {get;private set;}
    public int LightingRevision {get;private set;}
    public Structure At(Point3 p)=>_structures.GetValueOrDefault(p);
    internal bool HasAnyRims=>_rim.Count>0;
    internal bool HiddenRim(Point3 p)=>_rim.Count>0 && _rim.Contains(p);
    internal bool HasRim(Chunk chunk)=>_rimChunks.ContainsKey(new(chunk.X,chunk.Z));
    internal HashSet<int> RimIndices(Chunk chunk)
    {
        if(!HasRim(chunk))return null;var result=new HashSet<int>();
        foreach(var p in _rimChunks[new(chunk.X,chunk.Z)])result.Add((p.Y*16+Coordinates.Mod(p.Z,16))*16+Coordinates.Mod(p.X,16));
        return result;
    }
    private bool AddRim(Point3 p,Point3 center,bool east)
    { _rimParts[p]=(center,east);if(!_rim.Add(p))return false;var a=ChunkAddress.At(p.X,p.Z);if(!_rimChunks.TryGetValue(a,out var cells))_rimChunks[a]=cells=new();cells.Add(p);return true; }
    private void RemoveRim(Point3 p)
    {if(!_rim.Remove(p))return;_rimParts.Remove(p);var a=ChunkAddress.At(p.X,p.Z);var cells=_rimChunks[a];cells.Remove(p);if(cells.Count==0)_rimChunks.Remove(a);}
    internal BlockType WaterAt(Point3 p)
    {
        var original=world.GetBlock(p.X,p.Y,p.Z);if(!_rimParts.TryGetValue(p,out var part))return original;
        var axis=part.East?new Point3(1,0,0):new(0,0,1);var a=p+axis;var b=p+new Point3(-axis.X,0,-axis.Z);
        var first=world.GetBlock(a.X,a.Y,a.Z);var second=world.GetBlock(b.X,b.Y,b.Z);
        // Dry portions of an assembled rotor are open space, not the hidden
        // construction cubes. In particular they must not cull the water below.
        if(!Water.IsWater(first))return Water.IsWater(second)?second:BlockType.Air;
        return Water.IsWater(second)&&Water.Height(second)>Water.Height(first)?second:first;
    }
    internal int RimBoxes(Point3 p,Span<Microsoft.Xna.Framework.BoundingBox> boxes)
    {
        if(!_rimParts.TryGetValue(p,out var part))return 0;int count=0;var at=world.LocalPosition(p);
        double cy=part.Center.Y-p.Y+.5,ct=(part.East?part.Center.Z-p.Z:part.Center.X-p.X)+.5;
        for(int row=0;row<3;row++){
            double low=row/3.0,high=(row+1)/3.0,near=low<=cy&&high>=cy?0:Math.Min(Math.Abs(low-cy),Math.Abs(high-cy));
            double extent=Math.Sqrt(Math.Max(0,2.25-near*near));float left=(float)Math.Max(0,ct-extent),right=(float)Math.Min(1,ct+extent);if(right<=left)continue;
            var min=part.East?new Microsoft.Xna.Framework.Vector3(.25f,row/3f,left):new(left,row/3f,.25f);
            var max=part.East?new Microsoft.Xna.Framework.Vector3(.75f,(row+1)/3f,right):new(right,(row+1)/3f,.75f);
            boxes[count++]=new(at+min,at+max);
        }
        return count;
    }
    internal void CopyGeometry(IndustrialStructures source,Point3 origin)
    {foreach(var pair in source._rimParts){var p=pair.Key;if(p.X>=origin.X-16&&p.X<origin.X+32&&p.Z>=origin.Z-16&&p.Z<origin.Z+32)AddRim(new(p.X-origin.X,p.Y,p.Z-origin.Z),new(pair.Value.Center.X-origin.X,pair.Value.Center.Y,pair.Value.Center.Z-origin.Z),pair.Value.East);}}
    internal void Changed(Point3 p,BlockType before,BlockType after)
    {
        if(_watchers.TryGetValue(p,out var watchers))_dirty.UnionWith(watchers);
        if(IndustrialContent.Controller(before)&&before!=after)Remove(p);
        if(IndustrialContent.Controller(after))Add(p,after);
        
    }
    internal void StateChanged(Point3 p){if(_structures.ContainsKey(p))_dirty.Add(p);if(_structures.TryGetValue(p,out var changed)&&changed.Block==IndustrialContent.Axle)NeighborWheels(p);if(_watchers.TryGetValue(p,out var found))_dirty.UnionWith(found);LightingRevision++;}
    private void Add(Point3 p,BlockType b)
    {
        if(!_structures.ContainsKey(p)){
            _structures[p]=new(p,b);
            if(b==IndustrialContent.TowerBase)world.Electricity.Register(new Tower(world,p));
        }
        _dirty.Add(p);if(b==IndustrialContent.Axle)NeighborWheels(p);
    }
    private void NeighborWheels(Point3 center)
    {
        // Controller-only dictionary probes, bounded to potentially intersecting
        // 3x3 rotors. No terrain scan or extra per-frame dependency history.
        for(int y=-2;y<=2;y++)for(int z=-2;z<=2;z++)for(int x=-2;x<=2;x++)
            if(_structures.TryGetValue(center+new Point3(x,y,z),out var s)&&s.Block==IndustrialContent.Axle)_dirty.Add(s.Cell);
    }
    private void Remove(Point3 p)
    {
        if(!_structures.Remove(p,out var s))return;
        if(s.Block==IndustrialContent.TowerBase)world.Lighting.SetTower(s.Lamp,false);
        foreach(var r in s.Rim){RemoveRim(r);world.DirtyDetail(r);world.Lighting.Invalidate(r);}
        foreach(var q in s.Watches)if(_watchers.TryGetValue(q,out var owners)&&owners.Remove(p)&&owners.Count==0){_watchers.Remove(q);var a=ChunkAddress.At(q.X,q.Z);if(_watchedChunks.TryGetValue(a,out var cells)&&cells.Remove(q)&&cells.Count==0)_watchedChunks.Remove(a);}
        _dirty.Remove(p);if(s.Block==IndustrialContent.Axle)NeighborWheels(p);LightingRevision++;if(s.Rim.Count>0)world.Lighting.TowerTerrainChanged();
    }
    internal void Publish(Chunk chunk)
    {
        var a=new ChunkAddress(chunk.X,chunk.Z);if(_watchedChunks.TryGetValue(a,out var cells))foreach(var p in cells)_dirty.UnionWith(_watchers[p]);
        if(chunk.Storage.ContainsTypeRange((int)IndustrialContent.Axle,(int)IndustrialContent.ArcLamp))
        for(int y=0;y<World.Height;y++)for(int z=0;z<16;z++)for(int x=0;x<16;x++){
            var b=chunk.GetBlock(x,y,z);var p=new Point3(chunk.OriginX+x,y,chunk.OriginZ+z);
            if(IndustrialContent.Controller(b))Add(p,b);
            if(b==IndustrialContent.Battery)world.Containers.Get(p);
        }
        LightingRevision++;world.Lighting.TowerTerrainChanged();
    }
    internal void Detach(ChunkAddress a)
    {
        foreach(var p in _structures.Keys.Where(p=>ChunkAddress.At(p.X,p.Z)==a).ToArray())Remove(p);
        if(_watchedChunks.TryGetValue(a,out var cells))
        {
            var affected=new HashSet<Point3>();
            foreach(var p in cells)
                if(_watchers.TryGetValue(p,out var owners))affected.UnionWith(owners);
            _dirty.UnionWith(affected);
            // Retirement runs while blocks are still readable: explicitly shut down
            // only structures depending on the detached chunk, then revalidate.
            foreach(var p in affected)
                if(_structures.TryGetValue(p,out var s))
                {
                    s.Complete=false;s.Watts=0;
                    if(s.Block==IndustrialContent.TowerBase)world.Lighting.SetTower(s.Lamp,false);
                    s.Status="WAITING FOR CHUNKS";
                    foreach(var r in s.Rim){RemoveRim(r);world.DirtyDetail(r);world.Lighting.Invalidate(r);}
                    s.Rim.Clear();
                }
        }
        LightingRevision++;world.Lighting.TowerTerrainChanged(new Point3(a.BlockX+8,64,a.BlockZ+8),16);
    }
    internal void Validate()
    {
        if(_dirty.Count==0)return;
        foreach(var p in _dirty.OrderBy(p=>p.X).ThenBy(p=>p.Y).ThenBy(p=>p.Z).ToArray()){
            if(!_structures.TryGetValue(p,out var s))continue;Validations++;
            bool old=s.Complete;var oldRim=s.Rim.ToArray();s.Rim.Clear();s.East=(world.Structure(p).Facing&1)!=0;
            bool loaded=true,complete=true;
            bool Check(Point3 q,BlockType b){Watch(s,q);if(!world.Contains(q.X,q.Y,q.Z)||!world.IsLoaded(q)){loaded=false;return false;}return world.GetBlock(q.X,q.Y,q.Z)==b;}
            if(s.Block==IndustrialContent.Axle){
                int Planks(bool east){int n=0;for(int yy=-1;yy<=1;yy++)for(int t=-1;t<=1;t++)if(yy!=0||t!=0){var q=p+(east?new Point3(0,yy,t):new Point3(t,yy,0));Watch(s,q);if(world.IsLoaded(q)&&WoodContent.IsPlanks(world.GetBlock(q.X,q.Y,q.Z)))n++;}return n;}
                int current=Planks(s.East),opposite=Planks(!s.East);
                if(current<8&&opposite==8){
                    s.East=!s.East;world.SetBlockState(p,new(MDSM.ContentModel.RuntimeContent.Key(IndustrialContent.Axle),new[]{new KeyValuePair<string,string>("facing",s.East?"east":"north")}));
                }
                for(int y=-1;y<=1;y++)for(int t=-1;t<=1;t++)if(y!=0||t!=0){var q=Offset(s,t,y,0);Watch(s,q);if(!world.Contains(q.X,q.Y,q.Z)||!world.IsLoaded(q)){loaded=false;complete=false;}else if(!WoodContent.IsPlanks(world.GetBlock(q.X,q.Y,q.Z)))complete=false;else s.Rim.Add(q);}
                bool overlap=false;
                for(int dy=-2;dy<=2;dy++)for(int dz=-2;dz<=2;dz++)for(int dx=-2;dx<=2;dx++){
                    if(!_structures.TryGetValue(p+new Point3(dx,dy,dz),out var other)||ReferenceEquals(other,s)||other.Block!=IndustrialContent.Axle)continue;
                    bool east=(world.Structure(other.Cell).Facing&1)!=0;
                    foreach(var r in s.Rim){long ox=r.X-other.Cell.X,oz=r.Z-other.Cell.Z;int oy=r.Y-other.Cell.Y;long depth=east?ox:oz,tangent=east?oz:ox;
                        if(depth==0&&Math.Abs(tangent)<=1&&Math.Abs(oy)<=1&&(oy!=0||tangent!=0)){overlap=true;break;}}
                }
                if(overlap)complete=false;
                // Keep every possible orientation's dependencies so turning an axle
                // and subsequently editing either channel always invalidates it.
                int wet=0;bool flowing=false;
                for(int t=-3;t<=3;t++)for(int depth=-1;depth<=1;depth+=2){var q=Offset(s,t,-1,depth);Watch(s,q);if(!world.IsLoaded(q)){loaded=false;continue;}var b=world.GetBlock(q.X,q.Y,q.Z);if(Water.IsWater(b)){wet++;if(b!=BlockType.WaterSource)flowing=true;}}
                s.Wet=wet>=(flowing?4:12); // Stationary river sources qualify by channel extent.
                s.Status=!loaded?"WAITING FOR CHUNKS":overlap?"MOVE AXLES: WHEELS OVERLAP":!complete?"ADD 8 PLANKS AROUND AXLE":!s.Wet?"NEEDS A LONG WATER CHANNEL":"DIRECT WIRE: ONE MACHINE";
            }else{
                for(int y=1;y<=12;y++)for(int z=-1;z<=1;z+=2)for(int x=-1;x<=1;x+=2)if(!Check(p+new Point3(x,y,z),IndustrialContent.SteelSupport))complete=false;
                for(int z=-1;z<=1;z++)for(int x=-1;x<=1;x++)if(!Check(p+new Point3(x,13,z),IndustrialContent.SteelSupport))complete=false;
                if(!Check(s.Lamp,IndustrialContent.ArcLamp))complete=false;
                for(int z=-1;z<=1;z+=2)for(int x=-1;x<=1;x+=2){var q=p+new Point3(x,0,z);Watch(s,q);if(!world.IsLoaded(q)){loaded=false;complete=false;}else if(!HouseholdElectrical.Supports(world.GetBlock(q.X,q.Y,q.Z)))complete=false;}
                s.Status=!loaded?"WAITING FOR CHUNKS":!complete?"NEEDS 57 STEEL + TOP ARC":"READY: 3 KW AT BASE";
            }
            s.Complete=loaded&&complete;
            if(MDSM.Gameplay.DepthHeatSystem.IsHeatedDepth(p.Y))s.Status=MDSM.Gameplay.DepthHeatSystem.OverheatedStatus;
            if(!s.Complete)s.Rim.Clear();
            bool rimChanged=oldRim.Length!=s.Rim.Count||oldRim.Any(r=>!s.Rim.Contains(r));
            foreach(var r in oldRim)if(!s.Rim.Contains(r)){RemoveRim(r);world.DirtyDetail(r);world.Lighting.Invalidate(r);}
            foreach(var r in s.Rim)if(AddRim(r,s.Cell,s.East)){world.DirtyDetail(r);world.Lighting.Invalidate(r);}
            if(old!=s.Complete||rimChanged){LightingRevision++;world.Lighting.TowerTerrainChanged();if(!s.Complete)s.Watts=0;}
        }
        _dirty.Clear();
    }
    private void Watch(Structure s,Point3 q)
    {
        if(!s.Watches.Add(q))return;
        if(!_watchers.TryGetValue(q,out var owners)){
            _watchers[q]=owners=new();var a=ChunkAddress.At(q.X,q.Z);
            if(!_watchedChunks.TryGetValue(a,out var cells))_watchedChunks[a]=cells=new();cells.Add(q);
        }
        owners.Add(s.Cell);
    }
    internal static Point3 Offset(Structure s,int tangent,int y,int depth)=>s.Cell+(s.East?new Point3(depth,y,tangent):new Point3(tangent,y,depth));
    internal double WheelOutput(Point3 p,double dt)
    {
        if(!_structures.TryGetValue(p,out var s)||!s.Complete||!s.Wet)return 0;
        if(MDSM.Gameplay.DepthHeatSystem.IsHeatedDepth(p.Y)){s.Running=false;s.Status=MDSM.Gameplay.DepthHeatSystem.OverheatedStatus;return 0;}
        s.Running=true;s.LastMotion=world.Weather.MotionSeconds;
        s.Rotation=(s.Rotation+dt*.8)% (Math.PI*2);return IndustrialBalance.Positive(IndustrialBalance.WheelWatts,400);
    }
    internal void WheelCircuit(Point3 p,bool valid)
    {if(_structures.TryGetValue(p,out var s)){s.Running=s.Complete&&s.Wet;if(s.Complete&&s.Wet)s.Status=valid?"RUNNING: ONE DIRECT MACHINE":"USE WIRE + ONE MACHINE ONLY";}}
    private sealed class Tower(World w,Point3 p):IElectricalConsumer
    {
        public Point3 Cell=>p;
        public double RequestedWatts=>!MDSM.Gameplay.DepthHeatSystem.IsHeatedDepth(p.Y)&&w.Industry.At(p)?.Complete==true?IndustrialBalance.Positive(IndustrialBalance.TowerWatts,3000):0;
        public void ReceivePower(double watts,double elapsedSeconds){var s=w.Industry.At(p);if(s==null)return;if(MDSM.Gameplay.DepthHeatSystem.IsHeatedDepth(p.Y)){if(Math.Abs(s.Watts)>1e-5){s.Watts=0;w.Industry.LightingRevision++;}w.Lighting.SetTower(s.Lamp,false);return;}watts=s.Complete&&w.IsLoaded(p)?Math.Clamp(watts,0,RequestedWatts):0;if(Math.Abs(s.Watts-watts)>1e-5){s.Watts=watts;w.Industry.LightingRevision++;}w.Lighting.SetTower(s.Lamp,s.Complete&&watts>=IndustrialBalance.Positive(IndustrialBalance.TowerWatts,3000)*.99);}
    }
}
