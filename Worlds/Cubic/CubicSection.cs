using System;
using Microsoft.Xna.Framework;
using MDSM.ContentModel;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds;

/// <summary>
/// A live resident 16x16x16 cubic chunk section for negative-Y / deep underground streaming.
/// Reuses <see cref="PaletteSection"/> with copy-on-write snapshot cloning.
/// </summary>
public sealed class CubicSection
{
    public const int Size = 16;
    public const int BlockCount = PaletteSection.CellCount;

    public SectionCoord Coord { get; }
    public long OriginX => Coord.BlockX;
    public int OriginY => Coord.BlockY;
    public long OriginZ => Coord.BlockZ;
    internal PaletteSection Storage { get; private set; }

    public int Revision { get; private set; }
    internal int BlockRevision { get; private set; }
    public int WaterRevision { get; private set; }
    public int WaterCount { get; private set; }
    public int LavaCount { get; private set; }
    public int FireCount { get; private set; }
    public int StructureCount { get; private set; }
    public int CropCount { get; private set; }
    public int NonOpaqueCount { get; private set; }
    public int EmitterCount { get; private set; }

    internal bool IsEmptyAir => Storage.BitsPerCell == 0 && Storage.TypeAt(0) == BlockType.Air;
    internal bool IsUniformOpaque => Storage.BitsPerCell == 0 && Blocks.IsOpaque(Storage.TypeAt(0));
    internal bool IsCompletelyOpaque => NonOpaqueCount == 0;
    internal bool HasEmitters => EmitterCount > 0;

    internal static bool IsLightEmitter(BlockType block) =>
        block is BlockType.Torch or BlockType.Fire or BlockType.CoalGenerator
        || block == WildlifeContent.MarshLantern
        || Lava.IsLava(block)
        || Smelting.Machine(block)
        || block == IndustrialContent.ArcLamp
        || HouseholdElectrical.IsFixture(block);

    private static bool Special(BlockType block) =>
        WoodContent.IsFenceGate(block) || WoodContent.IsDoor(block)
        || block is BlockType.Torch or BlockType.Bed or BlockType.BedHead
        || World.OrientedBuilding(block);

    internal CubicSection(SectionCoord coord, PaletteSection storage = null)
    {
        Coord = coord;
        Storage = storage ?? new PaletteSection(BlockStates.Default(BlockType.Air));
    }

    internal BlockType GetBlock(int lx, int ly, int lz) =>
        Storage.TypeAt(SectionCoord.LocalIndex(lx, ly, lz));

    internal int GetStateHandle(int lx, int ly, int lz) =>
        Storage[SectionCoord.LocalIndex(lx, ly, lz)];

    internal bool SetStateHandle(int lx, int ly, int lz, int stateHandle)
    {
        int index = SectionCoord.LocalIndex(lx, ly, lz);
        if (Storage[index] == stateHandle) return false;
        BlockType previous = Storage.TypeAt(index);
        BlockType next = BlockStates.Get(stateHandle).Type;
        if (Water.IsWater(previous)) WaterCount--;
        if (Lava.IsLava(previous)) LavaCount--;
        if (previous == BlockType.Fire) FireCount--;
        if (Special(previous)) StructureCount--;
        if (Blocks.Crop(previous)) CropCount--;
        if (!Blocks.IsOpaque(previous)) NonOpaqueCount--;
        if (IsLightEmitter(previous)) EmitterCount--;
        Storage[index] = stateHandle;
        BlockRevision++;
        if (Water.IsWater(next)) WaterCount++;
        if (Lava.IsLava(next)) LavaCount++;
        if (next == BlockType.Fire) FireCount++;
        if (Special(next)) StructureCount++;
        if (Blocks.Crop(next)) CropCount++;
        if (!Blocks.IsOpaque(next)) NonOpaqueCount++;
        if (IsLightEmitter(next)) EmitterCount++;
        MarkDirty();
        return true;
    }

    internal BoundingBox RelativeBounds(long originX, long originZ)
    {
        Vector3 min = new(OriginX - originX, OriginY, OriginZ - originZ);
        return new BoundingBox(min, min + new Vector3(Size, Size, Size));
    }

    internal void MarkDirty() => Revision++;
    internal void MarkWaterDirty() => WaterRevision++;

    internal readonly record struct CacheSummary(int WaterCount, int LavaCount, int FireCount, int StructureCount, int CropCount, int NonOpaqueCount, int EmitterCount);

    internal static CacheSummary ComputeCaches(PaletteSection storage)
    {
        int water = 0, lava = 0, fire = 0, structure = 0, crop = 0, nonOpaque = 0, emitter = 0;
        int pCount = storage.PaletteCount;
        Span<byte> stackFlags = stackalloc byte[256];
        Span<byte> flags = pCount <= 256 ? stackFlags[..pCount] : new byte[pCount];
        for (int n = 0; n < pCount; n++)
        {
            var block = BlockStates.Get(storage.StatePalette[n]).Type;
            flags[n] = (byte)(
                (Water.IsWater(block) ? 1 : 0)
                | (Lava.IsLava(block) ? 2 : 0)
                | (block == BlockType.Fire ? 4 : 0)
                | (Special(block) ? 8 : 0)
                | (Blocks.Crop(block) ? 16 : 0)
                | (!Blocks.IsOpaque(block) ? 32 : 0)
                | (IsLightEmitter(block) ? 64 : 0));
        }
        if (storage.BitsPerCell == 0)
        {
            byte f = flags[0];
            if ((f & 1) != 0) water = BlockCount;
            if ((f & 2) != 0) lava = BlockCount;
            if ((f & 4) != 0) fire = BlockCount;
            if ((f & 8) != 0) structure = BlockCount;
            if ((f & 16) != 0) crop = BlockCount;
            if ((f & 32) != 0) nonOpaque = BlockCount;
            if ((f & 64) != 0) emitter = BlockCount;
            return new(water, lava, fire, structure, crop, nonOpaque, emitter);
        }
        for (int i = 0; i < BlockCount; i++)
        {
            byte f = flags[storage.LocalIndex(i)];
            if (f == 0) continue;
            if ((f & 1) != 0) water++;
            if ((f & 2) != 0) lava++;
            if ((f & 4) != 0) fire++;
            if ((f & 8) != 0) structure++;
            if ((f & 16) != 0) crop++;
            if ((f & 32) != 0) nonOpaque++;
            if ((f & 64) != 0) emitter++;
        }
        return new(water, lava, fire, structure, crop, nonOpaque, emitter);
    }

    internal void ShareStorage(PaletteSection storage) => Storage = storage;

    internal void CopyCachesFrom(CubicSection source)
    {
        WaterCount = source.WaterCount;
        LavaCount = source.LavaCount;
        FireCount = source.FireCount;
        StructureCount = source.StructureCount;
        CropCount = source.CropCount;
        NonOpaqueCount = source.NonOpaqueCount;
        EmitterCount = source.EmitterCount;
    }

    internal void ApplyCaches(in CacheSummary summary)
    {
        BlockRevision++;
        WaterCount = summary.WaterCount;
        LavaCount = summary.LavaCount;
        FireCount = summary.FireCount;
        StructureCount = summary.StructureCount;
        CropCount = summary.CropCount;
        NonOpaqueCount = summary.NonOpaqueCount;
        EmitterCount = summary.EmitterCount;
        MarkWaterDirty();
        MarkDirty();
    }

    internal void RebuildCaches()
    {
        var summary = ComputeCaches(Storage);
        ApplyCaches(in summary);
    }
}
