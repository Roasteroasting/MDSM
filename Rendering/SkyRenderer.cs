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
    private const int CloudRadius = 16;
    private const int CloudWidth = CloudRadius * 2 + 1;
    private const float CloudAlpha = 0.8f;

    private static readonly BlendState DepthOnlyBlend = new()
    {
        ColorWriteChannels = ColorWriteChannels.None
    };

    private static readonly DepthStencilState CloudColorDepth = new()
    {
        DepthBufferEnable = true,
        DepthBufferWriteEnable = false,
        DepthBufferFunction = CompareFunction.LessEqual
    };

    private readonly GraphicsDevice _device;
    private readonly BasicEffect _effect;
    private readonly VertexPositionColor[] _skyVertices = new VertexPositionColor[12];
    private readonly bool[] _cloudMask = new bool[CloudWidth * CloudWidth];
    private VertexPositionColor[] _cloudVertices = new VertexPositionColor[8192];
    private DynamicVertexBuffer _cloudBuffer;
    private int _cloudVertexCount;
    private long _cloudX = long.MinValue, _cloudZ = long.MinValue;
    private int _cloudSeed;

    internal int CloudVertexCount => _cloudVertexCount;

    public SkyRenderer(GraphicsDevice device, Texture2D atlas = null)
    {
        _device = device;
        _effect = new BasicEffect(device) { World = Matrix.Identity, VertexColorEnabled = true };
    }

    // Convenience path for standalone tests that draw both sky and clouds together.
    public void Draw(Camera camera, WorldTime time, int seed = 0, double cloudTime = -1, long originX = 0, long originZ = 0)
    {
        DrawSky(camera, time);
        DrawClouds(camera, time, seed, cloudTime < 0 ? time.Seconds : cloudTime, originX, originZ);
    }

    public void DrawSky(Camera camera, WorldTime time)
    {
        _device.DepthStencilState = DepthStencilState.None;
        _device.BlendState = BlendState.Opaque;
        _device.RasterizerState = RasterizerState.CullNone;
        _effect.World = Matrix.Identity;
        _effect.View = camera.View;
        _effect.Projection = camera.Projection(_device.Viewport.AspectRatio);
        _effect.DiffuseColor = Vector3.One;
        _effect.Alpha = 1f;
        _effect.FogEnabled = false;
        _effect.TextureEnabled = false;

        float cloudCover = time.RainCover;
        Color sky = time.Sky;
        Square(0, time.SunDirection, 7, Color.Lerp(new Color(255, 238, 158), sky, cloudCover));
        Square(6, time.MoonDirection, 5, Color.Lerp(new Color(203, 217, 235), sky, cloudCover));
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserPrimitives(PrimitiveType.TriangleList, _skyVertices, 0, 4);
        }

        void Square(int offset, Vector3 direction, float radius, Color color)
        {
            direction.Normalize();
            Vector3 center = camera.Position + direction * 120;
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

    public void DrawClouds(Camera camera, WorldTime time, int seed = 0, double seconds = 0, long originX = 0, long originZ = 0)
    {
        // Beta 1.7.3 clouds drift westward (-X) at 0.03 blocks/tick = 0.6 blocks/sec.
        double drift = -seconds * CloudPattern.DriftBlocksPerSecond;
        long cx = (long)Math.Floor((originX + (double)camera.Position.X - drift) / CloudPattern.CellSize);
        long cz = (long)Math.Floor((originZ + (double)camera.Position.Z) / CloudPattern.CellSize);

        if (cx != _cloudX || cz != _cloudZ || seed != _cloudSeed)
        {
            _cloudX = cx;
            _cloudZ = cz;
            _cloudSeed = seed;
            RebuildCloudMesh(cx, cz, seed);
        }

        if (_cloudVertexCount == 0 || _cloudBuffer == null) return;

        // Beta 1.7.3 World.getCloudColor(): pure white at noon, cool dark slate at night,
        // desaturated storm gray during rain.
        float day = Math.Clamp(time.Daylight / 14f, 0f, 1f);
        float r = day * 0.9f + 0.1f;
        float g = day * 0.9f + 0.1f;
        float b = day * 0.85f + 0.15f;
        float rain = Math.Clamp(time.RainCover, 0f, 1f);
        if (rain > 0f)
        {
            float gray = (r * 0.30f + g * 0.59f + b * 0.11f) * 0.6f;
            r += (gray - r) * rain;
            g += (gray - g) * rain;
            b += (gray - b) * rain;
        }

        BlendState prevBlend = _device.BlendState;
        DepthStencilState prevDepth = _device.DepthStencilState;
        RasterizerState prevRaster = _device.RasterizerState;
        try
        {
            _effect.View = camera.View;
            _effect.Projection = camera.Projection(_device.Viewport.AspectRatio);
            _effect.World = Matrix.CreateTranslation(
                (float)((cx - CloudRadius) * CloudPattern.CellSize - originX + drift),
                0f,
                (float)((cz - CloudRadius) * CloudPattern.CellSize - originZ));
            _effect.DiffuseColor = new Vector3(r, g, b);
            _effect.Alpha = CloudAlpha;
            _effect.TextureEnabled = false;
            _effect.FogEnabled = true;
            _effect.FogStart = 72f;
            _effect.FogEnd = 140f;
            _effect.FogColor = time.Sky.ToVector3();

            _device.RasterizerState = RasterizerState.CullNone;
            _device.SetVertexBuffer(_cloudBuffer);

            int primitiveCount = _cloudVertexCount / 3;

            // Beta 1.7.3 renderCloudsFancy() two-pass translucent rendering:
            // Pass 0: depth-only prepass (glColorMask(false)) establishes the nearest cloud surface.
            _device.BlendState = DepthOnlyBlend;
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
            _device.DepthStencilState = CloudColorDepth;
            foreach (var pass in _effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawPrimitives(PrimitiveType.TriangleList, 0, primitiveCount);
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

    private void RebuildCloudMesh(long cx, long cz, int seed)
    {
        for (int z = 0; z < CloudWidth; z++)
        for (int x = 0; x < CloudWidth; x++)
            _cloudMask[z * CloudWidth + x] = CloudPattern.Occupied(cx - CloudRadius + x, cz - CloudRadius + z, seed);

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
        for (int z = 0; z < CloudWidth; z++)
        for (int x = 0; x < CloudWidth; x++)
        {
            if (!_cloudMask[z * CloudWidth + x]) continue;

            float x0 = x * s, x1 = x0 + s;
            float z0 = z * s, z1 = z0 + s;

            // Top (+Y) and Bottom (-Y)
            AddQuad(new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1), topColor);
            AddQuad(new(x0, y0, z1), new(x1, y0, z1), new(x1, y0, z0), new(x0, y0, z0), bottomColor);

            // Exposed vertical sides only (neighbor-culled)
            if (x == 0 || !_cloudMask[z * CloudWidth + (x - 1)])
                AddQuad(new(x0, y0, z0), new(x0, y1, z0), new(x0, y1, z1), new(x0, y0, z1), sideXColor);
            if (x == CloudWidth - 1 || !_cloudMask[z * CloudWidth + (x + 1)])
                AddQuad(new(x1, y0, z1), new(x1, y1, z1), new(x1, y1, z0), new(x1, y0, z0), sideXColor);
            if (z == 0 || !_cloudMask[(z - 1) * CloudWidth + x])
                AddQuad(new(x1, y0, z0), new(x1, y1, z0), new(x0, y1, z0), new(x0, y0, z0), sideZColor);
            if (z == CloudWidth - 1 || !_cloudMask[(z + 1) * CloudWidth + x])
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
        _effect.Dispose();
    }
}
