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
            string id=Path.GetFileName(directory);if(!File.Exists(Path.Combine(directory,WorldSaveManager.FileName)))continue;
            var save=manager.Load(id);var world=save.World;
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
                    var chunk=world.GetChunk(focus.X,focus.Z);byte[] before=chunk.Blocks.ToArray();
                    if(!chunk.Storage.ToLegacy().AsSpan().SequenceEqual(before))throw new Exception("Copied chunk palette changed cells.");
                }
                manager.Save(id,save);
            }
            finally {if(world.IsInfinite)world.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();}
            var reloaded=manager.Load(id);
            try
            {
                if(reloaded.Name!=save.Name||reloaded.World.Seed!=world.Seed||Enumerable.Range(0,36).Any(i=>save.Inventory[i]!=reloaded.Inventory[i]))throw new Exception("Copied save roundtrip changed player content.");
            }
            finally {if(reloaded.World.IsInfinite)reloaded.World.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();}
            count++;
        }
        if(count==0)throw new Exception("No copied saves were tested.");
        Console.WriteLine($"PASS: {count} copied installed saves loaded, streamed, saved and reloaded with player inventory intact.");
    }
}
