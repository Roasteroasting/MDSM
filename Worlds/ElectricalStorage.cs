using System;
using System.Linq;
namespace MDSM.Worlds;

public sealed partial class BlockContainer
{
    public double EnergyWh {get;private set;}
    // Positive is charging, negative is discharging. Derived, never persisted.
    public double BatteryFlowWatts {get;private set;}
    internal double ChargeLimit(double seconds)=>Math.Min(IndustrialBalance.Positive(IndustrialBalance.BatteryChargeWatts,2000),Math.Max(0,IndustrialBalance.Capacity-EnergyWh)*3600/seconds);
    internal double DischargeLimit(double seconds)=>Math.Min(IndustrialBalance.Positive(IndustrialBalance.BatteryDischargeWatts,4000),EnergyWh*3600/seconds);
    internal void BatteryFlow(double watts,double seconds)
    {
        if(Block!=IndustrialContent.Battery)throw new InvalidOperationException();
        BatteryFlowWatts=watts;
        if(watts==0)return;
        EnergyWh=Math.Clamp(EnergyWh+watts*seconds/3600,0,IndustrialBalance.Capacity);
        _wake?.Invoke();
    }
}

public sealed partial class ElectricalNetwork
{
    private int[] _batterySources=Array.Empty<int>();
    private int[][] _chargeRoutes=Array.Empty<int[]>();
    private void BuildStorageRoutes()
    {
        _batterySources=Enumerable.Range(0,_sources.Count).Where(i=>_nodes[_sources[i].Cell]==IndustrialContent.Battery).ToArray();
        _chargeRoutes=new int[_sources.Count][];
        for(int i=0;i<_sources.Count;i++){
            var source=_sources[i];var type=_nodes[source.Cell];
            if(type==IndustrialContent.Battery||type==IndustrialContent.Axle){_chargeRoutes[i]=Array.Empty<int>();continue;}
            var reachable=Reach(source.Bus,true,-1,out _);
            _chargeRoutes[i]=Enumerable.Range(0,_batterySources.Length).Where(b=>_sources[_batterySources[b]].Bus==source.Bus||reachable.Contains(_sources[_batterySources[b]].Bus)).ToArray();
        }
    }
    private ElectricalAllocation.Result AllocateStorage(double[] production,double[] requested,double dt)
    {
        var routes=_loadRoutes;
        var primary=ElectricalAllocation.Solve(production,routes,requested);
        if(_batterySources.Length==0)return primary;
        // Batteries supply only the residual machine demand. They never enter the
        // charge solve as producers, even when outputs/wires form a directed cycle.
        var available=_supplyStored;
        var deficit=requested.Select((w,i)=>Math.Max(0,w-primary.Delivered[i])).ToArray();
        var stored=ElectricalAllocation.Solve(available,routes,deficit);
        var charging=new double[_batterySources.Length];
        for(int b=0;b<charging.Length;b++){
            int i=_batterySources[b];if(stored.Used[i]<=1e-8)charging[b]=world.Containers.Get(_sources[i].Cell).ChargeLimit(dt);
        }
        var surplus=production.Select((w,i)=>Math.Max(0,w-primary.Used[i])).ToArray();
        var charge=ElectricalAllocation.Solve(surplus,_chargeRoutes,charging);
        for(int b=0;b<_batterySources.Length;b++){
            int i=_batterySources[b];var battery=world.Containers.Get(_sources[i].Cell);
            battery.BatteryFlow(charge.Delivered[b]-stored.Used[i],dt);
            production[i]=stored.Used[i];_sources[i].Watts=stored.Used[i];
        }
        return new(primary.Delivered.Select((w,i)=>w+stored.Delivered[i]).ToArray(),primary.Used.Select((w,i)=>w+stored.Used[i]+charge.Used[i]).ToArray());
    }
}
