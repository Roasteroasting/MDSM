using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;

namespace MDSM.Audio;

public static class BlockSounds
{
    public static SoundMaterial Material(BlockType block)=>MDSM.ContentModel.RuntimeContent.Traits(block).Sound ?? block switch
    {
        BlockType.Grass=>SoundMaterial.Grass,
        BlockType.Dirt or BlockType.FarmlandDry or BlockType.FarmlandWet=>SoundMaterial.Dirt,
        BlockType.Snow=>SoundMaterial.Snow,
        BlockType.Sand=>SoundMaterial.Sand,BlockType.Gravel=>SoundMaterial.Gravel,
        _ when GlassConstruction.Fragile(block)=>SoundMaterial.Glass,
        BlockType.Clay=>SoundMaterial.Dirt,
        BlockType.IronOre or BlockType.CopperOre or BlockType.CopperBlock=>SoundMaterial.Metal,BlockType.WhiteWool or BlockType.Carpet or BlockType.Bed or BlockType.BedHead=>SoundMaterial.Wool,
        BlockType.MetalworkingBench=>SoundMaterial.Wood,
        BlockType.WoodLog or BlockType.WoodenPlanks or BlockType.CraftingTable or BlockType.Chest or BlockType.Door or BlockType.DoorUpper or BlockType.Fence or BlockType.FenceGate or BlockType.Torch or BlockType.WoodenSlab or BlockType.DoubleWoodenSlab or BlockType.WoodenStairs or BlockType.Sign=>SoundMaterial.Wood,
        BlockType.Leaves or BlockType.Cactus=>SoundMaterial.Leaves,
        _ when Blocks.Get(block).NeedsGrass=>SoundMaterial.Plant,
        _=>SoundMaterial.Stone
    };
    public static Vector3 Center(Point3 cell)=>new(cell.X+.5f,cell.Y+.5f,cell.Z+.5f);
    public static BlockType Surface(World world,Vector3 feet)
    {
        // Snow layers are non-solid overlays, so detect them explicitly at the feet cell.
        Point3 feetCell=world.GlobalCell((int)MathF.Floor(feet.X),(int)MathF.Floor(feet.Y+.05f),(int)MathF.Floor(feet.Z));
        if(world.Contains(feetCell.X,feetCell.Y,feetCell.Z) && world.GetBlock(feetCell.X,feetCell.Y,feetCell.Z)==BlockType.Snow)
            return BlockType.Snow;
        Span<BoundingBox> boxes=stackalloc BoundingBox[9];
        int centerX=(int)MathF.Floor(feet.X),centerZ=(int)MathF.Floor(feet.Z);
        int minY=Math.Max(0,(int)MathF.Floor(feet.Y)-2),maxY=(int)MathF.Floor(feet.Y-.01f);
        int minZ=(int)MathF.Floor(feet.Z-.25f),maxZ=(int)MathF.Floor(feet.Z+.25f);
        int minX=(int)MathF.Floor(feet.X-.25f),maxX=(int)MathF.Floor(feet.X+.25f);
        for(int y=maxY;y>=minY;y--)
        {
            Point3 centerCell=world.GlobalCell(centerX,y,centerZ);
            if(Matches(world,centerCell,feet,boxes))return world.GetBlock(centerCell.X,centerCell.Y,centerCell.Z);
            for(int z=minZ;z<=maxZ;z++)
            for(int x=minX;x<=maxX;x++)
            {
                if(x==centerX && z==centerZ)continue;
                Point3 cell=world.GlobalCell(x,y,z);
                if(Matches(world,cell,feet,boxes))return world.GetBlock(cell.X,cell.Y,cell.Z);
            }
        }
        return BlockType.Stone;
        static bool Matches(World world,Point3 cell,Vector3 feet,Span<BoundingBox> boxes)
        {
            int count=world.BlockBoxes(cell,boxes,true);
            for(int i=0;i<count;i++)
                if(Math.Abs(boxes[i].Max.Y-feet.Y)<.08f
                    && boxes[i].Min.X<feet.X+.25f && boxes[i].Max.X>feet.X-.25f
                    && boxes[i].Min.Z<feet.Z+.25f && boxes[i].Max.Z>feet.Z-.25f)
                    return true;
            return false;
        }
    }
}
