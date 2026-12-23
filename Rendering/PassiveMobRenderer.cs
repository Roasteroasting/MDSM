using System;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal sealed class PassiveMobRenderer : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly Texture2D[] _textures = new Texture2D[MobDefinitions.TotalSpeciesCount];
    private readonly Texture2D[] _rabbitVariants = new Texture2D[3];
    private readonly Texture2D[] _owlVariants = new Texture2D[2];
    private readonly Texture2D _bowAtlas;
    private readonly LeashRenderer _leashes;
    private readonly MobBreathParticles _breath;
    private readonly AlphaTestEffect _effect;
    private readonly BasicEffect _slimeEffect;
    private readonly SpriteBatch _sprites;
    private readonly Texture2D _pixel;
    private readonly CuboidModelBuilder _builder = new(64, 64);
    private readonly CuboidModelBuilder _slimeBuilder = new(64, 64);
    private readonly CuboidModelBuilder _shadowBuilder = new(64, 64);
    private readonly CuboidModelBuilder _bows = new(TextureAtlas.AtlasSize, TextureAtlas.AtlasSize);
    private readonly BoundingFrustum _frustum = new(Matrix.Identity);
    private readonly System.Collections.Generic.Dictionary<string, Matrix> _boneScratch = new(24, StringComparer.Ordinal);
    private DynamicVertexBuffer _buffer;
    private DynamicVertexBuffer _shadowBuffer;
    private long _lastBreathTicks;
    private bool _manualBreathTicked;
    private Color _currentSlimeTint = Color.White;
    private Func<string, Color> _slimeCubeTint;
    private readonly System.Collections.Generic.List<PassiveMob> _slimesToDraw = new(16);
    private Color ResolveSlimeCubeTint(string cubeName) => cubeName is "face_awake_c" or "face_sleepy_c" ? Color.White : _currentSlimeTint;

    internal long BufferBytes =>
        ((long)(_buffer?.VertexCount ?? 0) + (long)(_shadowBuffer?.VertexCount ?? 0))
        * VertexPositionColorTexture.VertexDeclaration.VertexStride;
    internal int LastBreathParticleCount => _breath.ActiveCount;

    public PassiveMobRenderer(GraphicsDevice device, ContentManager content)
    {
        _device = device;
        _leashes = new(device);
        _breath = new(device);
        for (int i = 0; i < _textures.Length; i++)
        {
            var species = (MobSpecies)i;
            BlockbenchModel model = PassiveMobModels.GetModel(species);
            string name = MobDefinitions.Get(species).Texture;
            Texture2D source = content.Load<Texture2D>(name);
            if (source.Width != model.TextureWidth || source.Height != model.TextureHeight)
                throw new ContentLoadException($"{name}.png must be {model.TextureWidth}x{model.TextureHeight} to match its .bbmodel resolution.");
            _textures[i] = source;
        }
        _rabbitVariants[0] = _textures[(int)MobSpecies.Rabbit];
        _rabbitVariants[1] = content.Load<Texture2D>("Mobs/rabbit_snow");
        _rabbitVariants[2] = content.Load<Texture2D>("Mobs/rabbit_sand");
        _owlVariants[0] = _textures[(int)MobSpecies.Owl];
        _owlVariants[1] = content.Load<Texture2D>("Mobs/owl_snowy");
        _bowAtlas = content.Load<Texture2D>("Items/items");
        _effect = new AlphaTestEffect(device)
        {
            World = Matrix.Identity,
            VertexColorEnabled = true,
            AlphaFunction = CompareFunction.GreaterEqual,
            ReferenceAlpha = 128,
            FogEnabled = true,
            FogColor = WorldRenderer.SkyColor.ToVector3(),
            FogStart = WorldRenderer.FogStart,
            FogEnd = WorldRenderer.FogEnd,
        };
        _slimeEffect = new BasicEffect(device)
        {
            World = Matrix.Identity,
            VertexColorEnabled = true,
            TextureEnabled = true,
            LightingEnabled = false,
            FogEnabled = true,
            FogColor = WorldRenderer.SkyColor.ToVector3(),
            FogStart = WorldRenderer.FogStart,
            FogEnd = WorldRenderer.FogEnd,
        };
        _sprites = new SpriteBatch(device);
        _pixel = new Texture2D(device, 1, 1);
        _pixel.SetData(new[] { Color.White });
        _slimeCubeTint = ResolveSlimeCubeTint;
    }

    internal void ClearBreath() => _breath.Clear();

    internal void TickBreath(float elapsed, World world, Camera camera, PassiveMobPopulation population, HostilePopulation hostiles = null)
    {
        _breath.Update(elapsed, world, camera.Position, population, hostiles);
        _manualBreathTicked = true;
    }

    internal int ComputeShadowPoseHash(BoundingFrustum lightFrustum, PassiveMobPopulation population, HostilePopulation hostiles)
    {
        int hash = 17;
        int count = 0;
        if (population != null)
        {
            for (int i = 0; i < population.Entities.Count; i++)
            {
                PassiveMob mob = population.Entities[i];
                if (mob.IsDead || !lightFrustum.Intersects(mob.RenderBounds)) continue;
                hash = HashMob(hash, mob);
                count++;
            }
        }
        if (hostiles != null)
        {
            for (int i = 0; i < hostiles.Entities.Count; i++)
            {
                PassiveMob mob = hostiles.Entities[i];
                if (mob.IsDead || !lightFrustum.Intersects(mob.RenderBounds)) continue;
                hash = HashMob(hash, mob);
                count++;
            }
        }
        return hash * 31 + count;

        static int HashMob(int h, PassiveMob mob)
        {
            unchecked
            {
                h = h * 31 + (int)mob.Species;
                h = h * 31 + (int)MathF.Round(mob.Position.X * 16f);
                h = h * 31 + (int)MathF.Round(mob.Position.Y * 16f);
                h = h * 31 + (int)MathF.Round(mob.Position.Z * 16f);
                h = h * 31 + (int)MathF.Round(mob.Yaw * 20f);
                h = h * 31 + (mob.Walking ? (int)MathF.Round(mob.WalkPhase * 4f) : 0);
                h = h * 31 + (mob.Sheared ? 1 : 0) + (mob.Baby ? 2 : 0);
                return h;
            }
        }
    }

    internal void DrawShadows(
        Effect shadowEffect,
        EffectPass pass,
        BoundingFrustum lightFrustum,
        PassiveMobPopulation population,
        HostilePopulation hostiles)
    {
        EffectParameter texParam = shadowEffect.Parameters["Texture"];
        EffectParameter offsetParam = shadowEffect.Parameters["ChunkOffset"];
        offsetParam.SetValue(Vector3.Zero);

        for (int species = 0; species < _textures.Length; species++)
        {
            _shadowBuilder.Clear();
            if (population != null)
            {
                for (int i = 0; i < population.Entities.Count; i++)
                {
                    PassiveMob mob = population.Entities[i];
                    if ((int)mob.Species == species && !mob.IsDead && lightFrustum.Intersects(mob.RenderBounds))
                        PassiveMobModels.Append(_shadowBuilder, mob);
                }
            }
            if (hostiles != null)
            {
                for (int i = 0; i < hostiles.Entities.Count; i++)
                {
                    PassiveMob mob = hostiles.Entities[i];
                    if ((int)mob.Species == species && !mob.IsDead && lightFrustum.Intersects(mob.RenderBounds))
                        PassiveMobModels.Append(_shadowBuilder, mob);
                }
            }
            if (_shadowBuilder.Count == 0) continue;

            if (_shadowBuffer == null || _shadowBuffer.VertexCount < _shadowBuilder.Count)
            {
                int capacity = 4096;
                while (capacity < _shadowBuilder.Count) capacity *= 2;
                _shadowBuffer?.Dispose();
                _shadowBuffer = new DynamicVertexBuffer(_device, typeof(VertexPositionColorTexture), capacity, BufferUsage.WriteOnly);
            }

            _shadowBuffer.SetData(_shadowBuilder.Vertices, 0, _shadowBuilder.Count, SetDataOptions.Discard);
            _device.SetVertexBuffer(_shadowBuffer);
            texParam.SetValue(_textures[species]);
            pass.Apply();
            _device.DrawPrimitives(PrimitiveType.TriangleList, 0, _shadowBuilder.Count / 3);
        }
    }

    public void Draw(Camera camera, PassiveMobPopulation population, HostilePopulation hostiles = null, World world = null, float brightness = .5f, Vector3? leashPlayer = null, bool rainAtmosphere = true)
    {
        _frustum.Matrix = camera.View * camera.Projection(_device.Viewport.AspectRatio);
        var atmo = world != null ? WorldAtmosphere.Evaluate(world.Time, rainAtmosphere) : default;

        if (world != null)
        {
            long now = Stopwatch.GetTimestamp();
            if (!_manualBreathTicked)
            {
                float dt = _lastBreathTicks == 0 ? 0f : Math.Clamp((float)((now - _lastBreathTicks) / (double)Stopwatch.Frequency), 0f, 0.1f);
                if (dt > 0f)
                    _breath.Update(dt, world, camera.Position, population, hostiles);
            }
            _lastBreathTicks = now;
            _manualBreathTicked = false;
        }

        BlendState blend = _device.BlendState;
        DepthStencilState depth = _device.DepthStencilState;
        RasterizerState raster = _device.RasterizerState;
        SamplerState sampler = _device.SamplerStates[0];
        Texture texture = _device.Textures[0];
        try
        {
            _bows.Clear();
            _device.BlendState = BlendState.Opaque;
            _device.DepthStencilState = DepthStencilState.Default;
            _device.RasterizerState = RasterizerState.CullCounterClockwise;
            _device.SamplerStates[0] = SamplerState.PointClamp;
            _effect.View = camera.View;
            _effect.Projection = camera.Projection(_device.Viewport.AspectRatio);
            if (world != null) UnderwaterView.Fog(_effect, camera, in atmo);

            _slimesToDraw.Clear();
            for (int species = 0; species < _textures.Length; species++)
            {
                if (species == (int)MobSpecies.Slime)
                {
                    for (int i = 0; i < population.Entities.Count; i++)
                    {
                        PassiveMob mob = population.Entities[i];
                        if (mob.Species == MobSpecies.Slime && !mob.IsDead && _frustum.Intersects(mob.RenderBounds))
                            _slimesToDraw.Add(mob);
                    }
                    continue;
                }
                if (species == (int)MobSpecies.Rabbit)
                {
                    for (int v = 0; v < _rabbitVariants.Length; v++)
                    {
                        _builder.Clear();
                        for (int i = 0; i < population.Entities.Count; i++)
                        {
                            PassiveMob mob = population.Entities[i];
                            if (mob.Species == MobSpecies.Rabbit && (mob.CoatVariant % _rabbitVariants.Length) == v && !mob.IsDead && _frustum.Intersects(mob.RenderBounds))
                                Append(mob);
                        }
                        DrawBatch(_builder, _rabbitVariants[v]);
                    }
                    continue;
                }
                if (species == (int)MobSpecies.Owl)
                {
                    for (int v = 0; v < _owlVariants.Length; v++)
                    {
                        _builder.Clear();
                        for (int i = 0; i < population.Entities.Count; i++)
                        {
                            PassiveMob mob = population.Entities[i];
                            if (mob.Species == MobSpecies.Owl && (mob.CoatVariant % _owlVariants.Length) == v && !mob.IsDead && _frustum.Intersects(mob.RenderBounds))
                                Append(mob);
                        }
                        DrawBatch(_builder, _owlVariants[v]);
                    }
                    continue;
                }
                _builder.Clear();
                for (int i = 0; i < population.Entities.Count; i++)
                {
                    PassiveMob mob = population.Entities[i];
                    if ((int)mob.Species == species && !mob.IsDead && _frustum.Intersects(mob.RenderBounds)) Append(mob);
                }
                if (hostiles != null)
                {
                    for (int i = 0; i < hostiles.Entities.Count; i++)
                    {
                        PassiveMob mob = hostiles.Entities[i];
                        if ((int)mob.Species == species && !mob.IsDead && _frustum.Intersects(mob.RenderBounds)) Append(mob);
                    }
                }
                DrawBatch(_builder, _textures[species]);
            }
            DrawBatch(_bows, _bowAtlas);
            if (_slimesToDraw.Count > 0)
            {
                DrawSlimes(camera, world, brightness, rainAtmosphere, in atmo);
                DrawSlimeNameTags(camera, world, in atmo);
            }
            if (world != null)
            {
                _leashes.Draw(camera, population, world, leashPlayer, rainAtmosphere);
                _breath.Draw(_device, camera, in atmo);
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

        void Append(PassiveMob mob)
        {
            int start = _builder.Count;
            if (mob.Species == MobSpecies.Skeleton)
            {
                _boneScratch.Clear();
                PassiveMobModels.Append(_builder, mob, _boneScratch);
            }
            else
            {
                PassiveMobModels.Append(_builder, mob);
            }

            Vector3 samplePos = mob.Position + Vector3.Up * (mob.Definition.Height * 0.5f);
            float light = world == null ? 1f : BlockLighting.Visibility(world.Lighting.ForRendering(samplePos), brightness);
            if (mob.Burning.Remaining > 0) light = MathF.Max(light, 0.72f);
            float rainMask = world == null ? 0f : atmo.OutdoorRainMask(world, samplePos);
            Shade(_builder, start, light, rainMask, in atmo);
            if (mob.Species == MobSpecies.Skeleton)
            {
                int bowStart = _bows.Count;
                Matrix? grip = _boneScratch.TryGetValue("bow_grip", out Matrix g) ? g : null;
                PassiveMobModels.AppendBow(_bows, mob, grip);
                Shade(_bows, bowStart, light, rainMask, in atmo);
            }
        }
    }

    private static void Shade(CuboidModelBuilder mesh, int start, float light, float rainMask, in WorldAtmosphere atmo)
    {
        if (light == 1f && rainMask <= 0.001f) return;
        for (int v = start; v < mesh.Count; v++)
            mesh.Vertices[v].Color = atmo.ApplyEntityLight(mesh.Vertices[v].Color, light, rainMask);
    }

    private void DrawBatch(CuboidModelBuilder mesh, Texture2D texture)
    {
        if (mesh.Count == 0) return;
        if (_buffer == null || _buffer.VertexCount < mesh.Count)
        {
            int capacity = 4096;
            while (capacity < mesh.Count) capacity *= 2;
            _buffer?.Dispose();
            _buffer = new DynamicVertexBuffer(_device, typeof(VertexPositionColorTexture), capacity, BufferUsage.WriteOnly);
        }
        _buffer.SetData(mesh.Vertices, 0, mesh.Count, SetDataOptions.Discard);
        _device.SetVertexBuffer(_buffer);
        _effect.Texture = texture;
        foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawPrimitives(PrimitiveType.TriangleList, 0, mesh.Count / 3);
        }
    }

    private void DrawSlimes(Camera camera, World world, float brightness, bool rainAtmosphere, in WorldAtmosphere atmo)
    {
        _slimeBuilder.Clear();
        for (int i = 0; i < _slimesToDraw.Count; i++)
        {
            PassiveMob mob = _slimesToDraw[i];
            _currentSlimeTint = MDSM.Worlds.DyePalette.GlassTint(mob.SlimeColor & 15);
            Vector3 samplePos = mob.Position + Vector3.Up * 0.35f;
            float light = world == null ? 1f : BlockLighting.Visibility(world.Lighting.ForRendering(samplePos), brightness);
            float rainMask = world == null ? 0f : atmo.OutdoorRainMask(world, samplePos);
            if (mob.IsSlimeSplit)
            {
                float prog = 1f - Math.Clamp(mob.SlimeSplitSeconds / PassiveMob.SlimeSplitDuration, 0f, 1f);
                float sep = MathF.Sin(prog * MathF.PI) * 0.72f;
                float hop = MathF.Abs(MathF.Sin(prog * MathF.PI * 3f)) * 0.24f;
                Vector3 right = new(MathF.Cos(mob.Yaw), 0f, -MathF.Sin(mob.Yaw));
                int s1 = _slimeBuilder.Count;
                PassiveMobModels.Append(_slimeBuilder, mob, cubeTint: _slimeCubeTint, positionOverride: mob.Position + right * sep + Vector3.Up * hop, scaleOverride: 0.62f);
                Shade(_slimeBuilder, s1, light, rainMask, in atmo);
                int s2 = _slimeBuilder.Count;
                PassiveMobModels.Append(_slimeBuilder, mob, cubeTint: _slimeCubeTint, positionOverride: mob.Position - right * sep + Vector3.Up * hop, scaleOverride: 0.62f);
                Shade(_slimeBuilder, s2, light, rainMask, in atmo);
            }
            else
            {
                int start = _slimeBuilder.Count;
                PassiveMobModels.Append(_slimeBuilder, mob, cubeTint: _slimeCubeTint);
                Shade(_slimeBuilder, start, light, rainMask, in atmo);
            }
        }
        if (_slimeBuilder.Count == 0) return;
        _device.BlendState = BlendState.NonPremultiplied;
        _device.DepthStencilState = DepthStencilState.DepthRead;
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
        _device.SamplerStates[0] = SamplerState.PointClamp;
        _slimeEffect.View = camera.View;
        _slimeEffect.Projection = camera.Projection(_device.Viewport.AspectRatio);
        if (world != null)
        {
            _slimeEffect.FogColor = camera.InLava ? UnderwaterView.LavaFogColor.ToVector3() : camera.Underwater ? UnderwaterView.FogColor.ToVector3() : atmo.FogColor;
            _slimeEffect.FogStart = camera.InLava ? 0f : camera.Underwater ? 0f : atmo.FogStart(camera);
            _slimeEffect.FogEnd = camera.InLava ? 2.5f : camera.Underwater ? 24f : atmo.FogEnd(camera);
        }
        _slimeEffect.Texture = _textures[(int)MobSpecies.Slime];
        foreach (EffectPass pass in _slimeEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserPrimitives(PrimitiveType.TriangleList, _slimeBuilder.Vertices, 0, _slimeBuilder.Count / 3);
        }
    }

    private void DrawSlimeNameTags(Camera camera, World world, in WorldAtmosphere atmo)
    {
        Viewport vp = _device.Viewport;
        int scale = Math.Max(1, Math.Min(2, MDSM.UI.ClassicHudLayout.Scale(vp)));
        Matrix view = camera.View;
        Matrix proj = camera.Projection(vp.AspectRatio);
        bool begun = false;
        for (int i = 0; i < _slimesToDraw.Count; i++)
        {
            PassiveMob mob = _slimesToDraw[i];
            if (string.IsNullOrEmpty(mob.CustomName)) continue;
            float maxDist = MathF.Min(32f, atmo.FogEnd(camera));
            if (Vector3.DistanceSquared(camera.Position, mob.Position) > maxDist * maxDist) continue;
            Vector3 head = mob.Position + Vector3.Up * (mob.EffectiveHeight + 0.42f);
            Vector3 projected = vp.Project(head, proj, view, Matrix.Identity);
            if (projected.Z < 0f || projected.Z > 1f) continue;
            if (!begun) { _sprites.Begin(samplerState: SamplerState.PointClamp); begun = true; }
            int textW = Math.Max(0, mob.CustomName.Length * 6 - 1) * scale;
            int textH = 7 * scale;
            int padX = 3 * scale, padY = 2 * scale;
            int x = (int)MathF.Round(projected.X - textW * 0.5f);
            int y = (int)MathF.Round(projected.Y - textH - padY);
            _sprites.Draw(_pixel, new Rectangle(x - padX, y - padY, textW + padX * 2, textH + padY * 2), Color.Black * 0.65f);
            MDSM.UI.PixelFont.Draw(_sprites, _pixel, mob.CustomName, x, y, scale, Color.White);
        }
        if (begun) _sprites.End();
    }

    public void Dispose()
    {
        _buffer?.Dispose();
        _shadowBuffer?.Dispose();
        _effect.Dispose();
        _slimeEffect.Dispose();
        _sprites.Dispose();
        _pixel.Dispose();
        _leashes.Dispose();
        _breath.Dispose();
    }
}
