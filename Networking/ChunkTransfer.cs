using System;
using System.Collections.Generic;
using System.IO;
using MDSM.ContentModel;
using MDSM.Persistence;
using MDSM.Worlds.Streaming;

namespace MDSM.Networking;

// Pure palette-chunk wire encoding (8 RegisteredPaletteCodec sections + Zstd level 3),
// sliced into <= 982-byte payloads for LiteNetLib Channel 2 (MTU 1200).
internal static class ChunkWireCodec
{
    public const int SliceSize = 960;
    [ThreadStatic] private static SaveCompression _threadCodec;
    [ThreadStatic] private static MemoryStream _threadRawStream;
    [ThreadStatic] private static byte[] _threadCompressBuffer;

    private static SaveCompression Codec => _threadCodec ??= new SaveCompression();

    public static (byte[] Compressed, int UncompressedBytes) Compress(PaletteChunk storage)
    {
        var rawStream = _threadRawStream ??= new MemoryStream(4096);
        rawStream.SetLength(0);
        rawStream.Position = 0;
        for (int i = 0; i < 8; i++)
            RegisteredPaletteCodec.Write(rawStream, storage.Section(i), id => BlockStates.Get(id).State);
        int rawLength = (int)rawStream.Length;
        if (rawLength == 0 || rawLength > MultiplayerCodec.MaximumUncompressedChunkBytes)
            throw new InvalidDataException("Chunk wire payload exceeds size bound.");
        var raw = rawStream.GetBuffer().AsSpan(0, rawLength);
        int needed = rawLength + rawLength / 128 + 4096;
        if (_threadCompressBuffer == null || _threadCompressBuffer.Length < needed)
            _threadCompressBuffer = new byte[needed];
        int written = Codec.Compress(SaveCodec.Zstandard, raw, _threadCompressBuffer);
        if (written <= 0 || written > MultiplayerCodec.MaximumCompressedChunkBytes)
            throw new InvalidDataException("Compressed chunk payload exceeds wire limit.");
        return (_threadCompressBuffer.AsSpan(0, written).ToArray(), rawLength);
    }

    public static PaletteChunk Decompress(ReadOnlySpan<byte> compressed, int uncompressedBytes)
    {
        if (compressed.IsEmpty || compressed.Length > MultiplayerCodec.MaximumCompressedChunkBytes
            || uncompressedBytes <= 0 || uncompressedBytes > MultiplayerCodec.MaximumUncompressedChunkBytes)
            throw new InvalidDataException("Invalid compressed chunk dimensions.");
        byte[] raw = new byte[uncompressedBytes];
        Codec.Decompress(SaveCodec.Zstandard, compressed, raw);
        using var stream = new MemoryStream(raw, false);
        var sections = new PaletteSection[8];
        for (int i = 0; i < 8; i++)
            sections[i] = RegisteredPaletteCodec.Read(stream, BlockStates.Intern);
        if (stream.Position != stream.Length)
            throw new InvalidDataException("Unexpected trailing bytes in chunk wire payload.");
        return PaletteChunk.FromSections(sections);
    }

    public static List<byte[]> Slice(uint transferId, ChunkAddress address, byte[] compressed, int uncompressedBytes)
    {
        int count = (compressed.Length + SliceSize - 1) / SliceSize;
        if (count <= 0 || count > MultiplayerCodec.MaximumChunkSlices)
            throw new InvalidDataException("Chunk requires too many slices.");
        var packets = new List<byte[]>(count);
        for (int i = 0; i < count; i++)
        {
            int start = i * SliceSize;
            int length = Math.Min(SliceSize, compressed.Length - start);
            byte[] slice = compressed.AsSpan(start, length).ToArray();
            packets.Add(MultiplayerCodec.EncodeChunkSlice(new ChunkSlicePacket(
                transferId, address, compressed.Length, uncompressedBytes, (ushort)i, (ushort)count, slice)));
        }
        return packets;
    }
}

internal sealed class ChunkReassembler
{
    public const int MaximumInFlight = 64;

    private sealed class Assembly
    {
        public uint TransferId;
        public ChunkAddress Address;
        public int CompressedBytes;
        public int UncompressedBytes;
        public ushort SliceCount;
        public byte[][] Slices;
        public int ReceivedCount;
        public int ReceivedBytes;
        public ulong LastTouched;
    }

    private readonly Dictionary<ChunkAddress, Assembly> _inFlight = new();
    private ulong _touchCounter;

    public int InFlightCount => _inFlight.Count;

    public void Clear() => _inFlight.Clear();
    public void Cancel(ChunkAddress address) => _inFlight.Remove(address);

    public bool Accept(ChunkSlicePacket slice, out ChunkAddress completedAddress, out PaletteChunk storage)
    {
        completedAddress = default;
        storage = null;

        if (!_inFlight.TryGetValue(slice.Address, out var entry) || entry.TransferId != slice.TransferId)
        {
            if (entry != null && slice.TransferId < entry.TransferId) return false;
            if (entry == null && _inFlight.Count >= MaximumInFlight)
            {
                ChunkAddress oldest = default;
                ulong oldestTouch = ulong.MaxValue;
                foreach (var pair in _inFlight)
                    if (pair.Value.LastTouched < oldestTouch) { oldestTouch = pair.Value.LastTouched; oldest = pair.Key; }
                if (oldestTouch < ulong.MaxValue) _inFlight.Remove(oldest);
            }
            entry = new Assembly
            {
                TransferId = slice.TransferId,
                Address = slice.Address,
                CompressedBytes = slice.CompressedBytes,
                UncompressedBytes = slice.UncompressedBytes,
                SliceCount = slice.SliceCount,
                Slices = new byte[slice.SliceCount][],
                LastTouched = ++_touchCounter
            };
            _inFlight[slice.Address] = entry;
        }
        else
        {
            entry.LastTouched = ++_touchCounter;
        }

        if (entry.CompressedBytes != slice.CompressedBytes || entry.UncompressedBytes != slice.UncompressedBytes || entry.SliceCount != slice.SliceCount)
        {
            _inFlight.Remove(slice.Address);
            return false;
        }

        if (entry.Slices[slice.SliceIndex] != null) return false; // Duplicate slice
        entry.Slices[slice.SliceIndex] = slice.Data;
        entry.ReceivedCount++;
        entry.ReceivedBytes += slice.Data.Length;
        if (entry.ReceivedBytes > entry.CompressedBytes)
        {
            _inFlight.Remove(slice.Address);
            return false;
        }

        if (entry.ReceivedCount < entry.SliceCount) return false;
        _inFlight.Remove(slice.Address);
        if (entry.ReceivedBytes != entry.CompressedBytes) return false;

        byte[] combined = new byte[entry.CompressedBytes];
        int offset = 0;
        for (int i = 0; i < entry.SliceCount; i++)
        {
            byte[] part = entry.Slices[i];
            if (part == null) return false;
            part.CopyTo(combined.AsSpan(offset));
            offset += part.Length;
        }
        try
        {
            storage = ChunkWireCodec.Decompress(combined, entry.UncompressedBytes);
            completedAddress = slice.Address;
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }
}
