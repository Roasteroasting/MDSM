using System;
using System.Collections.Generic;
using System.Linq;
namespace MDSM.Worlds;

public sealed partial class ElectricalNetwork
{
    private int[][] _loadRoutes=Array.Empty<int[]>();
    private double[] _supplyGeneration=Array.Empty<double>(),_supplyStored=Array.Empty<double>(),_supplyRequests=Array.Empty<double>();
    private readonly Dictionary<Point3,(double Demand,double Watts)> _supplyReadings=new();
    private void CaptureSupply(double[] production,double[] requested,double seconds)
    {
        _supplyReadings.Clear();_supplyGeneration=(double[])production.Clone();_supplyRequests=requested;
        _supplyStored=new double[production.Length];
        foreach(var c in _bankCells)c.BatteryFlow(0,seconds);foreach(var b in _banks.Values)b.FlowWatts=0;
        foreach(int i in _batterySources)_supplyStored[i]=SourceActive(_sources[i])?_banks[_sources[i].Cell].Limit(seconds,false):0;
    }
    /// <summary>Watts this consumer could draw at the given demand, sharing with
    /// current competing loads. This read-only meter reserves no power and never
    /// burns fuel, discharges storage or advances processing. Cached per tick.</summary>
    public double SupplyAt(Point3 cell,double demand)
    {
        if(_dirty||!double.IsFinite(demand)||demand<=0||_supplyRequests.Length!=_loads.Length)return 0;
        demand=Math.Min(demand,1e12);
        if(_supplyReadings.TryGetValue(cell,out var cached)&&cached.Demand==demand)return cached.Watts;
        int load=Array.FindIndex(_loads,c=>c.Cell==cell);if(load<0)return 0;
        var requests=(double[])_supplyRequests.Clone();requests[load]=demand;
        // Match the real allocator's generation-first, storage-second policy.
        // Charging yields to machine demand; merely reading this meter does not
        // perform the charge/discharge transaction or change another consumer.
        double watts=DispatchDemand(_supplyGeneration,_supplyStored,requests).Delivered[load];
        _supplyReadings[cell]=(demand,watts);return watts;
    }
    private sealed record DemandDispatch(ElectricalAllocation.Result Generated,ElectricalAllocation.Result Stored)
    {internal double[] Delivered=>Generated.Delivered.Select((w,i)=>w+Stored.Delivered[i]).ToArray();}
    private DemandDispatch DispatchDemand(double[] generation,double[] storage,double[] requested)
    {
        var requests=(double[])requested.Clone();
        while(true){
            var generated=ElectricalAllocation.Solve(generation,_loadRoutes,requests);
            var deficit=requests.Select((w,i)=>Math.Max(0,w-generated.Delivered[i])).ToArray();
            var stored=ElectricalAllocation.Solve(storage,_loadRoutes,deficit);
            int reject=-1;double worst=double.PositiveInfinity;
            for(int i=0;i<requests.Length;i++){
                double minimum=_loads[i].MinimumWatts,delivered=generated.Delivered[i]+stored.Delivered[i];
                if(requests[i]<=0||minimum<=0||delivered<=1e-7||delivered+1e-7>=minimum)continue;
                double ratio=delivered/minimum;if(ratio<=worst){worst=ratio;reject=i;}
            }
            if(reject<0)return new(generated,stored);
            // Do not waste sub-threshold allocations: return that power to the
            // same solver for remaining consumers. Fixture minima stay zero.
            requests[reject]=0;
        }
    }

}
