using System;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using MDSM.Entities;
using MDSM.Worlds;
using MDSM.UI;

namespace MDSM.Rendering;

// CPU-only geometry builder. One reusable scratch buffer serves all chunk uploads.
internal sealed partial class ChunkMeshBuilder
{
    private VertexPositionColorTexture[] _vertices = new VertexPositionColorTexture[4096];
    public VertexPositionColorTexture[] Vertices => _vertices;
    private int[] _texturePages = new int[4096];
    internal int[] TexturePages => _texturePages;
    private bool[] _noShadow = new bool[4096];
    internal bool[] NoShadow => _noShadow;
    internal bool HasMultiPageTextures { get; private set; }
    internal bool HasNonShadowGeometry { get; private set; }
    public int VertexCount { get; private set; }
    private VertexPositionColorTexture[] _textVertices = new VertexPositionColorTexture[256];
    public VertexPositionColorTexture[] TextVertices => _textVertices;
    public int TextVertexCount { get; private set; }
    private VertexPositionColorTexture[] _translucentVertices = new VertexPositionColorTexture[1024];
    public VertexPositionColorTexture[] TranslucentVertices => _translucentVertices;
    public int TranslucentVertexCount { get; private set; }
    internal bool FancyGraphics { get; set; } = true;
    internal SeasonProfile FoliageProfile { get; set; } = SeasonProfile.Summer;
    internal int BiomeBlendRadius { get; set; } = MDSM.Core.GameSettings.DefaultBiomeBlend;
    private readonly BiomeColorBlender _biomeBlender = new();
    private bool _biomeBlendPrepared;
    private World _world;
    private BlockLighting.Page _lightPage;
    private BlockLighting.SectionPage _sectionLightPage;
    private Chunk _buildingChunk;
    private CubicSection _buildingSection;
    private readonly Chunk[] _halo = new Chunk[9];
    private readonly CubicSection[] _sectionHalo = new CubicSection[27];
    private long _haloOriginX, _haloOriginZ;
    private int _haloOriginY;
    private int _haloMissingMask;
    private bool _atCoordinateEdge, _hasRims;
    private int _sectionY;
    private bool _sectionEmpty, _sectionUniformOpaque;
    private readonly byte[] _columnBiomes = new byte[Chunk.Size * Chunk.Size];
    private readonly int[] _columnGroundY = new int[Chunk.Size * Chunk.Size];
    internal static readonly Color SnowyLeafTint = new(248, 250, 255);
    internal static readonly Color ConiferFrostSideTint = new(226, 240, 255);
    internal static readonly Color ConiferFrostTopTint = new(236, 246, 255);
    private BlockType _surfaceBlock;
    private bool _snowyLeaves;
    private bool _frostedConifer;
    private bool _leafTintPending;
    private Color _seasonalTint;
    private bool _seasonalRecolor;
    private Color _grassTopTint, _grassSideTint;
    private bool _grassTopRecolor;
    private bool _noPuddleGrass;
    private Color _surfaceWoolTint = Color.White, _constructionTint = Color.White;
    private int _buildY, _buildZ;
    private Point3? _singleBlock;

    private Vector3 GeometryOrigin(Point3 cell) =>
        new(cell.X - (_singleBlock.HasValue ? _world.OriginX : 0), cell.Y, cell.Z - (_singleBlock.HasValue ? _world.OriginZ : 0));

    internal void BuildBlock(World world, Point3 cell)
    {
        if (world.IsInfinite)
        {
            var sc = MDSM.Worlds.Streaming.SectionCoord.At(cell.X, cell.Y, cell.Z);
            if (world.TryGetCubicSection(sc, out var sec))
            {
                BeginBuildSection(world, sec);
                _singleBlock = cell;
                _buildY = cell.Y;
                _buildZ = MDSM.Worlds.Streaming.Coordinates.Mod16(cell.Z);
                try { AdvanceBuild(long.MaxValue); } finally { _singleBlock = null; }
                return;
            }
            if (cell.Y < 0 || !world.TryGetChunkAt(cell.X, cell.Z, out _)) { Clear(); return; }
        }
        BeginBuild(world, world.GetChunk(MDSM.Worlds.Streaming.Coordinates.FloorDiv(cell.X, 16), MDSM.Worlds.Streaming.Coordinates.FloorDiv(cell.Z, 16)));
        _singleBlock = cell;
        _buildY = cell.Y;
        _buildZ = (int)((cell.Z % 16 + 16) % 16);
        try { AdvanceBuild(long.MaxValue); } finally { _singleBlock = null; }
    }

    public void Clear()
    {
        VertexCount = TextVertexCount = TranslucentVertexCount = 0;
        HasMultiPageTextures = false;
        HasNonShadowGeometry = false;
        _world = null;
        _lightPage = null;
        _sectionLightPage = null;
        _buildingChunk = null;
        _buildingSection = null;
        _biomeBlendPrepared = false;
        _snowyLeaves = false;
        _frostedConifer = false;
        _leafTintPending = false;
        _seasonalTint = default;
        _seasonalRecolor = false;
        _grassTopTint = default;
        _grassSideTint = default;
        _grassTopRecolor = false;
        _noPuddleGrass = false;
        Array.Clear(_halo);
        Array.Clear(_sectionHalo);
    }

    public void AppendCube(BlockType block, Vector3 origin)
    {
        foreach (Face face in Faces)
            AddQuad(origin + face.A, origin + face.B, origin + face.C, origin + face.D,
                Blocks.Tile(block, face.Normal), new Color(DyePalette.Tint(block).ToVector3() * face.Shade), false);
    }

    // Corners follow the geometric normal; emitted triangles use XNA's clockwise front faces.
    private static readonly Face[] Faces =
    {
        new(new Point3(1, 0, 0), Vector3.UnitX, 0.78f,
            new(1, 0, 1), new(1, 0, 0), new(1, 1, 0), new(1, 1, 1)),
        new(new Point3(-1, 0, 0), -Vector3.UnitX, 0.78f,
            new(0, 0, 0), new(0, 0, 1), new(0, 1, 1), new(0, 1, 0)),
        new(new Point3(0, 1, 0), Vector3.UnitY, 1f,
            new(0, 1, 1), new(1, 1, 1), new(1, 1, 0), new(0, 1, 0)),
        new(new Point3(0, -1, 0), -Vector3.UnitY, 0.5f,
            new(0, 0, 0), new(1, 0, 0), new(1, 0, 1), new(0, 0, 1)),
        new(new Point3(0, 0, 1), Vector3.UnitZ, 0.9f,
            new(0, 0, 1), new(1, 0, 1), new(1, 1, 1), new(0, 1, 1)),
        new(new Point3(0, 0, -1), -Vector3.UnitZ, 0.9f,
            new(1, 0, 0), new(0, 0, 0), new(0, 1, 0), new(1, 1, 0))
    };

    internal static bool IsSectionDefinitelyEmpty(World world, CubicSection section)
    {
        if (section.IsEmptyAir) return true;
        if (!section.IsCompletelyOpaque) return false;
        var c = section.Coord;
        int minSecY = world.MinY >> 4;
        int maxSecY = (world.MaxY >> 4) - 1;
        // Upper neighbor above sky exposes the top face.
        if (c.Y + 1 > maxSecY) return false;
        if (!world.TryGetCubicSection(new(c.X + 1, c.Y, c.Z), out var nx1) || !nx1.IsCompletelyOpaque) return false;
        if (!world.TryGetCubicSection(new(c.X - 1, c.Y, c.Z), out var nx0) || !nx0.IsCompletelyOpaque) return false;
        if (!world.TryGetCubicSection(new(c.X, c.Y, c.Z + 1), out var nz1) || !nz1.IsCompletelyOpaque) return false;
        if (!world.TryGetCubicSection(new(c.X, c.Y, c.Z - 1), out var nz0) || !nz0.IsCompletelyOpaque) return false;
        if (!world.TryGetCubicSection(new(c.X, c.Y + 1, c.Z), out var ny1) || !ny1.IsCompletelyOpaque) return false;
        if (c.Y - 1 >= minSecY && (!world.TryGetCubicSection(new(c.X, c.Y - 1, c.Z), out var ny0) || !ny0.IsCompletelyOpaque)) return false;
        return true;
    }

    public void BuildSection(World world, CubicSection section)
    {
        BeginBuildSection(world, section);
        if (_buildingSection == null) return;
        try { AdvanceBuild(long.MaxValue); }
        finally { _world = null; _buildingSection = null; _sectionLightPage = null; Array.Clear(_sectionHalo); }
    }

    private void BeginBuildSection(World world, CubicSection section)
    {
        VertexCount = TextVertexCount = TranslucentVertexCount = 0;
        HasMultiPageTextures = false;
        HasNonShadowGeometry = false;
        if (section.IsEmptyAir) { _buildingSection = null; _buildingChunk = null; return; }
        _world = world;
        _lightPage = null;
        _buildingChunk = null;
        _buildingSection = section;
        _sectionLightPage = world.Lighting.GetSectionPage(section.Coord);
        _haloOriginX = section.OriginX;
        _haloOriginY = section.OriginY;
        _haloOriginZ = section.OriginZ;
        _buildY = section.OriginY;
        _buildZ = 0;
        _sectionY = section.Coord.Y;
        _sectionEmpty = false;
        _sectionUniformOpaque = section.Storage.BitsPerCell == 0 && IsUniformPlainOpaque(section.Storage.TypeAt(0));
        _hasRims = world.Industry.HasAnyRims;
        _biomeBlendPrepared = false;
        Array.Clear(_columnBiomes);
        Array.Fill(_columnGroundY, int.MinValue);
        _haloMissingMask = 0;
        _atCoordinateEdge = world.IsInfinite && (!MDSM.Worlds.Streaming.Coordinates.Valid(section.OriginX - 16, section.OriginZ - 16) || !MDSM.Worlds.Streaming.Coordinates.Valid(section.OriginX + 31, section.OriginZ + 31));
        int minSecY = world.MinY >> 4;
        int maxSecY = (world.MaxY >> 4) - 1;
        for (int dy = -1; dy <= 1; dy++)
        {
            int sy = section.Coord.Y + dy;
            int yBase = (dy + 1) * 9;
            for (int dz = -1; dz <= 1; dz++)
            {
                int zBase = yBase + (dz + 1) * 3;
                for (int dx = -1; dx <= 1; dx++)
                {
                    int slot = zBase + (dx + 1);
                    if (dx == 0 && dy == 0 && dz == 0) { _sectionHalo[slot] = section; continue; }
                    if (sy < minSecY || sy > maxSecY) { _sectionHalo[slot] = null; continue; }
                    var sc = new MDSM.Worlds.Streaming.SectionCoord(section.Coord.X + dx, sy, section.Coord.Z + dz);
                    if (world.TryGetCubicSection(sc, out var found))
                    {
                        _sectionHalo[slot] = found;
                        if (world.IsMeshSectionMissing(sc)) _haloMissingMask |= 1 << slot;
                    }
                    else
                    {
                        _sectionHalo[slot] = null;
                        _haloMissingMask |= 1 << slot;
                    }
                }
            }
        }
    }

    private static bool IsUniformPlainOpaque(BlockType uniform)
    {
        BlockDefinition uDef = Blocks.Get(uniform);
        return !Lava.IsLava(uniform) && uDef.Renderable && uDef.Shape == BlockShape.Cube && uDef.Opaque
            && !Blocks.GlassCube(uniform) && !World.OrientedBuilding(uniform) && !Blocks.HasPlacementOrientation(uniform)
            && !HouseholdElectrical.IsBlock(uniform) && !GlassConstruction.Shape(uniform) && !WoodenTrapdoors.Is(uniform)
            && uniform != StoneMaterials.Concrete && !WoolMaterials.Block(uniform) && !GlassMaterial(uniform);
    }

    public void Build(World world, Chunk chunk)
    {
        BeginBuild(world, chunk);
        AdvanceBuild(long.MaxValue);
    }

    internal void BeginBuild(World world, Chunk chunk)
    {
        VertexCount = TextVertexCount = TranslucentVertexCount = 0;
        HasMultiPageTextures = false;
        HasNonShadowGeometry = false;
        _world = world;
        _lightPage = world.Lighting.GetPage(chunk.X, chunk.Z);
        _sectionLightPage = null;
        _buildingChunk = chunk;
        _buildingSection = null;
        _buildY = _buildZ = 0;
        _sectionY = -1;
        _sectionEmpty = _sectionUniformOpaque = false;
        _hasRims = world.Industry.HasAnyRims;
        _biomeBlendPrepared = false;
        Array.Clear(_columnBiomes);
        Array.Fill(_columnGroundY, int.MinValue);
        _haloOriginX = chunk.OriginX;
        _haloOriginZ = chunk.OriginZ;
        _haloMissingMask = 0;
        _atCoordinateEdge = world.IsInfinite && (!MDSM.Worlds.Streaming.Coordinates.Valid(chunk.OriginX - 16, chunk.OriginZ - 16) || !MDSM.Worlds.Streaming.Coordinates.Valid(chunk.OriginX + 31, chunk.OriginZ + 31));
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            int slot = (dz + 1) * 3 + (dx + 1);
            if (dx == 0 && dz == 0) { _halo[slot] = chunk; continue; }
            Chunk neighbor = world.TryGetChunkAt(chunk.OriginX + dx * 16, chunk.OriginZ + dz * 16, out var found) ? found : null;
            _halo[slot] = neighbor;
            if (world.IsInfinite && (neighbor == null || world.IsMeshMissing(chunk.X + dx, chunk.Z + dz)))
                _haloMissingMask |= 1 << slot;
        }
    }

    private BlockType SampleHaloBlock(long wx, int wy, long wz)
    {
        if (wy < _world.MinY) return _world.IsInfinite ? BlockType.Bedrock : BlockType.Air;
        if (wy >= _world.MaxY) return BlockType.Air;
        long dx = wx - _haloOriginX, dz = wz - _haloOriginZ;
        if (_buildingSection != null)
        {
            int dy = wy - _haloOriginY;
            if ((ulong)(dx + 16) < 48 && (uint)(dy + 16) < 48 && (ulong)(dz + 16) < 48)
            {
                if ((ulong)dx < 16 && (uint)dy < 16 && (ulong)dz < 16)
                    return _buildingSection.GetBlock((int)dx, dy, (int)dz);
                int gx = (int)(dx + 16) >> 4, gy = (dy + 16) >> 4, gz = (int)(dz + 16) >> 4;
                CubicSection s = _sectionHalo[gy * 9 + gz * 3 + gx];
                if (s != null) return s.GetBlock((int)dx & 15, dy & 15, (int)dz & 15);
                return _atCoordinateEdge && !MDSM.Worlds.Streaming.Coordinates.Valid(wx, wz) ? BlockType.Air : BlockType.Bedrock;
            }
            return _world.GetBlock(wx, wy, wz);
        }
        if (wy < 0) return _world.IsInfinite ? _world.GetBlock(wx, wy, wz) : BlockType.Air;
        if ((ulong)(dx + 16) < 48 && (ulong)(dz + 16) < 48)
        {
            if ((ulong)dx < 16 && (ulong)dz < 16) return _buildingChunk.GetBlock((int)dx, wy, (int)dz);
            int gx = (int)(dx + 16) >> 4, gz = (int)(dz + 16) >> 4;
            Chunk c = _halo[gz * 3 + gx];
            if (c != null) return c.GetBlock((int)dx & 15, wy, (int)dz & 15);
            if (!_world.IsInfinite) return BlockType.Air;
            return _atCoordinateEdge && !MDSM.Worlds.Streaming.Coordinates.Valid(wx, wz) ? BlockType.Air : BlockType.Bedrock;
        }
        return _world.GetBlock(wx, wy, wz);
    }

    internal bool TrySampleHaloBlock(long wx, int wy, long wz, out BlockType block)
    {
        if (wy >= _world.MaxY) { block = BlockType.Air; return true; }
        if (wy < _world.MinY) { block = _world.IsInfinite ? BlockType.Bedrock : BlockType.Air; return true; }
        long dx = wx - _haloOriginX, dz = wz - _haloOriginZ;
        if (_buildingSection != null)
        {
            int dy = wy - _haloOriginY;
            if ((ulong)(dx + 16) < 48 && (uint)(dy + 16) < 48 && (ulong)(dz + 16) < 48)
            {
                if ((ulong)dx < 16 && (uint)dy < 16 && (ulong)dz < 16)
                { block = _buildingSection.GetBlock((int)dx, dy, (int)dz); return true; }
                int gx = (int)(dx + 16) >> 4, gy = (dy + 16) >> 4, gz = (int)(dz + 16) >> 4;
                int slot = gy * 9 + gz * 3 + gx;
                if ((_haloMissingMask & (1 << slot)) != 0) { block = BlockType.Air; return false; }
                CubicSection s = _sectionHalo[slot];
                if (s != null) { block = s.GetBlock((int)dx & 15, dy & 15, (int)dz & 15); return true; }
                block = _atCoordinateEdge && !MDSM.Worlds.Streaming.Coordinates.Valid(wx, wz) ? BlockType.Air : BlockType.Bedrock;
                return true;
            }
            return _world.TryMeshBlock(new(wx, wy, wz), out block);
        }
        if (wy < 0)
        {
            if (_world.IsInfinite) { block = _world.GetBlock(wx, wy, wz); return true; }
            block = BlockType.Air; return true;
        }
        if ((ulong)(dx + 16) < 48 && (ulong)(dz + 16) < 48)
        {
            if ((ulong)dx < 16 && (ulong)dz < 16) { block = _buildingChunk.GetBlock((int)dx, wy, (int)dz); return true; }
            int gx = (int)(dx + 16) >> 4, gz = (int)(dz + 16) >> 4;
            int slot = gz * 3 + gx;
            if ((_haloMissingMask & (1 << slot)) != 0) { block = BlockType.Air; return false; }
            Chunk c = _halo[slot];
            if (c != null) { block = c.GetBlock((int)dx & 15, wy, (int)dz & 15); return true; }
            block = BlockType.Air;
            return !_world.IsInfinite;
        }
        return _world.TryMeshBlock(new(wx, wy, wz), out block);
    }

    private void EnsureBiomeBlend(World world, SeasonProfile activeProfile)
    {
        if (_biomeBlendPrepared) return;
        _biomeBlendPrepared = true;
        _biomeBlender.PrepareTerrain(world.Climate, world.MeshOriginX + _haloOriginX, world.MeshOriginZ + _haloOriginZ, activeProfile, BiomeBlendRadius);
    }

    private Biome ColumnBiome(int x, int z, long worldX, long worldZ)
    {
        int idx = z * Chunk.Size + x;
        byte cached = _columnBiomes[idx];
        if (cached != 0) return (Biome)(cached - 1);
        Biome b = _world.Climate.At(_world.MeshOriginX + worldX, _world.MeshOriginZ + worldZ);
        _columnBiomes[idx] = (byte)((int)b + 1);
        return b;
    }

    private int ColumnTerrainGroundY(int x, int z)
    {
        int idx = z * Chunk.Size + x;
        int cached = _columnGroundY[idx];
        if (cached != int.MinValue) return cached;
        int ground = 0;
        if (_buildingChunk != null)
        {
            for (int gy = World.Height - 1; gy >= 0; gy--)
            {
                BlockType b = _buildingChunk.GetBlock(x, gy, z);
                if (Blocks.IsOpaque(b) && !WoodContent.IsLog(b) && !WoodContent.IsLeaves(b))
                {
                    ground = gy;
                    break;
                }
            }
        }
        else if (_world.Heightmaps != null && _world.Heightmaps.TryGet(MDSM.Worlds.Streaming.ChunkAddress.At(_haloOriginX, _haloOriginZ), out var map))
        {
            ground = map.SolidY(x, z);
            if (ground < 0) ground = 0;
        }
        else
        {
            ground = Math.Max(0, _world.SurfaceY(_haloOriginX + x, _haloOriginZ + z));
        }
        _columnGroundY[idx] = ground;
        return ground;
    }

    internal bool AdvanceBuild(long deadline)
    {
        World world = _world;
        Chunk chunk = _buildingChunk;
        CubicSection buildingSec = _buildingSection;
        SeasonProfile activeProfile = FoliageProfile != SeasonProfile.Summer ? FoliageProfile : (world.Seasons?.Profile ?? SeasonProfile.Summer);
        Span<BoundingBox> boxes = stackalloc BoundingBox[9];
        Span<BoundingBox> gateParts = stackalloc BoundingBox[5];
        int maxBuildY = buildingSec != null ? buildingSec.OriginY + 16 : chunk.Storage.SectionCount * 16;
        while (_buildY < maxBuildY)
        {
            int y = _buildY, z = _buildZ;
            if (buildingSec == null)
            {
                int sec = y >> 4;
                if (sec != _sectionY)
                {
                    _sectionY = sec;
                    if (chunk.Storage.TryGetSection(sec, out var section))
                    {
                        if (section.BitsPerCell == 0)
                        {
                            BlockType uniform = section.TypeAt(0);
                            BlockDefinition uDef = Blocks.Get(uniform);
                            _sectionEmpty = !Lava.IsLava(uniform) && (!uDef.Renderable || uDef.Shape == BlockShape.Fluid);
                            _sectionUniformOpaque = !_sectionEmpty && IsUniformPlainOpaque(uniform);
                        }
                        else
                        {
                            _sectionEmpty = _sectionUniformOpaque = false;
                        }
                    }
                    else
                    {
                        _sectionEmpty = true;
                        _sectionUniformOpaque = false;
                    }
                }
                if (!_singleBlock.HasValue && _sectionEmpty && _buildZ == 0 && (y & 15) == 0)
                {
                    _buildY += 16;
                    continue;
                }
            }
            bool skipInterior = !_singleBlock.HasValue && !_hasRims && (_sectionUniformOpaque || buildingSec != null && buildingSec.IsCompletelyOpaque) && (y & 15) is > 0 and < 15 && z is > 0 and < 15;
            int xStep = skipInterior ? 15 : 1;
            for (int x = 0; x < Chunk.Size; x += xStep)
            {
                if (_singleBlock.HasValue && _singleBlock.Value.X != _haloOriginX + x) continue;
                BlockType block = buildingSec != null ? buildingSec.GetBlock(x, y - _haloOriginY, z) : chunk.GetBlock(x, y, z);
                _surfaceBlock = block;
                _snowyLeaves = false;
                _frostedConifer = false;
                _leafTintPending = false;
                _seasonalTint = default;
                _seasonalRecolor = false;
                _grassTopTint = default;
                _grassSideTint = default;
                _grassTopRecolor = false;
                _noPuddleGrass = false;
                BlockDefinition definition = Blocks.Get(block);
                if (Lava.IsLava(block))
                {
                    Point3 cell = new(_haloOriginX + x, y, _haloOriginZ + z);
                    Vector3 emitOrigin = GeometryOrigin(cell);
                    bool lavaAbove = Lava.IsLava(SampleHaloBlock(cell.X, y + 1, cell.Z));
                    foreach (Face face in Faces)
                    {
                        BlockType adjacent = SampleHaloBlock(cell.X + face.Offset.X, y + face.Offset.Y, cell.Z + face.Offset.Z);
                        if (Lava.IsLava(adjacent)) continue;
                        if (face.Normal.Y > 0)
                        {
                            if (lavaAbove) continue;
                        }
                        else if (Blocks.IsOpaque(adjacent)) continue;
                        AddQuad(
                            LavaVertex(cell, emitOrigin, face.A),
                            LavaVertex(cell, emitOrigin, face.B),
                            LavaVertex(cell, emitOrigin, face.C),
                            LavaVertex(cell, emitOrigin, face.D),
                            50, Color.White, face.Normal.Y > 0);
                    }
                    continue;
                }
                if (!definition.Renderable || definition.Shape == BlockShape.Fluid)
                    continue;

                long worldX = _haloOriginX + x, worldZ = _haloOriginZ + z;
                bool isLeaf = WoodContent.IsLeaves(block);
                _leafTintPending = isLeaf;
                if (!isLeaf)
                    EvaluateNonLeafTint(world, block, x, z, worldX, worldZ, activeProfile);

                Vector3 position = GeometryOrigin(new(worldX, y, worldZ));
                if (_hasRims && world.Industry.HiddenRim(new(worldX, y, worldZ))) continue;
                if (block == StoneMaterials.Concrete) { AppendConcrete(world, new(worldX, y, worldZ)); continue; }
                if (WoolMaterials.Block(block)) { AppendWool(world, new(worldX, y, worldZ), block); continue; }
                if (WildlifeContent.IsRug(block))
                {
                    StructureState rugState = world.Structure(new(worldX, y, worldZ));
                    AppendPeltRug(position, block, rugState);
                    continue;
                }
                if (block == WildlifeContent.MarshLantern)
                {
                    AppendMarshLantern(position);
                    continue;
                }
                if (block == WildlifeContent.AntlerTrophy)
                {
                    AppendAntlerTrophy(world, new(worldX, y, worldZ), position);
                    continue;
                }
                if (GlassMaterial(block)) { AppendGlass(world, new(worldX, y, worldZ), block); continue; }
                if (definition.Shape != BlockShape.Cube)
                {
                    if (EmitNonCubeBlock(world, definition, block, position, worldX, y, worldZ, boxes, gateParts))
                        continue;
                }

                int orientation = Blocks.HasPlacementOrientation(block) && world.Structures.TryGetValue(new(worldX, y, worldZ), out var placement)
                    ? placement.Facing : 0;
                bool isGrass = block == BlockType.Grass;
                bool isOre = RockContent.IsOre(block);
                int oreTile = -1;
                BlockType aboveBlock = isGrass ? SampleHaloBlock(worldX, y + 1, worldZ) : BlockType.Air;
                bool snowyGrass = isGrass && (aboveBlock == BlockType.Snow || IsSnowLoggedPlant(aboveBlock, worldX, y + 1, worldZ));
                bool isGlassCube = Blocks.GlassCube(block);
                bool isTranslucentIce = IceContent.IsIce(block) && !_singleBlock.HasValue;
                foreach (Face face in Faces)
                {
                    // World queries include adjacent chunks and return air beyond finite edges.
                    Vector3 normal = orientation == 0 ? face.Normal : RotateCube(face.Normal, block, orientation);
                    int nx = (int)normal.X, ny = (int)normal.Y, nz = (int)normal.Z;
                    BlockType neighbor = SampleHaloBlock(worldX + nx, y + ny, worldZ + nz);
                    bool isNeighborLeaf = WoodContent.IsLeaves(neighbor);
                    // A thin, non-opaque snow layer must never remove the terrain's
                    // supporting top face (including during asynchronous snow edits).
                    bool opaqueNeighbor = Blocks.IsOpaque(neighbor) || (!FancyGraphics && isNeighborLeaf);
                    if (opaqueNeighbor && (!_hasRims || !world.Industry.HiddenRim(new(worldX + nx, y + ny, worldZ + nz))) || isGlassCube && Blocks.GlassCube(neighbor) || isTranslucentIce && IceContent.IsIce(neighbor))
                        continue;
                    // Smart interior leaf culling in Fancy mode: keep all outer (depth 0) and 1-deep
                    // faces for lush airy silhouettes, while culling deep interior leaf faces (>=2 deep).
                    if (FancyGraphics && isLeaf && isNeighborLeaf && !_singleBlock.HasValue)
                    {
                        BlockType beyond = SampleHaloBlock(worldX + nx * 2, y + ny * 2, worldZ + nz * 2);
                        if (Blocks.IsOpaque(beyond) || WoodContent.IsLeaves(beyond))
                            continue;
                    }

                    // Defer leaf biome lookup & 3D noise until the first exposed face is confirmed.
                    if (_leafTintPending)
                    {
                        _leafTintPending = false;
                        EvaluateLeafTint(world, block, x, y, z, worldX, worldZ, activeProfile);
                    }

                    int tile;
                    if (isOre)
                    {
                        if (oreTile < 0) oreTile = ResolveOreTile(block, worldX, y, worldZ);
                        tile = oreTile;
                    }
                    else
                    {
                        tile = isGrass && face.Normal.Y == 0 && snowyGrass ? Blocks.SnowyGrassTile : Blocks.Tile(block, face.Normal);
                    }
                    if (block == BlockType.PowerSwitch && face.Normal.Z < 0 && world.Structure(new(worldX, y, worldZ)).Open) tile = 110;
                    if (ElectricalNetwork.IsGate(block) && face.Normal.Z > 0) tile = 111;
                    bool skipShadow = isLeaf && isNeighborLeaf;
                    // Two-layer Grass side rendering for biome-tinted non-snowy columns:
                    // untinted Dirt base (tile 2) + grayscale fringe overlay (tile 212) sharing identical vertices and top biome tint.
                    if (isGrass && face.Normal.Y == 0 && !snowyGrass && _grassTopTint.A > 0 && orientation == 0)
                    {
                        Color faceShade = new(new Vector3(face.Shade));
                        AddQuad(position + face.A, position + face.B, position + face.C, position + face.D, 2, faceShade, false, translucent: false, noShadow: false);
                        AddQuad(position + face.A, position + face.B, position + face.C, position + face.D, Blocks.GrassSideOverlayTile, faceShade, false, translucent: false, noShadow: true);
                        continue;
                    }
                    // Shading changes RGB only: reducing vertex alpha would discard dark leaf faces.
                    if (orientation == 0)
                        AddQuad(position + face.A, position + face.B, position + face.C, position + face.D, tile, new(new Vector3(face.Shade)), false, translucent: isTranslucentIce, noShadow: skipShadow);
                    else
                    {
                        // Rotate the corners with their UVs so sideways bark and machine tops rotate too.
                        float shade = normal.Y > 0 ? Faces[2].Shade : normal.Y < 0 ? Faces[3].Shade : normal.X != 0 ? Faces[0].Shade : Faces[4].Shade;
                        Vector3 center = new(.5f);
                        Vector3 Corner(Vector3 p) => position + center + RotateCube(p - center, block, orientation);
                        AddQuad(Corner(face.A), Corner(face.B), Corner(face.C), Corner(face.D), tile, new(new Vector3(shade)), false, translucent: isTranslucentIce, noShadow: skipShadow);
                    }
                }
            }
            if (_singleBlock.HasValue) return true;
            if (++_buildZ == Chunk.Size) { _buildZ = 0; _buildY++; }
            if (Stopwatch.GetTimestamp() >= deadline) return false;
        }
        return true;
    }

    private void AddQuad(Vector3 aPosition, Vector3 bPosition, Vector3 cPosition, Vector3 dPosition, int tile, Color color, bool twoSided, Rectangle? region = null, bool transpose = false, bool flipU = false, bool text = false, bool translucent = false, bool noShadow = false)
    {
        Color ca = color, cb = color, cc = color, cd = color;
        bool smooth = false;
        Vector3 faceNormal = Vector3.Zero;
        if (_world != null)
        {
            Vector3 normal = Vector3.Cross(bPosition - aPosition, cPosition - aPosition);
            if (normal.LengthSquared() > 0) normal.Normalize();
            faceNormal = normal;
            Vector3 center = (aPosition + bPosition + cPosition + dPosition) * .25f;
            if (SmoothLighting && !_singleBlock.HasValue && !twoSided && !text && Blocks.Get(_surfaceBlock).Shape is not (BlockShape.Torch or BlockShape.Fire or BlockShape.Fluid))
                smooth = SmoothFace(center, normal, aPosition, bPosition, cPosition, dPosition, color, out ca, out cb, out cc, out cd);
            if (!smooth) ca = cb = cc = cd = Lit(color, center + normal * .02f);
        }
        int needed = twoSided ? 12 : 6;
        ref VertexPositionColorTexture[] vertices = ref (text ? ref _textVertices : ref (translucent ? ref _translucentVertices : ref _vertices));
        int at = text ? TextVertexCount : translucent ? TranslucentVertexCount : VertexCount;
        if (at + needed > vertices.Length) Array.Resize(ref vertices, vertices.Length * 2);
        // Terrain vertex colors hold lighting data. Keep the tint with the UVs
        // for the lit terrain effect, while inventory/held meshes use vertex RGB.
        Vector2 tintOffset = default;
        if (_world != null && !_singleBlock.HasValue && !Lava.IsLava(_surfaceBlock))
        {
            if (_frostedConifer)
            {
                bool topFace = faceNormal.Y > 0.5f;
                Color frost = topFace ? ConiferFrostTopTint : ConiferFrostSideTint;
                int mode = topFace ? 96 : 64;
                tintOffset = new(1 + (frost.R >> 3) * 64 + (frost.G >> 2), mode + (frost.B >> 3));
            }
            else if (_surfaceBlock == BlockType.Grass)
            {
                if (tile == 0 && _grassTopTint.A > 0)
                    tintOffset = new(1 + (_grassTopTint.R >> 3) * 64 + (_grassTopTint.G >> 2), (_grassTopRecolor ? 32 : 0) + (_grassTopTint.B >> 3));
                else if (tile == Blocks.GrassSideOverlayTile && _grassTopTint.A > 0)
                    tintOffset = new(1 + (_grassTopTint.R >> 3) * 64 + (_grassTopTint.G >> 2), _grassTopTint.B >> 3);
                else if (tile == 1 && _grassSideTint.A > 0)
                    tintOffset = new(1 + (_grassSideTint.R >> 3) * 64 + (_grassSideTint.G >> 2), _grassSideTint.B >> 3);
            }
            else if (_seasonalTint.A > 0)
                tintOffset = new(1 + (_seasonalTint.R >> 3) * 64 + (_seasonalTint.G >> 2), (_seasonalRecolor ? 32 : 0) + (_seasonalTint.B >> 3));
            else if (_snowyLeaves)
                tintOffset = new(1 + (SnowyLeafTint.R >> 3) * 64 + (SnowyLeafTint.G >> 2), 32 + (SnowyLeafTint.B >> 3));
            else if (tile == DyePalette.GlassTile || WoolMaterials.Block(_surfaceBlock) && tile == 15 || _surfaceBlock == StoneMaterials.Concrete && tile == 127)
            {
                Color tint = _surfaceBlock == StoneMaterials.Concrete ? _surfaceWoolTint : WoolMaterials.Block(_surfaceBlock) ? _surfaceWoolTint : GlassConstruction.Shape(_surfaceBlock) ? _constructionTint : DyePalette.Tint(_surfaceBlock);
                if (tint != Color.White) tintOffset = new(1 + (tint.R >> 3) * 64 + (tint.G >> 2), tint.B >> 3);
            }
            bool noPuddle = WoodContent.IsLeaves(_surfaceBlock)
                || Blocks.Get(_surfaceBlock).Shape == BlockShape.Cactus
                || _surfaceBlock == WildlifeContent.LavenderBlock
                || WildlifeContent.IsRug(_surfaceBlock)
                || (_surfaceBlock == BlockType.Grass && _noPuddleGrass);
            if (noPuddle)
            {
                if (tintOffset == default) tintOffset = new(2048, 159); // White multiply (RGB565 31,63,31) + mode bit 2 (128).
                else tintOffset.Y += 128;
            }
        }
        Vector2 Uv(float u, float v)
        {
            Vector2 baseUv;
            if (region is not Rectangle r)
                baseUv = text ? TextureAtlas.CroppedUv(tile, new(0, 0, 16, 16), u, v, true) : TextureAtlas.Uv(tile, u, v);
            else
            {
                if (transpose) (u, v) = (v, u);
                if (flipU) u = 1 - u;
                baseUv = TextureAtlas.CroppedUv(tile, r, u, v, text);
            }
            if (tintOffset != default)
            {
                // Keep packed RGB565 UVs strictly below integer+1 in float32 (ULP at 2048 is 2^-12 = 0.000244)
                // so col-15/row-15 tiles never wrap to packed+1 and sample column 0/row 0.
                baseUv = new(MathF.Min(baseUv.X, 0.9992f), MathF.Min(baseUv.Y, 0.9992f));
                return baseUv + tintOffset;
            }
            return baseUv;
        }
        var a = new VertexPositionColorTexture(aPosition, ca, Uv(0, 1));
        var b = new VertexPositionColorTexture(bPosition, cb, Uv(1, 1));
        var c = new VertexPositionColorTexture(cPosition, cc, Uv(1, 0));
        var d = new VertexPositionColorTexture(dPosition, cd, Uv(0, 0));
        if (smooth && CornerLight.Weight(ca) + CornerLight.Weight(cc) > CornerLight.Weight(cb) + CornerLight.Weight(cd))
        { vertices[at++] = a; vertices[at++] = d; vertices[at++] = b; vertices[at++] = b; vertices[at++] = d; vertices[at++] = c; }
        else
        { vertices[at++] = a; vertices[at++] = c; vertices[at++] = b; vertices[at++] = a; vertices[at++] = d; vertices[at++] = c; }
        if (twoSided)
        {
            vertices[at++] = a; vertices[at++] = b; vertices[at++] = c;
            vertices[at++] = a; vertices[at++] = c; vertices[at++] = d;
        }
        if (!text && !translucent)
        {
            if (_texturePages.Length < at) Array.Resize(ref _texturePages, _vertices.Length);
            if (_noShadow.Length < at) Array.Resize(ref _noShadow, _vertices.Length);
            int page = tile < 256 ? 0 : MDSM.ContentModel.TextureRegistries.Terrain.Region(tile).Page;
            if (page != 0) HasMultiPageTextures = true;
            Array.Fill(_texturePages, page, VertexCount, at - VertexCount);
            bool skipShadow = noShadow || twoSided || (_world != null && !_singleBlock.HasValue && Blocks.Get(_surfaceBlock).Shape == BlockShape.Torch);
            if (skipShadow) HasNonShadowGeometry = true;
            Array.Fill(_noShadow, skipShadow, VertexCount, at - VertexCount);
        }
        if (text) TextVertexCount = at;
        else if (translucent) TranslucentVertexCount = at;
        else VertexCount = at;
    }

    private int ResolveOreTile(BlockType ore, long worldX, int y, long worldZ)
    {
        Span<int> total = stackalloc int[6];
        Span<int> cardinal = stackalloc int[6];
        for (int dy = -1; dy <= 1; dy++)
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            if (dx == 0 && dy == 0 && dz == 0) continue;
            BlockType neighbor = SampleHaloBlock(worldX + dx, y + dy, worldZ + dz);
            int hostIdx = RockContent.NaturalHostRockIndex(neighbor);
            if (hostIdx < 0) continue;
            total[hostIdx]++;
            if ((dx == 0 ? 0 : 1) + (dy == 0 ? 0 : 1) + (dz == 0 ? 0 : 1) == 1)
                cardinal[hostIdx]++;
        }
        return RockContent.OreTileForHostIndex(ore, RockContent.SelectHostRockPlurality(total, cardinal));
    }

    private Color Lit(Color color, Vector3 position)
    {
        if (_world == null || _singleBlock.HasValue) return color;
        int x = (int)MathF.Floor(position.X), y = (int)MathF.Floor(position.Y), z = (int)MathF.Floor(position.Z);
        return FlatLighting.Encode(color, SampleLight(new(x, y, z)));
    }

    private static Vector3 RotateCube(Vector3 point, BlockType block, int orientation)
        => WoodContent.IsLog(block)
            ? orientation == 1 ? new(point.Y, -point.X, point.Z) : new(point.X, -point.Z, point.Y)
            : orientation switch
            {
                1 => new(-point.Z, point.Y, point.X),
                2 => new(-point.X, point.Y, -point.Z),
                _ => new(point.Z, point.Y, -point.X)
            };

    private readonly record struct Face(Point3 Offset, Vector3 Normal, float Shade, Vector3 A, Vector3 B, Vector3 C, Vector3 D);
}
