using System;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal static class FlatLighting
{
    private sealed class CachedParams
    {
        public readonly EffectParameter ViewProjection;
        public readonly EffectParameter Texture;
        public readonly EffectParameter Daylight;
        public readonly EffectParameter Brightness;
        public readonly EffectParameter FogColor;
        public readonly EffectParameter WaterFog;
        public readonly EffectParameter FogStart;
        public readonly EffectParameter FogEnd;
        public readonly EffectParameter AlphaCutoff;
        public readonly EffectParameter ChunkOffset;
        public readonly EffectParameter CameraPosition;
        public readonly EffectParameter ShadowStrength;
        public readonly EffectParameter AtmosphereFog;
        public readonly EffectParameter RainCover;
        public readonly EffectParameter SnowCover;
        public readonly EffectParameter OutdoorTintStrength;
        public readonly EffectParameter OutdoorDesat;
        public readonly EffectParameter OutdoorTint;
        public readonly EffectParameter OutdoorLift;
        public readonly EffectParameter ShadowTint;
        public readonly EffectParameter SnowSparkle;
        public readonly EffectParameter TimeSeconds;
        public readonly EffectParameter WorldOriginOffset;
        public readonly EffectParameter SunDirection;
        public readonly EffectParameter HorizonColor;
        public readonly EffectParameter ZenithColor;
        public readonly EffectParameter SunGlowColor;
        public readonly EffectParameter SunHorizonGlow;
        public readonly EffectParameter EmissiveBoost;
        public readonly EffectParameter PsxVertexSnap;
        public readonly EffectParameter AspectRatio;

        public CachedParams(Effect effect)
        {
            ViewProjection = effect.Parameters["ViewProjection"];
            Texture = effect.Parameters["Texture"];
            Daylight = effect.Parameters["Daylight"];
            Brightness = effect.Parameters["Brightness"];
            FogColor = effect.Parameters["FogColor"];
            WaterFog = effect.Parameters["WaterFog"];
            FogStart = effect.Parameters["FogStart"];
            FogEnd = effect.Parameters["FogEnd"];
            AlphaCutoff = effect.Parameters["AlphaCutoff"];
            ChunkOffset = effect.Parameters["ChunkOffset"];
            CameraPosition = effect.Parameters["CameraPosition"];
            ShadowStrength = effect.Parameters["ShadowStrength"];
            AtmosphereFog = effect.Parameters["AtmosphereFog"];
            RainCover = effect.Parameters["RainCover"];
            SnowCover = effect.Parameters["SnowCover"];
            OutdoorTintStrength = effect.Parameters["OutdoorTintStrength"];
            OutdoorDesat = effect.Parameters["OutdoorDesat"];
            OutdoorTint = effect.Parameters["OutdoorTint"];
            OutdoorLift = effect.Parameters["OutdoorLift"];
            ShadowTint = effect.Parameters["ShadowTint"];
            SnowSparkle = effect.Parameters["SnowSparkle"];
            TimeSeconds = effect.Parameters["TimeSeconds"];
            WorldOriginOffset = effect.Parameters["WorldOriginOffset"];
            SunDirection = effect.Parameters["SunDirection"];
            HorizonColor = effect.Parameters["HorizonColor"];
            ZenithColor = effect.Parameters["ZenithColor"];
            SunGlowColor = effect.Parameters["SunGlowColor"];
            SunHorizonGlow = effect.Parameters["SunHorizonGlow"];
            EmissiveBoost = effect.Parameters["EmissiveBoost"];
            PsxVertexSnap = effect.Parameters["PsxVertexSnap"];
            AspectRatio = effect.Parameters["AspectRatio"];
        }
    }

    private static readonly ConditionalWeakTable<Effect, CachedParams> Cache = new();

    public static void Apply(Effect effect, GraphicsDevice device, Texture2D texture, World world, Camera camera, float brightness, float alphaCutoff, bool atmosphere = false, bool rainAtmosphere = true)
    {
        CachedParams p = Cache.GetValue(effect, static e => new CachedParams(e));
        p.ViewProjection.SetValue(camera.View * camera.Projection(device.Viewport.AspectRatio));
        p.Texture.SetValue(texture);
        p.Daylight.SetValue(world.Time.Daylight);
        p.Brightness.SetValue(brightness);
        bool useAtmo = atmosphere && !camera.Underwater && !camera.InLava;
        var atmo = useAtmo ? WorldAtmosphere.Evaluate(world.Time, rainAtmosphere) : default;
        p.FogColor.SetValue((camera.InLava ? UnderwaterView.LavaFogColor : camera.Underwater ? UnderwaterView.FogColor : useAtmo ? atmo.FogColorByte : world.Time.Sky).ToVector3());
        p.WaterFog.SetValue(camera.Underwater && !camera.InLava ? 1f : 0f);
        p.FogStart.SetValue(camera.InLava ? 0f : useAtmo ? atmo.FogStart(camera) : camera.FogStart);
        p.FogEnd.SetValue(camera.InLava ? 2.5f : useAtmo ? atmo.FogEnd(camera) : camera.FogEnd);
        p.AlphaCutoff.SetValue(alphaCutoff);
        p.ChunkOffset?.SetValue(Vector3.Zero);
        p.CameraPosition?.SetValue(camera.ViewPosition);
        p.ShadowStrength?.SetValue(0f);
        p.AtmosphereFog?.SetValue(useAtmo ? 1f : 0f);
        p.RainCover?.SetValue(useAtmo ? atmo.RainEffect : 0f);
        p.SnowCover?.SetValue(useAtmo ? MathF.Max(atmo.SnowEffect, atmo.SkyOvercast) : 0f);
        p.OutdoorTintStrength?.SetValue(useAtmo ? atmo.OutdoorTintStrength : 0f);
        p.OutdoorDesat?.SetValue(useAtmo ? atmo.OutdoorDesat : 0f);
        p.OutdoorTint?.SetValue(useAtmo && atmo.OutdoorTint != default ? atmo.OutdoorTint : Vector3.One);
        p.OutdoorLift?.SetValue(useAtmo ? atmo.OutdoorLift : Vector3.Zero);
        p.ShadowTint?.SetValue(useAtmo && atmo.ShadowTint != default ? atmo.ShadowTint : new Vector3(0.64f, 0.70f, 0.80f));
        p.SnowSparkle?.SetValue(useAtmo ? atmo.SnowSparkle : 0f);
        p.TimeSeconds?.SetValue((float)(world.Weather.MotionSeconds % 10000.0));
        p.WorldOriginOffset?.SetValue(new Vector2(
            MDSM.Worlds.Streaming.Coordinates.Mod(world.OriginX, 64),
            MDSM.Worlds.Streaming.Coordinates.Mod(world.OriginZ, 64)));
        if (useAtmo)
        {
            p.SunDirection?.SetValue(atmo.SunDirection);
            p.HorizonColor?.SetValue(atmo.HorizonColor);
            p.ZenithColor?.SetValue(atmo.ZenithColor);
            p.SunGlowColor?.SetValue(atmo.SunGlowColor);
            p.SunHorizonGlow?.SetValue(atmo.SunHorizonGlow);
        }
        p.EmissiveBoost?.SetValue(0f);
        p.PsxVertexSnap?.SetValue(0f);
        p.AspectRatio?.SetValue(device.Viewport.AspectRatio);
        // Readbacks can disturb DesktopGL's native binding behind its cached state.
        device.Textures[0] = null;
        device.Textures[0] = texture;
    }

    public static Color Encode(Color shade, byte packed) => new(shade.R, (byte)(packed >> 4), (byte)(packed & 15), shade.A);
}
