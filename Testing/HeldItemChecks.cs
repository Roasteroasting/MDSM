using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Core;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Rendering;
using MDSM.Worlds;
namespace MDSM.Testing;
internal static class HeldItemChecks
{
    internal static int Run(){try{using var game=new Preview();game.Run();return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}}
    private sealed class Preview:Game
    {
        internal Preview(){_ = new GraphicsDeviceManager(this){PreferredBackBufferWidth=1280,PreferredBackBufferHeight=720};Content.RootDirectory=Path.Combine(AppContext.BaseDirectory,"Content");IsFixedTimeStep=false;}
        protected override void Draw(GameTime time)
        {
            PresentationChecks.ViewModels();
            using var atlas=new TextureAtlas(Content);using var renderer=new FirstPersonRenderer(GraphicsDevice,atlas);var inventory=new Inventory();
            var sprites=new HeldSpriteMeshes(GraphicsDevice,atlas);
            // Verify empty arm + every obtainable item has positive-determinant Beta 1.7.3 transforms and valid cached meshes.
            var armSelection=ViewModelSelection.Select(GameState.Playing,inventory);
            var armPose=HeldItemPose.World(armSelection,Matrix.Identity,Matrix.Identity);
            if(armPose.Determinant()<=0)throw new Exception("Empty arm transform reversed handedness.");
            foreach(var item in Items.Obtainable)
            {
                inventory.SetSlot(0,new(item,1));var selection=ViewModelSelection.Select(GameState.Playing,inventory);
                var pose=HeldItemPose.World(selection,Matrix.Identity,Matrix.Identity);
                if(pose.Determinant()<=0)throw new Exception($"Held representation {Items.Name(item)} has negative determinant.");
                if(selection.Kind==ViewModelKind.Cube && Vector3.Distance(pose.Translation,HeldItemPose.ItemAnchor)>0.0001f)
                    throw new Exception($"Held block {Items.Name(item)} moved off Beta 1.7.3 anchor.");
                if(selection.Kind is ViewModelKind.Sprite or ViewModelKind.Plant)
                {
                    var mesh=sprites.Get(selection);
                    if(!ReferenceEquals(mesh.Vertices,sprites.Get(selection).Vertices)||mesh.Texture==null||mesh.Vertices.Length<=12||mesh.Vertices.Length%6!=0||mesh.Vertices.Length>6168
                        ||mesh.Vertices.Any(v=>!float.IsFinite(v.Position.LengthSquared())||v.TextureCoordinate.X<0||v.TextureCoordinate.X>1||v.TextureCoordinate.Y<0||v.TextureCoordinate.Y>1)
                        ||MathF.Abs((mesh.Vertices.Max(v=>v.Position.Z)-mesh.Vertices.Min(v=>v.Position.Z))-HeldSpriteMeshes.Thickness)>0.001f)
                        throw new Exception($"2D held sprite {Items.Name(item)} lost Beta 1.7.3 1/16 extrusion or valid UVs.");
                }
                GraphicsDevice.Clear(Color.CornflowerBlue);renderer.Draw(GameState.Playing,inventory);
                var effect=(AlphaTestEffect)typeof(FirstPersonRenderer).GetField("_effect",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(renderer);
                if(effect.World!=pose)throw new Exception($"Held item {Items.Name(item)} world matrix diverged from HeldItemPose.World.");
            }
            // Reference previews covering empty arm, full blocks, tools, bow draw, torches, saplings, and loose items.
            (string Name, ItemId? Item, float BowPower, float? SwingProgress)[] previews =
            {
                ("arm", null, 0f, null),
                ("dirt", Items.FromBlock(BlockType.Dirt), 0f, null),
                ("cobblestone", Items.FromBlock(BlockType.Cobblestone), 0f, null),
                ("wood-log", Items.FromBlock(BlockType.WoodLog), 0f, null),
                ("stone-sword", Items.Tool(ToolTier.Stone, ToolKind.Sword), 0f, null),
                ("stone-sword-swing", Items.Tool(ToolTier.Stone, ToolKind.Sword), 0f, 0.25f),
                ("iron-pickaxe", Items.Tool(ToolTier.Iron, ToolKind.Pickaxe), 0f, null),
                ("iron-axe", Items.Tool(ToolTier.Iron, ToolKind.Axe), 0f, null),
                ("bow-rest", Items.Bow, 0f, null),
                ("bow-drawn", Items.Bow, 1f, null),
                ("torch", Items.FromBlock(BlockType.Torch), 0f, null),
                ("sapling", Items.FromBlock(BlockType.Sapling), 0f, null),
                ("coal", Items.Coal, 0f, null),
                ("apple", Items.Apple, 0f, null),
            };
            string firstError = null;
            using (var previewTarget = new RenderTarget2D(GraphicsDevice, 1280, 720, false, SurfaceFormat.Color, DepthFormat.Depth24))
            foreach(var preview in previews)
            {
                inventory.SetSlot(0,preview.Item.HasValue?new(preview.Item.Value,1):default);
                GraphicsDevice.SetRenderTarget(previewTarget);
                GraphicsDevice.Clear(Color.CornflowerBlue);
                renderer.Draw(GameState.Playing,inventory,bowPower:preview.BowPower,animationTime:0.5f,swingProgress:preview.SwingProgress);
                GraphicsDevice.SetRenderTarget(null);
                var pixels=new Color[1280*720];previewTarget.GetData(pixels);
                int count=0,minX=1280,minY=720,maxX=0,maxY=0;
                for(int y=0;y<720;y++)for(int x=0;x<1280;x++)
                    if(pixels[y*1280+x]!=Color.CornflowerBlue){count++;minX=Math.Min(minX,x);minY=Math.Min(minY,y);maxX=Math.Max(maxX,x);maxY=Math.Max(maxY,y);}
                Console.WriteLine($"{preview.Name}: pixels {count}; bounds ({minX},{minY})-({maxX},{maxY})");
                using var file=File.Create(Path.Combine(AppContext.BaseDirectory,$"held-beta-{preview.Name}.png"));
                previewTarget.SaveAsPng(file,1280,720);
                GraphicsDevice.Textures[0]=null;GraphicsDevice.Textures[0]=atlas.Texture;
                if(count<200)firstError??=$"Held model {preview.Name} missing or too small ({count} px).";
                if(preview.SwingProgress==null && (minX<640 || pixels[360*1280+640]!=Color.CornflowerBlue))
                    firstError??=$"Resting held model {preview.Name} obstructed central crosshair view (minX={minX}).";
            }
            if(firstError!=null)throw new Exception(firstError);
            // Verify responsive projection across aspect ratios, bob/swing/equip/look-sway composition, and device state restoration.
            foreach(var size in new[]{new Point(320,240),new(854,480),new(1280,720),new(2560,1080),new(3440,1440)})
            foreach(var resizedItem in new ItemId?[]{null,Items.FromBlock(BlockType.Dirt),Items.Tool(ToolTier.Stone,ToolKind.Sword),Items.Coal})
            using(var target=new RenderTarget2D(GraphicsDevice,size.X,size.Y,false,SurfaceFormat.Color,DepthFormat.Depth24))
            {
                GraphicsDevice.SetRenderTarget(target);GraphicsDevice.Clear(Color.CornflowerBlue);
                inventory.SetSlot(0,resizedItem.HasValue?new(resizedItem.Value,1):default);
                Matrix bob=Matrix.CreateRotationZ(.015f)*Matrix.CreateTranslation(.025f,-.04f,0),equip=Matrix.CreateTranslation(0,-.05f,0),sway=Matrix.CreateRotationY(.02f)*Matrix.CreateRotationX(-.01f);
                var viewport=GraphicsDevice.Viewport;var sampler=GraphicsDevice.SamplerStates[0];var blend=GraphicsDevice.BlendState;var depth=GraphicsDevice.DepthStencilState;var raster=GraphicsDevice.RasterizerState;
                renderer.Draw(GameState.Playing,inventory,walkingBob:bob,equip:equip,swingProgress:0.2f,lookSway:sway);
                var effect=(AlphaTestEffect)typeof(FirstPersonRenderer).GetField("_effect",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(renderer);
                var selected=ViewModelSelection.Select(GameState.Playing,inventory);
                var expected=HeldItemPose.World(selected,Matrix.Identity,equip,0.2f,sway);
                if(effect.View!=bob||effect.World!=expected||!GraphicsDevice.Viewport.Equals(viewport)||GraphicsDevice.SamplerStates[0]!=sampler||GraphicsDevice.BlendState!=blend||GraphicsDevice.DepthStencilState!=depth||GraphicsDevice.RasterizerState!=raster)
                    throw new Exception("Walking bob, Beta swing/equip/sway composition, or device state restoration failed.");
                // Verify resting render does not cover crosshair and remains visible at every aspect ratio.
                GraphicsDevice.Clear(Color.CornflowerBlue);
                renderer.Draw(GameState.Playing,inventory);
                GraphicsDevice.SetRenderTarget(null);var pixels=new Color[size.X*size.Y];target.GetData(pixels);
                if(pixels[size.Y/2*size.X+size.X/2]!=Color.CornflowerBlue||pixels.Count(c=>c!=Color.CornflowerBlue)<100)
                    throw new Exception($"Resized held model disappeared or covered crosshair at {size.X}x{size.Y}.");
            }
            Console.WriteLine("PASS: Full Beta 1.7.3 held registry, cached 1/16 sprite/plant extrusion, 14 reference previews, equip/sway/swing composition, and device state.");
            Exit();
        }
    }
}
