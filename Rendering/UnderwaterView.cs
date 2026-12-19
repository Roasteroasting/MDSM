using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Gameplay;
using MDSM.Worlds;
namespace MDSM.Rendering;
internal sealed class UnderwaterView:IDisposable
{
    internal static readonly Color FogColor=new(5,7,51);
    internal static readonly Color LavaFogColor=new(153,25,0);
    internal static bool Submerged(World world,Camera camera)=>BreathMeter.HeadInWater(world,Matrix.Invert(camera.View).Translation);
    internal static bool SubmergedInLava(World world,Camera camera)
    {
        Vector3 head=Matrix.Invert(camera.View).Translation;
        int x=(int)MathF.Floor(head.X),y=(int)MathF.Floor(head.Y),z=(int)MathF.Floor(head.Z);
        BlockType block=world.GetBlock(x,y,z);
        if(!Lava.IsLava(block))return false;
        float fx=head.X-x,fz=head.Z-z;
        float near=MathHelper.Lerp(Lava.CornerHeight(world,x,y,z),Lava.CornerHeight(world,x+1,y,z),fx);
        float far=MathHelper.Lerp(Lava.CornerHeight(world,x,y,z+1),Lava.CornerHeight(world,x+1,y,z+1),fx);
        return head.Y<y+MathHelper.Lerp(near,far,fz)-.001f;
    }
    internal static Vector2 Offset(Camera camera)=>new(camera.Yaw/MathHelper.PiOver2,camera.Pitch/MathHelper.Pi);
    private readonly GraphicsDevice _device;private readonly BasicEffect _effect;private readonly Texture2D _water,_terrain;private readonly VertexPositionColorTexture[] _vertices=new VertexPositionColorTexture[6];
    internal UnderwaterView(GraphicsDevice device,Texture2D water,Texture2D terrain=null)
    {_device=device;_water=water;_terrain=terrain;_effect=new BasicEffect(device){TextureEnabled=true,Texture=water,VertexColorEnabled=true,World=Matrix.Identity,View=Matrix.Identity,Projection=Matrix.Identity};}
    internal static void Fog(BasicEffect effect,Camera camera,Color normal)
    {
        effect.FogEnabled=true;
        if(camera.InLava){effect.FogColor=LavaFogColor.ToVector3();effect.FogStart=0;effect.FogEnd=2.5f;return;}
        effect.FogColor=(camera.Underwater?FogColor:normal).ToVector3();effect.FogStart=camera.Underwater?0:camera.FogStart;effect.FogEnd=camera.Underwater?24:camera.FogEnd;
    }
    internal static void Fog(BasicEffect effect,Camera camera,in WorldAtmosphere atmosphere)
    {
        effect.FogEnabled=true;
        if(camera.InLava){effect.FogColor=LavaFogColor.ToVector3();effect.FogStart=0;effect.FogEnd=2.5f;return;}
        effect.FogColor=camera.Underwater?FogColor.ToVector3():atmosphere.FogColor;effect.FogStart=camera.Underwater?0:atmosphere.FogStart(camera);effect.FogEnd=camera.Underwater?24:atmosphere.FogEnd(camera);
    }
    internal static void Fog(AlphaTestEffect effect,Camera camera,Color normal)
    {
        effect.FogEnabled=true;
        if(camera.InLava){effect.FogColor=LavaFogColor.ToVector3();effect.FogStart=0;effect.FogEnd=2.5f;return;}
        effect.FogColor=(camera.Underwater?FogColor:normal).ToVector3();effect.FogStart=camera.Underwater?0:camera.FogStart;effect.FogEnd=camera.Underwater?24:camera.FogEnd;
    }
    internal static void Fog(AlphaTestEffect effect,Camera camera,in WorldAtmosphere atmosphere)
    {
        effect.FogEnabled=true;
        if(camera.InLava){effect.FogColor=LavaFogColor.ToVector3();effect.FogStart=0;effect.FogEnd=2.5f;return;}
        effect.FogColor=camera.Underwater?FogColor.ToVector3():atmosphere.FogColor;effect.FogStart=camera.Underwater?0:atmosphere.FogStart(camera);effect.FogEnd=camera.Underwater?24:atmosphere.FogEnd(camera);
    }
    internal void Draw(Camera camera)
    {
        if(!camera.Underwater && !camera.InLava)return;
        var blend=_device.BlendState;var depth=_device.DepthStencilState;var raster=_device.RasterizerState;var sampler=_device.SamplerStates[0];var texture=_device.Textures[0];
        try
        {
            if(camera.InLava)
            {
                // Dense fiery orange-red overlay using the authored lava tile (tile 50 in terrain.png).
                if(_terrain!=null)
                {
                    Vector2 uvMin=TextureAtlas.Uv(50,0,0),uvMax=TextureAtlas.Uv(50,1,1);
                    var color=new Color(255,105,20,120);
                    _vertices[0]=new(new(-1,-1,0),color,new(uvMin.X,uvMax.Y));_vertices[1]=new(new(-1,1,0),color,new(uvMin.X,uvMin.Y));_vertices[2]=new(new(1,1,0),color,new(uvMax.X,uvMin.Y));
                    _vertices[3]=_vertices[0];_vertices[4]=_vertices[2];_vertices[5]=new(new(1,-1,0),color,new(uvMax.X,uvMax.Y));
                    _effect.Texture=_terrain;_effect.TextureEnabled=true;
                    _device.SamplerStates[0]=SamplerState.PointClamp;
                }
                else
                {
                    var color=new Color(220,55,0,150);
                    _vertices[0]=new(new(-1,-1,0),color,Vector2.Zero);_vertices[1]=new(new(-1,1,0),color,Vector2.Zero);_vertices[2]=new(new(1,1,0),color,Vector2.Zero);
                    _vertices[3]=_vertices[0];_vertices[4]=_vertices[2];_vertices[5]=new(new(1,-1,0),color,Vector2.Zero);
                    _effect.TextureEnabled=false;
                }
                _device.BlendState=BlendState.NonPremultiplied;_device.DepthStencilState=DepthStencilState.None;_device.RasterizerState=RasterizerState.CullNone;
                foreach(var pass in _effect.CurrentTechnique.Passes){pass.Apply();if(_effect.TextureEnabled){_device.Textures[0]=null;_device.Textures[0]=_effect.Texture;}_device.DrawUserPrimitives(PrimitiveType.TriangleList,_vertices,0,2);}
            }
            else
            {
                var offset=Offset(camera);var color=new Color(105,145,230,28);
                _vertices[0]=new(new(-1,-1,0),color,offset+new Vector2(0,4));_vertices[1]=new(new(-1,1,0),color,offset);_vertices[2]=new(new(1,1,0),color,offset+new Vector2(4,0));
                _vertices[3]=_vertices[0];_vertices[4]=_vertices[2];_vertices[5]=new(new(1,-1,0),color,offset+new Vector2(4,4));
                _effect.Texture=_water;_effect.TextureEnabled=true;
                _device.BlendState=BlendState.NonPremultiplied;_device.DepthStencilState=DepthStencilState.None;_device.RasterizerState=RasterizerState.CullNone;_device.SamplerStates[0]=SamplerState.PointWrap;
                foreach(var pass in _effect.CurrentTechnique.Passes){pass.Apply();_device.Textures[0]=null;_device.Textures[0]=_effect.Texture;_device.DrawUserPrimitives(PrimitiveType.TriangleList,_vertices,0,2);}
            }
        }
        finally{_effect.Texture=_water;_effect.TextureEnabled=true;_device.BlendState=blend;_device.DepthStencilState=depth;_device.RasterizerState=raster;_device.SamplerStates[0]=sampler;_device.Textures[0]=null;_device.Textures[0]=texture;}
    }
    public void Dispose()=>_effect.Dispose();
}
