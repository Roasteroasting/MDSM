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
    private const int TextureSlotCount = MobDefinitions.TotalSpeciesCount + 3;
    private readonly record struct DrawSpan(int Slot, int Start, int Count);
    private readonly Texture2D[] _textures = new Texture2D[MobDefinitions.TotalSpeciesCount];
    private readonly Texture2D[] _slotTextures = new Texture2D[TextureSlotCount];
    private readonly System.Collections.Generic.List<PassiveMob>[] _buckets = new System.Collections.Generic.List<PassiveMob>[TextureSlotCount];
    private readonly System.Collections.Generic.List<PassiveMob>[] _shadowBuckets = new System.Collections.Generic.List<PassiveMob>[MobDefinitions.TotalSpeciesCount];
    private readonly DrawSpan[] _spans = new DrawSpan[TextureSlotCount];
    private readonly DrawSpan[] _shadowSpans = new DrawSpan[MobDefinitions.TotalSpeciesCount];
    private readonly Texture2D _bowAtlas;
    private readonly Texture2D _itemAtlas2;
    private readonly LeashRenderer _leashes;
    private readonly MobBreathParticles _breath;
    private readonly FairySparkleParticles _fairySparkles;
    private readonly FoxDiscontentParticles _foxDiscontent;
    private readonly AlphaTestEffect _effect;
    private readonly BasicEffect _slimeEffect;
    private readonly SpriteBatch _sprites;
    private readonly Texture2D _pixel;
    private readonly CuboidModelBuilder _builder = new(64, 64);
    private readonly CuboidModelBuilder _slimeBuilder = new(64, 64);
    private readonly CuboidModelBuilder _shadowBuilder = new(64, 64);
    private readonly CuboidModelBuilder _bows = new(TextureAtlas.ItemAtlasSize, TextureAtlas.ItemAtlasSize);
    private readonly CuboidModelBuilder _mouthItemsPage2 = new(TextureAtlas.ItemAtlasSize, TextureAtlas.ItemAtlasSize);
    private readonly BoundingFrustum _frustum = new(Matrix.Identity);
    private readonly System.Collections.Generic.Dictionary<string, Matrix> _boneScratch = new(24, StringComparer.Ordinal);
    private DynamicVertexBuffer _buffer;
    private DynamicVertexBuffer _shadowBuffer;
    private long _lastBreathTicks;
    private bool _manualBreathTicked;
    private Color _currentSlimeTint = Color.White;
    private Func<string, Color> _slimeCubeTint;
    private readonly System.Collections.Generic.List<PassiveMob> _slimesToDraw = new(16);
    private readonly System.Collections.Generic.List<PassiveMob> _namedMobsToDraw = new(16);
    private Color ResolveSlimeCubeTint(string cubeName) => cubeName is "face_awake_c" or "face_sleepy_c" ? Color.White : _currentSlimeTint;

    internal int LastDrawCalls { get; private set; }
    internal int LastVbUploads { get; private set; }
    internal int LastDrawnMobs { get; private set; }
    internal int LastShadowMobs { get; private set; }
    internal long BufferBytes =>
        ((long)(_buffer?.VertexCount ?? 0) + (long)(_shadowBuffer?.VertexCount ?? 0))
        * VertexPositionColorTexture.VertexDeclaration.VertexStride;
    internal int LastBreathParticleCount => _breath.ActiveCount;

    private static int TextureSlot(PassiveMob mob) => mob.Species switch
    {
        MobSpecies.Rabbit => (mob.CoatVariant % 3) switch { 1 => MobDefinitions.TotalSpeciesCount, 2 => MobDefinitions.TotalSpeciesCount + 1, _ => (int)MobSpecies.Rabbit },
        MobSpecies.Owl => (mob.CoatVariant % 2) == 1 ? MobDefinitions.TotalSpeciesCount + 2 : (int)MobSpecies.Owl,
        _ => (int)mob.Species
    };

    private static float MaxDrawDistanceSq(MobSpecies species, float fogEnd)
    {
        float d = species switch
        {
            MobSpecies.Robin or MobSpecies.Cardinal or MobSpecies.BlueJay or MobSpecies.Goldfinch or MobSpecies.MarshFrog or MobSpecies.Rabbit => MathF.Min(48f, fogEnd + 4f),
            MobSpecies.Chicken or MobSpecies.Pheasant or MobSpecies.Crow or MobSpecies.Owl => MathF.Min(80f, fogEnd + 6f),
            MobSpecies.Raven => MathF.Min(92f, fogEnd + 6f),
            _ => MathF.Min(128f, fogEnd + 8f)
        };
        return d * d;
    }

    private static float MaxShadowDistanceSq(PassiveMob mob)
    {
        float d = mob.Species switch
        {
            MobSpecies.Robin or MobSpecies.Cardinal or MobSpecies.BlueJay or MobSpecies.Goldfinch or MobSpecies.MarshFrog or MobSpecies.Rabbit => 20f,
            MobSpecies.Chicken or MobSpecies.Pheasant or MobSpecies.Crow or MobSpecies.Owl => mob.FlightState == BirdFlightState.Flying ? 24f : 30f,
            MobSpecies.Raven when mob.FlightState == BirdFlightState.Flying => 32f,
            _ => 52f
        };
        return d * d;
    }

    public PassiveMobRenderer(GraphicsDevice device, ContentManager content)
    {
        _device = device;
        _leashes = new(device);
        _breath = new(device);
        _fairySparkles = new(device);
        _foxDiscontent = new(device);
        for (int i = 0; i < _textures.Length; i++)
        {
            var species = (MobSpecies)i;
            BlockbenchModel model = PassiveMobModels.GetModel(species);
            string name = MobDefinitions.Get(species).Texture;
            Texture2D source = content.Load<Texture2D>(name);
            if (source.Width != model.TextureWidth || source.Height != model.TextureHeight)
                throw new ContentLoadException($"{name}.png must be {model.TextureWidth}x{model.TextureHeight} to match its .bbmodel resolution.");
            _textures[i] = source;
            _slotTextures[i] = source;
            _shadowBuckets[i] = new System.Collections.Generic.List<PassiveMob>(8);
        }
        for (int i = 0; i < TextureSlotCount; i++)
            _buckets[i] = new System.Collections.Generic.List<PassiveMob>(8);
        _slotTextures[MobDefinitions.TotalSpeciesCount] = content.Load<Texture2D>("Mobs/rabbit_snow");
        _slotTextures[MobDefinitions.TotalSpeciesCount + 1] = content.Load<Texture2D>("Mobs/rabbit_sand");
        _slotTextures[MobDefinitions.TotalSpeciesCount + 2] = content.Load<Texture2D>("Mobs/owl_snowy");
        _bowAtlas = content.Load<Texture2D>("Items/items");
        _itemAtlas2 = content.Load<Texture2D>("Items/items-2");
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

    internal int ComputeShadowPoseHash(BoundingFrustum lightFrustum, Vector3 cameraPosition, PassiveMobPopulation population, HostilePopulation hostiles)
    {
        int hash = 17;
        int count = 0;
        if (population != null)
        {
            var entities = population.Entities;
            for (int i = 0; i < entities.Count; i++)
            {
                PassiveMob mob = entities[i];
                if (mob.IsDead || Vector3.DistanceSquared(mob.Position, cameraPosition) > MaxShadowDistanceSq(mob)) continue;
                if (!lightFrustum.Intersects(mob.RenderBounds)) continue;
                hash = HashMob(hash, mob);
                count++;
            }
        }
        if (hostiles != null)
        {
            var entities = hostiles.Entities;
            for (int i = 0; i < entities.Count; i++)
            {
                PassiveMob mob = entities[i];
                if (mob.IsDead || Vector3.DistanceSquared(mob.Position, cameraPosition) > MaxShadowDistanceSq(mob)) continue;
                if (!lightFrustum.Intersects(mob.RenderBounds)) continue;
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
                h = h * 31 + (int)MathF.Round(mob.Position.X * 4f);
                h = h * 31 + (int)MathF.Round(mob.Position.Y * 4f);
                h = h * 31 + (int)MathF.Round(mob.Position.Z * 4f);
                h = h * 31 + (int)MathF.Round(mob.Yaw * 8f);
                h = h * 31 + (mob.Walking ? (int)MathF.Round(mob.WalkPhase * 2f) : 0);
                h = h * 31 + (mob.Sheared ? 1 : 0) + (mob.Baby ? 2 : 0);
                return h;
            }
        }
    }

    internal void DrawShadows(
        Effect shadowEffect,
        EffectPass pass,
        BoundingFrustum lightFrustum,
        Vector3 cameraPosition,
        PassiveMobPopulation population,
        HostilePopulation hostiles)
    {
        for (int s = 0; s < _shadowBuckets.Length; s++)
            _shadowBuckets[s].Clear();

        int shadowCount = 0;
        if (population != null)
        {
            var entities = population.Entities;
            for (int i = 0; i < entities.Count; i++)
            {
                PassiveMob mob = entities[i];
                if (mob.IsDead || Vector3.DistanceSquared(mob.Position, cameraPosition) > MaxShadowDistanceSq(mob)) continue;
                if (!lightFrustum.Intersects(mob.RenderBounds)) continue;
                _shadowBuckets[(int)mob.Species].Add(mob);
                shadowCount++;
            }
        }
        if (hostiles != null)
        {
            var entities = hostiles.Entities;
            for (int i = 0; i < entities.Count; i++)
            {
                PassiveMob mob = entities[i];
                if (mob.IsDead || Vector3.DistanceSquared(mob.Position, cameraPosition) > MaxShadowDistanceSq(mob)) continue;
                if (!lightFrustum.Intersects(mob.RenderBounds)) continue;
                _shadowBuckets[(int)mob.Species].Add(mob);
                shadowCount++;
            }
        }
        LastShadowMobs = shadowCount;
        if (shadowCount == 0) return;

        _shadowBuilder.Clear();
        int spanCount = 0;
        for (int s = 0; s < _shadowBuckets.Length; s++)
        {
            var bucket = _shadowBuckets[s];
            if (bucket.Count == 0) continue;
            int start = _shadowBuilder.Count;
            for (int i = 0; i < bucket.Count; i++)
                PassiveMobModels.Append(_shadowBuilder, bucket[i], unshaded: true);
            int count = _shadowBuilder.Count - start;
            if (count > 0) _shadowSpans[spanCount++] = new DrawSpan(s, start, count);
        }
        if (_shadowBuilder.Count == 0) return;

        if (_shadowBuffer == null || _shadowBuffer.VertexCount < _shadowBuilder.Count)
        {
            int capacity = 4096;
            while (capacity < _shadowBuilder.Count) capacity *= 2;
            _shadowBuffer?.Dispose();
            _shadowBuffer = new DynamicVertexBuffer(_device, typeof(VertexPositionColorTexture), capacity, BufferUsage.WriteOnly);
        }

        _shadowBuffer.SetData(_shadowBuilder.Vertices, 0, _shadowBuilder.Count, SetDataOptions.Discard);
        _device.SetVertexBuffer(_shadowBuffer);

        EffectParameter texParam = shadowEffect.Parameters["Texture"];
        EffectParameter offsetParam = shadowEffect.Parameters["ChunkOffset"];
        offsetParam.SetValue(Vector3.Zero);
        for (int i = 0; i < spanCount; i++)
        {
            DrawSpan span = _shadowSpans[i];
            texParam.SetValue(_textures[span.Slot]);
            pass.Apply();
            _device.DrawPrimitives(PrimitiveType.TriangleList, span.Start, span.Count / 3);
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
                _fairySparkles.Update(dt, camera.Position, population);
                _foxDiscontent.Update(dt, camera.Position, population);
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
            _mouthItemsPage2.Clear();
            _slimesToDraw.Clear();
            _namedMobsToDraw.Clear();
            for (int b = 0; b < TextureSlotCount; b++)
                _buckets[b].Clear();

            Vector3 camPos = camera.Position;
            float fogEnd = world != null ? atmo.FogEnd(camera) : WorldRenderer.FogEnd;
            int drawnMobs = 0;
            if (population != null)
            {
                var entities = population.Entities;
                for (int i = 0; i < entities.Count; i++)
                {
                    PassiveMob mob = entities[i];
                    if (mob.IsDead) continue;
                    if (Vector3.DistanceSquared(mob.Position, camPos) > MaxDrawDistanceSq(mob.Species, fogEnd)) continue;
                    if (!_frustum.Intersects(mob.RenderBounds)) continue;
                    if (!string.IsNullOrEmpty(mob.CustomName)) _namedMobsToDraw.Add(mob);
                    if (mob.Species == MobSpecies.Slime) _slimesToDraw.Add(mob);
                    else _buckets[TextureSlot(mob)].Add(mob);
                    drawnMobs++;
                }
            }
            if (hostiles != null)
            {
                var entities = hostiles.Entities;
                for (int i = 0; i < entities.Count; i++)
                {
                    PassiveMob mob = entities[i];
                    if (mob.IsDead) continue;
                    if (Vector3.DistanceSquared(mob.Position, camPos) > MaxDrawDistanceSq(mob.Species, fogEnd)) continue;
                    if (!_frustum.Intersects(mob.RenderBounds)) continue;
                    if (!string.IsNullOrEmpty(mob.CustomName)) _namedMobsToDraw.Add(mob);
                    _buckets[TextureSlot(mob)].Add(mob);
                    drawnMobs++;
                }
            }
            LastDrawnMobs = drawnMobs;
            LastDrawCalls = 0;
            LastVbUploads = 0;

            _builder.Clear();
            int spanCount = 0;
            for (int slot = 0; slot < TextureSlotCount; slot++)
            {
                var bucket = _buckets[slot];
                if (bucket.Count == 0) continue;
                int start = _builder.Count;
                for (int i = 0; i < bucket.Count; i++)
                    Append(bucket[i]);
                int count = _builder.Count - start;
                if (count > 0) _spans[spanCount++] = new DrawSpan(slot, start, count);
            }

            _device.BlendState = BlendState.Opaque;
            _device.DepthStencilState = DepthStencilState.Default;
            _device.RasterizerState = RasterizerState.CullCounterClockwise;
            _device.SamplerStates[0] = SamplerState.PointClamp;
            _effect.View = camera.View;
            _effect.Projection = camera.Projection(_device.Viewport.AspectRatio);
            if (world != null) UnderwaterView.Fog(_effect, camera, in atmo);

            if (_builder.Count > 0)
            {
                if (_buffer == null || _buffer.VertexCount < _builder.Count)
                {
                    int capacity = 4096;
                    while (capacity < _builder.Count) capacity *= 2;
                    _buffer?.Dispose();
                    _buffer = new DynamicVertexBuffer(_device, typeof(VertexPositionColorTexture), capacity, BufferUsage.WriteOnly);
                }
                _buffer.SetData(_builder.Vertices, 0, _builder.Count, SetDataOptions.Discard);
                _device.SetVertexBuffer(_buffer);
                LastVbUploads++;

                EffectPass pass = _effect.CurrentTechnique.Passes[0];
                for (int i = 0; i < spanCount; i++)
                {
                    DrawSpan span = _spans[i];
                    _effect.Texture = _slotTextures[span.Slot];
                    pass.Apply();
                    _device.DrawPrimitives(PrimitiveType.TriangleList, span.Start, span.Count / 3);
                    LastDrawCalls++;
                }
            }
            if (_bows.Count > 0)
            {
                DrawBatch(_bows, _bowAtlas);
                LastVbUploads++;
                LastDrawCalls++;
            }
            if (_mouthItemsPage2.Count > 0)
            {
                DrawBatch(_mouthItemsPage2, _itemAtlas2);
                LastVbUploads++;
                LastDrawCalls++;
            }
            if (_slimesToDraw.Count > 0)
            {
                DrawSlimes(camera, world, brightness, rainAtmosphere, in atmo);
            }
            if (_namedMobsToDraw.Count > 0)
            {
                DrawNameTags(camera, world, in atmo);
            }
            if (world != null)
            {
                _leashes.Draw(camera, population, world, leashPlayer, rainAtmosphere);
                _breath.Draw(_device, camera, in atmo);
                _fairySparkles.Draw(_device, camera);
                _foxDiscontent.Draw(_device, camera);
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
            if (mob.Species == MobSpecies.Skeleton || (mob.Species == MobSpecies.DesertFox && mob.MouthItem != default))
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
            else if (mob.Species == MobSpecies.DesertFox && mob.MouthItem != default)
            {
                int page = MDSM.ContentModel.TextureRegistries.Items.Region(MDSM.Inventories.Items.Get(mob.MouthItem).Sprite).Page;
                CuboidModelBuilder target = page == 1 ? _mouthItemsPage2 : _bows;
                int itemStart = target.Count;
                Matrix? head = _boneScratch.TryGetValue("head", out Matrix h) ? h : null;
                PassiveMobModels.AppendFoxMouthItem(target, mob, head);
                Shade(target, itemStart, light, rainMask, in atmo);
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

    private void DrawNameTags(Camera camera, World world, in WorldAtmosphere atmo)
    {
        Viewport vp = _device.Viewport;
        int scale = Math.Max(1, Math.Min(2, MDSM.UI.ClassicHudLayout.Scale(vp)));
        Matrix view = camera.View;
        Matrix proj = camera.Projection(vp.AspectRatio);
        bool begun = false;
        for (int i = 0; i < _namedMobsToDraw.Count; i++)
        {
            PassiveMob mob = _namedMobsToDraw[i];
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
        _fairySparkles.Dispose();
        _foxDiscontent.Dispose();
    }
}
