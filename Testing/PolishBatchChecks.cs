using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Microsoft.Xna.Framework;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class PolishBatchChecks
{
    private const float Dt = (float)SimulationClock.StepSeconds;

    internal static readonly (string Name, Action Check)[] All =
    {
        ("Infinite save benchmark and clean/dirty persistence", SaveBenchmark),
        ("Balanced hostile spawning avoids Skeleton skew and Spider starvation", BalancedHostileSpawning),
        ("Punchier knockback pushes mobs cleanly without tunneling", KnockbackAndCombat),
        ("Player-mob soft collision separates bodies without pushing into walls", PlayerMobCollision),
        ("Spider attack leap and Zombie melee attack swing animation", SpiderLeapAndZombieSwing)
    };

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    public static void SaveBenchmark()
    {
        string parent = Path.GetFullPath(AppContext.BaseDirectory);
        string root = Path.Combine(parent, ".save-bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        GameSession session = null;
        try
        {
            var manager = new WorldSaveManager(root);
            var made = manager.CreateInfinite(173, "Save Bench", true, Difficulty.Normal, GameMode.Creative);
            session = new(made.Id, made.Save);
            var world = session.World;

            // Load a 7x7 chunk area (49 chunks, representative local gameplay window without slow test time).
            var timer = Stopwatch.StartNew();
            while (world.ChunkCount < 49)
            {
                world.UpdateStreaming(new(0, 0));
                if (world.ChunkLifecycle.Error != null) throw world.ChunkLifecycle.Error;
                if (timer.Elapsed.TotalSeconds > 60) throw new Exception("Save benchmark chunk load stalled.");
                Thread.Sleep(1);
            }
            for (int i = 0; i < 4; i++) world.UpdateStreaming(new(0, 0));

            // 1. Initial save of freshly generated chunks.
            var sw = Stopwatch.StartNew();
            manager.Save(made.Id, session.Capture());
            double initialMs = sw.Elapsed.TotalMilliseconds;

            // 2. Clean re-save with zero edits.
            sw.Restart();
            manager.Save(made.Id, session.Capture());
            double cleanMs = sw.Elapsed.TotalMilliseconds;

            // 3. Incremental save with 2 edited chunks.
            world.SetBlock(2, 125, 2, BlockType.Stone);
            world.SetBlock(18, 125, 2, BlockType.Glass);
            sw.Restart();
            manager.Save(made.Id, session.Capture());
            double incrementalMs = sw.Elapsed.TotalMilliseconds;

            session.CloseStreaming(checkpointIsCurrent: true);
            session = null;

            // Reload and confirm edits persisted cleanly.
            var loaded = manager.Load(made.Id);
            session = new(made.Id, loaded);
            timer.Restart();
            while (!session.World.IsLoaded(new(18, 125, 2)))
            {
                session.World.UpdateStreaming(new(0, 0));
                if (timer.Elapsed.TotalSeconds > 30) throw new Exception("Save benchmark reload stalled.");
                Thread.Sleep(1);
            }
            Check(session.World.GetBlock(2, 125, 2) == BlockType.Stone, "Edited chunk 0,0 did not persist.");
            Check(session.World.GetBlock(18, 125, 2) == BlockType.Glass, "Edited chunk 1,0 did not persist.");

            Console.WriteLine($"  SAVE BENCH (49 chunks): initial={initialMs:F1} ms, clean={cleanMs:F1} ms, 2-dirty={incrementalMs:F1} ms");
        }
        finally
        {
            session?.CloseStreaming();
            if (Path.GetDirectoryName(Path.GetFullPath(root)) != Path.TrimEndingDirectorySeparator(parent))
                throw new Exception("Unsafe save benchmark cleanup.");
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    public static void BalancedHostileSpawning()
    {
        var world = new World(173, WorldSize.Small, false);
        // Dark surface with scattered 1-block pillars that disproportionately reject wider Spiders under per-attempt re-rolling.
        for (int z = 0; z < world.Depth; z++)
        for (int x = 0; x < world.Width; x++)
        {
            world.SetGeneratedBlock(x, 19, z, BlockType.Stone);
            if ((x % 3 == 0 && z % 3 == 0) || (x + z) % 5 == 0)
                world.SetGeneratedBlock(x, 20, z, BlockType.Stone);
        }
        world.Time.Restore(800);
        var player = new Player(new(128.5f, 20, 128.5f)) { Settings = new() { GameMode = GameMode.Creative } };
        var pop = new HostilePopulation(world);
        var arrows = new Projectiles(world);

        for (int cycle = 0; cycle < HostilePopulation.Maximum * 3 && pop.Entities.Count < HostilePopulation.Maximum; cycle++)
            pop.Update(4.01f, player, arrows);

        int zombies = 0, skeletons = 0, spiders = 0;
        for (int i = 0; i < pop.Entities.Count; i++)
        {
            switch (pop.Entities[i].Species)
            {
                case MobSpecies.Zombie: zombies++; break;
                case MobSpecies.Skeleton: skeletons++; break;
                case MobSpecies.Spider: spiders++; break;
            }
        }
        int total = zombies + skeletons + spiders;
        Check(total >= 30, $"Expected healthy hostile spawn count, got {total}.");
        Check(zombies >= 7 && skeletons >= 7 && spiders >= 6,
            $"Hostile species imbalanced on cluttered terrain: Z={zombies}, Sk={skeletons}, Sp={spiders}.");
        Console.WriteLine($"  Hostile spawn mix on cluttered dark surface: Z={zombies}, Sk={skeletons}, Sp={spiders}");
    }

    public static void KnockbackAndCombat()
    {
        var world = PigChecks.Flat();
        var zombie = new PassiveMob(new(MobSpecies.Zombie, new(30.5f, 1, 30.5f), 0, 20), 7);
        zombie.Damage(1, Vector3.Right, knockback: true);
        for (int i = 0; i < 60; i++) zombie.Update(world, Dt, Vector3.Zero);
        float moved = zombie.Position.X - 30.5f;
        Check(moved is > 1.0f and < 2.8f, $"Expected punchy readable knockback (1.0..2.8 blocks), got {moved:F3}.");

        // Wall clamp prevents tunneling on strong knockback.
        for (int z = 27; z <= 34; z++) for (int y = 1; y <= 4; y++) world.SetBlock(32, y, z, BlockType.Stone);
        var walled = new PassiveMob(new(MobSpecies.Zombie, new(31.2f, 1, 30.5f), 0, 20), 11);
        walled.Damage(1, Vector3.Right, knockback: true);
        for (int i = 0; i < 60; i++)
        {
            walled.Update(world, Dt, Vector3.Zero);
            Check(!world.IntersectsSolid(walled.Bounds), "Knockback pushed mob into a solid wall.");
        }
        Check(walled.Position.X <= 32f - walled.Definition.HalfWidth + 0.001f, "Knockback crossed wall boundary.");
    }

    public static void PlayerMobCollision()
    {
        var world = PigChecks.Flat();
        var player = new Player(new(30.0f, 1, 30.0f));
        var passives = new PassiveMobPopulation(world, new[] { new MobState(MobSpecies.Cow, new(30.05f, 1, 30.0f), 0, 10) });
        var hostiles = new HostilePopulation(world, new[] { new MobState(MobSpecies.Zombie, new(35.0f, 1, 30.0f), 0, 20) });

        for (int i = 0; i < 60; i++) player.ResolveMobCollisions(world, passives, hostiles, Dt);
        float distCow = Vector2.Distance(new(player.Position.X, player.Position.Z), new(passives.Entities[0].Position.X, passives.Entities[0].Position.Z));
        Check(distCow >= Player.HalfWidth + passives.Entities[0].EffectiveHalfWidth - 0.05f,
            $"Player and Cow still heavily overlapping after separation (dist={distCow:F3}).");

        // Solid wall clamping: pushing between player and mob must never push either into stone.
        for (int z = 27; z <= 33; z++) for (int y = 1; y <= 4; y++) world.SetBlock(39, y, z, BlockType.Stone);
        var wallPlayer = new Player(new(40.32f, 1, 30.0f));
        var wallMobPop = new HostilePopulation(world, new[] { new MobState(MobSpecies.Zombie, new(40.42f, 1, 30.0f), 0, 20) });
        for (int i = 0; i < 60; i++)
        {
            wallPlayer.ResolveMobCollisions(world, null, wallMobPop, Dt);
            Check(!world.IntersectsSolid(wallPlayer.Bounds), "Mob collision pushed player into solid wall.");
            Check(!world.IntersectsSolid(wallMobPop.Entities[0].Bounds), "Player collision pushed mob into solid wall.");
        }
    }

    public static void SpiderLeapAndZombieSwing()
    {
        var world = PigChecks.Flat();
        var player = new Player(new(34.0f, 1, 30.5f)) { Settings = new() { GameMode = GameMode.Survival } };
        var spiders = new HostilePopulation(world, new[] { new MobState(MobSpecies.Spider, new(30.5f, 1, 30.5f), 0, 16) });
        var arrows = new Projectiles(world);
        float peakY = 1f;
        for (int i = 0; i < 90; i++)
        {
            spiders.Update(Dt, player, arrows);
            peakY = MathF.Max(peakY, spiders.Entities[0].Position.Y);
        }
        Check(peakY > 1.45f, $"Spider did not leap forward toward player in strike/closing range (peakY={peakY:F3}).");

        // Zombie attack swing triggers when striking the player and visibly animates arms/torso.
        var zombiePlayer = new Player(new(31.2f, 1, 30.5f)) { Settings = new() { GameMode = GameMode.Survival } };
        var zombies = new HostilePopulation(world, new[] { new MobState(MobSpecies.Zombie, new(30.2f, 1, 30.5f), 0, 20) });
        var zombie = zombies.Entities[0];
        zombies.Update(Dt, zombiePlayer, arrows);
        Check(zombiePlayer.Health < 20 && zombie.AttackSwingProgress > 0f, "Zombie melee strike did not trigger attack swing.");

        var neutral = new MobPose();
        var swinging = new MobPose();
        zombie.SetAnimationState(1.0f, walkBlend: 0f, attackSwing: 0f);
        MobAnimator.PopulatePose(zombie, neutral);
        zombie.SetAnimationState(1.0f, walkBlend: 0f, attackSwing: 0.55f);
        MobAnimator.PopulatePose(zombie, swinging);
        neutral.TryGet("arm_right", out BonePose nArm);
        swinging.TryGet("arm_right", out BonePose sArm);
        Check(MathF.Abs(sArm.RotationRadians.X - nArm.RotationRadians.X) > 0.25f,
            $"Zombie attack swing did not visibly rotate arm_right: {nArm.RotationRadians.X:F3} -> {sArm.RotationRadians.X:F3}.");
    }
}
