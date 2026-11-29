using System;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MDSM.Core;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.UI;
using MDSM.Worlds;

namespace MDSM.Testing;

internal static class CreativeCategoryChecks
{
    private static void C(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    internal static void Cpu()
    {
        var categories=CreativeCategories.Tabs.Where(c=>c!=CreativeCategory.Search&&c!=CreativeCategory.Inventory).ToArray();
        C(categories.Length==9,"Creative category count changed");
        foreach(var item in CreativeCatalog.All)
        {C(categories.Count(c=>CreativeCategories.Contains(c,item))==1,"Missing or ambiguous category: "+Items.Name(item));C(CreativeCategories.Contains(CreativeCategory.Search,item),"Search omitted an item");}
        foreach(var category in categories){C(CreativeCatalog.All.ToArray().Any(i=>CreativeCategories.Contains(category,i)),"Empty category");C(Items.IsDefined(CreativeCategories.Icon(category)),"Category icon isn't a real item");}
        C(CreativeCategories.For(Items.CopperWire)==CreativeCategory.ElectricalBlocks&&CreativeCategories.For(Items.FromBlock(BlockType.ElectricFurnace))==CreativeCategory.ElectricalBlocks,"Electrical category failed");
        C(CreativeCategories.For(Items.FromBlock(GlassProcessing.Block(GlassProduct.Stairs,12)))==CreativeCategory.ColoredBlocks,"Stained shape missing");
        C(CreativeCategories.For(Items.FromBlock(BlockType.GlassSlab))==CreativeCategory.BuildingBlocks&&CreativeCategories.For(Items.RunningBoots)==CreativeCategory.Combat,"Building/equipment categories failed");
        C(CreativeCategories.For(Items.FriedEgg)==CreativeCategory.Food&&CreativeCategories.For(Items.Egg)==CreativeCategory.Ingredients,"Food/ingredient distinction failed");
        foreach(var size in new[]{new Point(320,240),new(854,480),new(1280,720),new(1920,1080)})
        {
            var v=new Viewport(0,0,size.X,size.Y);var tabs=CreativeCategories.Tabs.Select(c=>InventoryLayout.CreativeTab(v,c)).ToArray();
            foreach(var tab in tabs){C(InventoryLayout.Panel(v,true).Contains(tab),"Tab outside panel");for(int i=0;i<45;i++)C(!tab.Intersects(InventoryLayout.BrowserSlot(v,i)),"Tab overlaps catalog");for(int i=0;i<36;i++)C(!tab.Intersects(InventoryLayout.Slot(v,i,true)),"Tab overlaps inventory");}
            for(int a=0;a<tabs.Length;a++)for(int b=a+1;b<tabs.Length;b++)C(!tabs[a].Intersects(tabs[b]),"Tabs overlap");
        }
    }
    internal static void Graphics(GraphicsDevice device,TextureAtlas atlas)
    {
        Cpu();using var screen=new InventoryScreen(device,atlas);
        var session=new GameSession("creative-tabs",new(PigChecks.Flat(),"Creative tabs",new(30,1,30),0,0));session.ApplySettings(new GameSettings{GameMode=GameMode.Creative});
        foreach(var size in new[]{new Point(320,240),new(1280,720)})
        {
            using var target=new RenderTarget2D(device,size.X,size.Y,false,SurfaceFormat.Color,DepthFormat.Depth24);device.SetRenderTarget(target);var v=device.Viewport;screen.Open();
            void Click(Rectangle r,bool shift=false)=>screen.Update(session,new MouseState(r.Center.X,r.Center.Y,0,ButtonState.Pressed,0,0,0,0),default,v,shift);
            Click(InventoryLayout.BrowserSearch(v));foreach(char c in "COPPER")screen.TextInput(c);C(screen.SearchFocused,"Search did not focus");
            foreach(var category in CreativeCategories.Tabs)
            {
                for(int i=0;i<36;i++)session.Inventory.SetSlot(i,default);
                Click(InventoryLayout.CreativeTab(v,category));C(screen.SelectedCategory==category&&!screen.SearchFocused,"Tab click/focus failed");
                if(category!=CreativeCategory.Inventory)
                {
                    var expected=CreativeCatalog.All.ToArray().First(i=>CreativeCategories.Contains(category,i)&&(category!=CreativeCategory.Search||CreativeCatalog.Matches(i,"COPPER")));
                    Click(InventoryLayout.BrowserSlot(v,0),true);C(session.Inventory[0].Item==expected&&session.Inventory[0].Count==Items.StackLimit(expected),"Tab grant or stale search/scroll failed: "+category);
                    screen.TextInput('X');C(screen.SearchText=="COPPER","Hidden search accepted typing");
                }
                device.Clear(Color.Black);screen.Draw(session,default,v);
                device.SetRenderTarget(null);using(var file=File.Create(Path.Combine(AppContext.BaseDirectory,$"creative-{category}-{size.X}.png")))target.SaveAsPng(file,size.X,size.Y);
                device.Textures[0]=null;device.Textures[0]=atlas.Texture;device.SetRenderTarget(target);
                if(category==CreativeCategory.ColoredBlocks)
                {
                    var all=CreativeCatalog.All.ToArray().Where(i=>CreativeCategories.Contains(category,i)).ToArray();
                    var slot=InventoryLayout.BrowserSlot(v,0);session.Inventory.SetSlot(0,default);
                    screen.Update(session,new MouseState(slot.Center.X,slot.Center.Y,-12000,0,0,0,0,0),default,v);
                    Click(slot);C(session.Inventory[0].Item==all[Math.Max(0,(all.Length+8)/9-5)*9],"Category scrolling failed");
                }
            }
            Click(InventoryLayout.CreativeTab(v,CreativeCategory.Search));
            C(screen.SearchText=="COPPER","Changing categories lost the search query");
            C(session.InventoryInteraction.TryReceive(new(Items.Stick,3)),"Cursor setup failed");
            Click(InventoryLayout.CreativeTab(v,CreativeCategory.Tools));C(session.InventoryInteraction.Cursor.Count==3,"Changing tabs deleted held items");
            Click(InventoryLayout.BrowserSlot(v,0));C(session.InventoryInteraction.Cursor.IsEmpty,"Category catalog deletion failed");
            device.SetRenderTarget(null);
        }
        Console.WriteLine("PASS: All Creative categories, real textured icons, searches, tab clicks, full-stack grants, cursor ownership and 320/1280 renders.");
    }
}
