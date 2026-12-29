using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal sealed class ParticleRenderer:IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly Texture2D _texture;
    private TextureAtlas _atlas;
    private readonly int[] _pages=new int[BlockParticles.Capacity*6];
    internal ParticleRenderer(GraphicsDevice device,TextureAtlas atlas):this(device,atlas.Texture){_atlas=atlas;}
    private readonly BasicEffect _effect;
    private readonly VertexPositionColorTexture[] _vertices=new VertexPositionColorTexture[BlockParticles.Capacity*6];
    public ParticleRenderer(GraphicsDevice device,Texture2D texture)
    {_device=device;_texture=texture;_effect=new(device){TextureEnabled=true,VertexColorEnabled=true};}
    public void Draw(Camera camera,World world,float brightness,bool rainAtmosphere=true)
    {
        var atmo=WorldAtmosphere.Evaluate(world.Time,rainAtmosphere);
        UnderwaterView.Fog(_effect,camera,in atmo);
        int count=0,sparks=0;Vector3 right=camera.Right,up=Vector3.Normalize(Vector3.Cross(right,camera.Forward));
        foreach(var p in world.Particles.Active)
        {
            if(p.Life<=0||Vector3.DistanceSquared(p.Position,camera.Position)>48*48)continue;
            bool untextured=p.Spark||p.Smoke;
            Color color=p.Smoke?new Color(72,68,66)*Math.Clamp(p.Life*1.5f,0,.72f)
                :p.Spark?new Color(255,175,65)*Math.Clamp(p.Life*3,0,1)
                :atmo.ApplyEntityLight(Color.White,BlockLighting.Visibility(world.Lighting.ForRendering(p.Position),brightness),atmo.OutdoorRainMask(world,p.Position));
            var region=MDSM.ContentModel.TextureRegistries.Terrain.Region(p.Tile);Rectangle tile=region.Pixels;float du=1f/region.Width,dv=1f/region.Height;
            float u=(tile.X+p.Patch%8*2+.5f)/region.Width,v=(tile.Y+p.Patch/8*2+.5f)/region.Height;
            Vector3 r=right*p.Size,h=up*p.Size;
            var a=new VertexPositionColorTexture(p.Position-r-h,color,new(u,v+dv));
            var b=new VertexPositionColorTexture(p.Position+r-h,color,new(u+du,v+dv));
            var c=new VertexPositionColorTexture(p.Position+r+h,color,new(u+du,v));
            var d=new VertexPositionColorTexture(p.Position-r+h,color,new(u,v));
            int at=untextured?_vertices.Length-(sparks+=6):count; if(!untextured)count+=6;Array.Fill(_pages,region.Page,at,6);
            _vertices[at++]=a;_vertices[at++]=b;_vertices[at++]=c;_vertices[at++]=a;_vertices[at++]=c;_vertices[at]=d;
        }
        if(count+sparks==0)return;
        var blend=_device.BlendState;var depth=_device.DepthStencilState;var raster=_device.RasterizerState;var sampler=_device.SamplerStates[0];var texture=_device.Textures[0];
        try
        {
            _device.BlendState=BlendState.AlphaBlend;_device.DepthStencilState=DepthStencilState.DepthRead;
            _device.RasterizerState=RasterizerState.CullNone;_device.SamplerStates[0]=SamplerState.PointClamp;
            _effect.World=Matrix.Identity;_effect.View=camera.View;_effect.Projection=camera.Projection(_device.Viewport.AspectRatio);_effect.Texture=_texture;
            for(int start=0;start<count;){int page=_pages[start],end=start+6;while(end<count&&_pages[end]==page)end+=6;Batch(start,end-start,true,page);start=end;}Batch(_vertices.Length-sparks,sparks,false,0);
        }
        finally
        {_effect.TextureEnabled=true;_device.BlendState=blend;_device.DepthStencilState=depth;_device.RasterizerState=raster;_device.SamplerStates[0]=sampler;_device.Textures[0]=null;_device.Textures[0]=texture;}
        void Batch(int start,int length,bool textured,int page)
        {
            if(length==0)return;_effect.TextureEnabled=textured;var selected=_atlas==null?_texture:_atlas.TerrainPage(page);_effect.Texture=selected;
            foreach(var pass in _effect.CurrentTechnique.Passes)
            {pass.Apply();if(textured){_device.Textures[0]=null;_device.Textures[0]=selected;}_device.DrawUserPrimitives(PrimitiveType.TriangleList,_vertices,start,length/3);}
        }
    }
    public void Dispose()=>_effect.Dispose();
}
