using System;
using Microsoft.Xna.Framework;
using MDSM.Entities;

namespace MDSM.Rendering;

internal static class MobAnimator
{
    public static void PopulatePose(PassiveMob mob, MobPose pose)
    {
        pose.Clear();

        float idleFade = Math.Clamp(mob.AnimTime * 2f, 0f, 1f);
        float seed = (mob.AnimSeed & 0xFFFF) * 0.00317f;
        float t = mob.AnimTime + seed;
        float phase = mob.WalkPhase;
        float walkAmp = mob.Walking ? (mob.WalkBlend > 0.001f ? mob.WalkBlend : 1f) : mob.WalkBlend;

        // Gentle breathing & head tracking baseline.
        float breath = MathF.Sin(t * 2.2f) * idleFade;
        float breathBobY = breath * 0.012f;
        float headYaw = Math.Clamp(mob.HeadYawOffset, -1.05f, 1.05f);
        float headPitch = Math.Clamp(mob.HeadPitch, -0.55f, 0.55f);

        if (mob.Baby)
        {
            pose.RootScale = 0.5f;
            pose.SetScale("head", 1.8f);
        }

        switch (mob.Species)
        {
            case MobSpecies.Cow:
                AnimateQuadruped(pose, mob, "body", "head", "tail", "ear_left", "ear_right",
                    t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch,
                    legAmp: 0.65f, bounceHeight: 0.036f, bodyRoll: 0.042f, earBounce: 0.14f, tailSpeed: 1.5f, tailAmp: 0.28f);
                break;

            case MobSpecies.Sheep:
                if (mob.Sheared)
                {
                    pose.Hide("wool_body");
                    pose.Hide("wool_head");
                    pose.Hide("wool_tail");
                    pose.Hide("wool_leg_fl");
                    pose.Hide("wool_leg_fr");
                    pose.Hide("wool_leg_bl");
                    pose.Hide("wool_leg_br");
                }
                AnimateQuadruped(pose, mob, "body", "head", "tail", "ear_left", "ear_right",
                    t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch,
                    legAmp: 0.68f, bounceHeight: 0.042f, bodyRoll: 0.052f, earBounce: 0.18f,
                    tailSpeed: mob.LoveSeconds > 0 ? 9f : 2.6f, tailAmp: mob.LoveSeconds > 0 ? 0.42f : 0.22f);
                break;

            case MobSpecies.Pig:
                AnimateQuadruped(pose, mob, "body", "head", "tail", "ear_left", "ear_right",
                    t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch,
                    legAmp: 0.72f, bounceHeight: 0.045f, bodyRoll: 0.058f, earBounce: 0.22f, tailSpeed: 4.5f, tailAmp: 0.32f);
                break;

            case MobSpecies.Chicken:
                AnimateChicken(pose, mob, t, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch);
                break;

            case MobSpecies.Zombie:
                AnimateZombie(pose, t, idleFade, breath, phase, walkAmp, headYaw, headPitch);
                break;

            case MobSpecies.Skeleton:
                AnimateSkeleton(pose, t, idleFade, breath, phase, walkAmp, headYaw, headPitch);
                break;

            case MobSpecies.Spider:
                AnimateSpider(pose, t, idleFade, breath, phase, walkAmp, headYaw, headPitch);
                break;
        }
    }

    private static void AnimateQuadruped(
        MobPose pose,
        PassiveMob mob,
        string bodyBone,
        string headBone,
        string tailBone,
        string earLeft,
        string earRight,
        float t,
        float seed,
        float idleFade,
        float breath,
        float breathBobY,
        float phase,
        float walkAmp,
        float headYaw,
        float headPitch,
        float legAmp,
        float bounceHeight,
        float bodyRoll,
        float earBounce,
        float tailSpeed,
        float tailAmp)
    {
        float swing = MathF.Sin(phase) * legAmp * walkAmp;
        float bounceY = MathF.Abs(MathF.Sin(phase)) * bounceHeight * walkAmp;
        float rollZ = MathF.Sin(phase) * bodyRoll * walkAmp;
        float pitchX = MathF.Cos(phase * 2f) * 0.025f * walkAmp;

        pose.AddOffset(bodyBone, new Vector3(0f, breathBobY + bounceY, 0f));
        pose.AddRotation(bodyBone, pitchX + breath * 0.015f, 0f, rollZ);

        // Head tracks player smoothly with natural breathing counter-bob and trot nod.
        float headNod = MathF.Sin(phase * 2f) * 0.055f * walkAmp - breath * 0.02f;
        pose.AddRotation(headBone, headPitch + headNod, headYaw, -rollZ * 0.45f);
        if (mob.Baby)
        {
            // Keep large baby head nestled smoothly against the scaled baby torso.
            Vector3 babyHeadShift = mob.Species switch
            {
                MobSpecies.Cow => new(0f, -0.02f, 0.03f),
                MobSpecies.Sheep => new(0f, -0.02f, 0.02f),
                _ => new(0f, -0.015f, 0.025f),
            };
            pose.AddOffset(headBone, babyHeadShift);
        }

        // Periodic ear twitches (sparse bursty envelopes so they feel organic, not robotic).
        float lEnv = MathF.Pow(Math.Max(0f, MathF.Sin(t * 0.72f + seed)), 14f);
        float rEnv = MathF.Pow(Math.Max(0f, MathF.Sin(t * 0.61f + seed + 2.4f)), 14f);
        float lTwitch = lEnv * MathF.Sin(t * 28f) * 0.34f * idleFade;
        float rTwitch = rEnv * MathF.Sin(t * 26f + 1.1f) * 0.34f * idleFade;
        float strideEar = MathF.Abs(MathF.Sin(phase)) * earBounce * walkAmp;
        pose.AddRotation(earLeft, 0f, 0f, -strideEar + lTwitch);
        pose.AddRotation(earRight, 0f, 0f, strideEar - rTwitch);

        // Tail swish / wag (faster and livelier while walking; occasional flick when idle).
        float swishFlick = mob.Species == MobSpecies.Cow ? MathF.Pow(Math.Max(0f, MathF.Sin(t * 0.52f + seed + 1.3f)), 10f) * MathF.Sin(t * 14f) * 0.4f : 0f;
        float tailFreq = tailSpeed * (1f + walkAmp * 1.4f);
        float tailYaw = (MathF.Sin(t * tailFreq) * tailAmp * idleFade + swishFlick * idleFade) + MathF.Sin(phase) * 0.2f * walkAmp;
        float tailPitch = MathF.Cos(t * tailFreq * 0.5f) * 0.08f * idleFade + walkAmp * 0.14f;
        pose.AddRotation(tailBone, tailPitch, tailYaw, tailYaw * 0.25f);

        // Diagonal trot gait.
        pose.AddRotation("leg_fl", swing, 0f, 0f);
        pose.AddRotation("leg_br", swing, 0f, 0f);
        pose.AddRotation("leg_fr", -swing, 0f, 0f);
        pose.AddRotation("leg_bl", -swing, 0f, 0f);
    }

    private static void AnimateChicken(
        MobPose pose,
        PassiveMob mob,
        float t,
        float idleFade,
        float breath,
        float breathBobY,
        float phase,
        float walkAmp,
        float headYaw,
        float headPitch)
    {
        float swing = MathF.Sin(phase) * 0.78f * walkAmp;
        float hopY = MathF.Abs(MathF.Sin(phase)) * 0.032f * walkAmp;
        float rollZ = MathF.Sin(phase) * 0.06f * walkAmp;

        pose.AddOffset("body", new Vector3(0f, breathBobY * 0.7f + hopY, 0f));
        pose.AddRotation("body", breath * 0.02f, 0f, rollZ);

        // Jaunty chicken head-bob forward & back during strut.
        float bobZ = MathF.Cos(phase * 2f) * 0.035f * walkAmp;
        float bobPitch = MathF.Cos(phase * 2f) * 0.12f * walkAmp;
        pose.AddOffset("head", new Vector3(0f, 0f, bobZ));
        pose.AddRotation("head", headPitch + bobPitch, headYaw, -rollZ * 0.3f);

        // Flared tail gentle bob.
        float tailBob = MathF.Sin(t * 3.1f) * 0.08f * idleFade + MathF.Sin(phase * 2f) * 0.16f * walkAmp;
        pose.AddRotation("tail", tailBob, MathF.Sin(t * 2.2f) * 0.06f * idleFade, 0f);

        // Wings flutter energetically when falling/gliding; subtle spread bounce when strutting.
        bool falling = !mob.Grounded && mob.VelocityY < -0.25f;
        float flapAngle;
        if (falling)
            flapAngle = 0.72f + MathF.Sin(t * 24f) * 0.62f;
        else
            flapAngle = 0.06f * idleFade + (0.08f + MathF.Abs(MathF.Sin(phase)) * 0.24f) * walkAmp;
        pose.AddRotation("wing_left", 0f, 0f, flapAngle);
        pose.AddRotation("wing_right", 0f, 0f, -flapAngle);

        pose.AddRotation("leg_left", swing, 0f, 0f);
        pose.AddRotation("leg_right", -swing, 0f, 0f);
    }

    private static void AnimateZombie(
        MobPose pose,
        float t,
        float idleFade,
        float breath,
        float phase,
        float walkAmp,
        float headYaw,
        float headPitch)
    {
        float swing = MathF.Sin(phase) * 0.62f * walkAmp;
        float shambleRoll = (MathF.Sin(phase) * 0.085f * walkAmp) + (MathF.Sin(t * 1.15f) * 0.025f * idleFade);
        float shambleBob = MathF.Abs(MathF.Sin(phase)) * 0.032f * walkAmp + breath * 0.008f;

        pose.AddOffset("torso", new Vector3(0f, shambleBob, 0f));
        pose.AddRotation("torso", -0.04f * walkAmp + breath * 0.018f, MathF.Sin(phase) * 0.06f * walkAmp, shambleRoll);

        pose.AddRotation("head", headPitch - breath * 0.03f, headYaw, -shambleRoll * 0.6f + MathF.Sin(t * 0.8f) * 0.04f * idleFade);

        // Outstretched arms sway asynchronously forward along -Z without dropping below horizontal.
        float armBobL = MathF.Sin(t * 2.1f) * 0.06f * idleFade + MathF.Sin(phase) * 0.09f * walkAmp;
        float armBobR = MathF.Cos(t * 1.9f) * 0.06f * idleFade - MathF.Sin(phase) * 0.09f * walkAmp;
        pose.AddRotation("arm_left", armBobL, 0.04f * idleFade, 0f);
        pose.AddRotation("arm_right", armBobR, -0.04f * idleFade, 0f);

        pose.AddRotation("leg_left", swing, 0f, 0f);
        pose.AddRotation("leg_right", -swing, 0f, 0f);
    }

    private static void AnimateSkeleton(
        MobPose pose,
        float t,
        float idleFade,
        float breath,
        float phase,
        float walkAmp,
        float headYaw,
        float headPitch)
    {
        float swing = MathF.Sin(phase) * 0.60f * walkAmp;
        float bob = MathF.Abs(MathF.Sin(phase)) * 0.024f * walkAmp + breath * 0.006f;

        pose.AddOffset("torso", new Vector3(0f, bob, 0f));
        pose.AddRotation("torso", breath * 0.01f, MathF.Sin(phase) * 0.04f * walkAmp, MathF.Sin(phase) * 0.035f * walkAmp);
        pose.AddRotation("head", headPitch, headYaw, MathF.Sin(t * 0.9f) * 0.03f * idleFade);

        // Slight dry-bone bow sway on arms while keeping bow grip (arm_right, mob's -X left hand) reliably aimed forward.
        float sway = MathF.Sin(t * 1.8f) * 0.04f * idleFade;
        pose.AddRotation("arm_right", sway + MathF.Sin(phase) * 0.06f * walkAmp, 0f, 0f);
        pose.AddRotation("arm_left", -sway - MathF.Sin(phase) * 0.14f * walkAmp, 0f, 0f);

        pose.AddRotation("leg_left", swing, 0f, 0f);
        pose.AddRotation("leg_right", -swing, 0f, 0f);
    }

    private static void AnimateSpider(
        MobPose pose,
        float t,
        float idleFade,
        float breath,
        float phase,
        float walkAmp,
        float headYaw,
        float headPitch)
    {
        // Subtle body crouch-bounce and abdomen pulse.
        float bodyBounce = MathF.Abs(MathF.Sin(phase * 2f)) * 0.022f * walkAmp;
        pose.AddOffset("thorax", new Vector3(0f, bodyBounce + breath * 0.006f, 0f));
        pose.AddRotation("abdomen", MathF.Sin(t * 2.5f) * 0.055f * idleFade + MathF.Sin(phase * 2f) * 0.06f * walkAmp,
            MathF.Cos(t * 1.2f) * 0.04f * idleFade, 0f);

        pose.AddRotation("head", headPitch * 0.5f, headYaw * 0.55f, 0f);

        // Mandible / fang twitch.
        float fangTwitch = MathF.Sin(t * 5.2f) * 0.08f * idleFade;
        pose.AddRotation("fang_left", fangTwitch, 0f, -MathF.Abs(fangTwitch) * 0.3f);
        pose.AddRotation("fang_right", -fangTwitch, 0f, MathF.Abs(fangTwitch) * 0.3f);

        // Alternating tetrapod gait across 8 two-segment legs.
        for (int i = 0; i < 4; i++)
        {
            for (int side = 0; side < 2; side++)
            {
                bool isLeft = side == 0;
                float s = isLeft ? 1f : -1f;
                string legName = isLeft ? $"leg_l{i}" : $"leg_r{i}";
                string kneeName = isLeft ? $"knee_l{i}" : $"knee_r{i}";

                // Alternating tripod/tetrapod phase (0 and PI offset across diagonals).
                float legPhase = phase + (((i + side) & 1) == 0 ? 0f : MathF.PI) + i * 0.18f;
                float sweepY = MathF.Sin(legPhase) * 0.24f * walkAmp;
                // Only lift legs upward when swinging forward (never push tips below ground).
                float lift = Math.Max(0f, MathF.Cos(legPhase)) * 0.22f * walkAmp;
                float kneeFlex = Math.Max(0f, MathF.Cos(legPhase)) * 0.18f * walkAmp;

                pose.AddRotation(legName, 0f, sweepY * s, lift * s);
                pose.AddRotation(kneeName, 0f, 0f, -kneeFlex * s);
            }
        }
    }
}
