using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

// Renders Wooden Boats using the existing WoodenPlanks tile (tile 7 in terrain.png),
// mapped proportionally at 16 texels per world block (cropped for narrow faces and
// subdivided/repeated for faces longer than one block so textures never stretch).
internal sealed class BoatRenderer : IDisposable
{
    private const int PlanksTile = 7;
    private readonly GraphicsDevice _device;
    private readonly BasicEffect _effect;
    private readonly TextureAtlas _atlas;
    private VertexPositionColorTexture[] _vertices = new VertexPositionColorTexture[4096];
    private int _count;

    public BoatRenderer(GraphicsDevice device, TextureAtlas atlas)
    {
        _device = device;
        _atlas = atlas;
        _effect = new BasicEffect(device)
        {
            VertexColorEnabled = true,
            TextureEnabled = true,
            World = Matrix.Identity,
            FogEnabled = true,
            FogColor = WorldRenderer.SkyColor.ToVector3(),
            FogStart = WorldRenderer.FogStart,
            FogEnd = WorldRenderer.FogEnd
        };
    }

    public void Draw(Camera camera, BoatCollection boats, World world = null, float brightness = 0.5f, bool rainAtmosphere = true)
    {
        if (boats == null || boats.Entities.Count == 0) return;
        _count = 0;
        var atmo = world != null ? WorldAtmosphere.Evaluate(world.Time, rainAtmosphere) : default;
        if (world != null) UnderwaterView.Fog(_effect, camera, in atmo);

        float fogEnd = world != null ? atmo.FogEnd(camera) : camera.FogEnd;
        float maxDistSq = fogEnd * fogEnd;
        for (int i = 0; i < boats.Entities.Count; i++)
        {
            Boat boat = boats.Entities[i];
            if (boat.Broken) continue;
            if (Vector3.DistanceSquared(camera.Position, boat.Position) > maxDistSq) continue;

            Vector3 samplePos = boat.Position + new Vector3(0, 0.35f, 0);
            float light = world == null ? 1f : BlockLighting.Visibility(world.Lighting.ForRendering(samplePos), brightness);
            Color tint = world == null ? new Color(new Vector3(light)) : atmo.ApplyEntityLight(Color.White, light, atmo.OutdoorRainMask(world, samplePos));
            Matrix transform = Matrix.CreateRotationZ(boat.RockAngle) * Matrix.CreateRotationY(boat.Yaw) * Matrix.CreateTranslation(boat.Position);
            AppendBoatHull(transform, tint);
        }
        if (_count == 0) return;

        BlendState blend = _device.BlendState;
        DepthStencilState depth = _device.DepthStencilState;
        RasterizerState raster = _device.RasterizerState;
        SamplerState sampler = _device.SamplerStates[0];
        Texture prevTex = _device.Textures[0];
        try
        {
            _device.BlendState = BlendState.Opaque;
            _device.DepthStencilState = DepthStencilState.Default;
            _device.RasterizerState = RasterizerState.CullCounterClockwise;
            _device.SamplerStates[0] = SamplerState.PointClamp;
            _effect.Texture = _atlas.Texture;
            _effect.View = camera.View;
            _effect.Projection = camera.Projection(_device.Viewport.AspectRatio);
            foreach (var pass in _effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.Textures[0] = null;
                _device.Textures[0] = _atlas.Texture;
                _device.DrawUserPrimitives(PrimitiveType.TriangleList, _vertices, 0, _count / 3);
            }
        }
        finally
        {
            _device.BlendState = blend;
            _device.DepthStencilState = depth;
            _device.RasterizerState = raster;
            _device.SamplerStates[0] = sampler;
            _device.Textures[0] = null;
            _device.Textures[0] = prevTex;
        }
    }

    // Classic Beta 1.7.3 open-topped 5-panel wooden boat hull (20x8x24 px = 1.25x0.50x1.50 blocks):
    // - Bottom keel/floor: [-0.625..+0.625] X, [0..0.125] Y, [-0.75..+0.75] Z
    // - Left/right gunwale walls: 0.125 thick, 0.375 tall (Y 0.125..0.50), full 1.50 length
    // - Bow/stern end walls: 0.125 thick, 0.375 tall (Y 0.125..0.50), 1.00 inner span
    internal void AppendBoatHull(Matrix transform, Color tint)
    {
        // Floor plank deck (1.25 x 0.125 x 1.50)
        AppendBox(new(-0.625f, 0f, -0.75f), new(0.625f, 0.125f, 0.75f), transform, tint);
        // Left side wall (0.125 x 0.375 x 1.50)
        AppendBox(new(-0.625f, 0.125f, -0.75f), new(-0.50f, 0.50f, 0.75f), transform, tint);
        // Right side wall (0.125 x 0.375 x 1.50)
        AppendBox(new(0.50f, 0.125f, -0.75f), new(0.625f, 0.50f, 0.75f), transform, tint);
        // Bow wall (-Z front, 1.00 x 0.375 x 0.125)
        AppendBox(new(-0.50f, 0.125f, -0.75f), new(0.50f, 0.50f, -0.625f), transform, tint);
        // Stern wall (+Z back, 1.00 x 0.375 x 0.125)
        AppendBox(new(-0.50f, 0.125f, 0.625f), new(0.50f, 0.50f, 0.75f), transform, tint);
    }

    internal int VertexCount => _count;
    internal ReadOnlySpan<VertexPositionColorTexture> Vertices => _vertices.AsSpan(0, _count);

    private void AppendBox(Vector3 min, Vector3 max, Matrix transform, Color tint)
    {
        float sx = max.X - min.X, sy = max.Y - min.Y, sz = max.Z - min.Z;
        // +X face (u along -Z, v along +Y)
        AppendTiledFace(new(max.X, min.Y, max.Z), new(0, 0, -1), new(0, 1, 0), sz, sy, transform, tint, 0.78f);
        // -X face (u along +Z, v along +Y)
        AppendTiledFace(new(min.X, min.Y, min.Z), new(0, 0, 1), new(0, 1, 0), sz, sy, transform, tint, 0.78f);
        // +Y face (u along +X, v along -Z)
        AppendTiledFace(new(min.X, max.Y, max.Z), new(1, 0, 0), new(0, 0, -1), sx, sz, transform, tint, 1.0f);
        // -Y face (u along +X, v along +Z)
        AppendTiledFace(new(min.X, min.Y, min.Z), new(1, 0, 0), new(0, 0, 1), sx, sz, transform, tint, 0.50f);
        // +Z face (u along +X, v along +Y)
        AppendTiledFace(new(min.X, min.Y, max.Z), new(1, 0, 0), new(0, 1, 0), sx, sy, transform, tint, 0.86f);
        // -Z face (u along -X, v along +Y)
        AppendTiledFace(new(max.X, min.Y, min.Z), new(-1, 0, 0), new(0, 1, 0), sx, sy, transform, tint, 0.86f);
    }

    // Subdivide any span > 1.0 block into <= 1.0-block tiles so the 16x16 wooden plank tile
    // repeats cleanly at exact 16 texels per block and crops proportionally for narrower strips.
    private void AppendTiledFace(Vector3 origin, Vector3 uDir, Vector3 vDir, float uSpan, float vSpan, Matrix transform, Color tint, float shade)
    {
        int atlasW = Math.Max(16, _atlas?.Texture?.Width ?? 256);
        int atlasH = Math.Max(16, _atlas?.Texture?.Height ?? 256);
        int cols = Math.Max(1, atlasW / 16);
        int tileX = (PlanksTile % cols) * 16;
        int tileY = (PlanksTile / cols) * 16;
        Color color = new(tint.ToVector3() * shade);

        for (float u0 = 0; u0 < uSpan - 0.0001f;)
        {
            float du = MathF.Min(1f, uSpan - u0);
            for (float v0 = 0; v0 < vSpan - 0.0001f;)
            {
                float dv = MathF.Min(1f, vSpan - v0);
                if (_count + 6 > _vertices.Length) Array.Resize(ref _vertices, _vertices.Length * 2);

                Vector3 a = Vector3.Transform(origin + uDir * u0 + vDir * v0, transform);
                Vector3 b = Vector3.Transform(origin + uDir * (u0 + du) + vDir * v0, transform);
                Vector3 c = Vector3.Transform(origin + uDir * (u0 + du) + vDir * (v0 + dv), transform);
                Vector3 d = Vector3.Transform(origin + uDir * u0 + vDir * (v0 + dv), transform);

                float uPx0 = tileX + 0.5f;
                float uPx1 = tileX + MathF.Max(0.5f, du * 16f - 0.5f);
                float vPxTop = tileY + 0.5f;
                float vPxBot = tileY + MathF.Max(0.5f, dv * 16f - 0.5f);

                Vector2 uvA = new(uPx0 / atlasW, vPxBot / atlasH);
                Vector2 uvB = new(uPx1 / atlasW, vPxBot / atlasH);
                Vector2 uvC = new(uPx1 / atlasW, vPxTop / atlasH);
                Vector2 uvD = new(uPx0 / atlasW, vPxTop / atlasH);

                _vertices[_count++] = new(a, color, uvA);
                _vertices[_count++] = new(c, color, uvC);
                _vertices[_count++] = new(b, color, uvB);
                _vertices[_count++] = new(a, color, uvA);
                _vertices[_count++] = new(d, color, uvD);
                _vertices[_count++] = new(c, color, uvC);

                v0 += dv;
            }
            u0 += du;
        }
    }

    public void Dispose() => _effect.Dispose();
}
