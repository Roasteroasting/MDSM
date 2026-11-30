using System;
using Microsoft.Xna.Framework;
namespace MDSM.Worlds;
internal static class HouseholdCableGeometry
{
    internal const float Radius=1f/32;
    [ThreadStatic]private static BoundingBox[] _scratch;
    internal static Vector3 Hub(Point3 m)=>new(.5f+m.X*(.5f-Radius),.5f+m.Y*(.5f-Radius),.5f+m.Z*(.5f-Radius));
    internal static int Boxes(World world,Point3 cell,Point3 mount,Span<BoundingBox> boxes,bool terminal=false)
    {
        var scratch=_scratch??=new BoundingBox[24];int count=0;var hub=Hub(mount);
        Span<Point3> neighbors=stackalloc Point3[10];int links=world==null?0:HouseholdConnections.Neighbors(world,cell,neighbors);
        for(int i=0;i<links;i++){
            var q=neighbors[i];var d=new Point3(q.X-cell.X,q.Y-cell.Y,q.Z-cell.Z);
            if(terminal&&world.GetBlock(q.X,q.Y,q.Z)!=HouseholdElectrical.Cable)continue;
            if(Math.Abs(d.X)+Math.Abs(d.Y)+Math.Abs(d.Z)==2){
                // Both faces meet outside their shared supporting block's edge.
                var tangent=new Point3(d.X-mount.X,d.Y-mount.Y,d.Z-mount.Z);var corner=hub+V(tangent)*(.5f+Radius);Line(hub,corner);continue;
            }
            int axis=d.X!=0?0:d.Y!=0?1:2;var joint=hub;
            if(HouseholdElectrical.IsBlock(world.GetBlock(q.X,q.Y,q.Z))){
                var otherMount=HouseholdElectrical.Mount(world,q);var other=Hub(otherMount);
                // Keep our support plane; never average two different surfaces.
                for(int a=0;a<3;a++)if(a!=axis&&At(V(mount),a)==0&&At(V(otherMount),a)!=0)Set(ref joint,a,At(other,a));
            }
            var bend=hub;for(int a=0;a<3;a++)if(a!=axis&&Math.Abs(At(joint,a)-At(bend,a))>.0001f){var from=bend;Set(ref bend,a,At(joint,a));Line(from,bend);}
            Set(ref joint,axis,d.X+d.Y+d.Z>0?1:0);Line(bend,joint);
        }
        if(count==0&&!terminal){var tangent=mount.X!=0?new Vector3(0,0,.125f):new Vector3(.125f,0,0);Line(hub-tangent,hub+tangent);}
        int n=Math.Min(count,boxes.Length);for(int i=0;i<n;i++)boxes[i]=scratch[i];
        if(count>n&&n>0)for(int i=n;i<count;i++)boxes[n-1]=BoundingBox.CreateMerged(boxes[n-1],scratch[i]);return n;
        void Line(Vector3 a,Vector3 b){var box=new BoundingBox(Vector3.Min(a,b)-new Vector3(Radius),Vector3.Max(a,b)+new Vector3(Radius));for(int i=0;i<count;i++)if(scratch[i]==box)return;scratch[count++]=box;}
    }
    private static Vector3 V(Point3 p)=>new(p.X,p.Y,p.Z);
    private static float At(Vector3 v,int a)=>a==0?v.X:a==1?v.Y:v.Z;
    private static void Set(ref Vector3 v,int a,float value){if(a==0)v.X=value;else if(a==1)v.Y=value;else v.Z=value;}
}
