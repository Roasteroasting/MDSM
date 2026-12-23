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
        float t = mob.AnimTime * 0.68f + seed;
        float phase = mob.WalkPhase;
        float walkAmp = mob.Walking ? (mob.WalkBlend > 0.001f ? mob.WalkBlend : 1f) : mob.WalkBlend;

        // Gentle breathing & head tracking baseline.
        float breath = MathF.Sin(t * 2.0f) * idleFade;
        float breathBobY = breath * 0.010f;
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
                    legAmp: 0.56f, bounceHeight: 0.028f, bodyRoll: 0.032f, earBounce: 0.10f, tailSpeed: 0.95f, tailAmp: 0.16f);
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
                    legAmp: 0.58f, bounceHeight: 0.032f, bodyRoll: 0.040f, earBounce: 0.13f,
                    tailSpeed: 1.35f, tailAmp: mob.LoveSeconds > 0 ? 0.22f : 0.11f);
                break;

            case MobSpecies.Pig:
                AnimateQuadruped(pose, mob, "body", "head", "tail", "ear_left", "ear_right",
                    t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch,
                    legAmp: 0.62f, bounceHeight: 0.034f, bodyRoll: 0.044f, earBounce: 0.16f, tailSpeed: 1.75f, tailAmp: 0.13f);
                break;

            case MobSpecies.Chicken:
                AnimateChicken(pose, mob, t, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch);
                break;

            case MobSpecies.Zombie:
                AnimateZombie(pose, mob, t, idleFade, breath, phase, walkAmp, headYaw, headPitch);
                break;

            case MobSpecies.Skeleton:
                AnimateSkeleton(pose, t, idleFade, breath, phase, walkAmp, headYaw, headPitch);
                break;

            case MobSpecies.Spider:
                AnimateSpider(pose, t, idleFade, breath, phase, walkAmp, headYaw, headPitch);
                break;

            case MobSpecies.Deer:
                if (mob.Baby)
                {
                    pose.Hide("antler_left");
                    pose.Hide("antler_right");
                }
                AnimateQuadruped(pose, mob, "body", "head", "tail", "ear_left", "ear_right",
                    t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch,
                    legAmp: 0.64f, bounceHeight: 0.042f, bodyRoll: 0.024f, earBounce: 0.14f, tailSpeed: 1.5f, tailAmp: 0.18f);
                break;

            case MobSpecies.GrizzlyBear:
                AnimateQuadruped(pose, mob, "body", "head", "tail", "ear_left", "ear_right",
                    t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch,
                    legAmp: 0.44f, bounceHeight: 0.022f, bodyRoll: 0.055f, earBounce: 0.06f, tailSpeed: 0.7f, tailAmp: 0.08f);
                if (mob.AttackSwingProgress > 0.001f)
                {
                    float rear = MathF.Sin(mob.AttackSwingProgress * MathF.PI);
                    pose.AddRotation("body", 0.52f * rear, 0f, 0f);
                    pose.AddOffset("body", new Vector3(0f, 0.22f * rear, 0f));
                    pose.AddRotation("leg_fl", -0.85f * rear, 0f, 0f);
                    pose.AddRotation("leg_fr", -0.85f * rear, 0f, 0f);
                }
                break;

            case MobSpecies.MountainGoat:
                if (mob.Baby || mob.HornsRemaining == 0)
                {
                    pose.Hide("horn_left");
                    pose.Hide("horn_right");
                }
                else if (mob.HornsRemaining == 1)
                {
                    pose.Hide("horn_right");
                }
                AnimateQuadruped(pose, mob, "body", "head", "tail", "ear_left", "ear_right",
                    t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch,
                    legAmp: 0.60f, bounceHeight: 0.036f, bodyRoll: 0.034f, earBounce: 0.12f, tailSpeed: 1.4f, tailAmp: 0.14f);
                if (mob.IsChargeWindingUp)
                {
                    pose.AddRotation("head", -0.68f, 0f, 0f);
                    pose.AddOffset("body", new Vector3(0f, -0.06f, 0.05f));
                }
                else if (mob.IsCharging)
                {
                    pose.AddRotation("head", -0.85f, 0f, 0f);
                    pose.AddRotation("body", -0.14f, 0f, 0f);
                }
                break;

            case MobSpecies.DesertFox:
                AnimateQuadruped(pose, mob, "body", "head", "tail", "ear_left", "ear_right",
                    t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch,
                    legAmp: 0.72f, bounceHeight: 0.036f, bodyRoll: 0.028f, earBounce: 0.18f, tailSpeed: 1.65f, tailAmp: 0.22f);
                if (MathF.Abs(mob.HeadTilt) > 0.01f)
                    pose.AddRotation("head", 0f, 0f, mob.HeadTilt);
                break;

            case MobSpecies.MarshFrog:
                float frogAir = mob.Grounded ? 0f : 1f;
                pose.AddOffset("body", new Vector3(0f, breath * 0.016f + frogAir * 0.06f, 0f));
                pose.AddRotation("body", frogAir * 0.22f, 0f, 0f);
                pose.AddOffset("leg_bl", new Vector3(0f, frogAir * 0.06f, 0f));
                pose.AddOffset("leg_br", new Vector3(0f, frogAir * 0.06f, 0f));
                pose.AddRotation("leg_bl", -0.35f * frogAir, 0f, 0f);
                pose.AddRotation("leg_br", -0.35f * frogAir, 0f, 0f);
                pose.AddRotation("leg_fl", 0.30f * frogAir, 0f, 0f);
                pose.AddRotation("leg_fr", 0.30f * frogAir, 0f, 0f);
                pose.AddRotation("head", headPitch * 0.6f, headYaw * 0.5f, 0f);
                break;

            case MobSpecies.Wolf:
            case MobSpecies.Coyote:
                AnimateQuadruped(pose, mob, "body", "head", "tail", "ear_left", "ear_right",
                    t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch,
                    legAmp: 0.68f, bounceHeight: 0.032f, bodyRoll: 0.030f, earBounce: 0.10f,
                    tailSpeed: mob.IsAggro ? 2.4f : 1.15f, tailAmp: mob.IsAggro ? 0.24f : 0.14f);
                if (mob.AttackSwingProgress > 0.001f)
                {
                    float bite = MathF.Sin(mob.AttackSwingProgress * MathF.PI);
                    pose.AddRotation("head", -0.35f * bite, 0f, 0f);
                }
                break;

            case MobSpecies.Slime:
                if (mob.SlimeChilled)
                {
                    pose.Hide("face_awake");
                    pose.Show("face_sleepy");
                    float slow = MathF.Sin(t * 0.9f) * 0.055f;
                    pose.SetScale("body", new Vector3(1.10f + slow, 0.78f - slow * 0.7f, 1.10f + slow));
                }
                else
                {
                    pose.Show("face_awake");
                    pose.Hide("face_sleepy");
                    float bounce = mob.Grounded ? MathF.Sin(t * 2.2f) * 0.06f : Math.Clamp(mob.VelocityY * 0.06f, -0.18f, 0.24f);
                    float sy = 1f + bounce;
                    float sxz = 1f / MathF.Sqrt(Math.Max(0.6f, sy));
                    pose.SetScale("body", new Vector3(sxz, sy, sxz));
                }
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
        float pitchX = MathF.Cos(phase * 2f) * 0.020f * walkAmp;

        pose.AddOffset(bodyBone, new Vector3(0f, breathBobY + bounceY, 0f));
        pose.AddRotation(bodyBone, pitchX + breath * 0.012f, 0f, rollZ);

        // Head tracks player smoothly with natural breathing counter-bob and trot nod.
        float headNod = MathF.Sin(phase * 2f) * 0.042f * walkAmp - breath * 0.016f;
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

        // Periodic ear twitches (sparse, relaxed flicks so they feel organic, not jittery).
        float lEnv = MathF.Pow(Math.Max(0f, MathF.Sin(t * 0.58f + seed)), 14f);
        float rEnv = MathF.Pow(Math.Max(0f, MathF.Sin(t * 0.49f + seed + 2.4f)), 14f);
        float lTwitch = lEnv * MathF.Sin(t * 15f) * 0.22f * idleFade;
        float rTwitch = rEnv * MathF.Sin(t * 14f + 1.1f) * 0.22f * idleFade;
        float strideEar = MathF.Abs(MathF.Sin(phase)) * earBounce * walkAmp;
        pose.AddRotation(earLeft, 0f, 0f, -strideEar + lTwitch);
        pose.AddRotation(earRight, 0f, 0f, strideEar - rTwitch);

        // Calm, lazy tail swish using constant oscillation frequency (no time-varying FM sweep).
        float swishFlick = mob.Species == MobSpecies.Cow
            ? MathF.Pow(Math.Max(0f, MathF.Sin(t * 0.42f + seed + 1.3f)), 10f) * MathF.Sin(t * 5.0f) * 0.16f
            : 0f;
        float tailYaw = (MathF.Sin(t * tailSpeed) * tailAmp * idleFade + swishFlick * idleFade) + MathF.Sin(phase) * 0.10f * walkAmp;
        float tailPitch = MathF.Cos(t * tailSpeed * 0.5f) * 0.05f * idleFade + walkAmp * 0.08f;
        pose.AddRotation(tailBone, tailPitch, tailYaw, tailYaw * 0.22f);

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
        float swing = MathF.Sin(phase) * 0.66f * walkAmp;
        float hopY = MathF.Abs(MathF.Sin(phase)) * 0.025f * walkAmp;
        float rollZ = MathF.Sin(phase) * 0.045f * walkAmp;

        pose.AddOffset("body", new Vector3(0f, breathBobY * 0.7f + hopY, 0f));
        pose.AddRotation("body", breath * 0.016f, 0f, rollZ);

        // Gentle chicken head-bob forward & back during strut.
        float bobZ = MathF.Cos(phase * 2f) * 0.026f * walkAmp;
        float bobPitch = MathF.Cos(phase * 2f) * 0.09f * walkAmp;
        pose.AddOffset("head", new Vector3(0f, 0f, bobZ));
        pose.AddRotation("head", headPitch + bobPitch, headYaw, -rollZ * 0.3f);

        // Flared tail gentle bob.
        float tailBob = MathF.Sin(t * 1.8f) * 0.05f * idleFade + MathF.Sin(phase * 2f) * 0.10f * walkAmp;
        pose.AddRotation("tail", tailBob, MathF.Sin(t * 1.4f) * 0.04f * idleFade, 0f);

        // Wings flutter energetically when falling/gliding; subtle spread bounce when strutting.
        bool falling = !mob.Grounded && mob.VelocityY < -0.25f;
        float flapAngle;
        if (falling)
            flapAngle = 0.68f + MathF.Sin(t * 22f) * 0.55f;
        else
            flapAngle = 0.05f * idleFade + (0.06f + MathF.Abs(MathF.Sin(phase)) * 0.18f) * walkAmp;
        pose.AddRotation("wing_left", 0f, 0f, flapAngle);
        pose.AddRotation("wing_right", 0f, 0f, -flapAngle);

        pose.AddRotation("leg_left", swing, 0f, 0f);
        pose.AddRotation("leg_right", -swing, 0f, 0f);
    }

    private static void AnimateZombie(
        MobPose pose,
        PassiveMob mob,
        float t,
        float idleFade,
        float breath,
        float phase,
        float walkAmp,
        float headYaw,
        float headPitch)
    {
        float swing = MathF.Sin(phase) * 0.54f * walkAmp;
        float shambleRoll = (MathF.Sin(phase) * 0.068f * walkAmp) + (MathF.Sin(t * 0.95f) * 0.020f * idleFade);
        float shambleBob = MathF.Abs(MathF.Sin(phase)) * 0.024f * walkAmp + breath * 0.006f;

        float attack = mob.AttackSwingProgress;
        float attackArmPitch = 0f, attackArmYaw = 0f, attackTorsoPitch = 0f, attackTorsoYaw = 0f;
        if (attack > 0.001f)
        {
            float p = Math.Clamp(attack, 0f, 1f);
            float env = MathF.Sin(p * MathF.PI);
            // Brief wind-up raise (+X tips arms up), then snappy downward forward slam (-X).
            if (p < 0.32f)
            {
                float w = p / 0.32f;
                float s = w * w;
                attackArmPitch = 0.65f * s;
                attackTorsoPitch = 0.14f * s;
                attackTorsoYaw = 0.12f * s;
            }
            else
            {
                float w = (p - 0.32f) / 0.68f;
                float strike = MathF.Sin(w * MathF.PI);
                attackArmPitch = MathHelper.Lerp(0.65f, -0.78f, MathF.Min(1f, w * 2.2f)) * (1f - w * w);
                attackArmYaw = -0.14f * strike;
                attackTorsoPitch = -0.22f * strike;
                attackTorsoYaw = -0.18f * strike;
            }
            attackArmPitch *= env * 0.4f + 0.6f;
        }

        pose.AddOffset("torso", new Vector3(0f, shambleBob, 0f));
        pose.AddRotation("torso", -0.03f * walkAmp + breath * 0.014f + attackTorsoPitch, MathF.Sin(phase) * 0.048f * walkAmp + attackTorsoYaw, shambleRoll);

        pose.AddRotation("head", headPitch - breath * 0.024f - attackTorsoPitch * 0.4f, headYaw, -shambleRoll * 0.6f + MathF.Sin(t * 0.7f) * 0.032f * idleFade);

        // Outstretched arms sway asynchronously forward along -Z without dropping below horizontal unless swinging.
        float armBobL = MathF.Sin(t * 1.6f) * 0.045f * idleFade + MathF.Sin(phase) * 0.07f * walkAmp;
        float armBobR = MathF.Cos(t * 1.5f) * 0.045f * idleFade - MathF.Sin(phase) * 0.07f * walkAmp;
        pose.AddRotation("arm_left", armBobL + attackArmPitch * 0.85f, 0.03f * idleFade + attackArmYaw, 0f);
        pose.AddRotation("arm_right", armBobR + attackArmPitch, -0.03f * idleFade - attackArmYaw, 0f);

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
        float swing = MathF.Sin(phase) * 0.52f * walkAmp;
        float bob = MathF.Abs(MathF.Sin(phase)) * 0.018f * walkAmp + breath * 0.005f;

        pose.AddOffset("torso", new Vector3(0f, bob, 0f));
        pose.AddRotation("torso", breath * 0.008f, MathF.Sin(phase) * 0.032f * walkAmp, MathF.Sin(phase) * 0.028f * walkAmp);
        pose.AddRotation("head", headPitch, headYaw, MathF.Sin(t * 0.75f) * 0.024f * idleFade);

        // Slight dry-bone bow sway on arms while keeping bow grip (arm_right, mob's -X left hand) reliably aimed forward.
        float sway = MathF.Sin(t * 1.4f) * 0.032f * idleFade;
        pose.AddRotation("arm_right", sway + MathF.Sin(phase) * 0.045f * walkAmp, 0f, 0f);
        pose.AddRotation("arm_left", -sway - MathF.Sin(phase) * 0.11f * walkAmp, 0f, 0f);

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
        float bodyBounce = MathF.Abs(MathF.Sin(phase * 2f)) * 0.016f * walkAmp;
        pose.AddOffset("thorax", new Vector3(0f, bodyBounce + breath * 0.005f, 0f));
        pose.AddRotation("abdomen", MathF.Sin(t * 1.9f) * 0.042f * idleFade + MathF.Sin(phase * 2f) * 0.045f * walkAmp,
            MathF.Cos(t * 0.95f) * 0.032f * idleFade, 0f);

        pose.AddRotation("head", headPitch * 0.5f, headYaw * 0.55f, 0f);

        // Mandible / fang twitch.
        float fangTwitch = MathF.Sin(t * 3.8f) * 0.06f * idleFade;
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
                float sweepY = MathF.Sin(legPhase) * 0.20f * walkAmp;
                // Only lift legs upward when swinging forward (never push tips below ground).
                float lift = Math.Max(0f, MathF.Cos(legPhase)) * 0.18f * walkAmp;
                float kneeFlex = Math.Max(0f, MathF.Cos(legPhase)) * 0.15f * walkAmp;

                pose.AddRotation(legName, 0f, sweepY * s, lift * s);
                pose.AddRotation(kneeName, 0f, 0f, -kneeFlex * s);
            }
        }
    }
}
