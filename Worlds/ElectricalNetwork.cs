using System;
using System.Collections.Generic;
using System.Linq;
using MDSM.Audio;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds;

/// <summary>Implement on a real machine; register while its owning chunk is resident.
/// Requests are watts. ReceivePower is called at the electrical cadence, including zero
/// after disconnection. Machines must scale their work by delivered/requested watts.</summary>
public interface IElectricalConsumer
{
    Point3 Cell { get; }
    double RequestedWatts { get; }
    double MinimumWatts=>0;
    bool HouseholdCompatible=>false;
    void ReceivePower(double watts, double elapsedSeconds);
}

public readonly record struct ElectricalStatistics(double Production, double Requested, double Consumption,
    double Available, int Sources, int Outputs, int Consumers, int Attached = 0);

/// <summary>Main-thread, resident-only topology. Edits/publication invalidate the cached
/// graph; a quiet world never scans terrain. Gates have separate rear and front ports,
/// so cycles and parallel paths cannot manufacture another copy of a source.</summary>
public sealed partial class ElectricalNetwork(World world)
{
    public static readonly Point3[] Directions = { new(-1,0,0),new(1,0,0),new(0,-1,0),new(0,1,0),new(0,0,-1),new(0,0,1) };
    private readonly Dictionary<Point3, BlockType> _nodes = new();
    private readonly Dictionary<ChunkAddress, HashSet<Point3>> _chunks = new();
    private readonly Dictionary<Point3, IElectricalConsumer> _consumers = new();
    private HashSet<Point3> _meshConsumerPorts,_meshHouseholdPorts;
    private readonly Dictionary<Point3, ElectricalStatistics> _statistics = new();
    private readonly Dictionary<Point3, bool> _sky = new();
    private readonly Dictionary<(long X,long Z), HashSet<Point3>> _solarColumns = new();
    private readonly List<Bus> _buses = new();
    private readonly List<Gate> _gates = new();
    private readonly Dictionary<Point3, int> _busAt = new();
    private readonly Dictionary<Point3,int> _houseAt=new();
    private readonly Dictionary<Point3, int> _gateAt = new();
    private readonly List<Source> _sources = new();
    private readonly Dictionary<int,int[]> _busSources = new();
    private readonly List<(Point3 Cell,int Bus)> _accessPanels = new();
    private IElectricalConsumer[] _loads = Array.Empty<IElectricalConsumer>();
    private bool _dirty = true;
    private double _elapsed;
    private ChunkAddress? _center;
    public int TopologyBuilds { get; private set; }
    public int ResidentNodeCount => _nodes.Count;
    private sealed class Bus
    {
        public readonly List<int> Outgoing = new();
        public bool Access;
        public bool Enabled=true;
        public bool BatteryOutput;
    }
    private sealed class Gate(Point3 cell, int input, int output, bool enabled, bool isSwitch,bool adapter=false)
    {
        public readonly Point3 Cell=cell;
        public readonly int Input=input, Output=output;
        public readonly bool Enabled=enabled, IsSwitch=isSwitch, Adapter=adapter;
        public bool Distributes=>!IsSwitch&&!Adapter;
        public readonly HashSet<int> Allowed=new();
        public readonly HashSet<int> Downstream=new();
        public int[] Producers=Array.Empty<int>();
    }
    private sealed class Source(Point3 cell, int bus, int[] reachable, HashSet<int> gates)
    {
        public readonly Point3 Cell=cell;
        public readonly int Bus=bus;
        public readonly int[] Reachable=reachable;
        public readonly HashSet<int> Gates=gates;
        public double Watts;
    }
    public static bool IsBlock(BlockType b) => b is >= BlockType.CopperWire and <= BlockType.PowerSwitch || b==IndustrialContent.Axle||IndustrialContent.Storage(b)||b==HouseholdElectrical.Outlet||b==HouseholdElectrical.Cable||b==HouseholdElectrical.LightSwitch;
    public static bool IsGate(BlockType b) => b is BlockType.OutputPanel or BlockType.PowerSwitch;
    public ElectricalStatistics Statistics(Point3 cell) => _statistics.GetValueOrDefault(cell);
    internal void CopyConsumerGeometry(ElectricalNetwork source,Point3 origin)
    {
        if(source._consumers.Count==0)return;
        _meshConsumerPorts=new();_meshHouseholdPorts=new();
        foreach(var c in source._consumers.Values)if(c.Cell.X>=origin.X-16&&c.Cell.X<origin.X+32&&c.Cell.Z>=origin.Z-16&&c.Cell.Z<origin.Z+32){var p=new Point3(c.Cell.X-origin.X,c.Cell.Y,c.Cell.Z-origin.Z);_meshConsumerPorts.Add(p);if(c.HouseholdCompatible)_meshHouseholdPorts.Add(p);}
    }
    internal void Invalidate() => _dirty=true;
    public void Register(IElectricalConsumer consumer)
    {
        ArgumentNullException.ThrowIfNull(consumer);
        if(!world.IsLoaded(consumer.Cell))throw new InvalidOperationException("Electrical consumers require a resident owner chunk.");
        if(!_consumers.TryAdd(consumer.Cell,consumer))throw new InvalidOperationException("Duplicate electrical consumer.");
        _dirty=true;
    }
    public void Unregister(IElectricalConsumer consumer)
    {
        if(_consumers.TryGetValue(consumer.Cell,out var found)&&ReferenceEquals(found,consumer))
        {_consumers.Remove(consumer.Cell);consumer.ReceivePower(0,0);_dirty=true;}
    }
    internal void Changed(Point3 cell, BlockType before, BlockType after)
    {
        if(_solarColumns.TryGetValue((cell.X,cell.Z),out var column))foreach(var solar in column)_sky.Remove(solar);
        if(IsBlock(before))Remove(cell);
        if(IsBlock(after))Add(cell,after);
        if(_consumers.Remove(cell,out var removed)){removed.ReceivePower(0,0);_dirty=true;}
        if(HouseholdElectrical.IsFixture(after))Register(new HouseholdPower.Fixture(world,cell,after));
        // An outlet bridge depends on its mounting wall as well as its terminals.
        foreach(var d in Directions)if(_nodes.GetValueOrDefault(cell+d)==HouseholdElectrical.Outlet){_dirty=true;break;}
    }
    private void Add(Point3 cell,BlockType block)
    {
        _nodes[cell]=block;
        var address=ChunkAddress.At(cell.X,cell.Z);
        if(!_chunks.TryGetValue(address,out var cells))_chunks[address]=cells=new();
        cells.Add(cell);
        if(block==BlockType.SolarPanel)
        {
            if(!_solarColumns.TryGetValue((cell.X,cell.Z),out var column))_solarColumns[(cell.X,cell.Z)]=column=new();
            column.Add(cell);
        }
        _dirty=true;
    }
    private void Remove(Point3 cell)
    {
        _nodes.Remove(cell);_statistics.Remove(cell);_sky.Remove(cell);
        var address=ChunkAddress.At(cell.X,cell.Z);
        if(_chunks.TryGetValue(address,out var cells)&&cells.Remove(cell)&&cells.Count==0)_chunks.Remove(address);
        if(_solarColumns.TryGetValue((cell.X,cell.Z),out var column)&&column.Remove(cell)&&column.Count==0)_solarColumns.Remove((cell.X,cell.Z));
        _dirty=true;
    }
    internal void Publish(Chunk chunk)
    {
        world.Industry.Publish(chunk);
        // Reject ordinary terrain from its small palettes; inspect cells only in chunks
        // containing player-built electrical blocks. Never scan chunks on a tick.
        if(!chunk.Storage.ContainsTypeRange((int)BlockType.CopperWire,(int)BlockType.ElectricCooker)&&!chunk.Storage.ContainsTypeRange((int)HouseholdElectrical.Bulb,(int)HouseholdElectrical.LightSwitch)&&!chunk.Storage.ContainsTypeRange((int)IndustrialContent.Axle,(int)IndustrialContent.BatteryPanel))return;
        for(int y=0;y<World.Height;y++)for(int z=0;z<16;z++)for(int x=0;x<16;x++)
        {var b=chunk.GetBlock(x,y,z);if(IsBlock(b))Add(new(chunk.OriginX+x,y,chunk.OriginZ+z),b);else if(AdvancedProcessing.Machine(b))world.Containers.Get(new(chunk.OriginX+x,y,chunk.OriginZ+z));else if(HouseholdElectrical.IsFixture(b)){var p=new Point3(chunk.OriginX+x,y,chunk.OriginZ+z);if(!_consumers.ContainsKey(p))Register(new HouseholdPower.Fixture(world,p,b));}}
    }
    internal void PublishSection(CubicSection section)
    {
        if (section == null) return;
        var storage = section.Storage;
        if (!storage.ContainsTypeRange((int)BlockType.CopperWire, (int)BlockType.ElectricCooker)
            && !storage.ContainsTypeRange((int)HouseholdElectrical.Bulb, (int)HouseholdElectrical.LightSwitch)
            && !storage.ContainsTypeRange((int)IndustrialContent.Axle, (int)IndustrialContent.BatteryPanel))
            return;
        for (int ly = 0; ly < 16; ly++)
        for (int lz = 0; lz < 16; lz++)
        for (int lx = 0; lx < 16; lx++)
        {
            var b = storage.TypeAt(SectionCoord.LocalIndex(lx, ly, lz));
            var p = new Point3(section.OriginX + lx, section.OriginY + ly, section.OriginZ + lz);
            if (IsBlock(b)) Add(p, b);
            else if (AdvancedProcessing.Machine(b)) world.Containers.Get(p);
            else if (HouseholdElectrical.IsFixture(b) && !_consumers.ContainsKey(p)) Register(new HouseholdPower.Fixture(world, p, b));
        }
    }
    internal void DetachSection(SectionCoord coord)
    {
        var address = coord.Column;
        if (_chunks.TryGetValue(address, out var cells))
        {
            List<Point3> remove = null;
            foreach (var p in cells)
                if (ChunkGameplay.OwnsSection(coord, p)) (remove ??= new()).Add(p);
            if (remove != null)
                foreach (var p in remove) Remove(p);
        }
        List<IElectricalConsumer> removeConsumers = null;
        foreach (var pair in _consumers)
            if (ChunkGameplay.OwnsSection(coord, pair.Key)) (removeConsumers ??= new()).Add(pair.Value);
        if (removeConsumers != null)
            foreach (var c in removeConsumers) Unregister(c);
    }
    internal void Detach(ChunkAddress address)
    {
        world.Industry.Detach(address);
        if(_chunks.TryGetValue(address,out var cells))foreach(var p in cells.ToArray())Remove(p);
        foreach(var pair in _consumers.Where(p=>ChunkAddress.At(p.Key.X,p.Key.Z)==address).ToArray())Unregister(pair.Value);
    }
    internal bool Connects(Point3 cell, Point3 side)
    {
        var b=world.GetBlock(cell.X,cell.Y,cell.Z);
        if(IndustrialContent.Storage(b)){var front=Front(cell);return side==front||side==new Point3(-front.X,0,-front.Z)||b==IndustrialContent.BatteryPanel&&side.Y!=0;}
        if(b==HouseholdElectrical.Cable||b==HouseholdElectrical.LightSwitch)return false;
        if(IsGate(b))
        {var front=Front(cell);return side==front||side==new Point3(-front.X,0,-front.Z);}
        return b!=HouseholdElectrical.Cable&&b!=HouseholdElectrical.LightSwitch&&(IsBlock(b)||_consumers.ContainsKey(cell)||_meshConsumerPorts?.Contains(cell)==true);
    }
    private bool UtilityConnects(Point3 p,Point3 side)
    {
        var b=world.GetBlock(p.X,p.Y,p.Z);
        return b!=IndustrialContent.Battery&&(b!=IndustrialContent.BatteryPanel||side.Y!=0)&&Connects(p,side);
    }
    private void Rebuild()
    {
        _dirty=false;TopologyBuilds++;_buses.Clear();_gates.Clear();_busAt.Clear();_houseAt.Clear();_gateAt.Clear();_sources.Clear();_statistics.Clear();_busSources.Clear();_accessPanels.Clear();
        _loads=_consumers.Values.Where(LoadActive).OrderBy(c=>c.Cell.X).ThenBy(c=>c.Cell.Y).ThenBy(c=>c.Cell.Z).ToArray();
        var cells=new HashSet<Point3>(_nodes.Where(p=>!IsGate(p.Value)&&p.Value!=IndustrialContent.Battery&&p.Value!=HouseholdElectrical.Cable&&p.Value!=HouseholdElectrical.LightSwitch&&world.IsLoaded(p.Key)).Select(p=>p.Key));
        foreach(var load in _loads)cells.Add(load.Cell);
        var house=new HashSet<Point3>(_nodes.Where(p=>(p.Value==HouseholdElectrical.Cable||p.Value==HouseholdElectrical.Outlet||p.Value==HouseholdElectrical.LightSwitch)&&world.IsLoaded(p.Key)).Select(p=>p.Key));
        foreach(var load in _loads)if(load.HouseholdCompatible)house.Add(load.Cell);
        BuildBuses(cells,_busAt,false);BuildBuses(house,_houseAt,true);
        void BuildBuses(HashSet<Point3> members,Dictionary<Point3,int> map,bool domestic)
        {
            var bridges=new Dictionary<Point3,List<Point3>>();
            foreach(var terminal in members){
                var b=world.GetBlock(terminal.X,terminal.Y,terminal.Z);
                if(b!=HouseholdElectrical.Outlet&&!HouseholdElectrical.IsFixture(b)&&!(domestic&&(b==HouseholdElectrical.Cable||b==HouseholdElectrical.LightSwitch)))continue;
                var mount=HouseholdElectrical.Mount(world,terminal);var wall=terminal+mount;var rear=wall+mount;
                if(!HouseholdElectrical.BridgeSupport(world.GetBlock(wall.X,wall.Y,wall.Z))||!members.Contains(rear))continue;
                Link(terminal,rear);Link(rear,terminal);
            }
            void Link(Point3 a,Point3 b){if(!bridges.TryGetValue(a,out var links))bridges[a]=links=new();links.Add(b);}
            var queue=new Queue<Point3>();
            Span<Point3> neighbors=stackalloc Point3[10];
            foreach(var start in members){
                if(map.ContainsKey(start))continue;int index=_buses.Count;var bus=new Bus();_buses.Add(bus);map[start]=index;queue.Enqueue(start);
                while(queue.TryDequeue(out var p)){
                    if(!domestic&&_nodes.GetValueOrDefault(p)==BlockType.AccessPanel)bus.Access=true;
                    if(domestic){
                        if(_nodes.GetValueOrDefault(p)==HouseholdElectrical.LightSwitch&&world.Structure(p).Open)bus.Enabled=false;
                        int count=HouseholdConnections.Neighbors(world,p,neighbors);for(int i=0;i<count;i++){var n=neighbors[i];if(members.Contains(n)&&map.TryAdd(n,index))queue.Enqueue(n);}
                    }else foreach(var d in Directions){var n=p+d;if(members.Contains(n)&&UtilityConnects(p,d)&&UtilityConnects(n,new(-d.X,-d.Y,-d.Z))&&map.TryAdd(n,index))queue.Enqueue(n);}
                    if(bridges.TryGetValue(p,out var links))foreach(var n in links)if(members.Contains(n)&&map.TryAdd(n,index))queue.Enqueue(n);
                }
            }
        }
        // Each gate owns two separate vertices, including when gates touch directly.
        var port=new Dictionary<(Point3, bool),int>();
        foreach(var pair in _nodes.Where(p=>IsGate(p.Value)&&world.IsLoaded(p.Key)))
        {
            int input=_buses.Count;_buses.Add(new());int output=_buses.Count;_buses.Add(new());
            port[(pair.Key,false)]=input;port[(pair.Key,true)]=output;
            _gateAt[pair.Key]=_gates.Count;
            _gates.Add(new(pair.Key,input,output,!world.Structure(pair.Key).Open,pair.Value==BlockType.PowerSwitch));
        }
        var joins=new List<int>[_buses.Count];for(int i=0;i<joins.Length;i++)joins[i]=new();
        foreach(var gate in _gates)
        {
            var front=Front(gate.Cell);
            Join(gate.Input,new(-front.X,0,-front.Z));Join(gate.Output,front);
            void Join(int from,Point3 d)
            {
                var n=gate.Cell+d;int to;
                if(!_busAt.TryGetValue(n,out to))
                {
                    if(!_gateAt.ContainsKey(n))return;
                    var nf=Front(n);
                    var toward=new Point3(-d.X,0,-d.Z);
                    if(toward!=nf && toward!=new Point3(-nf.X,0,-nf.Z))return;
                    to=port[(n,toward==nf)];
                }
                joins[from].Add(to);joins[to].Add(from);
            }
        }
        // Collapse undirected port joins; directed gate traversal remains separate.
        var parent=Enumerable.Range(0,_buses.Count).ToArray();
        int Root(int n){while(parent[n]!=n){parent[n]=parent[parent[n]];n=parent[n];}return n;}
        for(int i=0;i<joins.Length;i++)foreach(int j in joins[i])parent[Root(j)]=Root(i);
        foreach(var p in _busAt.Keys.ToArray())_busAt[p]=Root(_busAt[p]);
        foreach(var p in _houseAt.Keys.ToArray())_houseAt[p]=Root(_houseAt[p]);
        for(int i=0;i<_buses.Count;i++)if(Root(i)!=i)_buses[Root(i)].Access|=_buses[i].Access;
        for(int i=0;i<_gates.Count;i++)
        {
            var old=_gates[i];_gates[i]=new(old.Cell,Root(old.Input),Root(old.Output),old.Enabled,old.IsSwitch,old.Adapter);
            _buses[Root(old.Input)].Outgoing.Add(i);
        }
        // Outlets are one-way domain adapters. Household power cannot backfeed
        // utility buses, and utility-powered fixtures never energize attached cable.
        foreach(var p in _nodes.Where(p=>p.Value==HouseholdElectrical.Outlet).Select(p=>p.Key))if(_busAt.TryGetValue(p,out int input)&&_houseAt.TryGetValue(p,out int output)){
            int index=_gates.Count;_gates.Add(new(p,input,output,true,false,adapter:true));_buses[input].Outgoing.Add(index);
        }
        foreach(var gate in _gates)
        {
            var buses=Reach(gate.Output,false,-1,out _);
            for(int i=0;i<_loads.Length;i++)if(HasLoad(buses,i))gate.Downstream.Add(i);
            if(gate.IsSwitch)foreach(int i in gate.Downstream.OrderBy(i=>i).Take(ElectricalBalance.SwitchMachineLimit))gate.Allowed.Add(i);
        }
        BuildBanks();
        foreach(var pair in _nodes.Where(p=>p.Value is BlockType.SolarPanel or BlockType.CoalGenerator||p.Value==IndustrialContent.BatteryPanel||p.Value==IndustrialContent.Axle))
        {
            if(!_busAt.TryGetValue(pair.Key,out int bus))continue;
            var reachable=new List<int>();var gates=new HashSet<int>();
            for(int i=0;i<_loads.Length;i++)
            {
                var powered=Reach(bus,pair.Value!=IndustrialContent.BatteryPanel,i,out var traversed);gates.UnionWith(traversed);
                if(HasLoad(powered,i))reachable.Add(i);
            }
            if(pair.Value==IndustrialContent.Axle){
                // A primitive circuit contains copper wire, wheels, and exactly
                // one real processing machine. No panels, batteries or adapters.
                var attached=Enumerable.Range(0,_loads.Length).Where(i=>_busAt[_loads[i].Cell]==bus).ToArray();
                bool direct=!_storageLeadBuses.Contains(bus)&&attached.Length==1&&AdvancedProcessing.Machine(world.GetBlock(_loads[attached[0]].Cell.X,_loads[attached[0]].Cell.Y,_loads[attached[0]].Cell.Z))
                    &&!_gates.Any(g=>g.Input==bus||g.Output==bus)&&!_nodes.Any(n=>_busAt.GetValueOrDefault(n.Key,-1)==bus&&n.Value!=BlockType.CopperWire&&n.Value!=IndustrialContent.Axle);
                reachable.Clear();if(direct)reachable.Add(attached[0]);
            }
            // Panels must report sources even while no real machines exist.
            Reach(bus,pair.Value!=IndustrialContent.BatteryPanel,-1,out var visible);gates.UnionWith(visible);
            _sources.Add(new(pair.Key,bus,reachable.ToArray(),gates));
        }
        foreach(var group in Enumerable.Range(0,_sources.Count).GroupBy(i=>_sources[i].Bus))_busSources[group.Key]=group.ToArray();
        foreach(var pair in _nodes)if(pair.Value==BlockType.AccessPanel&&_busAt.TryGetValue(pair.Key,out int bus))_accessPanels.Add((pair.Key,bus));
        _loadRoutes=_sources.Select(s=>s.Reachable).ToArray();
        BuildStorageRoutes();
        for(int g=0;g<_gates.Count;g++){int gate=g;_gates[g].Producers=Enumerable.Range(0,_sources.Count).Where(i=>_sources[i].Gates.Contains(gate)).ToArray();}
    }
    private bool LoadActive(IElectricalConsumer c)=>world.IsSimulated(c.Cell)||world.IsLoaded(c.Cell)&&world.GetBlock(c.Cell.X,c.Cell.Y,c.Cell.Z)==IndustrialContent.TowerBase;
    private bool SourceActive(Source s)=>world.IsSimulated(s.Cell)||s.Reachable.Any(i=>world.Industry.At(_loads[i].Cell) is {Complete:true,Block:var b}&&b==IndustrialContent.TowerBase);
    private bool HasLoad(HashSet<int> buses,int load)
    {
        if(_loads[load].HouseholdCompatible&&_houseAt.TryGetValue(_loads[load].Cell,out int h)){
            if(!_buses[h].Enabled)return false;
            if(buses.Contains(h))return true;
        }
        return buses.Contains(_busAt[_loads[load].Cell]);
    }
    private Point3 Front(Point3 cell)=>World.FacingDirection(world.Structure(cell).Facing);
    internal bool HouseholdPort(Point3 cell,Point3 side)
    {
        var b=world.GetBlock(cell.X,cell.Y,cell.Z);
        if(b==HouseholdElectrical.LightSwitch)return true;
        return b==HouseholdElectrical.Cable||b==HouseholdElectrical.Outlet||HouseholdElectrical.IsFixture(b)||_consumers.TryGetValue(cell,out var c)&&c.HouseholdCompatible||_meshHouseholdPorts?.Contains(cell)==true;
    }
    private HashSet<int> Reach(int start,bool requireOutput,int consumer,out HashSet<int> traversed)
    {
        var seen=new HashSet<(int Bus,bool Distributed)>();var result=new HashSet<int>();traversed=new();
        var queue=new Queue<(int Bus,bool Distributed)>();queue.Enqueue((start,!requireOutput));
        while(queue.TryDequeue(out var next))
        {
            bool distributed=next.Distributed||_buses[next.Bus].BatteryOutput;
            if(!seen.Add((next.Bus,distributed))||!_buses[next.Bus].Enabled)continue;
            if(distributed)result.Add(next.Bus);
            foreach(int index in _buses[next.Bus].Outgoing)
            {
                var gate=_gates[index];traversed.Add(index);
                if(gate.Adapter&&(!distributed||consumer>=0&&!_loads[consumer].HouseholdCompatible))continue;
                if(gate.IsSwitch && (!distributed||!gate.Enabled||consumer>=0&&!gate.Allowed.Contains(consumer)))continue;
                queue.Enqueue((gate.Output,distributed||gate.Distributes));
            }
        }
        return result;
    }
    public double SolarOutput(Point3 cell)=>SolarOutput(cell,false);
    private double SolarOutput(Point3 cell,bool residentTower)
    {
        if(MDSM.Gameplay.DepthHeatSystem.IsHeatedDepth(cell.Y)||(!residentTower&&!world.IsSimulated(cell)))return 0;
        if(!_sky.TryGetValue(cell,out bool exposed))
        {
            exposed=true;
            for(int y=cell.Y+1;y<World.Height;y++)
                if(world.GetBlock(cell.X,y,cell.Z) is not (BlockType.Air or BlockType.CopperWire)){exposed=false;break;}
            _sky[cell]=exposed;
        }
        if(!exposed)return 0;
        double day=Math.Clamp(world.Time.SunDirection.Y,0,1)*world.Time.Daylight/14;
        bool overcast=world.IsInfinite
            ? Math.Abs(cell.X-world.OriginX)<=1_000_000 && Math.Abs(cell.Z-world.OriginZ)<=1_000_000 && world.Weather.Precipitation((int)(cell.X-world.OriginX),(int)(cell.Z-world.OriginZ))
            : world.Weather.Precipitation((int)cell.X,(int)cell.Z);
        return ElectricalBalance.SolarWatts*day*(overcast?ElectricalBalance.OvercastMultiplier:1);
    }
    public void Update(double elapsed)
    {
        if(!double.IsFinite(elapsed)||elapsed<=0)return;
        _elapsed+=elapsed;if(_elapsed+1e-9<ElectricalBalance.UpdateSeconds)return;
        double dt=_elapsed;_elapsed=0;
        if(world.IsInfinite && _center!=world.ChunkLifecycle?.Center){_center=world.ChunkLifecycle?.Center;_dirty=true;}
        world.Industry.Validate();
        if(_nodes.Count==0 && _consumers.Count==0 && _loads.Length==0 && _sources.Count==0 && _buses.Count==0 && _gates.Count==0 && _statistics.Count==0)
        {
            if(_dirty){_dirty=false;TopologyBuilds++;}
            world.Lighting.UpdateTowers();
            return;
        }
        if(_dirty)Rebuild();
        var production=new double[_sources.Count];
        for(int i=0;i<_sources.Count;i++)
        {
            var s=_sources[i];
            if(!SourceActive(s))s.Watts=0;
            else if(_nodes[s.Cell]==BlockType.SolarPanel)s.Watts=_buses[s.Bus].Access?SolarOutput(s.Cell,true):0;
            else if(_nodes[s.Cell]==IndustrialContent.BatteryPanel)s.Watts=0;
            else if(_nodes[s.Cell]==IndustrialContent.Axle){bool direct=s.Reachable.Length==1;world.Industry.WheelCircuit(s.Cell,direct);double potential=world.Industry.WheelOutput(s.Cell,dt);s.Watts=potential;}
            else
            {
                var generator=world.Containers.Get(s.Cell);double before=generator.Burn;
                s.Watts=generator.Generate(dt);
                if((before>0)!=(generator.Burn>0))world.Lighting.Invalidate(s.Cell);
                if(before<=0&&s.Watts>0)world.Sounds?.At(SoundKind.PowerOn,world.Center(s.Cell));
            }
            production[i]=s.Watts;
        }
        var requested=new double[_loads.Length];
        for(int i=0;i<_loads.Length;i++){double w=_loads[i].RequestedWatts;requested[i]=double.IsFinite(w)?Math.Clamp(w,0,1e12):0;}
        CaptureSupply(production,requested,dt);
        var allocation=AllocateStorage(production,requested,dt);
        for(int i=0;i<_loads.Length;i++)_loads[i].ReceivePower(allocation.Delivered[i],dt);
        foreach(var c in _consumers.Values)if(!LoadActive(c))c.ReceivePower(0,dt);
        world.Lighting.UpdateTowers();
        _statistics.Clear();
        // Tick only endpoints. In particular, neither a long wire run nor many
        // panels on one bus causes repeated source searches or wire-cell scans.
        for(int i=0;i<_sources.Count;i++)
        {
            var source=_sources[i];double demand=0;foreach(int load in source.Reachable)demand+=requested[load];
            _statistics[source.Cell]=new(production[i],demand,allocation.Used[i],Math.Max(0,production[i]-allocation.Used[i]),1,
                source.Gates.Count(g=>_gates[g].Distributes),source.Reachable.Length);
        }
        var busStats=new Dictionary<int,ElectricalStatistics>();
        foreach(var panel in _accessPanels)
        {
            if(!busStats.TryGetValue(panel.Bus,out var stats))
                busStats[panel.Bus]=stats=Stats(_busSources.GetValueOrDefault(panel.Bus)??Array.Empty<int>(),null,production,requested,allocation,true);
            _statistics[panel.Cell]=stats;
        }
        for(int g=0;g<_gates.Count;g++)
        {
            var gate=_gates[g];
            var relevant=gate.Producers;
            var visible=new HashSet<int>(gate.Downstream);
            if(gate.IsSwitch)visible.IntersectWith(gate.Enabled?gate.Allowed:new HashSet<int>());
            _statistics[gate.Cell]=Stats(relevant,visible,production,requested,allocation) with{Attached=gate.IsSwitch?gate.Downstream.Count:0};
        }
    }
    private ElectricalStatistics Stats(int[] producers,HashSet<int> visible,double[] power,double[] demand,ElectricalAllocation.Result allocation,bool attributable=false)
    {
        var loads=new HashSet<int>();var gates=new HashSet<int>();double generated=0;
        foreach(int i in producers){generated+=power[i];loads.UnionWith(_sources[i].Reachable);gates.UnionWith(_sources[i].Gates);}
        if(visible!=null)loads.IntersectWith(visible);
        double requested=0,used=0;foreach(int i in loads){requested+=demand[i];used+=allocation.Delivered[i];}
        if(attributable)used=producers.Sum(i=>allocation.Used[i]);
        return new(generated,requested,used,Math.Max(0,generated-used),producers.Length,gates.Count(i=>_gates[i].Distributes),loads.Count);
    }
}
