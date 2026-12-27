using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal sealed class DroppedItemRenderer : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly AlphaTestEffect _effect;
    private readonly BasicEffect _shadowEffect;
    private readonly Texture2D _shadow;
    private readonly BoundingFrustum _frustum = new(Matrix.Identity);
    private readonly ChunkMeshBuilder _builder = new();
    private readonly Dictionary<ItemId,(VertexPositionColorTexture[] Vertices,int[] Pages,float Lift)> _models=new();
    private readonly TextureAtlas _atlas;
    private VertexPositionColorTexture[] _blocks=new VertexPositionColorTexture[256],_sprites=new VertexPositionColorTexture[256],_shadows=new VertexPositionColorTexture[256];
    private int[] _blockPages=new int[256],_spritePages=new int[256];
    private DynamicVertexBuffer _buffer;
    internal long BufferBytes => (long)(_buffer?.VertexCount ?? 0) * VertexPositionColorTexture.VertexDeclaration.VertexStride + 16*16*4;
    internal int BlockVertices {get;private set;}
    internal int SpriteVertices {get;private set;}
    internal int ShadowVertices {get;private set;}

    public DroppedItemRenderer(GraphicsDevice device,TextureAtlas atlas)
    {
        _device=device;_atlas=atlas;
        _effect=new AlphaTestEffect(device){World=Matrix.Identity,Texture=atlas.Texture,VertexColorEnabled=true,AlphaFunction=CompareFunction.GreaterEqual,ReferenceAlpha=128};
        _shadow=new Texture2D(device,16,16);
        var pixels=new Color[256];
        for(int y=0;y<16;y++)for(int x=0;x<16;x++)
        {float r=new Vector2((x-7.5f)/7.5f,(y-7.5f)/7.5f).Length();pixels[y*16+x]=new Color(0,0,0,(int)(32*MathF.Pow(Math.Max(0,1-r),.6f)));}
        _shadow.SetData(pixels);
        _shadowEffect=new BasicEffect(device){World=Matrix.Identity,VertexColorEnabled=true,TextureEnabled=true,Texture=_shadow};
    }
    private (VertexPositionColorTexture[] Vertices,int[] Pages,float Lift) Model(ItemId block)
    {
        if(_models.TryGetValue(block,out var cached))return cached;
        _builder.AppendInventoryItem(block);
        var model=new VertexPositionColorTexture[_builder.VertexCount];
        Vector3 min=new(float.MaxValue),max=new(float.MinValue);
        for(int i=0;i<model.Length;i++){min=Vector3.Min(min,_builder.Vertices[i].Position);max=Vector3.Max(max,_builder.Vertices[i].Position);}
        Vector3 center=(min+max)*.5f;
        for(int i=0;i<model.Length;i++){model[i]=_builder.Vertices[i];model[i].Position=(model[i].Position-center)*.25f;}
        // Tall items (notably two-block doors) need their visual foot lifted too.
        var pages=new int[model.Length];Array.Copy(_builder.TexturePages,pages,pages.Length);
        var result=(model,pages,Math.Max(0,(max.Y-min.Y)*.125f-DroppedItem.Radius));
        _models.Add(block,result);return result;
    }
    private static void Reserve(ref VertexPositionColorTexture[] vertices,int count)
    {if(vertices.Length<count)Array.Resize(ref vertices,Math.Max(count,vertices.Length*2));}
    public void Draw(Camera camera,DroppedItems items,World world=null,float brightness=.5f,float interpolation=1,bool rainAtmosphere=true)
    {
        BlockVertices=SpriteVertices=ShadowVertices=0;
        if(items==null || items.Entities.Count==0)return;
        var atmo=world!=null?WorldAtmosphere.Evaluate(world.Time,rainAtmosphere):default;
        var blend=_device.BlendState;var depth=_device.DepthStencilState;var raster=_device.RasterizerState;var sampler=_device.SamplerStates[0];var texture=_device.Textures[0];
        try
        {
            _frustum.Matrix=camera.View*camera.Projection(_device.Viewport.AspectRatio);
            foreach(var item in items.Entities)
            {
                Vector3 center=item.VisualPosition(interpolation);
                if(!_frustum.Intersects(new BoundingSphere(center,.6f)))continue;
                float rotation=item.RenderPhase(interpolation)*.5f;
                Matrix turn=Matrix.CreateRotationY(rotation);
                float light=world==null?1:BlockLighting.Visibility(world.Lighting.ForRendering(item.Position),brightness);
                float rainMask=world==null?0:atmo.OutdoorRainMask(world,item.Position);
                if(!Items.IsSprite(item.Item) && Items.TryGetBlock(item.Item,out var block))
                {
                    var model=Model(item.Item);Reserve(ref _blocks,BlockVertices+model.Vertices.Length);center.Y+=model.Lift;
                    if(_blockPages.Length<_blocks.Length)Array.Resize(ref _blockPages,_blocks.Length);
                    for(int i=0;i<model.Vertices.Length;i++){var v=model.Vertices[i];_blockPages[BlockVertices]=model.Pages[i];_blocks[BlockVertices++]=new(Vector3.Transform(v.Position,turn)+center,world==null?new Color(v.Color.ToVector3()*light):atmo.ApplyEntityLight(v.Color,light,rainMask),v.TextureCoordinate);}
                }
                else if(Items.IsSprite(item.Item))
                {
                    Reserve(ref _sprites,SpriteVertices+ItemSpriteGeometry.VertexCount);
                    ItemSpriteGeometry.Fill(_sprites,SpriteVertices,center,Vector3.TransformNormal(Vector3.Right,turn),Vector3.Up,item.Item);
                    if(_spritePages.Length<_sprites.Length)Array.Resize(ref _spritePages,_sprites.Length);
                    Array.Fill(_spritePages,MDSM.ContentModel.TextureRegistries.Items.Region(Items.Get(item.Item).Sprite).Page,SpriteVertices,ItemSpriteGeometry.VertexCount);
                    Color spriteTint=world==null?new Color(new Vector3(light)):atmo.ApplyEntityLight(Color.White,light,rainMask);
                    for(int v=SpriteVertices;v<SpriteVertices+ItemSpriteGeometry.VertexCount;v++)_sprites[v].Color=spriteTint;
                    SpriteVertices+=ItemSpriteGeometry.VertexCount;
                }
                if(world!=null)AppendShadow(world,item.RenderPosition(interpolation));
            }
            _effect.View=camera.View;_effect.Projection=camera.Projection(_device.Viewport.AspectRatio);
            if(world!=null)UnderwaterView.Fog(_effect,camera,in atmo);
            _device.BlendState=BlendState.Opaque;_device.DepthStencilState=DepthStencilState.Default;_device.RasterizerState=RasterizerState.CullNone;_device.SamplerStates[0]=SamplerState.PointClamp;
            TextureBatches.Draw(_blocks,_blockPages,BlockVertices,(page,start,count)=>PagedBatch(_blocks,start,count,_atlas.TerrainPage(page)));
            TextureBatches.Draw(_sprites,_spritePages,SpriteVertices,(page,start,count)=>PagedBatch(_sprites,start,count,_atlas.ItemPage(page)));
            _shadowEffect.View=camera.View;_shadowEffect.Projection=_effect.Projection;
            if(world!=null)UnderwaterView.Fog(_shadowEffect,camera,in atmo);
            _device.BlendState=BlendState.NonPremultiplied;_device.DepthStencilState=DepthStencilState.DepthRead;
            Batch(_shadows,ShadowVertices,_shadow,_shadowEffect);
        }
        finally
        {_device.BlendState=blend;_device.DepthStencilState=depth;_device.RasterizerState=raster;_device.SamplerStates[0]=sampler;_device.Textures[0]=null;_device.Textures[0]=texture;}
    }
    private void PagedBatch(VertexPositionColorTexture[] vertices,int start,int count,Texture2D texture)
    {
        if(count==0)return;_effect.Texture=texture;
        foreach(var pass in _effect.CurrentTechnique.Passes){pass.Apply();_device.DrawUserPrimitives(PrimitiveType.TriangleList,vertices,start,count/3);}
    }
    // Project onto real top faces, clipping at edges/steps. The physical pose,
    // rather than the bobbed render pose, controls ground distance and opacity.
    private void AppendShadow(World world,Vector3 position)
    {
        const float radius=.22f;
        Span<BoundingBox> boxes=stackalloc BoundingBox[9];
        for(int z=(int)MathF.Floor(position.Z-radius);z<=(int)MathF.Floor(position.Z+radius);z++)
        for(int x=(int)MathF.Floor(position.X-radius);x<=(int)MathF.Floor(position.X+radius);x++)
        for(int y=Math.Min(world.MaxY-1,(int)MathF.Floor(position.Y));y>=Math.Max(world.MinY,(int)MathF.Floor(position.Y)-4);y--)
        {
            var cell=world.GlobalCell(x,y,z);
            if(!world.IsLoaded(cell)||!Blocks.IsSolid(world.GetBlock(x,y,z)))continue;
            int count=world.BlockBoxes(cell,boxes);
            for(int i=0;i<count;i++)
            {
                var b=boxes[i];float height=b.Max.Y,distance=position.Y-DroppedItem.Radius-height;
                if(distance<-.01f || distance>3)continue;
                float left=Math.Max(position.X-radius,b.Min.X),right=Math.Min(position.X+radius,b.Max.X),near=Math.Max(position.Z-radius,b.Min.Z),far=Math.Min(position.Z+radius,b.Max.Z);
                if(left>=right||near>=far)continue;
                Reserve(ref _shadows,ShadowVertices+6);Color tint=new(255,255,255,(int)(255*(1-distance/3)));
                VertexPositionColorTexture V(float px,float pz)=>new(new(px,height+.003f,pz),tint,new((px-position.X+radius)/(2*radius),(pz-position.Z+radius)/(2*radius)));
                var a=V(left,near);var c=V(right,far);_shadows[ShadowVertices++]=a;_shadows[ShadowVertices++]=V(right,near);_shadows[ShadowVertices++]=c;
                _shadows[ShadowVertices++]=a;_shadows[ShadowVertices++]=c;_shadows[ShadowVertices++]=V(left,far);
            }
            // A full top covers this column; partial shapes may expose a lower surface.
            if(Blocks.Get(world.GetBlock(x,y,z)).Shape==BlockShape.Cube)break;
        }
    }
    private void Batch(VertexPositionColorTexture[] vertices,int count,Texture2D texture,Effect effect)
    {
        if(count==0)return;
        if(_buffer==null || _buffer.VertexCount<count)
        {
            int capacity=256;while(capacity<count)capacity*=2;
            _buffer?.Dispose();_buffer=new DynamicVertexBuffer(_device,typeof(VertexPositionColorTexture),capacity,BufferUsage.WriteOnly);
        }
        _device.SetVertexBuffer(_buffer);_buffer.SetData(vertices,0,count,SetDataOptions.Discard);
        if(effect is AlphaTestEffect alpha)alpha.Texture=texture;
        else ((BasicEffect)effect).Texture=texture;
        foreach(var pass in effect.CurrentTechnique.Passes)
        {pass.Apply();_device.Textures[0]=null;_device.Textures[0]=texture;_device.DrawPrimitives(PrimitiveType.TriangleList,0,count/3);}
    }
    public void Dispose(){_buffer?.Dispose();_effect.Dispose();_shadowEffect.Dispose();_shadow.Dispose();}
}
