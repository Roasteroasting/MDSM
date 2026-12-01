using System;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.UI;
using MDSM.Worlds;
namespace MDSM.Testing;
internal static partial class CoastalChecks
{
    internal static int RunGraphics(){try{using var game=new Preview();game.Run();return game.Passed?0:1;}catch(Exception e){Console.Error.WriteLine(e);return 1;}}
    private sealed class Preview:Game
    {
        internal bool Passed;
        internal Preview(){_=new GraphicsDeviceManager(this){PreferredBackBufferWidth=960,PreferredBackBufferHeight=540};Content.RootDirectory=Path.Combine(AppContext.BaseDirectory,"Content");IsFixedTimeStep=false;}
        protected override void Draw(GameTime time){using var atlas=new TextureAtlas(Content);Graphics(GraphicsDevice,atlas);Passed=true;Exit();}
    }
    private static void Graphics(GraphicsDevice device,TextureAtlas atlas)
    {
        var w=PigChecks.Flat();var cane=CoastalContent.Sugarcane;
        for(int x=9;x<=22;x++){Put(w,new(x,0,14),BlockType.WaterSource);Put(w,new(x,0,15),x%2==0?BlockType.Sand:BlockType.Grass);for(int y=1;y<=2+x%2;y++)Put(w,new(x,y,15),cane);}
        for(int c=0;c<16;c++){var p=new Point3(9+c,1,9);C(StoneMaterials.Place(w,p,StoneMaterials.ConcreteItem(c),Away,null),"GPU concrete placement");}
        for(int x=10;x<=21;x+=3){C(w.PlaceBuilding(new(x,1,12),x%2==0?StoneMaterials.SmoothSlab:StoneMaterials.StoneSlab,0,false,Away,new(0,-1,0)),"GPU slab");C(w.PlaceBuilding(new(x+1,1,12),x%2==0?StoneMaterials.SmoothStairs:StoneMaterials.StoneStairs,0,false,Away,new(0,-1,0)),"GPU stairs");}
        var cookerCell=new Point3(26,1,14);Put(w,cookerCell,BlockType.ElectricCooker);
        var cow=new MobState(MobSpecies.Cow,new(24,1,17),0,10);var session=new GameSession("coastal-preview",new(w,"Coastal",new(24,1,21),0,0,Mobs:new[]{cow}));
        session.Inventory.SetSlot(0,new(Items.Bucket,1));C(SurvivalInteractions.BeforeBlocks(session)&&session.Inventory.Selected.Item==CoastalContent.Milk,"Real right-click cow interaction");
        using var target=new RenderTarget2D(device,960,540,false,SurfaceFormat.Color,DepthFormat.Depth24);var camera=new Camera{Position=new(18,8,26),FieldOfView=65};camera.RestoreOrientation(0,-.35f);
        foreach(bool smooth in new[]{false,true}){
            using var renderer=new WorldRenderer(device,atlas,w){SmoothLighting=smooth};RenderingPerformanceChecks.Warm(renderer,camera);
            device.SetRenderTarget(target);device.Clear(w.Time.Sky);renderer.Draw(camera,null,session.Items);renderer.DrawWater(camera);device.SetRenderTarget(null);
            var pixels=new Color[960*540];target.GetData(pixels);C(pixels.Count(c=>c.G>c.R*1.2&&c.G>c.B*1.2)>1000,"Cross-plane cane did not render");C(pixels.Count(c=>c.R>c.B*1.5&&c.R>c.G*1.5)>50,"Dyed concrete did not render");Save(target,$"coastal-world-{smooth}.png");
        }
        var newItems=new[]{CoastalContent.Cane,CoastalContent.Sugar,CoastalContent.Milk,CoastalContent.Butter,CoastalContent.Shortbread,B(StoneMaterials.SmoothStone),B(StoneMaterials.StoneSlab),B(StoneMaterials.StoneStairs),B(StoneMaterials.SmoothSlab),B(StoneMaterials.SmoothStairs)}.Concat(MeatChecks.ItemsAll).Concat(Enumerable.Range(-1,17).Select(StoneMaterials.ConcreteItem)).ToArray();
        using var batch=new SpriteBatch(device);using var pixel=new Texture2D(device,1,1);pixel.SetData(new[]{Color.White});
        device.SetRenderTarget(target);device.Clear(new Color(30,35,40));batch.Begin(samplerState:SamplerState.PointClamp);
        for(int i=0;i<newItems.Length;i++)ItemIcons.Draw(batch,atlas,pixel,new(newItems[i],1),new Rectangle(20+i%9*100,20+i/9*100,72,72),false);
        batch.End();device.SetRenderTarget(null);Save(target,"coastal-icons.png");
        using var held=new FirstPersonRenderer(device,atlas);using var dropped=new DroppedItemRenderer(device,atlas);
        foreach(var item in newItems){session.Inventory.SetSlot(0,new(item,1));device.SetRenderTarget(target);device.Clear(w.Time.Sky);held.Draw(GameState.Playing,session.Inventory);var drops=new DroppedItems(w);drops.Spawn(item,1,new Vector3(18,5,22));dropped.Draw(camera,drops,w);device.SetRenderTarget(null);C(Items.IsSprite(item)||atlas.Icons.IsModel(item),"Missing new inventory model");}
        using var screen=new InventoryScreen(device,atlas);var machine=w.Containers.Get(cookerCell);
        foreach(int choice in new[]{5,6,7,8,9}){
            C(machine.SelectRecipe(choice),"GPU recipe select");session.CloseInterface();C(session.TryOpenContainer(new(cookerCell,default,1)),"Cooker UI open");screen.Open();
            device.SetRenderTarget(target);device.Clear(Color.CornflowerBlue);screen.Draw(session,default,device.Viewport);device.SetRenderTarget(null);Save(target,$"coastal-cooker-{choice}.png");
        }
        // Art must contain meaningful silhouettes with transparent borders, not opaque square icons.
        var artwork=new Color[atlas.ItemAtlas.Width*atlas.ItemAtlas.Height];atlas.ItemAtlas.GetData(artwork);
        foreach(var item in newItems.Take(5)){
            var source=atlas.ItemSource(item);int opaque=0,clear=0;
            for(int y=0;y<16;y++)for(int x=0;x<16;x++){var a=artwork[(source.Y+y)*atlas.ItemAtlas.Width+source.X+x].A;if(a>=128)opaque++;else clear++;}
            C(opaque>10&&clear>30,"Invalid new sprite alpha/silhouette: "+Items.Name(item));
        }
        Console.WriteLine("PASS: Coastal cross-plane plants, water, dyed concrete, cropped stone shapes, all new icons/held/drops, real cow interaction and both cooker menus in flat/smooth rendering.");
    }
    private static void Save(RenderTarget2D target,string name){using var f=File.Create(Path.Combine(AppContext.BaseDirectory,name));target.SaveAsPng(f,target.Width,target.Height);}
}
