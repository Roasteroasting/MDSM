using System;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal sealed class BurningRenderer : IDisposable
{
    private const int FireTile = 62;
    private const int MaxFlameVertices = 128 * 12 * 6;
    private const int MaxParticles = 192;

    private struct FireParticle
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public float Life;
        public float MaxLife;
        public float Size;
        public bool Smoke;
    }

    private readonly GraphicsDevice _device;
    private readonly Texture2D _atlas;
    private readonly AlphaTestEffect _flameEffect;
    private readonly BasicEffect _particleEffect;
    private readonly VertexPositionColorTexture[] _flameVerts = new VertexPositionColorTexture[MaxFlameVertices];
    private readonly VertexPositionColor[] _particleVerts = new VertexPositionColor[MaxParticles * 6];
    private readonly FireParticle[] _particles = new FireParticle[MaxParticles];
    private int _flameCount;
    private int _particleCursor;
    private uint _rng = 0xB041CAFEu;
    private float _spawnAccum;
    private long _lastTicks;
    private long _lastOriginX = long.MinValue, _lastOriginZ;
    private bool _manualTicked;

    internal int ActiveParticleCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < _particles.Length; i++)
                if (_particles[i].Life > 0f) n++;
            return n;
        }
    }

    public BurningRenderer(GraphicsDevice device, Texture2D atlas)
    {
        _device = device;
        _atlas = atlas;
        _flameEffect = new AlphaTestEffect(device)
        {
            VertexColorEnabled = true,
            AlphaFunction = CompareFunction.GreaterEqual,
            ReferenceAlpha = 128,
            World = Matrix.Identity
        };
        _particleEffect = new BasicEffect(device)
        {
            TextureEnabled = false,
            VertexColorEnabled = true,
            World = Matrix.Identity
        };
    }

    private float NextFloat()
    {
        uint x = _rng;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        _rng = x == 0 ? 1u : x;
        return (_rng & 0xFFFFFFu) / 16777216f;
    }

    internal void Clear()
    {
        Array.Clear(_particles);
        _spawnAccum = 0f;
        _lastOriginX = long.MinValue;
    }

    internal void Reframe(Vector3 delta)
    {
        for (int i = 0; i < _particles.Length; i++)
            if (_particles[i].Life > 0f) _particles[i].Position += delta;
    }

    private void SyncOrigin(World world)
    {
        if (world == null) return;
        if (_lastOriginX != long.MinValue && (_lastOriginX != world.OriginX || _lastOriginZ != world.OriginZ))
            Reframe(new Vector3(_lastOriginX - world.OriginX, 0f, _lastOriginZ - world.OriginZ));
        _lastOriginX = world.OriginX;
        _lastOriginZ = world.OriginZ;
    }

    internal void Tick(float elapsed, World world, Camera camera)
    {
        if (world == null || camera == null || !float.IsFinite(elapsed) || elapsed <= 0f) return;
        SyncOrigin(world);
        StepParticles(Math.Min(elapsed, 0.1f), world, camera.Position);
        _manualTicked = true;
    }

    private void StepParticles(float dt, World world, Vector3 camPos)
    {
        for (int i = 0; i < _particles.Length; i++)
        {
            ref FireParticle p = ref _particles[i];
            if (p.Life <= 0f) continue;
            p.Life -= dt;
            if (p.Life <= 0f) { p.Life = 0f; continue; }
            if (p.Smoke)
            {
                p.Velocity.Y = Math.Min(0.85f, p.Velocity.Y + 0.12f * dt);
                p.Velocity.X *= MathF.Exp(-1.1f * dt);
                p.Velocity.Z *= MathF.Exp(-1.1f * dt);
                p.Size += 0.08f * dt;
            }
            else
            {
                p.Velocity.Y *= MathF.Exp(-0.6f * dt);
                p.Velocity.X += MathF.Sin(p.Life * 14f + i) * 0.6f * dt;
                p.Velocity.Z += MathF.Cos(p.Life * 12f + i * 0.7f) * 0.6f * dt;
            }
            p.Position += p.Velocity * dt;
        }

        _spawnAccum += dt;
        if (_spawnAccum < 0.055f) return;
        _spawnAccum = MathF.Min(_spawnAccum % 0.055f, 0.055f);

        if (world.LiveMobs != null)
        {
            var list = world.LiveMobs.Entities;
            for (int i = 0; i < list.Count; i++)
                EmitFromMob(list[i], camPos);
        }
        if (world.LiveHostiles != null)
        {
            var list = world.LiveHostiles.Entities;
            for (int i = 0; i < list.Count; i++)
                EmitFromMob(list[i], camPos);
        }
    }

    private void EmitFromMob(PassiveMob mob, Vector3 camPos)
    {
        if (mob.IsDead || mob.Burning.Remaining <= 0 || Vector3.DistanceSquared(camPos, mob.Position) > 48f * 48f) return;
        BoundingBox box = mob.Bounds;
        float w = box.Max.X - box.Min.X;
        float h = box.Max.Y - box.Min.Y;
        float cx = (box.Min.X + box.Max.X) * 0.5f;
        float cz = (box.Min.Z + box.Max.Z) * 0.5f;

        // Rising orange/gold ember spark.
        if (NextFloat() < 0.72f)
        {
            float angle = NextFloat() * MathHelper.TwoPi;
            float r = (w * 0.42f) * (0.55f + NextFloat() * 0.55f);
            float py = box.Min.Y + h * (0.20f + NextFloat() * 0.55f);
            float life = 0.42f + NextFloat() * 0.40f;
            _particles[_particleCursor++ % MaxParticles] = new FireParticle
            {
                Position = new Vector3(cx + MathF.Cos(angle) * r, py, cz + MathF.Sin(angle) * r),
                Velocity = new Vector3((NextFloat() - 0.5f) * 0.35f, 0.9f + NextFloat() * 0.85f, (NextFloat() - 0.5f) * 0.35f),
                Life = life,
                MaxLife = life,
                Size = 0.022f + NextFloat() * 0.014f,
                Smoke = false
            };
        }

        // Subtle translucent dark smoke wisp.
        if (NextFloat() < 0.36f)
        {
            float angle = NextFloat() * MathHelper.TwoPi;
            float r = w * 0.30f * NextFloat();
            float py = box.Min.Y + h * (0.55f + NextFloat() * 0.40f);
            float life = 0.75f + NextFloat() * 0.55f;
            _particles[_particleCursor++ % MaxParticles] = new FireParticle
            {
                Position = new Vector3(cx + MathF.Cos(angle) * r, py, cz + MathF.Sin(angle) * r),
                Velocity = new Vector3((NextFloat() - 0.5f) * 0.16f, 0.45f + NextFloat() * 0.25f, (NextFloat() - 0.5f) * 0.16f),
                Life = life,
                MaxLife = life,
                Size = 0.048f + NextFloat() * 0.025f,
                Smoke = true
            };
        }
    }

    public void Draw(Camera camera, World world, bool rainAtmosphere = true)
    {
        if (world == null || camera == null) return;
        SyncOrigin(world);

        long now = Stopwatch.GetTimestamp();
        if (!_manualTicked)
        {
            float dt = _lastTicks == 0 ? 0f : Math.Clamp((float)((now - _lastTicks) / (double)Stopwatch.Frequency), 0f, 0.1f);
            if (dt > 0f) StepParticles(dt, world, camera.Position);
        }
        _lastTicks = now;
        _manualTicked = false;

        var atmo = WorldAtmosphere.Evaluate(world.Time, rainAtmosphere);
        double animTime = world.Weather.MotionSeconds;
        _flameCount = 0;

        if (world.LiveMobs != null)
        {
            var list = world.LiveMobs.Entities;
            for (int i = 0; i < list.Count; i++) AppendMobFlames(list[i], camera.Position, animTime);
        }
        if (world.LiveHostiles != null)
        {
            var list = world.LiveHostiles.Entities;
            for (int i = 0; i < list.Count; i++) AppendMobFlames(list[i], camera.Position, animTime);
        }

        int pVertCount = BuildParticleVertices(camera);
        if (_flameCount == 0 && pVertCount == 0) return;

        BlendState blend = _device.BlendState;
        DepthStencilState depth = _device.DepthStencilState;
        RasterizerState raster = _device.RasterizerState;
        SamplerState sampler = _device.SamplerStates[0];
        Texture texture = _device.Textures[0];
        try
        {
            Matrix view = camera.View;
            Matrix proj = camera.Projection(_device.Viewport.AspectRatio);

            if (_flameCount > 0)
            {
                UnderwaterView.Fog(_flameEffect, camera, in atmo);
                _device.BlendState = BlendState.Opaque;
                _device.DepthStencilState = DepthStencilState.Default;
                _device.RasterizerState = RasterizerState.CullNone;
                _device.SamplerStates[0] = SamplerState.PointClamp;
                _flameEffect.Texture = _atlas;
                _flameEffect.View = view;
                _flameEffect.Projection = proj;
                foreach (var pass in _flameEffect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    _device.Textures[0] = null;
                    _device.Textures[0] = _atlas;
                    _device.DrawUserPrimitives(PrimitiveType.TriangleList, _flameVerts, 0, _flameCount / 3);
                }
            }

            if (pVertCount > 0)
            {
                UnderwaterView.Fog(_particleEffect, camera, in atmo);
                _device.BlendState = BlendState.AlphaBlend;
                _device.DepthStencilState = DepthStencilState.DepthRead;
                _device.RasterizerState = RasterizerState.CullNone;
                _particleEffect.View = view;
                _particleEffect.Projection = proj;
                foreach (var pass in _particleEffect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    _device.DrawUserPrimitives(PrimitiveType.TriangleList, _particleVerts, 0, pVertCount / 3);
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

    private int BuildParticleVertices(Camera camera)
    {
        Vector3 right = camera.Right;
        Vector3 up = Vector3.Normalize(Vector3.Cross(right, camera.Forward));
        int count = 0;
        for (int i = 0; i < _particles.Length; i++)
        {
            FireParticle p = _particles[i];
            if (p.Life <= 0f || Vector3.DistanceSquared(p.Position, camera.Position) > 48f * 48f) continue;
            float t = Math.Clamp(p.Life / Math.Max(0.01f, p.MaxLife), 0f, 1f);
            Color color;
            float size = p.Size;
            if (p.Smoke)
            {
                byte alpha = (byte)(Math.Clamp(MathF.Sin(t * MathF.PI), 0f, 1f) * 115f);
                color = new Color((byte)62, (byte)58, (byte)56, alpha);
            }
            else
            {
                byte g = (byte)Math.Clamp(120f + 135f * t, 0f, 255f);
                byte b = (byte)Math.Clamp(30f + 110f * t * t, 0f, 255f);
                byte a = (byte)Math.Clamp(t * 1.4f * 255f, 0f, 255f);
                color = new Color((byte)255, g, b, a);
                size *= 0.45f + 0.55f * t;
            }
            Vector3 r = right * size;
            Vector3 u = up * size;
            Vector3 bl = p.Position - r - u;
            Vector3 br = p.Position + r - u;
            Vector3 tr = p.Position + r + u;
            Vector3 tl = p.Position - r + u;
            _particleVerts[count++] = new VertexPositionColor(bl, color);
            _particleVerts[count++] = new VertexPositionColor(br, color);
            _particleVerts[count++] = new VertexPositionColor(tr, color);
            _particleVerts[count++] = new VertexPositionColor(bl, color);
            _particleVerts[count++] = new VertexPositionColor(tr, color);
            _particleVerts[count++] = new VertexPositionColor(tl, color);
        }
        return count;
    }

    private void AppendMobFlames(PassiveMob mob, Vector3 camPos, double animTime)
    {
        if (mob.IsDead || mob.Burning.Remaining <= 0 || Vector3.DistanceSquared(camPos, mob.Position) > 64f * 64f) return;
        if (_flameCount + 12 * 6 > _flameVerts.Length) return;

        BoundingBox box = mob.Bounds;
        float halfW = (box.Max.X - box.Min.X) * 0.5f;
        float fullH = box.Max.Y - box.Min.Y;
        float fullW = halfW * 2f;
        Vector3 baseCenter = new((box.Min.X + box.Max.X) * 0.5f, box.Min.Y, (box.Min.Z + box.Max.Z) * 0.5f);

        // Keep exact 1:1 square pixel-art texel ratio on every flame tongue (never stretch tile 62).
        float tongueW = Math.Clamp(fullW * 0.72f, 0.34f, 0.72f);
        float texelWorld = tongueW / 16f;
        float baseH = Math.Clamp(fullH * 0.64f, 0.30f, 0.80f);
        float seed = (mob.AnimSeed & 0xFFFF) * 0.0173f;
        float ringRadius = halfW + 0.055f;

        // 4 cardinal side flame ribbons wrapped around the lower/mid body.
        for (int side = 0; side < 4; side++)
        {
            float angle = side * MathHelper.PiOver2 + mob.Yaw;
            Vector3 normal = new(MathF.Sin(angle), 0f, MathF.Cos(angle));
            Vector3 tangent = new(normal.Z, 0f, -normal.X);
            EmitTongue(baseCenter + normal * ringRadius, tangent, normal, tongueW, baseH, texelWorld, animTime, seed + side * 1.37f, 0f);
        }

        // 4 angled corner tongues for wider mobs (Cows, Sheep, Pigs, Spiders).
        if (halfW >= 0.38f)
        {
            float cornerW = tongueW * 0.78f;
            float cornerTexel = cornerW / 16f;
            float cornerH = baseH * 0.76f;
            float cornerRadius = ringRadius * 1.10f;
            for (int c = 0; c < 4; c++)
            {
                float angle = MathHelper.PiOver4 + c * MathHelper.PiOver2 + mob.Yaw;
                Vector3 normal = new(MathF.Sin(angle), 0f, MathF.Cos(angle));
                Vector3 tangent = new(normal.Z, 0f, -normal.X);
                EmitTongue(baseCenter + normal * cornerRadius, tangent, normal, cornerW, cornerH, cornerTexel, animTime, seed + 4.9f + c * 1.71f, 0.03f);
            }
        }

        // Layered upper mid-body tongues on taller mobs (Zombie, Skeleton, Cow, Sheep).
        if (fullH >= 1.25f)
        {
            float upperW = tongueW * 0.78f;
            float upperTexel = upperW / 16f;
            float upperH = Math.Clamp(fullH * 0.42f, 0.34f, 0.62f);
            float upperRadius = halfW + 0.045f;
            for (int side = 0; side < 4; side++)
            {
                float angle = MathHelper.PiOver4 * (side % 2 == 0 ? 0f : 1f) + side * MathHelper.PiOver2 + mob.Yaw;
                Vector3 normal = new(MathF.Sin(angle), 0f, MathF.Cos(angle));
                Vector3 tangent = new(normal.Z, 0f, -normal.X);
                EmitTongue(baseCenter + Vector3.Up * (fullH * 0.36f) + normal * upperRadius, tangent, normal, upperW, upperH, upperTexel, animTime, seed + 9.3f + side * 2.13f, 0.05f);
            }
        }
    }

    private void EmitTongue(
        Vector3 bottomCenter,
        Vector3 tangent,
        Vector3 normal,
        float width,
        float baseHeight,
        float texelWorld,
        double animTime,
        float phase,
        float leanIn)
    {
        // Discrete 11 Hz pixel-art animation step for crisp retro flame flicker.
        int frame = (int)Math.Floor(animTime * 11.0 + phase * 3.1);
        float flicker = 0.80f + 0.30f * (0.5f + 0.5f * MathF.Sin(frame * 1.93f + phase));
        float maxSquareHeight = texelWorld * 16f;
        float height = Math.Clamp(baseHeight * flicker, texelWorld * 5f, maxSquareHeight);
        float vCrop = height / maxSquareHeight;
        float vTop = 1f - vCrop; // Crop from bottom of fire tile upward so pixels stay square.
        bool flip = (frame & 1) != 0;
        float u0 = flip ? 1f : 0f;
        float u1 = flip ? 0f : 1f;

        float shimmer = 0.88f + 0.12f * MathF.Sin(frame * 2.7f + phase);
        Color tint = new((byte)255, (byte)Math.Clamp(222f * shimmer + 30f, 0f, 255f), (byte)Math.Clamp(150f * shimmer + 25f, 0f, 255f), (byte)255);

        float hw = width * 0.5f;
        float topLean = leanIn + MathF.Sin(frame * 1.3f + phase) * 0.025f;
        Vector3 bl = bottomCenter - tangent * hw;
        Vector3 br = bottomCenter + tangent * hw;
        Vector3 tr = bottomCenter + tangent * hw + Vector3.Up * height - normal * topLean;
        Vector3 tl = bottomCenter - tangent * hw + Vector3.Up * height - normal * topLean;

        Vector2 uvBl = TextureAtlas.Uv(FireTile, u0, 1f);
        Vector2 uvBr = TextureAtlas.Uv(FireTile, u1, 1f);
        Vector2 uvTr = TextureAtlas.Uv(FireTile, u1, vTop);
        Vector2 uvTl = TextureAtlas.Uv(FireTile, u0, vTop);

        _flameVerts[_flameCount++] = new VertexPositionColorTexture(bl, tint, uvBl);
        _flameVerts[_flameCount++] = new VertexPositionColorTexture(br, tint, uvBr);
        _flameVerts[_flameCount++] = new VertexPositionColorTexture(tr, tint, uvTr);
        _flameVerts[_flameCount++] = new VertexPositionColorTexture(bl, tint, uvBl);
        _flameVerts[_flameCount++] = new VertexPositionColorTexture(tr, tint, uvTr);
        _flameVerts[_flameCount++] = new VertexPositionColorTexture(tl, tint, uvTl);
    }

    public void Dispose()
    {
        _flameEffect.Dispose();
        _particleEffect.Dispose();
    }
}
