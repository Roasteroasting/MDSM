using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using MDSM.ContentModel;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Worlds;

namespace MDSM.Testing;

internal static class RegisteredOverhaulChecks
{
    internal static void Isolated()
    {
        foreach(string flag in new[]{"--registered-overhaul-test","--registered-order-test"})
        {
            var start=new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath){UseShellExecute=false,CreateNoWindow=true,WindowStyle=System.Diagnostics.ProcessWindowStyle.Hidden};
            if(Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet",StringComparison.OrdinalIgnoreCase))start.ArgumentList.Add(typeof(RegisteredOverhaulChecks).Assembly.Location);
            start.ArgumentList.Add(flag);using var process=System.Diagnostics.Process.Start(start);
            if(!process.WaitForExit(180000)){process.Kill(true);throw new TimeoutException("Isolated registry regression timed out.");}
            if(process.ExitCode!=0)throw new Exception("Isolated registry regression failed: "+flag);
        }
    }
    internal static void Run()
    {
        void C(bool value,string message){if(!value)throw new Exception(message);}
        BlockType last=default;ItemId placed=default,ingredient=default;
        for(int i=0;i<300;i++)
        {
            last=RuntimeContent.RegisterBlock(new("regression:block_"+i),new("REGRESSION BLOCK",true,true,BlockShape.Cube,3));
            placed=RuntimeContent.RegisterItem(new("regression:placed_"+i),new("REGRESSION PLACEMENT"),last);
        }
        for(int i=0;i<66000;i++)ingredient=RuntimeContent.RegisterItem(new("regression:item_"+i),new("REGRESSION INGREDIENT",Sprite:85));
        C((int)last>255&&ingredient.Value>65535&&Items.TryGetBlock(placed,out var linked)&&linked==last&&placed.Value!=(int)last,"Wide independent registration failed.");
        var world=PigChecks.Flat();var p=new Point3(20,3,20);var inventory=new Inventory();inventory.SetSlot(0,new(placed,4));
        C(MDSM.Gameplay.BlockPlacement.TryPlace(world,inventory,p,new MDSM.Gameplay.Player(new(40,1,40)).Bounds)&&world.GetBlock(p.X,p.Y,p.Z)==last,"Wide block placement failed.");
        inventory.SetSlot(1,new(ingredient,64));var wool=new Point3(21,3,20);inventory.SetSlot(0,new(WoolMaterials.Wool(14),2));
        C(MDSM.Gameplay.BlockPlacement.TryPlace(world,inventory,wool,new MDSM.Gameplay.Player(new(40,1,40)).Bounds),"State placement failed.");
        C(world.BlockState(wool).Properties["color"]=="red"&&BlockStates.Get(world.StateHandle(wool)).Facing==0,"Color still overloads orientation.");
        var unknown=RuntimeContent.ResolveBlock(new("future:unknown_machine"));var unknownItem=RuntimeContent.ResolveItem(new("future:unknown_item"));world.SetBlock(22,3,20,unknown);inventory.SetSlot(2,new(unknownItem,7));
        var schema=new BlockStateSchema(new[]{("grade","one",new[]{"one","two"})});
        var shaped=RuntimeContent.RegisterBlock(new("regression:stateful"),new("STATEFUL",true,false,BlockShape.Stairs,3),schema);
        var shapeCell=new Point3(24,3,20);var shapeState=new RegisteredBlockState(new("regression:stateful"),new[]{new System.Collections.Generic.KeyValuePair<string,string>("grade","two"),new("facing","east"),new("half","top")});
        C(world.SetBlockState(shapeCell,shapeState)&&world.Structure(shapeCell).Facing==5,"Registered shape state failed.");
        world.SetBlock(25,0,21,BlockType.Grass);world.SetBlock(25,1,21,BlockType.DoubleTallGrassLower);
        C(!Items.TryFromBlock(shaped,out _)&&MDSM.Gameplay.MiningRules.Drop(shaped,default,new Random(173))==null,"An item was invented for a state-only block.");
        try{BlockStates.Intern(new(new("regression:stateful"),new[]{new System.Collections.Generic.KeyValuePair<string,string>("grade","three")}));throw new Exception("Invalid property domain accepted.");}catch(ArgumentException){}
        var tool=RuntimeContent.ResolveItem(new("future:unknown_tool"));inventory.SetSlot(3,new(tool,1,88,Guid.NewGuid()));
        var helmet=RuntimeContent.ResolveItem(new("future:unknown_helmet"));inventory.SetEquipment(0,new(helmet,1,37,Guid.NewGuid()));
        using var extension=System.Text.Json.JsonDocument.Parse("{\"mode\":\"future\",\"energy\":12345}");
        world.Containers.Unknown[new(22,3,20)]=new(new(22,3,20),unknown,new[]{new ItemStack(unknownItem,3)},12,10,80){Extensions=new(){{"future_control",extension.RootElement.Clone()}}};
        using var stream=new MemoryStream();WorldSerializer.WriteRegistered(stream,new(world,"Registered",new(40,1,40),0,0,inventory));stream.Position=0;var loaded=WorldSerializer.ReadRegistered(stream);
        File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory,"registered-validation-world.dat"),stream.ToArray());
        C(loaded.Inventory[1]==inventory[1]&&loaded.Inventory[2]==inventory[2]&&loaded.World.GetBlock(p.X,p.Y,p.Z)==last&&loaded.World.WoolColor(wool)==14&&RuntimeContent.Key(loaded.World.GetBlock(22,3,20)).Value=="future:unknown_machine","Named wide-content roundtrip failed.");
        C(loaded.Inventory[3]==inventory[3]&&loaded.Inventory.Equipped(0)==inventory.Equipped(0)&&loaded.World.BlockState(shapeCell).Equals(shapeState)&&loaded.World.Containers.Unknown[new(22,3,20)].Extensions["future_control"].GetProperty("energy").GetInt32()==12345,"Unknown equipment/entity data or declared shape properties lost.");
        var mesh=new MDSM.Rendering.ChunkMeshBuilder();mesh.BuildBlock(loaded.World,p);C(mesh.VertexCount>0&&mesh.VertexCount%6==0,"Wide content cannot mesh.");
        Streamed(inventory,shapeState);
        string directory=Path.Combine(AppContext.BaseDirectory,".registered-migration-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
        try
        {
            string file=Path.Combine(directory,"world.dat");var oldWorld=PigChecks.Flat();var original=new WorldSave(oldWorld,"Migration",new(40,1,40),0,0,new Inventory());
            using(var output=File.Create(file))WorldSerializer.WriteCompressed(output,original,SaveCodec.Zstandard);
            byte[] hash=SHA256.HashData(File.ReadAllBytes(file));
            try{RegisteredSaveMigration.EnsureCurrent(directory,active:true);throw new Exception("Active world conversion was permitted.");}catch(IOException){}
            try{SaveMigrationWorkspace.Convert(directory,_=>throw new IOException("Injected conversion failure"),_=>{});throw new Exception("Failed conversion activated.");}catch(IOException){}
            C(hash.AsSpan().SequenceEqual(SHA256.HashData(File.ReadAllBytes(file))),"Conversion failure damaged original.");
            string backup=SaveMigrationWorkspace.Convert(directory,stage=>
            {
                WorldSave save;using(var input=File.OpenRead(Path.Combine(stage,"world.dat")))save=WorldSerializer.Read(input);
                using var output=File.Create(Path.Combine(stage,"world.dat"));WorldSerializer.WriteRegistered(output,save);
            },stage=>{using var input=File.OpenRead(Path.Combine(stage,"world.dat"));C(WorldSerializer.ReadRegistered(input).Name==original.Name,"Converted copy did not reopen.");});
            C(hash.AsSpan().SequenceEqual(SHA256.HashData(File.ReadAllBytes(Path.Combine(backup,"world.dat")))),"Original backup changed.");
            Console.WriteLine("PASS: Verified conversion switches a copy and retains the exact original; failed conversion leaves original intact.");
            string recoveryRoot=Path.Combine(AppContext.BaseDirectory,".registered-recovery-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(recoveryRoot);
            string id=Guid.NewGuid().ToString("N"),stageName=id+".migration-ready",backupName=id+".pre-registry-original";
            Directory.CreateDirectory(Path.Combine(recoveryRoot,stageName));Directory.CreateDirectory(Path.Combine(recoveryRoot,backupName));
            File.Copy(Path.Combine(directory,"world.dat"),Path.Combine(recoveryRoot,stageName,"world.dat"));File.Copy(Path.Combine(backup,"world.dat"),Path.Combine(recoveryRoot,backupName,"world.dat"));
            File.WriteAllText(Path.Combine(recoveryRoot,id+".migration.json"),System.Text.Json.JsonSerializer.Serialize(new{Source=id,Stage=stageName,Backup=backupName}));
            C(new WorldSaveManager(recoveryRoot).ListWorlds().Single().Id==id&&Directory.Exists(Path.Combine(recoveryRoot,backupName))&&!File.Exists(Path.Combine(recoveryRoot,id+".migration.json")),"World listing did not recover an interrupted directory switch.");
            Console.WriteLine("PASS: World selection recovers a ready migration interrupted between directory renames, retaining the original backup.");
        }
        finally
        {
            // Intentionally retain the tiny diagnostic migration/backup directories in ignored bin.
        }
        Console.WriteLine("PASS: Actual placement, inventory, meshing and registered persistence beyond 255 blocks / 65,535 items; explicit colors and unknown content.");
    }
    internal static void DifferentOrder()
    {
        var block=RuntimeContent.RegisterBlock(new("regression:block_299"),new("REGRESSION BLOCK",true,true,BlockShape.Cube,3));
        var item=RuntimeContent.RegisterItem(new("regression:item_65999"),new("REGRESSION INGREDIENT",Sprite:85));
        RuntimeContent.RegisterBlock(new("regression:stateful"),new("STATEFUL",true,false,BlockShape.Stairs,3),new(new[]{("grade","one",new[]{"one","two"})}));
        using var input=File.OpenRead(Path.Combine(AppContext.BaseDirectory,"registered-validation-world.dat"));var loaded=WorldSerializer.Read(input);
        if(loaded.World.GetBlock(20,3,20)!=block||loaded.Inventory[1].Item!=item||loaded.Inventory[1].Count!=64||item.Value>65535||loaded.World.Structure(new(24,3,20)).Facing!=5)throw new Exception("Different runtime registration order changed persisted identities.");
        Console.WriteLine($"PASS: Separate-process named mapping resolves old wide content to reordered handles block={(int)block}, item={item.Value}.");
    }
    private static void Streamed(Inventory inventory,RegisteredBlockState state)
    {
        string root=Path.Combine(AppContext.BaseDirectory,".registered-stream-"+Guid.NewGuid().ToString("N"));var manager=new WorldSaveManager(root);string id=Guid.NewGuid().ToString("N");
        var p=new Point3(15,120,0);var q=new Point3(16,120,0);World world=World.OpenStreamed(173,Path.Combine(root,id,"regions"),loaded:3,render:1,simulation:1);
        try
        {
            Pump(world,new(0,0),()=>world.IsLoaded(p)&&world.IsLoaded(q));world.SetBlockState(p,state);world.SetBlockState(q,state);world.Dimension=new("regression:stream_dimension");
            manager.Save(id,new(world,"Wide streamed",new(0,120,0),0,0,inventory));
            Pump(world,new(10,10),()=>!world.IsLoaded(p)&&!world.IsLoaded(q));world.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();world=null;
            var loaded=manager.Load(id);world=loaded.World;Pump(world,new(0,0),()=>world.IsLoaded(p)&&world.IsLoaded(q));
            if(!world.BlockState(p).Equals(state)||!world.BlockState(q).Equals(state)||loaded.Inventory[1]!=inventory[1]||loaded.Inventory.Equipped(0)!=inventory.Equipped(0)||world.Dimension.Value!="regression:stream_dimension")throw new Exception("Wide streamed states/items/dimension failed across seam/save/reload.");
            Console.WriteLine("PASS: Wide states across Infinite seam, retirement/reload, named manifest inventories and dimension identity.");
        }
        finally{world?.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();}
        static void Pump(World world,MDSM.Worlds.Streaming.ChunkAddress focus,Func<bool> ready)
        {
            var timer=System.Diagnostics.Stopwatch.StartNew();do{world.UpdateStreaming(focus);if(world.ChunkLifecycle.Error is Exception error)throw error;if(timer.Elapsed.TotalSeconds>60)throw new TimeoutException("Wide streamed fixture did not settle.");System.Threading.Thread.Sleep(1);}while(!ready());
        }
    }
}
