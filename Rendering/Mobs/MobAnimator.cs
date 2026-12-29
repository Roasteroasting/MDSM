using System;
using MDSM.Entities;

namespace MDSM.Rendering;

internal readonly struct MobAnimContext
{
    public readonly float Time;
    public readonly float Seed;
    public readonly float IdleFade;
    public readonly float Breath;
    public readonly float BreathBobY;
    public readonly float Phase;
    public readonly float WalkAmp;
    public readonly float HeadYaw;
    public readonly float HeadPitch;

    public MobAnimContext(float t, float seed, float idleFade, float breath, float breathBobY, float phase, float walkAmp, float headYaw, float headPitch)
    {
        Time = t;
        Seed = seed;
        IdleFade = idleFade;
        Breath = breath;
        BreathBobY = breathBobY;
        Phase = phase;
        WalkAmp = walkAmp;
        HeadYaw = headYaw;
        HeadPitch = headPitch;
    }
}

internal interface IMobRigAnimator
{
    void Bind(BlockbenchModel model);
    void Animate(PassiveMob mob, MobPose pose, in MobAnimContext ctx);
}

internal static class MobAnimator
{
    private static readonly IMobRigAnimator[] Animators = new IMobRigAnimator[MobDefinitions.TotalSpeciesCount];
    private static readonly bool[] Bound = new bool[MobDefinitions.TotalSpeciesCount];

    static MobAnimator()
    {
        Register(MobSpecies.Cow, new QuadrupedRigAnimator(legAmp: 0.56f, bounceHeight: 0.028f, bodyRoll: 0.032f, earBounce: 0.10f, tailSpeed: 0.95f, tailAmp: 0.16f, isCow: true));
        Register(MobSpecies.Sheep, new QuadrupedRigAnimator(legAmp: 0.58f, bounceHeight: 0.032f, bodyRoll: 0.040f, earBounce: 0.13f, tailSpeed: 1.35f, tailAmp: 0.11f, isSheep: true));
        Register(MobSpecies.Pig, new QuadrupedRigAnimator(legAmp: 0.62f, bounceHeight: 0.034f, bodyRoll: 0.044f, earBounce: 0.16f, tailSpeed: 1.75f, tailAmp: 0.13f));
        Register(MobSpecies.Chicken, new ChickenRigAnimator());
        Register(MobSpecies.Zombie, new ZombieRigAnimator());
        Register(MobSpecies.Skeleton, new SkeletonRigAnimator());
        Register(MobSpecies.Spider, new SpiderRigAnimator());
        Register(MobSpecies.Deer, new DeerRigAnimator());
        Register(MobSpecies.GrizzlyBear, new GrizzlyBearRigAnimator());
        Register(MobSpecies.MountainGoat, new MountainGoatRigAnimator());
        Register(MobSpecies.DesertFox, new DesertFoxRigAnimator());
        Register(MobSpecies.MarshFrog, new MarshFrogRigAnimator());
        Register(MobSpecies.Wolf, new CanineRigAnimator(isCoyote: false));
        Register(MobSpecies.Coyote, new CanineRigAnimator(isCoyote: true));
        Register(MobSpecies.Slime, new SlimeRigAnimator());
        Register(MobSpecies.Tiger, new TigerRigAnimator());
        Register(MobSpecies.Rabbit, new RabbitRigAnimator());
        Register(MobSpecies.Pheasant, new GameBirdRigAnimator(isTurkey: false));
        Register(MobSpecies.Turkey, new GameBirdRigAnimator(isTurkey: true));
        Register(MobSpecies.Robin, new FlyingBirdRigAnimator(rootScale: 0.75f, isCorvid: false, isOwl: false));
        Register(MobSpecies.Cardinal, new FlyingBirdRigAnimator(rootScale: 0.76f, isCorvid: false, isOwl: false));
        Register(MobSpecies.BlueJay, new FlyingBirdRigAnimator(rootScale: 0.78f, isCorvid: false, isOwl: false));
        Register(MobSpecies.Goldfinch, new FlyingBirdRigAnimator(rootScale: 0.72f, isCorvid: false, isOwl: false));
        Register(MobSpecies.Crow, new FlyingBirdRigAnimator(rootScale: 1f, isCorvid: true, isOwl: false));
        Register(MobSpecies.Raven, new FlyingBirdRigAnimator(rootScale: 1f, isCorvid: true, isOwl: false));
        Register(MobSpecies.Owl, new FlyingBirdRigAnimator(rootScale: 1f, isCorvid: false, isOwl: true));
        Register(MobSpecies.Fairy, new FairyRigAnimator());
    }

    internal static void Register(MobSpecies species, IMobRigAnimator animator)
    {
        int idx = (int)species;
        if ((uint)idx >= (uint)Animators.Length) return;
        Animators[idx] = animator;
        Bound[idx] = false;
    }

    public static void PopulatePose(PassiveMob mob, MobPose pose)
    {
        BlockbenchModel model = PassiveMobModels.GetModel(mob.Species);
        pose.Clear(model);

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
            int headIdx = model.TryGetBoneIndex("head");
            if (headIdx >= 0) pose.SetScale(headIdx, 1.8f);
        }

        int idx = (int)mob.Species;
        if ((uint)idx >= (uint)Animators.Length) return;
        IMobRigAnimator animator = Animators[idx];
        if (animator == null) return;
        if (!Bound[idx])
        {
            animator.Bind(model);
            Bound[idx] = true;
        }

        var ctx = new MobAnimContext(t, seed, idleFade, breath, breathBobY, phase, walkAmp, headYaw, headPitch);
        animator.Animate(mob, pose, in ctx);
    }
}
