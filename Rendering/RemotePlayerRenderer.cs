using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Gameplay;
using MDSM.Networking;
using MDSM.UI;
using MDSM.Worlds;

namespace MDSM.Rendering;

// Renders remote players as retro voxel humanoids (matching FirstPersonRenderer's arm palette)
// with camera-relative double-precision placement, world lighting, fog and floating nametags.
internal sealed class RemotePlayerRenderer : IDisposable
{
    private static readonly Color ShirtColor = new(55, 138, 153);
    private static readonly Color SkinColor = new(184, 139, 108);
    private static readonly Color PantsColor = new(52, 68, 118);
    private static readonly Color HairColor = new(74, 52, 38);
    private static readonly Color EyeColor = new(32, 36, 44);
    private static readonly Color ShoeColor = new(62, 54, 48);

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

    public void Draw(Camera camera, IReadOnlyList<RemotePlayerVisual> players, World world, float brightness, Viewport viewport, bool drawLabels = true)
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
            UnderwaterView.Fog(_effect, camera, world.Time.Sky);

            for (int i = 0; i < players.Count; i++)
            {
                RemotePlayerVisual remote = players[i];
                Vector3 local = world.LocalPosition(remote.Position);
                var bounds = new BoundingBox(local + new Vector3(-0.6f, 0, -0.6f), local + new Vector3(0.6f, 2.0f, 0.6f));
                if (!_frustum.Intersects(bounds)) continue;
                int start = _builder.Count;
                AppendAvatar(_builder, remote, local);
                float light = BlockLighting.Visibility(world.Lighting.ForRendering(local + Vector3.Up * 0.9f), brightness);
                if (light != 1f)
                    for (int v = start; v < _builder.Count; v++)
                        _builder.Vertices[v].Color = new Color(_builder.Vertices[v].Color.ToVector3() * light);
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

            if (drawLabels) DrawNameTags(players, world, camera, view, projection, viewport);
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
        bool walking = (remote.Flags & PlayerPoseFlags.Walking) != 0;
        bool swinging = (remote.Flags & PlayerPoseFlags.Swinging) != 0;
        float crouchDrop = crouching ? -0.16f : 0f;
        float swing = walking ? MathF.Sin(remote.WalkPhase) * 0.65f : 0f;
        Matrix root = Matrix.CreateRotationY(remote.Yaw) * Matrix.CreateTranslation(localPosition);

        // Legs (pants + shoes)
        for (int side = -1; side <= 1; side += 2)
        {
            Matrix leg = Matrix.CreateRotationX(swing * side) * Matrix.CreateTranslation(side * 0.12f, 0.70f, 0) * root;
            mesh.Cuboid(new(-0.115f, -0.56f, -0.115f), new(0.115f, 0f, 0.115f), leg, 0, PantsColor);
            mesh.Cuboid(new(-0.115f, -0.70f, -0.115f), new(0.115f, -0.56f, 0.115f), leg, 0, ShoeColor);
        }

        // Torso (tilted slightly forward while crouching)
        Matrix torso = (crouching ? Matrix.CreateRotationX(-0.22f) : Matrix.Identity)
            * Matrix.CreateTranslation(0, 0.70f + crouchDrop, 0) * root;
        mesh.Cuboid(new(-0.23f, 0f, -0.12f), new(0.23f, 0.64f, 0.12f), torso, 0, ShirtColor);

        // Arms (teal sleeve + warm skin hand)
        for (int side = -1; side <= 1; side += 2)
        {
            float armPitch = -swing * side;
            if (side == 1 && (swinging || remote.HeldItem != default))
                armPitch = swinging ? 0.95f : 0.35f - swing * 0.3f;
            Matrix arm = Matrix.CreateRotationX(armPitch) * Matrix.CreateTranslation(side * 0.34f, 0.60f, 0) * torso;
            mesh.Cuboid(new(-0.105f, -0.22f, -0.105f), new(0.105f, 0.04f, 0.105f), arm, 0, ShirtColor);
            mesh.Cuboid(new(-0.105f, -0.60f, -0.105f), new(0.105f, -0.22f, 0.105f), arm, 0, SkinColor);
        }

        // Head with pitch rotation, hair cap, and eyes on -Z front face
        float headPitch = Math.Clamp(remote.Pitch, -1.2f, 1.2f);
        Matrix head = Matrix.CreateRotationX(headPitch) * Matrix.CreateTranslation(0, 1.36f + crouchDrop, 0) * root;
        mesh.Cuboid(new(-0.23f, 0f, -0.23f), new(0.23f, 0.44f, 0.23f), head, 0, SkinColor);
        mesh.Cuboid(new(-0.24f, 0.34f, -0.24f), new(0.24f, 0.47f, 0.24f), head, 0, HairColor);
        mesh.Cuboid(new(-0.13f, 0.19f, -0.242f), new(-0.04f, 0.26f, -0.225f), head, 0, EyeColor);
        mesh.Cuboid(new(0.04f, 0.19f, -0.242f), new(0.13f, 0.26f, -0.225f), head, 0, EyeColor);
    }

    private void DrawNameTags(IReadOnlyList<RemotePlayerVisual> players, World world, Camera camera, Matrix view, Matrix projection, Viewport viewport)
    {
        int scale = Math.Max(1, Math.Min(2, ClassicHudLayout.Scale(viewport)));
        bool begun = false;
        for (int i = 0; i < players.Count; i++)
        {
            RemotePlayerVisual remote = players[i];
            if (string.IsNullOrEmpty(remote.Name)) continue;
            Vector3 local = world.LocalPosition(remote.Position);
            if (Vector3.DistanceSquared(local, camera.Position) > 64f * 64f) continue;
            Vector3 anchor = local + Vector3.Up * (((remote.Flags & PlayerPoseFlags.Crouching) != 0 ? 1.98f : 2.12f));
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
