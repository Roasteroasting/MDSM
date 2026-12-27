using System;
using System.Collections.Generic;
using MDSM.ContentModel;

namespace MDSM.Worlds.Streaming;

internal sealed partial class InfiniteFeatures
{
    private static readonly BlockType[] PatchFlowers =
    {
        BlockType.RedFlower, BlockType.YellowFlower, BlockType.Cornflower,
        BlockType.Daisy, BlockType.Marigold
    };
    private static readonly BlockType[] MeadowFlowers =
    {
        BlockType.RedFlower, BlockType.YellowFlower, BlockType.Cornflower,
        BlockType.Daisy, BlockType.Marigold, BlockType.Peony, BlockType.Violet
    };

    private void CherryBlossoms(ref PaletteChunk data)
    {
        if (season != Season.Spring) return;
        ulong ch = Hash(seed ^ 0x43484552, address.X, 0, address.Z);
        if (ch % 30 != 0) return;
        long cx = address.BlockX + CherryTree.Radius + (long)((ch >> 8) % (16 - CherryTree.Radius * 2));
        long cz = address.BlockZ + CherryTree.Radius + (long)((ch >> 16) % (16 - CherryTree.Radius * 2));
        if ((Math.Abs(cx) < 7 && Math.Abs(cz) < 7) || !Climate.SupportsSpringCherry(BiomeAt(cx, cz))) return;

        PaletteChunk localData = data;
        BlockType ReadState(long wx, int wy, long wz) => ReadCell(localData, wx, wy, wz);
        void WriteState(long wx, int wy, long wz, BlockType block)
        {
            WriteCell(ref localData, wx, wy, wz, block);
            if (CherryContent.IsAnyLeaves(block) && ChunkGameplay.Owns(address, new Point3(wx, wy, wz))) _leaves.Add(new(wx, wy, wz));
        }

        int cGround = -1;
        for (int y = 126; y > 0; y--) if (Blocks.IsSolid(ReadState(cx, y, cz))) { cGround = y; break; }
        if (cGround <= 0 || cGround + 14 >= 128 || ReadState(cx, cGround, cz) != BlockType.Grass) return;
        CherryTree.TryPlace(new(cx, cGround, cz), ch, ReadState, WriteState);
        data = localData;
    }

    private void FreezeSnowyWater(ref PaletteChunk data)
    {
        for (int z = 0; z < 16; z++)
        for (int x = 0; x < 16; x++)
        {
            long wx = address.BlockX + x, wz = address.BlockZ + z;
            Biome bType = BiomeAt(wx, wz);
            bool canFreeze = Climate.IsPermanentSnow(bType)
                || bType == Biome.AlpineHighlands
                || (season == Season.Winter && bType is Biome.Temperate or Biome.WildflowerMeadows or Biome.WillowFen);
            if (!canFreeze) continue;
            int topY = Math.Min(126, Math.Max(Surface(wx, wz), 84) + 2);
            for (int y = topY; y >= 1; y--)
            {
                int index = Coordinates.Index(x, y, z);
                BlockType b = data != null ? data.TypeAt(index) : (BlockType)_blocks[index];
                if (b == BlockType.Air) continue;
                if (b == BlockType.WaterSource)
                {
                    PaletteChunk localData = data;
                    float shoreDist = Climate.EstimateShoreDistance((px, py, pz) => ReadCell(localData, px, py, pz), wx, y, wz);
                    if (_climate.ShouldFreezeWater(wx, wz, shoreDist, winterSeason: season == Season.Winter))
                    {
                        data ??= PaletteChunk.FromLegacy(_blocks);
                        data[index] = BlockStates.Default(IceContent.Block);
                    }
                }
                break;
            }
        }
    }

    private void Sugarcane(List<CellTimer> timers, ref PaletteChunk data)
    {
        for (int z = 0; z < 16; z++)
        for (int x = 0; x < 16; x++)
        {
            long wx = address.BlockX + x, wz = address.BlockZ + z;
            Biome b = BiomeAt(wx, wz);
            bool fen = b == Biome.WillowFen;
            // Gate by sparse 12x12 shoreline patches (~1/84 shoreline blocks overall) outside Willow Fen,
            // where reeds line marshy banks abundantly.
            if (!fen && Hash(seed ^ 0x43414e46, Coordinates.FloorDiv(wx, 12), 0, Coordinates.FloorDiv(wz, 12)) % 6 != 0) continue;
            int y = WaterTerrain.Column(wx, wz).Floor;
            ulong h = Hash(seed ^ 0x43414e45, wx, y, wz);
            if (h % (fen ? 3UL : 14UL) != 0 || y < 1 || y > 124) continue;
            BlockType soil = ReadCell(data, wx, y, wz);
            if (!Blocks.IsSolid(soil) || !Blocks.SupportsPlant(soil, CoastalContent.Sugarcane)) continue;
            bool water = false;
            for (int i = 0; i < 4; i++) { var d = World.FacingDirection(i); water |= Water.IsWater(ReadCell(data, wx + d.X, y, wz + d.Z)); }
            if (!water) continue;
            int height = 2 + (int)((h >> 8) & 1);
            bool clear = true;
            for (int dy = 1; dy <= height; dy++) clear &= ReadCell(data, wx, y + dy, wz) == BlockType.Air;
            if (!clear) continue;
            for (int dy = 1; dy <= height; dy++) WriteCell(ref data, wx, y + dy, wz, CoastalContent.Sugarcane);
            if (height == 2) timers.Add(new(new(wx, y + height, wz), VegetationSimulation.CaneMinimumGrowth + Unit(h) * 1080));
        }
    }

    private void DesertFlora(ref PaletteChunk data, List<CellTimer> timers)
    {
        for (int z = 0; z < 16; z++)
        for (int x = 0; x < 16; x++)
        {
            long wx = address.BlockX + x, wz = address.BlockZ + z;
            Biome b = BiomeAt(wx, wz);
            if (b is not (Biome.Desert or Biome.DryScrublands)) continue;
            int startY = Math.Min(126, Math.Max(Surface(wx, wz), 64) + 12);
            int ground = -1;
            for (int y = startY; y > 0; y--)
                if (Blocks.IsSolid(ReadCell(data, wx, y, wz))) { ground = y; break; }
            if (ground < 1 || ground >= 126 || ReadCell(data, wx, ground + 1, wz) != BlockType.Air) continue;
            BlockType gBlock = ReadCell(data, wx, ground, wz);
            if (b == Biome.Desert && gBlock != BlockType.Sand) continue;
            if (b == Biome.DryScrublands && gBlock is not (BlockType.Sand or BlockType.Grass or BlockType.Dirt)) continue;
            int index = Coordinates.Index(x, ground + 1, z);
            if (data != null && data.TypeAt(index) != BlockType.Air) continue;

            ulong h = Hash(seed ^ 0x44464c52, wx, ground, wz);
            if (b == Biome.DryScrublands)
            {
                if (gBlock == BlockType.Sand && h % 240 == 0)
                {
                    bool fruiting = ((h >> 12) % 100) < 50;
                    data ??= PaletteChunk.FromLegacy(_blocks);
                    data[index] = fruiting ? DesertFloraContent.FruitingHandle : DesertFloraContent.BareHandle;
                    if (!fruiting) timers.Add(new(new(wx, ground + 1, wz), DesertFloraContent.PricklyPearMinimumGrowth + Unit(h) * 300));
                    continue;
                }
                if (h % 58 == 1)
                {
                    data ??= PaletteChunk.FromLegacy(_blocks);
                    data[index] = BlockStates.Default(DesertFloraContent.Brittlebush);
                    continue;
                }
                if (h % 88 == 3)
                {
                    data ??= PaletteChunk.FromLegacy(_blocks);
                    data[index] = BlockStates.Default(DesertFloraContent.DesertMarigold);
                }
                continue;
            }
            // Prickly pear cacti scattered across dunes (~2 per chunk), ~55% fruiting on generation.
            if (h % 130 == 0)
            {
                bool fruiting = ((h >> 12) % 100) < 55;
                data ??= PaletteChunk.FromLegacy(_blocks);
                data[index] = fruiting ? DesertFloraContent.FruitingHandle : DesertFloraContent.BareHandle;
                if (!fruiting) timers.Add(new(new(wx, ground + 1, wz), DesertFloraContent.PricklyPearMinimumGrowth + Unit(h) * 300));
                continue;
            }
            // Brittlebush in loose natural 12x12 desert patches (~3.5 per chunk average).
            if (Hash(seed ^ 0x42524954, Coordinates.FloorDiv(wx, 12), 0, Coordinates.FloorDiv(wz, 12)) % 3 == 0 && h % 24 == 1)
            {
                data ??= PaletteChunk.FromLegacy(_blocks);
                data[index] = BlockStates.Default(DesertFloraContent.Brittlebush);
                continue;
            }
            // Desert marigolds in golden wildflower 12x12 patches (~2.3 per chunk average).
            if (Hash(seed ^ 0x444d4152, Coordinates.FloorDiv(wx, 12), 0, Coordinates.FloorDiv(wz, 12)) % 4 == 0 && h % 28 == 3)
            {
                data ??= PaletteChunk.FromLegacy(_blocks);
                data[index] = BlockStates.Default(DesertFloraContent.DesertMarigold);
            }
        }
    }

    private CropState[] ShoreCrops(ref PaletteChunk data)
    {
        ulong hash = Hash(seed ^ 0x43524f50, address.X, 0, address.Z);
        // Keep the original candidates (hash%8==0 and hash%24==4) and raise
        // spawn probability to 11/24 (~45.8%, ~2.75x previous 4/24).
        if (hash % 24 is not (0 or 2 or 4 or 6 or 8 or 10 or 12 or 14 or 16 or 18 or 21)) return Array.Empty<CropState>();
        var random = new Random(unchecked((int)hash));
        PaletteChunk localData = data;
        BlockType ReadCrop(long x, int y, long z) => ReadCell(localData, x, y, z);
        void WriteCrop(long x, int y, long z, BlockType block) => WriteCell(ref localData, x, y, z, block);
        int first = random.Next(144);
        for (int i = 0; i < 144; i++)
        {
            int index = (first + i) % 144;
            long x = address.BlockX + 2 + index % 12, z = address.BlockZ + 2 + index / 12;
            if (Math.Abs(x) < 10 && Math.Abs(z) < 10 || !Climate.SupportsShoreCrops(BiomeAt(x, z))) continue;
            int y = LandSurface(x, z);
            if (ReadCrop(x, y, z) is not (BlockType.Sand or BlockType.Grass or BlockType.Dirt) || ReadCrop(x, y + 1, z) != BlockType.Air || !NearCoast(new(x, y, z))) continue;
            var crops = new List<CropState>(5);
            if (ShoreCropPatch.TryPlant(new(x, y, z), random, BiomeAt, LandSurface, ReadCrop, WriteCrop, NearCoast, crops))
            {
                data = localData;
                return crops.ToArray();
            }
        }
        return Array.Empty<CropState>();

        int LandSurface(long x, long z) => WaterTerrain.Column(x, z).Floor;
        bool NearCoast(Point3 cell)
        {
            for (int dz = -2; dz <= 2; dz++)
            for (int dx = -2; dx <= 2; dx++)
            {
                long x = cell.X + dx, z = cell.Z + dz;
                if (!Water.IsWater(ReadCrop(x, cell.Y, z)) && !Water.IsWater(ReadCrop(x, cell.Y + 1, z)) &&
                    !Water.IsWater(ReadCrop(x, cell.Y - 1, z))) continue;
                var column = WaterTerrain.Column(x, z);
                if (column.Wet && column.Kind != NaturalWater.None && Math.Abs(column.Level - cell.Y) <= 1 &&
                    Water.IsWater(ReadCrop(x, column.Level, z))) return true;
            }
            return false;
        }
    }

    private PaletteChunk TreesAndPlants()
    {
        PaletteChunk data = null;
        BlockType ReadState(long wx, int wy, long wz) => ReadCell(data, wx, wy, wz);
        void WriteState(long wx, int wy, long wz, BlockType block)
        {
            WriteCell(ref data, wx, wy, wz, block);
            if (WoodContent.IsLeaves(block) && ChunkGameplay.Owns(address, new Point3(wx, wy, wz))) _leaves.Add(new(wx, wy, wz));
        }

        bool NearWater(long wx, long wz, int ground)
        {
            if (terrain.GenerationVersion < 3 || ground > 84) return false;
            return WaterTerrain.Column(wx + 4, wz).Wet
                || WaterTerrain.Column(wx - 4, wz).Wet
                || WaterTerrain.Column(wx, wz + 4).Wet
                || WaterTerrain.Column(wx, wz - 4).Wet;
        }

        long bx = address.BlockX, bz = address.BlockZ;
        int scanPad = season.HasValue ? 0 : 5;
        long ax = Coordinates.FloorDiv(bx - scanPad, 8), az = Coordinates.FloorDiv(bz - scanPad, 8);
        for (long sz = az; sz <= Coordinates.FloorDiv(bz + 15 + scanPad, 8); sz++)
        for (long sx = ax; sx <= Coordinates.FloorDiv(bx + 15 + scanPad, 8); sx++)
        {
            ulong h = Hash(seed ^ 0x54524545, sx, 0, sz);
            long x = sx * 8 + 2 + (long)(h >> 8 & 3), z = sz * 8 + 2 + (long)(h >> 16 & 3);
            if (x + 5 < bx || x - 5 > bx + 15 || z + 5 < bz || z - 5 > bz + 15) continue;
            if (Math.Abs(x) < 7 && Math.Abs(z) < 7) continue;
            int distX = x < bx ? (int)(bx - x) : x > bx + 15 ? (int)(x - (bx + 15)) : 0;
            int distZ = z < bz ? (int)(bz - z) : z > bz + 15 ? (int)(z - (bz + 15)) : 0;
            int dist = Math.Max(distX, distZ);
            var biome = BiomeAt(x, z);
            var biomeDef = BiomeRegistry.Get(biome);
            ulong treeChance = biomeDef.TreeChancePercent;
            if (treeChance == 0UL || h % 100 >= treeChance) continue;
            bool allowDirt = biomeDef.AllowDirtTreeRoot;
            // Seasonal trees are owned entirely by one chunk so chunks explored
            // on opposite sides of a calendar transition never create half a tree.
            if (season.HasValue)
            {
                if (dist > 0) continue;
                int localX = Coordinates.Mod16(x), localZ = Coordinates.Mod16(z);
                if (biome == Biome.IceFlats)
                {
                    if (localX < 2 || localX >= 14 || localZ < 2 || localZ >= 14) continue;
                    int ig = Surface(x, z); if (ig < 1 || ig + 10 >= 128 || ReadState(x, ig, z) != BlockType.Grass) continue;
                    TreeGenerator.TryPlaceStuntedSpruce(new(x, ig, z), h, ReadState, WriteState);
                    continue;
                }
                if (biome == Biome.DryScrublands)
                {
                    if (localX < 3 || localX >= 13 || localZ < 3 || localZ >= 13) continue;
                    int dg = Surface(x, z); BlockType dGround = dg >= 1 ? ReadState(x, dg, z) : BlockType.Air;
                    if (dg < 1 || dg + 10 >= 128 || dGround is not (BlockType.Grass or BlockType.Dirt)) continue;
                    TreeGenerator.TryPlaceScrubOak(new(x, dg, z), h, ReadState, WriteState);
                    continue;
                }
                if (season == Season.Winter)
                {
                    if (localX < WinterTree.Radius || localX >= 16 - WinterTree.Radius
                        || localZ < WinterTree.Radius || localZ >= 16 - WinterTree.Radius) continue;
                    int wGround = Surface(x, z); if (wGround < 1 || wGround + 16 >= 128 || ReadState(x, wGround, z) != BlockType.Grass) continue;
                    if (biome == Biome.AlpineHighlands && wGround >= 116) continue;
                    WoodFamily wf = WoodContent.Family(TreeGenerator.ChooseWinterSpecies(biome, h));
                    WinterTree.TryPlace(new(x, wGround, z), h, ReadState, WriteState, wf.Log, wf.Leaves);
                    continue;
                }
                int groundS = Surface(x, z); BlockType gbS = groundS >= 1 ? ReadState(x, groundS, z) : BlockType.Air;
                if (groundS < 1 || groundS + 16 >= 128 || (gbS != BlockType.Grass && (!allowDirt || gbS != BlockType.Dirt))) continue;
                if (biome == Biome.AlpineHighlands && groundS >= 116) continue;
                WoodSpecies speciesS = TreeGenerator.ChooseSpecies(biome, season, (biome == Biome.Temperate || biome == Biome.WillowFen) && NearWater(x, z, groundS), h);
                int margin = Math.Min(4, TreeGenerator.MaxRadius(speciesS));
                if (localX < margin || localX >= 16 - margin || localZ < margin || localZ >= 16 - margin) continue;
                TreeGenerator.TryPlace(speciesS, new(x, groundS, z), h, ReadState, WriteState);
                continue;
            }
            if (biome == Biome.IceFlats)
            {
                if (dist > 2) continue;
                int ig = Surface(x, z); if (ig < 1 || ig + 10 >= 128 || (dist == 0 ? ReadState(x, ig, z) : TerrainAt(x, ig, z)) != BlockType.Grass) continue;
                TreeGenerator.TryPlaceStuntedSpruce(new(x, ig, z), h, ReadState, WriteState);
                continue;
            }
            if (biome == Biome.DryScrublands)
            {
                if (dist > 3) continue;
                int dg = Surface(x, z); BlockType dGround = dg >= 1 ? (dist == 0 ? ReadState(x, dg, z) : TerrainAt(x, dg, z)) : BlockType.Air;
                if (dg < 1 || dg + 10 >= 128 || dGround is not (BlockType.Grass or BlockType.Dirt)) continue;
                TreeGenerator.TryPlaceScrubOak(new(x, dg, z), h, ReadState, WriteState);
                continue;
            }
            if (biome == Biome.SnowyForest)
            {
                WoodSpecies coldSpecies = TreeGenerator.ChooseSpecies(biome, season, false, h);
                if (dist > TreeGenerator.MaxRadius(coldSpecies)) continue;
                int cGround = Surface(x, z); if (cGround < 1 || cGround + 16 >= 128 || (dist == 0 ? ReadState(x, cGround, z) : TerrainAt(x, cGround, z)) != BlockType.Grass) continue;
                TreeGenerator.TryPlace(coldSpecies, new(x, cGround, z), h, ReadState, WriteState);
                continue;
            }
            if (dist == 5)
            {
                int roll = (int)((h >> 32) % 100UL);
                if (roll is >= 50 and < 60) continue;
            }
            int ground = Surface(x, z); BlockType gBlock = ground >= 1 ? (dist == 0 ? ReadState(x, ground, z) : TerrainAt(x, ground, z)) : BlockType.Air;
            if (ground < 1 || ground + 16 >= 128 || (gBlock != BlockType.Grass && (!allowDirt || gBlock != BlockType.Dirt))) continue;
            if (biome == Biome.AlpineHighlands && ground >= 116) continue;
            WoodSpecies species = TreeGenerator.ChooseSpecies(biome, season, biome == Biome.WillowFen || NearWater(x, z, ground), h);
            if (dist > TreeGenerator.MaxRadius(species)) continue;
            TreeGenerator.TryPlace(species, new(x, ground, z), h, ReadState, WriteState);
        }
        for (int z = 0; z < 16; z++)
        for (int x = 0; x < 16; x++)
        {
            long wx = bx + x, wz = bz + z;
            int topY = Math.Min(126, Math.Max(Surface(wx, wz), 63) + 22);
            int ground = -1;
            for (int y = topY; y > 0; y--) if (Blocks.IsSolid(ReadState(wx, y, wz))) { ground = y; break; }
            if (ground < 1 || ReadState(wx, ground + 1, wz) != BlockType.Air) continue;
            ulong h = Hash(seed ^ 0x504c414e, wx, 0, wz);
            var biome = BiomeAt(wx, wz);
            if (biome == Biome.Desert && ReadState(wx, ground, wz) == BlockType.Sand)
            {
                if (h % 450 == 0 && ground + 4 < 128)
                {
                    int height = 2 + (int)((h >> 8) % 3);
                    bool clear = true;
                    for (int y = 1; y <= height && clear; y++)
                    for (int di = 0; di < Cardinal4.Length; di++)
                    { var d = Cardinal4[di]; if (TerrainAt(wx + d.X, ground + y, wz + d.Z) != BlockType.Air) clear = false; }
                    if (clear) for (int y = 1; y <= height; y++) WriteState(wx, ground + y, wz, BlockType.Cactus);
                }
                else if (h % 160 == 0) WriteState(wx, ground + 1, wz, BlockType.DeadBush);
                continue;
            }
            BlockType top = ReadState(wx, ground, wz);
            if (biome == Biome.SnowyForest && (top == BlockType.Grass || WoodContent.IsLog(top) || WoodContent.IsLeaves(top)))
            {
                WriteState(wx, ground + 1, wz, BlockType.Snow);
                continue;
            }
            if (biome == Biome.IceFlats && !IceContent.IsIce(top) && !Lava.Fluid(top))
            {
                if (h % 240 == 0 && top is (BlockType.Grass or BlockType.Dirt or BlockType.Gravel))
                {
                    if (top == BlockType.Grass) WriteState(wx, ground, wz, BlockType.Dirt);
                    WriteState(wx, ground + 1, wz, BlockType.DeadBush);
                }
                else if (top is (BlockType.Grass or BlockType.Dirt or BlockType.Stone or BlockType.Gravel) || WoodContent.IsLog(top) || WoodContent.IsLeaves(top))
                    WriteState(wx, ground + 1, wz, BlockType.Snow);
                continue;
            }
            if (biome == Biome.AlpineHighlands)
            {
                int snowline = _climate.AlpineSnowline(wx, wz);
                if (ground >= snowline && (top is (BlockType.Grass or BlockType.Dirt or BlockType.Stone or BlockType.Gravel) || WoodContent.IsLog(top) || WoodContent.IsLeaves(top)))
                {
                    int steep = Math.Max(
                        Math.Max(Math.Abs(Surface(wx + 1, wz) - ground), Math.Abs(Surface(wx - 1, wz) - ground)),
                        Math.Max(Math.Abs(Surface(wx, wz + 1) - ground), Math.Abs(Surface(wx, wz - 1) - ground)));
                    if (steep <= 1)
                        WriteState(wx, ground + 1, wz, BlockType.Snow);
                    continue;
                }
                if (top == BlockType.Grass)
                {
                    if (h % 140 == 0) WriteState(wx, ground + 1, wz, (h >> 16 & 1) == 0 ? BlockType.Daisy : BlockType.Cornflower);
                    else if (h % 100 < 9) WriteState(wx, ground + 1, wz, BlockType.TallGrass);
                }
                continue;
            }
            if (biome == Biome.DryScrublands)
            {
                if (top == BlockType.Sand)
                {
                    if (h % 950 == 0 && ground + 4 < 128)
                    {
                        int height = 2 + (int)((h >> 8) % 2);
                        bool clear = true;
                        for (int y = 1; y <= height && clear; y++)
                        for (int di = 0; di < Cardinal4.Length; di++)
                        { var d = Cardinal4[di]; if (TerrainAt(wx + d.X, ground + y, wz + d.Z) != BlockType.Air) clear = false; }
                        if (clear) for (int y = 1; y <= height; y++) WriteState(wx, ground + y, wz, BlockType.Cactus);
                    }
                    else if (h % 90 == 0) WriteState(wx, ground + 1, wz, BlockType.DeadBush);
                }
                else if (top is (BlockType.Grass or BlockType.Dirt))
                {
                    if (h % 75 == 0) WriteState(wx, ground + 1, wz, BlockType.DeadBush);
                    else if (h % 100 < 12) WriteState(wx, ground + 1, wz, BlockType.TallGrass);
                }
                continue;
            }
            if (biome == Biome.WildflowerMeadows)
            {
                if (season == Season.Winter && (top == BlockType.Grass || WoodContent.IsLog(top) || WoodContent.IsLeaves(top)))
                { WriteState(wx, ground + 1, wz, BlockType.Snow); continue; }
                if (top != BlockType.Grass) continue;
                if (h % 160 == 7) { WriteState(wx, ground + 1, wz, WildlifeContent.LavenderBlock); continue; }
                if (MeadowFlower(wx, wz, h) is BlockType mFlower) WriteState(wx, ground + 1, wz, mFlower);
                else if (h % 100 < 15)
                {
                    bool doublePlant = h % 11 == 0 && ground + 2 < 128 && ReadState(wx, ground + 2, wz) == BlockType.Air;
                    WriteState(wx, ground + 1, wz, doublePlant ? BlockType.DoubleTallGrassLower : BlockType.TallGrass);
                    if (doublePlant) WriteState(wx, ground + 2, wz, BlockType.DoubleTallGrassUpper);
                }
                continue;
            }
            if (biome == Biome.WillowFen)
            {
                if (top != BlockType.Grass) continue;
                if (h % 120 == 0) WriteState(wx, ground + 1, wz, (h >> 16 & 1) == 0 ? BlockType.Cornflower : BlockType.Violet);
                else if (h % 100 < 24)
                {
                    bool doublePlant = h % 10 == 0 && ground + 2 < 128 && ReadState(wx, ground + 2, wz) == BlockType.Air;
                    WriteState(wx, ground + 1, wz, doublePlant ? BlockType.DoubleTallGrassLower : BlockType.TallGrass);
                    if (doublePlant) WriteState(wx, ground + 2, wz, BlockType.DoubleTallGrassUpper);
                }
                continue;
            }
            if (top != BlockType.Grass) continue;
            if (season == Season.Spring && h % 139 == 0) WriteState(wx, ground + 1, wz, (h >> 16 & 1) == 0 ? BlockType.Peony : BlockType.Violet);
            else if (h % 210 == 11) WriteState(wx, ground + 1, wz, WildlifeContent.LavenderBlock);
            else if (ForestFlower(wx, wz, h) is BlockType flower) WriteState(wx, ground + 1, wz, flower);
            else if (h % 100 < 22)
            {
                bool doublePlant = h % 13 == 0 && ground + 2 < 128 && ReadState(wx, ground + 2, wz) == BlockType.Air;
                WriteState(wx, ground + 1, wz, doublePlant ? BlockType.DoubleTallGrassLower : BlockType.TallGrass);
                if (doublePlant) WriteState(wx, ground + 2, wz, BlockType.DoubleTallGrassUpper);
            }
        }
        return data;
    }

    private BlockType? MeadowFlower(long x, long z, ulong variation)
    {
        if (variation % 100 >= 56) return null;
        const int spacing = 8;
        long gx = Coordinates.FloorDiv(x, spacing), gz = Coordinates.FloorDiv(z, spacing);
        for (long cz = gz - 1; cz <= gz + 1; cz++)
        for (long cx = gx - 1; cx <= gx + 1; cx++)
        {
            ulong patch = Hash(seed ^ 0x4d454144, cx, 0, cz);
            if (patch % 3 == 0) continue;
            long dx = x - (cx * spacing + (long)((patch >> 8) % 8)), dz = z - (cz * spacing + (long)((patch >> 16) % 8));
            int rx = 3 + (int)((patch >> 24) % 3), rz = 3 + (int)((patch >> 32) % 3);
            if (dx * dx * rz * rz + dz * dz * rx * rx > rx * rx * rz * rz) continue;
            ulong species = variation % 6 == 0 ? patch >> 48 : patch >> 40;
            return MeadowFlowers[species % (ulong)MeadowFlowers.Length];
        }
        return null;
    }

    private BlockType? ForestFlower(long x, long z, ulong variation)
    {
        if (variation % 100 >= 48) return null;
        const int spacing = 12;
        long gx = Coordinates.FloorDiv(x, spacing), gz = Coordinates.FloorDiv(z, spacing);
        for (long cz = gz - 1; cz <= gz + 1; cz++)
        for (long cx = gx - 1; cx <= gx + 1; cx++)
        {
            ulong patch = Hash(seed ^ 0x464c4f57, cx, 0, cz);
            if (patch % 4 != 0) continue;
            long dx = x - (cx * spacing + (long)((patch >> 8) % 12)), dz = z - (cz * spacing + (long)((patch >> 16) % 12));
            int rx = 3 + (int)((patch >> 24) % 4), rz = 2 + (int)((patch >> 32) % 4);
            if (dx * dx * rz * rz + dz * dz * rx * rx > rx * rx * rz * rz) continue;
            ulong species = variation % 5 == 0 ? patch >> 48 : patch >> 40;
            return PatchFlowers[species % (ulong)PatchFlowers.Length];
        }
        return null;
    }
}
