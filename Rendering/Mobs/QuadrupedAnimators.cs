using System;
using Microsoft.Xna.Framework;
using MDSM.Entities;

namespace MDSM.Rendering;

internal sealed class QuadrupedRigAnimator : IMobRigAnimator
{
    private readonly float _legAmp, _bounceHeight, _bodyRoll, _earBounce, _tailSpeed, _tailAmp;
    private readonly bool _isCow, _isSheep;
    private int _body, _head, _tail, _earL, _earR, _legFl, _legFr, _legBl, _legBr;
    private int _woolBody, _woolHead, _woolTail, _woolFl, _woolFr, _woolBl, _woolBr;

    public QuadrupedRigAnimator(float legAmp, float bounceHeight, float bodyRoll, float earBounce, float tailSpeed, float tailAmp, bool isCow = false, bool isSheep = false)
    {
        _legAmp = legAmp;
        _bounceHeight = bounceHeight;
        _bodyRoll = bodyRoll;
        _earBounce = earBounce;
        _tailSpeed = tailSpeed;
        _tailAmp = tailAmp;
        _isCow = isCow;
        _isSheep = isSheep;
    }

    public void Bind(BlockbenchModel m)
    {
        _body = m.TryGetBoneIndex("body");
        _head = m.TryGetBoneIndex("head");
        _tail = m.TryGetBoneIndex("tail");
        _earL = m.TryGetBoneIndex("ear_left");
        _earR = m.TryGetBoneIndex("ear_right");
        _legFl = m.TryGetBoneIndex("leg_fl");
        _legFr = m.TryGetBoneIndex("leg_fr");
        _legBl = m.TryGetBoneIndex("leg_bl");
        _legBr = m.TryGetBoneIndex("leg_br");
        _woolBody = m.TryGetBoneIndex("wool_body");
        _woolHead = m.TryGetBoneIndex("wool_head");
        _woolTail = m.TryGetBoneIndex("wool_tail");
        _woolFl = m.TryGetBoneIndex("wool_leg_fl");
        _woolFr = m.TryGetBoneIndex("wool_leg_fr");
        _woolBl = m.TryGetBoneIndex("wool_leg_bl");
        _woolBr = m.TryGetBoneIndex("wool_leg_br");
    }

    public void Animate(PassiveMob mob, MobPose pose, in MobAnimContext c)
    {
        if (_isSheep && mob.Sheared)
        {
            pose.Hide(_woolBody);
            pose.Hide(_woolHead);
            pose.Hide(_woolTail);
            pose.Hide(_woolFl);
            pose.Hide(_woolFr);
            pose.Hide(_woolBl);
            pose.Hide(_woolBr);
        }

        float tailAmp = _isSheep && mob.LoveSeconds > 0 ? 0.22f : _tailAmp;
        float swing = MathF.Sin(c.Phase) * _legAmp * c.WalkAmp;
        float bounceY = MathF.Abs(MathF.Sin(c.Phase)) * _bounceHeight * c.WalkAmp;
        float rollZ = MathF.Sin(c.Phase) * _bodyRoll * c.WalkAmp;
        float pitchX = MathF.Cos(c.Phase * 2f) * 0.020f * c.WalkAmp;

        pose.AddOffset(_body, new Vector3(0f, c.BreathBobY + bounceY, 0f));
        pose.AddRotation(_body, pitchX + c.Breath * 0.012f, 0f, rollZ);

        // Head tracks player smoothly with natural breathing counter-bob and trot nod.
        float headNod = MathF.Sin(c.Phase * 2f) * 0.042f * c.WalkAmp - c.Breath * 0.016f;
        pose.AddRotation(_head, c.HeadPitch + headNod, c.HeadYaw, -rollZ * 0.45f);
        if (mob.Baby)
        {
            // Keep large baby head nestled smoothly against the scaled baby torso.
            Vector3 babyHeadShift = _isCow ? new(0f, -0.02f, 0.03f)
                : _isSheep ? new(0f, -0.02f, 0.02f)
                : new(0f, -0.015f, 0.025f);
            pose.AddOffset(_head, babyHeadShift);
        }

        // Periodic ear twitches (sparse, relaxed flicks so they feel organic, not jittery).
        float lEnv = MathF.Pow(Math.Max(0f, MathF.Sin(c.Time * 0.58f + c.Seed)), 14f);
        float rEnv = MathF.Pow(Math.Max(0f, MathF.Sin(c.Time * 0.49f + c.Seed + 2.4f)), 14f);
        float lTwitch = lEnv * MathF.Sin(c.Time * 15f) * 0.22f * c.IdleFade;
        float rTwitch = rEnv * MathF.Sin(c.Time * 14f + 1.1f) * 0.22f * c.IdleFade;
        float strideEar = MathF.Abs(MathF.Sin(c.Phase)) * _earBounce * c.WalkAmp;
        pose.AddRotation(_earL, 0f, 0f, -strideEar + lTwitch);
        pose.AddRotation(_earR, 0f, 0f, strideEar - rTwitch);

        // Calm, lazy tail swish using constant oscillation frequency (no time-varying FM sweep).
        float swishFlick = _isCow
            ? MathF.Pow(Math.Max(0f, MathF.Sin(c.Time * 0.42f + c.Seed + 1.3f)), 10f) * MathF.Sin(c.Time * 5.0f) * 0.16f
            : 0f;
        float tailYaw = (MathF.Sin(c.Time * _tailSpeed) * tailAmp * c.IdleFade + swishFlick * c.IdleFade) + MathF.Sin(c.Phase) * 0.10f * c.WalkAmp;
        float tailPitch = MathF.Cos(c.Time * _tailSpeed * 0.5f) * 0.05f * c.IdleFade + c.WalkAmp * 0.08f;
        pose.AddRotation(_tail, tailPitch, tailYaw, tailYaw * 0.22f);

        // Diagonal trot gait.
        pose.AddRotation(_legFl, swing, 0f, 0f);
        pose.AddRotation(_legBr, swing, 0f, 0f);
        pose.AddRotation(_legFr, -swing, 0f, 0f);
        pose.AddRotation(_legBl, -swing, 0f, 0f);
    }
}

internal sealed class TigerRigAnimator : IMobRigAnimator
{
    private int _body, _head, _earL, _earR, _tail, _tailTip, _legFl, _legFr, _legBl, _legBr;

    public void Bind(BlockbenchModel m)
    {
        _body = m.TryGetBoneIndex("body");
        _head = m.TryGetBoneIndex("head");
        _earL = m.TryGetBoneIndex("ear_left");
        _earR = m.TryGetBoneIndex("ear_right");
        _tail = m.TryGetBoneIndex("tail");
        _tailTip = m.TryGetBoneIndex("tail_tip");
        _legFl = m.TryGetBoneIndex("leg_fl");
        _legFr = m.TryGetBoneIndex("leg_fr");
        _legBl = m.TryGetBoneIndex("leg_bl");
        _legBr = m.TryGetBoneIndex("leg_br");
    }

    public void Animate(PassiveMob mob, MobPose pose, in MobAnimContext c)
    {
        bool stalk = mob.IsStalking && !mob.IsAggro;
        bool pounce = mob.IsAggro && !mob.Grounded;
        float swing = MathF.Sin(c.Phase) * (stalk ? 0.42f : 0.68f) * c.WalkAmp;
        float bounceY = MathF.Abs(MathF.Sin(c.Phase)) * (stalk ? 0.015f : 0.036f) * c.WalkAmp;
        float crouchY = stalk ? -0.10f : mob.IsAggro ? -0.04f : 0f;

        pose.AddOffset(_body, new Vector3(0f, c.BreathBobY + bounceY + crouchY, 0f));
        float pouncePitch = pounce ? Math.Clamp(mob.VelocityY * 0.07f, -0.32f, 0.34f) : 0f;
        pose.AddRotation(_body, pouncePitch + MathF.Cos(c.Phase * 2f) * 0.018f * c.WalkAmp + c.Breath * 0.008f, 0f, MathF.Sin(c.Phase) * 0.025f * c.WalkAmp);

        float swipe = mob.AttackSwingProgress > 0.001f ? MathF.Sin(mob.AttackSwingProgress * MathF.PI) : 0f;
        pose.AddRotation(_head, c.HeadPitch + (stalk ? -0.16f : 0f) - 0.34f * swipe, c.HeadYaw, 0f);

        float earPin = (stalk || mob.IsAggro) ? -0.50f : 0f;
        pose.AddRotation(_earL, earPin, 0f, -MathF.Abs(MathF.Sin(c.Phase)) * 0.08f * c.WalkAmp);
        pose.AddRotation(_earR, earPin, 0f, MathF.Abs(MathF.Sin(c.Phase)) * 0.08f * c.WalkAmp);

        // Two-segment serpentine tail wave.
        float tailSpeed = mob.IsAggro ? 2.6f : stalk ? 1.8f : 1.15f;
        float t1 = MathF.Sin(c.Time * tailSpeed + c.Seed) * 0.22f * c.IdleFade;
        float t2 = MathF.Sin(c.Time * tailSpeed + c.Seed - 1.1f) * 0.34f * c.IdleFade;
        pose.AddRotation(_tail, stalk ? 0.10f : MathF.Cos(c.Time * 0.6f) * 0.05f * c.IdleFade, t1, 0f);
        pose.AddRotation(_tailTip, MathF.Cos(c.Time * tailSpeed + c.Seed - 0.8f) * 0.08f * c.IdleFade, t2, 0f);

        if (pounce)
        {
            pose.AddRotation(_legFl, 0.72f, 0f, 0f);
            pose.AddRotation(_legFr, 0.65f, 0f, 0f);
            pose.AddRotation(_legBl, -0.82f, 0f, 0f);
            pose.AddRotation(_legBr, -0.75f, 0f, 0f);
        }
        else
        {
            pose.AddRotation(_legFl, swing, 0f, 0f);
            pose.AddRotation(_legBr, swing, 0f, 0f);
            pose.AddRotation(_legFr, -swing, 0f, 0f);
            pose.AddRotation(_legBl, -swing, 0f, 0f);
        }
    }
}

internal sealed class RabbitRigAnimator : IMobRigAnimator
{
    private int _body, _head, _snout, _earL, _earR, _tail, _legFl, _legFr, _legBl, _legBr;

    public void Bind(BlockbenchModel m)
    {
        _body = m.TryGetBoneIndex("body");
        _head = m.TryGetBoneIndex("head");
        _snout = m.TryGetBoneIndex("snout");
        _earL = m.TryGetBoneIndex("ear_left");
        _earR = m.TryGetBoneIndex("ear_right");
        _tail = m.TryGetBoneIndex("tail");
        _legFl = m.TryGetBoneIndex("leg_fl");
        _legFr = m.TryGetBoneIndex("leg_fr");
        _legBl = m.TryGetBoneIndex("leg_bl");
        _legBr = m.TryGetBoneIndex("leg_br");
    }

    public void Animate(PassiveMob mob, MobPose pose, in MobAnimContext c)
    {
        bool airborne = !mob.Grounded;
        float snoutTwitch = MathF.Sin(c.Time * 7.5f + c.Seed) * 0.015f * c.IdleFade;
        pose.AddOffset(_snout, new Vector3(0f, snoutTwitch, 0f));

        float earFlick = MathF.Pow(Math.Max(0f, MathF.Sin(c.Time * 0.65f + c.Seed)), 10f) * MathF.Sin(c.Time * 14f) * 0.22f * c.IdleFade;
        pose.AddRotation(_earL, -0.10f * c.WalkAmp + earFlick, 0f, -0.08f * c.WalkAmp);
        pose.AddRotation(_earR, -0.10f * c.WalkAmp - earFlick * 0.6f, 0f, 0.08f * c.WalkAmp);
        pose.AddRotation(_tail, MathF.Sin(c.Phase * 2f) * 0.14f * c.WalkAmp, 0f, 0f);

        if (airborne)
        {
            float pitch = Math.Clamp(mob.VelocityY * 0.09f, -0.35f, 0.42f);
            pose.AddOffset(_body, new Vector3(0f, 0.04f, 0f));
            pose.AddRotation(_body, pitch, 0f, 0f);
            pose.AddRotation(_head, c.HeadPitch - pitch * 0.45f, c.HeadYaw, 0f);
            pose.AddRotation(_legFl, 0.65f, 0f, 0f);
            pose.AddRotation(_legFr, 0.65f, 0f, 0f);
            pose.AddRotation(_legBl, -0.95f, 0f, 0f);
            pose.AddRotation(_legBr, -0.95f, 0f, 0f);
        }
        else
        {
            float fSwing = MathF.Sin(c.Phase) * 0.65f * c.WalkAmp;
            float bSwing = MathF.Sin(c.Phase + 0.55f) * 0.72f * c.WalkAmp;
            float hopBob = MathF.Abs(MathF.Sin(c.Phase)) * 0.032f * c.WalkAmp;
            pose.AddOffset(_body, new Vector3(0f, c.BreathBobY * 0.6f + hopBob, 0f));
            pose.AddRotation(_body, MathF.Cos(c.Phase) * 0.06f * c.WalkAmp, 0f, 0f);
            pose.AddRotation(_head, c.HeadPitch + MathF.Sin(c.Phase * 2f) * 0.04f * c.WalkAmp, c.HeadYaw, 0f);
            pose.AddRotation(_legFl, fSwing, 0f, 0f);
            pose.AddRotation(_legFr, -fSwing, 0f, 0f);
            pose.AddRotation(_legBl, bSwing, 0f, 0f);
            pose.AddRotation(_legBr, bSwing * 0.92f, 0f, 0f);
        }
    }
}

internal sealed class DeerRigAnimator : IMobRigAnimator
{
    private int _body, _neck, _head, _tail, _earL, _earR, _legFl, _legFr, _legBl, _legBr;
    private int _antlerL, _antlerR, _fawnSpots;

    public void Bind(BlockbenchModel m)
    {
        _body = m.TryGetBoneIndex("body");
        _neck = m.TryGetBoneIndex("neck");
        _head = m.TryGetBoneIndex("head");
        _tail = m.TryGetBoneIndex("tail");
        _earL = m.TryGetBoneIndex("ear_left");
        _earR = m.TryGetBoneIndex("ear_right");
        _legFl = m.TryGetBoneIndex("leg_fl");
        _legFr = m.TryGetBoneIndex("leg_fr");
        _legBl = m.TryGetBoneIndex("leg_bl");
        _legBr = m.TryGetBoneIndex("leg_br");
        _antlerL = m.TryGetBoneIndex("antler_left");
        _antlerR = m.TryGetBoneIndex("antler_right");
        _fawnSpots = m.TryGetBoneIndex("fawn_spots");
    }

    public void Animate(PassiveMob mob, MobPose pose, in MobAnimContext c)
    {
        if (mob.Baby)
        {
            pose.Hide(_antlerL);
            pose.Hide(_antlerR);
            pose.Show(_fawnSpots);
        }
        else
        {
            pose.Show(_antlerL);
            pose.Show(_antlerR);
            pose.Hide(_fawnSpots);
        }

        if (mob.IsPanicking)
        {
            float g = c.Phase * 1.05f;
            float fSwing = MathF.Sin(g) * 0.85f;
            float bSwing = MathF.Sin(g + 1.1f) * 0.88f;
            float bodyPitch = MathF.Cos(g) * 0.16f;
            float bodyBounce = MathF.Abs(MathF.Sin(g)) * 0.09f;
            pose.AddOffset(_body, new Vector3(0f, bodyBounce, 0f));
            pose.AddRotation(_body, bodyPitch, 0f, MathF.Sin(g) * 0.025f);
            pose.AddRotation(_legFl, fSwing, 0f, 0f);
            pose.AddRotation(_legFr, fSwing + 0.12f, 0f, 0f);
            pose.AddRotation(_legBl, -bSwing, 0f, 0f);
            pose.AddRotation(_legBr, -bSwing - 0.12f, 0f, 0f);
            pose.AddRotation(_neck, -0.12f + c.HeadPitch * 0.35f, c.HeadYaw * 0.3f, 0f);
            pose.AddRotation(_head, 0.14f + c.HeadPitch * 0.45f, c.HeadYaw * 0.55f, 0f);
            pose.AddRotation(_tail, 1.35f, MathF.Sin(g) * 0.14f, 0f);
            pose.AddRotation(_earL, -0.25f, 0f, -0.18f);
            pose.AddRotation(_earR, -0.25f, 0f, 0.18f);
            return;
        }

        float swing = MathF.Sin(c.Phase) * 0.72f * c.WalkAmp;
        float bounceY = MathF.Abs(MathF.Sin(c.Phase)) * 0.048f * c.WalkAmp;
        float rollZ = MathF.Sin(c.Phase) * 0.022f * c.WalkAmp;
        pose.AddOffset(_body, new Vector3(0f, c.BreathBobY + bounceY, 0f));
        pose.AddRotation(_body, MathF.Cos(c.Phase * 2f) * 0.022f * c.WalkAmp + c.Breath * 0.01f, 0f, rollZ);
        pose.AddRotation(_neck, c.HeadPitch * 0.55f - c.Breath * 0.012f, c.HeadYaw * 0.4f, 0f);
        pose.AddRotation(_head, c.HeadPitch * 0.55f + MathF.Sin(c.Phase * 2f) * 0.036f * c.WalkAmp, c.HeadYaw * 0.6f, -rollZ * 0.4f);
        if (mob.Baby) pose.AddOffset(_head, new Vector3(0f, -0.02f, 0.025f));
        float lEnv = MathF.Pow(Math.Max(0f, MathF.Sin(c.Time * 0.62f + c.Seed)), 12f);
        float rEnv = MathF.Pow(Math.Max(0f, MathF.Sin(c.Time * 0.53f + c.Seed + 2.1f)), 12f);
        pose.AddRotation(_earL, 0f, 0f, -MathF.Abs(MathF.Sin(c.Phase)) * 0.14f * c.WalkAmp + lEnv * MathF.Sin(c.Time * 16f) * 0.28f * c.IdleFade);
        pose.AddRotation(_earR, 0f, 0f, MathF.Abs(MathF.Sin(c.Phase)) * 0.14f * c.WalkAmp - rEnv * MathF.Sin(c.Time * 15f) * 0.28f * c.IdleFade);
        pose.AddRotation(_tail, MathF.Cos(c.Time * 0.7f) * 0.05f * c.IdleFade + 0.12f * c.WalkAmp, MathF.Sin(c.Time * 1.4f) * 0.18f * c.IdleFade, 0f);
        pose.AddRotation(_legFl, swing, 0f, 0f);
        pose.AddRotation(_legBr, swing, 0f, 0f);
        pose.AddRotation(_legFr, -swing, 0f, 0f);
        pose.AddRotation(_legBl, -swing, 0f, 0f);
    }
}

internal sealed class GrizzlyBearRigAnimator : IMobRigAnimator
{
    private int _body, _head, _tail, _earL, _earR, _legFl, _legFr, _legBl, _legBr;

    public void Bind(BlockbenchModel m)
    {
        _body = m.TryGetBoneIndex("body");
        _head = m.TryGetBoneIndex("head");
        _tail = m.TryGetBoneIndex("tail");
        _earL = m.TryGetBoneIndex("ear_left");
        _earR = m.TryGetBoneIndex("ear_right");
        _legFl = m.TryGetBoneIndex("leg_fl");
        _legFr = m.TryGetBoneIndex("leg_fr");
        _legBl = m.TryGetBoneIndex("leg_bl");
        _legBr = m.TryGetBoneIndex("leg_br");
    }

    public void Animate(PassiveMob mob, MobPose pose, in MobAnimContext c)
    {
        float swing = MathF.Sin(c.Phase) * 0.46f * c.WalkAmp;
        float rollZ = MathF.Sin(c.Phase) * 0.078f * c.WalkAmp;
        float bounceY = MathF.Abs(MathF.Sin(c.Phase)) * 0.024f * c.WalkAmp;
        float rear = mob.AttackSwingProgress > 0.001f ? MathF.Sin(mob.AttackSwingProgress * MathF.PI) : 0f;
        float swipe = mob.AttackSwingProgress > 0.001f ? MathF.Sin(mob.AttackSwingProgress * MathF.PI * 2f) : 0f;

        pose.AddOffset(_body, new Vector3(0f, c.BreathBobY + bounceY, 0f));
        pose.AddRotation(_body, 0.88f * rear + MathF.Cos(c.Phase * 2f) * 0.018f * c.WalkAmp + c.Breath * 0.012f, 0f, rollZ);
        float sniffBob = MathF.Sin(c.Time * 3.1f + c.Seed) * 0.025f * Math.Max(0f, -c.HeadPitch) * 3f;
        pose.AddRotation(_head, c.HeadPitch - 0.58f * rear + sniffBob, c.HeadYaw, -rollZ * 0.4f);
        pose.AddRotation(_tail, MathF.Cos(c.Time * 0.6f) * 0.04f * c.IdleFade, MathF.Sin(c.Time * 0.8f) * 0.08f * c.IdleFade, 0f);
        pose.AddRotation(_earL, 0f, 0f, -MathF.Abs(MathF.Sin(c.Phase)) * 0.06f * c.WalkAmp);
        pose.AddRotation(_earR, 0f, 0f, MathF.Abs(MathF.Sin(c.Phase)) * 0.06f * c.WalkAmp);
        pose.AddRotation(_legFl, swing * (1f - rear) + (-0.95f * rear + swipe * 0.55f), 0f, 0.14f * rear);
        pose.AddRotation(_legFr, -swing * (1f - rear) + (-0.95f * rear - swipe * 0.55f), 0f, -0.14f * rear);
        pose.AddRotation(_legBl, -swing * (1f - rear * 0.85f), 0f, 0f);
        pose.AddRotation(_legBr, swing * (1f - rear * 0.85f), 0f, 0f);
    }
}

internal sealed class MountainGoatRigAnimator : IMobRigAnimator
{
    private int _body, _head, _beard, _tail, _earL, _earR, _hornL, _hornR, _legFl, _legFr, _legBl, _legBr;

    public void Bind(BlockbenchModel m)
    {
        _body = m.TryGetBoneIndex("body");
        _head = m.TryGetBoneIndex("head");
        _beard = m.TryGetBoneIndex("beard");
        _tail = m.TryGetBoneIndex("tail");
        _earL = m.TryGetBoneIndex("ear_left");
        _earR = m.TryGetBoneIndex("ear_right");
        _hornL = m.TryGetBoneIndex("horn_left");
        _hornR = m.TryGetBoneIndex("horn_right");
        _legFl = m.TryGetBoneIndex("leg_fl");
        _legFr = m.TryGetBoneIndex("leg_fr");
        _legBl = m.TryGetBoneIndex("leg_bl");
        _legBr = m.TryGetBoneIndex("leg_br");
    }

    public void Animate(PassiveMob mob, MobPose pose, in MobAnimContext c)
    {
        if (mob.Baby || mob.HornsRemaining == 0) { pose.Hide(_hornL); pose.Hide(_hornR); }
        else if (mob.HornsRemaining == 1) { pose.Hide(_hornR); }

        bool airborne = !mob.Grounded;
        float tuck = airborne ? 1f : 0f;
        float squash = mob.LandingSquash;
        float swing = MathF.Sin(c.Phase) * 0.62f * c.WalkAmp * (1f - tuck);
        float bounceY = MathF.Abs(MathF.Sin(c.Phase)) * 0.044f * c.WalkAmp * (1f - tuck) - squash * 0.055f;

        pose.AddOffset(_body, new Vector3(0f, c.BreathBobY + bounceY, 0f));
        float airPitch = airborne ? Math.Clamp(mob.VelocityY * 0.05f, -0.28f, 0.30f) : 0f;
        pose.AddRotation(_body, airPitch + (mob.IsCharging ? -0.18f : 0f) + c.Breath * 0.01f, 0f, MathF.Sin(c.Phase) * 0.036f * c.WalkAmp * (1f - tuck));

        float chew = MathF.Sin(c.Time * 3.8f + c.Seed) * (mob.Walking ? 0.03f : 0.08f) * c.IdleFade;
        pose.AddRotation(_beard, chew, MathF.Sin(c.Time * 2.4f + c.Seed) * 0.06f * c.IdleFade, 0f);

        float chargePitch = mob.IsCharging ? -0.82f : mob.IsChargeWindingUp ? -0.76f : 0f;
        if (mob.IsChargeWindingUp) pose.AddOffset(_body, new Vector3(0f, -0.065f, 0.055f));
        pose.AddRotation(_head, c.HeadPitch + chargePitch + MathF.Sin(c.Phase * 2f) * 0.04f * c.WalkAmp, c.HeadYaw, 0f);
        pose.AddRotation(_tail, MathF.Cos(c.Time * 1.2f) * 0.06f * c.IdleFade + 0.14f * c.WalkAmp, MathF.Sin(c.Time * 1.5f) * 0.14f * c.IdleFade, 0f);
        pose.AddRotation(_earL, 0f, 0f, -MathF.Abs(MathF.Sin(c.Phase)) * 0.12f * c.WalkAmp);
        pose.AddRotation(_earR, 0f, 0f, MathF.Abs(MathF.Sin(c.Phase)) * 0.12f * c.WalkAmp);

        pose.AddRotation(_legFl, swing + 0.85f * tuck, 0f, 0f);
        pose.AddRotation(_legFr, -swing + 0.85f * tuck, 0f, 0f);
        pose.AddRotation(_legBl, -swing - 0.82f * tuck, 0f, 0f);
        pose.AddRotation(_legBr, swing - 0.82f * tuck, 0f, 0f);
    }
}

internal sealed class DesertFoxRigAnimator : IMobRigAnimator
{
    private int _body, _head, _earL, _earR, _tail, _legFl, _legFr, _legBl, _legBr;

    public void Bind(BlockbenchModel m)
    {
        _body = m.TryGetBoneIndex("body");
        _head = m.TryGetBoneIndex("head");
        _earL = m.TryGetBoneIndex("ear_left");
        _earR = m.TryGetBoneIndex("ear_right");
        _tail = m.TryGetBoneIndex("tail");
        _legFl = m.TryGetBoneIndex("leg_fl");
        _legFr = m.TryGetBoneIndex("leg_fr");
        _legBl = m.TryGetBoneIndex("leg_bl");
        _legBr = m.TryGetBoneIndex("leg_br");
    }

    public void Animate(PassiveMob mob, MobPose pose, in MobAnimContext c)
    {
        bool airborne = !mob.Grounded;
        float swing = MathF.Sin(c.Phase) * 0.78f * c.WalkAmp;
        float bounceY = MathF.Abs(MathF.Sin(c.Phase)) * 0.040f * c.WalkAmp;
        float pouncePitch = airborne ? Math.Clamp(mob.VelocityY * 0.065f, -0.34f, 0.34f) : 0f;

        pose.AddOffset(_body, new Vector3(0f, c.BreathBobY + bounceY, 0f));
        pose.AddRotation(_body, pouncePitch + MathF.Cos(c.Phase * 2f) * 0.025f * c.WalkAmp, 0f, MathF.Sin(c.Phase) * 0.03f * c.WalkAmp);
        float discontent = Math.Clamp(mob.DiscontentSeconds / 0.5f, 0f, 1f);
        float discontentShake = discontent > 0f ? MathF.Sin(c.Time * 34f) * 0.16f * discontent : 0f;
        pose.AddRotation(_head, c.HeadPitch + MathF.Sin(c.Phase * 2f) * 0.035f * c.WalkAmp - 0.10f * discontent, c.HeadYaw + discontentShake, mob.HeadTilt);
        float earSwivelL = MathF.Sin(c.Time * 1.1f + c.Seed) * 0.14f * c.IdleFade;
        float earSwivelR = MathF.Sin(c.Time * 0.9f + c.Seed + 1.8f) * 0.14f * c.IdleFade;
        float earFlatten = discontent * 0.52f;
        pose.AddRotation(_earL, earSwivelL * 0.6f - earFlatten, earSwivelL, -MathF.Abs(MathF.Sin(c.Phase)) * 0.18f * c.WalkAmp - discontent * 0.28f);
        pose.AddRotation(_earR, earSwivelR * 0.6f - earFlatten, -earSwivelR, MathF.Abs(MathF.Sin(c.Phase)) * 0.18f * c.WalkAmp + discontent * 0.28f);
        float tailStraight = airborne ? 0.25f : MathF.Cos(c.Time * 1.2f) * 0.08f * c.IdleFade + 0.14f * c.WalkAmp;
        pose.AddRotation(_tail, tailStraight, MathF.Sin(c.Time * 1.75f) * 0.24f * c.IdleFade + MathF.Sin(c.Phase) * 0.16f * c.WalkAmp, 0f);
        if (airborne)
        {
            pose.AddRotation(_legFl, 0.55f, 0f, 0f);
            pose.AddRotation(_legFr, 0.55f, 0f, 0f);
            pose.AddRotation(_legBl, -0.60f, 0f, 0f);
            pose.AddRotation(_legBr, -0.60f, 0f, 0f);
        }
        else
        {
            pose.AddRotation(_legFl, swing, 0f, 0f);
            pose.AddRotation(_legBr, swing, 0f, 0f);
            pose.AddRotation(_legFr, -swing, 0f, 0f);
            pose.AddRotation(_legBl, -swing, 0f, 0f);
        }
    }
}

internal sealed class CanineRigAnimator : IMobRigAnimator
{
    private readonly bool _isCoyote;
    private int _body, _head, _earL, _earR, _tail, _legFl, _legFr, _legBl, _legBr;

    public CanineRigAnimator(bool isCoyote) => _isCoyote = isCoyote;

    public void Bind(BlockbenchModel m)
    {
        _body = m.TryGetBoneIndex("body");
        _head = m.TryGetBoneIndex("head");
        _earL = m.TryGetBoneIndex("ear_left");
        _earR = m.TryGetBoneIndex("ear_right");
        _tail = m.TryGetBoneIndex("tail");
        _legFl = m.TryGetBoneIndex("leg_fl");
        _legFr = m.TryGetBoneIndex("leg_fr");
        _legBl = m.TryGetBoneIndex("leg_bl");
        _legBr = m.TryGetBoneIndex("leg_br");
    }

    public void Animate(PassiveMob mob, MobPose pose, in MobAnimContext c)
    {
        bool aggro = mob.IsAggro;
        bool leap = aggro && !mob.Grounded;
        float legAmp = _isCoyote ? 0.74f : 0.68f;
        float swing = MathF.Sin(c.Phase) * legAmp * c.WalkAmp;
        float bounceY = MathF.Abs(MathF.Sin(c.Phase)) * (_isCoyote ? 0.040f : 0.032f) * c.WalkAmp;
        float crouchY = aggro && mob.Grounded ? -0.045f : 0f;

        pose.AddOffset(_body, new Vector3(0f, c.BreathBobY + bounceY + crouchY, 0f));
        float leapPitch = leap ? Math.Clamp(mob.VelocityY * 0.07f, -0.32f, 0.34f) : 0f;
        pose.AddRotation(_body, leapPitch + MathF.Cos(c.Phase * 2f) * 0.022f * c.WalkAmp, 0f, MathF.Sin(c.Phase) * (_isCoyote ? 0.034f : 0.028f) * c.WalkAmp);

        float bite = mob.AttackSwingProgress > 0.001f ? MathF.Sin(mob.AttackSwingProgress * MathF.PI) : 0f;
        float headLow = aggro ? -0.14f : 0f;
        pose.AddRotation(_head, c.HeadPitch + headLow - 0.36f * bite, c.HeadYaw, MathF.Sin(c.Phase) * -0.015f * c.WalkAmp);

        float earPin = aggro ? -0.58f : 0f;
        float lTwitch = MathF.Pow(Math.Max(0f, MathF.Sin(c.Time * 0.6f + c.Seed)), 14f) * MathF.Sin(c.Time * 15f) * 0.18f * c.IdleFade;
        pose.AddRotation(_earL, earPin, 0f, -MathF.Abs(MathF.Sin(c.Phase)) * 0.10f * c.WalkAmp + lTwitch);
        pose.AddRotation(_earR, earPin, 0f, MathF.Abs(MathF.Sin(c.Phase)) * 0.10f * c.WalkAmp);

        float tailPitch = aggro ? 0.32f : (_isCoyote ? -0.08f : 0.05f) + MathF.Cos(c.Time * 0.6f) * 0.05f * c.IdleFade;
        float tailYaw = aggro ? MathF.Sin(c.Time * 3.0f) * 0.10f : MathF.Sin(c.Time * (_isCoyote ? 1.35f : 1.15f)) * 0.18f * c.IdleFade;
        pose.AddRotation(_tail, tailPitch, tailYaw + MathF.Sin(c.Phase) * 0.12f * c.WalkAmp, 0f);

        if (leap)
        {
            pose.AddRotation(_legFl, 0.70f, 0f, 0f);
            pose.AddRotation(_legFr, 0.62f, 0f, 0f);
            pose.AddRotation(_legBl, -0.78f, 0f, 0f);
            pose.AddRotation(_legBr, -0.70f, 0f, 0f);
        }
        else
        {
            pose.AddRotation(_legFl, swing, 0f, 0f);
            pose.AddRotation(_legBr, swing, 0f, 0f);
            pose.AddRotation(_legFr, -swing, 0f, 0f);
            pose.AddRotation(_legBl, -swing, 0f, 0f);
        }
    }
}
