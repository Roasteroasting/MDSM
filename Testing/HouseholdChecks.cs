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
using MDSM.Entities;
namespace MDSM.Testing;
internal static class HouseholdChecks
{
    private static void C(bool b,string m){if(!b)throw new Exception(m);}
    private static void Near(double a,double b,string m)=>C(Math.Abs(a-b)<.001,m+": "+a+" != "+b);
    private static Point3 Add(Point3 o,int x,int y,int z)=>new(o.X+x,o.Y+y,o.Z+z);
    internal static Point3[] Build(World w,Point3 offset,bool coal=false)
    {
        var source=Add(offset,20,5,20);var output=Add(offset,21,5,20);var sw=Add(offset,23,5,20);var outlet=Add(offset,24,5,22);
        w.Time.Restore(coal?900:300);
        void Put(Point3 p,BlockType b){w.SetBlock(p.X,p.Y,p.Z,b);C(w.GetBlock(p.X,p.Y,p.Z)==b,"Fixture circuit placement");}
        Put(source,coal?BlockType.CoalGenerator:BlockType.SolarPanel);if(coal)w.Containers.Get(source).SetSlot(0,new(Items.Charcoal,2));
        Put(Add(offset,20,5,21),BlockType.AccessPanel);Put(output,BlockType.OutputPanel);w.Structures[output]=new(output,1,false,new(0,-1,0));
        Put(Add(offset,22,5,20),BlockType.CopperWire);Put(sw,BlockType.PowerSwitch);w.Structures[sw]=new(sw,1,false,new(0,-1,0));Put(Add(offset,24,5,20),BlockType.CopperWire);
        Put(outlet+new Point3(0,0,-1),BlockType.Stone);Put(outlet,BlockType.Air);C(HouseholdElectrical.Place(w,outlet,HouseholdElectrical.Outlet,new(0,0,-1),default),"Outlet mount");
        var blocks=new[]{HouseholdElectrical.Bulb,HouseholdElectrical.WallLamp,HouseholdElectrical.CeilingLamp,HouseholdElectrical.Lantern,HouseholdElectrical.Bulb,HouseholdElectrical.WallLamp};var cells=new Point3[6];
        for(int i=0;i<6;i++){var p=cells[i]=Add(offset,25+i,5,22);var support=i is 1 or 5?new Point3(0,0,-1):new(0,1,0);Put(p,BlockType.Air);Put(p+support,BlockType.Stone);C(HouseholdElectrical.Place(w,p,blocks[i],support,default),"Fixture mount");}
        return cells;
    }
    private static void Tick(World w)=>w.Electricity.Update(.25);
    internal static void Run()
    {
        var w=PigChecks.Flat();var cells=Build(w,default);var source=new Point3(20,5,20);var sw=new Point3(23,5,20);var output=new Point3(21,5,20);var outlet=new Point3(24,5,22);
        Tick(w);C(cells.Take(5).All(p=>w.Household.Level(p)==14)&&w.Household.Level(cells[5])==0,"Five-device shared lighting circuit");
        Near(w.Electricity.Statistics(output).Consumption,230,"Fixture watt demand");C(w.Electricity.Statistics(sw).Attached==6,"Switch attached fixtures");
        C((w.Lighting.Packed(cells[0]+new Point3(0,-1,0))&15)>0,"Powered fixture did not illuminate surrounding blocks");
        int changes=w.Household.LightChanges,builds=w.Electricity.TopologyBuilds;for(int i=0;i<20;i++)Tick(w);C(w.Household.LightChanges==changes&&w.Electricity.TopologyBuilds==builds,"Steady lights repeatedly invalidated lighting/topology");
        var concealedCeiling=new Point3(24,3,20);w.SetBlock(24,4,20,BlockType.Stone);C(HouseholdElectrical.Place(w,concealedCeiling,HouseholdElectrical.CeilingLamp,new(0,1,0),default),"Concealed ceiling fixture");Tick(w);C(w.Household.Level(concealedCeiling)==14,"Wire above ceiling did not power mounted fixture");w.Toggle(sw);Tick(w);C(w.Household.Level(concealedCeiling)==0,"Concealed fixture bypassed switch");w.Toggle(sw);w.SetBlock(24,3,20,BlockType.Air);Tick(w);
        w.Weather.Restore(new(300,180,20,20,128,1));Tick(w);C(cells.Take(5).All(p=>w.Household.Level(p)<14&&w.Household.Level(p)>0),"Small power shortage did not dim fixtures");w.Weather.Restore(new(300,0,20,20,128,1));Tick(w);
        C(w.Toggle(sw),"Household switch toggle");Tick(w);C(cells.All(p=>w.Household.Level(p)==0),"Off switch lights");C((w.Lighting.Packed(cells[0]+new Point3(0,-1,0))&15)==0,"Stale block-light after switch-off");w.Toggle(sw);Tick(w);
        var switchSocket=new Point3(24,5,20);w.SetBlock(switchSocket.X,switchSocket.Y,switchSocket.Z,BlockType.Air);C(HouseholdElectrical.Place(w,switchSocket,HouseholdElectrical.Outlet,new(-1,0,0),default),"Switch-face outlet");Tick(w);w.Toggle(sw);Tick(w);C(cells.All(p=>w.Household.Level(p)==0),"Outlet bridged around an off switch");w.Toggle(sw);w.SetBlock(switchSocket.X,switchSocket.Y,switchSocket.Z,BlockType.CopperWire);Tick(w);
        w.SetBlock(output.X,output.Y,output.Z,BlockType.CopperWire);Tick(w);C(cells.All(p=>w.Household.Level(p)==0),"Outlet bypassed required output panel");w.SetBlock(output.X,output.Y,output.Z,BlockType.OutputPanel);w.Structures[output]=new(output,1,false,new(0,-1,0));w.Electricity.Invalidate();Tick(w);
        var machine=new Point3(24,5,23);w.SetBlock(machine.X,machine.Y,machine.Z,BlockType.ElectricFurnace);var furnace=w.Containers.Get(machine);furnace.SetSlot(0,new(Items.FromBlock(BlockType.Sand),64));Tick(w);
        double ratio=w.Household.Allocated(cells[0])/HouseholdElectrical.BulbWatts;
        C(ratio>0&&ratio<1&&w.Household.Level(cells[0])>0&&w.Household.Level(cells[0])<14,"Brownout did not dim light");Near(w.Household.Allocated(cells[1])/HouseholdElectrical.WallLampWatts,ratio,"Proportional lamp allocation");Near(furnace.AllocatedWatts/furnace.MaximumWatts,ratio,"Mixed industrial/lighting proportional allocation");C(cells.Count(p=>w.Household.Level(p)>0)==4,"Mixed switch exceeded five devices");
        w.Time.Restore(900);Tick(w);C(cells.All(p=>w.Household.Level(p)==0),"Solar shutdown retained light");
        w.SetBlock(source.X,source.Y,source.Z,BlockType.CoalGenerator);var generator=w.Containers.Get(source);generator.SetSlot(0,new(Items.Coal,1));Tick(w);C(w.Household.Level(cells[0])>0,"Coal-powered household light");generator.Generate(100);Tick(w);C(cells.All(p=>w.Household.Level(p)==0),"Fuel exhaustion retained light");
        generator.SetSlot(0,new(Items.Charcoal,1));Tick(w);var beforeMount=w.BlockState(outlet);using var stream=new MemoryStream();WorldSerializer.Write(stream,new(w,"Household",new(40,1,40),0,0));stream.Position=0;var loaded=WorldSerializer.Read(stream).World;C(loaded.BlockState(outlet).Equals(beforeMount),"Outlet mounting state persistence");Tick(loaded);C(loaded.Household.Level(cells[0])==w.Household.Level(cells[0]),"Loaded lamp did not re-register power/emission");
        // Adjacent concealed outlets form a passive loop; they cannot duplicate generation.
        var loop=new Point3(25,5,23);w.SetBlock(loop.X,loop.Y,loop.Z,BlockType.Air);w.SetBlock(25,5,24,BlockType.Stone);C(HouseholdElectrical.Place(w,loop,HouseholdElectrical.Outlet,new(0,0,1),default),"Loop outlet");w.SetBlock(source.X,source.Y,source.Z,BlockType.SolarPanel);w.Time.Restore(300);Tick(w);Near(w.Electricity.Statistics(source).Consumption,750,"Outlet loop duplicated power");
        var wall=outlet+new Point3(0,0,-1);w.SetBlock(wall.X,wall.Y,wall.Z,BlockType.Air);Tick(w);C(w.GetBlock(outlet.X,outlet.Y,outlet.Z)==BlockType.Air&&cells.All(p=>w.Household.Level(p)==0),"Removed outlet support retained circuit");
        var mounts=new[]{new Point3(-1,0,0),new(1,0,0),new(0,-1,0),new(0,1,0),new(0,0,-1),new(0,0,1)};
        Span<BoundingBox> boxes=stackalloc BoundingBox[9];
        foreach(var block in new[]{HouseholdElectrical.Bulb,HouseholdElectrical.WallLamp,HouseholdElectrical.CeilingLamp,HouseholdElectrical.Lantern,HouseholdElectrical.Outlet})foreach(var mount in mounts){var p=new Point3(35,4,35);w.SetBlock(p.X,p.Y,p.Z,BlockType.Air);var anchor=p+mount;w.SetBlock(anchor.X,anchor.Y,anchor.Z,BlockType.Stone);bool placed=HouseholdElectrical.Place(w,p,block,mount,default);C(placed==HouseholdElectrical.ValidMount(block,mount),"Invalid mounting face accepted");if(!placed)continue;C(w.BlockBoxes(p,boxes)>0&&w.BlockBoxes(p,boxes,true)==0,"Fixture selection/invisible cube collision");var mesh=new ChunkMeshBuilder();mesh.BuildBlock(w,p);C(mesh.VertexCount>0,"Mounted fixture geometry");var drops=new DroppedItems(w);C(new MiningController().Update(w,drops,new(p,default,1),true,2,new Inventory())&&drops.Entities.Single().Item==Items.FromBlock(block),"Fixture mining/drop");}
        var supported=new Point3(35,4,35);var supportWall=supported+new Point3(0,0,-1);C(HouseholdElectrical.Place(w,supported,HouseholdElectrical.WallLamp,new(0,0,-1),default),"Support-drop fixture");var supportLoot=new DroppedItems(w);var pick=new Inventory();pick.SetSlot(0,new(Items.Tool(ToolTier.Wood,ToolKind.Pickaxe),1));C(new MiningController().Update(w,supportLoot,new(supportWall,default,1),true,5,pick)&&supportLoot.Entities.Any(e=>e.Item==Items.FromBlock(HouseholdElectrical.WallLamp))&&w.GetBlock(supported.X,supported.Y,supported.Z)==BlockType.Air,"Support mining lost fixture drop");
        Streaming();Console.WriteLine("PASS: Shared residential loads, concealed outlets, required outputs, five-device switches, dimming/block-light, shutdown, geometry, drops and saves.");
    }
    private static void Streaming()
    {
        string root=Path.Combine(AppContext.BaseDirectory,".household-"+Guid.NewGuid().ToString("N"));World w=null;var offset=new Point3(-40,115,-20);var sw=Add(offset,23,5,20);Point3[] cells=null;
        try{w=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);Pump(new(-1,0),()=>w.IsLoaded(Add(offset,20,5,20))&&w.IsLoaded(Add(offset,30,5,22)));cells=Build(w,offset,true);Tick(w);C(w.Household.Level(cells[0])==14,"Negative-seam concealed circuit");var snapshot=w.MeshSnapshot(w.GetChunk(-1L,0L));var relative=new Point3(cells[0].X+16,cells[0].Y,cells[0].Z);C(snapshot.Household.Level(relative)==14,"Worker snapshot lost powered appearance");var mesh=new ChunkMeshBuilder();mesh.Build(snapshot,snapshot.GetChunk(0L,0L));C(mesh.VertexCount>0,"Household streamed mesh");w.Toggle(sw);Tick(w);Pump(new(10,10),()=>!w.IsLoaded(cells[0]));C(w.Household.Allocated(cells[0])==0&&w.Household.Level(cells[0])==0,"Retired lamp runtime leaked");w.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();w=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);Pump(new(-1,0),()=>w.IsLoaded(cells[0])&&w.IsLoaded(sw));Tick(w);C(w.Household.Level(cells[0])==0&&w.Structure(sw).Open,"Off switch lost on reload");w.Toggle(sw);Tick(w);C(w.Household.Level(cells[0])==14,"Reloaded household circuit failed");}
        finally{w?.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();if(Directory.Exists(root))Directory.Delete(root,true);}
        void Pump(ChunkAddress focus,Func<bool> ready){var watch=Stopwatch.StartNew();do{w.UpdateStreaming(focus);Tick(w);if(w.ChunkLifecycle.Error is Exception e)throw e;if(watch.Elapsed.TotalSeconds>60)throw new TimeoutException();Thread.Sleep(1);}while(!ready());}
    }
    internal static void Graphics(GraphicsDevice device,TextureAtlas atlas)
    {
        var w=PigChecks.Flat();var lamps=Build(w,default,true);for(int x=23;x<=32;x++)for(int y=1;y<=6;y++)w.SetBlock(x,y,21,BlockType.Stone);Tick(w);
        using var target=new RenderTarget2D(device,960,540,false,SurfaceFormat.Color,DepthFormat.Depth24);using var renderer=new WorldRenderer(device,atlas,w);var camera=new Camera{Position=new(28,6.3f,30)};camera.RestoreOrientation(0,-.22f);
        Color[] on=null;
        foreach(bool powered in new[]{true,false}){if(!powered){w.Toggle(new(23,5,20));Tick(w);}device.SetRenderTarget(target);device.Clear(WorldRenderer.SkyColor);RenderingPerformanceChecks.Warm(renderer,camera);renderer.Draw(camera,null);device.SetRenderTarget(null);var pixels=new Color[960*540];target.GetData(pixels);if(powered)on=pixels;else C(pixels.Where((p,i)=>p!=on[i]).Count()>100,"Powered household scene did not change");using(var file=File.Create(Path.Combine(AppContext.BaseDirectory,"household-"+(powered?"on":"off")+".png")))target.SaveAsPng(file,960,540);device.Textures[0]=null;device.Textures[0]=atlas.Texture;}
        Console.WriteLine("PASS: Textured household fixture/outlet models, mounted geometry, live switched block-light and distinct powered/off GPU scenes.");
    }
}
