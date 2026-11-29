using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using MDSM.ContentModel;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class StreamingRegressionChecks
{
    internal static void Run()
    {
        string root=Path.Combine(AppContext.BaseDirectory,".snapshot-regression-"+Guid.NewGuid().ToString("N"));
        var world=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);
        try
        {
            var positions=new[]{new Point3(-17,120,0),new(-16,120,0),new(31,120,0),new(32,120,0),new(0,120,-17),new(0,120,-16),new(0,120,31),new(0,120,32)};
            var timer=Stopwatch.StartNew();bool ready;
            do{world.UpdateStreaming(new(0,0));ready=true;foreach(var p in positions)ready&=world.IsLoaded(p);if(world.ChunkLifecycle.Error is Exception error)throw error;if(timer.Elapsed.TotalSeconds>60)throw new TimeoutException();Thread.Sleep(1);}while(!ready);
            var state=new RegisteredBlockState(new("mdsm:wood_log"),new[]{new System.Collections.Generic.KeyValuePair<string,string>("axis","x")});
            foreach(var p in positions)if(!world.SetBlockState(p,state))throw new Exception("Snapshot fixture placement failed.");
            for(int repeat=0;repeat<5;repeat++)
            {
                var snapshot=world.MeshSnapshot(world.GetChunk(0L,0L),includeLighting:false);
                foreach(var p in positions)
                {
                    bool inside=p.X>=-16&&p.X<32&&p.Z>=-16&&p.Z<32;
                    if(inside&&(!snapshot.IsLoaded(p)||!snapshot.BlockState(p).Equals(state)))throw new Exception("Snapshot lost an in-halo state.");
                    if(!inside&&snapshot.IsLoaded(p))throw new Exception("Snapshot imported a nonresident structure.");
                }
                if(snapshot.GetChunk(0L,0L).Storage.Revision!=0)throw new Exception("Mesh snapshot rewrote cloned static states.");
                var mesh=new MDSM.Rendering.ChunkMeshBuilder();mesh.Build(snapshot,snapshot.GetChunk(0L,0L));
            }
            Console.WriteLine("PASS: Snapshot halo edges -17/-16/31/32, repeated immutable state copies and mesh construction.");
        }
        finally{world.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();}
    }
    internal static void Benchmark()
    {
        var source=new BetaDensityGenerator(173).GenerateComplete(new(0,0));byte[] bytes=source.Encode();
        var watch=Stopwatch.StartNew();long allocated=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<100;i++)_=source.Encode();double write=watch.Elapsed.TotalMilliseconds;long encodeAlloc=GC.GetAllocatedBytesForCurrentThread()-allocated;
        watch.Restart();allocated=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<100;i++)_=ChunkSnapshot.Decode(source.Address,bytes);double read=watch.Elapsed.TotalMilliseconds;long decodeAlloc=GC.GetAllocatedBytesForCurrentThread()-allocated;
        Console.WriteLine($"CODEC 100 chunks: encodeMs={write:F2} decodeMs={read:F2} encodeAllocated={encodeAlloc} decodeAllocated={decodeAlloc} bytes={bytes.Length}");
        string root=Path.Combine(AppContext.BaseDirectory,".stream-timing-"+Guid.NewGuid().ToString("N"));
        var world=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);Pump(new(0,0));world.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();
        world=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);watch.Restart();double maximum=Pump(new(0,0));double load=watch.Elapsed.TotalMilliseconds;
        watch.Restart();world.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();
        Console.WriteLine($"SAVED WORLD 49 chunks: loadMs={load:F2} maxOwnerUpdateMs={maximum:F2} closeSaveMs={watch.Elapsed.TotalMilliseconds:F2}");
        double Pump(ChunkAddress focus)
        {
            double maximum=0;var timeout=Stopwatch.StartNew();
            while(world.ChunkLifecycle.Count<49)
            {
                long start=Stopwatch.GetTimestamp();world.UpdateStreaming(focus);maximum=Math.Max(maximum,Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                if(world.ChunkLifecycle.Error is Exception error)throw error;if(timeout.Elapsed.TotalSeconds>60)throw new TimeoutException();Thread.Sleep(1);
            }
            return maximum;
        }
    }
}
