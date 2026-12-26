using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

// Renders the sky (sun/moon) and Minecraft Beta 1.7.3-style 3D volumetric ("fancy") clouds:
// 12x4x12 block cells at Y = 132 drifting westward (-X) at 0.6 blocks/s (0.03 blocks/tick),
// shaded with exact Beta 1.7.3 face multipliers (top 1.0, X 0.9, Z 0.8, bottom 0.7) at 0.8 alpha,
// rendered with Beta 1.7.3's two-pass depth-prepass + premultiplied alpha blend (matching BasicEffect's
// premultiplied fog output so distant clouds dissolve completely into sky fog before the far plane).
internal sealed class SkyRenderer : IDisposable
{
    private const int MaxCloudRadius = 24;
    private const float CloudAlpha = 0.8f;

    private readonly BlendState _depthOnlyBlend = new()
    {
        ColorWriteChannels = ColorWriteChannels.None
    };

    private readonly DepthStencilState _cloudColorDepth = new()
    {
        DepthBufferEnable = true,
        DepthBufferWriteEnable = false,
        DepthBufferFunction = CompareFunction.LessEqual
    };

    private readonly GraphicsDevice _device;
    private readonly BasicEffect _effect;
    private readonly Effect _skyEffect;
    private readonly EffectParameter _skyRotVpParam;
    private readonly EffectParameter _skyZenithParam;
    private readonly EffectParameter _skyHorizonParam;
    private readonly EffectParameter _skyGroundParam;
    private readonly EffectParameter _skySunDirParam;
    private readonly EffectParameter _skySunGlowParam;
    private readonly EffectParameter _skySunHorizonGlowParam;
    private readonly EffectParameter _skyStarVisParam;
    private readonly EffectParameter _skySnowCoverParam;
    private readonly EffectParameter _skyOvercastSunParam;
    private readonly VertexPosition[] _skyDomeVertices;
    private readonly VertexPositionColor[] _skyVertices = new VertexPositionColor[12];
    private bool[] _cloudMask = new bool[(MaxCloudRadius * 2 + 1) * (MaxCloudRadius * 2 + 1)];
    private VertexPositionColor[] _cloudVertices = new VertexPositionColor[8192];
    private DynamicVertexBuffer _cloudBuffer;
    private int _cloudVertexCount;
    private long _cloudX = long.MinValue, _cloudZ = long.MinValue;
    private int _cloudSeed;
    private int _cloudRadius;
    private bool _cloudFancy = true;

    internal int CloudVertexCount => _cloudVertexCount;

    public SkyRenderer(GraphicsDevice device, Texture2D atlas = null, Effect skyEffect = null)
    {
        _device = device;
        _effect = new BasicEffect(device) { World = Matrix.Identity, VertexColorEnabled = true };
        if (skyEffect != null)
        {
            _skyEffect = skyEffect.Clone();
            _skyRotVpParam = _skyEffect.Parameters["RotationViewProjection"];
            _skyZenithParam = _skyEffect.Parameters["ZenithColor"];
            _skyHorizonParam = _skyEffect.Parameters["HorizonColor"];
            _skyGroundParam = _skyEffect.Parameters["GroundColor"];
            _skySunDirParam = _skyEffect.Parameters["SunDirection"];
            _skySunGlowParam = _skyEffect.Parameters["SunGlowColor"];
            _skySunHorizonGlowParam = _skyEffect.Parameters["SunHorizonGlow"];
            _skyStarVisParam = _skyEffect.Parameters["StarVisibility"];
            _skySnowCoverParam = _skyEffect.Parameters["SnowCover"];
            _skyOvercastSunParam = _skyEffect.Parameters["OvercastSunColor"];
            _skyDomeVertices = CreateSkyCube();
        }
    }

    private static VertexPosition[] CreateSkyCube()
    {
        Vector3[] c =
        {
            new(-1, -1, -1), new( 1, -1, -1), new( 1,  1, -1), new(-1,  1, -1),
            new(-1, -1,  1), new( 1, -1,  1), new( 1,  1,  1), new(-1,  1,  1)
        };
        int[] idx =
        {
            0, 1, 2, 0, 2, 3, // -Z
            5, 4, 7, 5, 7, 6, // +Z
            4, 0, 3, 4, 3, 7, // -X
            1, 5, 6, 1, 6, 2, // +X
            3, 2, 6, 3, 6, 7, // +Y
            4, 5, 1, 4, 1, 0  // -Y
        };
        var verts = new VertexPosition[idx.Length];
        for (int i = 0; i < idx.Length; i++) verts[i] = new VertexPosition(c[idx[i]]);
        return verts;
    }

    // Convenience path for standalone tests that draw both sky and clouds together.
    public void Draw(Camera camera, WorldTime time, int seed = 0, double cloudTime = -1, long originX = 0, long originZ = 0, bool fancy = true)
    {
        DrawSky(camera, time);
        DrawClouds(camera, time, seed, cloudTime < 0 ? time.Seconds : cloudTime, originX, originZ, fancy);
    }

    public void DrawSky(Camera camera, WorldTime time)
    {
        var atmo = WorldAtmosphere.Evaluate(time);
        DrawSky(camera, time, in atmo);
    }

    public void DrawSky(Camera camera, WorldTime time, in WorldAtmosphere atmosphere, float emissiveBoost = 0f)
    {
        _device.DepthStencilState = DepthStencilState.None;
        _device.BlendState = BlendState.Opaque;
        _device.RasterizerState = RasterizerState.CullNone;

        if (_skyEffect != null && _skyDomeVertices != null)
        {
            Matrix rotView = camera.View;
            rotView.Translation = Vector3.Zero;
            Matrix rotVp = rotView * camera.Projection(_device.Viewport.AspectRatio);
            _skyRotVpParam.SetValue(rotVp);
            _skyZenithParam.SetValue(atmosphere.ZenithColor);
            _skyHorizonParam.SetValue(atmosphere.HorizonColor);
            _skyGroundParam.SetValue(atmosphere.GroundColor);
            _skySunDirParam.SetValue(atmosphere.SunDirection);
            _skySunGlowParam.SetValue(atmosphere.SunGlowColor);
            _skySunHorizonGlowParam.SetValue(atmosphere.SunHorizonGlow);
            _skyStarVisParam.SetValue(atmosphere.StarVisibility);
            _skySnowCoverParam?.SetValue(MathF.Max(atmosphere.SnowEffect, atmosphere.SkyOvercast));
            _skyOvercastSunParam?.SetValue(atmosphere.OvercastSunColor == default ? new Vector3(0.85f, 0.95f, 1.0f) : atmosphere.OvercastSunColor);
            foreach (var pass in _skyEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawUserPrimitives(PrimitiveType.TriangleList, _skyDomeVertices, 0, _skyDomeVertices.Length / 3);
            }
        }

        _effect.World = Matrix.Identity;
        _effect.View = camera.View;
        _effect.Projection = camera.Projection(_device.Viewport.AspectRatio);
        _effect.Alpha = 1f;
        _effect.FogEnabled = false;
        _effect.TextureEnabled = false;

        float cloudCover = atmosphere.RainCover;
        float sunObscure = Math.Clamp(MathF.Max(cloudCover, atmosphere.SunObscure), 0f, 1f);
        Color sky = atmosphere.FogColorByte;
        float skyDistance = MathF.Min(120f, camera.ViewFarPlane * 0.75f);
        float skyScale = skyDistance / 120f;
        Color sunDiscBase = atmosphere.Season switch
        {
            SeasonProfile.Autumn => new Color(255, 224, 134),
            SeasonProfile.Winter => new Color(238, 240, 232),
            SeasonProfile.NuclearWinter => new Color(172, 174, 166),
            _ => new Color(255, 238, 158)
        };
        Square(0, time.SunDirection, 7 * skyScale, Color.Lerp(sunDiscBase, sky, sunObscure));
        Square(6, time.MoonDirection, 5 * skyScale, Color.Lerp(new Color(203, 217, 235), sky, sunObscure));

        // Draw Sun with subtle HDR boost when bloom is active, then Moon without excessive glow.
        float sunBoost = emissiveBoost > 0.001f && sunObscure < 0.9f ? 1f + emissiveBoost * 1.15f * (1f - sunObscure) : 1f;
        _effect.DiffuseColor = new Vector3(sunBoost);
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserPrimitives(PrimitiveType.TriangleList, _skyVertices, 0, 2);
        }
        _effect.DiffuseColor = Vector3.One;
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserPrimitives(PrimitiveType.TriangleList, _skyVertices, 6, 2);
        }

        void Square(int offset, Vector3 direction, float radius, Color color)
        {
            direction.Normalize();
            Vector3 center = camera.ViewPosition + direction * skyDistance;
            Vector3 right = Vector3.Cross(direction, Vector3.Forward);
            if (right.LengthSquared() < .001f) right = Vector3.Right;
            right.Normalize();
            Vector3 up = Vector3.Normalize(Vector3.Cross(right, direction)) * radius;
            right *= radius;
            Vector3 a = center - right - up, b = center + right - up, c = center + right + up, d = center - right + up;
            _skyVertices[offset] = new(a, color); _skyVertices[offset + 1] = new(b, color); _skyVertices[offset + 2] = new(c, color);
            _skyVertices[offset + 3] = new(a, color); _skyVertices[offset + 4] = new(c, color); _skyVertices[offset + 5] = new(d, color);
        }
    }

    public void DrawClouds(Camera camera, WorldTime time, int seed = 0, double seconds = 0, long originX = 0, long originZ = 0, bool fancy = true, bool rainAtmosphere = true)
    {
        // Beta 1.7.3 clouds drift westward (-X) at 0.03 blocks/tick = 0.6 blocks/sec.
        double drift = -seconds * CloudPattern.DriftBlocksPerSecond;
        long cx = (long)Math.Floor((originX + (double)camera.ViewPosition.X - drift) / CloudPattern.CellSize);
        long cz = (long)Math.Floor((originZ + (double)camera.ViewPosition.Z) / CloudPattern.CellSize);
        int radius = Math.Clamp((int)MathF.Ceiling(camera.ViewFarPlane / CloudPattern.CellSize) + 2, 6, MaxCloudRadius);

        if (cx != _cloudX || cz != _cloudZ || seed != _cloudSeed || radius != _cloudRadius || fancy != _cloudFancy)
        {
            _cloudX = cx;
            _cloudZ = cz;
            _cloudSeed = seed;
            _cloudRadius = radius;
            _cloudFancy = fancy;
            RebuildCloudMesh(cx, cz, seed, radius, fancy);
        }

        if (_cloudVertexCount == 0 || _cloudBuffer == null) return;

        // Beta 1.7.3 World.getCloudColor(): pure white at noon, cool dark slate at night,
        // desaturated storm gray during rain.
        float day = Math.Clamp(time.Daylight / 14f, 0f, 1f);
        float r = day * 0.9f + 0.1f;
        float g = day * 0.9f + 0.1f;
        float b = day * 0.85f + 0.15f;
        var atmo = WorldAtmosphere.Evaluate(time, rainAtmosphere);
        Vector3 cloudTint = atmo.CloudTint == default ? Vector3.One : atmo.CloudTint;
        r *= cloudTint.X;
        g *= cloudTint.Y;
        b *= cloudTint.Z;
        float rain = Math.Clamp(atmo.RainCover, 0f, 1f);
        if (rain > 0f)
        {
            float gray = (r * 0.30f + g * 0.59f + b * 0.11f) * 0.6f;
            float snowTintR = 0.86f * (0.14f + 0.86f * day);
            float snowTintG = 0.90f * (0.14f + 0.86f * day);
            float snowTintB = 0.95f * (0.14f + 0.86f * day);
            float snowMix = rainAtmosphere ? atmo.SnowBiome : 0f;
            float targetR = MathHelper.Lerp(gray, snowTintR, snowMix);
            float targetG = MathHelper.Lerp(gray, snowTintG, snowMix);
            float targetB = MathHelper.Lerp(gray, snowTintB, snowMix);
            r += (targetR - r) * rain;
            g += (targetG - g) * rain;
            b += (targetB - b) * rain;
        }
        float fogEnd = MathF.Max(40f, atmo.FogEnd(camera) - 4f);
        float fogStart = MathF.Max(20f, fogEnd * (72f / 140f));

        BlendState prevBlend = _device.BlendState;
        DepthStencilState prevDepth = _device.DepthStencilState;
        RasterizerState prevRaster = _device.RasterizerState;
        try
        {
            _effect.View = camera.View;
            _effect.Projection = camera.Projection(_device.Viewport.AspectRatio);
            _effect.World = Matrix.CreateTranslation(
                (float)((cx - radius) * CloudPattern.CellSize - originX + drift),
                0f,
                (float)((cz - radius) * CloudPattern.CellSize - originZ));
            _effect.DiffuseColor = new Vector3(r, g, b);
            _effect.Alpha = CloudAlpha;
            _effect.TextureEnabled = false;
            _effect.FogEnabled = true;
            _effect.FogStart = fogStart;
            _effect.FogEnd = fogEnd;
            _effect.FogColor = atmo.HorizonColor;

            _device.RasterizerState = RasterizerState.CullNone;
            _device.SetVertexBuffer(_cloudBuffer);

            int primitiveCount = _cloudVertexCount / 3;

            if (fancy)
            {
                // Beta 1.7.3 renderCloudsFancy() two-pass translucent rendering:
                // Pass 0: depth-only prepass (glColorMask(false)) establishes the nearest cloud surface.
                _device.BlendState = _depthOnlyBlend;
                _device.DepthStencilState = DepthStencilState.Default;
                foreach (var pass in _effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    _device.DrawPrimitives(PrimitiveType.TriangleList, 0, primitiveCount);
                }

                // Pass 1: color pass at 0.8 alpha against LessEqual depth. MonoGame BasicEffect outputs
                // premultiplied RGB (including FogColor * Alpha), so BlendState.AlphaBlend blends
                // 100%-fogged clouds to exact 1.0 * Sky with zero hard cutoff at the far plane.
                _device.BlendState = BlendState.AlphaBlend;
                _device.DepthStencilState = _cloudColorDepth;
                foreach (var pass in _effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    _device.DrawPrimitives(PrimitiveType.TriangleList, 0, primitiveCount);
                }
            }
            else
            {
                // Beta 1.7.3 Fast flat 2D clouds: single pass, no side walls, no depth prepass.
                _device.BlendState = BlendState.AlphaBlend;
                _device.DepthStencilState = DepthStencilState.DepthRead;
                foreach (var pass in _effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    _device.DrawPrimitives(PrimitiveType.TriangleList, 0, primitiveCount);
                }
            }

            _device.SetVertexBuffer(null);
        }
        finally
        {
            _effect.FogEnabled = false;
            _effect.World = Matrix.Identity;
            _effect.DiffuseColor = Vector3.One;
            _effect.Alpha = 1f;
            _device.BlendState = prevBlend;
            _device.DepthStencilState = prevDepth;
            _device.RasterizerState = prevRaster;
        }
    }

    private void RebuildCloudMesh(long cx, long cz, int seed, int radius, bool fancy)
    {
        int width = radius * 2 + 1;
        if (_cloudMask.Length < width * width) _cloudMask = new bool[width * width];
        for (int z = 0; z < width; z++)
        for (int x = 0; x < width; x++)
            _cloudMask[z * width + x] = CloudPattern.Occupied(cx - radius + x, cz - radius + z, seed);

        _cloudVertexCount = 0;
        const float s = CloudPattern.CellSize;
        const float y0 = CloudPattern.Altitude;
        const float y1 = y0 + CloudPattern.Thickness;

        // Exact Minecraft Beta 1.7.3 face shading multipliers (RenderGlobal.renderCloudsFancy).
        Color topColor = new(1.0f, 1.0f, 1.0f);
        Color bottomColor = new(0.7f, 0.7f, 0.7f);
        Color sideXColor = new(0.9f, 0.9f, 0.9f);
        Color sideZColor = new(0.8f, 0.8f, 0.8f);

        // Uniform 12x12 horizontal quads prevent per-vertex fog striping across long merged strips,
        // and culling internal side faces removes seams inside connected cloud bodies.
        for (int z = 0; z < width; z++)
        for (int x = 0; x < width; x++)
        {
            if (!_cloudMask[z * width + x]) continue;

            float x0 = x * s, x1 = x0 + s;
            float z0 = z * s, z1 = z0 + s;

            if (!fancy)
            {
                // Flat single-plane Beta 1.7.3 Fast cloud quad.
                AddQuad(new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1), topColor);
                continue;
            }

            // Top (+Y) and Bottom (-Y)
            AddQuad(new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1), topColor);
            AddQuad(new(x0, y0, z1), new(x1, y0, z1), new(x1, y0, z0), new(x0, y0, z0), bottomColor);

            // Exposed vertical sides only (neighbor-culled)
            if (x == 0 || !_cloudMask[z * width + (x - 1)])
                AddQuad(new(x0, y0, z0), new(x0, y1, z0), new(x0, y1, z1), new(x0, y0, z1), sideXColor);
            if (x == width - 1 || !_cloudMask[z * width + (x + 1)])
                AddQuad(new(x1, y0, z1), new(x1, y1, z1), new(x1, y1, z0), new(x1, y0, z0), sideXColor);
            if (z == 0 || !_cloudMask[(z - 1) * width + x])
                AddQuad(new(x1, y0, z0), new(x1, y1, z0), new(x0, y1, z0), new(x0, y0, z0), sideZColor);
            if (z == width - 1 || !_cloudMask[(z + 1) * width + x])
                AddQuad(new(x0, y0, z1), new(x0, y1, z1), new(x1, y1, z1), new(x1, y0, z1), sideZColor);
        }

        if (_cloudVertexCount > 0)
        {
            if (_cloudBuffer == null || _cloudBuffer.VertexCount < _cloudVertexCount)
            {
                _cloudBuffer?.Dispose();
                int capacity = Math.Max(4096, _cloudVertexCount + 1024);
                _cloudBuffer = new DynamicVertexBuffer(_device, typeof(VertexPositionColor), capacity, BufferUsage.WriteOnly);
            }
            _cloudBuffer.SetData(_cloudVertices, 0, _cloudVertexCount, SetDataOptions.Discard);
        }
    }

    private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        if (_cloudVertexCount + 6 > _cloudVertices.Length)
            Array.Resize(ref _cloudVertices, _cloudVertices.Length * 2);
        _cloudVertices[_cloudVertexCount++] = new(a, color);
        _cloudVertices[_cloudVertexCount++] = new(b, color);
        _cloudVertices[_cloudVertexCount++] = new(c, color);
        _cloudVertices[_cloudVertexCount++] = new(a, color);
        _cloudVertices[_cloudVertexCount++] = new(c, color);
        _cloudVertices[_cloudVertexCount++] = new(d, color);
    }

    public void Dispose()
    {
        _cloudBuffer?.Dispose();
        _depthOnlyBlend.Dispose();
        _cloudColorDepth.Dispose();
        _skyEffect?.Dispose();
        _effect.Dispose();
    }
}
