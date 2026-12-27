using System;
using Microsoft.Xna.Framework;

namespace MDSM.Worlds;

public sealed partial class Chunk
{
    internal int Slot {get;set;}
    public const int Size = 16;
    public const int BlockCount = Size * World.Height * Size;

    internal MDSM.ContentModel.PaletteChunk Storage {get; private set;}
    private readonly short[] _solidTops; // World Y of highest solid block; short.MinValue denotes air.
    public long X { get; }
    public long Z { get; }
    public long OriginX => checked(X * Size);
    public long OriginZ => checked(Z * Size);
    public int Revision { get; private set; }
    internal int BlockRevision { get; private set; }
    public int WaterRevision { get; private set; }
    public int WaterCount { get; private set; }
    public int LavaCount { get; private set; }
    public int FireCount {get;private set;}
    public int StructureCount { get; private set; }
    public int CropCount { get; private set; }
    public int DoubleGrassCount { get; private set; }
    private static bool Special(BlockType block)=>WoodContent.IsFenceGate(block)||WoodContent.IsDoor(block)||block is BlockType.Torch or BlockType.Bed or BlockType.BedHead || World.OrientedBuilding(block);
    public BoundingBox Bounds { get; }
    // Legacy serialization/testing adapter; simulation uses GetLinear without allocation.
    internal System.ReadOnlySpan<byte> Blocks => LegacyBlockView();
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal BlockType GetLinear(int index)=>Storage.TypeAt(index);

    internal Chunk(long x, long z,byte[] ownedBlocks=null)
    {
        X = x;
        Z = z;
        if(ownedBlocks!=null && ownedBlocks.Length!=BlockCount)throw new ArgumentException("Incorrect owned block length.");
        Storage=ownedBlocks==null?new():MDSM.ContentModel.PaletteChunk.FromLegacy(ownedBlocks);
        _solidTops = new short[Size * Size];
        Array.Fill(_solidTops, short.MinValue);
        Bounds = new BoundingBox(new Vector3(OriginX, 0, OriginZ),
            new Vector3(OriginX + Size, World.Height, OriginZ + Size));
    }
    internal Chunk(long x, long z, MDSM.ContentModel.PaletteChunk storage, bool allocateSurface = true)
    {
        X = x;
        Z = z;
        Storage = storage ?? new();
        _solidTops = allocateSurface ? new short[Size * Size] : Array.Empty<short>();
        if (allocateSurface) Array.Fill(_solidTops, short.MinValue);
        Bounds = new BoundingBox(new Vector3(OriginX, 0, OriginZ),
            new Vector3(OriginX + Size, World.Height, OriginZ + Size));
    }
    internal void CopyCachesFrom(Chunk source)
    {
        WaterCount = source.WaterCount;
        LavaCount = source.LavaCount;
        FireCount = source.FireCount;
        StructureCount = source.StructureCount;
        CropCount = source.CropCount;
        DoubleGrassCount = source.DoubleGrassCount;
        Buffer.BlockCopy(source._solidTops, 0, _solidTops, 0, _solidTops.Length * sizeof(short));
    }

    // Callers validate coordinates. X is contiguous, then Z, then Y.
    internal BlockType GetBlock(int x, int y, int z) => GetLinear((y * Size + z) * Size + x);
    internal int SurfaceY(int x, int z)
    {
        if (_solidTops.Length == 0) return -1;
        short top = _solidTops[z * Size + x];
        return top == short.MinValue ? -1 : top;
    }
    internal void SetBlock(int x, int y, int z, BlockType block)
        => SetStateHandle(x, y, z, MDSM.ContentModel.BlockStates.Default(block), block);

    internal bool SetStateHandle(int x, int y, int z, int stateHandle)
    {
        var block = MDSM.ContentModel.BlockStates.Get(stateHandle).Type;
        int index = (y * Size + z) * Size + x;
        if (Storage[index] == stateHandle) return false;
        SetStateHandle(x, y, z, stateHandle, block);
        return true;
    }

    private void SetStateHandle(int x, int y, int z, int stateHandle, BlockType block)
    {
        int index = (y * Size + z) * Size + x;
        BlockType previous=GetLinear(index);
        if (MDSM.Worlds.Blocks.DoubleGrass(previous)) DoubleGrassCount--;
        if (MDSM.Worlds.Blocks.DoubleGrass(block)) DoubleGrassCount++;
        if (Water.IsWater(previous)) WaterCount--;
        if (Lava.IsLava(previous)) LavaCount--;
        if(previous==BlockType.Fire)FireCount--;
        if(Special(previous))StructureCount--;
        if(MDSM.Worlds.Blocks.Crop(previous))CropCount--;
        Storage[index] = stateHandle;
        BlockRevision++;
        if (Water.IsWater(block)) WaterCount++;
        if (Lava.IsLava(block)) LavaCount++;
        if(block==BlockType.Fire)FireCount++;
        if(Special(block))StructureCount++;
        if(MDSM.Worlds.Blocks.Crop(block))CropCount++;
        if (_solidTops.Length == 0) return;
        int column = z * Size + x;
        if (MDSM.Worlds.Blocks.IsSolid(block))
        {
            if (y > _solidTops[column]) _solidTops[column] = (short)y;
        }
        else if (_solidTops[column] == y)
        {
            int top = y - 1;
            while (top >= 0 && !MDSM.Worlds.Blocks.IsSolid(GetBlock(x, top, z))) top--;
            _solidTops[column] = top < 0 ? short.MinValue : (short)top;
        }
    }
    internal void SyncCellMetadata(int x, int y, int z, BlockType previous, BlockType block)
    {
        if (MDSM.Worlds.Blocks.DoubleGrass(previous)) DoubleGrassCount--;
        if (MDSM.Worlds.Blocks.DoubleGrass(block)) DoubleGrassCount++;
        if (Water.IsWater(previous)) WaterCount--;
        if (Lava.IsLava(previous)) LavaCount--;
        if (previous == BlockType.Fire) FireCount--;
        if (Special(previous)) StructureCount--;
        if (MDSM.Worlds.Blocks.Crop(previous)) CropCount--;
        BlockRevision++;
        if (Water.IsWater(block)) WaterCount++;
        if (Lava.IsLava(block)) LavaCount++;
        if (block == BlockType.Fire) FireCount++;
        if (Special(block)) StructureCount++;
        if (MDSM.Worlds.Blocks.Crop(block)) CropCount++;
        if (_solidTops.Length == 0) return;
        int column = z * Size + x;
        if (MDSM.Worlds.Blocks.IsSolid(block))
        {
            if (y > _solidTops[column]) _solidTops[column] = (short)y;
        }
        else if (_solidTops[column] == y)
        {
            int top = y - 1;
            while (top >= 0 && !MDSM.Worlds.Blocks.IsSolid(GetBlock(x, top, z))) top--;
            _solidTops[column] = top < 0 ? short.MinValue : (short)top;
        }
    }
    internal void ShareStorage(MDSM.ContentModel.PaletteChunk storage)=>Storage=storage;
    internal void MarkWaterDirty() => WaterRevision++;
    internal void MarkDirty() => Revision++;

    internal void RestoreBlocks(System.ReadOnlySpan<byte> blocks, int storedHeight = World.Height)
    {
        if (storedHeight is not (64 or World.Height) || blocks.Length != Size * storedHeight * Size)
            throw new System.ArgumentException("Incorrect chunk data length.", nameof(blocks));
        Storage=MDSM.ContentModel.PaletteChunk.FromLegacy(blocks);
        RebuildCaches();
    }
    internal readonly record struct CacheSummary(int WaterCount, int LavaCount, int FireCount, int StructureCount, int CropCount, int DoubleGrassCount, short[] SolidTops);
    internal static CacheSummary ComputeCaches(MDSM.ContentModel.PaletteChunk storage)
    {
        var solidTops = new short[Size * Size];
        return ComputeCachesCore(storage, solidTops);
    }
    private static CacheSummary ComputeCachesCore(MDSM.ContentModel.PaletteChunk storage, short[] solidTops)
    {
        int water = 0, lava = 0, fire = 0, structure = 0, crop = 0, doubleGrass = 0;
        Array.Fill(solidTops, short.MinValue);
        Span<byte> stackFlags = stackalloc byte[256];
        int sectionCount = storage.SectionCount;
        for (int sectionIndex = 0; sectionIndex < sectionCount; sectionIndex++)
        {
            var section = storage.Section(sectionIndex);
            int pCount = section.PaletteCount;
            Span<byte> flags = pCount <= 256 ? stackFlags[..pCount] : new byte[pCount];
            for (int n = 0; n < pCount; n++)
            {
                var block = MDSM.ContentModel.BlockStates.Get(section.StatePalette[n]).Type;
                flags[n] = (byte)((Water.IsWater(block) ? 1 : 0) | (Lava.IsLava(block) ? 2 : 0) | (block == BlockType.Fire ? 4 : 0) | (Special(block) ? 8 : 0) | (MDSM.Worlds.Blocks.Crop(block) ? 16 : 0) | (MDSM.Worlds.Blocks.DoubleGrass(block) ? 32 : 0) | (MDSM.Worlds.Blocks.IsSolid(block) ? 64 : 0));
            }
            if (section.BitsPerCell == 0)
            {
                byte f = flags[0];
                if (f != 0)
                {
                    if ((f & 1) != 0) water += 4096;
                    if ((f & 2) != 0) lava += 4096;
                    if ((f & 4) != 0) fire += 4096;
                    if ((f & 8) != 0) structure += 4096;
                    if ((f & 16) != 0) crop += 4096;
                    if ((f & 32) != 0) doubleGrass += 4096;
                    if ((f & 64) != 0) Array.Fill(solidTops, (short)((sectionIndex + 1) * 16 - 1));
                }
                continue;
            }
            int baseY = sectionIndex * 16;
            for (int i = 0; i < 4096; i++)
            {
                byte f = flags[section.LocalIndex(i)];
                if (f == 0) continue;
                if ((f & 1) != 0) water++;
                if ((f & 2) != 0) lava++;
                if ((f & 4) != 0) fire++;
                if ((f & 8) != 0) structure++;
                if ((f & 16) != 0) crop++;
                if ((f & 32) != 0) doubleGrass++;
                if ((f & 64) != 0) solidTops[i & 255] = (short)(baseY + (i >> 8));
            }
        }
        return new(water, lava, fire, structure, crop, doubleGrass, solidTops);
    }
    internal void ApplyCaches(in CacheSummary summary)
    {
        BlockRevision++;
        WaterCount = summary.WaterCount;
        LavaCount = summary.LavaCount;
        FireCount = summary.FireCount;
        StructureCount = summary.StructureCount;
        CropCount = summary.CropCount;
        DoubleGrassCount = summary.DoubleGrassCount;
        if (_solidTops.Length > 0)
            Buffer.BlockCopy(summary.SolidTops, 0, _solidTops, 0, _solidTops.Length * sizeof(short));
        MarkWaterDirty();
        MarkDirty();
    }
    internal void RebuildCaches()
    {
        var summary = ComputeCachesCore(Storage, _solidTops);
        ApplyCaches(in summary);
    }
}
