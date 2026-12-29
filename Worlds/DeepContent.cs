using System;
using System.Runtime.CompilerServices;
using MDSM.Audio;
using MDSM.ContentModel;
using MDSM.Gameplay;
using MDSM.Inventories;

namespace MDSM.Worlds;

/// <summary>
/// Phase 2 subterranean progression content: 5 deep ores, 6 ingots/alloys, and 5 full gear tiers
/// integrated declaratively with DepthHeatSystem, geological host-rock ore variants, and items-2.png.
/// </summary>
public static class DeepContent
{
    static DeepContent()
    {
        RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle);
    }

    public readonly record struct TierSpec(
        ToolTier ToolTier,
        ArmorMaterial ArmorMaterial,
        HeatTier HeatTier,
        string Prefix,
        string DisplayName,
        int ToolDurability,
        float MiningSpeed,
        int SwordDamage,
        int ToolDamage,
        float AttackCooldown,
        int HelmetPoints,
        int ChestplatePoints,
        int LeggingsPoints,
        int BootsPoints,
        int HelmetDurability,
        int ChestplateDurability,
        int LeggingsDurability,
        int BootsDurability,
        float MovementSpeedBonus,
        bool SetFallDamageImmune,
        int ArmorStyleIndex,
        float IgniteSeconds = 0f);

    public static readonly TierSpec[] TierSpecs =
    {
        new(ToolTier.Titanium, ArmorMaterial.Titanium, HeatTier.Titanium, "titanium", "TITANIUM",
            ToolDurability: 1200, MiningSpeed: 13.5f, SwordDamage: 6, ToolDamage: 2, AttackCooldown: 0.26f,
            HelmetPoints: 3, ChestplatePoints: 7, LeggingsPoints: 5, BootsPoints: 3,
            HelmetDurability: 340, ChestplateDurability: 480, LeggingsDurability: 440, BootsDurability: 310,
            MovementSpeedBonus: 0.075f, SetFallDamageImmune: false, ArmorStyleIndex: 7),

        new(ToolTier.HardenedSteel, ArmorMaterial.HardenedSteel, HeatTier.HardenedSteel, "hardened_steel", "HARDENED STEEL",
            ToolDurability: 10000, MiningSpeed: 6.5f, SwordDamage: 10, ToolDamage: 4, AttackCooldown: 0.55f,
            HelmetPoints: 4, ChestplatePoints: 10, LeggingsPoints: 8, BootsPoints: 4,
            HelmetDurability: 2800, ChestplateDurability: 4000, LeggingsDurability: 3600, BootsDurability: 2500,
            MovementSpeedBonus: 0f, SetFallDamageImmune: false, ArmorStyleIndex: 8),

        new(ToolTier.Tantalum, ArmorMaterial.Tantalum, HeatTier.Tantalum, "tantalum", "TANTALUM",
            ToolDurability: 1600, MiningSpeed: 8.5f, SwordDamage: 12, ToolDamage: 5, AttackCooldown: 0.40f,
            HelmetPoints: 5, ChestplatePoints: 11, LeggingsPoints: 9, BootsPoints: 5,
            HelmetDurability: 400, ChestplateDurability: 560, LeggingsDurability: 510, BootsDurability: 360,
            MovementSpeedBonus: 0f, SetFallDamageImmune: false, ArmorStyleIndex: 9),

        new(ToolTier.TungstenCarbide, ArmorMaterial.TungstenCarbide, HeatTier.TungstenCarbide, "tungsten_carbide", "TUNGSTEN CARBIDE",
            ToolDurability: 18000, MiningSpeed: 4.5f, SwordDamage: 16, ToolDamage: 7, AttackCooldown: 0.78f,
            HelmetPoints: 6, ChestplatePoints: 13, LeggingsPoints: 10, BootsPoints: 6,
            HelmetDurability: 5200, ChestplateDurability: 7500, LeggingsDurability: 6800, BootsDurability: 4600,
            MovementSpeedBonus: -0.025f, SetFallDamageImmune: false, ArmorStyleIndex: 10),

        new(ToolTier.TantalumHafniumCarbide, ArmorMaterial.TantalumHafniumCarbide, HeatTier.TantalumHafniumCarbide, "tantalum_hafnium_carbide", "THC",
            ToolDurability: 30000, MiningSpeed: 18.0f, SwordDamage: 22, ToolDamage: 9, AttackCooldown: 0.22f,
            HelmetPoints: 7, ChestplatePoints: 15, LeggingsPoints: 11, BootsPoints: 7,
            HelmetDurability: 8500, ChestplateDurability: 12000, LeggingsDurability: 10800, BootsDurability: 7500,
            MovementSpeedBonus: 0f, SetFallDamageImmune: true, ArmorStyleIndex: 11, IgniteSeconds: 6f),
    };

    // Global terrain-2.png handles (base Stone tile = +0, host rocks Limestone..Marble = +1..+5).
    public const int TitaniumOreBaseTile = TextureRegistries.TerrainPage2FirstTile + 16;   // 272..277
    public const int MolybdenumOreBaseTile = TextureRegistries.TerrainPage2FirstTile + 22; // 278..283
    public const int TantalumOreBaseTile = TextureRegistries.TerrainPage2FirstTile + 28;   // 284..289
    public const int TungstenOreBaseTile = TextureRegistries.TerrainPage2FirstTile + 34;   // 290..295
    public const int HafniumOreBaseTile = TextureRegistries.TerrainPage2FirstTile + 40;    // 296..301

    // Global items-2.png handles (local 0..50).
    private const int Items2 = TextureRegistries.ItemsPage2FirstTile;

    public static BlockType TitaniumOre { get; private set; }
    public static BlockType MolybdenumOre { get; private set; }
    public static BlockType TantalumOre { get; private set; }
    public static BlockType TungstenOre { get; private set; }
    public static BlockType HafniumOre { get; private set; }

    public static ItemId TitaniumIngot { get; private set; }
    public static ItemId MolybdenumIngot { get; private set; }
    public static ItemId HardenedSteelIngot { get; private set; }
    public static ItemId TantalumIngot { get; private set; }
    public static ItemId TungstenCarbideIngot { get; private set; }
    public static ItemId TantalumHafniumCarbideIngot { get; private set; }

    // Indexed by [tier - ToolTier.Titanium, kindIndex] where kindIndex: 0=Pickaxe, 1=Axe, 2=Sword, 3=Shovel, 4=Hoe.
    private static readonly ItemId[,] TierTools = new ItemId[5, 5];
    // Indexed by [material - ArmorMaterial.Titanium, slotIndex] where slotIndex: 0=Helmet, 1=Chestplate, 2=Leggings, 3=Boots.
    private static readonly ItemId[,] TierArmor = new ItemId[5, 4];
    private static readonly System.Collections.Generic.Dictionary<ItemId, int> ArmorStyles = new();

    private static readonly string[] HostPrefixes = { "", "limestone_", "slate_", "granite_", "basalt_", "marble_" };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsDeepOre(BlockType block)
        => block == TitaniumOre || block == MolybdenumOre || block == TantalumOre || block == TungstenOre || block == HafniumOre;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int OreBaseTile(BlockType ore)
    {
        if (ore == TitaniumOre) return TitaniumOreBaseTile;
        if (ore == MolybdenumOre) return MolybdenumOreBaseTile;
        if (ore == TantalumOre) return TantalumOreBaseTile;
        if (ore == TungstenOre) return TungstenOreBaseTile;
        if (ore == HafniumOre) return HafniumOreBaseTile;
        return -1;
    }

    public static ItemId IngotFor(ToolTier tier) => tier switch
    {
        ToolTier.Titanium => TitaniumIngot,
        ToolTier.HardenedSteel => HardenedSteelIngot,
        ToolTier.Tantalum => TantalumIngot,
        ToolTier.TungstenCarbide => TungstenCarbideIngot,
        ToolTier.TantalumHafniumCarbide => TantalumHafniumCarbideIngot,
        _ => throw new ArgumentException("Not a deep progression tier.", nameof(tier))
    };

    public static ItemId Tool(ToolTier tier, ToolKind kind)
    {
        int ti = (int)tier - (int)ToolTier.Titanium;
        int ki = kind switch
        {
            ToolKind.Pickaxe => 0,
            ToolKind.Axe => 1,
            ToolKind.Sword => 2,
            ToolKind.Shovel => 3,
            ToolKind.Hoe => 4,
            _ => -1
        };
        if ((uint)ti >= 5u || ki < 0) throw new ArgumentException("Invalid deep tool tier or kind.");
        return TierTools[ti, ki];
    }

    public static ItemId Armor(ArmorMaterial material, ArmorSlot slot)
    {
        int mi = (int)material - (int)ArmorMaterial.Titanium;
        int si = (int)slot;
        if ((uint)mi >= 5u || (uint)si >= 4u) throw new ArgumentException("Invalid deep armor material or slot.");
        return TierArmor[mi, si];
    }

    public static bool TryGetArmorStyleIndex(ItemId item, out int styleIndex)
        => ArmorStyles.TryGetValue(item, out styleIndex);

    internal static void Register()
    {
        BlockType RegisterOre(string key, string name, int baseTile, float hardness, ToolTier required)
        {
            for (int h = 0; h < HostPrefixes.Length; h++)
                TextureRegistries.Terrain.Alias(new($"mdsm:block/{HostPrefixes[h]}{key}/side"), baseTile + h);

            var traits = new BlockTraits(
                Mining: new MiningProfile(MiningCategory.Mineral, hardness, required),
                Sound: SoundMaterial.Stone);
            var block = RuntimeContent.RegisterBlock(
                new($"mdsm:{key}"),
                new BlockDefinition(name, true, true, BlockShape.Cube, baseTile, MiningSeconds: hardness * 1.5f),
                traits: traits);
            RuntimeContent.RegisterItem(
                new($"mdsm:{key}"),
                new ItemDefinition(name, Category: CreativeCategory.NaturalBlocks),
                block);
            return block;
        }

        TitaniumOre = RegisterOre("titanium_ore", "TITANIUM ORE", TitaniumOreBaseTile, 4f, ToolTier.Diamond);
        MolybdenumOre = RegisterOre("molybdenum_ore", "MOLYBDENUM ORE", MolybdenumOreBaseTile, 5f, ToolTier.Obsidian);
        TantalumOre = RegisterOre("tantalum_ore", "TANTALUM ORE", TantalumOreBaseTile, 6f, ToolTier.Titanium);
        TungstenOre = RegisterOre("tungsten_ore", "TUNGSTEN ORE", TungstenOreBaseTile, 7.5f, ToolTier.HardenedSteel);
        HafniumOre = RegisterOre("hafnium_ore", "HAFNIUM ORE", HafniumOreBaseTile, 9f, ToolTier.TungstenCarbide);

        ItemId RegisterIngot(string key, string name, int localSlot)
        {
            int handle = Items2 + localSlot;
            TextureRegistries.Items.Alias(new($"mdsm:item/{key}"), handle);
            return RuntimeContent.RegisterItem(
                new($"mdsm:{key}"),
                new ItemDefinition(name, Sprite: handle, Category: CreativeCategory.Ingredients));
        }

        TitaniumIngot = RegisterIngot("titanium_ingot", "TITANIUM INGOT", 0);
        MolybdenumIngot = RegisterIngot("molybdenum_ingot", "MOLYBDENUM INGOT", 1);
        HardenedSteelIngot = RegisterIngot("hardened_steel_ingot", "HARDENED STEEL INGOT", 2);
        TantalumIngot = RegisterIngot("tantalum_ingot", "TANTALUM INGOT", 3);
        TungstenCarbideIngot = RegisterIngot("tungsten_carbide_ingot", "TUNGSTEN CARBIDE INGOT", 4);
        TantalumHafniumCarbideIngot = RegisterIngot("tantalum_hafnium_carbide_ingot", "TANTALUM HAFNIUM CARBIDE INGOT", 5);

        ToolKind[] toolKinds = { ToolKind.Pickaxe, ToolKind.Axe, ToolKind.Sword, ToolKind.Shovel, ToolKind.Hoe };
        ArmorSlot[] armorSlots = { ArmorSlot.Helmet, ArmorSlot.Chestplate, ArmorSlot.Leggings, ArmorSlot.Boots };
        int nextSprite = 6;

        for (int ti = 0; ti < TierSpecs.Length; ti++)
        {
            TierSpec spec = TierSpecs[ti];
            for (int ki = 0; ki < toolKinds.Length; ki++)
            {
                ToolKind kind = toolKinds[ki];
                string kindKey = kind.ToString().ToLowerInvariant();
                string key = $"{spec.Prefix}_{kindKey}";
                int handle = Items2 + nextSprite++;
                TextureRegistries.Items.Alias(new($"mdsm:item/{key}"), handle);

                int dmg = kind == ToolKind.Sword ? spec.SwordDamage : kind == ToolKind.Hoe ? 0 : spec.ToolDamage;
                CreativeCategory cat = kind == ToolKind.Sword ? CreativeCategory.Combat : CreativeCategory.Tools;
                TierTools[ti, ki] = RuntimeContent.RegisterItem(
                    new($"mdsm:{key}"),
                    new ItemDefinition(
                        Name: $"{spec.DisplayName} {kind.ToString().ToUpperInvariant()}",
                        StackLimit: 1,
                        Tool: kind,
                        Tier: spec.ToolTier,
                        Durability: spec.ToolDurability,
                        Sprite: handle,
                        Category: cat,
                        HeatTier: spec.HeatTier,
                        MiningSpeed: spec.MiningSpeed,
                        Damage: dmg,
                        AttackCooldown: spec.AttackCooldown,
                        IgniteSeconds: spec.IgniteSeconds));
            }

            int[] points = { spec.HelmetPoints, spec.ChestplatePoints, spec.LeggingsPoints, spec.BootsPoints };
            int[] durabilities = { spec.HelmetDurability, spec.ChestplateDurability, spec.LeggingsDurability, spec.BootsDurability };
            for (int si = 0; si < armorSlots.Length; si++)
            {
                ArmorSlot slot = armorSlots[si];
                string slotKey = slot.ToString().ToLowerInvariant();
                string key = $"{spec.Prefix}_{slotKey}";
                int handle = Items2 + nextSprite++;
                TextureRegistries.Items.Alias(new($"mdsm:item/{key}"), handle);

                ItemId id = RuntimeContent.RegisterItem(
                    new($"mdsm:{key}"),
                    new ItemDefinition(
                        Name: $"{spec.DisplayName} {slot.ToString().ToUpperInvariant()}",
                        StackLimit: 1,
                        Durability: durabilities[si],
                        Sprite: handle,
                        Armor: slot,
                        ArmorPoints: points[si],
                        Category: CreativeCategory.Combat,
                        HeatTier: spec.HeatTier,
                        MovementSpeedBonus: spec.MovementSpeedBonus,
                        SetFallDamageImmune: spec.SetFallDamageImmune));
                TierArmor[ti, si] = id;
                ArmorStyles[id] = spec.ArmorStyleIndex;
            }
        }
    }
}
