using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Gameplay;
using MDSM.Rendering;
using MDSM.Worlds;

namespace MDSM.Testing;

// Intentionally uses APIs shared with the pre-overhaul checkout for matched profiling.
internal static class RegisteredBenchmarkChecks
{
    internal static int Run()
    {
        try{using var game=new Probe();game.Run();return game.Passed?0:1;}catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    private sealed class Probe : Microsoft.Xna.Framework.Game
    {
        private readonly string _root=Path.Combine(AppContext.BaseDirectory,".registry-benchmark-"+Guid.NewGuid().ToString("N"));
        private World _world;private TextureAtlas _atlas;private WorldRenderer _renderer;private Camera _camera;
        private readonly List<double> _frames=new();private int _warm;private long _last;
        internal bool Passed {get;private set;}
        internal Probe(){_=new GraphicsDeviceManager(this){PreferredBackBufferWidth=960,PreferredBackBufferHeight=540,SynchronizeWithVerticalRetrace=false};Content.RootDirectory=Path.Combine(AppContext.BaseDirectory,"Content");IsFixedTimeStep=false;}
        protected override void LoadContent()
        {
            _world=World.OpenStreamed(173,_root,loaded:3,render:1,simulation:1);var timer=Stopwatch.StartNew();
            while(_world.ChunkLifecycle.Count<49)
            {
                _world.UpdateStreaming(new(0,0));if(_world.ChunkLifecycle.Error is Exception error)throw error;if(timer.Elapsed.TotalSeconds>120)throw new TimeoutException("Benchmark chunks did not load.");Thread.Sleep(1);
            }
            _atlas=new TextureAtlas(Content);_renderer=new WorldRenderer(GraphicsDevice,_atlas,_world);_camera=new Camera{Position=new(8,80,8)};_camera.RestoreOrientation(.4f,-.35f);
            while(!_renderer.PrepareInitialMeshes(_camera)){if(timer.Elapsed.TotalSeconds>120)throw new TimeoutException("Benchmark meshes did not finish.");Thread.Sleep(1);}
            Console.WriteLine($"MATCHED LOAD: ms={timer.Elapsed.TotalMilliseconds:F2}, chunks={_world.ChunkLifecycle.Count}, terrainVertices={_renderer.VertexCount}, gpuBytes={_renderer.BufferBytes}");
        }
        protected override void Update(GameTime time){}
        protected override void Draw(GameTime time)
        {
            long now=Stopwatch.GetTimestamp();if(_warm++>=60&&_last!=0)_frames.Add((now-_last)*1000.0/Stopwatch.Frequency);_last=now;
            GraphicsDevice.Clear(WorldRenderer.SkyColor);_renderer.Draw(_camera,null);_renderer.DrawWater(_camera);
            if(_frames.Count<240)return;
            var frames=_frames.OrderBy(v=>v).ToArray();
            Console.WriteLine($"MATCHED RENDER: medianMs={frames[120]:F3}, p95Ms={frames[228]:F3}, meanMs={frames.Average():F3}, drawnVertices={_renderer.DrawnVertices}, residentChunks={_renderer.ResidentChunks}, gpuBytes={_renderer.BufferBytes}, managedBytes={GC.GetTotalMemory(true)}");Passed=true;Exit();
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){_renderer?.Dispose();_atlas?.Dispose();_world?.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();}
            base.Dispose(disposing);
        }
    }
}
