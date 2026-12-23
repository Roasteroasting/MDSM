using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Rendering;
using MDSM.Worlds;

namespace MDSM.Testing;

internal static class MobModelChecks
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    public static void Run()
    {
        ValidateAllModelsAndUvs();
        ValidateHeadTrackingAndAnimations();
        ValidateColdBreathRules();
    }

    private static int ExpectedVisibleVertices(IReadOnlyList<BlockbenchBone> bones, string hiddenBone)
    {
        int total = 0;
        for (int i = 0; i < bones.Count; i++)
        {
            BlockbenchBone b = bones[i];
            if (!b.Visibility || (hiddenBone != null && b.Name == hiddenBone)) continue;
            for (int c = 0; c < b.Cubes.Count; c++)
            {
                BlockbenchCube cube = b.Cubes[c];
                if (!cube.Visibility) continue;
                Vector3 sz = cube.RawSizeUnits;
                total += (sz.X == 0 || sz.Y == 0 || sz.Z == 0) ? 12 : 36;
            }
            total += ExpectedVisibleVertices(b.Children, hiddenBone);
        }
        return total;
    }

    private static void ValidateAllModelsAndUvs()
    {
        foreach (MobSpecies species in Enum.GetValues<MobSpecies>())
        {
            BlockbenchModel model = PassiveMobModels.GetModel(species);
            int expectedW = species == MobSpecies.GrizzlyBear ? 128 : 64;
            Check(model.TextureWidth == expectedW && model.TextureHeight == 64, $"{species} .bbmodel expected {expectedW}x64 resolution, got {model.TextureWidth}x{model.TextureHeight}.");
            Check(model.RootBones.Count > 0 && model.Cubes.Count > 0, $"{species} .bbmodel has empty hierarchy or cubes.");
            Check(species == MobSpecies.Slime || model.BonesByName.ContainsKey("head"), $"{species} .bbmodel missing 'head' bone.");

            var occupied = new HashSet<(int X, int Y)>();
            foreach (BlockbenchCube cube in model.Cubes)
            {
                Rectangle[] rects = BlockbenchModel.ComputeBoxUvRects(cube.RawSizeUnits, cube.UvOffset);
                foreach (Rectangle rect in rects)
                {
                    if (rect.Width <= 0 || rect.Height <= 0) continue;
                    Check(rect.Left >= 0 && rect.Top >= 0 && rect.Right <= model.TextureWidth && rect.Bottom <= model.TextureHeight,
                        $"{species}.{cube.Name} Box UV rect {rect} overflows {model.TextureWidth}x{model.TextureHeight}.");
                    for (int y = rect.Top; y < rect.Bottom; y++)
                    for (int x = rect.Left; x < rect.Right; x++)
                        Check(occupied.Add((x, y)), $"{species}.{cube.Name} Box UV overlaps another face at ({x},{y}).");
                }
            }

            // Confirm model vertices fit cleanly inside Mob.RenderBounds at neutral pose.
            var mob = new PassiveMob(new MobState(species, new Vector3(20, 1, 20), 0f, MobDefinitions.Get(species).MaximumHealth), 1);
            var mesh = new CuboidModelBuilder(model.TextureWidth, model.TextureHeight);
            PassiveMobModels.Append(mesh, mob);
            int expectedVerts = ExpectedVisibleVertices(model.RootBones, species == MobSpecies.Slime ? "face_sleepy" : species == MobSpecies.Deer ? "fawn_spots" : species == MobSpecies.Owl ? "eyes_closed" : null);
            Check(mesh.Count == expectedVerts, $"{species} emitted unexpected vertex count ({mesh.Count} vs {expectedVerts}).");
            for (int i = 0; i < mesh.Count; i++)
            {
                Vector3 p = mesh.Vertices[i].Position;
                Check(p.X >= mob.RenderBounds.Min.X - 0.01f && p.X <= mob.RenderBounds.Max.X + 0.01f
                    && p.Z >= mob.RenderBounds.Min.Z - 0.01f && p.Z <= mob.RenderBounds.Max.Z + 0.01f
                    && p.Y >= mob.Position.Y - 0.08f && p.Y <= mob.RenderBounds.Max.Y + 0.05f,
                    $"{species} vertex {p} escaped RenderBounds {mob.RenderBounds}.");
            }
        }
    }

    private static void ValidateHeadTrackingAndAnimations()
    {
        // Head tracking turns smoothly toward a nearby player and clamps angles.
        var cow = new PassiveMob(new MobState(MobSpecies.Cow, new Vector3(20, 1, 20), 0f, 10), 42);
        Vector3 leftPlayerEye = new(17, 2.6f, 17);
        for (int i = 0; i < 60; i++) cow.UpdateHeadTracking(0.05f, leftPlayerEye);
        Check(cow.HeadYawOffset > 0.25f && cow.HeadYawOffset <= 1.051f, $"Expected positive clamped HeadYawOffset toward left player, got {cow.HeadYawOffset}.");
        Check(MathF.Abs(cow.HeadPitch) <= 0.551f, $"HeadPitch exceeded clamp: {cow.HeadPitch}.");

        // Snout world position follows head tracking!
        var neutralCow = new PassiveMob(new MobState(MobSpecies.Cow, new Vector3(20, 1, 20), 0f, 10), 42);
        PassiveMobModels.TryGetSnoutWorldPosition(neutralCow, out Vector3 neutralSnout, out _);
        PassiveMobModels.TryGetSnoutWorldPosition(cow, out Vector3 turnedSnout, out _);
        Check(Vector3.Distance(neutralSnout, turnedSnout) > 0.08f, "Snout world anchor did not track rotated head bone.");

        // Idle life moves torso/tail/ears over time without freezing.
        var mesh = new CuboidModelBuilder(64, 64);
        neutralCow.SetAnimationState(0f);
        PassiveMobModels.Append(mesh, neutralCow);
        var t0 = mesh.Vertices.AsSpan(0, mesh.Count).ToArray();
        neutralCow.SetAnimationState(1.25f);
        mesh.Clear();
        PassiveMobModels.Append(mesh, neutralCow);
        Check(!t0.AsSpan().SequenceEqual(mesh.Vertices.AsSpan(0, mesh.Count)), "Idle life animation produced identical vertices across time.");

        // Chicken falling wing flutter differs from grounded idle and oscillates over time.
        var chicken = new PassiveMob(new MobState(MobSpecies.Chicken, new Vector3(20, 5, 20), 0f, 6), 7);
        chicken.SetAnimationState(0.8f);
        typeof(PassiveMob).GetProperty(nameof(PassiveMob.Grounded))!.SetValue(chicken, true);
        var groundedWing = PassiveMobModels.MeasureBoneBounds(chicken, "wing_left");
        typeof(PassiveMob).GetProperty(nameof(PassiveMob.Grounded))!.SetValue(chicken, false);
        typeof(PassiveMob).GetField("_velocity", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(chicken, new Vector3(0, -2.5f, 0));
        var fallA = PassiveMobModels.MeasureBoneBounds(chicken, "wing_left");
        chicken.SetAnimationState(0.86f);
        var fallB = PassiveMobModels.MeasureBoneBounds(chicken, "wing_left");
        float diffA = Vector3.Distance(groundedWing.Max, fallA.Max) + Vector3.Distance(groundedWing.Min, fallA.Min);
        float diffB = Vector3.Distance(groundedWing.Max, fallB.Max) + Vector3.Distance(groundedWing.Min, fallB.Min);
        float osc = Vector3.Distance(fallA.Max, fallB.Max) + Vector3.Distance(fallA.Min, fallB.Min);
        Check(Math.Max(diffA, diffB) > 0.04f && osc > 0.02f, "Falling chicken wing did not flutter.");
    }

    private static void ValidateColdBreathRules()
    {
        World world = new World(173, WorldSize.Small, false, SeasonsMode.On);
        world.Climate.VariedGeneration = false;
        world.Seasons.TryOverride(Season.Summer);

        var cow = new PassiveMob(new MobState(MobSpecies.Cow, new Vector3(20, 1, 20), 0f, 10), 1);
        var zombie = new PassiveMob(new MobState(MobSpecies.Zombie, new Vector3(20, 1, 20), 0f, 20), 2);
        var skeleton = new PassiveMob(new MobState(MobSpecies.Skeleton, new Vector3(20, 1, 20), 0f, 20), 3);
        var spider = new PassiveMob(new MobState(MobSpecies.Spider, new Vector3(20, 1, 20), 0f, 16), 4);

        Check(!MobBreathParticles.CanEmitBreath(cow, world), "Temperate Summer cow should not emit cold breath.");

        world.Seasons.TryOverride(Season.Winter);
        Check(MobBreathParticles.CanEmitBreath(cow, world), "Winter cow should emit cold breath.");
        Check(!MobBreathParticles.CanEmitBreath(zombie, world), "Undead Zombie should not emit breath.");
        Check(!MobBreathParticles.CanEmitBreath(skeleton, world), "Undead Skeleton should not emit breath.");
        Check(!MobBreathParticles.CanEmitBreath(spider, world), "Spider should not emit warm-blooded breath.");

        // Underwater suppression.
        world.SetBlock(20, 2, 20, BlockType.WaterSource);
        Check(!MobBreathParticles.CanEmitBreath(cow, world), "Underwater cow should not emit breath.");
    }
}
