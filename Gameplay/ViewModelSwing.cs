using System;
using Microsoft.Xna.Framework;

namespace MDSM.Gameplay;

// Presentation only: never changes the camera, targeting, tool timing or physics.
// Matches Minecraft Beta 1.7.3's 6-tick (0.30 s) swing cadence and trigonometric curves.
public sealed class ViewModelSwing
{
    public const float Duration = 0.30f;
    private float _remaining;
    private float _previousProgress;
    internal bool Active => _remaining > 0;
    public float Progress => _remaining <= 0 ? 0 : 1f - _remaining / Duration;

    public float InterpolatedProgress(float interpolation)
    {
        float current = Progress;
        if (_remaining <= 0 && _previousProgress <= 0) return 0f;
        float alpha = Math.Clamp(interpolation, 0f, 1f);
        // If a new swing just wrapped from near 1 back to near 0, follow the current phase.
        if (current < _previousProgress) return current;
        return MathHelper.Lerp(_previousProgress, current, alpha);
    }

    public void Trigger()
    {
        // Beta 1.7.3 EntityPlayer.swingItem restarts once past the halfway mark (tick >= 3 / 6).
        if (_remaining <= Duration * 0.5f)
        {
            _previousProgress = 0f;
            _remaining = Duration;
        }
    }

    public void Update(float elapsed, bool mining)
    {
        if (!float.IsFinite(elapsed) || elapsed <= 0) return;
        _previousProgress = Progress;
        _remaining = Math.Max(0f, _remaining - elapsed);
        if (mining && _remaining <= 0f)
        {
            _previousProgress = 0f;
            _remaining = Duration;
        }
    }

    public void Reset()
    {
        _remaining = 0f;
        _previousProgress = 0f;
    }

    // Beta 1.7.3 ItemRenderer.renderItemInFirstPerson swing translation for held items/blocks.
    internal static Matrix ItemTranslation(float progress)
    {
        float p = Math.Clamp(progress, 0f, 1f);
        if (p <= 0f) return Matrix.Identity;
        float sqrtP = MathF.Sqrt(p);
        float sinSqrt = MathF.Sin(sqrtP * MathF.PI);
        float sin2Sqrt = MathF.Sin(sqrtP * MathF.PI * 2f);
        float sinP = MathF.Sin(p * MathF.PI);
        return Matrix.CreateTranslation(-sinSqrt * 0.4f, sin2Sqrt * 0.2f, -sinP * 0.2f);
    }

    // Beta 1.7.3 ItemRenderer.renderItemInFirstPerson swing rotation for held items/blocks.
    // OpenGL order: Ry(-sinSq*20) * Rz(-sinSqrt*20) * Rx(-sinSqrt*80) -> reversed for row vectors.
    internal static Matrix ItemRotation(float progress)
    {
        float p = Math.Clamp(progress, 0f, 1f);
        if (p <= 0f) return Matrix.Identity;
        float sinSq = MathF.Sin(p * p * MathF.PI);
        float sinSqrt = MathF.Sin(MathF.Sqrt(p) * MathF.PI);
        return Matrix.CreateRotationX(MathHelper.ToRadians(-sinSqrt * 80f))
            * Matrix.CreateRotationZ(MathHelper.ToRadians(-sinSqrt * 20f))
            * Matrix.CreateRotationY(MathHelper.ToRadians(-sinSq * 20f));
    }

    // Beta 1.7.3 ItemRenderer.renderItemInFirstPerson swing translation for the empty arm.
    internal static Matrix ArmTranslation(float progress)
    {
        float p = Math.Clamp(progress, 0f, 1f);
        if (p <= 0f) return Matrix.Identity;
        float sqrtP = MathF.Sqrt(p);
        float sinSqrt = MathF.Sin(sqrtP * MathF.PI);
        float sin2Sqrt = MathF.Sin(sqrtP * MathF.PI * 2f);
        float sinP = MathF.Sin(p * MathF.PI);
        return Matrix.CreateTranslation(-sinSqrt * 0.3f, sin2Sqrt * 0.4f, -sinP * 0.4f);
    }

    // Beta 1.7.3 ItemRenderer.renderItemInFirstPerson swing rotation for the empty arm.
    // OpenGL order: Ry(+sinSqrt*70) * Rz(-sinSq*20) -> reversed for row vectors.
    internal static Matrix ArmRotation(float progress)
    {
        float p = Math.Clamp(progress, 0f, 1f);
        if (p <= 0f) return Matrix.Identity;
        float sinSq = MathF.Sin(p * p * MathF.PI);
        float sinSqrt = MathF.Sin(MathF.Sqrt(p) * MathF.PI);
        return Matrix.CreateRotationZ(MathHelper.ToRadians(-sinSq * 20f))
            * Matrix.CreateRotationY(MathHelper.ToRadians(sinSqrt * 70f));
    }

    // Combined legacy matrix accessor (identity at rest, non-identity during swing).
    public Matrix Transform
    {
        get
        {
            float p = Progress;
            return p <= 0f ? Matrix.Identity : ItemRotation(p) * ItemTranslation(p);
        }
    }
}
