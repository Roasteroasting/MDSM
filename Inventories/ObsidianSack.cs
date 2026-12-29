using System;
using System.Collections.Generic;
using MDSM.Worlds;

namespace MDSM.Inventories;

/// <summary>
/// Immutable, value-semantic contents of an Obsidian Sack (bundle-style container).
/// Weight capacity is 64 (64-stack items cost 1, 16-stack cost 4, 2-stack cost 32, unstackables cost 64).
/// Nesting sacks inside sacks is strictly prohibited.
/// </summary>
public sealed class SackContents : IEquatable<SackContents>
{
    public const int MaxWeight = 64;

    private readonly ItemStack[] _entries;
    public IReadOnlyList<ItemStack> Entries => _entries;
    public int Count => _entries.Length;
    public bool IsEmpty => _entries.Length == 0;
    public int UsedWeight { get; }
    public int RemainingWeight => MaxWeight - UsedWeight;

    private SackContents(ItemStack[] entries, int usedWeight)
    {
        _entries = entries;
        UsedWeight = usedWeight;
    }

    public static int ItemWeight(ItemId item)
    {
        int limit = Items.StackLimit(item);
        if (limit <= 1) return MaxWeight;
        return Math.Max(1, MaxWeight / Math.Clamp(limit, 1, MaxWeight));
    }

    public static int StackWeight(ItemStack stack)
        => stack.IsEmpty ? 0 : ItemWeight(stack.Item) * stack.Count;

    public static SackContents FromEntries(ReadOnlySpan<ItemStack> entries)
    {
        if (entries.IsEmpty) return null;
        int total = 0;
        var valid = new List<ItemStack>(entries.Length);
        for (int i = 0; i < entries.Length; i++)
        {
            ItemStack entry = entries[i];
            if (entry.IsEmpty) continue;
            if (entry.Item == SubterraneanContent.ObsidianSack || entry.Sack != null)
                throw new ArgumentException("Obsidian Sacks cannot be nested inside another sack.");
            int weight = StackWeight(entry);
            total += weight;
            if (total > MaxWeight)
                throw new ArgumentException("Obsidian Sack contents exceed weight capacity.");
            valid.Add(entry);
        }
        return valid.Count == 0 ? null : new SackContents(valid.ToArray(), total);
    }

    public ItemStack this[int index] => _entries[index];

    public bool Equals(SackContents other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null || UsedWeight != other.UsedWeight || _entries.Length != other._entries.Length) return false;
        for (int i = 0; i < _entries.Length; i++)
            if (_entries[i] != other._entries[i]) return false;
        return true;
    }

    public override bool Equals(object obj) => obj is SackContents other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(UsedWeight);
        for (int i = 0; i < _entries.Length; i++)
            hash.Add(_entries[i]);
        return hash.ToHashCode();
    }
}

public static class ObsidianSack
{
    public const int MaxWeight = SackContents.MaxWeight;

    public static bool IsSack(ItemStack stack)
        => !stack.IsEmpty && stack.Item == SubterraneanContent.ObsidianSack;

    public static int UsedWeight(ItemStack sackStack)
        => sackStack.Sack?.UsedWeight ?? 0;

    public static bool CanInsert(ItemStack sackStack, ItemStack incoming)
    {
        if (!IsSack(sackStack) || incoming.IsEmpty) return false;
        if (incoming.Item == SubterraneanContent.ObsidianSack || incoming.Sack != null) return false;
        int remaining = MaxWeight - UsedWeight(sackStack);
        return remaining >= SackContents.ItemWeight(incoming.Item);
    }

    public static bool TryInsert(ItemStack sackStack, ItemStack incoming, out ItemStack updatedSack, out ItemStack remainder)
    {
        updatedSack = sackStack;
        remainder = incoming;
        if (!CanInsert(sackStack, incoming)) return false;

        int unitWeight = SackContents.ItemWeight(incoming.Item);
        int used = UsedWeight(sackStack);
        int canFit = Math.Min(incoming.Count, (MaxWeight - used) / unitWeight);
        if (canFit <= 0) return false;

        var existing = sackStack.Sack?.Entries;
        var list = existing != null ? new List<ItemStack>(existing.Count + 1) : new List<ItemStack>(1);
        if (existing != null)
            for (int i = 0; i < existing.Count; i++) list.Add(existing[i]);

        int left = canFit;
        // Merge into compatible existing entries first (only when stackable).
        if (incoming.Limit > 1)
        {
            for (int i = 0; i < list.Count && left > 0; i++)
            {
                if (!list[i].Compatible(incoming)) continue;
                int space = list[i].Limit - list[i].Count;
                if (space <= 0) continue;
                int merge = Math.Min(space, left);
                list[i] = list[i].WithCount(list[i].Count + merge);
                left -= merge;
            }
        }
        // Append remaining count at the top for LIFO extraction.
        if (left > 0)
            list.Add(incoming.WithCount(left));

        updatedSack = sackStack.WithSack(SackContents.FromEntries(list.ToArray()));
        remainder = incoming.WithCount(incoming.Count - canFit);
        return true;
    }

    public static bool TryExtractTop(ItemStack sackStack, out ItemStack extracted, out ItemStack updatedSack)
    {
        extracted = default;
        updatedSack = sackStack;
        if (!IsSack(sackStack) || sackStack.Sack is not { IsEmpty: false } contents) return false;

        int last = contents.Count - 1;
        extracted = contents[last];
        if (last == 0)
        {
            updatedSack = sackStack.WithSack(null);
            return true;
        }
        var next = new ItemStack[last];
        for (int i = 0; i < last; i++) next[i] = contents[i];
        updatedSack = sackStack.WithSack(SackContents.FromEntries(next));
        return true;
    }
}
