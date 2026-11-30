using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;
using MDSM.Inventories;
using MDSM.Gameplay;
using MDSM.Persistence;
using MDSM.Rendering;
namespace MDSM.Testing;
internal static class DomesticCableChecks
{
    private static void C(bool b,string m){if(!b)throw new Exception(m);}
    private static Point3 P(Point3 o,int x,int y,int z)=>new(o.X+x,o.Y+y,o.Z+z);
    private static void Tick(World w)=>w.Electricity.Update(.25);
    internal static Point3[] Build(World w,Point3 o)
    {
        w.Time.Restore(300);
        void Put(int x,int y,int z,BlockType b){var p=P(o,x,y,z);w.SetBlock(p.X,p.Y,p.Z,b);}
        void Mounted(int x,int y,int z,BlockType b,Point3 mount){var p=P(o,x,y,z);var anchor=p+mount;w.SetBlock(anchor.X,anchor.Y,anchor.Z,BlockType.Stone);Put(x,y,z,BlockType.Air);C(HouseholdElectrical.Place(w,p,b,mount,default),"Domestic mount");}
        Put(20,5,20,BlockType.SolarPanel);Put(20,5,21,BlockType.AccessPanel);Put(21,5,20,BlockType.OutputPanel);var panel=P(o,21,5,20);w.Structures[panel]=new(panel,1,false,new(0,-1,0));Put(22,5,20,BlockType.CopperWire);
        Mounted(22,5,22,HouseholdElectrical.Outlet,new(0,0,-1));
        for(int x=23;x<=33;x++)Mounted(x,5,22,x==25?HouseholdElectrical.LightSwitch:HouseholdElectrical.Cable,new(0,0,-1));
        var lights=new Point3[7];for(int i=0;i<7;i++){Mounted(34+i,5,22,HouseholdElectrical.Bulb,new(0,1,0));lights[i]=P(o,34+i,5,22);}
        return lights;
    }
    internal static void Run()
    {
        var w=PigChecks.Flat();var lights=Build(w,default);var sw=new Point3(25,5,22);Tick(w);
        C(lights.All(p=>w.Household.Level(p)==14),"Household switch incorrectly limited to five lights");
        C(w.Electricity.Statistics(new(20,5,20)).Consumption==280&&w.Electricity.Statistics(new(20,5,20)).Outputs==1,"House adapters duplicated consumption/output count");
        int builds=w.Electricity.TopologyBuilds,changes=w.Household.LightChanges;for(int i=0;i<12;i++)Tick(w);C(w.Electricity.TopologyBuilds==builds&&w.Household.LightChanges==changes,"Quiet household cable rebuilt topology/light");
        w.Weather.Restore(new(300,180,20,20,128,1));Tick(w);C(lights.All(p=>w.Household.Level(p)>0&&w.Household.Level(p)<14)&&Math.Abs(lights.Sum(p=>w.Household.Allocated(p))-225)<.001,"Household cable brownout allocation");w.Weather.Restore(new(300,0,20,20,128,1));Tick(w);
        C(w.Toggle(sw),"Light switch click");Tick(w);C(lights.All(p=>w.Household.Level(p)==0),"Open household switch leaked power");w.Toggle(sw);Tick(w);
        foreach(var p in new[]{new Point3(33,5,23),new(34,5,23)}){w.SetBlock(p.X,p.Y,p.Z,BlockType.ElectricFurnace);w.Containers.Get(p).SetSlot(0,new(Items.FromBlock(BlockType.Sand),64));}
        // A second outlet connected to household cable must not feed utility loads backwards.
        var outlet=new Point3(33,5,24);w.SetBlock(33,5,25,BlockType.Stone);C(HouseholdElectrical.Place(w,outlet,HouseholdElectrical.Outlet,new(0,0,1),default),"Return outlet");
        foreach(int z in new[]{23,24}){w.SetBlock(32,4,z,BlockType.Stone);C(HouseholdElectrical.Place(w,new(32,5,z),HouseholdElectrical.Cable,new(0,-1,0),default),"Corner cable");}
        Tick(w);C(w.Containers.Get(new(33,5,23)).AllocatedWatts==0&&w.Containers.Get(new(34,5,23)).AllocatedWatts==0,"Cable backfed machinery through a fixture/outlet");
        w.SetBlock(20,4,19,BlockType.Stone);C(HouseholdElectrical.Place(w,new(20,5,19),HouseholdElectrical.Cable,new(0,-1,0),default),"Generator-touching cable fixture");w.SetBlock(19,6,19,BlockType.Stone);C(HouseholdElectrical.Place(w,new(19,5,19),HouseholdElectrical.Bulb,new(0,1,0),default),"Probe bulb");Tick(w);C(w.Household.Level(new(19,5,19))==0&&!w.Electricity.HouseholdPort(new(20,5,20),new(0,0,-1)),"Cable connected directly to generator");C(!w.Electricity.Connects(new(23,5,22),new(-1,0,0)),"Copper visually connected to household cable");
        w.SetBlock(21,5,20,BlockType.CopperWire);Tick(w);C(lights.All(p=>w.Household.Level(p)==0),"House cable bypassed output requirement");w.SetBlock(21,5,20,BlockType.OutputPanel);w.Structures[new(21,5,20)]=new(new(21,5,20),1,false,new(0,-1,0));w.Electricity.Invalidate();Tick(w);
        var mesh=new ChunkMeshBuilder();mesh.BuildBlock(w,new(32,5,23));C(mesh.VertexCount>0,"Corner cable geometry");Span<BoundingBox> boxes=stackalloc BoundingBox[16];int count=HouseholdCableGeometry.Boxes(w,new(24,5,22),new(0,0,-1),boxes);C(count>0&&boxes[0].Max.Z-boxes[0].Min.Z<=1f/16+.00001,"Cable thicker than household design");
        // Concealed feed to the switch input uses household cable, not utility wire.
        w.SetBlock(24,5,22,BlockType.Air);w.SetBlock(24,4,20,BlockType.Stone);w.SetBlock(25,4,20,BlockType.Stone);C(HouseholdElectrical.Place(w,new(24,5,20),HouseholdElectrical.Cable,new(0,-1,0),default),"Hidden feed");C(HouseholdElectrical.Place(w,new(25,5,20),HouseholdElectrical.Cable,new(0,-1,0),default),"Hidden switch terminal");
        // Link the hidden cable to the original outlet with a household run around its wall.
        foreach(var p in new[]{new Point3(23,5,22),new(23,5,21),new(23,5,20)}){w.SetBlock(p.X,p.Y-1,p.Z,BlockType.Stone);w.SetBlock(p.X,p.Y,p.Z,BlockType.Air);C(HouseholdElectrical.Place(w,p,HouseholdElectrical.Cable,new(0,-1,0),default),"Hidden routing");}
        Tick(w);C(lights.All(p=>w.Household.Level(p)==14),"Concealed switch feed failed");w.Toggle(sw);Tick(w);
        using var stream=new MemoryStream();var inventory=new Inventory();inventory.SetSlot(0,new(Items.FromBlock(HouseholdElectrical.Cable),12));WorldSerializer.Write(stream,new(w,"Domestic cable",new(45,1,45),0,0,inventory));stream.Position=0;var restored=WorldSerializer.Read(stream);Tick(restored.World);C(restored.World.Structure(sw).Open&&lights.All(p=>restored.World.Household.Level(p)==0)&&restored.Inventory[0].Count==12,"Domestic save state");restored.World.Toggle(sw);Tick(restored.World);C(lights.All(p=>restored.World.Household.Level(p)==14),"Reloaded household branch");
        Streaming();Console.WriteLine("PASS: Household cable domains, small switches, seven lights, gate isolation, generator/machine rejection, corners, concealed feeds and saves.");
    }
    private static void Streaming()
    {
        string root=Path.Combine(AppContext.BaseDirectory,".domestic-cable-"+Guid.NewGuid().ToString("N"));World w=null;var o=new Point3(-40,115,-20);var sw=P(o,30,6,22);Point3[] lights=null;
        try{w=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);Pump(new(-1,0),()=>w.IsLoaded(P(o,20,5,20))&&w.IsLoaded(P(o,40,5,22)));lights=Build(w,o);var anchor=sw+new Point3(0,0,-1);w.SetBlock(anchor.X,anchor.Y,anchor.Z,BlockType.Stone);C(HouseholdElectrical.Place(w,sw,HouseholdElectrical.LightSwitch,new(0,0,-1),default),"Streamed branch switch");Tick(w);C(lights.All(p=>w.Household.Level(p)==14),"Streamed cable branch");var snapshot=w.MeshSnapshot(w.GetChunk(-1L,0L));var builder=new ChunkMeshBuilder();builder.Build(snapshot,snapshot.GetChunk(0L,0L));C(builder.VertexCount>0,"Cable worker mesh");w.Toggle(sw);Tick(w);Pump(new(10,10),()=>!w.IsLoaded(lights[0]));w.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();w=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);w.Time.Restore(300);Pump(new(-1,0),()=>w.IsLoaded(P(o,20,5,20))&&w.IsLoaded(lights[6]));Tick(w);C(w.Structure(sw).Open&&lights.All(p=>w.Household.Level(p)==0),"Streamed switch lost off state");w.Toggle(sw);Tick(w);C(lights.All(p=>w.Household.Level(p)==14),"Reloaded cable route");}
        finally{w?.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();if(Directory.Exists(root))Directory.Delete(root,true);}
        void Pump(ChunkAddress focus,Func<bool> ready){var watch=Stopwatch.StartNew();do{w.UpdateStreaming(focus);Tick(w);if(w.ChunkLifecycle.Error is Exception e)throw e;if(watch.Elapsed.TotalSeconds>60)throw new TimeoutException();Thread.Sleep(1);}while(!ready());}
    }
    internal static void Graphics(GraphicsDevice device,TextureAtlas atlas)
    {
        var w=PigChecks.Flat();var lamps=Build(w,default);w.SetBlock(20,5,20,BlockType.CoalGenerator);w.Containers.Get(new(20,5,20)).SetSlot(0,new(Items.Charcoal,1));w.Time.Restore(900);Tick(w);
        using var view=new RenderTarget2D(device,960,540,false,SurfaceFormat.Color,DepthFormat.Depth24);using var renderer=new WorldRenderer(device,atlas,w);var camera=new Camera{Position=new(30,7,32)};camera.RestoreOrientation(0,-.25f);Color[] on=null;
        foreach(bool powered in new[]{true,false}){if(!powered){w.Toggle(new(25,5,22));Tick(w);}device.SetRenderTarget(view);device.Clear(WorldRenderer.SkyColor);RenderingPerformanceChecks.Warm(renderer,camera);renderer.Draw(camera,null);device.SetRenderTarget(null);var pixels=new Color[960*540];view.GetData(pixels);if(powered)on=pixels;else C(pixels.Where((p,i)=>p!=on[i]).Count()>100,"House switch had no GPU lighting effect");using(var file=File.Create(Path.Combine(AppContext.BaseDirectory,"domestic-cable-"+(powered?"on":"off")+".png")))view.SaveAsPng(file,960,540);device.Textures[0]=null;device.Textures[0]=atlas.Texture;}
        Console.WriteLine("PASS: Thin household cable, wall light-switch models and separately switched multi-lamp GPU scenes.");
    }
}
