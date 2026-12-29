using System;
using MDSM.ContentModel;
using MDSM.Entities;
using Microsoft.Xna.Framework;

namespace MDSM.Worlds.Streaming;

internal sealed partial class InfiniteFeatures
{
    private void Animals(PaletteChunk data)
    {
        ulong h = Hash(seed ^ 0x53504157, address.X, 0, address.Z);
        if (h % 7 != 0) return;
        var random = new Random(unchecked((int)h));
        Biome biome = BiomeAt(address.BlockX + 8, address.BlockZ + 8);
        MobSpecies species = SelectBiomeSpecies(biome, h >> 12);
        byte slimeColor = species == MobSpecies.Slime ? (byte)((h >> 24) & 15) : (byte)0;
        var def = MobDefinitions.Get(species);
        for (int attempt = 0; attempt < 16; attempt++)
        {
            long x = address.BlockX + random.Next(2, 14), z = address.BlockZ + random.Next(2, 14);
            if (Math.Abs(x) < 12 && Math.Abs(z) < 12) continue;
            int y = species is MobSpecies.MarshFrog or MobSpecies.Slime or MobSpecies.Fairy
                ? WaterOrLandSurface(data, x, z)
                : Surface(x, z);
            if (y < 0 || y + 3 >= 128) continue;
            BlockType ground = ReadCell(data, x, y, z);
            bool validGround = species switch
            {
                MobSpecies.DesertFox or MobSpecies.Coyote => ground is BlockType.Sand or BlockType.Dirt or BlockType.Grass or BlockType.Sandstone,
                MobSpecies.MountainGoat => ground is BlockType.Stone or BlockType.Gravel or BlockType.Grass or BlockType.Dirt or BlockType.Snow,
                MobSpecies.GrizzlyBear or MobSpecies.Wolf => ground is BlockType.Grass or BlockType.Dirt or BlockType.Snow or BlockType.Stone,
                MobSpecies.MarshFrog or MobSpecies.Slime => ground is BlockType.Grass or BlockType.Dirt or BlockType.Clay || Water.IsWater(ground),
                MobSpecies.Fairy => ground is BlockType.Grass or BlockType.Dirt or BlockType.Clay || Water.IsWater(ground) || WoodContent.IsLeaves(ground) || WoodContent.IsLog(ground),
                MobSpecies.Tiger => ground is BlockType.Grass or BlockType.Dirt or BlockType.Sand,
                MobSpecies.Rabbit => ground is BlockType.Grass or BlockType.Dirt or BlockType.Snow or BlockType.Sand,
                MobSpecies.Pheasant or MobSpecies.Turkey => ground is BlockType.Grass or BlockType.Dirt,
                _ when MobDefinitions.IsFlyingBird(species) => ground is BlockType.Grass or BlockType.Dirt or BlockType.Snow or BlockType.Sand or BlockType.Stone || WoodContent.IsLeaves(ground) || WoodContent.IsLog(ground),
                _ => ground == BlockType.Grass
            };
            if (!validGround) continue;
            bool clear = true;
            for (int dy = 1; dy <= 2; dy++)
                if (Blocks.IsSolid(ReadCell(data, x, y + dy, z)) || Lava.Fluid(ReadCell(data, x, y + dy, z))) clear = false;
            if (!clear) continue;
            int spawnY = y + 1;
            if (MobDefinitions.IsFairy(species))
            {
                int hoverY = Math.Min(122, y + 2 + random.Next(3));
                if (ReadCell(data, x, hoverY, z) == BlockType.Air && ReadCell(data, x, hoverY + 1, z) == BlockType.Air)
                    spawnY = hoverY;
            }
            else if (MobDefinitions.IsFlyingBird(species))
            {
                bool foundPerch = false;
                int topY = Math.Min(124, y + 28);
                for (int py = topY; py >= y; py--)
                {
                    BlockType b = ReadCell(data, x, py, z);
                    if (!WoodContent.IsLeaves(b) && !WoodContent.IsLog(b)) continue;
                    if (ReadCell(data, x, py + 1, z) != BlockType.Air || ReadCell(data, x, py + 2, z) != BlockType.Air) continue;
                    int open = 0;
                    if (x - address.BlockX + 1 < 15 && ReadCell(data, x + 1, py + 1, z) == BlockType.Air) open++;
                    if (x - address.BlockX - 1 >= 0 && ReadCell(data, x - 1, py + 1, z) == BlockType.Air) open++;
                    if (z - address.BlockZ + 1 < 15 && ReadCell(data, x, py + 1, z + 1) == BlockType.Air) open++;
                    if (z - address.BlockZ - 1 >= 0 && ReadCell(data, x, py + 1, z - 1) == BlockType.Air) open++;
                    if (open >= 2) { spawnY = py + 1; foundPerch = true; break; }
                }
                if (!foundPerch)
                {
                    int airY = Math.Min(122, y + 5 + random.Next(5));
                    if (ReadCell(data, x, airY, z) == BlockType.Air && ReadCell(data, x, airY + 1, z) == BlockType.Air)
                        spawnY = airY;
                }
            }
            byte coatVariant = PassiveMobPopulation.SelectCoatVariant(species, biome);
            MDSM.Inventories.ItemId mouthItem = species == MobSpecies.DesertFox && random.Next(4) != 0 ? PassiveMobPopulation.RollDesertFoxMouthItem(random) : default;
            _animals.Add(new(new(species, Vector3.Zero, random.NextSingle() * MathHelper.TwoPi - MathHelper.Pi, def.MaximumHealth, SlimeColor: slimeColor, CoatVariant: coatVariant, MouthItem: mouthItem), new(x + .5, spawnY, z + .5)));
            break;
        }
    }

    private int WaterOrLandSurface(PaletteChunk data, long x, long z)
    {
        int startY = Math.Min(125, Math.Max(Surface(x, z), BetaDensityGenerator.SeaLevel) + 2);
        for (int y = startY; y >= 1; y--)
        {
            BlockType b = ReadCell(data, x, y, z);
            if (b == BlockType.Air || WoodContent.IsLeaves(b)) continue;
            if (Blocks.IsSolid(b) || Water.IsWater(b)) return y;
        }
        return -1;
    }

    private static MobSpecies SelectBiomeSpecies(Biome biome, ulong roll) => biome switch
    {
        Biome.Temperate => (roll % 18) switch { 0 => MobSpecies.Pig, 1 => MobSpecies.Cow, 2 => MobSpecies.Sheep, 3 => MobSpecies.Chicken, 4 or 5 => MobSpecies.Deer, 6 => MobSpecies.Wolf, 7 => MobSpecies.Tiger, 8 or 9 => MobSpecies.Rabbit, 10 => MobSpecies.Pheasant, 11 => MobSpecies.Turkey, 12 => MobSpecies.Robin, 13 => MobSpecies.Cardinal, 14 => MobSpecies.BlueJay, 15 => MobSpecies.Goldfinch, 16 => MobSpecies.Crow, _ => MobSpecies.Owl },
        Biome.WildflowerMeadows => (roll % 15) switch { 0 => MobSpecies.Pig, 1 => MobSpecies.Cow, 2 => MobSpecies.Sheep, 3 => MobSpecies.Chicken, 4 or 5 => MobSpecies.Deer, 6 or 7 => MobSpecies.Rabbit, 8 => MobSpecies.Pheasant, 9 => MobSpecies.Turkey, 10 => MobSpecies.Robin, 11 => MobSpecies.Cardinal, 12 or 13 => MobSpecies.Goldfinch, _ => MobSpecies.Crow },
        Biome.WillowFen => (roll % 24) switch { 0 => MobSpecies.Fairy, 1 or 2 => MobSpecies.Slime, 3 or 4 or 5 or 6 => MobSpecies.MarshFrog, 7 or 8 => MobSpecies.Sheep, 9 or 10 => MobSpecies.Pig, 11 or 12 => MobSpecies.Tiger, 13 or 14 or 15 => MobSpecies.Turkey, 16 or 17 => MobSpecies.Robin, 18 or 19 or 20 => MobSpecies.Crow, 21 or 22 => MobSpecies.Raven, _ => MobSpecies.Owl },
        Biome.SnowyForest => (roll % 10) switch { 0 or 1 => MobSpecies.GrizzlyBear, 2 or 3 => MobSpecies.Wolf, 4 or 5 => MobSpecies.Rabbit, 6 => MobSpecies.Cardinal, 7 => MobSpecies.BlueJay, 8 => MobSpecies.Raven, _ => MobSpecies.Owl },
        Biome.AlpineHighlands => (roll % 10) switch { 0 or 1 => MobSpecies.MountainGoat, 2 or 3 => MobSpecies.GrizzlyBear, 4 => MobSpecies.Wolf, 5 => MobSpecies.BlueJay, 6 => MobSpecies.Crow, 7 or 8 => MobSpecies.Raven, _ => MobSpecies.Owl },
        Biome.Desert => (roll % 3) switch { 0 or 1 => MobSpecies.DesertFox, _ => MobSpecies.Coyote },
        Biome.DryScrublands => (roll % 10) switch { 0 or 1 => MobSpecies.DesertFox, 2 or 3 => MobSpecies.Coyote, 4 => MobSpecies.Tiger, 5 or 6 => MobSpecies.Rabbit, 7 => MobSpecies.Pheasant, 8 => MobSpecies.Goldfinch, _ => MobSpecies.Crow },
        Biome.IceFlats => (roll % 3) switch { 0 or 1 => MobSpecies.Rabbit, _ => MobSpecies.Raven },
        _ => (MobSpecies)(roll & 3)
    };
}
