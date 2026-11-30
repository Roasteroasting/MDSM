using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.ContentModel;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;
namespace MDSM.Testing;
internal static partial class IndustrialFinalChecks
{
    private static void C(bool ok,string message){if(!ok)throw new Exception(message);}
    private static void Near(double actual,double expected,string message)=>C(Math.Abs(actual-expected)<.0001,$"{message}: {actual} != {expected}");
    private static ItemId B(BlockType b)=>Items.FromBlock(b);
    internal static void Put(World w,Point3 p,BlockType b)=>w.SetBlock(p.X,p.Y,p.Z,b);
    private static void Tick(World w,double seconds=.25)=>w.Electricity.Update(seconds);
    internal static void Wheel(World w,Point3 p,bool east=false)
    {
        Put(w,p,IndustrialContent.Axle);if(east)w.SetBlockState(p,new(RuntimeContent.Key(IndustrialContent.Axle),new[]{new KeyValuePair<string,string>("facing","east")}));
        Point3 At(int t,int y,int d)=>p+(east?new Point3(d,y,t):new Point3(t,y,d));
        for(int y=-1;y<=1;y++)for(int t=-1;t<=1;t++)if(y!=0||t!=0)Put(w,At(t,y,0),BlockType.WoodenPlanks);
        for(int t=-3;t<=3;t++)for(int d=-1;d<=1;d+=2)Put(w,At(t,-1,d),BlockType.WaterSource);
        Put(w,At(0,0,1),BlockType.CopperWire);Put(w,At(0,0,2),BlockType.ElectricFurnace);
        w.Containers.Get(At(0,0,2)).SetSlot(0,new(B(BlockType.Sand),64));
    }
    internal static void Tower(World w,Point3 p)
    {
        Put(w,p,IndustrialContent.TowerBase);
        for(int z=-1;z<=1;z+=2)for(int x=-1;x<=1;x+=2)Put(w,p+new Point3(x,0,z),BlockType.Stone);
        for(int y=1;y<=12;y++)for(int z=-1;z<=1;z+=2)for(int x=-1;x<=1;x+=2)Put(w,p+new Point3(x,y,z),IndustrialContent.SteelSupport);
        for(int z=-1;z<=1;z++)for(int x=-1;x<=1;x++)Put(w,p+new Point3(x,13,z),IndustrialContent.SteelSupport);
        Put(w,p+new Point3(0,14,0),IndustrialContent.ArcLamp);
        Put(w,p+new Point3(-1,0,0),BlockType.OutputPanel);var output=p+new Point3(-1,0,0);w.Structures[output]=new(output,1,false,new(0,-1,0));
        Put(w,p+new Point3(-2,0,0),BlockType.CoalGenerator);w.Containers.Get(p+new Point3(-2,0,0)).SetSlot(0,new(Items.Coal,8));
        Put(w,p+new Point3(-3,0,0),BlockType.AccessPanel);w.Electricity.Invalidate();
    }
    internal static void Run()
    {
        Wheels();Storage();MultipleBatteries();SteelAndTowers();Shadows();Streaming();
        Console.WriteLine("PASS: Industrial final milestone: direct water wheels, conserved batteries, steel, tower structures/shadows, registered and streamed persistence.");
    }
    private static void Wheels()
    {
        var w=PigChecks.Flat();var p=new Point3(15,5,15);Wheel(w,p);Tick(w);
        var machine=w.Containers.Get(p+new Point3(0,0,2));Near(machine.AllocatedWatts,400,"Stationary river/channel wheel power across seam");
        C((ElectricalGeometry.RaisedConnections(w,p+new Point3(0,0,1))&16)!=0,"Copper wire did not rise to the axle end");
        C(w.Industry.At(p).Complete&&w.Industry.At(p).Wet&&w.Industry.At(p).Rotation>0,"Recognizable wheel validation/rotation");
        int validations=w.Industry.Validations,builds=w.Electricity.TopologyBuilds;Tick(w);Tick(w);C(validations==w.Industry.Validations&&builds==w.Electricity.TopologyBuilds,"Quiet wheel repeatedly scanned structure/topology");
        var rim=p+new Point3(1,1,0);Put(w,rim,BlockType.Air);Tick(w);Near(machine.AllocatedWatts,0,"Broken wheel continued generating");C(!w.Industry.HiddenRim(p+new Point3(-1,0,0)),"Broken wheel retained hidden planks");Put(w,rim,BlockType.WoodenPlanks);Tick(w);Near(machine.AllocatedWatts,400,"Repaired wheel");
        Put(w,p+new Point3(1,0,1),BlockType.ElectricCooker);Tick(w);Near(machine.AllocatedWatts,0,"Wheel powered multiple attached machines");Put(w,p+new Point3(1,0,1),BlockType.Air);
        Put(w,p+new Point3(-1,0,1),IndustrialContent.Battery);Tick(w);Near(machine.AllocatedWatts,0,"Primitive wheel entered advanced battery network");Put(w,p+new Point3(-1,0,1),BlockType.Air);
        Put(w,p+new Point3(0,0,1),BlockType.AccessPanel);Tick(w);Near(machine.AllocatedWatts,0,"Wheel accepted access panel");Put(w,p+new Point3(0,0,1),BlockType.CopperWire);
        for(int t=-3;t<=3;t++)for(int d=-1;d<=1;d+=2)Put(w,p+new Point3(t,-1,d),BlockType.Air);Tick(w);Near(machine.AllocatedWatts,0,"Dry wheel generated");C(w.Industry.At(p).Status.Contains("WATER"),"Dry-wheel feedback");
        for(int t=-1;t<=0;t++)for(int d=-1;d<=1;d+=2)Put(w,p+new Point3(t,-1,d),BlockType.WaterFlow1);Tick(w);Near(machine.AllocatedWatts,400,"Flowing-water channel rejected");
        var q=new Point3(35,5,15);Wheel(w,q,true);Tick(w);Near(w.Containers.Get(q+new Point3(2,0,0)).AllocatedWatts,400,"East-axis wheel");
        var overlap=q+new Point3(0,0,2);Wheel(w,overlap,true);Tick(w);C(!w.Industry.At(q).Complete&&!w.Industry.At(overlap).Complete,"Two rotors shared physical plank cells");Put(w,overlap,BlockType.Air);Tick(w);C(w.Industry.At(q).Complete,"Removing overlapping axle did not revalidate surviving wheel");
        var lone=new Point3(45,5,35);Wheel(w,lone);var attached=lone+new Point3(0,0,2);w.Containers.Get(attached).SetSlot(0,default);Put(w,attached,BlockType.Air);Tick(w);C(w.Industry.At(lone).Rotation>0,"Unwired wet wheel did not visibly rotate");Near(w.Electricity.Statistics(lone).Production,400,"Wet wheel did not report generated power");Near(w.Electricity.Statistics(lone).Consumption,0,"Unwired wheel supplied phantom load");
        var mesh=new ChunkMeshBuilder();mesh.AppendInventoryItem(IndustrialContent.Axle);C(mesh.VertexCount>0,"Axle item model missing");
    }
    private static void Storage()
    {
        var w=PigChecks.Flat();var source=new Point3(20,5,20);var output=source+new Point3(1,0,0);var machineCell=source+new Point3(3,0,0);var batteryCell=source+new Point3(0,0,1);
        Put(w,source,BlockType.CoalGenerator);var generator=w.Containers.Get(source);generator.SetSlot(0,new(Items.Coal,64));
        Put(w,output,BlockType.OutputPanel);w.Structures[output]=new(output,1,false,new(0,-1,0));Put(w,source+new Point3(2,0,0),BlockType.CopperWire);
        Put(w,machineCell,BlockType.ElectricFurnace);var machine=w.Containers.Get(machineCell);machine.SetSlot(0,new(B(BlockType.Sand),64));
        Put(w,batteryCell,IndustrialContent.Battery);var battery=w.Containers.Get(batteryCell);Tick(w);
        Near(machine.AllocatedWatts,2000,"Generator priority");Near(battery.EnergyWh,2000*.25/3600,"Battery surplus charge Wh");Near(battery.BatteryFlowWatts,2000,"Charge limit");
        // Parallel copper paths form a loop around the battery; charge remains unique.
        foreach(var d in new[]{new Point3(-1,0,0),new(-1,0,1),new(-1,0,2),new(0,0,2)})Put(w,source+d,BlockType.CopperWire);
        double before=battery.EnergyWh;Tick(w);Near(battery.EnergyWh-before,2000*.25/3600,"Wire loop duplicated battery charge");
        generator.SetSlot(0,default);Put(w,source,BlockType.CopperWire);before=battery.EnergyWh;Tick(w);Near(machine.AllocatedWatts,2000,"Battery backup without generator");Near(before-battery.EnergyWh,2000*.25/3600,"Battery discharge Wh");
        // A battery cannot bypass an output by charging a downstream peer.
        var secondCell=machineCell+new Point3(1,0,0);Put(w,secondCell,IndustrialContent.Battery);var second=w.Containers.Get(secondCell);Tick(w);Near(second.EnergyWh,0,"Battery-to-battery cycling");
        Put(w,output,BlockType.CopperWire);Tick(w);Near(machine.AllocatedWatts,0,"Battery bypassed required output");
        Put(w,output,BlockType.OutputPanel);w.Structures[output]=new(output,1,false,new(0,-1,0));
        battery.Restore(battery.Capture() with{EnergyWh=10});Tick(w);Near(machine.AllocatedWatts,2000,"Restored battery dispatch");
        var sw=source+new Point3(2,0,0);Put(w,sw,BlockType.PowerSwitch);w.Structures[sw]=new(sw,1,true,new(0,-1,0));w.Electricity.Invalidate();before=battery.EnergyWh;Tick(w);Near(machine.AllocatedWatts,0,"Open switch did not interrupt battery");Near(battery.EnergyWh,before,"Open switch consumed stored charge");w.Toggle(sw);Tick(w);
        using var save=new MemoryStream();WorldSerializer.Write(save,new(w,"Battery",new(40,1,40),0,0));save.Position=0;var loaded=WorldSerializer.Read(save).World;Near(loaded.Containers.Get(batteryCell).EnergyWh,battery.EnergyWh,"Registered battery charge save/load");Tick(loaded);Near(loaded.Containers.Get(machineCell).AllocatedWatts,2000,"Loaded battery source topology");
        bool rejected=false;try{battery.Restore(battery.Capture() with{EnergyWh=double.NaN});}catch(InvalidDataException){rejected=true;}C(rejected,"Invalid battery energy accepted");
        // Empty/capacity clamps and seconds-to-hours conversion.
        var lone=new BlockContainer(default,IndustrialContent.Battery,null);lone.BatteryFlow(2000,3600);Near(lone.EnergyWh,IndustrialBalance.Capacity,"Battery capacity");Near(lone.ChargeLimit(1),0,"Full battery requested charge");lone.BatteryFlow(-4000,3600);Near(lone.EnergyWh,0,"Empty battery clamp");
        // Two disconnected sources must never share stored energy.
        var isolated=new Point3(45,5,45);Put(w,isolated,IndustrialContent.Battery);Tick(w);Near(w.Containers.Get(isolated).EnergyWh,0,"Independent network gained energy");
        Put(w,source,BlockType.SolarPanel);Put(w,source+new Point3(0,0,-1),BlockType.AccessPanel);w.Time.Restore(300);machine.SetSlot(0,default);Tick(w);C(battery.BatteryFlowWatts>0,"Solar surplus did not charge battery");w.Time.Restore(900);machine.SetSlot(0,new(B(BlockType.Sand),64));Tick(w);C(battery.BatteryFlowWatts<0,"Nighttime solar battery backup");
    }
    private static void MultipleBatteries()
    {
        var w=PigChecks.Flat();var gen=new Point3(20,5,20);var solar=gen+new Point3(0,0,-1);var output=gen+new Point3(1,0,0);
        Put(w,gen,BlockType.CoalGenerator);w.Containers.Get(gen).SetSlot(0,new(Items.Coal,2));Put(w,solar,BlockType.SolarPanel);Put(w,solar+new Point3(0,0,-1),BlockType.AccessPanel);w.Time.Restore(300);
        Put(w,output,BlockType.OutputPanel);w.Structures[output]=new(output,1,false,new(0,-1,0));
        var batteries=new BlockContainer[2];for(int i=0;i<2;i++){var p=gen+new Point3(0,0,1+i);Put(w,p,IndustrialContent.Battery);batteries[i]=w.Containers.Get(p);batteries[i].Restore(batteries[i].Capture() with{EnergyWh=100});}
        var machines=new BlockContainer[3];for(int i=0;i<3;i++){var p=gen+new Point3(2+i,0,0);Put(w,p,BlockType.ElectricFurnace);machines[i]=w.Containers.Get(p);}
        machines[0].SetSlot(0,new(B(BlockType.Sand),64));double before=batteries.Sum(b=>b.EnergyWh);Tick(w);
        Near(batteries.Sum(b=>b.EnergyWh)-before,4000*.25/3600,"Two producers/two batteries surplus conservation");
        C(batteries.All(b=>b.BatteryFlowWatts<=2000.0001),"Per-battery charge limit");
        w.Containers.Get(gen).SetSlot(0,default);Put(w,gen,BlockType.CopperWire);Put(w,solar,BlockType.CopperWire);
        foreach(var machine in machines)machine.SetSlot(0,new(B(BlockType.Sand),64));before=batteries.Sum(b=>b.EnergyWh);Tick(w);
        Near(machines.Sum(m=>m.AllocatedWatts),6000,"Multiple-battery deficit delivery");Near(before-batteries.Sum(b=>b.EnergyWh),6000*.25/3600,"Multiple-battery deficit conservation");
        C(batteries.All(b=>b.BatteryFlowWatts>= -4000.0001),"Per-battery discharge limit");
        foreach(var battery in batteries)battery.Restore(battery.Capture() with{EnergyWh=.001});before=batteries.Sum(b=>b.EnergyWh);Tick(w);
        C(batteries.All(b=>b.EnergyWh<1e-8),"Near-empty batteries failed to exhaust");Near(machines.Sum(m=>m.AllocatedWatts)*.25/3600,before,"Near-empty batteries created energy");
    }
    private static void SteelAndTowers()
    {
        var machine=new BlockContainer(default,BlockType.ElectricFurnace,null);machine.SetSlot(0,new(Items.IronIngot,2));machine.SetSlot(1,new(Items.Coal,1));machine.ReceivePower(1000,4);Near(machine.Progress,2,"Steel partial power speed");
        var resumed=new BlockContainer(default,BlockType.ElectricFurnace,null);resumed.Restore(StreamingJson.Decode<BlockEntityState>(StreamingJson.Encode(machine.Capture())));resumed.ReceivePower(2000,6);C(resumed[4]==new ItemStack(IndustrialContent.SteelIngot,2)&&resumed[0].IsEmpty&&resumed[1].IsEmpty,"Steel atomic recipe/restore");
        C(Smelting.Result(Items.IronIngot,BlockType.Furnace)==default&&Smelting.Result(B(BlockType.IronOre),BlockType.Furnace)==Items.IronIngot,"Primitive smelting changed");
        var w=PigChecks.Flat();var p=new Point3(31,1,40);Tower(w,p);Tick(w);C(w.Industry.At(p).Complete,"Tower multiblock pattern");Near(w.Industry.At(p).Watts,3000,"Tower substantial demand");
        C(w.Lighting.Emission(p,IndustrialContent.TowerBase)==0&&w.Lighting.Emission(p+new Point3(0,14,0),IndustrialContent.ArcLamp)==14,"Tower source did not use ordinary block light");
        int changes=w.Industry.Validations;Tick(w);C(changes==w.Industry.Validations,"Tower rescanned while quiet");
        var leg=p+new Point3(1,8,1);Put(w,leg,BlockType.Air);Tick(w);C(!w.Industry.At(p).Complete&&w.Industry.At(p).Watts==0,"Broken tower stayed active");Near(w.Electricity.SupplyAt(p,3000),3000,"Incomplete tower hid live supply");Put(w,leg,IndustrialContent.SteelSupport);Tick(w);Near(w.Industry.At(p).Watts,3000,"Repaired tower");
        var output=p+new Point3(-1,0,0);Put(w,output,BlockType.CopperWire);Tick(w);Near(w.Industry.At(p).Watts,0,"Tower bypassed output panel");Put(w,output,BlockType.OutputPanel);w.Structures[output]=new(output,1,false,new(0,-1,0));Tick(w);Near(w.Industry.At(p).Watts,3000,"Tower power restoration");
        using var save=new MemoryStream();WorldSerializer.Write(save,new(w,"Tower",new(40,1,40),0,0));save.Position=0;var loaded=WorldSerializer.Read(save).World;Tick(loaded);C(loaded.Industry.At(p).Complete&&Math.Abs(loaded.Industry.At(p).Watts-3000)<.001,"Saved tower reconstruction");
        foreach(var b in new[]{IndustrialContent.Axle,IndustrialContent.Battery,IndustrialContent.SteelSupport,IndustrialContent.TowerBase,IndustrialContent.ArcLamp}){
            C(Items.Obtainable.Contains(B(b))&&CraftingRecipes.All.ToArray().Any(r=>r.Output.Item==B(b)),"Survival/Creative registration");
            C(MDSM.Audio.BlockSounds.Material(b)==(b==IndustrialContent.Axle?MDSM.Audio.SoundMaterial.Wood:MDSM.Audio.SoundMaterial.Metal),"Industrial material sounds");
            C(MiningRules.Drop(b,new(Items.Tool(ToolTier.Iron,ToolKind.Pickaxe),1),new Random(1))==B(b),"Industrial self-drop");var mesh=new ChunkMeshBuilder();mesh.AppendInventoryItem(b);C(mesh.VertexCount>0,"Industrial item model");
        }
    }
    private static void Shadows()
    {
        var w=new World(173,WorldSize.Normal,false);w.Time.Restore(900);var lamp=new Point3(40,50,40);
        Put(w,lamp,IndustrialContent.ArcLamp);w.Lighting.SetTower(lamp,true);w.Lighting.FlushTowers();
        int At(int distance)=>w.Lighting.Packed(new(lamp.X+distance,lamp.Y,lamp.Z))&15;
        int lastDrop=0,lastLevel=14;
        for(int distance=0;distance<=160;distance++){
            int expected=14-distance*14/160,level=At(distance);
            C(level==expected,$"Tower gradient at {distance}: expected {expected}, got {level}");
            C(w.Lighting.Effective(new Point3(lamp.X+distance,lamp.Y,lamp.Z))==level,"Gameplay light disagreed with tower rendering light");
            if(level!=lastLevel){C(distance-lastDrop is 11 or 12,"Tower gradient did not use 11/12-block steps");lastDrop=distance;lastLevel=level;}
        }
        C(At(12)==13&&At(23)==12&&At(80)==7&&At(159)==1&&At(160)==0&&At(161)==0,"Tower brightness did not fade over its full range");
        int originalRadius=IndustrialBalance.TowerRadius;
        try{
            IndustrialBalance.TowerRadius=140;w.Lighting.FlushTowers();
            C(At(10)==13&&At(20)==12&&At(70)==7&&At(139)==1&&At(140)==0,"Configured tower radius did not rescale every gradient step");
        }finally{IndustrialBalance.TowerRadius=originalRadius;w.Lighting.FlushTowers();}
        // Opaque enclosure, including its roof, blocks light. It may enter an
        // opened doorway and spread around its corner just like a normal lamp.
        for(int y=45;y<=55;y++)for(int z=35;z<=41;z++)for(int x=80;x<=86;x++)if(y==45||y==55||z==35||z==41||x==80||x==86)Put(w,new(x,y,z),BlockType.Stone);
        w.Lighting.FlushTowers();C((w.Lighting.Packed(new(83,50,38))&15)==0,"Opaque enclosure leaked tower light");
        Put(w,new(80,50,38),BlockType.Air);w.Lighting.FlushTowers();C((w.Lighting.Packed(new(83,50,38))&15)>0,"Tower light did not enter a doorway normally");
        var second=new Point3(50,50,40);Put(w,second,IndustrialContent.ArcLamp);w.Lighting.SetTower(second,true);w.Lighting.FlushTowers();C((w.Lighting.Packed(new(200,50,40))&15)==1,"Overlapping tower sources corrupted packed light");
        w.Lighting.SetTower(lamp,false);w.Lighting.FlushTowers();C((w.Lighting.Packed(new(200,50,40))&15)==1,"Turning off one tower removed another tower's light");
        w.Lighting.SetTower(second,false);w.Lighting.FlushTowers();C((w.Lighting.Packed(new(200,50,40))&15)==0,"Tower block light persisted after shutdown");
        C(w.Lighting.TowerLitChunks==0,"Stopped tower retained range fields");
    }
    private static void Streaming()
    {
        string root=Path.Combine(AppContext.BaseDirectory,".industrial5-"+Guid.NewGuid().ToString("N"));World w=null;var p=new Point3(-16,111,0);var battery=p+new Point3(10,0,0);var tower=p+new Point3(20,0,0);var leg=tower+new Point3(1,8,1);
        try{
            w=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);Pump(new(-1,0),()=>Enumerable.Range(-2,3).All(x=>Enumerable.Range(-1,2).All(z=>w.IsLoaded(new Point3(x*16,0,z*16)))));Wheel(w,p);Tower(w,tower);Put(w,battery,IndustrialContent.Battery);w.Containers.Get(battery).Restore(w.Containers.Get(battery).Capture() with{EnergyWh=123.5});Tick(w);
            C(w.Industry.At(p).Complete&&w.Industry.At(tower).Complete,"Streamed multiblocks across negative seams: "+w.Industry.At(p)?.Status+" / "+w.Industry.At(tower)?.Status);
            var copy=w.MeshSnapshot(w.GetChunk(-1L,0L));C(copy.Industry.HiddenRim(new(1,111,0)),"Worker wheel geometry snapshot");
            IndustrialRepairChecks.CheckSurface(w,p,false);IndustrialRepairChecks.CheckSurface(copy,new(0,111,0),false);
            w.UpdateStreaming(new(2,0));Tick(w);Near(w.Industry.At(tower).Watts,3000,"Resident tower outside ordinary simulation window");
            Put(w,leg,BlockType.Air);Tick(w);Pump(new(10,10),()=>!w.IsLoaded(p)&&!w.IsLoaded(tower));C(!w.Industry.Entries.Any()&&w.Electricity.ResidentNodeCount==0,"Retired industrial runtime leaked");
            w.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();w=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);Pump(new(-1,0),()=>Enumerable.Range(-2,3).All(x=>Enumerable.Range(-1,2).All(z=>w.IsLoaded(new Point3(x*16,0,z*16)))));Tick(w);
            Near(w.Containers.Get(battery).EnergyWh,123.5,"Streamed battery charge persistence");C(w.Industry.At(p).Complete&&!w.Industry.At(tower).Complete,"Streamed structure reconstruction");Put(w,leg,IndustrialContent.SteelSupport);Tick(w);C(w.Industry.At(tower).Complete&&Math.Abs(w.Industry.At(tower).Watts-3000)<.001,"Streamed tower repair/power: "+w.Industry.At(tower).Status+" watts="+w.Industry.At(tower).Watts+" gen="+w.Containers.Get(tower+new Point3(-2,0,0)).Burn+" stats="+w.Electricity.Statistics(tower+new Point3(-2,0,0)));
        }finally{w?.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();if(Directory.Exists(root))Directory.Delete(root,true);}
        void Pump(ChunkAddress focus,Func<bool> ready){var watch=Stopwatch.StartNew();do{w.UpdateStreaming(focus);Tick(w);if(w.ChunkLifecycle.Error is Exception e)throw e;if(watch.Elapsed.TotalSeconds>60)throw new TimeoutException();Thread.Sleep(1);}while(!ready());}
    }
}
