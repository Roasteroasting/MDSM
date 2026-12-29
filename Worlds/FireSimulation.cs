using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using MDSM.Audio;
using MDSM.Gameplay;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds;

public enum FireAttachment:byte { Automatic,Floor,North,East,South,West }
public readonly record struct FireState(Point3 Cell,double Remaining,double NextTick,FireAttachment Attachment=FireAttachment.Automatic);
public sealed partial class FireSimulation(World world)
{
    public const int Maximum=4096,Budget=64;
    public const double SpreadChancePerTick=.25;
    private const int HeatIgniteBudget = 8;
    private const double HeatIgniteDelay = 0.5;
    private sealed class Flame {public double Expires,Due;public int Version;public FireAttachment Attachment;}
    private readonly Dictionary<Point3,Flame> _flames=new();
    private readonly PriorityQueue<(Point3 Cell,int Version),double> _ticks=new();
    private readonly Queue<Point3> _lava=new();private readonly HashSet<Point3> _lavaQueued=new();
    private readonly PriorityQueue<Point3,double> _heatFlammables=new();
    private readonly HashSet<Point3> _heatQueued=new();
    private readonly Random _random=new(unchecked(world.Seed^0x46495245));
    private double _time;
    private double _effectsClock;
    private readonly Random _effectRandom=new(unchecked(world.Seed^0x53465058));
    internal void UpdatePresentation(Vector3 listener,float dt)
    {
        if(!float.IsFinite(dt)||dt<=0)return;
        _effectsClock+=dt;if(_effectsClock<.25)return;_effectsClock%=.25;
        Vector3 nearest=default;float distance=16*16;bool audible=false;int sparks=0;
        foreach(var pair in _flames)
        {
            Vector3 position=world.Center(pair.Key);float d=Vector3.DistanceSquared(listener,position);
            if(d<distance){distance=d;nearest=position;audible=true;}
            if(d>32*32||sparks>=4||_effectRandom.NextDouble()>=.12)continue;
            var direction=Direction(pair.Value.Attachment);if(direction.Y==0)position+=new Vector3(direction.X,0,direction.Z)*.35f;
            world.Particles.Spark(position+Vector3.Up*.2f);sparks++;
        }
        if(audible)world.Sounds?.At(SoundKind.FireCrackle,nearest);
    }
    public int Count=>_flames.Count;
    internal bool CanAdd=>Count<Maximum;
    public int LastProcessed {get;private set;}
    private static readonly Point3[] Adjacent={new(1,0,0),new(-1,0,0),new(0,1,0),new(0,-1,0),new(0,0,1),new(0,0,-1)};
    public static bool Flammable(BlockType b)=>WoodContent.IsFlammable(b) || b is BlockType.WhiteWool or BlockType.Carpet or BlockType.CraftingTable
        or BlockType.TallGrass or BlockType.DeadBush or BlockType.Bed or BlockType.BedHead;
    public bool Ignite(Point3 cell,Point3? support=null)
    {
        if(!CanAdd || world.GetBlock(cell.X,cell.Y,cell.Z)!=BlockType.Air || !world.Contains(cell.X,cell.Y,cell.Z))return false;
        if(support is Point3 explicitFace && (explicitFace.Y>0 || Math.Abs(explicitFace.X)+Math.Abs(explicitFace.Y)+Math.Abs(explicitFace.Z)!=1))return false;
        foreach(Point3 d in Adjacent)if(Water.IsWater(world.GetBlock(cell.X+d.X,cell.Y+d.Y,cell.Z+d.Z)))return false;
        FireAttachment attachment=support.HasValue?Encode(support.Value):Infer(cell);
        if(!Valid(cell,attachment) || world.Weather.ExposedRain(world.Center(cell)) || !world.SetBlock(cell.X,cell.Y,cell.Z,BlockType.Fire))return false;
        _flames[cell].Attachment=attachment;return true;
    }
    private static FireAttachment Encode(Point3 support)=>support.Y<0?FireAttachment.Floor:(FireAttachment)(2+(support.X>0?1:support.X<0?3:support.Z>0?2:0));
    public static Point3 Direction(FireAttachment attachment)=>attachment==FireAttachment.Floor?new(0,-1,0):World.FacingDirection((int)attachment-2);
    private bool Valid(Point3 cell,FireAttachment attachment)
    {
        if(attachment==FireAttachment.Automatic)return false;Point3 d=Direction(attachment),p=cell+d;
        return attachment==FireAttachment.Floor?world.SupportsVoxelTop(p):Blocks.IsSolid(world.GetBlock(p.X,p.Y,p.Z))||Flammable(world.GetBlock(p.X,p.Y,p.Z));
    }
    private FireAttachment Infer(Point3 cell)
    {
        // Pre-attachment saves used burning side faces in preference to a
        // nonflammable floor. Preserve that appearance when inferring old data.
        for(int i=0;i<4;i++){var a=(FireAttachment)(2+i);Point3 p=cell+Direction(a);if(Flammable(world.GetBlock(p.X,p.Y,p.Z)) && Valid(cell,a))return a;}
        if(Valid(cell,FireAttachment.Floor))return FireAttachment.Floor;
        for(int i=0;i<4;i++){var a=(FireAttachment)(2+i);if(Valid(cell,a))return a;}return FireAttachment.Automatic;
    }
    public FireAttachment Attachment(Point3 cell)=>_flames.TryGetValue(cell,out var flame) && Valid(cell,flame.Attachment)?flame.Attachment:world.DormantFireAttachment(cell) is var dormant && dormant!=FireAttachment.Automatic?dormant:Infer(cell);
    internal int SelectionBoxes(Point3 cell,Span<BoundingBox> boxes)
    {
        FireAttachment attachment=Attachment(cell);if(attachment==FireAttachment.Automatic)return 0;
        Vector3 origin=world.LocalPosition(cell);
        if(attachment==FireAttachment.Floor){boxes[0]=new(origin,origin+Vector3.One);return 1;}
        Point3 d=Direction(attachment);Vector3 min=new(.02f,.02f,.02f),max=new(.98f,.92f,.98f);
        if(d.X!=0){min.X=d.X>0?.665f:.015f;max.X=d.X>0?.985f:.335f;}
        else {min.Z=d.Z>0?.665f:.015f;max.Z=d.Z>0?.985f:.335f;}
        boxes[0]=new(origin+min,origin+max);return 1;
    }
    internal void EnqueueHeatFlammable(Point3 cell)
    {
        if(!DepthHeatSystem.IsHeatedDepth(cell.Y)||_heatQueued.Count>=Maximum||!_heatQueued.Add(cell))return;
        _heatFlammables.Enqueue(cell,_time+HeatIgniteDelay);
    }
    internal void Changed(Point3 cell,BlockType before,BlockType after)
    {
        if(before==BlockType.Fire)_flames.Remove(cell);
        if(after==BlockType.Fire && !_flames.ContainsKey(cell))
        {
            var f=new Flame{Expires=_time+9+_random.NextDouble()*9,Due=_time+1,Attachment=Infer(cell)};_flames.Add(cell,f);_ticks.Enqueue((cell,f.Version),f.Due);
        }
        if(Lava.IsLava(after) || Flammable(after))
        {
            if(_lavaQueued.Count<Maximum && _lavaQueued.Add(cell))_lava.Enqueue(cell);
        }
        if(DepthHeatSystem.IsHeatedDepth(cell.Y))
        {
            if(Flammable(after))EnqueueHeatFlammable(cell);
            if(after==BlockType.Air)
            {
                foreach(var d in Adjacent)
                {
                    Point3 n=cell+d;
                    if(DepthHeatSystem.IsHeatedDepth(n.Y)&&Flammable(world.GetBlock(n.X,n.Y,n.Z)))EnqueueHeatFlammable(n);
                }
            }
        }
        if(Water.IsWater(after))foreach(var d in Adjacent)
        {Point3 p=cell+d;if(world.GetBlock(p.X,p.Y,p.Z)==BlockType.Fire)world.SetBlock(p.X,p.Y,p.Z,BlockType.Air);}
    }
    public bool Contact(BoundingBox bounds)
    {
        if(Count==0)return false;
        Span<BoundingBox> shapes=stackalloc BoundingBox[1];
        for(int y=Math.Max(world.MinY,(int)MathF.Floor(bounds.Min.Y));y<=Math.Min(world.MaxY-1,(int)bounds.Max.Y);y++)
        for(int z=Math.Max(world.LocalMinZ,(int)MathF.Floor(bounds.Min.Z));z<=Math.Min(world.LocalMaxZ-1,(int)bounds.Max.Z);z++)
        for(int x=Math.Max(world.LocalMinX,(int)MathF.Floor(bounds.Min.X));x<=Math.Min(world.LocalMaxX-1,(int)bounds.Max.X);x++)
            if(world.GetBlock(x,y,z)==BlockType.Fire && SelectionBoxes(world.GlobalCell(x,y,z),shapes)>0 && World.Overlaps(bounds,shapes[0]))return true;
        return false;
    }
    public void Update(double elapsed)
    {
        LastProcessed=0;if(!double.IsFinite(elapsed)||elapsed<=0)return;_time+=elapsed;
        for(int i=0;i<Math.Min(8,_lava.Count);i++)
        {
            Point3 p=_lava.Dequeue();_lavaQueued.Remove(p);BlockType b=world.GetBlock(p.X,p.Y,p.Z);
            if(!world.IsSimulated(p)){if(_lavaQueued.Add(p))_lava.Enqueue(p);continue;}
            foreach(Point3 d in Adjacent)
            {
                Point3 other=p+d;BlockType adjacent=world.GetBlock(other.X,other.Y,other.Z);
                if(!(Lava.IsLava(b)&&Flammable(adjacent)||Flammable(b)&&Lava.IsLava(adjacent)))continue;
                Point3 fuel=Flammable(b)?p:other;
                foreach(Point3 air in Adjacent)if(Ignite(fuel+air,new(-air.X,-air.Y,-air.Z)))break;
            }
        }
        int heatProcessed=0;
        while(heatProcessed<HeatIgniteBudget && _heatFlammables.TryPeek(out Point3 hp,out double hDue) && hDue<=_time)
        {
            _heatFlammables.Dequeue();_heatQueued.Remove(hp);heatProcessed++;
            if(!DepthHeatSystem.IsHeatedDepth(hp.Y))continue;
            if(!world.IsSimulated(hp)){if(_heatQueued.Add(hp))_heatFlammables.Enqueue(hp,_time+1.0);continue;}
            BlockType b=world.GetBlock(hp.X,hp.Y,hp.Z);
            if(!Flammable(b))continue;
            bool blocked=false;
            foreach(Point3 d in Adjacent)
            {
                BlockType adj=world.GetBlock(hp.X+d.X,hp.Y+d.Y,hp.Z+d.Z);
                if(adj==BlockType.Fire||Water.IsWater(adj)){blocked=true;break;}
            }
            if(blocked)continue;
            bool ignited=Ignite(hp+new Point3(0,1,0),new Point3(0,-1,0));
            if(!ignited)
            {
                for(int i=0;i<4;i++)
                {
                    Point3 side=World.FacingDirection(i);
                    if(Ignite(hp+side,new Point3(-side.X,0,-side.Z))){ignited=true;break;}
                }
            }
            if(!ignited && !Blocks.IsSolid(b) && world.SupportsVoxelTop(new(hp.X,hp.Y-1,hp.Z)))
                world.SetBlock(hp.X,hp.Y,hp.Z,BlockType.Fire);
        }
        while(LastProcessed<Budget && _ticks.TryPeek(out var next,out var due) && due<=_time)
        {
            _ticks.Dequeue();LastProcessed++;
            if(!_flames.TryGetValue(next.Cell,out var flame)||flame.Version!=next.Version)continue;
            if(!world.IsSimulated(next.Cell)){flame.Expires=Math.Min(flame.Expires+1,_time+18);flame.Due=_time+1;_ticks.Enqueue((next.Cell,flame.Version),flame.Due);continue;}
            Point3 cell=next.Cell;bool wet=world.Weather.ExposedRain(world.Center(cell));Point3? fuel=null;
            flame.Attachment=Attachment(cell);
            foreach(Point3 d in Adjacent)
            {Point3 p=cell+d;BlockType b=world.GetBlock(p.X,p.Y,p.Z);wet|=Water.IsWater(b);if(Flammable(b))fuel=p;}
            if(wet || flame.Attachment==FireAttachment.Automatic){world.SetBlock(cell.X,cell.Y,cell.Z,BlockType.Air);continue;}
            if(flame.Expires<=_time)
            {
                if(fuel is Point3 f)world.SetBlock(f.X,f.Y,f.Z,BlockType.Air);
                world.SetBlock(cell.X,cell.Y,cell.Z,BlockType.Air);continue;
            }
            if(_random.NextDouble()<SpreadChancePerTick)
            {
                // Choose real adjacent fuel instead of wasting most spread rolls
                // on Air. At most one ignition per flame per second, still bounded.
                bool spread=false;int start=_random.Next(6),airStart=_random.Next(6);
                for(int i=0;i<6 && !spread;i++)
                {
                    Point3 p=cell+Adjacent[(start+i)%6];if(!Flammable(world.GetBlock(p.X,p.Y,p.Z)))continue;
                    for(int j=0;j<6;j++){Point3 air=Adjacent[(airStart+j)%6];if(Ignite(p+air,new(-air.X,-air.Y,-air.Z))){spread=true;break;}}
                }
            }
            flame.Version++;flame.Due=_time+1;_ticks.Enqueue((cell,flame.Version),flame.Due);
        }
    }
    internal void CopyChunkTo(ChunkAddress a,Point3 origin,FireSimulation target)
    {
        if(_flames.Count==0)return;
        foreach(var p in _flames)
        {
            if(!ChunkGameplay.Owns(a,p.Key))continue;
            var cell=new Point3(p.Key.X-origin.X,p.Key.Y,p.Key.Z-origin.Z);
            var f=new Flame{Expires=target._time+Math.Clamp(p.Value.Expires-_time,0,18),Due=target._time+Math.Clamp(p.Value.Due-_time,0,1),Attachment=p.Value.Attachment==FireAttachment.Automatic?target.Infer(cell):p.Value.Attachment};
            target._flames[cell]=f;target._ticks.Enqueue((cell,0),f.Due);
        }
    }
    public FireState[] Capture()
    {var result=new FireState[Count];int i=0;foreach(var p in _flames)result[i++]=new(p.Key,Math.Max(0,p.Value.Expires-_time),Math.Max(0,p.Value.Due-_time),Attachment(p.Key));return result;}
    public void Restore(FireState[] states)
    {
        if(states.Length>Maximum)throw new InvalidDataException("Too many fires.");
        foreach(var s in states)
        {
            if(world.GetBlock(s.Cell.X,s.Cell.Y,s.Cell.Z)!=BlockType.Fire||!double.IsFinite(s.Remaining)||s.Remaining<0||s.Remaining>18||!double.IsFinite(s.NextTick)||s.NextTick<0||s.NextTick>1||s.Attachment>FireAttachment.West||_flames.ContainsKey(s.Cell))throw new InvalidDataException("Invalid fire.");
            var f=new Flame{Expires=_time+s.Remaining,Due=_time+s.NextTick,Attachment=s.Attachment==FireAttachment.Automatic?Infer(s.Cell):s.Attachment};_flames.Add(s.Cell,f);_ticks.Enqueue((s.Cell,0),f.Due);
        }
    }
}
