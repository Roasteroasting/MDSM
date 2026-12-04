using System;
using Microsoft.Xna.Framework;
using MDSM.Gameplay;

namespace MDSM.Rendering;

// Minecraft Beta 1.7.3 camera-space first-person poses (ItemRenderer.renderItemInFirstPerson & renderItem).
// OpenGL column-vector call order is reversed for MonoGame row vectors:
//   p_cam = p_local * inner * ... * outer * walkingBob (View).
internal static class HeldItemPose
{
    // Exact Beta 1.7.3 ItemRenderer.renderItem transform for 2D extruded items/plants/torches:
    // OpenGL: T(0, -0.3, 0) * S(1.5) * Ry(50°) * Rz(335°) * T(-0.9375, -0.0625, 0)
    internal static readonly Matrix Beta2DItemLocal =
        Matrix.CreateTranslation(-0.9375f, -0.0625f, 0f)
        * Matrix.CreateRotationZ(MathHelper.ToRadians(335f))
        * Matrix.CreateRotationY(MathHelper.ToRadians(50f))
        * Matrix.CreateScale(1.5f)
        * Matrix.CreateTranslation(0f, -0.3f, 0f);

    // Exact Beta 1.7.3 ItemRenderer.renderItemInFirstPerson right-arm placement (ModelBiped.bipedRightArm):
    // OpenGL: T(-1.0, 3.6, 3.5) * Rz(120°) * Rx(200°) * Ry(-135°) * T(5.6, 0, 0)
    internal static readonly Matrix BetaArmLocal =
        Matrix.CreateTranslation(5.6f, 0f, 0f)
        * Matrix.CreateRotationY(MathHelper.ToRadians(-135f))
        * Matrix.CreateRotationX(MathHelper.ToRadians(200f))
        * Matrix.CreateRotationZ(MathHelper.ToRadians(120f))
        * Matrix.CreateTranslation(-1.0f, 3.6f, 3.5f);

    internal static readonly Vector3 ItemAnchor = new(0.56f, -0.52f, -0.72f); // 0.8 * (0.7, -0.65, -0.9)
    internal static readonly Vector3 ArmAnchor = new(0.64f, -0.60f, -0.72f);  // 0.8 * (0.8, -0.75, -0.9)

    internal static Matrix World(ViewModelSelection selection, Matrix swing, Matrix equip,
        float? swingProgress = null, Matrix? lookSway = null, Matrix? bowDraw = null)
    {
        Matrix sway = lookSway ?? Matrix.Identity;
        if (selection.Kind == ViewModelKind.Arm)
        {
            Matrix swingRot = swingProgress.HasValue ? ViewModelSwing.ArmRotation(swingProgress.Value) : swing;
            Matrix swingTrans = swingProgress.HasValue ? ViewModelSwing.ArmTranslation(swingProgress.Value) : Matrix.Identity;
            // OpenGL: LookSway * SwingTrans * T(ArmAnchor) * Equip * Ry(45°) * SwingRot * BetaArmLocal
            return BetaArmLocal
                * swingRot
                * Matrix.CreateRotationY(MathHelper.PiOver4)
                * equip
                * Matrix.CreateTranslation(ArmAnchor)
                * swingTrans
                * sway;
        }

        bool is2D = selection.Kind is ViewModelKind.Sprite or ViewModelKind.Plant;
        Matrix local = is2D ? Beta2DItemLocal : Matrix.Identity;
        Matrix itemSwingRot = swingProgress.HasValue ? ViewModelSwing.ItemRotation(swingProgress.Value) : swing;
        Matrix itemSwingTrans = swingProgress.HasValue ? ViewModelSwing.ItemTranslation(swingProgress.Value) : Matrix.Identity;

        // OpenGL: LookSway * SwingTrans * T(ItemAnchor) * Equip * Ry(45°) * SwingRot * S(0.4) * BowDraw * local
        return local
            * (bowDraw ?? Matrix.Identity)
            * Matrix.CreateScale(0.4f)
            * itemSwingRot
            * Matrix.CreateRotationY(MathHelper.PiOver4)
            * equip
            * Matrix.CreateTranslation(ItemAnchor)
            * itemSwingTrans
            * sway;
    }

    // Smooth bow draw-back pose composed onto the Beta 1.7.3 held bow (replaces the old HUD charge bar).
    internal static Matrix BowDraw(float power, float timeSeconds)
    {
        if (!float.IsFinite(power) || power <= 0.001f) return Matrix.Identity;
        float p = MathHelper.Clamp(power, 0f, 1f);
        float ease = 1f - (1f - p) * (1f - p);
        float shake = p > 0.75f ? MathF.Sin(timeSeconds * 60f) * 0.012f * ((p - 0.75f) / 0.25f) : 0f;
        return Matrix.CreateScale(1f, 1f + ease * 0.08f, 1f + ease * 0.14f)
            * Matrix.CreateRotationZ(MathHelper.ToRadians(-10f * ease))
            * Matrix.CreateRotationY(MathHelper.ToRadians(-14f * ease))
            * Matrix.CreateRotationX(MathHelper.ToRadians(-6f * ease))
            * Matrix.CreateTranslation(-0.42f * ease, 0.04f * ease + shake, 0.28f * ease);
    }
}
