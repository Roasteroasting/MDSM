using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.Inventories;
using MDSM.Worlds;

namespace MDSM.ContentModel;

/// <summary>Named PNG regions. Multiple names share handles/pixels; pages have independent dimensions.</summary>
public sealed class TextureRegistry
{
    public sealed record Page(ContentKey Key,string Asset,int Width,int Height);
    private readonly object _gate=new();
    private readonly List<Page> _pages=new();
    private readonly List<(int Page,Rectangle Pixels)> _regions=new();
    private readonly Dictionary<ContentKey,int> _handles=new();
    private readonly Dictionary<(int,Rectangle),int> _shared=new();
    public int Count {get{lock(_gate)return _regions.Count;}}
    public int PageCount {get{lock(_gate)return _pages.Count;}}
    public int AddPage(ContentKey key,string asset,int width,int height)
    {
        if(width<1||height<1||string.IsNullOrWhiteSpace(asset)||asset.StartsWith('/')||asset.Contains("..")||asset.Contains(':'))throw new ArgumentException("Invalid atlas page.");
        lock(_gate){if(_pages.Exists(p=>p.Key==key))throw new ArgumentException("Duplicate texture page.");_pages.Add(new(key,asset,width,height));return _pages.Count-1;}
    }
    public Page GetPage(int page){lock(_gate)return _pages[page];}
    internal void ActualDimensions(int page,int width,int height)
    {
        lock(_gate)
        {
            foreach(var region in _regions)if(region.Page==page&&(region.Pixels.Right>width||region.Pixels.Bottom>height))throw new ArgumentException("PNG page is smaller than its registered regions.");
            _pages[page]=_pages[page] with{Width=width,Height=height};
        }
    }
    public int Register(ContentKey key,int page,Rectangle pixels)
    {
        lock(_gate)
        {
            var size=_pages[page];if(key.Value==null||pixels.X<0||pixels.Y<0||pixels.Width<1||pixels.Height<1||pixels.Right>size.Width||pixels.Bottom>size.Height||_handles.ContainsKey(key))throw new ArgumentException("Invalid or duplicate named texture.");
            if(!_shared.TryGetValue((page,pixels),out int handle)){handle=_regions.Count;_regions.Add((page,pixels));_shared.Add((page,pixels),handle);}
            _handles.Add(key,handle);return handle;
        }
    }
    public void Alias(ContentKey key,int handle){lock(_gate){_= _regions[handle];_handles.Add(key,handle);}}
    public int Resolve(ContentKey key){lock(_gate)return _handles[key];}
    public TextureRegion Region(int handle)
    {
        lock(_gate){if((uint)handle>=_regions.Count)throw new ArgumentOutOfRangeException(nameof(handle));var r=_regions[handle];var page=_pages[r.Page];return new(r.Page,r.Pixels,page.Width,page.Height);}
    }
    public Vector2 Uv(int handle,float u,float v)
    {
        var region=Region(handle);var uv=region.Uv(u,v);return uv;
    }
}

public static class TextureRegistries
{
    public const int TerrainPage2Index = 1;
    public const int TerrainPage2FirstTile = 256;
    public const int ItemsPage2Index = 1;
    public const int ItemsPage2FirstTile = 256;
    public static TextureRegistry Terrain {get;}=CreateTerrain();
    public static TextureRegistry Items {get;}=CreateItems();
    static TextureRegistries()
    {
        foreach(var row in LegacyContentNames.Blocks)
        {
            var d=Blocks.Get((BlockType)row.Id);string path=row.Key.Replace(":",":block/");
            void Alias(string face,int tile){if(tile>=0)Terrain.Alias(new(path+"/"+face),tile);}
            Alias("side",d.SideTile);Alias("top",d.TopTile>=0?d.TopTile:d.SideTile);Alias("bottom",d.BottomTile>=0?d.BottomTile:d.SideTile);Alias("front",d.FrontTile>=0?d.FrontTile:d.SideTile);
        }
        foreach(var row in LegacyContentNames.Items){var d=Inventories.Items.LegacyGet(new(row.Id));if(d.Sprite>=0)Items.Alias(new(row.Key.Replace(":",":item/")),d.Sprite);}
    }
    private static TextureRegistry CreateTerrain()
    {
        var registry=Create("terrain","Blocks/terrain",0,16);
        int page2=registry.AddPage(new("mdsm:terrain-2"),"Blocks/terrain-2",256,256);
        for(int i=0;i<256;i++)
            registry.Register(new(i<46?"mdsm:terrain-2/slot_"+i:"mdsm:terrain-2/unused_"+i),page2,new(i%16*16,i/16*16,16,16));
        return registry;
    }
    private static TextureRegistry CreateItems()
    {
        var registry=Create("items","Items/items",1,17);
        int page2=registry.AddPage(new("mdsm:items-2"),"Items/items-2",273,273);
        for(int i=0;i<256;i++)
            registry.Register(new(i<51?"mdsm:items-2/slot_"+i:"mdsm:items-2/unused_"+i),page2,new(1+i%16*17,1+i/16*17,16,16));
        return registry;
    }
    private static TextureRegistry Create(string name,string asset,int margin,int stride)
    {
        int size=margin+16*stride;
        var registry=new TextureRegistry();int page=registry.AddPage(new("mdsm:"+name),asset,size,size);
        for(int i=0;i<256;i++)registry.Register(new("mdsm:"+name+"/legacy_"+i),page,new(margin+i%16*stride,margin+i/16*stride,16,16));return registry;
    }
}
