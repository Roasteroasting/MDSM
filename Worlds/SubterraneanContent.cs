using System;
using System.Collections.Generic;
using MDSM.Audio;
using MDSM.ContentModel;
using MDSM.Gameplay;
using MDSM.Inventories;

namespace MDSM.Worlds;

/// <summary>
/// Data-driven registration for Phases 3-5 subterranean progression content:
/// Obsidian Sacks, Locator Glasses, Fairy Dust, and Paired Teleporters.
/// </summary>
public static class SubterraneanContent
{
    public const int TeleporterTopTile = TextureRegistries.TerrainPage2FirstTile + 46;  // 302
    public const int TeleporterSideTile = TextureRegistries.TerrainPage2FirstTile + 47; // 303
    public const int TeleporterPadTexels = 3;
    public const float TeleporterPadHeight = TeleporterPadTexels / 16f; // 0.1875f (trapdoor-height pad)

    public const int ObsidianSackSprite = TextureRegistries.ItemsPage2FirstTile + 51;   // 307
    public const int LocatorGlassesSprite = TextureRegistries.ItemsPage2FirstTile + 52; // 308
    public const int FairyDustSprite = TextureRegistries.ItemsPage2FirstTile + 53;      // 309

    public static ItemId ObsidianSack { get; private set; }
    public static ItemId LocatorGlasses { get; private set; }
    public static ItemId FairyDust { get; private set; }
    public static BlockType TeleporterBlock { get; private set; }
    public static ItemId TeleporterItem { get; private set; }

    public static string ShortPairTag(Guid pairId)
        => pairId == Guid.Empty ? "" : pairId.ToString("N")[..6].ToUpperInvariant();

    internal static void Register()
    {
        ObsidianSack = RuntimeContent.RegisterItem(
            new ContentKey("mdsm:obsidian_sack"),
            new ItemDefinition(
                "OBSIDIAN SACK",
                StackLimit: 1,
                Sprite: ObsidianSackSprite,
                Category: CreativeCategory.Tools,
                HeatProof: true));

        LocatorGlasses = RuntimeContent.RegisterItem(
            new ContentKey("mdsm:locator_glasses"),
            new ItemDefinition(
                "LOCATOR GLASSES",
                StackLimit: 1,
                Sprite: LocatorGlassesSprite,
                Armor: ArmorSlot.Face,
                ArmorPoints: 0,
                Category: CreativeCategory.Tools));

        FairyDust = RuntimeContent.RegisterItem(
            new ContentKey("mdsm:fairy_dust"),
            new ItemDefinition(
                "FAIRY DUST",
                StackLimit: 64,
                Sprite: FairyDustSprite,
                Category: CreativeCategory.Ingredients));

        TeleporterBlock = RuntimeContent.RegisterBlock(
            new ContentKey("mdsm:teleporter"),
            new BlockDefinition(
                "TELEPORTER",
                Solid: true,
                Opaque: false,
                Shape: BlockShape.Pad,
                SideTile: TeleporterSideTile,
                TopTile: TeleporterTopTile,
                BottomTile: TeleporterSideTile,
                Placeable: true,
                MiningSeconds: 0.6f),
            traits: new BlockTraits(
                Mining: new MiningProfile(MiningCategory.Fragile, 0.35f, ToolTier.None),
                Sound: SoundMaterial.Metal));

        TeleporterItem = RuntimeContent.RegisterItem(
            new ContentKey("mdsm:teleporter"),
            new ItemDefinition(
                "TELEPORTER",
                StackLimit: 2,
                Sprite: -1,
                Category: CreativeCategory.FunctionalBlocks),
            placement: TeleporterBlock);
    }

    internal static void AddRecipes(List<ShapedRecipe> recipes)
    {
        ItemId str = Items.String;
        ItemId leather = Items.Leather;
        ItemId obsidian = Items.FromBlock(BlockType.Obsidian);
        ItemId iron = Items.IronIngot;
        ItemId wire = Items.CopperWire;
        ItemId glass = Items.FromBlock(BlockType.Glass);
        ItemId steel = IndustrialContent.SteelIngot;

        // Obsidian Sack (Standard 3x3): . S . / L O L / L O L -> 1 Obsidian Sack
        recipes.Add(new ShapedRecipe(3, 3, new[]
        {
            default, new CraftingIngredient(str), default,
            new CraftingIngredient(leather), new CraftingIngredient(obsidian), new CraftingIngredient(leather),
            new CraftingIngredient(leather), new CraftingIngredient(obsidian), new CraftingIngredient(leather),
        }, new ItemStack(ObsidianSack, 1)));

        // Locator Glasses (Standard 3x2): I W I / G I G -> 1 Locator Glasses
        recipes.Add(new ShapedRecipe(3, 2, new[]
        {
            new CraftingIngredient(iron), new CraftingIngredient(wire), new CraftingIngredient(iron),
            new CraftingIngredient(glass), new CraftingIngredient(iron), new CraftingIngredient(glass),
        }, new ItemStack(LocatorGlasses, 1)));

        // Paired Teleporters (Metalworking 3x3): W S W / S F S / W S W -> 2 bound Teleporters
        recipes.Add(new ShapedRecipe(3, 3, new[]
        {
            new CraftingIngredient(wire), new CraftingIngredient(steel), new CraftingIngredient(wire),
            new CraftingIngredient(steel), new CraftingIngredient(FairyDust), new CraftingIngredient(steel),
            new CraftingIngredient(wire), new CraftingIngredient(steel), new CraftingIngredient(wire),
        }, new ItemStack(TeleporterItem, 2), station: CraftingStation.Metalworking));
    }
}
