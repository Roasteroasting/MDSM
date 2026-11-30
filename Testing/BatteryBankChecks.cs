using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Xna.Framework;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;
namespace MDSM.Testing;
internal static class BatteryBankChecks
{
    internal sealed record Layout(Point3 Panel,Point3 Machine,Point3 Utility,Point3 Generator,Point3[] Cells,HashSet<Point3> Wires);
    private static void C(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    private static void Near(double a,double b,string message)=>C(Math.Abs(a-b)<.0001,$"{message}: {a} != {b}");
    internal static void Put(World w,Point3 p,BlockType b,byte facing=0){if(w.GetBlock(p.X,p.Y,p.Z)!=b&&BlockEntities.HasState(w.GetBlock(p.X,p.Y,p.Z)))w.Containers.Detach(p);w.SetBlock(p.X,p.Y,p.Z,b);C(w.GetBlock(p.X,p.Y,p.Z)==b,"Fixture placement failed");if(Blocks.HasPlacementOrientation(b))w.Structures[p]=new(p,facing,false,new(0,-1,0));w.Electricity.Invalidate();}
    internal static void Tick(World w)=>w.Electricity.Update(.25);
    internal static Layout Build(World w,Point3 panel,int count,bool series,double energy=0)
    {
        var wires=new HashSet<Point3>();void Wire(Point3 p){Put(w,p,BlockType.CopperWire);wires.Add(p);}
        Put(w,panel,IndustrialContent.BatteryPanel);var cells=new Point3[count];
        for(int i=0;i<count;i++){cells[i]=panel+new Point3(0,0,4*(i+1));Put(w,cells[i],IndustrialContent.Battery,2);var c=w.Containers.Get(cells[i]);if(energy>=0)c.Restore(c.Capture() with{EnergyWh=energy});}
        if(series){
            for(int z=1;z<=4*count+1;z++)if(z%4!=0)Wire(panel+new Point3(0,0,z));
            for(int z=-1;z<=4*count+1;z++)Wire(panel+new Point3(-2,0,z));
            for(int x=-1;x<=0;x++){Wire(panel+new Point3(x,0,-1));Wire(panel+new Point3(x,0,4*count+1));}
        }else{
            for(int z=-1;z<=4*count+1;z++)Wire(panel+new Point3(-2,0,z));
            for(int z=1;z<=4*count-1;z++)Wire(panel+new Point3(2,0,z));
            for(int x=-1;x<=0;x++)Wire(panel+new Point3(x,0,-1));
            for(int x=0;x<=1;x++)Wire(panel+new Point3(x,0,1));
            for(int i=1;i<=count;i++)for(int x=0;x<=1;x++){Wire(panel+new Point3(x,0,4*i-1));Wire(panel+new Point3(-x,0,4*i+1));}
        }
        var utility=panel+new Point3(0,1,0);Wire(utility);var machine=panel+new Point3(0,2,0);Put(w,machine,BlockType.ElectricFurnace);
        return new(panel,machine,utility,panel+new Point3(1,1,0),cells,wires);
    }
    internal static void Graphics(Microsoft.Xna.Framework.Graphics.GraphicsDevice device,TextureAtlas atlas)=>BatteryBankGraphics.Draw(device,atlas);
    internal static void Run(){Machines();Forms();Faces();Conservation();MultiBanks();SupplyMeters();Persistence();Streaming();Console.WriteLine("PASS: 400 W machine threshold/speed caps and polarized series/parallel banks, faults, conservation, meters and streamed persistence.");}
    internal static void Machines()
    {
        foreach(var b in new[]{BlockType.ElectricFurnace,BlockType.ElectricGlassKiln,BlockType.ElectricCooker}){
            var m=new BlockContainer(default,b,null);if(b==BlockType.ElectricCooker)m.SelectRecipe(1);
            var input=b==BlockType.ElectricFurnace?Items.FromBlock(BlockType.Sand):b==BlockType.ElectricGlassKiln?Items.FromBlock(BlockType.Glass):Items.Potato;m.SetSlot(0,new(input,64));
            Near(m.RequestedWatts,m.MaximumWatts,"Machine did not cap its request");m.ReceivePower(399,1);Near(m.Progress,0,"Machine operated below 400 W");Near(m.AllocatedWatts,0,"Sub-threshold machine consumed power");
            m.ReceivePower(400,1);Near(m.Progress,400/m.NominalWatts,"Minimum-power speed");double progress=m.Progress;m.ReceivePower(m.MaximumWatts,.1);Near(m.Progress-progress,.4,"Maximum speed");progress=m.Progress;m.ReceivePower(m.MaximumWatts*100,.1);Near(m.Progress-progress,.4,"Excess power bypassed speed cap");Near(m.AllocatedWatts,m.MaximumWatts,"Excess power was consumed");
        }
        var w=PigChecks.Flat();var l=Build(w,new(20,5,20),1,false,0);Put(w,l.Generator,BlockType.SolarPanel);Put(w,l.Generator+new Point3(1,0,0),BlockType.AccessPanel);w.Time.Restore(300);
        var f=w.Containers.Get(l.Machine);f.SetSlot(0,new(Items.FromBlock(BlockType.Sand),64));w.Weather.Restore(new(300,180,(int)l.Generator.X,(int)l.Generator.Z,128,1));Tick(w);
        Near(f.AllocatedWatts,0,"225 W generation powered a machine");Near(f.Progress,0,"Sub-threshold network advanced work");Near(w.Electricity.BankAt(l.Panel).FlowWatts,225,"Unused sub-threshold generation did not charge storage");
        var battery=w.Containers.Get(l.Cells[0]);battery.Restore(battery.Capture() with{EnergyWh=175*.25/3600});Tick(w);Near(f.AllocatedWatts,400,"Generation and battery could not jointly meet minimum");Near(battery.EnergyWh,0,"Minimum combined dispatch energy");
        Put(w,l.Machine+new Point3(-1,0,0),BlockType.ElectricFurnace);w.Containers.Get(l.Machine+new Point3(-1,0,0)).SetSlot(0,new(Items.FromBlock(BlockType.Sand),64));w.Weather.Restore(new(300,0,(int)l.Generator.X,(int)l.Generator.Z,128,1));Tick(w);
        var pair=new[]{f,w.Containers.Get(l.Machine+new Point3(-1,0,0))};C(pair.Count(m=>m.AllocatedWatts>=400)==1,"Insufficient power split into unusable shares");Near(pair.Sum(m=>m.AllocatedWatts),750,"Rejected sub-threshold share was not reused");
    }
    private static void Forms()
    {
        foreach(bool series in new[]{false,true}){
            var w=PigChecks.Flat();var l=Build(w,new(20,5,20),4,series);Tick(w);var bank=w.Electricity.BankAt(l.Panel);C(bank?.Ready==true,"Bank pattern invalid: "+bank?.Status);Near(bank.CapacityWh,series?2000:8000,"Series/parallel capacity");Near(bank.OutputWatts,series?16000:4000,"Series/parallel output");C(bank.Count==4,"Bank lost physical members");
            int builds=w.Electricity.TopologyBuilds;for(int i=0;i<5;i++)Tick(w);C(builds==w.Electricity.TopologyBuilds,"Quiet bank rebuilt topology");
            var cell=l.Cells[0];Put(w,cell,IndustrialContent.Battery,0);Tick(w);C(w.Electricity.BankAt(l.Panel)?.Ready==false,"Reversed polarity accepted");Put(w,cell,IndustrialContent.Battery,2);Tick(w);C(w.Electricity.BankAt(l.Panel)?.Ready==true,"Polarity restoration failed");
            C(w.Electricity.Connects(cell,new(0,0,1))&&w.Electricity.Connects(cell,new(0,0,-1))&&!w.Electricity.Connects(cell,new(1,0,0))&&!w.Electricity.Connects(cell,new(0,1,0)),"Battery did not expose exactly two opposite terminals");
        }
        var mixed=PigChecks.Flat();var root=new Point3(60,5,40);Put(mixed,root,IndustrialContent.BatteryPanel);
        void Wire(int x,int z)=>Put(mixed,root+new Point3(x,0,z),BlockType.CopperWire);
        foreach(int x in new[]{-2,2}){foreach(int z in new[]{4,8})Put(mixed,root+new Point3(x,0,z),IndustrialContent.Battery,2);foreach(int z in new[]{3,5,6,7,9})Wire(x,z);}
        for(int x=-2;x<=2;x++){Wire(x,2);Wire(x,10);}Wire(0,1);
        for(int x=-4;x<=0;x++)Wire(x,-1);for(int z=-1;z<=10;z++)Wire(-4,z);for(int x=-4;x<=-2;x++)Wire(x,10);
        Tick(mixed);C(mixed.Electricity.BankAt(root)?.Ready==true,"Mixed series/parallel circuit invalid");Near(mixed.Electricity.BankAt(root).CapacityWh,4000,"Mixed capacity");Near(mixed.Electricity.BankAt(root).OutputWatts,8000,"Mixed output");
        var shorted=PigChecks.Flat();var p=Build(shorted,new(20,5,20),1,false);foreach(int z in new[]{-1,0,1})Put(shorted,p.Panel+new Point3(1,0,z),BlockType.CopperWire);Tick(shorted);C(shorted.Electricity.BankAt(p.Panel)?.Ready==false,"Shorted leads accepted");
        var shared=PigChecks.Flat();var s=Build(shared,new(20,5,20),2,false,100);var other=s.Panel+new Point3(0,0,-2);Put(shared,other,IndustrialContent.BatteryPanel,2);
        for(int z=-3;z<=1;z++)Put(shared,s.Panel+new Point3(2,0,z),BlockType.CopperWire);
        for(int x=0;x<=1;x++)Put(shared,s.Panel+new Point3(x,0,-3),BlockType.CopperWire);Tick(shared);
        C(shared.Electricity.BankAt(s.Panel)?.Ready==false&&shared.Electricity.BankAt(other)?.Ready==false,"Shared panels counted the same battery bank twice");
    }
    private static void Faces()
    {
        var w=PigChecks.Flat();var p=new Point3(60,5,60);var mesh=new ChunkMeshBuilder();
        foreach(var block in new[]{IndustrialContent.Battery,IndustrialContent.BatteryPanel})foreach(byte facing in new byte[]{0,1,2,3}){
            Put(w,p,block,facing);mesh.BuildBlock(w,p);Check(mesh,block);mesh.Clear();mesh.AppendInventoryItem(block);Check(mesh,block);
        }
        void Check(ChunkMeshBuilder m,BlockType b){int positive=0,negative=0;for(int i=0;i<m.VertexCount;i+=6){var uv=m.Vertices[i].TextureCoordinate;int tile=(int)(uv.X*256)/16+(int)(uv.Y*256)/16*16;if(tile==(b==IndustrialContent.Battery?122:125))positive++;if(tile==(b==IndustrialContent.Battery?123:126))negative++;}C(positive==1&&negative==1,"Battery/panel artwork repeated polarity on non-terminal faces");}
    }
    internal static void Conservation()
    {
        foreach(bool series in new[]{false,true}){
            var w=PigChecks.Flat();var l=Build(w,new(20,5,20),4,series);Put(w,l.Generator,BlockType.CoalGenerator);var gen=w.Containers.Get(l.Generator);gen.SetSlot(0,new(Items.Coal,5));Tick(w);
            var bank=w.Electricity.BankAt(l.Panel);double expected=series?6000:2000;Near(bank.FlowWatts,expected,"Bank charge limit");Near(bank.EnergyWh,expected*.25/3600,"Charge duplicated energy");
            Put(w,l.Generator,BlockType.Air);var f=w.Containers.Get(l.Machine);f.SetSlot(0,new(Items.FromBlock(BlockType.Sand),64));double before=bank.EnergyWh;Tick(w);bank=w.Electricity.BankAt(l.Panel);
            double delivered=series?6000:2000;Near(f.AllocatedWatts,delivered,"Bank discharge energy/output limit");Near(before-bank.EnergyWh,delivered*.25/3600,"Discharge created or lost energy");C(l.Cells.All(p=>Math.Abs(w.Containers.Get(p).BatteryFlowWatts)<=4000.0001),"Physical battery exceeded output flow");
        }
        var rewired=PigChecks.Flat();var layout=Build(rewired,new(30,5,30),4,false,2000);Tick(rewired);Near(rewired.Electricity.BankAt(layout.Panel).EnergyWh,8000,"Parallel stored charge");
        foreach(var wire in layout.Wires)Put(rewired,wire,BlockType.Air);layout=Build(rewired,layout.Panel,4,true,-1);Tick(rewired);var over=rewired.Electricity.BankAt(layout.Panel);C(over.Ready,"Rewired series bank invalid");Near(over.EnergyWh,8000,"Rewiring discarded charge");Near(over.CapacityWh,2000,"Rewired capacity");Put(rewired,layout.Generator,BlockType.CoalGenerator);rewired.Containers.Get(layout.Generator).SetSlot(0,new(Items.Coal,1));Tick(rewired);Near(over.EnergyWh,8000,"Over-capacity bank accepted charge");
    }
    internal static void MultiBanks()
    {
        var w=PigChecks.Flat();var a=Build(w,new(20,5,20),1,false,100);var b=Build(w,new(30,5,20),1,false,100);
        for(int x=21;x<=29;x++)Put(w,new(x,7,20),BlockType.CopperWire);var f=w.Containers.Get(a.Machine);f.SetSlot(0,new(Items.FromBlock(BlockType.Sand),64));Tick(w);
        Near(f.AllocatedWatts,8000,"Independent banks did not share a utility circuit");Near(w.Electricity.BankAt(a.Panel).EnergyWh+w.Electricity.BankAt(b.Panel).EnergyWh,200-8000*.25/3600,"Multiple bank conservation");
    }
    internal static void SupplyMeters()
    {
        var w=PigChecks.Flat();var l=Build(w,new(20,5,20),1,false,1);Tick(w);var bank=w.Electricity.BankAt(l.Panel);var f=w.Containers.Get(l.Machine);
        for(int i=0;i<100;i++)Near(w.Electricity.SupplyAt(l.Machine,f.MaximumWatts),4000,"Idle bank hid usable supply");Near(bank.EnergyWh,1,"Meter discharged bank");Near(bank.FlowWatts,0,"Meter changed bank flow");
        Put(w,l.Utility,BlockType.Air);Tick(w);Near(w.Electricity.SupplyAt(l.Machine,f.MaximumWatts),0,"Disconnected bank retained supply");Put(w,l.Utility,BlockType.CopperWire);Tick(w);
        w.Containers.Get(l.Cells[0]).Restore(w.Containers.Get(l.Cells[0]).Capture() with{EnergyWh=.001});Tick(w);Near(w.Electricity.SupplyAt(l.Machine,f.MaximumWatts),0,"Insufficient battery charge bypassed operating minimum");Near(w.Containers.Get(l.Cells[0]).EnergyWh,.001,"Underpowered query consumed reserve");
    }
    private static void Persistence()
    {
        var w=PigChecks.Flat();var l=Build(w,new(20,5,20),4,true,100);Tick(w);using var data=new MemoryStream();WorldSerializer.Write(data,new(w,"Battery banks",new(40,1,40),0,0));data.Position=0;var loaded=WorldSerializer.Read(data).World;Tick(loaded);var bank=loaded.Electricity.BankAt(l.Panel);C(bank?.Ready==true,"Saved bank did not reconstruct");Near(bank.EnergyWh,400,"Saved bank charge");Near(bank.OutputWatts,16000,"Saved series topology");C(loaded.Structure(l.Cells[0]).Facing==2,"Battery polarity orientation lost");
    }
    private static void Streaming()
    {
        string root=Path.Combine(AppContext.BaseDirectory,".battery-bank-"+Guid.NewGuid().ToString("N"));World w=null;var p=new Point3(-16,110,-16);Layout l=null;
        try{
            w=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);Pump(new(-1,-1),()=>Enumerable.Range(-2,3).All(x=>Enumerable.Range(-2,3).All(z=>w.IsLoaded(new Point3(x*16,110,z*16)))));l=Build(w,p,4,true,10);Tick(w);C(w.Electricity.BankAt(p)?.Ready==true,"Negative-seam streamed bank invalid: "+w.Electricity.BankAt(p)?.Status);
            var old=w.Containers.Get(l.Cells[0]);Pump(new(10,10),()=>!w.IsLoaded(p)&&!w.IsLoaded(l.Cells[^1]));C(w.Electricity.BankAt(p)==null,"Retired bank retained runtime ownership");
            w.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();w=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);Pump(new(-1,-1),()=>Enumerable.Range(-2,3).All(x=>Enumerable.Range(-2,3).All(z=>w.IsLoaded(new Point3(x*16,110,z*16)))));Tick(w);C(w.Electricity.BankAt(p)?.Ready==true,"Streamed bank did not reconstruct");Near(w.Electricity.BankAt(p).EnergyWh,40,"Streamed bank energy persistence");
        }finally{w?.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();if(Directory.Exists(root))Directory.Delete(root,true);}
        void Pump(ChunkAddress center,Func<bool> ready){var timer=System.Diagnostics.Stopwatch.StartNew();do{w.UpdateStreaming(center);Tick(w);if(w.ChunkLifecycle.Error is Exception e)throw e;if(timer.Elapsed.TotalSeconds>60)throw new TimeoutException();Thread.Sleep(1);}while(!ready());}
    }
}
