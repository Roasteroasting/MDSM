using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal readonly record struct WorldAtmosphere(
    Vector3 ZenithColor,
    Vector3 HorizonColor,
    Vector3 GroundColor,
    Vector3 SunDirection,
    Vector3 SunGlowColor,
    Vector3 FogColor,
    float DaylightRatio,
    float RainCover,
    float SunHorizonGlow,
    float StarVisibility,
    bool RainAtmosphere = true)
{
    private static readonly Vector3 NightZenith = new Vector3(5f, 8f, 22f) / 255f;
    private static readonly Vector3 DayZenith = new Vector3(66f, 126f, 224f) / 255f;
    private static readonly Vector3 TwilightZenith = new Vector3(42f, 48f, 92f) / 255f;
    private static readonly Vector3 NightHorizon = new Vector3(16f, 22f, 42f) / 255f;
    private static readonly Vector3 DayHorizon = new Vector3(166f, 206f, 238f) / 255f;
    private static readonly Vector3 SunsetAmber = new Vector3(236f, 130f, 78f) / 255f;
    private static readonly Vector3 NoonSunGlow = new(1f, 0.92f, 0.72f);
    private static readonly Vector3 HorizonSunGlow = new(1f, 0.52f, 0.24f);

    public float RainEffect => RainAtmosphere ? RainCover : 0f;

    public static WorldAtmosphere Evaluate(WorldTime time, bool rainAtmosphere = true)
    {
        float day = Math.Clamp(time.Daylight / 14f, 0f, 1f);
        float rain = Math.Clamp(time.RainCover, 0f, 1f);
        Vector3 sunDir = time.SunDirection;
        if (sunDir.LengthSquared() > 1e-8f) sunDir.Normalize();
        else sunDir = Vector3.Up;

        float horizon = MathF.Max(0f, 1f - MathF.Abs(sunDir.Y) / 0.34f);

        Vector3 zenith = Vector3.Lerp(NightZenith, DayZenith, day);
        zenith = Vector3.Lerp(zenith, TwilightZenith, horizon * 0.45f);
        zenith = ApplyOvercast(zenith, rain);

        Vector3 horizonColor = Vector3.Lerp(NightHorizon, DayHorizon, day);
        horizonColor = Vector3.Lerp(horizonColor, SunsetAmber, horizon * 0.72f);
        horizonColor = ApplyOvercast(horizonColor, rain);

        Vector3 ground = horizonColor * 0.65f;
        Vector3 sunGlowColor = Vector3.Lerp(NoonSunGlow, HorizonSunGlow, horizon) * (1f - rain * 0.9f);
        float sunHorizonGlow = Math.Clamp((0.25f + horizon * 0.75f) * (1f - rain * 0.9f) * Math.Clamp((sunDir.Y + 0.12f) / 0.25f, 0f, 1f), 0f, 1f);
        float starVisibility = Math.Clamp((1f - day) * (1f - rain * 0.95f) * Math.Clamp((-sunDir.Y - 0.05f) / 0.25f, 0f, 1f), 0f, 1f);

        return new WorldAtmosphere(zenith, horizonColor, ground, sunDir, sunGlowColor, horizonColor, day, rain, sunHorizonGlow, starVisibility, rainAtmosphere);
    }

    private static Vector3 ApplyOvercast(Vector3 color, float rain)
    {
        if (rain <= 0f) return color;
        float luminance = color.X * 0.2126f + color.Y * 0.7152f + color.Z * 0.0722f;
        var overcast = new Vector3(luminance * 0.55f, luminance * 0.59f, luminance * 0.65f);
        return Vector3.Lerp(color, overcast, rain);
    }

    public Color FogColorByte => new(FogColor);

    public float FogStart(Gameplay.Camera camera)
    {
        float rain = RainEffect;
        if (rain <= 0f) return camera.FogStart;
        float rainStart = MathF.Max(12f, camera.FogStart * 0.28f);
        return MathHelper.Lerp(camera.FogStart, rainStart, rain);
    }

    public float FogEnd(Gameplay.Camera camera)
    {
        float rain = RainEffect;
        if (rain <= 0f) return camera.FogEnd;
        float rainEnd = MathF.Max(36f, camera.FogEnd * 0.58f);
        return MathHelper.Lerp(camera.FogEnd, rainEnd, rain);
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    public float OutdoorRainMask(World world, Vector3 position)
    {
        float rain = RainEffect;
        if (rain <= 0.001f || world == null) return 0f;
        byte packed = world.Lighting.PackedForRendering(position);
        int skyLevel = (packed >> 4) & 15;
        int blockLevel = packed & 15;
        float skyLit = MathF.Max(0f, skyLevel - (BlockLighting.Maximum - MathF.Floor(world.Time.Daylight + 0.00001f)));
        float blockProtect = 1f - SmoothStep(4f, 12f, blockLevel);
        return SmoothStep(2f, 13.5f, skyLit) * blockProtect * rain;
    }

    public Color ApplyEntityLight(Color vertexColor, float light, float rainMask)
    {
        Vector3 rgb = vertexColor.ToVector3() * light;
        if (rainMask > 0.001f)
        {
            float luma = rgb.X * 0.299f + rgb.Y * 0.587f + rgb.Z * 0.114f;
            rgb = Vector3.Lerp(rgb, new Vector3(luma), rainMask * 0.30f);
            rgb *= Vector3.Lerp(Vector3.One, new Vector3(0.76f, 0.81f, 0.88f), rainMask);
        }
        return new Color(rgb.X, rgb.Y, rgb.Z, vertexColor.A / 255f);
    }
}
