using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Core;
using MDSM.Gameplay;
using MDSM.Networking;
using MDSM.UI;
using MDSM.Worlds;

namespace MDSM.Rendering;

// Renders remote players as a 2-block-tall colored rectangular prism with two black sphere eyes
// on the front face, camera-relative double-precision placement, world lighting, fog and nametags.
internal sealed class RemotePlayerRenderer : IDisposable
{
    private static readonly Color EyeColor = new(16, 16, 20);
    private static readonly Color HurtTint = new(240, 55, 55);

    private readonly GraphicsDevice _device;
    private readonly Texture2D _pixel;
    private readonly AlphaTestEffect _effect;
    private readonly SpriteBatch _sprites;
    private readonly CuboidModelBuilder _builder = new(1, 1);
    private readonly BoundingFrustum _frustum = new(Matrix.Identity);
    private DynamicVertexBuffer _buffer;

    public RemotePlayerRenderer(GraphicsDevice device)
    {
        _device = device;
        _pixel = new Texture2D(device, 1, 1);
        _pixel.SetData(new[] { Color.White });
        _sprites = new SpriteBatch(device);
        _effect = new AlphaTestEffect(device)
        {
            World = Matrix.Identity,
            VertexColorEnabled = true,
            AlphaFunction = CompareFunction.GreaterEqual,
            ReferenceAlpha = 128,
            FogEnabled = true,
            FogColor = WorldRenderer.SkyColor.ToVector3(),
            FogStart = WorldRenderer.FogStart,
            FogEnd = WorldRenderer.FogEnd
        };
    }

    public void Draw(Camera camera, IReadOnlyList<RemotePlayerVisual> players, World world, float brightness, Viewport viewport, bool drawLabels = true, bool rainAtmosphere = true)
    {
        if (players == null || players.Count == 0 || world == null) return;
        Matrix view = camera.View;
        Matrix projection = camera.Projection(viewport.AspectRatio);
        _frustum.Matrix = view * projection;

        BlendState blend = _device.BlendState;
        DepthStencilState depth = _device.DepthStencilState;
        RasterizerState raster = _device.RasterizerState;
        SamplerState sampler = _device.SamplerStates[0];
        Texture texture = _device.Textures[0];

        try
        {
            _builder.Clear();
            _device.BlendState = BlendState.Opaque;
            _device.DepthStencilState = DepthStencilState.Default;
            _device.RasterizerState = RasterizerState.CullCounterClockwise;
            _device.SamplerStates[0] = SamplerState.PointClamp;
            _effect.View = view;
            _effect.Projection = projection;
            var atmo = WorldAtmosphere.Evaluate(world.Time, rainAtmosphere);
            UnderwaterView.Fog(_effect, camera, in atmo);

            for (int i = 0; i < players.Count; i++)
            {
                RemotePlayerVisual remote = players[i];
                if ((remote.Flags & PlayerPoseFlags.Dead) != 0) continue;
                Vector3 local = world.LocalPosition(remote.Position);
                var bounds = new BoundingBox(local + new Vector3(-0.6f, 0, -0.6f), local + new Vector3(0.6f, 2.0f, 0.6f));
                if (!_frustum.Intersects(bounds)) continue;
                int start = _builder.Count;
                AppendAvatar(_builder, remote, local);
                Vector3 samplePos = local + Vector3.Up * 0.9f;
                float light = BlockLighting.Visibility(world.Lighting.ForRendering(samplePos), brightness);
                float rainMask = atmo.OutdoorRainMask(world, samplePos);
                if (light != 1f || rainMask > 0.001f)
                    for (int v = start; v < _builder.Count; v++)
                        _builder.Vertices[v].Color = atmo.ApplyEntityLight(_builder.Vertices[v].Color, light, rainMask);
            }

            if (_builder.Count > 0)
            {
                if (_buffer == null || _buffer.VertexCount < _builder.Count)
                {
                    int capacity = 2048;
                    while (capacity < _builder.Count) capacity *= 2;
                    _buffer?.Dispose();
                    _buffer = new DynamicVertexBuffer(_device, typeof(VertexPositionColorTexture), capacity, BufferUsage.WriteOnly);
                }
                _buffer.SetData(_builder.Vertices, 0, _builder.Count, SetDataOptions.Discard);
                _device.SetVertexBuffer(_buffer);
                _effect.Texture = _pixel;
                foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    _device.DrawPrimitives(PrimitiveType.TriangleList, 0, _builder.Count / 3);
                }
            }

            if (drawLabels) DrawNameTags(players, world, camera, view, projection, viewport, in atmo);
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

    internal static void AppendAvatar(CuboidModelBuilder mesh, RemotePlayerVisual remote, Vector3 localPosition)
    {
        bool crouching = (remote.Flags & PlayerPoseFlags.Crouching) != 0;
        bool hurt = (remote.Flags & PlayerPoseFlags.Hurt) != 0;
        float height = crouching ? 1.82f : 2.0f;
        float eyeY = crouching ? 1.46f : 1.62f;
        // Camera.HorizontalForward is (+sin(yaw), 0, -cos(yaw)); rotating local -Z by -Yaw matches it 1:1.
        Matrix root = Matrix.CreateRotationY(-remote.Yaw) * Matrix.CreateTranslation(localPosition);

        Color bodyColor = PlayerColors.Get(remote.ColorIndex);
        if (hurt) bodyColor = Color.Lerp(bodyColor, HurtTint, 0.65f);

        // Literal 2-block-tall colored rectangular prism.
        mesh.Cuboid(new(-0.31f, 0f, -0.31f), new(0.31f, height, 0.31f), root, 0, bodyColor);

        // Two small black spheres for eyes on the front (-Z) face.
        mesh.Sphere(new(-0.14f, eyeY, -0.32f), 0.068f, root, EyeColor, stacks: 6, slices: 10);
        mesh.Sphere(new(0.14f, eyeY, -0.32f), 0.068f, root, EyeColor, stacks: 6, slices: 10);
    }

    private void DrawNameTags(IReadOnlyList<RemotePlayerVisual> players, World world, Camera camera, Matrix view, Matrix projection, Viewport viewport, in WorldAtmosphere atmo)
    {
        int scale = Math.Max(1, Math.Min(2, ClassicHudLayout.Scale(viewport)));
        bool begun = false;
        for (int i = 0; i < players.Count; i++)
        {
            RemotePlayerVisual remote = players[i];
            if ((remote.Flags & PlayerPoseFlags.Dead) != 0 || string.IsNullOrEmpty(remote.Name)) continue;
            Vector3 local = world.LocalPosition(remote.Position);
            float maxDistance = MathF.Min(64f, camera.InLava ? 2.5f : camera.Underwater ? 24f : atmo.FogEnd(camera));
            if (Vector3.DistanceSquared(local, camera.Position) > maxDistance * maxDistance) continue;
            Vector3 anchor = local + Vector3.Up * (((remote.Flags & PlayerPoseFlags.Crouching) != 0 ? 2.08f : 2.26f));
            Vector3 projected = viewport.Project(anchor, projection, view, Matrix.Identity);
            if (projected.Z <= 0f || projected.Z >= 1f) continue;

            if (!begun)
            {
                _sprites.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
                begun = true;
            }
            int textW = Math.Max(0, remote.Name.Length * 6 - 1) * scale;
            int textH = 7 * scale;
            int padX = 3 * scale, padY = 2 * scale;
            int x = (int)MathF.Round(projected.X) - textW / 2;
            int y = (int)MathF.Round(projected.Y) - textH - padY;
            _sprites.Draw(_pixel, new Rectangle(x - padX, y - padY, textW + padX * 2, textH + padY * 2), Color.Black * 0.65f);
            PixelFont.Draw(_sprites, _pixel, remote.Name, x, y, scale, Color.White);
        }
        if (begun) _sprites.End();
    }

    public void Dispose()
    {
        _buffer?.Dispose();
        _effect.Dispose();
        _sprites.Dispose();
        _pixel.Dispose();
    }
}
