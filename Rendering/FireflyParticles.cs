using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

/// <summary>
/// Allocation-free ambient firefly pool for Willow Fen marsh water and grass at dusk/night.
/// Uses HDR vertex brightness (&gt; 1.22 bloom threshold) so fireflies catch PostProcess bloom cleanly.
/// </summary>
internal sealed class FireflyParticles : IDisposable
{
    public const int MaxFireflies = 24;
    private const float SpawnRadius = 22f;
    private const float MaxDistanceSq = 28f * 28f;

    private struct Firefly
    {
        public Vector3 Position;
        public Vector3 Anchor;
        public float Phase;
        public float Speed;
        public float Age;
        public float Lifetime;
        public bool Active;
    }

    private readonly Firefly[] _pool = new Firefly[MaxFireflies];
    private readonly VertexPositionColor[] _vertices = new VertexPositionColor[MaxFireflies * 6];
    private readonly BasicEffect _effect;
    private uint _rng = 0xF1EF1E5;
    private float _spawnTimer;
    private long _lastOriginX = long.MinValue, _lastOriginZ;
    public int ActiveCount { get; private set; }

    public FireflyParticles(GraphicsDevice device)
    {
        _effect = new BasicEffect(device)
        {
            World = Matrix.Identity,
            VertexColorEnabled = true,
            TextureEnabled = false,
            LightingEnabled = false,
            FogEnabled = false,
            // Drive HDR values gently above the 1.22 bloom threshold when post-processing is enabled.
            DiffuseColor = new Vector3(1.55f, 1.68f, 0.50f),
        };
    }

    // Parameterless/CPU-only constructor for allocation-free unit tests.
    internal FireflyParticles() { }

    private float NextFloat()
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return (_rng & 0xFFFFFF) / 16777216f;
    }

    public void Clear()
    {
        for (int i = 0; i < MaxFireflies; i++) _pool[i].Active = false;
        ActiveCount = 0;
        _spawnTimer = 0f;
        _lastOriginX = long.MinValue;
    }

    internal void Reframe(Vector3 delta)
    {
        for (int i = 0; i < MaxFireflies; i++)
        {
            if (!_pool[i].Active) continue;
            _pool[i].Position += delta;
            _pool[i].Anchor += delta;
        }
    }

    public void Update(float elapsed, World world, Vector3 cameraPosition)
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
        bool duskOrNight = world != null && world.Time.SunlightLevel <= 8;

        int active = 0;
        for (int i = 0; i < MaxFireflies; i++)
        {
            ref Firefly f = ref _pool[i];
            if (!f.Active) continue;
            f.Age += dt;
            if (f.Age >= f.Lifetime || !duskOrNight || Vector3.DistanceSquared(f.Position, cameraPosition) > MaxDistanceSq)
            {
                f.Active = false;
                continue;
            }
            float t = f.Age * f.Speed + f.Phase;
            f.Position.X = f.Anchor.X + MathF.Sin(t * 0.85f) * 0.75f + MathF.Cos(t * 0.41f) * 0.35f;
            f.Position.Y = f.Anchor.Y + MathF.Sin(t * 1.45f) * 0.32f + 0.18f * MathF.Cos(t * 0.63f);
            f.Position.Z = f.Anchor.Z + MathF.Cos(t * 0.77f) * 0.75f + MathF.Sin(t * 0.39f) * 0.35f;
            active++;
        }
        ActiveCount = active;

        if (!duskOrNight || world == null || active >= MaxFireflies) return;
        _spawnTimer -= dt;
        if (_spawnTimer > 0f) return;
        _spawnTimer = 0.22f;

        for (int attempt = 0; attempt < 2 && ActiveCount < MaxFireflies; attempt++)
        {
            float dx = (NextFloat() * 2f - 1f) * SpawnRadius;
            float dz = (NextFloat() * 2f - 1f) * SpawnRadius;
            int x = (int)MathF.Floor(cameraPosition.X + dx);
            int z = (int)MathF.Floor(cameraPosition.Z + dz);
            if (!world.Contains(x, 1, z)) continue;
            Point3 g = world.GlobalCell(x, 64, z);
            if (world.Climate.At(g.X, g.Z) != Biome.WillowFen) continue;
            int surfY = world.SurfaceY(x, z);
            if (surfY < 1 || surfY >= World.Height - 4) continue;
            // Must be genuinely outdoors (open sky) and not submerged.
            byte packed = world.Lighting.PackedForRendering(new Vector3(x + 0.5f, surfY + 1.5f, z + 0.5f));
            if ((packed >> 4) < 12) continue;

            BlockType top = world.GetBlock(x, surfY, z);
            bool valid = top == BlockType.Grass || Water.IsWater(top) || Water.IsWater(world.GetBlock(x, surfY + 1, z));
            if (!valid) continue;

            for (int i = 0; i < MaxFireflies; i++)
            {
                if (_pool[i].Active) continue;
                float ay = surfY + 1.35f + NextFloat() * 1.4f;
                _pool[i] = new Firefly
                {
                    Anchor = new Vector3(x + NextFloat(), ay, z + NextFloat()),
                    Position = new Vector3(x + 0.5f, ay, z + 0.5f),
                    Phase = NextFloat() * MathHelper.TwoPi,
                    Speed = 0.9f + NextFloat() * 0.9f,
                    Age = 0f,
                    Lifetime = 4.5f + NextFloat() * 5.0f,
                    Active = true,
                };
                ActiveCount++;
                break;
            }
        }
    }

    public void Draw(GraphicsDevice device, Camera camera)
    {
        if (ActiveCount == 0 || _effect == null) return;
        Vector3 right = camera.Right;
        Vector3 up = Vector3.Cross(right, camera.Forward);
        if (up.LengthSquared() > 1e-6f) up.Normalize(); else up = Vector3.Up;
        int v = 0;

        for (int i = 0; i < MaxFireflies; i++)
        {
            ref readonly Firefly f = ref _pool[i];
            if (!f.Active) continue;
            float lifeFade = MathF.Sin(Math.Clamp(f.Age / f.Lifetime, 0f, 1f) * MathF.PI);
            float pulse = 0.38f + 0.62f * (0.5f + 0.5f * MathF.Sin(f.Age * 3.1f + f.Phase));
            float alpha = Math.Clamp(lifeFade * pulse, 0f, 1f);
            if (alpha < 0.04f) continue;

            float half = 0.040f * (0.72f + 0.32f * pulse);
            Vector3 r = right * half;
            Vector3 u = up * half;
            Vector3 p = f.Position;
            Color c = new Color((byte)255, (byte)255, (byte)195, (byte)(alpha * 255f));
            _vertices[v++] = new VertexPositionColor(p - r - u, c);
            _vertices[v++] = new VertexPositionColor(p - r + u, c);
            _vertices[v++] = new VertexPositionColor(p + r + u, c);
            _vertices[v++] = new VertexPositionColor(p - r - u, c);
            _vertices[v++] = new VertexPositionColor(p + r + u, c);
            _vertices[v++] = new VertexPositionColor(p + r - u, c);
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
            _effect.CurrentTechnique.Passes[0].Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, _vertices, 0, v / 3);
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
