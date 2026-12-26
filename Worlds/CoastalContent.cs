using System;
using System.Collections.Generic;
using MDSM.ContentModel;
using MDSM.Gameplay;
using MDSM.Inventories;
using Microsoft.Xna.Framework;
namespace MDSM.Worlds;

public static class CoastalContent
{
    static CoastalContent(){System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle);}
    public static BlockType Sugarcane {get;private set;}
    public static ItemId Cane {get;private set;}
    public static ItemId Sugar {get;private set;}
    public static ItemId Milk {get;private set;}
    public static ItemId Butter {get;private set;}
    public static ItemId Shortbread {get;private set;}
    public static bool Food(ItemId i)=>i==Sugar||i==Milk||i==Butter||i==Shortbread;
    internal static void Register()
    {
        TextureRegistries.Terrain.Alias(new("mdsm:block/sugarcane/side"),99);
        Sugarcane=RuntimeContent.RegisterBlock(new("mdsm:sugarcane"),new("SUGARCANE",false,false,BlockShape.Cross,99,MiningSeconds:0),traits:new BlockTraits(Sound:MDSM.Audio.SoundMaterial.Plant));
        ItemId Add(string key,string name,int sprite,int limit=64,BlockType? block=null,CreativeCategory? category=null,int healing=0,ItemId container=default)
        {TextureRegistries.Items.Alias(new("mdsm:item/"+key),sprite);return RuntimeContent.RegisterItem(new("mdsm:"+key),new(name,StackLimit:limit,Sprite:sprite,Category:category,FoodHealing:healing,FoodContainer:container),block);}
        Cane=Add("sugarcane","SUGARCANE",120,block:Sugarcane,category:CreativeCategory.NaturalBlocks);
        Sugar=Add("sugar","SUGAR",121,category:CreativeCategory.Food);
        Milk=Add("milk_bucket","MILK BUCKET",122,1,category:CreativeCategory.Food,healing:4,container:Items.Bucket);
        Butter=Add("butter","BUTTER",123,category:CreativeCategory.Food);
        Shortbread=Add("scottish_shortbread","SCOTTISH SHORTBREAD",124,1,category:CreativeCategory.Food,healing:8);
    }
}

public static class StoneMaterials
{
    static StoneMaterials(){System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle);}
    public static BlockType Concrete {get;private set;}
    public static BlockType SmoothStone {get;private set;}
    public static BlockType StoneSlab {get;private set;}
    public static BlockType StoneStairs {get;private set;}
    public static BlockType SmoothSlab {get;private set;}
    public static BlockType SmoothStairs {get;private set;}
    public static BlockType DoubleStone {get;private set;}
    public static BlockType DoubleSmooth {get;private set;}
    private static readonly Dictionary<ItemId,int> Colors=new();
    private static readonly ItemId[] ConcreteItems=new ItemId[17];
    public static bool Material(BlockType b)=>b==Concrete||b==SmoothStone||b==StoneSlab||b==StoneStairs||b==SmoothSlab||b==SmoothStairs||IsDouble(b);
    public static bool IsDouble(BlockType b)=>b==DoubleStone||b==DoubleSmooth;
    public static BlockType Single(BlockType b)=>b==DoubleStone?StoneSlab:b==DoubleSmooth?SmoothSlab:b;
    public static BlockType Double(BlockType b)=>b==StoneSlab?DoubleStone:b==SmoothSlab?DoubleSmooth:default;
    public static bool ConcreteItem(ItemId i)=>Colors.ContainsKey(i);
    public static int Color(ItemId i)=>Colors.TryGetValue(i,out int c)?c:-1;
    public static ItemId ConcreteItem(int color)=>ConcreteItems[color+1];
    public static Color Tint(int color)=>color<0?Microsoft.Xna.Framework.Color.White:DyePalette.WoolTint(color);
    public static int Color(World w,Point3 p)=>BlockStates.Get(w.StateHandle(p)).Color;
    public static ItemId Drop(World w,Point3 p)=>ConcreteItem(Color(w,p));
    public static bool Place(World w,Point3 p,ItemId item,BoundingBox player,Point3? support)
    {
        if(!w.TryPlace(p,Concrete,player,support))return false;
        int c=Color(item);if(c>=0)w.SetBlockState(p,new(RuntimeContent.Key(Concrete),new[]{new KeyValuePair<string,string>("color",DyePalette.Name((DyeColor)c).ToLowerInvariant().Replace(' ','_'))}));
        return true;
    }
    internal static void Register()
    {
        BlockTraits stoneTraits=new(Mining:new(MiningCategory.Mineral,2,ToolTier.Wood));
        BlockType Add(string key,string name,int tile,BlockShape shape=BlockShape.Cube,bool hidden=false){
            TextureRegistries.Terrain.Alias(new("mdsm:block/"+key+"/side"),tile);
            BlockStateSchema schema=shape is BlockShape.Slab or BlockShape.Stairs?new(new[]{("facing","north",new[]{"north","east","south","west"}),("half","bottom",new[]{"bottom","top"})}):null;
            var b=RuntimeContent.RegisterBlock(new("mdsm:"+key),new(name,true,shape==BlockShape.Cube,shape,tile,Placeable:!hidden,MiningSeconds:3),schema,stoneTraits);
            if(!hidden)RuntimeContent.RegisterItem(new("mdsm:"+key),new(name,Category:CreativeCategory.BuildingBlocks),b);return b;
        }
        SmoothStone=Add("smooth_stone","SMOOTH STONE",128);
        StoneSlab=Add("stone_slab","STONE SLAB",3,BlockShape.Slab);StoneStairs=Add("stone_stairs","STONE STAIRS",3,BlockShape.Stairs);
        SmoothSlab=Add("smooth_stone_slab","SMOOTH STONE SLAB",128,BlockShape.Slab);SmoothStairs=Add("smooth_stone_stairs","SMOOTH STONE STAIRS",128,BlockShape.Stairs);
        DoubleStone=Add("double_stone_slab","DOUBLE STONE SLAB",3,hidden:true);DoubleSmooth=Add("double_smooth_stone_slab","DOUBLE SMOOTH STONE SLAB",128,hidden:true);
        var values=new string[17];values[0]="undyed";for(int c=0;c<16;c++)values[c+1]=DyePalette.Name((DyeColor)c).ToLowerInvariant().Replace(' ','_');
        TextureRegistries.Terrain.Alias(new("mdsm:block/concrete/side"),127);
        Concrete=RuntimeContent.RegisterBlock(new("mdsm:concrete"),new("CONCRETE",true,true,BlockShape.Cube,127,MiningSeconds:3),new(new[]{("color","undyed",values)}),stoneTraits);
        for(int c=-1;c<16;c++){
            string key=c<0?"concrete":values[c+1]+"_concrete",name=c<0?"CONCRETE":DyePalette.Name((DyeColor)c)+" CONCRETE";
            var item=RuntimeContent.RegisterItem(new("mdsm:"+key),new(name,Category:c>=0?CreativeCategory.ColoredBlocks:CreativeCategory.BuildingBlocks),Concrete);Colors.Add(item,c);ConcreteItems[c+1]=item;
        }
    }
    public static ShapedRecipe DyeRecipe(CraftingGrid grid)
    {
        if(grid.Station!=CraftingStation.Standard||grid.Width!=3)return null;
        int dye=-1,quantity=0,dyes=0;
        for(int i=0;i<grid.SlotCount;i++){
            var s=grid[i];if(s.IsEmpty)continue;
            if(ConcreteItem(s.Item))quantity+=s.Count;
            else {int color=-1;for(int c=0;c<16;c++)if(s.Item==Items.Dye((DyeColor)c))color=c;if(color<0||dye>=0&&dye!=color)return null;dye=color;dyes+=s.Count;}
        }
        if(dye<0||quantity<=0||quantity>64||quantity!=dyes)return null;
        var cells=new CraftingIngredient[grid.SlotCount];int n=0;
        for(int i=0;i<grid.SlotCount;i++){var s=grid[i];if(!s.IsEmpty)cells[n++]=new(s.Item,s.Count);}
        return new(3,3,cells,new(ConcreteItem(dye),quantity),true);
    }
}
