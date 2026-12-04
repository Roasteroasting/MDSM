using System;
using MDSM.Audio;
using MDSM.ContentModel;
using MDSM.Gameplay;
using MDSM.Inventories;
using Microsoft.Xna.Framework;
namespace MDSM.Worlds;

// Central balance/configuration points; energy uses real active gameplay seconds.
public static class IndustrialBalance
{
    public static double WheelWatts {get;set;}=400;
    public static double BatteryCapacityWh {get;set;}=2000;
    public static double BatteryChargeWatts {get;set;}=2000;
    public static double BatteryDischargeWatts {get;set;}=4000;
    public static double TowerWatts {get;set;}=3000;
    public static int TowerRadius {get;set;}=160;
    internal static double Positive(double value,double fallback)=>double.IsFinite(value)&&value>0?value:fallback;
    public static double Capacity=>Math.Clamp(Positive(BatteryCapacityWh,2000),.001,1e12);
    public static string Energy(double wh)=>wh>=1000?$"{wh/1000:0.00} KWH":$"{wh:0.0} WH";
}
public static class IndustrialContent
{
    static IndustrialContent(){System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle);}
    public static BlockType Axle {get;private set;}
    public static BlockType Battery {get;private set;}
    public static BlockType BatteryPanel {get;private set;}
    public static BlockType SteelSupport {get;private set;}
    public static BlockType TowerBase {get;private set;}
    public static BlockType ArcLamp {get;private set;}
    public static ItemId SteelIngot {get;private set;}
    public static bool Block(BlockType b)=>b==Axle||b==Battery||b==BatteryPanel||b==SteelSupport||b==TowerBase||b==ArcLamp;
    internal static bool Controller(BlockType b)=>b==Axle||b==TowerBase;
    internal static void Register()
    {
        BlockType Add(string key,string name,int tile,bool opaque,BlockShape shape=BlockShape.Cube,bool facing=false,int front=-1,int top=-1,
            bool wood=false,CreativeCategory category=CreativeCategory.ElectricalBlocks)
        {
            TextureRegistries.Terrain.Alias(new("mdsm:block/"+key+"/side"),tile);
            var schema=facing?new BlockStateSchema(new[]{("facing","north",new[]{"north","east","south","west"})}):null;
            var traits=wood
                ? new BlockTraits(Mining:new(MiningCategory.Wood,3,ToolTier.None),Sound:SoundMaterial.Wood)
                : new BlockTraits(Mining:new(MiningCategory.Mineral,3,ToolTier.Stone),Sound:SoundMaterial.Metal);
            var b=RuntimeContent.RegisterBlock(new("mdsm:"+key),new(name,true,opaque,shape,tile,TopTile:top,BottomTile:top,MiningSeconds:3,FrontTile:front>=0?front:facing?tile:-1),schema,traits);
            RuntimeContent.RegisterItem(new("mdsm:"+key),new(name,Category:category),b);return b;
        }
        Axle=Add("water_wheel_axle","WATER WHEEL AXLE",117,false,BlockShape.Industrial,true,wood:true);
        Battery=Add("electrical_battery","ELECTRICAL BATTERY",121,true,facing:true,front:122);
        SteelSupport=Add("steel_support","STEEL SUPPORT",119,false,BlockShape.Industrial,category:CreativeCategory.BuildingBlocks);
        TowerBase=Add("moonlight_tower_base","MOONLIGHT TOWER BASE",108,true);
        ArcLamp=Add("tower_arc_lamp","TOWER ARC LAMP",120,false,BlockShape.Industrial);
        BatteryPanel=Add("battery_output_panel","BATTERY OUTPUT PANEL",106,true,facing:true,front:125,top:124);
        foreach(var alias in new[]{("electrical_battery/positive",122),("electrical_battery/negative",123),("battery_output_panel/positive",125),("battery_output_panel/negative",126),("battery_output_panel/utility",124)})TextureRegistries.Terrain.Alias(new("mdsm:block/"+alias.Item1),alias.Item2);
        TextureRegistries.Items.Alias(new("mdsm:item/steel_ingot"),119);
        SteelIngot=RuntimeContent.RegisterItem(new("mdsm:steel_ingot"),new("STEEL INGOT",Sprite:119));
    }
    internal static bool Storage(BlockType block)=>block==Battery||block==BatteryPanel;
    internal static int Boxes(BlockType block,bool east,Span<BoundingBox> boxes)
    {
        if(block==Axle){boxes[0]=east?new(new(0,.3125f,.3125f),new(1,.6875f,.6875f)):new(new(.3125f,.3125f,0),new(.6875f,.6875f,1));return 1;}
        if(block==ArcLamp){boxes[0]=new(new(.125f,.25f,.125f),new(.875f,.875f,.875f));boxes[1]=new(new(.375f,0,.375f),new(.625f,.25f,.625f));return 2;}
        if(block==SteelSupport){
            // Posts meet the inner plate faces; extending through them duplicates
            // coplanar exterior faces and causes Z-fighting in every model path.
            boxes[0]=new(new(.125f,.125f,.125f),new(.25f,.875f,.25f));boxes[1]=new(new(.75f,.125f,.125f),new(.875f,.875f,.25f));
            boxes[2]=new(new(.125f,.125f,.75f),new(.25f,.875f,.875f));boxes[3]=new(new(.75f,.125f,.75f),new(.875f,.875f,.875f));
            boxes[4]=new(new(.125f,0,.125f),new(.875f,.125f,.875f));boxes[5]=new(new(.125f,.875f,.125f),new(.875f,1,.875f));return 6;
        }
        boxes[0]=new(Vector3.Zero,Vector3.One);return 1;
    }
}
