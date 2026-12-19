using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal sealed class WeatherRenderer : IDisposable
{
    private const int SplashRadius = 10;
    private const float SplashMaxDistSq = 10.5f * 10.5f;
    private const float SplashDuration = 0.22f;
    private const float PixelHalf = 1f / 32f; // 1/16 block wide droplet pixel.
    private const int SnowRadius = 9;
    private const float SnowMaxDistSq = 9.5f * 9.5f;
    private const int AmbientRadius = 11;
    private const float AmbientMaxDistSq = 11.5f * 11.5f;

    private readonly GraphicsDevice _device;
    private readonly BasicEffect _effect;
    private VertexPositionColor[] _vertices = new VertexPositionColor[8192];
    internal int LastSplashQuadCount { get; private set; }
    internal int LastSnowFlakeCount { get; private set; }
    internal int LastAmbientParticleCount { get; private set; }
    internal int LastCherryPetalCount { get; private set; }

    public WeatherRenderer(GraphicsDevice device)
    {
        _device = device;
        _effect = new(device) { VertexColorEnabled = true };
    }

    internal static bool TryFindSplashSurface(World world, int x, int z, out float surfaceY, out bool isWater)
    {
        surfaceY = 0f;
        isWater = false;
        if (!world.Contains(x, 0, z) || !world.Weather.RainAt(x, z)) return false;
        int solidY = world.SurfaceY(x, z);
        if (solidY >= World.Height - 1) return false;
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

    private void AddQuad(ref int count, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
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
        SeasonProfile season = world.Time.ActiveSeason;
        if (!world.Weather.Active && (camera.Underwater || camera.InLava)) return;

        int count = 0;
        int cx = (int)MathF.Floor(camera.Position.X);
        int cz = (int)MathF.Floor(camera.Position.Z);
        float time = (float)(world.Weather.MotionSeconds % 100000);
        var atmo = WorldAtmosphere.Evaluate(world.Time, rainAtmosphere);
        if (world.Weather.Active)
        {
        // Existing falling raindrop streak loop kept identical for temperate rain.
        for (int z = cz - 8; z <= cz + 8; z++)
        for (int x = cx - 8; x <= cx + 8; x++)
        {
            if (!world.Contains(x, 0, z) || !world.Weather.RainAt(x, z)) continue;
            uint hash = unchecked((uint)(x * 73856093 ^ z * 19349663));
            float y = camera.Position.Y + 7 - ((time * 18 + (hash % 997) / 71f) % 14);
            if (y <= world.SurfaceY(x, z) + 1) continue;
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
                    if (fy <= world.SurfaceY(fxCell, fzCell) + 1.02f) continue;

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
                if (!TryFindSplashSurface(world, x, z, out float sy, out bool isWater)) continue;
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
            EmitAmbientSeasonal(ref count, camera, world, season, in atmo, cx, cz, time);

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

    private void EmitAmbientSeasonal(ref int count, Camera camera, World world, SeasonProfile season, in WorldAtmosphere atmo, int cx, int cz, float time)
    {
        Vector3 right = camera.Right;
        Vector3 up = Vector3.Cross(right, camera.Forward);
        if (up.LengthSquared() > 1e-6f) up.Normalize();
        else up = Vector3.Up;

        float camX = camera.Position.X, camY = camera.Position.Y, camZ = camera.Position.Z;
        float lightScale = 0.40f + 0.60f * atmo.DaylightRatio;

        for (int z = cz - AmbientRadius; z <= cz + AmbientRadius; z++)
        for (int x = cx - AmbientRadius; x <= cx + AmbientRadius; x++)
        {
            float bdx = x + 0.5f - camX;
            float bdz = z + 0.5f - camZ;
            if (bdx * bdx + bdz * bdz > (AmbientRadius + 2f) * (AmbientRadius + 2f)) continue;
            if (!world.Contains(x, 0, z)) continue;

            long gx = world.OriginX + x;
            long gz = world.OriginZ + z;
            uint h = unchecked((uint)(gx * 374761393L + gz * 668265263L + (int)season * 1442695041L));
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;

            if (season != SeasonProfile.NuclearWinter)
            {
                int canopyY = world.SurfaceY(x, z);
                if (canopyY >= 1 && canopyY < World.Height && CherryContent.IsLeaves(world.GetBlock(x, canopyY, z)))
                {
                    uint ch = unchecked((uint)(gx * 668265263L + gz * 2246822519L + 0x43485259u));
                    ch = (ch ^ (ch >> 13)) * 1274126177u;
                    ch ^= ch >> 16;
                    for (int layer = 0; layer < 2; layer++)
                    {
                        uint lh = unchecked(ch ^ (uint)(layer * 1442695041u));
                        if (layer == 0 ? (lh % 5 == 0) : ((lh & 1) != 0)) continue;
                        float fallSpeed = 0.38f + ((lh >> 4) & 31) / 31f * 0.34f;
                        float dropSpan = 7.5f;
                        float yOff = ((lh >> 9) & 1023) / 1024f * dropSpan;
                        float drop = (time * fallSpeed + yOff) % dropSpan;
                        float fy = canopyY + 0.05f - drop;
                        if (MathF.Abs(fy - camY) > 12f) continue;
                        float swayP = ((lh >> 19) & 63) / 63f * MathHelper.TwoPi;
                        float fx = x + 0.5f + MathF.Sin(time * 1.15f + swayP) * 0.58f + drop * 0.18f;
                        float fz = z + 0.5f + MathF.Cos(time * 0.92f + swayP * 1.4f) * 0.48f + drop * 0.08f;
                        float dx = fx - camX, dy = fy - camY, dz = fz - camZ;
                        float distSq = dx * dx + dz * dz;
                        if (distSq > AmbientMaxDistSq) continue;
                        int px = (int)MathF.Floor(fx), py = (int)MathF.Floor(fy), pz = (int)MathF.Floor(fz);
                        if (!IsCanopyLeafAir(world, px, py, pz, fy)) continue;
                        float dist3 = MathF.Sqrt(distSq + dy * dy);
                        float nearFade = Math.Clamp((dist3 - 1.5f) / 1.8f, 0f, 1f);
                        float fade = (1f - Math.Clamp((MathF.Sqrt(distSq) - 7.5f) / 4.0f, 0f, 1f)) * nearFade;
                        byte pa = (byte)Math.Clamp((int)(218 * fade), 0, 255);
                        if (pa < 12) continue;
                        Color petalBase = ((lh >> 25) % 3) switch
                        {
                            0 => new Color(252, 184, 212),
                            1 => new Color(255, 214, 232),
                            _ => new Color(255, 244, 248)
                        };
                        Color col = new(
                            (byte)Math.Clamp((int)(petalBase.R * lightScale), 0, 255),
                            (byte)Math.Clamp((int)(petalBase.G * lightScale), 0, 255),
                            (byte)Math.Clamp((int)(petalBase.B * lightScale), 0, 255), pa);
                        Vector3 center = new(fx, fy, fz);
                        float tilt = MathF.Sin(time * 2.1f + swayP) * 0.40f;
                        Vector3 rx = right * 0.048f + up * (0.016f * tilt);
                        Vector3 ry = up * 0.030f - right * (0.010f * tilt);
                        AddQuad(ref count, center - rx - ry, center + rx - ry, center + rx + ry, center - rx + ry, col);
                        LastAmbientParticleCount++;
                        LastCherryPetalCount++;
                    }
                }
            }

            if (season == SeasonProfile.Spring)
            {
                if ((h & 7) > 2) continue;
                bool isPetal = ((h >> 3) & 3) == 0;
                float fallSpeed = isPetal ? 0.52f + ((h >> 5) & 31) / 31f * 0.25f : 0.14f + ((h >> 5) & 31) / 31f * 0.14f;
                float span = isPetal ? 10f : 8f;
                float yOff = ((h >> 10) & 1023) / 1024f * span;
                float phase = (time * fallSpeed + yOff) % span;
                float fy = camY + (isPetal ? 5f : 4f) - phase;
                float swayP = ((h >> 20) & 63) / 63f * MathHelper.TwoPi;
                float fx = x + 0.5f + MathF.Sin(time * (isPetal ? 1.2f : 0.65f) + swayP) * 0.65f + (phase - span * 0.5f) * 0.20f;
                float fz = z + 0.5f + MathF.Cos(time * 0.85f + swayP * 1.4f) * 0.55f + (phase - span * 0.5f) * 0.10f;
                float dx = fx - camX, dy = fy - camY, dz = fz - camZ;
                float distSq = dx * dx + dz * dz;
                if (distSq > AmbientMaxDistSq) continue;
                int px = (int)MathF.Floor(fx), py = (int)MathF.Floor(fy), pz = (int)MathF.Floor(fz);
                if (!IsOpenAirAboveSurface(world, px, py, pz, fy)) continue;
                float dist3 = MathF.Sqrt(distSq + dy * dy);
                float nearFade = Math.Clamp((dist3 - 1.5f) / 1.8f, 0f, 1f);
                float fade = (1f - Math.Clamp((MathF.Sqrt(distSq) - 7.5f) / 4.0f, 0f, 1f)) * nearFade;
                Color col;
                float hw, hh;
                if (isPetal)
                {
                    bool white = ((h >> 26) & 1) == 0;
                    byte pr = (byte)Math.Clamp((int)((white ? 248 : 244) * lightScale), 0, 255);
                    byte pg = (byte)Math.Clamp((int)((white ? 242 : 186) * lightScale), 0, 255);
                    byte pb = (byte)Math.Clamp((int)((white ? 244 : 206) * lightScale), 0, 255);
                    byte pa = (byte)Math.Clamp((int)(190 * fade), 0, 255);
                    if (pa < 12) continue;
                    col = new(pr, pg, pb, pa);
                    hw = 0.044f; hh = 0.028f;
                }
                else
                {
                    byte pa = (byte)Math.Clamp((int)((95 + 50 * MathF.Sin(time * 2.2f + swayP)) * fade), 0, 255);
                    if (pa < 12) continue;
                    col = new((byte)Math.Clamp((int)(246 * lightScale), 0, 255), (byte)Math.Clamp((int)(238 * lightScale), 0, 255), (byte)Math.Clamp((int)(172 * lightScale), 0, 255), pa);
                    hw = 0.024f; hh = 0.024f;
                }
                Vector3 center = new(fx, fy, fz);
                Vector3 rx = right * hw, ry = up * hh;
                AddQuad(ref count, center - rx - ry, center + rx - ry, center + rx + ry, center - rx + ry, col);
                LastAmbientParticleCount++;
            }
            else if (season == SeasonProfile.Autumn)
            {
                int canopyY = world.SurfaceY(x, z);
                if (canopyY < 1 || canopyY >= World.Height || world.GetBlock(x, canopyY, z) != BlockType.Leaves) continue;
                // Two staggered falling layers (~0.92 leaves/canopy column, ~3.5x denser) with gentle sway.
                for (int layer = 0; layer < 2; layer++)
                {
                    uint lh = unchecked(h ^ (uint)(layer * 2246822519u));
                    if (layer == 0 ? (lh % 3 == 0) : ((lh & 3) != 0)) continue;
                    float fallSpeed = 0.42f + ((lh >> 4) & 31) / 31f * 0.46f;
                    float dropSpan = 7.5f;
                    float yOff = ((lh >> 9) & 1023) / 1024f * dropSpan;
                    float drop = (time * fallSpeed + yOff) % dropSpan;
                    float fy = canopyY + 0.15f - drop;
                    if (MathF.Abs(fy - camY) > 12f) continue;
                    float swayP = ((lh >> 19) & 63) / 63f * MathHelper.TwoPi;
                    float fx = x + 0.5f + MathF.Sin(time * 1.45f + swayP) * 0.56f + drop * 0.22f;
                    float fz = z + 0.5f + MathF.Cos(time * 1.15f + swayP * 1.3f) * 0.46f + drop * 0.10f;
                    float dx = fx - camX, dy = fy - camY, dz = fz - camZ;
                    float distSq = dx * dx + dz * dz;
                    if (distSq > AmbientMaxDistSq) continue;
                    int px = (int)MathF.Floor(fx), py = (int)MathF.Floor(fy), pz = (int)MathF.Floor(fz);
                    if (!IsCanopyLeafAir(world, px, py, pz, fy)) continue;
                    float dist3 = MathF.Sqrt(distSq + dy * dy);
                    float nearFade = Math.Clamp((dist3 - 1.5f) / 1.8f, 0f, 1f);
                    float fade = (1f - Math.Clamp((MathF.Sqrt(distSq) - 7.5f) / 4.0f, 0f, 1f)) * nearFade;
                    byte pa = (byte)Math.Clamp((int)(238 * fade), 0, 255);
                    if (pa < 12) continue;
                    Color leafBase = ((lh >> 25) & 3) switch
                    {
                        0 => new Color(204, 48, 38),
                        1 => new Color(232, 118, 36),
                        2 => new Color(242, 196, 58),
                        _ => new Color(178, 56, 32)
                    };
                    Color col = new(
                        (byte)Math.Clamp((int)(leafBase.R * lightScale), 0, 255),
                        (byte)Math.Clamp((int)(leafBase.G * lightScale), 0, 255),
                        (byte)Math.Clamp((int)(leafBase.B * lightScale), 0, 255), pa);
                    Vector3 center = new(fx, fy, fz);
                    float tilt = MathF.Sin(time * 2.4f + swayP) * 0.42f;
                    Vector3 rx = right * 0.060f + up * (0.020f * tilt);
                    Vector3 ry = up * 0.040f - right * (0.014f * tilt);
                    AddQuad(ref count, center - rx - ry, center + rx - ry, center + rx + ry, center - rx + ry, col);
                    LastAmbientParticleCount++;
                }
            }
            else if (season == SeasonProfile.Winter)
            {
                if ((h & 3) == 0)
                {
                    float speedX = 1.45f + ((h >> 4) & 31) / 31f * 0.90f;
                    float fallSpeed = 0.28f + ((h >> 9) & 31) / 31f * 0.24f;
                    float yOff = ((h >> 14) & 1023) / 1024f * 10f;
                    float fallPhase = (time * fallSpeed + yOff) % 10f;
                    float fy = camY + 5f - fallPhase;
                    float swayP = ((h >> 24) & 63) / 63f * MathHelper.TwoPi;
                    float fx = x + 0.5f + ((time * speedX + ((h >> 6) & 63) / 63f * 4f) % 4f - 2f);
                    float fz = z + 0.5f + MathF.Sin(time * 1.3f + swayP) * 0.45f;
                    float dx = fx - camX, dy = fy - camY, dz = fz - camZ;
                    float distSq = dx * dx + dz * dz;
                    if (distSq <= AmbientMaxDistSq)
                    {
                        int px = (int)MathF.Floor(fx), py = (int)MathF.Floor(fy), pz = (int)MathF.Floor(fz);
                        if (IsOpenAirAboveSurface(world, px, py, pz, fy) && !(world.Weather.Active && world.Weather.SnowAt(px, pz)))
                        {
                            float sparkle = 0.45f + 0.55f * MathF.Max(0f, MathF.Sin(time * 5.2f + swayP * 3.1f));
                            float dist3 = MathF.Sqrt(distSq + dy * dy);
                            float nearFade = Math.Clamp((dist3 - 1.5f) / 1.8f, 0f, 1f);
                            float fade = (1f - Math.Clamp((MathF.Sqrt(distSq) - 7.5f) / 4.0f, 0f, 1f)) * nearFade;
                            byte pa = (byte)Math.Clamp((int)(145 * sparkle * fade), 0, 255);
                            if (pa >= 12)
                            {
                                Color col = new(
                                    (byte)Math.Clamp((int)(218 * lightScale + 22 * sparkle), 0, 255),
                                    (byte)Math.Clamp((int)(236 * lightScale + 16 * sparkle), 0, 255),
                                    (byte)Math.Clamp((int)(252 * lightScale), 0, 255), pa);
                                Vector3 center = new(fx, fy, fz);
                                Vector3 rx = right * 0.025f, ry = up * 0.025f;
                                AddQuad(ref count, center - rx - ry, center + rx - ry, center + rx + ry, center - rx + ry, col);
                                LastAmbientParticleCount++;
                            }
                        }
                    }
                }
                // Low-lying horizontal wind-swept spindrift wisps skimming just above open-sky ground.
                if (((h >> 2) & 7) == 0)
                {
                    int groundY = world.SurfaceY(x, z);
                    if (groundY >= 0 && groundY < World.Height - 1)
                    {
                        float wispSpeed = 2.6f + ((h >> 7) & 31) / 31f * 1.4f;
                        float wispP = ((h >> 17) & 63) / 63f * MathHelper.TwoPi;
                        float fx = x + 0.5f + ((time * wispSpeed + ((h >> 12) & 31) / 31f * 4.5f) % 4.5f - 2.25f);
                        float fz = z + 0.5f + MathF.Sin(time * 1.6f + wispP) * 0.35f;
                        float fy = groundY + 1.08f + ((h >> 23) & 15) / 15f * 0.40f;
                        float dx = fx - camX, dy = fy - camY, dz = fz - camZ;
                        float distSq = dx * dx + dz * dz;
                        if (distSq <= AmbientMaxDistSq && MathF.Abs(dy) <= 4.5f)
                        {
                            int px = (int)MathF.Floor(fx), py = (int)MathF.Floor(fy), pz = (int)MathF.Floor(fz);
                            if (IsOpenAirAboveSurface(world, px, py, pz, fy) && !(world.Weather.Active && world.Weather.SnowAt(px, pz)))
                            {
                                float dist3 = MathF.Sqrt(distSq + dy * dy);
                                float nearFade = Math.Clamp((dist3 - 1.5f) / 1.8f, 0f, 1f);
                                float fade = (1f - Math.Clamp((MathF.Sqrt(distSq) - 7.5f) / 4.0f, 0f, 1f)) * nearFade;
                                byte pa = (byte)Math.Clamp((int)(108 * fade), 0, 255);
                                if (pa >= 12)
                                {
                                    Color col = new(
                                        (byte)Math.Clamp((int)(214 * lightScale + 22), 0, 255),
                                        (byte)Math.Clamp((int)(230 * lightScale + 18), 0, 255),
                                        (byte)Math.Clamp((int)(248 * lightScale + 12), 0, 255), pa);
                                    Vector3 center = new(fx, fy, fz);
                                    Vector3 rx = right * 0.19f, ry = up * 0.022f;
                                    AddQuad(ref count, center - rx - ry, center + rx - ry, center + rx + ry, center - rx + ry, col);
                                    LastAmbientParticleCount++;
                                }
                            }
                        }
                    }
                }
            }
            else if (season == SeasonProfile.NuclearWinter)
            {
                // Two denser drifting fallout ash layers with occasional dark charcoal soot specks.
                float ashLight = 0.28f + 0.44f * atmo.DaylightRatio;
                for (int layer = 0; layer < 2; layer++)
                {
                    uint lh = unchecked(h ^ (uint)(layer * 2246822519u));
                    if ((lh & 1) != 0) continue;
                    float fallSpeed = 0.58f + ((lh >> 4) & 31) / 31f * 0.52f;
                    float yOff = ((lh >> 9) & 1023) / 1024f * 12f;
                    float fallPhase = (time * fallSpeed + yOff) % 12f;
                    float fy = camY + 6f - fallPhase;
                    float swayP = ((lh >> 19) & 63) / 63f * MathHelper.TwoPi;
                    float fx = x + 0.5f + MathF.Sin(time * 0.72f + swayP) * 0.62f + (fallPhase - 6f) * 0.18f;
                    float fz = z + 0.5f + MathF.Cos(time * 0.58f + swayP * 1.6f) * 0.52f + (fallPhase - 6f) * 0.09f;
                    float dx = fx - camX, dy = fy - camY, dz = fz - camZ;
                    float distSq = dx * dx + dz * dz;
                    if (distSq > AmbientMaxDistSq) continue;
                    int px = (int)MathF.Floor(fx), py = (int)MathF.Floor(fy), pz = (int)MathF.Floor(fz);
                    if (!IsOpenAirAboveSurface(world, px, py, pz, fy)) continue;
                    float dist3 = MathF.Sqrt(distSq + dy * dy);
                    float nearFade = Math.Clamp((dist3 - 1.5f) / 1.8f, 0f, 1f);
                    float fade = (1f - Math.Clamp((MathF.Sqrt(distSq) - 7.5f) / 4.0f, 0f, 1f)) * nearFade;
                    bool soot = ((lh >> 24) % 9) < 2;
                    byte pa = (byte)Math.Clamp((int)((soot ? 185 : 162) * fade), 0, 255);
                    if (pa < 12) continue;
                    byte tone = soot
                        ? (((lh >> 28) & 1) == 0 ? (byte)48 : (byte)68)
                        : ((lh >> 25) % 3) switch { 0 => (byte)162, 1 => (byte)122, _ => (byte)192 };
                    byte r = (byte)Math.Clamp((int)(tone * ashLight), 0, 255);
                    byte g = (byte)Math.Clamp((int)((tone + 2) * ashLight), 0, 255);
                    byte b = (byte)Math.Clamp((int)((tone - 2) * ashLight), 0, 255);
                    Color col = new(r, g, b, pa);
                    float hs = soot ? 0.026f + ((lh >> 27) & 3) / 3f * 0.014f : 0.032f + ((lh >> 27) & 7) / 7f * 0.018f;
                    Vector3 center = new(fx, fy, fz);
                    Vector3 rx = right * hs, ry = up * hs;
                    AddQuad(ref count, center - rx - ry, center + rx - ry, center + rx + ry, center - rx + ry, col);
                    LastAmbientParticleCount++;
                }
                // Low wind-blown smoky ash haze skimming just above open-sky ground.
                if (((h >> 2) % 6) == 0)
                {
                    int groundY = world.SurfaceY(x, z);
                    if (groundY >= 0 && groundY < World.Height - 1)
                    {
                        float wispSpeed = 1.6f + ((h >> 8) & 31) / 31f * 0.9f;
                        float wispP = ((h >> 18) & 63) / 63f * MathHelper.TwoPi;
                        float fx = x + 0.5f + ((time * wispSpeed + ((h >> 13) & 31) / 31f * 4.5f) % 4.5f - 2.25f);
                        float fz = z + 0.5f + MathF.Sin(time * 0.9f + wispP) * 0.40f;
                        float fy = groundY + 1.10f + ((h >> 24) & 15) / 15f * 0.55f;
                        float dx = fx - camX, dy = fy - camY, dz = fz - camZ;
                        float distSq = dx * dx + dz * dz;
                        if (distSq <= AmbientMaxDistSq && MathF.Abs(dy) <= 4.5f)
                        {
                            int px = (int)MathF.Floor(fx), py = (int)MathF.Floor(fy), pz = (int)MathF.Floor(fz);
                            if (IsOpenAirAboveSurface(world, px, py, pz, fy))
                            {
                                float dist3 = MathF.Sqrt(distSq + dy * dy);
                                float nearFade = Math.Clamp((dist3 - 1.5f) / 1.8f, 0f, 1f);
                                float fade = (1f - Math.Clamp((MathF.Sqrt(distSq) - 7.5f) / 4.0f, 0f, 1f)) * nearFade;
                                byte pa = (byte)Math.Clamp((int)(78 * fade), 0, 255);
                                if (pa >= 12)
                                {
                                    byte tone = (byte)Math.Clamp((int)(118 * ashLight), 0, 255);
                                    Color col = new(tone, (byte)Math.Clamp(tone + 2, 0, 255), tone, pa);
                                    Vector3 center = new(fx, fy, fz);
                                    Vector3 rx = right * 0.24f, ry = up * 0.042f;
                                    AddQuad(ref count, center - rx - ry, center + rx - ry, center + rx + ry, center - rx + ry, col);
                                    LastAmbientParticleCount++;
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    private static bool IsOpenAirAboveSurface(World world, int px, int py, int pz, float fy)
    {
        if (!world.Contains(px, py, pz)) return false;
        if (fy <= world.SurfaceY(px, pz) + 0.15f) return false;
        BlockType at = world.GetBlock(px, py, pz);
        return !Blocks.IsSolid(at) && !Water.IsWater(at) && !Lava.IsLava(at);
    }

    private static bool IsCanopyLeafAir(World world, int px, int py, int pz, float fy)
    {
        if (!world.Contains(px, py, pz)) return false;
        BlockType at = world.GetBlock(px, py, pz);
        if (Blocks.IsSolid(at) || Water.IsWater(at) || Lava.IsLava(at)) return false;
        int solidTop = world.SurfaceY(px, pz);
        if (fy > solidTop + 0.15f) return true;
        if (!CherryContent.IsAnyLeaves(world.GetBlock(px, solidTop, pz))) return false;
        if ((world.Lighting.PackedForRendering(new Vector3(px + 0.5f, fy, pz + 0.5f)) >> 4) < 12) return false;
        for (int checkY = py + 1; checkY <= solidTop; checkY++)
        {
            BlockType above = world.GetBlock(px, checkY, pz);
            if (Blocks.IsSolid(above) && !CherryContent.IsAnyLeaves(above)) return false;
        }
        return true;
    }

    public void Dispose() => _effect.Dispose();
}
