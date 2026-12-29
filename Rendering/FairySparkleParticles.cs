using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Entities;
using MDSM.Gameplay;

namespace MDSM.Rendering;

/// <summary>
/// Allocation-free sparkling particle pool emitting pastel gold, mint-cyan, and lavender
/// motes around live Willow Fen Fairies.
/// </summary>
internal sealed class FairySparkleParticles : IDisposable
{
    public const int MaxSparkles = 128;
    private const float MaxDistanceSq = 36f * 36f;

    private struct Sparkle
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public Color Color;
        public float Age;
        public float Lifetime;
        public float Size;
        public bool Active;
    }

    private static readonly Color[] Palette =
    {
        new(255, 238, 148),
        new(138, 250, 236),
        new(236, 188, 255),
        new(255, 255, 240),
    };

    private readonly Sparkle[] _pool = new Sparkle[MaxSparkles];
    private readonly VertexPositionColor[] _vertices = new VertexPositionColor[MaxSparkles * 6];
    private readonly BasicEffect _effect;
    private uint _rng = 0xF4124D57;
    private float _spawnAccumulator;
    public int ActiveCount { get; private set; }

    public FairySparkleParticles(GraphicsDevice device)
    {
        _effect = new BasicEffect(device)
        {
            World = Matrix.Identity,
            VertexColorEnabled = true,
            TextureEnabled = false,
            LightingEnabled = false,
            FogEnabled = false,
        };
    }

    internal FairySparkleParticles() { }

    private float NextFloat()
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return (_rng & 0xFFFFFF) / 16777216f;
    }

    public void Clear()
    {
        for (int i = 0; i < MaxSparkles; i++) _pool[i].Active = false;
        ActiveCount = 0;
        _spawnAccumulator = 0f;
    }

    public void Update(float elapsed, Vector3 cameraPosition, PassiveMobPopulation population)
    {
        if (!float.IsFinite(elapsed) || elapsed <= 0f) return;
        float dt = Math.Min(elapsed, 0.1f);

        int active = 0;
        for (int i = 0; i < MaxSparkles; i++)
        {
            ref Sparkle s = ref _pool[i];
            if (!s.Active) continue;
            s.Age += dt;
            if (s.Age >= s.Lifetime)
            {
                s.Active = false;
                continue;
            }
            s.Position += s.Velocity * dt;
            s.Velocity.Y -= 0.18f * dt;
            active++;
        }
        ActiveCount = active;

        if (population == null || active >= MaxSparkles) return;
        _spawnAccumulator += dt;
        if (_spawnAccumulator < 0.06f) return;
        _spawnAccumulator = 0f;

        var entities = population.Entities;
        for (int e = 0; e < entities.Count && ActiveCount < MaxSparkles; e++)
        {
            PassiveMob mob = entities[e];
            if (mob.Species != MobSpecies.Fairy || mob.IsDead) continue;
            if (Vector3.DistanceSquared(mob.Position, cameraPosition) > MaxDistanceSq) continue;
            SpawnAround(mob.Position + Vector3.Up * 0.42f);
        }
    }

    private void SpawnAround(Vector3 center)
    {
        for (int i = 0; i < MaxSparkles; i++)
        {
            if (_pool[i].Active) continue;
            _pool[i] = new Sparkle
            {
                Position = center + new Vector3((NextFloat() - 0.5f) * 0.65f, (NextFloat() - 0.5f) * 0.55f, (NextFloat() - 0.5f) * 0.65f),
                Velocity = new Vector3((NextFloat() - 0.5f) * 0.28f, (NextFloat() - 0.2f) * 0.22f, (NextFloat() - 0.5f) * 0.28f),
                Color = Palette[(int)(NextFloat() * Palette.Length) % Palette.Length],
                Age = 0f,
                Lifetime = 0.65f + NextFloat() * 0.75f,
                Size = 0.032f + NextFloat() * 0.025f,
                Active = true,
            };
            ActiveCount++;
            return;
        }
    }

    public void Draw(GraphicsDevice device, Camera camera)
    {
        if (ActiveCount == 0 || _effect == null) return;
        Vector3 right = camera.Right;
        Vector3 up = Vector3.Cross(right, camera.Forward);
        int v = 0;
        for (int i = 0; i < MaxSparkles; i++)
        {
            ref Sparkle s = ref _pool[i];
            if (!s.Active) continue;
            float t = s.Age / s.Lifetime;
            float alpha = MathF.Sin(t * MathF.PI);
            Color col = s.Color * Math.Clamp(alpha, 0f, 1f);
            float sz = s.Size * (0.65f + 0.35f * alpha);
            Vector3 r = right * sz;
            Vector3 u = up * sz;
            Vector3 p0 = s.Position - r - u;
            Vector3 p1 = s.Position - r + u;
            Vector3 p2 = s.Position + r + u;
            Vector3 p3 = s.Position + r - u;
            _vertices[v++] = new VertexPositionColor(p0, col);
            _vertices[v++] = new VertexPositionColor(p1, col);
            _vertices[v++] = new VertexPositionColor(p2, col);
            _vertices[v++] = new VertexPositionColor(p0, col);
            _vertices[v++] = new VertexPositionColor(p2, col);
            _vertices[v++] = new VertexPositionColor(p3, col);
        }
        if (v == 0) return;

        BlendState prevBlend = device.BlendState;
        DepthStencilState prevDepth = device.DepthStencilState;
        RasterizerState prevRaster = device.RasterizerState;
        try
        {
            device.BlendState = BlendState.Additive;
            device.DepthStencilState = DepthStencilState.DepthRead;
            device.RasterizerState = RasterizerState.CullNone;
            _effect.View = camera.View;
            _effect.Projection = camera.Projection(device.Viewport.AspectRatio);
            foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawUserPrimitives(PrimitiveType.TriangleList, _vertices, 0, v / 3);
            }
        }
        finally
        {
            device.BlendState = prevBlend;
            device.DepthStencilState = prevDepth;
            device.RasterizerState = prevRaster;
        }
    }

    public void Dispose() => _effect?.Dispose();
}
