using System.Globalization;
using System.Reflection;
using System.Text.Json;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;

if (args.Length != 1 || !File.Exists(Path.Combine(args[0], "MDSM.csproj")))
{
    Console.Error.WriteLine("Pass the MDSM project directory, for example: dotnet run --project Tools/WikiExport -- .");
    return 1;
}

string root = Path.GetFullPath(args[0]);
string wiki = Path.Combine(root, "Wiki");
Directory.CreateDirectory(Path.Combine(wiki, "assets"));
string Name(string raw) => raw.StartsWith("THC ", StringComparison.Ordinal)
    ? "THC " + CultureInfo.InvariantCulture.TextInfo.ToTitleCase(raw[4..].ToLowerInvariant())
    : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(raw.ToLowerInvariant());
var allBlocks = Enumerable.Range(0, Blocks.MaximumId + 1).Where(i=>i<190||i>206).Select(id => (BlockType)id).ToArray();
string BlockName(BlockType block)
{
    if (Water.IsWater(block) || Lava.IsLava(block))
    {
        string liquid = Lava.IsLava(block) ? "Lava" : "Water";
        string state = block.ToString()[liquid.Length..];
        return state=="Source" ? liquid + " Source" : liquid + (state.StartsWith("Flow") ? " Flow " + state[4..] : " Falling " + (state.Length==7 ? "0" : state[7..]));
    }
    if (Blocks.Crop(block)) return $"{Name(Blocks.Get(block).Name)} (Stage {Blocks.CropStage(block)+1})";
    if (WoodContent.IsDoorUpper(block)) return $"{Name(Blocks.Get(block).Name)} (Upper Half)";
    return block switch
    {
        BlockType.BedHead => "Bed (Head)",
        BlockType.DoubleTallGrassLower => "Double Tall Grass (Lower Half)",
        BlockType.DoubleTallGrassUpper => "Double Tall Grass (Upper Half)",
        _ => Name(Blocks.Get(block).Name)
    };
}

var tintMethod = typeof(Blocks).Assembly.GetType("MDSM.Worlds.DyePalette")?
    .GetMethod("Tint",BindingFlags.NonPublic|BindingFlags.Static)
    ?? throw new InvalidOperationException("Dye palette lookup changed.");
var blocks = allBlocks.Select(block =>
{
    var d = Blocks.Get(block);
    var mining = MiningRules.Profile(block);
    int tile = block == BlockType.Air ? -1 : d.FrontTile >= 0 ? d.FrontTile : d.TopTile >= 0 ? d.TopTile : d.SideTile;
    var tint = (Microsoft.Xna.Framework.Color)tintMethod.Invoke(null,new object[]{block})!;
    string glassProduct = block is >=BlockType.GlassSlab and <=BlockType.StainedDoubleGlassSlabBlack
        ? ((GlassProduct)(((int)block-(int)BlockType.GlassSlab)/17)).ToString() : null;
    return new {id=(int)block, key=Enum.IsDefined(block)?block.ToString():Name(d.Name).Replace(" ",""), name=BlockName(block), d.Solid,d.Opaque,d.Placeable, glassProduct,
        tint=tint==Microsoft.Xna.Framework.Color.White?null:$"#{tint.R:x2}{tint.G:x2}{tint.B:x2}",
        household=HouseholdElectrical.IsBlock(block), watts=HouseholdElectrical.Watts(block), shape=d.Shape.ToString(), tile, breakable=d.MiningSeconds>=0, tool=mining.Category switch
        {MiningCategory.Mineral=>"Pickaxe",MiningCategory.Earth=>"Shovel",MiningCategory.Wood=>"Axe",_=>""},
        tier=mining.Required.ToString(), falls=Blocks.Falls(block), stage=Blocks.Crop(block)?Blocks.CropStage(block)+1:0};
}).ToArray();
var items = Items.Obtainable.ToArray().Select(item =>
{
    bool construction=GlassConstruction.Product(item,out _,out int glassColor);
    bool concrete=StoneMaterials.ConcreteItem(item);int concreteColor=StoneMaterials.Color(item);
    ItemDefinition d = Items.Get(item);
    return new { id=(int)item.Value, name=Name(d.Name), d.StackLimit, d.Durability, d.Sprite,
        block=(WoolMaterials.Item(item)&&WoolMaterials.Color(item)>0||construction&&glassColor>0||concrete&&concreteColor>=0)?null:Items.TryGetBlock(item,out var block)?(int?)block:null,
        tile=concrete?127:construction?18:WoolMaterials.Item(item)?WoolMaterials.Tile(WoolMaterials.Color(item)):-1,
        glassConstruction=construction,
        tint=concrete&&concreteColor>=0?$"#{StoneMaterials.Tint(concreteColor).R:x2}{StoneMaterials.Tint(concreteColor).G:x2}{StoneMaterials.Tint(concreteColor).B:x2}":construction&&glassColor>0?$"#{GlassConstruction.Tint(glassColor).R:x2}{GlassConstruction.Tint(glassColor).G:x2}{GlassConstruction.Tint(glassColor).B:x2}":WoolMaterials.Item(item)&&WoolMaterials.Color(item)>0?$"#{WoolMaterials.Tint(WoolMaterials.Color(item)).R:x2}{WoolMaterials.Tint(WoolMaterials.Color(item)).G:x2}{WoolMaterials.Tint(WoolMaterials.Color(item)).B:x2}":null,
        material=concrete?"Concrete":WoolMaterials.Item(item)?WoolMaterials.Carpet(item)?"Carpet":"Wool":null,
        tool=d.Tool.ToString(), tier=d.Tier.ToString(), armor=d.Armor.ToString(), d.ArmorPoints, d.AttackDamage,
        lavaResistant=Items.LavaResistant(item) };
}).ToArray();

// Read the exact ingredient grid without changing the gameplay API.
var ingredientsField = typeof(ShapedRecipe).GetField("_ingredients", BindingFlags.NonPublic | BindingFlags.Instance)
    ?? throw new InvalidOperationException("Crafting ingredient layout changed.");
var recipes = CraftingRecipes.All.ToArray().Select((recipe,index) => new
{
    id=index+1, recipe.Width,recipe.Height, recipe.Shapeless, station=recipe.Station.ToString(),
    output=(int)recipe.Output.Item.Value, count=recipe.Output.Count,
    cells=((CraftingIngredient[])ingredientsField.GetValue(recipe)!).Select(cell=>new {id=(int)cell.Item.Value, count=cell.Count}).ToArray()
}).ToArray();
var smelting = Smelting.Recipes.Select(recipe => new {input=(int)recipe.Input.Value, output=(int)recipe.Output.Value,
    machines=allBlocks.Where(block=>Smelting.Machine(block) && Smelting.Result(recipe.Input,block)==recipe.Output
        || block==BlockType.ElectricFurnace && Smelting.Result(recipe.Input,BlockType.Furnace)==recipe.Output)
        .Select(block=>new {block=(int)block,seconds=block==BlockType.ElectricFurnace?AdvancedProcessing.FurnaceSeconds:Smelting.Seconds/Smelting.Speed(block),
            watts=block==BlockType.ElectricFurnace?AdvancedProcessing.FurnaceWatts:0d}).ToArray()
}).ToArray();
var processing = new List<object>();
foreach(var machine in new[]{BlockType.ElectricGlassKiln,BlockType.ElectricCooker})
foreach(int choice in Enumerable.Range(0,AdvancedProcessing.Choices(machine)).Where(c=>AdvancedProcessing.AvailableChoice(machine,c)))
{
    var inputs=machine==BlockType.ElectricGlassKiln
        ? Items.Obtainable.ToArray().Where(item=>AdvancedProcessing.Input(machine,item)).ToArray()
        : new[]{default(ItemId)};
    foreach(var input in inputs)
    {
        var recipe=AdvancedProcessing.Recipe(machine,choice,input);
        var ingredients=new[]{(recipe.Input,recipe.Amount),(recipe.Second,recipe.SecondAmount),(recipe.Vessel,recipe.VesselAmount)}
            .Where(i=>i.Item1!=default).Select(i=>new {id=(int)i.Item1.Value,count=i.Item2}).ToArray();
        processing.Add(new {block=(int)machine,choice,name=Name(AdvancedProcessing.ProductName(machine,choice)),
            ingredients,output=(int)recipe.Output.Value,count=recipe.Quantity,remainder=recipe.Remainder.Value,remainderCount=recipe.Remainder==default?0:recipe.RemainderQuantity,seconds=recipe.Seconds,watts=AdvancedProcessing.Watts(machine)});
        if(!Items.IsDefined(recipe.Output)||ingredients.Any(i=>!Items.IsDefined(new(i.id))))
            throw new InvalidOperationException("An electric recipe refers to an unknown item.");
    }
}
var steelRecipe=AdvancedProcessing.Recipe(BlockType.ElectricFurnace,0,Items.IronIngot);
processing.Add(new {block=(int)BlockType.ElectricFurnace,choice=0,name="Steel Ingots (Automatic)",
    ingredients=new[]{new {id=Items.IronIngot.Value,count=2},new {id=Items.Coal.Value,count=1}},
    output=steelRecipe.Output.Value,count=steelRecipe.Quantity,seconds=steelRecipe.Seconds,watts=AdvancedProcessing.FurnaceWatts});
var concreteRecipe=AdvancedProcessing.Recipe(BlockType.ElectricFurnace,1,Items.FromBlock(BlockType.Sand));
processing.Add(new {block=(int)BlockType.ElectricFurnace,choice=1,name="Concrete (Automatic)",
    ingredients=new[]{new {id=Items.FromBlock(BlockType.Sand).Value,count=4},new {id=Items.FromBlock(BlockType.Gravel).Value,count=4}},
    output=concreteRecipe.Output.Value,count=concreteRecipe.Quantity,seconds=concreteRecipe.Seconds,watts=AdvancedProcessing.FurnaceWatts});
foreach(var (input,label) in new[]{(IndustrialContent.SteelIngot,"Hardened Steel Ingot (Automatic)"),(Items.FromBlock(DeepContent.TungstenOre),"Tungsten Carbide Ingot (Automatic)"),(Items.FromBlock(DeepContent.HafniumOre),"Tantalum Hafnium Carbide Ingot (Automatic)")})
{
    var alloy=AdvancedProcessing.Recipe(BlockType.ElectricFurnace,0,input);
    var alloyIngredients=new[]{(alloy.Input,alloy.Amount),(alloy.Second,alloy.SecondAmount),(alloy.Vessel,alloy.VesselAmount)}
        .Where(i=>i.Item1!=default).Select(i=>new {id=i.Item1.Value,count=i.Item2}).ToArray();
    processing.Add(new {block=(int)BlockType.ElectricFurnace,choice=0,name=label,
        ingredients=alloyIngredients,output=alloy.Output.Value,count=alloy.Quantity,seconds=alloy.Seconds,watts=AdvancedProcessing.FurnaceWatts});
}
var electrical=new {wheelWatts=IndustrialBalance.WheelWatts,batteryCapacityWh=IndustrialBalance.Capacity,
    batteryChargeWatts=IndustrialBalance.BatteryChargeWatts,batteryDischargeWatts=IndustrialBalance.BatteryDischargeWatts,
    towerWatts=IndustrialBalance.TowerWatts,towerRadius=IndustrialBalance.TowerRadius,solarWatts=ElectricalBalance.SolarWatts,coalWatts=ElectricalBalance.CoalWatts,
    coalBurnSeconds=ElectricalBalance.CoalBurnSeconds,overcastMultiplier=ElectricalBalance.OvercastMultiplier,
    updateSeconds=ElectricalBalance.UpdateSeconds,switchMachineLimit=ElectricalBalance.SwitchMachineLimit,
    machines=allBlocks.Where(AdvancedProcessing.Machine).Select(block=>new {block=(int)block,watts=AdvancedProcessing.Watts(block),minimumWatts=AdvancedProcessing.MinimumWatts,maximumWatts=AdvancedProcessing.MaximumWatts(block),maximumSpeed=AdvancedProcessing.MaximumSpeed,
        inputs=AdvancedProcessing.Inputs(block),outputs=AdvancedProcessing.Slots(block)-AdvancedProcessing.Inputs(block)}).ToArray()};
var fuels = Items.Obtainable.ToArray().Where(item=>Smelting.Fuel(item)>0)
    .Select(item=>new {id=(int)item.Value, seconds=Smelting.Fuel(item)}).ToArray();
var mobs = Enum.GetValues<MobSpecies>().Select(species =>
{
    var mob=MobDefinitions.Get(species);
    return new {id=(int)species, name=species.ToString(), health=mob.MaximumHealth, speed=mob.WalkSpeed,
        drop=(int)mob.Drop.Value, mob.MaximumDrop, meatDrop=MeatContent.Drop(species)==default?(int?)null:MeatContent.Drop(species).Value, maximumMeatDrop=MeatContent.Drop(species)==default?0:2, hostile=MobDefinitions.IsHostile(species)};
}).ToArray();
var itemIds = items.Select(item=>item.id).ToHashSet();
if (recipes.Any(r=>!itemIds.Contains(r.output)||r.cells.Any(c=>c.id!=0&&!itemIds.Contains(c.id)))
    || smelting.Any(r=>r.machines.Length==0||!itemIds.Contains(r.input)||!itemIds.Contains(r.output))
    || mobs.Any(m=>(m.drop!=0&&!itemIds.Contains(m.drop))||m.meatDrop.HasValue&&!itemIds.Contains(m.meatDrop.Value)))
    throw new InvalidOperationException("A wiki recipe or mob drop refers to an unknown item.");

var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
File.WriteAllText(Path.Combine(wiki,"data.js"), "globalThis.MDSM_WIKI = " +
    JsonSerializer.Serialize(new {blocks,items,recipes,smelting,processing,electrical,fuels,mobs},options) + ";\n");
foreach(var (source,target) in new[] {("Blocks/terrain.png","terrain.png"),("Blocks/terrain-2.png","terrain-2.png"),("Items/items.png","items.png"),("Items/items-2.png","items-2.png"),("UI/Panorama/0.png","world.png"),("Blocks/water.png","water.png")})
    File.Copy(Path.Combine(root,"Content",source), Path.Combine(wiki,"assets",target), true);
Console.WriteLine($"Exported {blocks.Length} block IDs, {items.Length} inventory entries, {recipes.Length} crafting recipes, {smelting.Length} smelting recipes and {processing.Count} electric processing recipes.");
return 0;
