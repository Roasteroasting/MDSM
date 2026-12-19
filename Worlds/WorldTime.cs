using System;
using Microsoft.Xna.Framework;

namespace MDSM.Worlds;

// Time is gameplay seconds since sunrise, wrapped to one twenty-minute day.
public sealed class WorldTime
{
    public const double DaySeconds = 1200, Morning = 60;
    public double Seconds { get; private set; } = Morning;
    private float _rainTransition;
    private float _snowTransition;
    internal float RainCover => MathHelper.SmoothStep(0,1,_rainTransition);
    internal float SnowBiomeFactor => MathHelper.SmoothStep(0,1,_snowTransition);
    internal void InitializeSnowBiome(bool snowy) => _snowTransition = snowy ? 1f : 0f;
    internal void UpdateRainVisual(bool raining,double elapsed)
    {
        if(!double.IsFinite(elapsed)||elapsed<=0)return;
        float step=(float)(elapsed/5);
        _rainTransition=Math.Clamp(_rainTransition+(raining?step:-step),0,1);
    }
    internal void UpdateWeatherVisual(bool precipitating,bool snowyBiome,double elapsed)
    {
        UpdateRainVisual(precipitating,elapsed);
        if(!double.IsFinite(elapsed)||elapsed<=0)return;
        float snowStep=(float)(elapsed/3.5);
        _snowTransition=Math.Clamp(_snowTransition+(snowyBiome?snowStep:-snowStep),0,1);
    }
    public double Phase => Seconds / DaySeconds;
    public bool IsNight => Phase >= .55 && Phase < .95;
    public int SunlightLevel=>Math.Clamp((int)MathF.Floor(Daylight+.00001f),0,BlockLighting.Maximum);
    public bool CanSleep=>SunlightLevel<=BlockLighting.Maximum-3;
    public float Daylight
    {
        get
        {
            double p = Phase;
            return (float)(p < .45 ? 14 : p < .55 ? 14 * (.55-p)/.1 : p < .95 ? 0 : 14*(p-.95)/.05);
        }
    }
    public void Advance(double elapsed)
    { if (double.IsFinite(elapsed) && elapsed > 0) Seconds = (Seconds + elapsed % DaySeconds) % DaySeconds; }
    public void Restore(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0 || seconds >= DaySeconds) throw new ArgumentOutOfRangeException(nameof(seconds));
        Seconds = seconds;
    }
    public bool Sleep() { if (!CanSleep) return false; Seconds = Morning; return true; }
    public Vector3 SunDirection => Direction(Phase);
    public Vector3 MoonDirection => -SunDirection;
    private static Vector3 Direction(double phase)
    { float angle = (float)(phase * MathHelper.TwoPi); return new(MathF.Cos(angle), MathF.Sin(angle), .12f*MathF.Cos(angle)); }
    public Color Sky
    {
        get
        {
            float day=Daylight/14;
            Color sky=Color.Lerp(new Color(8,12,29),new Color(143,190,232),day);
            float horizon=MathF.Max(0,1-MathF.Abs(SunDirection.Y)/.32f);
            Color clear=Color.Lerp(sky,new Color(199,106,76),horizon*.65f);
            if(_rainTransition==0)return clear;
            float luminance=clear.R*.2126f+clear.G*.7152f+clear.B*.0722f;
            var overcast=new Color((int)(luminance*.55f),(int)(luminance*.59f),(int)(luminance*.65f));
            return Color.Lerp(clear,overcast,RainCover);
        }
    }
}
