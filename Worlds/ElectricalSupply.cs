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
        foreach(int i in _batterySources)_supplyStored[i]=SourceActive(_sources[i])?world.Containers.Get(_sources[i].Cell).DischargeLimit(seconds):0;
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
        var generated=ElectricalAllocation.Solve(_supplyGeneration,_loadRoutes,requests);
        double watts=generated.Delivered[load];
        if(_supplyStored.Any(w=>w>0)){
            var deficit=requests.Select((w,i)=>Math.Max(0,w-generated.Delivered[i])).ToArray();
            watts+=ElectricalAllocation.Solve(_supplyStored,_loadRoutes,deficit).Delivered[load];
        }
        _supplyReadings[cell]=(demand,watts);return watts;
    }
}
