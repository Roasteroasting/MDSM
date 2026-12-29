using System;
using Microsoft.Xna.Framework;
using MDSM.Entities;

namespace MDSM.Rendering;

internal sealed class ChickenRigAnimator : IMobRigAnimator
{
    private int _body, _head, _tail, _wingL, _wingR, _legL, _legR;

    public void Bind(BlockbenchModel m)
    {
        _body = m.TryGetBoneIndex("body");
        _head = m.TryGetBoneIndex("head");
        _tail = m.TryGetBoneIndex("tail");
        _wingL = m.TryGetBoneIndex("wing_left");
        _wingR = m.TryGetBoneIndex("wing_right");
        _legL = m.TryGetBoneIndex("leg_left");
        _legR = m.TryGetBoneIndex("leg_right");
    }

    public void Animate(PassiveMob mob, MobPose pose, in MobAnimContext c)
    {
        float swing = MathF.Sin(c.Phase) * 0.66f * c.WalkAmp;
        float hopY = MathF.Abs(MathF.Sin(c.Phase)) * 0.025f * c.WalkAmp;
        float rollZ = MathF.Sin(c.Phase) * 0.045f * c.WalkAmp;

        pose.AddOffset(_body, new Vector3(0f, c.BreathBobY * 0.7f + hopY, 0f));
        pose.AddRotation(_body, c.Breath * 0.016f, 0f, rollZ);

        float bobZ = MathF.Cos(c.Phase * 2f) * 0.026f * c.WalkAmp;
        float bobPitch = MathF.Cos(c.Phase * 2f) * 0.09f * c.WalkAmp;
        pose.AddOffset(_head, new Vector3(0f, 0f, bobZ));
        pose.AddRotation(_head, c.HeadPitch + bobPitch, c.HeadYaw, -rollZ * 0.3f);

        float tailBob = MathF.Sin(c.Time * 1.8f) * 0.05f * c.IdleFade + MathF.Sin(c.Phase * 2f) * 0.10f * c.WalkAmp;
        pose.AddRotation(_tail, tailBob, MathF.Sin(c.Time * 1.4f) * 0.04f * c.IdleFade, 0f);

        bool falling = !mob.Grounded && mob.VelocityY < -0.25f;
        float flapAngle = falling
            ? 0.68f + MathF.Sin(c.Time * 22f) * 0.55f
            : 0.05f * c.IdleFade + (0.06f + MathF.Abs(MathF.Sin(c.Phase)) * 0.18f) * c.WalkAmp;
        pose.AddRotation(_wingL, 0f, 0f, flapAngle);
        pose.AddRotation(_wingR, 0f, 0f, -flapAngle);

        pose.AddRotation(_legL, swing, 0f, 0f);
        pose.AddRotation(_legR, -swing, 0f, 0f);
    }
}

internal sealed class GameBirdRigAnimator : IMobRigAnimator
{
    private readonly bool _isTurkey;
    private int _body, _neck, _head, _snood, _tail, _wingL, _wingR, _legL, _legR;

    public GameBirdRigAnimator(bool isTurkey) => _isTurkey = isTurkey;

    public void Bind(BlockbenchModel m)
    {
        _body = m.TryGetBoneIndex("body");
        _neck = m.TryGetBoneIndex("neck");
        _head = m.TryGetBoneIndex("head");
        _snood = m.TryGetBoneIndex("snood");
        _tail = m.TryGetBoneIndex("tail");
        _wingL = m.TryGetBoneIndex("wing_left");
        _wingR = m.TryGetBoneIndex("wing_right");
        _legL = m.TryGetBoneIndex("leg_left");
        _legR = m.TryGetBoneIndex("leg_right");
    }

    public void Animate(PassiveMob mob, MobPose pose, in MobAnimContext c)
    {
        bool flutter = mob.FlightState == BirdFlightState.FlutterGlide;
        float swing = MathF.Sin(c.Phase) * (_isTurkey ? 0.52f : 0.66f) * c.WalkAmp;
        float bob = MathF.Abs(MathF.Sin(c.Phase)) * (_isTurkey ? 0.032f : 0.026f) * c.WalkAmp;
        pose.AddOffset(_body, new Vector3(0f, c.BreathBobY * 0.7f + bob, 0f));
        pose.AddRotation(_body, c.Breath * 0.015f, 0f, MathF.Sin(c.Phase) * (_isTurkey ? 0.055f : 0.038f) * c.WalkAmp);

        float peckDip = mob.PeckTimer > 0f ? MathF.Sin(mob.PeckTimer / 0.65f * MathF.PI) * 0.78f : 0f;
        float headBob = MathF.Cos(c.Phase * 2f) * 0.09f * c.WalkAmp;
        pose.AddRotation(_neck, -peckDip * 0.55f + headBob * 0.4f, c.HeadYaw * 0.35f, 0f);
        pose.AddRotation(_head, c.HeadPitch - peckDip * 0.45f + headBob * 0.6f, c.HeadYaw * 0.65f, 0f);

        if (_isTurkey)
        {
            float snoodWobble = MathF.Sin(c.Time * 3.8f + c.Seed) * 0.08f * c.IdleFade + MathF.Sin(c.Phase) * 0.16f * c.WalkAmp;
            pose.AddRotation(_snood, 0f, 0f, snoodWobble);
            float fan = 1f + mob.TailFlare * 0.35f;
            pose.SetScale(_tail, new Vector3(fan, fan, 1f));
            pose.AddRotation(_tail, -mob.TailFlare * 0.25f + MathF.Sin(c.Time * 1.4f) * 0.04f * c.IdleFade, 0f, 0f);
        }
        else
        {
            pose.AddRotation(_tail, MathF.Sin(c.Time * 1.5f + c.Seed) * 0.05f * c.IdleFade + MathF.Sin(c.Phase * 2f) * 0.08f * c.WalkAmp, 0f, 0f);
        }

        float flap = flutter
            ? 0.72f + MathF.Sin(mob.WingFlapPhase) * 0.68f
            : 0.04f * c.IdleFade + MathF.Abs(MathF.Sin(c.Phase)) * 0.16f * c.WalkAmp;
        pose.AddRotation(_wingL, 0f, 0f, flap);
        pose.AddRotation(_wingR, 0f, 0f, -flap);
        pose.AddRotation(_legL, flutter ? 0.45f : swing, 0f, 0f);
        pose.AddRotation(_legR, flutter ? 0.45f : -swing, 0f, 0f);
    }
}

internal sealed class FlyingBirdRigAnimator : IMobRigAnimator
{
    private readonly float _rootScale;
    private readonly bool _isCorvid, _isOwl;
    private int _body, _head, _tail, _wingL, _wingR, _legL, _legR, _eyesOpen, _eyesClosed, _earL, _earR;

    public FlyingBirdRigAnimator(float rootScale, bool isCorvid, bool isOwl)
    {
        _rootScale = rootScale;
        _isCorvid = isCorvid;
        _isOwl = isOwl;
    }

    public void Bind(BlockbenchModel m)
    {
        _body = m.TryGetBoneIndex("body");
        _head = m.TryGetBoneIndex("head");
        _tail = m.TryGetBoneIndex("tail");
        _wingL = m.TryGetBoneIndex("wing_left");
        _wingR = m.TryGetBoneIndex("wing_right");
        _legL = m.TryGetBoneIndex("leg_left");
        _legR = m.TryGetBoneIndex("leg_right");
        _eyesOpen = m.TryGetBoneIndex("eyes_open");
        _eyesClosed = m.TryGetBoneIndex("eyes_closed");
        _earL = m.TryGetBoneIndex("ear_left");
        _earR = m.TryGetBoneIndex("ear_right");
    }

    public void Animate(PassiveMob mob, MobPose pose, in MobAnimContext c)
    {
        if (_rootScale != 1f) pose.RootScale *= _rootScale;

        bool flying = mob.FlightState == BirdFlightState.Flying;
        bool perched = mob.FlightState == BirdFlightState.Perched;

        if (_isOwl)
        {
            if (mob.OwlSleeping)
            {
                pose.Hide(_eyesOpen);
                pose.Show(_eyesClosed);
            }
            else
            {
                pose.Show(_eyesOpen);
                pose.Hide(_eyesClosed);
            }
            float earPerk = MathF.Sin(c.Time * 0.9f + c.Seed) * 0.05f * c.IdleFade;
            pose.AddRotation(_earL, 0f, 0f, earPerk);
            pose.AddRotation(_earR, 0f, 0f, -earPerk);
        }

        if (flying)
        {
            float flapAmp = _isOwl ? 0.62f : _isCorvid ? 0.78f : 0.95f;
            float flap = 0.25f + MathF.Sin(mob.WingFlapPhase) * flapAmp;
            pose.AddRotation(_body, -0.18f, 0f, mob.FlightBank);
            pose.AddRotation(_wingL, 0f, 0f, flap);
            pose.AddRotation(_wingR, 0f, 0f, -flap);
            pose.AddRotation(_tail, -0.15f + MathF.Sin(mob.WingFlapPhase * 0.5f) * 0.08f, 0f, 0f);
            pose.AddRotation(_legL, 0.95f, 0f, 0f);
            pose.AddRotation(_legR, 0.95f, 0f, 0f);
            pose.AddRotation(_head, c.HeadPitch * 0.4f + 0.14f, c.HeadYaw * 0.4f, -mob.FlightBank * 0.4f);
            return;
        }

        float peckDip = !perched && mob.PeckTimer > 0f ? MathF.Sin(mob.PeckTimer / 0.55f * MathF.PI) * 0.85f : 0f;
        float hop = !perched ? MathF.Abs(MathF.Sin(c.Phase)) * 0.032f * c.WalkAmp : 0f;
        float swing = !perched ? MathF.Sin(c.Phase) * (_isCorvid ? 0.58f : 0.48f) * c.WalkAmp : 0f;

        pose.AddOffset(_body, new Vector3(0f, c.Breath * 0.008f + hop, 0f));
        pose.AddRotation(_body, -peckDip * 0.35f + c.Breath * 0.015f, 0f, perched ? 0f : MathF.Sin(c.Phase) * 0.035f * c.WalkAmp);
        pose.AddRotation(_head, c.HeadPitch - peckDip * 0.55f, c.HeadYaw, MathF.Sin(c.Time * 0.8f + c.Seed) * (_isOwl ? 0.04f : 0.07f) * c.IdleFade);
        pose.AddRotation(_wingL, 0f, 0f, 0.04f * c.IdleFade);
        pose.AddRotation(_wingR, 0f, 0f, -0.04f * c.IdleFade);
        pose.AddRotation(_tail, MathF.Sin(c.Time * 2.2f + c.Seed) * 0.06f * c.IdleFade + (peckDip > 0f ? 0.22f : 0f), 0f, 0f);
        pose.AddRotation(_legL, swing, 0f, 0f);
        pose.AddRotation(_legR, -swing, 0f, 0f);
    }
}

internal sealed class FairyRigAnimator : IMobRigAnimator
{
    private int _body, _head, _armL, _armR, _legL, _legR, _wingLU, _wingLL, _wingRU, _wingRL;

    public void Bind(BlockbenchModel m)
    {
        _body = m.TryGetBoneIndex("body");
        _head = m.TryGetBoneIndex("head");
        _armL = m.TryGetBoneIndex("arm_left");
        _armR = m.TryGetBoneIndex("arm_right");
        _legL = m.TryGetBoneIndex("leg_left");
        _legR = m.TryGetBoneIndex("leg_right");
        _wingLU = m.TryGetBoneIndex("wing_left_upper");
        _wingLL = m.TryGetBoneIndex("wing_left_lower");
        _wingRU = m.TryGetBoneIndex("wing_right_upper");
        _wingRL = m.TryGetBoneIndex("wing_right_lower");
    }

    public void Animate(PassiveMob mob, MobPose pose, in MobAnimContext c)
    {
        float phase = mob.WingFlapPhase;
        float bob = MathF.Sin(c.Time * 3.1f + c.Seed) * 0.045f;
        float upperFlap = 0.25f + MathF.Sin(phase) * 0.85f;
        float lowerFlap = 0.20f + MathF.Sin(phase - 0.35f) * 0.72f;

        pose.AddOffset(_body, new Vector3(0f, bob, 0f));
        pose.AddRotation(_body, 0.14f, 0f, mob.FlightBank);
        pose.AddRotation(_head, c.HeadPitch * 0.5f - 0.08f, c.HeadYaw * 0.6f, -mob.FlightBank * 0.4f);

        pose.AddRotation(_armL, -0.22f + MathF.Sin(c.Time * 2.2f + c.Seed) * 0.08f, 0f, 0.12f);
        pose.AddRotation(_armR, -0.22f - MathF.Sin(c.Time * 2.2f + c.Seed) * 0.08f, 0f, -0.12f);
        pose.AddRotation(_legL, 0.38f + MathF.Sin(c.Time * 2.0f + c.Seed) * 0.06f, 0f, 0f);
        pose.AddRotation(_legR, 0.24f - MathF.Sin(c.Time * 2.0f + c.Seed) * 0.06f, 0f, 0f);

        // Butterfly wing flutter around Y axis (sweeping back and forth).
        pose.AddRotation(_wingLU, 0f, upperFlap, 0f);
        pose.AddRotation(_wingLL, 0f, lowerFlap, 0f);
        pose.AddRotation(_wingRU, 0f, -upperFlap, 0f);
        pose.AddRotation(_wingRL, 0f, -lowerFlap, 0f);
    }
}
