using System;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.Worlds;
namespace MDSM.Testing;

internal static class HouseholdRevisionChecks
{
    private static void C(bool value,string message){if(!value)throw new Exception(message);}
    private static void Tick(World w)=>w.Electricity.Update(.25);
    internal static void Run()
    {
        var w=PigChecks.Flat();var lights=DomesticCableChecks.Build(w,default);
        // Replace the old inline gate with ordinary cable. The switch is on a
        // vertical branch, with no output terminal and no fixture beside it.
        var old=new Point3(25,5,22);w.SetBlock(25,5,22,BlockType.Air);C(HouseholdElectrical.Place(w,old,HouseholdElectrical.Cable,new(0,0,-1),default),"Inline cable");
        var sw=new Point3(30,6,22);w.SetBlock(30,6,21,BlockType.Stone);C(HouseholdElectrical.Place(w,sw,HouseholdElectrical.LightSwitch,new(0,0,-1),default),"Branch switch");Tick(w);C(lights.All(p=>w.Household.Level(p)==14),"Branch on");
        // Use the same right-click interaction as real play, not only World.Toggle.
        var session=new GameSession("branch",new(w,"Branch interaction",new(45,1,45),0,0));
        C(SurvivalInteractions.Use(session,new(sw,default,1)),"Switch interaction");Tick(w);C(lights.All(p=>w.Household.Level(p)==0),"Branch switch did not disable circuit");
        using var save=new MemoryStream();WorldSerializer.Write(save,new(w,"Branch switch",new(45,1,45),0,0));save.Position=0;var restored=WorldSerializer.Read(save).World;Tick(restored);C(lights.All(p=>restored.Household.Level(p)==0),"Branch off save");restored.Toggle(sw);Tick(restored);C(lights.All(p=>restored.Household.Level(p)==14),"Branch on reload");
        // Direction-independent attachment at the outlet is also a valid branch.
        w.SetBlock(sw.X,sw.Y,sw.Z,BlockType.Air);var outletSwitch=new Point3(22,6,22);w.SetBlock(22,6,21,BlockType.Stone);C(HouseholdElectrical.Place(w,outletSwitch,HouseholdElectrical.LightSwitch,new(0,0,-1),default),"Outlet switch");Tick(w);w.Toggle(outletSwitch);Tick(w);C(lights.All(p=>w.Household.Level(p)==0),"Outlet branch switch");w.SetBlock(22,6,22,BlockType.Air);Tick(w);C(lights.All(p=>w.Household.Level(p)==14),"Removed branch switch retained control");
        Corners();MaterialsAndSprites();Console.WriteLine("PASS: Real branch-switch interaction, outlet control, saved off state, all outside/inside cable edges, portable sprites and material blocks.");
    }
    private static void Corners()
    {
        var w=PigChecks.Flat();var p=new Point3(63,5,63);Span<Point3> neighbors=stackalloc Point3[10];Span<BoundingBox> a=stackalloc BoundingBox[24],b=stackalloc BoundingBox[24];
        foreach(var m in ElectricalNetwork.Directions)foreach(var d in ElectricalNetwork.Directions){
            if(HouseholdConnections.Dot(m,d)!=0)continue;
            Clear();var anchor=p+m;Put(anchor,BlockType.Stone);var q=p+m+d;var n=new Point3(-d.X,-d.Y,-d.Z);
            Mount(p,m);Mount(q,n);int links=HouseholdConnections.Neighbors(w,p,neighbors);C(neighbors[..links].Contains(q),"Outside edge not electrically joined");
            int ac=HouseholdCableGeometry.Boxes(w,p,m,a),bc=HouseholdCableGeometry.Boxes(w,q,n,b);bool meets=false;
            for(int i=0;i<ac;i++)for(int j=0;j<bc;j++){var moved=new BoundingBox(b[j].Min+new Vector3(q.X-p.X,q.Y-p.Y,q.Z-p.Z),b[j].Max+new Vector3(q.X-p.X,q.Y-p.Y,q.Z-p.Z));meets|=a[i].Intersects(moved);}
            C(meets,"Outside cable geometry gap");
            var hub=HouseholdCableGeometry.Hub(m);for(int i=0;i<ac;i++)C(Math.Abs(Vector3.Dot((a[i].Min+a[i].Max)*.5f-hub,new Vector3(m.X,m.Y,m.Z)))<.00001,"Cable floated away from its supporting face");
            // Inside corner: neighbor bends along both real walls, not midair.
            Clear();q=p+d;Put(p+m,BlockType.Stone);Put(q+m,BlockType.Stone);Put(q+d,BlockType.Stone);Mount(p,m);Mount(q,d);
            links=HouseholdConnections.Neighbors(w,p,neighbors);C(neighbors[..links].Contains(q),"Inside corner connection");ac=HouseholdCableGeometry.Boxes(w,p,m,a);bc=HouseholdCableGeometry.Boxes(w,q,d,b);meets=false;
            for(int i=0;i<ac;i++)for(int j=0;j<bc;j++)meets|=a[i].Intersects(new BoundingBox(b[j].Min+new Vector3(d.X,d.Y,d.Z),b[j].Max+new Vector3(d.X,d.Y,d.Z)));
            C(meets,"Inside cable geometry gap");
        }
        // Perpendicular wall/ceiling fixture terminals must meet the cable at
        // the same shared-face point, rather than each ending at its own height.
        Clear();Put(p+new Point3(0,0,-1),BlockType.Stone);var lamp=p+new Point3(1,0,0);Put(lamp+new Point3(0,1,0),BlockType.Stone);Mount(p,new(0,0,-1));C(HouseholdElectrical.Place(w,lamp,HouseholdElectrical.Bulb,new(0,1,0),default),"Perpendicular bulb");
        int wireParts=HouseholdCableGeometry.Boxes(w,p,new(0,0,-1),a),leads=HouseholdCableGeometry.Boxes(w,lamp,new(0,1,0),b,terminal:true);bool joined=false;
        for(int i=0;i<wireParts;i++)for(int j=0;j<leads;j++)joined|=a[i].Intersects(new BoundingBox(b[j].Min+Vector3.Right,b[j].Max+Vector3.Right));C(joined,"Cable did not meet fixture terminal lead");
        void Clear(){for(int y=3;y<=7;y++)for(int z=61;z<=65;z++)for(int x=61;x<=65;x++)w.SetBlock(x,y,z,BlockType.Air);}
        void Put(Point3 cell,BlockType block)=>w.SetBlock(cell.X,cell.Y,cell.Z,block);
        void Mount(Point3 cell,Point3 m)=>C(HouseholdElectrical.Place(w,cell,HouseholdElectrical.Cable,m,default),"Corner cable mount");
    }
    private static void MaterialsAndSprites()
    {
        var w=PigChecks.Flat();int x=40;
        foreach(var (block,material,tier) in new[]{(MaterialBlocks.Iron,Items.IronIngot,ToolTier.Stone),(MaterialBlocks.Coal,Items.Coal,ToolTier.Wood),(MaterialBlocks.Diamond,Items.Diamond,ToolTier.Iron)}){
            var item=Items.FromBlock(block);var grid=new CraftingGrid(3);for(int i=0;i<9;i++)grid.SetSlot(i,new(material,1));C(grid.Preview==new ItemStack(item,1),"Storage recipe");grid=new CraftingGrid(2);grid.SetSlot(3,new(item,1));C(grid.Preview==new ItemStack(material,9),"Storage decompression");
            var cell=new Point3(x++,2,40);w.SetBlock(cell.X,cell.Y,cell.Z,block);C(Blocks.IsOpaque(block)&&w.IsSolid(cell.X,cell.Y,cell.Z),"Storage solidity");var tool=new ItemStack(Items.Tool(tier,ToolKind.Pickaxe),1);C(MiningRules.Drop(block,tool,new Random(1))==item,"Storage harvest");C(!MiningRules.Harvests(block,default),"Bare hand storage harvest");var mesh=new ChunkMeshBuilder();mesh.BuildBlock(w,cell);C(mesh.VertexCount>=24&&mesh.VertexCount<=36,"Storage mesh");
            C(CreativeCategories.For(item)==CreativeCategory.BuildingBlocks,"Storage Creative category");
        }
        var gen=new Point3(45,2,40);w.SetBlock(gen.X,gen.Y,gen.Z,BlockType.CoalGenerator);var entity=w.Containers.Get(gen);entity.SetSlot(0,new(Items.FromBlock(MaterialBlocks.Coal),1));C(entity.Generate(.25)==6000&&entity.BurnTotal==720,"Coal block fuel value");
        using var save=new MemoryStream();WorldSerializer.Write(save,new(w,"Material blocks",new(45,1,45),0,0));save.Position=0;var restored=WorldSerializer.Read(save).World;for(int i=0;i<3;i++)C(restored.GetBlock(40+i,2,40)==w.GetBlock(40+i,2,40),"Storage save");C(restored.Containers.Get(gen).BurnTotal==720,"Coal fuel save");
        var inventory=new Inventory();foreach(var block in new[]{BlockType.Door,BlockType.Sign,BlockType.SolarPanel,BlockType.CopperWire,HouseholdElectrical.Cable,HouseholdElectrical.Outlet,HouseholdElectrical.LightSwitch}){
            var item=Items.FromBlock(block);inventory.SetSlot(0,new(item,1));C(Items.IsSprite(item)&&ViewModelSelection.Select(GameState.Playing,inventory).Kind==ViewModelKind.Sprite,"Portable block did not select sprite");
        }
        foreach(var item in Items.Obtainable)if(GlassConstruction.Product(item,out var block,out _)&&(block==GlassConstruction.Door||block==GlassConstruction.Trapdoor))C(Items.IsSprite(item),"Glass door variant sprite");
    }
    internal static void Graphics(GraphicsDevice device,TextureAtlas atlas)
    {
        var items=new[]{BlockType.Door,BlockType.Sign,BlockType.SolarPanel,BlockType.CopperWire,HouseholdElectrical.Cable,HouseholdElectrical.Outlet,HouseholdElectrical.LightSwitch,GlassConstruction.Door,GlassConstruction.Trapdoor,WoodenTrapdoors.Block}.Select(Items.FromBlock).Concat(new[]{GlassConstruction.Item(GlassConstruction.Door,15),GlassConstruction.Item(GlassConstruction.Trapdoor,12)}).ToArray();
        using var view=new RenderTarget2D(device,960,540,false,SurfaceFormat.Color,DepthFormat.Depth24);using var batch=new SpriteBatch(device);using var pixel=new Texture2D(device,1,1);pixel.SetData(new[]{Color.White});
        device.SetRenderTarget(view);device.Clear(new Color(35,40,50));batch.Begin(samplerState:SamplerState.PointClamp);
        for(int i=0;i<items.Length;i++){C(!atlas.Icons.IsModel(items[i]),"Portable item still uses icon block model");MDSM.UI.ItemIcons.Draw(batch,atlas,pixel,new(items[i],1),new Rectangle(10+i%6*155,20+i/6*180,135,150),false);}
        batch.End();device.SetRenderTarget(null);Save("portable-block-icons.png");
        using var held=new FirstPersonRenderer(device,atlas);var inventory=new Inventory();foreach(var item in items){inventory.SetSlot(0,new(item,1));device.SetRenderTarget(view);device.Clear(new Color(35,40,50));held.Draw(GameState.Playing,inventory);device.SetRenderTarget(null);var pixels=new Color[960*540];view.GetData(pixels);C(pixels.Count(c=>c!=new Color(35,40,50))>50,"Portable sprite invisible in hand");Save("portable-held-"+item.Value+".png");}
        var w=PigChecks.Flat();w.Time.Restore(900);void Put(int x,int y,int z,BlockType b)=>w.SetBlock(x,y,z,b);
        for(int y=1;y<=5;y++)for(int x=29;x<=30;x++)Put(x,y,22,BlockType.Stone);
        Put(31,5,22,BlockType.Stone);Put(27,2,21,BlockType.CoalGenerator);w.Containers.Get(new(27,2,21)).SetSlot(0,new(Items.Coal,1));Put(28,2,21,BlockType.OutputPanel);w.Structures[new(28,2,21)]=new(new(28,2,21),1,false,new(0,-1,0));Put(29,2,21,BlockType.CopperWire);Put(30,2,21,BlockType.CopperWire);
        Mount(new(30,2,23),HouseholdElectrical.Outlet,new(0,0,-1));Mount(new(30,3,23),HouseholdElectrical.Cable,new(0,0,-1));Mount(new(31,3,22),HouseholdElectrical.Cable,new(-1,0,0));Mount(new(29,3,23),HouseholdElectrical.LightSwitch,new(0,0,-1));Mount(new(31,4,22),HouseholdElectrical.Bulb,new(0,1,0));
        C(w.PlaceGlass(new(31,2,24),WoodenTrapdoors.Block,0,0,default),"GPU wooden hatch");
        Put(28,1,24,MaterialBlocks.Iron);Put(29,1,24,MaterialBlocks.Coal);Put(30,1,24,MaterialBlocks.Diamond);
        Tick(w);C(w.Household.Level(new(31,4,22))==14,"Outside edge did not carry power");using var renderer=new WorldRenderer(device,atlas,w);var camera=new Camera{Position=new(33,5.5f,28)};camera.RestoreOrientation(.3f,-.2f);
        Color[] on=null;foreach(bool powered in new[]{true,false}){if(!powered){w.Toggle(new(29,3,23));Tick(w);}device.SetRenderTarget(view);device.Clear(WorldRenderer.SkyColor);RenderingPerformanceChecks.Warm(renderer,camera);renderer.Draw(camera,null);device.SetRenderTarget(null);var pixels=new Color[960*540];view.GetData(pixels);if(powered)on=pixels;else C(pixels.Where((p,i)=>p!=on[i]).Count()>50,"Branch GPU scene did not change");Save("cable-corner-branch-"+(powered?"on":"off")+".png");}
        device.Textures[0]=null;device.Textures[0]=atlas.Texture;
        Console.WriteLine("PASS: Portable icon/held sprites, stained tint, material cubes, powered outside-corner cable and branch-switched GPU lighting.");
        void Mount(Point3 p,BlockType b,Point3 m)=>C(HouseholdElectrical.Place(w,p,b,m,default),"GPU mounted household part");
        void Save(string name){using var file=File.Create(Path.Combine(AppContext.BaseDirectory,name));view.SaveAsPng(file,view.Width,view.Height);}
    }
}
