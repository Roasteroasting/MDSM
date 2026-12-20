using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Inventories;
using MDSM.Rendering;
using MDSM.Worlds;

namespace MDSM.Testing;

internal static class RegisteredGraphicsChecks
{
    internal static int Run()
    {
        try{using var game=new Probe();game.Run();if(!game.Passed)throw new Exception("Registered graphics probe did not finish.");return 0;}
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    private sealed class Probe : Microsoft.Xna.Framework.Game
    {
        private TextureAtlas _atlas;private WorldRenderer _renderer;private FirstPersonRenderer _held;
        private World _world;private ItemId _blockItem,_sprite;private BlockType _block;private int _tile;
        internal bool Passed {get;private set;}
        internal Probe(){_=new GraphicsDeviceManager(this){PreferredBackBufferWidth=960,PreferredBackBufferHeight=540};Content.RootDirectory=Path.Combine(AppContext.BaseDirectory,"Content");IsFixedTimeStep=false;}
        protected override void LoadContent()
        {
            int page=TextureRegistries.Terrain.AddPage(new("regression:terrain_page"),"Items/items",TextureAtlas.ItemAtlasSize,TextureAtlas.ItemAtlasSize);
            _tile=TextureRegistries.Terrain.Register(new("regression:painted_block"),page,TextureAtlas.ItemTileSource(2));
            int items=TextureRegistries.Items.AddPage(new("regression:item_page"),"Blocks/terrain",256,256);
            int sprite=TextureRegistries.Items.Register(new("regression:painted_item"),items,new(48,0,16,16));
            for(int i=0;i<300;i++)
            {
                _block=RuntimeContent.RegisterBlock(new("regression:render_block_"+i),new("RENDER BLOCK",true,true,BlockShape.Cube,_tile));
                _blockItem=RuntimeContent.RegisterItem(new("regression:render_item_"+i),new("RENDER ITEM"),_block);
            }
            _sprite=RuntimeContent.RegisterItem(new("regression:render_sprite"),new("RENDER SPRITE",Sprite:sprite));
            _atlas=new TextureAtlas(Content);
            if(!ReferenceEquals(_atlas.TerrainPage(page),_atlas.ItemAtlas)||!ReferenceEquals(_atlas.ItemPage(items),_atlas.Texture))throw new Exception("Page aliases duplicated PNG uploads.");
            if(_blockItem.Value<=512||!_atlas.Icons.IsModel(_blockItem)||ReferenceEquals(_atlas.Icons.Texture,_atlas.Icons.ModelTexture(_blockItem)))throw new Exception("Icon pagination failed.");
            _world=PigChecks.Flat();_world.SetBlock(23,1,20,_block);_world.SetBlock(24,1,20,BlockType.CopperBlock);
            var mesh=new ChunkMeshBuilder();mesh.BuildBlock(_world,new(23,1,20));
            if(mesh.VertexCount==0||mesh.TexturePages[0]!=page)throw new Exception("World mesh lost its texture page.");
            for(int i=0;i<mesh.VertexCount;i++)if(mesh.Vertices[i].TextureCoordinate.X<0||mesh.Vertices[i].TextureCoordinate.X>1||mesh.Vertices[i].TextureCoordinate.Y<0||mesh.Vertices[i].TextureCoordinate.Y>1)throw new Exception("Page addressing reduced UV precision.");
            _renderer=new WorldRenderer(GraphicsDevice,_atlas,_world);_held=new FirstPersonRenderer(GraphicsDevice,_atlas);
        }
        protected override void Update(GameTime time){}
        protected override void Draw(GameTime time)
        {
            GraphicsDevice.Clear(WorldRenderer.SkyColor);var camera=new MDSM.Gameplay.Camera{Position=new(24,5,27)};camera.RestoreOrientation(0,-.4f);
            RenderingPerformanceChecks.Warm(_renderer,camera);
            var drops=new DroppedItems(_world,new[]{new DroppedItemState(_blockItem,1,new(22,2,20),0,0),new DroppedItemState(_sprite,1,new(25,2,20),0,0)});
            _renderer.Draw(camera,null,drops);
            var inventory=new Inventory();inventory.SetSlot(0,new(_blockItem,1));_held.Draw(GameState.Playing,inventory);
            inventory.SetSlot(0,new(_sprite,1));_held.Draw(GameState.Playing,inventory);
            using var batch=new SpriteBatch(GraphicsDevice);using var pixel=new Texture2D(GraphicsDevice,1,1);pixel.SetData(new[]{Color.White});
            batch.Begin(samplerState:SamplerState.PointClamp);MDSM.UI.ItemIcons.Draw(batch,_atlas,pixel,new(_blockItem,1),new Rectangle(40,40,64,64),false);MDSM.UI.ItemIcons.Draw(batch,_atlas,pixel,new(_sprite,1),new Rectangle(120,40,64,64),false);batch.End();
            var pixels=new Color[960*540];GraphicsDevice.GetBackBufferData(pixels);int visible=0;foreach(var color in pixels)if(color!=WorldRenderer.SkyColor)visible++;if(visible<500)throw new Exception("Registered content did not render.");
            Console.WriteLine("PASS: Wide block/item handles, multiple world/item/held/drop texture pages, exact UVs, icon pagination and shared PNG uploads.");Passed=true;Exit();
        }
        protected override void Dispose(bool disposing){if(disposing){_held?.Dispose();_renderer?.Dispose();_atlas?.Dispose();}base.Dispose(disposing);}
    }
}
