using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.Entities;
using MDSM.Inventories;

namespace MDSM.Rendering;

internal static class PassiveMobModels
{
    private static readonly string[] ModelFiles =
    {
        "Models/Mobs/pig.bbmodel",
        "Models/Mobs/cow.bbmodel",
        "Models/Mobs/sheep.bbmodel",
        "Models/Mobs/chicken.bbmodel",
        "Models/Mobs/zombie.bbmodel",
        "Models/Mobs/skeleton.bbmodel",
        "Models/Mobs/spider.bbmodel",
        "Models/Mobs/deer.bbmodel",
        "Models/Mobs/grizzly_bear.bbmodel",
        "Models/Mobs/mountain_goat.bbmodel",
        "Models/Mobs/desert_fox.bbmodel",
        "Models/Mobs/marsh_frog.bbmodel",
        "Models/Mobs/wolf.bbmodel",
        "Models/Mobs/coyote.bbmodel",
        "Models/Mobs/slime.bbmodel",
        "Models/Mobs/tiger.bbmodel",
        "Models/Mobs/rabbit.bbmodel",
        "Models/Mobs/pheasant.bbmodel",
        "Models/Mobs/turkey.bbmodel",
        "Models/Mobs/robin.bbmodel",
        "Models/Mobs/cardinal.bbmodel",
        "Models/Mobs/blue_jay.bbmodel",
        "Models/Mobs/goldfinch.bbmodel",
        "Models/Mobs/crow.bbmodel",
        "Models/Mobs/raven.bbmodel",
        "Models/Mobs/owl.bbmodel",
        "Models/Mobs/fairy.bbmodel",
    };

    private static readonly Lazy<BlockbenchModel[]> Models = new(LoadAll);

    [ThreadStatic]
    private static MobPose _scratchPose;
    [ThreadStatic]
    private static Dictionary<string, Matrix> _scratchBones;

    private static BlockbenchModel[] LoadAll()
    {
        var loaded = new BlockbenchModel[ModelFiles.Length];
        for (int i = 0; i < ModelFiles.Length; i++)
            loaded[i] = BlockbenchModelLoader.LoadFromContent(ModelFiles[i]);
        return loaded;
    }

    public static BlockbenchModel GetModel(MobSpecies species) => Models.Value[(int)species];

    public static void Append(CuboidModelBuilder mesh, PassiveMob mob, Dictionary<string, Matrix> outBoneMatrices = null, Func<string, Color> cubeTint = null, Vector3? positionOverride = null, float scaleOverride = 1f, bool unshaded = false)
    {
        BlockbenchModel model = GetModel(mob.Species);
        mesh.SetTextureSize(model.TextureWidth, model.TextureHeight);

        MobPose pose = _scratchPose ??= new MobPose();
        MobAnimator.PopulatePose(mob, pose);
        if (scaleOverride != 1f) pose.RootScale *= scaleOverride;

        Vector3 pos = positionOverride ?? mob.Position;
        Matrix world = Matrix.CreateRotationY(mob.Yaw) * Matrix.CreateTranslation(pos);
        Color tint = Color.White;
        if (mob.HurtSeconds > 0 && mob.Species != MobSpecies.Slime)
            tint = new Color(255, 85, 85);
        else if (mob.Burning.Remaining > 0 && mob.Species != MobSpecies.Slime)
        {
            float flicker = 0.84f + 0.16f * MathF.Sin(mob.AnimTime * 19f + (mob.AnimSeed & 0xFF) * 0.13f);
            tint = new Color((byte)255, (byte)Math.Clamp(185f * flicker + 28f, 0f, 255f), (byte)Math.Clamp(115f * flicker + 18f, 0f, 255f));
        }
        model.AppendTo(mesh, world, tint, pose, outBoneMatrices, cubeTint: cubeTint, unshaded: unshaded);
    }

    internal static void AppendBow(CuboidModelBuilder mesh, PassiveMob mob, Matrix? gripBoneMatrix = null)
    {
        Matrix gripWorld;
        if (gripBoneMatrix.HasValue)
        {
            gripWorld = gripBoneMatrix.Value;
        }
        else
        {
            var bones = _scratchBones ??= new Dictionary<string, Matrix>(16, StringComparer.Ordinal);
            bones.Clear();
            BlockbenchModel model = GetModel(mob.Species);
            MobPose pose = _scratchPose ??= new MobPose();
            MobAnimator.PopulatePose(mob, pose);
            Matrix world = Matrix.CreateRotationY(mob.Yaw) * Matrix.CreateTranslation(mob.Position);
            model.EvaluateBoneMatrices(world, pose, bones);
            if (!bones.TryGetValue("bow_grip", out gripWorld) && !bones.TryGetValue("arm_right", out gripWorld))
                gripWorld = Matrix.CreateTranslation(-0.28f, 0.72f, -0.08f) * world;
        }

        // Bow anchor sits at the bone's model-space origin transformed by bone world matrix.
        Vector3 gripAnchor = gripBoneMatrix.HasValue || GetModel(mob.Species).BonesByName.ContainsKey("bow_grip")
            ? Vector3.Transform(GetModel(mob.Species).BonesByName["bow_grip"].Origin * BlockbenchModel.UnitScale, gripWorld)
            : gripWorld.Translation;

        Matrix turn = Matrix.CreateRotationZ(0.74f) * Matrix.CreateRotationY(mob.Yaw + 0.24f);
        Vector3 right = Vector3.TransformNormal(Vector3.Right, turn) * 3.2f;
        Vector3 up = Vector3.TransformNormal(Vector3.Up, turn) * 3.2f;
        Vector3 center = gripAnchor + right * (2.5f / 64f) - up * (0.5f / 64f);
        mesh.Sprite(Items.Bow, center, right, up, mob.HurtSeconds > 0 ? new Color(255, 85, 85) : Color.White);
    }

    internal static void AppendFoxMouthItem(CuboidModelBuilder mesh, PassiveMob mob, Matrix? headBoneMatrix = null)
    {
        if (mob == null || mob.Species != MobSpecies.DesertFox || mob.MouthItem == default || !Items.IsSprite(mob.MouthItem))
            return;
        Matrix headWorld;
        if (headBoneMatrix.HasValue)
        {
            headWorld = headBoneMatrix.Value;
        }
        else
        {
            var bones = _scratchBones ??= new Dictionary<string, Matrix>(16, StringComparer.Ordinal);
            bones.Clear();
            BlockbenchModel model = GetModel(mob.Species);
            MobPose pose = _scratchPose ??= new MobPose();
            MobAnimator.PopulatePose(mob, pose);
            Matrix world = Matrix.CreateRotationY(mob.Yaw) * Matrix.CreateTranslation(mob.Position);
            model.EvaluateBoneMatrices(world, pose, bones);
            if (!bones.TryGetValue("head", out headWorld))
                headWorld = Matrix.CreateTranslation(0f, 8.2f * BlockbenchModel.UnitScale, -4.4f * BlockbenchModel.UnitScale) * world;
        }

        // desert_fox.bbmodel snout spans [-1.5..1.5, 6.45..8.45, -12.0..-9.0]; tuck item horizontally protruding from the jaw.
        Vector3 mouthLocal = new Vector3(0f, 6.60f, -12.1f) * BlockbenchModel.UnitScale;
        Vector3 mouthWorld = Vector3.Transform(mouthLocal, headWorld);
        Vector3 right = Vector3.TransformNormal(Vector3.Right, headWorld) * 2.2f;
        Vector3 up = Vector3.TransformNormal(new Vector3(0f, -0.25f, -0.97f), headWorld) * 2.2f;
        mesh.Sprite(mob.MouthItem, mouthWorld, right, up, mob.HurtSeconds > 0 ? new Color(255, 85, 85) : Color.White);
    }

    public static bool TryGetSnoutWorldPosition(PassiveMob mob, out Vector3 worldPos, out Vector3 forwardDir)
    {
        worldPos = mob.Position + Vector3.Up * (mob.Definition.Height * 0.65f);
        forwardDir = Vector3.TransformNormal(Vector3.Forward, Matrix.CreateRotationY(mob.Yaw));

        BlockbenchModel model = GetModel(mob.Species);
        var bones = _scratchBones ??= new Dictionary<string, Matrix>(24, StringComparer.Ordinal);
        bones.Clear();

        MobPose pose = _scratchPose ??= new MobPose();
        MobAnimator.PopulatePose(mob, pose);

        Matrix world = Matrix.CreateRotationY(mob.Yaw) * Matrix.CreateTranslation(mob.Position);
        model.EvaluateBoneMatrices(world, pose, bones);

        string anchorName = model.BonesByName.ContainsKey("snout") ? "snout" : "head";
        if (!bones.TryGetValue(anchorName, out Matrix anchorMat))
            return false;

        Vector3 localOrigin = model.BonesByName[anchorName].Origin * BlockbenchModel.UnitScale;
        worldPos = Vector3.Transform(localOrigin, anchorMat);
        Vector3 fwd = Vector3.TransformNormal(Vector3.Forward, anchorMat);
        if (fwd.LengthSquared() > 1e-6f) forwardDir = Vector3.Normalize(fwd);
        return true;
    }

    public static BoundingBox MeasureBoneBounds(PassiveMob mob, string boneName)
    {
        BlockbenchModel model = GetModel(mob.Species);
        var temp = new CuboidModelBuilder(model.TextureWidth, model.TextureHeight);
        MobPose pose = _scratchPose ??= new MobPose();
        MobAnimator.PopulatePose(mob, pose);
        Matrix world = Matrix.CreateRotationY(mob.Yaw) * Matrix.CreateTranslation(mob.Position);
        model.AppendTo(temp, world, Color.White, pose, null, boneName);

        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        for (int i = 0; i < temp.Count; i++)
        {
            min = Vector3.Min(min, temp.Vertices[i].Position);
            max = Vector3.Max(max, temp.Vertices[i].Position);
        }
        return temp.Count == 0 ? default : new BoundingBox(min, max);
    }
}
