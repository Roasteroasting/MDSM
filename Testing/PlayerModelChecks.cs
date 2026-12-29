using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.Core;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Rendering;
using MDSM.Worlds;

namespace MDSM.Testing;

internal static class PlayerModelChecks
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    public static void Run()
    {
        VerifyModelsAndUvs();
        VerifyArmorCoverageAndInflation();
        VerifyAnimatorPoses();
        VerifyFlightVsRunningBoots();
        VerifyThirdPersonCamera();
    }

    private static void VerifyModelsAndUvs()
    {
        BlockbenchModel player = PlayerModels.PlayerModel;
        BlockbenchModel armor = PlayerModels.ArmorModel;

        string[] requiredBones = { "root", "torso", "head", "arm_left", "arm_right", "hand_right", "leg_left", "leg_right" };
        foreach (string bone in requiredBones)
        {
            Require(player.BonesByName.ContainsKey(bone), $"player.bbmodel missing required bone '{bone}'.");
            if (bone != "hand_right")
                Require(armor.BonesByName.ContainsKey(bone), $"player_armor.bbmodel missing matching bone '{bone}'.");
        }

        ValidateBoxUvs(player, "player.bbmodel");
        ValidateBoxUvs(armor, "player_armor.bbmodel");

        // Verify standing height ~1.83 blocks and sole near Y=0.
        var mesh = new CuboidModelBuilder(player.TextureWidth, player.TextureHeight);
        var idle = new PlayerVisualState(Vector3.Zero, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, false, true, false, false, false, false, 0, default);
        PlayerModels.AppendPlayer(mesh, in idle);
        Require(mesh.Count >= 12 * 36, $"Expected >= 12 player cubes worth of vertices, got {mesh.Count}.");
        float minY = float.MaxValue, maxY = float.MinValue;
        for (int i = 0; i < mesh.Count; i++)
        {
            minY = MathF.Min(minY, mesh.Vertices[i].Position.Y);
            maxY = MathF.Max(maxY, mesh.Vertices[i].Position.Y);
        }
        Require(MathF.Abs(minY) < 0.02f, $"Player sole Y drifted from 0: {minY}.");
        Require(maxY is > 1.78f and < 1.92f, $"Player standing height unexpected: {maxY}.");
    }

    private static void ValidateBoxUvs(BlockbenchModel model, string label)
    {
        Require(model.TextureWidth == 64 && model.TextureHeight == 64, $"{label} must use 64x64 texture resolution.");
        var occupied = new List<(Rectangle Rect, string Name)>();
        foreach (BlockbenchCube cube in model.Cubes)
        {
            Vector3 size = cube.RawSizeUnits;
            int dx = (int)MathF.Round(size.X), dy = (int)MathF.Round(size.Y), dz = (int)MathF.Round(size.Z);
            Require(MathF.Abs(size.X - dx) < 0.001f && MathF.Abs(size.Y - dy) < 0.001f && MathF.Abs(size.Z - dz) < 0.001f,
                $"{label} cube '{cube.Name}' has non-integer Box UV dimensions {size}.");
            int iw = 2 * dz + 2 * dx;
            int ih = dz + dy;
            int u = (int)MathF.Round(cube.UvOffset.X);
            int v = (int)MathF.Round(cube.UvOffset.Y);
            var rect = new Rectangle(u, v, iw, ih);
            Require(rect.Left >= 0 && rect.Top >= 0 && rect.Right <= model.TextureWidth && rect.Bottom <= model.TextureHeight,
                $"{label} cube '{cube.Name}' UV island {rect} exceeds 64x64.");
            foreach (var (other, otherName) in occupied)
                Require(!rect.Intersects(other), $"{label} UV overlap between '{cube.Name}' {rect} and '{otherName}' {other}.");
            occupied.Add((rect, cube.Name));
        }
    }

    private static void VerifyArmorCoverageAndInflation()
    {
        var bodyMesh = new CuboidModelBuilder(64, 64);
        var state = new PlayerVisualState(Vector3.Zero, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, false, true, false, false, false, false, 0, default);
        PlayerModels.AppendPlayer(bodyMesh, in state);
        BoundingBox bodyBounds = BoundsOf(bodyMesh);

        foreach (ArmorMaterial mat in Enum.GetValues<ArmorMaterial>())
        {
            foreach (ArmorSlot slot in new[] { ArmorSlot.Helmet, ArmorSlot.Chestplate, ArmorSlot.Leggings, ArmorSlot.Boots })
            {
                ItemId item = Items.Armor(mat, slot);
                // Style index 6 is reserved for Running Boots; deep tiers (Titanium..THC) shift by +1 to 7..11.
                int expectedStyle = mat >= ArmorMaterial.Titanium ? (int)mat + 1 : (int)mat;
                Require(PlayerModels.TryGetArmorStyleIndex(item, out int style) && style == expectedStyle,
                    $"Unexpected armor style mapping for {mat} {slot}: {style}.");
                var armorMesh = new CuboidModelBuilder(64, 64);
                PlayerModels.AppendArmorSlot(armorMesh, in state, slot);
                Require(armorMesh.Count > 0, $"Armor slot {slot} emitted zero vertices.");
                BoundingBox ab = BoundsOf(armorMesh);
                Require(ab.Max.X - ab.Min.X > 0.2f && ab.Max.Y - ab.Min.Y > 0.1f,
                    $"Armor slot {slot} bounds collapsed: {ab}.");
                if (slot == ArmorSlot.Helmet)
                    Require(ab.Max.Y > bodyBounds.Max.Y + 0.01f, "Helmet did not inflate cleanly above hair cap.");
                if (slot == ArmorSlot.Chestplate)
                    Require(ab.Max.X > bodyBounds.Max.X + 0.01f, "Chestplate pauldrons did not inflate outside sleeves.");
            }
        }

        Require(PlayerModels.TryGetArmorStyleIndex(Items.RunningBoots, out int runStyle) && runStyle == 6,
            "RunningBoots did not map to armor style 6.");
        Require(!PlayerModels.TryGetArmorStyleIndex(Items.Apple, out _), "Non-armor item mapped to armor style.");
    }

    private static void VerifyAnimatorPoses()
    {
        var pose = new MobPose();
        // Idle + extreme head yaw/pitch clamps.
        var clamped = new PlayerVisualState(Vector3.Zero, 0f, MathF.PI, 1.5f, 0f, 0f, 0f, 1.2f, 0f, 0f, false, true, false, false, false, false, 0, default);
        PlayerAnimator.PopulatePose(in clamped, pose);
        Require(pose.TryGet("head", out BonePose headPose), "Missing head pose.");
        Require(MathF.Abs(headPose.RotationRadians.Y) <= 1.20f, $"Head yaw clamp exceeded: {headPose.RotationRadians.Y}.");
        Require(headPose.RotationRadians.X <= 1.40f && headPose.RotationRadians.X >= 1.20f, $"Head pitch unexpected: {headPose.RotationRadians.X}.");

        // Walk swing moves legs opposite ways.
        var walk = new PlayerVisualState(Vector3.Zero, 0f, 0f, 0f, MathHelper.PiOver2, 1f, 0f, 1f, 0f, 0f, false, true, false, false, false, false, 0, default);
        PlayerAnimator.PopulatePose(in walk, pose);
        pose.TryGet("leg_left", out BonePose ll);
        pose.TryGet("leg_right", out BonePose lr);
        Require(ll.RotationRadians.X > 0.5f && lr.RotationRadians.X < -0.5f, "Walk leg swing did not alternate oppositely.");

        // Crouch leans torso forward (-X) and drops root Y.
        var crouch = new PlayerVisualState(Vector3.Zero, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, true, true, false, false, false, false, 0, default);
        PlayerAnimator.PopulatePose(in crouch, pose);
        pose.TryGet("torso", out BonePose ct);
        Require(ct.RotationRadians.X < -0.25f && pose.RootPositionOffset.Y < -0.08f, "Crouch pose did not lean forward and lower torso.");

        // Swim tilts torso forward horizontally.
        var swim = new PlayerVisualState(Vector3.Zero, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, false, false, true, false, false, false, 0, default);
        PlayerAnimator.PopulatePose(in swim, pose);
        pose.TryGet("torso", out BonePose st);
        Require(st.RotationRadians.X < -0.5f, "Swim pose did not pitch torso forward.");

        // Boat pose raises legs forward (+X).
        var boat = new PlayerVisualState(Vector3.Zero, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, false, false, false, false, true, false, 0, default);
        PlayerAnimator.PopulatePose(in boat, pose);
        pose.TryGet("leg_left", out BonePose bl);
        Require(bl.RotationRadians.X > 1.0f, "Boat seated pose did not raise legs forward.");

        // Swing lifts right arm dramatically.
        var swing = new PlayerVisualState(Vector3.Zero, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 0f, 0.35f, false, true, false, false, false, false, 0, Items.Tool(ToolTier.Diamond, ToolKind.Sword));
        PlayerAnimator.PopulatePose(in swing, pose);
        pose.TryGet("arm_right", out BonePose sr);
        Require(sr.RotationRadians.X > 1.2f, $"Swing pose did not raise right arm: {sr.RotationRadians.X}.");
    }

    private static void VerifyFlightVsRunningBoots()
    {
        var world = PigChecks.Flat();
        var cam = new Camera();
        cam.RestoreOrientation(0f, 0f);

        // Creative 3x flight keeps WalkPhase rate calm and capped.
        var flyer = new Player(new(30, 12, 30)) { Settings = new() { GameMode = GameMode.Creative } };
        var flyTracker = new PlayerVisualTracker();
        flyTracker.Update(flyer, cam, 1f / 60f);
        for (int i = 0; i < 60; i++)
        {
            flyer.Update(world, Vector3.Right, false, 1f / 60f, fastFlight: true);
            flyTracker.Update(flyer, cam, 1f / 60f);
        }
        float flightPhase = flyTracker.WalkPhase;

        // Grounded Running Boots keeps its fast stride rate (dist * 2.35f).
        var eq = new Inventory();
        eq.SetEquipment((int)ArmorSlot.Boots, new ItemStack(Items.RunningBoots, 1));
        var runner = new Player(new(30, 1, 30), equipment: eq) { Settings = new() { GameMode = GameMode.Survival } };
        var runTracker = new PlayerVisualTracker();
        runTracker.Update(runner, cam, 1f / 60f);
        for (int i = 0; i < 60; i++)
        {
            runner.Update(world, Vector3.Right, false, 1f / 60f);
            runTracker.Update(runner, cam, 1f / 60f);
        }
        float runPhase = runTracker.WalkPhase;
        Require(flightPhase < 6.0f && flightPhase > 1.0f, $"3x flight WalkPhase pumped too fast or froze: {flightPhase:F2}.");
        Require(runPhase > 10.0f && runPhase > flightPhase * 2.0f,
            $"Running Boots stride animation slowed down unexpectedly (run={runPhase:F2}, flight={flightPhase:F2}).");

        // Flight pose stays calm/gliding across WalkPhase values.
        var poseA = new MobPose();
        var poseB = new MobPose();
        var flyA = new PlayerVisualState(Vector3.Zero, 0f, 0f, 0f, 0f, 1f, 0f, 1.0f, 0f, 0f, false, false, false, true, false, false, 0, default);
        var flyB = flyA with { WalkPhase = 2.1f };
        PlayerAnimator.PopulatePose(in flyA, poseA);
        PlayerAnimator.PopulatePose(in flyB, poseB);
        poseA.TryGet("arm_left", out BonePose fa);
        poseB.TryGet("arm_left", out BonePose fb);
        Require(fa.RotationRadians == fb.RotationRadians, "Flying limb pose still oscillates with WalkPhase.");
    }

    private static void VerifyThirdPersonCamera()
    {
        var cam = new Camera { Position = new Vector3(32.5f, 3.62f, 32.5f) };
        cam.RestoreOrientation(0f, 0f);
        Vector3 eye = cam.Position;
        Vector3 fwd = cam.Forward;

        Require(cam.Mode == CameraMode.FirstPerson && !cam.IsThirdPerson, "Camera must start in FirstPerson.");
        cam.CycleMode();
        Require(cam.Mode == CameraMode.ThirdPersonBack && cam.IsThirdPerson, "First F5 press must enter ThirdPersonBack.");
        cam.CycleMode();
        Require(cam.Mode == CameraMode.ThirdPersonFront && cam.IsThirdPerson, "Second F5 press must enter ThirdPersonFront.");
        cam.CycleMode();
        Require(cam.Mode == CameraMode.FirstPerson && !cam.IsThirdPerson && cam.ThirdPersonOffset == Vector3.Zero,
            "Third F5 press must return to FirstPerson and clear offset.");

        // Open world pullback keeps logical Position/Forward untouched and sits ~4 blocks behind player.
        var world = PigChecks.Flat();
        cam.Mode = CameraMode.ThirdPersonBack;
        cam.UpdateThirdPerson(world);
        Require(cam.Position == eye && cam.Forward == fwd, "Third-person update mutated logical eye Position or Forward.");
        Require(cam.ViewPosition.Z > eye.Z + 3.5f, $"Third-person back camera did not pull backward: {cam.ViewPosition}.");

        // Solid wall 1.5 blocks behind player pulls camera inside the open corridor.
        for (int y = 1; y <= 6; y++)
            for (int x = 30; x <= 35; x++)
                world.SetBlock(x, y, 34, BlockType.Stone);
        cam.UpdateThirdPerson(world);
        Require(cam.ViewPosition.Z < 34f - 0.1f && cam.ViewPosition.Z > eye.Z,
            $"Third-person camera clipped into or ignored wall at Z=34: {cam.ViewPosition}.");

        // Third-person front pulls forward and stops before a ceiling/wall.
        for (int y = 1; y <= 6; y++)
            for (int x = 30; x <= 35; x++)
                world.SetBlock(x, y, 30, BlockType.Stone);
        cam.Mode = CameraMode.ThirdPersonFront;
        cam.UpdateThirdPerson(world);
        Require(cam.ViewPosition.Z > 31f + 0.1f && cam.ViewPosition.Z < eye.Z,
            $"Third-person front camera clipped into wall at Z=30: {cam.ViewPosition}.");
    }

    private static BoundingBox BoundsOf(CuboidModelBuilder mesh)
    {
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        for (int i = 0; i < mesh.Count; i++)
        {
            min = Vector3.Min(min, mesh.Vertices[i].Position);
            max = Vector3.Max(max, mesh.Vertices[i].Position);
        }
        return new BoundingBox(min, max);
    }
}
