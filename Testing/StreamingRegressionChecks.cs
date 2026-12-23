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

    internal static void HitchBenchmark()
    {
        var climate = new Climate(173) { VariedGeneration = true, NoiseBiomes = true };
        ChunkAddress FindInterior(Biome target)
        {
            for (int r = 0; r <= 240; r += 4)
            for (int cz = -r; cz <= r; cz += 4)
            for (int cx = -r; cx <= r; cx += 4)
            {
                if (Math.Max(Math.Abs(cx), Math.Abs(cz)) != r) continue;
                bool ok = true;
                for (int dz = -6; dz <= 6 && ok; dz += 3)
                for (int dx = -6; dx <= 6 && ok; dx += 3)
                    ok = climate.At((cx + dx) * 16L + 8, (cz + dz) * 16L + 8) == target;
                if (ok) return new ChunkAddress(cx, cz);
            }
            throw new InvalidOperationException($"Could not locate broad interior for {target}.");
        }

        foreach (var (biome, seasons) in new[]
        {
            (Biome.SnowyForest, SeasonsMode.Off),
            (Biome.SnowyForest, SeasonsMode.On),
            (Biome.WildflowerMeadows, SeasonsMode.Off),
        })
        {
            ChunkAddress startChunk = FindInterior(biome);
            string tempDir = Path.Combine(AppContext.BaseDirectory, ".hitch-bench-" + biome + "-" + seasons + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            var world = World.OpenStreamed(173, tempDir, loaded: 12, render: 10, simulation: 6, seasons: seasons);
            try
            {
                var mobs = new MDSM.Entities.PassiveMobPopulation(world);
                var hostiles = new MDSM.Entities.HostilePopulation(world);
                var drops = new MDSM.Entities.DroppedItems(world);
                var projectiles = new MDSM.Entities.Projectiles(world);
                var boats = new MDSM.Entities.BoatCollection(world);
                var tnt = new MDSM.Entities.TntCollection(world);
                world.LiveMobs = mobs;
                world.LiveHostiles = hostiles;
                world.LiveDrops = drops;
                world.LiveProjectiles = projectiles;
                world.LiveBoats = boats;
                world.LiveTnt = tnt;

                world.SetOrigin(startChunk.BlockX, startChunk.BlockZ);
                var warmWatch = Stopwatch.StartNew();
                while (world.ChunkLifecycle.Count < 420)
                {
                    world.ChunkLifecycle.Update(startChunk);
                    world.RefreshSimulationWindow();
                    if (world.ChunkLifecycle.Error is Exception err) throw err;
                    if (warmWatch.Elapsed.TotalSeconds > 120) break;
                    Thread.Sleep(1);
                }

                Console.WriteLine($"=== HitchBench {biome} seasons={seasons} start={startChunk} loaded={world.ChunkLifecycle.Count} naturalLeaves={world.Vegetation.NaturalCount} ===");
                const int Frames = 120;
                var totalMs = new double[Frames];
                var totalAlloc = new long[Frames];
                var sub = new (double LifeMs, long LifeAlloc, double WinMs, long WinAlloc, double SimMs, long SimAlloc, double SnapMs, long SnapAlloc, ChunkAddress Center, bool Border)[Frames];
                ChunkAddress current = startChunk;
                int meshCursor = 0;

                for (int f = 0; f < Frames; f++)
                {
                    int step = f / 15;
                    var next = new ChunkAddress(startChunk.X + step, startChunk.Z);
                    bool border = next != current;
                    current = next;
                    var playerPos = new Microsoft.Xna.Framework.Vector3(
                        current.BlockX - world.OriginX + 8f,
                        84f,
                        current.BlockZ - world.OriginZ + 8f);
                    const float dt = 1f / 120f;

                    long t0 = Stopwatch.GetTimestamp();
                    long a0 = GC.GetAllocatedBytesForCurrentThread();
                    world.ChunkLifecycle.Update(current);
                    long t1 = Stopwatch.GetTimestamp();
                    long a1 = GC.GetAllocatedBytesForCurrentThread();

                    world.RefreshSimulationWindow();
                    long t2 = Stopwatch.GetTimestamp();
                    long a2 = GC.GetAllocatedBytesForCurrentThread();

                    long s0 = Stopwatch.GetTimestamp(); long sa0 = GC.GetAllocatedBytesForCurrentThread();
                    world.Fluids.Update(dt, 64);
                    long s1 = Stopwatch.GetTimestamp(); long sa1 = GC.GetAllocatedBytesForCurrentThread();
                    world.LavaFlow.Update(dt, 32);
                    long s2 = Stopwatch.GetTimestamp(); long sa2 = GC.GetAllocatedBytesForCurrentThread();
                    world.Farming.Update(dt);
                    long s3 = Stopwatch.GetTimestamp(); long sa3 = GC.GetAllocatedBytesForCurrentThread();
                    world.Gravity.Update(dt);
                    long s4 = Stopwatch.GetTimestamp(); long sa4 = GC.GetAllocatedBytesForCurrentThread();
                    world.Containers.Update(dt);
                    long s5 = Stopwatch.GetTimestamp(); long sa5 = GC.GetAllocatedBytesForCurrentThread();
                    world.Electricity.Update(dt);
                    long s6 = Stopwatch.GetTimestamp(); long sa6 = GC.GetAllocatedBytesForCurrentThread();
                    world.Vegetation.Update(dt, drops);
                    long s7 = Stopwatch.GetTimestamp(); long sa7 = GC.GetAllocatedBytesForCurrentThread();
                    world.Grass.Update(dt, playerPos);
                    long s8 = Stopwatch.GetTimestamp(); long sa8 = GC.GetAllocatedBytesForCurrentThread();
                    world.Weather.TickFreezeMelt(dt, playerPos);
                    long t3 = Stopwatch.GetTimestamp();
                    long a3 = GC.GetAllocatedBytesForCurrentThread();
                    if (Stopwatch.GetElapsedTime(s0, t3).TotalMilliseconds >= 5.0)
                    {
                        Console.WriteLine($"    [SIM SPIKE f={f}] fluid={Stopwatch.GetElapsedTime(s0,s1).TotalMilliseconds:F2}ms/{sa1-sa0}B lava={Stopwatch.GetElapsedTime(s1,s2).TotalMilliseconds:F2}ms/{sa2-sa1}B farm={Stopwatch.GetElapsedTime(s2,s3).TotalMilliseconds:F2}ms/{sa3-sa2}B grav={Stopwatch.GetElapsedTime(s3,s4).TotalMilliseconds:F2}ms/{sa4-sa3}B cont={Stopwatch.GetElapsedTime(s4,s5).TotalMilliseconds:F2}ms/{sa5-sa4}B elec={Stopwatch.GetElapsedTime(s5,s6).TotalMilliseconds:F2}ms/{sa6-sa5}B veg={Stopwatch.GetElapsedTime(s6,s7).TotalMilliseconds:F2}ms/{sa7-sa6}B grass={Stopwatch.GetElapsedTime(s7,s8).TotalMilliseconds:F2}ms/{sa8-sa7}B weather={Stopwatch.GetElapsedTime(s8,t3).TotalMilliseconds:F2}ms/{a3-sa8}B");
                    }

                    long snapStart = Stopwatch.GetTimestamp();
                    long snapAlloc0 = GC.GetAllocatedBytesForCurrentThread();
                    if (world.TryGetChunkAt((current.X + (meshCursor % 5) - 2) * 16L, (current.Z + ((meshCursor / 5) % 5) - 2) * 16L, out var mChunk))
                    {
                        var snap = world.MeshSnapshot(mChunk, false);
                        world.Lighting.CopyReadyPage(mChunk.X, mChunk.Z, snap.Lighting);
                        snap.Lighting.ReleaseWorkerScratch();
                    }
                    meshCursor++;
                    long t4 = Stopwatch.GetTimestamp();
                    long a4 = GC.GetAllocatedBytesForCurrentThread();

                    double lifeMs = Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds;
                    double winMs = Stopwatch.GetElapsedTime(t1, t2).TotalMilliseconds;
                    double simMs = Stopwatch.GetElapsedTime(t2, t3).TotalMilliseconds;
                    double snapMs = Stopwatch.GetElapsedTime(snapStart, t4).TotalMilliseconds;
                    long lifeA = a1 - a0, winA = a2 - a1, simA = a3 - a2, snapA = a4 - snapAlloc0;

                    sub[f] = (lifeMs, lifeA, winMs, winA, simMs, simA, snapMs, snapA, current, border);
                    totalMs[f] = lifeMs + winMs + simMs + snapMs;
                    totalAlloc[f] = lifeA + winA + simA + snapA;
                    Thread.Sleep(2); // give background chunk workers a chance to publish like live gameplay
                }

                var sortedMs = (double[])totalMs.Clone();
                Array.Sort(sortedMs);
                var sortedAlloc = (long[])totalAlloc.Clone();
                Array.Sort(sortedAlloc);
                double meanMs = 0; foreach (double v in totalMs) meanMs += v; meanMs /= Frames;
                double meanAlloc = 0; foreach (long v in totalAlloc) meanAlloc += v; meanAlloc /= Frames;
                Console.WriteLine($"  Update ms:    mean={meanMs:F3}  p95={sortedMs[(int)(Frames * 0.95)]:F3}  p99={sortedMs[(int)(Frames * 0.99)]:F3}  max={sortedMs[^1]:F3}");
                Console.WriteLine($"  Alloc bytes:  mean={meanAlloc:F0}  p95={sortedAlloc[(int)(Frames * 0.95)]:N0}  p99={sortedAlloc[(int)(Frames * 0.99)]:N0}  max={sortedAlloc[^1]:N0}");
                Console.WriteLine($"  End naturalLeaves={world.Vegetation.NaturalCount}  loaded={world.ChunkLifecycle.Count}");

                int[] idx = new int[Frames];
                for (int i = 0; i < Frames; i++) idx[i] = i;
                Array.Sort(idx, (a, b) => totalAlloc[b].CompareTo(totalAlloc[a]));
                Console.WriteLine("  Top 3 frames by alloc:");
                for (int k = 0; k < 3; k++)
                {
                    int i = idx[k];
                    var s = sub[i];
                    Console.WriteLine($"    f={i,3} border={s.Border,-5} total={totalMs[i]:F2}ms/{totalAlloc[i]:N0}B  life={s.LifeMs:F2}ms/{s.LifeAlloc:N0}B  win={s.WinMs:F2}ms/{s.WinAlloc:N0}B  sim={s.SimMs:F2}ms/{s.SimAlloc:N0}B  snap={s.SnapMs:F2}ms/{s.SnapAlloc:N0}B");
                }
                Array.Sort(idx, (a, b) => totalMs[b].CompareTo(totalMs[a]));
                Console.WriteLine("  Top 3 frames by ms:");
                for (int k = 0; k < 3; k++)
                {
                    int i = idx[k];
                    var s = sub[i];
                    Console.WriteLine($"    f={i,3} border={s.Border,-5} total={totalMs[i]:F2}ms/{totalAlloc[i]:N0}B  life={s.LifeMs:F2}ms/{s.LifeAlloc:N0}B  win={s.WinMs:F2}ms/{s.WinAlloc:N0}B  sim={s.SimMs:F2}ms/{s.SimAlloc:N0}B  snap={s.SnapMs:F2}ms/{s.SnapAlloc:N0}B");
                }
            }
            finally
            {
                world.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
            }
        }
    }
}
