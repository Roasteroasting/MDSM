using System;
using Microsoft.Xna.Framework;

namespace MDSM.Rendering;

internal static class PlayerAnimator
{
    public static void PopulatePose(in PlayerVisualState state, MobPose pose)
    {
        pose.Clear();

        float t = state.AnimTime;
        float walk = Math.Clamp(state.WalkBlend, 0f, 1.35f);
        float sprint = Math.Clamp(state.SprintBlend, 0f, 1f);
        float phase = state.WalkPhase;

        float breath = MathF.Sin(t * 2.1f);
        float breathArm = MathF.Sin(t * 2.1f - 0.5f);

        // MonoGame row-vector signs for local -Z front:
        //   +Y rotation turns front LEFT; -Y turns front RIGHT -> headYaw = -(HeadYaw - BodyYaw).
        //   +X rotation tilts front (-Z) UP and swings hanging limbs FORWARD (-Z).
        //   -X rotation leans torso (+Y) FORWARD (-Z).
        float relYaw = WrapAngle(state.HeadYaw - state.BodyYaw);
        float headYaw = -Math.Clamp(relYaw, -1.15f, 1.15f);
        float headPitch = Math.Clamp(state.HeadPitch, -1.35f, 1.35f);

        float torsoPitch = 0f;
        float torsoRoll = 0f;
        float torsoYaw = 0f;
        float rootY = 0f;

        float armLeftX = 0f, armLeftY = 0f, armLeftZ = 0.045f + breathArm * 0.022f;
        float armRightX = 0f, armRightY = 0f, armRightZ = -0.045f - breathArm * 0.022f;
        float legLeftX = 0f, legRightX = 0f;
        float legLeftZ = 0f, legRightZ = 0f;

        if (state.RidingBoat)
        {
            // Seated pose with legs swung forward.
            rootY = -0.34f;
            torsoPitch = -0.06f;
            legLeftX = 1.35f;
            legRightX = 1.35f;
            legLeftZ = 0.14f;
            legRightZ = -0.14f;
            armLeftX = 0.35f + breath * 0.02f;
            armRightX = 0.35f + breath * 0.02f;
        }
        else if (state.Swimming)
        {
            // Horizontal forward-pitched swimming stroke + flutter kick.
            float stroke = t * 5.2f;
            torsoPitch = -0.68f + MathF.Sin(stroke) * 0.06f;
            rootY = -0.10f + MathF.Sin(stroke * 0.5f) * 0.04f;
            armLeftX = 0.95f + MathF.Sin(stroke) * 0.85f;
            armRightX = 0.95f + MathF.Sin(stroke + MathF.PI) * 0.85f;
            armLeftZ = 0.25f + MathF.Cos(stroke) * 0.25f;
            armRightZ = -0.25f - MathF.Cos(stroke + MathF.PI) * 0.25f;
            legLeftX = -0.28f + MathF.Sin(stroke * 1.4f) * 0.38f;
            legRightX = -0.28f + MathF.Sin(stroke * 1.4f + MathF.PI) * 0.38f;
        }
        else
        {
            float strideScale = state.Crouching ? 0.62f : (1.0f + sprint * 0.26f);
            float legSwing = MathF.Sin(phase) * 0.72f * walk * strideScale;
            float armSwing = MathF.Sin(phase) * 0.68f * walk * strideScale;
            float bob = MathF.Abs(MathF.Sin(phase)) * (0.028f + sprint * 0.016f) * walk;

            rootY = bob;
            legLeftX = legSwing;
            legRightX = -legSwing;
            armLeftX = -armSwing;
            armRightX = armSwing;

            torsoRoll = MathF.Sin(phase) * (0.025f + sprint * 0.02f) * walk;
            torsoYaw = -MathF.Sin(phase) * (0.035f + sprint * 0.03f) * walk;
            torsoPitch = -sprint * 0.10f * walk + breath * 0.014f;

            if (state.Crouching)
            {
                rootY -= 0.12f;
                torsoPitch -= 0.36f;
                // Keep legs slightly splayed/bent back under crouched torso.
                legLeftX += 0.14f;
                legRightX += 0.14f;
                armLeftX += 0.16f;
                armRightX += 0.16f;
            }
            else if (state.Flying)
            {
                // Calm, time-driven gliding pose so 3x flight speed never pumps limbs 3x faster.
                float flyBlend = Math.Clamp(walk, 0f, 1f);
                float hover = MathF.Sin(t * 2.4f) * 0.04f;
                float drift = MathF.Sin(t * 1.8f);
                rootY = hover;
                torsoPitch = -0.18f * flyBlend + breath * 0.012f;
                torsoRoll = drift * 0.02f * flyBlend;
                torsoYaw = 0f;
                legLeftX = -0.14f - 0.18f * flyBlend + drift * 0.06f;
                legRightX = -0.06f - 0.12f * flyBlend - drift * 0.06f;
                armLeftX = -0.08f * flyBlend + breathArm * 0.02f;
                armRightX = -0.08f * flyBlend - breathArm * 0.02f;
                armLeftZ = 0.18f + breathArm * 0.022f;
                armRightZ = -0.18f - breathArm * 0.022f;
            }
            else if (!state.Grounded)
            {
                // Subtle dynamic jump/fall pose.
                float jumpBlend = Math.Clamp(state.VerticalSpeed / 6f, -1f, 1f);
                legLeftX = MathHelper.Lerp(-0.34f, 0.38f, (jumpBlend + 1f) * 0.5f);
                legRightX = MathHelper.Lerp(0.28f, -0.32f, (jumpBlend + 1f) * 0.5f);
                armLeftZ += jumpBlend < 0f ? 0.22f : 0.10f;
                armRightZ -= jumpBlend < 0f ? 0.22f : 0.10f;
                torsoPitch -= jumpBlend > 0f ? 0.06f : -0.04f;
            }
        }

        // Slight natural poise lift when holding an item/block in right hand.
        if (state.HeldItem.Value != 0 && !state.Swimming)
            armRightX = armRightX * 0.65f + 0.26f;

        // Snappy right-arm mining / attack / use swing arc.
        if (state.SwingProgress > 0.001f)
        {
            float p = Math.Clamp(state.SwingProgress, 0f, 1f);
            float f1 = MathF.Sin(p * p * MathF.PI);
            float f2 = MathF.Sin(MathF.Sqrt(p) * MathF.PI);
            torsoYaw += f2 * 0.26f;
            armRightX += f2 * 1.35f + f1 * 0.35f;
            armRightY += f2 * 0.28f;
            armRightZ += f1 * 0.18f;
        }

        pose.RootPositionOffset = new Vector3(0f, rootY, 0f);
        pose.Set("torso", BonePose.Rotate(torsoPitch, torsoYaw, torsoRoll));
        // Counter-rotate head pitch/yaw against torso lean/twist so gaze matches camera look accurately.
        pose.Set("head", BonePose.Rotate(headPitch - torsoPitch * 0.85f, headYaw - torsoYaw * 0.65f, -torsoRoll * 0.5f));
        pose.Set("arm_left", BonePose.Rotate(armLeftX, armLeftY, armLeftZ));
        pose.Set("arm_right", BonePose.Rotate(armRightX, armRightY, armRightZ));
        pose.Set("leg_left", BonePose.Rotate(legLeftX, 0f, legLeftZ));
        pose.Set("leg_right", BonePose.Rotate(legRightX, 0f, legRightZ));
    }

    private static float WrapAngle(float angle)
    {
        while (angle > MathF.PI) angle -= MathF.Tau;
        while (angle < -MathF.PI) angle += MathF.Tau;
        return angle;
    }
}
