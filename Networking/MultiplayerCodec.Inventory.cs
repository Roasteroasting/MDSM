using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MDSM.ContentModel;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Networking;

public static partial class MultiplayerCodec
{
    private const int SafeBatchBytes = NetworkProtocol.MaximumPayloadBytes - 48;
    private const int MaxCustomNameBytes = WildlifeContent.MaxNametagLength * 4;

    internal static void WriteStack(BinaryWriter w, ItemStack stack)
    {
        if (stack.IsEmpty || !Items.IsDefined(stack.Item))
        {
            w.Write((byte)0);
            return;
        }
        byte[] key = Utf8Bytes(RuntimeContent.Key(stack.Item).Value, MaximumKeyBytes);
        w.Write((byte)key.Length);
        w.Write(key);
        w.Write((byte)Math.Clamp(stack.Count, 1, ItemStack.Maximum));
        w.Write((ushort)Math.Clamp(stack.Durability, 0, ushort.MaxValue));
        bool hasId = stack.InstanceId != Guid.Empty;
        string cleanName = string.IsNullOrEmpty(stack.CustomName) ? null : TruncateUtf8(stack.CustomName, MaxCustomNameBytes);
        bool hasName = !string.IsNullOrEmpty(cleanName);
        bool hasPair = stack.PairId != Guid.Empty;
        bool hasSack = stack.Sack is { IsEmpty: false };
        byte flags = (byte)((hasId ? 1 : 0) | (hasName ? 4 : 0) | (hasPair ? 8 : 0) | (hasSack ? 16 : 0));
        w.Write(flags);
        if (hasId) w.Write(stack.InstanceId.ToByteArray());
        if (hasName)
        {
            byte[] nameBytes = Encoding.UTF8.GetBytes(cleanName);
            w.Write((byte)nameBytes.Length);
            w.Write(nameBytes);
        }
        if (hasPair) w.Write(stack.PairId.ToByteArray());
        if (hasSack)
        {
            var entries = stack.Sack.Entries;
            w.Write((byte)entries.Count);
            for (int i = 0; i < entries.Count; i++) WriteStack(w, entries[i]);
        }
    }

    internal static bool TryReadStack(ReadOnlySpan<byte> data, ref int o, out ItemStack stack)
    {
        stack = default;
        if (!TryReadString(data, ref o, MaximumKeyBytes, out string key)) return false;
        if (string.IsNullOrEmpty(key)) return true;
        if (o + 4 > data.Length) return false;
        int count = data[o++];
        int durability = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o)); o += 2;
        byte flags = data[o++];
        if ((flags & ~29) != 0 || count < 1 || count > ItemStack.Maximum) return false;
        Guid id = Guid.Empty;
        if ((flags & 1) != 0)
        {
            if (o + 16 > data.Length) return false;
            id = new Guid(data.Slice(o, 16));
            o += 16;
        }
        string customName = null;
        if ((flags & 4) != 0)
        {
            if (!TryReadString(data, ref o, MaxCustomNameBytes, out string rawName)) return false;
            customName = string.IsNullOrEmpty(rawName) ? null : WildlifeContent.SanitizeCustomName(rawName);
        }
        Guid pairId = Guid.Empty;
        if ((flags & 8) != 0)
        {
            if (o + 16 > data.Length) return false;
            pairId = new Guid(data.Slice(o, 16));
            o += 16;
        }
        SackContents sack = null;
        if ((flags & 16) != 0)
        {
            if (o >= data.Length) return false;
            int sackCount = data[o++];
            if (sackCount > SackContents.MaxWeight) return false;
            var entries = new ItemStack[sackCount];
            for (int i = 0; i < sackCount; i++)
            {
                if (!TryReadStack(data, ref o, out entries[i])) return false;
                if (entries[i].Sack != null || entries[i].Item == SubterraneanContent.ObsidianSack) return false;
            }
            try { sack = SackContents.FromEntries(entries); }
            catch (ArgumentException) { return false; }
        }
        if (!ContentKey.TryCreate(key, out ContentKey contentKey) || !RuntimeContent.TryItem(contentKey, out ItemId item)) return true;
        int maxDur = Items.Get(item).Durability;
        if (maxDur > 0)
        {
            durability = Math.Clamp(durability, 1, maxDur);
            if (id == Guid.Empty) id = Guid.NewGuid();
            count = 1;
        }
        else
        {
            durability = 0;
            id = Guid.Empty;
            count = Math.Clamp(count, 1, Items.StackLimit(item));
        }
        try { stack = new ItemStack(item, count, durability, id, customName, sack, pairId); return true; }
        catch (ArgumentException) { return false; }
    }

    public static byte[] EncodeInventoryAction(InventoryActionPacket packet)
    {
        if (!Enum.IsDefined(packet.Kind)) throw new ArgumentException("Invalid inventory action kind.");
        byte[] key = Utf8Bytes(packet.ItemKey ?? "", MaximumKeyBytes);
        var buf = new byte[11 + key.Length];
        buf[0] = (byte)InteractionKind.InventoryAction;
        buf[1] = (byte)packet.Kind;
        buf[2] = packet.Region;
        BinaryPrimitives.WriteInt16LittleEndian(buf.AsSpan(3), packet.Slot);
        buf[5] = packet.Flags;
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(6), packet.Argument);
        buf[10] = (byte)key.Length;
        key.CopyTo(buf.AsSpan(11));
        return buf;
    }

    public static bool TryDecodeInventoryAction(ReadOnlySpan<byte> data, out InventoryActionPacket packet)
    {
        packet = default;
        if (data.Length < 11 || data[0] != (byte)InteractionKind.InventoryAction) return false;
        var kind = (InventoryActionKind)data[1];
        if (!Enum.IsDefined(kind)) return false;
        byte region = data[2];
        short slot = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(3));
        byte flags = data[5];
        int arg = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(6));
        int o = 10;
        if (!TryReadString(data, ref o, MaximumKeyBytes, out string key) || o != data.Length) return false;
        packet = new(kind, region, slot, flags, arg, key);
        return true;
    }

    public static byte[] EncodeContainerOpen(ContainerOpenRequestPacket packet)
    {
        if (packet.Cell.Y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || packet.Cell.Y >= World.Height || !Coordinates.Valid(packet.Cell.X, packet.Cell.Z))
            throw new ArgumentException("Invalid container cell.");
        var buf = new byte[21];
        buf[0] = (byte)InteractionKind.ContainerOpen;
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(1), packet.Cell.X);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(9), packet.Cell.Y);
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(13), packet.Cell.Z);
        return buf;
    }

    public static bool TryDecodeContainerOpen(ReadOnlySpan<byte> data, out ContainerOpenRequestPacket packet)
    {
        packet = default;
        if (data.Length != 21 || data[0] != (byte)InteractionKind.ContainerOpen) return false;
        long x = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(1));
        int y = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(9));
        long z = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(13));
        if (y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || y >= World.Height || !Coordinates.Valid(x, z)) return false;
        packet = new(new Point3(x, y, z));
        return true;
    }

    public static byte[] EncodeEatItem(EatItemRequestPacket packet)
    {
        if (packet.HotbarSlot >= Inventory.HotbarSlots) throw new ArgumentException("Invalid hotbar slot.");
        return new byte[] { (byte)InteractionKind.EatItem, packet.HotbarSlot };
    }

    public static bool TryDecodeEatItem(ReadOnlySpan<byte> data, out EatItemRequestPacket packet)
    {
        packet = default;
        if (data.Length != 2 || data[0] != (byte)InteractionKind.EatItem || data[1] >= Inventory.HotbarSlots) return false;
        packet = new(data[1]);
        return true;
    }

    public static byte[] EncodeDropSelected(DropSelectedRequestPacket packet)
    {
        if (packet.HotbarSlot >= Inventory.HotbarSlots) throw new ArgumentException("Invalid drop slot.");
        return new byte[] { (byte)InteractionKind.DropSelected, packet.HotbarSlot, (byte)(packet.WholeStack ? 1 : 0) };
    }

    public static bool TryDecodeDropSelected(ReadOnlySpan<byte> data, out DropSelectedRequestPacket packet)
    {
        packet = default;
        if (data.Length != 3 || data[0] != (byte)InteractionKind.DropSelected || data[1] >= Inventory.HotbarSlots || data[2] > 1) return false;
        packet = new(data[1], data[2] == 1);
        return true;
    }

    public static byte[] EncodePickBlock(PickBlockRequestPacket packet)
    {
        if (packet.Cell.Y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || packet.Cell.Y >= World.Height || !Coordinates.Valid(packet.Cell.X, packet.Cell.Z))
            throw new ArgumentException("Invalid pick block cell.");
        var buf = new byte[21];
        buf[0] = (byte)InteractionKind.PickBlock;
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(1), packet.Cell.X);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(9), packet.Cell.Y);
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(13), packet.Cell.Z);
        return buf;
    }

    public static bool TryDecodePickBlock(ReadOnlySpan<byte> data, out PickBlockRequestPacket packet)
    {
        packet = default;
        if (data.Length != 21 || data[0] != (byte)InteractionKind.PickBlock) return false;
        long x = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(1));
        int y = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(9));
        long z = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(13));
        if (y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || y >= World.Height || !Coordinates.Valid(x, z)) return false;
        packet = new(new Point3(x, y, z));
        return true;
    }

    public static List<byte[]> EncodeInventorySyncBatches(Inventory inventory, InventoryInteraction interaction, CraftingGrid crafting, bool forceSelectedSlot = false)
    {
        var packets = new List<byte[]>(3);

        // Pre-serialize extras into cursor+armor and crafting segments so oversized stacks never overflow MaximumPayloadBytes.
        byte[] armorCursorBytes;
        using (var ac = new MemoryStream(192))
        using (var aw = new BinaryWriter(ac, Encoding.UTF8, leaveOpen: true))
        {
            aw.Write((byte)Math.Clamp(inventory.SelectedSlot, 0, Inventory.HotbarSlots - 1));
            WriteStack(aw, interaction?.Cursor ?? default);
            for (int a = 0; a < Inventory.EquipmentSlotCount; a++) WriteStack(aw, inventory.Equipped(a));
            aw.Flush();
            armorCursorBytes = ac.ToArray();
        }
        byte[] craftBytes;
        using (var cr = new MemoryStream(256))
        using (var cw = new BinaryWriter(cr, Encoding.UTF8, leaveOpen: true))
        {
            cw.Write((byte)(crafting?.Width ?? 2));
            cw.Write((byte)(crafting?.Station ?? CraftingStation.Standard));
            int cCount = crafting?.SlotCount ?? 0;
            cw.Write((byte)cCount);
            for (int c = 0; c < cCount; c++) WriteStack(cw, crafting[c]);
            cw.Flush();
            craftBytes = cr.ToArray();
        }

        int fullExtrasLen = armorCursorBytes.Length + craftBytes.Length;
        bool canCombineExtras = 4 + fullExtrasLen <= NetworkProtocol.MaximumPayloadBytes;
        byte fullExtrasFlag = (byte)(forceSelectedSlot ? 2 : 1);
        byte armorOnlyFlag = (byte)(forceSelectedSlot ? 4 : 3);
        const byte craftOnlyFlag = 5;

        int slot = 0;
        bool sentExtras = false;
        while (slot < Inventory.SlotCount)
        {
            using var ms = new MemoryStream(512);
            using var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);
            w.Write((byte)WorldStateKind.InventorySync);
            w.Write((byte)slot);
            long countPos = ms.Position;
            w.Write((byte)0);
            long extrasFlagPos = ms.Position;
            w.Write((byte)0);

            int slotBudget = (!sentExtras && slot == 0 && canCombineExtras)
                ? Math.Min(SafeBatchBytes, NetworkProtocol.MaximumPayloadBytes - fullExtrasLen)
                : SafeBatchBytes;

            int written = 0;
            while (slot < Inventory.SlotCount)
            {
                long mark = ms.Position;
                WriteStack(w, inventory[slot]);
                if (ms.Position > slotBudget && written > 0)
                {
                    ms.SetLength(mark);
                    ms.Position = mark;
                    break;
                }
                written++;
                slot++;
            }

            if (!sentExtras && canCombineExtras && ms.Position + fullExtrasLen <= NetworkProtocol.MaximumPayloadBytes)
            {
                w.Write(armorCursorBytes);
                w.Write(craftBytes);
                sentExtras = true;
                ms.Position = extrasFlagPos;
                w.Write(fullExtrasFlag);
            }

            ms.Position = countPos;
            w.Write((byte)written);
            w.Flush();
            packets.Add(ms.ToArray());
        }

        if (!sentExtras)
        {
            if (canCombineExtras)
            {
                var buf = new byte[4 + fullExtrasLen];
                buf[0] = (byte)WorldStateKind.InventorySync;
                buf[1] = 0;
                buf[2] = 0;
                buf[3] = fullExtrasFlag;
                armorCursorBytes.CopyTo(buf, 4);
                craftBytes.CopyTo(buf, 4 + armorCursorBytes.Length);
                packets.Add(buf);
            }
            else
            {
                var acBuf = new byte[4 + armorCursorBytes.Length];
                acBuf[0] = (byte)WorldStateKind.InventorySync;
                acBuf[1] = 0;
                acBuf[2] = 0;
                acBuf[3] = armorOnlyFlag;
                armorCursorBytes.CopyTo(acBuf, 4);
                packets.Add(acBuf);

                // Split crafting packet if even crafting alone is huge (only if <= MaximumPayloadBytes).
                if (4 + craftBytes.Length <= NetworkProtocol.MaximumPayloadBytes)
                {
                    var crBuf = new byte[4 + craftBytes.Length];
                    crBuf[0] = (byte)WorldStateKind.InventorySync;
                    crBuf[1] = 0;
                    crBuf[2] = 0;
                    crBuf[3] = craftOnlyFlag;
                    craftBytes.CopyTo(crBuf, 4);
                    packets.Add(crBuf);
                }
                else
                {
                    // Worst-case fallback: send empty crafting grid header so client stays valid & within MTU.
                    int cCount = crafting?.SlotCount ?? 0;
                    int written = 0;
                    using var ms = new MemoryStream(512);
                    using var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);
                    w.Write((byte)WorldStateKind.InventorySync);
                    w.Write((byte)0);
                    w.Write((byte)0);
                    w.Write(craftOnlyFlag);
                    w.Write((byte)(crafting?.Width ?? 2));
                    w.Write((byte)(crafting?.Station ?? CraftingStation.Standard));
                    w.Write((byte)cCount);
                    for (int c = 0; c < cCount; c++)
                    {
                        long mark = ms.Position;
                        WriteStack(w, crafting[c]);
                        if (ms.Position > NetworkProtocol.MaximumPayloadBytes - (cCount - c - 1))
                        {
                            ms.SetLength(mark);
                            ms.Position = mark;
                            WriteStack(w, default);
                        }
                        else written++;
                    }
                    w.Flush();
                    packets.Add(ms.ToArray());
                }
            }
        }
        return packets;
    }

    public static bool TryDecodeInventorySync(ReadOnlySpan<byte> data, out InventorySyncPacket packet)
    {
        packet = default;
        if (data.Length < 4 || data[0] != (byte)WorldStateKind.InventorySync) return false;
        byte start = data[1];
        byte count = data[2];
        byte extrasMode = data[3];
        if (start > Inventory.SlotCount || count > Inventory.SlotCount || start + count > Inventory.SlotCount || extrasMode > 5) return false;
        int o = 4;
        var slots = new ItemStack[count];
        for (int i = 0; i < count; i++)
            if (!TryReadStack(data, ref o, out slots[i])) return false;

        bool hasExtras = extrasMode >= 1;
        bool hasArmorCursor = extrasMode is 1 or 2 or 3 or 4;
        bool hasCrafting = extrasMode is 1 or 2 or 5;
        bool forceSelected = extrasMode is 2 or 4;
        byte selected = 0;
        ItemStack cursor = default;
        ItemStack[] armor = null;
        byte cw = 2, cs = 0;
        ItemStack[] craftSlots = null;

        if (hasArmorCursor)
        {
            if (o >= data.Length) return false;
            selected = data[o++];
            if (selected >= Inventory.HotbarSlots) return false;
            if (!TryReadStack(data, ref o, out cursor)) return false;
            armor = new ItemStack[Inventory.EquipmentSlotCount];
            for (int a = 0; a < Inventory.EquipmentSlotCount; a++)
                if (!TryReadStack(data, ref o, out armor[a])) return false;
        }
        if (hasCrafting)
        {
            if (o + 3 > data.Length) return false;
            cw = data[o++];
            cs = data[o++];
            byte cCount = data[o++];
            if (cw is not (2 or 3) || cCount > 9) return false;
            craftSlots = new ItemStack[cCount];
            for (int c = 0; c < cCount; c++)
                if (!TryReadStack(data, ref o, out craftSlots[c])) return false;
        }
        if (o != data.Length) return false;
        packet = new(start, slots, hasExtras, selected, cursor, armor, cw, cs, craftSlots, forceSelected, hasArmorCursor, hasCrafting);
        return true;
    }

    public static List<byte[]> EncodeContainerSyncBatches(BlockContainer container, bool openWindow)
    {
        var packets = new List<byte[]>(2);
        byte[] blockKey = Utf8Bytes(RuntimeContent.Key(container.Block).Value, MaximumKeyBytes);
        int totalSlots = container.SlotCount;
        int slot = 0;
        bool first = true;
        while (slot < totalSlots || first)
        {
            using var ms = new MemoryStream(512);
            using var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);
            w.Write((byte)WorldStateKind.ContainerSync);
            w.Write(container.Cell.X);
            w.Write(container.Cell.Y);
            w.Write(container.Cell.Z);
            w.Write((byte)blockKey.Length);
            w.Write(blockKey);
            w.Write((byte)totalSlots);
            w.Write((byte)slot);
            long countPos = ms.Position;
            w.Write((byte)0);
            w.Write((byte)(first && openWindow ? 1 : 0));
            w.Write(container.Progress);
            w.Write(container.Burn);
            w.Write(container.BurnTotal);
            w.Write(container.SelectedRecipe);
            w.Write(container.EnergyWh);

            int written = 0;
            while (slot < totalSlots)
            {
                long mark = ms.Position;
                WriteStack(w, container[slot]);
                if (ms.Position > SafeBatchBytes && written > 0)
                {
                    ms.SetLength(mark);
                    ms.Position = mark;
                    break;
                }
                written++;
                slot++;
            }
            ms.Position = countPos;
            w.Write((byte)written);
            w.Flush();
            packets.Add(ms.ToArray());
            first = false;
        }
        return packets;
    }

    public static bool TryDecodeContainerSync(ReadOnlySpan<byte> data, out ContainerSyncPacket packet)
    {
        packet = default;
        if (data.Length < 60 || data[0] != (byte)WorldStateKind.ContainerSync) return false;
        int o = 1;
        long x = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(o)); o += 8;
        int y = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(o)); o += 4;
        long z = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(o)); o += 8;
        if (y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || y >= World.Height || !Coordinates.Valid(x, z)) return false;
        if (!TryReadString(data, ref o, MaximumKeyBytes, out string blockKey) || string.IsNullOrEmpty(blockKey)) return false;
        if (o + 40 > data.Length) return false;
        byte totalSlots = data[o++];
        byte startSlot = data[o++];
        byte count = data[o++];
        byte open = data[o++];
        if (totalSlots > 54 || startSlot > totalSlots || count > totalSlots || startSlot + count > totalSlots || open > 1) return false;
        double progress = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)); o += 8;
        double burn = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)); o += 8;
        double burnTotal = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)); o += 8;
        int recipe = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(o)); o += 4;
        double energyWh = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)); o += 8;
        if (!Finite(progress) || !Finite(burn) || !Finite(burnTotal) || !Finite(energyWh) || progress < 0 || burn < 0 || burnTotal < 0 || energyWh < 0)
            return false;
        var slots = new ItemStack[count];
        for (int i = 0; i < count; i++)
            if (!TryReadStack(data, ref o, out slots[i])) return false;
        if (o != data.Length) return false;
        packet = new(new Point3(x, y, z), blockKey, totalSlots, startSlot, slots, open == 1, progress, burn, burnTotal, recipe, energyWh);
        return true;
    }

    public static byte[] EncodeContainerClose(ContainerClosePacket packet)
    {
        var buf = new byte[21];
        buf[0] = (byte)WorldStateKind.ContainerClose;
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(1), packet.Cell.X);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(9), packet.Cell.Y);
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(13), packet.Cell.Z);
        return buf;
    }

    public static bool TryDecodeContainerClose(ReadOnlySpan<byte> data, out ContainerClosePacket packet)
    {
        packet = default;
        if (data.Length != 21 || data[0] != (byte)WorldStateKind.ContainerClose) return false;
        long x = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(1));
        int y = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(9));
        long z = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(13));
        if (y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || y >= World.Height || !Coordinates.Valid(x, z)) return false;
        packet = new(new Point3(x, y, z));
        return true;
    }

    public static byte[] EncodeMachineStats(MachineStatsPacket packet)
    {
        byte[] status = Utf8Bytes(packet.Status ?? "", 48);
        var buf = new byte[103 + status.Length];
        int o = 0;
        buf[o++] = (byte)WorldStateKind.MachineStats;
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(o), packet.Cell.X); o += 8;
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(o), packet.Cell.Y); o += 4;
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(o), packet.Cell.Z); o += 8;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), Finite(packet.Production) ? packet.Production : 0); o += 8;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), Finite(packet.Consumption) ? packet.Consumption : 0); o += 8;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), Finite(packet.Available) ? packet.Available : 0); o += 8;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), Finite(packet.Requested) ? packet.Requested : 0); o += 8;
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(o), packet.Sources); o += 4;
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(o), packet.Outputs); o += 4;
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(o), packet.Consumers); o += 4;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), Finite(packet.Supply) ? packet.Supply : 0); o += 8;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), Finite(packet.Allocated) ? packet.Allocated : 0); o += 8;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), Finite(packet.FlowWatts) ? packet.FlowWatts : 0); o += 8;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), Finite(packet.CapacityWh) ? packet.CapacityWh : 0); o += 8;
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(o), packet.BatteryCount); o += 4;
        buf[o++] = (byte)(packet.Ready ? 1 : 0);
        buf[o++] = (byte)status.Length;
        status.CopyTo(buf.AsSpan(o));
        return buf;
    }

    public static bool TryDecodeMachineStats(ReadOnlySpan<byte> data, out MachineStatsPacket packet)
    {
        packet = default;
        if (data.Length < 103 || data[0] != (byte)WorldStateKind.MachineStats) return false;
        int o = 1;
        long x = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(o)); o += 8;
        int y = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(o)); o += 4;
        long z = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(o)); o += 8;
        double prod = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)); o += 8;
        double cons = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)); o += 8;
        double avail = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)); o += 8;
        double req = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)); o += 8;
        int sources = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(o)); o += 4;
        int outputs = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(o)); o += 4;
        int consumers = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(o)); o += 4;
        double supply = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)); o += 8;
        double alloc = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)); o += 8;
        double flow = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)); o += 8;
        double cap = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)); o += 8;
        int batCount = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(o)); o += 4;
        byte ready = data[o++];
        if (y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || y >= World.Height || !Coordinates.Valid(x, z) || ready > 1
            || !Finite(prod) || !Finite(cons) || !Finite(avail) || !Finite(req)
            || !Finite(supply) || !Finite(alloc) || !Finite(flow) || !Finite(cap))
            return false;
        if (!TryReadString(data, ref o, 48, out string status) || o != data.Length) return false;
        packet = new(new Point3(x, y, z), prod, cons, avail, req, sources, outputs, consumers, supply, alloc, flow, cap, batCount, ready == 1, status);
        return true;
    }
}
