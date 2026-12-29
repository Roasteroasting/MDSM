using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;

namespace MDSM.UI;

internal static class ItemTooltips
{
    internal readonly record struct TooltipContent(string Title, string[] Details, int MaxCharacters);

    public static readonly Color DetailColor = new(120, 175, 255);

    public static TooltipContent Build(ItemStack stack)
    {
        if (stack.IsEmpty) return new("", Array.Empty<string>(), 0);

        string title = stack.CustomName != null
            ? $"NAMETAG: {stack.CustomName}"
            : Items.Name(stack.Item);

        ItemDefinition def = Items.Get(stack.Item);
        List<string> lines = null;
        void Add(string line)
        {
            lines ??= new List<string>(4);
            lines.Add(line);
        }

        if (def.Armor != ArmorSlot.None && def.ArmorPoints > 0)
            Add($"+{def.ArmorPoints} AP");

        if (def.AttackDamage > 0)
            Add($"+{def.AttackDamage} DP");

        if (def.AttackCooldown > 0f && MathF.Abs(def.AttackCooldown - CombatController.AttackCooldown) > 0.01f)
        {
            if (def.AttackCooldown <= 0.24f) Add("ULTRA FAST SWING");
            else if (def.AttackCooldown < 0.35f) Add("FAST SWING");
            else if (def.AttackCooldown >= 0.70f) Add("VERY SLOW SWING");
            else if (def.AttackCooldown > 0.45f) Add("SLOW SWING");
        }

        if (def.IgniteSeconds > 0f)
            Add($"IGNITES MOBS ({def.IgniteSeconds:0}S)");

        if (def.Tool == ToolKind.Pickaxe && def.Tier >= ToolTier.TantalumHafniumCarbide)
            Add("BREAKS BEDROCK");

        if (def.Tool == ToolKind.GlassCutter)
            Add("RECOVERS GLASS");

        if (def.MovementSpeedBonus > 0f)
            Add($"+{def.MovementSpeedBonus * 100f:0.#}% SPEED");
        else if (def.MovementSpeedBonus < 0f)
            Add($"{def.MovementSpeedBonus * 100f:0.#}% SPEED");

        if (def.SetFallDamageImmune)
            Add("FULL SET: NO FALL DMG");

        if (stack.Item == Items.RunningBoots)
            Add("SPRINT SPEED BOOST");
        else if (stack.Item == WildlifeContent.DesertBoots)
            Add("FAST ON SAND");
        else if (stack.Item == WildlifeContent.FurBoots)
            Add("ICE TRACTION");

        if (stack.Item == SubterraneanContent.LocatorGlasses)
            Add("FACE VISOR: HUD TELEMETRY");

        if (stack.Item == SubterraneanContent.TeleporterItem)
        {
            if (stack.PairId != Guid.Empty)
                Add($"PAIR #{SubterraneanContent.ShortPairTag(stack.PairId)}");
            Add("LINKED TELEPORTER PAD");
        }

        if (stack.Item == SubterraneanContent.ObsidianSack)
        {
            int used = ObsidianSack.UsedWeight(stack);
            Add("HEAT-PROOF BUNDLE");
            Add($"SPACE {used}/{ObsidianSack.MaxWeight}");
            if (stack.Sack is { IsEmpty: false } sack)
            {
                int shown = Math.Min(4, sack.Count);
                for (int i = 0; i < shown; i++)
                {
                    var entry = sack[sack.Count - 1 - i];
                    Add($"- {entry.Count}X {Items.Name(entry.Item)}");
                }
                if (sack.Count > shown)
                    Add($"+{sack.Count - shown} MORE...");
            }
        }

        if (def.Durability > 0)
            Add($"DURABILITY {stack.Durability}/{def.Durability}");

        string[] details = lines == null ? Array.Empty<string>() : lines.ToArray();
        int maxChars = title.Length;
        for (int i = 0; i < details.Length; i++)
            if (details[i].Length > maxChars) maxChars = details[i].Length;

        return new TooltipContent(title, details, maxChars);
    }
}
