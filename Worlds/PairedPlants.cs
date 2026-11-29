namespace MDSM.Worlds;

public sealed partial class World
{
    // Validate only chunks containing paired grass; registered states need no byte expansion.
    internal void ValidatePairedPlants()
    {
        foreach (Chunk chunk in Chunks)
        {
            if (chunk.DoubleGrassCount == 0) continue;
            for(int index=0;index<Chunk.BlockCount;index++)
            {
                var block=chunk.GetLinear(index);if(!Blocks.DoubleGrass(block))continue;
                long x = chunk.OriginX + index % 16, z = chunk.OriginZ + index / 16 % 16;int y=index/256;
                bool lower = block == BlockType.DoubleTallGrassLower;
                if (lower ? GetBlock(x,y-1,z)!=BlockType.Grass || GetBlock(x,y+1,z)!=BlockType.DoubleTallGrassUpper
                    : GetBlock(x,y-1,z)!=BlockType.DoubleTallGrassLower)
                    throw new System.IO.InvalidDataException("Save contains an orphaned double-height grass plant.");
            }
        }
    }
    private bool _plantEdit;
    private void PairedPlantChanged(Point3 cell, BlockType previous, BlockType next)
    {
        if (_plantEdit) return;
        _plantEdit = true;
        try
        {
            if (Blocks.DoubleGrass(previous))
            {
                Point3 other = cell + new Point3(0, previous == BlockType.DoubleTallGrassLower ? 1 : -1, 0);
                BlockType expected = previous == BlockType.DoubleTallGrassLower ? BlockType.DoubleTallGrassUpper : BlockType.DoubleTallGrassLower;
                if (GetBlock(other.X,other.Y,other.Z) == expected) SetBlock(other.X,other.Y,other.Z,BlockType.Air);
            }
            if (next == BlockType.DoubleTallGrassLower) SetBlock(cell.X,cell.Y+1,cell.Z,BlockType.DoubleTallGrassUpper);
        }
        finally { _plantEdit = false; }
    }
}
