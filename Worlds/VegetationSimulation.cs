using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using MDSM.Entities;
using MDSM.Inventories;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds;

public readonly record struct VegetationTimer(int Cell,double Remaining);
public sealed record VegetationState(int[] NaturalLeaves,VegetationTimer[] Decay,VegetationTimer[] Saplings);

// Sparse provenance, deadline queues and bounded connectivity. No per-world block-sized arrays.
public sealed partial class VegetationSimulation(World world)
{
    public const int SupportDistance=4, WorkBudget=32, MaximumSaplings=65536;
    public const double MinimumGrowth=60,MaximumGrowth=1800, GrowthRetry=30;
    public const double MinimumDecay=20,MaximumDecay=45;
    private sealed class ChunkLeaves
    {
        public Point3[] Compact;
        public HashSet<Point3> Set;
        public int Count => Set != null ? Set.Count : (Compact?.Length ?? 0);
        public bool Contains(Point3 p)
        {
            if (Set != null) return Set.Contains(p);
            var compact = Compact;
            if (compact == null) return false;
            if (compact.Length > 16)
            {
                Promote();
                return Set.Contains(p);
            }
            for (int i = 0; i < compact.Length; i++)
                if (compact[i] == p) return true;
            return false;
        }
        public void Promote()
        {
            if (Set != null) return;
            var compact = Compact;
            Set = compact == null ? new HashSet<Point3>() : new HashSet<Point3>(compact);
            Compact = null;
        }
        public bool Add(Point3 p)
        {
            Promote();
            return Set.Add(p);
        }
        public bool Remove(Point3 p)
        {
            if (Compact != null)
            {
                bool found = false;
                for (int i = 0; i < Compact.Length; i++)
                    if (Compact[i] == p) { found = true; break; }
                if (!found) return false;
                Promote();
            }
            return Set != null && Set.Remove(p);
        }
    }
    private readonly Dictionary<ChunkAddress,ChunkLeaves> _naturalByChunk=new();
    private int _naturalCount;
    private readonly Dictionary<Point3,double> _decay=new(),_saplings=new();
    private readonly PriorityQueue<Point3,double> _leafQueue=new(),_growthQueue=new();
    private readonly List<Point3> _detachScratch=new();
    private readonly Random _random=new(unchecked(world.Seed^0x4c454146));
    private readonly Func<long,int,long,BlockType> _readBlock=world.GetBlock;
    private Action<long,int,long,BlockType> _writeGrownTree;
    private void WriteGrownTree(long px,int py,long pz,BlockType b)
    {if(world.SetBlock(px,py,pz,b)&&WoodContent.IsLeaves(b))world.Vegetation.MarkNatural(new Point3(px,py,pz));}
    private double _time;
    public int NaturalCount=>_naturalCount;
    public int PendingDecay=>_decay.Count;
    public int LastProcessed { get; private set; }
    internal bool CanPlant=>_saplings.Count<MaximumSaplings;
    private static readonly Point3[] Neighbors={new(1,0,0),new(-1,0,0),new(0,1,0),new(0,-1,0),new(0,0,1),new(0,0,-1)};
    internal int Key(Point3 p)=>checked((int)((p.Y*world.Depth+p.Z)*world.Width+p.X));
    internal Point3 Cell(int key)=>new(key%world.Width,key/(world.Width*world.Depth),key/world.Width%world.Depth);
    public bool IsNatural(Point3 p)=>world.Contains(p.X,p.Y,p.Z) && _naturalByChunk.TryGetValue(ChunkAddress.At(p.X,p.Z),out var bucket) && bucket.Contains(p);
    internal bool MarkNatural(Point3 p)
    {
        var a=ChunkAddress.At(p.X,p.Z);
        if(!_naturalByChunk.TryGetValue(a,out var bucket))_naturalByChunk[a]=bucket=new ChunkLeaves();
        if(!bucket.Add(p))return false;
        _naturalCount++;
        return true;
    }
    private bool RemoveNatural(Point3 p)
    {
        var a=ChunkAddress.At(p.X,p.Z);
        if(!_naturalByChunk.TryGetValue(a,out var bucket) || !bucket.Remove(p))return false;
        _naturalCount--;
        if(bucket.Count==0)_naturalByChunk.Remove(a);
        return true;
    }
    internal void Changed(Point3 p,BlockType previous,BlockType next)
    {
        Point3 key=p;RemoveNatural(key);_saplings.Remove(key);_decay.Remove(key);
        if(previous==CoastalContent.Sugarcane||next==CoastalContent.Sugarcane)CaneChanged(p);
        if(next==DesertFloraContent.PricklyPear)PricklyPearChanged(p);
        if(WoodContent.IsSapling(next))Schedule(_saplings,_growthQueue,key,MinimumGrowth+_random.NextDouble()*(MaximumGrowth-MinimumGrowth));
        if(!WoodContent.IsLog(previous) && !WoodContent.IsLeaves(previous))return;
        for(int dy=-4;dy<=4;dy++)for(int dz=-4;dz<=4;dz++)for(int dx=-4;dx<=4;dx++)
        {
            if(Math.Abs(dx)+Math.Abs(dy)+Math.Abs(dz)>4)continue;
            Point3 n=p+new Point3(dx,dy,dz);if(!IsNatural(n))continue;
            Point3 neighbor=n;if(!_decay.ContainsKey(neighbor))Schedule(_decay,_leafQueue,neighbor,MinimumDecay+_random.NextDouble()*(MaximumDecay-MinimumDecay));
        }
    }
    private void Schedule(Dictionary<Point3,double> deadlines,PriorityQueue<Point3,double> queue,Point3 cell,double delay)
    {double due=_time+delay;deadlines[cell]=due;queue.Enqueue(cell,due);}
    public bool Supported(Point3 origin)
    {
        // Manhattan radius four contains 129 cells. Each position is visited at most once.
        Span<Point3> cells=stackalloc Point3[129];Span<byte> distances=stackalloc byte[129];
        int count=1;cells[0]=origin;distances[0]=0;
        for(int i=0;i<count;i++)
        {
            if(distances[i]>=SupportDistance)continue;
            foreach(Point3 offset in Neighbors)
            {
                Point3 next=cells[i]+offset;BlockType block=world.GetBlock(next.X,next.Y,next.Z);
                if(WoodContent.IsLog(block))return true;
                if(WoodContent.IsLeaves(block) && !cells[..count].Contains(next))
                {cells[count]=next;distances[count++]=(byte)(distances[i]+1);}
            }
        }
        return false;
    }
    public void Update(double elapsed,DroppedItems items)
    {
        LastProcessed=0;if(!double.IsFinite(elapsed) || elapsed<=0)return;_time+=elapsed;
        Process(_leafQueue,_decay,false);Process(_growthQueue,_saplings,true);
        void Process(PriorityQueue<Point3,double> queue,Dictionary<Point3,double> deadlines,bool growth)
        {
            Span<ItemId> loot=stackalloc ItemId[3];
            while(LastProcessed<WorkBudget && queue.TryPeek(out Point3 key,out double due) && due<=_time)
            {
                queue.Dequeue();LastProcessed++;
                if(!deadlines.TryGetValue(key,out double expected) || expected!=due)continue;
                if(!world.IsSimulated(key)){Schedule(deadlines,queue,key,1);continue;}
                deadlines.Remove(key);Point3 p=key;
                if(growth)
                {
                    if(world.GetBlock(p.X,p.Y,p.Z)==CoastalContent.Sugarcane){GrowCane(p);continue;}
                    if(world.GetBlock(p.X,p.Y,p.Z)==DesertFloraContent.PricklyPear){if(!DesertFloraContent.IsFruiting(world,p))DesertFloraContent.SetFruiting(world,p,true);continue;}
                    BlockType sapBlock=world.GetBlock(p.X,p.Y,p.Z);
                    if(!WoodContent.IsSapling(sapBlock))continue;
                    ulong shape=(ulong)(uint)_random.Next() | ((ulong)(uint)_random.Next()<<32);
                    if(!TreeGenerator.TryPlace(WoodContent.SpeciesForSapling(sapBlock),new(p.X,p.Y-1,p.Z),shape,_readBlock,_writeGrownTree??=WriteGrownTree,growing:true))
                        Schedule(_saplings,_growthQueue,key,GrowthRetry+_random.NextDouble()*30);
                }
                else if(IsNatural(p) && !Supported(p))
                {
                    // Reserve worst-case three independent drops before changing the block.
                    if(items==null || !items.CanSpawn(3)){Schedule(_decay,_leafQueue,key,5);continue;}
                    int count=LeafLoot.Roll(_random,loot,world.GetBlock(p.X,p.Y,p.Z));
                    if(world.RemoveHarvestedBlock(p,items,count))
                    {for(int i=0;i<count;i++)items.Spawn(loot[i],1,world.Center(p));}
                    else Schedule(_decay,_leafQueue,key,5);
                }
            }
        }
    }
    public VegetationState Capture()
    {
        // Bulk chunk restoration is used by loaders/fixtures; never serialize stale ownership.
        var stale=new List<Point3>();
        foreach(var pair in _naturalByChunk)
        {
            var bucket=pair.Value;
            if(bucket.Compact!=null)
            {
                for(int i=0;i<bucket.Compact.Length;i++){Point3 p=bucket.Compact[i];if(!WoodContent.IsLeaves(world.GetBlock(p.X,p.Y,p.Z)))stale.Add(p);}
            }
            else if(bucket.Set!=null)
            {
                foreach(Point3 p in bucket.Set)if(!WoodContent.IsLeaves(world.GetBlock(p.X,p.Y,p.Z)))stale.Add(p);
            }
        }
        foreach(Point3 p in stale)RemoveNatural(p);
        foreach(Point3 key in new List<Point3>(_decay.Keys))if(!IsNatural(key))_decay.Remove(key);
        foreach(Point3 key in new List<Point3>(_saplings.Keys)){Point3 p=key;if(!WoodContent.IsSapling(world.GetBlock(p.X,p.Y,p.Z))&&world.GetBlock(p.X,p.Y,p.Z)!=CoastalContent.Sugarcane&&world.GetBlock(p.X,p.Y,p.Z)!=DesertFloraContent.PricklyPear)_saplings.Remove(key);}
        int[] leaves=new int[_naturalCount];int leafIndex=0;
        foreach(var bucket in _naturalByChunk.Values)
        {
            if(bucket.Compact!=null){for(int i=0;i<bucket.Compact.Length;i++)leaves[leafIndex++]=Key(bucket.Compact[i]);}
            else if(bucket.Set!=null){foreach(var cell in bucket.Set)leaves[leafIndex++]=Key(cell);}
        }
        Array.Sort(leaves);
        VegetationTimer[] Timers(Dictionary<Point3,double> entries)
        {var result=new VegetationTimer[entries.Count];int i=0;foreach(var pair in entries)result[i++]=new(Key(pair.Key),Math.Max(0,pair.Value-_time));Array.Sort(result,(a,b)=>a.Cell.CompareTo(b.Cell));return result;}
        return new(leaves,Timers(_decay),Timers(_saplings));
    }
    public void Restore(VegetationState state)
    {
        foreach(int key in state.NaturalLeaves)
        {Point3 p=Cell(key);if(key<0 || key>=world.BlockCount || !WoodContent.IsLeaves(world.GetBlock(p.X,p.Y,p.Z)) || !MarkNatural(p))throw new InvalidDataException("Invalid natural leaf provenance.");}
        RestoreTimers(state.Decay,_decay,_leafQueue,false);RestoreTimers(state.Saplings,_saplings,_growthQueue,true);
        void RestoreTimers(VegetationTimer[] timers,Dictionary<Point3,double> deadlines,PriorityQueue<Point3,double> queue,bool growth)
        {
            foreach(var timer in timers)
            {
                Point3 p=Cell(timer.Cell);
                if(timer.Cell<0 || timer.Cell>=world.BlockCount || !double.IsFinite(timer.Remaining) || timer.Remaining<0 || timer.Remaining>(growth?MaximumGrowth:MaximumDecay)
                    || (growth?!WoodContent.IsSapling(world.GetBlock(p.X,p.Y,p.Z))&&world.GetBlock(p.X,p.Y,p.Z)!=CoastalContent.Sugarcane&&world.GetBlock(p.X,p.Y,p.Z)!=DesertFloraContent.PricklyPear:!IsNatural(p)) || deadlines.ContainsKey(p))throw new InvalidDataException("Invalid vegetation timer.");
                Schedule(deadlines,queue,p,timer.Remaining);
            }
        }
    }
    internal void PricklyPearChanged(Point3 p)
    {
        if(world.GetBlock(p.X,p.Y,p.Z)!=DesertFloraContent.PricklyPear || DesertFloraContent.IsFruiting(world,p)){_saplings.Remove(p);return;}
        if(!_saplings.ContainsKey(p)&&CanPlant)Schedule(_saplings,_growthQueue,p,DesertFloraContent.PricklyPearMinimumGrowth+_random.NextDouble()*(DesertFloraContent.PricklyPearMaximumGrowth-DesertFloraContent.PricklyPearMinimumGrowth));
    }
}

public static class LeafLoot
{
    public static int Roll(Random random,Span<ItemId> output,BlockType leaves=BlockType.Leaves)
    {
        int count=0;if(random.NextDouble()<.05)output[count++]=WoodContent.SaplingForLeaves(leaves);
        if(random.NextDouble()<.02)output[count++]=Items.Stick;
        if(random.NextDouble()<.005)output[count++]=Items.Apple;
        return count;
    }
}
