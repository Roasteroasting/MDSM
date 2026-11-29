using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;

namespace MDSM.Rendering;

internal readonly record struct TextureBatch(int Page,int Start,int Count);
internal static class TextureBatches
{
    internal static void Draw(VertexPositionColorTexture[] vertices,int[] pages,int count,Action<int,int,int> draw)
    {
        for(int start=0;start<count;)
        {
            int page=pages[start],end=start+3;while(end<count&&pages[end]==page)end+=3;
            draw(page,start,end-start);start=end;
        }
    }
    internal static (VertexPositionColorTexture[] Vertices,TextureBatch[] Batches) Prepare(VertexPositionColorTexture[] source,int count,int[] texturePages=null)
    {
        bool multiple=false;if(texturePages!=null)for(int i=0;i<count;i+=3)if(texturePages[i]!=0){multiple=true;break;}
        if(!multiple)return(source,new[]{new TextureBatch(0,0,count)});
        var pages=new SortedDictionary<int,List<VertexPositionColorTexture>>();
        for(int i=0;i<count;i+=3)
        {
            int page=texturePages[i];if(!pages.TryGetValue(page,out var vertices)){vertices=new();pages.Add(page,vertices);}
            for(int j=0;j<3;j++)vertices.Add(source[i+j]);
        }
        var result=new VertexPositionColorTexture[count];var batches=new List<TextureBatch>();int start=0;
        foreach(var pair in pages){pair.Value.CopyTo(result,start);batches.Add(new(pair.Key,start,pair.Value.Count));start+=pair.Value.Count;}
        return(result,batches.ToArray());
    }
}
