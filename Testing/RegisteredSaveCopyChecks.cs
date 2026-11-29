using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using MDSM.Persistence;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class RegisteredSaveCopyChecks
{
    // Explicitly operates on a separately copied save root supplied by the caller.
    internal static void Run(string root)
    {
        var manager=new WorldSaveManager(root);int count=0;
        foreach(string directory in Directory.GetDirectories(root))
        {
            string id=Path.GetFileName(directory);if(!Guid.TryParseExact(id,"N",out _))continue;if(!File.Exists(Path.Combine(directory,WorldSaveManager.FileName)))continue;
            var save=manager.Load(id);var world=save.World;
            MDSM.ContentModel.RegisteredBlockState[] before=null;ChunkAddress sampled=default;
            try
            {
                if(world.IsInfinite)
                {
                    var focus=(save.ExactPosition??world.AbsolutePosition(save.PlayerPosition)).Chunk;
                    var timer=Stopwatch.StartNew();
                    while(!world.IsLoaded(new Point3(focus.BlockX,64,focus.BlockZ)))
                    {
                        world.UpdateStreaming(focus);if(world.ChunkLifecycle.Error is Exception e)throw e;
                        if(timer.Elapsed.TotalSeconds>60)throw new TimeoutException("Save copy did not stream.");Thread.Sleep(1);
                    }
                    sampled=focus;var chunk=world.GetChunk(focus.X,focus.Z);before=Enumerable.Range(0,Chunk.BlockCount).Select(i=>MDSM.ContentModel.BlockStates.Get(chunk.Storage[i]).State).ToArray();
                    int meshSamples=0;foreach(var resident in world.Chunks){_=world.MeshSnapshot(resident,includeLighting:false);if(++meshSamples==16)break;}
                }
                manager.Save(id,save);
            }
            finally {if(world.IsInfinite)world.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();}
            var reloaded=manager.Load(id);
            try
            {
                if(before!=null)
                {
                    var timer=Stopwatch.StartNew();while(!reloaded.World.IsLoaded(new(sampled.BlockX,64,sampled.BlockZ))){reloaded.World.UpdateStreaming(sampled);if(reloaded.World.ChunkLifecycle.Error is Exception e)throw e;if(timer.Elapsed.TotalSeconds>60)throw new TimeoutException();Thread.Sleep(1);}
                    var chunk=reloaded.World.GetChunk(sampled.X,sampled.Z);for(int i=0;i<before.Length;i++)if(!before[i].Equals(MDSM.ContentModel.BlockStates.Get(chunk.Storage[i]).State))throw new Exception("Copied chunk lost a registered state.");
                }
                if(reloaded.Name!=save.Name||reloaded.World.Seed!=world.Seed||Enumerable.Range(0,36).Any(i=>save.Inventory[i]!=reloaded.Inventory[i]))throw new Exception("Copied save roundtrip changed player content.");
            }
            finally {if(reloaded.World.IsInfinite)reloaded.World.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();}
            count++;
        }
        if(count==0)throw new Exception("No copied saves were tested.");
        Console.WriteLine($"PASS: {count} copied installed saves loaded, streamed, saved and reloaded with player inventory intact.");
    }
}
