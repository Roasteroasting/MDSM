using System;
using System.IO;
using MDSM.ContentModel;
using MDSM.Persistence;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds;

/// <summary>Self-contained serialized snapshot of a single 16x16x16 cubic section.</summary>
internal sealed record CubicSectionSnapshot(
    SectionCoord Coord,
    int GeneratorVersion,
    PaletteSection Storage,
    byte[] Metadata = null,
    ChunkGameplay DecodedMetadata = null)
{
    private const uint Magic = 0x4353444D; // "CSDM"
    private const int Schema = 1;

    internal byte[] Encode()
    {
        using var stream = new MemoryStream(1024);
        using var writer = new BinaryWriter(stream);
        writer.Write(Magic);
        writer.Write(Schema);
        writer.Write(Coord.X);
        writer.Write(Coord.Y);
        writer.Write(Coord.Z);
        writer.Write(GeneratorVersion);
        RegisteredPaletteCodec.Write(stream, Storage, h => BlockStates.Get(h).State);
        byte[] meta = Metadata ?? Array.Empty<byte>();
        writer.Write(meta.Length);
        if (meta.Length > 0) writer.Write(meta);
        writer.Flush();
        return stream.ToArray();
    }

    internal static CubicSectionSnapshot Decode(SectionCoord expected, byte[] bytes)
    {
        if (bytes == null || bytes.Length < 32)
            throw new InvalidDataException("Invalid cubic section payload length.");
        using var stream = new MemoryStream(bytes, writable: false);
        using var reader = new BinaryReader(stream);
        if (reader.ReadUInt32() != Magic || reader.ReadInt32() != Schema)
            throw new InvalidDataException("Unsupported cubic section header.");
        long x = reader.ReadInt64();
        int y = reader.ReadInt32();
        long z = reader.ReadInt64();
        var coord = new SectionCoord(x, y, z);
        if (coord != expected)
            throw new InvalidDataException($"Cubic section identity mismatch: expected {expected}, got {coord}.");
        int genVersion = reader.ReadInt32();
        if (genVersion < 1) throw new InvalidDataException("Invalid cubic section generator version.");
        PaletteSection storage = RegisteredPaletteCodec.Read(stream, BlockStates.Intern);
        int metaLen = reader.ReadInt32();
        if (metaLen < 0 || metaLen > ChunkRegionStore.MaximumPayload || stream.Length - stream.Position != metaLen)
            throw new InvalidDataException("Invalid cubic section metadata length.");
        byte[] metadata = metaLen > 0 ? reader.ReadBytes(metaLen) : null;
        ChunkGameplay decoded = metadata != null ? ChunkGameplay.Decode(metadata) : ChunkGameplay.Empty;
        if (metadata != null) ChunkGameplay.ValidateSection(coord, decoded);
        return new(coord, genVersion, storage, metadata, decoded);
    }
}
