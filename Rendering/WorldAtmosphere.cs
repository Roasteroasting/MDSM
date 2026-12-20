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
    bool RainAtmosphere = true,
    float SnowBiome = 0f,
    SeasonProfile Season = SeasonProfile.Summer,
    float FogStartScale = 1f,
    float FogEndScale = 1f,
    float OutdoorTintStrength = 0f,
    float OutdoorDesat = 0f,
    Vector3 OutdoorTint = default,
    Vector3 OutdoorLift = default,
    float SkyOvercast = 0f,
    Vector3 OvercastSunColor = default,
    float SunObscure = 0f,
    float SunShadowScale = 1f,
    Vector3 WaterShallowTint = default,
    Vector3 WaterDeepTint = default,
    float WaterBrightness = 1f,
    Vector3 CloudTint = default,
    Vector3 ShadowTint = default,
    float SnowSparkle = 0f)
{
    private static readonly Vector3 NightZenith = new Vector3(5f, 8f, 22f) / 255f;
    private static readonly Vector3 DayZenith = new Vector3(66f, 126f, 224f) / 255f;
    private static readonly Vector3 TwilightZenith = new Vector3(42f, 48f, 92f) / 255f;
    private static readonly Vector3 NightHorizon = new Vector3(16f, 22f, 42f) / 255f;
    private static readonly Vector3 DayHorizon = new Vector3(166f, 206f, 238f) / 255f;
    private static readonly Vector3 SunsetAmber = new Vector3(236f, 130f, 78f) / 255f;
    private static readonly Vector3 NoonSunGlow = new(1f, 0.92f, 0.72f);
    private static readonly Vector3 HorizonSunGlow = new(1f, 0.52f, 0.24f);
    private static readonly Vector3 DaySnowZenith = new(0.54f, 0.68f, 0.85f);
    private static readonly Vector3 NightSnowZenith = new(0.045f, 0.068f, 0.118f);
    private static readonly Vector3 DaySnowHorizon = new(0.71f, 0.83f, 0.94f);
    private static readonly Vector3 NightSnowHorizon = new(0.080f, 0.112f, 0.170f);
    private static readonly Vector3 SnowTwilight = new(0.38f, 0.44f, 0.58f);

    private static readonly Vector3 SpringDayZenith = new Vector3(74f, 142f, 236f) / 255f;
    private static readonly Vector3 SpringDayHorizon = new Vector3(182f, 218f, 246f) / 255f;
    private static readonly Vector3 SpringMistHorizon = new Vector3(206f, 224f, 236f) / 255f;

    private static readonly Vector3 AutumnDayZenith = new Vector3(58f, 108f, 194f) / 255f;
    private static readonly Vector3 AutumnDayHorizon = new Vector3(198f, 192f, 184f) / 255f;
    private static readonly Vector3 AutumnSunsetAmber = new Vector3(246f, 134f, 68f) / 255f;

    private static readonly Vector3 WinterDayZenith = new Vector3(104f, 136f, 174f) / 255f;
    private static readonly Vector3 WinterDayHorizon = new Vector3(176f, 196f, 218f) / 255f;
    private static readonly Vector3 WinterTwilight = new Vector3(156f, 136f, 146f) / 255f;

    private static readonly Vector3 NuclearDayZenith = new Vector3(68f, 72f, 74f) / 255f;
    private static readonly Vector3 NuclearDayHorizon = new Vector3(94f, 98f, 96f) / 255f;
    private static readonly Vector3 NuclearNightZenith = new Vector3(10f, 12f, 14f) / 255f;
    private static readonly Vector3 NuclearNightHorizon = new Vector3(24f, 27f, 28f) / 255f;
    private static readonly Vector3 NuclearTwilight = new Vector3(82f, 80f, 82f) / 255f;

    private static readonly Vector3 RainOutdoorTint = new(0.76f, 0.81f, 0.88f);
    private static readonly Vector3 SnowOutdoorTint = new(0.82f, 0.93f, 1.07f);
    private static readonly Vector3 SnowOutdoorLift = new(0.018f, 0.044f, 0.076f);

    public float PrecipEffect => RainAtmosphere ? RainCover : 0f;
    public float RainEffect => RainAtmosphere ? RainCover * (1f - SnowBiome) : 0f;
    public float SnowEffect => RainAtmosphere ? RainCover * SnowBiome : 0f;

    public static WorldAtmosphere Evaluate(WorldTime time, bool rainAtmosphere = true)
    {
        SeasonProfile season = time.ActiveSeason;
        float day = Math.Clamp(time.Daylight / 14f, 0f, 1f);
        float precip = Math.Clamp(time.RainCover, 0f, 1f);
        float snowBiome = Math.Clamp(time.SnowBiomeFactor, 0f, 1f);
        float skyPrecip = rainAtmosphere ? precip : precip * (1f - snowBiome);
        float snowSkyMix = rainAtmosphere ? snowBiome : 0f;
        float rainEffect = rainAtmosphere ? precip * (1f - snowBiome) : 0f;
        float snowEffect = rainAtmosphere ? precip * snowBiome : 0f;
        Vector3 sunDir = time.SunDirection;
        if (sunDir.LengthSquared() > 1e-8f) sunDir.Normalize();
        else sunDir = Vector3.Up;

        float rawHorizon = MathF.Max(0f, 1f - MathF.Abs(sunDir.Y) / 0.34f);

        Vector3 clearZenith;
        Vector3 clearHorizon;
        Vector3 noonGlow = NoonSunGlow;
        Vector3 horizonGlowCol = HorizonSunGlow;
        float horizonForGlow = rawHorizon;
        float fogStartScale = 1f;
        float fogEndScale = 1f;
        float skyOvercast = 0f;
        Vector3 overcastSunCol = new(0.85f, 0.95f, 1.0f);
        float sunObscure = 0f;
        float sunShadowScale = 1f;
        float sunHorizonScale = 1f;
        float starScale = 1f;
        float groundScale = 0.65f;

        float baseStrength = 0f;
        float baseDesat = 0f;
        Vector3 baseTint = Vector3.One;
        Vector3 baseLift = Vector3.Zero;

        Vector3 waterShallow = new(0.45f, 0.80f, 0.98f);
        Vector3 waterDeep = new(0.10f, 0.24f, 0.48f);
        float waterBright = 1f;
        Vector3 cloudTint = Vector3.One;
        Vector3 shadowTint = new(0.64f, 0.70f, 0.80f);
        float sunOut = Math.Clamp((sunDir.Y - 0.08f) / 0.25f, 0f, 1f);
        float clearSun = sunOut * (1f - skyPrecip) * day;
        float snowSparkle = 0f;

        switch (season)
        {
            case SeasonProfile.Spring:
            {
                double dp = time.Phase - 0.045;
                if (dp > 0.5) dp -= 1.0;
                else if (dp < -0.5) dp += 1.0;
                float springMist = SmoothStep(0f, 1f, 1f - (float)(Math.Abs(dp) / 0.10));

                clearZenith = Vector3.Lerp(NightZenith, SpringDayZenith, day);
                clearZenith = Vector3.Lerp(clearZenith, TwilightZenith, rawHorizon * 0.42f);
                clearHorizon = Vector3.Lerp(NightHorizon, SpringDayHorizon, day);
                clearHorizon = Vector3.Lerp(clearHorizon, SunsetAmber, rawHorizon * 0.66f);
                clearHorizon = Vector3.Lerp(clearHorizon, SpringMistHorizon, springMist * 0.45f * Math.Clamp(0.25f + day, 0f, 1f));
                fogStartScale = MathHelper.Lerp(1f, 0.56f, springMist);
                fogEndScale = MathHelper.Lerp(1f, 0.78f, springMist);
                skyOvercast = 0.18f * springMist;
                overcastSunCol = new(1.0f, 0.96f, 0.88f);
                baseStrength = 1f;
                baseDesat = 0f;
                baseTint = new(1.03f, 1.04f, 1.01f);
                baseLift = new(0.008f, 0.012f, 0.006f);
                waterShallow = new(0.44f, 0.82f, 0.98f);
                waterDeep = new(0.11f, 0.27f, 0.50f);
                waterBright = 1.02f;
                cloudTint = new(1.02f, 1.02f, 1.00f);
                snowSparkle = clearSun * snowBiome * 0.85f;
                break;
            }
            case SeasonProfile.Autumn:
            {
                float autumnHorizon = MathF.Max(rawHorizon, 0.22f * day);
                clearZenith = Vector3.Lerp(NightZenith, AutumnDayZenith, day);
                clearZenith = Vector3.Lerp(clearZenith, TwilightZenith, rawHorizon * 0.48f);
                clearHorizon = Vector3.Lerp(NightHorizon, AutumnDayHorizon, day);
                clearHorizon = Vector3.Lerp(clearHorizon, AutumnSunsetAmber, autumnHorizon * 0.68f);
                horizonGlowCol = new(1.0f, 0.56f, 0.22f);
                noonGlow = new(1.0f, 0.86f, 0.60f);
                horizonForGlow = autumnHorizon;
                fogStartScale = 0.88f;
                fogEndScale = 0.94f;
                sunShadowScale = 0.96f;
                baseStrength = 1f;
                baseDesat = 0.04f;
                baseTint = new(1.07f, 0.97f, 0.84f);
                baseLift = new(0.016f, 0.006f, 0.0f);
                waterShallow = new(0.35f, 0.64f, 0.80f);
                waterDeep = new(0.09f, 0.20f, 0.38f);
                waterBright = 0.93f;
                cloudTint = new(1.02f, 0.97f, 0.90f);
                snowSparkle = clearSun * snowBiome * 0.85f;
                break;
            }
            case SeasonProfile.Winter:
            {
                clearZenith = Vector3.Lerp(NightZenith, WinterDayZenith, day);
                clearZenith = Vector3.Lerp(clearZenith, WinterTwilight, rawHorizon * 0.32f);
                clearHorizon = Vector3.Lerp(NightHorizon, WinterDayHorizon, day);
                clearHorizon = Vector3.Lerp(clearHorizon, WinterTwilight, rawHorizon * 0.44f);
                noonGlow = new(0.96f, 0.94f, 0.86f);
                horizonGlowCol = new(0.92f, 0.80f, 0.78f);
                fogStartScale = 0.68f;
                fogEndScale = 0.84f;
                skyOvercast = 0.22f;
                overcastSunCol = new(0.86f, 0.94f, 1.0f);
                sunObscure = 0.12f;
                sunShadowScale = 0.80f;
                sunHorizonScale = 0.62f;
                groundScale = 0.76f;
                baseStrength = 1f;
                baseDesat = 0.12f;
                baseTint = new(0.84f, 0.93f, 1.08f);
                baseLift = new(0.012f, 0.028f, 0.052f);
                shadowTint = new(0.50f, 0.64f, 0.86f);
                snowSparkle = clearSun * 0.90f;
                waterShallow = new(0.42f, 0.60f, 0.74f);
                waterDeep = new(0.13f, 0.23f, 0.36f);
                waterBright = 0.92f;
                cloudTint = new(0.90f, 0.93f, 0.98f);
                break;
            }
            case SeasonProfile.NuclearWinter:
            {
                clearZenith = Vector3.Lerp(NuclearNightZenith, NuclearDayZenith, day);
                clearZenith = Vector3.Lerp(clearZenith, NuclearTwilight, rawHorizon * 0.20f);
                clearHorizon = Vector3.Lerp(NuclearNightHorizon, NuclearDayHorizon, day);
                clearHorizon = Vector3.Lerp(clearHorizon, NuclearTwilight, rawHorizon * 0.24f);
                noonGlow = new(0.70f, 0.70f, 0.66f);
                horizonGlowCol = new(0.62f, 0.56f, 0.52f);
                fogStartScale = 0.16f;
                fogEndScale = 0.40f;
                skyOvercast = 0.96f;
                overcastSunCol = new(0.64f, 0.65f, 0.62f);
                sunObscure = 0.94f;
                sunShadowScale = 0.10f;
                sunHorizonScale = 0.12f;
                starScale = 0.10f;
                groundScale = 0.78f;
                baseStrength = 1f;
                baseDesat = 0.80f;
                baseTint = new(0.46f, 0.49f, 0.50f);
                baseLift = Vector3.Zero;
                waterShallow = new(0.17f, 0.21f, 0.22f);
                waterDeep = new(0.05f, 0.07f, 0.08f);
                waterBright = 0.58f;
                cloudTint = new(0.42f, 0.44f, 0.43f);
                break;
            }
            default:
            {
                clearZenith = Vector3.Lerp(NightZenith, DayZenith, day);
                clearZenith = Vector3.Lerp(clearZenith, TwilightZenith, rawHorizon * 0.45f);
                clearHorizon = Vector3.Lerp(NightHorizon, DayHorizon, day);
                clearHorizon = Vector3.Lerp(clearHorizon, SunsetAmber, rawHorizon * 0.72f);
                snowSparkle = clearSun * snowBiome * 0.85f;
                break;
            }
        }

        Vector3 rainZenith = ApplyOvercast(clearZenith, 1f);
        Vector3 snowZenith = Vector3.Lerp(NightSnowZenith, DaySnowZenith, day);
        snowZenith = Vector3.Lerp(snowZenith, SnowTwilight, rawHorizon * 0.18f);
        Vector3 rainHorizon = ApplyOvercast(clearHorizon, 1f);
        Vector3 snowHorizon = Vector3.Lerp(NightSnowHorizon, DaySnowHorizon, day);
        snowHorizon = Vector3.Lerp(snowHorizon, SnowTwilight, rawHorizon * 0.14f);
        if (season == SeasonProfile.NuclearWinter)
        {
            snowZenith = Vector3.Lerp(clearZenith, snowZenith, 0.20f) * 0.86f;
            snowHorizon = Vector3.Lerp(clearHorizon, snowHorizon, 0.20f) * 0.88f;
        }
        Vector3 zenith = Vector3.Lerp(clearZenith, Vector3.Lerp(rainZenith, snowZenith, snowSkyMix), skyPrecip);
        Vector3 horizonColor = Vector3.Lerp(clearHorizon, Vector3.Lerp(rainHorizon, snowHorizon, snowSkyMix), skyPrecip);

        Vector3 ground = horizonColor * MathHelper.Lerp(groundScale, 0.88f, skyPrecip * snowSkyMix);
        Vector3 sunGlowColor = Vector3.Lerp(noonGlow, horizonGlowCol, horizonForGlow) * (1f - skyPrecip * 0.9f);
        float sunHorizonGlow = Math.Clamp((0.25f + horizonForGlow * 0.75f) * (1f - skyPrecip * 0.9f) * sunHorizonScale * Math.Clamp((sunDir.Y + 0.12f) / 0.25f, 0f, 1f), 0f, 1f);
        float starVisibility = Math.Clamp((1f - day) * (1f - skyPrecip * 0.95f) * starScale * Math.Clamp((-sunDir.Y - 0.05f) / 0.25f, 0f, 1f), 0f, 1f);

        float outdoorStrength;
        float outdoorDesat;
        Vector3 outdoorTint;
        Vector3 outdoorLift;
        float totalPrecip = rainEffect + snowEffect;
        if (season == SeasonProfile.Summer)
        {
            if (totalPrecip <= 0.001f)
            {
                outdoorStrength = 0f;
                outdoorDesat = 0f;
                outdoorTint = Vector3.One;
                outdoorLift = Vector3.Zero;
            }
            else
            {
                float inv = 1f / totalPrecip;
                outdoorStrength = MathF.Min(1f, totalPrecip);
                outdoorDesat = (0.30f * rainEffect + 0.14f * snowEffect) * inv;
                outdoorTint = (RainOutdoorTint * rainEffect + SnowOutdoorTint * snowEffect) * inv;
                outdoorLift = SnowOutdoorLift * (snowEffect * inv);
            }
        }
        else
        {
            outdoorStrength = baseStrength;
            outdoorDesat = MathHelper.Lerp(baseDesat, 0.30f, rainEffect);
            outdoorDesat = MathHelper.Lerp(outdoorDesat, 0.14f, snowEffect);
            outdoorTint = Vector3.Lerp(baseTint, RainOutdoorTint, rainEffect);
            outdoorTint = Vector3.Lerp(outdoorTint, SnowOutdoorTint, snowEffect);
            outdoorLift = Vector3.Lerp(baseLift, Vector3.Zero, rainEffect);
            outdoorLift = Vector3.Lerp(outdoorLift, SnowOutdoorLift, snowEffect);
            if (season == SeasonProfile.NuclearWinter)
            {
                outdoorDesat = MathF.Max(outdoorDesat, 0.80f);
                outdoorTint = Vector3.Min(outdoorTint, new Vector3(0.50f, 0.52f, 0.53f));
                outdoorLift = Vector3.Zero;
            }
        }

        waterShallow = Vector3.Lerp(waterShallow, new Vector3(0.34f, 0.44f, 0.52f), rainEffect);
        waterShallow = Vector3.Lerp(waterShallow, new Vector3(0.46f, 0.62f, 0.74f), snowEffect);
        waterDeep = Vector3.Lerp(waterDeep, new Vector3(0.14f, 0.20f, 0.27f), rainEffect);
        waterDeep = Vector3.Lerp(waterDeep, new Vector3(0.16f, 0.27f, 0.38f), snowEffect);
        waterBright *= MathHelper.Lerp(1f, 0.88f, rainEffect) * MathHelper.Lerp(1f, 0.96f, snowEffect);
        if (season == SeasonProfile.NuclearWinter)
        {
            waterShallow = Vector3.Min(waterShallow, new Vector3(0.17f, 0.21f, 0.22f));
            waterDeep = Vector3.Min(waterDeep, new Vector3(0.05f, 0.07f, 0.08f));
            waterBright = MathF.Min(waterBright, 0.58f);
        }

        return new WorldAtmosphere(
            zenith, horizonColor, ground, sunDir, sunGlowColor, horizonColor,
            day, skyPrecip, sunHorizonGlow, starVisibility, rainAtmosphere, snowBiome,
            season, fogStartScale, fogEndScale,
            outdoorStrength, outdoorDesat, outdoorTint, outdoorLift,
            skyOvercast, overcastSunCol, sunObscure, sunShadowScale,
            waterShallow, waterDeep, waterBright, cloudTint, shadowTint, snowSparkle);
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
        float baseStart = FogStartScale >= 0.999f ? camera.FogStart : MathF.Max(8f, camera.FogStart * FogStartScale);
        float rain = RainEffect, snow = SnowEffect;
        float total = rain + snow;
        if (total <= 0f) return baseStart;
        float rainStart = MathF.Max(12f, camera.FogStart * 0.28f);
        float snowStart = MathF.Max(8f, camera.FogStart * 0.18f);
        float target = MathF.Min(baseStart, (rainStart * rain + snowStart * snow) / total);
        return MathHelper.Lerp(baseStart, target, MathF.Min(1f, total));
    }

    public float FogEnd(Gameplay.Camera camera)
    {
        float baseEnd = FogEndScale >= 0.999f ? camera.FogEnd : MathF.Max(28f, camera.FogEnd * FogEndScale);
        float rain = RainEffect, snow = SnowEffect;
        float total = rain + snow;
        if (total <= 0f) return baseEnd;
        float rainEnd = MathF.Max(36f, camera.FogEnd * 0.58f);
        float snowEnd = MathF.Max(28f, camera.FogEnd * 0.46f);
        float target = MathF.Min(baseEnd, (rainEnd * rain + snowEnd * snow) / total);
        return MathHelper.Lerp(baseEnd, target, MathF.Min(1f, total));
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    public float OutdoorRainMask(World world, Vector3 position)
    {
        if (OutdoorTintStrength <= 0.001f || world == null) return 0f;
        byte packed = world.Lighting.PackedForRendering(position);
        int skyLevel = (packed >> 4) & 15;
        int blockLevel = packed & 15;
        float skyLit = MathF.Max(0f, skyLevel - (BlockLighting.Maximum - MathF.Floor(world.Time.Daylight + 0.00001f)));
        float blockProtect = 1f - SmoothStep(4f, 12f, blockLevel);
        return SmoothStep(2f, 13.5f, skyLit) * blockProtect * OutdoorTintStrength;
    }

    public Color ApplyEntityLight(Color vertexColor, float light, float rainMask)
    {
        Vector3 rgb = vertexColor.ToVector3() * light;
        if (rainMask > 0.001f)
        {
            float luma = rgb.X * 0.299f + rgb.Y * 0.587f + rgb.Z * 0.114f;
            Vector3 tint = OutdoorTint == default ? Vector3.One : OutdoorTint;
            rgb = Vector3.Lerp(rgb, new Vector3(luma), rainMask * OutdoorDesat);
            rgb *= Vector3.Lerp(Vector3.One, tint, rainMask);
            rgb += OutdoorLift * (rainMask * 0.65f);
            rgb = Vector3.Clamp(rgb, Vector3.Zero, Vector3.One);
        }
        return new Color(rgb.X, rgb.Y, rgb.Z, vertexColor.A / 255f);
    }
}
