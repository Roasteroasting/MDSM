using System;
namespace MDSM.Worlds;

// One bounded surface-neighbor definition shared by simulation and geometry.
internal static class HouseholdConnections
{
    internal static int Neighbors(World w,Point3 p,Span<Point3> neighbors)
    {
        int count=0;var b=w.GetBlock(p.X,p.Y,p.Z);
        bool cable=b==HouseholdElectrical.Cable;var m=HouseholdElectrical.IsBlock(b)?HouseholdElectrical.Mount(w,p):default;
        foreach(var d in ElectricalNetwork.Directions){
            var q=p+d;if(!w.MeshSampleKnown(q)||!w.Electricity.HouseholdPort(q,new(-d.X,-d.Y,-d.Z)))continue;
            var other=w.GetBlock(q.X,q.Y,q.Z);
            if((cable||other==HouseholdElectrical.Cable)&&HouseholdElectrical.IsBlock(b)&&HouseholdElectrical.IsBlock(other)){
                var n=HouseholdElectrical.Mount(w,q);
                if(m==new Point3(-n.X,-n.Y,-n.Z))continue;
                // Normal-axis legs need the other face's supporting surface.
                if(Dot(m,d)!=0&&!HouseholdElectrical.Supports(w.GetBlock((p+n).X,(p+n).Y,(p+n).Z)))continue;
                if(Dot(n,d)!=0&&!HouseholdElectrical.Supports(w.GetBlock((q+m).X,(q+m).Y,(q+m).Z)))continue;
            }
            neighbors[count++]=q;
        }
        // Outside-edge cables occupy diagonal cells on the same supporting block.
        if(cable)foreach(var d in ElectricalNetwork.Directions){
            if(Dot(m,d)!=0)continue;var q=p+m+d;
            if(w.MeshSampleKnown(q)&&w.GetBlock(q.X,q.Y,q.Z)==HouseholdElectrical.Cable&&HouseholdElectrical.Mount(w,q)==new Point3(-d.X,-d.Y,-d.Z))neighbors[count++]=q;
        }
        return count;
    }
    internal static long Dot(Point3 a,Point3 b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
}
