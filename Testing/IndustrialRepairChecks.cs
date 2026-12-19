using System;
using System.Linq;
using Microsoft.Xna.Framework;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.Worlds;
namespace MDSM.Testing;
internal static class IndustrialRepairChecks
{
    private static void C(bool value,string message){if(!value)throw new Exception(message);}
    private static GameSession Session(World w)=>new("repair-test",new(w,"Repairs",new(40,1,40),0,0));
    internal static void Run(){Transfers();SupportFaces();Density();WheelWater();FarLights();Console.WriteLine("PASS: Shift transfers, atomic crafting, equipment ownership, cropped material density and waterlogged partial wheel geometry.");}
    private static void Transfers()
    {
        var w=PigChecks.Flat();var s=Session(w);var p=new Point3(20,1,20);w.SetBlock(p.X,p.Y,p.Z,BlockType.Chest);w.SetBlock(21,1,20,BlockType.Chest);
        C(s.TryOpenContainer(new(p,p,1)),"Open paired chest");var chest=s.ActiveContainer;C(chest.SlotCount==54,"Double chest transfer fixture");
        var stone=Items.FromBlock(BlockType.Stone);s.Inventory.SetSlot(0,new(stone,40));chest.SetSlot(53,new(stone,50));
        C(InventoryTransfers.FromPlayer(s,0)&&chest[53].Count==64&&chest[0].Count==26&&s.Inventory[0].IsEmpty,"Chest quick move did not merge before empties");
        C(InventoryTransfers.FromContainer(s,53)&&chest[53].IsEmpty&&s.Inventory[9].Count==64&&s.InventoryInteraction.Cursor.IsEmpty,"Chest quick extraction/cursor");
        for(int i=0;i<36;i++)s.Inventory.SetSlot(i,new(stone,64));chest.SetSlot(1,new(stone,20));C(!InventoryTransfers.FromContainer(s,1)&&chest[1].Count==20,"Full inventory lost chest contents");
        s.Inventory.SetSlot(15,new(stone,60));C(InventoryTransfers.FromContainer(s,1)&&s.Inventory[15].Count==64&&chest[1].Count==16,"Partial transfer lost items");
        s.CloseInterface();for(int i=0;i<36;i++)s.Inventory.SetSlot(i,default);
        var tool=new ItemStack(Items.Tool(ToolTier.Iron,ToolKind.Pickaxe),1,17);s.Inventory.SetSlot(0,tool);C(InventoryTransfers.FromPlayer(s,0)&&s.Inventory[9]==tool,"Hotbar quick move changed tool identity/durability");
        C(InventoryTransfers.FromPlayer(s,9)&&s.Inventory[0]==tool,"Backpack-to-hotbar move");
        var armor=new ItemStack(Items.Armor(ArmorMaterial.Iron,ArmorSlot.Helmet),1);s.Inventory.SetSlot(1,armor);C(InventoryTransfers.FromPlayer(s,1)&&s.Inventory.Equipped(0)==armor,"Quick equip lost armor");C(InventoryTransfers.FromEquipment(s,0)&&s.Inventory[9]==armor,"Quick unequip identity");
        s.InventoryInteraction.Click(0,false);s.Inventory.SetSlot(2,new(stone,12));C(!InventoryTransfers.FromPlayer(s,2)&&s.InventoryInteraction.Cursor==tool&&s.Inventory[2].Count==12,"Quick move mutated occupied cursor");C(s.InventoryInteraction.TryReturnCursor(),"Return fixture cursor");
        var f=p+new Point3(5,0,0);w.SetBlock(f.X,f.Y,f.Z,BlockType.Furnace);C(s.TryOpenContainer(new(f,f,1)),"Open furnace");s.Inventory.SetSlot(3,new(Items.Coal,10));C(InventoryTransfers.FromPlayer(s,3)&&s.ActiveContainer[1].Count==10,"Fuel quick routing");
        s.Inventory.SetSlot(4,new(Items.FromBlock(BlockType.IronOre),9));C(InventoryTransfers.FromPlayer(s,4)&&s.ActiveContainer[0].Count==9,"Smelt input quick routing");
        s.ActiveContainer.SetSlot(2,new(Items.IronIngot,4));C(InventoryTransfers.FromContainer(s,2)&&s.ActiveContainer[2].IsEmpty,"Furnace output quick extraction");
        s.CloseInterface();C(s.TryOpenCrafting(3),"Open crafting table");for(int i=0;i<36;i++)s.Inventory.SetSlot(i,default);
        s.Inventory.SetSlot(0,new(Items.FromBlock(BlockType.WoodenPlanks),16));C(InventoryTransfers.FromPlayer(s,0)&&s.Crafting[0].Count==16,"Station grid quick insertion");C(InventoryTransfers.FromCrafting(s,0)&&s.Crafting[0].IsEmpty,"Station grid quick extraction");
        s.Crafting.SetSlot(0,new(Items.FromBlock(BlockType.WoodLog),3));C(InventoryTransfers.Craft(s)&&s.Crafting[0].IsEmpty&&Enumerable.Range(0,36).Sum(i=>s.Inventory[i].Item==Items.FromBlock(BlockType.WoodenPlanks)?s.Inventory[i].Count:0)==28,"Shift crafting did not repeat complete recipes");
        for(int i=0;i<36;i++)s.Inventory.SetSlot(i,new(stone,64));s.Inventory.SetSlot(0,new(Items.FromBlock(BlockType.WoodenPlanks),63));s.Crafting.SetSlot(0,new(Items.FromBlock(BlockType.WoodLog),1));C(!InventoryTransfers.Craft(s)&&s.Crafting[0].Count==1&&s.Inventory[0].Count==63,"Partial output space consumed an entire recipe");
    }
    private static void SupportFaces()
    {
        var mesh=new ChunkMeshBuilder();mesh.AppendIndustrial(IndustrialContent.SteelSupport,Vector3.Zero);
        for(int i=0;i<mesh.VertexCount;i+=6)for(int j=i+6;j<mesh.VertexCount;j+=6){
            Vector3 A(int k)=>mesh.Vertices[k].Position;
            Vector3 Normal(int k)=>Vector3.Normalize(Vector3.Cross(A(k+1)-A(k),A(k+2)-A(k)));
            var n=Normal(i);if(Vector3.Dot(n,Normal(j))<.999f||Math.Abs(Vector3.Dot(A(j)-A(i),n))>.00001f)continue;
            Vector3 Min(int k)=>Vector3.Min(Vector3.Min(A(k),A(k+1)),Vector3.Min(A(k+2),A(k+4)));
            Vector3 Max(int k)=>Vector3.Max(Vector3.Max(A(k),A(k+1)),Vector3.Max(A(k+2),A(k+4)));
            var overlap=Vector3.Min(Max(i),Max(j))-Vector3.Max(Min(i),Min(j));
            C(n.X!=0?overlap.Y<=.00001f||overlap.Z<=.00001f:n.Y!=0?overlap.X<=.00001f||overlap.Z<=.00001f:overlap.X<=.00001f||overlap.Y<=.00001f,"Steel support has overlapping coplanar exterior faces");
        }
        // The union remains two complete plates and four posts connecting them.
        Span<BoundingBox> boxes=stackalloc BoundingBox[9];int count=IndustrialContent.Boxes(IndustrialContent.SteelSupport,false,boxes);
        C(count==6&&boxes[4].Min.Y==0&&boxes[5].Max.Y==1,"Support plate footprint changed");
        for(int i=0;i<4;i++)C(boxes[i].Min.Y==boxes[4].Max.Y&&boxes[i].Max.Y==boxes[5].Min.Y,"Steel post detached from plates");
        Console.WriteLine("PASS: Steel support posts meet plates without overlapping coplanar exterior faces.");
    }
    private static void Density()
    {
        var builder=new ChunkMeshBuilder();
        foreach(var b in new[]{IndustrialContent.SteelSupport,IndustrialContent.Axle,IndustrialContent.ArcLamp}){builder.Clear();builder.AppendIndustrial(b,Vector3.Zero);Check(builder);}
        foreach(bool east in new[]{false,true})foreach(double angle in new[]{0d,.4,1.7}){builder.Clear();builder.AppendWheel(angle,east);Check(builder);}
        void Check(ChunkMeshBuilder mesh){
            for(int i=0;i<mesh.VertexCount;i+=6){var a=mesh.Vertices[i];var c=mesh.Vertices[i+1];var b=mesh.Vertices[i+2];var d=mesh.Vertices[i+4];
                float width=Vector3.Distance(a.Position,b.Position),height=Vector3.Distance(a.Position,d.Position);
                float u=MathF.Abs(a.TextureCoordinate.X-b.TextureCoordinate.X)*256+2f*TextureAtlas.EdgeInset,v=MathF.Abs(a.TextureCoordinate.Y-d.TextureCoordinate.Y)*256+2f*TextureAtlas.EdgeInset;
                C(width<=1.0001f&&height<=1.0001f,"Long material face was not subdivided");C(Math.Abs(width*16-u)<.01f&&Math.Abs(height*16-v)<.01f,$"Stretched material face: {width}/{u}, {height}/{v}");
            }
        }
    }
    private static void FarLights()
    {
        var w=new World(173,WorldSize.Infinite,false);w.Time.Restore(900);
        const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        var chunks=(System.Collections.Generic.Dictionary<MDSM.Worlds.Streaming.ChunkAddress,Chunk>)typeof(World).GetField("_resident",flags).GetValue(w);
        void Refresh()=>typeof(World).GetMethod("RefreshResidents",flags).Invoke(w,null);
        var positions=new[]{new Point3(15,50,8),new(1000000000015,50,-1000000000008),new(-1000000000001,50,1000000000008)};
        foreach(var p in positions){var a=MDSM.Worlds.Streaming.ChunkAddress.At(p.X,p.Z);var chunk=new Chunk(a.X,a.Z);chunks[a]=chunk;chunk.SetBlock(MDSM.Worlds.Streaming.Coordinates.Mod(p.X,16),p.Y,MDSM.Worlds.Streaming.Coordinates.Mod(p.Z,16),IndustrialContent.ArcLamp);w.Lighting.SetTower(p,true);}
        var seam=positions[1]+new Point3(1,0,0);var address=MDSM.Worlds.Streaming.ChunkAddress.At(seam.X,seam.Z);var neighbor=new Chunk(address.X,address.Z);chunks[address]=neighbor;Refresh();
        w.Lighting.FlushTowers();C(w.Lighting.TowerLitChunks==4,"Disjoint far tower fields lost resident islands");
        foreach(var p in positions)C((w.Lighting.Packed(p)&15)==14,"Far coordinate tower did not produce gameplay light");
        C((w.Lighting.Packed(seam)&15)==14,"Far tower did not cross its chunk seam");
        var copy=w.MeshSnapshot(neighbor,false);
        try{C((copy.Lighting.Packed(new(0,50,MDSM.Worlds.Streaming.Coordinates.Mod(seam.Z,16)))&15)==14,"Far worker snapshot lost block light");}
        finally{copy.Lighting.ReleaseWorkerScratch();}
        chunks.Remove(address);Refresh();w.Lighting.TowerTerrainChanged();w.Lighting.FlushTowers();C(w.Lighting.TowerLitChunks==3,"Retired chunk retained tower light data");
        chunks[address]=neighbor;Refresh();w.Lighting.TowerTerrainChanged();w.Lighting.FlushTowers();C((w.Lighting.Packed(seam)&15)==14,"Republished chunk did not recover tower light");
        foreach(var p in positions)w.Lighting.SetTower(p,false);w.Lighting.FlushTowers();C(w.Lighting.TowerLitChunks==0,"Disjoint shutdown retained light fields");
        Console.WriteLine("PASS: Disjoint resident tower islands, +/-1e12 block-light seams, immutable mesh snapshots and chunk retirement/restoration.");
    }
    private static void WheelWater()
    {
        var w=PigChecks.Flat();var p=new Point3(15,5,15);IndustrialFinalChecks.Wheel(w,p);w.Electricity.Update(.25);
        var rim=p+new Point3(0,-1,0);C(Water.IsWater(w.Industry.WaterAt(rim)),"Wet assembled rim did not expose water in its open volume");
        Span<BoundingBox> boxes=stackalloc BoundingBox[9];int count=w.BlockBoxes(rim,boxes,true);C(count>0&&boxes[0].Max.Z-boxes[0].Min.Z<.51f,"Wheel retained full-cube collision");
        C(Water.Intersects(w,new BoundingBox(new(15.1f,4.1f,15.02f),new(15.2f,4.2f,15.15f))),"Wheel gap water absent from physics");
        CheckSurface(w,p,false);
        var copy=w.MeshSnapshot(w.GetChunk(0L,0L));C(Water.IsWater(copy.Industry.WaterAt(rim)),"Streamed worker lost waterlogged wheel geometry");CheckSurface(copy,p,false);
        var lamp=p+new Point3(4,0,0);w.SetBlock(lamp.X,lamp.Y,lamp.Z,IndustrialContent.ArcLamp);w.Lighting.SetTower(lamp,true);w.Lighting.FlushTowers();
        C((w.Lighting.Packed(rim)&15)>0,"Open wheel rim blocked tower light");
        w.SetBlock(p.X,p.Y,p.Z,BlockType.Air);w.Lighting.FlushTowers();C((w.Lighting.Packed(rim)&15)==0,"Removed axle left phantom transparent planks in tower light");
        w.SetBlock(p.X,p.Y,p.Z,IndustrialContent.Axle);w.Electricity.Update(.25);w.Lighting.FlushTowers();C((w.Lighting.Packed(rim)&15)>0,"Rebuilt wheel did not restore open-rim lighting");
        w.Lighting.SetTower(lamp,false);w.Lighting.FlushTowers();
        var q=new Point3(35,5,35);IndustrialFinalChecks.Wheel(w,q,true);w.SetBlockState(q,new(MDSM.ContentModel.RuntimeContent.Key(IndustrialContent.Axle),new[]{new System.Collections.Generic.KeyValuePair<string,string>("facing","north")}));w.Electricity.Update(.25);
        CheckSurface(w,q,true);var eastCopy=w.MeshSnapshot(w.GetChunk(2L,2L));CheckSurface(eastCopy,new(3,5,3),true);
        C(w.Industry.At(q).Complete&&w.Industry.At(q).East,"Wheel did not align to its physical plank frame");C(w.Containers.Get(q+new Point3(2,0,0)).AllocatedWatts>399.9,"Auto-aligned wheel did not deliver machine power");
    }
    internal static void CheckSurface(World world,Point3 axle,bool east)
    {
        var faces=new System.Collections.Generic.List<WaterFace>();
        for(int tangent=-1;tangent<=1;tangent++){
            var cell=axle+(east?new Point3(0,-1,tangent):new(tangent,-1,0));
            var above=cell+new Point3(0,1,0);
            C(!Blocks.IsOpaque(world.Industry.WaterAt(above)),"Dry assembled wheel part above water still behaves like an opaque cube");
            C(world.GetBlock(cell.X,cell.Y,cell.Z)==BlockType.WoodenPlanks,"Wheel water changed its recoverable plank identities");
            var chunk=world.GetChunk(MDSM.Worlds.Streaming.Coordinates.FloorDiv(cell.X,16),MDSM.Worlds.Streaming.Coordinates.FloorDiv(cell.Z,16));WaterMeshBuilder.Build(world,chunk,faces);
            C(faces.Any(f=>!f.Side&&f.A.Y>cell.Y+.5f&&f.A.Y<cell.Y+1&&Math.Abs(f.Center.X-cell.X-.5f)<.01f&&Math.Abs(f.Center.Z-cell.Z-.5f)<.01f),$"Missing water top under wheel at tangent {tangent}, east={east}");
        }
    }

}
