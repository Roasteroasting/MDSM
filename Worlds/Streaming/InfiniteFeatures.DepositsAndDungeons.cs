using System;
using System.Buffers.Binary;
using MDSM.Inventories;

namespace MDSM.Worlds.Streaming;

internal sealed partial class InfiniteFeatures
{
    private void DepositsAndOres()
    {
        // Every vein is owned by one absolute chunk and clips into each neighbor.
        // The same nine owners are evaluated in the same order for either side.
        Span<Point3> cells = stackalloc Point3[30];
        for (long cz = address.Z - 1; cz <= address.Z + 1; cz++)
        for (long cx = address.X - 1; cx <= address.X + 1; cx++)
        {
            var random = new Random(unchecked((int)Hash(seed ^ 0x53414e44, cx, 0, cz)));
            if (random.Next(100) < 35)
            {
                Point3 root = new(cx * 16 + random.Next(16), random.Next(8, 54), cz * 16 + random.Next(16));
                int cellCount = 0;
                int target = random.Next(10, 31);
                for (int attempt = 0; attempt < 180 && cellCount < target; attempt++)
                {
                    Point3 p = cellCount == 0 ? root : cells[random.Next(cellCount)] + Directions[random.Next(6)];
                    if (p.Y < 5 || p.Y > 56 || Math.Abs(p.X - root.X) > 5 || Math.Abs(p.Z - root.Z) > 5 || ContainsPoint(cells, cellCount, p) || TerrainAt(p.X, p.Y, p.Z) != BlockType.Stone) continue;
                    bool covered = true;
                    for (int y = -1; y <= 4; y++)
                        if (!Blocks.IsSolid(TerrainAt(p.X, p.Y + y, p.Z))) { covered = false; break; }
                    if (covered) cells[cellCount++] = p;
                }
                BlockType material = random.Next(2) == 0 ? BlockType.Sand : BlockType.Gravel;
                if (cellCount >= 10)
                    for (int i = 0; i < cellCount; i++) { var p = cells[i]; Write(p.X, p.Y, p.Z, material); }
            }
        }
        if (terrain.GenerationVersion >= 6)
        {
            for (int sy = 0; sy < 8; sy++)
            {
                var section = new SectionCoord(address.X, sy, address.Z);
                Generation.OreDistribution.GenerateSectionOres(
                    seed,
                    section,
                    (wx, wy, wz) => wy >= 0 && wy < 128 && TerrainAt(wx, wy, wz) == BlockType.Stone,
                    (lx, ly, lz, ore) =>
                    {
                        int wy = sy * 16 + ly;
                        if (wy >= 0 && wy < 128)
                            _blocks[Coordinates.Index(lx, wy, lz)] = (byte)ore;
                    });
            }
            return;
        }
        Span<Point3> veinCells = stackalloc Point3[8];
        for (long cz = address.Z - 1; cz <= address.Z + 1; cz++)
        for (long cx = address.X - 1; cx <= address.X + 1; cx++)
        {
            var random = new Random(unchecked((int)Hash(seed ^ 0x4f524553, cx, 0, cz)));
            for (int material = 0; material < 3; material++)
            for (int vein = 0; vein < (material == 0 ? 18 : material == 1 ? 10 : 1); vein++)
            {
                int max = material == 2 ? 20 : 60, target = random.Next(2, material == 2 && terrain.GenerationVersion >= 4 ? 6 : 9);
                Point3 root = new(cx * 16 + random.Next(16), random.Next(4, max + 1), cz * 16 + random.Next(16)), p = root;
                int cellCount = 0;
                for (int step = 0; step < 32 && cellCount < target; step++)
                {
                    if (p.Y >= 4 && p.Y <= max && Math.Abs(p.X - root.X) <= 7 && Math.Abs(p.Z - root.Z) <= 7 && TerrainAt(p.X, p.Y, p.Z) == BlockType.Stone && !ContainsPoint(veinCells, cellCount, p))
                        veinCells[cellCount++] = p;
                    p = (cellCount > 0 ? veinCells[random.Next(cellCount)] : root) + Directions[random.Next(6)];
                }
                if (cellCount < 2) continue;
                BlockType ore = material == 0 ? BlockType.CoalOre : material == 1 ? BlockType.IronOre : BlockType.DiamondOre;
                for (int i = 0; i < cellCount; i++) { var point = veinCells[i]; Write(point.X, point.Y, point.Z, ore); }
            }
        }
        static bool ContainsPoint(ReadOnlySpan<Point3> span, int count, Point3 p)
        {
            for (int i = 0; i < count; i++) if (span[i] == p) return true;
            return false;
        }
    }

    private void Dungeons()
    {
        Span<byte> equipmentId = stackalloc byte[16];
        long ax = Coordinates.FloorDiv(address.BlockX, 32), az = Coordinates.FloorDiv(address.BlockZ, 32);
        for (long sz = az - 1; sz <= az + 1; sz++)
        for (long sx = ax - 1; sx <= ax + 1; sx++)
        {
            var random = new Random(unchecked((int)Hash(seed ^ 0x44554e47, sx, 0, sz)));
            if (random.NextDouble() > (terrain.GenerationVersion >= 4 ? .125 : .5)) continue;
            long x = sx * 32 + 8 + random.Next(16), z = sz * 32 + 8 + random.Next(16);
            if (Math.Abs(x - address.BlockX) > 20 || Math.Abs(z - address.BlockZ) > 20 || Math.Abs(x) < 20 && Math.Abs(z) < 20) continue;
            for (int attempt = 0; attempt < 20; attempt++)
            {
                int y = random.Next(12, 49), air = 0;
                bool valid = true;
                Point3 opening = default;
                for (int dz = -3; dz <= 3 && valid; dz++)
                for (int dx = -3; dx <= 3 && valid; dx++)
                for (int dy = -1; dy <= 5; dy++)
                {
                    var b = TerrainAt(x + dx, y + dy, z + dz);
                    if (Lava.Fluid(b) || b == BlockType.Bedrock) { valid = false; break; }
                    if (Math.Abs(dx) <= 2 && Math.Abs(dz) <= 2 && dy >= 0 && dy < 5 && b == BlockType.Air) air++;
                }
                if (!valid || air < 30 || !Blocks.IsSolid(TerrainAt(x, y - 2, z)) || !Blocks.IsSolid(TerrainAt(x, y + 6, z))) continue;
                bool accessible = false;
                for (int facing = 0; facing < 4; facing++)
                {
                    var d = World.FacingDirection(facing);
                    if (TerrainAt(x + d.X * 4, y, z + d.Z * 4) == BlockType.Air && TerrainAt(x + d.X * 4, y + 1, z + d.Z * 4) == BlockType.Air)
                    { opening = new(d.X * 3, 0, d.Z * 3); accessible = true; break; }
                }
                if (!accessible) continue;
                for (int dy = -1; dy <= 5; dy++)
                for (int dz = -3; dz <= 3; dz++)
                for (int dx = -3; dx <= 3; dx++)
                {
                    bool wall = dy == -1 || dy == 5 || Math.Abs(dx) == 3 || Math.Abs(dz) == 3;
                    bool door = dx == opening.X && dz == opening.Z && dy is 0 or 1;
                    var b = wall && !door ? (random.NextDouble() < .4 ? BlockType.MossyCobblestone : BlockType.Cobblestone) : BlockType.Air;
                    Write(x + dx, y + dy, z + dz, b);
                }
                int chests = random.Next(1, 4), offset = random.Next(4);
                for (int i = 0; i < chests; i++)
                {
                    Point3 p = new(x + DungeonCorners[(offset + i) % 4].X, y, z + DungeonCorners[(offset + i) % 4].Z);
                    var slots = new ItemStack[27];
                    int rolls = random.Next(4, 9);
                    uint occupied = 0;
                    for (int roll = 0; roll < rolls; roll++)
                    {
                        ItemId item = random.Next(11) switch
                        {
                            0 => Items.Armor(ArmorMaterial.Iron, (ArmorSlot)random.Next(4)),
                            1 => Items.IronIngot,
                            2 => Items.String,
                            3 => Items.Bread,
                            4 => Items.Potato,
                            5 => Items.Carrot,
                            6 => Items.Arrow,
                            7 => Items.Coal,
                            8 => Items.Apple,
                            9 => WildlifeContent.Nametag,
                            _ => Items.Stick
                        };
                        Guid instance = default;
                        if (Items.Get(item).Durability > 0)
                        {
                            BinaryPrimitives.WriteUInt64LittleEndian(equipmentId, Hash(seed, p.X, roll, p.Z));
                            BinaryPrimitives.WriteUInt64LittleEndian(equipmentId[8..], Hash(seed ^ 0x47554944, p.X, p.Y + roll, p.Z));
                            instance = new Guid(equipmentId);
                        }
                        int slot = terrain.GenerationVersion >= 4 ? DungeonGenerator.LootSlot(random, ref occupied) : roll;
                        slots[slot] = new(item, Items.StackLimit(item) == 1 ? 1 : random.Next(1, 6), instanceId: instance);
                    }
                    Write(p.X, p.Y, p.Z, BlockType.Chest);
                    if (ChunkGameplay.Owns(address, p)) _chests.Add(new(p, BlockType.Chest, slots));
                }
                break;
            }
        }
    }

    private void IndustrialDeposits()
    {
        // Feature owners and their PRNGs are independent from the original ore
        // sequence. Both sides of a chunk border evaluate the same footprints.
        for (long cz = address.Z - 1; cz <= address.Z + 1; cz++)
        for (long cx = address.X - 1; cx <= address.X + 1; cx++)
        {
            var copper = new Random(unchecked((int)Hash(seed ^ 0x434f5050, cx, 0, cz)));
            if (terrain.GenerationVersion < 6)
            for (int attempt = 0; attempt < 4; attempt++)
            {
                long x = cx * 16 + copper.Next(16), z = cz * 16 + copper.Next(16);
                int y = copper.Next(20, 63);
                int lean = copper.Next(2) == 0 ? -1 : 1;
                if (x + 3 < address.BlockX || x - 3 > address.BlockX + 15 || z + 3 < address.BlockZ || z - 3 > address.BlockZ + 15) continue;
                for (int step = -3; step <= 3; step++)
                for (int offset = -1; offset <= 1; offset++)
                {
                    var p = new Point3(x + step, y + offset, z + step * lean / 2);
                    if ((offset == 0 || Hash(seed ^ 0x43505253, p.X, p.Y, p.Z) % 3 != 0)
                        && ChunkGameplay.Owns(address, p) && At(p.X, p.Y, p.Z) == BlockType.Stone)
                        Write(p.X, p.Y, p.Z, BlockType.CopperOre);
                }
            }

            var clay = new Random(unchecked((int)Hash(seed ^ 0x434c4159, cx, 0, cz)));
            for (int attempt = 0; attempt < 4; attempt++)
            {
                long x = cx * 16 + clay.Next(16), z = cz * 16 + clay.Next(16);
                double angle = clay.NextDouble() * Math.PI;
                if (x + 6 < address.BlockX || x - 6 > address.BlockX + 15 || z + 6 < address.BlockZ || z - 6 > address.BlockZ + 15) continue;
                Column profile = Profile(x, z);
                var water = terrain.GenerationVersion >= 3 ? WaterProfile(x, z) : new WaterColumn(profile.Surface, profile.Bed, profile.Water, NaturalWater.None);
                if (!water.Wet || water.Level - water.Floor > 5 || !Water.IsWater(TerrainAt(x, water.Floor + 1, z, profile))) continue;
                bool river = water.Kind == NaturalWater.River;
                int y = water.Floor;
                // A tapered cluster of overlapping ellipsoids, as in Beta's
                // water-seeded clay blobs. Shore sand can be part of the same blob.
                for (int step = -4; step <= 4; step++)
                {
                    long bx = x + (long)Math.Round(Math.Cos(angle) * step), bz = z + (long)Math.Round(Math.Sin(angle) * step);
                    int radius = Math.Abs(step) < 3 ? 2 : 1;
                    for (int dz = -radius; dz <= radius; dz++)
                    for (int dx = -radius; dx <= radius; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        var p = new Point3(bx + dx, y + dy, bz + dz);
                        if (dx * dx + dz * dz + dy * dy * 2 > radius * radius || !ChunkGameplay.Owns(address, p)) continue;
                        BlockType b = At(p.X, p.Y, p.Z);
                        if (b == BlockType.Sand || river && b is (BlockType.Gravel or BlockType.Dirt) && Water.IsWater(At(p.X, p.Y + 1, p.Z)))
                            Write(p.X, p.Y, p.Z, BlockType.Clay);
                    }
                }
            }
        }
    }
}
