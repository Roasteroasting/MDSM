using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Networking;

// Explicit little-endian codecs with strict length, finiteness and string bounds.
public static partial class MultiplayerCodec
{
    public const int MaximumKeyBytes = 64;
    public const int MaximumNameBytes = 48;
    public const int MaximumWorldNameBytes = 96;
    public const int ChunkSliceHeaderBytes = 32;
    public const int MaximumChunkSliceBytes = NetworkProtocol.MaximumPayloadBytes - ChunkSliceHeaderBytes; // 982 bytes
    public const int MaximumCompressedChunkBytes = 262144;
    public const int MaximumUncompressedChunkBytes = 524288;
    public const int MaximumChunkSlices = 512;
    public const int MaximumTowerLamps = (NetworkProtocol.MaximumPayloadBytes - 3) / 20; // 50 lamps = 1003 bytes <= 1014
    private const long MaximumChunkCoordinate = Coordinates.MaximumBlock / ChunkAddress.Side;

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

    private static bool ValidChunkAddress(long cx, long cz, out ChunkAddress address)
    {
        address = default;
        if (cx < -MaximumChunkCoordinate || cx > MaximumChunkCoordinate || cz < -MaximumChunkCoordinate || cz > MaximumChunkCoordinate)
            return false;
        address = new ChunkAddress(cx, cz);
        return Coordinates.Valid(address.BlockX, address.BlockZ) && Coordinates.Valid(address.BlockX + 15, address.BlockZ + 15);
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
        int total = 1 + 4 + 4 + 1 + 1 + 1 + 8 + 1 + 8 + 8 + 4 + 24 + 1 + worldName.Length + 1 + hostName.Length + 1 + genKey.Length + 4 + 4;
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
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(o), packet.AssignedPeerId); o += 4;
        buf[o++] = (byte)packet.Seasons;
        buf[o++] = (byte)packet.CurrentSeason;
        buf[o++] = packet.SeasonOverride.HasValue ? (byte)packet.SeasonOverride.Value : (byte)0xFF;
        buf[o] = (byte)(packet.NoiseBiomes ? 1 : 0);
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
        SeasonsMode seasons = SeasonsMode.Off;
        Season currentSeason = Season.Spring;
        Season? seasonOverride = null;
        bool noiseBiomes = true;
        if (o + 4 <= data.Length)
        {
            assignedPeerId = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(o)); o += 4;
            if (o + 4 == data.Length)
            {
                seasons = (SeasonsMode)data[o++];
                currentSeason = (Season)data[o++];
                byte ov = data[o++];
                byte nb = data[o++];
                if (!Enum.IsDefined(seasons) || !Enum.IsDefined(currentSeason) || nb > 1) return false;
                if (ov != 0xFF)
                {
                    var ovSeason = (Season)ov;
                    if (!Enum.IsDefined(ovSeason)) return false;
                    seasonOverride = ovSeason;
                }
                noiseBiomes = nb == 1;
            }
        }
        if (o != data.Length) return false;
        packet = new(seed, genVersion, mode, diff, cheatsByte == 1, time, weatherActive == 1, weatherX, weatherZ, weatherRadius, spawn,
            worldName, GameSettings.SanitizePlayerName(hostName), genKey, assignedPeerId, seasons, currentSeason, seasonOverride, noiseBiomes);
        return true;
    }

    public static byte[] EncodeWorldClock(WorldClockPacket packet)
    {
        if (!Finite(packet.TimeOfDay) || packet.TimeOfDay < 0 || packet.TimeOfDay >= WorldTime.DaySeconds
            || !Finite(packet.WeatherX) || !Finite(packet.WeatherZ) || !Finite(packet.WeatherRadius) || packet.WeatherRadius is < 0 or > 512)
            throw new ArgumentException("Invalid world clock or weather value.");
        var buf = new byte[33];
        buf[0] = (byte)WorldStateKind.ClockAndWeather;
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(1), packet.TimeOfDay);
        buf[9] = (byte)(packet.WeatherActive ? 1 : 0);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(10), packet.WeatherX);
        BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(18), packet.WeatherZ);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(26), packet.WeatherRadius);
        buf[30] = (byte)packet.GameMode;
        buf[31] = (byte)packet.Difficulty;
        buf[32] = (byte)packet.CurrentSeason;
        return buf;
    }

    public static bool TryDecodeWorldClock(ReadOnlySpan<byte> data, out WorldClockPacket packet)
    {
        packet = default;
        if (data.Length is not (32 or 33) || data[0] != (byte)WorldStateKind.ClockAndWeather) return false;
        double time = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(1));
        byte weatherActive = data[9];
        double weatherX = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(10));
        double weatherZ = BinaryPrimitives.ReadDoubleLittleEndian(data.Slice(18));
        float weatherRadius = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(26));
        var mode = (GameMode)data[30];
        var diff = (Difficulty)data[31];
        Season season = Season.Spring;
        if (data.Length == 33)
        {
            season = (Season)data[32];
            if (!Enum.IsDefined(season)) return false;
        }
        if (!Finite(time) || time < 0 || time >= WorldTime.DaySeconds || weatherActive > 1
            || !Finite(weatherX) || !Finite(weatherZ) || !Finite(weatherRadius) || weatherRadius is < 0 or > 512
            || !Enum.IsDefined(mode) || !Enum.IsDefined(diff))
            return false;
        packet = new(time, weatherActive == 1, weatherX, weatherZ, weatherRadius, mode, diff, season);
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
        if (packet.Cell.Y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || packet.Cell.Y >= World.Height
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
        if (y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || y >= World.Height || !Coordinates.Valid(x, z)) return false;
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
            int payloadBytes = 20;
            const int maxBytes = NetworkProtocol.MaximumPayloadBytes - 16;

            while (i < changes.Count && entries.Count < 300)
            {
                var (localIdx, state) = changes[i];
                if (localIdx >= Chunk.BlockCount || state == null) { i++; continue; }
                int addedBytes = 3;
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
        if (packet.Cell.Y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || packet.Cell.Y >= World.Height || !Coordinates.Valid(packet.Cell.X, packet.Cell.Z))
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
        if (y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || y >= World.Height || !Coordinates.Valid(x, z)) return false;
        packet = new(new Point3(x, y, z));
        return true;
    }

    public static byte[] EncodeBlockPlace(BlockPlaceRequestPacket packet)
    {
        if (packet.Cell.Y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || packet.Cell.Y >= World.Height || !Coordinates.Valid(packet.Cell.X, packet.Cell.Z)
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
        if (y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || y >= World.Height || !Coordinates.Valid(x, z) || Math.Abs(nx) + Math.Abs(ny) + Math.Abs(nz) != 1
            || !Finite(yaw) || slot >= 9)
            return false;
        int o = 29;
        if (!TryReadString(data, ref o, MaximumKeyBytes, out string key) || o != data.Length) return false;
        packet = new(new Point3(x, y, z), new Point3(nx, ny, nz), yaw, slot, key, upperHalf);
        return true;
    }

    public static byte[] EncodeBlockUse(BlockUseRequestPacket packet)
    {
        if (packet.Cell.Y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || packet.Cell.Y >= World.Height || !Coordinates.Valid(packet.Cell.X, packet.Cell.Z))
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
        if (y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || y >= World.Height || !Coordinates.Valid(x, z)) return false;
        packet = new(new Point3(x, y, z));
        return true;
    }

    public static byte[] EncodeBedSleep(BedSleepRequestPacket packet)
    {
        if (packet.Enter && (packet.Cell.Y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || packet.Cell.Y >= World.Height || !Coordinates.Valid(packet.Cell.X, packet.Cell.Z)))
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
        if (enter && (y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || y >= World.Height || !Coordinates.Valid(x, z))) return false;
        packet = new(enter, new Point3(x, y, z));
        return true;
    }

    public static byte[] EncodeSignEdit(SignEditRequestPacket packet)
    {
        if (packet.Cell.Y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || packet.Cell.Y >= World.Height || !Coordinates.Valid(packet.Cell.X, packet.Cell.Z))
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
        if (y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || y >= World.Height || !Coordinates.Valid(x, z)) return false;
        int o = 21;
        if (!TryReadString(data, ref o, 128, out string text) || o != data.Length) return false;
        packet = new(new Point3(x, y, z), text);
        return true;
    }

    public static byte[] EncodeSignSync(SignSyncPacket packet)
    {
        if (packet.Cell.Y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || packet.Cell.Y >= World.Height || !Coordinates.Valid(packet.Cell.X, packet.Cell.Z))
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
        if (y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || y >= World.Height || !Coordinates.Valid(x, z)) return false;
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
            if (y < MDSM.Worlds.DimensionConfig.Overworld.Bounds.MinY || y >= World.Height || !Coordinates.Valid(x, z)) return false;
            lamps[i] = new Point3(x, y, z);
        }
        packet = new(lamps);
        return true;
    }
}
