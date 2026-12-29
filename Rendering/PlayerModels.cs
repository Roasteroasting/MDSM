using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.Core;
using MDSM.Inventories;

namespace MDSM.Rendering;

internal static class PlayerModels
{
    public const int ArmorStyleCount = 13; // Leather..Obsidian, RunningBoots, Titanium..THC, LocatorGlasses
    public static readonly string[] ArmorTextureNames =
    {
        "Mobs/armor_leather",
        "Mobs/armor_wood",
        "Mobs/armor_stone",
        "Mobs/armor_iron",
        "Mobs/armor_diamond",
        "Mobs/armor_obsidian",
        "Mobs/armor_running",
        "Mobs/armor_titanium",
        "Mobs/armor_hardened_steel",
        "Mobs/armor_tantalum",
        "Mobs/armor_tungsten_carbide",
        "Mobs/armor_thc",
        "Mobs/armor_locator_glasses",
    };

    private static readonly Lazy<BlockbenchModel> PlayerLazy =
        new(() => BlockbenchModelLoader.LoadFromContent("Models/player.bbmodel"));
    private static readonly Lazy<BlockbenchModel> ArmorLazy =
        new(() => BlockbenchModelLoader.LoadFromContent("Models/player_armor.bbmodel"));

    [ThreadStatic]
    private static MobPose _scratchPose;

    public static BlockbenchModel PlayerModel => PlayerLazy.Value;
    public static BlockbenchModel ArmorModel => ArmorLazy.Value;

    public static bool IsTintedOutfitCube(string cubeName) =>
        cubeName is "torso_tunic" or "arm_left_sleeve" or "arm_right_sleeve";

    public static bool TryGetArmorStyleIndex(ItemId item, out int styleIndex)
    {
        styleIndex = -1;
        if (item.Value == 0 || !Items.IsDefined(item)) return false;
        if (item == Items.RunningBoots)
        {
            styleIndex = 6;
            return true;
        }
        if (item == MDSM.Worlds.SubterraneanContent.LocatorGlasses)
        {
            styleIndex = 12;
            return true;
        }
        // Standard armor IDs: 304 + material * 4 + slot (6 materials x 4 slots = 304..327).
        if (item.Value >= 304 && item.Value < 328)
        {
            styleIndex = (item.Value - 304) / 4;
            return true;
        }
        return MDSM.Worlds.DeepContent.TryGetArmorStyleIndex(item, out styleIndex);
    }

    public static void AppendPlayer(
        CuboidModelBuilder mesh,
        in PlayerVisualState state,
        Dictionary<string, Matrix> outBoneMatrices = null,
        MobPose poseOverride = null)
    {
        BlockbenchModel model = PlayerModel;
        mesh.SetTextureSize(model.TextureWidth, model.TextureHeight);

        MobPose pose = poseOverride ?? (_scratchPose ??= new MobPose());
        if (poseOverride == null) PlayerAnimator.PopulatePose(in state, pose);

        Matrix world = Matrix.CreateRotationY(-state.BodyYaw) * Matrix.CreateTranslation(state.Position);
        Color baseTint = state.Hurt ? new Color(255, 95, 95) : Color.White;
        Color outfitColor = PlayerColors.Get(state.ColorIndex);
        model.AppendTo(mesh, world, baseTint, pose, outBoneMatrices, null,
            name => IsTintedOutfitCube(name) ? outfitColor : Color.White);
    }

    public static void AppendArmorSlot(
        CuboidModelBuilder mesh,
        in PlayerVisualState state,
        ArmorSlot slot,
        MobPose poseOverride = null)
    {
        BlockbenchModel model = ArmorModel;
        mesh.SetTextureSize(model.TextureWidth, model.TextureHeight);

        MobPose pose = poseOverride ?? (_scratchPose ??= new MobPose());
        if (poseOverride == null) PlayerAnimator.PopulatePose(in state, pose);

        // Hide every armor cube belonging to other slots by passing a targeted bone mask via cubeTint?
        // Better: iterate matching bone subtrees via filterBoneSubtree or hide unrelated slots in a cloned/temp pose.
        // Wait: all cubes in player_armor.bbmodel live on shared skeleton bones (head, torso, arm_*, leg_*),
        // so we filter directly by cube name using alpha=0? No, EmitBone still emits alpha=0 vertices!
        // Instead, emit directly by checking slot cube membership via a fast helper.
        Matrix world = Matrix.CreateRotationY(-state.BodyYaw) * Matrix.CreateTranslation(state.Position);
        Color tint = state.Hurt ? new Color(255, 95, 95) : Color.White;
        AppendArmorFiltered(model, mesh, world, tint, pose, slot);
    }

    private static bool BelongsToSlot(string cubeName, ArmorSlot slot) => slot switch
    {
        ArmorSlot.Helmet => cubeName == "armor_helmet",
        ArmorSlot.Chestplate => cubeName is "armor_chest" or "armor_shoulder_left" or "armor_shoulder_right",
        ArmorSlot.Leggings => cubeName is "armor_waist" or "armor_leg_left" or "armor_leg_right",
        ArmorSlot.Boots => cubeName is "armor_boot_left" or "armor_boot_right",
        ArmorSlot.Face => cubeName == "armor_face",
        _ => false,
    };

    private static void AppendArmorFiltered(
        BlockbenchModel model,
        CuboidModelBuilder mesh,
        Matrix entityWorld,
        Color tint,
        MobPose pose,
        ArmorSlot slot)
    {
        const float degToRad = MathF.PI / 180f;
        Matrix rootLocal = Matrix.Identity;
        Matrix rootModelRot = Matrix.Identity;
        if (pose.RootScale != 1f) rootLocal = Matrix.CreateScale(pose.RootScale);
        if (pose.RootRotationRadians != Vector3.Zero)
        {
            Matrix rot = BlockbenchModel.CreateEulerXyz(pose.RootRotationRadians);
            rootLocal *= rot;
            rootModelRot = rot;
        }
        if (pose.RootPositionOffset != Vector3.Zero)
            rootLocal *= Matrix.CreateTranslation(pose.RootPositionOffset);

        Matrix startWorld = rootLocal * entityWorld;
        for (int i = 0; i < model.RootBones.Count; i++)
            EmitArmorBone(model.RootBones[i], startWorld, rootModelRot);

        void EmitArmorBone(BlockbenchBone bone, Matrix parentWorld, Matrix parentModelRot)
        {
            BonePose p = BonePose.Identity;
            if (pose.TryGet(bone.Name, out BonePose bp)) p = bp;
            if (p.Visible == false || (p.Visible == null && !bone.Visibility)) return;

            Vector3 pivot = bone.Origin * BlockbenchModel.UnitScale;
            Vector3 totalRot = bone.RotationDegrees * degToRad + p.RotationRadians;
            Matrix rotMatrix = totalRot == Vector3.Zero ? Matrix.Identity : BlockbenchModel.CreateEulerXyz(totalRot);
            Matrix boneLocal;
            if (p.Scale == Vector3.One && totalRot == Vector3.Zero)
                boneLocal = p.PositionOffset == Vector3.Zero ? Matrix.Identity : Matrix.CreateTranslation(p.PositionOffset);
            else
            {
                boneLocal = Matrix.CreateTranslation(-pivot);
                if (p.Scale != Vector3.One) boneLocal *= Matrix.CreateScale(p.Scale);
                if (totalRot != Vector3.Zero) boneLocal *= rotMatrix;
                boneLocal *= Matrix.CreateTranslation(pivot);
                if (p.PositionOffset != Vector3.Zero) boneLocal *= Matrix.CreateTranslation(p.PositionOffset);
            }

            Matrix boneWorld = boneLocal * parentWorld;
            Matrix boneModelRot = rotMatrix * parentModelRot;

            for (int i = 0; i < bone.Cubes.Count; i++)
            {
                BlockbenchCube cube = bone.Cubes[i];
                if (!cube.Visibility || !BelongsToSlot(cube.Name, slot)) continue;

                Vector3 min = (cube.From - new Vector3(cube.Inflate)) * BlockbenchModel.UnitScale;
                Vector3 max = (cube.To + new Vector3(cube.Inflate)) * BlockbenchModel.UnitScale;
                Matrix cubeWorld = boneWorld;
                Matrix cubeModelRot = boneModelRot;
                if (cube.RotationDegrees != Vector3.Zero)
                {
                    Vector3 cp = cube.Origin * BlockbenchModel.UnitScale;
                    Matrix cRot = BlockbenchModel.CreateEulerXyz(cube.RotationDegrees * degToRad);
                    cubeWorld = Matrix.CreateTranslation(-cp) * cRot * Matrix.CreateTranslation(cp) * boneWorld;
                    cubeModelRot = cRot * boneModelRot;
                }
                mesh.CuboidBoxUv(min, max, cube.RawSizeUnits, cube.UvOffset, cubeWorld, cubeModelRot, tint, cube.BoxUv ? null : cube.Faces);
            }

            for (int i = 0; i < bone.Children.Count; i++)
                EmitArmorBone(bone.Children[i], boneWorld, boneModelRot);
        }
    }
}
