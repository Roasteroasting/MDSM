using Microsoft.Xna.Framework;
using MDSM.Worlds;
namespace MDSM.Rendering;
internal sealed partial class ChunkMeshBuilder
{
    private void AppendConcrete(World world,Point3 cell)
    {
        Vector3 origin=GeometryOrigin(cell);_surfaceWoolTint=StoneMaterials.Tint(StoneMaterials.Color(world,cell));
        foreach(var face in Faces){var p=cell+face.Offset;if(Blocks.IsOpaque(world.GetBlock(p.X,p.Y,p.Z)))continue;
            AddQuad(origin+face.A,origin+face.B,origin+face.C,origin+face.D,127,new Color((_singleBlock.HasValue?_surfaceWoolTint.ToVector3():Vector3.One)*face.Shade),false);
        }
    }
}
