using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.Audio;
using MDSM.ContentModel;
using MDSM.Gameplay;
using MDSM.Inventories;

namespace MDSM.Worlds;

public enum WoodSpecies
{
    Oak = 0,
    Maple = 1,
    Sycamore = 2,
    Willow = 3,
    Cherry = 4,
    Spruce = 5,
    Fir = 6,
    Pine = 7,
    Larch = 8
}

public sealed class WoodFamily
{
    public WoodSpecies Species { get; }
    public string Prefix { get; }
    public string DisplayName { get; }
    public bool Conifer { get; }
    public bool DeciduousAutumn { get; }

    public int LogSideTile { get; }
    public int LogTopTile { get; }
    public int PlankTile { get; }
    public int LeavesTile { get; }
    public int DoorLowerTile { get; }
    public int DoorUpperTile { get; }
    public int TrapdoorTile { get; }
    public int SaplingTile { get; }

    public int DoorItemSprite { get; }
    public int TrapdoorItemSprite { get; }
    public int SignItemSprite { get; }
    public int SaplingItemSprite { get; }
    public Color FastLeafBackingColor { get; }

    public BlockType Log { get; internal set; }
    public BlockType Leaves { get; internal set; }
    public BlockType Planks { get; internal set; }
    public BlockType Stairs { get; internal set; }
    public BlockType Slab { get; internal set; }
    public BlockType DoubleSlab { get; internal set; }
    public BlockType Fence { get; internal set; }
    public BlockType FenceGate { get; internal set; }
    public BlockType Door { get; internal set; }
    public BlockType DoorUpper { get; internal set; }
    public BlockType Trapdoor { get; internal set; }
    public BlockType Sign { get; internal set; }
    public BlockType Sapling { get; internal set; }

    public ItemId LogItem { get; internal set; }
    public ItemId LeavesItem { get; internal set; }
    public ItemId PlanksItem { get; internal set; }
    public ItemId StairsItem { get; internal set; }
    public ItemId SlabItem { get; internal set; }
    public ItemId FenceItem { get; internal set; }
    public ItemId FenceGateItem { get; internal set; }
    public ItemId DoorItem { get; internal set; }
    public ItemId TrapdoorItem { get; internal set; }
    public ItemId SignItem { get; internal set; }
    public ItemId SaplingItem { get; internal set; }

    internal WoodFamily(
        WoodSpecies species,
        string prefix,
        string displayName,
        bool conifer,
        bool deciduousAutumn,
        int logSideTile,
        int logTopTile,
        int plankTile,
        int leavesTile,
        int doorLowerTile,
        int doorUpperTile,
        int trapdoorTile,
        int saplingTile,
        int doorItemSprite,
        int trapdoorItemSprite,
        int signItemSprite,
        int saplingItemSprite,
        Color fastLeafBackingColor)
    {
        Species = species;
        Prefix = prefix;
        DisplayName = displayName;
        Conifer = conifer;
        DeciduousAutumn = deciduousAutumn;
        LogSideTile = logSideTile;
        LogTopTile = logTopTile;
        PlankTile = plankTile;
        LeavesTile = leavesTile;
        DoorLowerTile = doorLowerTile;
        DoorUpperTile = doorUpperTile;
        TrapdoorTile = trapdoorTile;
        SaplingTile = saplingTile;
        DoorItemSprite = doorItemSprite;
        TrapdoorItemSprite = trapdoorItemSprite;
        SignItemSprite = signItemSprite;
        SaplingItemSprite = saplingItemSprite;
        FastLeafBackingColor = fastLeafBackingColor;
    }
}

public static class WoodContent
{
    static WoodContent() { System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle); }

    public static readonly WoodFamily[] Families =
    {
        new(WoodSpecies.Oak,      "oak",      "OAK",      false, true,    4,   5,   7,   6,  41,  42, 145,  28, 110, 118, 111,  28, new Color(14, 34, 4, 255)),
        new(WoodSpecies.Maple,    "maple",    "MAPLE",    false, true,  149, 150, 151, 152, 153, 154, 155, 156, 139, 140, 141, 142, new Color(36, 68, 22, 255)),
        new(WoodSpecies.Sycamore, "sycamore", "SYCAMORE", false, true,  157, 158, 159, 160, 161, 162, 163, 164, 143, 144, 145, 146, new Color(54, 80, 38, 255)),
        new(WoodSpecies.Willow,   "willow",   "WILLOW",   false, true,  165, 166, 167, 168, 169, 170, 171, 172, 147, 148, 149, 150, new Color(38, 66, 34, 255)),
        new(WoodSpecies.Cherry,   "cherry",   "CHERRY",   false, false, 173, 174, 175, 148, 176, 177, 178, 179, 151, 152, 153, 154, new Color(92, 42, 62, 255)),
        new(WoodSpecies.Spruce,   "spruce",   "SPRUCE",   true,  false, 180, 181, 182, 183, 184, 185, 186, 187, 155, 156, 157, 158, new Color(22, 48, 46, 255)),
        new(WoodSpecies.Fir,      "fir",      "FIR",      true,  false, 188, 189, 190, 191, 192, 193, 194, 195, 159, 160, 161, 162, new Color(22, 44, 26, 255)),
        new(WoodSpecies.Pine,     "pine",     "PINE",     true,  false, 196, 197, 198, 199, 200, 201, 202, 203, 163, 164, 165, 166, new Color(42, 60, 24, 255)),
        new(WoodSpecies.Larch,    "larch",    "LARCH",    true,  true,  204, 205, 206, 207, 208, 209, 210, 211, 167, 168, 169, 170, new Color(48, 86, 28, 255)),
    };

    private static readonly Dictionary<BlockType, WoodFamily> ByBlock = new();
    private static readonly HashSet<BlockType> Logs = new();
    private static readonly HashSet<BlockType> LeavesSet = new();
    private static readonly HashSet<BlockType> PlanksSet = new();
    private static readonly HashSet<BlockType> StairsSet = new();
    private static readonly HashSet<BlockType> SlabsSet = new();
    private static readonly HashSet<BlockType> DoubleSlabsSet = new();
    private static readonly HashSet<BlockType> FencesSet = new();
    private static readonly HashSet<BlockType> FenceGatesSet = new();
    private static readonly HashSet<BlockType> DoorLowersSet = new();
    private static readonly HashSet<BlockType> DoorUppersSet = new();
    private static readonly HashSet<BlockType> TrapdoorsSet = new();
    private static readonly HashSet<BlockType> SignsSet = new();
    private static readonly HashSet<BlockType> SaplingsSet = new();
    private static readonly HashSet<BlockType> FlammableSet = new();

    private static readonly Dictionary<BlockType, BlockType> SingleToDoubleSlab = new();
    private static readonly Dictionary<BlockType, BlockType> DoubleToSingleSlab = new();
    private static readonly Dictionary<BlockType, BlockType> DoorLowerToUpper = new();
    private static readonly Dictionary<BlockType, BlockType> DoorUpperToLower = new();
    private static readonly Dictionary<BlockType, WoodSpecies> SaplingToSpecies = new();
    private static readonly Dictionary<BlockType, WoodFamily> LeavesToFamily = new();
    private static readonly Dictionary<ItemId, double> FuelTable = new();
    private static readonly Dictionary<ItemId, ItemId> LogSmeltTable = new();

    public static WoodFamily Family(WoodSpecies species) => Families[(int)species];
    public static WoodFamily TryFamily(BlockType block) => ByBlock.TryGetValue(block, out var f) ? f : null;

    public static bool IsLog(BlockType b) => Logs.Contains(b);
    public static bool IsLeaves(BlockType b) => LeavesSet.Contains(b);
    public static bool IsPlanks(BlockType b) => PlanksSet.Contains(b);
    public static bool IsStairs(BlockType b) => StairsSet.Contains(b);
    public static bool IsSlab(BlockType b) => SlabsSet.Contains(b);
    public static bool IsDoubleSlab(BlockType b) => DoubleSlabsSet.Contains(b);
    public static bool IsFence(BlockType b) => FencesSet.Contains(b);
    public static bool IsFenceGate(BlockType b) => FenceGatesSet.Contains(b);
    public static bool IsDoorLower(BlockType b) => DoorLowersSet.Contains(b);
    public static bool IsDoorUpper(BlockType b) => DoorUppersSet.Contains(b);
    public static bool IsDoor(BlockType b) => DoorLowersSet.Contains(b) || DoorUppersSet.Contains(b);
    public static bool IsTrapdoor(BlockType b) => TrapdoorsSet.Contains(b);
    public static bool IsSign(BlockType b) => SignsSet.Contains(b);
    public static bool IsSapling(BlockType b) => SaplingsSet.Contains(b);
    public static bool IsFlammable(BlockType b) => FlammableSet.Contains(b);
    public static bool IsConifer(BlockType b) => ByBlock.TryGetValue(b, out var f) && f.Conifer;

    public static BlockType DoubleSlab(BlockType single) => SingleToDoubleSlab.TryGetValue(single, out var d) ? d : default;
    public static BlockType SingleSlab(BlockType dbl) => DoubleToSingleSlab.TryGetValue(dbl, out var s) ? s : default;
    public static BlockType DoorUpper(BlockType lower) => DoorLowerToUpper.TryGetValue(lower, out var u) ? u : default;
    public static BlockType DoorLower(BlockType upper) => DoorUpperToLower.TryGetValue(upper, out var l) ? l : default;
    public static int PlankTile(BlockType b) => ByBlock.TryGetValue(b, out var f) ? f.PlankTile : 7;
    public static int TrapdoorTile(BlockType b) => ByBlock.TryGetValue(b, out var f) ? f.TrapdoorTile : 145;
    public static int DoorUpperTile(BlockType b) => ByBlock.TryGetValue(b, out var f) ? f.DoorUpperTile : 42;
    public static WoodSpecies SpeciesForSapling(BlockType sapling) => SaplingToSpecies.TryGetValue(sapling, out var s) ? s : WoodSpecies.Oak;
    public static ItemId SaplingForLeaves(BlockType leaves) => LeavesToFamily.TryGetValue(leaves, out var f) ? f.SaplingItem : Items.Sapling;
    public static double FuelSeconds(ItemId item) => FuelTable.TryGetValue(item, out double s) ? s : 0;
    public static bool IsLogItem(ItemId item) => LogSmeltTable.ContainsKey(item);

    internal static void Register()
    {
        var woodTraits = new BlockTraits(Mining: new(MiningCategory.Wood, 2.0f), Sound: SoundMaterial.Wood);
        var logTraits = new BlockTraits(Mining: new(MiningCategory.Wood, 2.5f / 1.5f), Sound: SoundMaterial.Wood);
        var plankTraits = new BlockTraits(Mining: new(MiningCategory.Wood, 1.5f / 1.5f), Sound: SoundMaterial.Wood);
        var leafTraits = new BlockTraits(Mining: new(MiningCategory.Fragile, 0.25f), Sound: SoundMaterial.Grass);
        var saplingTraits = new BlockTraits(Mining: new(MiningCategory.Fragile, 0f), Sound: SoundMaterial.Grass);

        var axisSchema = new BlockStateSchema(new[] { ("axis", "y", new[] { "y", "x", "z" }) });
        var buildSchema = new BlockStateSchema(new[]
        {
            ("facing", "north", new[] { "north", "east", "south", "west" }),
            ("half", "bottom", new[] { "bottom", "top" })
        });
        var gateSchema = new BlockStateSchema(new[]
        {
            ("facing", "north", new[] { "north", "east", "south", "west" }),
            ("hinge", "left", new[] { "left", "right" }),
            ("open", "false", new[] { "false", "true" })
        });
        var trapSchema = new BlockStateSchema(new[]
        {
            ("color", "clear", new[] { "clear" }),
            ("facing", "north", new[] { "north", "east", "south", "west" }),
            ("open", "false", new[] { "false", "true" }),
            ("half", "bottom", new[] { "bottom", "top" }),
            ("hinge", "left", new[] { "left", "right" })
        });
        var signSchema = new BlockStateSchema(new[]
        {
            ("facing", "north", new[] { "north", "east", "south", "west" }),
            ("support_x", "0", new[] { "-1", "0", "1" }),
            ("support_y", "-1", new[] { "-1", "0", "1" }),
            ("support_z", "0", new[] { "-1", "0", "1" }),
            ("rotation_extra", "false", new[] { "false", "true" })
        });

        // Wrap Oak around existing built-in handles (zero save-format breakage).
        WoodFamily oak = Families[0];
        oak.Log = BlockType.WoodLog;
        oak.Leaves = BlockType.Leaves;
        oak.Planks = BlockType.WoodenPlanks;
        oak.Stairs = BlockType.WoodenStairs;
        oak.Slab = BlockType.WoodenSlab;
        oak.DoubleSlab = BlockType.DoubleWoodenSlab;
        oak.Fence = BlockType.Fence;
        oak.FenceGate = BlockType.FenceGate;
        oak.Door = BlockType.Door;
        oak.DoorUpper = BlockType.DoorUpper;
        oak.Trapdoor = WoodenTrapdoors.Block;
        oak.Sign = BlockType.Sign;
        oak.Sapling = BlockType.Sapling;

        oak.LogItem = RuntimeContent.FromBlock(oak.Log);
        oak.LeavesItem = RuntimeContent.FromBlock(oak.Leaves);
        oak.PlanksItem = RuntimeContent.FromBlock(oak.Planks);
        oak.StairsItem = RuntimeContent.FromBlock(oak.Stairs);
        oak.SlabItem = RuntimeContent.FromBlock(oak.Slab);
        oak.FenceItem = RuntimeContent.FromBlock(oak.Fence);
        oak.FenceGateItem = RuntimeContent.FromBlock(oak.FenceGate);
        oak.DoorItem = RuntimeContent.FromBlock(oak.Door);
        oak.TrapdoorItem = RuntimeContent.FromBlock(oak.Trapdoor);
        oak.SignItem = RuntimeContent.FromBlock(oak.Sign);
        oak.SaplingItem = RuntimeContent.FromBlock(oak.Sapling);
        IndexFamily(oak);

        for (int i = 1; i < Families.Length; i++)
        {
            WoodFamily f = Families[i];
            string p = f.Prefix;
            string d = f.DisplayName;

            TextureRegistries.Terrain.Alias(new($"mdsm:block/{p}_log"), f.LogSideTile);
            TextureRegistries.Terrain.Alias(new($"mdsm:block/{p}_log_top"), f.LogTopTile);
            TextureRegistries.Terrain.Alias(new($"mdsm:block/{p}_planks"), f.PlankTile);
            if (f.Species != WoodSpecies.Cherry)
                TextureRegistries.Terrain.Alias(new($"mdsm:block/{p}_leaves"), f.LeavesTile);
            TextureRegistries.Terrain.Alias(new($"mdsm:block/{p}_door_lower"), f.DoorLowerTile);
            TextureRegistries.Terrain.Alias(new($"mdsm:block/{p}_door_upper"), f.DoorUpperTile);
            TextureRegistries.Terrain.Alias(new($"mdsm:block/{p}_trapdoor"), f.TrapdoorTile);
            TextureRegistries.Terrain.Alias(new($"mdsm:block/{p}_sapling"), f.SaplingTile);

            TextureRegistries.Items.Alias(new($"mdsm:item/{p}_door"), f.DoorItemSprite);
            TextureRegistries.Items.Alias(new($"mdsm:item/{p}_trapdoor"), f.TrapdoorItemSprite);
            TextureRegistries.Items.Alias(new($"mdsm:item/{p}_sign"), f.SignItemSprite);
            TextureRegistries.Items.Alias(new($"mdsm:item/{p}_sapling"), f.SaplingItemSprite);

            f.Log = RuntimeContent.RegisterBlock(new($"mdsm:{p}_log"),
                new($"{d} LOG", true, true, BlockShape.Cube, f.LogSideTile, f.LogTopTile, f.LogTopTile, MiningSeconds: 2.5f),
                axisSchema, logTraits);
            f.LogItem = RuntimeContent.RegisterItem(new($"mdsm:{p}_log"),
                new($"{d} LOG", Category: CreativeCategory.NaturalBlocks), f.Log);

            if (f.Species == WoodSpecies.Cherry)
            {
                f.Leaves = CherryContent.Leaves;
                f.LeavesItem = CherryContent.LeavesItem;
            }
            else
            {
                f.Leaves = RuntimeContent.RegisterBlock(new($"mdsm:{p}_leaves"),
                    new($"{d} LEAVES", true, false, BlockShape.Cube, f.LeavesTile, MiningSeconds: 0.4f),
                    traits: leafTraits);
                f.LeavesItem = RuntimeContent.RegisterItem(new($"mdsm:{p}_leaves"),
                    new($"{d} LEAVES", Category: CreativeCategory.NaturalBlocks), f.Leaves);
            }

            f.Planks = RuntimeContent.RegisterBlock(new($"mdsm:{p}_planks"),
                new($"{d} PLANKS", true, true, BlockShape.Cube, f.PlankTile, MiningSeconds: 1.5f),
                traits: plankTraits);
            f.PlanksItem = RuntimeContent.RegisterItem(new($"mdsm:{p}_planks"),
                new($"{d} PLANKS", Category: CreativeCategory.BuildingBlocks), f.Planks);

            f.Stairs = RuntimeContent.RegisterBlock(new($"mdsm:{p}_stairs"),
                new($"{d} STAIRS", true, false, BlockShape.Stairs, f.PlankTile, MiningSeconds: 1.5f),
                buildSchema, plankTraits);
            f.StairsItem = RuntimeContent.RegisterItem(new($"mdsm:{p}_stairs"),
                new($"{d} STAIRS", Category: CreativeCategory.BuildingBlocks), f.Stairs);

            f.Slab = RuntimeContent.RegisterBlock(new($"mdsm:{p}_slab"),
                new($"{d} SLAB", true, false, BlockShape.Slab, f.PlankTile, MiningSeconds: 1.5f),
                buildSchema, plankTraits);
            f.SlabItem = RuntimeContent.RegisterItem(new($"mdsm:{p}_slab"),
                new($"{d} SLAB", Category: CreativeCategory.BuildingBlocks), f.Slab);

            f.DoubleSlab = RuntimeContent.RegisterBlock(new($"mdsm:{p}_double_slab"),
                new($"DOUBLE {d} SLAB", true, true, BlockShape.Cube, f.PlankTile, Placeable: false, MiningSeconds: 1.5f),
                traits: plankTraits);

            f.Fence = RuntimeContent.RegisterBlock(new($"mdsm:{p}_fence"),
                new($"{d} FENCE", true, false, BlockShape.Fence, f.PlankTile, MiningSeconds: 2.0f),
                traits: woodTraits);
            f.FenceItem = RuntimeContent.RegisterItem(new($"mdsm:{p}_fence"),
                new($"{d} FENCE", Category: CreativeCategory.BuildingBlocks), f.Fence);

            f.FenceGate = RuntimeContent.RegisterBlock(new($"mdsm:{p}_fence_gate"),
                new($"{d} FENCE GATE", true, false, BlockShape.Gate, f.PlankTile, MiningSeconds: 2.0f),
                gateSchema, woodTraits);
            f.FenceGateItem = RuntimeContent.RegisterItem(new($"mdsm:{p}_fence_gate"),
                new($"{d} FENCE GATE", Category: CreativeCategory.FunctionalBlocks), f.FenceGate);

            f.Door = RuntimeContent.RegisterBlock(new($"mdsm:{p}_door"),
                new($"{d} DOOR", true, false, BlockShape.Door, f.DoorLowerTile, MiningSeconds: 3.0f),
                gateSchema, woodTraits);
            f.DoorUpper = RuntimeContent.RegisterBlock(new($"mdsm:{p}_door_upper"),
                new($"{d} DOOR", true, false, BlockShape.Door, f.DoorUpperTile, Placeable: false, MiningSeconds: 3.0f),
                gateSchema, woodTraits);
            f.DoorItem = RuntimeContent.RegisterItem(new($"mdsm:{p}_door"),
                new($"{d} DOOR", Sprite: f.DoorItemSprite, Category: CreativeCategory.FunctionalBlocks), f.Door);

            f.Trapdoor = RuntimeContent.RegisterBlock(new($"mdsm:{p}_trapdoor"),
                new($"{d} TRAPDOOR", true, false, BlockShape.WoodenTrapdoor, f.TrapdoorTile, MiningSeconds: 3.0f),
                trapSchema, woodTraits);
            f.TrapdoorItem = RuntimeContent.RegisterItem(new($"mdsm:{p}_trapdoor"),
                new($"{d} TRAPDOOR", Sprite: f.TrapdoorItemSprite, Category: CreativeCategory.FunctionalBlocks), f.Trapdoor);

            f.Sign = RuntimeContent.RegisterBlock(new($"mdsm:{p}_sign"),
                new($"{d} SIGN", false, false, BlockShape.Sign, f.PlankTile, MiningSeconds: 1.5f),
                signSchema, plankTraits);
            f.SignItem = RuntimeContent.RegisterItem(new($"mdsm:{p}_sign"),
                new($"{d} SIGN", Sprite: f.SignItemSprite, Category: CreativeCategory.FunctionalBlocks), f.Sign);

            f.Sapling = RuntimeContent.RegisterBlock(new($"mdsm:{p}_sapling"),
                new($"{d} SAPLING", false, false, BlockShape.Cross, f.SaplingTile, MiningSeconds: 0f),
                traits: saplingTraits);
            f.SaplingItem = RuntimeContent.RegisterItem(new($"mdsm:{p}_sapling"),
                new($"{d} SAPLING", Sprite: f.SaplingItemSprite, Category: CreativeCategory.NaturalBlocks), f.Sapling);

            IndexFamily(f);
        }
    }

    private static void IndexFamily(WoodFamily f)
    {
        BlockType[] allBlocks =
        {
            f.Log, f.Leaves, f.Planks, f.Stairs, f.Slab, f.DoubleSlab,
            f.Fence, f.FenceGate, f.Door, f.DoorUpper, f.Trapdoor, f.Sign, f.Sapling
        };
        foreach (BlockType b in allBlocks)
        {
            ByBlock[b] = f;
            FlammableSet.Add(b);
        }
        Logs.Add(f.Log);
        LeavesSet.Add(f.Leaves);
        PlanksSet.Add(f.Planks);
        StairsSet.Add(f.Stairs);
        SlabsSet.Add(f.Slab);
        DoubleSlabsSet.Add(f.DoubleSlab);
        FencesSet.Add(f.Fence);
        FenceGatesSet.Add(f.FenceGate);
        DoorLowersSet.Add(f.Door);
        DoorUppersSet.Add(f.DoorUpper);
        TrapdoorsSet.Add(f.Trapdoor);
        SignsSet.Add(f.Sign);
        SaplingsSet.Add(f.Sapling);

        SingleToDoubleSlab[f.Slab] = f.DoubleSlab;
        DoubleToSingleSlab[f.DoubleSlab] = f.Slab;
        DoorLowerToUpper[f.Door] = f.DoorUpper;
        DoorUpperToLower[f.DoorUpper] = f.Door;
        SaplingToSpecies[f.Sapling] = f.Species;
        LeavesToFamily[f.Leaves] = f;

        LogSmeltTable[f.LogItem] = Items.Charcoal;
        FuelTable[f.LogItem] = 15;
        FuelTable[f.PlanksItem] = 15;
        FuelTable[f.StairsItem] = 15;
        FuelTable[f.FenceItem] = 15;
        FuelTable[f.FenceGateItem] = 15;
        FuelTable[f.DoorItem] = 15;
        FuelTable[f.TrapdoorItem] = 15;
        FuelTable[f.SignItem] = 15;
        FuelTable[f.SlabItem] = 7.5;
        FuelTable[f.SaplingItem] = 7.5;
    }
}
