using System;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using MDSM.Worlds;
using MDSM.Inventories;
using MDSM.Gameplay;
using MDSM.Persistence;
using MDSM.Rendering;

namespace MDSM.Testing;
internal static class WoolChecks
{
 internal static void Cpu()
 {
  void C(bool ok,string m){if(!ok)throw new InvalidOperationException(m);}
  for(int c=0;c<16;c++){
   C(WoolMaterials.Tile(c)==15,"Wool references deleted artwork");
   var icon=new ChunkMeshBuilder();icon.AppendInventoryItem(WoolMaterials.Wool(c));
   C(icon.VertexCount>0&&icon.Vertices[0].Color.R<=WoolMaterials.Tint(c).R,"Wool icon tint missing");
  }
  C(MDSM.Audio.BlockSounds.Material(BlockType.Carpet)==MDSM.Audio.SoundMaterial.Wool&&FireSimulation.Flammable(BlockType.Carpet),"Carpet material behavior");
  for(int width=2;width<=3;width++)for(int color=0;color<16;color++)foreach(bool carpet in new[]{false,true})foreach(int amount in new[]{1,17,64}){
   var g=new CraftingGrid(width);g.SetSlot(0,new(carpet?WoolMaterials.Rug(4):WoolMaterials.Wool(12),amount));g.SetSlot(width*width-1,new(Items.Dye((DyeColor)color),amount));
   var expected=new ItemStack(carpet?WoolMaterials.Rug(color):WoolMaterials.Wool(color),amount);C(g.Preview==expected,"Dye batch preview");var cursor=new InventoryInteraction(new Inventory());C(g.TryCraft(cursor)&&cursor.Cursor==expected&&Enumerable.Range(0,g.SlotCount).All(i=>g[i].IsEmpty),"Dye transaction");
  }
  for(int color=0;color<16;color++){
   var g=new CraftingGrid(2);g.SetSlot(0,new(WoolMaterials.Wool(color),1));g.SetSlot(1,new(WoolMaterials.Wool(color),1));C(g.Preview==new ItemStack(WoolMaterials.Rug(color),3),"Carpet recipe");
  }
  var bad=new CraftingGrid(2);bad.SetSlot(0,new(WoolMaterials.Wool(1),5));bad.SetSlot(1,new(Items.Dye(DyeColor.Red),4));C(bad.Preview.IsEmpty,"Unequal dye quantity");
  var w=PigChecks.Flat();var player=new Player(new(40,1,40));var inventory=new Inventory();
  Span<BoundingBox> boxes=stackalloc BoundingBox[9];
  for(int color=0;color<16;color++){
   var p=new Point3(15+color,3,20);inventory.SetSlot(0,new(WoolMaterials.Rug(color),1));C(BlockPlacement.TryPlace(w,inventory,p,player.Bounds),"Carpet placement");
   C(w.BlockBoxes(p,boxes,true)==1&&Math.Abs(boxes[0].Max.Y-p.Y-1f/16)<.00001,"Carpet collision");
   C(!Blocks.Replaceable(BlockType.Carpet)&&WoolMaterials.Drop(w,p)==WoolMaterials.Rug(color),"Carpet identity");
   C(!w.TryPlace(p,BlockType.Stone,player.Bounds)&&w.TryPlace(p+new Point3(0,1,0),BlockType.Stone,player.Bounds)&&w.GetBlock(p.X,p.Y,p.Z)==BlockType.Carpet,"Placement replaced carpet");
   var mesh=new ChunkMeshBuilder();mesh.BuildBlock(w,p);C(mesh.VertexCount>0,"Carpet mesh");
   var q=p+new Point3(0,2,0);inventory.SetSlot(0,new(WoolMaterials.Wool(color),1));C(BlockPlacement.TryPlace(w,inventory,q,player.Bounds)&&WoolMaterials.Drop(w,q)==WoolMaterials.Wool(color),"Wool color placement");
  }
  inventory.SetSlot(0,new(WoolMaterials.Wool(7),64));inventory.SetSlot(1,new(WoolMaterials.Rug(15),32));
  using var stream=new MemoryStream();WorldSerializer.Write(stream,new(w,"Wool",new(40,1,40),0,0,inventory));stream.Position=0;var save=WorldSerializer.Read(stream);var loaded=save.World;
  C(save.Inventory[0]==inventory[0]&&save.Inventory[1]==inventory[1],"Saved wool/carpet inventory stacks");
  for(int color=0;color<16;color++)C(WoolMaterials.Drop(loaded,new(15+color,3,20))==WoolMaterials.Rug(color)&&WoolMaterials.Drop(loaded,new(15+color,5,20))==WoolMaterials.Wool(color),"Saved wool color");
  var creative=CommandChecks.Session();creative.Player.Settings.GameMode=MDSM.Core.GameMode.Creative;
  var pickCell=new Point3(20,3,20);
  foreach(bool carpet in new[]{false,true})for(int color=0;color<16;color++){
   creative.World.SetBlock(pickCell.X,pickCell.Y,pickCell.Z,BlockType.Air);
   for(int i=0;i<Inventory.SlotCount;i++)creative.Inventory.SetSlot(i,default);
   var item=carpet?WoolMaterials.Rug(color):WoolMaterials.Wool(color);creative.Inventory.SetSlot(0,new(item,1));
   C(BlockPlacement.TryPlace(creative.World,creative.Inventory,pickCell,creative.Player.Bounds),"Pick fixture placement");
   creative.Inventory.SetSlot(0,default);
   C(ExplorationTools.Pick(creative,new BlockHit(pickCell,new(0,1,0),1))&&creative.Inventory.Selected.Item==item,"Creative pick lost wool/carpet color");
  }
  var drops=new MDSM.Entities.DroppedItems(loaded);var target=new Point3(29,3,20);
  C(new MiningController().Update(loaded,drops,new(target,default,1),true,10,new Inventory())&&drops.Entities.Single().Item==WoolMaterials.Rug(14),"Mining lost carpet color");
  var blocked=new CraftingGrid(2);blocked.SetSlot(0,new(WoolMaterials.Wool(1),64));blocked.SetSlot(1,new(Items.Dye(DyeColor.Black),64));
  var full=new InventoryInteraction(new Inventory());full.TryReceive(new(Items.Stick,1));C(!blocked.TryCraft(full)&&blocked[0].Count==64&&blocked[1].Count==64,"Blocked dye craft consumed inputs");
  Streaming();
  Console.WriteLine("PASS: Wool/carpet colors, batch dye transactions, thin solid placement, meshes and save/load.");
 }
 internal static void Graphics(Microsoft.Xna.Framework.Graphics.GraphicsDevice device,TextureAtlas atlas)
 {
  var w=PigChecks.Flat();w.Time.Restore(300);var inventory=new Inventory();var body=new Player(new(40,1,40)).Bounds;
  for(int c=0;c<16;c++){
   inventory.SetSlot(0,new(WoolMaterials.Wool(c),1));if(!BlockPlacement.TryPlace(w,inventory,new Point3(16+c,1,16),body))throw new Exception("Wool graphics fixture");
   inventory.SetSlot(0,new(WoolMaterials.Rug(c),1));if(!BlockPlacement.TryPlace(w,inventory,new Point3(16+c,1,19),body))throw new Exception("Carpet graphics fixture");
  }
  using var view=new Microsoft.Xna.Framework.Graphics.RenderTarget2D(device,960,540,false,Microsoft.Xna.Framework.Graphics.SurfaceFormat.Color,Microsoft.Xna.Framework.Graphics.DepthFormat.Depth24);
  using var renderer=new WorldRenderer(device,atlas,w);var camera=new Camera{Position=new(24,7,29)};camera.RestoreOrientation(0,-.5f);
  device.SetRenderTarget(view);device.Clear(WorldRenderer.SkyColor);RenderingPerformanceChecks.Warm(renderer,camera);renderer.Draw(camera,null);device.SetRenderTarget(null);
  using(var file=File.Create(Path.Combine(AppContext.BaseDirectory,"wool-carpet-world.png")))view.SaveAsPng(file,view.Width,view.Height);
  using var batch=new Microsoft.Xna.Framework.Graphics.SpriteBatch(device);using var pixel=new Microsoft.Xna.Framework.Graphics.Texture2D(device,1,1);pixel.SetData(new[]{Color.White});
  device.SetRenderTarget(view);device.Clear(Color.Black);batch.Begin(samplerState:Microsoft.Xna.Framework.Graphics.SamplerState.PointClamp);
  for(int c=0;c<16;c++)for(int row=0;row<2;row++){
   var item=row==0?WoolMaterials.Wool(c):WoolMaterials.Rug(c);if(!atlas.Icons.IsModel(item))throw new Exception("Missing colored model");
   MDSM.UI.ItemIcons.Draw(batch,atlas,pixel,new(item,1),new Rectangle(8+c*59,20+row*100,54,70),false);
  }
  batch.End();device.SetRenderTarget(null);using(var file=File.Create(Path.Combine(AppContext.BaseDirectory,"wool-carpet-icons.png")))view.SaveAsPng(file,view.Width,view.Height);
  device.Textures[0]=null;device.Textures[0]=atlas.Texture;
  Console.WriteLine("PASS: All wool/carpet GPU models, full-color atlas rendering and thin world geometry.");
 }
 private static void Streaming()
 {
  string directory=Path.Combine(AppContext.BaseDirectory,".wool-"+Guid.NewGuid().ToString("N"));World w=null;
  var p=new Point3(15,120,0);var q=new Point3(16,120,0);
  try {
   w=World.OpenStreamed(173,directory,loaded:3,render:1,simulation:1);Pump(new(0,0),()=>w.IsLoaded(p)&&w.IsLoaded(q));
   foreach(var cell in new[]{p,q})w.SetBlock(cell.X,cell.Y,cell.Z,BlockType.Air);
   var inventory=new Inventory();var body=new Player(new(40,1,40)).Bounds;
   inventory.SetSlot(0,new(WoolMaterials.Rug(14),1));if(!BlockPlacement.TryPlace(w,inventory,p,body))throw new Exception("Streamed carpet placement failed");
   inventory.SetSlot(0,new(WoolMaterials.Wool(11),1));if(!BlockPlacement.TryPlace(w,inventory,q,body))throw new Exception("Streamed wool placement failed");
   Pump(new(10,10),()=>!w.IsLoaded(p)&&!w.IsLoaded(q));w.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();
   w=World.OpenStreamed(173,directory,loaded:3,render:1,simulation:1);Pump(new(0,0),()=>w.IsLoaded(p)&&w.IsLoaded(q));
   if(WoolMaterials.Drop(w,p)!=WoolMaterials.Rug(14)||WoolMaterials.Drop(w,q)!=WoolMaterials.Wool(11))throw new Exception("Chunk reload lost wool colors");
   var snapshot=w.MeshSnapshot(w.GetChunk(0L,0L));var mesh=new ChunkMeshBuilder();mesh.Build(snapshot,snapshot.GetChunk(0L,0L));if(mesh.VertexCount==0)throw new Exception("Wool snapshot empty");
  } finally {w?.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();if(Directory.Exists(directory))Directory.Delete(directory,true);}
  void Pump(MDSM.Worlds.Streaming.ChunkAddress at,Func<bool> ready){var timer=System.Diagnostics.Stopwatch.StartNew();do{w.UpdateStreaming(at);if(w.ChunkLifecycle.Error is Exception e)throw e;if(timer.Elapsed.TotalSeconds>30)throw new TimeoutException();System.Threading.Thread.Sleep(1);}while(!ready());}
 }
}
