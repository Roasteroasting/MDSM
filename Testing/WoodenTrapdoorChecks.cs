using System;
using System.IO;
using Microsoft.Xna.Framework;
using MDSM.Worlds;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Rendering;
namespace MDSM.Testing;
internal static class WoodenTrapdoorChecks
{
    internal static void Run()
    {
        void C(bool b,string m){if(!b)throw new Exception(m);}
        var b=WoodenTrapdoors.Block;var item=Items.FromBlock(b);var grid=new CraftingGrid(3);
        for(int i=0;i<6;i++)grid.SetSlot(i,new(Items.FromBlock(BlockType.WoodenPlanks),1));C(grid.Preview==new ItemStack(item,2),"Wooden hatch recipe");
        var w=PigChecks.Flat();var p=new Point3(15,2,15);Span<BoundingBox> boxes=stackalloc BoundingBox[9];
        for(int f=0;f<4;f++)foreach(bool upper in new[]{false,true}){
            w.SetBlock(p.X,p.Y,p.Z,BlockType.Air);C(w.PlaceGlass(p,b,0,f,default,upper:upper),"Wood hatch placement");w.BlockBoxes(p,boxes,true);C(Math.Abs(boxes[0].Max.Y-boxes[0].Min.Y-.125f)<.001,"Closed hatch collision");C(w.Toggle(p),"Hatch toggle");w.BlockBoxes(p,boxes,true);C(boxes[0].Max.Y-boxes[0].Min.Y==1,"Open hatch collision");
            var mesh=new ChunkMeshBuilder();mesh.BuildBlock(w,p);C(mesh.VertexCount>0,"Wood hatch mesh");
        }
        C(MiningRules.Drop(b,default,new Random(1))==item&&!GlassConstruction.Fragile(b),"Wood hatch self drop");C(Items.IsSprite(item)&&CreativeCategories.For(item)==CreativeCategory.FunctionalBlocks,"Hatch inventory category");
        using var stream=new MemoryStream();WorldSerializer.Write(stream,new(w,"Wooden hatch",new(45,1,45),0,0));stream.Position=0;var loaded=WorldSerializer.Read(stream).World;C(loaded.GetBlock(p.X,p.Y,p.Z)==b&&loaded.Structure(p).Open,"Hatch save pose");
        Streamed();Console.WriteLine("PASS: Wooden trapdoor recipe, upper/lower/four-facing poses, toggling, collision, geometry, drops and registered/streamed save.");
    }
    private static void Streamed()
    {
        string root=Path.Combine(AppContext.BaseDirectory,".wood-hatch-"+Guid.NewGuid().ToString("N"));World w=null;var p=new Point3(-16,120,-1);
        try{
            w=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);Pump();if(!w.PlaceGlass(p,WoodenTrapdoors.Block,0,2,default,upper:true)||!w.Toggle(p))throw new Exception("Streamed hatch placement");w.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();
            w=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);Pump();if(w.GetBlock(p.X,p.Y,p.Z)!=WoodenTrapdoors.Block||!w.Structure(p).Open||w.BlockState(p).Properties["half"]!="top")throw new Exception("Streamed hatch pose lost");
        }finally{w?.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();if(Directory.Exists(root))Directory.Delete(root,true);}
        void Pump(){var timer=System.Diagnostics.Stopwatch.StartNew();do{w.UpdateStreaming(new(-1,-1));if(w.ChunkLifecycle.Error is Exception error)throw error;if(timer.Elapsed.TotalSeconds>60)throw new TimeoutException();System.Threading.Thread.Sleep(1);}while(!w.IsLoaded(p));}
    }
}
