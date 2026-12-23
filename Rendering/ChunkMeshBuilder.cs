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
    private int[] _texturePages=new int[4096];
    internal int[] TexturePages=>_texturePages;
    private bool[] _noShadow=new bool[4096];
    internal bool[] NoShadow=>_noShadow;
    internal bool HasMultiPageTextures {get;private set;}
    internal bool HasNonShadowGeometry {get;private set;}
    public int VertexCount { get; private set; }
    private VertexPositionColorTexture[] _textVertices=new VertexPositionColorTexture[256];
    public VertexPositionColorTexture[] TextVertices=>_textVertices;
    public int TextVertexCount {get;private set;}
    private VertexPositionColorTexture[] _translucentVertices=new VertexPositionColorTexture[1024];
    public VertexPositionColorTexture[] TranslucentVertices=>_translucentVertices;
    public int TranslucentVertexCount {get;private set;}
    internal bool FancyGraphics { get; set; } = true;
    internal SeasonProfile FoliageProfile { get; set; } = SeasonProfile.Summer;
    private World _world;
    private BlockLighting.Page _lightPage;
    private Chunk _buildingChunk;
    private readonly Chunk[] _halo = new Chunk[9];
    private long _haloOriginX, _haloOriginZ;
    private int _haloMissingMask;
    private bool _atCoordinateEdge, _hasRims;
    private int _sectionY;
    private bool _sectionEmpty, _sectionUniformOpaque;
    private readonly byte[] _columnBiomes = new byte[Chunk.Size * Chunk.Size];
    private readonly sbyte[] _columnGroundY = new sbyte[Chunk.Size * Chunk.Size];
    internal static readonly Color SnowyLeafTint = new(248, 250, 255);
    internal static readonly Color ConiferFrostSideTint = new(226, 240, 255);
    internal static readonly Color ConiferFrostTopTint = new(236, 246, 255);
    private BlockType _surfaceBlock;
    private bool _snowyLeaves;
    private bool _frostedConifer;
    private Color _seasonalTint;
    private bool _seasonalRecolor;
    private Color _grassTopTint, _grassSideTint;
    private bool _grassTopRecolor;
    private bool _noPuddleGrass;
    private Color _surfaceWoolTint=Color.White,_constructionTint=Color.White;
    private int _buildY,_buildZ;
    private Point3? _singleBlock;
    private Vector3 GeometryOrigin(Point3 cell)=>new(cell.X-(_singleBlock.HasValue?_world.OriginX:0),cell.Y,cell.Z-(_singleBlock.HasValue?_world.OriginZ:0));
    internal void BuildBlock(World world,Point3 cell)
    {
        BeginBuild(world,world.GetChunk(MDSM.Worlds.Streaming.Coordinates.FloorDiv(cell.X,16),MDSM.Worlds.Streaming.Coordinates.FloorDiv(cell.Z,16)));
        _singleBlock=cell;_buildY=cell.Y;_buildZ=(int)((cell.Z%16+16)%16);
        try{AdvanceBuild(long.MaxValue);}finally{_singleBlock=null;}
    }
    public void Clear()
    {
        VertexCount = TextVertexCount = TranslucentVertexCount = 0;
        HasMultiPageTextures = false;
        HasNonShadowGeometry = false;
        _world = null;
        _lightPage = null;
        _buildingChunk = null;
        Array.Clear(_halo);
    }

    public void AppendCube(BlockType block, Vector3 origin)
    {
        foreach (Face face in Faces)
            AddQuad(origin + face.A, origin + face.B, origin + face.C, origin + face.D,
                Blocks.Tile(block, face.Normal), new Color(DyePalette.Tint(block).ToVector3()*face.Shade), false);
    }

    public void AppendItem(BlockType block, Vector3 center)
    {
        float size = DroppedItem.Radius * 2;
        Vector3 origin = center - new Vector3(DroppedItem.Radius);
        BlockDefinition definition = Blocks.Get(block);
        if(definition.Shape is BlockShape.Fence or BlockShape.Gate)
        {
            int first=VertexCount;
            AppendFenceItem(definition.Shape,WoodContent.PlankTile(block));
            for(int i=first;i<VertexCount;i++)Vertices[i].Position=origin+Vertices[i].Position*size;
            return;
        }
        if(definition.Shape==BlockShape.Industrial){AppendIndustrial(block,origin,scale:size);return;}
        if(HouseholdElectrical.IsBlock(block)){AppendHousehold(null,default,block,origin,size);return;}
        if(GlassConstruction.Shape(block)||WoodenTrapdoors.Is(block)){AppendConstructionItem(block,origin,size);return;}
        if(definition.Shape==BlockShape.Vase)AppendVase(block,origin,size);
        else if(definition.Shape is BlockShape.Wire or BlockShape.Solar)AppendElectrical(block,origin,3,size);
        else if(definition.Shape==BlockShape.Cactus)AppendCactus(origin,size,null);
        else if (definition.Shape is BlockShape.Cross or BlockShape.Torch)
        {
            AddQuad(origin, origin + new Vector3(size, 0, size), origin + new Vector3(size, size, size),
                origin + new Vector3(0, size, 0), definition.SideTile, Color.White, true);
            AddQuad(origin + new Vector3(size, 0, 0), origin + new Vector3(0, 0, size),
                origin + new Vector3(0, size, size), origin + new Vector3(size, size, 0), definition.SideTile, Color.White, true);
        }
        else if(GlassMaterial(block)&&definition.Shape is BlockShape.Slab or BlockShape.Stairs)
            AppendGlassMask(definition.Shape==BlockShape.Slab?15:63,origin,block,size);
        else if(definition.Shape is BlockShape.Slab or BlockShape.Stairs or BlockShape.Sign)
        {
            if(definition.Shape==BlockShape.Sign){Box(new(0,.5f,.4375f),new(1,1,.5625f),definition.SideTile,true);Box(new(.4375f,0,.4375f),new(.5625f,.5f,.5625f),definition.SideTile,true);}
            else {Box(Vector3.Zero,new(1,.5f,1),definition.SideTile,true);if(definition.Shape==BlockShape.Stairs)Box(new(0,.5f,0),new(1,1,.5f),definition.SideTile,true);}
        }
        else if(definition.Shape==BlockShape.Door)
        {
            DoorBox(origin,origin+new Vector3(1,1,.1875f)*size,definition.SideTile,Vector3.Right);DoorBox(origin+Vector3.Up*size,origin+new Vector3(1,2,.1875f)*size,WoodContent.DoorUpperTile(block),Vector3.Right);
        }
        else if(definition.Shape==BlockShape.Pane)
        {
            Vector3 min=new(0,0,7f/16),max=new(1,1,9f/16);
            foreach(Face face in Faces)PaneFace(origin+min*size,origin+max*size,min,max,face,definition.SideTile,face.Normal.X!=0,block);
        }
        else if(block==BlockType.Carpet||WildlifeContent.IsRug(block)||definition.Shape is BlockShape.Snow or BlockShape.Farmland)
        {
            float height=block==BlockType.Carpet||WildlifeContent.IsRug(block)?1f/16:definition.Shape==BlockShape.Snow?3f/16:15f/16;
            int rows=block==BlockType.Carpet||WildlifeContent.IsRug(block)?1:definition.Shape==BlockShape.Snow?3:15;
            Vector3 extent=new(1,height,1);
            foreach(Face face in Faces)
                AddQuad(origin+face.A*extent*size,origin+face.B*extent*size,origin+face.C*extent*size,origin+face.D*extent*size,
                    Blocks.Tile(block,face.Normal),new Color(DyePalette.Tint(block).ToVector3()*face.Shade),false,
                    face.Normal.Y==0?new Rectangle(0,16-rows,16,rows):null);
        }
        else
            foreach (Face face in Faces)
                AddQuad(origin + face.A * size, origin + face.B * size, origin + face.C * size, origin + face.D * size,
                    Blocks.Tile(block,face.Normal), new Color(DyePalette.Tint(block).ToVector3()*face.Shade), false);
        void Box(Vector3 min,Vector3 max,int tile,bool cropped=false)
        {
            foreach(Face face in Faces)
            {
                Rectangle? region=null;
                if(cropped)
                {
                    Vector3 extent=max-min;
                    float u=face.Normal.X>0?1-max.Z:face.Normal.X<0?min.Z:face.Normal.Z<0?1-max.X:min.X;
                    float v=face.Normal.Y==0?1-max.Y:face.Normal.Y>0?min.Z:1-max.Z;
                    region=new((int)MathF.Round(u*16),(int)MathF.Round(v*16),Math.Max(1,(int)MathF.Round((face.Normal.X==0?extent.X:extent.Z)*16)),Math.Max(1,(int)MathF.Round((face.Normal.Y==0?extent.Y:extent.Z)*16)));
                }
                AddQuad(origin+(min+face.A*(max-min))*size,origin+(min+face.B*(max-min))*size,origin+(min+face.C*(max-min))*size,origin+(min+face.D*(max-min))*size,tile,new Color(DyePalette.Tint(block).ToVector3()*face.Shade),false,region);
            }
        }
    }

    internal void AppendInventoryItem(BlockType block)
    {
        Clear();var shape=Blocks.Get(block).Shape;
        if(shape==BlockShape.Torch){AppendTorch(null,new(0,0,0));return;}
        if(shape==BlockShape.Bed){AppendBed(new(0,0,0),0,false);AppendBed(new(0,0,-1),0,true);return;}
        if(shape is BlockShape.Fence or BlockShape.Gate){AppendFenceItem(shape,WoodContent.PlankTile(block));return;}
        AppendItem(block,Vector3.Zero);
        for(int i=0;i<VertexCount;i++)Vertices[i].Position=Vertices[i].Position/(DroppedItem.Radius*2);
        if(shape==BlockShape.Stairs)for(int i=0;i<VertexCount;i++)Vertices[i].Position=Vector3.Transform(Vertices[i].Position,Matrix.CreateRotationY(MathHelper.Pi));
    }

    private void AppendFenceItem(BlockShape shape,int plankTile=7)
    {
        Span<BoundingBox> parts=stackalloc BoundingBox[5];
        if(shape==BlockShape.Fence)
        {
            parts[0]=new(new(.375f,0,.375f),new(.625f,1,.625f));
            parts[1]=new(new(0,.3f,.4375f),new(.375f,.45f,.5625f));parts[2]=new(new(.625f,.3f,.4375f),new(1,.45f,.5625f));
            parts[3]=new(new(0,.7f,.4375f),new(.375f,.85f,.5625f));parts[4]=new(new(.625f,.7f,.4375f),new(1,.85f,.5625f));
        }
        else GateParts(parts,new(0,0,.4375f),new(1,1,.125f),false);
        AppendWoodModel(parts,Vector3.Zero,plankTile);
    }
    private static void GateParts(Span<BoundingBox> parts,Vector3 origin,Vector3 extent,bool thinX)
    {
        parts[0]=new(new(0,0,0),new(.125f,1,1));parts[1]=new(new(.875f,0,0),new(1,1,1));
        parts[2]=new(new(.125f,.3f,0),new(.875f,.45f,1));parts[3]=new(new(.125f,.7f,0),new(.875f,.85f,1));
        parts[4]=new(new(.4375f,.45f,0),new(.5625f,.7f,1));
        for(int i=0;i<5;i++){var min=parts[i].Min;var max=parts[i].Max;if(thinX){min=new(min.Z,min.Y,min.X);max=new(max.Z,max.Y,max.X);}parts[i]=new(origin+min*extent,origin+max*extent);}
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

    public void Build(World world, Chunk chunk)
    {BeginBuild(world,chunk);AdvanceBuild(long.MaxValue);}
    internal void BeginBuild(World world,Chunk chunk)
    {
        VertexCount = TextVertexCount = TranslucentVertexCount = 0;
        HasMultiPageTextures = false;
        HasNonShadowGeometry = false;
        _world=world;_lightPage=world.Lighting.GetPage(chunk.X,chunk.Z);
        _buildingChunk=chunk;_buildY=_buildZ=0;
        _sectionY=-1;_sectionEmpty=_sectionUniformOpaque=false;
        _hasRims=world.Industry.HasAnyRims;
        Array.Clear(_columnBiomes);
        Array.Fill(_columnGroundY, (sbyte)-1);
        _haloOriginX=chunk.OriginX;_haloOriginZ=chunk.OriginZ;_haloMissingMask=0;
        _atCoordinateEdge=world.IsInfinite && (!MDSM.Worlds.Streaming.Coordinates.Valid(chunk.OriginX-16,chunk.OriginZ-16) || !MDSM.Worlds.Streaming.Coordinates.Valid(chunk.OriginX+31,chunk.OriginZ+31));
        for(int dz=-1;dz<=1;dz++)
        for(int dx=-1;dx<=1;dx++)
        {
            int slot=(dz+1)*3+(dx+1);
            if(dx==0 && dz==0){_halo[slot]=chunk;continue;}
            Chunk neighbor=world.TryGetChunkAt(chunk.OriginX+dx*16,chunk.OriginZ+dz*16,out var found)?found:null;
            _halo[slot]=neighbor;
            if(world.IsInfinite && (neighbor==null || world.IsMeshMissing(chunk.X+dx,chunk.Z+dz)))
                _haloMissingMask|=1<<slot;
        }
    }
    private BlockType SampleHaloBlock(long wx,int wy,long wz)
    {
        if((uint)wy>=World.Height)return BlockType.Air;
        long dx=wx-_haloOriginX,dz=wz-_haloOriginZ;
        if((ulong)(dx+16)<48 && (ulong)(dz+16)<48)
        {
            if((ulong)dx<16 && (ulong)dz<16)return _buildingChunk.GetBlock((int)dx,wy,(int)dz);
            int gx=(int)(dx+16)>>4,gz=(int)(dz+16)>>4;
            Chunk c=_halo[gz*3+gx];
            if(c!=null)return c.GetBlock((int)dx&15,wy,(int)dz&15);
            if(!_world.IsInfinite)return BlockType.Air;
            return _atCoordinateEdge && !MDSM.Worlds.Streaming.Coordinates.Valid(wx,wz) ? BlockType.Air : BlockType.Bedrock;
        }
        return _world.GetBlock(wx,wy,wz);
    }
    internal bool TrySampleHaloBlock(long wx,int wy,long wz,out BlockType block)
    {
        if((uint)wy>=World.Height){block=BlockType.Air;return true;}
        long dx=wx-_haloOriginX,dz=wz-_haloOriginZ;
        if((ulong)(dx+16)<48 && (ulong)(dz+16)<48)
        {
            if((ulong)dx<16 && (ulong)dz<16){block=_buildingChunk.GetBlock((int)dx,wy,(int)dz);return true;}
            int gx=(int)(dx+16)>>4,gz=(int)(dz+16)>>4;
            int slot=gz*3+gx;
            if((_haloMissingMask&(1<<slot))!=0){block=BlockType.Air;return false;}
            Chunk c=_halo[slot];
            if(c!=null){block=c.GetBlock((int)dx&15,wy,(int)dz&15);return true;}
            block=BlockType.Air;return !_world.IsInfinite;
        }
        return _world.TryMeshBlock(new(wx,wy,wz),out block);
    }
    private Biome ColumnBiome(int x,int z,long worldX,long worldZ)
    {
        int idx=z*Chunk.Size+x;
        byte cached=_columnBiomes[idx];
        if(cached!=0)return (Biome)(cached-1);
        Biome b=_world.Climate.At(_world.MeshOriginX+worldX,_world.MeshOriginZ+worldZ);
        _columnBiomes[idx]=(byte)((int)b+1);
        return b;
    }
    private int ColumnTerrainGroundY(int x,int z)
    {
        int idx=z*Chunk.Size+x;
        sbyte cached=_columnGroundY[idx];
        if(cached>=0)return cached;
        int ground=0;
        for(int gy=World.Height-1;gy>=0;gy--)
        {
            BlockType b=_buildingChunk.GetBlock(x,gy,z);
            if(Blocks.IsOpaque(b)&&!WoodContent.IsLog(b)&&!WoodContent.IsLeaves(b))
            {ground=gy;break;}
        }
        _columnGroundY[idx]=(sbyte)ground;
        return ground;
    }
    internal bool AdvanceBuild(long deadline)
    {
        World world=_world;Chunk chunk=_buildingChunk;
        SeasonProfile activeProfile = FoliageProfile != SeasonProfile.Summer ? FoliageProfile : (world.Seasons?.Profile ?? SeasonProfile.Summer);
        Span<BoundingBox> boxes=stackalloc BoundingBox[9];
        Span<BoundingBox> gateParts=stackalloc BoundingBox[5];
        while(_buildY<World.Height)
        {
        int y=_buildY,z=_buildZ;
        int sec=y>>4;
        if(sec!=_sectionY)
        {
            _sectionY=sec;
            var section=chunk.Storage.Section(sec);
            if(section.BitsPerCell==0)
            {
                BlockType uniform=section.TypeAt(0);
                BlockDefinition uDef=Blocks.Get(uniform);
                _sectionEmpty=!Lava.IsLava(uniform) && (!uDef.Renderable || uDef.Shape==BlockShape.Fluid);
                _sectionUniformOpaque=!_sectionEmpty && uDef.Opaque && uDef.Shape==BlockShape.Cube
                    && !Blocks.GlassCube(uniform) && !World.OrientedBuilding(uniform) && !Blocks.HasPlacementOrientation(uniform)
                    && !HouseholdElectrical.IsBlock(uniform) && !GlassConstruction.Shape(uniform) && !WoodenTrapdoors.Is(uniform)
                    && uniform!=StoneMaterials.Concrete && !WoolMaterials.Block(uniform) && !GlassMaterial(uniform);
            }
            else
            {
                _sectionEmpty=_sectionUniformOpaque=false;
            }
        }
        if(!_singleBlock.HasValue && _sectionEmpty && _buildZ==0 && (y&15)==0)
        {
            _buildY+=16;
            continue;
        }
        bool skipInterior=!_singleBlock.HasValue && !_hasRims && _sectionUniformOpaque && (y&15) is >0 and <15 && z is >0 and <15;
        int xStep=skipInterior?15:1;
        for (int x = 0; x < Chunk.Size; x += xStep)
        {
            if(_singleBlock.HasValue&&_singleBlock.Value.X!=chunk.OriginX+x)continue;
            BlockType block = chunk.GetBlock(x, y, z);
            _surfaceBlock=block;
            BlockDefinition definition = Blocks.Get(block);
            if(Lava.IsLava(block))
            {
                Vector3 at=new(chunk.OriginX+x,y,chunk.OriginZ+z);
                foreach(Face face in Faces)
                {
                    BlockType adjacent=SampleHaloBlock(chunk.OriginX+x+face.Offset.X,y+face.Offset.Y,chunk.OriginZ+z+face.Offset.Z);
                    if(Lava.IsLava(adjacent)||Blocks.IsOpaque(adjacent))continue;
                    AddQuad(LavaVertex(world,at,face.A),LavaVertex(world,at,face.B),LavaVertex(world,at,face.C),LavaVertex(world,at,face.D),50,Color.White,face.Normal.Y>0);
                }
                continue;
            }
            if (!definition.Renderable || definition.Shape == BlockShape.Fluid)
                continue;

            long worldX = chunk.OriginX + x, worldZ = chunk.OriginZ + z;
            bool isLeaf = WoodContent.IsLeaves(block);
            _snowyLeaves = false;
            _frostedConifer = false;
            _seasonalTint = default;
            _seasonalRecolor = false;
            _grassTopTint = default;
            _grassSideTint = default;
            _grassTopRecolor = false;
            _noPuddleGrass = false;
            if (isLeaf)
            {
                if (CherryContent.IsLeaves(block))
                {
                    if (activeProfile == SeasonProfile.NuclearWinter)
                    {
                        _seasonalTint = new Color(138, 126, 128);
                        _seasonalRecolor = true;
                    }
                    else
                    {
                        _seasonalTint = CherryLeafColor(world.Seed, world.MeshOriginX + worldX, y, world.MeshOriginZ + worldZ);
                        _seasonalRecolor = false;
                    }
                }
                else
                {
                    WoodFamily leafFamily = WoodContent.TryFamily(block);
                    bool isConifer = leafFamily is { Species: WoodSpecies.Spruce or WoodSpecies.Fir or WoodSpecies.Pine or WoodSpecies.Larch };
                    Biome leafBiome = ColumnBiome(x, z, worldX, worldZ);
                    bool snowyCol = leafBiome is Biome.SnowyForest or Biome.IceFlats
                        || (leafBiome == Biome.AlpineHighlands && (isConifer || ColumnTerrainGroundY(x, z) >= world.Climate.AlpineSnowline(world.MeshOriginX + worldX, world.MeshOriginZ + worldZ) - 2));
                    _snowyLeaves = !isConifer && snowyCol;
                    _frostedConifer = isConifer && snowyCol && activeProfile != SeasonProfile.NuclearWinter;
                    if (activeProfile == SeasonProfile.Autumn && leafFamily != null && !_snowyLeaves)
                    {
                        if (leafFamily.Species == WoodSpecies.Maple)
                        {
                            _seasonalTint = MapleAutumnColor(world.Seed, world.MeshOriginX + worldX, y, world.MeshOriginZ + worldZ);
                            _seasonalRecolor = true;
                        }
                        else if (leafFamily.Species == WoodSpecies.Sycamore)
                        {
                            _seasonalTint = SycamoreAutumnColor(world.Seed, world.MeshOriginX + worldX, y, world.MeshOriginZ + worldZ);
                            _seasonalRecolor = true;
                        }
                        else if (leafFamily.Species == WoodSpecies.Willow)
                        {
                            Color wc = WillowAutumnColor(world.Seed, world.MeshOriginX + worldX, y, world.MeshOriginZ + worldZ);
                            _seasonalTint = leafBiome == Biome.WillowFen ? Color.Lerp(wc, new Color(188, 170, 52), 0.35f) : wc;
                            _seasonalRecolor = true;
                        }
                        else if (leafFamily.Species == WoodSpecies.Larch)
                        {
                            Color larchCol = LarchAutumnColor(world.Seed, world.MeshOriginX + worldX, y, world.MeshOriginZ + worldZ);
                            _seasonalTint = snowyCol ? Color.Lerp(larchCol, ConiferFrostSideTint, 0.24f) : larchCol;
                            _seasonalRecolor = true;
                            _frostedConifer = false;
                        }
                        else if (leafFamily.Species == WoodSpecies.Oak)
                        {
                            _seasonalTint = AutumnLeafColor(world.Seed, world.MeshOriginX + worldX, y, world.MeshOriginZ + worldZ);
                            _seasonalRecolor = true;
                        }
                        // Spruce, Fir, Pine stay evergreen in Autumn (with subtle frost in SnowyForest/IceFlats/Alpine)!
                    }
                    else if (activeProfile == SeasonProfile.NuclearWinter)
                    {
                        _seasonalTint = _snowyLeaves ? new Color(142, 144, 140) : new Color(116, 112, 104);
                        _seasonalRecolor = true;
                    }
                    else if (!_snowyLeaves && !isConifer && activeProfile is SeasonProfile.Summer or SeasonProfile.Spring)
                    {
                        if (leafBiome == Biome.WillowFen)
                        {
                            _seasonalTint = new Color(188, 224, 192);
                            _seasonalRecolor = false;
                        }
                        else if (leafBiome == Biome.DryScrublands)
                        {
                            _seasonalTint = new Color(220, 214, 152);
                            _seasonalRecolor = false;
                        }
                    }
                }
            }
            else if (block == BlockType.Grass && activeProfile != SeasonProfile.NuclearWinter)
            {
                Biome grassBiome = ColumnBiome(x, z, worldX, worldZ);
                _noPuddleGrass = grassBiome == Biome.IceFlats;
                if (TryBiomeGrassTint(grassBiome, activeProfile, out Color topTint, out Color sideTint))
                {
                    _grassTopTint = topTint;
                    _grassSideTint = sideTint;
                    _grassTopRecolor = true;
                }
            }
            else if (activeProfile == SeasonProfile.Winter && Blocks.Flower(block))
            {
                _seasonalTint = new Color(168, 186, 216);
                _seasonalRecolor = false;
            }
            else if (activeProfile == SeasonProfile.NuclearWinter)
            {
                if (Blocks.Flower(block) || block == DesertFloraContent.DesertMarigold || block == DesertFloraContent.Brittlebush)
                {
                    _seasonalTint = new Color(124, 120, 112);
                    _seasonalRecolor = true;
                }
                else if (block is BlockType.TallGrass or BlockType.DoubleTallGrassLower or BlockType.DoubleTallGrassUpper || WoodContent.IsSapling(block))
                {
                    _seasonalTint = new Color(110, 110, 100);
                    _seasonalRecolor = true;
                }
            }
            else if (block is BlockType.TallGrass or BlockType.DoubleTallGrassLower or BlockType.DoubleTallGrassUpper)
            {
                Biome tgBiome = ColumnBiome(x, z, worldX, worldZ);
                if (TryBiomeGrassTint(tgBiome, activeProfile, out Color tgTint, out _))
                {
                    _seasonalTint = tgTint;
                    _seasonalRecolor = true;
                }
            }
            Vector3 position = GeometryOrigin(new(worldX,y,worldZ));
            if(_hasRims && world.Industry.HiddenRim(new(worldX,y,worldZ)))continue;
            if(block==StoneMaterials.Concrete){AppendConcrete(world,new(worldX,y,worldZ));continue;}
            if(WoolMaterials.Block(block)){AppendWool(world,new(worldX,y,worldZ),block);continue;}
            if(WildlifeContent.IsRug(block))
            {
                StructureState rugState=world.Structure(new(worldX,y,worldZ));
                AppendPeltRug(position,block,rugState);
                continue;
            }
            if(block==WildlifeContent.MarshLantern)
            {
                Vector3 mn=position+new Vector3(.25f,0,.25f),size=new(.5f,.625f,.5f);
                foreach(Face face in Faces)
                {
                    int tile=face.Normal.Y!=0?WildlifeContent.MarshLanternTopTile:WildlifeContent.MarshLanternSideTile;
                    Rectangle reg=face.Normal.Y!=0?new Rectangle(4,4,8,8):new Rectangle(4,3,8,10);
                    AddQuad(mn+face.A*size,mn+face.B*size,mn+face.C*size,mn+face.D*size,tile,Color.White,false,reg);
                }
                continue;
            }
            if(block==WildlifeContent.AntlerTrophy)
            {
                Point3 s=world.Structure(new(worldX,y,worldZ)).Support;
                Vector3 mn,sz;
                if(s.Z<0){mn=position+new Vector3(.125f,.25f,0);sz=new(.75f,.5625f,.125f);}
                else if(s.Z>0){mn=position+new Vector3(.125f,.25f,.875f);sz=new(.75f,.5625f,.125f);}
                else if(s.X<0){mn=position+new Vector3(0,.25f,.125f);sz=new(.125f,.5625f,.75f);}
                else{mn=position+new Vector3(.875f,.25f,.125f);sz=new(.125f,.5625f,.75f);}
                foreach(Face face in Faces)
                {
                    Rectangle reg=face.Normal.Y!=0?new Rectangle(2,0,12,2):(s.Z!=0?(face.Normal.Z!=0?new Rectangle(2,3,12,9):new Rectangle(0,3,2,9)):(face.Normal.X!=0?new Rectangle(2,3,12,9):new Rectangle(0,3,2,9)));
                    AddQuad(mn+face.A*sz,mn+face.B*sz,mn+face.C*sz,mn+face.D*sz,WildlifeContent.AntlerTrophyTile,new(new Vector3(face.Shade)),false,reg);
                }
                // Branching 3D antlers projecting cleanly outward from the plaque
                Vector3 c=position+new Vector3(.5f,.56f,.5f);
                Vector3 outDir=new(-s.X,0,-s.Z);if(outDir==Vector3.Zero)outDir=new(0,0,1);
                Vector3 side=new(outDir.Z,0,-outDir.X);
                Vector3 baseP=c-outDir*.375f;
                int boneTile=5; // pale wood/ivory fallback cropped to thin beam
                foreach(float sgn in new[]{-1f,1f})
                {
                    Vector3 b1=baseP+side*(sgn*.18f)+outDir*.08f,s1=new(.0625f,.1875f,.0625f);
                    foreach(Face face in Faces)
                        AddQuad(b1-s1*.5f+face.A*s1,b1-s1*.5f+face.B*s1,b1-s1*.5f+face.C*s1,b1-s1*.5f+face.D*s1,boneTile,new(new Vector3(face.Shade)*.96f),false,new Rectangle(7,7,1,3));
                    Vector3 b2=baseP+side*(sgn*.28f)+outDir*.14f+new Vector3(0,.12f,0),s2=new(.0625f,.1875f,.0625f);
                    foreach(Face face in Faces)
                        AddQuad(b2-s2*.5f+face.A*s2,b2-s2*.5f+face.B*s2,b2-s2*.5f+face.C*s2,b2-s2*.5f+face.D*s2,boneTile,new(new Vector3(face.Shade)),false,new Rectangle(7,7,1,3));
                }
                continue;
            }
            if(GlassMaterial(block)){AppendGlass(world,new(worldX,y,worldZ),block);continue;}
            if(definition.Shape!=BlockShape.Cube)
            {
                if(definition.Shape==BlockShape.Industrial){AppendIndustrial(block,position,(world.Structure(new(worldX,y,worldZ)).Facing&1)!=0);continue;}
                if(HouseholdElectrical.IsBlock(block)){AppendHousehold(world,new(worldX,y,worldZ),block,position);continue;}
                if(GlassConstruction.Shape(block)||WoodenTrapdoors.Is(block)){AppendConstruction(world,new(worldX,y,worldZ),block);continue;}
                if(definition.Shape is BlockShape.Wire or BlockShape.Solar)
                {var cell=new Point3(worldX,y,worldZ);AppendElectrical(block,position,ElectricalGeometry.Connections(world,cell),raised:ElectricalGeometry.RaisedConnections(world,cell));continue;}
                if(definition.Shape==BlockShape.Vase){AppendVase(block,position,cell:new(worldX,y,worldZ));continue;}
                if(World.OrientedBuilding(block))
                {AppendBuilding(world,new(worldX,y,worldZ),block,boxes);continue;}
                if(definition.Shape==BlockShape.Cactus){AppendCactus(position,1,world);continue;}
                if(definition.Shape==BlockShape.Bed)
                {AppendBed(new(worldX,y,worldZ),world.Structure(new(worldX,y,worldZ)).Facing,block==BlockType.BedHead);continue;}
                if (definition.Shape == BlockShape.Torch)
                {
                    AppendTorch(world, new(worldX,y,worldZ));
                    continue;
                }
                if (definition.Shape == BlockShape.Pane)
                {
                    int connections=world.PaneConnections(new(worldX,y,worldZ));
                    var renderCell=_singleBlock.HasValue?new Point3(worldX-world.OriginX,y,worldZ-world.OriginZ):new Point3(worldX,y,worldZ);
                    int count=World.PaneBoxes(renderCell,connections,boxes),direction=-1;
                    for(int box=0;box<count;box++)
                    {
                        if(box>0){do{direction++;}while((connections&(1<<direction))==0);}
                        foreach(Face face in Faces)
                        {
                            int bit=face.Offset.X<0?1:face.Offset.X>0?2:face.Offset.Z<0?4:face.Offset.Z>0?8:0;
                            if(box==0 && (connections&bit)!=0 || box>0 && (bit==(1<<direction) || bit==(1<<(direction^1))))continue;
                            bool endCap=box==0 && bit!=0 && (bit<=2?(connections&12)==0:(connections&3)==0);
                            PaneFace(boxes[box].Min,boxes[box].Max,boxes[box].Min-position,boxes[box].Max-position,face,definition.SideTile,endCap,block);
                        }
                    }
                    continue;
                }
                if(definition.Shape is BlockShape.Farmland or BlockShape.Snow or BlockShape.Fence or BlockShape.Gate or BlockShape.Door)
                {
                    int count=world.BlockBoxes(new(worldX,y,worldZ),boxes);
                    if(definition.Shape==BlockShape.Door)
                    {
                        var state=world.Structure(new(worldX,y,worldZ));
                        int facing=((state.Facing&3)+(state.Open?(state.Facing&4)!=0?3:1:0))%4;
                        Vector3 hinge=facing switch{0=>Vector3.Right,1=>Vector3.Backward,2=>Vector3.Left,_=>Vector3.Forward};
                        if((state.Facing&4)!=0)hinge=-hinge;if(state.Open)hinge=-hinge;
                        for(int i=0;i<count;i++)DoorBox(boxes[i].Min,boxes[i].Max,definition.SideTile,hinge);
                        continue;
                    }
                    if(definition.Shape==BlockShape.Gate)
                    {
                        var bounds=boxes[0];Vector3 extent=bounds.Max-bounds.Min;bool thinX=extent.X<extent.Z;
                        GateParts(gateParts,bounds.Min,extent,thinX);AppendWoodModel(gateParts,position,WoodContent.PlankTile(block));
                        continue;
                    }
                    if(definition.Shape==BlockShape.Fence)
                    {
                        for(int i=1;i<count;i++)
                        {
                            var rail=boxes[i];
                            if(rail.Max.X-rail.Min.X>rail.Max.Z-rail.Min.Z){if(rail.Min.X<boxes[0].Min.X)rail.Max.X=boxes[0].Min.X;else rail.Min.X=boxes[0].Max.X;}
                            else {if(rail.Min.Z<boxes[0].Min.Z)rail.Max.Z=boxes[0].Min.Z;else rail.Min.Z=boxes[0].Max.Z;}
                            boxes[i]=rail;
                        }
                        AppendWoodModel(boxes[..count],position,WoodContent.PlankTile(block));continue;
                    }
                    for(int i=0;i<count;i++)foreach(Face face in Faces)
                    {
                        if(definition.Shape==BlockShape.Snow)
                        {
                            BlockType adjacent=SampleHaloBlock(worldX+face.Offset.X,y+face.Offset.Y,worldZ+face.Offset.Z);
                            // The block in the voxel above starts well above this
                            // layer's top, so it cannot occlude the exposed snow face.
                            if(face.Normal.Y<=0 && Blocks.IsOpaque(adjacent) || face.Normal.Y==0 && adjacent==BlockType.Snow)continue;
                        }
                        Vector3 size=boxes[i].Max-boxes[i].Min;
                        AddQuad(boxes[i].Min+face.A*size,boxes[i].Min+face.B*size,boxes[i].Min+face.C*size,boxes[i].Min+face.D*size,Blocks.Tile(block,face.Normal),new Color(new Vector3(face.Shade)),false,
                            definition.Shape==BlockShape.Snow && face.Normal.Y==0?new Rectangle(0,13,16,3)
                            :definition.Shape==BlockShape.Farmland && face.Normal.Y==0?new Rectangle(0,1,16,15):null);
                    }
                    continue;
                }
                if (definition.Shape == BlockShape.Crop)
                {
                    int heightPx = Blocks.CropVisualPixels(block);
                    float height = heightPx / 16f;
                    float baseY = Blocks.Soil(SampleHaloBlock(worldX, y - 1, worldZ)) ? -1f / 16f : 0f;
                    var region = new Rectangle(0, 16 - heightPx, 16, heightPx);
                    for (int plane = 0; plane < 2; plane++)
                    {
                        float offset = plane == 0 ? .25f : .75f;
                        AddQuad(position + new Vector3(offset, baseY, 0), position + new Vector3(offset, baseY, 1),
                            position + new Vector3(offset, baseY + height, 1), position + new Vector3(offset, baseY + height, 0), definition.SideTile, Color.White, true, region);
                        AddQuad(position + new Vector3(0, baseY, offset), position + new Vector3(1, baseY, offset),
                            position + new Vector3(1, baseY + height, offset), position + new Vector3(0, baseY + height, offset), definition.SideTile, Color.White, true, region);
                    }
                    continue;
                }
                if(definition.Shape==BlockShape.Fire){AppendFire(world,new(worldX,y,worldZ));continue;}
                if (definition.Shape == BlockShape.Cross)
                {
                    float height=block==BlockType.DeadBush?Blocks.PlantHeight(block):1;
                    int tile=DesertFloraContent.CrossTile(world,new(worldX,y,worldZ),block,definition.SideTile);
                    AddQuad(position + new Vector3(0.1f, 0, 0.1f), position + new Vector3(0.9f, 0, 0.9f),
                        position + new Vector3(0.9f, height, 0.9f), position + new Vector3(0.1f, height, 0.1f), tile, Color.White, true);
                    AddQuad(position + new Vector3(0.9f, 0, 0.1f), position + new Vector3(0.1f, 0, 0.9f),
                        position + new Vector3(0.1f, height, 0.9f), position + new Vector3(0.9f, height, 0.1f), tile, Color.White, true);
                    continue;
                }
            }
            int orientation=Blocks.HasPlacementOrientation(block) && world.Structures.TryGetValue(new(worldX,y,worldZ),out var placement)
                ? placement.Facing : 0;
            bool isGrass=block==BlockType.Grass;
            bool snowyGrass=isGrass && SampleHaloBlock(worldX,y+1,worldZ)==BlockType.Snow;
            bool isGlassCube=Blocks.GlassCube(block);
            bool isTranslucentIce=IceContent.IsIce(block) && !_singleBlock.HasValue;
            foreach (Face face in Faces)
            {
                // World queries include adjacent chunks and return air beyond finite edges.
                Vector3 normal=orientation==0 ? face.Normal : RotateCube(face.Normal,block,orientation);
                int nx=(int)normal.X,ny=(int)normal.Y,nz=(int)normal.Z;
                BlockType neighbor=SampleHaloBlock(worldX+nx,y+ny,worldZ+nz);
                bool isNeighborLeaf=WoodContent.IsLeaves(neighbor);
                // A thin, non-opaque snow layer must never remove the terrain's
                // supporting top face (including during asynchronous snow edits).
                bool opaqueNeighbor = Blocks.IsOpaque(neighbor) || (!FancyGraphics && isNeighborLeaf);
                if (opaqueNeighbor&&(!_hasRims||!world.Industry.HiddenRim(new(worldX+face.Offset.X,y+face.Offset.Y,worldZ+face.Offset.Z))) || isGlassCube && Blocks.GlassCube(neighbor) || isTranslucentIce && IceContent.IsIce(neighbor))
                    continue;
                // Smart interior leaf culling in Fancy mode: keep all outer (depth 0) and 1-deep
                // faces for lush airy silhouettes, while culling deep interior leaf faces (>=2 deep).
                if (FancyGraphics && isLeaf && isNeighborLeaf && !_singleBlock.HasValue)
                {
                    BlockType beyond = SampleHaloBlock(worldX + nx * 2, y + ny * 2, worldZ + nz * 2);
                    if (Blocks.IsOpaque(beyond) || WoodContent.IsLeaves(beyond))
                        continue;
                }

                int tile = isGrass && face.Normal.Y==0 && snowyGrass ? Blocks.SnowyGrassTile : Blocks.Tile(block, face.Normal);
                if(block==BlockType.PowerSwitch && face.Normal.Z<0 && world.Structure(new(worldX,y,worldZ)).Open)tile=110;
                if(ElectricalNetwork.IsGate(block) && face.Normal.Z>0)tile=111;
                bool skipShadow = isLeaf && isNeighborLeaf;
                // Two-layer Grass side rendering for biome-tinted non-snowy columns:
                // untinted Dirt base (tile 2) + grayscale fringe overlay (tile 212) sharing identical vertices and top biome tint.
                if(isGrass && face.Normal.Y==0 && !snowyGrass && _grassTopTint.A>0 && orientation==0)
                {
                    Color faceShade=new(new Vector3(face.Shade));
                    AddQuad(position+face.A,position+face.B,position+face.C,position+face.D,2,faceShade,false,translucent:false,noShadow:false);
                    AddQuad(position+face.A,position+face.B,position+face.C,position+face.D,Blocks.GrassSideOverlayTile,faceShade,false,translucent:false,noShadow:true);
                    continue;
                }
                // Shading changes RGB only: reducing vertex alpha would discard dark leaf faces.
                if(orientation==0)
                    AddQuad(position+face.A,position+face.B,position+face.C,position+face.D,tile,new(new Vector3(face.Shade)),false,translucent:isTranslucentIce,noShadow:skipShadow);
                else
                {
                    // Rotate the corners with their UVs so sideways bark and machine tops rotate too.
                    float shade=normal.Y>0 ? Faces[2].Shade : normal.Y<0 ? Faces[3].Shade : normal.X!=0 ? Faces[0].Shade : Faces[4].Shade;
                    Vector3 center=new(.5f);
                    Vector3 Corner(Vector3 p)=>position+center+RotateCube(p-center,block,orientation);
                    AddQuad(Corner(face.A),Corner(face.B),Corner(face.C),Corner(face.D),tile,new(new Vector3(shade)),false,translucent:isTranslucentIce,noShadow:skipShadow);
                }
            }
        }
        if(_singleBlock.HasValue)return true;
        if(++_buildZ==Chunk.Size){_buildZ=0;_buildY++;}
        if(Stopwatch.GetTimestamp()>=deadline)return false;
        }
        return true;
    }

    private void AppendTorch(World world, Point3 cell)
    {
        // Tile 43's existing sprite is two pixels wide and ten tall. The item keeps
        // using the full tile; only the placed cuboid samples these narrow regions.
        const float halfWidth = 1f / 16, height = 10f / 16;
        Point3 support = world==null?new(0,-1,0):world.Structure(cell).Support;
        Vector3 pivot = new(.5f,0,.5f);
        Matrix rotation = Matrix.Identity;
        if (support.Y == 0)
        {
            const float angle = MathHelper.PiOver4 / 2; // 22.5 degrees from vertical.
            Vector3 towardWall = new(support.X,0,support.Z);
            rotation = Matrix.CreateFromAxisAngle(Vector3.Cross(Vector3.Up,-towardWall),angle);
            // Rotate about the lower end; its inner edge touches the supporting wall.
            pivot += towardWall * (.5f - halfWidth * MathF.Cos(angle));
            pivot.Y = .2f; // Preserve the existing wall attachment height.
        }
        Matrix transform = rotation * Matrix.CreateTranslation(GeometryOrigin(cell)+pivot);
        Vector3 min = new(-halfWidth,0,-halfWidth), size = new(halfWidth*2,height,halfWidth*2);
        Rectangle tile = TextureAtlas.Source(Blocks.Get(BlockType.Torch).SideTile);
        foreach (Face face in Faces)
        {
            int firstRow = face.Normal.Y < 0 ? 14 : 6;
            int rows = face.Normal.Y == 0 ? 10 : 2;
            float left = (tile.X+7f+TextureAtlas.EdgeInset)/TextureAtlas.TerrainWidth, right = (tile.X+9f-TextureAtlas.EdgeInset)/TextureAtlas.TerrainWidth;
            float top = (tile.Y+firstRow+TextureAtlas.EdgeInset)/TextureAtlas.TerrainHeight, bottom = (tile.Y+firstRow+rows-TextureAtlas.EdgeInset)/TextureAtlas.TerrainHeight;
            Color color = Lit(new Color(new Vector3(face.Shade)),new(cell.X+.5f,cell.Y+.5f,cell.Z+.5f));
            Vector3 At(Vector3 corner) => Vector3.Transform(min+corner*size,transform);
            var a = new VertexPositionColorTexture(At(face.A),color,new(left,bottom));
            var b = new VertexPositionColorTexture(At(face.B),color,new(right,bottom));
            var c = new VertexPositionColorTexture(At(face.C),color,new(right,top));
            var d = new VertexPositionColorTexture(At(face.D),color,new(left,top));
            if (VertexCount+6>_vertices.Length) Array.Resize(ref _vertices,_vertices.Length*2);
            if(_texturePages.Length<VertexCount+6)Array.Resize(ref _texturePages,_vertices.Length);
            Array.Fill(_texturePages,0,VertexCount,6);
            _vertices[VertexCount++]=a;_vertices[VertexCount++]=c;_vertices[VertexCount++]=b;
            _vertices[VertexCount++]=a;_vertices[VertexCount++]=d;_vertices[VertexCount++]=c;
        }
    }

    private void AppendCactus(Vector3 origin,float scale,World world)
    {
        Vector3 min=new(1f/16,0,1f/16),extent=new(14f/16,1,14f/16);
        foreach(var face in Faces)
        {
            if(world!=null && face.Offset.Y!=0)
            {BlockType neighbor=world.GetBlock((int)origin.X,(int)origin.Y+face.Offset.Y,(int)origin.Z);if(neighbor==BlockType.Cactus || Blocks.IsOpaque(neighbor))continue;}
            Rectangle region=face.Normal.Y==0?new(1,0,14,16):new(1,1,14,14);
            AddQuad(origin+(min+face.A*extent)*scale,origin+(min+face.B*extent)*scale,origin+(min+face.C*extent)*scale,origin+(min+face.D*extent)*scale,
                Blocks.Get(BlockType.Cactus).Tile(face.Normal),new Color(new Vector3(face.Shade)),false,region);
        }
    }
    private void AppendBuilding(World world,Point3 cell,BlockType block,Span<BoundingBox> boxes)
    {
        Vector3 origin=GeometryOrigin(cell);int tile=Blocks.Get(block).SideTile;
        if(WoodContent.IsSign(block))
        {
            var state=world.Structure(cell);var renderCell=_singleBlock.HasValue?new Point3(cell.X-world.OriginX,cell.Y,cell.Z-world.OriginZ):cell;Matrix transform=World.SignTransform(renderCell,state);bool wall=state.Support.Y==0;
            SignBox(new(-.5f,wall?.25f:.5f,-.0625f),new(.5f,wall?.75f:1,.0625f));
            if(!wall)SignBox(new(-.0625f,0,-.0625f),new(.0625f,.5f,.0625f));
            if(world.Signs.TryGetValue(cell,out string text))
            {
                string[] lines=text.Split('\n');
                for(int line=0;line<lines.Length;line++)for(int ch=0;ch<lines[line].Length;ch++)
                {
                    if(lines[line][ch]==' ')continue;
                    float dot=SignTextPixelSize(lines[line].Length);
                    float left=(ch*6-lines[line].Length*3)*dot,top=(wall?.725f:.975f)-line*.12f;
                    for(int side=-1;side<=1;side+=2)
                    {
                        Vector3 a=Vector3.Transform(new(left*side,top-dot*7,.0635f*side),transform),b=Vector3.Transform(new((left+dot*5)*side,top-dot*7,.0635f*side),transform),
                            c=Vector3.Transform(new((left+dot*5)*side,top,.0635f*side),transform),d=Vector3.Transform(new(left*side,top,.0635f*side),transform);
                        AddQuad(a,b,c,d,PixelFont.SignTile(lines[line][ch]),Color.Black,false,new(0,0,5,7),text:true);
                    }
                }
            }
            void SignBox(Vector3 min,Vector3 max)
            {
                Vector3 size=max-min;
                foreach(var face in Faces)
                {
                    int width=Math.Max(1,(int)MathF.Round((face.Normal.X==0?size.X:size.Z)*16)),height=Math.Max(1,(int)MathF.Round((face.Normal.Y==0?size.Y:size.Z)*16));
                    AddQuad(Vector3.Transform(min+face.A*size,transform),Vector3.Transform(min+face.B*size,transform),Vector3.Transform(min+face.C*size,transform),Vector3.Transform(min+face.D*size,transform),tile,new Color(new Vector3(face.Shade)),false,new(0,0,width,height));
                }
            }
            return;
        }
        int count=world.BlockBoxes(cell,boxes);int mask=0;
        for(int y=0;y<2;y++)for(int z=0;z<2;z++)for(int x=0;x<2;x++)
        {
            Vector3 p=origin+new Vector3(x*.5f+.25f,y*.5f+.25f,z*.5f+.25f);
            for(int i=0;i<count;i++)if(boxes[i].Contains(p)!=ContainmentType.Disjoint){mask|=1<<(x+2*z+4*y);break;}
        }
        for(int y=0;y<2;y++)for(int z=0;z<2;z++)for(int x=0;x<2;x++)
        {
            if((mask&(1<<(x+2*z+4*y)))==0)continue;
            Vector3 min=new(x*.5f,y*.5f,z*.5f),max=min+new Vector3(.5f);
            foreach(var face in Faces)
            {
                long nx=x+face.Offset.X,nz=z+face.Offset.Z;int ny=y+face.Offset.Y;
                if(nx>=0 && nx<2 && ny>=0 && ny<2 && nz>=0 && nz<2)
                {if((mask&(1<<checked((int)(nx+2*nz+4*ny))))!=0)continue;}
                else if(Blocks.IsOpaque(world.GetBlock(cell.X+face.Offset.X,cell.Y+face.Offset.Y,cell.Z+face.Offset.Z)))continue;
                float u=face.Normal.X>0?1-max.Z:face.Normal.X<0?min.Z:face.Normal.Z<0?1-max.X:min.X;
                float v=face.Normal.Y==0?1-max.Y:face.Normal.Y>0?min.Z:1-max.Z;
                AddQuad(origin+min+face.A*.5f,origin+min+face.B*.5f,origin+min+face.C*.5f,origin+min+face.D*.5f,tile,new Color(new Vector3(face.Shade)),false,new((int)(u*16),(int)(v*16),8,8));
            }
        }
    }

    private readonly record struct RugRect(int X0, int Z0, int X1, int Z1);

    private static readonly RugRect[] BearMultiRects =
    {
        new(12, 0, 20, 2), new(10, 2, 22, 5), new(9, 5, 23, 8),
        new(8, 3, 10, 5), new(22, 3, 24, 5),
        new(5, 8, 27, 16), new(6, 16, 26, 28), new(5, 28, 27, 38), new(8, 38, 24, 42),
        new(12, 42, 20, 45), new(14, 45, 18, 48),
        new(2, 8, 5, 14), new(0, 7, 2, 13), new(27, 8, 30, 14), new(30, 7, 32, 13),
        new(2, 30, 5, 37), new(0, 32, 2, 38), new(27, 30, 30, 37), new(30, 32, 32, 38),
    };
    private static readonly RugRect[] WolfMultiRects =
    {
        new(13, 0, 19, 2), new(11, 2, 21, 5), new(9, 5, 23, 8),
        new(9, 2, 11, 5), new(21, 2, 23, 5),
        new(6, 8, 26, 14), new(8, 14, 24, 21), new(7, 21, 25, 25),
        new(12, 25, 20, 29), new(13, 29, 19, 32),
        new(3, 8, 6, 13), new(1, 7, 3, 12), new(26, 8, 29, 13), new(29, 7, 31, 12),
        new(3, 20, 7, 24), new(1, 21, 3, 25), new(25, 20, 29, 24), new(29, 21, 31, 25),
    };
    private static readonly RugRect[] CoyoteMultiRects =
    {
        new(6, 0, 10, 2), new(5, 2, 11, 6), new(4, 2, 5, 5), new(11, 2, 12, 5),
        new(3, 6, 13, 16), new(4, 16, 12, 20),
        new(6, 20, 10, 26), new(5, 26, 11, 30), new(6, 30, 10, 32),
        new(1, 7, 3, 11), new(13, 7, 15, 11), new(1, 15, 3, 19), new(13, 15, 15, 19),
    };
    private static readonly RugRect[] FoxMultiRects =
    {
        new(6, 1, 10, 3), new(5, 3, 11, 7), new(3, 2, 5, 6), new(11, 2, 13, 6),
        new(4, 7, 12, 16), new(5, 16, 11, 18),
        new(5, 18, 11, 22), new(4, 22, 12, 28), new(5, 28, 11, 31), new(6, 31, 10, 32),
        new(2, 8, 4, 11), new(12, 8, 14, 11), new(2, 14, 4, 17), new(12, 14, 14, 17),
    };
    private static readonly RugRect[] TigerMultiRects =
    {
        // Sleeker big-cat 2x3 splayed hide with long striped tail extending to z=48.
        new(12, 0, 20, 2), new(10, 2, 22, 6), new(9, 6, 23, 8),
        new(8, 3, 10, 5), new(22, 3, 24, 5),
        new(6, 8, 26, 16), new(7, 16, 25, 28), new(6, 28, 26, 35), new(9, 35, 23, 38),
        new(13, 38, 19, 43), new(14, 43, 18, 48),
        new(3, 9, 6, 14), new(1, 8, 3, 12), new(26, 9, 29, 14), new(29, 8, 31, 12),
        new(3, 29, 6, 34), new(1, 31, 3, 36), new(26, 29, 29, 34), new(29, 31, 31, 36),
    };

    private static bool RugMaskAt(RugRect[] rects, int x, int z)
    {
        for (int i = 0; i < rects.Length; i++)
        {
            RugRect r = rects[i];
            if (x >= r.X0 && x < r.X1 && z >= r.Z0 && z < r.Z1) return true;
        }
        return false;
    }

    private void AppendPeltRug(Vector3 origin, BlockType block, StructureState state)
    {
        int facing = state.Facing & 3;
        const float h = 1f / 16f;
        Vector3 center = new(0.5f, 0f, 0.5f);

        // Legacy 1x1 rug fallback (Support.Y != 0)
        if (state.Support.Y != 0)
        {
            int legacyTile = Blocks.Tile(block, Vector3.Up);
            bool bushyTail = block != WildlifeContent.BearskinRug;
            EmitRugPart(origin, center, facing, legacyTile, 3, 3, 13, 12, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 5, 1, 11, 3, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 6, 0, 10, 1, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 6, 12, 10, 14, true, true, true, true);
            if (bushyTail) EmitRugPart(origin, center, facing, legacyTile, 6, 14, 10, 16, true, true, true, true);
            else EmitRugPart(origin, center, facing, legacyTile, 7, 14, 9, 16, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 1, 2, 3, 5, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 0, 2, 1, 4, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 13, 2, 15, 5, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 15, 2, 16, 4, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 1, 10, 3, 13, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 0, 11, 1, 13, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 13, 10, 15, 13, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 15, 11, 16, 13, true, true, true, true);
            return;
        }

        // Seamless multi-block splayed hide mesh clipped to tile (u, v).
        int u = (int)state.Support.X, v = (int)state.Support.Z;
        var (rw, rl) = World.RugDimensions(block);
        if (u < 0 || u >= rw || v < 0 || v >= rl) return;
        int tile = WildlifeContent.MultiRugTile(block, u, v);
        RugRect[] rects = block == WildlifeContent.BearskinRug ? BearMultiRects
            : block == WildlifeContent.TigerskinRug ? TigerMultiRects
            : block == WildlifeContent.WolfskinRug ? WolfMultiRects
            : block == WildlifeContent.CoyoteskinRug ? CoyoteMultiRects
            : FoxMultiRects;
        int ox = u * 16, oz = v * 16;
        for (int i = 0; i < rects.Length; i++)
        {
            RugRect r = rects[i];
            int cx0 = Math.Max(r.X0, ox), cz0 = Math.Max(r.Z0, oz);
            int cx1 = Math.Min(r.X1, ox + 16), cz1 = Math.Min(r.Z1, oz + 16);
            if (cx0 >= cx1 || cz0 >= cz1) continue;
            int tx0 = cx0 - ox, tz0 = cz0 - oz, tx1 = cx1 - ox, tz1 = cz1 - oz;
            // Top & bottom faces for the exact clipped sub-rect.
            EmitRugPart(origin, center, facing, tile, tx0, tz0, tx1, tz1, false, false, false, false, true);
            // Exact exposed 1-texel perimeter side runs (zero internal/cross-block seams, zero open gaps).
            EmitSideRunsZ(origin, center, facing, tile, cx1, tx1 - 1, cz0, cz1, ox, oz, +1);
            EmitSideRunsZ(origin, center, facing, tile, cx0 - 1, tx0, cz0, cz1, ox, oz, -1);
            EmitSideRunsX(origin, center, facing, tile, cz1, tz1 - 1, cx0, cx1, ox, oz, +1);
            EmitSideRunsX(origin, center, facing, tile, cz0 - 1, tz0, cx0, cx1, ox, oz, -1);
        }

        void EmitSideRunsZ(Vector3 orig, Vector3 ctr, int rot, int rugTile, int neighborX, int texX, int zStart, int zEnd, int tileOx, int tileOz, int signX)
        {
            int z = zStart;
            while (z < zEnd)
            {
                if (RugMaskAt(rects, neighborX, z)) { z++; continue; }
                int runStart = z;
                while (z < zEnd && !RugMaskAt(rects, neighborX, z)) z++;
                int lx = signX > 0 ? texX : texX;
                EmitRugPart(orig, ctr, rot, rugTile, lx, runStart - tileOz, lx + 1, z - tileOz, signX > 0, signX < 0, false, false, false);
            }
        }

        void EmitSideRunsX(Vector3 orig, Vector3 ctr, int rot, int rugTile, int neighborZ, int texZ, int xStart, int xEnd, int tileOx, int tileOz, int signZ)
        {
            int x = xStart;
            while (x < xEnd)
            {
                if (RugMaskAt(rects, x, neighborZ)) { x++; continue; }
                int runStart = x;
                while (x < xEnd && !RugMaskAt(rects, x, neighborZ)) x++;
                EmitRugPart(orig, ctr, rot, rugTile, runStart - tileOx, texZ, x - tileOx, texZ + 1, false, false, signZ > 0, signZ < 0, false);
            }
        }

        void EmitRugPart(Vector3 orig, Vector3 ctr, int rot, int rugTile, int tx0, int tz0, int tx1, int tz1, bool drawPosX, bool drawNegX, bool drawPosZ, bool drawNegZ, bool drawTopBottom = true)
        {
            float x0 = tx0 / 16f, z0 = tz0 / 16f;
            float sx = (tx1 - tx0) / 16f, sz = (tz1 - tz0) / 16f;
            int w = tx1 - tx0, d = tz1 - tz0;
            Vector3 mn = new(x0, 0f, z0);
            Vector3 ext = new(sx, h, sz);

            Vector3 Rot(Vector3 local)
            {
                Vector3 p = local - ctr;
                Vector3 rv = rot switch
                {
                    1 => new(-p.Z, p.Y, p.X),
                    2 => new(-p.X, p.Y, -p.Z),
                    3 => new(p.Z, p.Y, -p.X),
                    _ => p
                };
                return orig + ctr + rv;
            }

            foreach (Face face in Faces)
            {
                if (face.Normal.Y != 0 && !drawTopBottom) continue;
                if (face.Normal.X > 0 && !drawPosX) continue;
                if (face.Normal.X < 0 && !drawNegX) continue;
                if (face.Normal.Z > 0 && !drawPosZ) continue;
                if (face.Normal.Z < 0 && !drawNegZ) continue;

                Rectangle reg;
                bool transpose = false, flipU = false;
                if (face.Normal.Y != 0)
                    reg = new(tx0, tz0, w, d);
                else if (face.Normal.Z > 0)
                    reg = new(tx0, tz1 - 1, w, 1);
                else if (face.Normal.Z < 0)
                {
                    reg = new(tx0, tz0, w, 1);
                    flipU = true;
                }
                else if (face.Normal.X > 0)
                {
                    reg = new(tx1 - 1, tz0, 1, d);
                    transpose = true;
                }
                else
                {
                    reg = new(tx0, tz0, 1, d);
                    transpose = true;
                }
                AddQuad(
                    Rot(mn + face.A * ext),
                    Rot(mn + face.B * ext),
                    Rot(mn + face.C * ext),
                    Rot(mn + face.D * ext),
                    rugTile,
                    new Color(new Vector3(face.Shade)),
                    false,
                    reg,
                    transpose,
                    flipU);
            }
        }
    }

    private void AppendWoodFace(Vector3 min,Vector3 max,Vector3 origin,Face face,int plankTile=7)
    {
        Vector3 size=max-min,localMin=min-origin,localMax=max-origin;
            float u=face.Normal.X>0?1-localMax.Z:face.Normal.X<0?localMin.Z:face.Normal.Z<0?1-localMax.X:localMin.X;
            float v=face.Normal.Y==0?1-localMax.Y:face.Normal.Y>0?localMin.Z:1-localMax.Z;
            int width=Math.Max(1,(int)MathF.Round((face.Normal.X==0?size.X:size.Z)*16));
            int height=Math.Max(1,(int)MathF.Round((face.Normal.Y==0?size.Y:size.Z)*16));
            var region=new Rectangle(Math.Clamp((int)MathF.Round(u*16),0,16-width),Math.Clamp((int)MathF.Round(v*16),0,16-height),width,height);
            AddQuad(min+face.A*size,min+face.B*size,min+face.C*size,min+face.D*size,plankTile,new Color(new Vector3(face.Shade)),false,region);
    }
    private void DoorBox(Vector3 min,Vector3 max,int tile,Vector3 hinge)
    {
        Vector3 size=max-min;bool thinX=size.X<size.Z;
        foreach(Face face in Faces)
        {
            Rectangle? region=null;bool transpose=false,flipU=false;
            if(face.Normal.Y!=0)
            {
                region=new(0,face.Normal.Y>0?0:13,16,3);transpose=thinX;
                flipU=thinX?(face.Normal.Y>0?hinge.Z>0:hinge.Z<0):hinge.X>0;
            }
            else if(thinX?face.Normal.Z!=0:face.Normal.X!=0)
                region=new(Vector3.Dot(face.Normal,hinge)>0?13:0,0,3,16);
            AddQuad(min+face.A*size,min+face.B*size,min+face.C*size,min+face.D*size,tile,new Color(new Vector3(face.Shade)),false,region,transpose,flipU);
        }
    }
    private void PaneFace(Vector3 min,Vector3 max,Vector3 localMin,Vector3 localMax,Face face,int tile,bool endCap,BlockType block)
    {
        Rectangle region;bool transpose=false;
        if(face.Normal.Y!=0)
        {
            transpose=localMax.Z-localMin.Z>localMax.X-localMin.X;
            float start=transpose?localMin.Z:localMin.X,end=transpose?localMax.Z:localMax.X;
            region=new((int)MathF.Round(start*16),face.Normal.Y>0?0:14,Math.Max(1,(int)MathF.Round((end-start)*16)),2);
        }
        else if(endCap)region=new(face.Normal.X+face.Normal.Z<0?0:14,0,2,16);
        else
        {
            float start,end;
            if(face.Normal.X>0){start=1-localMax.Z;end=1-localMin.Z;}
            else if(face.Normal.X<0){start=localMin.Z;end=localMax.Z;}
            else if(face.Normal.Z>0){start=localMin.X;end=localMax.X;}
            else{start=1-localMax.X;end=1-localMin.X;}
            region=new((int)MathF.Round(start*16),0,Math.Max(1,(int)MathF.Round((end-start)*16)),16);
        }
        Vector3 size=max-min;
        Color color = new((_world==null || _singleBlock.HasValue ? DyePalette.Tint(block).ToVector3() : Vector3.One)*face.Shade);
        AddQuad(min+face.A*size,min+face.B*size,min+face.C*size,min+face.D*size,tile,color,false,region,transpose);
    }

    internal static float SignTextPixelSize(int characters)=>Math.Min(1f/64,.94f/Math.Max(1,characters*6));

    private void AppendFire(World world,Point3 cell)
    {
        Vector3 origin=new(cell.X,cell.Y,cell.Z);FireAttachment attachment=world.Fire.Attachment(cell);
        if(attachment==FireAttachment.Automatic)return;
        if(attachment!=FireAttachment.Floor){Side(FireSimulation.Direction(attachment));return;}
        for(int facing=0;facing<4;facing++)
        {
            Point3 d=World.FacingDirection(facing);Vector3 outward=new(d.X,0,d.Z),tangent=new(-d.Z,0,d.X);
            Vector3 a=origin+new Vector3(.5f,.02f,.5f)+outward*.22f-tangent*.45f;
            Vector3 b=a+tangent*.9f,c=b+Vector3.Up*.88f+outward*.25f,dv=c-tangent*.9f;
            AddQuad(a,b,c,dv,62,Color.White,true);
        }
        void Side(Point3 direction)
        {
            Vector3 toward=new(direction.X,0,direction.Z),tangent=new(-direction.Z,0,direction.X);
            Vector3 a=origin+new Vector3(.5f,.02f,.5f)+toward*.485f-tangent*.48f,b=a+tangent*.96f;
            Vector3 c=b+Vector3.Up*.9f-toward*.32f,d=c-tangent*.96f;
            AddQuad(a,b,c,d,62,Color.White,true);
        }
    }

    private void AddQuad(Vector3 aPosition, Vector3 bPosition, Vector3 cPosition, Vector3 dPosition, int tile, Color color, bool twoSided,Rectangle? region=null,bool transpose=false,bool flipU=false,bool text=false,bool translucent=false,bool noShadow=false)
    {
        Color ca=color,cb=color,cc=color,cd=color;bool smooth=false;
        Vector3 faceNormal=Vector3.Zero;
        if(_world!=null)
        {
            Vector3 normal=Vector3.Cross(bPosition-aPosition,cPosition-aPosition);
            if(normal.LengthSquared()>0)normal.Normalize();
            faceNormal=normal;
            Vector3 center=(aPosition+bPosition+cPosition+dPosition)*.25f;
            if(SmoothLighting && !_singleBlock.HasValue && !twoSided && !text && Blocks.Get(_surfaceBlock).Shape is not (BlockShape.Torch or BlockShape.Fire or BlockShape.Fluid))
                smooth=SmoothFace(center,normal,aPosition,bPosition,cPosition,dPosition,color,out ca,out cb,out cc,out cd);
            if(!smooth)ca=cb=cc=cd=Lit(color,center+normal*.02f);
        }
        int needed = twoSided ? 12 : 6;
        ref VertexPositionColorTexture[] vertices=ref (text?ref _textVertices:ref (translucent?ref _translucentVertices:ref _vertices));
        int at=text?TextVertexCount:translucent?TranslucentVertexCount:VertexCount;
        if (at + needed > vertices.Length)Array.Resize(ref vertices, vertices.Length * 2);
        // Terrain vertex colors hold lighting data. Keep the tint with the UVs
        // for the lit terrain effect, while inventory/held meshes use vertex RGB.
        Vector2 tintOffset=default;
        if(_world!=null && !_singleBlock.HasValue)
        {
            if(_frostedConifer)
            {
                bool topFace=faceNormal.Y>0.5f;
                Color frost=topFace?ConiferFrostTopTint:ConiferFrostSideTint;
                int mode=topFace?96:64;
                tintOffset=new(1+(frost.R>>3)*64+(frost.G>>2),mode+(frost.B>>3));
            }
            else if(_surfaceBlock==BlockType.Grass)
            {
                if(tile==0 && _grassTopTint.A>0)
                    tintOffset=new(1+(_grassTopTint.R>>3)*64+(_grassTopTint.G>>2),(_grassTopRecolor?32:0)+(_grassTopTint.B>>3));
                else if(tile==Blocks.GrassSideOverlayTile && _grassTopTint.A>0)
                    tintOffset=new(1+(_grassTopTint.R>>3)*64+(_grassTopTint.G>>2),_grassTopTint.B>>3);
                else if(tile==1 && _grassSideTint.A>0)
                    tintOffset=new(1+(_grassSideTint.R>>3)*64+(_grassSideTint.G>>2),_grassSideTint.B>>3);
            }
            else if(_seasonalTint.A>0)
                tintOffset=new(1+(_seasonalTint.R>>3)*64+(_seasonalTint.G>>2),(_seasonalRecolor?32:0)+(_seasonalTint.B>>3));
            else if(_snowyLeaves)
                tintOffset=new(1+(SnowyLeafTint.R>>3)*64+(SnowyLeafTint.G>>2),32+(SnowyLeafTint.B>>3));
            else if(tile==DyePalette.GlassTile||WoolMaterials.Block(_surfaceBlock)&&tile==15||_surfaceBlock==StoneMaterials.Concrete&&tile==127)
            {
                Color tint=_surfaceBlock==StoneMaterials.Concrete?_surfaceWoolTint:WoolMaterials.Block(_surfaceBlock)?_surfaceWoolTint:GlassConstruction.Shape(_surfaceBlock)?_constructionTint:DyePalette.Tint(_surfaceBlock);
                if(tint!=Color.White)tintOffset=new(1+(tint.R>>3)*64+(tint.G>>2),tint.B>>3);
            }
            bool noPuddle = WoodContent.IsLeaves(_surfaceBlock)
                || Blocks.Get(_surfaceBlock).Shape == BlockShape.Cactus
                || _surfaceBlock == WildlifeContent.LavenderBlock
                || WildlifeContent.IsRug(_surfaceBlock)
                || (_surfaceBlock == BlockType.Grass && _noPuddleGrass);
            if(noPuddle)
            {
                if(tintOffset==default)tintOffset=new(2048,159); // White multiply (RGB565 31,63,31) + mode bit 2 (128).
                else tintOffset.Y+=128;
            }
        }
        Vector2 Uv(float u,float v)
        {
            Vector2 baseUv;
            if(region is not Rectangle r)
                baseUv=text?TextureAtlas.CroppedUv(tile,new(0,0,16,16),u,v,true):TextureAtlas.Uv(tile,u,v);
            else
            {
                if(transpose)(u,v)=(v,u);if(flipU)u=1-u;
                baseUv=TextureAtlas.CroppedUv(tile,r,u,v,text);
            }
            if(tintOffset!=default)
            {
                // Keep packed RGB565 UVs strictly below integer+1 in float32 (ULP at 2048 is 2^-12 = 0.000244)
                // so col-15/row-15 tiles never wrap to packed+1 and sample column 0/row 0.
                baseUv=new(MathF.Min(baseUv.X,0.9992f),MathF.Min(baseUv.Y,0.9992f));
                return baseUv+tintOffset;
            }
            return baseUv;
        }
        var a = new VertexPositionColorTexture(aPosition, ca, Uv(0,1));
        var b = new VertexPositionColorTexture(bPosition, cb, Uv(1,1));
        var c = new VertexPositionColorTexture(cPosition, cc, Uv(1,0));
        var d = new VertexPositionColorTexture(dPosition, cd, Uv(0,0));
        if(smooth && CornerLight.Weight(ca)+CornerLight.Weight(cc)>CornerLight.Weight(cb)+CornerLight.Weight(cd))
        {vertices[at++]=a;vertices[at++]=d;vertices[at++]=b;vertices[at++]=b;vertices[at++]=d;vertices[at++]=c;}
        else
        {vertices[at++] = a; vertices[at++] = c; vertices[at++] = b;vertices[at++] = a; vertices[at++] = d; vertices[at++] = c;}
        if (twoSided)
        {
            vertices[at++] = a; vertices[at++] = b; vertices[at++] = c;
            vertices[at++] = a; vertices[at++] = c; vertices[at++] = d;
        }
        if(!text && !translucent)
        {
            if(_texturePages.Length<at)Array.Resize(ref _texturePages,_vertices.Length);
            if(_noShadow.Length<at)Array.Resize(ref _noShadow,_vertices.Length);
            int page=tile<256?0:MDSM.ContentModel.TextureRegistries.Terrain.Region(tile).Page;
            if(page!=0)HasMultiPageTextures=true;
            Array.Fill(_texturePages,page,VertexCount,at-VertexCount);
            bool skipShadow=noShadow||twoSided||(_world!=null&&!_singleBlock.HasValue&&Blocks.Get(_surfaceBlock).Shape==BlockShape.Torch);
            if(skipShadow)HasNonShadowGeometry=true;
            Array.Fill(_noShadow,skipShadow,VertexCount,at-VertexCount);
        }
        if(text)TextVertexCount=at;else if(translucent)TranslucentVertexCount=at;else VertexCount=at;
    }
    private Color Lit(Color color,Vector3 position)
    {
        if(_world==null||_singleBlock.HasValue)return color;
        int x=(int)MathF.Floor(position.X),y=(int)MathF.Floor(position.Y),z=(int)MathF.Floor(position.Z);
        byte packed=_lightPage!=null && x>=_lightPage.X-1 && x<=_lightPage.X+16 && z>=_lightPage.Z-1 && z<=_lightPage.Z+16
            ?_lightPage.At(x,y,z):_world.Lighting.Packed(new(x,y,z));
        return FlatLighting.Encode(color,packed);
    }
    private void AppendBed(Point3 cell,byte facing,bool head)
    {
        Matrix transform=Matrix.CreateTranslation(-.5f,0,-.5f)*Matrix.CreateRotationY(-(facing&3)*MathHelper.PiOver2)
            *Matrix.CreateTranslation(GeometryOrigin(cell)+new Vector3(.5f,0,.5f));
        Vector3 min=new(0,3f/16,0),size=new(1,6f/16,1);
        foreach(Face face in Faces)
        {
            if(face.Offset.Z==(head?1:-1))continue; // No internal seam between halves.
            int tile=face.Normal.Y>0?head?53:54:face.Normal.Y<0?59:face.Normal.Z!=0?head?57:58:head?55:56;
            Rectangle region=face.Normal.Y!=0?new(0,0,16,16):new(0,3,16,6);
            Vector3 At(Vector3 p)=>Vector3.Transform(min+p*size,transform);
            AddQuad(At(face.A),At(face.B),At(face.C),At(face.D),tile,new Color(new Vector3(face.Shade)),false,region,flipU:face.Normal.X>0);
        }
        // Two outer corner legs per half, original wood underside mapped in texel scale.
        for(int leg=0;leg<2;leg++)
        {
            min=new(leg==0?0:13f/16,0,head?0:13f/16);size=new(3f/16,3f/16,3f/16);
            foreach(Face face in Faces)
            {
                Vector3 At(Vector3 p)=>Vector3.Transform(min+p*size,transform);
                AddQuad(At(face.A),At(face.B),At(face.C),At(face.D),59,new Color(new Vector3(face.Shade)),false,new(0,0,3,3));
            }
        }
    }
    private static Vector3 LavaVertex(World world,Vector3 at,Vector3 point)
        =>at+new Vector3(point.X,point.Y==0?0:Lava.CornerHeight(world,(int)(at.X+point.X),(int)at.Y,(int)(at.Z+point.Z)),point.Z);

    private static Vector3 RotateCube(Vector3 point,BlockType block,int orientation)
        => WoodContent.IsLog(block)
            ? orientation==1 ? new(point.Y,-point.X,point.Z) : new(point.X,-point.Z,point.Y)
            : orientation switch
            {
                1=>new(-point.Z,point.Y,point.X),
                2=>new(-point.X,point.Y,-point.Z),
                _=>new(point.Z,point.Y,-point.X)
            };

    internal static bool TryBiomeGrassTint(Biome biome, SeasonProfile profile, out Color topTint, out Color sideTint)
    {
        switch (biome)
        {
            case Biome.DryScrublands:
                if (profile == SeasonProfile.Autumn) { topTint = new(192, 134, 48); }
                else if (profile == SeasonProfile.Winter) { topTint = new(158, 144, 92); }
                else { topTint = new(184, 152, 60); }
                sideTint = topTint;
                return true;
            case Biome.IceFlats:
                topTint = new(132, 168, 156);
                sideTint = topTint;
                return true;
            case Biome.WillowFen:
                if (profile == SeasonProfile.Autumn) { topTint = new(138, 128, 48); sideTint = topTint; return true; }
                if (profile == SeasonProfile.Winter) { topTint = default; sideTint = default; return false; }
                topTint = new(54, 126, 62);
                sideTint = topTint;
                return true;
            case Biome.WildflowerMeadows:
                if (profile == SeasonProfile.Autumn) { topTint = new(198, 148, 48); sideTint = topTint; return true; }
                if (profile == SeasonProfile.Winter) { topTint = default; sideTint = default; return false; }
                topTint = new(104, 196, 54);
                sideTint = topTint;
                return true;
            case Biome.AlpineHighlands:
                if (profile == SeasonProfile.Autumn) { topTint = new(158, 134, 58); sideTint = topTint; return true; }
                if (profile == SeasonProfile.Winter) { topTint = default; sideTint = default; return false; }
                topTint = new(88, 148, 76);
                sideTint = topTint;
                return true;
            default:
                topTint = default; sideTint = default;
                return false;
        }
    }

    internal static Color CherryLeafColor(int seed, long wx, int wy, long wz)
    {
        ulong h = MDSM.Worlds.Streaming.InfiniteFeatures.Hash(seed ^ 0x43485259, wx, wy, wz);
        double t = (h & 255UL) / 255.0;
        if (t < 0.5)
            return Color.Lerp(new Color(255, 218, 232), new Color(255, 236, 244), (float)(t * 2.0));
        return Color.Lerp(new Color(255, 236, 244), new Color(255, 252, 255), (float)((t - 0.5) * 2.0));
    }

    internal static Color AutumnLeafColor(int seed, long wx, int wy, long wz)
    {
        double macro = MDSM.Worlds.Streaming.InfiniteFeatures.Noise(seed ^ 0x4155544d, wx / 24.0, wy / 32.0, wz / 24.0);
        double detail = MDSM.Worlds.Streaming.InfiniteFeatures.Noise(seed ^ 0x4c454146, wx / 7.5, wy / 10.0, wz / 7.5);
        double baseT = 0.5 + (macro * 0.78 + detail * 0.22) * 0.95;
        ulong h = MDSM.Worlds.Streaming.InfiniteFeatures.Hash(seed ^ 0x414c4546, wx, wy, wz);
        double hHue = ((h & 255UL) / 127.5) - 1.0;
        double hBright = (((h >> 8) & 255UL) / 127.5) - 1.0;
        double t = Math.Clamp(baseT + hHue * 0.13, 0.0, 1.0);
        Color c = t < 0.5
            ? Color.Lerp(new Color(204, 44, 34), new Color(234, 114, 32), (float)(t * 2.0))
            : Color.Lerp(new Color(234, 114, 32), new Color(244, 198, 52), (float)((t - 0.5) * 2.0));
        float bScale = 1.0f + (float)(hBright * 0.12);
        return new Color(
            Math.Clamp((int)MathF.Round(c.R * bScale), 0, 255),
            Math.Clamp((int)MathF.Round(c.G * bScale), 0, 255),
            Math.Clamp((int)MathF.Round(c.B * bScale), 0, 255),
            255);
    }

    private static Color VaryColor(Color c, int seed, long wx, int wy, long wz, float amt = 0.11f)
    {
        ulong h = MDSM.Worlds.Streaming.InfiniteFeatures.Hash(seed ^ 0x56415259, wx, wy, wz);
        float bScale = 1.0f + (((h & 255UL) / 127.5f) - 1.0f) * amt;
        return new Color(
            Math.Clamp((int)MathF.Round(c.R * bScale), 0, 255),
            Math.Clamp((int)MathF.Round(c.G * bScale), 0, 255),
            Math.Clamp((int)MathF.Round(c.B * bScale), 0, 255),
            255);
    }

    internal static Color MapleAutumnColor(int seed, long wx, int wy, long wz)
    {
        double macro = MDSM.Worlds.Streaming.InfiniteFeatures.Noise(seed ^ 0x4d41504c, wx / 20.0, wy / 26.0, wz / 20.0);
        float t = Math.Clamp((float)(0.5 + macro * 0.85), 0f, 1f);
        Color c = t < 0.5f
            ? Color.Lerp(new Color(188, 28, 26), new Color(228, 68, 24), t * 2f)
            : Color.Lerp(new Color(228, 68, 24), new Color(245, 132, 26), (t - 0.5f) * 2f);
        return VaryColor(c, seed, wx, wy, wz, 0.12f);
    }

    internal static Color SycamoreAutumnColor(int seed, long wx, int wy, long wz)
    {
        double macro = MDSM.Worlds.Streaming.InfiniteFeatures.Noise(seed ^ 0x53594341, wx / 22.0, wy / 26.0, wz / 22.0);
        float t = Math.Clamp((float)(0.5 + macro * 0.8), 0f, 1f);
        Color c = Color.Lerp(new Color(176, 108, 42), new Color(216, 168, 58), t);
        return VaryColor(c, seed, wx, wy, wz, 0.10f);
    }

    internal static Color WillowAutumnColor(int seed, long wx, int wy, long wz)
    {
        double macro = MDSM.Worlds.Streaming.InfiniteFeatures.Noise(seed ^ 0x57494c4c, wx / 22.0, wy / 26.0, wz / 22.0);
        float t = Math.Clamp((float)(0.5 + macro * 0.7), 0f, 1f);
        Color c = Color.Lerp(new Color(188, 178, 62), new Color(224, 198, 72), t);
        return VaryColor(c, seed, wx, wy, wz, 0.09f);
    }

    internal static Color LarchAutumnColor(int seed, long wx, int wy, long wz)
    {
        double macro = MDSM.Worlds.Streaming.InfiniteFeatures.Noise(seed ^ 0x4c415243, wx / 18.0, wy / 22.0, wz / 18.0);
        float t = Math.Clamp((float)(0.5 + macro * 0.8), 0f, 1f);
        Color c = Color.Lerp(new Color(218, 176, 38), new Color(248, 222, 68), t);
        return VaryColor(c, seed, wx, wy, wz, 0.11f);
    }

    private readonly record struct Face(Point3 Offset, Vector3 Normal, float Shade, Vector3 A, Vector3 B, Vector3 C, Vector3 D);
}
