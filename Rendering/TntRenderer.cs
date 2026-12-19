using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

// Renders live primed TNT entities as flashing, pre-detonation-swelling unit cubes.
internal sealed class TntRenderer : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly TextureAtlas _atlas;
    private readonly Texture2D _whitePixel;
    private readonly AlphaTestEffect _effect;
    private readonly VertexPositionColorTexture[] _cube;
    private readonly BoundingFrustum _frustum = new(Matrix.Identity);
    private VertexPositionColorTexture[] _textured = new VertexPositionColorTexture[256];
    private VertexPositionColorTexture[] _flashing = new VertexPositionColorTexture[256];
    private DynamicVertexBuffer _buffer;

    public TntRenderer(GraphicsDevice device, TextureAtlas atlas)
    {
        _device = device;
        _atlas = atlas;
        _whitePixel = new Texture2D(device, 1, 1);
        _whitePixel.SetData(new[] { Color.White });

        var builder = new ChunkMeshBuilder();
        builder.AppendCube(TntContent.Block, new Vector3(-0.5f, -0.5f, -0.5f));
        _cube = builder.Vertices.AsSpan(0, builder.VertexCount).ToArray();

        _effect = new AlphaTestEffect(device)
        {
            World = Matrix.Identity,
            Texture = atlas.Texture,
            VertexColorEnabled = true,
            AlphaFunction = CompareFunction.GreaterEqual,
            ReferenceAlpha = 128,
            FogEnabled = true,
            FogColor = WorldRenderer.SkyColor.ToVector3(),
            FogStart = WorldRenderer.FogStart,
            FogEnd = WorldRenderer.FogEnd
        };
    }

    public void Draw(Camera camera, TntCollection collection, World world, float brightness = 0.5f, bool rainAtmosphere = true)
    {
        if (collection == null || collection.Active.Count == 0) return;
        _effect.View = camera.View;
        _effect.Projection = camera.Projection(_device.Viewport.AspectRatio);
        var atmo = world != null ? WorldAtmosphere.Evaluate(world.Time, rainAtmosphere) : default;
        if (world != null) UnderwaterView.Fog(_effect, camera, in atmo);
        _frustum.Matrix = _effect.View * _effect.Projection;

        int texCount = 0, flashCount = 0;
        for (int i = 0; i < collection.Active.Count; i++)
        {
            PrimedTnt tnt = collection.Active[i];
            Vector3 center = tnt.Position;
            if (!_frustum.Intersects(new BoundingBox(center - Vector3.One, center + Vector3.One))) continue;

            // Classic Minecraft primed TNT: flashes white every 0.25s and swells in the final 0.25s.
            bool whiteFlash = ((int)(tnt.FuseSeconds * 4f) & 1) == 0;
            float swell = tnt.FuseSeconds < 0.25f ? 1f + (1f - tnt.FuseSeconds / 0.25f) * 0.28f : 1f;
            float scale = 0.98f * swell;
            float light = world == null ? 1f : BlockLighting.Visibility(world.Lighting.ForRendering(center), brightness);
            float rainMask = world == null ? 0f : atmo.OutdoorRainMask(world, center);

            if (whiteFlash)
            {
                if (flashCount + _cube.Length > _flashing.Length) Array.Resize(ref _flashing, _flashing.Length * 2);
                for (int v = 0; v < _cube.Length; v++)
                {
                    var src = _cube[v];
                    _flashing[flashCount++] = new VertexPositionColorTexture(
                        center + src.Position * scale,
                        Color.White,
                        Vector2.Zero);
                }
            }
            else
            {
                if (texCount + _cube.Length > _textured.Length) Array.Resize(ref _textured, _textured.Length * 2);
                for (int v = 0; v < _cube.Length; v++)
                {
                    var src = _cube[v];
                    _textured[texCount++] = new VertexPositionColorTexture(
                        center + src.Position * scale,
                        world == null ? new Color(src.Color.ToVector3() * light) : atmo.ApplyEntityLight(src.Color, light, rainMask),
                        src.TextureCoordinate);
                }
            }
        }

        int needed = Math.Max(texCount, flashCount);
        if (needed == 0) return;
        if (_buffer == null || _buffer.VertexCount < needed)
        {
            _buffer?.Dispose();
            _buffer = new DynamicVertexBuffer(_device, typeof(VertexPositionColorTexture), Math.Max(256, needed), BufferUsage.WriteOnly);
        }

        BlendState blend = _device.BlendState;
        DepthStencilState depth = _device.DepthStencilState;
        RasterizerState raster = _device.RasterizerState;
        SamplerState sampler = _device.SamplerStates[0];
        Texture texture = _device.Textures[0];
        try
        {
            _device.BlendState = BlendState.Opaque;
            _device.DepthStencilState = DepthStencilState.Default;
            _device.RasterizerState = RasterizerState.CullCounterClockwise;
            _device.SamplerStates[0] = SamplerState.PointClamp;

            if (texCount > 0)
            {
                _effect.Texture = _atlas.Texture;
                _buffer.SetData(_textured, 0, texCount, SetDataOptions.Discard);
                _device.SetVertexBuffer(_buffer);
                foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    _device.DrawPrimitives(PrimitiveType.TriangleList, 0, texCount / 3);
                }
            }
            if (flashCount > 0)
            {
                _effect.Texture = _whitePixel;
                _buffer.SetData(_flashing, 0, flashCount, SetDataOptions.Discard);
                _device.SetVertexBuffer(_buffer);
                foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    _device.DrawPrimitives(PrimitiveType.TriangleList, 0, flashCount / 3);
                }
            }
        }
        finally
        {
            _device.BlendState = blend;
            _device.DepthStencilState = depth;
            _device.RasterizerState = raster;
            _device.SamplerStates[0] = sampler;
            _device.Textures[0] = null;
            _device.Textures[0] = texture;
        }
    }

    public void Dispose()
    {
        _buffer?.Dispose();
        _effect.Dispose();
        _whitePixel.Dispose();
    }
}
