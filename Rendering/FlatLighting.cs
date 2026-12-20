using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal static class FlatLighting
{
    public static void Apply(Effect effect,GraphicsDevice device,Texture2D texture,World world,Camera camera,float brightness,float alphaCutoff,bool atmosphere=false,bool rainAtmosphere=true)
    {
        effect.Parameters["ViewProjection"].SetValue(camera.View*camera.Projection(device.Viewport.AspectRatio));
        effect.Parameters["Texture"].SetValue(texture);
        effect.Parameters["Daylight"].SetValue(world.Time.Daylight);
        effect.Parameters["Brightness"].SetValue(brightness);
        bool useAtmo=atmosphere && !camera.Underwater && !camera.InLava;
        var atmo=useAtmo?WorldAtmosphere.Evaluate(world.Time,rainAtmosphere):default;
        effect.Parameters["FogColor"].SetValue((camera.InLava?UnderwaterView.LavaFogColor:camera.Underwater?UnderwaterView.FogColor:useAtmo?atmo.FogColorByte:world.Time.Sky).ToVector3());
        effect.Parameters["WaterFog"].SetValue(camera.Underwater && !camera.InLava?1f:0f);
        effect.Parameters["FogStart"].SetValue(camera.InLava?0f:useAtmo?atmo.FogStart(camera):camera.FogStart);
        effect.Parameters["FogEnd"].SetValue(camera.InLava?2.5f:useAtmo?atmo.FogEnd(camera):camera.FogEnd);
        effect.Parameters["AlphaCutoff"].SetValue(alphaCutoff);
        effect.Parameters["ChunkOffset"]?.SetValue(Vector3.Zero);
        effect.Parameters["CameraPosition"]?.SetValue(camera.ViewPosition);
        effect.Parameters["ShadowStrength"]?.SetValue(0f);
        effect.Parameters["AtmosphereFog"]?.SetValue(useAtmo?1f:0f);
        effect.Parameters["RainCover"]?.SetValue(useAtmo?atmo.RainEffect:0f);
        effect.Parameters["SnowCover"]?.SetValue(useAtmo?System.MathF.Max(atmo.SnowEffect,atmo.SkyOvercast):0f);
        effect.Parameters["OutdoorTintStrength"]?.SetValue(useAtmo?atmo.OutdoorTintStrength:0f);
        effect.Parameters["OutdoorDesat"]?.SetValue(useAtmo?atmo.OutdoorDesat:0f);
        effect.Parameters["OutdoorTint"]?.SetValue(useAtmo && atmo.OutdoorTint!=default?atmo.OutdoorTint:Vector3.One);
        effect.Parameters["OutdoorLift"]?.SetValue(useAtmo?atmo.OutdoorLift:Vector3.Zero);
        effect.Parameters["ShadowTint"]?.SetValue(useAtmo && atmo.ShadowTint!=default?atmo.ShadowTint:new Vector3(0.64f,0.70f,0.80f));
        effect.Parameters["SnowSparkle"]?.SetValue(useAtmo?atmo.SnowSparkle:0f);
        effect.Parameters["TimeSeconds"]?.SetValue((float)(world.Weather.MotionSeconds % 10000.0));
        effect.Parameters["WorldOriginOffset"]?.SetValue(new Vector2(
            MDSM.Worlds.Streaming.Coordinates.Mod(world.OriginX, 64),
            MDSM.Worlds.Streaming.Coordinates.Mod(world.OriginZ, 64)));
        if(useAtmo)
        {
            effect.Parameters["SunDirection"]?.SetValue(atmo.SunDirection);
            effect.Parameters["HorizonColor"]?.SetValue(atmo.HorizonColor);
            effect.Parameters["ZenithColor"]?.SetValue(atmo.ZenithColor);
            effect.Parameters["SunGlowColor"]?.SetValue(atmo.SunGlowColor);
            effect.Parameters["SunHorizonGlow"]?.SetValue(atmo.SunHorizonGlow);
        }
        effect.Parameters["EmissiveBoost"]?.SetValue(0f);
        effect.Parameters["PsxVertexSnap"]?.SetValue(0f);
        effect.Parameters["AspectRatio"]?.SetValue(device.Viewport.AspectRatio);
        // Readbacks can disturb DesktopGL's native binding behind its cached state.
        device.Textures[0]=null;device.Textures[0]=texture;
    }
    public static Color Encode(Color shade,byte packed)=>new(shade.R,(byte)(packed>>4),(byte)(packed&15),shade.A);
}
