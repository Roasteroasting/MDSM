using System;
using MDSM.Inventories;

namespace MDSM.Worlds;

public static class AdvancedProcessing
{
    public const double FurnaceWatts=2000,GlassKilnWatts=2500,CookerWatts=400;
    public const double MinimumWatts=400,MaximumSpeed=4;
    public static double MaximumWatts(BlockType block)=>Watts(block)*MaximumSpeed;
    public const double FurnaceSeconds=2.5,CookerSeconds=2;
    public static bool Machine(BlockType b)=>b is BlockType.ElectricFurnace or BlockType.ElectricGlassKiln or BlockType.ElectricCooker;
    public static double Watts(BlockType b)=>b==BlockType.ElectricFurnace?FurnaceWatts:b==BlockType.ElectricGlassKiln?GlassKilnWatts:CookerWatts;
    public static int Inputs(BlockType b)=>b==BlockType.ElectricFurnace?4:b==BlockType.ElectricGlassKiln?1:3;
    public static int Slots(BlockType b)=>b==BlockType.ElectricFurnace?8:b==BlockType.ElectricGlassKiln?2:6;
    public static int Choices(BlockType b)=>b==BlockType.ElectricFurnace?2:b==BlockType.ElectricGlassKiln?8:12;
    public static bool AvailableChoice(BlockType b,int choice)=>choice>=0&&choice<Choices(b)&&!(b==BlockType.ElectricGlassKiln&&choice==3);
    public static int NextChoice(BlockType b,int choice,int direction){do{choice=(choice+direction+Choices(b))%Choices(b);}while(!AvailableChoice(b,choice));return choice;}
    private static readonly string[] GlassNames={"GLASS SLABS","GLASS STAIRS","GLASS PANES","REMOVED PRODUCT","FLOWER VASE","GLASS DOOR","GLASS TRAPDOOR","GLASS RAILING"};
    private static readonly string[] FoodNames={"COOKED PORK","BAKED POTATO","ROASTED CARROT","FRIED EGG","VEGETABLE STEW","BUTTER","SCOTTISH SHORTBREAD","STEAK","COOKED CHICKEN","COOKED MUTTON","POTATO KNISH","MASHED POTATO BOWL"};
    public static string ProductName(BlockType b,int choice)=>(b==BlockType.ElectricGlassKiln?GlassNames:FoodNames)[choice];
    public static bool Input(BlockType b,ItemId item)
    {
        if(b==BlockType.ElectricFurnace)return item==Items.IronIngot||item==Items.Coal||item==IndustrialContent.SteelIngot
            ||item==DeepContent.MolybdenumIngot||item==Items.FromBlock(DeepContent.TungstenOre)||item==Items.FromBlock(DeepContent.HafniumOre)
            ||item==Items.FromBlock(BlockType.Gravel)||Smelting.Result(item,BlockType.Furnace)!=default;
        if(b==BlockType.ElectricGlassKiln)return Items.TryGetBlock(item,out var glass)&&GlassProcessing.BaseGlass(glass)>=0;
        return MeatContent.Raw(item)||item==CoastalContent.Milk||item==CoastalContent.Sugar||item==CoastalContent.Butter||item==PotatoContent.MashedPotatoes||item==PotatoContent.Bowl||item==Items.Wheat||item==Items.RawPorkchop||item==Items.Potato||item==Items.Carrot||item==Items.Egg||item==Items.CeramicPot;
    }
    public static bool IsElectricFurnaceOutput(ItemId item)
        => item==Items.FromBlock(StoneMaterials.Concrete)
            || item==IndustrialContent.SteelIngot
            || item==DeepContent.HardenedSteelIngot
            || item==DeepContent.TungstenCarbideIngot
            || item==DeepContent.TantalumHafniumCarbideIngot
            || Smelting.Output(item,BlockType.Furnace);
    public static ProcessingRecipe Recipe(BlockType block,int choice,ItemId input)
    {
        if(!AvailableChoice(block,choice))return default;
        if(block==BlockType.ElectricFurnace&&choice==1)return input==Items.FromBlock(BlockType.Sand)?new(input,4,Items.FromBlock(BlockType.Gravel),default,Items.FromBlock(StoneMaterials.Concrete),8,8,SecondAmount:4):default;
        if(block==BlockType.ElectricFurnace&&input==Items.IronIngot)return new(input,2,Items.Coal,default,IndustrialContent.SteelIngot,2,8);
        if(block==BlockType.ElectricFurnace&&input==IndustrialContent.SteelIngot)return new(input,1,DeepContent.MolybdenumIngot,default,DeepContent.HardenedSteelIngot,1,8);
        if(block==BlockType.ElectricFurnace&&input==Items.FromBlock(DeepContent.TungstenOre))return new(input,1,Items.Coal,default,DeepContent.TungstenCarbideIngot,1,10);
        if(block==BlockType.ElectricFurnace&&input==Items.FromBlock(DeepContent.HafniumOre))return new(input,1,Items.FromBlock(DeepContent.TantalumOre),Items.Coal,DeepContent.TantalumHafniumCarbideIngot,1,12);
        if(block==BlockType.ElectricFurnace)
            return new(input,1,default,default,Smelting.Result(input,BlockType.Furnace),1,FurnaceSeconds);
        if(block==BlockType.ElectricGlassKiln)
        {
            if(!Items.TryGetBlock(input,out var glass))return default;
            int color=GlassProcessing.BaseGlass(glass);if(color<0)return default;
            if(choice>=5){var shape=choice==5?GlassConstruction.Door:choice==6?GlassConstruction.Trapdoor:GlassConstruction.Railing;return new(input,choice==5?6:choice==6?4:3,default,default,GlassConstruction.Item(shape,color),choice==7?4:1,choice==5?8:6);}
            int amount=choice==1?3:choice==2?3:choice==4?2:1;
            int outputCount=choice==0?2:choice==1?4:choice==2?8:1;
            var output=choice==2?(color==0?BlockType.GlassPane:DyePalette.Glass((DyeColor)(color-1),true))
                :GlassProcessing.Block(choice==0?GlassProduct.Slab:choice==1?GlassProduct.Stairs:GlassProduct.Vase,color);
            return new(input,amount,default,default,Items.FromBlock(output),outputCount,choice==1?6:choice==4?5:4);
        }
        return choice switch
        {
            0=>new(Items.RawPorkchop,1,default,default,Items.CookedPorkchop,1,CookerSeconds),
            1=>new(Items.Potato,1,default,default,Items.BakedPotato,1,CookerSeconds),
            2=>new(Items.Carrot,1,default,default,Items.RoastedCarrot,1,CookerSeconds),
            3=>new(Items.Egg,1,default,default,Items.FriedEgg,1,CookerSeconds),
            4=>new(Items.Carrot,1,Items.Potato,Items.CeramicPot,Items.VegetableStew,1,4),
            5=>new(CoastalContent.Milk,1,default,default,CoastalContent.Butter,3,4,Remainder:Items.Bucket),
            6=>new(CoastalContent.Sugar,1,CoastalContent.Butter,Items.Wheat,CoastalContent.Shortbread,1,8,SecondAmount:2,VesselAmount:3),
            7=>new(MeatContent.RawBeef,1,default,default,MeatContent.Steak,1,CookerSeconds),
            8=>new(MeatContent.RawChicken,1,default,default,MeatContent.CookedChicken,1,CookerSeconds),
            9=>new(MeatContent.RawMutton,1,default,default,MeatContent.CookedMutton,1,CookerSeconds),
            10=>new(PotatoContent.MashedPotatoes,1,Items.Wheat,default,PotatoContent.PotatoKnish,1,4),
            11=>new(PotatoContent.MashedPotatoes,1,PotatoContent.Bowl,default,PotatoContent.CookedMashedPotatoes,1,3),
            _=>default
        };
    }
}

public readonly record struct ProcessingRecipe(ItemId Input,int Amount,ItemId Second,ItemId Vessel,ItemId Output,int Quantity,double Seconds,int SecondAmount=1,int VesselAmount=1,ItemId Remainder=default,int RemainderQuantity=1);
