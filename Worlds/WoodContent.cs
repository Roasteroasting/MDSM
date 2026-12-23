using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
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

    [Flags]
    private enum BlockFlags : ushort
    {
        None = 0,
        Log = 1 << 0,
        Leaves = 1 << 1,
        Planks = 1 << 2,
        Stairs = 1 << 3,
        Slab = 1 << 4,
        DoubleSlab = 1 << 5,
        Fence = 1 << 6,
        FenceGate = 1 << 7,
        DoorLower = 1 << 8,
        DoorUpper = 1 << 9,
        Trapdoor = 1 << 10,
        Sign = 1 << 11,
        Sapling = 1 << 12,
        Flammable = 1 << 13,
        Conifer = 1 << 14,
    }

    private static BlockFlags[] _flags = Array.Empty<BlockFlags>();
    private static WoodFamily[] _familyByBlock = Array.Empty<WoodFamily>();
    private static int[] _plankTileByBlock = Array.Empty<int>();
    private static int[] _trapdoorTileByBlock = Array.Empty<int>();
    private static int[] _doorUpperTileByBlock = Array.Empty<int>();
    private static BlockType[] _doubleSlabByBlock = Array.Empty<BlockType>();
    private static BlockType[] _singleSlabByBlock = Array.Empty<BlockType>();
    private static BlockType[] _doorUpperByBlock = Array.Empty<BlockType>();
    private static BlockType[] _doorLowerByBlock = Array.Empty<BlockType>();
    private static WoodSpecies[] _saplingSpecies = Array.Empty<WoodSpecies>();
    private static ItemId[] _leavesSaplingItem = Array.Empty<ItemId>();

    private static readonly Dictionary<BlockType, WoodFamily> ByBlock = new();
    private static readonly Dictionary<BlockType, BlockType> SingleToDoubleSlab = new();
    private static readonly Dictionary<BlockType, BlockType> DoubleToSingleSlab = new();
    private static readonly Dictionary<BlockType, BlockType> DoorLowerToUpper = new();
    private static readonly Dictionary<BlockType, BlockType> DoorUpperToLower = new();
    private static readonly Dictionary<BlockType, WoodSpecies> SaplingToSpecies = new();
    private static readonly Dictionary<BlockType, WoodFamily> LeavesToFamily = new();
    private static readonly Dictionary<ItemId, double> FuelTable = new();
    private static readonly Dictionary<ItemId, ItemId> LogSmeltTable = new();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool HasFlag(BlockType b, BlockFlags flag)
    {
        var table = _flags;
        int id = (int)b;
        return (uint)id < (uint)table.Length && (table[id] & flag) != 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static WoodFamily Family(WoodSpecies species) => Families[(int)species];
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static WoodFamily TryFamily(BlockType block)
    {
        var table = _familyByBlock;
        int id = (int)block;
        return (uint)id < (uint)table.Length ? table[id] : null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsLog(BlockType b) => HasFlag(b, BlockFlags.Log);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsLeaves(BlockType b) => HasFlag(b, BlockFlags.Leaves);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsPlanks(BlockType b) => HasFlag(b, BlockFlags.Planks);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsStairs(BlockType b) => HasFlag(b, BlockFlags.Stairs);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsSlab(BlockType b) => HasFlag(b, BlockFlags.Slab);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsDoubleSlab(BlockType b) => HasFlag(b, BlockFlags.DoubleSlab);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsFence(BlockType b) => HasFlag(b, BlockFlags.Fence);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsFenceGate(BlockType b) => HasFlag(b, BlockFlags.FenceGate);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsDoorLower(BlockType b) => HasFlag(b, BlockFlags.DoorLower);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsDoorUpper(BlockType b) => HasFlag(b, BlockFlags.DoorUpper);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsDoor(BlockType b) => HasFlag(b, BlockFlags.DoorLower | BlockFlags.DoorUpper);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsTrapdoor(BlockType b) => HasFlag(b, BlockFlags.Trapdoor);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsSign(BlockType b) => HasFlag(b, BlockFlags.Sign);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsSapling(BlockType b) => HasFlag(b, BlockFlags.Sapling);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsFlammable(BlockType b) => HasFlag(b, BlockFlags.Flammable);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsConifer(BlockType b) => HasFlag(b, BlockFlags.Conifer);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BlockType DoubleSlab(BlockType single)
    {
        var table = _doubleSlabByBlock;
        int id = (int)single;
        return (uint)id < (uint)table.Length ? table[id] : default;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BlockType SingleSlab(BlockType dbl)
    {
        var table = _singleSlabByBlock;
        int id = (int)dbl;
        return (uint)id < (uint)table.Length ? table[id] : default;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BlockType DoorUpper(BlockType lower)
    {
        var table = _doorUpperByBlock;
        int id = (int)lower;
        return (uint)id < (uint)table.Length ? table[id] : default;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BlockType DoorLower(BlockType upper)
    {
        var table = _doorLowerByBlock;
        int id = (int)upper;
        return (uint)id < (uint)table.Length ? table[id] : default;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int PlankTile(BlockType b)
    {
        var table = _plankTileByBlock;
        int id = (int)b;
        return (uint)id < (uint)table.Length ? table[id] : 7;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int TrapdoorTile(BlockType b)
    {
        var table = _trapdoorTileByBlock;
        int id = (int)b;
        return (uint)id < (uint)table.Length ? table[id] : 145;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int DoorUpperTile(BlockType b)
    {
        var table = _doorUpperTileByBlock;
        int id = (int)b;
        return (uint)id < (uint)table.Length ? table[id] : 42;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static WoodSpecies SpeciesForSapling(BlockType sapling)
    {
        var table = _saplingSpecies;
        int id = (int)sapling;
        return (uint)id < (uint)table.Length ? table[id] : WoodSpecies.Oak;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ItemId SaplingForLeaves(BlockType leaves)
    {
        var table = _leavesSaplingItem;
        int id = (int)leaves;
        return (uint)id < (uint)table.Length ? table[id] : Items.Sapling;
    }
    public static double FuelSeconds(ItemId item) => FuelTable.TryGetValue(item, out double s) ? s : 0;
    public static bool IsLogItem(ItemId item) => LogSmeltTable.ContainsKey(item);

    internal static void Register()
    {
        var woodTraits = new BlockTraits(Mining: new(MiningCategory.Wood, 2.0f), Sound: SoundMaterial.Wood);
        var logTraits = new BlockTraits(Mining: new(MiningCategory.Wood, 2.5f / 1.5f), Sound: SoundMaterial.Wood);
        var plankTraits = new BlockTraits(Mining: new(MiningCategory.Wood, 1.5f / 1.5f), Sound: SoundMaterial.Wood);
        var leafTraits = new BlockTraits(Mining: new(MiningCategory.Fragile, 0.25f), Sound: SoundMaterial.Leaves);
        var saplingTraits = new BlockTraits(Mining: new(MiningCategory.Fragile, 0f), Sound: SoundMaterial.Plant);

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
        BuildFlatTables();
    }

    private static void BuildFlatTables()
    {
        int maxId = 0;
        foreach (BlockType b in ByBlock.Keys)
            if ((int)b > maxId) maxId = (int)b;
        int len = maxId + 1;

        var flags = new BlockFlags[len];
        var famByBlock = new WoodFamily[len];
        var plankTiles = new int[len];
        var trapTiles = new int[len];
        var doorUpperTiles = new int[len];
        var doubleSlabs = new BlockType[len];
        var singleSlabs = new BlockType[len];
        var doorUppers = new BlockType[len];
        var doorLowers = new BlockType[len];
        var saplingSpecies = new WoodSpecies[len];
        var leavesSapling = new ItemId[len];

        Array.Fill(plankTiles, 7);
        Array.Fill(trapTiles, 145);
        Array.Fill(doorUpperTiles, 42);
        Array.Fill(leavesSapling, Items.Sapling);

        foreach (WoodFamily f in Families)
        {
            BlockFlags baseFlags = BlockFlags.Flammable | (f.Conifer ? BlockFlags.Conifer : BlockFlags.None);
            void SetBlock(BlockType b, BlockFlags extra)
            {
                int id = (int)b;
                flags[id] |= baseFlags | extra;
                famByBlock[id] = f;
                plankTiles[id] = f.PlankTile;
                trapTiles[id] = f.TrapdoorTile;
                doorUpperTiles[id] = f.DoorUpperTile;
            }
            SetBlock(f.Log, BlockFlags.Log);
            SetBlock(f.Leaves, BlockFlags.Leaves);
            SetBlock(f.Planks, BlockFlags.Planks);
            SetBlock(f.Stairs, BlockFlags.Stairs);
            SetBlock(f.Slab, BlockFlags.Slab);
            SetBlock(f.DoubleSlab, BlockFlags.DoubleSlab);
            SetBlock(f.Fence, BlockFlags.Fence);
            SetBlock(f.FenceGate, BlockFlags.FenceGate);
            SetBlock(f.Door, BlockFlags.DoorLower);
            SetBlock(f.DoorUpper, BlockFlags.DoorUpper);
            SetBlock(f.Trapdoor, BlockFlags.Trapdoor);
            SetBlock(f.Sign, BlockFlags.Sign);
            SetBlock(f.Sapling, BlockFlags.Sapling);

            doubleSlabs[(int)f.Slab] = f.DoubleSlab;
            singleSlabs[(int)f.DoubleSlab] = f.Slab;
            doorUppers[(int)f.Door] = f.DoorUpper;
            doorLowers[(int)f.DoorUpper] = f.Door;
            saplingSpecies[(int)f.Sapling] = f.Species;
            leavesSapling[(int)f.Leaves] = f.SaplingItem;
        }

        _flags = flags;
        _familyByBlock = famByBlock;
        _plankTileByBlock = plankTiles;
        _trapdoorTileByBlock = trapTiles;
        _doorUpperTileByBlock = doorUpperTiles;
        _doubleSlabByBlock = doubleSlabs;
        _singleSlabByBlock = singleSlabs;
        _doorUpperByBlock = doorUppers;
        _doorLowerByBlock = doorLowers;
        _saplingSpecies = saplingSpecies;
        _leavesSaplingItem = leavesSapling;
    }

    private static void IndexFamily(WoodFamily f)
    {
        BlockType[] allBlocks =
        {
            f.Log, f.Leaves, f.Planks, f.Stairs, f.Slab, f.DoubleSlab,
            f.Fence, f.FenceGate, f.Door, f.DoorUpper, f.Trapdoor, f.Sign, f.Sapling
        };
        foreach (BlockType b in allBlocks)
            ByBlock[b] = f;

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
