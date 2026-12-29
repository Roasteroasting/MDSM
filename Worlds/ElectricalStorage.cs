using System;
using System.Linq;
using System.Collections.Generic;
namespace MDSM.Worlds;

public sealed partial class BlockContainer
{
    public double EnergyWh {get;private set;}
    // Positive is charging, negative is discharging. Derived, never persisted.
    public double BatteryFlowWatts {get;private set;}
    internal double ChargeLimit(double seconds)=>IsOverheated?0:Math.Min(IndustrialBalance.Positive(IndustrialBalance.BatteryChargeWatts,2000),Math.Max(0,IndustrialBalance.Capacity-EnergyWh)*3600/seconds);
    internal double DischargeLimit(double seconds)=>IsOverheated?0:Math.Min(IndustrialBalance.Positive(IndustrialBalance.BatteryDischargeWatts,4000),EnergyWh*3600/seconds);
    internal void BatteryFlow(double watts,double seconds)
    {
        if(Block!=IndustrialContent.Battery)throw new InvalidOperationException();
        if(IsOverheated){BatteryFlowWatts=0;return;}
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
        _batterySources=Enumerable.Range(0,_sources.Count).Where(i=>_nodes[_sources[i].Cell]==IndustrialContent.BatteryPanel&&_banks.GetValueOrDefault(_sources[i].Cell)?.Ready==true).ToArray();
        _chargeRoutes=new int[_sources.Count][];
        for(int i=0;i<_sources.Count;i++){
            var source=_sources[i];var type=_nodes[source.Cell];
            if(type==IndustrialContent.BatteryPanel||type==IndustrialContent.Axle){_chargeRoutes[i]=Array.Empty<int>();continue;}
            var reachable=Reach(source.Bus,true,-1,out _);
            _chargeRoutes[i]=Enumerable.Range(0,_batterySources.Length).Where(b=>_sources[_batterySources[b]].Bus==source.Bus||reachable.Contains(_sources[_batterySources[b]].Bus)).ToArray();
        }
    }
    private ElectricalAllocation.Result AllocateStorage(double[] production,double[] requested,double dt)
    {
        var dispatch=DispatchDemand(production,_supplyStored,requested);var primary=dispatch.Generated;var stored=dispatch.Stored;
        if(_batterySources.Length==0)return primary;
        var charging=new double[_batterySources.Length];
        for(int b=0;b<charging.Length;b++){
            int i=_batterySources[b];if(stored.Used[i]<=1e-8&&SourceActive(_sources[i]))charging[b]=_banks[_sources[i].Cell].Limit(dt,true);
        }
        var surplus=production.Select((w,i)=>Math.Max(0,w-primary.Used[i])).ToArray();
        var charge=ElectricalAllocation.Solve(surplus,_chargeRoutes,charging);
        for(int b=0;b<_batterySources.Length;b++){
            int i=_batterySources[b];_banks[_sources[i].Cell].Transfer(charge.Delivered[b]-stored.Used[i],dt);
            production[i]=stored.Used[i];_sources[i].Watts=stored.Used[i];
        }
        return new(dispatch.Delivered,primary.Used.Select((w,i)=>w+stored.Used[i]+charge.Used[i]).ToArray());
    }
}
