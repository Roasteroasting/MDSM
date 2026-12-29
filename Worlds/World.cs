using System;
using Microsoft.Xna.Framework;
using MDSM.Audio;

namespace MDSM.Worlds;

public sealed partial class World : IVoxelVolume
{
    private DimensionConfig _config = DimensionConfig.Overworld;
    public DimensionConfig Config
    {
        get => _config;
        internal set => _config = value ?? DimensionConfig.Overworld;
    }
    public MDSM.ContentModel.ContentKey Dimension
    {
        get => _config.Id;
        internal set => _config = !IsInfinite && value == DimensionConfig.OverworldId
            ? DimensionConfig.LegacyOverworld
            : DimensionRegistry.TryGet(value, out var cfg) ? cfg : _config with { Id = value };
    }
    public WorldVerticalBounds VerticalBounds => _config.Bounds;
    public int MinY => _config.Bounds.MinY;
    public int MaxY => _config.Bounds.MaxY;
    public const int Height = 128;
    public WorldSize Size { get; }
    public bool IsInfinite=>Size==WorldSize.Infinite;
    public int Width => Size.Width();
    public int Depth => Width;
    public int ChunksX => Width / Chunk.Size;
    public int ChunksZ => Depth / Chunk.Size;
    public int ChunkCount => IsInfinite?_resident.Count:ChunksX * ChunksZ;
    public int BlockCount => Width * Height * Depth;
    public const int DefaultSeed = 173;

    private readonly Chunk[] _chunks;
    public ReadOnlySpan<Chunk> Chunks => IsInfinite?EnsureResidentArray():_chunks;
    public int Seed { get; }
    public int Revision { get; private set; }
    internal event Action<Point3> MeshGeometryChanged;
    internal event Action<Point3> BlockStateChanged;
    internal void NotifyBlockStateChanged(Point3 cell) => BlockStateChanged?.Invoke(cell);
    internal SoundEvents Sounds { get; set; }
    public FluidSimulation Fluids { get; }
    public FluidSimulation LavaFlow { get; }
    public FallingBlockSimulation Gravity { get; }
    public BlockEntities Containers { get; }
    public TeleporterRegistry Teleporters { get; } = new();
    public ElectricalNetwork Electricity { get; }
    public HouseholdPower Household {get;}
    public IndustrialStructures Industry {get;}
    public VegetationSimulation Vegetation { get; }
    public GrassSimulation Grass { get; }
    public WorldTime Time { get; } = new();
    public BlockLighting Lighting { get; }
    public BlockParticles Particles { get; }
    public WaterSplashes WaterSplashes { get; } = new();
    public Climate Climate {get;}
    public Weather Weather {get;}
    public FireSimulation Fire {get;}
    public MDSM.Core.GameMode? SavedGameMode { get; internal set; } = MDSM.Core.GameMode.Survival;
    public MDSM.Core.Difficulty SavedDifficulty { get; internal set; } = MDSM.Core.Difficulty.Normal;
    public SeasonManager Seasons { get; private set; }
    internal ShelterCache Shelters { get; }
    private void BindSeasons(SeasonsMode mode)
    {
        Seasons = new(mode);
        Time.ActiveSeason = Seasons.Profile;
        Seasons.Changed += p => Time.ActiveSeason = p;
    }
    internal void RestoreSeasons(SeasonsMode mode)=>BindSeasons(mode);
    internal bool WinterCrop(Point3 crop)=>Seasons.Winter && !Shelters.ShelteredCrop(crop);
    public bool AllowCheats { get; internal set; } = true; // Legacy worlds/test fixtures retain command access.
    public WaterFeatureCounts GeneratedWaterFeatures { get; private set; }
    public OreGenerationStats GeneratedOres { get; private set; }
    public System.Collections.Generic.IReadOnlyList<Point3> GeneratedDungeons {get;private set;}=Array.Empty<Point3>();
    public System.Collections.Generic.IReadOnlyList<NaturalLake> GeneratedLakes { get; private set; } = Array.Empty<NaturalLake>();
    public Vector3 Spawn => IsInfinite?LocalPosition(InfiniteSpawn):new(Width / 2f + 0.5f, SurfaceY(Width / 2, Depth / 2) + 1.01f, Depth / 2f + 0.5f);

    public World(int seed = DefaultSeed, WorldSize size = WorldSize.Normal) : this(seed, size, true) { }

    // Loading and test fixtures fill empty storage directly without generating terrain.
    internal World(int seed, bool generateTerrain) : this(seed, WorldSize.Normal, generateTerrain) { }

    // Lightweight read-only world shell used exclusively by World.MeshSnapshot on worker threads.
    // Skips gameplay-only simulation subsystems that meshing and lighting never touch.
    private World(int seed, Climate sourceClimate)
    {
        Seed = seed;
        Size = WorldSize.Infinite;
        _chunks = Array.Empty<Chunk>();
        _resident = new(9);
        Climate = new(seed) { VariedGeneration = sourceClimate.VariedGeneration, NoiseBiomes = sourceClimate.NoiseBiomes };
        Fire = new(this);
        Lighting = new BlockLighting(this);
        Containers = new BlockEntities(this);
        Electricity = new(this);
        Household = new(this);
        Industry = new(this);
    }
    internal World(int seed, WorldSize size, bool generateTerrain, SeasonsMode seasons=SeasonsMode.Off)
    {
        Seed = seed;
        _resident = new();
        _sleeping = new();
        _changingGeometry = new();
        Particles = new();
        Torches = new();
        CaveOreSites = new();
        CaveSystemSites = new();
        BindSeasons(seasons);Shelters=new(this);Climate=new(seed);Weather=new(this);Fire=new(this);
        Lighting = new BlockLighting(this);
        Farming=new FarmingSimulation(this);
        Vegetation=new VegetationSimulation(this);
        Grass=new GrassSimulation(this);
        Containers=new BlockEntities(this);
        Electricity=new(this);Household=new(this);Industry=new(this);
        Fluids = new FluidSimulation(this);
        LavaFlow=new FluidSimulation(this,true);
        Gravity = new FallingBlockSimulation(this);
        Size = size;
        _config = size == WorldSize.Infinite ? DimensionConfig.Overworld : DimensionConfig.LegacyOverworld;
        if(IsInfinite)
        {
            Heightmaps = new ColumnHeightmapCache();
            if(generateTerrain)throw new InvalidOperationException("Infinite terrain must be requested through the chunk lifecycle.");
            _chunks=Array.Empty<Chunk>();return;
        }
        _ = size.Width(); // Validate before allocating storage.
        _chunks = new Chunk[ChunkCount];
        for (int z = 0; z < ChunksZ; z++)
        for (int x = 0; x < ChunksX; x++)
            _chunks[z * ChunksX + x] = new Chunk(x, z);

        if (generateTerrain)
        {
            new TerrainGenerator(seed).Generate(this);
            new WorldDecorator(seed).Decorate(this);
        }
    }

    // Explicit new-world pipeline. Base-terrain fixtures and deserialization never add lakes.
    public static World CreateNew(int seed, WorldSize size = WorldSize.Normal, Action<string> progress = null, SeasonsMode seasons=SeasonsMode.Off)
    {
        progress?.Invoke("ALLOCATING WORLD");
        var world = new World(seed, size, false,seasons);
        world.Climate.VariedGeneration=true;
        world.Climate.NoiseBiomes=true;
        world.SavedGameMode=MDSM.Core.GameMode.Survival;
        world.AllowCheats=false;
        progress?.Invoke("GENERATING TERRAIN");
        new TerrainGenerator(seed,true,world.Width).Generate(world);
        progress?.Invoke("CARVING PONDS, RIVERS AND LAKES");
        var water = new LakeGenerator(seed); water.Generate(world); world.GeneratedWaterFeatures = water.Counts;
        world.GeneratedLakes = new System.Collections.Generic.List<NaturalLake>(water.Lakes);
        progress?.Invoke("CARVING CAVES AND LAVA POOLS");
        world.GeneratedCaves=CaveGenerator.Generate(world,water.Footprints);
        progress?.Invoke("BUILDING CAVE DUNGEONS");
        world.GeneratedDungeons=DungeonGenerator.Generate(world);
        progress?.Invoke("PLACING TREES AND VEGETATION");
        new WorldDecorator(seed).Decorate(world);
        DesertVegetation.Generate(world);
        world.Climate.SnowCover(world);
        world.GenerateShoreCrops(water.PondFootprints);
        progress?.Invoke("PLACING COAL, IRON AND DIAMONDS");
        UndergroundDeposits.Generate(world);
        world.GeneratedOres=OreGenerator.Generate(world);
        world.GeneratedCaves=world.GeneratedCaves with {ExposedOres=CaveGenerator.ExposedOres(world)};
        progress?.Invoke("INITIALIZING WATER");
        world.Fluids.Initialize();
        world.LavaFlow.Initialize();
        return world;
    }

    private void GenerateShoreCrops(System.Collections.Generic.IReadOnlyList<Rectangle> ponds)
    {
        var random=new Random(unchecked(Seed^0x43524f50));
        var crops=new System.Collections.Generic.List<CropState>();
        foreach(var pond in ponds)
        {
            if(random.Next(4)!=0)continue;
            for(int attempt=0;attempt<pond.Width*pond.Height;attempt++)
            {
                int x=random.Next(pond.Left+2,pond.Right-2),z=random.Next(pond.Top+2,pond.Bottom-2);
                int y=SurfaceY(x,z);
                if(GetBlock(x,y,z) is not (BlockType.Sand or BlockType.Grass or BlockType.Dirt) || GetBlock(x,y+1,z)!=BlockType.Air)continue;
                if(Climate.At(x,z)!=Biome.Temperate || !Farming.Hydrated(new(x,y,z),2))continue;
                if(ShoreCropPatch.TryPlant(new(x,y,z),random,Climate.At,SurfaceY,GetBlock,SetGeneratedBlock,cell=>Farming.Hydrated(cell,2),crops))break;
            }
        }
        Farming.Restore(crops.ToArray());
    }

    public Chunk GetChunk(long x, long z)
    {
        if(IsInfinite)return _resident.TryGetValue(new(x,z),out var loaded)?loaded:throw new InvalidOperationException("Chunk is not resident.");
        if (x<0 || x>=ChunksX || z<0 || z>=ChunksZ)
            throw new ArgumentOutOfRangeException(nameof(x), "Chunk coordinates must be inside this world.");
        return _chunks[checked((int)(z * ChunksX + x))];
    }

    public int SurfaceY(long x, long z)
    {
        if(IsInfinite)
        {
            if(Heightmaps!=null && Heightmaps.TryGet(Streaming.ChunkAddress.At(x,z), out var hm))
            {
                int hy = hm.SolidY(Streaming.Coordinates.Mod(x,16),Streaming.Coordinates.Mod(z,16));
                if(hy >= Height) return hy;
            }
            if(TryGetChunkAt(x,z,out var loaded))return loaded.SurfaceY(Streaming.Coordinates.Mod(x,16),Streaming.Coordinates.Mod(z,16));
            if(Heightmaps!=null && ChunkLifecycle?.Generator is Streaming.BetaDensityGenerator gen)
                return Heightmaps.GetOrCompute(Streaming.ChunkAddress.At(x,z),gen).SolidY(Streaming.Coordinates.Mod(x,16),Streaming.Coordinates.Mod(z,16));
            return -1;
        }
        if (x<0 || x>=Width || z<0 || z>=Depth)
            return -1;
        return GetChunk(x / Chunk.Size, z / Chunk.Size).SurfaceY((int)(x % Chunk.Size), (int)(z % Chunk.Size));
    }

    public bool Contains(long x, int y, long z) =>
        y>=MinY && y<MaxY && (IsInfinite?Streaming.Coordinates.Valid(x,z):x>=0 && x<Width && z>=0 && z<Depth);

    public int GetStateHandle(long x, int y, long z) => StateHandle(new Point3(x, y, z));

    public bool TryGetSection(Streaming.SectionCoord coord, out MDSM.ContentModel.PaletteSection section)
    {
        if (IsInfinite)
        {
            if (_residentSections.TryGetValue(coord, out var cubic))
            {
                section = cubic.Storage;
                return true;
            }
            section = null;
            return false;
        }
        if (!TryGetChunkAt(coord.BlockX, coord.BlockZ, out var chunk))
        {
            section = null;
            return false;
        }
        return chunk.Storage.TryGetSection(coord.Y, out section);
    }

    public BlockType GetBlock(long x, int y, long z)
    {
        if(!Contains(x,y,z))return BlockType.Air;
        if(IsInfinite)
            return _residentSections.TryGetValue(Streaming.SectionCoord.At(x,y,z), out var sec)
                ? sec.GetBlock(Streaming.Coordinates.Mod16(x), y & 15, Streaming.Coordinates.Mod16(z))
                : BlockType.Bedrock;
        return _chunks[checked((int)((z / Chunk.Size) * ChunksX + x / Chunk.Size))].GetBlock((int)(x % Chunk.Size),y,(int)(z % Chunk.Size));
    }

    public bool IsSolid(long x, int y, long z) => Blocks.IsSolid(GetBlock(x, y, z));

    public bool SetBlock(long x, int y, long z, BlockType block)
        => ChangeWithSupportDrops(new(x,y,z),block,LiveDrops,0,false,false);

    internal bool FillBox(Point3 min, Point3 max, BlockType block, out int changedCount, out string error)
    {
        changedCount = 0;
        error = null;
        if (!Blocks.IsDefined(block)) { error = "Unknown block type."; return false; }
        long minX = Math.Min(min.X, max.X), maxX = Math.Max(min.X, max.X);
        int minY = Math.Min(min.Y, max.Y), maxY = Math.Max(min.Y, max.Y);
        long minZ = Math.Min(min.Z, max.Z), maxZ = Math.Max(min.Z, max.Z);
        if (minY < MinY || maxY >= MaxY || !Contains(minX, minY, minZ) || !Contains(maxX, maxY, maxZ))
        {
            error = $"Fill box out of world bounds (Y must be {MinY}..{MaxY - 1}).";
            return false;
        }
        long sx = maxX - minX + 1, sy = maxY - minY + 1, sz = maxZ - minZ + 1;
        const long maxVolume = 65_536;
        if (sx > maxVolume || sy > maxVolume || sz > maxVolume || sx * sy > maxVolume || (sx * sy) * sz > maxVolume)
        {
            error = $"Fill box too large (max {maxVolume:N0} blocks).";
            return false;
        }
        if (IsInfinite)
        {
            long scx0 = Streaming.Coordinates.FloorDiv16(minX), scx1 = Streaming.Coordinates.FloorDiv16(maxX);
            int scy0 = minY >> 4, scy1 = maxY >> 4;
            long scz0 = Streaming.Coordinates.FloorDiv16(minZ), scz1 = Streaming.Coordinates.FloorDiv16(maxZ);
            for (int cy = scy0; cy <= scy1; cy++)
            for (long cz = scz0; cz <= scz1; cz++)
            for (long cx = scx0; cx <= scx1; cx++)
                if (!_residentSections.ContainsKey(new Streaming.SectionCoord(cx, cy, cz)))
                {
                    error = $"Section ({cx}, {cy}, {cz}) is not loaded.";
                    return false;
                }
        }
        bool prevSound = Sounds?.Suppressed ?? false;
        bool prevPart = Particles?.Suppressed ?? false;
        bool prevDrops = SuppressSupportDrops;
        if (Sounds != null) Sounds.Suppressed = true;
        if (Particles != null) Particles.Suppressed = true;
        SuppressSupportDrops = true;
        try
        {
            if (IsInfinite)
            {
                int handle = MDSM.ContentModel.BlockStates.Default(block);
                var dirtySections = new System.Collections.Generic.HashSet<Streaming.SectionCoord>();
                var dirtyChunks = new System.Collections.Generic.HashSet<Streaming.ChunkAddress>();
                bool isFluid = Water.IsWater(block) || Lava.IsLava(block);
                for (int y = minY; y <= maxY; y++)
                {
                    int cy = y >> 4, ly = y & 15;
                    for (long z = minZ; z <= maxZ; z++)
                    {
                        long cz = Streaming.Coordinates.FloorDiv16(z);
                        int lz = Streaming.Coordinates.Mod16(z);
                        for (long x = minX; x <= maxX; x++)
                        {
                            long cx = Streaming.Coordinates.FloorDiv16(x);
                            int lx = Streaming.Coordinates.Mod16(x);
                            var sc = new Streaming.SectionCoord(cx, cy, cz);
                            var sec = _residentSections[sc];
                            BlockType prev = sec.GetBlock(lx, ly, lz);
                            if (prev == block) continue;
                            sec.SetStateHandle(lx, ly, lz, handle);
                            Point3 cell = new(x, y, z);
                            if (y >= 0 && y < Height && TryGetChunkAt(x, z, out var colChunk))
                            {
                                colChunk.SyncCellMetadata(lx, y, lz, prev, block);
                                dirtyChunks.Add(new(cx, cz));
                            }
                            if (Water.IsWater(prev) || Lava.IsLava(prev) || isFluid)
                                sec.MarkWaterDirty();
                            Containers.Changed(cell, block);
                            Fire.Changed(cell, prev, block);
                            if (WoodContent.IsSign(prev) && block != prev) Signs.Remove(cell);
                            if (prev == BlockType.Torch) Torches.Remove(cell);
                            if (block == BlockType.Torch) { Torches.Add(cell); Structures.TryAdd(cell, new(cell, 0, false, new(0, -1, 0))); }
                            if (prev != block && Blocks.HasPlacementOrientation(prev)) Structures.Remove(cell);
                            Heightmaps?.NotifyBlockChanged(cell, block, this);
                            Fluids.Changed(cell, block);
                            LavaFlow.Changed(cell, block);
                            dirtySections.Add(sc);
                            changedCount++;
                        }
                    }
                }
                if (changedCount > 0)
                {
                    foreach (var sc in dirtySections)
                    {
                        MarkSectionDirty(sc);
                        MarkSectionDirty(new(sc.X - 1, sc.Y, sc.Z));
                        MarkSectionDirty(new(sc.X + 1, sc.Y, sc.Z));
                        MarkSectionDirty(new(sc.X, sc.Y - 1, sc.Z));
                        MarkSectionDirty(new(sc.X, sc.Y + 1, sc.Z));
                        MarkSectionDirty(new(sc.X, sc.Y, sc.Z - 1));
                        MarkSectionDirty(new(sc.X, sc.Y, sc.Z + 1));
                        MarkStreamedDirty(sc);
                        Lighting.InvalidateSection(sc);
                    }
                    foreach (var addr in dirtyChunks)
                    {
                        MarkStreamedDirty(addr.X, addr.Z);
                        if (TryGetChunkAt(addr.BlockX, addr.BlockZ, out var c)) { c.MarkDirty(); c.MarkWaterDirty(); }
                        Shelters.Invalidate(addr);
                    }
                    Lighting.TowerTerrainChanged();
                    Revision++;
                }
            }
            else
            {
                for (int y = minY; y <= maxY; y++)
                for (long z = minZ; z <= maxZ; z++)
                for (long x = minX; x <= maxX; x++)
                    if (SetBlockCore(x, y, z, block)) changedCount++;
            }
            return true;
        }
        finally
        {
            if (Sounds != null) Sounds.Suppressed = prevSound;
            if (Particles != null) Particles.Suppressed = prevPart;
            SuppressSupportDrops = prevDrops;
        }
    }

    private bool SetBlockCore(long x,int y,long z,BlockType block)
    {
        if (!Contains(x, y, z) || IsInfinite && !IsLoaded(new Point3(x,y,z)) || !Blocks.IsDefined(block)
            || !_plantEdit && block==BlockType.DoubleTallGrassLower && (!Contains(x,y+1,z) || GetBlock(x,y+1,z)!=BlockType.Air || GetBlock(x,y-1,z)!=BlockType.Grass)
            || !_plantEdit && block==BlockType.DoubleTallGrassUpper && GetBlock(x,y-1,z)!=BlockType.DoubleTallGrassLower
            || WoodContent.IsSapling(block) && !Vegetation.CanPlant
            || block==BlockType.Fire && !Fire.CanAdd
            || block==BlockType.Cactus && !CanCactus(new(x,y,z))
            || !CanDetailChange(new(x,y,z),GetBlock(x,y,z),block)
            || GetBlock(x, y, z) == block || !Containers.CanChange(new Point3(x,y,z),block))
            return false;

        long chunkX = Streaming.Coordinates.FloorDiv(x,Chunk.Size), chunkZ = Streaming.Coordinates.FloorDiv(z,Chunk.Size);
        int localX = Streaming.Coordinates.Mod(x,Chunk.Size), localZ = Streaming.Coordinates.Mod(z,Chunk.Size);
        Point3 changedCell=new(x,y,z);
        BlockType previous;
        Point3? glassPartner=null;
        using var oldGeometry=PreserveGeometry(changedCell);
        Chunk chunk = null;
        CubicSection section = null;
        if (IsInfinite)
        {
            var sc = Streaming.SectionCoord.At(x, y, z);
            section = _residentSections[sc];
            int ly = y & 15;
            previous = section.GetBlock(localX, ly, localZ);
            glassPartner = previous == GlassConstruction.Door ? GlassConstruction.Partner(this, changedCell) : null;
            section.SetStateHandle(localX, ly, localZ, MDSM.ContentModel.BlockStates.Default(block));
            if (y >= 0 && TryGetChunkAt(x, z, out chunk))
                chunk.SyncCellMetadata(localX, y, localZ, previous, block);
            Heightmaps?.NotifyBlockChanged(changedCell, block, this);
        }
        else
        {
            chunk = GetChunk(chunkX, chunkZ);
            previous = chunk.GetBlock(localX, y, localZ);
            glassPartner = previous == GlassConstruction.Door ? GlassConstruction.Partner(this, changedCell) : null;
            chunk.SetBlock(localX, y, localZ, block);
        }
        if(WoodContent.IsFence(previous))LiveMobs?.FenceRemoved(changedCell);
        if(Seasons.Mode!=SeasonsMode.Off && ShelterCache.AffectsEnclosure(previous,block))Shelters.Invalidate(new(chunkX,chunkZ));
        if(IsInfinite)MarkStreamedDirty(changedCell);
        Lighting.Changed(changedCell,previous,block);
        if(IsInfinite && y >= 0)ReconcileDormantBlock(changedCell,previous,block);
        if(block==BlockType.Air && Blocks.IsRenderable(previous) && !Lava.Fluid(previous)
            && _blockChangeRoot!=changedCell && _doorPartnerEdit!=changedCell && !(_plantEdit && Blocks.DoubleGrass(previous)) && !(_bedEdit && Blocks.Bed(previous)))
            Sounds?.Block(SoundKind.Break,previous,Center(changedCell));
        Electricity.Changed(changedCell,previous,block);
        Industry.Changed(changedCell,previous,block);
        // Surface cable can wrap diagonally across a chunk corner.
        if(previous==HouseholdElectrical.Cable||block==HouseholdElectrical.Cable)DirtyDetail(changedCell);
        Containers.Changed(changedCell,block);
        Vegetation.Changed(changedCell,previous,block);
        DetailChanged(changedCell,previous,block);
        if(glassPartner is Point3 gp&&GetBlock(gp.X,gp.Y,gp.Z)==previous)SetBlock(gp.X,gp.Y,gp.Z,BlockType.Air);
        if(!Blocks.IsSolid(block)&&GetBlock(x,y+1,z)==GlassConstruction.Door)SetBlock(x,y+1,z,BlockType.Air);
        Fire.Changed(changedCell,previous,block);
        PairedPlantChanged(changedCell,previous,block);
        // Air/fluid both expose terrain faces; changing a flow level only invalidates water.
        bool terrainChanged = !(previous == BlockType.Air || Water.IsWater(previous))
            || !(block == BlockType.Air || Water.IsWater(block));
        bool fluidChanged = Water.IsWater(previous) || Water.IsWater(block) || Lava.IsLava(previous) || Lava.IsLava(block);
        if (IsInfinite)
        {
            var sc = section.Coord;
            int ly = y & 15;
            if (terrainChanged)
            {
                section.MarkDirty();
                if (localX == 0) MarkSectionDirty(new(sc.X - 1, sc.Y, sc.Z));
                if (localX == 15) MarkSectionDirty(new(sc.X + 1, sc.Y, sc.Z));
                if (localZ == 0) MarkSectionDirty(new(sc.X, sc.Y, sc.Z - 1));
                if (localZ == 15) MarkSectionDirty(new(sc.X, sc.Y, sc.Z + 1));
                if (ly == 0) MarkSectionDirty(new(sc.X, sc.Y - 1, sc.Z));
                if (ly == 15) MarkSectionDirty(new(sc.X, sc.Y + 1, sc.Z));
                if (chunk != null)
                {
                    chunk.MarkDirty();
                    if (localX == 0 && TryGetChunkAt((chunkX - 1) * 16, chunkZ * 16, out var nx0)) nx0.MarkDirty();
                    if (localX == 15 && TryGetChunkAt((chunkX + 1) * 16, chunkZ * 16, out var nx1)) nx1.MarkDirty();
                    if (localZ == 0 && TryGetChunkAt(chunkX * 16, (chunkZ - 1) * 16, out var nz0)) nz0.MarkDirty();
                    if (localZ == 15 && TryGetChunkAt(chunkX * 16, (chunkZ + 1) * 16, out var nz1)) nz1.MarkDirty();
                }
                MeshGeometryChanged?.Invoke(changedCell);
            }
            if (fluidChanged)
            {
                for (int sy = sc.Y - (ly == 0 ? 1 : 0); sy <= sc.Y + (ly == 15 ? 1 : 0); sy++)
                for (long cz = chunkZ - (localZ == 0 ? 1 : 0); cz <= chunkZ + (localZ == 15 ? 1 : 0); cz++)
                for (long cx = chunkX - (localX == 0 ? 1 : 0); cx <= chunkX + (localX == 15 ? 1 : 0); cx++)
                    if (_residentSections.TryGetValue(new(cx, sy, cz), out var nsec))
                    {
                        nsec.MarkWaterDirty();
                        if (Lava.IsLava(previous) || Lava.IsLava(block)) nsec.MarkDirty();
                    }
            }
            if (chunk != null)
            {
                for (long cz = chunkZ - (localZ == 0 ? 1 : 0); cz <= chunkZ + (localZ == 15 ? 1 : 0); cz++)
                for (long cx = chunkX - (localX == 0 ? 1 : 0); cx <= chunkX + (localX == 15 ? 1 : 0); cx++)
                    if (TryGetChunkAt(cx * 16, cz * 16, out var neighbor))
                    {
                        neighbor.MarkWaterDirty();
                        if (Lava.IsLava(previous) || Lava.IsLava(block)) neighbor.MarkDirty();
                    }
            }
        }
        else
        {
            if (terrainChanged)
            {
                chunk.MarkDirty();
                // Only face-sharing neighbors can gain or lose an exposed face.
                if (localX == 0) MarkDirty(chunkX - 1, chunkZ);
                if (localX == Chunk.Size - 1) MarkDirty(chunkX + 1, chunkZ);
                if (localZ == 0) MarkDirty(chunkX, chunkZ - 1);
                if (localZ == Chunk.Size - 1) MarkDirty(chunkX, chunkZ + 1);
                MeshGeometryChanged?.Invoke(changedCell);
            }
            // Shared water corners also depend on diagonally adjacent chunks.
            for (long cz = chunkZ - (localZ == 0 ? 1 : 0); cz <= chunkZ + (localZ == Chunk.Size - 1 ? 1 : 0); cz++)
            for (long cx = chunkX - (localX == 0 ? 1 : 0); cx <= chunkX + (localX == Chunk.Size - 1 ? 1 : 0); cx++)
                if (cx>=0 && cx<ChunksX && cz>=0 && cz<ChunksZ)
                {GetChunk(cx, cz).MarkWaterDirty();if(Lava.IsLava(previous)||Lava.IsLava(block))GetChunk(cx,cz).MarkDirty();}
        }
        Revision++;
        Fluids.Changed(changedCell,block);
        LavaFlow.Changed(changedCell,block);
        if(Lava.Fluid(block))ResolveFluidContact(changedCell);
        Gravity.Changed(x, z, previous, block);
        if (!Blocks.SupportsPlant(block,GetBlock(x,y+1,z)) && Blocks.Get(GetBlock(x, y + 1, z)).NeedsGrass)
            SetBlock(x, y + 1, z, BlockType.Air);
        BlockStateChanged?.Invoke(changedCell);
        return true;
    }

    // Used only before meshes exist. Decorations span chunk edges without invalidation work.
    internal void SetGeneratedBlock(long x, int y, long z, BlockType block)
    {
        if (!Contains(x, y, z)) throw new ArgumentOutOfRangeException(nameof(x));
        if (Blocks.Falls(block) && (y == 0 || !IsSolid(x, y - 1, z)))
            throw new InvalidOperationException("Generated Sand and Gravel require solid support.");
        if(IsInfinite)
        {
            if(!TryGetChunkAt(x,z,out var chunk))throw new InvalidOperationException("Generation cannot write into a non-resident chunk.");
            chunk.SetBlock(Streaming.Coordinates.Mod(x,16),y,Streaming.Coordinates.Mod(z,16),block);MarkStreamedDirty(chunk.X,chunk.Z);
        }
        else _chunks[checked((int)((z / Chunk.Size) * ChunksX + x / Chunk.Size))].SetBlock((int)(x % Chunk.Size), y, (int)(z % Chunk.Size), block);
        if(CherryContent.IsAnyLeaves(block))Vegetation.MarkNatural(new Point3(x,y,z));
    }

    internal void MarkDirty(long x, long z)
    {
        if(IsInfinite)
        {
            if(TryGetChunkAt(x*16,z*16,out var chunk)){chunk.MarkDirty();chunk.MarkWaterDirty();}
            for(int sy=0;sy<Height/16;sy++)MarkSectionDirty(new Streaming.SectionCoord(x,sy,z));
            return;
        }
        if (x>=0 && x<ChunksX && z>=0 && z<ChunksZ)
            _chunks[checked((int)(z * ChunksX + x))].MarkDirty();
    }

    public bool TryPlace(Point3 cell, BlockType block, BoundingBox playerBounds,Point3? support=null,byte frontFacing=0)
    {
        if(WildlifeContent.IsRug(block))return PlaceRug(cell,block,(byte)(frontFacing&3),playerBounds,support);
        if(WoolMaterials.Block(block)&&frontFacing>15)return false;
        int facing=WoolMaterials.Block(block)?frontFacing: WoodContent.IsLog(block)
            ? support is {X:not 0} ? 1 : support is {Z:not 0} ? 2 : 0
            : Blocks.HasPlacementOrientation(block) ? frontFacing&3 : 0;
        if(facing!=0 && Structures.Count>=65536 && !Structures.ContainsKey(cell))return false;
        if(!TryPlaceBlock(cell,block,playerBounds,support,null))return false;
        // Default north-facing cubes and vertical logs need no saved metadata.
        if(facing!=0)
        {
            Structures[cell]=new(cell,(byte)facing,false,new(0,-1,0));
            if(WoodContent.IsLog(block)||WildlifeContent.IsRug(block))DirtyDetail(cell);
        }
        if(ElectricalNetwork.IsBlock(block)){Electricity.Invalidate();DirtyDetail(cell);}
        if(IndustrialContent.Controller(block))Industry.StateChanged(cell);
        if(WoolMaterials.Block(block))DirtyDetail(cell);
        return true;
    }

    private bool TryPlaceBlock(Point3 cell,BlockType block,BoundingBox playerBounds,Point3? support,StructureState? proposed)
    {
        if(block==BlockType.Bed)return PlaceBed(cell,0,playerBounds);
        if(WildlifeContent.IsRug(block))return PlaceRug(cell,block,0,playerBounds,support);
        BlockDefinition definition = Blocks.Get(block);
        if(block==BlockType.Chest&&!Containers.CanPlaceChest(cell))return false;
        if(block==CoastalContent.Sugarcane&&(CaneSupport(cell)!=true||CaneHeightBelow(cell)>=3||!Vegetation.CanPlant))return false;
        if (!definition.Placeable || !Contains(cell.X, cell.Y, cell.Z)
            || support.HasValue && support.Value.Y>0 && Blocks.RejectsUnderside(block)
            || !(definition.Solid ? Blocks.ReplaceableBySolid(GetBlock(cell.X, cell.Y, cell.Z))
                                  : Blocks.Replaceable(GetBlock(cell.X, cell.Y, cell.Z)))
            || (definition.Solid && PlacementOverlaps(cell,block,playerBounds,proposed))
            || (definition.Solid && PlacementBlockedByMobs(cell,block,proposed))
            || (definition.Solid && Gravity.Intersects(LocalBounds(cell)))
            || (definition.NeedsGrass && !Blocks.SupportsPlant(GetBlock(cell.X, cell.Y - 1, cell.Z),block)))
            return false;

        if(!SetBlock(cell.X, cell.Y, cell.Z, block))return false;
        Sounds?.Block(SoundKind.Place,block,Center(cell));return true;
    }

    public static BoundingBox Bounds(Point3 cell) =>
        new(new Vector3(cell.X, cell.Y, cell.Z), new Vector3(cell.X + 1, cell.Y + 1, cell.Z + 1));

    // Strict overlap lets a player stand on or beside a block without intersecting it.
    public static bool Overlaps(BoundingBox a, BoundingBox b) =>
        a.Min.X < b.Max.X && a.Max.X > b.Min.X &&
        a.Min.Y < b.Max.Y && a.Max.Y > b.Min.Y &&
        a.Min.Z < b.Max.Z && a.Max.Z > b.Min.Z;

    public bool IntersectsSolid(BoundingBox bounds)
    {
        Span<BoundingBox> boxes=stackalloc BoundingBox[9];
        for (int x = Math.Max(LocalMinX, (int)MathF.Floor(bounds.Min.X)); x <= Math.Min(LocalMaxX - 1, (int)MathF.Floor(bounds.Max.X)); x++)
        for (int y = Math.Max(MinY, (int)MathF.Floor(bounds.Min.Y)-1); y <= Math.Min(MaxY - 1, (int)MathF.Floor(bounds.Max.Y)); y++)
        for (int z = Math.Max(LocalMinZ, (int)MathF.Floor(bounds.Min.Z)); z <= Math.Min(LocalMaxZ - 1, (int)MathF.Floor(bounds.Max.Z)); z++)
        {int count=BlockBoxes(GlobalCell(x,y,z),boxes,true);for(int i=0;i<count;i++)if(Overlaps(bounds,boxes[i]))return true;}

        return false;
    }
}

public readonly record struct Point3(long X, int Y, long Z)
{
    public static Point3 operator +(Point3 a, Point3 b) => new(checked(a.X + b.X), a.Y + b.Y, checked(a.Z + b.Z));
}
