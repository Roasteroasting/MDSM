using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;
namespace MDSM.Rendering;
internal sealed partial class ChunkMeshBuilder
{
    // Material faces retain atlas density. Long faces repeat whole tiles;
    // fractional faces sample matching pixel-sized crops, including thin sides.
    private void MaterialBox(Vector3 min,Vector3 max,int tile,Matrix transform,Vector3 origin,float scale=1)
    {
        var extent=max-min;
        foreach(var f in Faces){
            Vector3 a=min+f.A*extent,u=(f.B-f.A)*extent,v=(f.D-f.A)*extent;
            float width=u.Length(),height=v.Length();if(width<.00001f||height<.00001f)continue;
            for(float y=0;y<height-.00001f;y+=1)for(float x=0;x<width-.00001f;x+=1){
                float w=MathF.Min(1,width-x),h=MathF.Min(1,height-y);int pw=Math.Clamp((int)MathF.Round(w*16),1,16),ph=Math.Clamp((int)MathF.Round(h*16),1,16);
                var crop=new Rectangle((16-pw)/2,(16-ph)/2,pw,ph);
                Vector3 At(float px,float py)=>origin+Vector3.Transform(a+u*(px/width)+v*(py/height),transform)*scale;
                AddQuad(At(x,y),At(x+w,y),At(x+w,y+h),At(x,y+h),tile,new Color(new Vector3(f.Shade)),false,crop);
            }
        }
    }
    private static Rectangle MaterialCrop(Vector3 min,Vector3 max,Vector3 normal)
    {
        var d=max-min;int w=Math.Clamp((int)MathF.Round((normal.X==0?d.X:d.Z)*16),1,16),h=Math.Clamp((int)MathF.Round((normal.Y==0?d.Y:d.Z)*16),1,16);
        return new((16-w)/2,(16-h)/2,w,h);
    }
    internal void AppendIndustrial(BlockType block,Vector3 origin,bool east=false,float scale=1)
    {
        Span<BoundingBox> parts=stackalloc BoundingBox[9];int n=IndustrialContent.Boxes(block,east,parts);
        for(int i=0;i<n;i++)MaterialBox(parts[i].Min,parts[i].Max,Blocks.Get(block).SideTile,Matrix.Identity,origin,scale);
    }
    internal void AppendWheel(double angle,bool east)
    {
        for(int i=0;i<16;i++)Box(new(-.25f,1.1875f,-.1875f),new(.25f,1.375f,.1875f),(float)angle+i*MathHelper.TwoPi/16);
        for(int i=0;i<8;i++)Box(new(-.3125f,1.0625f,-.25f),new(.3125f,1.4375f,.25f),(float)angle+i*MathHelper.PiOver4);
        for(int i=0;i<4;i++)Box(new(-.0625f,0,-.125f),new(.0625f,1.1875f,.125f),(float)angle+i*MathHelper.PiOver2);
        void Box(Vector3 min,Vector3 max,float rotation)=>MaterialBox(min,max,7,Matrix.CreateRotationZ(rotation)*(east?Matrix.CreateRotationY(MathHelper.PiOver2):Matrix.Identity),Vector3.Zero);
    }
}
