using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Inventories;
using MDSM.Worlds.Streaming;

namespace MDSM.Networking;

public static partial class MultiplayerCodec
{
    public const uint WorldEntityIdStart = 1_000_000u;

    public static byte[] EncodeEntityLifecycle(EntityLifecyclePacket packet)
    {
        if (packet.Kind == EntityLifecycleKind.PlayerLeft)
        {
            var left = new byte[5];
            left[0] = (byte)EntityLifecycleKind.PlayerLeft;
            BinaryPrimitives.WriteUInt32LittleEndian(left.AsSpan(1), packet.PeerId);
            return left;
        }
        if (packet.Kind != EntityLifecycleKind.PlayerJoined || packet.PlayerId == Guid.Empty
            || !ValidPosition(packet.Position) || !Finite(packet.Yaw) || !Finite(packet.Pitch))
            throw new ArgumentException("Invalid entity lifecycle payload.");
        byte[] name = Utf8Bytes(GameSettings.SanitizePlayerName(packet.Name), MaximumNameBytes);
        var buf = new byte[1 + 4 + 16 + 24 + 8 + 1 + name.Length + 1];
        int o = 0;
        buf[o++] = (byte)EntityLifecycleKind.PlayerJoined;
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(o), packet.PeerId); o += 4;
        packet.PlayerId.TryWriteBytes(buf.AsSpan(o, 16)); o += 16;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), packet.Position.X); o += 8;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), packet.Position.Y); o += 8;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), packet.Position.Z); o += 8;
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(o), packet.Yaw); o += 4;
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(o), packet.Pitch); o += 4;
        buf[o++] = (byte)name.Length;
        name.CopyTo(buf.AsSpan(o)); o += name.Length;
        buf[o] = PlayerColors.Clamp(packet.ColorIndex);
        return buf;
    }

    public static bool TryDecodeEntityLifecycle(ReadOnlySpan<byte> data, out EntityLifecyclePacket packet)
    {
        packet = default;
        if (data.Length < 5) return false;
        var kind = (EntityLifecycleKind)data[0];
        uint peerId = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(1));
        if (kind == EntityLifecycleKind.PlayerLeft)
        {
            if (data.Length != 5) return false;
            packet = new(kind, peerId, Guid.Empty, "", default, 0, 0);
            return true;
        }
        if (kind != EntityLifecycleKind.PlayerJoined || data.Length < 54) return false;
        int o = 5;
        Guid playerId = new(data.Slice(o, 16)); o += 16;
        var pos = new WorldPosition(
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o + 8)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o + 16)));
        o += 24;
        float yaw = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(o)); o += 4;
        float pitch = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(o)); o += 4;
        if (playerId == Guid.Empty || !ValidPosition(pos) || !Finite(yaw) || !Finite(pitch)) return false;
        if (!TryReadString(data, ref o, MaximumNameBytes, out string name)) return false;
        byte color = 0;
        if (o + 1 == data.Length) color = PlayerColors.Clamp(data[o++]);
        if (o != data.Length) return false;
        packet = new(kind, peerId, playerId, GameSettings.SanitizePlayerName(name), pos, yaw, pitch, color);
        return true;
    }

    public static byte[] EncodeEntityState(EntityStatePacket packet)
    {
        if (!ValidPosition(packet.Position) || !Finite(packet.Yaw) || !Finite(packet.Pitch) || !Finite(packet.WalkPhase))
            throw new ArgumentException("Invalid entity state payload.");
        byte[] key = Utf8Bytes(packet.HeldItemKey ?? "", MaximumKeyBytes);
        var buf = new byte[46 + key.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0), packet.Tick);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(4), packet.PeerId);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(8), packet.Position.X);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(16), packet.Position.Y);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(24), packet.Position.Z);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(32), packet.Yaw);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(36), packet.Pitch);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(40), packet.WalkPhase);
        buf[44] = (byte)packet.Flags;
        buf[45] = (byte)key.Length;
        key.CopyTo(buf.AsSpan(46));
        return buf;
    }

    public static bool TryDecodeEntityState(ReadOnlySpan<byte> data, out EntityStatePacket packet)
    {
        packet = default;
        if (data.Length < 46) return false;
        uint tick = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(0));
        uint peerId = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));
        var pos = new WorldPosition(
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(8)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(16)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(24)));
        float yaw = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(32));
        float pitch = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(36));
        float walk = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(40));
        var flags = (PlayerPoseFlags)data[44];
        if (!ValidPosition(pos) || !Finite(yaw) || !Finite(pitch) || !Finite(walk)) return false;
        int offset = 45;
        if (!TryReadString(data, ref offset, MaximumKeyBytes, out string key) || offset != data.Length) return false;
        packet = new(tick, peerId, pos, yaw, pitch, walk, flags, key);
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

    public static byte[] EncodeRespawnRequest() => new byte[] { (byte)InteractionKind.RespawnRequest };

    public static bool TryDecodeRespawnRequest(ReadOnlySpan<byte> data)
        => data.Length == 1 && data[0] == (byte)InteractionKind.RespawnRequest;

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

    public static byte[] EncodeBoatStates(RemoteBoatSnapshot[] boats)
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

    public static bool TryDecodeBoatStates(ReadOnlySpan<byte> data, out RemoteBoatSnapshot[] boats)
    {
        boats = Array.Empty<RemoteBoatSnapshot>();
        if (data.Length < 3 || data[0] != (byte)WorldStateKind.BoatStates) return false;
        int count = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(1));
        if (count > 22 || data.Length != 3 + count * 44) return false;
        boats = count == 0 ? Array.Empty<RemoteBoatSnapshot>() : new RemoteBoatSnapshot[count];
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

    public static byte[] EncodeTntStates(RemoteTntSnapshot[] tnt)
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

    public static bool TryDecodeTntStates(ReadOnlySpan<byte> data, out RemoteTntSnapshot[] tnt)
    {
        tnt = Array.Empty<RemoteTntSnapshot>();
        if (data.Length < 3 || data[0] != (byte)WorldStateKind.TntStates) return false;
        int count = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(1));
        if (count > 24 || data.Length != 3 + count * 32) return false;
        tnt = count == 0 ? Array.Empty<RemoteTntSnapshot>() : new RemoteTntSnapshot[count];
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
