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
    internal BlockType GetLinear(int index)=>MDSM.ContentModel.BlockStates.Get(Storage[index]).Type;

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
        for(int i=0;i<BlockCount;i++)
        {
            var block=GetLinear(i);
            if(Water.IsWater(block))WaterCount++;
            if(Lava.IsLava(block))LavaCount++;
            if(block==BlockType.Fire)FireCount++;
            if(Special(block))StructureCount++;
            if(MDSM.Worlds.Blocks.Crop(block))CropCount++;
            if(MDSM.Worlds.Blocks.DoubleGrass(block))DoubleGrassCount++;
            if(MDSM.Worlds.Blocks.IsSolid(block))_solidTops[i%256]=(byte)(i/256+1);
        }
        MarkWaterDirty();MarkDirty();
    }
}
