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
        => BiomeRegistry.TryParse(token, out biome);
    public static string DisplayName(Biome biome)
        => BiomeRegistry.Get(biome).DisplayName;
    public static bool IsPermanentSnow(Biome biome)
        => BiomeRegistry.Get(biome).IsPermanentSnow;
    public static bool IsSnowyAt(Biome biome, int y, int snowline = AlpineSnowlineY) =>
        IsPermanentSnow(biome) || (biome == Biome.AlpineHighlands && y >= snowline);
    public static bool IsSnowWeatherBiome(Biome biome, int y, bool winterSeason) => biome switch
    {
        Biome.SnowyForest or Biome.IceFlats => true,
        Biome.AlpineHighlands => winterSeason || y >= AlpineSnowlineY - 6,
        Biome.Desert => false,
        _ => winterSeason
    };
    public static bool IsColdBreathBiome(Biome biome, int y) =>
        IsPermanentSnow(biome) || (biome == Biome.AlpineHighlands && y >= AlpineSnowlineY - 6);
    public static bool SupportsShoreCrops(Biome biome)
        => BiomeRegistry.Get(biome).SupportsShoreCrops;
    public static bool SupportsSpringCherry(Biome biome)
        => BiomeRegistry.Get(biome).SupportsSpringCherry;
    internal double SampleTemperature(long x,long z)
    {
        if (!VariedGeneration) return 0.0;
        if (NoiseBiomes) return Field(seed ^ 0x54454d50,x,z,NoiseTemperatureScale);
        return x>=int.MinValue && x<=int.MaxValue && z>=int.MinValue && z<=int.MaxValue?Temperature(seed,(int)x,(int)z):WideTemperature(seed,x,z);
    }
    internal double SampleMoisture(long x,long z)
        => VariedGeneration && NoiseBiomes ? Field(seed ^ 0x48554d49,x,z,NoiseHumidityScale) : 0.0;
    internal double SampleElevation(long x,long z)
        => VariedGeneration && NoiseBiomes ? NoiseMath.Noise(seed ^ 0x4d4f554e,x/480.0,0,z/480.0) : 0.0;
    internal int AlpineSnowline(long x,long z)
        => AlpineSnowlineY + (int)Math.Round(NoiseMath.Noise(seed ^ 0x534e4f57,x/28.0,0,z/28.0)*3.5);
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
        double sheet = NoiseMath.Noise(seed ^ 0x49434553, wx / 26.0, 0, wz / 26.0);
        double detail = NoiseMath.Noise(seed ^ 0x49434546, wx / 9.5, 0, wz / 9.5);
        double edge = NoiseMath.Noise(seed ^ 0x49434545, wx / 4.2, 0, wz / 4.2);
        double organic = sheet * 0.56 + detail * 0.32 + edge * 0.12;
        double score = coldFactor * 0.72 + shelfBonus * 0.42 + organic * 0.45;
        if (score >= 0.52) return true;
        if (coldFactor > 0.18 && shoreDistance >= 3.0f)
        {
            double floe = NoiseMath.Noise(seed ^ 0x464c4f45, wx / 7.5, 0, wz / 7.5) * 0.72 + edge * 0.28;
            double floeGate = NoiseMath.Noise(seed ^ 0x464c4f47, wx / 34.0, 0, wz / 34.0);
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
            return (NoiseMath.Hash(seed,ix+dx,0,iz+dz)&7) switch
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
