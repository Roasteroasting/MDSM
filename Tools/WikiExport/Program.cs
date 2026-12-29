using System.Globalization;
using System.Reflection;
using System.Text.Json;
using MDSM.ContentModel;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Worlds.Generation;
using MDSM.Worlds.Generation.Structures;

if (args.Length != 1 || !File.Exists(Path.Combine(args[0], "MDSM.csproj")))
{
    Console.Error.WriteLine("Pass the MDSM project directory, for example: dotnet run --project Tools/WikiExport -- .");
    return 1;
}

string root = Path.GetFullPath(args[0]);
string wiki = Path.Combine(root, "Wiki");
Directory.CreateDirectory(Path.Combine(wiki, "assets"));

static string Name(string raw) => raw.StartsWith("THC ", StringComparison.Ordinal)
    ? "THC " + CultureInfo.InvariantCulture.TextInfo.ToTitleCase(raw[4..].ToLowerInvariant())
    : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(raw.ToLowerInvariant());

static string PrettyMobName(MobSpecies species)
{
    if (species == MobSpecies.Fairy) return "Willow Fen Fairy";
    string s = species.ToString();
    var sb = new System.Text.StringBuilder(s.Length + 4);
    for (int i = 0; i < s.Length; i++)
    {
        if (i > 0 && char.IsUpper(s[i]) && !char.IsUpper(s[i - 1])) sb.Append(' ');
        sb.Append(s[i]);
    }
    return sb.ToString();
}

var allBlocks = Enumerable.Range(0, Blocks.MaximumId + 1).Where(i => i < 190 || i > 206).Select(id => (BlockType)id).ToArray();
string BlockName(BlockType block)
{
    if (Water.IsWater(block) || Lava.IsLava(block))
    {
        string liquid = Lava.IsLava(block) ? "Lava" : "Water";
        string state = block.ToString()[liquid.Length..];
        return state == "Source" ? liquid + " Source" : liquid + (state.StartsWith("Flow") ? " Flow " + state[4..] : " Falling " + (state.Length == 7 ? "0" : state[7..]));
    }
    if (Blocks.Crop(block)) return $"{Name(Blocks.Get(block).Name)} (Stage {Blocks.CropStage(block) + 1})";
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
    .GetMethod("Tint", BindingFlags.NonPublic | BindingFlags.Static)
    ?? throw new InvalidOperationException("Dye palette lookup changed.");

var blocks = allBlocks.Select(block =>
{
    var d = Blocks.Get(block);
    var mining = MiningRules.Profile(block);
    var traits = RuntimeContent.Traits(block);
    int tile = block == BlockType.Air ? -1 : d.FrontTile >= 0 ? d.FrontTile : d.TopTile >= 0 ? d.TopTile : d.SideTile;
    var tint = (Microsoft.Xna.Framework.Color)tintMethod.Invoke(null, new object[] { block })!;
    string glassProduct = block is >= BlockType.GlassSlab and <= BlockType.StainedDoubleGlassSlabBlack
        ? ((GlassProduct)(((int)block - (int)BlockType.GlassSlab) / 17)).ToString() : null;
    bool breakable = d.MiningSeconds >= 0 || block == BlockType.Bedrock;
    string toolLabel = block == BlockType.Bedrock ? "Pickaxe" : mining.Category switch
    {
        MiningCategory.Mineral => "Pickaxe",
        MiningCategory.Earth => "Shovel",
        MiningCategory.Wood => "Axe",
        _ => ""
    };
    string tierLabel = block == BlockType.Bedrock ? "TantalumHafniumCarbide" : mining.Required.ToString();
    return new
    {
        id = (int)block,
        key = Enum.IsDefined(block) ? block.ToString() : Name(d.Name).Replace(" ", ""),
        contentKey = RuntimeContent.Key(block).Value,
        name = BlockName(block),
        d.Solid,
        d.Opaque,
        d.Placeable,
        glassProduct,
        tint = tint == Microsoft.Xna.Framework.Color.White ? null : $"#{tint.R:x2}{tint.G:x2}{tint.B:x2}",
        household = HouseholdElectrical.IsBlock(block),
        watts = HouseholdElectrical.Watts(block),
        shape = d.Shape.ToString(),
        tile,
        breakable,
        miningSeconds = d.MiningSeconds,
        tool = toolLabel,
        tier = tierLabel,
        sound = traits.Sound?.ToString() ?? "",
        falls = Blocks.Falls(block),
        stage = Blocks.Crop(block) ? Blocks.CropStage(block) + 1 : 0,
        isDeepOre = DeepContent.IsDeepOre(block),
        isHostRock = RockContent.IsNaturalHostRock(block)
    };
}).ToArray();

var items = Items.Obtainable.ToArray().Select(item =>
{
    bool construction = GlassConstruction.Product(item, out _, out int glassColor);
    bool concrete = StoneMaterials.ConcreteItem(item);
    int concreteColor = StoneMaterials.Color(item);
    ItemDefinition d = Items.Get(item);
    return new
    {
        id = (int)item.Value,
        contentKey = RuntimeContent.Key(item).Value,
        name = Name(d.Name),
        category = CreativeCategories.For(item).ToString(),
        d.StackLimit,
        d.Durability,
        d.Sprite,
        block = (WoolMaterials.Item(item) && WoolMaterials.Color(item) > 0 || construction && glassColor > 0 || concrete && concreteColor >= 0) ? null : Items.TryGetBlock(item, out var block) ? (int?)block : null,
        tile = concrete ? 127 : construction ? 18 : WoolMaterials.Item(item) ? WoolMaterials.Tile(WoolMaterials.Color(item)) : -1,
        glassConstruction = construction,
        tint = concrete && concreteColor >= 0 ? $"#{StoneMaterials.Tint(concreteColor).R:x2}{StoneMaterials.Tint(concreteColor).G:x2}{StoneMaterials.Tint(concreteColor).B:x2}" : construction && glassColor > 0 ? $"#{GlassConstruction.Tint(glassColor).R:x2}{GlassConstruction.Tint(glassColor).G:x2}{GlassConstruction.Tint(glassColor).B:x2}" : WoolMaterials.Item(item) && WoolMaterials.Color(item) > 0 ? $"#{WoolMaterials.Tint(WoolMaterials.Color(item)).R:x2}{WoolMaterials.Tint(WoolMaterials.Color(item)).G:x2}{WoolMaterials.Tint(WoolMaterials.Color(item)).B:x2}" : null,
        material = concrete ? "Concrete" : WoolMaterials.Item(item) ? WoolMaterials.Carpet(item) ? "Carpet" : "Wool" : null,
        tool = d.Tool.ToString(),
        tier = d.Tier.ToString(),
        armor = d.Armor.ToString(),
        d.ArmorPoints,
        d.AttackDamage,
        miningSpeed = d.Efficiency,
        attackCooldown = d.AttackCooldown,
        heatTier = d.HeatTier.ToString(),
        heatTierRank = (int)d.HeatTier,
        heatProof = DepthHeatSystem.IsHeatProofItem(new ItemStack(item, 1)),
        foodHealing = d.FoodHealing,
        foodContainer = d.FoodContainer.Value,
        movementSpeedBonus = d.MovementSpeedBonus,
        setFallDamageImmune = d.SetFallDamageImmune,
        igniteSeconds = d.IgniteSeconds,
        lavaResistant = Items.LavaResistant(item)
    };
}).ToArray();

// Read the exact ingredient grid without changing the gameplay API.
var ingredientsField = typeof(ShapedRecipe).GetField("_ingredients", BindingFlags.NonPublic | BindingFlags.Instance)
    ?? throw new InvalidOperationException("Crafting ingredient layout changed.");
var recipes = CraftingRecipes.All.ToArray().Select((recipe, index) => new
{
    id = index + 1,
    recipe.Width,
    recipe.Height,
    recipe.Shapeless,
    station = recipe.Station.ToString(),
    output = (int)recipe.Output.Item.Value,
    count = recipe.Output.Count,
    cells = ((CraftingIngredient[])ingredientsField.GetValue(recipe)!).Select(cell => new
    {
        id = (int)cell.Item.Value,
        count = cell.Count,
        tag = cell.AnyPlanks ? "AnyPlanks" : cell.AnyLog ? "AnyLog" : cell.AnyFeather ? "AnyFeather" : cell.AnyStone ? "AnyStone" : null
    }).ToArray()
}).ToArray();

var smelting = Smelting.Recipes.Select(recipe => new
{
    input = (int)recipe.Input.Value,
    output = (int)recipe.Output.Value,
    machines = allBlocks.Where(block => Smelting.Machine(block) && Smelting.Result(recipe.Input, block) == recipe.Output
        || block == BlockType.ElectricFurnace && Smelting.Result(recipe.Input, BlockType.Furnace) == recipe.Output)
        .Select(block => new
        {
            block = (int)block,
            seconds = block == BlockType.ElectricFurnace ? AdvancedProcessing.FurnaceSeconds : Smelting.Seconds / Smelting.Speed(block),
            watts = block == BlockType.ElectricFurnace ? AdvancedProcessing.FurnaceWatts : 0d
        }).ToArray()
}).ToArray();

var processing = new List<object>();
foreach (var machine in new[] { BlockType.ElectricGlassKiln, BlockType.ElectricCooker })
foreach (int choice in Enumerable.Range(0, AdvancedProcessing.Choices(machine)).Where(c => AdvancedProcessing.AvailableChoice(machine, c)))
{
    var inputs = machine == BlockType.ElectricGlassKiln
        ? Items.Obtainable.ToArray().Where(item => AdvancedProcessing.Input(machine, item)).ToArray()
        : new[] { default(ItemId) };
    foreach (var input in inputs)
    {
        var recipe = AdvancedProcessing.Recipe(machine, choice, input);
        var ingredients = new[] { (recipe.Input, recipe.Amount), (recipe.Second, recipe.SecondAmount), (recipe.Vessel, recipe.VesselAmount) }
            .Where(i => i.Item1 != default).Select(i => new { id = (int)i.Item1.Value, count = i.Item2 }).ToArray();
        processing.Add(new
        {
            block = (int)machine,
            choice,
            name = Name(AdvancedProcessing.ProductName(machine, choice)),
            ingredients,
            output = (int)recipe.Output.Value,
            count = recipe.Quantity,
            remainder = recipe.Remainder.Value,
            remainderCount = recipe.Remainder == default ? 0 : recipe.RemainderQuantity,
            seconds = recipe.Seconds,
            watts = AdvancedProcessing.Watts(machine)
        });
        if (!Items.IsDefined(recipe.Output) || ingredients.Any(i => !Items.IsDefined(new(i.id))))
            throw new InvalidOperationException("An electric recipe refers to an unknown item.");
    }
}

var steelRecipe = AdvancedProcessing.Recipe(BlockType.ElectricFurnace, 0, Items.IronIngot);
processing.Add(new
{
    block = (int)BlockType.ElectricFurnace,
    choice = 0,
    name = "Steel Ingots (Automatic)",
    ingredients = new[] { new { id = Items.IronIngot.Value, count = 2 }, new { id = Items.Coal.Value, count = 1 } },
    output = steelRecipe.Output.Value,
    count = steelRecipe.Quantity,
    seconds = steelRecipe.Seconds,
    watts = AdvancedProcessing.FurnaceWatts
});
var concreteRecipe = AdvancedProcessing.Recipe(BlockType.ElectricFurnace, 1, Items.FromBlock(BlockType.Sand));
processing.Add(new
{
    block = (int)BlockType.ElectricFurnace,
    choice = 1,
    name = "Concrete (Automatic)",
    ingredients = new[] { new { id = Items.FromBlock(BlockType.Sand).Value, count = 4 }, new { id = Items.FromBlock(BlockType.Gravel).Value, count = 4 } },
    output = concreteRecipe.Output.Value,
    count = concreteRecipe.Quantity,
    seconds = concreteRecipe.Seconds,
    watts = AdvancedProcessing.FurnaceWatts
});
foreach (var (input, label) in new[]
{
    (IndustrialContent.SteelIngot, "Hardened Steel Ingot (Automatic)"),
    (Items.FromBlock(DeepContent.TungstenOre), "Tungsten Carbide Ingot (Automatic)"),
    (Items.FromBlock(DeepContent.HafniumOre), "Tantalum Hafnium Carbide Ingot (Automatic)")
})
{
    var alloy = AdvancedProcessing.Recipe(BlockType.ElectricFurnace, 0, input);
    var alloyIngredients = new[] { (alloy.Input, alloy.Amount), (alloy.Second, alloy.SecondAmount), (alloy.Vessel, alloy.VesselAmount) }
        .Where(i => i.Item1 != default).Select(i => new { id = (int)i.Item1.Value, count = i.Item2 }).ToArray();
    processing.Add(new
    {
        block = (int)BlockType.ElectricFurnace,
        choice = 0,
        name = label,
        ingredients = alloyIngredients,
        output = alloy.Output.Value,
        count = alloy.Quantity,
        seconds = alloy.Seconds,
        watts = AdvancedProcessing.FurnaceWatts
    });
}

var electrical = new
{
    wheelWatts = IndustrialBalance.WheelWatts,
    batteryCapacityWh = IndustrialBalance.Capacity,
    batteryChargeWatts = IndustrialBalance.BatteryChargeWatts,
    batteryDischargeWatts = IndustrialBalance.BatteryDischargeWatts,
    towerWatts = IndustrialBalance.TowerWatts,
    towerRadius = IndustrialBalance.TowerRadius,
    solarWatts = ElectricalBalance.SolarWatts,
    coalWatts = ElectricalBalance.CoalWatts,
    coalBurnSeconds = ElectricalBalance.CoalBurnSeconds,
    overcastMultiplier = ElectricalBalance.OvercastMultiplier,
    updateSeconds = ElectricalBalance.UpdateSeconds,
    switchMachineLimit = ElectricalBalance.SwitchMachineLimit,
    machines = allBlocks.Where(AdvancedProcessing.Machine).Select(block => new
    {
        block = (int)block,
        watts = AdvancedProcessing.Watts(block),
        minimumWatts = AdvancedProcessing.MinimumWatts,
        maximumWatts = AdvancedProcessing.MaximumWatts(block),
        maximumSpeed = AdvancedProcessing.MaximumSpeed,
        inputs = AdvancedProcessing.Inputs(block),
        outputs = AdvancedProcessing.Slots(block) - AdvancedProcessing.Inputs(block)
    }).ToArray()
};

var fuels = Items.Obtainable.ToArray().Where(item => Smelting.Fuel(item) > 0)
    .Select(item => new { id = (int)item.Value, seconds = Smelting.Fuel(item) }).ToArray();

var mobs = MobRegistry.All.OrderBy(a => (int)a.Species).Select(arch =>
{
    var mob = arch.Definition;
    var imms = new List<string>();
    foreach (MobImmunities flag in Enum.GetValues<MobImmunities>())
        if (flag != MobImmunities.None && arch.HasImmunity(flag)) imms.Add(flag.ToString());
    return new
    {
        id = (int)arch.Species,
        key = arch.Key,
        name = PrettyMobName(arch.Species),
        faction = arch.Faction.ToString(),
        locomotion = arch.Locomotion.ToString(),
        immunities = imms.ToArray(),
        canBreed = arch.CanBreed,
        health = mob.MaximumHealth,
        speed = mob.WalkSpeed,
        drop = (int)mob.Drop.Value,
        mob.MaximumDrop,
        meatDrop = MeatContent.Drop(arch.Species) == default ? (int?)null : MeatContent.Drop(arch.Species).Value,
        maximumMeatDrop = MeatContent.Drop(arch.Species) == default ? 0 : 2,
        hostile = MobDefinitions.IsHostile(arch.Species)
    };
}).ToArray();

var depthLayers = DepthHeatSystem.Layers.Select(l => new
{
    index = l.Index,
    name = l.Name,
    minY = l.MinY,
    maxY = l.MaxY,
    hasHeat = l.HasHeat,
    minArmor = DepthHeatSystem.TierDisplayName(l.MinArmorHeatTier),
    minTool = DepthHeatSystem.TierDisplayName(l.MinToolHeatTier),
    itemBurnSeconds = float.IsPositiveInfinity(l.ItemBurnSeconds) ? -1f : l.ItemBurnSeconds,
    baseHeatDamage = l.BaseHeatDamagePerTick,
    heatTickInterval = l.HeatTickIntervalSeconds,
    armorDrainInterval = l.ArmorDrainIntervalSeconds
}).ToArray();

var deepTiers = DeepContent.TierSpecs.Select(s => new
{
    prefix = s.Prefix,
    displayName = s.DisplayName,
    heatTier = DepthHeatSystem.TierDisplayName(s.HeatTier),
    toolDurability = s.ToolDurability,
    miningSpeed = s.MiningSpeed,
    swordDamage = s.SwordDamage,
    toolDamage = s.ToolDamage,
    attackCooldown = s.AttackCooldown,
    helmetPoints = s.HelmetPoints,
    chestplatePoints = s.ChestplatePoints,
    leggingsPoints = s.LeggingsPoints,
    bootsPoints = s.BootsPoints,
    helmetDurability = s.HelmetDurability,
    chestplateDurability = s.ChestplateDurability,
    leggingsDurability = s.LeggingsDurability,
    bootsDurability = s.BootsDurability,
    movementSpeedBonus = s.MovementSpeedBonus,
    setFallDamageImmune = s.SetFallDamageImmune,
    igniteSeconds = s.IgniteSeconds,
    ingotId = DeepContent.IngotFor(s.ToolTier).Value
}).ToArray();

var oreBands = OreDistribution.ExportBands().Select(b => new
{
    blockId = (int)b.Ore,
    minY = b.MinY,
    peakY = b.PeakY,
    maxY = b.MaxY,
    minVein = b.MinVein,
    maxVein = b.MaxVein,
    requiredTier = MiningRules.Profile(b.Ore).Required.ToString()
}).ToArray();

var rockFamilies = RockContent.Families.Select(f => new
{
    raw = (int)f.Raw,
    crafted = (int)f.Crafted,
    slab = (int)f.Slab,
    stairs = (int)f.Stairs
}).ToArray();

var structures = new List<object>();
for (int i = 0; i < StructureRegistry.StructureKeys.Length; i++)
{
    var kind = (StructureKind)i;
    var builder = StructureRegistry.Get(kind);
    var biomes = Enum.GetValues<Biome>().Where(b => builder.MatchesBiome(b)).Select(Climate.DisplayName).ToArray();
    structures.Add(new
    {
        key = StructureRegistry.Key(kind),
        name = StructureRegistry.DisplayName(kind),
        biomes
    });
}

var meta = new
{
    minY = DimensionConfig.Overworld.Bounds.MinY,
    maxY = DimensionConfig.Overworld.Bounds.MaxY,
    bedrockRampTopY = DeepUndergroundGenerator.BedrockRampTopY,
    bedrockFloorY = DeepUndergroundGenerator.BedrockFloorY,
    teleporterPadTexels = SubterraneanContent.TeleporterPadTexels,
    obsidianSackMaxWeight = ObsidianSack.MaxWeight,
    desertBootsMultiplier = Player.DesertBootsMultiplier,
    sprintMultiplier = Player.SprintMultiplier
};

var itemIds = items.Select(item => item.id).ToHashSet();
if (recipes.Any(r => !itemIds.Contains(r.output) || r.cells.Any(c => c.id != 0 && !itemIds.Contains(c.id)))
    || smelting.Any(r => r.machines.Length == 0 || !itemIds.Contains(r.input) || !itemIds.Contains(r.output))
    || mobs.Any(m => (m.drop != 0 && !itemIds.Contains(m.drop)) || m.meatDrop.HasValue && !itemIds.Contains(m.meatDrop.Value)))
    throw new InvalidOperationException("A wiki recipe or mob drop refers to an unknown item.");

var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
File.WriteAllText(Path.Combine(wiki, "data.js"), "globalThis.MDSM_WIKI = " +
    JsonSerializer.Serialize(new { blocks, items, recipes, smelting, processing, electrical, fuels, mobs, depthLayers, deepTiers, oreBands, rockFamilies, structures, meta }, options) + ";\n");
foreach (var (source, target) in new[] { ("Blocks/terrain.png", "terrain.png"), ("Blocks/terrain-2.png", "terrain-2.png"), ("Items/items.png", "items.png"), ("Items/items-2.png", "items-2.png"), ("UI/Panorama/0.png", "world.png"), ("Blocks/water.png", "water.png") })
    File.Copy(Path.Combine(root, "Content", source), Path.Combine(wiki, "assets", target), true);
Console.WriteLine($"Exported {blocks.Length} block IDs, {items.Length} inventory entries, {recipes.Length} crafting recipes, {smelting.Length} smelting recipes, {processing.Count} electric processing recipes, {mobs.Length} mobs, {depthLayers.Length} depth layers, {deepTiers.Length} deep tiers, {oreBands.Length} ore bands, {structures.Count} structures.");
return 0;
