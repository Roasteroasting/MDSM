using System;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Xna.Framework;
using MDSM.ContentModel;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;
namespace MDSM.Testing;
internal static partial class CoastalChecks
{
    private static void C(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    private static void Near(double a,double b,string message)=>C(Math.Abs(a-b)<.00001,$"{message}: {a} != {b}");
    private static ItemId B(BlockType b)=>Items.FromBlock(b);
    private static void Put(World w,Point3 p,BlockType b)=>C(w.SetBlock(p.X,p.Y,p.Z,b)||w.GetBlock(p.X,p.Y,p.Z)==b,"Fixture placement failed");
    private static BoundingBox Away=>new(new Vector3(200,100,200),new Vector3(201,102,201));
    internal static void Run(){Plants();Food();Materials();Streaming();Generation();Console.WriteLine("PASS: Shoreline sugarcane, scheduled growth, cascading drops, dairy/shortbread, concrete and stone, negative Infinite save/reload and generation.");}
    private static void Plants()
    {
        double? firstDelay=null;
        foreach(var soil in new[]{BlockType.Grass,BlockType.Sand}){
            var w=PigChecks.Flat();var p=new Point3(15,1,15);Put(w,p+new Point3(0,-1,0),soil);
            C(!w.TryPlace(p,CoastalContent.Sugarcane,Away),"Dry sugarcane planted");Put(w,p+new Point3(1,-1,0),BlockType.WaterSource);
            C(w.TryPlace(p,CoastalContent.Sugarcane,Away),"Coastal cane rejected");var saved=w.Vegetation.Capture();C(saved.Saplings.Length==1,"Missing cane growth timer");
            double delay=saved.Saplings[0].Remaining;if(firstDelay.HasValue)Near(delay,firstDelay.Value,"Grass/sand growth rate differs");else firstDelay=delay;C(delay>=540&&delay<=1620,"Cane growth not centered on 18 minutes");
            w.Vegetation.Update(delay-.01,null);C(w.GetBlock(p.X,2,p.Z)==BlockType.Air,"Early cane growth");w.Vegetation.Update(.02,null);C(w.GetBlock(p.X,2,p.Z)==CoastalContent.Sugarcane,"Cane did not grow");
            var timer=w.Vegetation.Capture().Saplings.Single();w.Vegetation.Update(timer.Remaining+.01,null);C(w.GetBlock(p.X,3,p.Z)==CoastalContent.Sugarcane&&w.Vegetation.Capture().Saplings.Length==0,"Three-high cap/timer");
            C(!w.TryPlace(p+new Point3(0,3,0),CoastalContent.Sugarcane,Away),"Fourth cane planted");
            var drops=new DroppedItems(w);w.LiveDrops=drops;var mining=new MiningController();var inv=new Inventory();
            C(mining.Update(w,drops,new BlockHit(p,default,1),true,1,inv),"Hand could not harvest cane");
            C(Enumerable.Range(1,3).All(y=>w.GetBlock(p.X,y,p.Z)==BlockType.Air)&&drops.Entities.Sum(d=>d.Count)==3&&drops.Entities.All(d=>d.Item==CoastalContent.Cane),"Lower cane did not atomically drop all three blocks");
            for(int y=1;y<=3;y++)Put(w,new(p.X,y,p.Z),CoastalContent.Sugarcane);int before=drops.Entities.Sum(d=>d.Count);
            Put(w,p+new Point3(1,-1,0),BlockType.Air);C(w.GetBlock(p.X,1,p.Z)==BlockType.Air&&drops.Entities.Sum(d=>d.Count)==before+3,"Water removal lost supported stalk loot");
            C(Items.IsSprite(CoastalContent.Cane)&&!Blocks.IsSolid(CoastalContent.Sugarcane)&&Blocks.PlantHeight(CoastalContent.Sugarcane)==1,"Cane model/item category");
            var mesh=new ChunkMeshBuilder();Put(w,p+new Point3(1,-1,0),BlockType.WaterFlow1);Put(w,p,CoastalContent.Sugarcane);mesh.BuildBlock(w,p);C(mesh.VertexCount==24,"Cane must have two double-sided X planes");
            var growth=w.Vegetation.Capture().Saplings.Single();var inventory=new Inventory();inventory.SetSlot(0,new(CoastalContent.Milk,1));inventory.SetSlot(1,new(CoastalContent.Shortbread,1));inventory.SetSlot(2,new(CoastalContent.Sugar,64));inventory.SetSlot(3,new(CoastalContent.Butter,64));
            using var save=new MemoryStream();WorldSerializer.Write(save,new(w,"Coastal foods",new(40,1,40),0,0,inventory));save.Position=0;var loaded=WorldSerializer.Read(save);C(loaded.World.GetBlock(p.X,p.Y,p.Z)==CoastalContent.Sugarcane&&loaded.Inventory[0].Item==CoastalContent.Milk&&loaded.Inventory[1].Item==CoastalContent.Shortbread&&loaded.Inventory[2].Count==64&&loaded.Inventory[3].Count==64,"Registered food/cane save");Near(loaded.World.Vegetation.Capture().Saplings.Single().Remaining,growth.Remaining,"Saved cane deadline");
            var hit=new BlockHit(p,new Point3(0,1,0),1);C(BlockPlacement.PlacementCell(w,hit)==p+new Point3(0,1,0),"Targeted cane replaced its own stalk");
        }
        // Identical seeded deadlines prove substrate-independent rates; sample mean checks distribution.
        var sample=PigChecks.Flat();var timings=new System.Collections.Generic.List<double>();
        for(int z=2;z<120;z+=3)for(int x=2;x<120;x+=3){Put(sample,new(x,0,z),x%2==0?BlockType.Grass:BlockType.Sand);Put(sample,new(x+1,0,z),BlockType.WaterSource);C(sample.TryPlace(new(x,1,z),CoastalContent.Sugarcane,Away),"Sample planting");}
        timings.AddRange(sample.Vegetation.Capture().Saplings.Select(t=>t.Remaining));C(Math.Abs(timings.Average()-1080)<30&&timings.Max()-timings.Min()>1000,"Cane randomness/mean");
    }
    private static BlockContainer Cooker(int recipe){var c=new BlockContainer(default,BlockType.ElectricCooker,null);C(c.SelectRecipe(recipe),"Cooker selection");return c;}
    private static void Food()
    {
        var w=PigChecks.Flat();var population=new PassiveMobPopulation(w,new[]{new MobState(MobSpecies.Cow,new(20,1,20),0,10),new MobState(MobSpecies.Pig,new(21,1,20),0,10)});var inv=new Inventory();inv.SetSlot(0,new(Items.Bucket,1));
        C(!population.TryMilk(population.Entities[1],inv)&&population.TryMilk(population.Entities[0],inv)&&inv.Selected.Item==CoastalContent.Milk,"Milking cow/bucket identity");
        var player=new Player(new(40,1,40));player.TakeDamage(10,false,true);double health=player.HealthValue;C(ItemUse.TryConsume(player,inv,true,false),"Milk drinking");Near(player.HealthValue,health+4,"Milk healing");C(inv.Selected.Item==Items.Bucket,"Drank milk lost bucket");
        foreach(var item in new[]{CoastalContent.Sugar,CoastalContent.Butter}){inv.SetSlot(0,new(item,1));C(!ItemUse.TryConsume(player,inv,true,false)&&inv.Selected.Count==1,"Ingredient was edible");C(CreativeCategories.For(item)==CreativeCategory.Food,"Food ingredient category");}
        inv.SetSlot(0,new(CoastalContent.Shortbread,1));health=player.HealthValue;C(ItemUse.TryConsume(player,inv,true,false)&&inv.Selected.IsEmpty,"Shortbread eating");Near(player.HealthValue,Math.Min(20,health+8),"Shortbread healing");
        for(int i=0;i<Inventory.SlotCount;i++)inv.SetSlot(i,new(B(BlockType.Stone),64));inv.SetSlot(0,new(Items.Bucket,2));C(!population.TryMilk(population.Entities[0],inv)&&inv.Selected.Count==2,"Full inventory consumed a milk bucket");inv.SetSlot(1,default);C(population.TryMilk(population.Entities[0],inv)&&inv.Selected.Count==1&&inv[1].Item==CoastalContent.Milk,"Stacked empty buckets");
        var dairy=Cooker(5);dairy.SetSlot(0,new(CoastalContent.Milk,1));dairy.SetSlot(3,new(CoastalContent.Butter,63));dairy.SetSlot(4,new(B(BlockType.Stone),64));dairy.SetSlot(5,new(B(BlockType.Stone),64));C(dairy.RequestedWatts==0,"Butter overflow requested power");dairy.SetSlot(4,default);C(dairy.RequestedWatts==0,"Butter and bucket overcommitted same output slot");dairy.SetSlot(5,default);dairy.ReceivePower(400,2);Near(dairy.Progress,2,"Dairy saved work");var loaded=Cooker(5);loaded.Restore(StreamingJson.Decode<BlockEntityState>(StreamingJson.Encode(dairy.Capture())));loaded.ReceivePower(400,2);C(loaded[0].IsEmpty&&loaded[3].Count==64&&loaded[4]==new ItemStack(CoastalContent.Butter,2)&&loaded[5].Item==Items.Bucket,"Butter/bucket atomic recipe restore");
        var biscuit=Cooker(6);biscuit.SetSlot(0,new(CoastalContent.Sugar,1));biscuit.SetSlot(1,new(CoastalContent.Butter,2));biscuit.SetSlot(2,new(Items.Wheat,2));C(biscuit.RequestedWatts==0,"Insufficient wheat accepted");biscuit.SetSlot(2,new(Items.Wheat,3));biscuit.ReceivePower(1600,2);C(biscuit[3].Item==CoastalContent.Shortbread&&Enumerable.Range(0,3).All(i=>biscuit[i].IsEmpty),"Shortbread exact quantities/capped speed");
        foreach(int width in new[]{2,3}){var grid=new CraftingGrid(width);grid.SetSlot(grid.SlotCount-1,new(CoastalContent.Cane,2));C(grid.Preview==new ItemStack(CoastalContent.Sugar,1),"Sugar inventory/table recipe");var cursor=new InventoryInteraction(new Inventory());C(grid.TryCraft(cursor)&&grid[grid.SlotCount-1].Count==1,"Sugar craft quantity");}
    }
    private static void Materials()
    {
        foreach(var furnace in new[]{BlockType.Furnace,BlockType.Smoker,BlockType.BlastFurnace,BlockType.BrickKiln,BlockType.ElectricFurnace})foreach(var pair in new[]{(BlockType.Cobblestone,BlockType.Stone),(BlockType.Stone,StoneMaterials.SmoothStone)}){
            if(furnace==BlockType.ElectricFurnace){var m=new BlockContainer(default,furnace,null);m.SetSlot(0,new(B(pair.Item1),1));m.ReceivePower(2000,2.5);C(m[4].Item==B(pair.Item2),"Electric stone smelt");}
            else {var m=new BlockContainer(default,furnace,null);m.SetSlot(0,new(B(pair.Item1),1));m.SetSlot(1,new(Items.Coal,1));m.Update(10);C(m[2].Item==B(pair.Item2),"Stone chain in "+furnace);}
        }
        var mix=new BlockContainer(default,BlockType.ElectricFurnace,null);mix.SetSlot(0,new(B(BlockType.Sand),4));mix.SetSlot(1,new(B(BlockType.Gravel),4));mix.ReceivePower(2000,3);C(mix.SelectedRecipe==1,"Bulk concrete not selected");var restored=new BlockContainer(default,mix.Block,null);restored.Restore(StreamingJson.Decode<BlockEntityState>(StreamingJson.Encode(mix.Capture())));restored.ReceivePower(2000,5);C(restored[4]==new ItemStack(B(StoneMaterials.Concrete),8)&&restored[0].IsEmpty&&restored[1].IsEmpty,"Concrete exact 4+4=8/restore");
        var glass=new BlockContainer(default,mix.Block,null);glass.SetSlot(0,new(B(BlockType.Sand),8));glass.ReceivePower(2000,1);glass.SetSlot(1,new(B(BlockType.Gravel),4));glass.ReceivePower(2000,1.5);C(glass[4].Item==B(BlockType.Glass)&&glass[1].Count==4,"Concrete stole partially completed glass work");
        var w=PigChecks.Flat();var p=new Point3(15,1,15);var tool=new ItemStack(Items.Tool(ToolTier.Iron,ToolKind.Pickaxe),1);var mesh=new ChunkMeshBuilder();
        for(int color=0;color<16;color++){
            var grid=new CraftingGrid(3);grid.SetSlot(2,new(B(StoneMaterials.Concrete),64));grid.SetSlot(8,new(Items.Dye((DyeColor)color),63));C(grid.Preview.IsEmpty,"Mismatched concrete dye quantity");grid.SetSlot(8,new(Items.Dye((DyeColor)color),64));C(grid.Preview==new ItemStack(StoneMaterials.ConcreteItem(color),64),"Concrete stack dye preview");var cursor=new InventoryInteraction(new Inventory());C(grid.TryCraft(cursor)&&grid[2].IsEmpty&&grid[8].IsEmpty,"Concrete atomic stack dye");
            invPlace(w,p,cursor.Cursor.Item);C(StoneMaterials.Color(w,p)==color,"Concrete state color");var drops=new DroppedItems(w);var miner=new MiningController();var inv=new Inventory();inv.SetSlot(0,tool);C(miner.Update(w,drops,new BlockHit(p,default,1),true,100,inv)&&drops.Entities.Single().Item==cursor.Cursor.Item,"Concrete mining lost tint");
            mesh.AppendInventoryItem(cursor.Cursor.Item);C(mesh.VertexCount==36&&mesh.Vertices[0].Color.R<=255,"Concrete icon mesh");
        }
        foreach(var material in new[]{(BlockType.Stone,StoneMaterials.StoneSlab,StoneMaterials.StoneStairs,StoneMaterials.DoubleStone),(StoneMaterials.SmoothStone,StoneMaterials.SmoothSlab,StoneMaterials.SmoothStairs,StoneMaterials.DoubleSmooth)}){
            var grid=new CraftingGrid(3);for(int x=0;x<3;x++)grid.SetSlot(x+3,new(B(material.Item1),1));C(grid.Preview==new ItemStack(B(material.Item2),6),"Stone slab recipe");
            C(w.PlaceBuilding(p,material.Item2,0,false,Away,new(0,-1,0))&&w.PlaceBuilding(p,material.Item2,0,true,Away,new(0,-1,0))&&w.GetBlock(p.X,p.Y,p.Z)==material.Item4,"Stone double slab joining");Span<ItemId> drops=new ItemId[5];C(MiningRules.Drops(material.Item4,tool,new Random(1),drops)==2&&drops[0]==B(material.Item2),"Stone double slab drops");Put(w,p,BlockType.Air);
            foreach(bool upper in new[]{false,true}){C(w.PlaceBuilding(p,material.Item3,3,upper,Away,new(0,-1,0)),"Stone stairs placement");C((w.Structure(p).Facing&7)==(3|(upper?4:0)),"Stone stair state");mesh.BuildBlock(w,p);C(mesh.VertexCount>0,"Stone stair geometry");Put(w,p,BlockType.Air);}
        }
        void invPlace(World world,Point3 cell,ItemId item){var inv=new Inventory();inv.SetSlot(0,new(item,1));C(BlockPlacement.TryPlace(world,inv,cell,Away),"Colored concrete placement");}
    }
    private static void Streaming()
    {
        string root=Path.Combine(AppContext.BaseDirectory,".coastal-"+Guid.NewGuid().ToString("N"));World w=null;var p=new Point3(-16,111,-16);double remaining=0;
        try{
            w=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);w.LiveMobs=new PassiveMobPopulation(w);w.LiveDrops=new DroppedItems(w);Pump(new(-1,-1),()=>w.IsLoaded(p)&&w.IsLoaded(p+new Point3(-1,0,0))&&w.IsLoaded(p+new Point3(0,0,-1)));
            Put(w,p+new Point3(0,-1,0),BlockType.Grass);Put(w,p+new Point3(-1,-1,0),BlockType.WaterSource);Put(w,p,BlockType.Air);C(w.TryPlace(p,CoastalContent.Sugarcane,Away),"Negative seam cane planting");
            var owned=w.Vegetation.CaptureOwned(ChunkAddress.At(p.X,p.Z));remaining=owned.Saplings.Single(t=>t.Cell==p).Remaining;
            var concrete=p+new Point3(1,0,0);Put(w,concrete,BlockType.Air);C(StoneMaterials.Place(w,concrete,StoneMaterials.ConcreteItem(14),Away,null),"Streamed red concrete");
            Pump(new(10,10),()=>!w.IsLoaded(p));w.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();w=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);w.LiveMobs=new PassiveMobPopulation(w);w.LiveDrops=new DroppedItems(w);Pump(new(-1,-1),()=>w.IsLoaded(p)&&w.IsLoaded(p+new Point3(-1,0,0))&&w.IsLoaded(p+new Point3(0,0,-1)));
            C(w.GetBlock(p.X,p.Y,p.Z)==CoastalContent.Sugarcane&&StoneMaterials.Color(w,concrete)==14,"Registered chunk persisted cane/concrete");Near(w.Vegetation.CaptureOwned(ChunkAddress.At(p.X,p.Z)).Saplings.Single(t=>t.Cell==p).Remaining,remaining,"Dormant deadline changed");
            w.Vegetation.Update(remaining+.01,null);C(w.GetBlock(p.X,p.Y+1,p.Z)==CoastalContent.Sugarcane,"Reloaded cane failed growth");
            // A three-high dormant owner must recheck water edited while its chunk was absent.
            Put(w,p+new Point3(0,2,0),CoastalContent.Sugarcane);Put(w,p+new Point3(-1,-1,0),BlockType.Air); // ordinary event path clears all three
            C(w.GetBlock(p.X,p.Y,p.Z)==BlockType.Air&&w.LiveDrops.Entities.Where(d=>d.Item==CoastalContent.Cane).Sum(d=>d.Count)==3,"Streamed support drop count");
            for(int y=0;y<3;y++)Put(w,p+new Point3(0,y,0),CoastalContent.Sugarcane);int before=w.LiveDrops.Entities.Sum(d=>d.Count);w.TryGetChunkAt(p.X,p.Z,out var owner);w.CheckCaneChunk(owner);C(w.GetBlock(p.X,p.Y,p.Z)==BlockType.Air&&w.LiveDrops.Entities.Sum(d=>d.Count)==before+3,"Chunk activation lost unsupported base/upper drops");
        }finally{w?.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();if(Directory.Exists(root))Directory.Delete(root,true);}
        void Pump(ChunkAddress center,Func<bool> ready){var time=System.Diagnostics.Stopwatch.StartNew();do{w.UpdateStreaming(center);if(w.ChunkLifecycle.Error is Exception e)throw e;if(time.Elapsed.TotalSeconds>60)throw new TimeoutException("Coastal streaming");Thread.Sleep(1);}while(!ready());}
    }
    private static void Generation()
    {
        var generator=new BetaDensityGenerator(173);int count=0;
        void Inspect(ChunkAddress address)
        {
            var chunk=generator.GenerateComplete(address,CancellationToken.None);if(chunk.StateData==null)return;
            var second=generator.GenerateComplete(address,CancellationToken.None);C(second.StateData!=null,"Cane generation nondeterministic");
            for(int i=0;i<32768;i++){
                C(chunk.StateData[i]==second.StateData[i],"Cane state repeatability");if(chunk.StateData.TypeAt(i)!=CoastalContent.Sugarcane)continue;
                int y=i/256,lx=i%16,lz=i/16%16;if(chunk.StateData.TypeAt(Coordinates.Index(lx,y-1,lz))==CoastalContent.Sugarcane)continue;
                C(chunk.StateData.TypeAt(Coordinates.Index(lx,y-1,lz)) is BlockType.Grass or BlockType.Sand,"Generated cane substrate");int height=0;while(y+height<128&&chunk.StateData.TypeAt(Coordinates.Index(lx,y+height,lz))==CoastalContent.Sugarcane)height++;C(height is 2 or 3,"Generated cane height");count++;
            }
        }
        for(int z=-6;z<=6&&count<8;z++)for(int x=-6;x<=6&&count<8;x++)Inspect(new(x,z));
        for(long cz=-200;cz<=200&&count<8;cz+=3)for(long cx=-200;cx<=200&&count<8;cx+=3)
            if(generator.SurfaceClimate.At(cx*16+8,cz*16+8)==Biome.WillowFen)Inspect(new(cx,cz));
        C(count>0,"No naturally generated shoreline cane found");Console.WriteLine($"Natural cane fixture: {count} stalks, deterministic registered palettes.");
    }
}
