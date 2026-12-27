using System;
using System.Collections.Generic;
using System.Threading;
using MDSM.ContentModel;
using MDSM.Entities;
using MDSM.Persistence;

namespace MDSM.Worlds.Streaming;

// Coordinate-owned feature blueprints. Each request writes only its own 16x128x16
// array, evaluates the same neighboring anchors, and never edits another resident
// chunk. The bounded base-terrain halo is discarded when the worker completes.
internal sealed partial class InfiniteFeatures(
    BetaDensityGenerator terrain,
    int seed,
    ChunkAddress address,
    CancellationToken cancellation,
    Season? season = null,
    BetaDensityGenerator.FeatureScratch scratch = null)
{
    private readonly Dictionary<ChunkAddress, byte[]> _base = scratch?.Base ?? new();
    private readonly List<Point3> _leaves = scratch?.Leaves ?? new();
    private readonly List<BlockEntityState> _chests = scratch?.Chests ?? new();
    private readonly List<LocatedMob> _animals = scratch?.Animals ?? new();
    private readonly List<LocatedMob> _hostiles = scratch?.Hostiles ?? new();
    private static readonly ComposableChunkGenerator StructurePipeline =
        new ComposableChunkGenerator().Add(new Generation.Structures.OverworldStructureStage());
    private readonly Dictionary<(long X, long Z), Column> _profiles = scratch?.Profiles ?? new();
    private readonly Dictionary<(long X, long Z), int> _surfaces = scratch?.Surfaces ?? new();
    private readonly byte[] _chunkBiomes = scratch?.ChunkBiomes ?? new byte[256];
    private readonly Dictionary<(long X, long Z), Biome> _haloBiomes = scratch?.HaloBiomes ?? new();
    private readonly Dictionary<ChunkAddress, InfiniteCaves> _caves = scratch?.Caves ?? new();
    private readonly Dictionary<(long X, long Z), (long X, long Z, int Level, double Rx, double Rz, bool Valid)> _lakes = scratch?.Lakes ?? new();
    private readonly List<CellTimer> _caneTimers = scratch?.CaneTimers ?? new();
    private readonly Climate _climate = terrain.SurfaceClimate;
    private InfiniteWaterTerrain _water;
    private byte[] _blocks;
    private byte[] _boundary;
    private Generation.SubterraneanLavaGenerator.LavaPool[] _chunkLavaPools;
    private int _chunkLavaPoolCount = -1;

    private bool IsLavaPoolAt(long x, int y, long z)
    {
        if (y > 24 || y <= Generation.DeepUndergroundGenerator.BedrockFloorY + 6) return false;
        if (x >= address.BlockX && x < address.BlockX + 16 && z >= address.BlockZ && z < address.BlockZ + 16)
        {
            if (_chunkLavaPoolCount < 0)
            {
                Span<Generation.SubterraneanLavaGenerator.LavaPool> buf = stackalloc Generation.SubterraneanLavaGenerator.LavaPool[32];
                _chunkLavaPoolCount = Generation.SubterraneanLavaGenerator.CollectPoolsForBox(
                    seed, address.BlockX, 0, address.BlockZ, address.BlockX + 15, 24, address.BlockZ + 15, buf);
                if (_chunkLavaPoolCount > 0)
                    _chunkLavaPools = buf[.._chunkLavaPoolCount].ToArray();
            }
            return _chunkLavaPoolCount > 0 && Generation.SubterraneanLavaGenerator.IsInAnyPool(seed, _chunkLavaPools, x, y, z);
        }
        return Generation.SubterraneanLavaGenerator.IsInLavaPool(seed, x, y, z);
    }

    private InfiniteWaterTerrain WaterTerrain =>
        _water ??= new(seed, Surface, terrain.PlanSurface, Raw, terrain.WaterPlans, cancellation, _climate, terrain.BasinClimate, scratch);

    private static readonly Point3[] DungeonCorners = { new(-2, 0, -2), new(2, 0, 2), new(2, 0, -2), new(-2, 0, 2) };
    private static readonly Point3[] Cardinal4 = { new(1, 0, 0), new(-1, 0, 0), new(0, 0, 1), new(0, 0, -1) };
    private static readonly Point3[] Directions = { new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1) };

    // Forwarding helpers retained for backwards compatibility with existing callers.
    internal static ulong Hash(int seed, long x, long y, long z) => NoiseMath.Hash(seed, x, y, z);
    private static double Unit(ulong value) => NoiseMath.Unit(value);
    internal static double Noise(int seed, double x, double y, double z) => NoiseMath.Noise(seed, x, y, z);

    private Biome BiomeAt(long wx, long wz)
    {
        long lx = wx - address.BlockX, lz = wz - address.BlockZ;
        if ((ulong)lx < 16 && (ulong)lz < 16)
        {
            int idx = ((int)lz << 4) | (int)lx;
            byte cached = _chunkBiomes[idx];
            if (cached != 0) return (Biome)(cached - 1);
            Biome b = _climate.At(wx, wz);
            _chunkBiomes[idx] = (byte)((int)b + 1);
            return b;
        }
        if (_haloBiomes.TryGetValue((wx, wz), out var hb)) return hb;
        Biome computed = _climate.At(wx, wz);
        _haloBiomes.Add((wx, wz), computed);
        return computed;
    }

    private byte[] Base(ChunkAddress at)
    {
        if (!Coordinates.Valid(at.BlockX, at.BlockZ) || !Coordinates.Valid(at.BlockX + 15, at.BlockZ + 15))
        {
            if (_boundary == null) { _boundary = new byte[32768]; Array.Fill(_boundary, (byte)BlockType.Bedrock); }
            return _boundary;
        }
        if (!(_base.TryGetValue(at, out var blocks)))
        {
            blocks = terrain.TerrainForFeatures(at, cancellation);
            _base.Add(at, blocks);
        }
        return blocks;
    }

    private BlockType Raw(long x, int y, long z)
    {
        if (y < 0 || y >= 128) return BlockType.Air;
        return (BlockType)Base(ChunkAddress.At(x, z))[Coordinates.Index(Coordinates.Mod16(x), y, Coordinates.Mod16(z))];
    }

    private int Surface(long x, long z)
    {
        if (_surfaces.TryGetValue((x, z), out int cached)) return cached;
        var data = Base(ChunkAddress.At(x, z));
        int lx = Coordinates.Mod16(x), lz = Coordinates.Mod16(z), top = -1;
        for (int y = 127; y >= 0; y--)
            if (Blocks.IsSolid((BlockType)data[Coordinates.Index(lx, y, lz)])) { top = y; break; }
        _surfaces.Add((x, z), top);
        return top;
    }

    private bool Cave(long x, int y, long z)
    {
        if (terrain.GenerationVersion == 1)
            return y >= 5 && y <= 58 && Raw(x, y + 5, z) != BlockType.Air
                && Math.Abs(Noise(seed ^ 0x43415645, x / 24.0, y / 18.0, z / 24.0)) < .13
                && Math.Abs(Noise(seed ^ 0x54554e4c, x / 33.0, y / 21.0, z / 33.0)) < .16;
        if (y < (terrain.GenerationVersion >= 6 ? 0 : 1) || y > 119) return false;
        var at = ChunkAddress.At(x, z);
        if (!_caves.TryGetValue(at, out var caves))
        {
            caves = terrain.CavesForFeatures(at, (px, py, pz) => TerrainAt(px, py, pz, Profile(px, pz), false), cancellation);
            _caves.Add(at, caves);
        }
        return caves.Mask[Coordinates.Index(Coordinates.Mod16(x), y, Coordinates.Mod16(z))] != 0;
    }

    internal readonly record struct Column(int Surface, int Bed, int Water, double Edge, int Shore = -1);

    private Column Profile(long x, long z)
    {
        if (!_profiles.TryGetValue((x, z), out var column))
        {
            column = ComputeProfile(x, z);
            _profiles.Add((x, z), column);
        }
        return column;
    }

    private Column ComputeProfile(long x, long z)
    {
        int top = Surface(x, z);
        if (terrain.GenerationVersion >= 3 || top < 57 || top > 85) return new(top, top, -1, 0);
        Column? lake = LakeColumn(x, z, top);
        if (lake.HasValue) return lake.Value;
        // A 128-block anchor lattice owns ponds. Only the nearest anchors can
        // affect a column, so broad water features cost no world-sized masks.
        double influence = 0;
        long ax = Coordinates.FloorDiv(x, 128), az = Coordinates.FloorDiv(z, 128);
        for (long dz = az - 1; dz <= az + 1; dz++)
        for (long dx = ax - 1; dx <= ax + 1; dx++)
        {
            ulong h = Hash(seed ^ 0x504f4e44, dx, 0, dz);
            if (h % 100 >= 65) continue;
            long cx = dx * 128 + 32 + (long)(h >> 8 & 63), cz = dz * 128 + 32 + (long)(h >> 16 & 63);
            if (BiomeAt(cx, cz) == Biome.Desert && h % 7 != 0) continue;
            double rx = 8 + (h >> 24 & 7), rz = 7 + (h >> 32 & 7), xx = (x - cx) / rx, zz = (z - cz) / rz;
            double q = 1 - xx * xx - zz * zz + .17 * Noise(seed ^ 0x42414e4b, x / 8.0, 0, z / 8.0);
            if (q > influence) influence = q;
        }
        // Valley rivers follow a smooth, coordinate-continuous field. They use
        // one level and close naturally where the land is unsuitable.
        double river = Math.Abs(Noise(seed ^ 0x52495652, x / 180.0, 0, z / 180.0));
        if (top <= 71 && BiomeAt(x, z) != Biome.Desert) influence = Math.Max(influence, (.025 - river) * 15);
        if (influence <= 0) return new(top, top, -1, 0);
        int level = 63, depth = Math.Clamp((int)Math.Ceiling(influence * 4), 1, 5);
        if (top > level + 8 || top < level - 5) return new(top, top, -1, 0);
        return new(top, Math.Min(top, level - depth), level, influence);
    }

    private Column? LakeColumn(long x, long z, int top)
    {
        long ax = Coordinates.FloorDiv(x, 512), az = Coordinates.FloorDiv(z, 512);
        for (long sz = az - 1; sz <= az + 1; sz++)
        for (long sx = ax - 1; sx <= ax + 1; sx++)
        {
            ulong h = Hash(seed ^ 0x4c414b45, sx, 0, sz);
            if (h % 100 >= 55) continue;
            long cx = sx * 512 + 128 + (long)(h >> 8 & 255), cz = sz * 512 + 128 + (long)(h >> 16 & 255);
            double rx = 42 + (h >> 24 & 15), rz = 35 + (h >> 32 & 31);
            if (Math.Abs(x - cx) > rx * 1.4 || Math.Abs(z - cz) > rz * 1.4) continue;
            if (!_lakes.TryGetValue((sx, sz), out var plan))
            {
                int level = Surface(cx, cz) - 2, min = 128, max = 0;
                for (int i = 0; i < 8; i++)
                {
                    double angle = i * Math.PI / 4;
                    int y = Surface(cx + (long)(Math.Cos(angle) * rx), cz + (long)(Math.Sin(angle) * rz));
                    min = Math.Min(min, y);
                    max = Math.Max(max, y);
                }
                bool valid = level is >= 63 and <= 82 && max - min <= 18 && BiomeAt(cx, cz) != Biome.Desert && (Math.Abs(cx) > 100 || Math.Abs(cz) > 100);
                plan = (cx, cz, level, rx, rz, valid);
                _lakes.Add((sx, sz), plan);
            }
            if (!plan.Valid) continue;
            double dx = (x - plan.X) / plan.Rx, dz = (z - plan.Z) / plan.Rz;
            double q = 1 - dx * dx - dz * dz + .22 * Noise(seed ^ 0x53484f52, x / 25.0, 0, z / 25.0) + .12 * Noise(seed ^ 0x42415953, x / 47.0, 0, z / 47.0);
            if (q < -.35) continue;
            if (q <= .08)
            {
                double t = Math.Clamp((q + .35) / .43, 0, 1);
                t = t * t * (3 - 2 * t);
                int shore = (int)Math.Round(top * (1 - t) + (plan.Level + 1) * t);
                return new(top, Math.Min(top, shore), -1, q, Math.Min(top, shore));
            }
            int depth = 1 + (int)Math.Round(Math.Min(1, q) * 9);
            return new(top, Math.Min(top, plan.Level - depth), plan.Level, q);
        }
        return null;
    }

    private BlockType TerrainAt(long x, int y, long z, Column column, bool carve = true)
    {
        if (y < 0 || y >= 128) return BlockType.Air;
        BlockType original = Raw(x, y, z);
        if (y == 0) return terrain.GenerationVersion < 6 ? BlockType.Bedrock : (Blocks.IsSolid(original) ? original : BlockType.Stone);
        if (terrain.GenerationVersion >= 3)
        {
            BlockType shaped = WaterTerrain.At(x, y, z, original, column.Surface);
            if (carve && shaped is (BlockType.Stone or BlockType.Dirt or BlockType.Grass) && Cave(x, y, z))
                return terrain.GenerationVersion >= 6
                    ? (IsLavaPoolAt(x, y, z) ? BlockType.LavaSource : BlockType.Air)
                    : (y < 10 ? BlockType.LavaSource : BlockType.Air);
            return shaped;
        }
        if (column.Shore >= 0)
        {
            if (y > column.Shore && y <= column.Surface) return BlockType.Air;
            if (y == column.Shore && Blocks.IsSolid(original)) return Hash(seed, x, 0, z) % 3 == 0 ? BlockType.Sand : BlockType.Gravel;
        }
        if (column.Water >= 0)
        {
            if (y > column.Bed && y <= column.Surface) return y <= column.Water ? BlockType.WaterSource : BlockType.Air;
            if (y > column.Surface && y <= column.Water) return BlockType.WaterSource;
            if (y == column.Bed && Blocks.IsSolid(original)) return (Hash(seed, x, 0, z) % 5) switch { 0 => BlockType.Sand, 1 => BlockType.Dirt, _ => BlockType.Gravel };
        }
        if (carve && original is BlockType.Stone or BlockType.Dirt or BlockType.Grass && Cave(x, y, z)) return y < 10 ? BlockType.LavaSource : BlockType.Air;
        if (y <= column.Surface && y > column.Surface - 3 && (original is BlockType.Grass or BlockType.Dirt) && BiomeAt(x, z) == Biome.Desert) return BlockType.Sand;
        return original;
    }

    private BlockType TerrainAt(long x, int y, long z) => TerrainAt(x, y, z, Profile(x, z));
    internal WaterColumn WaterProfile(long x, long z) => WaterTerrain.Column(x, z);

    private BlockType ReadCell(PaletteChunk data, long wx, int wy, long wz)
    {
        if (wy < 0 || wy >= 128) return BlockType.Air;
        long lx = wx - address.BlockX, lz = wz - address.BlockZ;
        if ((ulong)lx < 16 && (ulong)lz < 16)
        {
            int idx = Coordinates.Index((int)lx, wy, (int)lz);
            return data != null ? data.TypeAt(idx) : (BlockType)_blocks[idx];
        }
        if (wy > BetaDensityGenerator.SeaLevel && wy > Surface(wx, wz)) return BlockType.Air;
        return TerrainAt(wx, wy, wz);
    }

    private void WriteCell(ref PaletteChunk data, long wx, int wy, long wz, BlockType block)
    {
        if (wy <= 0 || wy >= 128) return;
        long lx = wx - address.BlockX, lz = wz - address.BlockZ;
        if ((ulong)lx >= 16 || (ulong)lz >= 16) return;
        int idx = Coordinates.Index((int)lx, wy, (int)lz);
        if ((uint)block >= 242) data ??= PaletteChunk.FromLegacy(_blocks);
        if (data != null) data[idx] = BlockStates.Default(block);
        else _blocks[idx] = (byte)block;
    }

    private BlockType At(long x, int y, long z)
    {
        if (y < 0 || y >= 128) return BlockType.Air;
        if (ChunkAddress.At(x, z) == address)
            return (BlockType)_blocks[Coordinates.Index(Coordinates.Mod16(x), y, Coordinates.Mod16(z))];
        return TerrainAt(x, y, z);
    }

    private void Write(long x, int y, long z, BlockType block)
    {
        if (y > 0 && y < 128 && ChunkAddress.At(x, z) == address)
            _blocks[Coordinates.Index(Coordinates.Mod16(x), y, Coordinates.Mod16(z))] = (byte)block;
    }

    internal ChunkSnapshot Generate()
    {
        GenerateTerrain();
        DepositsAndOres();
        IndustrialDeposits();
        Dungeons();
        PaletteChunk treeData = TreesAndPlants();
        var crops = terrain.GenerationVersion >= 4 ? ShoreCrops(ref treeData) : Array.Empty<CropState>();
        Animals(treeData);
        // Exact support safeguard after every feature pass. Fill only cavities
        // directly below generated gravity blocks; never create initial falls.
        if (treeData != null)
        {
            for (int sec = 0; sec < treeData.SectionCount; sec++)
            {
                var section = treeData.Section(sec);
                if (section.BitsPerCell == 0)
                {
                    BlockType u = section.TypeAt(0);
                    if (u != BlockType.Grass && !Blocks.Falls(u)) continue;
                }
                int yStart = Math.Max(1, sec * 16), yEnd = Math.Min(128, (sec + 1) * 16);
                for (int y = yStart; y < yEnd; y++)
                for (int z = 0; z < 16; z++)
                for (int x = 0; x < 16; x++)
                {
                    int index = Coordinates.Index(x, y, z);
                    BlockType cur = treeData.TypeAt(index);
                    if (Blocks.Falls(cur) && !Blocks.IsSolid(treeData.TypeAt(Coordinates.Index(x, y - 1, z))))
                        treeData[index] = BlockStates.Default(BlockType.Dirt);
                    else if (cur == BlockType.Grass && y < 127 && Blocks.IsOpaque(treeData.TypeAt(Coordinates.Index(x, y + 1, z))))
                        treeData[index] = BlockStates.Default(BlockType.Dirt);
                }
            }
        }
        else
        {
            for (int z = 0; z < 16; z++)
            for (int x = 0; x < 16; x++)
            {
                int topY = Math.Min(127, Surface(address.BlockX + x, address.BlockZ + z) + 4);
                for (int y = 1; y <= topY; y++)
                {
                    int index = Coordinates.Index(x, y, z);
                    BlockType cur = (BlockType)_blocks[index];
                    if (Blocks.Falls(cur) && !Blocks.IsSolid((BlockType)_blocks[Coordinates.Index(x, y - 1, z)]))
                        _blocks[index] = (byte)BlockType.Dirt;
                    else if (cur == BlockType.Grass && y < 127 && Blocks.IsOpaque((BlockType)_blocks[Coordinates.Index(x, y + 1, z)]))
                        _blocks[index] = (byte)BlockType.Dirt;
                }
            }
        }
        _caneTimers.Clear();
        if (terrain.GenerationVersion >= 5) Sugarcane(_caneTimers, ref treeData);
        if (terrain.GenerationVersion >= 5) DesertFlora(ref treeData, _caneTimers);
        CherryBlossoms(ref treeData);
        if (terrain.GenerationVersion >= 5)
        {
            var planContext = new Generation.Structures.StructurePlanContext(seed, terrain, _climate, WaterProfile);
            var stageData = new Generation.Structures.StructureStageData(planContext, _leaves, _chests, _animals, _hostiles, _caneTimers, crops);
            var genContext = new GenerationContext(seed, address, DimensionConfig.Overworld, cancellation)
            {
                Blocks = _blocks,
                StateData = treeData,
                StructureData = stageData
            };
            StructurePipeline.Run(genContext);
            treeData = genContext.StateData;
            crops = stageData.Crops;
        }
        // Freeze snowy water stays unchanged; also note GenerateTerrain runs before TreesAndPlants.
        if (terrain.GenerationVersion >= 6)
        {
            // Restore seamless solid Stone at y=124..127 if post-terrain features touched the base of an upper Alpine peak.
            for (int z = 0; z < 16; z++)
            for (int x = 0; x < 16; x++)
            {
                long wx = address.BlockX + x, wz = address.BlockZ + z;
                if (Generation.AlpineMountainGenerator.MountainMask(_climate, wx, wz) <= 0.001) continue;
                int peakY = (int)Math.Round(Generation.AlpineMountainGenerator.ComputePeakHeight(seed, _climate, wx, wz));
                if (peakY < 127) continue;
                int stoneHandle = BlockStates.Default(BlockType.Stone);
                for (int sy = 124; sy <= 127; sy++)
                {
                    int topIdx = Coordinates.Index(x, sy, z);
                    if (treeData != null)
                        treeData[topIdx] = stoneHandle;
                    else
                        _blocks[topIdx] = (byte)BlockType.Stone;
                }
            }
        }
        FreezeSnowyWater(ref treeData);
        var metadata = new ChunkGameplay
        {
            Vegetation = new(_leaves.ToArray(), Array.Empty<CellTimer>(), _caneTimers.ToArray()),
            Containers = _chests.ToArray(),
            Passive = _animals.ToArray(),
            Hostile = _hostiles.ToArray(),
            Crops = crops
        };
        return new(address, terrain.GenerationVersion, _blocks, Metadata: ChunkGameplay.Encode(metadata), StateData: treeData, DecodedMetadata: metadata);
    }

    // Same production pipeline, exposed before decoration for deterministic
    // diagnostics that distinguish density voids from actual cave carving.
    internal byte[] GenerateTerrain(bool carve = true)
    {
        _blocks = (byte[])Base(address).Clone();
        for (int z = 0; z < 16; z++)
        for (int x = 0; x < 16; x++)
        {
            cancellation.ThrowIfCancellationRequested();
            long wx = address.BlockX + x, wz = address.BlockZ + z;
            Column column = Profile(wx, wz);
            for (int y = terrain.GenerationVersion >= 6 ? 0 : 1; y < 128; y++)
                _blocks[Coordinates.Index(x, y, z)] = (byte)TerrainAt(wx, y, wz, column, carve);
            // Only remove stray Dirt sandwiched directly beneath Stone (never strip normal Grass -> Dirt -> Stone hill caps).
            for (int y = 126; y >= 1; y--)
            {
                int idx = Coordinates.Index(x, y, z);
                if (_blocks[idx] == (byte)BlockType.Dirt && _blocks[Coordinates.Index(x, y + 1, z)] == (byte)BlockType.Stone)
                    _blocks[idx] = (byte)BlockType.Stone;
            }
            // Keep y=124..127 seam as solid Stone wherever an Alpine mountain rises into cy >= 8.
            if (terrain.GenerationVersion >= 6 && Generation.AlpineMountainGenerator.MountainMask(_climate, wx, wz) > 0.001)
            {
                int peakY = (int)Math.Round(Generation.AlpineMountainGenerator.ComputePeakHeight(seed, _climate, wx, wz));
                if (peakY >= 127)
                {
                    for (int sy = 124; sy <= 127; sy++)
                        _blocks[Coordinates.Index(x, sy, z)] = (byte)BlockType.Stone;
                }
            }
        }
        if (carve && terrain.GenerationVersion >= 6)
        {
            bool IsStoneCell(long sx, int sy, long sz) => sy >= 0 && sy < 128 && (ChunkAddress.At(sx, sz) == address
                ? _blocks[Coordinates.Index(Coordinates.Mod16(sx), sy, Coordinates.Mod16(sz))] == (byte)BlockType.Stone
                : Raw(sx, sy, sz) == BlockType.Stone && !Cave(sx, sy, sz));
            for (int y = 2; y <= 20; y++)
            for (int z = 0; z < 16; z++)
            for (int x = 0; x < 16; x++)
            {
                long wx = address.BlockX + x, wz = address.BlockZ + z;
                if (!Generation.SubterraneanLavaGenerator.IsWallSpringCandidate(seed, wx, y, wz)) continue;
                int idx = Coordinates.Index(x, y, z);
                if (_blocks[idx] != (byte)BlockType.Stone || !IsStoneCell(wx, y + 1, wz)) continue;
                if ((Cave(wx + 1, y, wz) && Cave(wx + 1, y - 1, wz))
                    || (Cave(wx - 1, y, wz) && Cave(wx - 1, y - 1, wz))
                    || (Cave(wx, y, wz + 1) && Cave(wx, y - 1, wz + 1))
                    || (Cave(wx, y, wz - 1) && Cave(wx, y - 1, wz - 1)))
                    _blocks[idx] = (byte)BlockType.LavaSource;
            }
        }
        return _blocks;
    }
}
