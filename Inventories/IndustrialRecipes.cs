using System;
using System.Collections.Generic;
using MDSM.Worlds;

namespace MDSM.Inventories;

internal static class IndustrialRecipes
{
    internal static void AddTo(List<ShapedRecipe> recipes)
    {
        void Shape(int width,int height,ItemId result,int quantity,CraftingStation station,params ItemId[] cells)
        {
            var ingredients=Array.ConvertAll(cells,item=>item==default ? default : new CraftingIngredient(item));
            recipes.Add(new(width,height,ingredients,new(result,quantity),station:station));
        }
        void Grind(ItemId result,ItemId input)
            =>recipes.Add(new(1,1,new[]{new CraftingIngredient(input)},new(result,1),
                shapeless:true,station:CraftingStation.Mortar));
        void Blend(DyeColor result,DyeColor first,DyeColor second)
            =>recipes.Add(new(2,1,new[]{new CraftingIngredient(Items.Dye(first)),new CraftingIngredient(Items.Dye(second))},
                new(Items.Dye(result),2),shapeless:true,station:CraftingStation.Mortar));

        Shape(2,2,GlassConstruction.Cutter,1,CraftingStation.Standard,Items.IronIngot,default,default,Items.CopperIngot);
        var bulb=Items.FromBlock(HouseholdElectrical.Bulb);var fixtureIron=Items.IronIngot;var fixtureCopper=Items.CopperIngot;var fixtureGlass=Items.FromBlock(BlockType.Glass);
        Shape(2,2,bulb,2,CraftingStation.Standard,fixtureGlass,fixtureGlass,fixtureCopper,Items.CopperWire);
        Shape(3,2,Items.FromBlock(HouseholdElectrical.WallLamp),1,CraftingStation.Standard,fixtureIron,fixtureIron,default,fixtureIron,bulb,Items.CopperWire);
        Shape(3,2,Items.FromBlock(HouseholdElectrical.CeilingLamp),1,CraftingStation.Standard,fixtureIron,fixtureIron,fixtureIron,fixtureGlass,bulb,fixtureGlass);
        Shape(3,3,Items.FromBlock(HouseholdElectrical.Lantern),1,CraftingStation.Standard,default,fixtureIron,default,fixtureIron,bulb,fixtureIron,default,fixtureIron,default);
        Shape(2,2,Items.FromBlock(HouseholdElectrical.Outlet),2,CraftingStation.Standard,Items.CeramicPot,fixtureCopper,fixtureIron,Items.CopperWire);
        Shape(2,1,Items.FromBlock(HouseholdElectrical.Cable),8,CraftingStation.Standard,Items.CopperWire,Items.FromBlock(BlockType.WhiteWool));
        Shape(2,2,Items.FromBlock(HouseholdElectrical.LightSwitch),2,CraftingStation.Standard,fixtureCopper,fixtureIron,Items.CeramicPot,Items.CopperWire);
        ItemId bricks=Items.FromBlock(BlockType.BrickBlock), planks=Items.FromBlock(BlockType.WoodenPlanks);
        void ShapeAnyPlanks(int width,int height,ItemId result,int quantity,CraftingStation station,params ItemId[] cells)
        {
            var ingredients=Array.ConvertAll(cells,item=>item==default ? default : new CraftingIngredient(item,AnyPlanks:item==planks));
            recipes.Add(new(width,height,ingredients,new(result,quantity),station:station));
        }
        Shape(3,2,Items.FromBlock(WoodenTrapdoors.Block),2,CraftingStation.Standard,planks,planks,planks,planks,planks,planks);
        ShapeAnyPlanks(3,2,MDSM.Entities.BoatContent.WoodenBoat,1,CraftingStation.Standard,planks,default,planks,planks,planks,planks);
        ShapeAnyPlanks(3,2,PotatoContent.Bowl,3,CraftingStation.Standard,planks,default,planks,default,planks,default);
        Shape(2,2,bricks,1,CraftingStation.Standard,Items.Brick,Items.Brick,Items.Brick,Items.Brick);
        Shape(3,3,Items.FromBlock(BlockType.BrickKiln),1,CraftingStation.Standard,
            bricks,bricks,bricks,bricks,default,bricks,bricks,bricks,bricks);
        ShapeAnyPlanks(3,2,Items.FromBlock(BlockType.MetalworkingBench),1,CraftingStation.Standard,
            Items.IronIngot,Items.FromBlock(BlockType.CraftingTable),Items.IronIngot,planks,planks,planks);
        Shape(3,2,Items.MortarAndPestle,1,CraftingStation.Standard,
            Items.Brick,default,Items.Brick,default,Items.Brick,default);
        Shape(3,2,Items.UnfiredPot,1,CraftingStation.Standard,
            Items.ClayBall,default,Items.ClayBall,default,Items.ClayBall,default);
        var copper=Items.FromBlock(BlockType.CopperBlock);
        var ingots=new ItemId[9];
        Array.Fill(ingots,Items.CopperIngot);
        Shape(3,3,copper,1,CraftingStation.Standard,ingots);
        Shape(1,1,Items.CopperIngot,9,CraftingStation.Standard,copper);
        foreach(var (block,material) in new[]{(MaterialBlocks.Iron,Items.IronIngot),(MaterialBlocks.Coal,Items.Coal),(MaterialBlocks.Diamond,Items.Diamond)}){
            var compressed=Items.FromBlock(block);var materials=new ItemId[9];Array.Fill(materials,material);
            Shape(3,3,compressed,1,CraftingStation.Standard,materials);
            Shape(1,1,material,9,CraftingStation.Standard,compressed);
        }
        Shape(3,1,Items.CopperWire,6,CraftingStation.Metalworking,Items.CopperIngot,Items.CopperIngot,Items.CopperIngot);

        ItemId iron=Items.IronIngot, wire=Items.CopperWire, glass=Items.FromBlock(BlockType.Glass);
        var steel=IndustrialContent.SteelIngot;var girder=Items.FromBlock(IndustrialContent.SteelSupport);
        ShapeAnyPlanks(3,3,Items.FromBlock(IndustrialContent.Axle),1,CraftingStation.Standard,planks,iron,planks,planks,wire,planks,planks,iron,planks);
        Shape(3,3,Items.FromBlock(IndustrialContent.Battery),1,CraftingStation.Metalworking,iron,wire,iron,Items.CopperIngot,Items.CeramicPot,Items.CopperIngot,iron,Items.Coal,iron);
        Shape(3,2,Items.FromBlock(IndustrialContent.BatteryPanel),1,CraftingStation.Metalworking,iron,Items.FromBlock(BlockType.OutputPanel),iron,wire,Items.CopperIngot,wire);
        Shape(3,2,girder,4,CraftingStation.Metalworking,steel,default,steel,steel,steel,steel);
        Shape(3,3,Items.FromBlock(IndustrialContent.TowerBase),1,CraftingStation.Metalworking,steel,girder,steel,wire,Items.FromBlock(BlockType.OutputPanel),wire,steel,girder,steel);
        Shape(3,3,Items.FromBlock(IndustrialContent.ArcLamp),1,CraftingStation.Metalworking,steel,glass,steel,Items.Coal,Items.CeramicPot,Items.Coal,steel,wire,steel);
        Shape(3,3,Items.FromBlock(BlockType.SolarPanel),1,CraftingStation.Metalworking,
            glass,glass,glass,Items.Dye(DyeColor.Black),Items.CopperIngot,Items.Dye(DyeColor.Black),iron,wire,iron);
        Shape(3,3,Items.FromBlock(BlockType.CoalGenerator),1,CraftingStation.Metalworking,
            iron,iron,iron,wire,Items.FromBlock(BlockType.Furnace),wire,iron,Items.CopperIngot,iron);
        Shape(3,2,Items.FromBlock(BlockType.AccessPanel),1,CraftingStation.Metalworking,
            iron,glass,iron,wire,Items.CopperIngot,wire);
        Shape(3,2,Items.FromBlock(BlockType.OutputPanel),1,CraftingStation.Metalworking,
            iron,wire,iron,wire,Items.CopperIngot,wire);
        Shape(3,2,Items.FromBlock(BlockType.PowerSwitch),1,CraftingStation.Metalworking,
            iron,Items.Stick,iron,wire,Items.CopperIngot,wire);

        Shape(3,3,Items.FromBlock(BlockType.ElectricFurnace),1,CraftingStation.Metalworking,
            iron,Items.CeramicPot,iron,wire,Items.FromBlock(BlockType.Furnace),wire,iron,Items.CopperIngot,iron);
        Shape(3,3,Items.FromBlock(BlockType.ElectricGlassKiln),1,CraftingStation.Metalworking,
            iron,glass,iron,wire,Items.FromBlock(BlockType.BrickKiln),wire,Items.Brick,Items.CopperIngot,Items.Brick);
        Shape(3,3,Items.FromBlock(BlockType.ElectricCooker),1,CraftingStation.Metalworking,
            iron,Items.CeramicPot,iron,wire,Items.FromBlock(BlockType.Smoker),wire,iron,Items.CopperIngot,iron);
        ItemId sand=Items.FromBlock(BlockType.Sand), gravel=Items.FromBlock(BlockType.Gravel);
        Shape(3,3,MDSM.Entities.TntContent.Item,4,CraftingStation.Metalworking,
            gravel,sand,gravel,
            sand,PowderContent.Gunpowder,sand,
            gravel,sand,gravel);
        // Wildlife, Paper, Nametag, Pelts, Rugs, Boots, Copper Nuggets & Marsh Lantern
        Shape(3,1,WildlifeContent.Paper,3,CraftingStation.Standard,CoastalContent.Cane,CoastalContent.Cane,CoastalContent.Cane);
        recipes.Add(new(2,1,new[]{new CraftingIngredient(Items.IronIngot),new CraftingIngredient(WildlifeContent.Paper)},new(WildlifeContent.Nametag,1),shapeless:true,station:CraftingStation.Standard));
        ShapeAnyPlanks(3,1,WildlifeContent.AntlerTrophyItem,1,CraftingStation.Standard,WildlifeContent.DeerAntler,planks,WildlifeContent.DeerAntler);
        recipes.Add(new(1,1,new[]{new CraftingIngredient(WildlifeContent.DeerAntler)},new(WildlifeContent.BoneMeal,3),shapeless:false,station:CraftingStation.Standard));
        recipes.Add(new(1,1,new[]{new CraftingIngredient(Items.Bone)},new(WildlifeContent.BoneMeal,3),shapeless:false,station:CraftingStation.Standard));
        recipes.Add(new(1,1,new[]{new CraftingIngredient(WildlifeContent.DeerAntler)},new(WildlifeContent.BoneMeal,4),shapeless:false,station:CraftingStation.Mortar));
        Shape(2,1,Items.FromBlock(WildlifeContent.BearskinRug),1,CraftingStation.Standard,WildlifeContent.BearPelt,WildlifeContent.BearPelt);
        Shape(2,1,Items.FromBlock(WildlifeContent.FoxskinRug),1,CraftingStation.Standard,WildlifeContent.FoxPelt,WildlifeContent.FoxPelt);
        Shape(2,1,Items.FromBlock(WildlifeContent.WolfskinRug),1,CraftingStation.Standard,WildlifeContent.WolfPelt,WildlifeContent.WolfPelt);
        Shape(2,1,Items.FromBlock(WildlifeContent.CoyoteskinRug),1,CraftingStation.Standard,WildlifeContent.CoyotePelt,WildlifeContent.CoyotePelt);
        Shape(2,1,Items.FromBlock(WildlifeContent.TigerskinRug),1,CraftingStation.Standard,WildlifeContent.TigerPelt,WildlifeContent.TigerPelt);
        recipes.Add(new(1,1,new[]{new CraftingIngredient(WildlifeContent.BearPelt)},new(Items.Leather,2),shapeless:false,station:CraftingStation.Standard));
        recipes.Add(new(1,1,new[]{new CraftingIngredient(WildlifeContent.TigerPelt)},new(Items.Leather,2),shapeless:false,station:CraftingStation.Standard));
        recipes.Add(new(1,1,new[]{new CraftingIngredient(WildlifeContent.RabbitPelt)},new(Items.Leather,1),shapeless:false,station:CraftingStation.Standard));
        recipes.Add(new(1,1,new[]{new CraftingIngredient(WildlifeContent.TigerFang)},new(WildlifeContent.BoneMeal,2),shapeless:false,station:CraftingStation.Standard));
        recipes.Add(new(1,1,new[]{new CraftingIngredient(WildlifeContent.TigerFang)},new(WildlifeContent.BoneMeal,3),shapeless:false,station:CraftingStation.Mortar));
        recipes.Add(new(1,1,new[]{new CraftingIngredient(WildlifeContent.CrimsonFeather)},new(Items.Dye(DyeColor.Red),1),shapeless:false,station:CraftingStation.Standard));
        Shape(3,2,WildlifeContent.FurBoots,1,CraftingStation.Standard,WildlifeContent.RabbitPelt,default,WildlifeContent.RabbitPelt,Items.Leather,default,Items.Leather);
        recipes.Add(new(1,1,new[]{new CraftingIngredient(WildlifeContent.WolfPelt)},new(Items.Leather,2),shapeless:false,station:CraftingStation.Standard));
        recipes.Add(new(1,1,new[]{new CraftingIngredient(WildlifeContent.CoyotePelt)},new(Items.Leather,2),shapeless:false,station:CraftingStation.Standard));
        Shape(3,2,WildlifeContent.FurBoots,1,CraftingStation.Standard,WildlifeContent.BearPelt,default,WildlifeContent.BearPelt,Items.Leather,default,Items.Leather);
        Shape(3,2,WildlifeContent.FurBoots,1,CraftingStation.Standard,WildlifeContent.WolfPelt,default,WildlifeContent.WolfPelt,Items.Leather,default,Items.Leather);
        Shape(3,3,WildlifeContent.FurCoat,1,CraftingStation.Standard,WildlifeContent.BearPelt,default,WildlifeContent.BearPelt,WildlifeContent.BearPelt,WildlifeContent.BearPelt,WildlifeContent.BearPelt,WildlifeContent.BearPelt,WildlifeContent.BearPelt,WildlifeContent.BearPelt);
        Shape(3,3,WildlifeContent.FurCoat,1,CraftingStation.Standard,WildlifeContent.WolfPelt,default,WildlifeContent.WolfPelt,WildlifeContent.WolfPelt,WildlifeContent.WolfPelt,WildlifeContent.WolfPelt,WildlifeContent.WolfPelt,WildlifeContent.WolfPelt,WildlifeContent.WolfPelt);
        Shape(3,2,WildlifeContent.DesertBoots,1,CraftingStation.Standard,WildlifeContent.FoxPelt,default,WildlifeContent.FoxPelt,Items.Leather,default,Items.Leather);
        Shape(3,3,Items.Lead,2,CraftingStation.Standard,Items.String,Items.String,default,Items.String,WildlifeContent.MarshSlime,default,default,default,Items.String);
        Shape(2,2,Items.FromBlock(WildlifeContent.MarshLantern),1,CraftingStation.Standard,WildlifeContent.MarshSlime,Items.FromBlock(BlockType.Torch),Items.Stick,Items.Stick);
        var nuggets=new ItemId[9];Array.Fill(nuggets,WildlifeContent.CopperNugget);
        Shape(3,3,Items.CopperIngot,1,CraftingStation.Standard,nuggets);
        Shape(1,1,WildlifeContent.CopperNugget,9,CraftingStation.Standard,Items.CopperIngot);
        foreach(var (nugget,ingot) in new[]
        {
            (WildlifeContent.IronNugget,Items.IronIngot),
            (WildlifeContent.DiamondNugget,Items.Diamond),
            (WildlifeContent.TungstenNugget,DeepContent.TungstenCarbideIngot)
        })
        {
            var pack=new ItemId[9];Array.Fill(pack,nugget);
            Shape(3,3,ingot,1,CraftingStation.Standard,pack);
            Shape(1,1,nugget,9,CraftingStation.Standard,ingot);
        }
        foreach(var shape in new[]{GlassConstruction.Door,GlassConstruction.Trapdoor,GlassConstruction.Railing})foreach(DyeColor dye in Enum.GetValues<DyeColor>()){var clear=GlassConstruction.Item(shape,0);Shape(3,3,GlassConstruction.Item(shape,(int)dye+1),8,CraftingStation.Standard,clear,clear,clear,clear,Items.Dye(dye),clear,clear,clear,clear);}
        foreach(GlassProduct product in new[]{GlassProduct.Slab,GlassProduct.Stairs,GlassProduct.Vase})
        foreach(DyeColor color in Enum.GetValues<DyeColor>())
        {
            var clear=Items.FromBlock(GlassProcessing.Block(product));var dyed=Items.FromBlock(GlassProcessing.Block(product,(int)color+1));
            Shape(3,3,dyed,8,CraftingStation.Standard,clear,clear,clear,clear,Items.Dye(color),clear,clear,clear,clear);
        }

        foreach(var (block,color) in new[]
        {
            (BlockType.RedFlower,DyeColor.Red),(BlockType.YellowFlower,DyeColor.Yellow),
            (BlockType.Violet,DyeColor.Purple),(BlockType.Peony,DyeColor.Pink),
            (BlockType.Cornflower,DyeColor.Blue),(BlockType.Daisy,DyeColor.White),
            (BlockType.Marigold,DyeColor.Orange),(BlockType.Cactus,DyeColor.Green),
            (DesertFloraContent.DesertMarigold,DyeColor.Yellow),(DesertFloraContent.Brittlebush,DyeColor.Yellow),
            (DesertFloraContent.PricklyPear,DyeColor.Green)
        }) Grind(Items.Dye(color),Items.FromBlock(block));
        Grind(Items.Dye(DyeColor.Magenta),DesertFloraContent.Tuna);
        Grind(Items.Dye(DyeColor.Black),Items.Charcoal);
        recipes.Add(new(1,1,new[]{new CraftingIngredient(Items.Flint)},new(PowderContent.FlintDust,3),
            shapeless:true,station:CraftingStation.Mortar));
        recipes.Add(new(2,1,new[]{new CraftingIngredient(Items.Charcoal),new CraftingIngredient(PowderContent.FlintDust)},
            new(PowderContent.Gunpowder,3),shapeless:true,station:CraftingStation.Mortar));
        Grind(PotatoContent.MashedPotatoes,Items.Potato);
        Blend(DyeColor.Cyan,DyeColor.Blue,DyeColor.Green);
        Blend(DyeColor.Lime,DyeColor.Green,DyeColor.White);
        Blend(DyeColor.LightBlue,DyeColor.Blue,DyeColor.White);
        Blend(DyeColor.Magenta,DyeColor.Purple,DyeColor.Pink);
        Blend(DyeColor.Gray,DyeColor.Black,DyeColor.White);
        Blend(DyeColor.LightGray,DyeColor.Gray,DyeColor.White);
        Blend(DyeColor.Brown,DyeColor.Red,DyeColor.Green);

        foreach(DyeColor color in Enum.GetValues<DyeColor>())
        {
            ItemId stainedGlass=Items.FromBlock(DyePalette.Glass(color));
            ItemId stainedPane=Items.FromBlock(DyePalette.Glass(color,true));
            Stain(BlockType.Glass,stainedGlass);
            Stain(BlockType.GlassPane,stainedPane);
            Shape(3,2,stainedPane,16,CraftingStation.Standard,
                stainedGlass,stainedGlass,stainedGlass,stainedGlass,stainedGlass,stainedGlass);

            void Stain(BlockType clearBlock,ItemId output)
            {
                ItemId glass=Items.FromBlock(clearBlock);
                Shape(3,3,output,8,CraftingStation.Standard,
                    glass,glass,glass,glass,Items.Dye(color),glass,glass,glass,glass);
            }
        }
    }
}
