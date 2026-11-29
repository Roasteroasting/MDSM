using System;
using Microsoft.Xna.Framework;

namespace MDSM.Worlds;

public sealed partial class Chunk
{
    internal int Slot {get;set;}
    public const int Size = 16;
    public const int BlockCount = Size * World.Height * Size;

    internal MDSM.ContentModel.PaletteChunk Storage {get; private set;}
    private readonly byte[] _solidTops = new byte[Size * Size]; // Y+1; 128 fits in one byte, zero denotes air.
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
    private static bool Special(BlockType block)=>block is BlockType.FenceGate or BlockType.Door or BlockType.DoorUpper or BlockType.Torch or BlockType.Bed or BlockType.BedHead || World.OrientedBuilding(block);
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
        Bounds = new BoundingBox(new Vector3(OriginX, 0, OriginZ),
            new Vector3(OriginX + Size, World.Height, OriginZ + Size));
    }

    // Callers validate coordinates. X is contiguous, then Z, then Y.
    internal BlockType GetBlock(int x, int y, int z) => GetLinear((y * Size + z) * Size + x);
    internal int SurfaceY(int x, int z) => _solidTops[z * Size + x] - 1;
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
    internal void RebuildCaches()
    {
        BlockRevision++;WaterCount=0;LavaCount=0;FireCount=0;StructureCount=0;CropCount=0;DoubleGrassCount=0;
        Array.Clear(_solidTops);
        for(int sectionIndex=0;sectionIndex<8;sectionIndex++)
        {
            var section=Storage.Section(sectionIndex);var flags=new byte[section.PaletteCount];
            for(int n=0;n<flags.Length;n++)
            {
                var block=MDSM.ContentModel.BlockStates.Get(section.StatePalette[n]).Type;
                flags[n]=(byte)((Water.IsWater(block)?1:0)|(Lava.IsLava(block)?2:0)|(block==BlockType.Fire?4:0)|(Special(block)?8:0)|(MDSM.Worlds.Blocks.Crop(block)?16:0)|(MDSM.Worlds.Blocks.DoubleGrass(block)?32:0)|(MDSM.Worlds.Blocks.IsSolid(block)?64:0));
            }
            if(section.BitsPerCell==0)
            {
                byte f=flags[0];Count(f,4096);if((f&64)!=0)Array.Fill(_solidTops,(byte)((sectionIndex+1)*16));continue;
            }
            for(int i=0;i<4096;i++)
            {
                byte f=flags[section.LocalIndex(i)];Count(f,1);if((f&64)!=0)_solidTops[i%256]=(byte)(sectionIndex*16+i/256+1);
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
