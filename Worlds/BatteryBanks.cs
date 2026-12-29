using System;
using System.Collections.Generic;
using System.Linq;
namespace MDSM.Worlds;

// Two-terminal battery circuits are reduced only when electrical topology changes.
// Utility buses/allocator remain the existing network; each valid bank owns its
// physical cells once and exposes one storage endpoint at its output panel.
public sealed partial class ElectricalNetwork
{
    private readonly HashSet<int> _storageLeadBuses=new();
    private const int MaximumBankBatteries=256;
    private readonly Dictionary<Point3,BatteryBank> _banks=new();
    private BlockContainer[] _bankCells=Array.Empty<BlockContainer>();
    public BatteryBank BankAt(Point3 panel)=>_dirty?null:_banks.GetValueOrDefault(panel);
    public sealed class BatteryBank
    {
        private readonly BatteryTree _tree;
        private readonly BlockContainer[] _cells;
        internal BatteryBank(string status,BlockContainer[] cells,BatteryTree tree=null){Status=status;_cells=cells;_tree=tree;}
        public string Status {get;}
        public bool Ready=>_tree!=null;
        public int Count=>_cells.Length;
        public double EnergyWh=>_cells.Sum(c=>c.EnergyWh);
        public double CapacityWh=>(_tree?.CapacityUnits??0)*IndustrialBalance.Capacity;
        public double OutputWatts=>(_tree?.FlowUnits??0)*IndustrialBalance.Positive(IndustrialBalance.BatteryDischargeWatts,4000);
        public double ChargeWatts=>(_tree?.FlowUnits??0)*IndustrialBalance.Positive(IndustrialBalance.BatteryChargeWatts,2000);
        public double FlowWatts {get;internal set;}
        internal double Limit(double seconds,bool charge)
        {
            if(_tree==null)return 0;
            double physical=_tree.Limit(seconds,charge);
            return charge?Math.Min(physical,Math.Max(0,CapacityWh-EnergyWh)*3600/seconds):physical;
        }
        internal void Transfer(double watts,double seconds){FlowWatts=watts;if(watts!=0)_tree.Transfer(Math.Abs(watts),seconds,watts>0);}
    }
    internal sealed class BatteryTree
    {
        private readonly BlockContainer _cell;
        private readonly BatteryTree[] _children;
        private readonly bool _series;
        internal readonly double CapacityUnits,FlowUnits;
        internal BatteryTree(BlockContainer cell){_cell=cell;CapacityUnits=FlowUnits=1;}
        internal BatteryTree(bool series,params BatteryTree[] children)
        {
            _series=series;_children=children.SelectMany(c=>c._children!=null&&c._series==series?c._children:new[]{c}).ToArray();
            CapacityUnits=series?_children.Min(c=>c.CapacityUnits):_children.Sum(c=>c.CapacityUnits);
            FlowUnits=series?_children.Sum(c=>c.FlowUnits):_children.Min(c=>c.FlowUnits);
        }
        internal double Limit(double seconds,bool charge)
        {
            if(_cell!=null)return charge?_cell.ChargeLimit(seconds):_cell.DischargeLimit(seconds);
            double rated=FlowUnits*IndustrialBalance.Positive(charge?IndustrialBalance.BatteryChargeWatts:IndustrialBalance.BatteryDischargeWatts,charge?2000:4000);
            return Math.Min(rated,_children.Sum(c=>c.Limit(seconds,charge)));
        }
        internal void Transfer(double watts,double seconds,bool charge)
        {
            if(_cell!=null){_cell.BatteryFlow(charge?watts:-watts,seconds);return;}
            // Evaluate all branch limits once before any charge mutation. Physical
            // members never overlap, so every leaf receives one transaction.
            var weights=new double[_children.Length];
            double total=0;
            for(int i=0;i<_children.Length;i++){double w=_children[i].Limit(seconds,charge);weights[i]=w;total+=w;}
            if(total<=0)return;
            for(int i=0;i<_children.Length;i++)if(weights[i]>0)_children[i].Transfer(watts*weights[i]/total,seconds,charge);
        }
    }
    private sealed record BatteryEdge(Point3 Cell,int From,int To);
    private sealed record BatteryGroup(int From,int To,BatteryTree Tree);
    private void BuildBanks()
    {
        _storageLeadBuses.Clear();_banks.Clear();_bankCells=_nodes.Where(n=>n.Value==IndustrialContent.Battery).Select(n=>world.Containers.Get(n.Key)).ToArray();
        var forbidden=new HashSet<int>();var unknown=new HashSet<int>();
        foreach(var n in _nodes){
            if(!_busAt.TryGetValue(n.Key,out int bus))continue;
            if(n.Value!=BlockType.CopperWire)forbidden.Add(bus);
            else foreach(var d in Directions){var p=n.Key+d;if(_consumers.ContainsKey(p))forbidden.Add(bus);if(world.IsInfinite&&p.Y>=0&&p.Y<World.Height&&!world.IsLoaded(p))unknown.Add(bus);}
        }
        foreach(var load in _loads)if(_busAt.TryGetValue(load.Cell,out int bus))forbidden.Add(bus);
        foreach(var gate in _gates){forbidden.Add(gate.Input);forbidden.Add(gate.Output);}
        int WirePort(Point3 p,Point3 direction)
        {
            var n=p+direction;
            return world.IsLoaded(n)&&world.GetBlock(n.X,n.Y,n.Z)==BlockType.CopperWire&&_busAt.TryGetValue(n,out int bus)?bus:-1;
        }
        var edges=new List<BatteryEdge>();var incident=new Dictionary<int,List<int>>();
        foreach(var n in _nodes.Where(n=>n.Value==IndustrialContent.Battery)){
            var front=Front(n.Key);var edge=new BatteryEdge(n.Key,WirePort(n.Key,new(-front.X,0,-front.Z)),WirePort(n.Key,front));int index=edges.Count;edges.Add(edge);
            foreach(int bus in new[]{edge.From,edge.To}.Where(b=>b>=0).Distinct()){if(!incident.TryGetValue(bus,out var list))incident[bus]=list=new();list.Add(index);}
        }
        var panels=_nodes.Where(n=>n.Value==IndustrialContent.BatteryPanel).Select(n=>{var d=Front(n.Key);return (Cell:n.Key,Negative:WirePort(n.Key,new(-d.X,0,-d.Z)),Positive:WirePort(n.Key,d));}).ToArray();
        foreach(var e in edges){if(e.From>=0)_storageLeadBuses.Add(e.From);if(e.To>=0)_storageLeadBuses.Add(e.To);}
        foreach(var p in panels){if(p.Positive>=0)_storageLeadBuses.Add(p.Positive);if(p.Negative>=0)_storageLeadBuses.Add(p.Negative);}
        foreach(var panel in panels){
            var buses=new HashSet<int>();var members=new HashSet<int>();var queue=new Queue<int>();
            if(panel.Negative>=0)queue.Enqueue(panel.Negative);else if(panel.Positive>=0)queue.Enqueue(panel.Positive);
            while(queue.TryDequeue(out int bus)){
                if(!buses.Add(bus)||!incident.TryGetValue(bus,out var joined))continue;
                foreach(int index in joined)if(members.Add(index)){var e=edges[index];if(e.From>=0)queue.Enqueue(e.From);if(e.To>=0)queue.Enqueue(e.To);}
            }
            var cells=members.OrderBy(i=>i).Select(i=>world.Containers.Get(edges[i].Cell)).ToArray();
            void Invalid(string status)=>_banks[panel.Cell]=new(status,cells);
            if(MDSM.Gameplay.DepthHeatSystem.IsHeatedDepth(panel.Cell.Y)||cells.Any(c=>MDSM.Gameplay.DepthHeatSystem.IsHeatedDepth(c.Cell.Y))){Invalid(MDSM.Gameplay.DepthHeatSystem.OverheatedStatus);continue;}
            if(panel.Negative<0||panel.Positive<0){Invalid("OPEN CIRCUIT");continue;}
            if(panel.Negative==panel.Positive||members.Any(i=>edges[i].From==edges[i].To)){Invalid("SHORTED");continue;}
            if(panels.Count(p=>buses.Contains(p.Positive)||buses.Contains(p.Negative))>1){Invalid("MULTIPLE PANELS");continue;}
            if(buses.Overlaps(forbidden)){Invalid("LEADS TOUCH GRID");continue;}
            if(buses.Overlaps(unknown)){Invalid("WAITING FOR CHUNKS");continue;}
            if(cells.Length==0||!buses.Contains(panel.Positive)||members.Any(i=>edges[i].From<0||edges[i].To<0)){Invalid("OPEN CIRCUIT");continue;}
            if(cells.Length>MaximumBankBatteries){Invalid("BANK TOO LARGE");continue;}
            var groups=members.Select(i=>new BatteryGroup(edges[i].From,edges[i].To,new(world.Containers.Get(edges[i].Cell)))).ToList();
            bool changed=true;
            while(changed){
                changed=false;
                var parallel=groups.GroupBy(g=>(g.From,g.To)).FirstOrDefault(g=>g.Count()>1);
                if(parallel!=null){var set=parallel.ToArray();foreach(var g in set)groups.Remove(g);groups.Add(new(set[0].From,set[0].To,new(false,set.Select(g=>g.Tree).ToArray())));changed=true;continue;}
                foreach(int middle in groups.SelectMany(g=>new[]{g.From,g.To}).Distinct().ToArray()){
                    if(middle==panel.Negative||middle==panel.Positive)continue;
                    var input=groups.Where(g=>g.To==middle).ToArray();var output=groups.Where(g=>g.From==middle).ToArray();
                    if(input.Length!=1||output.Length!=1||ReferenceEquals(input[0],output[0]))continue;
                    var a=input[0];var b=output[0];if(a.From==b.To)break;
                    groups.Remove(a);groups.Remove(b);groups.Add(new(a.From,b.To,new(true,a.Tree,b.Tree)));changed=true;break;
                }
            }
            if(groups.Count!=1||groups[0].From!=panel.Negative||groups[0].To!=panel.Positive){Invalid("POLARITY OR BRANCH");continue;}
            _banks[panel.Cell]=new("READY",cells,groups[0].Tree);
            _buses[_busAt[panel.Cell]].BatteryOutput=true;
        }
    }
}
