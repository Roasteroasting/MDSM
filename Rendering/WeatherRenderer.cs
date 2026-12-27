using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal sealed class WeatherRenderer : IDisposable
{
    internal const int SplashRadius = 10;
    private const float SplashMaxDistSq = 10.5f * 10.5f;
    private const float SplashDuration = 0.22f;
    private const float PixelHalf = 1f / 32f; // 1/16 block wide droplet pixel.
    private const int SnowRadius = 9;
    private const float SnowMaxDistSq = 9.5f * 9.5f;
    internal const int AmbientRadius = 11;
    internal const float AmbientMaxDistSq = 11.5f * 11.5f;
    private const int SurfaceCacheRadius = 12;
    private const int SurfaceCacheStride = SurfaceCacheRadius * 2 + 1;

    private readonly GraphicsDevice _device;
    private readonly BasicEffect _effect;
    private VertexPositionColor[] _vertices = new VertexPositionColor[8192];
    private readonly int[] _surfaceCache = new int[SurfaceCacheStride * SurfaceCacheStride];
    private int _surfaceOriginX, _surfaceOriginZ;
    private World _surfaceWorld;

    internal int LastSplashQuadCount { get; private set; }
    internal int LastSnowFlakeCount { get; private set; }
    internal int LastAmbientParticleCount { get; set; }
    internal int LastCherryPetalCount { get; set; }

    public WeatherRenderer(GraphicsDevice device)
    {
        _device = device;
        _effect = new(device) { VertexColorEnabled = true };
    }

    private void BeginSurfaceCache(World world, int cx, int cz)
    {
        _surfaceWorld = world;
        _surfaceOriginX = cx - SurfaceCacheRadius;
        _surfaceOriginZ = cz - SurfaceCacheRadius;
        Array.Fill(_surfaceCache, int.MinValue);
    }

    internal int CachedSurfaceY(World world, int x, int z)
    {
        if (ReferenceEquals(world, _surfaceWorld))
        {
            int ix = x - _surfaceOriginX;
            int iz = z - _surfaceOriginZ;
            if ((uint)ix < SurfaceCacheStride && (uint)iz < SurfaceCacheStride)
            {
                int slot = iz * SurfaceCacheStride + ix;
                int cached = _surfaceCache[slot];
                if (cached != int.MinValue) return cached;
                int computed = world.SurfaceY(x, z);
                _surfaceCache[slot] = computed;
                return computed;
            }
        }
        return world.SurfaceY(x, z);
    }

    internal static bool TryFindSplashSurface(World world, int x, int z, out float surfaceY, out bool isWater)
        => TryFindSplashSurfaceCore(world, x, z, world.SurfaceY(x, z), out surfaceY, out isWater);

    private bool TryFindSplashSurfaceCached(World world, int x, int z, out float surfaceY, out bool isWater)
        => TryFindSplashSurfaceCore(world, x, z, CachedSurfaceY(world, x, z), out surfaceY, out isWater);

    private static bool TryFindSplashSurfaceCore(World world, int x, int z, int solidY, out float surfaceY, out bool isWater)
    {
        surfaceY = 0f;
        isWater = false;
        if (!world.Contains(x, 0, z) || !world.Weather.RainAt(x, z)) return false;
        if (solidY >= world.MaxY - 1) return false;
        if (solidY >= World.Height - 1)
        {
            if (world.IsInfinite && world.Contains(x, solidY, z))
            {
                surfaceY = solidY + 1.015f;
                return true;
            }
            return false;
        }
        if (!world.TryGetChunkAt(world.OriginX + x, world.OriginZ + z, out var chunk)) return false;

        if (chunk.WaterCount > 0 || chunk.LavaCount > 0)
        {
            int lx = MDSM.Worlds.Streaming.Coordinates.Mod(world.OriginX + x, Chunk.Size);
            int lz = MDSM.Worlds.Streaming.Coordinates.Mod(world.OriginZ + z, Chunk.Size);
            for (int y = World.Height - 1; y > solidY; y--)
            {
                BlockType b = chunk.GetBlock(lx, y, lz);
                if (Water.IsWater(b))
                {
                    surfaceY = y + Water.Height(b) + 0.02f;
                    isWater = true;
                    return true;
                }
                if (Lava.IsLava(b)) return false;
            }
        }
        if (solidY < 0) return false;

        BlockType above = world.GetBlock(x, solidY + 1, z);
        if (above is BlockType.Snow or BlockType.Fire || Lava.IsLava(above) || Water.IsWater(above))
            return false;

        BlockType topBlock = world.GetBlock(x, solidY, z);
        if (IceContent.IsIce(topBlock)) return false;
        BlockShape shape = Blocks.Get(topBlock).Shape;
        if (shape == BlockShape.Cube)
        {
            surfaceY = solidY + 1f + 0.015f;
        }
        else if (shape == BlockShape.Farmland)
        {
            surfaceY = solidY + 15f / 16f + 0.015f;
        }
        else
        {
            Span<BoundingBox> boxes = stackalloc BoundingBox[9];
            int boxCount = world.BlockBoxes(world.GlobalCell(x, solidY, z), boxes);
            if (boxCount <= 0) return false;
            float maxY = boxes[0].Max.Y;
            for (int i = 1; i < boxCount; i++)
                if (boxes[i].Max.Y > maxY) maxY = boxes[i].Max.Y;
            surfaceY = maxY + 0.015f;
        }
        return true;
    }

    private void EnsureCapacity(int needed)
    {
        if (needed <= _vertices.Length) return;
        int next = _vertices.Length;
        while (next < needed) next *= 2;
        Array.Resize(ref _vertices, next);
    }

    internal void AddQuad(ref int count, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        EnsureCapacity(count + 6);
        var va = new VertexPositionColor(a, color);
        var vb = new VertexPositionColor(b, color);
        var vc = new VertexPositionColor(c, color);
        var vd = new VertexPositionColor(d, color);
        _vertices[count++] = va;
        _vertices[count++] = vb;
        _vertices[count++] = vc;
        _vertices[count++] = va;
        _vertices[count++] = vc;
        _vertices[count++] = vd;
    }

    public void Draw(Camera camera, World world, bool rainAtmosphere = true)
    {
        LastSplashQuadCount = 0;
        LastSnowFlakeCount = 0;
        LastAmbientParticleCount = 0;
        LastCherryPetalCount = 0;
        if (camera.Position.Y < -16f) return;
        SeasonProfile season = world.Time.ActiveSeason;
        if (!world.Weather.Active && (camera.Underwater || camera.InLava)) return;

        int count = 0;
        int cx = (int)MathF.Floor(camera.Position.X);
        int cz = (int)MathF.Floor(camera.Position.Z);
        BeginSurfaceCache(world, cx, cz);

        float time = (float)(world.Weather.MotionSeconds % 100000);
        var atmo = WorldAtmosphere.Evaluate(world.Time, rainAtmosphere);
        if (world.Weather.Active)
        {
            // Falling raindrop streak loop using global coordinates so patterns never jump on origin rebase.
            for (int z = cz - 8; z <= cz + 8; z++)
            for (int x = cx - 8; x <= cx + 8; x++)
            {
                if (!world.Contains(x, 0, z) || !world.Weather.RainAt(x, z)) continue;
                long gxRain = world.OriginX + x;
                long gzRain = world.OriginZ + z;
                uint hash = unchecked((uint)(gxRain * 73856093L ^ gzRain * 19349663L));
                float y = camera.Position.Y + 7 - ((time * 18 + (hash % 997) / 71f) % 14);
                if (y <= CachedSurfaceY(world, x, z) + 1) continue;
                Vector3 center = new(x + .5f, y, z + .5f);
                Vector3 r = camera.Right * .012f, h = Vector3.Up * .5f;
                Color color = new(135, 171, 210, 130);
                AddQuad(ref count, center - r - h, center + r - h, center + r + h, center - r + h, color);
            }

            // Natural wind-drifting, fluttering snowflakes with varied size/speed and drifted-cell roof suppression.
            if (!camera.Underwater && !camera.InLava)
            {
                Vector3 snowRight = camera.Right;
                Vector3 snowUp = Vector3.Cross(snowRight, camera.Forward);
                if (snowUp.LengthSquared() > 1e-6f) snowUp.Normalize();
                else snowUp = Vector3.Up;
                float snowLight = 0.38f + 0.62f * atmo.DaylightRatio;
                byte sr = (byte)Math.Clamp((int)(232 * snowLight), 0, 255);
                byte sg = (byte)Math.Clamp((int)(240 * snowLight), 0, 255);
                byte sb = (byte)Math.Clamp((int)(252 * snowLight), 0, 255);
                float camX = camera.Position.X, camY = camera.Position.Y, camZ = camera.Position.Z;

                for (int z = cz - SnowRadius; z <= cz + SnowRadius; z++)
                for (int x = cx - SnowRadius; x <= cx + SnowRadius; x++)
                {
                    float bdx = x + 0.5f - camX;
                    float bdz = z + 0.5f - camZ;
                    if (bdx * bdx + bdz * bdz > (SnowRadius + 2f) * (SnowRadius + 2f)) continue;
                    long gx = world.OriginX + x;
                    long gz = world.OriginZ + z;

                    for (int layer = 0; layer < 2; layer++)
                    {
                        uint h = unchecked((uint)(gx * 374761393L + gz * 668265263L + layer * 1442695041L));
                        h = (h ^ (h >> 13)) * 1274126177u;
                        h ^= h >> 16;

                        float fallSpeed = 1.15f + (h & 255) / 255f * 0.85f;
                        float yOffset = ((h >> 8) & 1023) / 1024f * 14f;
                        float fallPhase = (time * fallSpeed + yOffset) % 14f;
                        float fy = camY + 7f - fallPhase;

                        float swayFreq = 1.1f + ((h >> 18) & 31) / 31f * 0.9f;
                        float swayPhase = ((h >> 23) & 63) / 63f * MathHelper.TwoPi;
                        float jitterX = ((h >> 4) & 15) / 15f - 0.5f;
                        float jitterZ = ((h >> 12) & 15) / 15f - 0.5f;

                        float driftX = (fallPhase - 7f) * 0.28f;
                        float driftZ = (fallPhase - 7f) * 0.16f;
                        float swayX = MathF.Sin(time * swayFreq + swayPhase) * 0.28f + MathF.Sin(time * (swayFreq * 1.9f) + swayPhase * 1.7f) * 0.08f;
                        float swayZ = MathF.Cos(time * (swayFreq * 0.85f) + swayPhase * 1.3f) * 0.24f;

                        float fx = x + 0.5f + jitterX * 0.65f + driftX + swayX;
                        float fz = z + 0.5f + jitterZ * 0.65f + driftZ + swayZ;
                        float ddx = fx - camX, ddz = fz - camZ;
                        float distSq = ddx * ddx + ddz * ddz;
                        if (distSq > SnowMaxDistSq) continue;

                        int fxCell = (int)MathF.Floor(fx);
                        int fzCell = (int)MathF.Floor(fz);
                        if (!world.Contains(fxCell, 0, fzCell) || !world.Weather.SnowAt(fxCell, fzCell)) continue;
                        if (fy <= CachedSurfaceY(world, fxCell, fzCell) + 1.02f) continue;

                        float halfSize = 0.042f + ((h >> 26) & 63) / 63f * 0.036f;
                        float distFade = 1f - Math.Clamp((MathF.Sqrt(distSq) - 6.0f) / 3.5f, 0f, 1f);
                        byte alpha = (byte)Math.Clamp((int)((165f + ((h >> 20) & 7) * 9f) * distFade), 0, 255);
                        if (alpha < 12) continue;

                        Vector3 center = new(fx, fy, fz);
                        Vector3 rx = snowRight * halfSize, ry = snowUp * halfSize;
                        Color flakeColor = new(sr, sg, sb, alpha);
                        AddQuad(ref count, center - rx - ry, center + rx - ry, center + rx + ry, center - rx + ry, flakeColor);
                        LastSnowFlakeCount++;
                    }
                }
            }

            float rainEffect = atmo.RainEffect;
            if (rainAtmosphere && rainEffect > 0.05f && !camera.Underwater && !camera.InLava)
            {
                float lightScale = 0.28f + 0.72f * atmo.DaylightRatio;
                Vector3 right = camera.Right;
                Vector3 up = Vector3.Up;
                float camX = camera.Position.X, camY = camera.Position.Y, camZ = camera.Position.Z;

                for (int z = cz - SplashRadius; z <= cz + SplashRadius; z++)
                for (int x = cx - SplashRadius; x <= cx + SplashRadius; x++)
                {
                    float dx = x + 0.5f - camX;
                    float dz = z + 0.5f - camZ;
                    float distSq = dx * dx + dz * dz;
                    if (distSq > SplashMaxDistSq) continue;
                    if (!TryFindSplashSurfaceCached(world, x, z, out float sy, out bool isWater)) continue;
                    if (MathF.Abs(sy - camY) > 10f) continue;

                    long gx = world.OriginX + x;
                    long gz = world.OriginZ + z;
                    uint h = unchecked((uint)(gx * 374761393L + gz * 668265263L));
                    h = (h ^ (h >> 13)) * 1274126177u;
                    h ^= h >> 16;

                    float period = 0.55f + (h & 255) / 255f * 0.35f;
                    float offset = ((h >> 8) & 1023) / 1024f * period;
                    float cycle = (time + offset) % period;
                    if (cycle >= SplashDuration) continue;

                    float phase = cycle / SplashDuration;
                    uint cycleIdx = (uint)Math.Max(0, (int)MathF.Floor((time + offset) / period));
                    uint ch = unchecked(h ^ (cycleIdx * 2246822519u));
                    float ox = (2 + (ch % 12)) / 16f;
                    float oz = (2 + ((ch >> 4) % 12)) / 16f;
                    float distFade = 1f - Math.Clamp((MathF.Sqrt(distSq) - 5.5f) / 5.0f, 0f, 1f);
                    float alpha = (1f - phase) * rainEffect * distFade;
                    if (alpha <= 0.02f) continue;

                    int rCol = Math.Clamp((int)(168 * lightScale), 0, 255);
                    int gCol = Math.Clamp((int)(192 * lightScale), 0, 255);
                    int bCol = Math.Clamp((int)(218 * lightScale), 0, 255);
                    byte aCol = (byte)Math.Clamp((int)(alpha * 175f), 0, 255);
                    Color splashColor = new((byte)rCol, (byte)gCol, (byte)bCol, aCol);

                    Vector3 basePos = new(x + ox, sy, z + oz);
                    if (isWater)
                    {
                        float ringRadius = (1 + (int)(phase * 3f)) / 16f;
                        const float thick = 1f / 16f;
                        float x0 = basePos.X - ringRadius, x1 = basePos.X + ringRadius;
                        float z0 = basePos.Z - ringRadius, z1 = basePos.Z + ringRadius;
                        float ry = sy + 0.005f;
                        AddQuad(ref count, new(x0, ry, z0), new(x1, ry, z0), new(x1, ry, z0 + thick), new(x0, ry, z0 + thick), splashColor);
                        AddQuad(ref count, new(x0, ry, z1 - thick), new(x1, ry, z1 - thick), new(x1, ry, z1), new(x0, ry, z1), splashColor);
                        AddQuad(ref count, new(x0, ry, z0 + thick), new(x0 + thick, ry, z0 + thick), new(x0 + thick, ry, z1 - thick), new(x0, ry, z1 - thick), splashColor);
                        AddQuad(ref count, new(x1 - thick, ry, z0 + thick), new(x1, ry, z0 + thick), new(x1, ry, z1 - thick), new(x1 - thick, ry, z1 - thick), splashColor);
                        LastSplashQuadCount += 4;

                        float dy = 0.24f * phase - 0.30f * phase * phase;
                        float dr = 0.11f * phase;
                        for (int d = 0; d < 2; d++)
                        {
                            float ang = ((ch >> (8 + d * 4)) & 15) * (MathHelper.TwoPi / 16f);
                            Vector3 dropCenter = new(basePos.X + MathF.Cos(ang) * dr, sy + 0.03f + dy, basePos.Z + MathF.Sin(ang) * dr);
                            Vector3 rx = right * PixelHalf, ryOff = up * PixelHalf;
                            AddQuad(ref count, dropCenter - rx - ryOff, dropCenter + rx - ryOff, dropCenter + rx + ryOff, dropCenter - rx + ryOff, splashColor);
                            LastSplashQuadCount++;
                        }
                    }
                    else
                    {
                        float dy = 0.28f * phase - 0.34f * phase * phase;
                        float dr = 0.14f * phase;
                        for (int d = 0; d < 3; d++)
                        {
                            float ang = ((ch >> (8 + d * 4)) & 15) * (MathHelper.TwoPi / 16f);
                            Vector3 dropCenter = new(basePos.X + MathF.Cos(ang) * dr, sy + 0.03f + dy, basePos.Z + MathF.Sin(ang) * dr);
                            Vector3 rx = right * PixelHalf, ryOff = up * PixelHalf;
                            AddQuad(ref count, dropCenter - rx - ryOff, dropCenter + rx - ryOff, dropCenter + rx + ryOff, dropCenter - rx + ryOff, splashColor);
                            LastSplashQuadCount++;
                        }
                    }
                }
            }
        }

        if (!camera.Underwater && !camera.InLava)
            SeasonalAmbientRenderer.Emit(this, ref count, camera, world, season, in atmo, cx, cz, time);

        _surfaceWorld = null;
        if (count == 0) return;

        BlendState prevBlend = _device.BlendState;
        DepthStencilState prevDepth = _device.DepthStencilState;
        RasterizerState prevRaster = _device.RasterizerState;
        try
        {
            _device.BlendState = BlendState.NonPremultiplied;
            _device.DepthStencilState = DepthStencilState.DepthRead;
            _device.RasterizerState = RasterizerState.CullNone;
            _effect.World = Matrix.Identity;
            _effect.View = camera.View;
            _effect.Projection = camera.Projection(_device.Viewport.AspectRatio);
            UnderwaterView.Fog(_effect, camera, in atmo);
            foreach (var pass in _effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawUserPrimitives(PrimitiveType.TriangleList, _vertices, 0, count / 3);
            }
        }
        finally
        {
            _device.BlendState = prevBlend;
            _device.DepthStencilState = prevDepth;
            _device.RasterizerState = prevRaster;
        }
    }

    public void Dispose() => _effect.Dispose();
}
