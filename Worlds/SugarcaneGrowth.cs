using System;
namespace MDSM.Worlds;

public sealed partial class World
{
    // null means an adjacent chunk is unknown: never destroy plants at streaming edges.
    internal bool? CaneSupport(Point3 cell,Point3? changed=null,BlockType replacement=BlockType.Air)
    {
        Point3 below=cell+new Point3(0,-1,0);
        BlockType At(Point3 p)=>changed==p?replacement:GetBlock(p.X,p.Y,p.Z);
        if(!IsLoaded(below))return null;
        var ground=At(below);if(ground==CoastalContent.Sugarcane)return true;
        if(ground is not (BlockType.Grass or BlockType.Sand))return false;
        bool unknown=false;
        for(int i=0;i<4;i++){var p=below+FacingDirection(i);if(!IsLoaded(p)){unknown=true;continue;}if(Water.IsWater(At(p)))return true;}
        return unknown?null:false;
    }
    internal void CheckCaneChunk(Chunk chunk)
    {
        if(LiveDrops==null||!IsSimulated(new(chunk.OriginX,0,chunk.OriginZ))||!chunk.Storage.ContainsTypeRange((int)CoastalContent.Sugarcane,(int)CoastalContent.Sugarcane))return;
        // A one-time palette-filtered pass on activation, never a recurring terrain scan.
        for(int section=0;section<8;section++){
            if(!chunk.Storage.Section(section).ContainsTypeRange((int)CoastalContent.Sugarcane,(int)CoastalContent.Sugarcane))continue;
            for(int i=section*4096;i<(section+1)*4096;i++){
                if(chunk.Storage.TypeAt(i)!=CoastalContent.Sugarcane)continue;
                var p=new Point3(chunk.OriginX+i%16,i/256,chunk.OriginZ+i/16%16);
                if(GetBlock(p.X,p.Y-1,p.Z)==CoastalContent.Sugarcane)continue;
                bool? supported=CaneSupport(p);if(supported==false){if(!BreakUnsupportedCane(p))Vegetation.DeferCaneSupport(p);}else if(!supported.HasValue)Vegetation.DeferCaneSupport(p);
            }
        }
    }
    internal bool BreakUnsupportedCane(Point3 p)
    {
        if(LiveDrops==null||!RemoveHarvestedBlock(p,LiveDrops,1))return false;
        LiveDrops.Spawn(CoastalContent.Cane,1,Center(p));return true;
    }
    internal int CaneHeightBelow(Point3 p){int n=0;while(n<3&&GetBlock(p.X,p.Y-1-n,p.Z)==CoastalContent.Sugarcane)n++;return n;}
}
public sealed partial class VegetationSimulation
{
    public const double CaneMeanGrowth=1080,CaneMinimumGrowth=540,CaneMaximumGrowth=1620;
    private double CaneDelay()=>CaneMinimumGrowth+_random.NextDouble()*(CaneMaximumGrowth-CaneMinimumGrowth);
    private void CaneChanged(Point3 cell)
    {
        for(int dy=-3;dy<=3;dy++){
            var p=cell+new Point3(0,dy,0);if(world.GetBlock(p.X,p.Y,p.Z)!=CoastalContent.Sugarcane)continue;
            bool tip=world.GetBlock(p.X,p.Y+1,p.Z)!=CoastalContent.Sugarcane;
            if(!tip||world.CaneHeightBelow(p)>=2){_saplings.Remove(p);continue;}
            if(!_saplings.ContainsKey(p)&&CanPlant)Schedule(_saplings,_growthQueue,p,CaneDelay());
        }
        if(_growthQueue.Count>Math.Max(1024,_saplings.Count*4)){_growthQueue.Clear();foreach(var pair in _saplings)_growthQueue.Enqueue(pair.Key,pair.Value);}
    }
    internal void DeferCaneSupport(Point3 p){if(!_saplings.ContainsKey(p)&&CanPlant)Schedule(_saplings,_growthQueue,p,GrowthRetry);}
    private void GrowCane(Point3 p)
    {
        var root=p;for(int i=0;i<3&&world.GetBlock(root.X,root.Y-1,root.Z)==CoastalContent.Sugarcane;i++)root+=new Point3(0,-1,0);
        bool? supported=world.CaneSupport(root);
        if(supported==false){if(!world.BreakUnsupportedCane(root))DeferCaneSupport(p);return;}
        if(!supported.HasValue){DeferCaneSupport(p);return;}
        if(world.CaneHeightBelow(p)>=2||world.GetBlock(p.X,p.Y+1,p.Z)==CoastalContent.Sugarcane)return;
        var top=p+new Point3(0,1,0);
        if(world.IsLoaded(top)&&world.GetBlock(top.X,top.Y,top.Z)==BlockType.Air&&top.Y<World.Height
            &&world.SetBlock(top.X,top.Y,top.Z,CoastalContent.Sugarcane))return;
        Schedule(_saplings,_growthQueue,p,CaneDelay());
    }
}
