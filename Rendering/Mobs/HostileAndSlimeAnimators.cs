using System;
using Microsoft.Xna.Framework;
using MDSM.Entities;

namespace MDSM.Rendering;

internal sealed class ZombieRigAnimator : IMobRigAnimator
{
    private int _torso, _head, _armL, _armR, _legL, _legR;

    public void Bind(BlockbenchModel m)
    {
        _torso = m.TryGetBoneIndex("torso");
        _head = m.TryGetBoneIndex("head");
        _armL = m.TryGetBoneIndex("arm_left");
        _armR = m.TryGetBoneIndex("arm_right");
        _legL = m.TryGetBoneIndex("leg_left");
        _legR = m.TryGetBoneIndex("leg_right");
    }

    public void Animate(PassiveMob mob, MobPose pose, in MobAnimContext c)
    {
        float swing = MathF.Sin(c.Phase) * 0.54f * c.WalkAmp;
        float shambleRoll = (MathF.Sin(c.Phase) * 0.068f * c.WalkAmp) + (MathF.Sin(c.Time * 0.95f) * 0.020f * c.IdleFade);
        float shambleBob = MathF.Abs(MathF.Sin(c.Phase)) * 0.024f * c.WalkAmp + c.Breath * 0.006f;

        float attack = mob.AttackSwingProgress;
        float attackArmPitch = 0f, attackArmYaw = 0f, attackTorsoPitch = 0f, attackTorsoYaw = 0f;
        if (attack > 0.001f)
        {
            float p = Math.Clamp(attack, 0f, 1f);
            float env = MathF.Sin(p * MathF.PI);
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

        pose.AddOffset(_torso, new Vector3(0f, shambleBob, 0f));
        pose.AddRotation(_torso, -0.03f * c.WalkAmp + c.Breath * 0.014f + attackTorsoPitch, MathF.Sin(c.Phase) * 0.048f * c.WalkAmp + attackTorsoYaw, shambleRoll);
        pose.AddRotation(_head, c.HeadPitch - c.Breath * 0.024f - attackTorsoPitch * 0.4f, c.HeadYaw, -shambleRoll * 0.6f + MathF.Sin(c.Time * 0.7f) * 0.032f * c.IdleFade);

        float armBobL = MathF.Sin(c.Time * 1.6f) * 0.045f * c.IdleFade + MathF.Sin(c.Phase) * 0.07f * c.WalkAmp;
        float armBobR = MathF.Cos(c.Time * 1.5f) * 0.045f * c.IdleFade - MathF.Sin(c.Phase) * 0.07f * c.WalkAmp;
        pose.AddRotation(_armL, armBobL + attackArmPitch * 0.85f, 0.03f * c.IdleFade + attackArmYaw, 0f);
        pose.AddRotation(_armR, armBobR + attackArmPitch, -0.03f * c.IdleFade - attackArmYaw, 0f);

        pose.AddRotation(_legL, swing, 0f, 0f);
        pose.AddRotation(_legR, -swing, 0f, 0f);
    }
}

internal sealed class SkeletonRigAnimator : IMobRigAnimator
{
    private int _torso, _head, _armL, _armR, _legL, _legR;

    public void Bind(BlockbenchModel m)
    {
        _torso = m.TryGetBoneIndex("torso");
        _head = m.TryGetBoneIndex("head");
        _armL = m.TryGetBoneIndex("arm_left");
        _armR = m.TryGetBoneIndex("arm_right");
        _legL = m.TryGetBoneIndex("leg_left");
        _legR = m.TryGetBoneIndex("leg_right");
    }

    public void Animate(PassiveMob mob, MobPose pose, in MobAnimContext c)
    {
        float swing = MathF.Sin(c.Phase) * 0.52f * c.WalkAmp;
        float bob = MathF.Abs(MathF.Sin(c.Phase)) * 0.018f * c.WalkAmp + c.Breath * 0.005f;

        pose.AddOffset(_torso, new Vector3(0f, bob, 0f));
        pose.AddRotation(_torso, c.Breath * 0.008f, MathF.Sin(c.Phase) * 0.032f * c.WalkAmp, MathF.Sin(c.Phase) * 0.028f * c.WalkAmp);
        pose.AddRotation(_head, c.HeadPitch, c.HeadYaw, MathF.Sin(c.Time * 0.75f) * 0.024f * c.IdleFade);

        float sway = MathF.Sin(c.Time * 1.4f) * 0.032f * c.IdleFade;
        pose.AddRotation(_armR, sway + MathF.Sin(c.Phase) * 0.045f * c.WalkAmp, 0f, 0f);
        pose.AddRotation(_armL, -sway - MathF.Sin(c.Phase) * 0.11f * c.WalkAmp, 0f, 0f);

        pose.AddRotation(_legL, swing, 0f, 0f);
        pose.AddRotation(_legR, -swing, 0f, 0f);
    }
}

internal sealed class SpiderRigAnimator : IMobRigAnimator
{
    private static readonly string[] SpiderLegLeft = { "leg_l0", "leg_l1", "leg_l2", "leg_l3" };
    private static readonly string[] SpiderLegRight = { "leg_r0", "leg_r1", "leg_r2", "leg_r3" };
    private static readonly string[] SpiderKneeLeft = { "knee_l0", "knee_l1", "knee_l2", "knee_l3" };
    private static readonly string[] SpiderKneeRight = { "knee_r0", "knee_r1", "knee_r2", "knee_r3" };

    private int _thorax, _abdomen, _head, _fangL, _fangR;
    private readonly int[] _legL = new int[4];
    private readonly int[] _legR = new int[4];
    private readonly int[] _kneeL = new int[4];
    private readonly int[] _kneeR = new int[4];

    public void Bind(BlockbenchModel m)
    {
        _thorax = m.TryGetBoneIndex("thorax");
        _abdomen = m.TryGetBoneIndex("abdomen");
        _head = m.TryGetBoneIndex("head");
        _fangL = m.TryGetBoneIndex("fang_left");
        _fangR = m.TryGetBoneIndex("fang_right");
        for (int i = 0; i < 4; i++)
        {
            _legL[i] = m.TryGetBoneIndex(SpiderLegLeft[i]);
            _legR[i] = m.TryGetBoneIndex(SpiderLegRight[i]);
            _kneeL[i] = m.TryGetBoneIndex(SpiderKneeLeft[i]);
            _kneeR[i] = m.TryGetBoneIndex(SpiderKneeRight[i]);
        }
    }

    public void Animate(PassiveMob mob, MobPose pose, in MobAnimContext c)
    {
        float bodyBounce = MathF.Abs(MathF.Sin(c.Phase * 2f)) * 0.016f * c.WalkAmp;
        pose.AddOffset(_thorax, new Vector3(0f, bodyBounce + c.Breath * 0.005f, 0f));
        pose.AddRotation(_abdomen, MathF.Sin(c.Time * 1.9f) * 0.042f * c.IdleFade + MathF.Sin(c.Phase * 2f) * 0.045f * c.WalkAmp,
            MathF.Cos(c.Time * 0.95f) * 0.032f * c.IdleFade, 0f);
        pose.AddRotation(_head, c.HeadPitch * 0.5f, c.HeadYaw * 0.55f, 0f);

        float fangTwitch = MathF.Sin(c.Time * 3.8f) * 0.06f * c.IdleFade;
        pose.AddRotation(_fangL, fangTwitch, 0f, -MathF.Abs(fangTwitch) * 0.3f);
        pose.AddRotation(_fangR, -fangTwitch, 0f, MathF.Abs(fangTwitch) * 0.3f);

        for (int i = 0; i < 4; i++)
        {
            for (int side = 0; side < 2; side++)
            {
                bool isLeft = side == 0;
                float s = isLeft ? 1f : -1f;
                int legIdx = isLeft ? _legL[i] : _legR[i];
                int kneeIdx = isLeft ? _kneeL[i] : _kneeR[i];

                float legPhase = c.Phase + (((i + side) & 1) == 0 ? 0f : MathF.PI) + i * 0.18f;
                float sweepY = MathF.Sin(legPhase) * 0.20f * c.WalkAmp;
                float lift = Math.Max(0f, MathF.Cos(legPhase)) * 0.18f * c.WalkAmp;
                float kneeFlex = Math.Max(0f, MathF.Cos(legPhase)) * 0.15f * c.WalkAmp;

                pose.AddRotation(legIdx, 0f, sweepY * s, lift * s);
                pose.AddRotation(kneeIdx, 0f, 0f, -kneeFlex * s);
            }
        }
    }
}

internal sealed class MarshFrogRigAnimator : IMobRigAnimator
{
    private int _body, _head, _vocalSac, _legFl, _legFr, _legBl, _legBr, _shinBl, _shinBr;

    public void Bind(BlockbenchModel m)
    {
        _body = m.TryGetBoneIndex("body");
        _head = m.TryGetBoneIndex("head");
        _vocalSac = m.TryGetBoneIndex("vocal_sac");
        _legFl = m.TryGetBoneIndex("leg_fl");
        _legFr = m.TryGetBoneIndex("leg_fr");
        _legBl = m.TryGetBoneIndex("leg_bl");
        _legBr = m.TryGetBoneIndex("leg_br");
        _shinBl = m.TryGetBoneIndex("shin_bl");
        _shinBr = m.TryGetBoneIndex("shin_br");
    }

    public void Animate(PassiveMob mob, MobPose pose, in MobAnimContext c)
    {
        bool swimming = mob.IsSwimming;
        bool airborne = !mob.Grounded && !swimming;
        float crouch = Math.Max(mob.HopCrouch, mob.LandingSquash * 0.85f);

        float sacWave = (MathF.Sin(c.Time * 2.6f + c.Seed) * 0.5f + 0.5f) * c.IdleFade;
        float sacPulse = 1f + sacWave * (swimming ? 0.18f : 0.42f);
        pose.SetScale(_vocalSac, new Vector3(1f + (sacPulse - 1f) * 0.55f, sacPulse, 1f + (sacPulse - 1f) * 0.65f));

        if (swimming)
        {
            float kick = (MathF.Sin(c.Time * 5.2f + c.Seed) * 0.5f + 0.5f);
            pose.AddOffset(_body, new Vector3(0f, c.Breath * 0.015f, 0f));
            pose.AddRotation(_body, -0.08f + MathF.Cos(c.Time * 5.2f + c.Seed) * 0.05f, 0f, 0f);
            pose.AddRotation(_legFl, -0.35f + kick * 0.25f, 0.25f, 0.2f);
            pose.AddRotation(_legFr, -0.35f + kick * 0.25f, -0.25f, -0.2f);
            pose.AddRotation(_legBl, -1.15f * kick - 0.15f, -0.25f * kick, 0f);
            pose.AddRotation(_shinBl, -0.65f * kick, 0f, 0f);
            pose.AddRotation(_legBr, -1.15f * kick - 0.15f, 0.25f * kick, 0f);
            pose.AddRotation(_shinBr, -0.65f * kick, 0f, 0f);
        }
        else if (airborne)
        {
            float pitch = Math.Clamp(mob.VelocityY * 0.09f, -0.28f, 0.42f);
            pose.AddOffset(_body, new Vector3(0f, 0.05f, 0f));
            pose.AddRotation(_body, pitch, 0f, 0f);
            pose.AddRotation(_legFl, 0.45f, 0f, 0.12f);
            pose.AddRotation(_legFr, 0.45f, 0f, -0.12f);
            pose.AddRotation(_legBl, -1.35f, -0.22f, 0f);
            pose.AddRotation(_shinBl, -0.78f, 0f, 0f);
            pose.AddRotation(_legBr, -1.35f, 0.22f, 0f);
            pose.AddRotation(_shinBr, -0.78f, 0f, 0f);
        }
        else
        {
            pose.AddOffset(_body, new Vector3(0f, c.Breath * 0.012f - crouch * 0.045f, 0f));
            pose.AddRotation(_body, -crouch * 0.18f, 0f, 0f);
            pose.AddRotation(_legBl, crouch * 0.16f, 0f, 0f);
            pose.AddRotation(_legBr, crouch * 0.16f, 0f, 0f);
            pose.AddRotation(_legFl, -crouch * 0.14f, 0f, 0f);
            pose.AddRotation(_legFr, -crouch * 0.14f, 0f, 0f);
        }
        pose.AddRotation(_head, c.HeadPitch * 0.5f, c.HeadYaw * 0.5f, 0f);
    }
}

internal sealed class SlimeRigAnimator : IMobRigAnimator
{
    private int _body, _faceAwake, _faceSleepy;

    public void Bind(BlockbenchModel m)
    {
        _body = m.TryGetBoneIndex("body");
        _faceAwake = m.TryGetBoneIndex("face_awake");
        _faceSleepy = m.TryGetBoneIndex("face_sleepy");
    }

    public void Animate(PassiveMob mob, MobPose pose, in MobAnimContext c)
    {
        if (mob.SlimeChilled)
        {
            pose.Hide(_faceAwake);
            pose.Show(_faceSleepy);
            float slow = MathF.Sin(c.Time * 0.85f) * 0.058f * c.IdleFade;
            float csy = 0.84f - slow;
            float csxz = 1f / MathF.Sqrt(Math.Max(0.6f, csy));
            pose.SetScale(_body, new Vector3(csxz, csy, csxz));
            return;
        }
        pose.Show(_faceAwake);
        pose.Hide(_faceSleepy);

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
                float wobble = MathF.Sin(c.Time * 2.4f) * 0.06f * c.IdleFade;
                sy = 1f + wobble;
                sxz = 1f / MathF.Sqrt(Math.Max(0.6f, sy));
            }
        }
        pose.SetScale(_body, new Vector3(sxz, sy, sxz));
    }
}
