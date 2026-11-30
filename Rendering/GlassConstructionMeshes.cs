using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;
namespace MDSM.Rendering;
internal sealed partial class ChunkMeshBuilder
{
    private void ConstructionBox(Vector3 min,Vector3 max,Vector3 offset,Color tint,int tile=18)
    {
        foreach(var face in Faces)AddQuad(offset+min+face.A*(max-min),offset+min+face.B*(max-min),offset+min+face.C*(max-min),offset+min+face.D*(max-min),tile,new Color(tint.ToVector3()*face.Shade),false);
    }
    private void AppendConstructionItem(BlockType block,Vector3 origin,float size)
    {
        Vector3 extent=block==GlassConstruction.Door?new(1,2,.125f):(block==GlassConstruction.Trapdoor||WoodenTrapdoors.Is(block))?new(1,.125f,1):new(1,.875f,.0625f);
        ConstructionBox(Vector3.Zero,extent*size,origin,Color.White,WoodenTrapdoors.Is(block)?145:18);
        if(block==GlassConstruction.Railing)ConstructionBox(new Vector3(.4375f,0,0)*size,new Vector3(.5625f,.125f,.125f)*size,origin,Color.White,116);
    }
    private void AppendConstruction(World world,Point3 cell,BlockType block)
    {
        _constructionTint=GlassConstruction.Tint(GlassConstruction.Color(world,cell));
        Span<BoundingBox> boxes=stackalloc BoundingBox[9];int count=world.GlassBoxes(cell,block,boxes,false);
        var offset=GeometryOrigin(cell)-world.LocalPosition(cell);
        var tint=_singleBlock.HasValue?_constructionTint:Color.White;
        if(block==GlassConstruction.Railing)ConstructionBox(new Vector3(.4375f,0,.4375f),new Vector3(.5625f,.125f,.5625f),GeometryOrigin(cell),Color.White,116);
        for(int i=0;i<count;i++)foreach(var face in Faces){
            var b=boxes[i];var center=b.Min+(b.Max-b.Min)*(face.A+face.B+face.C+face.D)*.25f+face.Normal*.001f;
            bool inside=false;for(int j=0;j<count;j++)if(i!=j&&boxes[j].Contains(center)==ContainmentType.Contains)inside=true;
            if(inside)continue;
            if(block==GlassConstruction.Door&&face.Normal.Y!=0){var next=cell+face.Offset;if(world.GetBlock(next.X,next.Y,next.Z)==block&&GlassConstruction.Color(world,next)==GlassConstruction.Color(world,cell))continue;}
            if(block==GlassConstruction.Railing&&face.Normal.Y==0){var neighbor=cell+face.Offset;if(world.GetBlock(neighbor.X,neighbor.Y,neighbor.Z)==block&&GlassConstruction.Color(world,neighbor)==GlassConstruction.Color(world,cell)){
                var local=center-world.LocalPosition(cell);if(local.X<.001f||local.X>.999f||local.Z<.001f||local.Z>.999f)continue;
            }}
            AddQuad(offset+b.Min+face.A*(b.Max-b.Min),offset+b.Min+face.B*(b.Max-b.Min),offset+b.Min+face.C*(b.Max-b.Min),offset+b.Min+face.D*(b.Max-b.Min),WoodenTrapdoors.Is(block)?145:18,new Color(tint.ToVector3()*face.Shade),false);
        }
    }
}
