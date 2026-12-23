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
        float headYaw = mob.Species == MobSpecies.Owl
            ? Math.Clamp(mob.HeadYawOffset, -2.35f, 2.35f)
            : Math.Clamp(mob.HeadYawOffset, -1.05f, 1.05f);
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
                    pose.Show("fawn_spots");
                }
                else
                {
                    pose.Show("antler_left");
                    pose.Show("antler_right");
                    pose.Hide("fawn_spots");
                }
                AnimateDeer(pose, mob, t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch);
                break;

            case MobSpecies.GrizzlyBear:
                AnimateGrizzlyBear(pose, mob, t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch);
                break;

            case MobSpecies.MountainGoat:
                AnimateMountainGoat(pose, mob, t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch);
                break;

            case MobSpecies.DesertFox:
                AnimateDesertFox(pose, mob, t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch);
                break;

            case MobSpecies.MarshFrog:
                AnimateMarshFrog(pose, mob, t, seed, idleFade, breath, headYaw, headPitch);
                break;

            case MobSpecies.Wolf:
                AnimateCanine(pose, mob, t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch,
                    isCoyote: false);
                break;

            case MobSpecies.Coyote:
                AnimateCanine(pose, mob, t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch,
                    isCoyote: true);
                break;

            case MobSpecies.Slime:
                AnimateSlime(pose, mob, t, idleFade);
                break;

            case MobSpecies.Tiger:
                AnimateTiger(pose, mob, t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch);
                break;

            case MobSpecies.Rabbit:
                AnimateRabbit(pose, mob, t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch);
                break;

            case MobSpecies.Pheasant:
                AnimateGameBird(pose, mob, t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch, isTurkey: false);
                break;

            case MobSpecies.Turkey:
                AnimateGameBird(pose, mob, t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch, isTurkey: true);
                break;

            case MobSpecies.Robin:
                pose.RootScale *= 0.75f;
                AnimateFlyingBird(pose, mob, t, seed, idleFade, breath, phase, walkAmp, headYaw, headPitch, isCorvid: false, isOwl: false);
                break;

            case MobSpecies.Cardinal:
                pose.RootScale *= 0.76f;
                AnimateFlyingBird(pose, mob, t, seed, idleFade, breath, phase, walkAmp, headYaw, headPitch, isCorvid: false, isOwl: false);
                break;

            case MobSpecies.BlueJay:
                pose.RootScale *= 0.78f;
                AnimateFlyingBird(pose, mob, t, seed, idleFade, breath, phase, walkAmp, headYaw, headPitch, isCorvid: false, isOwl: false);
                break;

            case MobSpecies.Goldfinch:
                pose.RootScale *= 0.72f;
                AnimateFlyingBird(pose, mob, t, seed, idleFade, breath, phase, walkAmp, headYaw, headPitch, isCorvid: false, isOwl: false);
                break;

            case MobSpecies.Crow:
                AnimateFlyingBird(pose, mob, t, seed, idleFade, breath, phase, walkAmp, headYaw, headPitch, isCorvid: true, isOwl: false);
                break;

            case MobSpecies.Raven:
                AnimateFlyingBird(pose, mob, t, seed, idleFade, breath, phase, walkAmp, headYaw, headPitch, isCorvid: true, isOwl: false);
                break;

            case MobSpecies.Owl:
                AnimateFlyingBird(pose, mob, t, seed, idleFade, breath, phase, walkAmp, headYaw, headPitch, isCorvid: false, isOwl: true);
                break;
        }
    }

    private static void AnimateTiger(
        MobPose pose, PassiveMob mob, float t, float seed, float idleFade,
        float breath, float breathBobY, float phase, float walkAmp, float headYaw, float headPitch)
    {
        bool stalk = mob.IsStalking && !mob.IsAggro;
        bool pounce = mob.IsAggro && !mob.Grounded;
        float swing = MathF.Sin(phase) * (stalk ? 0.42f : 0.68f) * walkAmp;
        float bounceY = MathF.Abs(MathF.Sin(phase)) * (stalk ? 0.015f : 0.036f) * walkAmp;
        float crouchY = stalk ? -0.10f : mob.IsAggro ? -0.04f : 0f;

        pose.AddOffset("body", new Vector3(0f, breathBobY + bounceY + crouchY, 0f));
        float pouncePitch = pounce ? Math.Clamp(mob.VelocityY * 0.07f, -0.32f, 0.34f) : 0f;
        pose.AddRotation("body", pouncePitch + MathF.Cos(phase * 2f) * 0.018f * walkAmp + breath * 0.008f, 0f, MathF.Sin(phase) * 0.025f * walkAmp);

        float swipe = mob.AttackSwingProgress > 0.001f ? MathF.Sin(mob.AttackSwingProgress * MathF.PI) : 0f;
        pose.AddRotation("head", headPitch + (stalk ? -0.16f : 0f) - 0.34f * swipe, headYaw, 0f);

        float earPin = (stalk || mob.IsAggro) ? -0.50f : 0f;
        pose.AddRotation("ear_left", earPin, 0f, -MathF.Abs(MathF.Sin(phase)) * 0.08f * walkAmp);
        pose.AddRotation("ear_right", earPin, 0f, MathF.Abs(MathF.Sin(phase)) * 0.08f * walkAmp);

        // Two-segment serpentine tail wave.
        float tailSpeed = mob.IsAggro ? 2.6f : stalk ? 1.8f : 1.15f;
        float t1 = MathF.Sin(t * tailSpeed + seed) * 0.22f * idleFade;
        float t2 = MathF.Sin(t * tailSpeed + seed - 1.1f) * 0.34f * idleFade;
        pose.AddRotation("tail", stalk ? 0.10f : MathF.Cos(t * 0.6f) * 0.05f * idleFade, t1, 0f);
        pose.AddRotation("tail_tip", MathF.Cos(t * tailSpeed + seed - 0.8f) * 0.08f * idleFade, t2, 0f);

        if (pounce)
        {
            pose.AddRotation("leg_fl", 0.72f, 0f, 0f);
            pose.AddRotation("leg_fr", 0.65f, 0f, 0f);
            pose.AddRotation("leg_bl", -0.82f, 0f, 0f);
            pose.AddRotation("leg_br", -0.75f, 0f, 0f);
        }
        else
        {
            pose.AddRotation("leg_fl", swing, 0f, 0f);
            pose.AddRotation("leg_br", swing, 0f, 0f);
            pose.AddRotation("leg_fr", -swing, 0f, 0f);
            pose.AddRotation("leg_bl", -swing, 0f, 0f);
        }
    }

    private static void AnimateRabbit(
        MobPose pose, PassiveMob mob, float t, float seed, float idleFade,
        float breath, float breathBobY, float phase, float walkAmp, float headYaw, float headPitch)
    {
        bool airborne = !mob.Grounded;
        float snoutTwitch = MathF.Sin(t * 7.5f + seed) * 0.015f * idleFade;
        pose.AddOffset("snout", new Vector3(0f, snoutTwitch, 0f));

        float earFlick = MathF.Pow(Math.Max(0f, MathF.Sin(t * 0.65f + seed)), 10f) * MathF.Sin(t * 14f) * 0.22f * idleFade;
        pose.AddRotation("ear_left", -0.10f * walkAmp + earFlick, 0f, -0.08f * walkAmp);
        pose.AddRotation("ear_right", -0.10f * walkAmp - earFlick * 0.6f, 0f, 0.08f * walkAmp);
        pose.AddRotation("tail", MathF.Sin(phase * 2f) * 0.14f * walkAmp, 0f, 0f);

        if (airborne)
        {
            float pitch = Math.Clamp(mob.VelocityY * 0.09f, -0.35f, 0.42f);
            pose.AddOffset("body", new Vector3(0f, 0.04f, 0f));
            pose.AddRotation("body", pitch, 0f, 0f);
            pose.AddRotation("head", headPitch - pitch * 0.45f, headYaw, 0f);
            pose.AddRotation("leg_fl", 0.65f, 0f, 0f);
            pose.AddRotation("leg_fr", 0.65f, 0f, 0f);
            pose.AddRotation("leg_bl", -0.95f, 0f, 0f);
            pose.AddRotation("leg_br", -0.95f, 0f, 0f);
        }
        else
        {
            // Speed-calibrated scamper/walk: alternating front paws + bounding rear pair.
            float fSwing = MathF.Sin(phase) * 0.65f * walkAmp;
            float bSwing = MathF.Sin(phase + 0.55f) * 0.72f * walkAmp;
            float hopBob = MathF.Abs(MathF.Sin(phase)) * 0.032f * walkAmp;
            pose.AddOffset("body", new Vector3(0f, breathBobY * 0.6f + hopBob, 0f));
            pose.AddRotation("body", MathF.Cos(phase) * 0.06f * walkAmp, 0f, 0f);
            pose.AddRotation("head", headPitch + MathF.Sin(phase * 2f) * 0.04f * walkAmp, headYaw, 0f);
            pose.AddRotation("leg_fl", fSwing, 0f, 0f);
            pose.AddRotation("leg_fr", -fSwing, 0f, 0f);
            pose.AddRotation("leg_bl", bSwing, 0f, 0f);
            pose.AddRotation("leg_br", bSwing * 0.92f, 0f, 0f);
        }
    }

    private static void AnimateGameBird(
        MobPose pose, PassiveMob mob, float t, float seed, float idleFade,
        float breath, float breathBobY, float phase, float walkAmp, float headYaw, float headPitch, bool isTurkey)
    {
        bool flutter = mob.FlightState == BirdFlightState.FlutterGlide;
        float swing = MathF.Sin(phase) * (isTurkey ? 0.52f : 0.66f) * walkAmp;
        float bob = MathF.Abs(MathF.Sin(phase)) * (isTurkey ? 0.032f : 0.026f) * walkAmp;
        pose.AddOffset("body", new Vector3(0f, breathBobY * 0.7f + bob, 0f));
        pose.AddRotation("body", breath * 0.015f, 0f, MathF.Sin(phase) * (isTurkey ? 0.055f : 0.038f) * walkAmp);

        float peckDip = mob.PeckTimer > 0f ? MathF.Sin(mob.PeckTimer / 0.65f * MathF.PI) * 0.78f : 0f;
        float headBob = MathF.Cos(phase * 2f) * 0.09f * walkAmp;
        pose.AddRotation("neck", -peckDip * 0.55f + headBob * 0.4f, headYaw * 0.35f, 0f);
        pose.AddRotation("head", headPitch - peckDip * 0.45f + headBob * 0.6f, headYaw * 0.65f, 0f);

        if (isTurkey)
        {
            float snoodWobble = MathF.Sin(t * 3.8f + seed) * 0.08f * idleFade + MathF.Sin(phase) * 0.16f * walkAmp;
            pose.AddRotation("snood", 0f, 0f, snoodWobble);
            float fan = 1f + mob.TailFlare * 0.35f;
            pose.SetScale("tail", new Vector3(fan, fan, 1f));
            pose.AddRotation("tail", -mob.TailFlare * 0.25f + MathF.Sin(t * 1.4f) * 0.04f * idleFade, 0f, 0f);
        }
        else
        {
            pose.AddRotation("tail", MathF.Sin(t * 1.5f + seed) * 0.05f * idleFade + MathF.Sin(phase * 2f) * 0.08f * walkAmp, 0f, 0f);
        }

        float flap = flutter
            ? 0.72f + MathF.Sin(mob.WingFlapPhase) * 0.68f
            : 0.04f * idleFade + MathF.Abs(MathF.Sin(phase)) * 0.16f * walkAmp;
        pose.AddRotation("wing_left", 0f, 0f, flap);
        pose.AddRotation("wing_right", 0f, 0f, -flap);
        pose.AddRotation("leg_left", flutter ? 0.45f : swing, 0f, 0f);
        pose.AddRotation("leg_right", flutter ? 0.45f : -swing, 0f, 0f);
    }

    private static void AnimateFlyingBird(
        MobPose pose, PassiveMob mob, float t, float seed, float idleFade,
        float breath, float phase, float walkAmp, float headYaw, float headPitch, bool isCorvid, bool isOwl)
    {
        bool flying = mob.FlightState == BirdFlightState.Flying;
        bool perched = mob.FlightState == BirdFlightState.Perched;

        if (isOwl)
        {
            if (mob.OwlSleeping)
            {
                pose.Hide("eyes_open");
                pose.Show("eyes_closed");
            }
            else
            {
                pose.Show("eyes_open");
                pose.Hide("eyes_closed");
            }
            float earPerk = MathF.Sin(t * 0.9f + seed) * 0.05f * idleFade;
            pose.AddRotation("ear_left", 0f, 0f, earPerk);
            pose.AddRotation("ear_right", 0f, 0f, -earPerk);
        }

        if (flying)
        {
            float flapAmp = isOwl ? 0.62f : isCorvid ? 0.78f : 0.95f;
            float flap = 0.25f + MathF.Sin(mob.WingFlapPhase) * flapAmp;
            pose.AddRotation("body", -0.18f, 0f, mob.FlightBank);
            pose.AddRotation("wing_left", 0f, 0f, flap);
            pose.AddRotation("wing_right", 0f, 0f, -flap);
            pose.AddRotation("tail", -0.15f + MathF.Sin(mob.WingFlapPhase * 0.5f) * 0.08f, 0f, 0f);
            pose.AddRotation("leg_left", 0.95f, 0f, 0f);
            pose.AddRotation("leg_right", 0.95f, 0f, 0f);
            pose.AddRotation("head", headPitch * 0.4f + 0.14f, headYaw * 0.4f, -mob.FlightBank * 0.4f);
            return;
        }

        float peckDip = !perched && mob.PeckTimer > 0f ? MathF.Sin(mob.PeckTimer / 0.55f * MathF.PI) * 0.85f : 0f;
        float hop = !perched ? MathF.Abs(MathF.Sin(phase)) * 0.032f * walkAmp : 0f;
        float swing = !perched ? MathF.Sin(phase) * (isCorvid ? 0.58f : 0.48f) * walkAmp : 0f;

        pose.AddOffset("body", new Vector3(0f, breath * 0.008f + hop, 0f));
        pose.AddRotation("body", -peckDip * 0.35f + breath * 0.015f, 0f, perched ? 0f : MathF.Sin(phase) * 0.035f * walkAmp);
        pose.AddRotation("head", headPitch - peckDip * 0.55f, headYaw, MathF.Sin(t * 0.8f + seed) * (isOwl ? 0.04f : 0.07f) * idleFade);
        pose.AddRotation("wing_left", 0f, 0f, 0.04f * idleFade);
        pose.AddRotation("wing_right", 0f, 0f, -0.04f * idleFade);
        pose.AddRotation("tail", MathF.Sin(t * 2.2f + seed) * 0.06f * idleFade + (peckDip > 0f ? 0.22f : 0f), 0f, 0f);
        pose.AddRotation("leg_left", swing, 0f, 0f);
        pose.AddRotation("leg_right", -swing, 0f, 0f);
    }

    private static readonly string[] SpiderLegLeft = { "leg_l0", "leg_l1", "leg_l2", "leg_l3" };
    private static readonly string[] SpiderLegRight = { "leg_r0", "leg_r1", "leg_r2", "leg_r3" };
    private static readonly string[] SpiderKneeLeft = { "knee_l0", "knee_l1", "knee_l2", "knee_l3" };
    private static readonly string[] SpiderKneeRight = { "knee_r0", "knee_r1", "knee_r2", "knee_r3" };

    private static void AnimateDeer(
        MobPose pose, PassiveMob mob, float t, float seed, float idleFade,
        float breath, float breathBobY, float phase, float walkAmp, float headYaw, float headPitch)
    {
        if (mob.IsPanicking)
        {
            // Rapid bounding gallop: front pair & hind pair phase-offset, tail flicked sharply upward!
            float g = phase * 1.05f;
            float fSwing = MathF.Sin(g) * 0.85f;
            float bSwing = MathF.Sin(g + 1.1f) * 0.88f;
            float bodyPitch = MathF.Cos(g) * 0.16f;
            float bodyBounce = MathF.Abs(MathF.Sin(g)) * 0.09f;
            pose.AddOffset("body", new Vector3(0f, bodyBounce, 0f));
            pose.AddRotation("body", bodyPitch, 0f, MathF.Sin(g) * 0.025f);
            pose.AddRotation("leg_fl", fSwing, 0f, 0f);
            pose.AddRotation("leg_fr", fSwing + 0.12f, 0f, 0f);
            pose.AddRotation("leg_bl", -bSwing, 0f, 0f);
            pose.AddRotation("leg_br", -bSwing - 0.12f, 0f, 0f);
            // Alert head & white tail flag flashed upright!
            pose.AddRotation("neck", -0.12f + headPitch * 0.35f, headYaw * 0.3f, 0f);
            pose.AddRotation("head", 0.14f + headPitch * 0.45f, headYaw * 0.55f, 0f);
            pose.AddRotation("tail", 1.35f, MathF.Sin(g) * 0.14f, 0f);
            pose.AddRotation("ear_left", -0.25f, 0f, -0.18f);
            pose.AddRotation("ear_right", -0.25f, 0f, 0.18f);
            return;
        }
        // Graceful high-stepping trot with split neck/head grazing dip & ear twitches.
        float swing = MathF.Sin(phase) * 0.72f * walkAmp;
        float bounceY = MathF.Abs(MathF.Sin(phase)) * 0.048f * walkAmp;
        float rollZ = MathF.Sin(phase) * 0.022f * walkAmp;
        pose.AddOffset("body", new Vector3(0f, breathBobY + bounceY, 0f));
        pose.AddRotation("body", MathF.Cos(phase * 2f) * 0.022f * walkAmp + breath * 0.01f, 0f, rollZ);
        pose.AddRotation("neck", headPitch * 0.55f - breath * 0.012f, headYaw * 0.4f, 0f);
        pose.AddRotation("head", headPitch * 0.55f + MathF.Sin(phase * 2f) * 0.036f * walkAmp, headYaw * 0.6f, -rollZ * 0.4f);
        if (mob.Baby) pose.AddOffset("head", new Vector3(0f, -0.02f, 0.025f));
        float lEnv = MathF.Pow(Math.Max(0f, MathF.Sin(t * 0.62f + seed)), 12f);
        float rEnv = MathF.Pow(Math.Max(0f, MathF.Sin(t * 0.53f + seed + 2.1f)), 12f);
        pose.AddRotation("ear_left", 0f, 0f, -MathF.Abs(MathF.Sin(phase)) * 0.14f * walkAmp + lEnv * MathF.Sin(t * 16f) * 0.28f * idleFade);
        pose.AddRotation("ear_right", 0f, 0f, MathF.Abs(MathF.Sin(phase)) * 0.14f * walkAmp - rEnv * MathF.Sin(t * 15f) * 0.28f * idleFade);
        pose.AddRotation("tail", MathF.Cos(t * 0.7f) * 0.05f * idleFade + 0.12f * walkAmp, MathF.Sin(t * 1.4f) * 0.18f * idleFade, 0f);
        pose.AddRotation("leg_fl", swing, 0f, 0f);
        pose.AddRotation("leg_br", swing, 0f, 0f);
        pose.AddRotation("leg_fr", -swing, 0f, 0f);
        pose.AddRotation("leg_bl", -swing, 0f, 0f);
    }

    private static void AnimateGrizzlyBear(
        MobPose pose, PassiveMob mob, float t, float seed, float idleFade,
        float breath, float breathBobY, float phase, float walkAmp, float headYaw, float headPitch)
    {
        // Heavy rolling lumbering walk with pronounced side-to-side body roll.
        float swing = MathF.Sin(phase) * 0.46f * walkAmp;
        float rollZ = MathF.Sin(phase) * 0.078f * walkAmp;
        float bounceY = MathF.Abs(MathF.Sin(phase)) * 0.024f * walkAmp;
        float rear = mob.AttackSwingProgress > 0.001f ? MathF.Sin(mob.AttackSwingProgress * MathF.PI) : 0f;
        float swipe = mob.AttackSwingProgress > 0.001f ? MathF.Sin(mob.AttackSwingProgress * MathF.PI * 2f) : 0f;

        pose.AddOffset("body", new Vector3(0f, breathBobY + bounceY, 0f));
        // Positive-X rotation tips the hip-pivoted torso upward ~48-52° onto the planted hind legs!
        pose.AddRotation("body", 0.88f * rear + MathF.Cos(phase * 2f) * 0.018f * walkAmp + breath * 0.012f, 0f, rollZ);
        // Sniffing bob when idle + keep head relatively level while rearing up to swipe!
        float sniffBob = MathF.Sin(t * 3.1f + seed) * 0.025f * Math.Max(0f, -headPitch) * 3f;
        pose.AddRotation("head", headPitch - 0.58f * rear + sniffBob, headYaw, -rollZ * 0.4f);
        pose.AddRotation("tail", MathF.Cos(t * 0.6f) * 0.04f * idleFade, MathF.Sin(t * 0.8f) * 0.08f * idleFade, 0f);
        pose.AddRotation("ear_left", 0f, 0f, -MathF.Abs(MathF.Sin(phase)) * 0.06f * walkAmp);
        pose.AddRotation("ear_right", 0f, 0f, MathF.Abs(MathF.Sin(phase)) * 0.06f * walkAmp);
        // Front paws attached to body: swing down in heavy alternating paw swipe during rear-up!
        pose.AddRotation("leg_fl", swing * (1f - rear) + (-0.95f * rear + swipe * 0.55f), 0f, 0.14f * rear);
        pose.AddRotation("leg_fr", -swing * (1f - rear) + (-0.95f * rear - swipe * 0.55f), 0f, -0.14f * rear);
        // Planted hind legs stay grounded during rear-up.
        pose.AddRotation("leg_bl", -swing * (1f - rear * 0.85f), 0f, 0f);
        pose.AddRotation("leg_br", swing * (1f - rear * 0.85f), 0f, 0f);
    }

    private static void AnimateMountainGoat(
        MobPose pose, PassiveMob mob, float t, float seed, float idleFade,
        float breath, float breathBobY, float phase, float walkAmp, float headYaw, float headPitch)
    {
        if (mob.Baby || mob.HornsRemaining == 0) { pose.Hide("horn_left"); pose.Hide("horn_right"); }
        else if (mob.HornsRemaining == 1) { pose.Hide("horn_right"); }

        bool airborne = !mob.Grounded;
        float tuck = airborne ? 1f : 0f;
        float squash = mob.LandingSquash;
        float swing = MathF.Sin(phase) * 0.62f * walkAmp * (1f - tuck);
        float bounceY = MathF.Abs(MathF.Sin(phase)) * 0.044f * walkAmp * (1f - tuck) - squash * 0.055f;

        pose.AddOffset("body", new Vector3(0f, breathBobY + bounceY, 0f));
        float airPitch = airborne ? Math.Clamp(mob.VelocityY * 0.05f, -0.28f, 0.30f) : 0f;
        pose.AddRotation("body", airPitch + (mob.IsCharging ? -0.18f : 0f) + breath * 0.01f, 0f, MathF.Sin(phase) * 0.036f * walkAmp * (1f - tuck));

        // Idle chew wiggle on chin beard!
        float chew = MathF.Sin(t * 3.8f + seed) * (mob.Walking ? 0.03f : 0.08f) * idleFade;
        pose.AddRotation("beard", chew, MathF.Sin(t * 2.4f + seed) * 0.06f * idleFade, 0f);

        float chargePitch = mob.IsCharging ? -0.82f : mob.IsChargeWindingUp ? -0.76f : 0f;
        if (mob.IsChargeWindingUp) pose.AddOffset("body", new Vector3(0f, -0.065f, 0.055f));
        pose.AddRotation("head", headPitch + chargePitch + MathF.Sin(phase * 2f) * 0.04f * walkAmp, headYaw, 0f);
        pose.AddRotation("tail", MathF.Cos(t * 1.2f) * 0.06f * idleFade + 0.14f * walkAmp, MathF.Sin(t * 1.5f) * 0.14f * idleFade, 0f);
        pose.AddRotation("ear_left", 0f, 0f, -MathF.Abs(MathF.Sin(phase)) * 0.12f * walkAmp);
        pose.AddRotation("ear_right", 0f, 0f, MathF.Abs(MathF.Sin(phase)) * 0.12f * walkAmp);

        // Tucked legs during dramatic cliff jumps!
        pose.AddRotation("leg_fl", swing + 0.85f * tuck, 0f, 0f);
        pose.AddRotation("leg_fr", -swing + 0.85f * tuck, 0f, 0f);
        pose.AddRotation("leg_bl", -swing - 0.82f * tuck, 0f, 0f);
        pose.AddRotation("leg_br", swing - 0.82f * tuck, 0f, 0f);
    }

    private static void AnimateDesertFox(
        MobPose pose, PassiveMob mob, float t, float seed, float idleFade,
        float breath, float breathBobY, float phase, float walkAmp, float headYaw, float headPitch)
    {
        bool airborne = !mob.Grounded;
        float swing = MathF.Sin(phase) * 0.78f * walkAmp;
        float bounceY = MathF.Abs(MathF.Sin(phase)) * 0.040f * walkAmp;
        float pouncePitch = airborne ? Math.Clamp(mob.VelocityY * 0.065f, -0.34f, 0.34f) : 0f;

        pose.AddOffset("body", new Vector3(0f, breathBobY + bounceY, 0f));
        pose.AddRotation("body", pouncePitch + MathF.Cos(phase * 2f) * 0.025f * walkAmp, 0f, MathF.Sin(phase) * 0.03f * walkAmp);
        // Curious head-tilt (±18-25° Z-roll) + alert independent fennec ear swivels!
        pose.AddRotation("head", headPitch + MathF.Sin(phase * 2f) * 0.035f * walkAmp, headYaw, mob.HeadTilt);
        float earSwivelL = MathF.Sin(t * 1.1f + seed) * 0.14f * idleFade;
        float earSwivelR = MathF.Sin(t * 0.9f + seed + 1.8f) * 0.14f * idleFade;
        pose.AddRotation("ear_left", earSwivelL * 0.6f, earSwivelL, -MathF.Abs(MathF.Sin(phase)) * 0.18f * walkAmp);
        pose.AddRotation("ear_right", earSwivelR * 0.6f, -earSwivelR, MathF.Abs(MathF.Sin(phase)) * 0.18f * walkAmp);
        // Jaunty tail bob (straightens as counterweight during pounce-hop!)
        float tailStraight = airborne ? 0.25f : MathF.Cos(t * 1.2f) * 0.08f * idleFade + 0.14f * walkAmp;
        pose.AddRotation("tail", tailStraight, MathF.Sin(t * 1.75f) * 0.24f * idleFade + MathF.Sin(phase) * 0.16f * walkAmp, 0f);
        if (airborne)
        {
            pose.AddRotation("leg_fl", 0.55f, 0f, 0f);
            pose.AddRotation("leg_fr", 0.55f, 0f, 0f);
            pose.AddRotation("leg_bl", -0.60f, 0f, 0f);
            pose.AddRotation("leg_br", -0.60f, 0f, 0f);
        }
        else
        {
            pose.AddRotation("leg_fl", swing, 0f, 0f);
            pose.AddRotation("leg_br", swing, 0f, 0f);
            pose.AddRotation("leg_fr", -swing, 0f, 0f);
            pose.AddRotation("leg_bl", -swing, 0f, 0f);
        }
    }

    private static void AnimateMarshFrog(
        MobPose pose, PassiveMob mob, float t, float seed, float idleFade,
        float breath, float headYaw, float headPitch)
    {
        bool swimming = mob.IsSwimming;
        bool airborne = !mob.Grounded && !swimming;
        float crouch = Math.Max(mob.HopCrouch, mob.LandingSquash * 0.85f);

        // Idle vocal-sac breathing pulse under the chin!
        float sacWave = (MathF.Sin(t * 2.6f + seed) * 0.5f + 0.5f) * idleFade;
        float sacPulse = 1f + sacWave * (swimming ? 0.18f : 0.42f);
        pose.SetScale("vocal_sac", new Vector3(1f + (sacPulse - 1f) * 0.55f, sacPulse, 1f + (sacPulse - 1f) * 0.65f));

        if (swimming)
        {
            // Smooth rhythmic frog-kick swim cycle in water!
            float kick = (MathF.Sin(t * 5.2f + seed) * 0.5f + 0.5f);
            pose.AddOffset("body", new Vector3(0f, breath * 0.015f, 0f));
            pose.AddRotation("body", -0.08f + MathF.Cos(t * 5.2f + seed) * 0.05f, 0f, 0f);
            pose.AddRotation("leg_fl", -0.35f + kick * 0.25f, 0.25f, 0.2f);
            pose.AddRotation("leg_fr", -0.35f + kick * 0.25f, -0.25f, -0.2f);
            // Thigh extends back + shin unfolds straight out behind!
            pose.AddRotation("leg_bl", -1.15f * kick - 0.15f, -0.25f * kick, 0f);
            pose.AddRotation("shin_bl", -0.65f * kick, 0f, 0f);
            pose.AddRotation("leg_br", -1.15f * kick - 0.15f, 0.25f * kick, 0f);
            pose.AddRotation("shin_br", -0.65f * kick, 0f, 0f);
        }
        else if (airborne)
        {
            // Spring-loaded hop: hind legs kick straight back at full extension!
            float pitch = Math.Clamp(mob.VelocityY * 0.09f, -0.28f, 0.42f);
            pose.AddOffset("body", new Vector3(0f, 0.05f, 0f));
            pose.AddRotation("body", pitch, 0f, 0f);
            pose.AddRotation("leg_fl", 0.45f, 0f, 0.12f);
            pose.AddRotation("leg_fr", 0.45f, 0f, -0.12f);
            pose.AddRotation("leg_bl", -1.35f, -0.22f, 0f);
            pose.AddRotation("shin_bl", -0.78f, 0f, 0f);
            pose.AddRotation("leg_br", -1.35f, 0.22f, 0f);
            pose.AddRotation("shin_br", -0.78f, 0f, 0f);
        }
        else
        {
            // Grounded idle breathing + brief anticipation crouch / tucked landing!
            pose.AddOffset("body", new Vector3(0f, breath * 0.012f - crouch * 0.045f, 0f));
            pose.AddRotation("body", -crouch * 0.18f, 0f, 0f);
            pose.AddRotation("leg_bl", crouch * 0.16f, 0f, 0f);
            pose.AddRotation("leg_br", crouch * 0.16f, 0f, 0f);
            pose.AddRotation("leg_fl", -crouch * 0.14f, 0f, 0f);
            pose.AddRotation("leg_fr", -crouch * 0.14f, 0f, 0f);
        }
        pose.AddRotation("head", headPitch * 0.5f, headYaw * 0.5f, 0f);
    }

    private static void AnimateCanine(
        MobPose pose, PassiveMob mob, float t, float seed, float idleFade,
        float breath, float breathBobY, float phase, float walkAmp, float headYaw, float headPitch, bool isCoyote)
    {
        bool aggro = mob.IsAggro;
        bool leap = aggro && !mob.Grounded;
        float legAmp = isCoyote ? 0.74f : 0.68f;
        float swing = MathF.Sin(phase) * legAmp * walkAmp;
        float bounceY = MathF.Abs(MathF.Sin(phase)) * (isCoyote ? 0.040f : 0.032f) * walkAmp;
        float crouchY = aggro && mob.Grounded ? -0.045f : 0f;

        pose.AddOffset("body", new Vector3(0f, breathBobY + bounceY + crouchY, 0f));
        float leapPitch = leap ? Math.Clamp(mob.VelocityY * 0.07f, -0.32f, 0.34f) : 0f;
        pose.AddRotation("body", leapPitch + MathF.Cos(phase * 2f) * 0.022f * walkAmp, 0f, MathF.Sin(phase) * (isCoyote ? 0.034f : 0.028f) * walkAmp);

        float bite = mob.AttackSwingProgress > 0.001f ? MathF.Sin(mob.AttackSwingProgress * MathF.PI) : 0f;
        float headLow = aggro ? -0.14f : 0f;
        pose.AddRotation("head", headPitch + headLow - 0.36f * bite, headYaw, MathF.Sin(phase) * -0.015f * walkAmp);

        // Pin ears flat back when provoked/lunging!
        float earPin = aggro ? -0.58f : 0f;
        float lTwitch = MathF.Pow(Math.Max(0f, MathF.Sin(t * 0.6f + seed)), 14f) * MathF.Sin(t * 15f) * 0.18f * idleFade;
        pose.AddRotation("ear_left", earPin, 0f, -MathF.Abs(MathF.Sin(phase)) * 0.10f * walkAmp + lTwitch);
        pose.AddRotation("ear_right", earPin, 0f, MathF.Abs(MathF.Sin(phase)) * 0.10f * walkAmp);

        // Tail: held straight out behind during aggressive lunge, gentle sway at idle.
        float tailPitch = aggro ? 0.32f : (isCoyote ? -0.08f : 0.05f) + MathF.Cos(t * 0.6f) * 0.05f * idleFade;
        float tailYaw = aggro ? MathF.Sin(t * 3.0f) * 0.10f : MathF.Sin(t * (isCoyote ? 1.35f : 1.15f)) * 0.18f * idleFade;
        pose.AddRotation("tail", tailPitch, tailYaw + MathF.Sin(phase) * 0.12f * walkAmp, 0f);

        if (leap)
        {
            pose.AddRotation("leg_fl", 0.70f, 0f, 0f);
            pose.AddRotation("leg_fr", 0.62f, 0f, 0f);
            pose.AddRotation("leg_bl", -0.78f, 0f, 0f);
            pose.AddRotation("leg_br", -0.70f, 0f, 0f);
        }
        else
        {
            pose.AddRotation("leg_fl", swing, 0f, 0f);
            pose.AddRotation("leg_br", swing, 0f, 0f);
            pose.AddRotation("leg_fr", -swing, 0f, 0f);
            pose.AddRotation("leg_bl", -swing, 0f, 0f);
        }
    }

    private static void AnimateSlime(MobPose pose, PassiveMob mob, float t, float idleFade)
    {
        if (mob.SlimeChilled)
        {
            pose.Hide("face_awake");
            pose.Show("face_sleepy");
            // Cozy slow breathing squish (floor-anchored at Y=0!).
            float slow = MathF.Sin(t * 0.85f) * 0.058f * idleFade;
            float csy = 0.84f - slow;
            float csxz = 1f / MathF.Sqrt(Math.Max(0.6f, csy));
            pose.SetScale("body", new Vector3(csxz, csy, csxz));
            return;
        }
        pose.Show("face_awake");
        pose.Hide("face_sleepy");

        // Volume-preserving squash & stretch (flattens ~1.22x0.72 on landing/crouch, stretches ~0.82x1.28 on launch!).
        float sy;
        float sxz;
        if (mob.IsSlimeSplit)
        {
            float prog = 1f - Math.Clamp(mob.SlimeSplitSeconds / PassiveMob.SlimeSplitDuration, 0f, 1f);
            float wave = MathF.Sin(prog * MathF.PI * 6f);
            sy = Math.Clamp(1f + wave * 0.24f, 0.72f, 1.28f);
            sxz = Math.Clamp(1f / MathF.Sqrt(sy), 0.82f, 1.24f);
        }
        else if (!mob.Grounded)
        {
            float stretch = Math.Clamp(MathF.Abs(mob.VelocityY) * 0.065f, 0f, 0.28f);
            sy = 1f + stretch;
            sxz = Math.Clamp(1f / MathF.Sqrt(sy), 0.82f, 1.0f);
        }
        else
        {
            float squash = Math.Max(mob.LandingSquash, mob.HopCrouch);
            if (squash > 0.01f)
            {
                sy = MathHelper.Lerp(1f, 0.72f, squash);
                sxz = MathHelper.Lerp(1f, 1.22f, squash);
            }
            else
            {
                float wobble = MathF.Sin(t * 2.4f) * 0.06f * idleFade;
                sy = 1f + wobble;
                sxz = 1f / MathF.Sqrt(Math.Max(0.6f, sy));
            }
        }
        pose.SetScale("body", new Vector3(sxz, sy, sxz));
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
                string legName = isLeft ? SpiderLegLeft[i] : SpiderLegRight[i];
                string kneeName = isLeft ? SpiderKneeLeft[i] : SpiderKneeRight[i];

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
