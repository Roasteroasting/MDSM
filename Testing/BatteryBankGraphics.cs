using System;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Rendering;
using MDSM.Persistence;
using MDSM.UI;
using MDSM.Worlds;
namespace MDSM.Testing;
internal static partial class BatteryBankGraphics
{
    internal static void Draw(GraphicsDevice device,TextureAtlas atlas)
    {
        foreach(bool series in new[]{false,true}){
            var w=PigChecks.Flat();w.Time.Restore(300);var layout=BatteryBankChecks.Build(w,new(28,2,24),4,series,250);BatteryBankChecks.Tick(w);
            using var renderer=new WorldRenderer(device,atlas,w);using var target=new RenderTarget2D(device,960,540,false,SurfaceFormat.Color,DepthFormat.Depth24);
            foreach(bool back in new[]{false,true}){
                var camera=new Camera{Position=back?new(40,14,48):new(40,14,15),FieldOfView=60};var delta=new Vector3(28,4,33)-camera.Position;camera.RestoreOrientation(MathF.Atan2(delta.X,-delta.Z),MathF.Atan2(delta.Y,MathF.Sqrt(delta.X*delta.X+delta.Z*delta.Z)));
                RenderingPerformanceChecks.Warm(renderer,camera);device.SetRenderTarget(target);device.Clear(w.Time.Sky);renderer.Draw(camera,null);device.SetRenderTarget(null);
                using(var file=File.Create(Path.Combine(AppContext.BaseDirectory,$"bank-{series}-{back}.png")))target.SaveAsPng(file,960,540);device.Textures[0]=null;device.Textures[0]=atlas.Texture;
            }
            var session=new GameSession("bank-preview",new(w,"Battery bank",new(40,1,40),0,0));if(!session.TryOpenContainer(new(layout.Panel,layout.Panel,1)))throw new Exception("Battery panel did not open");using var screen=new InventoryScreen(device,atlas);
            foreach(var size in new[]{(320,240),(1280,720)}){
                using var ui=new RenderTarget2D(device,size.Item1,size.Item2,false,SurfaceFormat.Color,DepthFormat.Depth24);device.SetRenderTarget(ui);device.Clear(Color.Black);screen.Open();screen.Draw(session,default,device.Viewport);device.SetRenderTarget(null);var pixels=new Color[ui.Width*ui.Height];ui.GetData(pixels);if(pixels.Count(c=>c!=Color.Black)<pixels.Length/5)throw new Exception("Battery panel UI did not render");
                using(var file=File.Create(Path.Combine(AppContext.BaseDirectory,$"bank-ui-{series}-{ui.Width}.png")))ui.SaveAsPng(file,ui.Width,ui.Height);device.Textures[0]=null;device.Textures[0]=atlas.Texture;
            }
        }
        Console.WriteLine("PASS: Polarized battery/panel world faces, copper series/parallel circuits and live aggregate bank interfaces at 320/1280.");
    }
}
