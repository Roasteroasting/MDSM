using System;
using System.Collections.Generic;
using MDSM.Inventories;
using MDSM.Worlds;

namespace MDSM.Gameplay;

/// <summary>
/// Ordered heat-resistance ranking for tools, armor, and subterranean depth layers.
/// Future content phases assign a HeatTier via ItemDefinition metadata without modifying heat math.
/// </summary>
public enum HeatTier : byte
{
    None = 0,
    Wood = 1,
    Stone = 2,
    Iron = 3,
    Diamond = 4,
    Obsidian = 5,
    Titanium = 6,
    HardenedSteel = 7,
    Tantalum = 8,
    TungstenCarbide = 9,
    TantalumHafniumCarbide = 10
}

/// <summary>
/// Declarative descriptor for a vertical subterranean depth/heat layer.
/// Both MinY and MaxY are inclusive block coordinates.
/// </summary>
public sealed record DepthLayerDefinition(
    int Index,
    string Name,
    int MinY,
    int MaxY,
    bool HasHeat,
    HeatTier MinArmorHeatTier,
    HeatTier MinToolHeatTier,
    float ItemBurnSeconds,
    double BaseHeatDamagePerTick,
    double HeatTickIntervalSeconds,
    double ArmorDrainIntervalSeconds);

/// <summary>
/// Per-player periodic heat damage and armor durability drain timers.
/// Shared by local EnvironmentalHazards and multiplayer RemotePlayerSession.
/// </summary>
public struct DepthHeatTracker
{
    public double HeatDamageSeconds;
    public double ArmorDrainSeconds;

    public void Reset()
    {
        HeatDamageSeconds = 0;
        ArmorDrainSeconds = 0;
    }
}

/// <summary>
/// Central data-driven depth and subterranean heat registry.
/// </summary>
public static class DepthHeatSystem
{
    // ASCII hyphen: PixelFont does not include an em-dash glyph.
    public const string OverheatedStatus = "OVERHEATED - TOO DEEP";
    public const int HeatStartY = 0;
    public const double MaxHeatDepth = 1024.0;
    private const double EntryFadeBlocks = 24.0;
    private const int ArmorSlotCount = 4;

    private static readonly DepthLayerDefinition[] LayerTable =
    {
        new(0, "Surface / Crust",     0,            int.MaxValue, false, HeatTier.None,                   HeatTier.None,                   float.PositiveInfinity, 0.0, 0.0,  0.0),
        new(1, "Mantle Layer 1",     -127,         -1,            true,  HeatTier.Iron,                   HeatTier.Stone,                  30f,                    1.5, 1.5,  2.0),
        new(2, "Mantle Layer 2",     -255,         -128,          true,  HeatTier.Diamond,                HeatTier.Iron,                   20f,                    2.0, 1.35, 1.75),
        new(3, "Mantle Layer 3",     -383,         -256,          true,  HeatTier.Obsidian,               HeatTier.Diamond,                10f,                    2.5, 1.2,  1.5),
        new(4, "Mantle Layer 4",     -511,         -384,          true,  HeatTier.Titanium,               HeatTier.Obsidian,                5f,                    3.0, 1.1,  1.25),
        new(5, "Mantle Layer 5",     -639,         -512,          true,  HeatTier.HardenedSteel,          HeatTier.Titanium,                3f,                    3.5, 1.0,  1.0),
        new(6, "Outer Core Layer 1", -767,         -640,          true,  HeatTier.Tantalum,               HeatTier.HardenedSteel,           1f,                    4.5, 0.9,  0.85),
        new(7, "Outer Core Layer 2", -895,         -768,          true,  HeatTier.TungstenCarbide,        HeatTier.Tantalum,                0f,                    5.5, 0.8,  0.7),
        new(8, "Inner Core",         int.MinValue, -896,          true,  HeatTier.TantalumHafniumCarbide, HeatTier.TantalumHafniumCarbide,  0f,                    7.0, 0.7,  0.5),
    };

    public static IReadOnlyList<DepthLayerDefinition> Layers => LayerTable;

    public static bool IsHeatedDepth(int y) => y < HeatStartY;

    public static bool IsHeatedDepth(double y) => Math.Floor(y) < HeatStartY;

    public static DepthLayerDefinition GetLayerAtY(int y)
    {
        if (y >= HeatStartY) return LayerTable[0];
        for (int i = 1; i < LayerTable.Length; i++)
        {
            var layer = LayerTable[i];
            if (y <= layer.MaxY && y >= layer.MinY)
                return layer;
        }
        return LayerTable[^1];
    }

    public static DepthLayerDefinition GetLayerAtY(double y) => GetLayerAtY((int)Math.Floor(y));

    public static HeatTier FromToolTier(ToolTier tier) => tier switch
    {
        ToolTier.Wood => HeatTier.Wood,
        ToolTier.Stone => HeatTier.Stone,
        ToolTier.Iron => HeatTier.Iron,
        ToolTier.Diamond => HeatTier.Diamond,
        ToolTier.Obsidian => HeatTier.Obsidian,
        ToolTier.Titanium => HeatTier.Titanium,
        ToolTier.HardenedSteel => HeatTier.HardenedSteel,
        ToolTier.Tantalum => HeatTier.Tantalum,
        ToolTier.TungstenCarbide => HeatTier.TungstenCarbide,
        ToolTier.TantalumHafniumCarbide => HeatTier.TantalumHafniumCarbide,
        _ => HeatTier.None
    };

    public static HeatTier FromArmorMaterial(ArmorMaterial material) => material switch
    {
        ArmorMaterial.Leather => HeatTier.None,
        ArmorMaterial.Wood => HeatTier.Wood,
        ArmorMaterial.Stone => HeatTier.Stone,
        ArmorMaterial.Iron => HeatTier.Iron,
        ArmorMaterial.Diamond => HeatTier.Diamond,
        ArmorMaterial.Obsidian => HeatTier.Obsidian,
        ArmorMaterial.Titanium => HeatTier.Titanium,
        ArmorMaterial.HardenedSteel => HeatTier.HardenedSteel,
        ArmorMaterial.Tantalum => HeatTier.Tantalum,
        ArmorMaterial.TungstenCarbide => HeatTier.TungstenCarbide,
        ArmorMaterial.TantalumHafniumCarbide => HeatTier.TantalumHafniumCarbide,
        _ => HeatTier.None
    };

    public static string TierDisplayName(HeatTier tier) => tier switch
    {
        HeatTier.None => "None",
        HeatTier.Wood => "Wood",
        HeatTier.Stone => "Stone",
        HeatTier.Iron => "Iron",
        HeatTier.Diamond => "Diamond",
        HeatTier.Obsidian => "Obsidian",
        HeatTier.Titanium => "Titanium",
        HeatTier.HardenedSteel => "Hardened Steel",
        HeatTier.Tantalum => "Tantalum",
        HeatTier.TungstenCarbide => "Tungsten Carbide",
        HeatTier.TantalumHafniumCarbide => "Tantalum Hafnium Carbide",
        _ => tier.ToString()
    };

    public static HeatTier GetItemHeatTier(ItemId item) => Items.Get(item).HeatTier;

    public static HeatTier GetItemHeatTier(ItemStack stack) => stack.IsEmpty ? HeatTier.None : Items.Get(stack.Item).HeatTier;

    public static bool IsWoodTool(ItemId item)
    {
        var def = Items.Get(item);
        return def.Tool != ToolKind.None && def.HeatTier == HeatTier.Wood;
    }

    public static bool IsWoodArmor(ItemId item)
    {
        var def = Items.Get(item);
        return def.Armor != ArmorSlot.None && def.HeatTier == HeatTier.Wood;
    }

    public static bool HasWoodArmor(Inventory equipment)
    {
        if (equipment == null) return false;
        for (int i = 0; i < ArmorSlotCount; i++)
        {
            var stack = equipment.Equipped(i);
            if (!stack.IsEmpty && IsWoodArmor(stack.Item))
                return true;
        }
        return false;
    }

    public static bool HasWoodArmor(Player player) => HasWoodArmor(player?.Equipment);

    public static HeatTier GetEffectiveArmorHeatTier(Inventory equipment)
    {
        if (equipment == null) return HeatTier.None;
        HeatTier minTier = HeatTier.TantalumHafniumCarbide;
        for (int i = 0; i < ArmorSlotCount; i++)
        {
            var stack = equipment.Equipped(i);
            if (stack.IsEmpty) return HeatTier.None;
            HeatTier slotTier = Items.Get(stack.Item).HeatTier;
            if (slotTier < minTier) minTier = slotTier;
        }
        return minTier;
    }

    public static HeatTier GetPlayerEffectiveArmorHeatTier(Player player) => GetEffectiveArmorHeatTier(player?.Equipment);

    public static bool IsPlayerProtectedAtY(Player player, int y)
    {
        var layer = GetLayerAtY(y);
        return !layer.HasHeat || GetPlayerEffectiveArmorHeatTier(player) >= layer.MinArmorHeatTier;
    }

    public static bool IsPlayerProtectedAtY(Inventory equipment, int y)
    {
        var layer = GetLayerAtY(y);
        return !layer.HasHeat || GetEffectiveArmorHeatTier(equipment) >= layer.MinArmorHeatTier;
    }

    public static string ShortLayerName(DepthLayerDefinition layer) => layer?.Index switch
    {
        0 => "SURFACE",
        1 => "MANTLE 1",
        2 => "MANTLE 2",
        3 => "MANTLE 3",
        4 => "MANTLE 4",
        5 => "MANTLE 5",
        6 => "OUTER CORE 1",
        7 => "OUTER CORE 2",
        8 => "INNER CORE",
        _ => layer?.Name?.ToUpperInvariant() ?? "UNKNOWN"
    };

    public static string ShortTierName(HeatTier tier) => tier switch
    {
        HeatTier.None => "NONE",
        HeatTier.Wood => "WOOD",
        HeatTier.Stone => "STONE",
        HeatTier.Iron => "IRON",
        HeatTier.Diamond => "DIAMOND",
        HeatTier.Obsidian => "OBSIDIAN",
        HeatTier.Titanium => "TITANIUM",
        HeatTier.HardenedSteel => "H. STEEL",
        HeatTier.Tantalum => "TANTALUM",
        HeatTier.TungstenCarbide => "T. CARBIDE",
        HeatTier.TantalumHafniumCarbide => "THC",
        _ => tier.ToString().ToUpperInvariant()
    };

    public static bool IsPlayerProtectedAtY(Player player, double y) => IsPlayerProtectedAtY(player, (int)Math.Floor(y));

    public static double GetArmorHeatMitigation(Player player, DepthLayerDefinition layer)
    {
        if (layer == null || !layer.HasHeat || layer.MinArmorHeatTier <= HeatTier.None) return 1.0;
        if (GetPlayerEffectiveArmorHeatTier(player) >= layer.MinArmorHeatTier) return 1.0;
        var equipment = player?.Equipment;
        if (equipment == null) return 0.0;

        double required = (int)layer.MinArmorHeatTier;
        double sum = 0.0;
        for (int i = 0; i < ArmorSlotCount; i++)
        {
            var stack = equipment.Equipped(i);
            if (stack.IsEmpty) continue;
            var def = Items.Get(stack.Item);
            if (def.HeatTier > HeatTier.None)
                sum += Math.Min((int)def.HeatTier, (int)layer.MinArmorHeatTier) / required;
            else if (def.ArmorPoints > 0)
                sum += 0.05;
        }
        double coverage = sum / ArmorSlotCount;
        return Math.Clamp(coverage * 0.75, 0.0, 0.75);
    }

    public static double ComputeHeatDamage(Player player, DepthLayerDefinition layer)
    {
        if (layer == null || !layer.HasHeat || GetPlayerEffectiveArmorHeatTier(player) >= layer.MinArmorHeatTier)
            return 0.0;
        return layer.BaseHeatDamagePerTick * (1.0 - GetArmorHeatMitigation(player, layer));
    }

    public static int GetToolDurabilityMultiplier(ItemId item, int y)
    {
        var layer = GetLayerAtY(y);
        if (!layer.HasHeat) return 1;
        var def = Items.Get(item);
        if (def.Tool == ToolKind.None) return 1;
        int deficit = (int)layer.MinToolHeatTier - (int)def.HeatTier;
        return deficit > 0 ? 2 * deficit : 1;
    }

    public static int ComputeToolDurabilityLoss(ItemStack tool, int y)
    {
        if (tool.IsEmpty || tool.Durability <= 0) return 0;
        if (!IsHeatedDepth(y)) return 1;
        if (IsWoodTool(tool.Item)) return tool.Durability;
        return GetToolDurabilityMultiplier(tool.Item, y);
    }

    /// <summary>
    /// Extension hook for Phase 3 Obsidian Sacks and any future heat-proof items.
    /// </summary>
    public static bool IsHeatProofItem(ItemStack stack) => !stack.IsEmpty && Items.Get(stack.Item).HeatProof;

    public static float GetHeatVisualIntensity(double y)
    {
        if (y >= HeatStartY) return 0f;
        double depth = -y;
        double fadeT = Math.Clamp(depth / EntryFadeBlocks, 0.0, 1.0);
        double entryFade = fadeT * fadeT * (3.0 - 2.0 * fadeT);
        double raw = Math.Clamp(depth / MaxHeatDepth, 0.0, 1.0);
        return (float)(entryFade * (0.12 + 0.88 * raw));
    }

    public static bool IsPoweredMachine(BlockType block) =>
        AdvancedProcessing.Machine(block)
        || block is BlockType.CoalGenerator or BlockType.SolarPanel or BlockType.AccessPanel or BlockType.OutputPanel or BlockType.PowerSwitch
        || IndustrialContent.Controller(block)
        || IndustrialContent.Storage(block)
        || block == IndustrialContent.ArcLamp
        || HouseholdElectrical.IsBlock(block);

    public static bool IsMachineOverheated(BlockType block, int y) => IsHeatedDepth(y) && IsPoweredMachine(block);

    public static string GetMachineOverheatBanner(BlockContainer container)
        => container != null && IsMachineOverheated(container.Block, container.Cell.Y) ? OverheatedStatus : null;

    public static void UpdatePlayerHeat(Player player, World world, ref DepthHeatTracker tracker, double dt, out bool armorWorn)
    {
        armorWorn = false;
        if (player == null || world == null || !double.IsFinite(dt) || dt <= 0 || player.Creative || player.IsDead)
        {
            tracker.Reset();
            return;
        }
        int y = (int)Math.Floor(player.AbsolutePosition.Y);
        var layer = GetLayerAtY(y);
        if (!layer.HasHeat || IsPlayerProtectedAtY(player, y))
        {
            tracker.Reset();
            return;
        }
        if (player.IsInvulnerable) return;

        tracker.HeatDamageSeconds += dt;
        while (tracker.HeatDamageSeconds >= layer.HeatTickIntervalSeconds - 1e-7 && !player.IsDead)
        {
            tracker.HeatDamageSeconds = Math.Max(0, tracker.HeatDamageSeconds - layer.HeatTickIntervalSeconds);
            double dmg = ComputeHeatDamage(player, layer) * player.Settings.DamageMultiplier;
            if (dmg > 0)
                player.TakeDamage(dmg, invulnerability: true, bypassArmor: true, invulnerabilitySeconds: 0);
        }

        tracker.ArmorDrainSeconds += dt;
        while (tracker.ArmorDrainSeconds >= layer.ArmorDrainIntervalSeconds - 1e-7 && !player.IsDead)
        {
            tracker.ArmorDrainSeconds = Math.Max(0, tracker.ArmorDrainSeconds - layer.ArmorDrainIntervalSeconds);
            var equipment = player.Equipment;
            if (equipment == null) continue;
            bool anyEquipped = false;
            for (int i = 0; i < ArmorSlotCount; i++)
            {
                if (!equipment.Equipped(i).IsEmpty) { anyEquipped = true; break; }
            }
            if (anyEquipped)
            {
                equipment.WearArmor();
                armorWorn = true;
            }
        }
    }
}
