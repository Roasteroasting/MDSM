using System;
using Microsoft.Xna.Framework;

namespace MDSM.Worlds;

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
        if(_world.IsRemote)return;
        _snowTick+=dt;if(_snowTick<1||!Active)return;_snowTick%=1;
        for(int i=0;i<8;i++)
        {
            int x=(int)player.X+(int)(Next()*65)-32,z=(int)player.Z+(int)(Next()*65)-32;
            if(!_world.Contains(x,0,z)||!Precipitation(x,z)||!IsSnowClimate(x,z))continue;
            int y=_world.SurfaceY(x,z);
            if(y<0 || y+1>=_world.MaxY || _world.GetBlock(x,y+1,z)!=BlockType.Air)continue;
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
            int yMin=Math.Max(0,cy-4),yMax=Math.Min(_world.MaxY-1,cy+4);
            for(int i=0;i<25;i++)
            {
                int idx=_meltCursor++;
                if(_meltCursor>=625)_meltCursor=0;
                int x=cx+(idx%25)-12,z=cz+(idx/25)-12;
                if(!_world.Contains(x,0,z)||!_world.TryGetChunkAt(_world.OriginX+x,_world.OriginZ+z,out var chunk))continue;
                int lx=Streaming.Coordinates.Mod16(_world.OriginX+x);
                int lz=Streaming.Coordinates.Mod16(_world.OriginZ+z);
                int solidY=_world.SurfaceY(x,z);
                if(solidY>=0)
                {
                    TryMeltCell(chunk,lx,solidY,lz,x,z);
                    if(solidY+1<_world.MaxY)TryMeltCell(chunk,lx,solidY+1,lz,x,z);
                }
                if(yMin<=yMax)
                {
                    for(int y=yMin;y<=yMax;y++)
                    {
                        if(y==solidY || y==solidY+1)continue;
                        TryMeltCell(chunk,lx,y,lz,x,z);
                    }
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
        if((uint)y>=World.Height)return;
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
        int lx=Streaming.Coordinates.Mod16(_world.OriginX+x);
        int lz=Streaming.Coordinates.Mod16(_world.OriginZ+z);
        int solidY=chunk.SurfaceY(lx,lz);
        for(int y=Math.Min(World.Height,_world.MaxY)-2;y>solidY && y>=1;y--)
        {
            BlockType b=chunk.GetBlock(lx,y,lz);
            if(b==BlockType.Air)continue;
            if(b!=BlockType.WaterSource || chunk.GetBlock(lx,y+1,lz)!=BlockType.Air)return false;
            if(!_world.Lighting.TryCachedPacked(new Point3(_world.OriginX+x,y,_world.OriginZ+z),out byte freezePacked) || (freezePacked&15)>=HeatMeltLightThreshold)return false;
            float shoreDist=Climate.EstimateShoreDistance((px,py,pz)=>_world.GetBlock(px,py,pz),_world.OriginX+x,y,_world.OriginZ+z);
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
        int lx=Streaming.Coordinates.Mod16(_world.OriginX+x);
        int lz=Streaming.Coordinates.Mod16(_world.OriginZ+z);
        int y=chunk.SurfaceY(lx,lz);
        if(y<1 || y+1>=_world.MaxY)return false;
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
