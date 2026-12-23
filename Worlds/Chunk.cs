using System;
using Microsoft.Xna.Framework;

namespace MDSM.Worlds;

public sealed partial class Chunk
{
    internal int Slot {get;set;}
    public const int Size = 16;
    public const int BlockCount = Size * World.Height * Size;

    internal MDSM.ContentModel.PaletteChunk Storage {get; private set;}
    private readonly byte[] _solidTops; // Y+1; 128 fits in one byte, zero denotes air.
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
        _solidTops = new byte[Size * Size];
        Bounds = new BoundingBox(new Vector3(OriginX, 0, OriginZ),
            new Vector3(OriginX + Size, World.Height, OriginZ + Size));
    }
    internal Chunk(long x, long z, MDSM.ContentModel.PaletteChunk storage, bool allocateSurface = true)
    {
        X = x;
        Z = z;
        Storage = storage ?? new();
        _solidTops = allocateSurface ? new byte[Size * Size] : Array.Empty<byte>();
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
        Buffer.BlockCopy(source._solidTops, 0, _solidTops, 0, _solidTops.Length);
    }

    // Callers validate coordinates. X is contiguous, then Z, then Y.
    internal BlockType GetBlock(int x, int y, int z) => GetLinear((y * Size + z) * Size + x);
    internal int SurfaceY(int x, int z) => _solidTops.Length == 0 ? -1 : _solidTops[z * Size + x] - 1;
    internal void SetBlock(int x, int y, int z, BlockType block)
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
        Storage[index] = MDSM.ContentModel.BlockStates.Default(block);
        BlockRevision++;
        if (Water.IsWater(block)) WaterCount++;
        if (Lava.IsLava(block)) LavaCount++;
        if(block==BlockType.Fire)FireCount++;
        if(Special(block))StructureCount++;
        if(MDSM.Worlds.Blocks.Crop(block))CropCount++;
        int column = z * Size + x;
        if (MDSM.Worlds.Blocks.IsSolid(block)) _solidTops[column] = (byte)Math.Max(_solidTops[column], y + 1);
        else if (_solidTops[column] == y + 1)
        {
            int top = y - 1;
            while (top >= 0 && !MDSM.Worlds.Blocks.IsSolid(GetBlock(x, top, z))) top--;
            _solidTops[column] = (byte)(top + 1);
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
    internal readonly record struct CacheSummary(int WaterCount, int LavaCount, int FireCount, int StructureCount, int CropCount, int DoubleGrassCount, byte[] SolidTops);
    internal static CacheSummary ComputeCaches(MDSM.ContentModel.PaletteChunk storage)
    {
        int water = 0, lava = 0, fire = 0, structure = 0, crop = 0, doubleGrass = 0;
        var solidTops = new byte[Size * Size];
        Span<byte> stackFlags = stackalloc byte[256];
        for (int sectionIndex = 0; sectionIndex < 8; sectionIndex++)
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
                    if ((f & 64) != 0) Array.Fill(solidTops, (byte)((sectionIndex + 1) * 16));
                }
                continue;
            }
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
                if ((f & 64) != 0) solidTops[i & 255] = (byte)(sectionIndex * 16 + (i >> 8) + 1);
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
        Buffer.BlockCopy(summary.SolidTops, 0, _solidTops, 0, _solidTops.Length);
        MarkWaterDirty();
        MarkDirty();
    }
    internal void RebuildCaches()
    {
        BlockRevision++;WaterCount=0;LavaCount=0;FireCount=0;StructureCount=0;CropCount=0;DoubleGrassCount=0;
        Array.Clear(_solidTops);
        Span<byte> stackFlags = stackalloc byte[256];
        for(int sectionIndex=0;sectionIndex<8;sectionIndex++)
        {
            var section=Storage.Section(sectionIndex);
            int pCount=section.PaletteCount;
            Span<byte> flags=pCount<=256?stackFlags[..pCount]:new byte[pCount];
            for(int n=0;n<pCount;n++)
            {
                var block=MDSM.ContentModel.BlockStates.Get(section.StatePalette[n]).Type;
                flags[n]=(byte)((Water.IsWater(block)?1:0)|(Lava.IsLava(block)?2:0)|(block==BlockType.Fire?4:0)|(Special(block)?8:0)|(MDSM.Worlds.Blocks.Crop(block)?16:0)|(MDSM.Worlds.Blocks.DoubleGrass(block)?32:0)|(MDSM.Worlds.Blocks.IsSolid(block)?64:0));
            }
            if(section.BitsPerCell==0)
            {
                byte f=flags[0];if(f!=0){Count(f,4096);if((f&64)!=0)Array.Fill(_solidTops,(byte)((sectionIndex+1)*16));}continue;
            }
            for(int i=0;i<4096;i++)
            {
                byte f=flags[section.LocalIndex(i)];if(f==0)continue;Count(f,1);if((f&64)!=0)_solidTops[i&255]=(byte)(sectionIndex*16+(i>>8)+1);
            }
        }
        void Count(byte flags,int amount)
        {
            if((flags&1)!=0)WaterCount+=amount;if((flags&2)!=0)LavaCount+=amount;if((flags&4)!=0)FireCount+=amount;
            if((flags&8)!=0)StructureCount+=amount;if((flags&16)!=0)CropCount+=amount;if((flags&32)!=0)DoubleGrassCount+=amount;
        }
        MarkWaterDirty();MarkDirty();
    }
}
