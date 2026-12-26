using System;
using System.Collections.Generic;
using System.Linq;

namespace MDSM.Worlds;

/// <summary>Proportional, progressively filled allocation over unique sources and
/// consumers. A residual min-cut freezes bottlenecked loads while other circuits
/// continue filling. Parallel routes never multiply either supply or demand.</summary>
internal static class ElectricalAllocation
{
    internal sealed record Result(double[] Delivered,double[] Used);
    internal static Result Solve(double[] production,int[][] reachable,double[] requested)
    {
        var delivered=new double[requested.Length];var active=requested.Select(w=>w>0).ToArray();
        if(!active.Contains(true)||production.All(w=>w<=0))return new(delivered,new double[production.Length]);
        var f=new Flow(2+production.Length+requested.Length,production.Length,requested.Length);
        var full=Build(1);
        if(full.Satisfied)
            return new(full.Demand.Select(e=>full.UsedOf(e)).ToArray(),full.Supply.Select(e=>full.UsedOf(e)).ToArray());
        for(int round=0;round<=requested.Length;round++)
        {
            double lo=0,hi=1;
            for(int step=0;step<36;step++)
            {
                double ratio=(lo+hi)/2;var trial=Build(ratio);
                if(trial.Satisfied)lo=ratio;else hi=ratio;
            }
            for(int i=0;i<requested.Length;i++)if(active[i])delivered[i]=requested[i]*lo;
            if(lo>1-1e-8||!active.Contains(true))break;
            var cut=Build(Math.Min(1,lo+1e-6));var fromSource=cut.Reachable();bool frozen=false;
            for(int i=0;i<requested.Length;i++)if(active[i]&&!fromSource[1+production.Length+i]){active[i]=false;frozen=true;}
            if(!frozen)break;
        }
        var final=Build(0);
        var used=new double[production.Length];for(int i=0;i<used.Length;i++)used[i]=production[i]-final.RemainingOf(final.Supply[i]);
        // Read actual sink flows, avoiding even numerical creation of a watt.
        for(int i=0;i<delivered.Length;i++)delivered[i]=final.UsedOf(final.Demand[i]);
        return new(delivered,used);

        Flow Build(double ratio)
        {
            f.Reset();
            for(int i=0;i<production.Length;i++)
            {
                f.Supply[i]=f.Add(0,1+i,production[i]);
                foreach(int load in reachable[i])f.Add(1+i,1+production.Length+load,1e20);
            }
            for(int i=0;i<requested.Length;i++)
            {
                double demand=active[i]?Math.Max(delivered[i],requested[i]*ratio):delivered[i];
                f.Demand[i]=f.Add(1+production.Length+i,f.Sink,demand);f.Required+=demand;
            }
            f.Run();return f;
        }
    }
    private struct Edge(int to,int reverse,double capacity)
    {public readonly int To=to,Reverse=reverse;public readonly double Initial=capacity;public double Remaining=capacity;}
    private sealed class Flow
    {
        private readonly List<Edge>[] _edges;
        private readonly int[] _level,_next,_queue;
        private readonly bool[] _seen;
        public readonly EdgeRef[] Supply,Demand;
        public readonly int Sink;
        public double Required,Total;
        public bool Satisfied=>Total+1e-7>=Required;
        public readonly struct EdgeRef(int from,int index){public readonly int From=from,Index=index;}
        public Flow(int count,int sources,int loads)
        {
            Sink=count-1;_edges=new List<Edge>[count];for(int i=0;i<count;i++)_edges[i]=new();
            _level=new int[count];_next=new int[count];_queue=new int[count];_seen=new bool[count];
            Supply=new EdgeRef[sources];Demand=new EdgeRef[loads];
        }
        public void Reset()
        {
            for(int i=0;i<_edges.Length;i++)_edges[i].Clear();
            Required=0;Total=0;
        }
        public EdgeRef Add(int from,int to,double capacity)
        {
            int fromIdx=_edges[from].Count,toIdx=_edges[to].Count;
            _edges[from].Add(new Edge(to,toIdx,capacity));
            _edges[to].Add(new Edge(from,fromIdx,0));
            return new EdgeRef(from,fromIdx);
        }
        public double RemainingOf(EdgeRef r)=>_edges[r.From][r.Index].Remaining;
        public double UsedOf(EdgeRef r)=>_edges[r.From][r.Index].Initial-_edges[r.From][r.Index].Remaining;
        public bool[] Reachable()
        {
            Array.Clear(_seen);int head=0,tail=0;_queue[tail++]=0;_seen[0]=true;
            while(head<tail)foreach(var e in _edges[_queue[head++]])if(e.Remaining>1e-8&&!_seen[e.To]){_seen[e.To]=true;_queue[tail++]=e.To;}
            return _seen;
        }
        public void Run()
        {
            while(true)
            {
                Array.Fill(_level,-1);int head=0,tail=0;_queue[tail++]=0;_level[0]=0;
                while(head<tail)
                {
                    int from=_queue[head++];foreach(var e in _edges[from])if(e.Remaining>1e-8&&_level[e.To]<0){_level[e.To]=_level[from]+1;_queue[tail++]=e.To;}
                }
                if(_level[Sink]<0)return;Array.Clear(_next);
                double pushed;while((pushed=Push(0,1e20))>1e-8)Total+=pushed;
            }
        }
        private double Push(int from,double amount)
        {
            if(from==Sink)return amount;
            var list=_edges[from];
            for(;_next[from]<list.Count;_next[from]++)
            {
                int idx=_next[from];
                var e=list[idx];if(e.Remaining<=1e-8||_level[e.To]!=_level[from]+1)continue;
                double pushed=Push(e.To,Math.Min(amount,e.Remaining));if(pushed<=1e-8)continue;
                e.Remaining-=pushed;list[idx]=e;
                var revList=_edges[e.To];var rev=revList[e.Reverse];rev.Remaining+=pushed;revList[e.Reverse]=rev;
                return pushed;
            }
            return 0;
        }
    }
}
