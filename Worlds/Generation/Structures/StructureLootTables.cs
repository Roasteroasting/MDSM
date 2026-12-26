using System;
using System.Buffers.Binary;
using MDSM.Inventories;

namespace MDSM.Worlds.Generation.Structures;

internal static class StructureLootTables
{
    private readonly record struct LootEntry(ItemId Item, int MinCount, int MaxCount, int Weight);

    internal static ItemStack[] Populate(int seed, Point3 cell, StructureKind kind)
    {
        var slots = new ItemStack[27];
        ulong baseHash = NoiseMath.Hash(seed ^ 0x534c4f54, cell.X, cell.Y + ((int)kind << 8), cell.Z);
        var rng = new Random(unchecked((int)baseHash));
        int rolls = rng.Next(4, 9);
        uint occupied = 0;
        Span<byte> equipmentId = stackalloc byte[16];

        ReadOnlySpan<LootEntry> table = TableFor(kind);
        int totalWeight = 0;
        for (int i = 0; i < table.Length; i++) totalWeight += table[i].Weight;

        for (int roll = 0; roll < rolls; roll++)
        {
            ItemId item;
            int min = 1, max = 1;

            // Occasional rare iron armor piece in Watchtower
            if (kind == StructureKind.MossyWatchtower && rng.Next(100) < 10)
            {
                item = Items.Armor(ArmorMaterial.Iron, (ArmorSlot)rng.Next(4));
            }
            else if (kind == StructureKind.AlpineRefuge && rng.Next(100) < 12)
            {
                item = rng.Next(2) == 0 ? WildlifeContent.FurBoots : WildlifeContent.FurCoat;
            }
            else
            {
                int pick = rng.Next(totalWeight);
                int acc = 0;
                LootEntry chosen = table[0];
                for (int i = 0; i < table.Length; i++)
                {
                    acc += table[i].Weight;
                    if (pick < acc) { chosen = table[i]; break; }
                }
                item = chosen.Item;
                min = chosen.MinCount;
                max = chosen.MaxCount;
            }

            int limit = Items.StackLimit(item);
            int count = limit <= 1 ? 1 : Math.Clamp(rng.Next(min, max + 1), 1, limit);
            Guid instance = default;
            if (Items.Get(item).Durability > 0)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(equipmentId, NoiseMath.Hash(seed ^ 0x4c4f4944, cell.X + roll, cell.Y, cell.Z));
                BinaryPrimitives.WriteUInt64LittleEndian(equipmentId[8..], NoiseMath.Hash(seed ^ 0x4c554944, cell.X, cell.Y + roll, cell.Z + (int)kind));
                instance = new Guid(equipmentId);
            }
            int slot = DungeonGenerator.LootSlot(rng, ref occupied);
            slots[slot] = new ItemStack(item, count, instanceId: instance);
        }
        return slots;
    }

    private static LootEntry[] TableFor(StructureKind kind) => kind switch
    {
        StructureKind.TrappersCabin => TrappersCabinLoot,
        StructureKind.MossyWatchtower => WatchtowerLoot,
        StructureKind.BogShack => BogShackLoot,
        StructureKind.ScrublandShrine => ScrublandShrineLoot,
        StructureKind.AlpineRefuge => AlpineRefugeLoot,
        _ => TrappersCabinLoot
    };

    private static readonly LootEntry[] TrappersCabinLoot =
    {
        new(WildlifeContent.BearPelt, 1, 2, 10),
        new(WildlifeContent.WolfPelt, 1, 3, 12),
        new(WildlifeContent.FoxPelt, 1, 2, 10),
        new(WildlifeContent.RabbitPelt, 2, 4, 10),
        new(WildlifeContent.DeerAntler, 1, 2, 8),
        new(WildlifeContent.CookedVenison, 1, 1, 12),
        new(WildlifeContent.CookedBearSteak, 1, 1, 8),
        new(WildlifeContent.RoastTurkey, 1, 1, 8),
        new(Items.Arrow, 4, 14, 12),
        new(Items.Bow, 1, 1, 4),
        new(Items.Leather, 2, 5, 10),
        new(Items.String, 2, 6, 10),
        new(Items.Tool(ToolTier.Iron, ToolKind.Axe), 1, 1, 4),
        new(Items.Tool(ToolTier.Stone, ToolKind.Axe), 1, 1, 6),
        new(Items.IronIngot, 1, 3, 8),
        new(Items.Coal, 2, 6, 10),
        new(Items.FromBlock(BlockType.Torch), 4, 12, 12),
        new(Items.Lead, 1, 2, 6),
        new(WildlifeContent.Nametag, 1, 1, 4)
    };

    private static readonly LootEntry[] WatchtowerLoot =
    {
        new(Items.Arrow, 6, 16, 16),
        new(Items.IronIngot, 2, 5, 12),
        new(Items.CopperIngot, 2, 6, 10),
        new(Items.Bow, 1, 1, 6),
        new(Items.Tool(ToolTier.Iron, ToolKind.Sword), 1, 1, 5),
        new(Items.Tool(ToolTier.Stone, ToolKind.Sword), 1, 1, 7),
        new(Items.Feather, 2, 6, 10),
        new(WildlifeContent.PheasantFeather, 2, 5, 8),
        new(Items.Bread, 1, 3, 12),
        new(Items.BakedPotato, 1, 3, 10),
        new(Items.FromBlock(BlockType.Torch), 4, 12, 12),
        new(Items.Flint, 2, 6, 8),
        new(Items.Coal, 3, 8, 10),
        new(Items.Bone, 2, 5, 8),
        new(WildlifeContent.Nametag, 1, 1, 5)
    };

    private static readonly LootEntry[] BogShackLoot =
    {
        new(WildlifeContent.MarshSlime, 2, 5, 14),
        new(WildlifeContent.CookedFrogLegs, 1, 1, 12),
        new(WildlifeContent.RawFrogLegs, 1, 1, 8),
        new(Items.CopperIngot, 2, 5, 12),
        new(WildlifeContent.CopperNugget, 3, 9, 12),
        new(Items.ClayBall, 4, 10, 12),
        new(CoastalContent.Cane, 2, 6, 10),
        new(CoastalContent.Shortbread, 1, 1, 8),
        new(Items.Bread, 1, 3, 10),
        new(Items.FromBlock(BlockType.Torch), 4, 10, 12),
        new(Items.String, 2, 6, 10),
        new(Items.Lead, 1, 2, 8),
        new(Items.Tool(ToolTier.Stone, ToolKind.Shovel), 1, 1, 6),
        new(WildlifeContent.RavenFeather, 1, 4, 8),
        new(WildlifeContent.Nametag, 1, 1, 4)
    };

    private static readonly LootEntry[] ScrublandShrineLoot =
    {
        new(Items.IronIngot, 2, 6, 14),
        new(Items.CopperIngot, 3, 8, 14),
        new(Items.Diamond, 1, 2, 4),
        new(Items.Tool(ToolTier.Iron, ToolKind.Pickaxe), 1, 1, 6),
        new(Items.Tool(ToolTier.Iron, ToolKind.Sword), 1, 1, 5),
        new(WildlifeContent.DesertBoots, 1, 1, 6),
        new(WildlifeContent.CoyotePelt, 1, 3, 10),
        new(WildlifeContent.FoxPelt, 1, 2, 10),
        new(DesertFloraContent.Tuna, 2, 5, 10),
        new(Items.Bread, 1, 3, 10),
        new(Items.Arrow, 4, 12, 10),
        new(WildlifeContent.GoldenFeather, 1, 3, 8),
        new(Items.Bone, 2, 6, 8),
        new(Items.Coal, 2, 6, 8),
        new(Items.FromBlock(BlockType.Torch), 4, 10, 10),
        new(WildlifeContent.Nametag, 1, 1, 7)
    };

    private static readonly LootEntry[] AlpineRefugeLoot =
    {
        new(WildlifeContent.CookedChevon, 1, 1, 12),
        new(WildlifeContent.CookedVenison, 1, 1, 10),
        new(WildlifeContent.CookedBearSteak, 1, 1, 8),
        new(WildlifeContent.GoatHorn, 1, 2, 10),
        new(WildlifeContent.WolfPelt, 1, 3, 12),
        new(Items.Tool(ToolTier.Iron, ToolKind.Pickaxe), 1, 1, 6),
        new(Items.IronIngot, 2, 4, 12),
        new(Items.CopperIngot, 2, 5, 10),
        new(Items.Coal, 3, 9, 12),
        new(Items.Charcoal, 3, 8, 12),
        new(Items.FromBlock(BlockType.Torch), 4, 14, 14),
        new(Items.Bread, 1, 3, 10),
        new(Items.FlintAndSteel, 1, 1, 5),
        new(WildlifeContent.OwlFeather, 1, 4, 8),
        new(WildlifeContent.RavenFeather, 1, 4, 8),
        new(WildlifeContent.Nametag, 1, 1, 5)
    };
}
