using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Worlds;

namespace MDSM.Rendering;

// Seasonal color variants of authored atlas pixels. Base artwork lives in terrain.png.
internal static class SeasonalArtwork
{
    private static Color FastLeafBacking(Season season) => season switch
    {
        Season.Spring => new(22, 36, 15, 255),
        Season.Autumn => new(38, 20, 8, 255),
        Season.Winter => new(38, 28, 18, 255),
        _ => new(14, 34, 4, 255)
    };

    internal static Texture2D Variant(Texture2D source,Season season,bool opaqueLeaves=false)
    {
        var pixels=new Color[source.Width*source.Height];
        source.GetData(pixels);
        Color fastBacking = FastLeafBacking(season);
        foreach(int tile in new[]{0,1,6,12,51,52})
        {
            Rectangle region=TextureAtlas.Source(tile);
            for(int y=region.Top;y<region.Bottom;y++)for(int x=region.Left;x<region.Right;x++)
            {
                int index=y*source.Width+x;
                Color pixel=pixels[index];
                if(opaqueLeaves && tile==6 && pixel.A<128)
                {
                    pixels[index]=fastBacking;
                    continue;
                }
                pixels[index]=Tint(pixel,season,tile==6);
            }
        }
        if(opaqueLeaves)
        {
            for(int i=1;i<WoodContent.Families.Length;i++)
            {
                WoodFamily family=WoodContent.Families[i];
                Color backing=family.FastLeafBackingColor;
                Rectangle region=TextureAtlas.Source(family.LeavesTile);
                for(int y=region.Top;y<region.Bottom;y++)for(int x=region.Left;x<region.Right;x++)
                {
                    int index=y*source.Width+x;
                    if(pixels[index].A<128)pixels[index]=backing;
                }
            }
        }
        var texture=new Texture2D(source.GraphicsDevice,source.Width,source.Height);
        texture.SetData(pixels);
        return texture;
    }

    internal static Color Tint(Color original,Season season,bool foliage)
    {
        if(season==Season.Summer || original.A==0 || original.G<=original.R || original.G<=original.B)return original;
        Vector3 target=season switch
        {
            Season.Spring=>new(.66f,1.0f,.48f),
            Season.Autumn=>foliage?new(1.0f,.57f,.23f):new(1.0f,.75f,.30f),
            _=>foliage?new(1.0f,.76f,.53f):new(1.0f,.93f,.73f)
        };
        float value=Math.Clamp(.35f+original.G/255f*.70f,0,1);
        return new Color(new Vector4(target*value,original.A/255f));
    }
}
