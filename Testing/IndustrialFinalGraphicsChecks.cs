using System;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.UI;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;
namespace MDSM.Testing;
internal static partial class IndustrialFinalChecks
{
    internal static int RunGraphics(){try{using var game=new IndustrialPreview();game.Run();return game.Passed?0:1;}catch(Exception e){Console.Error.WriteLine(e);return 1;}}
    private sealed class IndustrialPreview:Game
    {
        internal bool Passed;
        internal IndustrialPreview(){_ = new GraphicsDeviceManager(this){PreferredBackBufferWidth=960,PreferredBackBufferHeight=540};Content.RootDirectory=Path.Combine(AppContext.BaseDirectory,"Content");IsFixedTimeStep=false;}
        protected override void Draw(GameTime time){var atlas=new TextureAtlas(Content);Graphics(GraphicsDevice,atlas);Passed=true;Exit();}
    }
    internal static void Graphics(GraphicsDevice device,TextureAtlas atlas)
    {
        var w=PigChecks.Flat();var p=new Point3(31,1,40);Tower(w,p);Wheel(w,new(20,5,57));w.Time.Restore(900);Tick(w);
        var battery=new Point3(28,1,42);Put(w,battery,IndustrialContent.Battery);w.Containers.Get(battery).Restore(w.Containers.Get(battery).Capture() with{EnergyWh=1234.5});
        // A roofed chamber exercises exclusion while the exterior is lit.
        for(int z=45;z<=49;z++)for(int x=36;x<=40;x++)Put(w,new(x,5,z),BlockType.Stone);
        var camera=new Camera{Position=new(30,8,72)};camera.RestoreOrientation(0,-.15f);
        using var target=new RenderTarget2D(device,960,540,false,SurfaceFormat.Color,DepthFormat.Depth24);
        foreach(bool smooth in new[]{false,true}){
            using var renderer=new WorldRenderer(device,atlas,w){SmoothLighting=smooth};Color[] on=null;
            for(int state=0;state<3;state++){
                var output=p+new Point3(-1,0,0);
                if(state==1)Put(w,output,BlockType.CopperWire);
                if(state==2){Put(w,output,BlockType.OutputPanel);w.Structures[output]=new(output,1,false,new(0,-1,0));}
                Tick(w);w.Lighting.FlushTowers();RenderingPerformanceChecks.Warm(renderer,camera);C(state==1?w.Industry.At(p).Watts==0:Math.Abs(w.Industry.At(p).Watts-3000)<.001,"GPU tower allocation");
                for(int frame=0;frame<2000;frame++){
                    device.SetRenderTarget(target);device.Clear(w.Time.Sky);renderer.Draw(camera,null);device.SetRenderTarget(null);if(frame>=2&&renderer.TowerLightReady)break;Thread.Sleep(1);
                }
                C(renderer.TowerLightReady,"Tower block-light fields did not finish within bounded fixture warm-up");
                var pixels=new Color[960*540];target.GetData(pixels);
                if(state==0)on=pixels;else if(state==1){int changed=pixels.Where((c,i)=>c!=on[i]).Count();C(changed>10000,"Tower failed to illuminate wide visible terrain: "+changed);
                    long Brown(Color[] image)=>image.Select((c,i)=>i%960>185&&i%960<310&&i/960>230&&i/960<320&&c.R>c.G*1.25&&c.G>c.B*1.1?(long)c.R:0).Sum();
                    C(Brown(on)>Brown(pixels)+5000,"Tower illumination did not reach the animated wooden wheel");}
                else C(pixels.Where((c,i)=>i%960>480&&c!=on[i]).Count()<1000,"Restored tower did not recover cached illumination");
                string name=$"industrial-tower-{smooth}-{state}.png";using(var file=File.Create(Path.Combine(AppContext.BaseDirectory,name)))target.SaveAsPng(file,960,540);
                device.Textures[0]=null;device.Textures[0]=atlas.Texture;
            }
        }
        // Capture real inventory interfaces and all new icon models/sprite.
        var session=new GameSession("industrial-preview",new(w,"Industrial",new(30,1,44),0,0));using var screen=new InventoryScreen(device,atlas);
        foreach(var cell in new[]{battery,p,new Point3(20,5,57)}){
            session.CloseInterface();C(session.TryOpenContainer(new(cell,cell,1)),"Industrial right-click interface");screen.Open();device.SetRenderTarget(target);device.Clear(Color.CornflowerBlue);screen.Draw(session,default,device.Viewport);device.SetRenderTarget(null);using var file=File.Create(Path.Combine(AppContext.BaseDirectory,$"industrial-ui-{w.GetBlock(cell.X,cell.Y,cell.Z)}.png"));target.SaveAsPng(file,960,540);
        }
        WheelWaterGraphics(device,atlas);
        BatteryBankChecks.Graphics(device,atlas);
        StreamingGraphics(device,atlas);
        Console.WriteLine("PASS: Industrial GPU models, moving wheel, powered/off/restored wide-area block lighting in flat/smooth modes and battery/multiblock interfaces.");
    }
    private static void WheelWaterGraphics(GraphicsDevice device,TextureAtlas atlas)
    {
        var w=PigChecks.Flat();var axle=new Point3(15,5,15);
        // River bed beneath the three lower rim cells exposes the two missing
        // top faces from the user's screenshot; a bare floating channel hid it.
        for(int z=11;z<=19;z++)for(int x=10;x<=20;x++){Put(w,new(x,3,z),BlockType.Gravel);Put(w,new(x,4,z),BlockType.WaterSource);}
        Wheel(w,axle);Tick(w);w.Time.Restore(300);
        using var renderer=new WorldRenderer(device,atlas,w);
        using var target=new RenderTarget2D(device,800,600,false,SurfaceFormat.Color,DepthFormat.Depth24);
        foreach(var eye in new[]{new Vector3(19,10,22),new Vector3(19,6.5f,22),new Vector3(19,4.45f,22)}){
            var camera=new Camera{Position=eye,FieldOfView=55};var delta=new Vector3(15.5f,5.2f,15.5f)-eye;
            camera.RestoreOrientation(MathF.Atan2(delta.X,-delta.Z),MathF.Atan2(delta.Y,MathF.Sqrt(delta.X*delta.X+delta.Z*delta.Z)));
            RenderingPerformanceChecks.Warm(renderer,camera);
            for(int frame=0;frame<2;frame++){
                w.Industry.At(axle).Rotation=frame*.5;
                device.SetRenderTarget(target);device.Clear(w.Time.Sky);renderer.Draw(camera,null);renderer.DrawWater(camera);device.SetRenderTarget(null);
                var pixels=new Color[800*600];target.GetData(pixels);
                C(pixels.Count(c=>c.B>c.R*1.2&&c.B>c.G)>200,"Wheel water pass did not draw the channel");
                using(var file=File.Create(Path.Combine(AppContext.BaseDirectory,$"industrial-wheel-water-{eye.Y}-{frame}.png")))target.SaveAsPng(file,800,600);
                device.Textures[0]=null;device.Textures[0]=atlas.Texture;
            }
        }
        Console.WriteLine("PASS: Cropped animated wheel and continuous water surfaces rendered from above and below the channel surface.");
    }
    private static void StreamingGraphics(GraphicsDevice device,TextureAtlas atlas)
    {
        string root=Path.Combine(AppContext.BaseDirectory,".industrial5-gpu-"+Guid.NewGuid().ToString("N"));World w=null;
        try{
            w=World.OpenStreamed(173,root,loaded:3,render:1,simulation:1);var watch=System.Diagnostics.Stopwatch.StartNew();
            while(!Enumerable.Range(-2,3).All(x=>Enumerable.Range(-1,3).All(z=>w.IsLoaded(new Point3(x*16,0,z*16))))){w.UpdateStreaming(new(-1,0));if(w.ChunkLifecycle.Error is Exception e)throw e;if(watch.Elapsed.TotalSeconds>60)throw new TimeoutException();Thread.Sleep(1);}
            // A hand-built sky construction pad inside actual streamed chunks;
            // generation remains unchanged and no installed save is involved.
            for(long z=-16;z<32;z++)for(long x=-32;x<16;x++){
                for(int y=110;y<World.Height;y++)w.SetGeneratedBlock(x,y,z,BlockType.Air);
                w.SetGeneratedBlock(x,109,z,BlockType.Grass);
            }
            var p=new Point3(-16,110,0);Tower(w,p);w.Time.Restore(900);Tick(w);Near(w.Industry.At(p).Watts,3000,"Streamed GPU tower power");
            var absolute=new Point3(-6,118,14);var camera=new Camera{Position=w.LocalPosition(absolute)};camera.RestoreOrientation(-.6f,-.15f);
            using var renderer=new WorldRenderer(device,atlas,w);using var target=new RenderTarget2D(device,640,480,false,SurfaceFormat.Color,DepthFormat.Depth24);Color[] on=null;
            foreach(bool active in new[]{true,false,true}){
                if(!active)Put(w,p+new Point3(-1,0,0),BlockType.CopperWire);
                else if(on!=null){var output=p+new Point3(-1,0,0);Put(w,output,BlockType.OutputPanel);w.Structures[output]=new(output,1,false,new(0,-1,0));w.SetOrigin(-32,-16);camera.Position=w.LocalPosition(absolute);}
                Tick(w);w.Lighting.FlushTowers();
                bool ready=false;
                for(int frame=0;frame<3000;frame++){
                    device.SetRenderTarget(target);device.Clear(w.Time.Sky);bool meshes=renderer.PrepareInitialMeshes(camera);renderer.Draw(camera,null);device.SetRenderTarget(null);
                    if(meshes&&renderer.TowerLightReady&&frame>2){ready=true;break;}Thread.Sleep(1);
                }
                C(ready,"Asynchronous Infinite tower light fields/meshes did not become ready");var pixels=new Color[640*480];target.GetData(pixels);
                if(active&&on!=null){using var debug=File.Create(Path.Combine(AppContext.BaseDirectory,"industrial-infinite-restored.png"));target.SaveAsPng(debug,640,480);}
                if(on==null)on=pixels;else if(!active)C(pixels.Where((c,i)=>c!=on[i]).Count()>50,"Streamed GPU tower did not visibly shut down");
                else {
                    // Rebased camera matrices can move a few nearest-sampled
                    // texture edges by one pixel. Bound both changed area and
                    // mean RGB difference, rather than requiring bit identity.
                    C(pixels.Where((c,i)=>c!=on[i]).Count()<pixels.Length*.005,"Origin rebasing changed restored streamed tower coverage");
                    long error=pixels.Select((c,i)=>(long)Math.Abs(c.R-on[i].R)+Math.Abs(c.G-on[i].G)+Math.Abs(c.B-on[i].B)).Sum();
                    C(error<(long)pixels.Length*3*255*.002,"Origin rebasing changed restored streamed tower brightness");
                }
                using var file=File.Create(Path.Combine(AppContext.BaseDirectory,"industrial-infinite-"+(active?"on":"off")+".png"));target.SaveAsPng(file,640,480);device.Textures[0]=null;device.Textures[0]=atlas.Texture;
            }
        }finally{w?.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();if(Directory.Exists(root))Directory.Delete(root,true);}
        Console.WriteLine("PASS: Infinite worker meshes/block-light pages, negative tower seam, live power interruption and floating-origin restoration.");
    }

}
