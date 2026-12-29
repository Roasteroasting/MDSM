using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using MDSM.Inventories;
using MDSM.Rendering;

namespace MDSM.Testing;

internal static class ItemAtlasChecks
{
    public static void LayoutAndTiles()
    {
        string root=AppContext.BaseDirectory;
        while(!File.Exists(Path.Combine(root,"MDSM.csproj")))root=Directory.GetParent(root)?.FullName??throw new Exception("Run source-asset checks from this repository.");
        var atlas=Read(Path.Combine(root,"Content/Items/items.png"));
        var atlas2=Read(Path.Combine(root,"Content/Items/items-2.png"));
        if(atlas.Width!=TextureAtlas.ItemAtlasSize || atlas.Height!=TextureAtlas.ItemAtlasSize)throw new Exception($"Item atlas dimensions changed: {atlas.Width}x{atlas.Height}");
        if(atlas2.Width!=TextureAtlas.ItemAtlasSize || atlas2.Height!=TextureAtlas.ItemAtlasSize)throw new Exception($"Item atlas page 2 dimensions changed: {atlas2.Width}x{atlas2.Height}");
        void CheckGrid((int Width,int Height,byte[] Pixels) page,string label)
        {
            for(int y=0;y<page.Height;y++)for(int x=0;x<page.Width;x++)
            {
                if(x%TextureAtlas.ItemTileStride!=0 && y%TextureAtlas.ItemTileStride!=0)continue;
                int idx=(y*page.Width+x)*4;
                if(page.Pixels[idx]!=0x4A || page.Pixels[idx+1]!=0x4A || page.Pixels[idx+2]!=0x52 || page.Pixels[idx+3]!=255)
                    throw new Exception($"{label} grid line broken at ({x},{y}).");
            }
        }
        CheckGrid(atlas,"Item atlas");
        CheckGrid(atlas2,"Item atlas page 2");
        foreach(ItemId item in Items.Sprites)
        {
            int tile=Items.Get(item).Sprite;
            var region=MDSM.ContentModel.TextureRegistries.Items.Region(tile);
            var page=region.Page==1?atlas2:atlas;
            var bounds=region.Pixels;bool opaque=false,clear=false;
            for(int y=bounds.Top;y<bounds.Bottom;y++)for(int x=bounds.Left;x<bounds.Right;x++)
            {
                byte alpha=page.Pixels[(y*page.Width+x)*4+3];
                opaque|=alpha>=128;clear|=alpha==0;
            }
            if(!opaque || !clear)throw new Exception("Item atlas tile missing silhouette/transparency: "+Items.Name(item));
            var uv0=TextureAtlas.ItemUv(tile,0,0);var uv1=TextureAtlas.ItemUv(tile,1,1);
            float inv=1f/TextureAtlas.ItemAtlasSize;
            if(uv0.X<=bounds.Left*inv || uv1.X>=bounds.Right*inv || uv0.Y<=bounds.Top*inv || uv1.Y>=bounds.Bottom*inv)
                throw new Exception("Item UV encroaches on grid line: "+Items.Name(item));
        }
        for(int tile=0;tile<256;tile++)
        {
            if(tile!=86 && tile<218)continue;
            var bounds=TextureAtlas.ItemTileSource(tile);
            for(int y=bounds.Top;y<bounds.Bottom;y++)for(int x=bounds.Left;x<bounds.Right;x++)
                if(atlas.Pixels[(y*atlas.Width+x)*4+3]!=0)throw new Exception($"Vacant item slot {tile} is not transparent.");
        }
        for(int tile=54;tile<256;tile++)
        {
            var bounds=TextureAtlas.ItemTileSource(tile);
            for(int y=bounds.Top;y<bounds.Bottom;y++)for(int x=bounds.Left;x<bounds.Right;x++)
                if(atlas2.Pixels[(y*atlas2.Width+x)*4+3]!=0)throw new Exception($"Vacant items-2 slot {tile} is not transparent.");
        }
        Console.WriteLine($"  Item atlases ({atlas.Width}x{atlas.Height}, pages 0 & 1) gridded layout, grid integrity, vacant cells, UVs and {Items.Sprites.Length} registered sprite tiles verified.");
    }
    // Small test-only RGBA8 PNG reader. Independent of MGCB/GPU premultiplication;
    // validates source atlas pixels without relying on runtime texture loading.
    internal static (int Width,int Height,byte[] Pixels) Read(string path)
    {
        byte[] png=File.ReadAllBytes(path);int width=BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)),height=BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
        if(width<1 || height<1 || width*height>1024*1024 || png[24]!=8 || png[25]!=6 || png[28]!=0)throw new Exception("Expected bounded non-interlaced RGBA8 PNG.");
        using var compressed=new MemoryStream();int offset=8;
        while(offset<png.Length)
        {
            int length=BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset));offset+=4;
            bool data=png[offset]==73 && png[offset+1]==68 && png[offset+2]==65 && png[offset+3]==84;
            if(data)compressed.Write(png,offset+4,length);offset+=length+8;
        }
        compressed.Position=0;using var zlib=new ZLibStream(compressed,CompressionMode.Decompress);
        var pixels=new byte[width*height*4];var row=new byte[width*4+1];int stride=width*4;
        for(int y=0;y<height;y++)
        {
            zlib.ReadExactly(row);int filter=row[0];
            for(int x=0;x<stride;x++)
            {
                int left=x>=4?pixels[y*stride+x-4]:0,up=y>0?pixels[(y-1)*stride+x]:0,diagonal=x>=4 && y>0?pixels[(y-1)*stride+x-4]:0;
                int prediction=filter switch{0=>0,1=>left,2=>up,3=>(left+up)/2,4=>Paeth(left,up,diagonal),_=>throw new Exception("Invalid PNG filter.")};
                pixels[y*stride+x]=unchecked((byte)(row[x+1]+prediction));
            }
        }
        return(width,height,pixels);
    }
    private static int Paeth(int a,int b,int c)
    {int p=a+b-c,pa=Math.Abs(p-a),pb=Math.Abs(p-b),pc=Math.Abs(p-c);return pa<=pb && pa<=pc?a:pb<=pc?b:c;}
}
