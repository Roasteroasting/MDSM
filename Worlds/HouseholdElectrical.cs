using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using MDSM.ContentModel;
using MDSM.Inventories;
namespace MDSM.Worlds;

// Balance in watts, using the shared allocator and block-light levels.
public static class HouseholdElectrical
{
    public const double BulbWatts=40,WallLampWatts=50,CeilingLampWatts=60,LanternWatts=40;
    public const int MaximumLight=14;
    static HouseholdElectrical(){System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle);}
    public static BlockType Bulb {get;private set;}
    public static BlockType WallLamp {get;private set;}
    public static BlockType CeilingLamp {get;private set;}
    public static BlockType Lantern {get;private set;}
    public static BlockType Outlet {get;private set;}
    public static BlockType Cable {get;private set;}
    public static BlockType LightSwitch {get;private set;}
    private static readonly string[] Mounts={"west","east","floor","ceiling","north","south"};
    public static bool IsFixture(BlockType b)=>(uint)((int)b-(int)Bulb)<4;
    public static bool IsBlock(BlockType b)=>(uint)((int)b-(int)Bulb)<7;
    public static double Watts(BlockType b)=>b==Bulb?BulbWatts:b==WallLamp?WallLampWatts:b==CeilingLamp?CeilingLampWatts:b==Lantern?LanternWatts:0;
    internal static void Register()
    {
        var keys=new[]{"incandescent_bulb","wall_lamp","ceiling_lamp","electric_lantern","electrical_outlet","household_cable","light_switch"};
        for(int i=0;i<keys.Length;i++){
            var mounts=i is 0 or 5?Mounts:i is 1 or 4 or 6?new[]{"west","east","north","south"}:new[]{"ceiling"};
            TextureRegistries.Terrain.Alias(new("mdsm:block/"+keys[i]+"/side"),135+i);
            var properties=new System.Collections.Generic.List<(string Name,string Default,string[] Values)>{("mount",i==5?"floor":i is 1 or 4 or 6?"north":"ceiling",mounts)};if(i==6)properties.Add(("open","false",new[]{"false","true"}));
            var b=RuntimeContent.RegisterBlock(new("mdsm:"+keys[i]),new(keys[i].Replace('_',' ').ToUpperInvariant(),false,false,BlockShape.Household,135+i,MiningSeconds:.45f),new BlockStateSchema(properties),new BlockTraits(Sound:i<4?MDSM.Audio.SoundMaterial.Glass:MDSM.Audio.SoundMaterial.Metal));
            RuntimeContent.RegisterItem(new("mdsm:"+keys[i]),new(keys[i].Replace('_',' ').ToUpperInvariant(),Category:CreativeCategory.ElectricalBlocks),b);
            if(i==0)Bulb=b;else if(i==1)WallLamp=b;else if(i==2)CeilingLamp=b;else if(i==3)Lantern=b;else if(i==4)Outlet=b;else if(i==5)Cable=b;else LightSwitch=b;
        }
    }
    internal static bool ToggleSwitch(World w,Point3 p){if(w.GetBlock(p.X,p.Y,p.Z)!=LightSwitch)return false;var s=w.BlockState(p);var props=s.Properties.ToDictionary(x=>x.Key,x=>x.Value);props["open"]=props["open"]=="true"?"false":"true";w.SetBlockState(p,new(s.Block,props));w.Sounds?.At(MDSM.Audio.SoundKind.SwitchClick,w.Center(p));return true;}
    public static Point3 Mount(World w,Point3 p)=>w.BlockState(p).Properties.TryGetValue("mount",out var name)?ElectricalNetwork.Directions[Array.IndexOf(Mounts,name)]:new(0,1,0);
    internal static string MountName(Point3 support){for(int i=0;i<6;i++)if(ElectricalNetwork.Directions[i]==support)return Mounts[i];throw new ArgumentException("Invalid mounting face.");}
    internal static bool Supports(BlockType support)=>Blocks.IsSolid(support)&&Blocks.Get(support).Shape==BlockShape.Cube;
    internal static bool BridgeSupport(BlockType b)=>Supports(b)&&!ElectricalNetwork.IsGate(b);
    internal static bool ValidMount(BlockType block,Point3 support)=>block==Bulb||block==WallLamp||block==Outlet||block==LightSwitch||block==Cable?support.Y==0||block==Bulb||block==Cable:support==new Point3(0,1,0);
    internal static bool Place(World w,Point3 p,BlockType block,Point3 support,BoundingBox player)
    {
        if(Array.IndexOf(ElectricalNetwork.Directions,support)<0||!ValidMount(block,support)||!w.Contains(p.X,p.Y,p.Z)||!w.IsLoaded(p)||!Blocks.Replaceable(w.GetBlock(p.X,p.Y,p.Z)))return false;
        var anchor=p+support;if(!w.IsLoaded(anchor)||!Supports(w.GetBlock(anchor.X,anchor.Y,anchor.Z)))return false;
        if(!w.SetBlock(p.X,p.Y,p.Z,block))return false;
        w.SetBlockState(p,new(RuntimeContent.Key(block),new[]{new KeyValuePair<string,string>("mount",MountName(support))}));return true;
    }
    internal static Vector3 Orient(Vector3 v,BlockType b,Point3 support)
    {
        // Wall designs originate against north (z=0); hanging designs against y=1.
        if(b==WallLamp||b==Outlet||b==LightSwitch){if(support.X<0)return new(v.Z,v.Y,1-v.X);if(support.X>0)return new(1-v.Z,v.Y,v.X);if(support.Z>0)return new(1-v.X,v.Y,1-v.Z);return v;}
        if(support.Y<0)return new(v.X,1-v.Y,v.Z);
        if(support.X<0)return new(1-v.Y,v.X,v.Z);if(support.X>0)return new(v.Y,1-v.X,v.Z);
        if(support.Z<0)return new(v.X,v.Z,1-v.Y);if(support.Z>0)return new(v.X,1-v.Z,v.Y);return v;
    }
    internal static int Boxes(BlockType b,Point3 support,Span<BoundingBox> boxes,out int glass,bool off=false)
    {
        int n=0;glass=0;
        if(b==LightSwitch){Add(new(.3125f,.25f,0),new(.6875f,.75f,.09375f));Add(new(.4375f,off?.4375f:.5f,.09375f),new(.5625f,off?.5625f:.625f,.15625f));}
        else if(b==Outlet){Add(new(.25f,.1875f,0),new(.75f,.8125f,.125f));}
        else if(b==Bulb){Add(new(.375f,.75f,.375f),new(.625f,1,.625f));Add(new(.25f,.25f,.25f),new(.75f,.75f,.75f));glass=2;}
        else if(b==WallLamp){Add(new(.3125f,.3125f,0),new(.6875f,.8125f,.125f));Add(new(.4375f,.5f,.125f),new(.5625f,.625f,.5f));Add(new(.1875f,.5f,.1875f),new(.8125f,.625f,.8125f));Add(new(.25f,.3125f,.25f),new(.75f,.5f,.75f));glass=8;}
        else if(b==CeilingLamp){Add(new(.1875f,.875f,.1875f),new(.8125f,1,.8125f));Add(new(.25f,.5625f,.25f),new(.75f,.875f,.75f));glass=2;}
        else{Add(new(.4375f,.75f,.4375f),new(.5625f,1,.5625f));Add(new(.25f,.625f,.25f),new(.75f,.75f,.75f));Add(new(.3125f,.125f,.3125f),new(.6875f,.625f,.6875f));glass=4;Add(new(.25f,.0625f,.25f),new(.75f,.125f,.75f));for(int z=0;z<2;z++)for(int x=0;x<2;x++)Add(new(.25f+x*.4375f,.125f,.25f+z*.4375f),new(.3125f+x*.4375f,.625f,.3125f+z*.4375f));}
        // Copy out after building into a small local array: no mutable state escapes.
        for(int i=0;i<n;i++){var min=Orient(parts[i].Min,b,support);var max=Orient(parts[i].Max,b,support);boxes[i]=new(Vector3.Min(min,max),Vector3.Max(min,max));}return n;
        void Add(Vector3 min,Vector3 max){parts[n++]=new(min,max);}
    }
    // Thread-local scratch avoids per-voxel heap allocation; nested models never use it.
    [ThreadStatic]private static BoundingBox[] _parts;
    private static BoundingBox[] parts=>_parts??=new BoundingBox[9];
}

// Reconstructible resident block-entity runtime data. Allocated watts never enter static states.
public sealed class HouseholdPower(World world)
{
    private readonly Dictionary<Point3,int> _levels=new();
    private readonly Dictionary<Point3,double> _watts=new();
    public int LightChanges {get;private set;}
    public int Level(Point3 p)=>_levels.GetValueOrDefault(p);
    public double Allocated(Point3 p)=>_watts.GetValueOrDefault(p);
    internal sealed class Fixture(World world,Point3 cell,BlockType block):IElectricalConsumer
    {
        public Point3 Cell=>cell;
        public double RequestedWatts=>MDSM.Gameplay.DepthHeatSystem.IsHeatedDepth(cell.Y)?0:HouseholdElectrical.Watts(block);
        public bool HouseholdCompatible=>true;
        public void ReceivePower(double watts,double elapsedSeconds)=>world.Household.Apply(cell,block,MDSM.Gameplay.DepthHeatSystem.IsHeatedDepth(cell.Y)?0:watts,watts==0&&elapsedSeconds==0);
    }
    private void Apply(Point3 p,BlockType block,double watts,bool forget)
    {
        watts=double.IsFinite(watts)?Math.Clamp(watts,0,HouseholdElectrical.Watts(block)):0;
        int next=forget||watts<=0?0:(int)Math.Clamp(Math.Floor(HouseholdElectrical.MaximumLight*watts/HouseholdElectrical.Watts(block)+1e-9),1,HouseholdElectrical.MaximumLight);
        if(forget)_watts.Remove(p);else _watts[p]=watts;
        if(next==Level(p))return;
        if(next==0)_levels.Remove(p);else _levels[p]=next;
        LightChanges++;world.Lighting.Invalidate(p);
    }
    internal void CopyLights(HouseholdPower source,Point3 origin)
    {foreach(var pair in source._levels)if(pair.Key.X>=origin.X-16&&pair.Key.X<origin.X+32&&pair.Key.Z>=origin.Z-16&&pair.Key.Z<origin.Z+32)_levels[new(pair.Key.X-origin.X,pair.Key.Y,pair.Key.Z-origin.Z)]=pair.Value;}
}
