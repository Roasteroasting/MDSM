using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Xna.Framework;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;
namespace MDSM.Testing;
internal static class MeatChecks
{
    private static void C(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    internal static readonly ItemId[] ItemsAll={MeatContent.RawBeef,MeatContent.Steak,MeatContent.RawChicken,MeatContent.CookedChicken,MeatContent.RawMutton,MeatContent.CookedMutton};
    internal static void Run(){Drops();Cooking();Streaming();Console.WriteLine("PASS: All meat drops/resources, sheared sheep and babies, cooking, healing, registered saves and negative Infinite drop/container persistence.");}
    private static void Drops()
    {
        var w=PigChecks.Flat();
        foreach(var species in new[]{MobSpecies.Pig,MobSpecies.Cow,MobSpecies.Chicken,MobSpecies.Sheep}){
            var quantities=new HashSet<int>();
            var pop=new PassiveMobPopulation(w,Enumerable.Range(0,48).Select(i=>new MobState(species,new(20,1,20),0,MobDefinitions.Get(species).MaximumHealth,Sheared:species==MobSpecies.Sheep&&i%2==0,WoolSeconds:species==MobSpecies.Sheep&&i%2==0?300:0)).ToArray());
            for(int i=0;i<48;i++){
                var mob=pop.Entities[0];var drops=new DroppedItems(w);
                C(pop.Hit(mob,100,Vector3.Zero,drops)&&!pop.Hit(mob,100,Vector3.Zero,drops),"Death was not exactly once");
                ItemId meat=species==MobSpecies.Pig?Items.RawPorkchop:MeatContent.Drop(species);int amount=drops.Entities.Where(d=>d.Item==meat).Sum(d=>d.Count);C(amount is 1 or 2,"Meat quantity outside 1-2");quantities.Add(amount);
                if(species!=MobSpecies.Pig){int resources=drops.Entities.Where(d=>d.Item==mob.Definition.Drop).Sum(d=>d.Count);C(mob.Sheared?resources==0:resources>=1&&resources<=mob.Definition.MaximumDrop,"Original animal resource changed");}
                C(drops.Entities.All(d=>d.Item==meat||d.Item==mob.Definition.Drop),"Unexpected death loot");
            }
            C(quantities.Count==2,"Meat range did not include both values");
            var babies=new PassiveMobPopulation(w,new[]{new MobState(species,new(20,1,20),0,6,BabySeconds:100,Bred:true)});var noLoot=new DroppedItems(w);C(babies.Hit(babies.Entities[0],100,Vector3.Zero,noLoot)&&noLoot.Entities.Count==0,"Baby dropped loot");
        }
        // Reserve both resource and nonstackable meat entities before any damage.
        var population=new PassiveMobPopulation(w,new[]{new MobState(MobSpecies.Cow,new(20,1,20),0,10)});var full=new DroppedItems(w);full.Spawn(Items.Leather,1,new(20,1,20));
        var list=(List<DroppedItem>)typeof(DroppedItems).GetField("_items",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(full);
        list.AddRange(Enumerable.Repeat(list[0],DroppedItems.MaximumEntities-2));var cow=population.Entities[0];C(!population.Hit(cow,100,Vector3.Zero,full)&&cow.Health==10&&population.Entities.Count==1,"Capacity failure partially killed/looted cow");
    }
    private static void Cooking()
    {
        var player=new Player(new(40,1,40));var inventory=new Inventory();
        for(int i=0;i<6;i++){
            var item=ItemsAll[i];C(Items.IsSprite(item)&&CreativeCategories.For(item)==CreativeCategory.Food&&Items.StackLimit(item)==1,"Meat inventory integration");
            player=new Player(new(40,1,40));player.TakeDamage(18,false,true);double before=player.HealthValue;inventory.SetSlot(0,new(item,1));C(ItemUse.TryConsume(player,inventory,true,false)&&inventory.Selected.IsEmpty,"Meat eating");C(player.HealthValue==before+(i%2==0?2:i==1?8:6),"Wrong meat healing");
        }
        for(int i=0;i<6;i+=2){
            foreach(var block in new[]{BlockType.Furnace,BlockType.Smoker,BlockType.ElectricFurnace,BlockType.ElectricCooker}){
                var machine=new BlockContainer(default,block,null);if(block==BlockType.ElectricCooker)machine.SelectRecipe(7+i/2);machine.SetSlot(0,new(ItemsAll[i],1));
                int output=AdvancedProcessing.Machine(block)?AdvancedProcessing.Inputs(block):2;
                if(AdvancedProcessing.Machine(block)){machine.ReceivePower(machine.NominalWatts,1);var saved=machine.Capture();machine=new(default,block,null);machine.Restore(StreamingJson.Decode<BlockEntityState>(StreamingJson.Encode(saved)));machine.ReceivePower(machine.NominalWatts,10);}
                else {machine.SetSlot(1,new(Items.Coal,1));machine.Update(10);}
                C(machine[output].Item==ItemsAll[i+1]&&machine[0].IsEmpty,"Meat cooking/partial restore in "+block);
            }
            C(Smelting.Result(ItemsAll[i],BlockType.BlastFurnace)==default&&Smelting.Result(ItemsAll[i],BlockType.BrickKiln)==default,"Meat entered metal/clay processing");
        }
        var w=PigChecks.Flat();for(int i=0;i<6;i++)inventory.SetSlot(i,new(ItemsAll[i],1));using var file=new MemoryStream();WorldSerializer.Write(file,new(w,"Meat",new(40,1,40),0,0,inventory));file.Position=0;var loaded=WorldSerializer.Read(file);for(int i=0;i<6;i++)C(loaded.Inventory[i].Item==ItemsAll[i],"Registered meat inventory save");
    }
    private static void Streaming()
    {
        string root=Path.Combine(AppContext.BaseDirectory,".meats-"+Guid.NewGuid().ToString("N"));World w=null;var p=new Point3(-16,111,-16);
        try{
            Open();Pump(new(-1,-1),()=>w.IsLoaded(p));C(w.SetBlock(p.X,p.Y,p.Z,BlockType.Chest),"Streamed chest");var chest=w.Containers.Get(p);for(int i=0;i<6;i++)chest.SetSlot(i,new(ItemsAll[i],1));w.LiveDrops.Spawn(MeatContent.RawBeef,1,w.Center(p+new Point3(1,1,0)));
            Pump(new(10,10),()=>!w.IsLoaded(p));w.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();Open();Pump(new(-1,-1),()=>w.IsLoaded(p));chest=w.Containers.Get(p);for(int i=0;i<6;i++)C(chest[i].Item==ItemsAll[i],"Streamed meat item changed");C(w.LiveDrops.Entities.Any(d=>d.Item==MeatContent.RawBeef),"Streamed meat drop lost");
        }finally{w?.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();if(Directory.Exists(root))Directory.Delete(root,true);}
        void Open(){w=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);w.LiveMobs=new PassiveMobPopulation(w);w.LiveDrops=new DroppedItems(w);}
        void Pump(ChunkAddress center,Func<bool> done){var timer=System.Diagnostics.Stopwatch.StartNew();do{w.UpdateStreaming(center);if(w.ChunkLifecycle.Error is Exception e)throw e;if(timer.Elapsed.TotalSeconds>60)throw new TimeoutException();Thread.Sleep(1);}while(!done());}
    }
}
