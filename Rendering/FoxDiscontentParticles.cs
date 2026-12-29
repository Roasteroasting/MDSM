using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Entities;
using MDSM.Gameplay;

namespace MDSM.Rendering;

/// <summary>
/// Allocation-free billboard particle pool emitting crisp red 4-corner anger-vein marks
/// above discontented Desert Foxes when a player takes their mouth-held item.
/// </summary>
internal sealed class FoxDiscontentParticles : IDisposable
{
    public const int MaxMarks = 48;
    private const float MaxDistanceSq = 36f * 36f;

    private struct Mark
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public float Age;
        public float Lifetime;
        public float Size;
        public float Roll;
        public bool Active;
    }

    private readonly Mark[] _pool = new Mark[MaxMarks];
    // 4 inward-facing L-shaped corner chevrons = 8 quads = 48 vertices per mark.
    private readonly VertexPositionColor[] _vertices = new VertexPositionColor[MaxMarks * 48];
    private readonly BasicEffect _effect;
    private uint _rng = 0xF08A96E1;
    private float _spawnAccumulator;
    public int ActiveCount { get; private set; }

    public FoxDiscontentParticles(GraphicsDevice device)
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

    internal FoxDiscontentParticles() { }

    private float NextFloat()
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return (_rng & 0xFFFFFF) / 16777216f;
    }

    public void Clear()
    {
        for (int i = 0; i < MaxMarks; i++) _pool[i].Active = false;
        ActiveCount = 0;
        _spawnAccumulator = 0f;
    }

    public void Update(float elapsed, Vector3 cameraPosition, PassiveMobPopulation population)
    {
        if (!float.IsFinite(elapsed) || elapsed <= 0f) return;
        float dt = Math.Min(elapsed, 0.1f);

        int active = 0;
        for (int i = 0; i < MaxMarks; i++)
        {
            ref Mark m = ref _pool[i];
            if (!m.Active) continue;
            m.Age += dt;
            if (m.Age >= m.Lifetime)
            {
                m.Active = false;
                continue;
            }
            m.Position += m.Velocity * dt;
            m.Velocity *= MathF.Exp(-2.2f * dt);
            active++;
        }
        ActiveCount = active;

        if (population == null || active >= MaxMarks) return;
        _spawnAccumulator += dt;
        if (_spawnAccumulator < 0.28f) return;
        _spawnAccumulator = 0f;

        var entities = population.Entities;
        for (int e = 0; e < entities.Count && ActiveCount < MaxMarks; e++)
        {
            PassiveMob mob = entities[e];
            if (mob.Species != MobSpecies.DesertFox || mob.IsDead || mob.DiscontentSeconds <= 0f) continue;
            if (Vector3.DistanceSquared(mob.Position, cameraPosition) > MaxDistanceSq) continue;
            SpawnAbove(mob.Position + Vector3.Up * (mob.EffectiveHeight + 0.18f));
        }
    }

    private void SpawnAbove(Vector3 basePos)
    {
        for (int i = 0; i < MaxMarks; i++)
        {
            if (_pool[i].Active) continue;
            _pool[i] = new Mark
            {
                Position = basePos + new Vector3((NextFloat() - 0.5f) * 0.26f, NextFloat() * 0.08f, (NextFloat() - 0.5f) * 0.26f),
                Velocity = new Vector3((NextFloat() - 0.5f) * 0.14f, 0.42f + NextFloat() * 0.12f, (NextFloat() - 0.5f) * 0.14f),
                Age = 0f,
                Lifetime = 0.85f,
                Size = 0.145f + NextFloat() * 0.025f,
                Roll = (NextFloat() - 0.5f) * 0.28f,
                Active = true,
            };
            ActiveCount++;
            return;
        }
    }

    public void Draw(GraphicsDevice device, Camera camera)
    {
        if (ActiveCount == 0 || _effect == null) return;
        Vector3 camRight = camera.Right;
        Vector3 camUp = Vector3.Cross(camRight, camera.Forward);
        int v = 0;
        for (int i = 0; i < MaxMarks; i++)
        {
            ref Mark m = ref _pool[i];
            if (!m.Active) continue;
            float t = m.Age / m.Lifetime;
            float pulse = 1f + 0.16f * MathF.Sin(t * MathF.PI * 5f);
            float fade = t < 0.15f ? t / 0.15f : t > 0.7f ? (1f - t) / 0.3f : 1f;
            byte alpha = (byte)Math.Clamp(fade * 255f, 0f, 255f);
            Color col = new((byte)238, (byte)36, (byte)42, alpha);
            float c = MathF.Cos(m.Roll), s = MathF.Sin(m.Roll);
            Vector3 right = (camRight * c + camUp * s) * (m.Size * pulse);
            Vector3 up = (camUp * c - camRight * s) * (m.Size * pulse);

            // 4 inward-facing L-shaped corner chevrons forming a classic anger-vein mark.
            EmitCorner(m.Position, right, up, 1f, 1f, col, ref v);
            EmitCorner(m.Position, right, up, -1f, 1f, col, ref v);
            EmitCorner(m.Position, right, up, -1f, -1f, col, ref v);
            EmitCorner(m.Position, right, up, 1f, -1f, col, ref v);
        }
        if (v == 0) return;

        BlendState prevBlend = device.BlendState;
        DepthStencilState prevDepth = device.DepthStencilState;
        RasterizerState prevRaster = device.RasterizerState;
        try
        {
            device.BlendState = BlendState.NonPremultiplied;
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

    private void EmitCorner(Vector3 center, Vector3 right, Vector3 up, float sx, float sy, Color col, ref int v)
    {
        const float inner = 0.24f;
        const float outer = 0.88f;
        const float thick = 0.24f;

        // Horizontal bar curving toward center.
        EmitQuad(center, right, up, sx * inner, sx * outer, sy * inner, sy * (inner + thick), col, ref v);
        // Vertical bar curving toward center.
        EmitQuad(center, right, up, sx * inner, sx * (inner + thick), sy * inner, sy * outer, col, ref v);
    }

    private void EmitQuad(Vector3 center, Vector3 right, Vector3 up, float x0, float x1, float y0, float y1, Color col, ref int v)
    {
        Vector3 p0 = center + right * x0 + up * y0;
        Vector3 p1 = center + right * x1 + up * y0;
        Vector3 p2 = center + right * x1 + up * y1;
        Vector3 p3 = center + right * x0 + up * y1;
        _vertices[v++] = new VertexPositionColor(p0, col);
        _vertices[v++] = new VertexPositionColor(p1, col);
        _vertices[v++] = new VertexPositionColor(p2, col);
        _vertices[v++] = new VertexPositionColor(p0, col);
        _vertices[v++] = new VertexPositionColor(p2, col);
        _vertices[v++] = new VertexPositionColor(p3, col);
    }

    public void Dispose()
    {
        _effect?.Dispose();
    }
}
