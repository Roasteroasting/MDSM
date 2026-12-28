using System;
using Microsoft.Xna.Framework;

namespace MDSM.Worlds;

public static class Lava
{
    public static bool IsLava(BlockType block)=>block is >=BlockType.LavaSource and <=BlockType.LavaFalling
        or >=BlockType.LavaFalling1 and <=BlockType.LavaFalling7;
    public static bool Fluid(BlockType block)=>Water.IsWater(block)||IsLava(block);
    internal static int Decay(BlockType block)=>block>=BlockType.LavaFalling1
        ? 9 + (int)block - (int)BlockType.LavaFalling1 : (int)block - (int)BlockType.LavaSource;
    public static float Height(BlockType block)=>IsLava(block)?(8-(Decay(block)>=8?0:Decay(block)))/9f:0;
    public static float CornerHeight(World world,int x,int y,int z)
        => Water.LiquidCornerHeight(world,world.OriginX+x,y,world.OriginZ+z,true);
    public static float CornerHeight(World world,long cornerX,int y,long cornerZ)
        => Water.LiquidCornerHeight(world,cornerX,y,cornerZ,true);
    // Beta 1.7.3 lava drag (0.5 per 20 Hz tick -> k = -20 * ln(0.5)).
    internal const float DragRate = 13.8629436f;

    public static BoundingBox BodyBounds(BoundingBox bounds)
    {
        float minY = bounds.Min.Y + 0.4f;
        float maxY = bounds.Max.Y - 0.4f;
        if (maxY < minY) { float mid = (bounds.Min.Y + bounds.Max.Y) * 0.5f; minY = maxY = mid; }
        float minX = bounds.Min.X + 0.1f;
        float maxX = bounds.Max.X - 0.1f;
        if (maxX < minX) { float mid = (bounds.Min.X + bounds.Max.X) * 0.5f; minX = maxX = mid; }
        float minZ = bounds.Min.Z + 0.1f;
        float maxZ = bounds.Max.Z - 0.1f;
        if (maxZ < minZ) { float mid = (bounds.Min.Z + bounds.Max.Z) * 0.5f; minZ = maxZ = mid; }
        return new(new Vector3(minX, minY, minZ), new Vector3(maxX, maxY, maxZ));
    }

    public static bool BodyIntersects(World world, BoundingBox bounds) => Intersects(world, BodyBounds(bounds));

    public static bool Intersects(World world,BoundingBox bounds)
    {
        if (world.IsInfinite)
        {
            long minX = (long)Math.Floor(bounds.Min.X) + world.OriginX;
            long maxX = (long)Math.Floor(bounds.Max.X) + world.OriginX;
            int minY = Math.Max(world.MinY, (int)MathF.Floor(bounds.Min.Y));
            int maxY = Math.Min(world.MaxY - 1, (int)MathF.Floor(bounds.Max.Y));
            long minZ = (long)Math.Floor(bounds.Min.Z) + world.OriginZ;
            long maxZ = (long)Math.Floor(bounds.Max.Z) + world.OriginZ;
            for (int sy = minY >> 4; sy <= maxY >> 4; sy++)
            for (long sz = Streaming.Coordinates.FloorDiv16(minZ); sz <= Streaming.Coordinates.FloorDiv16(maxZ); sz++)
            for (long sx = Streaming.Coordinates.FloorDiv16(minX); sx <= Streaming.Coordinates.FloorDiv16(maxX); sx++)
            {
                if (!world.TryGetCubicSection(new Streaming.SectionCoord(sx, sy, sz), out var sec) || sec.LavaCount == 0) continue;
                int yLo = Math.Max(minY, sec.OriginY), yHi = Math.Min(maxY, sec.OriginY + 15);
                long zLo = Math.Max(minZ, sec.OriginZ), zHi = Math.Min(maxZ, sec.OriginZ + 15);
                long xLo = Math.Max(minX, sec.OriginX), xHi = Math.Min(maxX, sec.OriginX + 15);
                for (int y = yLo; y <= yHi; y++)
                for (long z = zLo; z <= zHi; z++)
                for (long x = xLo; x <= xHi; x++)
                {
                    if (!IsLava(sec.GetBlock((int)(x - sec.OriginX), y - sec.OriginY, (int)(z - sec.OriginZ)))) continue;
                    float height = (CornerHeight(world, x, y, z) + CornerHeight(world, x + 1, y, z) + CornerHeight(world, x, y, z + 1) + CornerHeight(world, x + 1, y, z + 1)) * .25f;
                    float lx = x - world.OriginX, lz = z - world.OriginZ;
                    if (World.Overlaps(bounds, new(new Vector3(lx, y, lz), new Vector3(lx + 1, y + height, lz + 1)))) return true;
                }
            }
            return false;
        }
        for(int cz=Math.Max(world.LocalMinZ/16,(int)MathF.Floor(bounds.Min.Z/16));cz<=Math.Min((world.LocalMaxZ-1)/16,(int)MathF.Floor(bounds.Max.Z/16));cz++)
        for(int cx=Math.Max(world.LocalMinX/16,(int)MathF.Floor(bounds.Min.X/16));cx<=Math.Min((world.LocalMaxX-1)/16,(int)MathF.Floor(bounds.Max.X/16));cx++)
        {
            if(!world.TryGetLocalChunk(cx,cz,out var chunk)||chunk.LavaCount==0)continue;
            for(int y=Math.Max(0,(int)MathF.Floor(bounds.Min.Y));y<=Math.Min(World.Height-1,(int)bounds.Max.Y);y++)
            for(int z=Math.Max(cz*16,(int)MathF.Floor(bounds.Min.Z));z<=Math.Min(cz*16+15,(int)bounds.Max.Z);z++)
            for(int x=Math.Max(cx*16,(int)MathF.Floor(bounds.Min.X));x<=Math.Min(cx*16+15,(int)bounds.Max.X);x++)
            {
                BlockType block=world.GetBlock(x,y,z);if(!IsLava(block))continue;
                float height=(CornerHeight(world,x,y,z)+CornerHeight(world,x+1,y,z)+CornerHeight(world,x,y,z+1)+CornerHeight(world,x+1,y,z+1))*.25f;
                if(World.Overlaps(bounds,new(new Vector3(x,y,z),new Vector3(x+1,y+height,z+1))))return true;
            }
        }
        return false;
    }
}
