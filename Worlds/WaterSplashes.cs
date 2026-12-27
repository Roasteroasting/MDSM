using System;
using Microsoft.Xna.Framework;

namespace MDSM.Worlds;

/// <summary>
/// Fixed-capacity, zero-allocation ring buffer of water surface splash impacts.
/// Rendered directly on top water faces in WaterSurface.fx as expanding pixelated foam rings.
/// </summary>
public sealed class WaterSplashes
{
    public const int Capacity = 8;

    private struct Splash
    {
        public double AbsX, AbsZ;
        public float SurfaceY, Age, Duration, MaxRadius, Intensity;
        public bool Active;
    }

    private readonly Splash[] _slots = new Splash[Capacity];
    private int _cursor;

    public int ActiveCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < Capacity; i++)
                if (_slots[i].Active && _slots[i].Age < _slots[i].Duration) count++;
            return count;
        }
    }

    public void Clear()
    {
        Array.Clear(_slots);
        _cursor = 0;
    }

    public void Add(double absX, float surfaceY, double absZ, float intensity = 1f)
    {
        if (!double.IsFinite(absX) || !double.IsFinite(absZ) || !float.IsFinite(surfaceY) || !float.IsFinite(intensity))
            return;
        float clamped = Math.Clamp(intensity, 0.35f, 1.6f);

        // Deduplicate rapid repeated splashes at essentially the same point.
        for (int i = 0; i < Capacity; i++)
        {
            ref Splash s = ref _slots[i];
            if (!s.Active || s.Age >= 0.08f) continue;
            double dx = s.AbsX - absX, dz = s.AbsZ - absZ;
            if (dx * dx + dz * dz <= 0.36 && MathF.Abs(s.SurfaceY - surfaceY) < 0.8f)
            {
                if (clamped >= s.Intensity)
                {
                    s.Intensity = clamped;
                    s.Duration = 0.65f + 0.25f * Math.Clamp(clamped, 0f, 1f);
                    s.MaxRadius = 0.55f + 0.55f * clamped;
                    s.Age = 0f;
                }
                return;
            }
        }

        ref Splash slot = ref _slots[_cursor];
        _cursor = (_cursor + 1) % Capacity;
        slot = new Splash
        {
            AbsX = absX,
            AbsZ = absZ,
            SurfaceY = surfaceY,
            Age = 0f,
            Duration = 0.65f + 0.25f * Math.Clamp(clamped, 0f, 1f),
            MaxRadius = 0.55f + 0.55f * clamped,
            Intensity = clamped,
            Active = true
        };
    }

    public void Update(float dt)
    {
        if (!float.IsFinite(dt) || dt <= 0f) return;
        for (int i = 0; i < Capacity; i++)
        {
            ref Splash s = ref _slots[i];
            if (!s.Active) continue;
            s.Age += dt;
            if (s.Age >= s.Duration)
                s.Active = false;
        }
    }

    public void FillShaderUniforms(long originX, long originZ, Vector4[] posRadFade, Vector4[] meta)
    {
        for (int i = 0; i < Capacity; i++)
        {
            ref readonly Splash s = ref _slots[i];
            if (!s.Active || s.Duration <= 0f || s.Age >= s.Duration)
            {
                posRadFade[i] = Vector4.Zero;
                meta[i] = Vector4.Zero;
                continue;
            }
            float t = Math.Clamp(s.Age / s.Duration, 0f, 1f);
            float radius = s.MaxRadius * (0.18f + 0.82f * MathF.Sqrt(t));
            float fade = (1f - t) * (1f - t) * Math.Clamp(s.Intensity, 0.5f, 1.3f);
            posRadFade[i] = new Vector4((float)(s.AbsX - originX), (float)(s.AbsZ - originZ), radius, fade);
            meta[i] = new Vector4(s.SurfaceY, t, s.MaxRadius, 0f);
        }
    }
}
