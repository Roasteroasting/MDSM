using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MDSM.ContentModel;
using MDSM.Entities;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Networking;

public enum InventoryActionKind : byte
{
    Click = 1,
    ShiftClick = 2,
    DoubleClick = 3,
    CraftOutput = 4,
    DropCursor = 5,
    DropHovered = 6,
    CreativeGrant = 7,
    DeleteCursor = 8,
    SelectRecipe = 9,
    OpenCrafting = 10,
    CloseInterface = 11,
    SelectHotbar = 12,
    EquipSelected = 13,
    QuickDelete = 14
}

[Flags]
public enum WorldEntityFlags : byte
{
    None = 0,
    Walking = 1 << 0,
    Hurt = 1 << 1,
    Sheared = 1 << 2,
    Baby = 1 << 3,
    Hostile = 1 << 4
}

public readonly record struct InventoryActionPacket(InventoryActionKind Kind, byte Region = 0, short Slot = 0,
    byte Flags = 0, int Argument = 0, string ItemKey = "");

public readonly record struct ContainerOpenRequestPacket(Point3 Cell);
public readonly record struct EatItemRequestPacket(byte HotbarSlot);
public readonly record struct AttackEntityRequestPacket(uint EntityId, byte HotbarSlot);
public readonly record struct DropSelectedRequestPacket(byte HotbarSlot, bool WholeStack);
public readonly record struct ProjectileFireRequestPacket(ProjectileKind Kind, byte HotbarSlot, WorldPosition Origin,
    float DirX, float DirY, float DirZ, float Power);
public readonly record struct InteractEntityRequestPacket(uint EntityId, byte HotbarSlot);
public readonly record struct BedSleepRequestPacket(bool Enter, Point3 Cell);
public readonly record struct SignEditRequestPacket(Point3 Cell, string Text);
public readonly record struct ChatMessageRequestPacket(string Text);
public readonly record struct PickBlockRequestPacket(Point3 Cell);

public readonly record struct SleepStatePacket(bool Sleeping, Point3 BedCell, string Notice);
public readonly record struct SignSyncPacket(Point3 Cell, string Text);
public readonly record struct ChatBroadcastPacket(string Sender, string Text);
public readonly record struct MachineStatsPacket(Point3 Cell, double Production, double Consumption, double Available,
    double Requested, int Sources, int Outputs, int Consumers, double Supply, double Allocated, double FlowWatts,
    double CapacityWh, int BatteryCount, bool Ready, string Status);
public readonly record struct TowerLightsPacket(Point3[] ActiveLamps);
public readonly record struct FallingSpawnPacket(uint EntityId, string BlockKey, WorldPosition Position);

public readonly record struct InventorySyncPacket(byte StartSlot, ItemStack[] Slots, bool HasExtras, byte SelectedSlot,
    ItemStack Cursor, ItemStack[] Armor, byte CraftWidth, byte CraftStation, ItemStack[] CraftingSlots, bool ForceSelectedSlot = false);

public readonly record struct ContainerSyncPacket(Point3 Cell, string BlockKey, byte TotalSlots, byte StartSlot,
    ItemStack[] Slots, bool OpenWindow, double Progress, double Burn, double BurnTotal, int SelectedRecipe, double EnergyWh);

public readonly record struct ContainerClosePacket(Point3 Cell);

public readonly record struct PlayerVitalsPacket(double Health, bool Dead, float Breath, float BurningSeconds,
    bool Respawned, WorldPosition Position);

public readonly record struct MobSpawnPacket(uint EntityId, MobSpecies Species, WorldPosition Position, float Yaw,
    int Health, WorldEntityFlags Flags);

public readonly record struct DropSpawnPacket(uint EntityId, ItemStack Stack, WorldPosition Position, float Phase);

public readonly record struct ProjectileSpawnPacket(uint EntityId, ProjectileKind Kind, bool Hostile,
    WorldPosition Position, float VelX, float VelY, float VelZ);

public readonly record struct WorldEntityStatePacket(uint Tick, uint EntityId, WorldPosition Position, float Yaw,
    float WalkPhase, WorldEntityFlags Flags, short Health, byte Count);

public static partial class MultiplayerCodec
{
    public const uint WorldEntityIdStart = 1_000_000u;
    private const int SafeBatchBytes = NetworkProtocol.MaximumPayloadBytes - 48;

    private static void WriteStack(BinaryWriter w, ItemStack stack)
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
        w.Write((byte)(hasId ? 1 : 0));
        if (hasId) w.Write(stack.InstanceId.ToByteArray());
    }

    private static bool TryReadStack(ReadOnlySpan<byte> data, ref int o, out ItemStack stack)
    {
        stack = default;
        if (!TryReadString(data, ref o, MaximumKeyBytes, out string key)) return false;
        if (string.IsNullOrEmpty(key)) return true;
        if (o + 4 > data.Length) return false;
        int count = data[o++];
        int durability = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o)); o += 2;
        byte hasId = data[o++];
        if (hasId > 1 || count < 1 || count > ItemStack.Maximum) return false;
        Guid id = Guid.Empty;
        if (hasId == 1)
        {
            if (o + 16 > data.Length) return false;
            id = new Guid(data.Slice(o, 16));
            o += 16;
        }
        if (!ContentKey.TryCreate(key, out ContentKey contentKey) || !RuntimeContent.TryItem(contentKey, out ItemId item)) return true; // Unknown/invalid key becomes empty safely.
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
        try { stack = new ItemStack(item, count, durability, id); return true; }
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
        if (packet.Cell.Y < 0 || packet.Cell.Y >= World.Height || !Coordinates.Valid(packet.Cell.X, packet.Cell.Z))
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
        if (y < 0 || y >= World.Height || !Coordinates.Valid(x, z)) return false;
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

    public static byte[] EncodeAttackEntity(AttackEntityRequestPacket packet)
    {
        if (packet.HotbarSlot >= Inventory.HotbarSlots) throw new ArgumentException("Invalid attack target.");
        var buf = new byte[6];
        buf[0] = (byte)InteractionKind.AttackEntity;
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(1), packet.EntityId);
        buf[5] = packet.HotbarSlot;
        return buf;
    }

    public static bool TryDecodeAttackEntity(ReadOnlySpan<byte> data, out AttackEntityRequestPacket packet)
    {
        packet = default;
        if (data.Length != 6 || data[0] != (byte)InteractionKind.AttackEntity) return false;
        uint id = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(1));
        byte slot = data[5];
        if (slot >= Inventory.HotbarSlots) return false;
        packet = new(id, slot);
        return true;
    }

    public static byte[] EncodeRespawnRequest() => new byte[] { (byte)InteractionKind.RespawnRequest };

    public static bool TryDecodeRespawnRequest(ReadOnlySpan<byte> data)
        => data.Length == 1 && data[0] == (byte)InteractionKind.RespawnRequest;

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

    public static byte[] EncodeProjectileFire(ProjectileFireRequestPacket packet)
    {
        if (!Enum.IsDefined(packet.Kind) || packet.HotbarSlot >= Inventory.HotbarSlots || !ValidPosition(packet.Origin)
            || !Finite(packet.DirX) || !Finite(packet.DirY) || !Finite(packet.DirZ) || !Finite(packet.Power) || packet.Power < 0 || packet.Power > 1)
            throw new ArgumentException("Invalid projectile fire request.");
        var buf = new byte[43];
        buf[0] = (byte)InteractionKind.ProjectileFire;
        buf[1] = (byte)packet.Kind;
        buf[2] = packet.HotbarSlot;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(3), packet.Origin.X);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(11), packet.Origin.Y);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(19), packet.Origin.Z);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(27), packet.DirX);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(31), packet.DirY);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(35), packet.DirZ);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(39), packet.Power);
        return buf;
    }

    public static bool TryDecodeProjectileFire(ReadOnlySpan<byte> data, out ProjectileFireRequestPacket packet)
    {
        packet = default;
        if (data.Length != 43 || data[0] != (byte)InteractionKind.ProjectileFire) return false;
        var kind = (ProjectileKind)data[1];
        byte slot = data[2];
        var origin = new WorldPosition(
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(3)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(11)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(19)));
        float dx = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(27));
        float dy = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(31));
        float dz = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(35));
        float power = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(39));
        if (!Enum.IsDefined(kind) || slot >= Inventory.HotbarSlots || !ValidPosition(origin)
            || !Finite(dx) || !Finite(dy) || !Finite(dz) || !Finite(power) || power < 0 || power > 1)
            return false;
        packet = new(kind, slot, origin, dx, dy, dz, power);
        return true;
    }

    public static List<byte[]> EncodeInventorySyncBatches(Inventory inventory, InventoryInteraction interaction, CraftingGrid crafting, bool forceSelectedSlot = false)
    {
        var packets = new List<byte[]>(2);
        // Send extras (selected slot, cursor, 4 armor slots, crafting grid) in its own bounded packet first if needed,
        // or pack slots into <= SafeBatchBytes chunks.
        int slot = 0;
        bool sentExtras = false;
        while (slot < Inventory.SlotCount || !sentExtras)
        {
            using var ms = new MemoryStream(512);
            using var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);
            w.Write((byte)WorldStateKind.InventorySync);
            int start = slot;
            w.Write((byte)start);
            long countPos = ms.Position;
            w.Write((byte)0); // placeholder for slot count
            bool includeExtras = !sentExtras && start == 0;
            // Always send extras in a dedicated packet if crafting+armor+cursor is large, else attach to batch 0.
            long extrasFlagPos = ms.Position;
            w.Write((byte)0);

            int written = 0;
            while (slot < Inventory.SlotCount)
            {
                long mark = ms.Position;
                WriteStack(w, inventory[slot]);
                if (ms.Position > (includeExtras ? SafeBatchBytes - 360 : SafeBatchBytes) && written > 0)
                {
                    ms.SetLength(mark);
                    ms.Position = mark;
                    break;
                }
                written++;
                slot++;
            }

            if (includeExtras)
            {
                long mark = ms.Position;
                w.Write((byte)Math.Clamp(inventory.SelectedSlot, 0, Inventory.HotbarSlots - 1));
                WriteStack(w, interaction?.Cursor ?? default);
                for (int a = 0; a < 4; a++) WriteStack(w, inventory.Equipped(a));
                byte cw = (byte)(crafting?.Width ?? 2);
                byte cs = (byte)(crafting?.Station ?? CraftingStation.Standard);
                w.Write(cw);
                w.Write(cs);
                int cCount = crafting?.SlotCount ?? 0;
                w.Write((byte)cCount);
                for (int c = 0; c < cCount; c++) WriteStack(w, crafting[c]);

                if (ms.Position <= NetworkProtocol.MaximumPayloadBytes)
                {
                    sentExtras = true;
                    ms.Position = extrasFlagPos;
                    w.Write((byte)(forceSelectedSlot ? 2 : 1));
                }
                else
                {
                    ms.SetLength(mark);
                    ms.Position = mark;
                }
            }
            else if (!sentExtras && slot >= Inventory.SlotCount)
            {
                // Dedicated extras packet (0 inventory slots).
                w.Write((byte)Math.Clamp(inventory.SelectedSlot, 0, Inventory.HotbarSlots - 1));
                WriteStack(w, interaction?.Cursor ?? default);
                for (int a = 0; a < 4; a++) WriteStack(w, inventory.Equipped(a));
                byte cw = (byte)(crafting?.Width ?? 2);
                byte cs = (byte)(crafting?.Station ?? CraftingStation.Standard);
                w.Write(cw);
                w.Write(cs);
                int cCount = crafting?.SlotCount ?? 0;
                w.Write((byte)cCount);
                for (int c = 0; c < cCount; c++) WriteStack(w, crafting[c]);
                sentExtras = true;
                ms.Position = extrasFlagPos;
                w.Write((byte)(forceSelectedSlot ? 2 : 1));
            }

            ms.Position = countPos;
            w.Write((byte)written);
            w.Flush();
            packets.Add(ms.ToArray());
        }
        return packets;
    }

    public static bool TryDecodeInventorySync(ReadOnlySpan<byte> data, out InventorySyncPacket packet)
    {
        packet = default;
        if (data.Length < 4 || data[0] != (byte)WorldStateKind.InventorySync) return false;
        byte start = data[1];
        byte count = data[2];
        byte hasExtras = data[3];
        if (start > Inventory.SlotCount || count > Inventory.SlotCount || start + count > Inventory.SlotCount || hasExtras > 2) return false;
        int o = 4;
        var slots = new ItemStack[count];
        for (int i = 0; i < count; i++)
            if (!TryReadStack(data, ref o, out slots[i])) return false;

        byte selected = 0;
        ItemStack cursor = default;
        ItemStack[] armor = null;
        byte cw = 2, cs = 0;
        ItemStack[] craftSlots = null;
        if (hasExtras >= 1)
        {
            if (o >= data.Length) return false;
            selected = data[o++];
            if (selected >= Inventory.HotbarSlots) return false;
            if (!TryReadStack(data, ref o, out cursor)) return false;
            armor = new ItemStack[4];
            for (int a = 0; a < 4; a++)
                if (!TryReadStack(data, ref o, out armor[a])) return false;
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
        packet = new(start, slots, hasExtras >= 1, selected, cursor, armor, cw, cs, craftSlots, hasExtras == 2);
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
        if (y < 0 || y >= World.Height || !Coordinates.Valid(x, z)) return false;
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
        if (y < 0 || y >= World.Height || !Coordinates.Valid(x, z)) return false;
        packet = new(new Point3(x, y, z));
        return true;
    }

    public static byte[] EncodePlayerVitals(PlayerVitalsPacket packet)
    {
        if (!Finite(packet.Health) || packet.Health < 0 || packet.Health > 20 || !Finite(packet.Breath) || !Finite(packet.BurningSeconds)
            || (packet.Respawned && !ValidPosition(packet.Position)))
            throw new ArgumentException("Invalid player vitals.");
        var buf = new byte[43];
        buf[0] = (byte)WorldStateKind.PlayerVitals;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(1), packet.Health);
        buf[9] = (byte)(packet.Dead ? 1 : 0);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(10), packet.Breath);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(14), packet.BurningSeconds);
        buf[18] = (byte)(packet.Respawned ? 1 : 0);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(19), packet.Position.X);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(27), packet.Position.Y);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(35), packet.Position.Z);
        return buf;
    }

    public static bool TryDecodePlayerVitals(ReadOnlySpan<byte> data, out PlayerVitalsPacket packet)
    {
        packet = default;
        if (data.Length != 43 || data[0] != (byte)WorldStateKind.PlayerVitals) return false;
        double health = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(1));
        byte dead = data[9];
        float breath = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(10));
        float burning = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(14));
        byte respawned = data[18];
        var pos = new WorldPosition(
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(19)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(27)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(35)));
        if (!Finite(health) || health < 0 || health > 20 || dead > 1 || !Finite(breath) || !Finite(burning) || respawned > 1
            || (respawned == 1 && !ValidPosition(pos)))
            return false;
        packet = new(health, dead == 1, breath, burning, respawned == 1, pos);
        return true;
    }

    public static byte[] EncodeMobSpawn(MobSpawnPacket packet)
    {
        if (packet.EntityId < WorldEntityIdStart || !Enum.IsDefined(packet.Species) || !ValidPosition(packet.Position) || !Finite(packet.Yaw))
            throw new ArgumentException("Invalid mob spawn payload.");
        var buf = new byte[37];
        buf[0] = (byte)EntityLifecycleKind.MobSpawned;
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(1), packet.EntityId);
        buf[5] = (byte)packet.Species;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(6), packet.Position.X);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(14), packet.Position.Y);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(22), packet.Position.Z);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(30), packet.Yaw);
        BinaryPrimitives.WriteInt16LittleEndian(buf.AsSpan(34), (short)Math.Clamp(packet.Health, 0, short.MaxValue));
        buf[36] = (byte)packet.Flags;
        return buf;
    }

    public static bool TryDecodeMobSpawn(ReadOnlySpan<byte> data, out MobSpawnPacket packet)
    {
        packet = default;
        if (data.Length != 37 || data[0] != (byte)EntityLifecycleKind.MobSpawned) return false;
        uint id = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(1));
        var species = (MobSpecies)data[5];
        var pos = new WorldPosition(
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(6)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(14)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(22)));
        float yaw = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(30));
        short health = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(34));
        var flags = (WorldEntityFlags)data[36];
        if (id < WorldEntityIdStart || !Enum.IsDefined(species) || !ValidPosition(pos) || !Finite(yaw) || health < 0) return false;
        packet = new(id, species, pos, yaw, health, flags);
        return true;
    }

    public static byte[] EncodeDropSpawn(DropSpawnPacket packet)
    {
        if (packet.EntityId < WorldEntityIdStart || packet.Stack.IsEmpty || !ValidPosition(packet.Position) || !Finite(packet.Phase))
            throw new ArgumentException("Invalid drop spawn payload.");
        using var ms = new MemoryStream(80);
        using var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);
        w.Write((byte)EntityLifecycleKind.DropSpawned);
        w.Write(packet.EntityId);
        w.Write(packet.Position.X);
        w.Write(packet.Position.Y);
        w.Write(packet.Position.Z);
        w.Write(packet.Phase);
        WriteStack(w, packet.Stack);
        w.Flush();
        return ms.ToArray();
    }

    public static bool TryDecodeDropSpawn(ReadOnlySpan<byte> data, out DropSpawnPacket packet)
    {
        packet = default;
        if (data.Length < 34 || data[0] != (byte)EntityLifecycleKind.DropSpawned) return false;
        uint id = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(1));
        var pos = new WorldPosition(
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(5)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(13)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(21)));
        float phase = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(29));
        if (id < WorldEntityIdStart || !ValidPosition(pos) || !Finite(phase)) return false;
        int o = 33;
        if (!TryReadStack(data, ref o, out var stack) || o != data.Length || stack.IsEmpty) return false;
        packet = new(id, stack, pos, phase);
        return true;
    }

    public static byte[] EncodeProjectileSpawn(ProjectileSpawnPacket packet)
    {
        if (packet.EntityId < WorldEntityIdStart || !Enum.IsDefined(packet.Kind) || !ValidPosition(packet.Position)
            || !Finite(packet.VelX) || !Finite(packet.VelY) || !Finite(packet.VelZ))
            throw new ArgumentException("Invalid projectile spawn payload.");
        var buf = new byte[43];
        buf[0] = (byte)EntityLifecycleKind.ProjectileSpawned;
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(1), packet.EntityId);
        buf[5] = (byte)packet.Kind;
        buf[6] = (byte)(packet.Hostile ? 1 : 0);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(7), packet.Position.X);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(15), packet.Position.Y);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(23), packet.Position.Z);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(31), packet.VelX);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(35), packet.VelY);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(39), packet.VelZ);
        return buf;
    }

    public static bool TryDecodeProjectileSpawn(ReadOnlySpan<byte> data, out ProjectileSpawnPacket packet)
    {
        packet = default;
        if (data.Length != 43 || data[0] != (byte)EntityLifecycleKind.ProjectileSpawned) return false;
        uint id = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(1));
        var kind = (ProjectileKind)data[5];
        byte hostile = data[6];
        var pos = new WorldPosition(
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(7)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(15)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(23)));
        float vx = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(31));
        float vy = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(35));
        float vz = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(39));
        if (id < WorldEntityIdStart || !Enum.IsDefined(kind) || hostile > 1 || !ValidPosition(pos)
            || !Finite(vx) || !Finite(vy) || !Finite(vz))
            return false;
        packet = new(id, kind, hostile == 1, pos, vx, vy, vz);
        return true;
    }

    public static byte[] EncodeEntityRemoved(uint entityId)
    {
        if (entityId < WorldEntityIdStart) throw new ArgumentException("Invalid world entity id.");
        var buf = new byte[5];
        buf[0] = (byte)EntityLifecycleKind.EntityRemoved;
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(1), entityId);
        return buf;
    }

    public static bool TryDecodeEntityRemoved(ReadOnlySpan<byte> data, out uint entityId)
    {
        entityId = 0;
        if (data.Length != 5 || data[0] != (byte)EntityLifecycleKind.EntityRemoved) return false;
        entityId = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(1));
        return entityId >= WorldEntityIdStart;
    }

    public static byte[] EncodeWorldEntityState(WorldEntityStatePacket packet)
    {
        if (packet.EntityId < WorldEntityIdStart || !ValidPosition(packet.Position) || !Finite(packet.Yaw) || !Finite(packet.WalkPhase))
            throw new ArgumentException("Invalid world entity state.");
        var buf = new byte[44];
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0), packet.Tick);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(4), packet.EntityId);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(8), packet.Position.X);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(16), packet.Position.Y);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(24), packet.Position.Z);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(32), packet.Yaw);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(36), packet.WalkPhase);
        buf[40] = (byte)packet.Flags;
        BinaryPrimitives.WriteInt16LittleEndian(buf.AsSpan(41), packet.Health);
        buf[43] = packet.Count;
        return buf;
    }

    public static bool TryDecodeWorldEntityState(ReadOnlySpan<byte> data, out WorldEntityStatePacket packet)
    {
        packet = default;
        if (data.Length != 44) return false;
        uint tick = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(0));
        uint id = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));
        if (id < WorldEntityIdStart) return false;
        var pos = new WorldPosition(
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(8)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(16)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(24)));
        float yaw = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(32));
        float walk = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(36));
        var flags = (WorldEntityFlags)data[40];
        short health = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(41));
        byte count = data[43];
        if (!ValidPosition(pos) || !Finite(yaw) || !Finite(walk) || health < 0) return false;
        packet = new(tick, id, pos, yaw, walk, flags, health, count);
        return true;
    }

    public static byte[] EncodeInteractEntity(InteractEntityRequestPacket packet)
    {
        if (packet.EntityId < WorldEntityIdStart || packet.HotbarSlot >= Inventory.HotbarSlots)
            throw new ArgumentException("Invalid interact entity request.");
        var buf = new byte[6];
        buf[0] = (byte)InteractionKind.InteractEntity;
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(1), packet.EntityId);
        buf[5] = packet.HotbarSlot;
        return buf;
    }

    public static bool TryDecodeInteractEntity(ReadOnlySpan<byte> data, out InteractEntityRequestPacket packet)
    {
        packet = default;
        if (data.Length != 6 || data[0] != (byte)InteractionKind.InteractEntity) return false;
        uint id = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(1));
        byte slot = data[5];
        if (id < WorldEntityIdStart || slot >= Inventory.HotbarSlots) return false;
        packet = new(id, slot);
        return true;
    }

    public static byte[] EncodeBedSleep(BedSleepRequestPacket packet)
    {
        if (packet.Enter && (packet.Cell.Y < 0 || packet.Cell.Y >= World.Height || !Coordinates.Valid(packet.Cell.X, packet.Cell.Z)))
            throw new ArgumentException("Invalid bed cell.");
        var buf = new byte[22];
        buf[0] = (byte)InteractionKind.BedSleep;
        buf[1] = (byte)(packet.Enter ? 1 : 0);
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(2), packet.Cell.X);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(10), packet.Cell.Y);
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(14), packet.Cell.Z);
        return buf;
    }

    public static bool TryDecodeBedSleep(ReadOnlySpan<byte> data, out BedSleepRequestPacket packet)
    {
        packet = default;
        if (data.Length != 22 || data[0] != (byte)InteractionKind.BedSleep || data[1] > 1) return false;
        bool enter = data[1] == 1;
        long x = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(2));
        int y = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(10));
        long z = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(14));
        if (enter && (y < 0 || y >= World.Height || !Coordinates.Valid(x, z))) return false;
        packet = new(enter, new Point3(x, y, z));
        return true;
    }

    public static byte[] EncodeSignEdit(SignEditRequestPacket packet)
    {
        if (packet.Cell.Y < 0 || packet.Cell.Y >= World.Height || !Coordinates.Valid(packet.Cell.X, packet.Cell.Z))
            throw new ArgumentException("Invalid sign cell.");
        byte[] text = Utf8Bytes(packet.Text ?? "", 128);
        var buf = new byte[22 + text.Length];
        buf[0] = (byte)InteractionKind.SignEdit;
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(1), packet.Cell.X);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(9), packet.Cell.Y);
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(13), packet.Cell.Z);
        buf[21] = (byte)text.Length;
        text.CopyTo(buf.AsSpan(22));
        return buf;
    }

    public static bool TryDecodeSignEdit(ReadOnlySpan<byte> data, out SignEditRequestPacket packet)
    {
        packet = default;
        if (data.Length < 22 || data[0] != (byte)InteractionKind.SignEdit) return false;
        long x = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(1));
        int y = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(9));
        long z = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(13));
        if (y < 0 || y >= World.Height || !Coordinates.Valid(x, z)) return false;
        int o = 21;
        if (!TryReadString(data, ref o, 128, out string text) || o != data.Length) return false;
        packet = new(new Point3(x, y, z), text);
        return true;
    }

    public static byte[] EncodeSignSync(SignSyncPacket packet)
    {
        if (packet.Cell.Y < 0 || packet.Cell.Y >= World.Height || !Coordinates.Valid(packet.Cell.X, packet.Cell.Z))
            throw new ArgumentException("Invalid sign sync cell.");
        byte[] text = Utf8Bytes(packet.Text ?? "", 128);
        var buf = new byte[22 + text.Length];
        buf[0] = (byte)WorldStateKind.SignSync;
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(1), packet.Cell.X);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(9), packet.Cell.Y);
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(13), packet.Cell.Z);
        buf[21] = (byte)text.Length;
        text.CopyTo(buf.AsSpan(22));
        return buf;
    }

    public static bool TryDecodeSignSync(ReadOnlySpan<byte> data, out SignSyncPacket packet)
    {
        packet = default;
        if (data.Length < 22 || data[0] != (byte)WorldStateKind.SignSync) return false;
        long x = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(1));
        int y = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(9));
        long z = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(13));
        if (y < 0 || y >= World.Height || !Coordinates.Valid(x, z)) return false;
        int o = 21;
        if (!TryReadString(data, ref o, 128, out string text) || o != data.Length) return false;
        packet = new(new Point3(x, y, z), text);
        return true;
    }

    public static byte[] EncodeChatMessage(ChatMessageRequestPacket packet)
    {
        byte[] text = Utf8Bytes((packet.Text ?? "").Trim(), 120);
        if (text.Length == 0) throw new ArgumentException("Chat message cannot be empty.");
        var buf = new byte[2 + text.Length];
        buf[0] = (byte)InteractionKind.ChatMessage;
        buf[1] = (byte)text.Length;
        text.CopyTo(buf.AsSpan(2));
        return buf;
    }

    public static bool TryDecodeChatMessage(ReadOnlySpan<byte> data, out ChatMessageRequestPacket packet)
    {
        packet = default;
        if (data.Length < 3 || data[0] != (byte)InteractionKind.ChatMessage) return false;
        int o = 1;
        if (!TryReadString(data, ref o, 120, out string text) || o != data.Length || string.IsNullOrWhiteSpace(text)) return false;
        packet = new(text.Trim());
        return true;
    }

    public static byte[] EncodeChatBroadcast(ChatBroadcastPacket packet)
    {
        byte[] sender = Utf8Bytes(packet.Sender ?? "", MaximumNameBytes);
        byte[] text = Utf8Bytes(packet.Text ?? "", 160);
        var buf = new byte[3 + sender.Length + text.Length];
        int o = 0;
        buf[o++] = (byte)WorldStateKind.ChatBroadcast;
        buf[o++] = (byte)sender.Length; sender.CopyTo(buf.AsSpan(o)); o += sender.Length;
        buf[o++] = (byte)text.Length; text.CopyTo(buf.AsSpan(o));
        return buf;
    }

    public static bool TryDecodeChatBroadcast(ReadOnlySpan<byte> data, out ChatBroadcastPacket packet)
    {
        packet = default;
        if (data.Length < 3 || data[0] != (byte)WorldStateKind.ChatBroadcast) return false;
        int o = 1;
        if (!TryReadString(data, ref o, MaximumNameBytes, out string sender) || !TryReadString(data, ref o, 160, out string text) || o != data.Length)
            return false;
        packet = new(sender, text);
        return true;
    }

    public static byte[] EncodePickBlock(PickBlockRequestPacket packet)
    {
        if (packet.Cell.Y < 0 || packet.Cell.Y >= World.Height || !Coordinates.Valid(packet.Cell.X, packet.Cell.Z))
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
        if (y < 0 || y >= World.Height || !Coordinates.Valid(x, z)) return false;
        packet = new(new Point3(x, y, z));
        return true;
    }

    public static byte[] EncodeSleepState(SleepStatePacket packet)
    {
        byte[] notice = Utf8Bytes(packet.Notice ?? "", 96);
        var buf = new byte[23 + notice.Length];
        int o = 0;
        buf[o++] = (byte)WorldStateKind.SleepState;
        buf[o++] = (byte)(packet.Sleeping ? 1 : 0);
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(o), packet.BedCell.X); o += 8;
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(o), packet.BedCell.Y); o += 4;
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(o), packet.BedCell.Z); o += 8;
        buf[o++] = (byte)notice.Length;
        notice.CopyTo(buf.AsSpan(o));
        return buf;
    }

    public static bool TryDecodeSleepState(ReadOnlySpan<byte> data, out SleepStatePacket packet)
    {
        packet = default;
        if (data.Length < 23 || data[0] != (byte)WorldStateKind.SleepState || data[1] > 1) return false;
        bool sleeping = data[1] == 1;
        long x = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(2));
        int y = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(10));
        long z = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(14));
        int o = 22;
        if (!TryReadString(data, ref o, 96, out string notice) || o != data.Length) return false;
        packet = new(sleeping, new Point3(x, y, z), notice);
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
        if (y < 0 || y >= World.Height || !Coordinates.Valid(x, z) || ready > 1
            || !Finite(prod) || !Finite(cons) || !Finite(avail) || !Finite(req)
            || !Finite(supply) || !Finite(alloc) || !Finite(flow) || !Finite(cap))
            return false;
        if (!TryReadString(data, ref o, 48, out string status) || o != data.Length) return false;
        packet = new(new Point3(x, y, z), prod, cons, avail, req, sources, outputs, consumers, supply, alloc, flow, cap, batCount, ready == 1, status);
        return true;
    }

    public static byte[] EncodeFallingSpawn(FallingSpawnPacket packet)
    {
        if (packet.EntityId < WorldEntityIdStart || string.IsNullOrEmpty(packet.BlockKey) || !ValidPosition(packet.Position))
            throw new ArgumentException("Invalid falling block spawn.");
        byte[] key = Utf8Bytes(packet.BlockKey, MaximumKeyBytes);
        var buf = new byte[30 + key.Length];
        buf[0] = (byte)EntityLifecycleKind.FallingSpawned;
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(1), packet.EntityId);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(5), packet.Position.X);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(13), packet.Position.Y);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(21), packet.Position.Z);
        buf[29] = (byte)key.Length;
        key.CopyTo(buf.AsSpan(30));
        return buf;
    }

    public static bool TryDecodeFallingSpawn(ReadOnlySpan<byte> data, out FallingSpawnPacket packet)
    {
        packet = default;
        if (data.Length < 31 || data[0] != (byte)EntityLifecycleKind.FallingSpawned) return false;
        uint id = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(1));
        var pos = new WorldPosition(
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(5)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(13)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(21)));
        if (id < WorldEntityIdStart || !ValidPosition(pos)) return false;
        int o = 29;
        if (!TryReadString(data, ref o, MaximumKeyBytes, out string key) || string.IsNullOrEmpty(key) || o != data.Length) return false;
        packet = new(id, key, pos);
        return true;
    }

    public const int MaximumTowerLamps = (NetworkProtocol.MaximumPayloadBytes - 3) / 20; // 50 lamps = 1003 bytes <= 1014

    public static byte[] EncodeTowerLights(TowerLightsPacket packet)
    {
        var lamps = packet.ActiveLamps ?? Array.Empty<Point3>();
        int count = Math.Min(lamps.Length, MaximumTowerLamps);
        var buf = new byte[3 + count * 20];
        buf[0] = (byte)WorldStateKind.TowerLights;
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(1), (ushort)count);
        int o = 3;
        for (int i = 0; i < count; i++)
        {
            BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(o), lamps[i].X); o += 8;
            BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(o), lamps[i].Y); o += 4;
            BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(o), lamps[i].Z); o += 8;
        }
        return buf;
    }

    public static bool TryDecodeTowerLights(ReadOnlySpan<byte> data, out TowerLightsPacket packet)
    {
        packet = default;
        if (data.Length < 3 || data[0] != (byte)WorldStateKind.TowerLights) return false;
        int count = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(1));
        if (count > MaximumTowerLamps || data.Length != 3 + count * 20) return false;
        var lamps = count == 0 ? Array.Empty<Point3>() : new Point3[count];
        int o = 3;
        for (int i = 0; i < count; i++)
        {
            long x = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(o)); o += 8;
            int y = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(o)); o += 4;
            long z = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(o)); o += 8;
            if (y < 0 || y >= World.Height || !Coordinates.Valid(x, z)) return false;
            lamps[i] = new Point3(x, y, z);
        }
        packet = new(lamps);
        return true;
    }

    public static byte[] EncodeBoatAction(BoatActionRequestPacket packet)
    {
        if (!Enum.IsDefined(packet.Kind) || packet.HotbarSlot >= Inventory.HotbarSlots
            || !Finite(packet.X) || !Finite(packet.Y) || !Finite(packet.Z) || !Finite(packet.Yaw))
            throw new ArgumentException("Invalid boat action request.");
        var buf = new byte[24];
        buf[0] = (byte)InteractionKind.BoatAction;
        buf[1] = (byte)packet.Kind;
        buf[2] = packet.HotbarSlot;
        buf[3] = (byte)(packet.Flag ? 1 : 0);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(4), packet.BoatId);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(8), packet.X);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(12), packet.Y);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(16), packet.Z);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(20), packet.Yaw);
        return buf;
    }

    public static bool TryDecodeBoatAction(ReadOnlySpan<byte> data, out BoatActionRequestPacket packet)
    {
        packet = default;
        if (data.Length != 24 || data[0] != (byte)InteractionKind.BoatAction) return false;
        var kind = (BoatActionKind)data[1];
        byte slot = data[2];
        if (!Enum.IsDefined(kind) || slot >= Inventory.HotbarSlots || data[3] > 1) return false;
        uint boatId = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));
        float x = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(8));
        float y = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(12));
        float z = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(16));
        float yaw = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(20));
        if (!Finite(x) || !Finite(y) || !Finite(z) || !Finite(yaw)) return false;
        packet = new(kind, boatId, slot, x, y, z, yaw, data[3] == 1);
        return true;
    }

    public static byte[] EncodeBoatStates(MDSM.Entities.RemoteBoatSnapshot[] boats)
    {
        int count = Math.Min(boats?.Length ?? 0, 22);
        var buf = new byte[3 + count * 44];
        buf[0] = (byte)WorldStateKind.BoatStates;
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(1), (ushort)count);
        int o = 3;
        for (int i = 0; i < count; i++)
        {
            var b = boats[i];
            BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(o), b.NetworkId); o += 4;
            BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), b.Position.X); o += 8;
            BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), b.Position.Y); o += 8;
            BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), b.Position.Z); o += 8;
            BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(o), b.Yaw); o += 4;
            BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(o), b.DamageTaken); o += 4;
            BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(o), b.HurtTime); o += 4;
            BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(o), b.RiderPeerId); o += 4;
        }
        return buf;
    }

    public static bool TryDecodeBoatStates(ReadOnlySpan<byte> data, out MDSM.Entities.RemoteBoatSnapshot[] boats)
    {
        boats = Array.Empty<MDSM.Entities.RemoteBoatSnapshot>();
        if (data.Length < 3 || data[0] != (byte)WorldStateKind.BoatStates) return false;
        int count = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(1));
        if (count > 22 || data.Length != 3 + count * 44) return false;
        boats = count == 0 ? Array.Empty<MDSM.Entities.RemoteBoatSnapshot>() : new MDSM.Entities.RemoteBoatSnapshot[count];
        int o = 3;
        for (int i = 0; i < count; i++)
        {
            uint id = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(o)); o += 4;
            var pos = new WorldPosition(
                BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)),
                BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o + 8)),
                BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o + 16)));
            o += 24;
            float yaw = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(o)); o += 4;
            float dmg = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(o)); o += 4;
            float hurt = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(o)); o += 4;
            uint rider = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(o)); o += 4;
            if (!ValidPosition(pos) || !Finite(yaw) || !Finite(dmg) || !Finite(hurt)) return false;
            boats[i] = new(id, pos, yaw, dmg, hurt, rider);
        }
        return true;
    }

    public static byte[] EncodeTntStates(MDSM.Entities.RemoteTntSnapshot[] tnt)
    {
        int count = Math.Min(tnt?.Length ?? 0, 24);
        var buf = new byte[3 + count * 32];
        buf[0] = (byte)WorldStateKind.TntStates;
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(1), (ushort)count);
        int o = 3;
        for (int i = 0; i < count; i++)
        {
            var t = tnt[i];
            BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(o), t.NetworkId); o += 4;
            BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), t.Position.X); o += 8;
            BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), t.Position.Y); o += 8;
            BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), t.Position.Z); o += 8;
            BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(o), t.FuseSeconds); o += 4;
        }
        return buf;
    }

    public static bool TryDecodeTntStates(ReadOnlySpan<byte> data, out MDSM.Entities.RemoteTntSnapshot[] tnt)
    {
        tnt = Array.Empty<MDSM.Entities.RemoteTntSnapshot>();
        if (data.Length < 3 || data[0] != (byte)WorldStateKind.TntStates) return false;
        int count = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(1));
        if (count > 24 || data.Length != 3 + count * 32) return false;
        tnt = count == 0 ? Array.Empty<MDSM.Entities.RemoteTntSnapshot>() : new MDSM.Entities.RemoteTntSnapshot[count];
        int o = 3;
        for (int i = 0; i < count; i++)
        {
            uint id = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(o)); o += 4;
            var pos = new WorldPosition(
                BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)),
                BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o + 8)),
                BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o + 16)));
            o += 24;
            float fuse = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(o)); o += 4;
            if (!ValidPosition(pos) || !Finite(fuse) || fuse < 0 || fuse > 30f) return false;
            tnt[i] = new(id, pos, fuse);
        }
        return true;
    }
}

public enum BoatActionKind : byte { Place = 1, ToggleMount = 2, Hit = 3, Steer = 4 }

public readonly record struct BoatActionRequestPacket(BoatActionKind Kind, uint BoatId, byte HotbarSlot,
    float X, float Y, float Z, float Yaw, bool Flag = false);
