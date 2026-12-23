using System;
using MDSM.ContentModel;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Xna.Framework;
using MDSM.Entities;
using MDSM.Inventories;
using MDSM.Persistence;

namespace MDSM.Worlds.Streaming;

// Coordinate-owned feature blueprints. Each request writes only its own 16x128x16
// array, evaluates the same neighboring anchors, and never edits another resident
// chunk. The bounded base-terrain halo is discarded when the worker completes.
internal sealed class InfiniteFeatures(BetaDensityGenerator terrain,int seed,ChunkAddress address,CancellationToken cancellation,Season? season=null,BetaDensityGenerator.FeatureScratch scratch=null)
{
    private readonly Dictionary<ChunkAddress,byte[]> _base=scratch?.Base??new();
    private readonly List<Point3> _leaves=scratch?.Leaves??new();
    private readonly List<BlockEntityState> _chests=scratch?.Chests??new();
    private readonly List<LocatedMob> _animals=scratch?.Animals??new();
    private readonly Dictionary<(long X,long Z),Column> _profiles=scratch?.Profiles??new();
    private readonly Dictionary<(long X,long Z),int> _surfaces=scratch?.Surfaces??new();
    private readonly byte[] _chunkBiomes=scratch?.ChunkBiomes??new byte[256];
    private readonly Dictionary<(long X,long Z),Biome> _haloBiomes=scratch?.HaloBiomes??new();
    private InfiniteWaterTerrain _water;
    private InfiniteWaterTerrain WaterTerrain=>_water??=new(seed,Surface,terrain.PlanSurface,Raw,terrain.WaterPlans,cancellation,_climate,terrain.BasinClimate,scratch);
    private byte[] _blocks;
    private byte[] _boundary;
    private readonly Climate _climate=terrain.SurfaceClimate;
    private readonly List<CellTimer> _caneTimers=scratch?.CaneTimers??new();
    private static readonly Point3[] DungeonCorners={new(-2,0,-2),new(2,0,2),new(2,0,-2),new(-2,0,2)};
    private static readonly Point3[] Cardinal4={new(1,0,0),new(-1,0,0),new(0,0,1),new(0,0,-1)};
    private Biome BiomeAt(long wx,long wz)
    {
        long lx=wx-address.BlockX,lz=wz-address.BlockZ;
        if((ulong)lx<16 && (ulong)lz<16)
        {
            int idx=((int)lz<<4)|(int)lx;
            byte cached=_chunkBiomes[idx];
            if(cached!=0)return (Biome)(cached-1);
            Biome b=_climate.At(wx,wz);
            _chunkBiomes[idx]=(byte)((int)b+1);
            return b;
        }
        if(_haloBiomes.TryGetValue((wx,wz),out var hb))return hb;
        Biome computed=_climate.At(wx,wz);
        _haloBiomes.Add((wx,wz),computed);
        return computed;
    }
    private static readonly Point3[] Directions={new(1,0,0),new(-1,0,0),new(0,1,0),new(0,-1,0),new(0,0,1),new(0,0,-1)};
    internal static ulong Hash(int seed,long x,long y,long z)
    {
        ulong value=unchecked((ulong)x*0x9e3779b97f4a7c15UL^(ulong)z*0xbf58476d1ce4e5b9UL^(ulong)y*0x94d049bb133111ebUL^(uint)seed);
        value=(value^(value>>30))*0xbf58476d1ce4e5b9UL;value=(value^(value>>27))*0x94d049bb133111ebUL;return value^(value>>31);
    }
    private static double Unit(ulong value)=>(value>>11)*(1.0/(1UL<<53));
    internal static double Noise(int seed,double x,double y,double z)
    {
        long ix=(long)Math.Floor(x),iy=(long)Math.Floor(y),iz=(long)Math.Floor(z);double fx=x-ix,fy=y-iy,fz=z-iz;
        fx=fx*fx*(3-2*fx);fy=fy*fy*(3-2*fy);fz=fz*fz*(3-2*fz);
        double At(int dx,int dy,int dz)=>Unit(Hash(seed,ix+dx,iy+dy,iz+dz))*2-1;
        double P(int dy)=>LegacyPerlin.Lerp(LegacyPerlin.Lerp(At(0,dy,0),At(1,dy,0),fx),LegacyPerlin.Lerp(At(0,dy,1),At(1,dy,1),fx),fz);
        return LegacyPerlin.Lerp(P(0),P(1),fy);
    }
    private byte[] Base(ChunkAddress at)
    {
        if(!Coordinates.Valid(at.BlockX,at.BlockZ)||!Coordinates.Valid(at.BlockX+15,at.BlockZ+15))
        {if(_boundary==null){_boundary=new byte[32768];Array.Fill(_boundary,(byte)BlockType.Bedrock);}return _boundary;}
        if(!_base.TryGetValue(at,out var blocks)){blocks=terrain.TerrainForFeatures(at,cancellation);_base.Add(at,blocks);}return blocks;
    }
    private BlockType Raw(long x,int y,long z)
    {if(y<0||y>=128)return BlockType.Air;return (BlockType)Base(ChunkAddress.At(x,z))[Coordinates.Index(Coordinates.Mod(x,16),y,Coordinates.Mod(z,16))];}
    private int Surface(long x,long z)
    {
        if(_surfaces.TryGetValue((x,z),out int cached))return cached;
        var data=Base(ChunkAddress.At(x,z));int lx=Coordinates.Mod(x,16),lz=Coordinates.Mod(z,16),top=-1;
        for(int y=127;y>=0;y--)if(Blocks.IsSolid((BlockType)data[Coordinates.Index(lx,y,lz)])){top=y;break;}
        _surfaces.Add((x,z),top);return top;
    }
    private readonly Dictionary<ChunkAddress,InfiniteCaves> _caves=scratch?.Caves??new();
    private bool Cave(long x,int y,long z)
    {
        if(terrain.GenerationVersion==1)return y>=5&&y<=58&&Raw(x,y+5,z)!=BlockType.Air&&Math.Abs(Noise(seed^0x43415645,x/24.0,y/18.0,z/24.0))<.13&&Math.Abs(Noise(seed^0x54554e4c,x/33.0,y/21.0,z/33.0))<.16;
        if(y<1||y>119)return false;
        var at=ChunkAddress.At(x,z);
        if(!_caves.TryGetValue(at,out var caves))
        {caves=terrain.CavesForFeatures(at,(px,py,pz)=>TerrainAt(px,py,pz,Profile(px,pz),false),cancellation);_caves.Add(at,caves);}
        return caves.Mask[Coordinates.Index(Coordinates.Mod(x,16),y,Coordinates.Mod(z,16))]!=0;
    }
    internal readonly record struct Column(int Surface,int Bed,int Water,double Edge,int Shore=-1);
    private Column Profile(long x,long z)
    {if(!_profiles.TryGetValue((x,z),out var column)){column=ComputeProfile(x,z);_profiles.Add((x,z),column);}return column;}
    private Column ComputeProfile(long x,long z)
    {
        int top=Surface(x,z);if(terrain.GenerationVersion>=3||top<57||top>85)return new(top,top,-1,0);
        Column? lake=LakeColumn(x,z,top);if(lake.HasValue)return lake.Value;
        // A 128-block anchor lattice owns ponds. Only the nearest anchors can
        // affect a column, so broad water features cost no world-sized masks.
        double influence=0;long ax=Coordinates.FloorDiv(x,128),az=Coordinates.FloorDiv(z,128);
        for(long dz=az-1;dz<=az+1;dz++)for(long dx=ax-1;dx<=ax+1;dx++)
        {
            ulong h=Hash(seed^0x504f4e44,dx,0,dz);if(h%100>=65)continue;
            long cx=dx*128+32+(long)(h>>8&63),cz=dz*128+32+(long)(h>>16&63);
            if(BiomeAt(cx,cz)==Biome.Desert&&h%7!=0)continue;
            double rx=8+(h>>24&7),rz=7+(h>>32&7),xx=(x-cx)/rx,zz=(z-cz)/rz;
            double q=1-xx*xx-zz*zz+.17*Noise(seed^0x42414e4b,x/8.0,0,z/8.0);if(q>influence)influence=q;
        }
        // Valley rivers follow a smooth, coordinate-continuous field. They use
        // one level and close naturally where the land is unsuitable.
        double river=Math.Abs(Noise(seed^0x52495652,x/180.0,0,z/180.0));
        if(top<=71&&BiomeAt(x,z)!=Biome.Desert)influence=Math.Max(influence,(.025-river)*15);
        if(influence<=0)return new(top,top,-1,0);
        int level=63,depth=Math.Clamp((int)Math.Ceiling(influence*4),1,5);
        if(top>level+8||top<level-5)return new(top,top,-1,0);
        return new(top,Math.Min(top,level-depth),level,influence);
    }
    private readonly Dictionary<(long X,long Z),(long X,long Z,int Level,double Rx,double Rz,bool Valid)> _lakes=scratch?.Lakes??new();
    private Column? LakeColumn(long x,long z,int top)
    {
        long ax=Coordinates.FloorDiv(x,512),az=Coordinates.FloorDiv(z,512);
        for(long sz=az-1;sz<=az+1;sz++)for(long sx=ax-1;sx<=ax+1;sx++)
        {
            ulong h=Hash(seed^0x4c414b45,sx,0,sz);if(h%100>=55)continue;
            long cx=sx*512+128+(long)(h>>8&255),cz=sz*512+128+(long)(h>>16&255);
            double rx=42+(h>>24&15),rz=35+(h>>32&31);if(Math.Abs(x-cx)>rx*1.4||Math.Abs(z-cz)>rz*1.4)continue;
            if(!_lakes.TryGetValue((sx,sz),out var plan))
            {
                int level=Surface(cx,cz)-2,min=128,max=0;
                for(int i=0;i<8;i++){double angle=i*Math.PI/4;int y=Surface(cx+(long)(Math.Cos(angle)*rx),cz+(long)(Math.Sin(angle)*rz));min=Math.Min(min,y);max=Math.Max(max,y);}
                bool valid=level is >=63 and <=82 && max-min<=18 && BiomeAt(cx,cz)!=Biome.Desert && (Math.Abs(cx)>100||Math.Abs(cz)>100);
                plan=(cx,cz,level,rx,rz,valid);_lakes.Add((sx,sz),plan);
            }
            if(!plan.Valid)continue;
            double dx=(x-plan.X)/plan.Rx,dz=(z-plan.Z)/plan.Rz;
            double q=1-dx*dx-dz*dz+.22*Noise(seed^0x53484f52,x/25.0,0,z/25.0)+.12*Noise(seed^0x42415953,x/47.0,0,z/47.0);
            if(q<-.35)continue;
            if(q<=.08)
            {double t=Math.Clamp((q+.35)/.43,0,1);t=t*t*(3-2*t);int shore=(int)Math.Round(top*(1-t)+(plan.Level+1)*t);return new(top,Math.Min(top,shore),-1,q,Math.Min(top,shore));}
            int depth=1+(int)Math.Round(Math.Min(1,q)*9);return new(top,Math.Min(top,plan.Level-depth),plan.Level,q);
        }
        return null;
    }
    private BlockType TerrainAt(long x,int y,long z,Column column,bool carve=true)
    {
        if(y<0||y>=128)return BlockType.Air;
        BlockType original=Raw(x,y,z);if(y==0)return BlockType.Bedrock;
        if(terrain.GenerationVersion>=3)
        {
            BlockType shaped=WaterTerrain.At(x,y,z,original,column.Surface);
            if(carve && shaped is (BlockType.Stone or BlockType.Dirt or BlockType.Grass) && Cave(x,y,z))return y<10?BlockType.LavaSource:BlockType.Air;
            return shaped;
        }
        if(column.Shore>=0)
        {
            if(y>column.Shore&&y<=column.Surface)return BlockType.Air;
            if(y==column.Shore&&Blocks.IsSolid(original))return Hash(seed,x,0,z)%3==0?BlockType.Sand:BlockType.Gravel;
        }
        if(column.Water>=0)
        {
            if(y>column.Bed&&y<=column.Surface)return y<=column.Water?BlockType.WaterSource:BlockType.Air;
            if(y>column.Surface&&y<=column.Water)return BlockType.WaterSource;
            if(y==column.Bed&&Blocks.IsSolid(original))return (Hash(seed,x,0,z)%5) switch{0=>BlockType.Sand,1=>BlockType.Dirt,_=>BlockType.Gravel};
        }
        if(carve && original is BlockType.Stone or BlockType.Dirt or BlockType.Grass&&Cave(x,y,z))return y<10?BlockType.LavaSource:BlockType.Air;
        if(y<=column.Surface&&y>column.Surface-3&&(original is BlockType.Grass or BlockType.Dirt)&&BiomeAt(x,z)==Biome.Desert)return BlockType.Sand;
        return original;
    }
    private BlockType TerrainAt(long x,int y,long z)=>TerrainAt(x,y,z,Profile(x,z));
    internal WaterColumn WaterProfile(long x,long z)=>WaterTerrain.Column(x,z);
    private BlockType ReadCell(PaletteChunk data,long wx,int wy,long wz)
    {
        if(wy<0||wy>=128)return BlockType.Air;
        long lx=wx-address.BlockX,lz=wz-address.BlockZ;
        if((ulong)lx<16 && (ulong)lz<16)
        {
            int idx=Coordinates.Index((int)lx,wy,(int)lz);
            return data!=null?data.TypeAt(idx):(BlockType)_blocks[idx];
        }
        if(wy>BetaDensityGenerator.SeaLevel && wy>Surface(wx,wz))return BlockType.Air;
        return TerrainAt(wx,wy,wz);
    }
    private void WriteCell(ref PaletteChunk data,long wx,int wy,long wz,BlockType block)
    {
        if(wy<=0||wy>=128)return;
        long lx=wx-address.BlockX,lz=wz-address.BlockZ;
        if((ulong)lx>=16 || (ulong)lz>=16)return;
        int idx=Coordinates.Index((int)lx,wy,(int)lz);
        if((uint)block>=242)data??=PaletteChunk.FromLegacy(_blocks);
        if(data!=null)data[idx]=BlockStates.Default(block);
        else _blocks[idx]=(byte)block;
    }
    private BlockType At(long x,int y,long z)
    {if(y<0||y>=128)return BlockType.Air;if(ChunkAddress.At(x,z)==address)return (BlockType)_blocks[Coordinates.Index(Coordinates.Mod(x,16),y,Coordinates.Mod(z,16))];return TerrainAt(x,y,z);}
    private void Write(long x,int y,long z,BlockType block)
    {if(y>0&&y<128&&ChunkAddress.At(x,z)==address)_blocks[Coordinates.Index(Coordinates.Mod(x,16),y,Coordinates.Mod(z,16))]=(byte)block;}
    internal ChunkSnapshot Generate()
    {
        GenerateTerrain();
        DepositsAndOres();
        IndustrialDeposits();
        Dungeons();
        PaletteChunk treeData=TreesAndPlants();
        var crops=terrain.GenerationVersion>=4?ShoreCrops(ref treeData):Array.Empty<CropState>();
        Animals(treeData);
        // Exact support safeguard after every feature pass. Fill only cavities
        // directly below generated gravity blocks; never create initial falls.
        if(treeData!=null)
        {
            for(int sec=0;sec<8;sec++)
            {
                var section=treeData.Section(sec);
                if(section.BitsPerCell==0)
                {
                    BlockType u=section.TypeAt(0);
                    if(u!=BlockType.Grass&&!Blocks.Falls(u))continue;
                }
                int yStart=Math.Max(1,sec*16),yEnd=Math.Min(128,(sec+1)*16);
                for(int y=yStart;y<yEnd;y++)for(int z=0;z<16;z++)for(int x=0;x<16;x++)
                {
                    int index=Coordinates.Index(x,y,z);
                    BlockType cur=treeData.TypeAt(index);
                    if(Blocks.Falls(cur)&&!Blocks.IsSolid(treeData.TypeAt(Coordinates.Index(x,y-1,z))))
                        treeData[index]=BlockStates.Default(BlockType.Dirt);
                    else if(cur==BlockType.Grass&&y<127&&Blocks.IsOpaque(treeData.TypeAt(Coordinates.Index(x,y+1,z))))
                        treeData[index]=BlockStates.Default(BlockType.Dirt);
                }
            }
        }
        else
        {
            for(int z=0;z<16;z++)for(int x=0;x<16;x++)
            {
                int topY=Math.Min(127,Surface(address.BlockX+x,address.BlockZ+z)+4);
                for(int y=1;y<=topY;y++)
                {
                    int index=Coordinates.Index(x,y,z);
                    BlockType cur=(BlockType)_blocks[index];
                    if(Blocks.Falls(cur)&&!Blocks.IsSolid((BlockType)_blocks[Coordinates.Index(x,y-1,z)]))
                        _blocks[index]=(byte)BlockType.Dirt;
                    else if(cur==BlockType.Grass&&y<127&&Blocks.IsOpaque((BlockType)_blocks[Coordinates.Index(x,y+1,z)]))
                        _blocks[index]=(byte)BlockType.Dirt;
                }
            }
        }
        _caneTimers.Clear();
        if(terrain.GenerationVersion>=5)Sugarcane(_caneTimers,ref treeData);
        if(terrain.GenerationVersion>=5)DesertFlora(ref treeData,_caneTimers);
        CherryBlossoms(ref treeData);
        FreezeSnowyWater(ref treeData);
        var metadata=new ChunkGameplay{Vegetation=new(_leaves.ToArray(),Array.Empty<CellTimer>(),_caneTimers.ToArray()),Containers=_chests.ToArray(),Passive=_animals.ToArray(),Crops=crops};
        return new(address,terrain.GenerationVersion,_blocks,Metadata:ChunkGameplay.Encode(metadata),StateData:treeData,DecodedMetadata:metadata);
    }
    private void CherryBlossoms(ref PaletteChunk data)
    {
        if(season!=Season.Spring)return;
        ulong ch=Hash(seed^0x43484552,address.X,0,address.Z);
        if(ch%30!=0)return;
        long cx=address.BlockX+CherryTree.Radius+(long)((ch>>8)%(16-CherryTree.Radius*2));
        long cz=address.BlockZ+CherryTree.Radius+(long)((ch>>16)%(16-CherryTree.Radius*2));
        if((Math.Abs(cx)<7&&Math.Abs(cz)<7)||!Climate.SupportsSpringCherry(BiomeAt(cx,cz)))return;

        PaletteChunk localData=data;
        BlockType ReadState(long wx,int wy,long wz)=>ReadCell(localData,wx,wy,wz);
        void WriteState(long wx,int wy,long wz,BlockType block)
        {
            WriteCell(ref localData,wx,wy,wz,block);
            if(CherryContent.IsAnyLeaves(block)&&ChunkGameplay.Owns(address,new Point3(wx,wy,wz)))_leaves.Add(new(wx,wy,wz));
        }

        int cGround=-1;
        for(int y=126;y>0;y--)if(Blocks.IsSolid(ReadState(cx,y,cz))){cGround=y;break;}
        if(cGround<=0||cGround+14>=128||ReadState(cx,cGround,cz)!=BlockType.Grass)return;
        CherryTree.TryPlace(new(cx,cGround,cz),ch,ReadState,WriteState);
        data=localData;
    }
    private void FreezeSnowyWater(ref PaletteChunk data)
    {
        for(int z=0;z<16;z++)for(int x=0;x<16;x++)
        {
            long wx=address.BlockX+x,wz=address.BlockZ+z;
            Biome bType=BiomeAt(wx,wz);
            bool canFreeze=Climate.IsPermanentSnow(bType)
                || bType==Biome.AlpineHighlands
                || (season==Season.Winter && bType is Biome.Temperate or Biome.WildflowerMeadows or Biome.WillowFen);
            if(!canFreeze)continue;
            int topY=Math.Min(126,Math.Max(Surface(wx,wz),84)+2);
            for(int y=topY;y>=1;y--)
            {
                int index=Coordinates.Index(x,y,z);
                BlockType b=data!=null?data.TypeAt(index):(BlockType)_blocks[index];
                if(b==BlockType.Air)continue;
                if(b==BlockType.WaterSource)
                {
                    float shoreDist=Climate.EstimateShoreDistance(At,wx,y,wz);
                    if(_climate.ShouldFreezeWater(wx,wz,shoreDist,winterSeason:season==Season.Winter))
                    {
                        data??=PaletteChunk.FromLegacy(_blocks);
                        data[index]=BlockStates.Default(IceContent.Block);
                    }
                }
                break;
            }
        }
    }
    private void Sugarcane(List<CellTimer> timers,ref PaletteChunk data)
    {
        for(int z=0;z<16;z++)for(int x=0;x<16;x++){
            long wx=address.BlockX+x,wz=address.BlockZ+z;
            Biome b=BiomeAt(wx,wz);
            bool fen=b==Biome.WillowFen;
            // Gate by sparse 12x12 shoreline patches (~1/84 shoreline blocks overall) outside Willow Fen,
            // where reeds line marshy banks abundantly.
            if(!fen && Hash(seed^0x43414e46,Coordinates.FloorDiv(wx,12),0,Coordinates.FloorDiv(wz,12))%6!=0)continue;
            int y=WaterTerrain.Column(wx,wz).Floor;
            ulong h=Hash(seed^0x43414e45,wx,y,wz);
            if(h%(fen?3UL:14UL)!=0||y<1||y>124)continue;
            BlockType soil=ReadCell(data,wx,y,wz);
            if(!Blocks.IsSolid(soil)||!Blocks.SupportsPlant(soil,CoastalContent.Sugarcane))continue;
            bool water=false;for(int i=0;i<4;i++){var d=World.FacingDirection(i);water|=Water.IsWater(ReadCell(data,wx+d.X,y,wz+d.Z));}if(!water)continue;
            int height=2+(int)((h>>8)&1);bool clear=true;for(int dy=1;dy<=height;dy++)clear&=ReadCell(data,wx,y+dy,wz)==BlockType.Air;if(!clear)continue;
            for(int dy=1;dy<=height;dy++)WriteCell(ref data,wx,y+dy,wz,CoastalContent.Sugarcane);
            if(height==2)timers.Add(new(new(wx,y+height,wz),VegetationSimulation.CaneMinimumGrowth+Unit(h)*1080));
        }
    }
    private void DesertFlora(ref PaletteChunk data, List<CellTimer> timers)
    {
        for(int z=0;z<16;z++)for(int x=0;x<16;x++)
        {
            long wx=address.BlockX+x,wz=address.BlockZ+z;
            Biome b=BiomeAt(wx,wz);
            if(b is not (Biome.Desert or Biome.DryScrublands))continue;
            int ground=-1;for(int y=126;y>0;y--)if(Blocks.IsSolid(ReadCell(data,wx,y,wz))){ground=y;break;}
            if(ground<1||ground>=126||ReadCell(data,wx,ground+1,wz)!=BlockType.Air)continue;
            BlockType gBlock=ReadCell(data,wx,ground,wz);
            if(b==Biome.Desert && gBlock!=BlockType.Sand)continue;
            if(b==Biome.DryScrublands && gBlock is not (BlockType.Sand or BlockType.Grass or BlockType.Dirt))continue;
            int index=Coordinates.Index(x,ground+1,z);
            if(data!=null&&data.TypeAt(index)!=BlockType.Air)continue;

            ulong h=Hash(seed^0x44464c52,wx,ground,wz);
            if(b==Biome.DryScrublands)
            {
                if(gBlock==BlockType.Sand && h%240==0)
                {
                    bool fruiting=((h>>12)%100)<50;
                    data??=PaletteChunk.FromLegacy(_blocks);
                    data[index]=fruiting?DesertFloraContent.FruitingHandle:DesertFloraContent.BareHandle;
                    if(!fruiting)timers.Add(new(new(wx,ground+1,wz),DesertFloraContent.PricklyPearMinimumGrowth+Unit(h)*300));
                    continue;
                }
                if(h%58==1)
                {
                    data??=PaletteChunk.FromLegacy(_blocks);
                    data[index]=BlockStates.Default(DesertFloraContent.Brittlebush);
                    continue;
                }
                if(h%88==3)
                {
                    data??=PaletteChunk.FromLegacy(_blocks);
                    data[index]=BlockStates.Default(DesertFloraContent.DesertMarigold);
                }
                continue;
            }
            // Prickly pear cacti scattered across dunes (~2 per chunk), ~55% fruiting on generation.
            if(h%130==0)
            {
                bool fruiting=((h>>12)%100)<55;
                data??=PaletteChunk.FromLegacy(_blocks);
                data[index]=fruiting?DesertFloraContent.FruitingHandle:DesertFloraContent.BareHandle;
                if(!fruiting)timers.Add(new(new(wx,ground+1,wz),DesertFloraContent.PricklyPearMinimumGrowth+Unit(h)*300));
                continue;
            }
            // Brittlebush in loose natural 12x12 desert patches (~3.5 per chunk average).
            if(Hash(seed^0x42524954,Coordinates.FloorDiv(wx,12),0,Coordinates.FloorDiv(wz,12))%3==0 && h%24==1)
            {
                data??=PaletteChunk.FromLegacy(_blocks);
                data[index]=BlockStates.Default(DesertFloraContent.Brittlebush);
                continue;
            }
            // Desert marigolds in golden wildflower 12x12 patches (~2.3 per chunk average).
            if(Hash(seed^0x444d4152,Coordinates.FloorDiv(wx,12),0,Coordinates.FloorDiv(wz,12))%4==0 && h%28==3)
            {
                data??=PaletteChunk.FromLegacy(_blocks);
                data[index]=BlockStates.Default(DesertFloraContent.DesertMarigold);
            }
        }
    }
    private CropState[] ShoreCrops(ref PaletteChunk data)
    {
        ulong hash=Hash(seed^0x43524f50,address.X,0,address.Z);
        // Keep the original candidates (hash%8==0 and hash%24==4) and raise
        // spawn probability to 11/24 (~45.8%, ~2.75x previous 4/24).
        if(hash%24 is not (0 or 2 or 4 or 6 or 8 or 10 or 12 or 14 or 16 or 18 or 21))return Array.Empty<CropState>();
        var random=new Random(unchecked((int)hash));
        PaletteChunk localData=data;
        BlockType ReadCrop(long x,int y,long z)=>ReadCell(localData,x,y,z);
        void WriteCrop(long x,int y,long z,BlockType block)=>WriteCell(ref localData,x,y,z,block);
        int first=random.Next(144);
        for(int i=0;i<144;i++)
        {
            int index=(first+i)%144;
            long x=address.BlockX+2+index%12,z=address.BlockZ+2+index/12;
            if(Math.Abs(x)<10 && Math.Abs(z)<10 || !Climate.SupportsShoreCrops(BiomeAt(x,z)))continue;
            int y=LandSurface(x,z);
            if(ReadCrop(x,y,z) is not (BlockType.Sand or BlockType.Grass or BlockType.Dirt) || ReadCrop(x,y+1,z)!=BlockType.Air || !NearCoast(new(x,y,z)))continue;
            var crops=new List<CropState>(5);
            if(ShoreCropPatch.TryPlant(new(x,y,z),random,BiomeAt,LandSurface,ReadCrop,WriteCrop,NearCoast,crops))
            {
                data=localData;
                return crops.ToArray();
            }
        }
        return Array.Empty<CropState>();

        int LandSurface(long x,long z)=>WaterTerrain.Column(x,z).Floor;
        bool NearCoast(Point3 cell)
        {
            for(int dz=-2;dz<=2;dz++)for(int dx=-2;dx<=2;dx++)
            {
                long x=cell.X+dx,z=cell.Z+dz;
                if(!Water.IsWater(ReadCrop(x,cell.Y,z)) && !Water.IsWater(ReadCrop(x,cell.Y+1,z)) &&
                    !Water.IsWater(ReadCrop(x,cell.Y-1,z)))continue;
                var column=WaterTerrain.Column(x,z);
                if(column.Wet && column.Kind!=NaturalWater.None && Math.Abs(column.Level-cell.Y)<=1 &&
                    Water.IsWater(ReadCrop(x,column.Level,z)))return true;
            }
            return false;
        }
    }
    // Same production pipeline, exposed before decoration for deterministic
    // diagnostics that distinguish density voids from actual cave carving.
    internal byte[] GenerateTerrain(bool carve=true)
    {
        _blocks=(byte[])Base(address).Clone();
        for(int z=0;z<16;z++)for(int x=0;x<16;x++)
        {
            cancellation.ThrowIfCancellationRequested();long wx=address.BlockX+x,wz=address.BlockZ+z;Column column=Profile(wx,wz);
            for(int y=1;y<128;y++)_blocks[Coordinates.Index(x,y,z)]=(byte)TerrainAt(wx,y,wz,column,carve);
            // Only remove stray Dirt sandwiched directly beneath Stone (never strip normal Grass -> Dirt -> Stone hill caps).
            for(int y=126;y>=1;y--)
            {
                int idx=Coordinates.Index(x,y,z);
                if(_blocks[idx]==(byte)BlockType.Dirt && _blocks[Coordinates.Index(x,y+1,z)]==(byte)BlockType.Stone)
                    _blocks[idx]=(byte)BlockType.Stone;
            }
        }
        return _blocks;
    }
    private void DepositsAndOres()
    {
        // Every vein is owned by one absolute chunk and clips into each neighbor.
        // The same nine owners are evaluated in the same order for either side.
        Span<Point3> cells=stackalloc Point3[30];
        for(long cz=address.Z-1;cz<=address.Z+1;cz++)for(long cx=address.X-1;cx<=address.X+1;cx++)
        {
            var random=new Random(unchecked((int)Hash(seed^0x53414e44,cx,0,cz)));
            if(random.Next(100)<35)
            {
                Point3 root=new(cx*16+random.Next(16),random.Next(8,54),cz*16+random.Next(16));
                int cellCount=0;int target=random.Next(10,31);
                for(int attempt=0;attempt<180&&cellCount<target;attempt++)
                {
                    Point3 p=cellCount==0?root:cells[random.Next(cellCount)]+Directions[random.Next(6)];
                    if(p.Y<5||p.Y>56||Math.Abs(p.X-root.X)>5||Math.Abs(p.Z-root.Z)>5||ContainsPoint(cells,cellCount,p)||TerrainAt(p.X,p.Y,p.Z)!=BlockType.Stone)continue;
                    bool covered=true;for(int y=-1;y<=4;y++)if(!Blocks.IsSolid(TerrainAt(p.X,p.Y+y,p.Z))){covered=false;break;}
                    if(covered)cells[cellCount++]=p;
                }
                BlockType material=random.Next(2)==0?BlockType.Sand:BlockType.Gravel;
                if(cellCount>=10)for(int i=0;i<cellCount;i++){var p=cells[i];Write(p.X,p.Y,p.Z,material);}
            }
        }
        Span<Point3> veinCells=stackalloc Point3[8];
        for(long cz=address.Z-1;cz<=address.Z+1;cz++)for(long cx=address.X-1;cx<=address.X+1;cx++)
        {
            var random=new Random(unchecked((int)Hash(seed^0x4f524553,cx,0,cz)));
            for(int material=0;material<3;material++)for(int vein=0;vein<(material==0?18:material==1?10:1);vein++)
            {
                int max=material==2?20:60,target=random.Next(2,material==2&&terrain.GenerationVersion>=4?6:9);
                Point3 root=new(cx*16+random.Next(16),random.Next(4,max+1),cz*16+random.Next(16)),p=root;int cellCount=0;
                for(int step=0;step<32&&cellCount<target;step++)
                {
                    if(p.Y>=4&&p.Y<=max&&Math.Abs(p.X-root.X)<=7&&Math.Abs(p.Z-root.Z)<=7&&TerrainAt(p.X,p.Y,p.Z)==BlockType.Stone&&!ContainsPoint(veinCells,cellCount,p))
                        veinCells[cellCount++]=p;
                    p=(cellCount>0?veinCells[random.Next(cellCount)]:root)+Directions[random.Next(6)];
                }
                if(cellCount<2)continue;
                BlockType ore=material==0?BlockType.CoalOre:material==1?BlockType.IronOre:BlockType.DiamondOre;
                for(int i=0;i<cellCount;i++){var point=veinCells[i];Write(point.X,point.Y,point.Z,ore);}
            }
        }
        static bool ContainsPoint(ReadOnlySpan<Point3> span,int count,Point3 p)
        {for(int i=0;i<count;i++)if(span[i]==p)return true;return false;}
    }
    private void Dungeons()
    {
        Span<byte> equipmentId=stackalloc byte[16];
        long ax=Coordinates.FloorDiv(address.BlockX,32),az=Coordinates.FloorDiv(address.BlockZ,32);
        for(long sz=az-1;sz<=az+1;sz++)for(long sx=ax-1;sx<=ax+1;sx++)
        {
            var random=new Random(unchecked((int)Hash(seed^0x44554e47,sx,0,sz)));if(random.NextDouble()>(terrain.GenerationVersion>=4?.125:.5))continue;
            long x=sx*32+8+random.Next(16),z=sz*32+8+random.Next(16);if(Math.Abs(x-address.BlockX)>20||Math.Abs(z-address.BlockZ)>20||Math.Abs(x)<20&&Math.Abs(z)<20)continue;
            for(int attempt=0;attempt<20;attempt++)
            {
                int y=random.Next(12,49),air=0;bool valid=true;Point3 opening=default;
                for(int dz=-3;dz<=3&&valid;dz++)for(int dx=-3;dx<=3&&valid;dx++)for(int dy=-1;dy<=5;dy++)
                {var b=TerrainAt(x+dx,y+dy,z+dz);if(Lava.Fluid(b)||b==BlockType.Bedrock){valid=false;break;}if(Math.Abs(dx)<=2&&Math.Abs(dz)<=2&&dy>=0&&dy<5&&b==BlockType.Air)air++;}
                if(!valid||air<30||!Blocks.IsSolid(TerrainAt(x,y-2,z))||!Blocks.IsSolid(TerrainAt(x,y+6,z)))continue;
                bool accessible=false;for(int facing=0;facing<4;facing++){var d=World.FacingDirection(facing);if(TerrainAt(x+d.X*4,y,z+d.Z*4)==BlockType.Air&&TerrainAt(x+d.X*4,y+1,z+d.Z*4)==BlockType.Air){opening=new(d.X*3,0,d.Z*3);accessible=true;break;}}if(!accessible)continue;
                for(int dy=-1;dy<=5;dy++)for(int dz=-3;dz<=3;dz++)for(int dx=-3;dx<=3;dx++)
                {bool wall=dy==-1||dy==5||Math.Abs(dx)==3||Math.Abs(dz)==3,door=dx==opening.X&&dz==opening.Z&&dy is 0 or 1;var b=wall&&!door?(random.NextDouble()<.4?BlockType.MossyCobblestone:BlockType.Cobblestone):BlockType.Air;Write(x+dx,y+dy,z+dz,b);}
                int chests=random.Next(1,4),offset=random.Next(4);
                for(int i=0;i<chests;i++)
                {
                    Point3 p=new(x+DungeonCorners[(offset+i)%4].X,y,z+DungeonCorners[(offset+i)%4].Z);var slots=new ItemStack[27];int rolls=random.Next(4,9);uint occupied=0;
                    for(int roll=0;roll<rolls;roll++)
                    {
                        ItemId item=random.Next(11) switch{0=>Items.Armor(ArmorMaterial.Iron,(ArmorSlot)random.Next(4)),1=>Items.IronIngot,2=>Items.String,3=>Items.Bread,4=>Items.Potato,5=>Items.Carrot,6=>Items.Arrow,7=>Items.Coal,8=>Items.Apple,9=>WildlifeContent.Nametag,_=>Items.Stick};
                        Guid instance=default;if(Items.Get(item).Durability>0){System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(equipmentId,Hash(seed,p.X,roll,p.Z));System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(equipmentId[8..],Hash(seed^0x47554944,p.X,p.Y+roll,p.Z));instance=new Guid(equipmentId);}
                        int slot=terrain.GenerationVersion>=4?DungeonGenerator.LootSlot(random,ref occupied):roll;
                        slots[slot]=new(item,Items.StackLimit(item)==1?1:random.Next(1,6),instanceId:instance);
                    }
                    Write(p.X,p.Y,p.Z,BlockType.Chest);if(ChunkGameplay.Owns(address,p))_chests.Add(new(p,BlockType.Chest,slots));
                }
                break;
            }
        }
    }
    private PaletteChunk TreesAndPlants()
    {
        PaletteChunk data=null;
        BlockType ReadState(long wx,int wy,long wz)=>ReadCell(data,wx,wy,wz);
        void WriteState(long wx,int wy,long wz,BlockType block)
        {
            WriteCell(ref data,wx,wy,wz,block);
            if(WoodContent.IsLeaves(block)&&ChunkGameplay.Owns(address,new Point3(wx,wy,wz)))_leaves.Add(new(wx,wy,wz));
        }

        bool NearWater(long wx,long wz,int ground)
        {
            if(terrain.GenerationVersion<3||ground>84)return false;
            return WaterTerrain.Column(wx+4,wz).Wet
                || WaterTerrain.Column(wx-4,wz).Wet
                || WaterTerrain.Column(wx,wz+4).Wet
                || WaterTerrain.Column(wx,wz-4).Wet;
        }

        long bx=address.BlockX,bz=address.BlockZ;
        int scanPad=season.HasValue?0:5;
        long ax=Coordinates.FloorDiv(bx-scanPad,8),az=Coordinates.FloorDiv(bz-scanPad,8);
        for(long sz=az;sz<=Coordinates.FloorDiv(bz+15+scanPad,8);sz++)for(long sx=ax;sx<=Coordinates.FloorDiv(bx+15+scanPad,8);sx++)
        {
            ulong h=Hash(seed^0x54524545,sx,0,sz);long x=sx*8+2+(long)(h>>8&3),z=sz*8+2+(long)(h>>16&3);
            if(x+5<bx||x-5>bx+15||z+5<bz||z-5>bz+15)continue;
            if(Math.Abs(x)<7&&Math.Abs(z)<7)continue;
            int distX=x<bx?(int)(bx-x):x>bx+15?(int)(x-(bx+15)):0;
            int distZ=z<bz?(int)(bz-z):z>bz+15?(int)(z-(bz+15)):0;
            int dist=Math.Max(distX,distZ);
            var biome=BiomeAt(x,z);
            ulong treeChance=biome switch
            {
                Biome.Desert=>0UL,
                Biome.SnowyForest=>65UL,
                Biome.WillowFen=>48UL,
                Biome.AlpineHighlands=>18UL,
                Biome.WildflowerMeadows=>6UL,
                Biome.IceFlats=>3UL,
                Biome.DryScrublands=>3UL,
                _=>35UL
            };
            if(treeChance==0UL||h%100>=treeChance)continue;
            bool allowDirt=biome is Biome.WillowFen or Biome.AlpineHighlands or Biome.DryScrublands;
            // Seasonal trees are owned entirely by one chunk so chunks explored
            // on opposite sides of a calendar transition never create half a tree.
            if(season.HasValue)
            {
                if(dist>0)continue;
                int localX=Coordinates.Mod(x,16),localZ=Coordinates.Mod(z,16);
                if(biome==Biome.IceFlats)
                {
                    if(localX<2||localX>=14||localZ<2||localZ>=14)continue;
                    int ig=Surface(x,z);if(ig<1||ig+10>=128||ReadState(x,ig,z)!=BlockType.Grass)continue;
                    TreeGenerator.TryPlaceStuntedSpruce(new(x,ig,z),h,ReadState,WriteState);
                    continue;
                }
                if(biome==Biome.DryScrublands)
                {
                    if(localX<3||localX>=13||localZ<3||localZ>=13)continue;
                    int dg=Surface(x,z);BlockType dGround=dg>=1?ReadState(x,dg,z):BlockType.Air;
                    if(dg<1||dg+10>=128||dGround is not (BlockType.Grass or BlockType.Dirt))continue;
                    TreeGenerator.TryPlaceScrubOak(new(x,dg,z),h,ReadState,WriteState);
                    continue;
                }
                if(season==Season.Winter)
                {
                    if(localX<WinterTree.Radius || localX>=16-WinterTree.Radius
                        || localZ<WinterTree.Radius || localZ>=16-WinterTree.Radius)continue;
                    int wGround=Surface(x,z);if(wGround<1||wGround+16>=128||ReadState(x,wGround,z)!=BlockType.Grass)continue;
                    if(biome==Biome.AlpineHighlands && wGround>=_climate.AlpineSnowline(x,z)-1)continue;
                    WoodFamily wf=WoodContent.Family(TreeGenerator.ChooseWinterSpecies(biome,h));
                    WinterTree.TryPlace(new(x,wGround,z),h,ReadState,WriteState,wf.Log,wf.Leaves);
                    continue;
                }
                int groundS=Surface(x,z);BlockType gbS=groundS>=1?ReadState(x,groundS,z):BlockType.Air;
                if(groundS<1||groundS+16>=128||(gbS!=BlockType.Grass&&(!allowDirt||gbS!=BlockType.Dirt)))continue;
                if(biome==Biome.AlpineHighlands && groundS>=_climate.AlpineSnowline(x,z)-1)continue;
                WoodSpecies speciesS=TreeGenerator.ChooseSpecies(biome,season,(biome==Biome.Temperate||biome==Biome.WillowFen)&&NearWater(x,z,groundS),h);
                int margin=Math.Min(4,TreeGenerator.MaxRadius(speciesS));
                if(localX<margin || localX>=16-margin || localZ<margin || localZ>=16-margin)continue;
                TreeGenerator.TryPlace(speciesS,new(x,groundS,z),h,ReadState,WriteState);
                continue;
            }
            if(biome==Biome.IceFlats)
            {
                if(dist>2)continue;
                int ig=Surface(x,z);if(ig<1||ig+10>=128||(dist==0?ReadState(x,ig,z):TerrainAt(x,ig,z))!=BlockType.Grass)continue;
                TreeGenerator.TryPlaceStuntedSpruce(new(x,ig,z),h,ReadState,WriteState);
                continue;
            }
            if(biome==Biome.DryScrublands)
            {
                if(dist>3)continue;
                int dg=Surface(x,z);BlockType dGround=dg>=1?(dist==0?ReadState(x,dg,z):TerrainAt(x,dg,z)):BlockType.Air;
                if(dg<1||dg+10>=128||dGround is not (BlockType.Grass or BlockType.Dirt))continue;
                TreeGenerator.TryPlaceScrubOak(new(x,dg,z),h,ReadState,WriteState);
                continue;
            }
            if(biome==Biome.SnowyForest)
            {
                WoodSpecies coldSpecies=TreeGenerator.ChooseSpecies(biome,season,false,h);
                if(dist>TreeGenerator.MaxRadius(coldSpecies))continue;
                int cGround=Surface(x,z);if(cGround<1||cGround+16>=128||(dist==0?ReadState(x,cGround,z):TerrainAt(x,cGround,z))!=BlockType.Grass)continue;
                TreeGenerator.TryPlace(coldSpecies,new(x,cGround,z),h,ReadState,WriteState);
                continue;
            }
            if(dist==5)
            {
                int roll=(int)((h>>32)%100UL);
                if(roll is >=50 and <60)continue;
            }
            int ground=Surface(x,z);BlockType gBlock=ground>=1?(dist==0?ReadState(x,ground,z):TerrainAt(x,ground,z)):BlockType.Air;
            if(ground<1||ground+16>=128||(gBlock!=BlockType.Grass&&(!allowDirt||gBlock!=BlockType.Dirt)))continue;
            if(biome==Biome.AlpineHighlands && ground>=_climate.AlpineSnowline(x,z)-1)continue;
            WoodSpecies species=TreeGenerator.ChooseSpecies(biome,season,biome==Biome.WillowFen||NearWater(x,z,ground),h);
            if(dist>TreeGenerator.MaxRadius(species))continue;
            TreeGenerator.TryPlace(species,new(x,ground,z),h,ReadState,WriteState);
        }
        for(int z=0;z<16;z++)for(int x=0;x<16;x++)
        {
            long wx=bx+x,wz=bz+z;int topY=Math.Min(126,Math.Max(Surface(wx,wz),63)+22);int ground=-1;for(int y=topY;y>0;y--)if(Blocks.IsSolid(ReadState(wx,y,wz))){ground=y;break;}
            if(ground<1||ReadState(wx,ground+1,wz)!=BlockType.Air)continue;ulong h=Hash(seed^0x504c414e,wx,0,wz);var biome=BiomeAt(wx,wz);
            if(biome==Biome.Desert&&ReadState(wx,ground,wz)==BlockType.Sand)
            {
                if(h%450==0&&ground+4<128){int height=2+(int)((h>>8)%3);bool clear=true;for(int y=1;y<=height&&clear;y++)for(int di=0;di<Cardinal4.Length;di++){var d=Cardinal4[di];if(TerrainAt(wx+d.X,ground+y,wz+d.Z)!=BlockType.Air)clear=false;}if(clear)for(int y=1;y<=height;y++)WriteState(wx,ground+y,wz,BlockType.Cactus);}
                else if(h%160==0)WriteState(wx,ground+1,wz,BlockType.DeadBush);continue;
            }
            BlockType top=ReadState(wx,ground,wz);
            if(biome==Biome.SnowyForest && (top==BlockType.Grass || WoodContent.IsLog(top) || WoodContent.IsLeaves(top)))
            {
                WriteState(wx,ground+1,wz,BlockType.Snow);
                continue;
            }
            if(biome==Biome.IceFlats && !IceContent.IsIce(top) && !Lava.Fluid(top))
            {
                if(h%240==0 && top is (BlockType.Grass or BlockType.Dirt or BlockType.Gravel))
                {
                    if(top==BlockType.Grass)WriteState(wx,ground,wz,BlockType.Dirt);
                    WriteState(wx,ground+1,wz,BlockType.DeadBush);
                }
                else if(top is (BlockType.Grass or BlockType.Dirt or BlockType.Stone or BlockType.Gravel) || WoodContent.IsLog(top) || WoodContent.IsLeaves(top))
                    WriteState(wx,ground+1,wz,BlockType.Snow);
                continue;
            }
            if(biome==Biome.AlpineHighlands)
            {
                int snowline=_climate.AlpineSnowline(wx,wz);
                if(ground>=snowline && (top is (BlockType.Grass or BlockType.Dirt or BlockType.Stone or BlockType.Gravel) || WoodContent.IsLog(top) || WoodContent.IsLeaves(top)))
                {
                    WriteState(wx,ground+1,wz,BlockType.Snow);
                    continue;
                }
                if(top==BlockType.Grass)
                {
                    if(h%140==0)WriteState(wx,ground+1,wz,(h>>16&1)==0?BlockType.Daisy:BlockType.Cornflower);
                    else if(h%100<9)WriteState(wx,ground+1,wz,BlockType.TallGrass);
                }
                continue;
            }
            if(biome==Biome.DryScrublands)
            {
                if(top==BlockType.Sand)
                {
                    if(h%950==0&&ground+4<128){int height=2+(int)((h>>8)%2);bool clear=true;for(int y=1;y<=height&&clear;y++)for(int di=0;di<Cardinal4.Length;di++){var d=Cardinal4[di];if(TerrainAt(wx+d.X,ground+y,wz+d.Z)!=BlockType.Air)clear=false;}if(clear)for(int y=1;y<=height;y++)WriteState(wx,ground+y,wz,BlockType.Cactus);}
                    else if(h%90==0)WriteState(wx,ground+1,wz,BlockType.DeadBush);
                }
                else if(top is (BlockType.Grass or BlockType.Dirt))
                {
                    if(h%75==0)WriteState(wx,ground+1,wz,BlockType.DeadBush);
                    else if(h%100<12)WriteState(wx,ground+1,wz,BlockType.TallGrass);
                }
                continue;
            }
            if(biome==Biome.WildflowerMeadows)
            {
                if(season==Season.Winter && (top==BlockType.Grass || WoodContent.IsLog(top) || WoodContent.IsLeaves(top)))
                {WriteState(wx,ground+1,wz,BlockType.Snow);continue;}
                if(top!=BlockType.Grass)continue;
                if(h%160==7){WriteState(wx,ground+1,wz,WildlifeContent.LavenderBlock);continue;}
                if(MeadowFlower(wx,wz,h) is BlockType mFlower)WriteState(wx,ground+1,wz,mFlower);
                else if(h%100<15)
                {
                    bool doublePlant=h%11==0&&ground+2<128&&ReadState(wx,ground+2,wz)==BlockType.Air;
                    WriteState(wx,ground+1,wz,doublePlant?BlockType.DoubleTallGrassLower:BlockType.TallGrass);
                    if(doublePlant)WriteState(wx,ground+2,wz,BlockType.DoubleTallGrassUpper);
                }
                continue;
            }
            if(biome==Biome.WillowFen)
            {
                if(top!=BlockType.Grass)continue;
                if(h%120==0)WriteState(wx,ground+1,wz,(h>>16&1)==0?BlockType.Cornflower:BlockType.Violet);
                else if(h%100<24)
                {
                    bool doublePlant=h%10==0&&ground+2<128&&ReadState(wx,ground+2,wz)==BlockType.Air;
                    WriteState(wx,ground+1,wz,doublePlant?BlockType.DoubleTallGrassLower:BlockType.TallGrass);
                    if(doublePlant)WriteState(wx,ground+2,wz,BlockType.DoubleTallGrassUpper);
                }
                continue;
            }
            if(top!=BlockType.Grass)continue;
            if(season==Season.Spring && h%139==0)WriteState(wx,ground+1,wz,(h>>16&1)==0?BlockType.Peony:BlockType.Violet);
            else if(h%210==11)WriteState(wx,ground+1,wz,WildlifeContent.LavenderBlock);
            else if(ForestFlower(wx,wz,h) is BlockType flower)WriteState(wx,ground+1,wz,flower);
            else if(h%100<22)
            {
                bool doublePlant=h%13==0&&ground+2<128&&ReadState(wx,ground+2,wz)==BlockType.Air;
                WriteState(wx,ground+1,wz,doublePlant?BlockType.DoubleTallGrassLower:BlockType.TallGrass);
                if(doublePlant)WriteState(wx,ground+2,wz,BlockType.DoubleTallGrassUpper);
            }
        }
        return data;
    }
    private static readonly BlockType[] PatchFlowers={BlockType.RedFlower,BlockType.YellowFlower,BlockType.Cornflower,
        BlockType.Daisy,BlockType.Marigold};
    private static readonly BlockType[] MeadowFlowers={BlockType.RedFlower,BlockType.YellowFlower,BlockType.Cornflower,
        BlockType.Daisy,BlockType.Marigold,BlockType.Peony,BlockType.Violet};
    private BlockType? MeadowFlower(long x,long z,ulong variation)
    {
        if(variation%100>=56)return null;
        const int spacing=8;
        long gx=Coordinates.FloorDiv(x,spacing),gz=Coordinates.FloorDiv(z,spacing);
        for(long cz=gz-1;cz<=gz+1;cz++)for(long cx=gx-1;cx<=gx+1;cx++)
        {
            ulong patch=Hash(seed^0x4d454144,cx,0,cz);
            if(patch%3==0)continue;
            long dx=x-(cx*spacing+(long)((patch>>8)%8)),dz=z-(cz*spacing+(long)((patch>>16)%8));
            int rx=3+(int)((patch>>24)%3),rz=3+(int)((patch>>32)%3);
            if(dx*dx*rz*rz+dz*dz*rx*rx>rx*rx*rz*rz)continue;
            ulong species=variation%6==0 ? patch>>48 : patch>>40;
            return MeadowFlowers[species%(ulong)MeadowFlowers.Length];
        }
        return null;
    }
    private BlockType? ForestFlower(long x,long z,ulong variation)
    {
        if(variation%100>=48)return null;
        const int spacing=12;
        long gx=Coordinates.FloorDiv(x,spacing),gz=Coordinates.FloorDiv(z,spacing);
        for(long cz=gz-1;cz<=gz+1;cz++)for(long cx=gx-1;cx<=gx+1;cx++)
        {
            ulong patch=Hash(seed^0x464c4f57,cx,0,cz);
            if(patch%4!=0)continue;
            long dx=x-(cx*spacing+(long)((patch>>8)%12)),dz=z-(cz*spacing+(long)((patch>>16)%12));
            int rx=3+(int)((patch>>24)%4),rz=2+(int)((patch>>32)%4);
            if(dx*dx*rz*rz+dz*dz*rx*rx>rx*rx*rz*rz)continue;
            ulong species=variation%5==0 ? patch>>48 : patch>>40;
            return PatchFlowers[species%(ulong)PatchFlowers.Length];
        }
        return null;
    }

    private void IndustrialDeposits()
    {
        // Feature owners and their PRNGs are independent from the original ore
        // sequence. Both sides of a chunk border evaluate the same footprints.
        for(long cz=address.Z-1;cz<=address.Z+1;cz++)for(long cx=address.X-1;cx<=address.X+1;cx++)
        {
            var copper=new Random(unchecked((int)Hash(seed^0x434f5050,cx,0,cz)));
            for(int attempt=0;attempt<4;attempt++)
            {
                long x=cx*16+copper.Next(16),z=cz*16+copper.Next(16);
                int y=copper.Next(20,63);
                int lean=copper.Next(2)==0 ? -1 : 1;
                if(x+3<address.BlockX || x-3>address.BlockX+15 || z+3<address.BlockZ || z-3>address.BlockZ+15)continue;
                for(int step=-3;step<=3;step++)for(int offset=-1;offset<=1;offset++)
                {
                    var p=new Point3(x+step,y+offset,z+step*lean/2);
                    if((offset==0 || Hash(seed^0x43505253,p.X,p.Y,p.Z)%3!=0)
                        && ChunkGameplay.Owns(address,p) && At(p.X,p.Y,p.Z)==BlockType.Stone)
                        Write(p.X,p.Y,p.Z,BlockType.CopperOre);
                }
            }

            var clay=new Random(unchecked((int)Hash(seed^0x434c4159,cx,0,cz)));
            for(int attempt=0;attempt<4;attempt++)
            {
                long x=cx*16+clay.Next(16),z=cz*16+clay.Next(16);
                double angle=clay.NextDouble()*Math.PI;
                if(x+6<address.BlockX || x-6>address.BlockX+15 || z+6<address.BlockZ || z-6>address.BlockZ+15)continue;
                Column profile=Profile(x,z);
                var water=terrain.GenerationVersion>=3 ? WaterProfile(x,z) : new WaterColumn(profile.Surface,profile.Bed,profile.Water,NaturalWater.None);
                if(!water.Wet || water.Level-water.Floor>5 || !Water.IsWater(TerrainAt(x,water.Floor+1,z,profile)))continue;
                bool river=water.Kind==NaturalWater.River;
                int y=water.Floor;
                // A tapered cluster of overlapping ellipsoids, as in Beta's
                // water-seeded clay blobs. Shore sand can be part of the same blob.
                for(int step=-4;step<=4;step++)
                {
                    long bx=x+(long)Math.Round(Math.Cos(angle)*step),bz=z+(long)Math.Round(Math.Sin(angle)*step);
                    int radius=Math.Abs(step)<3 ? 2 : 1;
                    for(int dz=-radius;dz<=radius;dz++)for(int dx=-radius;dx<=radius;dx++)
                    for(int dy=-1;dy<=1;dy++)
                    {
                        var p=new Point3(bx+dx,y+dy,bz+dz);
                        if(dx*dx+dz*dz+dy*dy*2>radius*radius || !ChunkGameplay.Owns(address,p))continue;
                        BlockType b=At(p.X,p.Y,p.Z);
                        if(b==BlockType.Sand || river && b is (BlockType.Gravel or BlockType.Dirt) && Water.IsWater(At(p.X,p.Y+1,p.Z)))
                            Write(p.X,p.Y,p.Z,BlockType.Clay);
                    }
                }
            }
        }
    }
    private void Animals(PaletteChunk data)
    {
        ulong h=Hash(seed^0x53504157,address.X,0,address.Z);if(h%7!=0)return;var random=new Random(unchecked((int)h));
        Biome biome=BiomeAt(address.BlockX+8,address.BlockZ+8);
        MobSpecies species=SelectBiomeSpecies(biome,h>>12);
        byte slimeColor=species==MobSpecies.Slime?(byte)((h>>24)&15):(byte)0;
        var def=MobDefinitions.Get(species);
        for(int attempt=0;attempt<16;attempt++)
        {
            long x=address.BlockX+random.Next(2,14),z=address.BlockZ+random.Next(2,14);
            int y=Surface(x,z);
            if(Math.Abs(x)<12&&Math.Abs(z)<12||y+3>=128)continue;
            BlockType ground=ReadCell(data,x,y,z);
            bool validGround=species switch
            {
                MobSpecies.DesertFox or MobSpecies.Coyote => ground is BlockType.Sand or BlockType.Dirt or BlockType.Grass or BlockType.Sandstone,
                MobSpecies.MountainGoat => ground is BlockType.Stone or BlockType.Gravel or BlockType.Grass or BlockType.Dirt or BlockType.Snow,
                MobSpecies.GrizzlyBear or MobSpecies.Wolf => ground is BlockType.Grass or BlockType.Dirt or BlockType.Snow or BlockType.Stone,
                MobSpecies.MarshFrog or MobSpecies.Slime => ground is BlockType.Grass or BlockType.Dirt or BlockType.Clay || Water.IsWater(ground),
                MobSpecies.Tiger => ground is BlockType.Grass or BlockType.Dirt or BlockType.Sand,
                MobSpecies.Rabbit => ground is BlockType.Grass or BlockType.Dirt or BlockType.Snow or BlockType.Sand,
                MobSpecies.Pheasant or MobSpecies.Turkey => ground is BlockType.Grass or BlockType.Dirt,
                _ when MobDefinitions.IsFlyingBird(species) => ground is BlockType.Grass or BlockType.Dirt or BlockType.Snow or BlockType.Sand or BlockType.Stone || WoodContent.IsLeaves(ground) || WoodContent.IsLog(ground),
                _ => ground==BlockType.Grass
            };
            if(!validGround)continue;
            bool clear=true;for(int dy=1;dy<=2;dy++)if(Blocks.IsSolid(ReadCell(data,x,y+dy,z))||Lava.Fluid(ReadCell(data,x,y+dy,z)))clear=false;if(!clear)continue;
            int spawnY = y + 1;
            if (MobDefinitions.IsFlyingBird(species))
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
            byte coatVariant=PassiveMobPopulation.SelectCoatVariant(species,biome);
            _animals.Add(new(new(species,Vector3.Zero,random.NextSingle()*MathHelper.TwoPi-MathHelper.Pi,def.MaximumHealth,SlimeColor:slimeColor,CoatVariant:coatVariant),new(x+.5,spawnY,z+.5)));break;
        }
    }
    private static MobSpecies SelectBiomeSpecies(Biome biome,ulong roll) => biome switch
    {
        Biome.Temperate => (roll%18) switch { 0=>MobSpecies.Pig, 1=>MobSpecies.Cow, 2=>MobSpecies.Sheep, 3=>MobSpecies.Chicken, 4 or 5=>MobSpecies.Deer, 6=>MobSpecies.Wolf, 7=>MobSpecies.Tiger, 8 or 9=>MobSpecies.Rabbit, 10=>MobSpecies.Pheasant, 11=>MobSpecies.Turkey, 12=>MobSpecies.Robin, 13=>MobSpecies.Cardinal, 14=>MobSpecies.BlueJay, 15=>MobSpecies.Goldfinch, 16=>MobSpecies.Crow, _=>MobSpecies.Owl },
        Biome.WildflowerMeadows => (roll%15) switch { 0=>MobSpecies.Pig, 1=>MobSpecies.Cow, 2=>MobSpecies.Sheep, 3=>MobSpecies.Chicken, 4 or 5=>MobSpecies.Deer, 6 or 7=>MobSpecies.Rabbit, 8=>MobSpecies.Pheasant, 9=>MobSpecies.Turkey, 10=>MobSpecies.Robin, 11=>MobSpecies.Cardinal, 12 or 13=>MobSpecies.Goldfinch, _=>MobSpecies.Crow },
        Biome.WillowFen => (roll%14) switch { 0=>MobSpecies.Slime, 1 or 2 or 3=>MobSpecies.MarshFrog, 4=>MobSpecies.Sheep, 5=>MobSpecies.Pig, 6=>MobSpecies.Tiger, 7 or 8=>MobSpecies.Turkey, 9=>MobSpecies.Robin, 10 or 11=>MobSpecies.Crow, 12=>MobSpecies.Raven, _=>MobSpecies.Owl },
        Biome.SnowyForest => (roll%10) switch { 0 or 1=>MobSpecies.GrizzlyBear, 2 or 3=>MobSpecies.Wolf, 4 or 5=>MobSpecies.Rabbit, 6=>MobSpecies.Cardinal, 7=>MobSpecies.BlueJay, 8=>MobSpecies.Raven, _=>MobSpecies.Owl },
        Biome.AlpineHighlands => (roll%10) switch { 0 or 1=>MobSpecies.MountainGoat, 2 or 3=>MobSpecies.GrizzlyBear, 4=>MobSpecies.Wolf, 5=>MobSpecies.BlueJay, 6=>MobSpecies.Crow, 7 or 8=>MobSpecies.Raven, _=>MobSpecies.Owl },
        Biome.Desert => (roll%3) switch { 0 or 1=>MobSpecies.DesertFox, _=>MobSpecies.Coyote },
        Biome.DryScrublands => (roll%10) switch { 0 or 1=>MobSpecies.DesertFox, 2 or 3=>MobSpecies.Coyote, 4=>MobSpecies.Tiger, 5 or 6=>MobSpecies.Rabbit, 7=>MobSpecies.Pheasant, 8=>MobSpecies.Goldfinch, _=>MobSpecies.Crow },
        Biome.IceFlats => (roll%3) switch { 0 or 1=>MobSpecies.Rabbit, _=>MobSpecies.Raven },
        _ => (MobSpecies)(roll&3)
    };
}
