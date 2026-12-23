using System;

namespace MDSM.Worlds;

// Runs after base terrain and only for new worlds. All decisions use world coordinates.
public sealed class WorldDecorator
{
    private const int SpawnClearRadius = 9;
    private readonly int _seed;
    public WorldDecorator(int seed) => _seed = seed;

    internal void Decorate(World world)
    {
        Season season=world.Seasons.Current;
        var heights = new int[world.Width * world.Depth];
        var roots = new bool[heights.Length];
        for (int z = 0; z < world.Depth; z++)
        for (int x = 0; x < world.Width; x++)
            heights[z * world.Width + x] = world.SurfaceY(x, z);

        for (int z = 3; z < world.Depth - 3; z++)
        for (int x = 3; x < world.Width - 3; x++)
        {
            if (NearSpawn(world, x, z, SpawnClearRadius)) continue;
            float density = Density(x, z);
            float chance = density < 0.4f ? 0.0004f : 0.002f + (density - 0.4f) * 0.015f;
            float roll=Unit(Hash(x,z,1));
            Biome biome = world.Climate.At(x, z);
            if (biome == Biome.Desert) continue;
            float mult = biome switch
            {
                Biome.SnowyForest => 1.8f,
                Biome.WillowFen => 1.4f,
                Biome.WildflowerMeadows => 0.18f,
                Biome.IceFlats or Biome.DryScrublands => 0.10f,
                Biome.AlpineHighlands => 0.55f,
                _ => 1.0f
            };
            if (roll >= chance * mult || HasNearbyRoot(world, roots, x, z)) continue;
            int ground = heights[z * world.Width + x];
            if (biome == Biome.AlpineHighlands && ground >= world.Climate.AlpineSnowline(x, z) - 1) continue;
            int minimum = ground, maximum = ground;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int height = heights[(z + dz) * world.Width + x + dx];
                minimum = Math.Min(minimum, height);
                maximum = Math.Max(maximum, height);
            }
            if (maximum - minimum > 2) continue;
            uint shape = Hash(x, z, 2);
            int trunkHeight = 4 + (int)(shape % 3);
            int radius = 2;
            ulong treeShape = Hash(x, z, 4) | ((ulong)shape << 32);
            bool grew;
            if (biome == Biome.IceFlats && x >= 3 && x < world.Width - 3 && z >= 3 && z < world.Depth - 3)
            {
                grew = TreeGenerator.TryPlaceStuntedSpruce(new(x, ground, z), treeShape, world.GetBlock, world.SetGeneratedBlock);
            }
            else if (biome == Biome.DryScrublands && x >= 4 && x < world.Width - 4 && z >= 4 && z < world.Depth - 4)
            {
                grew = TreeGenerator.TryPlaceScrubOak(new(x, ground, z), treeShape, world.GetBlock, world.SetGeneratedBlock);
            }
            else if (season == Season.Winter)
            {
                WoodFamily wf = WoodContent.Family(TreeGenerator.ChooseWinterSpecies(biome, treeShape));
                grew = WinterTree.TryPlace(new(x, ground, z), treeShape, world.GetBlock, world.SetGeneratedBlock, wf.Log, wf.Leaves);
            }
            else if (season == Season.Spring && Climate.SupportsSpringCherry(biome) && ((shape >> 8) % 5 == 0)
                && x >= CherryTree.Radius && x < world.Width - CherryTree.Radius
                && z >= CherryTree.Radius && z < world.Depth - CherryTree.Radius)
            {
                grew = CherryTree.TryPlace(new(x, ground, z), treeShape, world.GetBlock, world.SetGeneratedBlock);
            }
            else
            {
                WoodSpecies species = TreeGenerator.ChooseSpecies(biome, season, nearWater: biome == Biome.WillowFen, treeShape);
                int maxR = TreeGenerator.MaxRadius(species);
                if (x >= maxR && x < world.Width - maxR && z >= maxR && z < world.Depth - maxR)
                    grew = TreeGenerator.TryPlace(species, new(x, ground, z), treeShape, world.GetBlock, world.SetGeneratedBlock);
                else
                    grew = TryTree(world, x, ground, z, trunkHeight, radius, shape);
            }
            if (grew)
                roots[z * world.Width + x] = true;
        }

        // Plants are placed last and never overwrite a trunk, leaf, or other plant.
        for (int z = 0; z < world.Depth; z++)
        for (int x = 0; x < world.Width; x++)
        {
            if (NearSpawn(world, x, z, 3)) continue;
            int ground = heights[z * world.Width + x];
            if (!Blocks.SupportsPlant(world.GetBlock(x, ground, z))
                || world.GetBlock(x, ground + 1, z) != BlockType.Air) continue;
            float choice = Unit(Hash(x, z, 3));
            Biome pBiome = world.Climate.At(x, z);
            BlockType plant;
            if (pBiome == Biome.WildflowerMeadows)
            {
                plant = choice < 0.08f ? BlockType.RedFlower
                    : choice < 0.16f ? BlockType.YellowFlower
                    : choice < 0.21f ? BlockType.Cornflower
                    : choice < 0.26f ? BlockType.Daisy
                    : choice < 0.30f ? BlockType.Marigold
                    : choice < 0.33f ? BlockType.Peony
                    : choice < 0.36f ? BlockType.Violet
                    : choice < 0.48f ? BlockType.TallGrass : BlockType.Air;
            }
            else if (pBiome == Biome.DryScrublands)
            {
                plant = choice < 0.015f ? BlockType.DeadBush
                    : choice < 0.12f ? BlockType.TallGrass : BlockType.Air;
            }
            else if (pBiome == Biome.IceFlats)
            {
                plant = choice < 0.004f ? BlockType.DeadBush : BlockType.Air;
            }
            else
            {
                plant = choice < 0.003f ? BlockType.RedFlower : choice < 0.006f ? BlockType.YellowFlower
                    : season == Season.Spring && choice < .012f && Climate.SupportsSpringCherry(pBiome)
                        ? choice < .009f ? BlockType.Peony : BlockType.Violet
                    : choice < 0.24f + Density(x, z) * 0.22f ? BlockType.TallGrass : BlockType.Air;
            }
            if (plant == BlockType.TallGrass && Unit(Hash(x,z,7)) < .08f && ground+2<World.Height
                && world.GetBlock(x,ground+2,z)==BlockType.Air)
            {
                world.SetGeneratedBlock(x,ground+1,z,BlockType.DoubleTallGrassLower);
                world.SetGeneratedBlock(x,ground+2,z,BlockType.DoubleTallGrassUpper);
            }
            else if (plant != BlockType.Air) world.SetGeneratedBlock(x, ground + 1, z, plant);
        }
    }

    // Checks every affected cell before writing, so rejected candidates leave no partial tree.
    internal static bool TryTree(World world, long x, int ground, long z, int trunkHeight, int radius, uint shape,bool growing=false)
    {
        if (trunkHeight < 4 || trunkHeight > 6 || radius != 2
            || !world.Contains(x-radius,ground,z-radius) || !world.Contains(x+radius,ground,z+radius) || !world.IsLoaded(new(x-radius,ground,z-radius)) || !world.IsLoaded(new(x+radius,ground,z+radius))
            || ground < 0 || ground + trunkHeight + 1 >= World.Height
            || !Blocks.SupportsPlant(world.GetBlock(x,ground,z),growing?BlockType.Sapling:BlockType.TallGrass))
            return false;
        int top = ground + trunkHeight;
        for (int y = ground + 1; y <= top; y++)
            if (world.GetBlock(x, y, z) != BlockType.Air && !(growing && y==ground+1 && world.GetBlock(x,y,z)==BlockType.Sapling)) return false;
        for (int layer = -2; layer <= 1; layer++)
        for (int dz = -radius; dz <= radius; dz++)
        for (int dx = -radius; dx <= radius; dx++)
        {
            if (!CanopyCell(dx, layer, dz, radius, shape)) continue;
            BlockType existing = world.GetBlock(x + dx, top + layer, z + dz);
            if (existing != BlockType.Air && existing != BlockType.Leaves) return false;
        }

        for (int y = ground + 1; y <= top; y++)
            Write(x,y,z,BlockType.WoodLog);
        for (int layer = -2; layer <= 1; layer++)
        for (int dz = -radius; dz <= radius; dz++)
        for (int dx = -radius; dx <= radius; dx++)
            if (CanopyCell(dx, layer, dz, radius, shape) && world.GetBlock(x + dx, top + layer, z + dz) == BlockType.Air)
                Write(x + dx, top + layer, z + dz, BlockType.Leaves);
        return true;
        void Write(long px,int py,long pz,BlockType block)
        {
            if(!growing)world.SetGeneratedBlock(px,py,pz,block);
            else if(world.SetBlock(px,py,pz,block) && block==BlockType.Leaves)world.Vegetation.MarkNatural(new Point3(px,py,pz));
        }
    }

    private static bool CanopyCell(int dx, int layer, int dz, int radius, uint shape)
    {
        int width = layer < 0 ? radius : 1;
        if (Math.Abs(dx) > width || Math.Abs(dz) > width) return false;
        int rounding = layer == 1 && (shape & 16) == 0 ? width : width + 1;
        return Math.Abs(dx) + Math.Abs(dz) <= rounding;
    }

    private static bool HasNearbyRoot(World world, bool[] roots, int x, int z)
    {
        for (int dz = -4; dz <= 4; dz++)
        for (int dx = -4; dx <= 4; dx++)
            if (dx * dx + dz * dz < 25 && (uint)(x + dx) < world.Width && (uint)(z + dz) < world.Depth
                && roots[(z + dz) * world.Width + x + dx]) return true;
        return false;
    }

    private static bool NearSpawn(World world, int x, int z, int radius)
    {
        int dx = x - world.Width / 2, dz = z - world.Depth / 2;
        return dx * dx + dz * dz < radius * radius;
    }

    // Slowly varying value noise gives wooded patches and open areas without biomes.
    private float Density(int x, int z)
    {
        float fx = x / 48f, fz = z / 48f;
        int ix = (int)fx, iz = (int)fz;
        fx -= ix; fz -= iz;
        fx = fx * fx * (3 - 2 * fx); fz = fz * fz * (3 - 2 * fz);
        float a = Unit(Hash(ix, iz, 7)), b = Unit(Hash(ix + 1, iz, 7));
        float c = Unit(Hash(ix, iz + 1, 7)), d = Unit(Hash(ix + 1, iz + 1, 7));
        return (a + (b - a) * fx) * (1 - fz) + (c + (d - c) * fx) * fz;
    }

    private uint Hash(int x, int z, uint channel)
    {
        unchecked
        {
            uint hash = (uint)x * 0x8da6b343u ^ (uint)z * 0xd8163841u ^ (uint)_seed * 0xcb1ab31fu ^ channel * 0x9e3779b9u;
            hash = (hash ^ (hash >> 16)) * 0x7feb352du;
            hash = (hash ^ (hash >> 15)) * 0x846ca68bu;
            return hash ^ (hash >> 16);
        }
    }

    private static float Unit(uint value) => (value >> 8) / 16777216f;
}
