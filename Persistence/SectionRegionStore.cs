using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MDSM.Worlds.Streaming;

namespace MDSM.Persistence;

/// <summary>
/// 3D region store for 16x16x16 cubic sections stored inside <c>&lt;regionsDir&gt;/sections/s.X.Y.Z.mdr</c>.
/// Each region holds 16x16x16 = 4096 section slots with dual checksummed index pages and Zstd payloads.
/// </summary>
internal sealed class SectionRegionStore : IDisposable
{
    internal const int MaximumPayload = 4 * 1024 * 1024;
    internal const int MaximumWriteBatch = 128;
    private const uint Magic = 0x5352444D; // "SRDM"
    private const int Slots = 16 * 16 * 16; // 4096
    private const int Header = 40; // magic(4) + ver(4) + rx(8) + ry(4) + rz(8) + reserved(12)
    private const int Page = 8 + Slots * 12 + 32;
    private const int DataStart = Header + Page * 2;
    private const int RecordHeader = 68; // schema(4) + x(8) + y(4) + z(8) + codec(4) + raw(4) + packed(4) + sha256(32)
    private const int MaximumPacked = MaximumPayload + MaximumPayload / 128 + 4096;

    private readonly string _directory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SaveCompression _codec = new();
    private readonly ConcurrentDictionary<SectionCoord, byte> _writtenRegions = new();
    private byte[] _encoded = new byte[SaveCompression.PackedLimit];

    internal SectionRegionStore(string regionsDirectory)
    {
        _directory = Path.Combine(Path.GetFullPath(regionsDirectory), "sections");
    }

    private void ReserveEncoded(int count)
    {
        if (_encoded.Length < count) Array.Resize(ref _encoded, count);
    }

    private string PathFor(SectionCoord region) =>
        Path.Combine(_directory, FormattableString.Invariant($"s.{region.X}.{region.Y}.{region.Z}.mdr"));

    internal async Task<byte[]> ReadAsync(SectionCoord coord, CancellationToken token = default)
    {
        var region = coord.Region3D;
        if (!_writtenRegions.ContainsKey(region) && !File.Exists(PathFor(region)))
            return null;
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try { return await Task.Run(() => Read(coord), token).ConfigureAwait(false); }
        finally { _gate.Release(); }
    }

    private byte[] Read(SectionCoord coord)
    {
        string path = PathFor(coord.Region3D);
        if (!File.Exists(path)) return null;
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        ValidateHeader(file, coord.Region3D);
        var index = ReadIndex(file);
        int slot = coord.RegionSlot3D;
        long offset = BinaryPrimitives.ReadInt64LittleEndian(index.Bytes.AsSpan(8 + slot * 12));
        int length = BinaryPrimitives.ReadInt32LittleEndian(index.Bytes.AsSpan(16 + slot * 12));
        if (offset == 0 && length == 0) return null;
        return ReadFromOpenStream(file, coord, offset, length);
    }

    private byte[] ReadFromOpenStream(FileStream file, SectionCoord coord, long offset, int length)
    {
        if (offset < DataStart || length < RecordHeader || length > MaximumPacked + RecordHeader || offset > file.Length - length)
            throw new InvalidDataException("Invalid 3D region record bounds.");
        file.Position = offset;
        Span<byte> header = stackalloc byte[RecordHeader];
        file.ReadExactly(header);
        if (BinaryPrimitives.ReadInt32LittleEndian(header) != 1
            || BinaryPrimitives.ReadInt64LittleEndian(header[4..]) != coord.X
            || BinaryPrimitives.ReadInt32LittleEndian(header[12..]) != coord.Y
            || BinaryPrimitives.ReadInt64LittleEndian(header[16..]) != coord.Z
            || BinaryPrimitives.ReadInt32LittleEndian(header[24..]) != (int)SaveCodec.Zstandard)
            throw new InvalidDataException("3D region record identity/schema mismatch.");
        int raw = BinaryPrimitives.ReadInt32LittleEndian(header[28..]);
        int packed = BinaryPrimitives.ReadInt32LittleEndian(header[32..]);
        if (raw < 1 || raw > MaximumPayload || packed < 1 || packed != length - RecordHeader)
            throw new InvalidDataException("Invalid compressed section length.");
        byte[] decoded = new byte[raw];
        ReserveEncoded(packed);
        file.ReadExactly(_encoded.AsSpan(0, packed));
        _codec.Decompress(SaveCodec.Zstandard, _encoded.AsSpan(0, packed), decoded);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(decoded), header.Slice(36, 32)))
            throw new InvalidDataException("Cubic section checksum mismatch.");
        return decoded;
    }

    internal async Task WriteBatchAsync((SectionCoord Coord, byte[] Payload)[] records)
    {
        if (records.Length == 0) return;
        foreach (var r in records)
            if (r.Payload.Length < 1 || r.Payload.Length > MaximumPayload)
                throw new ArgumentException("Cubic section payload exceeds its budget.");
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await Task.Run(() =>
            {
                foreach (var group in records.GroupBy(r => r.Coord.Region3D))
                {
                    WriteRecords(group.Key, group.ToArray());
                    _writtenRegions[group.Key] = 1;
                }
            }).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
    }

    private void WriteRecords(SectionCoord region, (SectionCoord Coord, byte[] Payload)[] records)
    {
        Directory.CreateDirectory(_directory);
        string path = PathFor(region);
        bool exists = File.Exists(path);
        using var file = new FileStream(path, exists ? FileMode.Open : FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
        byte[] index;
        int replacePage;
        long generation;
        if (!exists)
        {
            Span<byte> header = stackalloc byte[Header];
            BinaryPrimitives.WriteUInt32LittleEndian(header, Magic);
            BinaryPrimitives.WriteInt32LittleEndian(header[4..], 1);
            BinaryPrimitives.WriteInt64LittleEndian(header[8..], region.X);
            BinaryPrimitives.WriteInt32LittleEndian(header[16..], region.Y);
            BinaryPrimitives.WriteInt64LittleEndian(header[20..], region.Z);
            file.Write(header);
            index = new byte[Page];
            Seal(index);
            file.Write(index);
            file.Write(index);
            file.SetLength(DataStart);
            replacePage = 0;
            generation = 0;
        }
        else
        {
            ValidateHeader(file, region);
            var current = ReadIndex(file);
            index = current.Bytes;
            replacePage = 1 - current.ActivePage;
            generation = BinaryPrimitives.ReadInt64LittleEndian(index);
        }

        file.Position = file.Length;
        Span<byte> recHeader = stackalloc byte[RecordHeader];
        foreach (var (coord, payload) in records)
        {
            long offset = file.Position;
            ReserveEncoded(payload.Length + payload.Length / 128 + 4096);
            int packedLen = _codec.Compress(SaveCodec.Zstandard, payload, _encoded);
            BinaryPrimitives.WriteInt32LittleEndian(recHeader, 1);
            BinaryPrimitives.WriteInt64LittleEndian(recHeader[4..], coord.X);
            BinaryPrimitives.WriteInt32LittleEndian(recHeader[12..], coord.Y);
            BinaryPrimitives.WriteInt64LittleEndian(recHeader[16..], coord.Z);
            BinaryPrimitives.WriteInt32LittleEndian(recHeader[24..], (int)SaveCodec.Zstandard);
            BinaryPrimitives.WriteInt32LittleEndian(recHeader[28..], payload.Length);
            BinaryPrimitives.WriteInt32LittleEndian(recHeader[32..], packedLen);
            SHA256.HashData(payload, recHeader.Slice(36, 32));
            file.Write(recHeader);
            file.Write(_encoded.AsSpan(0, packedLen));

            int entry = 8 + coord.RegionSlot3D * 12;
            BinaryPrimitives.WriteInt64LittleEndian(index.AsSpan(entry), offset);
            BinaryPrimitives.WriteInt32LittleEndian(index.AsSpan(entry + 8), RecordHeader + packedLen);
        }

        BinaryPrimitives.WriteInt64LittleEndian(index, checked(generation + 1));
        Seal(index);
        file.Position = Header + replacePage * Page;
        file.Write(index);
        file.Flush(true);
    }

    private static void ValidateHeader(FileStream file, SectionCoord region)
    {
        if (file.Length < DataStart) throw new InvalidDataException("Truncated 3D region file.");
        file.Position = 0;
        Span<byte> header = stackalloc byte[Header];
        file.ReadExactly(header);
        if (BinaryPrimitives.ReadUInt32LittleEndian(header) != Magic
            || BinaryPrimitives.ReadInt32LittleEndian(header[4..]) != 1
            || BinaryPrimitives.ReadInt64LittleEndian(header[8..]) != region.X
            || BinaryPrimitives.ReadInt32LittleEndian(header[16..]) != region.Y
            || BinaryPrimitives.ReadInt64LittleEndian(header[20..]) != region.Z)
            throw new InvalidDataException("Invalid 3D region header/identity.");
    }

    private static (byte[] Bytes, int ActivePage) ReadIndex(FileStream file)
    {
        byte[] a = new byte[Page], b = new byte[Page];
        file.Position = Header;
        file.ReadExactly(a);
        file.ReadExactly(b);
        bool va = Verify(a), vb = Verify(b);
        if (!va && !vb) throw new InvalidDataException("Both 3D region index pages are corrupt.");
        if (va && !vb) return (a, 0);
        if (!va && vb) return (b, 1);
        long ga = BinaryPrimitives.ReadInt64LittleEndian(a);
        long gb = BinaryPrimitives.ReadInt64LittleEndian(b);
        return ga >= gb ? (a, 0) : (b, 1);
    }

    private static void Seal(byte[] page) =>
        SHA256.HashData(page.AsSpan(0, Page - 32), page.AsSpan(Page - 32, 32));

    private static bool Verify(byte[] page) =>
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(page.AsSpan(0, Page - 32)), page.AsSpan(Page - 32, 32));

    public void Dispose()
    {
        _codec.Dispose();
        _gate.Dispose();
    }
}
