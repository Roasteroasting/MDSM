using System;
using MDSM.Worlds;

namespace MDSM.Inventories;

public enum CreativeCategory { Search,ColoredBlocks,NaturalBlocks,BuildingBlocks,FunctionalBlocks,ElectricalBlocks,Tools,Combat,Food,Ingredients,Inventory }

public static class CreativeCategories
{
    public static readonly CreativeCategory[] Tabs=Enum.GetValues<CreativeCategory>();
    public static string Name(CreativeCategory tab)=>tab switch
    {
        CreativeCategory.ColoredBlocks=>"COLORED BLOCKS",CreativeCategory.NaturalBlocks=>"NATURAL BLOCKS",
        CreativeCategory.BuildingBlocks=>"BUILDING BLOCKS",CreativeCategory.FunctionalBlocks=>"FUNCTIONAL BLOCKS",
        CreativeCategory.ElectricalBlocks=>"ELECTRICAL BLOCKS",_=>tab.ToString().ToUpperInvariant()
    };
    public static ItemId Icon(CreativeCategory tab)=>tab switch
    {
        CreativeCategory.ColoredBlocks=>Items.FromBlock(BlockType.StainedGlassRed),
        CreativeCategory.NaturalBlocks=>Items.FromBlock(BlockType.Grass),
        CreativeCategory.BuildingBlocks=>Items.FromBlock(BlockType.WoodenPlanks),
        CreativeCategory.FunctionalBlocks=>Items.FromBlock(BlockType.CraftingTable),
        CreativeCategory.ElectricalBlocks=>Items.FromBlock(BlockType.SolarPanel),
        CreativeCategory.Tools=>Items.Tool(ToolTier.Iron,ToolKind.Pickaxe),
        CreativeCategory.Combat=>Items.Tool(ToolTier.Iron,ToolKind.Sword),
        CreativeCategory.Food=>Items.Apple,CreativeCategory.Ingredients=>Items.IronIngot,_=>default
    };
    public static CreativeCategory For(ItemId item)
    {
        if(!Items.IsDefined(item))throw new ArgumentException("Item has no Creative entry.",nameof(item));
        if(Items.TryGetBlock(item,out var industrial)&&IndustrialContent.Block(industrial))return industrial==IndustrialContent.SteelSupport?CreativeCategory.BuildingBlocks:CreativeCategory.ElectricalBlocks;
        if(Items.TryGetBlock(item,out var household)&&HouseholdElectrical.IsBlock(household))return CreativeCategory.ElectricalBlocks;
        if(GlassConstruction.Product(item,out _,out int glassColor))return glassColor>0?CreativeCategory.ColoredBlocks:CreativeCategory.BuildingBlocks;
        if(CoastalContent.Food(item)||MeatContent.Healing(item)>0)return CreativeCategory.Food;
        if(item==CoastalContent.Cane)return CreativeCategory.NaturalBlocks;
        if(StoneMaterials.ConcreteItem(item)&&StoneMaterials.Color(item)>=0)return CreativeCategory.ColoredBlocks;
        if(WoolMaterials.Item(item))return CreativeCategory.ColoredBlocks;
        if(Items.TryGetBlock(item,out var block))
        {
            if(block is >=BlockType.CopperWire and <=BlockType.ElectricCooker)return CreativeCategory.ElectricalBlocks;
            if(block==BlockType.WhiteWool||block is >=BlockType.StainedGlassWhite and <=BlockType.StainedPaneBlack
                ||GlassProcessing.IsGlass(block)&&GlassProcessing.ColorIndex(block)>0)return CreativeCategory.ColoredBlocks;
            if(GlassProcessing.IsGlass(block)||Blocks.GlassCube(block)||Blocks.GlassPane(block))return CreativeCategory.BuildingBlocks;
            if(Blocks.Flower(block)||block is BlockType.Grass or BlockType.Dirt or BlockType.Stone or BlockType.Sand or BlockType.Gravel
                or BlockType.Clay or BlockType.Bedrock or BlockType.WoodLog or BlockType.Leaves or BlockType.Sapling or BlockType.TallGrass
                or BlockType.Cactus or BlockType.DeadBush or BlockType.Obsidian or BlockType.MossyCobblestone or BlockType.Sandstone
                or BlockType.CoalOre or BlockType.IronOre or BlockType.DiamondOre or BlockType.CopperOre)return CreativeCategory.NaturalBlocks;
            if(WoodenTrapdoors.Is(block)||BlockEntities.HasState(block)||block is BlockType.CraftingTable or BlockType.MetalworkingBench or BlockType.Bed or BlockType.Torch
                or BlockType.Door or BlockType.FenceGate or BlockType.Sign)return CreativeCategory.FunctionalBlocks;
            return CreativeCategory.BuildingBlocks;
        }
        var definition=Items.Get(item);
        if(definition.Armor!=ArmorSlot.None||definition.Tool is ToolKind.Sword or ToolKind.Bow||item==Items.Arrow)return CreativeCategory.Combat;
        if(definition.Tool!=ToolKind.None||item==Items.Bucket||item==Items.WaterBucket||item==Items.LavaBucket||item==Items.Lead||item==Items.MortarAndPestle)return CreativeCategory.Tools;
        if(item==Items.RawPorkchop||item==Items.CookedPorkchop||item==Items.Apple||item==Items.Bread||item==Items.RottenFlesh
            ||item==Items.Carrot||item==Items.Potato||item==Items.BakedPotato||item==Items.RoastedCarrot||item==Items.FriedEgg||item==Items.VegetableStew)return CreativeCategory.Food;
        if(item==Items.Snowball)return CreativeCategory.Combat;
        return CreativeCategory.Ingredients;
    }
    public static bool Contains(CreativeCategory tab,ItemId item)=>tab==CreativeCategory.Search||tab!=CreativeCategory.Inventory&&For(item)==tab;
}
