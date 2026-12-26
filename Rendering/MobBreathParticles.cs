using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal sealed class MobBreathParticles : IDisposable
{
    private const int MaxPuffs = 256;
    private const float MaxDistanceSq = 28f * 28f;
    private const float ExhaleInterval = 3.4f;

    private struct Puff
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public float Age;
        public float Lifetime;
        public float Size;
        public float PeakAlpha;
    }

    private readonly Puff[] _puffs = new Puff[MaxPuffs];
    private readonly VertexPositionColor[] _vertices = new VertexPositionColor[MaxPuffs * 6];
    private readonly Dictionary<uint, float> _timers = new();
    private readonly HashSet<uint> _seenSeeds = new();
    private readonly List<uint> _deadSeeds = new();
    private readonly BasicEffect _effect;
    private readonly Random _rng = new(0xB4EA74);
    private int _count;
    private long _lastOriginX = long.MinValue, _lastOriginZ;

    public int ActiveCount => _count;

    public MobBreathParticles(GraphicsDevice device)
    {
        _effect = new BasicEffect(device)
        {
            World = Matrix.Identity,
            VertexColorEnabled = true,
            TextureEnabled = false,
            LightingEnabled = false,
            FogEnabled = true,
        };
    }

    public static bool IsColdBreathEnvironment(World world, Vector3 position)
    {
        if (world == null) return false;
        if (world.Seasons.Winter) return true;
        Point3 cell = world.GlobalCell(position);
        return Climate.IsColdBreathBiome(world.Climate.At(cell.X, cell.Z), cell.Y);
    }

    public static bool CanEmitBreath(PassiveMob mob, World world)
    {
        if (mob == null || mob.IsDead || world == null) return false;
        if (mob.Species is MobSpecies.Zombie or MobSpecies.Skeleton or MobSpecies.Spider or MobSpecies.MarshFrog or MobSpecies.Slime)
            return false;
        if (!IsColdBreathEnvironment(world, mob.Position)) return false;

        Vector3 headPos = mob.Position + Vector3.Up * (mob.Definition.Height * 0.72f);
        Point3 headCell = world.GlobalCell(headPos);
        if (Water.IsWater(world.GetBlock(headCell.X, headCell.Y, headCell.Z))) return false;
        return true;
    }

    public void Clear()
    {
        _count = 0;
        _timers.Clear();
        _seenSeeds.Clear();
        _deadSeeds.Clear();
        _lastOriginX = long.MinValue;
    }

    internal void Reframe(Vector3 delta)
    {
        for (int i = 0; i < _count; i++)
            _puffs[i].Position += delta;
    }

    public void Update(float elapsed, World world, Vector3 cameraPosition, PassiveMobPopulation passive, HostilePopulation hostiles)
    {
        if (!float.IsFinite(elapsed) || elapsed <= 0f) return;
        float dt = Math.Min(elapsed, 0.1f);
        if (world != null)
        {
            if (_lastOriginX != long.MinValue && (_lastOriginX != world.OriginX || _lastOriginZ != world.OriginZ))
                Reframe(new Vector3(_lastOriginX - world.OriginX, 0f, _lastOriginZ - world.OriginZ));
            _lastOriginX = world.OriginX;
            _lastOriginZ = world.OriginZ;
        }

        // Advance active puffs and compact expired entries.
        for (int i = _count - 1; i >= 0; i--)
        {
            ref Puff p = ref _puffs[i];
            p.Age += dt;
            if (p.Age >= p.Lifetime)
            {
                _puffs[i] = _puffs[--_count];
                continue;
            }
            p.Position += p.Velocity * dt;
            p.Velocity *= MathF.Exp(-1.6f * dt);
            p.Velocity.Y += 0.22f * dt; // Warm vapor gently rises in cold air.
        }

        if (world == null) return;

        _seenSeeds.Clear();
        if (passive != null)
        {
            for (int i = 0; i < passive.Entities.Count; i++)
                TickMob(passive.Entities[i], dt, world, cameraPosition);
        }
        if (hostiles != null)
        {
            for (int i = 0; i < hostiles.Entities.Count; i++)
                TickMob(hostiles.Entities[i], dt, world, cameraPosition);
        }

        if (_timers.Count > _seenSeeds.Count)
        {
            _deadSeeds.Clear();
            foreach (uint key in _timers.Keys)
                if (!_seenSeeds.Contains(key)) _deadSeeds.Add(key);
            for (int i = 0; i < _deadSeeds.Count; i++)
                _timers.Remove(_deadSeeds[i]);
        }
    }

    private void TickMob(PassiveMob mob, float dt, World world, Vector3 cameraPosition)
    {
        if (mob == null || mob.IsDead) return;
        if (mob.Species is MobSpecies.Zombie or MobSpecies.Skeleton or MobSpecies.Spider or MobSpecies.MarshFrog or MobSpecies.Slime)
            return;
        if (Vector3.DistanceSquared(mob.Position, cameraPosition) > MaxDistanceSq) return;
        if (!CanEmitBreath(mob, world)) return;

        uint key = mob.AnimSeed;
        _seenSeeds.Add(key);
        if (!_timers.TryGetValue(key, out float remaining))
        {
            // Stagger initial exhale phase across mobs so herds don't puff in unison.
            remaining = 0.35f + ((key & 0xFF) / 255f) * 1.4f;
        }

        remaining -= dt;
        if (remaining <= 0f)
        {
            EmitBurst(mob);
            remaining = ExhaleInterval + ((key >> 8) & 0xFF) / 255f * 1.1f;
        }
        _timers[key] = remaining;
    }

    private void EmitBurst(PassiveMob mob)
    {
        if (!PassiveMobModels.TryGetSnoutWorldPosition(mob, out Vector3 snout, out Vector3 forward))
            return;

        int burst = mob.Species == MobSpecies.Chicken ? 1 : 2;
        float sizeScale = mob.Baby ? 0.55f : (mob.Species == MobSpecies.Cow ? 0.90f : mob.Species == MobSpecies.Chicken ? 0.50f : 0.75f);

        for (int i = 0; i < burst && _count < MaxPuffs; i++)
        {
            float jitterX = (_rng.NextSingle() - 0.5f) * 0.05f;
            float jitterY = (_rng.NextSingle() - 0.5f) * 0.04f;
            float jitterZ = (_rng.NextSingle() - 0.5f) * 0.05f;
            float speed = (0.24f + i * 0.12f) * (0.85f + _rng.NextSingle() * 0.25f);

            _puffs[_count++] = new Puff
            {
                Position = snout + forward * (0.04f + i * 0.05f) + new Vector3(jitterX, jitterY, jitterZ),
                Velocity = forward * speed + new Vector3(jitterX * 1.2f, 0.22f + _rng.NextSingle() * 0.14f, jitterZ * 1.2f),
                Age = 0f,
                Lifetime = 0.85f + _rng.NextSingle() * 0.35f,
                Size = (0.040f + i * 0.012f) * sizeScale,
                PeakAlpha = 0.34f - i * 0.05f,
            };
        }
    }

    public void Draw(GraphicsDevice device, Camera camera, in WorldAtmosphere atmo)
    {
        if (_count == 0) return;

        Vector3 right = camera.Right;
        Vector3 up = Vector3.Normalize(Vector3.Cross(right, camera.Forward));
        int vertCount = 0;

        for (int i = 0; i < _count; i++)
        {
            ref readonly Puff p = ref _puffs[i];
            float u = p.Age / p.Lifetime;
            float alpha = p.PeakAlpha * MathF.Sin(u * MathF.PI) * (1f - u * 0.3f);
            if (alpha <= 0.01f) continue;

            float half = p.Size * (0.70f + u * 0.90f);
            Vector3 rx = right * half;
            Vector3 uy = up * half;

            // Delicate wispy winter vapor tint.
            var color = new Color((byte)228, (byte)240, (byte)252, (byte)Math.Clamp(alpha * 255f, 0f, 255f));
            Vector3 bl = p.Position - rx - uy;
            Vector3 br = p.Position + rx - uy;
            Vector3 tr = p.Position + rx + uy;
            Vector3 tl = p.Position - rx + uy;

            _vertices[vertCount++] = new VertexPositionColor(bl, color);
            _vertices[vertCount++] = new VertexPositionColor(tl, color);
            _vertices[vertCount++] = new VertexPositionColor(tr, color);
            _vertices[vertCount++] = new VertexPositionColor(bl, color);
            _vertices[vertCount++] = new VertexPositionColor(tr, color);
            _vertices[vertCount++] = new VertexPositionColor(br, color);
        }

        if (vertCount == 0) return;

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
            UnderwaterView.Fog(_effect, camera, in atmo);

            foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawUserPrimitives(PrimitiveType.TriangleList, _vertices, 0, vertCount / 3);
            }
        }
        finally
        {
            device.BlendState = prevBlend;
            device.DepthStencilState = prevDepth;
            device.RasterizerState = prevRaster;
        }
    }

    public void Dispose() => _effect.Dispose();
}
