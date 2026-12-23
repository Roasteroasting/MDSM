using System;
using Microsoft.Xna.Framework;

namespace MDSM.Worlds;

public enum Biome
{
    Temperate = 0,
    Desert = 1,
    SnowyForest = 2,
    WildflowerMeadows = 3,
    WillowFen = 4,
    AlpineHighlands = 5,
    IceFlats = 6,
    DryScrublands = 7
}
public sealed class Climate(int seed)
{
    public const int AlpineSnowlineY = 82;
    internal const int NoiseTemperatureScale = 1408;
    internal const int NoiseHumidityScale = 1760;
    // Older saves keep their original landscape and temperate weather identity.
    public bool VariedGeneration {get;internal set;}
    internal bool NoiseBiomes { get; set; }
    internal long OriginX,OriginZ;
    public Biome At(int x,int z)=>At(OriginX+x,OriginZ+z);
    public static readonly string[] BiomeKeys =
    {
        "temperate", "desert", "snowy_forest", "wildflower_meadows",
        "willow_fen", "alpine_highlands", "ice_flats", "dry_scrublands"
    };
    public static bool TryParseBiome(string token, out Biome biome)
    {
        if (string.IsNullOrWhiteSpace(token)) { biome = default; return false; }
        switch (token.Trim().ToLowerInvariant())
        {
            case "temperate": biome = Biome.Temperate; return true;
            case "desert": biome = Biome.Desert; return true;
            case "snowy_forest":
            case "snowyforest": biome = Biome.SnowyForest; return true;
            case "wildflower_meadows":
            case "wildflowermeadows":
            case "meadows": biome = Biome.WildflowerMeadows; return true;
            case "willow_fen":
            case "willowfen":
            case "fen": biome = Biome.WillowFen; return true;
            case "alpine_highlands":
            case "alpinehighlands":
            case "alpine": biome = Biome.AlpineHighlands; return true;
            case "ice_flats":
            case "iceflats": biome = Biome.IceFlats; return true;
            case "dry_scrublands":
            case "dryscrublands":
            case "scrublands": biome = Biome.DryScrublands; return true;
            default: biome = default; return false;
        }
    }
    public static string DisplayName(Biome biome) => biome switch
    {
        Biome.Desert => "DESERT",
        Biome.SnowyForest => "SNOWY FOREST",
        Biome.WildflowerMeadows => "WILDFLOWER MEADOWS",
        Biome.WillowFen => "WILLOW FEN",
        Biome.AlpineHighlands => "ALPINE HIGHLANDS",
        Biome.IceFlats => "ICE FLATS",
        Biome.DryScrublands => "DRY SCRUBLANDS",
        _ => "TEMPERATE"
    };
    public static bool IsPermanentSnow(Biome biome) => biome is Biome.SnowyForest or Biome.IceFlats;
    public static bool IsSnowyAt(Biome biome, int y, int snowline = AlpineSnowlineY) =>
        biome is Biome.SnowyForest or Biome.IceFlats || (biome == Biome.AlpineHighlands && y >= snowline);
    public static bool IsSnowWeatherBiome(Biome biome, int y, bool winterSeason) => biome switch
    {
        Biome.SnowyForest or Biome.IceFlats => true,
        Biome.AlpineHighlands => winterSeason || y >= AlpineSnowlineY - 6,
        Biome.Desert => false,
        _ => winterSeason
    };
    public static bool IsColdBreathBiome(Biome biome, int y) =>
        biome is Biome.SnowyForest or Biome.IceFlats || (biome == Biome.AlpineHighlands && y >= AlpineSnowlineY - 6);
    public static bool SupportsShoreCrops(Biome biome) =>
        biome is Biome.Temperate or Biome.WildflowerMeadows or Biome.WillowFen;
    public static bool SupportsSpringCherry(Biome biome) =>
        biome is Biome.Temperate or Biome.WildflowerMeadows;
    internal double SampleTemperature(long x,long z)
    {
        if (!VariedGeneration) return 0.0;
        if (NoiseBiomes) return Field(seed ^ 0x54454d50,x,z,NoiseTemperatureScale);
        return x>=int.MinValue && x<=int.MaxValue && z>=int.MinValue && z<=int.MaxValue?Temperature(seed,(int)x,(int)z):WideTemperature(seed,x,z);
    }
    internal double SampleMoisture(long x,long z)
        => VariedGeneration && NoiseBiomes ? Field(seed ^ 0x48554d49,x,z,NoiseHumidityScale) : 0.0;
    internal double SampleElevation(long x,long z)
        => VariedGeneration && NoiseBiomes ? Streaming.InfiniteFeatures.Noise(seed ^ 0x4d4f554e,x/480.0,0,z/480.0) : 0.0;
    internal int AlpineSnowline(long x,long z)
        => AlpineSnowlineY + (int)Math.Round(Streaming.InfiniteFeatures.Noise(seed ^ 0x534e4f57,x/28.0,0,z/28.0)*3.5);
    public Biome At(long x,long z)
    {
        if (!VariedGeneration) return Biome.Temperate;
        if (NoiseBiomes)
        {
            double temperature = SampleTemperature(x,z);
            double moisture = SampleMoisture(x,z);
            double elevation = SampleElevation(x,z);
            if (elevation > 0.38 && temperature < 0.34) return Biome.AlpineHighlands;
            if (temperature < -0.26) return moisture < -0.02 ? Biome.IceFlats : Biome.SnowyForest;
            if (temperature > 0.24 && moisture < 0.04) return Biome.Desert;
            if (temperature > 0.11 && moisture < 0.14) return Biome.DryScrublands;
            if (moisture > 0.18 && elevation < 0.12) return Biome.WillowFen;
            if (moisture >= -0.14 && moisture <= 0.16 && temperature >= -0.14 && temperature <= 0.16 && elevation > -0.14)
                return Biome.WildflowerMeadows;
            return Biome.Temperate;
        }
        return SampleTemperature(x,z)
            switch { > .32 => Biome.Desert, < -.30 => Biome.SnowyForest, _ => Biome.Temperate };
    }
    internal bool ShouldFreezeWater(long wx,long wz,float shoreDistance,bool winterSeason=false)
    {
        if (!VariedGeneration) return false;
        Biome biome = At(wx, wz);
        if (biome is Biome.Desert or Biome.DryScrublands) return false;
        double coldEdge = NoiseBiomes ? -0.26 : -0.30;
        double coldness = coldEdge - SampleTemperature(wx,wz);
        double coldFactor;
        if (biome == Biome.IceFlats)
            coldFactor = Math.Max(0.76, Math.Clamp(coldness / 0.14, 0.0, 1.0));
        else if (biome == Biome.AlpineHighlands)
            coldFactor = Math.Max(0.64, Math.Clamp(coldness / 0.14, 0.0, 1.0));
        else if (coldness > 0.0)
            coldFactor = Math.Clamp(coldness / 0.14, 0.0, 1.0);
        else if (winterSeason && biome is Biome.Temperate or Biome.WildflowerMeadows or Biome.WillowFen)
            coldFactor = biome == Biome.WillowFen ? 0.55 : 0.42;
        else
            return false;
        double shelfBonus = Math.Clamp(1.0 - shoreDistance / 6.5, 0.0, 1.0);
        double sheet = Streaming.InfiniteFeatures.Noise(seed ^ 0x49434553, wx / 26.0, 0, wz / 26.0);
        double detail = Streaming.InfiniteFeatures.Noise(seed ^ 0x49434546, wx / 9.5, 0, wz / 9.5);
        double edge = Streaming.InfiniteFeatures.Noise(seed ^ 0x49434545, wx / 4.2, 0, wz / 4.2);
        double organic = sheet * 0.56 + detail * 0.32 + edge * 0.12;
        double score = coldFactor * 0.72 + shelfBonus * 0.42 + organic * 0.45;
        if (score >= 0.52) return true;
        if (coldFactor > 0.18 && shoreDistance >= 3.0f)
        {
            double floe = Streaming.InfiniteFeatures.Noise(seed ^ 0x464c4f45, wx / 7.5, 0, wz / 7.5) * 0.72 + edge * 0.28;
            double floeGate = Streaming.InfiniteFeatures.Noise(seed ^ 0x464c4f47, wx / 34.0, 0, wz / 34.0);
            if (floeGate > -0.10 && floe > 0.56 - coldFactor * 0.16) return true;
        }
        return false;
    }
    internal static float EstimateShoreDistance(Func<long,int,long,BlockType> readBlock,long x,int y,long z)
    {
        foreach (int r in ShoreProbeRadii)
        {
            int d = Math.Max(1, (int)Math.Round(r * 0.707106781));
            if (IsLandAt(readBlock, x + r, y, z) || IsLandAt(readBlock, x - r, y, z)
                || IsLandAt(readBlock, x, y, z + r) || IsLandAt(readBlock, x, y, z - r))
                return r;
            if (IsLandAt(readBlock, x + d, y, z + d) || IsLandAt(readBlock, x - d, y, z + d)
                || IsLandAt(readBlock, x + d, y, z - d) || IsLandAt(readBlock, x - d, y, z - d))
                return MathF.Sqrt(d * d + d * d);
        }
        return 8f;
    }
    private static readonly int[] ShoreProbeRadii = { 1, 2, 3, 5, 7 };
    private static bool IsLandAt(Func<long,int,long,BlockType> readBlock,long x,int y,long z)
    {
        BlockType b = readBlock(x, y, z);
        if (Blocks.IsSolid(b) && !IceContent.IsIce(b)) return true;
        if (y + 1 < World.Height)
        {
            BlockType above = readBlock(x, y + 1, z);
            if (Blocks.IsSolid(above) && !IceContent.IsIce(above)) return true;
        }
        return false;
    }

    private static double Field(int seed,long x,long z,int scale)
        => Noise(seed,x,z,scale)*.67 + Noise(seed+1,x,z,scale/2)*.23 + Noise(seed+2,x,z,scale/4)*.10;

    private static double Noise(int seed,long x,long z,int scale)
    {
        long ix=Streaming.Coordinates.FloorDiv(x,scale),iz=Streaming.Coordinates.FloorDiv(z,scale);
        double fx=(x-ix*scale)/(double)scale,fz=(z-iz*scale)/(double)scale;
        double u=Fade(fx),v=Fade(fz);
        double a=Gradient(0,0),b=Gradient(1,0),c=Gradient(0,1),d=Gradient(1,1);
        return 2*((a+(b-a)*u)*(1-v)+(c+(d-c)*u)*v);

        static double Fade(double t)=>t*t*t*(t*(t*6-15)+10);
        double Gradient(int dx,int dz)
        {
            double px=fx-dx,pz=fz-dz;
            return (Streaming.InfiniteFeatures.Hash(seed,ix+dx,0,iz+dz)&7) switch
            {
                0=>px,1=>-px,2=>pz,3=>-pz,
                4=>(px+pz)*.707106781,5=>(px-pz)*.707106781,
                6=>(pz-px)*.707106781,_=>(-px-pz)*.707106781
            };
        }
    }
    private static float WideTemperature(int seed,long x,long z)
    {double fx=x/180.0,fz=z/180.0;long ix=(long)Math.Floor(fx),iz=(long)Math.Floor(fz);fx-=ix;fz-=iz;fx=fx*fx*(3-2*fx);fz=fz*fz*(3-2*fz);float H(long a,long b){ulong h=unchecked((ulong)(a*73856093L^b*19349663L^seed));h=(h^(h>>32))*0x9e3779b97f4a7c15UL;return (h&65535)/32767.5f-1;}return (float)((H(ix,iz)*(1-fx)+H(ix+1,iz)*fx)*(1-fz)+(H(ix,iz+1)*(1-fx)+H(ix+1,iz+1)*fx)*fz);}
    internal bool WaterCandidate(int x,int z)
        =>At(x,z)!=Biome.Desert || DesertVegetation.Hash(seed^0x57415452,x,z)%100<15;
    internal static float Temperature(int seed,int x,int z)
    {
        float fx=x/180f,fz=z/180f;int ix=(int)MathF.Floor(fx),iz=(int)MathF.Floor(fz);fx-=ix;fz-=iz;
        fx=fx*fx*(3-2*fx);fz=fz*fz*(3-2*fz);
        float H(int a,int b){uint h=unchecked((uint)(a*73856093^b*19349663^seed^0x42494f4d));h=(h^(h>>16))*0x7feb352d;h^=h>>15;return(h&65535)/32767.5f-1;}
        return MathHelper.Lerp(MathHelper.Lerp(H(ix,iz),H(ix+1,iz),fx),MathHelper.Lerp(H(ix,iz+1),H(ix+1,iz+1),fx),fz);
    }
    internal void SnowCover(World world)
    {
        if(!VariedGeneration)return;
        for(int z=0;z<world.Depth;z++)for(int x=0;x<world.Width;x++)
        {
            Biome b = At(x,z);
            if(!IsPermanentSnow(b) && b!=Biome.AlpineHighlands)continue;
            int y=world.SurfaceY(x,z);
            bool frozeWater=false;
            for(int wy=World.Height-2;wy>y && wy>=1;wy--)
            {
                BlockType bt=world.GetBlock(x,wy,z);
                if(bt==BlockType.Air)continue;
                if(bt==BlockType.WaterSource)
                {
                    float shoreDist=EstimateShoreDistance((px,py,pz)=>world.GetBlock(px,py,pz),x,wy,z);
                    if(ShouldFreezeWater(OriginX+x,OriginZ+z,shoreDist))
                    {world.SetGeneratedBlock(x,wy,z,IceContent.Block);frozeWater=true;}
                }
                break;
            }
            if(!frozeWater && y>=0 && y+1<World.Height && world.GetBlock(x,y+1,z)==BlockType.Air
                && (IsPermanentSnow(b) || y>=AlpineSnowline(OriginX+x,OriginZ+z)))
            {
                BlockType top=world.GetBlock(x,y,z);
                if(!Lava.Fluid(top) && !IceContent.IsIce(top))world.SetGeneratedBlock(x,y+1,z,BlockType.Snow);
            }
        }
    }
}

public readonly record struct WeatherState(double UntilNext,double Remaining,float X,float Z,float Radius,uint RandomState,double MotionSeconds=0);
public sealed class Weather
{
    public const int HeatMeltLightThreshold = 11;
    private static readonly (int X, int Z)[] Cardinal2D = [(1, 0), (-1, 0), (0, 1), (0, -1)];
    private readonly World _world;
    private uint _random;
    private double _next,_remaining,_snowTick,_meltTick,_freezeTick;
    private int _meltCursor;
    private float _x,_z,_radius;
    private double _absoluteX,_absoluteZ;
    private bool _dryScrubStorm = true;
    internal MDSM.Worlds.Streaming.WorldPosition Center=>new(_absoluteX,0,_absoluteZ);
    internal void RestoreCenter(MDSM.Worlds.Streaming.WorldPosition center)
    {if(!center.Valid)throw new System.IO.InvalidDataException("Invalid weather center.");_absoluteX=center.X;_absoluteZ=center.Z;if(_world.IsInfinite){_x=(float)(_absoluteX-_world.OriginX);_z=(float)(_absoluteZ-_world.OriginZ);}}
    public double MotionSeconds {get;private set;}
    public bool Active=>_remaining>0;
    public double Remaining=>_remaining;
    public Weather(World world){_world=world;_random=unchecked((uint)world.Seed^0x57454154);if(_random==0)_random=1;_next=90+Next()*150;}
    private float Next(){_random^=_random<<13;_random^=_random>>17;_random^=_random<<5;return(_random&0xffffff)/16777216f;}
    private bool IsSnowClimate(int x,int z)
        => Climate.IsSnowWeatherBiome(_world.Climate.At(x,z), _world.SurfaceY(x,z), _world.Seasons.Winter);
    public bool Precipitation(int x,int z)
    {
        if(!Active || (x-_x)*(x-_x)+(z-_z)*(z-_z)>=_radius*_radius)return false;
        Biome b=_world.Climate.At(x,z);
        if(b==Biome.Desert)return false;
        if(b==Biome.DryScrublands && !_world.Seasons.Winter && !_dryScrubStorm)return false;
        return true;
    }
    internal bool Precipitation(Vector3 position)=>Precipitation((int)MathF.Floor(position.X),(int)MathF.Floor(position.Z));
    public bool RainAt(int x,int z)=>Precipitation(x,z) && !IsSnowClimate(x,z);
    internal bool RainAt(Vector3 position)=>RainAt((int)MathF.Floor(position.X),(int)MathF.Floor(position.Z));
    public bool SnowAt(int x,int z)=>Precipitation(x,z) && IsSnowClimate(x,z);
    internal bool SnowAt(Vector3 position)=>SnowAt((int)MathF.Floor(position.X),(int)MathF.Floor(position.Z));
    public bool ExposedRain(Vector3 p)
    {int x=(int)MathF.Floor(p.X),z=(int)MathF.Floor(p.Z);return RainAt(x,z) && _world.SurfaceY(x,z)<p.Y;}
    public void Update(double dt,Vector3 player)
    {
        if(!double.IsFinite(dt)||dt<=0)return;
        MotionSeconds+=dt;
        if(_remaining>0)_remaining=Math.Max(0,_remaining-dt);
        else if((_next-=dt)<=0)
        {
            _next=180+Next()*300;
            if(Next()<.7f){_dryScrubStorm=Next()<0.25f;_remaining=120+Next()*120;_x=_world.IsInfinite?player.X+(Next()-.5f)*128:Next()*_world.Width;_z=_world.IsInfinite?player.Z+(Next()-.5f)*128:Next()*_world.Depth;_radius=_world.IsInfinite?120:Math.Max(72,_world.Width*(.2f+Next()*.15f));if(_world.IsInfinite){_absoluteX=_world.OriginX+(double)_x;_absoluteZ=_world.OriginZ+(double)_z;}}
        }
        // Only a handful of exposed nearby columns accumulate snow per second.
        // Remote precipitation is visual/climate state, not a full-world block scan.
        _snowTick+=dt;if(_snowTick<1||!Active)return;_snowTick%=1;
        for(int i=0;i<8;i++)
        {
            int x=(int)player.X+(int)(Next()*65)-32,z=(int)player.Z+(int)(Next()*65)-32;
            if(!_world.Contains(x,0,z)||!Precipitation(x,z)||!IsSnowClimate(x,z))continue;
            int y=_world.SurfaceY(x,z);
            if(y<0 || y+1>=World.Height || _world.GetBlock(x,y+1,z)!=BlockType.Air)continue;
            BlockType top=_world.GetBlock(x,y,z);
            if(IceContent.IsIce(top) || Lava.Fluid(top))continue;
            if(!_world.Lighting.TryCachedPacked(new Point3(_world.OriginX+x,y+1,_world.OriginZ+z),out byte snowPacked) || (snowPacked&15)>=HeatMeltLightThreshold)continue;
            _world.SetBlock(x,y+1,z,BlockType.Snow);
        }
    }
    public void TickFreezeMelt(double dt,Vector3 center)
    {
        if(!double.IsFinite(dt)||dt<=0||_world.IsRemote)return;
        _meltTick+=dt;
        if(_meltTick>=0.25)
        {
            _meltTick%=0.25;
            int cx=(int)MathF.Floor(center.X),cy=(int)MathF.Floor(center.Y),cz=(int)MathF.Floor(center.Z);
            int yMin=Math.Max(1,cy-4),yMax=Math.Min(World.Height-1,cy+4);
            for(int i=0;i<25;i++)
            {
                int idx=_meltCursor++;
                if(_meltCursor>=625)_meltCursor=0;
                int x=cx+(idx%25)-12,z=cz+(idx/25)-12;
                if(!_world.Contains(x,0,z)||!_world.TryGetChunkAt(_world.OriginX+x,_world.OriginZ+z,out var chunk))continue;
                int lx=Streaming.Coordinates.Mod(_world.OriginX+x,Chunk.Size);
                int lz=Streaming.Coordinates.Mod(_world.OriginZ+z,Chunk.Size);
                int solidY=_world.SurfaceY(x,z);
                if(solidY>=0)
                {
                    TryMeltCell(chunk,lx,solidY,lz,x,z);
                    if(solidY+1<World.Height)TryMeltCell(chunk,lx,solidY+1,lz,x,z);
                }
                for(int y=yMin;y<=yMax;y++)
                {
                    if(y==solidY || y==solidY+1)continue;
                    TryMeltCell(chunk,lx,y,lz,x,z);
                }
            }
        }
        _freezeTick+=dt;
        if(_freezeTick>=2.0)
        {
            _freezeTick%=2.0;
            int px=(int)MathF.Floor(center.X),pz=(int)MathF.Floor(center.Z);
            for(int i=0;i<4;i++)
            {
                int x=px+(int)(Next()*65)-32,z=pz+(int)(Next()*65)-32;
                if(SnowAt(x,z))TryFreezeColumn(x,z,requireShoreOrIce:false,requireSnowfall:true);
                else if(_world.Time.Daylight>=10)TryRadiantThawColumn(x,z,deterministic:false);
            }
        }
    }
    private void TryMeltCell(Chunk chunk,int lx,int y,int lz,int x,int z)
    {
        BlockType b=chunk.GetBlock(lx,y,lz);
        if(b!=BlockType.Snow && !IceContent.IsIce(b))return;
        if(!_world.Lighting.TryCachedPacked(new Point3(_world.OriginX+x,y,_world.OriginZ+z),out byte meltPacked) || (meltPacked&15)<HeatMeltLightThreshold)return;
        _world.SetBlock(x,y,z,b==BlockType.Snow?BlockType.Air:BlockType.WaterSource);
    }
    internal bool TryFreezeColumn(int x,int z,bool requireShoreOrIce=true,bool requireSnowfall=true)
    {
        if(_world.IsRemote || !_world.Contains(x,0,z) || !IsSnowClimate(x,z))return false;
        if(requireSnowfall && !SnowAt(x,z))return false;
        if(!_world.TryGetChunkAt(_world.OriginX+x,_world.OriginZ+z,out var chunk) || chunk.WaterCount==0)return false;
        int lx=Streaming.Coordinates.Mod(_world.OriginX+x,Chunk.Size);
        int lz=Streaming.Coordinates.Mod(_world.OriginZ+z,Chunk.Size);
        int solidY=chunk.SurfaceY(lx,lz);
        for(int y=World.Height-2;y>solidY && y>=1;y--)
        {
            BlockType b=chunk.GetBlock(lx,y,lz);
            if(b==BlockType.Air)continue;
            if(b!=BlockType.WaterSource || chunk.GetBlock(lx,y+1,lz)!=BlockType.Air)return false;
            if(!_world.Lighting.TryCachedPacked(new Point3(_world.OriginX+x,y,_world.OriginZ+z),out byte freezePacked) || (freezePacked&15)>=HeatMeltLightThreshold)return false;
            float shoreDist=Climate.EstimateShoreDistance((px,py,pz)=>_world.GetBlock(px,py,pz),x,y,z);
            if(!_world.Climate.ShouldFreezeWater(_world.OriginX+x,_world.OriginZ+z,shoreDist,winterSeason:_world.Seasons.Winter))return false;
            bool nearAnchor=IsFreezeAnchor(_world.GetBlock(x+1,y,z))
                || IsFreezeAnchor(_world.GetBlock(x-1,y,z))
                || IsFreezeAnchor(_world.GetBlock(x,y,z+1))
                || IsFreezeAnchor(_world.GetBlock(x,y,z-1));
            if(requireShoreOrIce)
            {
                if(!nearAnchor)return false;
            }
            else if(Next()>=(nearAnchor?0.25f:0.03f))
            {
                return false;
            }
            _world.SetBlock(x,y,z,IceContent.Block);
            return true;
        }
        return false;
    }
    internal bool TryRadiantThawColumn(int x,int z,bool deterministic=false)
    {
        if(_world.IsRemote || !_world.Contains(x,0,z) || SnowAt(x,z) || _world.Time.Daylight<10)return false;
        if(!_world.TryGetChunkAt(_world.OriginX+x,_world.OriginZ+z,out var chunk))return false;
        int lx=Streaming.Coordinates.Mod(_world.OriginX+x,Chunk.Size);
        int lz=Streaming.Coordinates.Mod(_world.OriginZ+z,Chunk.Size);
        int y=chunk.SurfaceY(lx,lz);
        if(y<1 || y+1>=World.Height)return false;
        if(!IceContent.IsIce(chunk.GetBlock(lx,y,lz)) || chunk.GetBlock(lx,y+1,lz)!=BlockType.Air)return false;
        if(!_world.Lighting.TryCachedPacked(new Point3(_world.OriginX+x,y+1,_world.OriginZ+z),out byte thawPacked) || (thawPacked>>4)<BlockLighting.Maximum)return false;
        int waterAdj=0,landAdj=0;
        foreach(var d in Cardinal2D)
        {
            BlockType n=_world.GetBlock(x+d.X,y,z+d.Z);
            if(Water.IsWater(n))waterAdj++;
            else if(Blocks.IsSolid(n) && !IceContent.IsIce(n))landAdj++;
        }
        double coldEdge=_world.Climate.NoiseBiomes?-0.26:-0.30;
        double coldness=_world.Climate.VariedGeneration?coldEdge-_world.Climate.SampleTemperature(_world.OriginX+x,_world.OriginZ+z):-1.0;
        double coldFactor=Math.Clamp(coldness/0.14,0.0,1.0);
        if(coldness>0.0)
        {
            if(waterAdj==0 && coldFactor>=0.55)return false;
            if(landAdj>0 && coldFactor>=0.70)return false;
        }
        Biome biome = _world.Climate.At(x, z);
        if (biome == Biome.IceFlats || (biome == Biome.AlpineHighlands && y >= _world.Climate.AlpineSnowline(_world.OriginX + x, _world.OriginZ + z) - 6))
        {
            if (waterAdj == 0) return false;
            if (landAdj > 0) return false;
        }
        bool winterTemp = coldness <= 0.0 && _world.Seasons.Winter && biome is Biome.Temperate or Biome.WildflowerMeadows or Biome.WillowFen;
        float chance = winterTemp ? (waterAdj > 0 ? 0.06f : 0.03f)
            : coldness <= 0.0 ? 0.20f
            : coldFactor < 0.45 ? (waterAdj > 0 ? 0.08f : 0.04f)
            : 0.025f * (1.0f - (float)coldFactor * 0.6f);
        if(!deterministic && Next()>=chance)return false;
        _world.SetBlock(x,y,z,BlockType.WaterSource);
        return true;
    }
    private static bool IsFreezeAnchor(BlockType b)=>Blocks.IsSolid(b)||IceContent.IsIce(b);
    public void SetClear()
    {
        _remaining=0;
        _next=180+Next()*300;
        _snowTick=0;
    }
    public void SetRain(MDSM.Worlds.Streaming.WorldPosition center)
    {
        _remaining=240;
        _dryScrubStorm=true;
        _next=180+Next()*300;
        _radius=_world.IsInfinite?256f:_world.Width;
        if(_world.IsInfinite)
        {
            _absoluteX=center.X;_absoluteZ=center.Z;
            _x=(float)(_absoluteX-_world.OriginX);
            _z=(float)(_absoluteZ-_world.OriginZ);
        }
        else
        {
            _x=Math.Clamp((float)center.X,0,_world.Width);
            _z=Math.Clamp((float)center.Z,0,_world.Depth);
            _absoluteX=_x;_absoluteZ=_z;
        }
    }
    internal void Reframe(Vector3 delta){if(_world.IsInfinite){_x=(float)(_absoluteX-_world.OriginX);_z=(float)(_absoluteZ-_world.OriginZ);}else{_x+=delta.X;_z+=delta.Z;}}
    public WeatherState Capture()=>new(_next,_remaining,_x,_z,_radius,_random,MotionSeconds);
    public void Restore(WeatherState s)
    {
        if(!double.IsFinite(s.UntilNext)||s.UntilNext<0||s.UntilNext>480||!double.IsFinite(s.Remaining)||s.Remaining<0||s.Remaining>240
            ||!float.IsFinite(s.X)||!float.IsFinite(s.Z)||!float.IsFinite(s.Radius)||!_world.IsInfinite&&(s.X<0||s.X>_world.Width||s.Z<0||s.Z>_world.Depth)||s.Radius<0||s.Radius>(_world.IsInfinite?512:_world.Width)||s.RandomState==0||!double.IsFinite(s.MotionSeconds)||s.MotionSeconds<0||s.MotionSeconds>1e12)throw new System.IO.InvalidDataException("Invalid weather state.");
        _next=s.UntilNext;_remaining=s.Remaining;_x=s.X;_z=s.Z;_radius=s.Radius;_random=s.RandomState;MotionSeconds=s.MotionSeconds;
    }
}
