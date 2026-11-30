using Microsoft.Xna.Framework;
using MDSM.Worlds;
using MDSM.Inventories;

namespace MDSM.Rendering;

internal sealed partial class ChunkMeshBuilder
{
    internal void AppendInventoryItem(ItemId item)
    {
        Items.TryGetBlock(item,out var block);AppendInventoryItem(block);TintWoolItem(item);
        if(StoneMaterials.ConcreteItem(item)){var tint=StoneMaterials.Tint(StoneMaterials.Color(item)).ToVector3();for(int i=0;i<VertexCount;i++)Vertices[i].Color=new Color(Vertices[i].Color.ToVector3()*tint);}
        if(GlassConstruction.Product(item,out _,out int glassColor)){var tint=GlassConstruction.Tint(glassColor).ToVector3();for(int i=0;i<VertexCount;i++)Vertices[i].Color=new Color(Vertices[i].Color.ToVector3()*tint);}
    }
    internal void TintWoolItem(ItemId item)
    {
        if(!WoolMaterials.Item(item))return;
        var to=TextureAtlas.Source(15);
        var tint=WoolMaterials.Tint(WoolMaterials.Color(item)).ToVector3();
        for(int i=0;i<VertexCount;i++){Vertices[i].Color=new Color(Vertices[i].Color.ToVector3()*tint);}
        if(WoolMaterials.Carpet(item))for(int i=0;i<VertexCount;i+=6){
            float min=Vertices[i].Position.Y,max=min;for(int j=1;j<6;j++){min=System.Math.Min(min,Vertices[i+j].Position.Y);max=System.Math.Max(max,Vertices[i+j].Position.Y);}
            if(max>min)for(int j=0;j<6;j++)Vertices[i+j].TextureCoordinate.Y=(to.Y+15.5f)/TextureAtlas.TerrainHeight;
        }
    }
    private void AppendWool(World world,Point3 cell,BlockType block)
    {
        Vector3 origin=GeometryOrigin(cell),size=new(1,block==BlockType.Carpet?1f/16:1,1);
        int tile=WoolMaterials.Tile(world.WoolColor(cell));
        _surfaceWoolTint=WoolMaterials.Tint(world.WoolColor(cell));
        foreach(var face in Faces)
        {
            var n=world.GetBlock(cell.X+face.Offset.X,cell.Y+face.Offset.Y,cell.Z+face.Offset.Z);
            if(face.Normal.Y<0&&Blocks.IsOpaque(n)||face.Normal.Y>0&&block!=BlockType.Carpet&&Blocks.IsOpaque(n)
                ||face.Normal.Y==0&&(Blocks.IsOpaque(n)||block==BlockType.Carpet&&n==BlockType.Carpet))continue;
            AddQuad(origin+face.A*size,origin+face.B*size,origin+face.C*size,origin+face.D*size,tile,new Color((_singleBlock.HasValue?_surfaceWoolTint.ToVector3():Vector3.One)*face.Shade),false,
                block==BlockType.Carpet&&face.Normal.Y==0?new Rectangle(0,15,16,1):null);
        }
    }
}
