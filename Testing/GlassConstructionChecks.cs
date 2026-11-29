using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using Microsoft.Xna.Framework;
using MDSM.Worlds;
using MDSM.ContentModel;
using MDSM.Inventories;
using MDSM.Gameplay;
using MDSM.Persistence;
using MDSM.Entities;
using MDSM.Rendering;
namespace MDSM.Testing;
internal static class GlassConstructionChecks
{
    private static void C(bool b,string m){if(!b)throw new Exception(m);}
    internal static void Run()
    {
        _=RuntimeContent.Catalog.Length;
        var grid=new CraftingGrid(2);grid.SetSlot(0,new(Items.IronIngot,1));grid.SetSlot(3,new(Items.CopperIngot,1));
        C(grid.Preview.Item==GlassConstruction.Cutter&&new ItemStack(GlassConstruction.Cutter,1).Durability==256,"Ordinary cutter recipe/durability");
        Span<ItemId> loot=stackalloc ItemId[5];var cutter=new ItemStack(GlassConstruction.Cutter,1);
        foreach(var b in Enumerable.Range(0,242).Select(i=>(BlockType)i).Where(GlassConstruction.Fragile)){
            C(MiningRules.Drops(b,default,new Random(1),loot)==0,"Glass dropped without cutter: "+b);
            if(!GlassProcessing.Retired(b))C(MiningRules.Drops(b,cutter,new Random(1),loot)>0,"Cutter did not recover "+b);
        }
        var w=PigChecks.Flat();var player=new Player(new(45,1,45));var p=new Point3(15,1,15);
        foreach(var block in new[]{GlassConstruction.Door,GlassConstruction.Trapdoor,GlassConstruction.Railing})for(int color=0;color<17;color++){
            int choice=block==GlassConstruction.Door?5:block==GlassConstruction.Trapdoor?6:7;
            var input=Items.FromBlock(color==0?BlockType.Glass:DyePalette.Glass((DyeColor)(color-1)));
            var kiln=new BlockContainer(new(4,1,4),BlockType.ElectricGlassKiln,null);C(kiln.SelectRecipe(choice),"New kiln selection");
            var recipe=AdvancedProcessing.Recipe(kiln.Block,choice,input);kiln.SetSlot(0,new(input,recipe.Amount));kiln.ReceivePower(1250,recipe.Seconds);C(kiln.Progress>0&&kiln[1].IsEmpty,"Half power");kiln.ReceivePower(0,10);kiln.ReceivePower(2500,recipe.Seconds/2);
            C(kiln[1].Item==GlassConstruction.Item(block,color),"Kiln shape/color");
            C(w.PlaceGlass(p,block,color,color%4,player.Bounds),"Glass placement");
            C(GlassConstruction.Color(w,p)==color,"Placed color lost");
            if(block!=GlassConstruction.Railing){C(w.Toggle(p),"Toggle glass");C(w.Structure(p).Open,"Open state");}
            var mesh=new ChunkMeshBuilder();mesh.BuildBlock(w,p);C(mesh.VertexCount>0,"Glass geometry");
            if(block==GlassConstruction.Door)C(w.BlockState(p+new Point3(0,1,0)).Properties["open"]=="true","Door half state");
            var inventory=new Inventory();inventory.SetSlot(0,cutter);var drops=new DroppedItems(w);var target=block==GlassConstruction.Door?p+new Point3(0,1,0):p;
            C(new MiningController().Update(w,drops,new(target,default,1),true,5,inventory),"Cutter mining");
            C(drops.Entities.Count==1&&drops.Entities[0].Item==GlassConstruction.Item(block,color)&&inventory.Selected.Durability==255,"Cutter drop/color/wear");
            C(w.GetBlock(p.X,p.Y,p.Z)==BlockType.Air,"Door lower survived upper mining");
        }
        // Normal mining and support removal clean up a door without recovering glass.
        C(w.PlaceGlass(p,GlassConstruction.Door,2,0,player.Bounds),"Normal door fixture");
        var normalDrops=new DroppedItems(w);C(new MiningController().Update(w,normalDrops,new(p+new Point3(0,1,0),default,1),true,5,new Inventory()),"Normal upper-half mining");C(normalDrops.Entities.Count==0&&w.GetBlock(p.X,p.Y,p.Z)==BlockType.Air,"Normal door duplicated glass or retained partner");
        C(w.PlaceGlass(p,GlassConstruction.Door,1,1,player.Bounds),"Support fixture");w.SetBlock(p.X,p.Y-1,p.Z,BlockType.Air);C(w.GetBlock(p.X,p.Y,p.Z)==BlockType.Air&&w.GetBlock(p.X,p.Y+1,p.Z)==BlockType.Air,"Unsupported glass door survived");w.SetBlock(p.X,p.Y-1,p.Z,BlockType.Stone);
        C(w.PlaceGlass(p,GlassConstruction.Trapdoor,7,2,player.Bounds),"Last cutter use fixture");var last=new Inventory();last.SetSlot(0,new(GlassConstruction.Cutter,1,1));var lastDrops=new DroppedItems(w);C(new MiningController().Update(w,lastDrops,new(p,default,1),true,5,last)&&last.Selected.IsEmpty&&lastDrops.Entities.Count==1,"Last cutter use failed");
        C(w.PlaceGlass(p,GlassConstruction.Trapdoor,0,0,player.Bounds,new(-1,0,0),upper:true),"Upper trapdoor placement");Span<BoundingBox> hatch=stackalloc BoundingBox[9];w.BlockBoxes(p,hatch,true);C(hatch[0].Min.Y==1.875f,"Upper hatch bounds");w.Toggle(p);w.BlockBoxes(p,hatch,true);C(hatch[0].Max.X==15.125f,"Hatch did not open against attached face");w.SetBlock(p.X,p.Y,p.Z,BlockType.Air);
        var rail=p;w.PlaceGlass(rail,GlassConstruction.Railing,3,0,player.Bounds);w.PlaceGlass(rail+new Point3(1,0,0),GlassConstruction.Railing,4,0,player.Bounds);w.PlaceGlass(rail+new Point3(0,0,1),GlassConstruction.Railing,3,0,player.Bounds);
        Span<BoundingBox> boxes=stackalloc BoundingBox[9];int n=w.BlockBoxes(rail,boxes,true);C(n==2&&boxes[0].Max.Y==2.5f,"Railing corner/collision height");
        w.BlockBoxes(rail,boxes,false);C(boxes[0].Max.Y==1.875f,"Railing visible height");
        var vase=p+new Point3(5,0,0);w.SetBlock(vase.X,vase.Y,vase.Z,BlockType.GlassVase);w.Containers.Get(vase).SetSlot(0,new(Items.FromBlock(BlockType.Violet),1));
        var flowerDrops=new DroppedItems(w);C(new MiningController().Update(w,flowerDrops,new(vase,default,1),true,3,new Inventory()),"Vase mining");C(flowerDrops.Entities.Count==1&&flowerDrops.Entities[0].Item==Items.FromBlock(BlockType.Violet),"Vase flower recovery without cutter");
        using var data=new MemoryStream();var inv=new Inventory();inv.SetSlot(0,new(GlassConstruction.Cutter,1,127));inv.SetSlot(1,new(GlassConstruction.Item(GlassConstruction.Door,14),2));WorldSerializer.Write(data,new(w,"Glass construction",new(45,1,45),0,0,inv));data.Position=0;var restored=WorldSerializer.Read(data);
        C(GlassConstruction.Color(restored.World,rail)==3&&restored.Inventory[0].Durability==127&&restored.Inventory[1]==inv[1],"Registered save roundtrip");
        var room=new Point3(30,1,30);for(int y=1;y<=2;y++)foreach(var d in new[]{new Point3(1,0,0),new(-1,0,0),new(0,0,1),new(0,0,-1)})w.SetBlock(room.X+d.X,y,room.Z+d.Z,BlockType.Stone);
        w.SetBlock(30,3,30,BlockType.Air);C(w.PlaceGlass(new(30,3,30),GlassConstruction.Trapdoor,0,0,player.Bounds),"Skylight fixture");C(w.Shelters.At(room)==ShelterKind.Glasshouse,"Closed glass skylight not recognized");w.Toggle(new(30,3,30));C(w.Shelters.At(room)==ShelterKind.Outdoors,"Open skylight retained shelter");
        C(MDSM.Audio.BlockSounds.Material(GlassConstruction.Door)==MDSM.Audio.SoundMaterial.Glass,"Glass sound profile");
        Streaming();Console.WriteLine("PASS: Glass fragility/cutter, 51 kiln variants, door halves, hatch/rail geometry, colors, vase flowers and registered persistence.");
    }
    private static void Streaming()
    {
        string root=Path.Combine(AppContext.BaseDirectory,".glass-building-"+Guid.NewGuid().ToString("N"));World w=null;var p=new Point3(15,120,0);var q=p+new Point3(1,0,0);
        try{
            w=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);Pump(new(0,0),()=>w.IsLoaded(p)&&w.IsLoaded(q));w.SetBlock(15,119,0,BlockType.Stone);w.SetBlock(15,120,0,BlockType.Air);w.SetBlock(15,121,0,BlockType.Air);w.SetBlock(16,120,0,BlockType.Air);
            w.SetBlock(15,126,0,BlockType.Stone);w.SetBlock(15,127,0,BlockType.Air);C(!w.PlaceGlass(new(15,127,0),GlassConstruction.Door,0,0,new Player(new(40,125,40)).Bounds)&&w.GetBlock(15,127,0)==BlockType.Air,"Door placed an orphan half above world height");
            C(w.PlaceGlass(p,GlassConstruction.Door,15,2,new Player(new(40,125,40)).Bounds),"Streamed door");w.Toggle(p);C(w.PlaceGlass(q,GlassConstruction.Railing,8,0,new Player(new(40,125,40)).Bounds),"Streamed rail");
            var kilnCell=new Point3(16,120,2);w.SetBlock(kilnCell.X,kilnCell.Y,kilnCell.Z,BlockType.ElectricGlassKiln);var kiln=w.Containers.Get(kilnCell);C(kiln.SelectRecipe(6),"Streamed hatch recipe");kiln.SetSlot(0,new(Items.FromBlock(DyePalette.Glass(DyeColor.Blue)),4));kiln.ReceivePower(1250,2);
            Pump(new(10,10),()=>!w.IsLoaded(p));w.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();w=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);Pump(new(0,0),()=>w.IsLoaded(p)&&w.IsLoaded(q));
            C(GlassConstruction.Color(w,p)==15&&w.Structure(p).Open&&GlassConstruction.Color(w,q)==8,"Streamed shape/pose/color lost");
            var restoredKiln=w.Containers.Get(kilnCell);C(restoredKiln.SelectedRecipe==6&&Math.Abs(restoredKiln.Progress-1)<.0001,"Streamed new kiln work lost");restoredKiln.ReceivePower(2500,5);C(restoredKiln[1].Item==GlassConstruction.Item(GlassConstruction.Trapdoor,12),"Restored stained hatch production");
            var snapshot=w.MeshSnapshot(w.GetChunk(0L,0L));var mesh=new ChunkMeshBuilder();mesh.Build(snapshot,snapshot.GetChunk(0L,0L));C(mesh.VertexCount>0,"Worker snapshot");
        }finally{w?.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();if(Directory.Exists(root))Directory.Delete(root,true);}
        void Pump(MDSM.Worlds.Streaming.ChunkAddress focus,Func<bool> ready){var timer=Stopwatch.StartNew();do{w.UpdateStreaming(focus);if(w.ChunkLifecycle.Error is Exception e)throw e;if(timer.Elapsed.TotalSeconds>45)throw new TimeoutException();Thread.Sleep(1);}while(!ready());}
    }
}
