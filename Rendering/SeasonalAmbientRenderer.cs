using System;
using Microsoft.Xna.Framework;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal static class SeasonalAmbientRenderer
{
    public static void Emit(
        WeatherRenderer target,
        ref int count,
        Camera camera,
        World world,
        SeasonProfile season,
        in WorldAtmosphere atmo,
        int cx,
        int cz,
        float time)
    {
        const int AmbientRadius = WeatherRenderer.AmbientRadius;
        const float AmbientMaxDistSq = WeatherRenderer.AmbientMaxDistSq;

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
                int canopyY = target.CachedSurfaceY(world, x, z);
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
                        if (!IsCanopyLeafAir(target, world, px, py, pz, fy)) continue;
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
                        target.AddQuad(ref count, center - rx - ry, center + rx - ry, center + rx + ry, center - rx + ry, col);
                        target.LastAmbientParticleCount++;
                        target.LastCherryPetalCount++;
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
                if (!IsOpenAirAboveSurface(target, world, px, py, pz, fy)) continue;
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
                target.AddQuad(ref count, center - rx - ry, center + rx - ry, center + rx + ry, center - rx + ry, col);
                target.LastAmbientParticleCount++;
            }
            else if (season == SeasonProfile.Autumn)
            {
                int canopyY = target.CachedSurfaceY(world, x, z);
                if (canopyY < 1 || canopyY >= World.Height || world.GetBlock(x, canopyY, z) != BlockType.Leaves) continue;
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
                    if (!IsCanopyLeafAir(target, world, px, py, pz, fy)) continue;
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
                    target.AddQuad(ref count, center - rx - ry, center + rx - ry, center + rx + ry, center - rx + ry, col);
                    target.LastAmbientParticleCount++;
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
                        if (IsOpenAirAboveSurface(target, world, px, py, pz, fy) && !(world.Weather.Active && world.Weather.SnowAt(px, pz)))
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
                                target.AddQuad(ref count, center - rx - ry, center + rx - ry, center + rx + ry, center - rx + ry, col);
                                target.LastAmbientParticleCount++;
                            }
                        }
                    }
                }
                if (((h >> 2) & 7) == 0)
                {
                    int groundY = target.CachedSurfaceY(world, x, z);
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
                            if (IsOpenAirAboveSurface(target, world, px, py, pz, fy) && !(world.Weather.Active && world.Weather.SnowAt(px, pz)))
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
                                    target.AddQuad(ref count, center - rx - ry, center + rx - ry, center + rx + ry, center - rx + ry, col);
                                    target.LastAmbientParticleCount++;
                                }
                            }
                        }
                    }
                }
            }
            else if (season == SeasonProfile.NuclearWinter)
            {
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
                    if (!IsOpenAirAboveSurface(target, world, px, py, pz, fy)) continue;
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
                    target.AddQuad(ref count, center - rx - ry, center + rx - ry, center + rx + ry, center - rx + ry, col);
                    target.LastAmbientParticleCount++;
                }
                if (((h >> 2) % 6) == 0)
                {
                    int groundY = target.CachedSurfaceY(world, x, z);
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
                            if (IsOpenAirAboveSurface(target, world, px, py, pz, fy))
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
                                    target.AddQuad(ref count, center - rx - ry, center + rx - ry, center + rx + ry, center - rx + ry, col);
                                    target.LastAmbientParticleCount++;
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    private static bool IsOpenAirAboveSurface(WeatherRenderer target, World world, int px, int py, int pz, float fy)
    {
        if (!world.Contains(px, py, pz)) return false;
        if (fy <= target.CachedSurfaceY(world, px, pz) + 0.15f) return false;
        BlockType at = world.GetBlock(px, py, pz);
        return !Blocks.IsSolid(at) && !Water.IsWater(at) && !Lava.IsLava(at);
    }

    private static bool IsCanopyLeafAir(WeatherRenderer target, World world, int px, int py, int pz, float fy)
    {
        if (!world.Contains(px, py, pz)) return false;
        BlockType at = world.GetBlock(px, py, pz);
        if (Blocks.IsSolid(at) || Water.IsWater(at) || Lava.IsLava(at)) return false;
        int solidTop = target.CachedSurfaceY(world, px, pz);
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
}
