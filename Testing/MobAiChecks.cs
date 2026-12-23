using System;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Xna.Framework;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class MobAiChecks
{
    private const float Dt = (float)SimulationClock.StepSeconds;

    internal static readonly (string Name, Action Check)[] All =
    {
        ("Mob AI distinct speeds, Zombie aggro boost and soft separation preserving breeding", SpeedsAndSeparation),
        ("Mob AI passive panic-fleeing avoids cliffs and lava then calms down", PassivePanicAndSafety),
        ("Mob AI species-specific food following and multiplayer extraPlayers", SpeciesFoodFollowing),
        ("Mob AI cliff, lava, fire and deep-water avoidance including Skeleton retreat", HazardAvoidance),
        ("Mob AI idle hostiles patrol/wander instead of freezing", IdleHostileWandering),
        ("Mob AI hostile local A* navigates around walls/fences and Spider lunges safely", PathfindingAndSpider),
        ("Mob AI sustained passive and hostile updates are allocation-free", AllocationFree)
    };

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static World FlatElevated(int groundY = 10)
    {
        var world = new World(173, WorldSize.Small, false);
        for (int z = 0; z < world.Depth; z++)
        for (int x = 0; x < world.Width; x++)
            for (int y = 0; y <= groundY; y++)
                world.SetGeneratedBlock(x, y, z, y == groundY ? BlockType.Grass : BlockType.Stone);
        return world;
    }

    private static void SetWander(PassiveMob mob, float yaw, float decisionSeconds = 20f)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(PassiveMob).GetField("_wandering", flags)!.SetValue(mob, true);
        typeof(PassiveMob).GetField("_decisionSeconds", flags)!.SetValue(mob, decisionSeconds);
        typeof(PassiveMob).GetProperty(nameof(PassiveMob.Yaw))!.SetValue(mob, yaw);
    }

    public static void SpeedsAndSeparation()
    {
        var world = PigChecks.Flat();
        Check(MobDefinitions.Get(MobSpecies.Cow).WalkSpeed == 1.25f, "Cow speed mismatch.");
        Check(MobDefinitions.Get(MobSpecies.Sheep).WalkSpeed == 1.35f, "Sheep speed mismatch.");
        Check(MobDefinitions.Get(MobSpecies.Pig).WalkSpeed == 1.60f, "Pig speed mismatch.");
        Check(MobDefinitions.Get(MobSpecies.Chicken).WalkSpeed == 1.85f, "Chicken speed mismatch.");
        Check(MobDefinitions.Get(MobSpecies.Zombie).WalkSpeed == 1.40f, "Zombie speed mismatch.");
        Check(MobDefinitions.Get(MobSpecies.Skeleton).WalkSpeed == 1.75f, "Skeleton speed mismatch.");
        Check(MobDefinitions.Get(MobSpecies.Spider).WalkSpeed == 2.35f, "Spider speed mismatch.");

        // Zombie aggro speed boost moves faster than its base patrol speed.
        var zombie = new PassiveMob(new(MobSpecies.Zombie, new(30, 1, 30), 0, 20), 11);
        for (int i = 0; i < 120; i++) zombie.Update(world, Dt, Vector3.Right, speedMultiplier: 1.25f);
        float aggroMoved = zombie.Position.X - 30f;
        Check(aggroMoved > MobDefinitions.Get(MobSpecies.Zombie).WalkSpeed * 1.2f,
            $"Zombie aggro boost did not increase speed: moved {aggroMoved:F3}.");

        // Soft separation spreads overlapping passive mobs apart.
        var crowd = new PassiveMobPopulation(world, new[]
        {
            new MobState(MobSpecies.Cow, new(30.0f, 1, 30.0f), 0, 10),
            new MobState(MobSpecies.Cow, new(30.1f, 1, 30.0f), 0, 10),
            new MobState(MobSpecies.Cow, new(30.05f, 1, 30.1f), 0, 10)
        });
        for (int i = 0; i < 180; i++) crowd.Update(Dt, new(30, 1, 30), heldItem: Items.Wheat);
        float minSep = float.MaxValue;
        for (int i = 0; i < crowd.Entities.Count; i++)
        for (int j = i + 1; j < crowd.Entities.Count; j++)
            minSep = Math.Min(minSep, Vector2.Distance(
                new(crowd.Entities[i].Position.X, crowd.Entities[i].Position.Z),
                new(crowd.Entities[j].Position.X, crowd.Entities[j].Position.Z)));
        Check(minSep > 0.65f, $"Passive mobs collapsed into a single blob (minSep={minSep:F3}).");

        // Love-mode breeding partners are NOT pushed apart and still breed cleanly.
        var breeders = new PassiveMobPopulation(world, new[]
        {
            new MobState(MobSpecies.Sheep, new(30.0f, 1, 30.0f), 0, 10, LoveSeconds: 60),
            new MobState(MobSpecies.Sheep, new(31.2f, 1, 30.0f), 0, 10, LoveSeconds: 60)
        });
        for (int i = 0; i < 120; i++) breeders.Update(Dt, new(30.6f, 1, 30));
        Check(breeders.Entities.Count == 3, "Separation prevented love-mode partners from breeding.");

        // Soft separation spreads overlapping hostile mobs apart.
        var player = new Player(new(40, 1, 30)) { Settings = new() { GameMode = GameMode.Survival } };
        var horde = new HostilePopulation(world, new[]
        {
            new MobState(MobSpecies.Zombie, new(30.0f, 1, 30.0f), 0, 20),
            new MobState(MobSpecies.Zombie, new(30.05f, 1, 30.0f), 0, 20),
            new MobState(MobSpecies.Zombie, new(30.0f, 1, 30.05f), 0, 20)
        });
        var arrows = new Projectiles(world);
        for (int i = 0; i < 180; i++) horde.Update(Dt, player, arrows);
        float minHostileSep = float.MaxValue;
        for (int i = 0; i < horde.Entities.Count; i++)
        for (int j = i + 1; j < horde.Entities.Count; j++)
            minHostileSep = Math.Min(minHostileSep, Vector2.Distance(
                new(horde.Entities[i].Position.X, horde.Entities[i].Position.Z),
                new(horde.Entities[j].Position.X, horde.Entities[j].Position.Z)));
        Check(minHostileSep > 0.45f, $"Hostile mobs overlapped into a single point (minSep={minHostileSep:F3}).");
    }

    public static void PassivePanicAndSafety()
    {
        var world = FlatElevated(10);
        // Carve a deep cliff pit (> 3 blocks) directly east of the sheep.
        for (int x = 33; x <= 40; x++)
        for (int z = 25; z <= 35; z++)
            for (int y = 5; y <= 10; y++)
                world.SetBlock(x, y, z, BlockType.Air);

        var sheep = new PassiveMob(new(MobSpecies.Sheep, new(31.2f, 11, 30.5f), 0, 10), 42);
        // Hit from the west -> flee impulse points east right toward the cliff.
        sheep.Damage(1, Vector3.Right, knockback: false);
        Check(sheep.IsPanicking, "Damaged sheep did not enter panic state.");
        for (int i = 0; i < 360; i++)
        {
            sheep.Update(world, Dt);
            Check(sheep.Position.Y >= 10.9f, $"Panicking sheep ran off a cliff to Y={sheep.Position.Y:F2}.");
        }

        // Verify flee speed boost on open ground.
        var open = PigChecks.Flat();
        var cow = new PassiveMob(new(MobSpecies.Cow, new(30, 1, 30), 0, 10), 77);
        cow.Damage(1, Vector3.Right, knockback: false);
        for (int i = 0; i < 120; i++) cow.Update(open, Dt);
        float dist = Vector2.Distance(new(30, 30), new(cow.Position.X, cow.Position.Z));
        Check(dist > MobDefinitions.Get(MobSpecies.Cow).WalkSpeed * 1.35f,
            $"Panicking cow did not sprint faster than walk speed: dist={dist:F3}.");
        for (int i = 0; i < 600; i++) cow.Update(open, Dt);
        Check(!cow.IsPanicking, "Panicking cow never calmed down.");

        // Panicking mob in PassiveMobPopulation ignores held food until calm.
        var pop = new PassiveMobPopulation(open, new[] { new MobState(MobSpecies.Cow, new(30, 1, 30), 0, 10) });
        pop.Hit(pop.Entities[0], 1, new(29, 1, 30), new DroppedItems(open), knockback: false);
        for (int i = 0; i < 60; i++) pop.Update(Dt, new(25, 1, 30), heldItem: Items.Wheat);
        Check(pop.Entities[0].Position.X > 30.5f, "Panicking cow turned back toward player Wheat instead of fleeing.");
    }

    public static void SpeciesFoodFollowing()
    {
        var world = PigChecks.Flat();
        var start = new Vector3(30.5f, 1, 30.5f);
        var playerPos = new Vector3(38.5f, 1, 30.5f);

        (MobSpecies Species, ItemId Match, ItemId[] Reject)[] cases =
        {
            (MobSpecies.Cow, Items.Wheat, new[] { Items.Carrot, Items.Potato, Items.WheatSeeds }),
            (MobSpecies.Sheep, Items.Wheat, new[] { Items.Carrot, Items.Potato, Items.WheatSeeds }),
            (MobSpecies.Pig, Items.Carrot, new[] { Items.Wheat, Items.WheatSeeds }),
            (MobSpecies.Pig, Items.Potato, new[] { Items.Wheat, Items.WheatSeeds }),
            (MobSpecies.Chicken, Items.WheatSeeds, new[] { Items.Wheat, Items.Carrot, Items.Potato })
        };

        foreach (var (species, match, rejects) in cases)
        {
            var lured = new PassiveMobPopulation(world, new[] { new MobState(species, start, 0, MobDefinitions.Get(species).MaximumHealth) });
            for (int i = 0; i < 60; i++) lured.Update(Dt, playerPos, heldItem: match);
            Check(lured.Entities[0].Position.X > start.X + 0.3f, $"{species} did not follow matching food {match}.");

            foreach (ItemId wrong in rejects)
            {
                var ignored = new PassiveMobPopulation(world, new[] { new MobState(species, start, 0, MobDefinitions.Get(species).MaximumHealth) });
                ignored.Update(Dt, playerPos, heldItem: wrong);
                Check(ignored.Entities[0].Position == start, $"{species} wrongly followed non-matching food {wrong}.");
            }
        }

        // Multiplayer extraPlayers species-accurate luring.
        var multi = new PassiveMobPopulation(world, new[] { new MobState(MobSpecies.Pig, start, 0, 10) });
        var extra = new List<(uint PeerId, WorldPosition Position, ItemId HeldItem)>
        {
            (2u, world.AbsolutePosition(playerPos), Items.Carrot)
        };
        for (int i = 0; i < 60; i++) multi.Update(Dt, new(20, 1, 20), heldItem: Items.Wheat, extraPlayers: extra);
        Check(multi.Entities[0].Position.X > start.X + 0.3f, "Pig did not follow remote player holding Carrot.");
    }

    public static void HazardAvoidance()
    {
        // 1. Wandering passive avoids a deep cliff (> 3 blocks).
        var cliffWorld = FlatElevated(10);
        for (int x = 32; x <= 40; x++)
        for (int z = 25; z <= 35; z++)
            for (int y = 5; y <= 10; y++)
                cliffWorld.SetBlock(x, y, z, BlockType.Air);
        var cliffPig = new PassiveMob(new(MobSpecies.Pig, new(31.2f, 11, 30.5f), -MathHelper.PiOver2, 10), 5);
        SetWander(cliffPig, -MathHelper.PiOver2);
        for (int i = 0; i < 240; i++)
        {
            cliffPig.Update(cliffWorld, Dt);
            Check(cliffPig.Position.Y >= 10.9f, $"Wandering pig walked off cliff to Y={cliffPig.Position.Y:F2}.");
        }

        // 2. Wandering passive avoids lava trench.
        var lavaWorld = PigChecks.Flat();
        for (int z = 25; z <= 35; z++) lavaWorld.SetBlock(32, 0, z, BlockType.LavaSource);
        var lavaSheep = new PassiveMob(new(MobSpecies.Sheep, new(31.2f, 1, 30.5f), -MathHelper.PiOver2, 10), 9);
        SetWander(lavaSheep, -MathHelper.PiOver2);
        for (int i = 0; i < 240; i++)
        {
            lavaSheep.Update(lavaWorld, Dt);
            Check((int)MathF.Floor(lavaSheep.Position.X) != 32, $"Sheep stepped into lava at {lavaSheep.Position}.");
        }

        // 3. Wandering passive avoids fire row.
        var fireWorld = PigChecks.Flat();
        for (int z = 25; z <= 35; z++) fireWorld.SetBlock(32, 1, z, BlockType.Fire);
        var fireCow = new PassiveMob(new(MobSpecies.Cow, new(31.2f, 1, 30.5f), -MathHelper.PiOver2, 10), 12);
        SetWander(fireCow, -MathHelper.PiOver2);
        for (int i = 0; i < 240; i++)
        {
            fireCow.Update(fireWorld, Dt);
            Check((int)MathF.Floor(fireCow.Position.X) != 32, $"Cow stepped into fire at {fireCow.Position}.");
        }

        // 4. Steered passive avoids deep water when allowDeepWater=false.
        var waterWorld = FlatElevated(10);
        for (int x = 32; x <= 38; x++)
        for (int z = 25; z <= 35; z++)
        {
            waterWorld.SetBlock(x, 10, z, BlockType.WaterSource);
            waterWorld.SetBlock(x, 9, z, BlockType.WaterSource);
            waterWorld.SetBlock(x, 8, z, BlockType.WaterSource);
        }
        var dryPig = new PassiveMob(new(MobSpecies.Pig, new(31.0f, 11, 30.5f), 0, 10), 15);
        for (int i = 0; i < 180; i++)
        {
            dryPig.Update(waterWorld, Dt, Vector3.Right, allowDeepWater: false);
            Check(dryPig.Position.X < 32.1f, $"Dry-path pig walked straight into deep water: {dryPig.Position}.");
        }

        // 5. Retreating Skeleton does NOT back off a cliff behind it.
        var skelWorld = FlatElevated(10);
        for (int x = 22; x <= 28; x++)
        for (int z = 25; z <= 35; z++)
            for (int y = 5; y <= 10; y++)
                skelWorld.SetBlock(x, y, z, BlockType.Air);
        var skelPop = new HostilePopulation(skelWorld, new[] { new MobState(MobSpecies.Skeleton, new(29.8f, 11, 30.5f), 0, 20) });
        var skelPlayer = new Player(new(33.5f, 11, 30.5f)) { Settings = new() { GameMode = GameMode.Survival } };
        var arrows = new Projectiles(skelWorld);
        for (int i = 0; i < 240; i++)
        {
            skelPop.Update(Dt, skelPlayer, arrows);
            Check(skelPop.Entities[0].Position.Y >= 10.9f, $"Retreating Skeleton backed off cliff to Y={skelPop.Entities[0].Position.Y:F2}.");
        }

        // 6. Retreating Skeleton backed against a wall stops cleanly without jittering into lava/wall.
        var backedWorld = PigChecks.Flat();
        for (int z = 27; z <= 33; z++) for (int y = 1; y <= 3; y++) backedWorld.SetBlock(28, y, z, BlockType.Stone);
        var backedPop = new HostilePopulation(backedWorld, new[] { new MobState(MobSpecies.Skeleton, new(29.35f, 1, 30.5f), 0, 20) });
        var closePlayer = new Player(new(32.5f, 1, 30.5f)) { Settings = new() { GameMode = GameMode.Survival } };
        for (int i = 0; i < 180; i++)
        {
            backedPop.Update(Dt, closePlayer, new Projectiles(backedWorld));
            Check(backedPop.Entities[0].Position.X >= 29.0f && !backedWorld.IntersectsSolid(backedPop.Entities[0].Bounds),
                "Backed Skeleton penetrated wall behind it.");
        }
    }

    public static void IdleHostileWandering()
    {
        var world = PigChecks.Flat();
        var creative = new Player(new(30, 1, 30)) { Settings = new() { GameMode = GameMode.Creative } };
        var arrows = new Projectiles(world);
        foreach (MobSpecies species in new[] { MobSpecies.Zombie, MobSpecies.Skeleton, MobSpecies.Spider })
        {
            Vector3 start = new(45.5f, 1, 45.5f);
            var pop = new HostilePopulation(world, new[] { new MobState(species, start, 0, MobDefinitions.Get(species).MaximumHealth) });
            float maxMove = 0f;
            for (int i = 0; i < 960; i++) // 8 seconds
            {
                pop.Update(Dt, creative, arrows);
                maxMove = Math.Max(maxMove, Vector2.Distance(new(start.X, start.Z), new(pop.Entities[0].Position.X, pop.Entities[0].Position.Z)));
            }
            Check(maxMove > 0.8f, $"Idle {species} stayed frozen against Creative player (maxMove={maxMove:F3}).");
        }

        // Survival player out of LOS (memory == 0) also lets hostile patrol/wander.
        var wallWorld = PigChecks.Flat();
        for (int x = 20; x <= 60; x++) for (int y = 1; y <= 4; y++) wallWorld.SetBlock(x, y, 40, BlockType.Stone);
        var survival = new Player(new(40.5f, 1, 30.5f)) { Settings = new() { GameMode = GameMode.Survival } };
        Vector3 zStart = new(40.5f, 1, 48.5f);
        var unseen = new HostilePopulation(wallWorld, new[] { new MobState(MobSpecies.Zombie, zStart, 0, 20) });
        float unseenMove = 0f;
        for (int i = 0; i < 960; i++)
        {
            unseen.Update(Dt, survival, arrows);
            unseenMove = Math.Max(unseenMove, Vector2.Distance(new(zStart.X, zStart.Z), new(unseen.Entities[0].Position.X, unseen.Entities[0].Position.Z)));
        }
        Check(unseenMove > 0.8f, $"Unalerted Zombie (memory == 0) stayed frozen (maxMove={unseenMove:F3}).");
    }

    public static void PathfindingAndSpider()
    {
        // 1. Zombie navigates around a solid stone wall after sighting player.
        var wallWorld = PigChecks.Flat();
        var zombiePop = new HostilePopulation(wallWorld, new[] { new MobState(MobSpecies.Zombie, new(26.5f, 1, 30.5f), 0, 20) });
        var player = new Player(new(34.5f, 1, 30.5f)) { Settings = new() { GameMode = GameMode.Survival } };
        var arrows = new Projectiles(wallWorld);
        // Let zombie sight the player first.
        zombiePop.Update(0.05f, player, arrows);
        // Build a 7-block-wide stone wall blocking direct straight line (openings at z=26 and z=34).
        for (int z = 27; z <= 33; z++)
        for (int y = 1; y <= 3; y++)
            wallWorld.SetBlock(30, y, z, BlockType.Stone);
        for (int i = 0; i < 1200 && Vector2.Distance(new(zombiePop.Entities[0].Position.X, zombiePop.Entities[0].Position.Z), new(player.Position.X, player.Position.Z)) > 2.0f; i++)
            zombiePop.Update(Dt, player, arrows);
        Check(zombiePop.Entities[0].Position.X > 30.8f,
            $"Zombie failed to path around solid stone wall; ended at {zombiePop.Entities[0].Position}.");

        // 2. Zombie navigates around a fence barrier (cannot hop 1.5 high fences).
        var fenceWorld = PigChecks.Flat();
        for (int z = 27; z <= 33; z++) fenceWorld.SetBlock(30, 1, z, BlockType.Fence);
        var fencePop = new HostilePopulation(fenceWorld, new[] { new MobState(MobSpecies.Zombie, new(26.5f, 1, 30.5f), 0, 20) });
        for (int i = 0; i < 1200 && Vector2.Distance(new(fencePop.Entities[0].Position.X, fencePop.Entities[0].Position.Z), new(player.Position.X, player.Position.Z)) > 2.0f; i++)
            fencePop.Update(Dt, player, arrows);
        Check(fencePop.Entities[0].Position.X > 30.8f,
            $"Zombie failed to path around fence barrier; ended at {fencePop.Entities[0].Position}.");

        // 3. Spider does NOT lunge over a lava trench blocking its path.
        var spiderWorld = PigChecks.Flat();
        for (int z = 26; z <= 34; z++) spiderWorld.SetBlock(31, 0, z, BlockType.LavaSource);
        var spiderPop = new HostilePopulation(spiderWorld, new[] { new MobState(MobSpecies.Spider, new(29.8f, 1, 30.5f), 0, 16) });
        var across = new Player(new(34.5f, 1, 30.5f)) { Settings = new() { GameMode = GameMode.Survival } };
        for (int i = 0; i < 60; i++)
        {
            spiderPop.Update(Dt, across, arrows);
            Check(spiderPop.Entities[0].VelocityY < 4.5f, "Spider lunged straight into a lava trench.");
        }

        // 4. Spider climbs a vertical wall when pursuing upward.
        var climbWorld = PigChecks.Flat();
        for (int y = 1; y <= 8; y++) for (int z = 28; z <= 32; z++) climbWorld.SetBlock(31, y, z, BlockType.Stone);
        var spider = new PassiveMob(new(MobSpecies.Spider, new(29.8f, 1, 30.5f), 0, 16), 3);
        for (int i = 0; i < 240; i++) spider.Update(climbWorld, Dt, Vector3.Right);
        Check(spider.Position.Y > 3.0f, $"Spider failed smooth upward wall climb: Y={spider.Position.Y:F2}.");
    }

    public static void AllocationFree()
    {
        var world = PigChecks.Flat();
        // Warm the lighting table once so spawn queries don't trigger a one-time world light rebuild.
        _ = world.Lighting.Effective(new Point3(30, 1, 30));

        var passives = new PassiveMobPopulation(world, new[]
        {
            new MobState(MobSpecies.Pig, new(25, 1, 25), 0, 10),
            new MobState(MobSpecies.Cow, new(26, 1, 25), 0, 10),
            new MobState(MobSpecies.Sheep, new(27, 1, 25), 0, 10),
            new MobState(MobSpecies.Chicken, new(28, 1, 25), 0, 6)
        });
        var hostiles = new HostilePopulation(world, new[]
        {
            new MobState(MobSpecies.Zombie, new(26.5f, 1, 30.5f), 0, 20),
            new MobState(MobSpecies.Skeleton, new(27.5f, 1, 33.5f), 0, 20),
            new MobState(MobSpecies.Spider, new(26.5f, 1, 28.5f), 0, 16)
        });
        var player = new Player(new(38.5f, 1, 30.5f)) { Settings = new() { GameMode = GameMode.Survival } };
        var arrows = new Projectiles(world);

        // Let hostiles sight the player, then erect a stone wall so every tick runs A*, separation, LOS, and physics.
        hostiles.Update(Dt, player, arrows, passives);
        for (int z = 25; z <= 37; z++) for (int y = 1; y <= 3; y++) world.SetBlock(30, y, z, BlockType.Stone);

        // Warm up JIT and dictionaries before measuring steady-state allocations.
        for (int i = 0; i < 60; i++)
        {
            passives.Update(Dt, player.Position, heldItem: Items.Wheat);
            hostiles.Update(Dt, player, arrows, passives);
        }

        long passiveBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 400; i++)
            passives.Update(Dt, player.Position, heldItem: Items.Wheat);
        long passiveAllocated = GC.GetAllocatedBytesForCurrentThread() - passiveBefore;
        Check(passiveAllocated == 0, $"PassiveMobPopulation.Update allocated {passiveAllocated} bytes over 400 ticks.");

        // Stay within the initial 5s spawn timer so we measure steady-state AI ticks (not spawning a new entity).
        long hostileBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 400; i++)
            hostiles.Update(Dt, player, arrows, passives);
        long hostileAllocated = GC.GetAllocatedBytesForCurrentThread() - hostileBefore;
        Check(hostileAllocated == 0, $"HostilePopulation.Update allocated {hostileAllocated} bytes over 400 ticks.");
    }
}
