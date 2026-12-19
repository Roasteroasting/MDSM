using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace MDSM.ContentModel;

public readonly record struct TextureRegion(int Page,Rectangle Pixels,int Width,int Height)
{
    public const float EdgeInset = 0.002f;
    public Vector2 Uv(float u,float v)=>new((Pixels.X+EdgeInset+u*(Pixels.Width-2f*EdgeInset))/Width,(Pixels.Y+EdgeInset+v*(Pixels.Height-2f*EdgeInset))/Height);
}

/// <summary>Named references to original PNG pixels. Aliases never copy or generate artwork.</summary>
public sealed class AtlasLayout
{
    private readonly List<(int Width,int Height)> _pages=new();
    private readonly Dictionary<ContentKey,TextureRegion> _regions=new();
    public int PageCount=>_pages.Count;
    public int AddPage(int width,int height)
    {
        if(width<1||height<1)throw new ArgumentOutOfRangeException(nameof(width));
        _pages.Add((width,height));return _pages.Count-1;
    }
    public void Add(ContentKey key,int page,Rectangle pixels)
    {
        var size=_pages[page];
        if(key.Value==null||pixels.Width<1||pixels.Height<1||pixels.X<0||pixels.Y<0||pixels.X>size.Width-pixels.Width||pixels.Y>size.Height-pixels.Height)
            throw new ArgumentException("Texture rectangle escapes its page.");
        _regions.Add(key,new(page,pixels,size.Width,size.Height));
    }
    public TextureRegion Resolve(ContentKey key)=>_regions[key];
}
