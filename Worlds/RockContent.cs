using System.Runtime.CompilerServices;
using MDSM.Audio;
using MDSM.ContentModel;
using MDSM.Gameplay;
using MDSM.Inventories;

namespace MDSM.Worlds;

public readonly record struct RockFamily(BlockType Raw, BlockType Crafted, BlockType Slab, BlockType Stairs, BlockType DoubleSlab);

public static class RockContent
{
    static RockContent() { RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle); }

    public static BlockType Limestone { get; private set; }
    public static BlockType LimestoneBricks { get; private set; }
    public static BlockType LimestoneBrickSlab { get; private set; }
    public static BlockType LimestoneBrickStairs { get; private set; }
    public static BlockType DoubleLimestoneBrickSlab { get; private set; }

    public static BlockType Slate { get; private set; }
    public static BlockType SlateTiles { get; private set; }
    public static BlockType SlateTileSlab { get; private set; }
    public static BlockType SlateTileStairs { get; private set; }
    public static BlockType DoubleSlateTileSlab { get; private set; }

    public static BlockType Granite { get; private set; }
    public static BlockType PolishedGranite { get; private set; }
    public static BlockType PolishedGraniteSlab { get; private set; }
    public static BlockType PolishedGraniteStairs { get; private set; }
    public static BlockType DoublePolishedGraniteSlab { get; private set; }

    public static BlockType Basalt { get; private set; }
    public static BlockType BasaltBricks { get; private set; }
    public static BlockType BasaltBrickSlab { get; private set; }
    public static BlockType BasaltBrickStairs { get; private set; }
    public static BlockType DoubleBasaltBrickSlab { get; private set; }

    public static BlockType Marble { get; private set; }
    public static BlockType PolishedMarble { get; private set; }
    public static BlockType PolishedMarbleSlab { get; private set; }
    public static BlockType PolishedMarbleStairs { get; private set; }
    public static BlockType DoublePolishedMarbleSlab { get; private set; }

    public static RockFamily[] Families { get; private set; } = System.Array.Empty<RockFamily>();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsNaturalHostRock(BlockType b)
        => b == BlockType.Stone || b == Limestone || b == Slate || b == Granite || b == Basalt || b == Marble;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsRawRock(BlockType b)
        => b == Limestone || b == Slate || b == Granite || b == Basalt || b == Marble;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsStoneTag(BlockType b)
        => b == BlockType.Cobblestone || IsNaturalHostRock(b);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsDoubleSlab(BlockType b)
        => b == DoubleLimestoneBrickSlab || b == DoubleSlateTileSlab || b == DoublePolishedGraniteSlab
            || b == DoubleBasaltBrickSlab || b == DoublePolishedMarbleSlab;

    public static BlockType SingleSlab(BlockType b)
    {
        if (b == DoubleLimestoneBrickSlab) return LimestoneBrickSlab;
        if (b == DoubleSlateTileSlab) return SlateTileSlab;
        if (b == DoublePolishedGraniteSlab) return PolishedGraniteSlab;
        if (b == DoubleBasaltBrickSlab) return BasaltBrickSlab;
        if (b == DoublePolishedMarbleSlab) return PolishedMarbleSlab;
        return b;
    }

    public static BlockType DoubleSlab(BlockType b)
    {
        if (b == LimestoneBrickSlab) return DoubleLimestoneBrickSlab;
        if (b == SlateTileSlab) return DoubleSlateTileSlab;
        if (b == PolishedGraniteSlab) return DoublePolishedGraniteSlab;
        if (b == BasaltBrickSlab) return DoubleBasaltBrickSlab;
        if (b == PolishedMarbleSlab) return DoublePolishedMarbleSlab;
        return default;
    }

    public static bool IsAnyRockBlock(BlockType b)
    {
        if (IsRawRock(b) || IsDoubleSlab(b)) return true;
        foreach (var f in Families)
            if (b == f.Crafted || b == f.Slab || b == f.Stairs)
                return true;
        return false;
    }

    internal static void Register()
    {
        var rawTraits = new BlockTraits(Mining: new(MiningCategory.Mineral, 1.5f, ToolTier.Wood), Sound: SoundMaterial.Stone);
        var craftedTraits = new BlockTraits(Mining: new(MiningCategory.Mineral, 2.0f, ToolTier.Wood), Sound: SoundMaterial.Stone);

        RockFamily RegisterFamily(string rawKey, string rawName, int rawTile, string craftedKey, string craftedName, string shapePrefix, int craftedTile)
        {
            TextureRegistries.Terrain.Alias(new("mdsm:block/" + rawKey + "/side"), rawTile);
            var raw = RuntimeContent.RegisterBlock(
                new("mdsm:" + rawKey),
                new(rawName, true, true, BlockShape.Cube, rawTile, MiningSeconds: 2.25f),
                traits: rawTraits);
            RuntimeContent.RegisterItem(
                new("mdsm:" + rawKey),
                new(rawName, Category: CreativeCategory.NaturalBlocks),
                raw);

            BlockType AddCrafted(string key, string name, BlockShape shape = BlockShape.Cube, bool hidden = false)
            {
                TextureRegistries.Terrain.Alias(new("mdsm:block/" + key + "/side"), craftedTile);
                BlockStateSchema schema = shape is BlockShape.Slab or BlockShape.Stairs
                    ? new(new[] { ("facing", "north", new[] { "north", "east", "south", "west" }), ("half", "bottom", new[] { "bottom", "top" }) })
                    : null;
                var b = RuntimeContent.RegisterBlock(
                    new("mdsm:" + key),
                    new(name, true, shape == BlockShape.Cube, shape, craftedTile, Placeable: !hidden, MiningSeconds: 3f),
                    schema,
                    craftedTraits);
                if (!hidden)
                    RuntimeContent.RegisterItem(new("mdsm:" + key), new(name, Category: CreativeCategory.BuildingBlocks), b);
                return b;
            }

            string prefixName = shapePrefix.ToUpperInvariant().Replace('_', ' ');
            var crafted = AddCrafted(craftedKey, craftedName);
            var slab = AddCrafted(shapePrefix + "_slab", prefixName + " SLAB", BlockShape.Slab);
            var stairs = AddCrafted(shapePrefix + "_stairs", prefixName + " STAIRS", BlockShape.Stairs);
            var dbl = AddCrafted("double_" + shapePrefix + "_slab", "DOUBLE " + prefixName + " SLAB", hidden: true);
            return new RockFamily(raw, crafted, slab, stairs, dbl);
        }

        var lime = RegisterFamily("limestone", "LIMESTONE", 242, "limestone_bricks", "LIMESTONE BRICKS", "limestone_brick", 243);
        Limestone = lime.Raw; LimestoneBricks = lime.Crafted; LimestoneBrickSlab = lime.Slab; LimestoneBrickStairs = lime.Stairs; DoubleLimestoneBrickSlab = lime.DoubleSlab;

        var slate = RegisterFamily("slate", "SLATE", 244, "slate_tiles", "SLATE TILES", "slate_tile", 245);
        Slate = slate.Raw; SlateTiles = slate.Crafted; SlateTileSlab = slate.Slab; SlateTileStairs = slate.Stairs; DoubleSlateTileSlab = slate.DoubleSlab;

        var granite = RegisterFamily("granite", "GRANITE", 246, "polished_granite", "POLISHED GRANITE", "polished_granite", 247);
        Granite = granite.Raw; PolishedGranite = granite.Crafted; PolishedGraniteSlab = granite.Slab; PolishedGraniteStairs = granite.Stairs; DoublePolishedGraniteSlab = granite.DoubleSlab;

        var basalt = RegisterFamily("basalt", "BASALT", 248, "basalt_bricks", "BASALT BRICKS", "basalt_brick", 249);
        Basalt = basalt.Raw; BasaltBricks = basalt.Crafted; BasaltBrickSlab = basalt.Slab; BasaltBrickStairs = basalt.Stairs; DoubleBasaltBrickSlab = basalt.DoubleSlab;

        var marble = RegisterFamily("marble", "MARBLE", 250, "polished_marble", "POLISHED MARBLE", "polished_marble", 251);
        Marble = marble.Raw; PolishedMarble = marble.Crafted; PolishedMarbleSlab = marble.Slab; PolishedMarbleStairs = marble.Stairs; DoublePolishedMarbleSlab = marble.DoubleSlab;

        Families = new[] { lime, slate, granite, basalt, marble };
    }
}
