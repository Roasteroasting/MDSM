using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Networking;

[Flags]
public enum PlayerPoseFlags : byte
{
    None = 0,
    Crouching = 1 << 0,
    Walking = 1 << 1,
    Swinging = 1 << 2,
    Flying = 1 << 3,
    Grounded = 1 << 4,
    Hurt = 1 << 5,
    Dead = 1 << 6,
    Swimming = 1 << 7
}

public enum InteractionKind : byte
{
    PlayerJoin = 1, BlockBreak = 2, BlockPlace = 3, BlockUse = 4,
    InventoryAction = 5, ContainerOpen = 6, EatItem = 7, AttackEntity = 8,
    RespawnRequest = 9, DropSelected = 10, ProjectileFire = 11,
    InteractEntity = 12, BedSleep = 13, SignEdit = 14, ChatMessage = 15, PickBlock = 16, BoatAction = 17
}
public enum WorldStateKind : byte
{
    Snapshot = 1, ClockAndWeather = 2, PlayerCorrection = 3, BlockDelta = 4,
    InventorySync = 5, ContainerSync = 6, ContainerClose = 7, PlayerVitals = 8,
    SleepState = 9, SignSync = 10, ChatBroadcast = 11, MachineStats = 12, TowerLights = 13, BoatStates = 14, TntStates = 15, BlockDeltaBatch = 16
}
public enum EntityLifecycleKind : byte
{
    PlayerJoined = 1, PlayerLeft = 2,
    MobSpawned = 3, DropSpawned = 4, ProjectileSpawned = 5, EntityRemoved = 6,
    FallingSpawned = 7
}
public enum ChunkRequestAction : byte { Subscribe = 1, Unsubscribe = 2 }

public readonly record struct ChunkRequestPacket(ChunkRequestAction Action, ChunkAddress Address);

public readonly record struct ChunkSlicePacket(uint TransferId, ChunkAddress Address, int CompressedBytes,
    int UncompressedBytes, ushort SliceIndex, ushort SliceCount, byte[] Data);

public readonly record struct BlockDeltaPacket(Point3 Cell, RegisteredBlockState State);

public readonly record struct BlockBreakRequestPacket(Point3 Cell);
public readonly record struct BlockPlaceRequestPacket(Point3 Cell, Point3 Normal, float Yaw, byte HotbarSlot, string ItemKey, bool UpperHalf = false);
public readonly record struct BlockUseRequestPacket(Point3 Cell);

public readonly record struct PlayerJoinPacket(Guid PlayerId, string Name, byte ColorIndex = 0);

public readonly record struct PlayerInputPacket(uint Sequence, WorldPosition Position, float Yaw, float Pitch,
    float WalkPhase, PlayerPoseFlags Flags, string HeldItemKey);

public readonly record struct WorldSnapshotPacket(int Seed, int GeneratorVersion, GameMode GameMode, Difficulty Difficulty,
    bool AllowCheats, double TimeOfDay, bool WeatherActive, double WeatherX, double WeatherZ, float WeatherRadius,
    WorldPosition Spawn, string WorldName, string HostName, string GeneratorKey, uint AssignedPeerId = 0);

public readonly record struct WorldClockPacket(double TimeOfDay, bool WeatherActive, double WeatherX, double WeatherZ,
    float WeatherRadius, GameMode GameMode, Difficulty Difficulty);

public readonly record struct PlayerCorrectionPacket(uint LastSequence, WorldPosition Position, double Health, bool Dead);

public readonly record struct EntityLifecyclePacket(EntityLifecycleKind Kind, uint PeerId, Guid PlayerId, string Name,
    WorldPosition Position, float Yaw, float Pitch, byte ColorIndex = 0);

public readonly record struct EntityStatePacket(uint Tick, uint PeerId, WorldPosition Position, float Yaw, float Pitch,
    float WalkPhase, PlayerPoseFlags Flags, string HeldItemKey);

// Explicit little-endian codecs with strict length, finiteness and string bounds.
public static partial class MultiplayerCodec
{
    public const int MaximumKeyBytes = 64;
    public const int MaximumNameBytes = 48;
    public const int MaximumWorldNameBytes = 96;

    private static bool Finite(double v) => double.IsFinite(v);
    private static bool Finite(float v) => float.IsFinite(v);
    internal static bool ValidPosition(WorldPosition p) => p.Valid && Math.Abs(p.X) <= Coordinates.MaximumBlock + 16 && Math.Abs(p.Z) <= Coordinates.MaximumBlock + 16 && p.Y is >= -64 and <= 1_000_000;

    internal static string TruncateUtf8(string text, int maxBytes)
    {
        if (string.IsNullOrEmpty(text) || maxBytes <= 0) return "";
        if (Encoding.UTF8.GetByteCount(text) <= maxBytes) return text;
        int bytes = 0, len = 0;
        while (len < text.Length)
        {
            int charStep = char.IsHighSurrogate(text[len]) && len + 1 < text.Length && char.IsLowSurrogate(text[len + 1]) ? 2 : 1;
            int stepBytes = Encoding.UTF8.GetByteCount(text.AsSpan(len, charStep));
            if (bytes + stepBytes > maxBytes) break;
            bytes += stepBytes;
            len += charStep;
        }
        return text[..len];
    }

    private static byte[] Utf8Bytes(string text, int maxBytes)
    {
        if (string.IsNullOrEmpty(text)) return Array.Empty<byte>();
        byte[] raw = Encoding.UTF8.GetBytes(text);
        if (raw.Length > maxBytes) throw new ArgumentException($"String exceeds {maxBytes} UTF-8 bytes.");
        return raw;
    }

    private static bool TryReadString(ReadOnlySpan<byte> data, ref int offset, int maxBytes, out string value)
    {
        value = "";
        if (offset >= data.Length) return false;
        int len = data[offset++];
        if (len > maxBytes || offset + len > data.Length) return false;
        value = len == 0 ? "" : Encoding.UTF8.GetString(data.Slice(offset, len));
        offset += len;
        return true;
    }

    public static byte[] EncodeJoin(PlayerJoinPacket packet)
    {
        if (packet.PlayerId == Guid.Empty) throw new ArgumentException("PlayerId must be non-empty.");
        string name = GameSettings.SanitizePlayerName(packet.Name);
        byte[] nameBytes = Utf8Bytes(name, MaximumNameBytes);
        var buf = new byte[1 + 16 + 1 + nameBytes.Length + 1];
        buf[0] = (byte)InteractionKind.PlayerJoin;
        packet.PlayerId.TryWriteBytes(buf.AsSpan(1, 16));
        buf[17] = (byte)nameBytes.Length;
        nameBytes.CopyTo(buf.AsSpan(18));
        buf[18 + nameBytes.Length] = PlayerColors.Clamp(packet.ColorIndex);
        return buf;
    }

    public static bool TryDecodeJoin(ReadOnlySpan<byte> data, out PlayerJoinPacket packet)
    {
        packet = default;
        if (data.Length < 18 || data[0] != (byte)InteractionKind.PlayerJoin) return false;
        Guid id = new(data.Slice(1, 16));
        if (id == Guid.Empty) return false;
        int offset = 17;
        if (!TryReadString(data, ref offset, MaximumNameBytes, out string rawName)) return false;
        byte color = 0;
        if (offset + 1 == data.Length) color = PlayerColors.Clamp(data[offset++]);
        if (offset != data.Length) return false;
        packet = new(id, GameSettings.SanitizePlayerName(rawName), color);
        return true;
    }

    public static byte[] EncodePlayerInput(PlayerInputPacket packet)
    {
        if (!ValidPosition(packet.Position) || !Finite(packet.Yaw) || !Finite(packet.Pitch) || !Finite(packet.WalkPhase))
            throw new ArgumentException("Invalid player input coordinates or orientation.");
        byte[] key = Utf8Bytes(packet.HeldItemKey ?? "", MaximumKeyBytes);
        var buf = new byte[42 + key.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0), packet.Sequence);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(4), packet.Position.X);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(12), packet.Position.Y);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(20), packet.Position.Z);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(28), packet.Yaw);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(32), packet.Pitch);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(36), packet.WalkPhase);
        buf[40] = (byte)packet.Flags;
        buf[41] = (byte)key.Length;
        key.CopyTo(buf.AsSpan(42));
        return buf;
    }

    public static bool TryDecodePlayerInput(ReadOnlySpan<byte> data, out PlayerInputPacket packet)
    {
        packet = default;
        if (data.Length < 42) return false;
        uint seq = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(0));
        var pos = new WorldPosition(
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(4)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(12)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(20)));
        float yaw = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(28));
        float pitch = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(32));
        float walk = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(36));
        var flags = (PlayerPoseFlags)data[40];
        if (!ValidPosition(pos) || !Finite(yaw) || !Finite(pitch) || !Finite(walk)) return false;
        int offset = 41;
        if (!TryReadString(data, ref offset, MaximumKeyBytes, out string key) || offset != data.Length) return false;
        packet = new(seq, pos, yaw, pitch, walk, flags, key);
        return true;
    }

    public static byte[] EncodeWorldSnapshot(WorldSnapshotPacket packet)
    {
        if (!ValidPosition(packet.Spawn) || !Finite(packet.TimeOfDay) || packet.TimeOfDay < 0 || packet.TimeOfDay >= WorldTime.DaySeconds
            || !Finite(packet.WeatherX) || !Finite(packet.WeatherZ) || !Finite(packet.WeatherRadius) || packet.WeatherRadius < 0 || packet.WeatherRadius > 512)
            throw new ArgumentException("Invalid world snapshot values.");
        byte[] worldName = Utf8Bytes(packet.WorldName ?? "", MaximumWorldNameBytes);
        byte[] hostName = Utf8Bytes(GameSettings.SanitizePlayerName(packet.HostName), MaximumNameBytes);
        byte[] genKey = Utf8Bytes(packet.GeneratorKey ?? "", MaximumKeyBytes);
        int total = 1 + 4 + 4 + 1 + 1 + 1 + 8 + 1 + 8 + 8 + 4 + 24 + 1 + worldName.Length + 1 + hostName.Length + 1 + genKey.Length + 4;
        var buf = new byte[total];
        int o = 0;
        buf[o++] = (byte)WorldStateKind.Snapshot;
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(o), packet.Seed); o += 4;
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(o), packet.GeneratorVersion); o += 4;
        buf[o++] = (byte)packet.GameMode;
        buf[o++] = (byte)packet.Difficulty;
        buf[o++] = (byte)(packet.AllowCheats ? 1 : 0);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), packet.TimeOfDay); o += 8;
        buf[o++] = (byte)(packet.WeatherActive ? 1 : 0);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), packet.WeatherX); o += 8;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), packet.WeatherZ); o += 8;
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(o), packet.WeatherRadius); o += 4;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), packet.Spawn.X); o += 8;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), packet.Spawn.Y); o += 8;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(o), packet.Spawn.Z); o += 8;
        buf[o++] = (byte)worldName.Length; worldName.CopyTo(buf.AsSpan(o)); o += worldName.Length;
        buf[o++] = (byte)hostName.Length; hostName.CopyTo(buf.AsSpan(o)); o += hostName.Length;
        buf[o++] = (byte)genKey.Length; genKey.CopyTo(buf.AsSpan(o)); o += genKey.Length;
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(o), packet.AssignedPeerId);
        return buf;
    }

    public static bool TryDecodeWorldSnapshot(ReadOnlySpan<byte> data, out WorldSnapshotPacket packet)
    {
        packet = default;
        if (data.Length < 68 || data[0] != (byte)WorldStateKind.Snapshot) return false;
        int o = 1;
        int seed = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(o)); o += 4;
        int genVersion = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(o)); o += 4;
        var mode = (GameMode)data[o++];
        var diff = (Difficulty)data[o++];
        byte cheatsByte = data[o++];
        double time = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)); o += 8;
        byte weatherActive = data[o++];
        double weatherX = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)); o += 8;
        double weatherZ = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)); o += 8;
        float weatherRadius = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(o)); o += 4;
        var spawn = new WorldPosition(
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o + 8)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(o + 16)));
        o += 24;
        if (genVersion < 1 || !Enum.IsDefined(mode) || !Enum.IsDefined(diff) || cheatsByte > 1 || weatherActive > 1
            || !Finite(time) || time < 0 || time >= WorldTime.DaySeconds
            || !Finite(weatherX) || !Finite(weatherZ) || !Finite(weatherRadius) || weatherRadius is < 0 or > 512 || !ValidPosition(spawn))
            return false;
        if (!TryReadString(data, ref o, MaximumWorldNameBytes, out string worldName)
            || !TryReadString(data, ref o, MaximumNameBytes, out string hostName)
            || !TryReadString(data, ref o, MaximumKeyBytes, out string genKey))
            return false;
        uint assignedPeerId = 0;
        if (o + 4 == data.Length) { assignedPeerId = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(o)); o += 4; }
        if (o != data.Length) return false;
        packet = new(seed, genVersion, mode, diff, cheatsByte == 1, time, weatherActive == 1, weatherX, weatherZ, weatherRadius, spawn,
            worldName, GameSettings.SanitizePlayerName(hostName), genKey, assignedPeerId);
        return true;
    }

    public static byte[] EncodeWorldClock(WorldClockPacket packet)
    {
        if (!Finite(packet.TimeOfDay) || packet.TimeOfDay < 0 || packet.TimeOfDay >= WorldTime.DaySeconds
            || !Finite(packet.WeatherX) || !Finite(packet.WeatherZ) || !Finite(packet.WeatherRadius) || packet.WeatherRadius is < 0 or > 512)
            throw new ArgumentException("Invalid world clock or weather value.");
        var buf = new byte[32];
        buf[0] = (byte)WorldStateKind.ClockAndWeather;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(1), packet.TimeOfDay);
        buf[9] = (byte)(packet.WeatherActive ? 1 : 0);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(10), packet.WeatherX);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(18), packet.WeatherZ);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(26), packet.WeatherRadius);
        buf[30] = (byte)packet.GameMode;
        buf[31] = (byte)packet.Difficulty;
        return buf;
    }

    public static bool TryDecodeWorldClock(ReadOnlySpan<byte> data, out WorldClockPacket packet)
    {
        packet = default;
        if (data.Length != 32 || data[0] != (byte)WorldStateKind.ClockAndWeather) return false;
        double time = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(1));
        byte weatherActive = data[9];
        double weatherX = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(10));
        double weatherZ = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(18));
        float weatherRadius = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(26));
        var mode = (GameMode)data[30];
        var diff = (Difficulty)data[31];
        if (!Finite(time) || time < 0 || time >= WorldTime.DaySeconds || weatherActive > 1
            || !Finite(weatherX) || !Finite(weatherZ) || !Finite(weatherRadius) || weatherRadius is < 0 or > 512
            || !Enum.IsDefined(mode) || !Enum.IsDefined(diff))
            return false;
        packet = new(time, weatherActive == 1, weatherX, weatherZ, weatherRadius, mode, diff);
        return true;
    }

    public static byte[] EncodePlayerCorrection(PlayerCorrectionPacket packet)
    {
        if (!ValidPosition(packet.Position) || !Finite(packet.Health) || packet.Health < 0 || packet.Health > 20)
            throw new ArgumentException("Invalid player correction values.");
        var buf = new byte[38];
        buf[0] = (byte)WorldStateKind.PlayerCorrection;
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(1), packet.LastSequence);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(5), packet.Position.X);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(13), packet.Position.Y);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(21), packet.Position.Z);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(29), packet.Health);
        buf[37] = (byte)(packet.Dead ? 1 : 0);
        return buf;
    }

    public static bool TryDecodePlayerCorrection(ReadOnlySpan<byte> data, out PlayerCorrectionPacket packet)
    {
        packet = default;
        if (data.Length != 38 || data[0] != (byte)WorldStateKind.PlayerCorrection) return false;
        uint seq = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(1));
        var pos = new WorldPosition(
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(5)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(13)),
            BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(21)));
        double health = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(29));
        byte dead = data[37];
        if (!ValidPosition(pos) || !Finite(health) || health < 0 || health > 20 || dead > 1) return false;
        packet = new(seq, pos, health, dead == 1);
        return true;
    }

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

    public static byte[] EncodeChunkRequest(ChunkRequestPacket packet)
    {
        if (!Enum.IsDefined(packet.Action)) throw new ArgumentException("Invalid chunk request action.");
        Coordinates.Validate(packet.Address);
        var buf = new byte[17];
        buf[0] = (byte)packet.Action;
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(1), packet.Address.X);
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(9), packet.Address.Z);
        return buf;
    }

    private const long MaximumChunkCoordinate = Coordinates.MaximumBlock / ChunkAddress.Side;

    private static bool ValidChunkAddress(long cx, long cz, out ChunkAddress address)
    {
        address = default;
        if (cx < -MaximumChunkCoordinate || cx > MaximumChunkCoordinate || cz < -MaximumChunkCoordinate || cz > MaximumChunkCoordinate)
            return false;
        address = new ChunkAddress(cx, cz);
        return Coordinates.Valid(address.BlockX, address.BlockZ) && Coordinates.Valid(address.BlockX + 15, address.BlockZ + 15);
    }

    public static bool TryDecodeChunkRequest(ReadOnlySpan<byte> data, out ChunkRequestPacket packet)
    {
        packet = default;
        if (data.Length != 17) return false;
        var action = (ChunkRequestAction)data[0];
        if (!Enum.IsDefined(action)) return false;
        long cx = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(1));
        long cz = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(9));
        if (!ValidChunkAddress(cx, cz, out var addr)) return false;
        packet = new(action, addr);
        return true;
    }

    public const int ChunkSliceHeaderBytes = 32;
    public const int MaximumChunkSliceBytes = NetworkProtocol.MaximumPayloadBytes - ChunkSliceHeaderBytes; // 982 bytes
    public const int MaximumCompressedChunkBytes = 262144;
    public const int MaximumUncompressedChunkBytes = 524288;
    public const int MaximumChunkSlices = 512;

    public static byte[] EncodeChunkSlice(ChunkSlicePacket packet)
    {
        if (packet.Data == null || packet.Data.Length == 0 || packet.Data.Length > MaximumChunkSliceBytes
            || packet.CompressedBytes <= 0 || packet.CompressedBytes > MaximumCompressedChunkBytes
            || packet.UncompressedBytes <= 0 || packet.UncompressedBytes > MaximumUncompressedChunkBytes
            || packet.SliceCount == 0 || packet.SliceCount > MaximumChunkSlices || packet.SliceIndex >= packet.SliceCount)
            throw new ArgumentException("Invalid chunk slice payload.");
        Coordinates.Validate(packet.Address);
        var buf = new byte[ChunkSliceHeaderBytes + packet.Data.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0), packet.TransferId);
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(4), packet.Address.X);
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(12), packet.Address.Z);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(20), packet.CompressedBytes);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(24), packet.UncompressedBytes);
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(28), packet.SliceIndex);
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(30), packet.SliceCount);
        packet.Data.CopyTo(buf.AsSpan(ChunkSliceHeaderBytes));
        return buf;
    }

    public static bool TryDecodeChunkSlice(ReadOnlySpan<byte> data, out ChunkSlicePacket packet)
    {
        packet = default;
        if (data.Length <= ChunkSliceHeaderBytes || data.Length > NetworkProtocol.MaximumPayloadBytes) return false;
        uint transferId = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(0));
        long cx = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(4));
        long cz = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(12));
        int compLen = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(20));
        int rawLen = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(24));
        ushort index = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(28));
        ushort count = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(30));
        if (!ValidChunkAddress(cx, cz, out var addr)
            || compLen <= 0 || compLen > MaximumCompressedChunkBytes
            || rawLen <= 0 || rawLen > MaximumUncompressedChunkBytes
            || count == 0 || count > MaximumChunkSlices || index >= count)
            return false;
        packet = new(transferId, addr, compLen, rawLen, index, count, data.Slice(ChunkSliceHeaderBytes).ToArray());
        return true;
    }

    public static byte[] EncodeBlockDelta(BlockDeltaPacket packet)
    {
        if (packet.Cell.Y < 0 || packet.Cell.Y >= World.Height
            || !Coordinates.Valid(packet.Cell.X, packet.Cell.Z) || packet.State == null)
            throw new ArgumentException("Invalid block delta cell or state.");
        byte[] blockKey = Utf8Bytes(packet.State.Block.Value, MaximumKeyBytes);
        var props = new List<(byte[] K, byte[] V)>(packet.State.Properties.Count);
        int propBytes = 0;
        foreach (var pair in packet.State.Properties)
        {
            byte[] k = Utf8Bytes(pair.Key, 32), v = Utf8Bytes(pair.Value, 32);
            props.Add((k, v));
            propBytes += 2 + k.Length + v.Length;
        }
        int total = 1 + 20 + 1 + blockKey.Length + 1 + propBytes;
        if (total > NetworkProtocol.MaximumPayloadBytes || props.Count > 16)
            throw new ArgumentException("Block state exceeds packet budget.");
        var buf = new byte[total];
        int o = 0;
        buf[o++] = (byte)WorldStateKind.BlockDelta;
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(o), packet.Cell.X); o += 8;
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(o), packet.Cell.Y); o += 4;
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(o), packet.Cell.Z); o += 8;
        buf[o++] = (byte)blockKey.Length; blockKey.CopyTo(buf.AsSpan(o)); o += blockKey.Length;
        buf[o++] = (byte)props.Count;
        foreach (var (k, v) in props)
        {
            buf[o++] = (byte)k.Length; k.CopyTo(buf.AsSpan(o)); o += k.Length;
            buf[o++] = (byte)v.Length; v.CopyTo(buf.AsSpan(o)); o += v.Length;
        }
        return buf;
    }

    public static bool TryDecodeBlockDelta(ReadOnlySpan<byte> data, out BlockDeltaPacket packet)
    {
        packet = default;
        if (data.Length < 23 || data[0] != (byte)WorldStateKind.BlockDelta) return false;
        int o = 1;
        long x = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(o)); o += 8;
        int y = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(o)); o += 4;
        long z = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(o)); o += 8;
        if (y < 0 || y >= World.Height || !Coordinates.Valid(x, z)) return false;
        if (!TryReadString(data, ref o, MaximumKeyBytes, out string blockKey) || string.IsNullOrEmpty(blockKey) || o >= data.Length) return false;
        int propCount = data[o++];
        if (propCount > 16) return false;
        var props = new KeyValuePair<string, string>[propCount];
        for (int i = 0; i < propCount; i++)
        {
            if (!TryReadString(data, ref o, 32, out string k) || !TryReadString(data, ref o, 32, out string v) || string.IsNullOrEmpty(k))
                return false;
            props[i] = new(k, v);
        }
        if (o != data.Length) return false;
        try { packet = new(new Point3(x, y, z), new RegisteredBlockState(new ContentKey(blockKey), props)); return true; }
        catch (ArgumentException) { return false; }
    }

    public static List<byte[]> EncodeBlockDeltaBatches(ChunkAddress chunk, IReadOnlyList<(ushort LocalIndex, RegisteredBlockState State)> changes)
    {
        Coordinates.Validate(chunk);
        var packets = new List<byte[]>();
        if (changes == null || changes.Count == 0) return packets;

        int i = 0;
        while (i < changes.Count)
        {
            var palette = new List<RegisteredBlockState>(8);
            var paletteBytes = new List<byte[]>(8);
            var paletteMap = new Dictionary<RegisteredBlockState, byte>();
            var entries = new List<(ushort LocalIndex, byte PaletteIndex)>(64);
            // Header: 1 (kind) + 8 (cx) + 8 (cz) + 1 (paletteCount) + 2 (entryCount) = 20 bytes
            int payloadBytes = 20;
            const int maxBytes = NetworkProtocol.MaximumPayloadBytes - 16;

            while (i < changes.Count && entries.Count < 300)
            {
                var (localIdx, state) = changes[i];
                if (localIdx >= Chunk.BlockCount || state == null) { i++; continue; }
                int addedBytes = 3; // ushort localIndex + byte paletteIndex
                byte palIdx;
                byte[] encodedState = null;
                if (!paletteMap.TryGetValue(state, out palIdx))
                {
                    if (palette.Count >= 64) break;
                    encodedState = EncodeRegisteredStateBody(state);
                    addedBytes += encodedState.Length;
                    palIdx = (byte)palette.Count;
                }
                if (payloadBytes + addedBytes > maxBytes && entries.Count > 0) break;
                if (encodedState != null)
                {
                    paletteMap[state] = palIdx;
                    palette.Add(state);
                    paletteBytes.Add(encodedState);
                }
                entries.Add((localIdx, palIdx));
                payloadBytes += addedBytes;
                i++;
            }

            if (entries.Count == 0) break;
            var buf = new byte[payloadBytes];
            int o = 0;
            buf[o++] = (byte)WorldStateKind.BlockDeltaBatch;
            BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(o), chunk.X); o += 8;
            BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(o), chunk.Z); o += 8;
            buf[o++] = (byte)palette.Count;
            for (int p = 0; p < paletteBytes.Count; p++)
            {
                paletteBytes[p].CopyTo(buf.AsSpan(o));
                o += paletteBytes[p].Length;
            }
            BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(o), (ushort)entries.Count); o += 2;
            for (int e = 0; e < entries.Count; e++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(o), entries[e].LocalIndex); o += 2;
                buf[o++] = entries[e].PaletteIndex;
            }
            packets.Add(buf);
        }
        return packets;
    }

    private static byte[] EncodeRegisteredStateBody(RegisteredBlockState state)
    {
        byte[] blockKey = Utf8Bytes(state.Block.Value, MaximumKeyBytes);
        var props = new List<(byte[] K, byte[] V)>(state.Properties.Count);
        int propBytes = 0;
        foreach (var pair in state.Properties)
        {
            byte[] k = Utf8Bytes(pair.Key, 32), v = Utf8Bytes(pair.Value, 32);
            props.Add((k, v));
            propBytes += 2 + k.Length + v.Length;
        }
        if (props.Count > 16) throw new ArgumentException("Block state exceeds property budget.");
        var buf = new byte[1 + blockKey.Length + 1 + propBytes];
        int o = 0;
        buf[o++] = (byte)blockKey.Length; blockKey.CopyTo(buf.AsSpan(o)); o += blockKey.Length;
        buf[o++] = (byte)props.Count;
        foreach (var (k, v) in props)
        {
            buf[o++] = (byte)k.Length; k.CopyTo(buf.AsSpan(o)); o += k.Length;
            buf[o++] = (byte)v.Length; v.CopyTo(buf.AsSpan(o)); o += v.Length;
        }
        return buf;
    }

    public static bool TryDecodeBlockDeltaBatch(ReadOnlySpan<byte> data, out BlockDeltaPacket[] deltas)
    {
        deltas = Array.Empty<BlockDeltaPacket>();
        if (data.Length < 20 || data[0] != (byte)WorldStateKind.BlockDeltaBatch) return false;
        int o = 1;
        long cx = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(o)); o += 8;
        long cz = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(o)); o += 8;
        if (!ValidChunkAddress(cx, cz, out var chunk)) return false;
        byte paletteCount = data[o++];
        if (paletteCount == 0 || paletteCount > 64) return false;
        var palette = new RegisteredBlockState[paletteCount];
        for (int p = 0; p < paletteCount; p++)
        {
            if (!TryReadString(data, ref o, MaximumKeyBytes, out string blockKey) || string.IsNullOrEmpty(blockKey) || o >= data.Length) return false;
            int propCount = data[o++];
            if (propCount > 16) return false;
            var props = new KeyValuePair<string, string>[propCount];
            for (int k = 0; k < propCount; k++)
            {
                if (!TryReadString(data, ref o, 32, out string pk) || !TryReadString(data, ref o, 32, out string pv) || string.IsNullOrEmpty(pk))
                    return false;
                props[k] = new(pk, pv);
            }
            try { palette[p] = new RegisteredBlockState(new ContentKey(blockKey), props); }
            catch (ArgumentException) { return false; }
        }
        if (o + 2 > data.Length) return false;
        int entryCount = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o)); o += 2;
        if (entryCount == 0 || entryCount > 300 || o + entryCount * 3 != data.Length) return false;
        deltas = new BlockDeltaPacket[entryCount];
        for (int e = 0; e < entryCount; e++)
        {
            ushort localIdx = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o)); o += 2;
            byte palIdx = data[o++];
            if (localIdx >= Chunk.BlockCount || palIdx >= paletteCount) return false;
            int lx = localIdx % Chunk.Size;
            int lz = (localIdx / Chunk.Size) % Chunk.Size;
            int y = localIdx / (Chunk.Size * Chunk.Size);
            deltas[e] = new BlockDeltaPacket(new Point3(chunk.BlockX + lx, y, chunk.BlockZ + lz), palette[palIdx]);
        }
        return true;
    }

    public static byte[] EncodeBlockBreak(BlockBreakRequestPacket packet)
    {
        if (packet.Cell.Y < 0 || packet.Cell.Y >= World.Height || !Coordinates.Valid(packet.Cell.X, packet.Cell.Z))
            throw new ArgumentException("Invalid block break cell.");
        var buf = new byte[21];
        buf[0] = (byte)InteractionKind.BlockBreak;
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(1), packet.Cell.X);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(9), packet.Cell.Y);
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(13), packet.Cell.Z);
        return buf;
    }

    public static bool TryDecodeBlockBreak(ReadOnlySpan<byte> data, out BlockBreakRequestPacket packet)
    {
        packet = default;
        if (data.Length != 21 || data[0] != (byte)InteractionKind.BlockBreak) return false;
        long x = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(1));
        int y = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(9));
        long z = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(13));
        if (y < 0 || y >= World.Height || !Coordinates.Valid(x, z)) return false;
        packet = new(new Point3(x, y, z));
        return true;
    }

    public static byte[] EncodeBlockPlace(BlockPlaceRequestPacket packet)
    {
        if (packet.Cell.Y < 0 || packet.Cell.Y >= World.Height || !Coordinates.Valid(packet.Cell.X, packet.Cell.Z)
            || Math.Abs(packet.Normal.X) + Math.Abs(packet.Normal.Y) + Math.Abs(packet.Normal.Z) != 1
            || !Finite(packet.Yaw) || packet.HotbarSlot >= 9)
            throw new ArgumentException("Invalid block place request.");
        byte[] key = Utf8Bytes(packet.ItemKey ?? "", MaximumKeyBytes);
        var buf = new byte[30 + key.Length];
        buf[0] = (byte)InteractionKind.BlockPlace;
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(1), packet.Cell.X);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(9), packet.Cell.Y);
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(13), packet.Cell.Z);
        buf[21] = unchecked((byte)(sbyte)packet.Normal.X);
        buf[22] = unchecked((byte)(sbyte)packet.Normal.Y);
        buf[23] = unchecked((byte)(sbyte)packet.Normal.Z);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(24), packet.Yaw);
        buf[28] = (byte)(packet.HotbarSlot | (packet.UpperHalf ? 0x80 : 0));
        buf[29] = (byte)key.Length;
        key.CopyTo(buf.AsSpan(30));
        return buf;
    }

    public static bool TryDecodeBlockPlace(ReadOnlySpan<byte> data, out BlockPlaceRequestPacket packet)
    {
        packet = default;
        if (data.Length < 30 || data[0] != (byte)InteractionKind.BlockPlace) return false;
        long x = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(1));
        int y = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(9));
        long z = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(13));
        int nx = (sbyte)data[21], ny = (sbyte)data[22], nz = (sbyte)data[23];
        float yaw = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(24));
        byte rawSlot = data[28];
        bool upperHalf = (rawSlot & 0x80) != 0;
        byte slot = (byte)(rawSlot & 0x7F);
        if (y < 0 || y >= World.Height || !Coordinates.Valid(x, z) || Math.Abs(nx) + Math.Abs(ny) + Math.Abs(nz) != 1
            || !Finite(yaw) || slot >= 9)
            return false;
        int o = 29;
        if (!TryReadString(data, ref o, MaximumKeyBytes, out string key) || o != data.Length) return false;
        packet = new(new Point3(x, y, z), new Point3(nx, ny, nz), yaw, slot, key, upperHalf);
        return true;
    }

    public static byte[] EncodeBlockUse(BlockUseRequestPacket packet)
    {
        if (packet.Cell.Y < 0 || packet.Cell.Y >= World.Height || !Coordinates.Valid(packet.Cell.X, packet.Cell.Z))
            throw new ArgumentException("Invalid block use cell.");
        var buf = new byte[21];
        buf[0] = (byte)InteractionKind.BlockUse;
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(1), packet.Cell.X);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(9), packet.Cell.Y);
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(13), packet.Cell.Z);
        return buf;
    }

    public static bool TryDecodeBlockUse(ReadOnlySpan<byte> data, out BlockUseRequestPacket packet)
    {
        packet = default;
        if (data.Length != 21 || data[0] != (byte)InteractionKind.BlockUse) return false;
        long x = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(1));
        int y = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(9));
        long z = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(13));
        if (y < 0 || y >= World.Height || !Coordinates.Valid(x, z)) return false;
        packet = new(new Point3(x, y, z));
        return true;
    }
}
