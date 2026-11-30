using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;
namespace MDSM.Rendering;
internal sealed partial class ChunkMeshBuilder
{
    private void AppendHousehold(World world,Point3 cell,BlockType block,Vector3 origin,float scale=1)
    {
        Point3 mount=world==null?(block==HouseholdElectrical.WallLamp||block==HouseholdElectrical.Outlet||block==HouseholdElectrical.LightSwitch?new(0,0,-1):block==HouseholdElectrical.Cable?new(0,-1,0):new(0,1,0)):HouseholdElectrical.Mount(world,cell);
        Span<BoundingBox> boxes=stackalloc BoundingBox[48];int glass=0;bool cable=block==HouseholdElectrical.Cable;int count=cable?HouseholdCableGeometry.Boxes(world,cell,mount,boxes):HouseholdElectrical.Boxes(block,mount,boxes,out glass,world!=null&&world.Structure(cell).Open);
        int terminal=count;if(world!=null&&!cable)count+=HouseholdCableGeometry.Boxes(world,cell,mount,boxes[count..],terminal:true);
        int level=world==null?0:world.Household.Level(cell);
        for(int i=0;i<count;i++)foreach(var face in Faces){
            var box=boxes[i];var extent=box.Max-box.Min;
            var step=face.Normal*.0001f;
            bool covered=false;for(int j=0;j<count;j++)if(j!=i
                &&boxes[j].Contains(box.Min+extent*face.A+step)==ContainmentType.Contains
                &&boxes[j].Contains(box.Min+extent*face.B+step)==ContainmentType.Contains
                &&boxes[j].Contains(box.Min+extent*face.C+step)==ContainmentType.Contains
                &&boxes[j].Contains(box.Min+extent*face.D+step)==ContainmentType.Contains)covered=true;
            if(covered)continue;
            bool lead=cable||i>=terminal;bool diffuser=i<terminal&&(glass&(1<<i))!=0;
            bool socket=i<terminal&&(block==HouseholdElectrical.Outlet||block==HouseholdElectrical.LightSwitch&&i==0)&&face.Offset==new Point3(-mount.X,-mount.Y,-mount.Z);
            int tile=lead?Blocks.Get(HouseholdElectrical.Cable).SideTile:diffuser||socket?Blocks.Get(block).SideTile:block==HouseholdElectrical.Bulb?Blocks.Get(BlockType.CopperBlock).SideTile:116;
            // Only the diffuser dims. Real block light still illuminates its surroundings.
            float glow=diffuser&&world!=null?.25f+.75f*level/HouseholdElectrical.MaximumLight:1;
            AddQuad(origin+(box.Min+face.A*extent)*scale,origin+(box.Min+face.B*extent)*scale,origin+(box.Min+face.C*extent)*scale,origin+(box.Min+face.D*extent)*scale,tile,new Color(new Vector3(face.Shade*glow)),false,lead?new Rectangle(0,7,Math.Max(1,(int)MathF.Round(Math.Max(face.Normal.X!=0?extent.Z:extent.X,face.Normal.Y!=0?extent.Z:extent.Y)*16)),1):MaterialCrop(box.Min,box.Max,face.Normal),lead&&(face.Normal.Y!=0?extent.Z:extent.Y)>(face.Normal.X!=0?extent.Z:extent.X));
        }
    }
}
