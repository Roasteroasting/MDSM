using System;
using System.Buffers.Binary;
using System.Text;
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
    Flying = 1 << 3
}

public enum InteractionKind : byte { PlayerJoin = 1 }
public enum WorldStateKind : byte { Snapshot = 1, ClockAndWeather = 2, PlayerCorrection = 3 }
public enum EntityLifecycleKind : byte { PlayerJoined = 1, PlayerLeft = 2 }

public readonly record struct PlayerJoinPacket(Guid PlayerId, string Name);

public readonly record struct PlayerInputPacket(uint Sequence, WorldPosition Position, float Yaw, float Pitch,
    float WalkPhase, PlayerPoseFlags Flags, string HeldItemKey);

public readonly record struct WorldSnapshotPacket(int Seed, int GeneratorVersion, GameMode GameMode, Difficulty Difficulty,
    bool AllowCheats, double TimeOfDay, bool WeatherActive, double WeatherX, double WeatherZ, float WeatherRadius,
    WorldPosition Spawn, string WorldName, string HostName, string GeneratorKey);

public readonly record struct WorldClockPacket(double TimeOfDay, bool WeatherActive, double WeatherX, double WeatherZ,
    float WeatherRadius, GameMode GameMode, Difficulty Difficulty);

public readonly record struct PlayerCorrectionPacket(uint LastSequence, WorldPosition Position, double Health, bool Dead);

public readonly record struct EntityLifecyclePacket(EntityLifecycleKind Kind, uint PeerId, Guid PlayerId, string Name,
    WorldPosition Position, float Yaw, float Pitch);

public readonly record struct EntityStatePacket(uint Tick, uint PeerId, WorldPosition Position, float Yaw, float Pitch,
    float WalkPhase, PlayerPoseFlags Flags, string HeldItemKey);

// Explicit little-endian codecs with strict length, finiteness and string bounds.
public static class MultiplayerCodec
{
    public const int MaximumKeyBytes = 64;
    public const int MaximumNameBytes = 48;
    public const int MaximumWorldNameBytes = 96;

    private static bool Finite(double v) => double.IsFinite(v);
    private static bool Finite(float v) => float.IsFinite(v);
    private static bool ValidPosition(WorldPosition p) => p.Valid && Math.Abs(p.X) <= Coordinates.MaximumBlock + 16 && Math.Abs(p.Z) <= Coordinates.MaximumBlock + 16 && p.Y is >= -64 and <= 512;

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
        var buf = new byte[1 + 16 + 1 + nameBytes.Length];
        buf[0] = (byte)InteractionKind.PlayerJoin;
        packet.PlayerId.TryWriteBytes(buf.AsSpan(1, 16));
        buf[17] = (byte)nameBytes.Length;
        nameBytes.CopyTo(buf.AsSpan(18));
        return buf;
    }

    public static bool TryDecodeJoin(ReadOnlySpan<byte> data, out PlayerJoinPacket packet)
    {
        packet = default;
        if (data.Length < 18 || data[0] != (byte)InteractionKind.PlayerJoin) return false;
        Guid id = new(data.Slice(1, 16));
        if (id == Guid.Empty) return false;
        int offset = 17;
        if (!TryReadString(data, ref offset, MaximumNameBytes, out string rawName) || offset != data.Length) return false;
        packet = new(id, GameSettings.SanitizePlayerName(rawName));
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
        int total = 1 + 4 + 4 + 1 + 1 + 1 + 8 + 1 + 8 + 8 + 4 + 24 + 1 + worldName.Length + 1 + hostName.Length + 1 + genKey.Length;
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
        buf[o++] = (byte)genKey.Length; genKey.CopyTo(buf.AsSpan(o));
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
            || !TryReadString(data, ref o, MaximumKeyBytes, out string genKey)
            || o != data.Length)
            return false;
        packet = new(seed, genVersion, mode, diff, cheatsByte == 1, time, weatherActive == 1, weatherX, weatherZ, weatherRadius, spawn,
            worldName, GameSettings.SanitizePlayerName(hostName), genKey);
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
        var buf = new byte[1 + 4 + 16 + 24 + 8 + 1 + name.Length];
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
        name.CopyTo(buf.AsSpan(o));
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
        if (!TryReadString(data, ref o, MaximumNameBytes, out string name) || o != data.Length) return false;
        packet = new(kind, peerId, playerId, GameSettings.SanitizePlayerName(name), pos, yaw, pitch);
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
}
