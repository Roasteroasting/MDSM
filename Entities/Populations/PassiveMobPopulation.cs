using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Audio;

namespace MDSM.Entities;

public sealed partial class PassiveMobPopulation
{
    public const int MaximumMobs = 4096; // Shared safety bound; initial populations remain area-based.
    public const double MinimumRespawnSeconds = 30, MaximumRespawnSeconds = 60, RetrySeconds = 5;
    public const int MaximumSpawnAttemptsPerUpdate = 32;
    public const float WheatFollowRange = 10, WheatStopDistance = 2;

    private readonly List<PassiveMob> _mobs = new();
    private readonly Dictionary<uint, PassiveMob> _byNetworkId = new();
    private readonly World _world;
    private readonly Random _random;
    private readonly Random _respawnRandom;
    private readonly int[] _living = new int[MobDefinitions.TotalSpeciesCount];
    private readonly int[] _targets = new int[MobDefinitions.TotalSpeciesCount];
    private readonly List<MobRespawnState> _pending = new();
    private readonly List<PassiveMob> _activeMobs = new(64);
    private readonly EntitySpatialGrid _spatialGrid = new();
    private readonly List<int> _neighbors = new(32);
    private readonly Dictionary<Point3, List<PassiveMob>> _breedingCells = new();
    private bool _breedingActive;

    public IReadOnlyList<PassiveMob> Entities => _mobs;
    public IReadOnlyList<MobRespawnState> PendingRespawns => _pending;
    public int LastSpawnAttempts { get; private set; }
    public int Target(MobSpecies species) => _targets[(int)species];
    public static int InitialBudget(World world) => world.Width * world.Depth / 2048;

    public PassiveMobPopulation(World world, ReadOnlySpan<MobState> saved = default, MobPopulationState population = null)
    {
        _world = world;
        _random = new Random(unchecked(world.Seed ^ 0x504947));
        _respawnRandom = new Random(unchecked(world.Seed ^ 0x5253504E));
        foreach (MobState state in saved) AddSaved(state);
        RestorePopulation(population);
    }

    public PassiveMobPopulation(World world, ReadOnlySpan<PigState> pigs, ReadOnlySpan<MobState> others, MobPopulationState population = null) : this(world)
    {
        if (pigs.Length + others.Length > MaximumMobs) throw new InvalidDataException("Too many passive mobs.");
        foreach (PigState pig in pigs) AddSaved(pig.ToMobState());
        foreach (MobState state in others)
        {
            if (state.Species == MobSpecies.Pig) throw new InvalidDataException("Pigs must use the pig state section.");
            AddSaved(state);
        }
        RestorePopulation(population);
    }

    private void RestorePopulation(MobPopulationState state)
    {
        if (state == null) _living.CopyTo(_targets, 0);
        else
        {
            state.Validate(_living);
            Array.Clear(_targets, 0, _targets.Length);
            int copy = Math.Min(state.Targets.Length, _targets.Length);
            Array.Copy(state.Targets, _targets, copy);
            _pending.AddRange(state.Pending);
        }
    }

    public MobPopulationState CapturePopulation() => new((int[])_targets.Clone(), _pending.ToArray());

    internal bool TrySummon(MobSpecies species, Vector3 feet, byte slimeColor = 255)
    {
        if (!MobDefinitions.IsPassive(species) || _mobs.Count + _pending.Count >= MaximumMobs) return false;
        byte color = species == MobSpecies.Slime ? (byte)(slimeColor <= 15 ? slimeColor : _random.Next(16)) : (byte)0;
        AddSaved(new(species, feet, 0, MobDefinitions.Get(species).MaximumHealth, Bred: true, SlimeColor: color));
        return true;
    }

    internal PassiveMob FindByNetworkId(uint networkId)
    {
        if (networkId != 0 && _byNetworkId.TryGetValue(networkId, out var cached) && cached.NetworkId == networkId)
            return cached;
        for (int i = 0; i < _mobs.Count; i++)
        {
            if (_mobs[i].NetworkId == networkId)
            {
                if (networkId != 0) _byNetworkId[networkId] = _mobs[i];
                return _mobs[i];
            }
        }
        return null;
    }

    public static ItemId RollDesertFoxMouthItem(Random random)
    {
        int roll = random.Next(1000);
        if (roll < 300) return Items.Flint;                  // 30.0%
        if (roll < 560) return Items.Bone;                   // 26.0%
        if (roll < 800) return WildlifeContent.CopperNugget; // 24.0%
        if (roll < 930) return WildlifeContent.IronNugget;   // 13.0%
        if (roll < 985) return WildlifeContent.DiamondNugget;// 5.5%
        return WildlifeContent.TungstenNugget;               // 1.5%
    }

    internal void UpsertRemote(uint networkId, MobSpecies species, MDSM.Worlds.Streaming.WorldPosition position, float yaw,
        float walkPhase, bool walking, bool hurt, bool sheared, bool baby, int health,
        ItemId mouthItem = default, bool discontent = false)
    {
        var existing = FindByNetworkId(networkId);
        if (existing != null)
        {
            existing.ApplyRemoteState(_world, position, yaw, walkPhase, walking, hurt, sheared, baby, health,
                mouthItem: mouthItem, discontent: discontent);
            return;
        }
        if (_mobs.Count >= MaximumMobs || !MobDefinitions.IsPassive(species)) return;
        var def = MobDefinitions.Get(species);
        var mob = new PassiveMob(new MobState(species, _world.LocalPosition(position), yaw, Math.Clamp(health, 1, def.MaximumHealth),
            Sheared: sheared, BabySeconds: baby ? 60 : 0, Bred: true, MouthItem: mouthItem), unchecked((int)networkId));
        mob.NetworkId = networkId;
        mob.Bind(_world);
        mob.ApplyRemoteState(_world, position, yaw, walkPhase, walking, hurt, sheared, baby, health, snap: true,
            mouthItem: mouthItem, discontent: discontent);
        _mobs.Add(mob);
        if (networkId != 0) _byNetworkId[networkId] = mob;
    }

    internal void TickRemoteInterpolation(float elapsed)
    {
        for (int i = 0; i < _mobs.Count; i++) _mobs[i].InterpolateRemote(elapsed);
    }

    internal bool RemoveRemote(uint networkId)
    {
        if (networkId != 0) _byNetworkId.Remove(networkId);
        for (int i = 0; i < _mobs.Count; i++)
            if (_mobs[i].NetworkId == networkId) { _ids.Remove(_mobs[i].Id); _mobs.RemoveAt(i); return true; }
        return false;
    }

    private void AddSaved(MobState state)
    {
        if (_mobs.Count >= MaximumMobs) throw new InvalidDataException("Too many passive mobs.");
        Validate(state, _world.Size);
        state.Leash.Validate(state.Id);
        if (state.Leash.Anchor == LeashAnchor.Fence && !_world.Contains(state.Leash.Fence.X, state.Leash.Fence.Y, state.Leash.Fence.Z))
            throw new InvalidDataException("Leash anchor is outside the world.");
        var mob = new PassiveMob(state, _random.Next());
        if (mob.Id != Guid.Empty && !_ids.Add(mob.Id)) throw new InvalidDataException("Duplicate passive mob identity.");
        mob.Bind(_world);
        _mobs.Add(mob);
        if (!state.Bred) _living[(int)state.Species]++;
        if (mob.LoveSeconds > 0) _breedingActive = true;
    }

    public static MobState[] Generate(World world) => Generate(world, null);

    internal static MobState[] Generate(World world, MobSpecies? onlySpecies)
    {
        int target = InitialBudget(world);
        var result = new List<MobState>(target);
        var random = new Random(unchecked(world.Seed ^ 0x53504157));
        var mixture = new Random(unchecked(world.Seed ^ 0x4D495854));
        var counts = new int[MobDefinitions.SpeciesCount];
        Vector3 spawn = world.Spawn;
        for (int attempt = 0; attempt < target * 200 && result.Count < target; attempt++)
        {
            int least = Math.Min(Math.Min(counts[0], counts[1]), Math.Min(counts[2], counts[3]));
            MobSpecies species;
            do { species = onlySpecies ?? (MobSpecies)mixture.Next(MobDefinitions.SpeciesCount); }
            while (!onlySpecies.HasValue && counts[(int)species] > least + 1);
            MobDefinition definition = MobDefinitions.Get(species);
            int x = random.Next(2, world.Width - 2), z = random.Next(2, world.Depth - 2);
            if (!Suitable(world, species, x, z, out Vector3 feet)
                || Vector2.DistanceSquared(new Vector2(feet.X, feet.Z), new Vector2(spawn.X, spawn.Z)) < 144) continue;
            bool suitable = true;
            foreach (MobState other in result) if (Vector3.DistanceSquared(other.Position, feet) < 16) suitable = false;
            if (!suitable) continue;
            result.Add(new MobState(species, feet, random.NextSingle() * MathHelper.TwoPi - MathHelper.Pi, definition.MaximumHealth));
            counts[(int)species]++;
        }
        return result.ToArray();
    }

    private static bool Suitable(World world, MobSpecies species, int x, int z, out Vector3 feet)
    {
        int y = world.SurfaceY(x, z); feet = new Vector3(x + 0.5f, y + 1, z + 0.5f);
        MobDefinition definition = MobDefinitions.Get(species);
        BoundingBox bounds = PassiveMob.BoundsAt(species, feet);
        if (feet.Y + definition.Height > world.MaxY
            || world.IntersectsSolid(bounds) || Lava.Intersects(world, bounds)) return false;
        if (species != MobSpecies.Slime && species != MobSpecies.MarshFrog && Water.Intersects(world, bounds)) return false;

        if (!world.Climate.VariedGeneration)
        {
            if (world.GetBlock(x, y, z) != BlockType.Grass) return false;
            for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                if (world.GetBlock(x + dx, y, z + dz) != BlockType.Grass) return false;
            return true;
        }

        Biome biome = world.Climate.At(x, z);
        if (!BiomeAllows(species, biome)) return false;
        BlockType ground = world.GetBlock(x, y, z);
        return species switch
        {
            MobSpecies.DesertFox or MobSpecies.Coyote => ground is BlockType.Sand or BlockType.Dirt or BlockType.Grass or BlockType.Sandstone,
            MobSpecies.MountainGoat => ground is BlockType.Stone or BlockType.Gravel or BlockType.Grass or BlockType.Dirt or BlockType.Snow,
            MobSpecies.GrizzlyBear or MobSpecies.Wolf => ground is BlockType.Grass or BlockType.Dirt or BlockType.Snow or BlockType.Stone,
            MobSpecies.MarshFrog or MobSpecies.Slime or MobSpecies.Fairy => ground is BlockType.Grass or BlockType.Dirt or BlockType.Clay || Water.IsWater(ground) || WoodContent.IsLeaves(ground) || WoodContent.IsLog(ground),
            MobSpecies.Tiger => ground is BlockType.Grass or BlockType.Dirt or BlockType.Sand,
            MobSpecies.Rabbit => ground is BlockType.Grass or BlockType.Dirt or BlockType.Snow or BlockType.Sand,
            MobSpecies.Pheasant or MobSpecies.Turkey => ground is BlockType.Grass or BlockType.Dirt,
            _ when MobDefinitions.IsFlyingBird(species) => ground is BlockType.Grass or BlockType.Dirt or BlockType.Snow or BlockType.Sand or BlockType.Stone || WoodContent.IsLeaves(ground) || WoodContent.IsLog(ground),
            _ => ground == BlockType.Grass
        };
    }

    internal static byte SelectCoatVariant(MobSpecies species, Biome biome) => species switch
    {
        MobSpecies.Rabbit => biome is Biome.SnowyForest or Biome.IceFlats ? (byte)1 : biome == Biome.DryScrublands ? (byte)2 : (byte)0,
        MobSpecies.Owl => biome is Biome.SnowyForest or Biome.AlpineHighlands ? (byte)1 : (byte)0,
        _ => (byte)0
    };

    internal static bool BiomeAllows(MobSpecies species, Biome biome) => species switch
    {
        MobSpecies.Deer => biome is Biome.Temperate or Biome.WildflowerMeadows,
        MobSpecies.GrizzlyBear => biome is Biome.SnowyForest or Biome.AlpineHighlands,
        MobSpecies.MountainGoat => biome == Biome.AlpineHighlands,
        MobSpecies.DesertFox => biome is Biome.Desert or Biome.DryScrublands,
        MobSpecies.MarshFrog => biome == Biome.WillowFen,
        MobSpecies.Wolf => biome is Biome.SnowyForest or Biome.Temperate or Biome.AlpineHighlands,
        MobSpecies.Coyote => biome is Biome.DryScrublands or Biome.Desert,
        MobSpecies.Slime => biome == Biome.WillowFen,
        MobSpecies.Fairy => biome == Biome.WillowFen,
        MobSpecies.Tiger => biome is Biome.Temperate or Biome.WillowFen or Biome.DryScrublands,
        MobSpecies.Rabbit => biome is Biome.Temperate or Biome.WildflowerMeadows or Biome.SnowyForest or Biome.IceFlats or Biome.DryScrublands,
        MobSpecies.Pheasant => biome is Biome.Temperate or Biome.WildflowerMeadows or Biome.DryScrublands,
        MobSpecies.Turkey => biome is Biome.Temperate or Biome.WildflowerMeadows or Biome.WillowFen,
        MobSpecies.Robin => biome is Biome.Temperate or Biome.WildflowerMeadows or Biome.WillowFen,
        MobSpecies.Cardinal => biome is Biome.Temperate or Biome.WildflowerMeadows or Biome.SnowyForest,
        MobSpecies.BlueJay => biome is Biome.Temperate or Biome.SnowyForest or Biome.AlpineHighlands,
        MobSpecies.Goldfinch => biome is Biome.WildflowerMeadows or Biome.DryScrublands or Biome.Temperate,
        MobSpecies.Crow => biome is Biome.Temperate or Biome.WildflowerMeadows or Biome.WillowFen or Biome.DryScrublands or Biome.AlpineHighlands,
        MobSpecies.Raven => biome is Biome.SnowyForest or Biome.AlpineHighlands or Biome.WillowFen,
        MobSpecies.Owl => biome is Biome.Temperate or Biome.SnowyForest or Biome.AlpineHighlands or Biome.WillowFen,
        _ => biome is Biome.Temperate or Biome.WildflowerMeadows or Biome.WillowFen
    };

    internal const double DefaultActiveRange = 32.0;
    internal const double BirdActiveRange = 112.0;

    public void Update(float elapsed, Vector3? playerPosition = null, BoundingBox? playerBounds = null, DroppedItems items = null, ItemId heldItem = default,
        IReadOnlyList<(uint PeerId, MDSM.Worlds.Streaming.WorldPosition Position, ItemId HeldItem)> extraPlayers = null,
        Action<int, Vector3> onPlayerHit = null, bool playerCrouching = false, bool playerSprinting = false,
        bool playerCreative = false, IReadOnlyList<MDSM.Gameplay.Player> remotePlayers = null,
        Action<MDSM.Gameplay.Player, int, Vector3> onTargetPlayerHit = null)
    {
        if (!float.IsFinite(elapsed) || elapsed <= 0) return;
        MDSM.Worlds.Streaming.WorldPosition? hostAbs = playerPosition.HasValue ? _world.AbsolutePosition(playerPosition.Value) : null;
        static double DistSq(MDSM.Worlds.Streaming.WorldPosition a, MDSM.Worlds.Streaming.WorldPosition b)
        { double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z; return dx * dx + dy * dy + dz * dz; }
        _activeMobs.Clear();
        bool hasAnyPlayer = hostAbs.HasValue || (extraPlayers != null && extraPlayers.Count > 0);
        for (int i = 0; i < _mobs.Count; i++)
        {
            PassiveMob mob = _mobs[i];
            var mobAbs = mob.AbsolutePosition;
            bool followPet = mob.Species == MobSpecies.Slime && mob.SlimeTamed && !mob.SlimeChilled;
            bool isAirborneOrBird = MobDefinitions.IsFlyingBird(mob.Species) || MobDefinitions.IsFairy(mob.Species) || mob.FlightState != BirdFlightState.Ground;
            var mobCell = World.GlobalCell(mobAbs);
            if (!followPet && !_world.IsSimulated(mobCell) && !(isAirborneOrBird && _world.IsLoaded(mobCell))) continue;
            if (hasAnyPlayer && !mob.Leash.Active && !followPet)
            {
                double minDistSq = hostAbs.HasValue ? DistSq(mobAbs, hostAbs.Value) : double.PositiveInfinity;
                if (extraPlayers != null)
                {
                    for (int p = 0; p < extraPlayers.Count; p++)
                    {
                        double d = DistSq(mobAbs, extraPlayers[p].Position);
                        if (d < minDistSq) minDistSq = d;
                    }
                }
                double activeRange = isAirborneOrBird ? BirdActiveRange : DefaultActiveRange;
                if (minDistSq > activeRange * activeRange)
                {
                    mob.TickLife(elapsed);
                    mob.LayEgg(elapsed, items);
                    continue;
                }
            }
            _activeMobs.Add(mob);
        }

        _spatialGrid.Clear(_activeMobs.Count);
        for (int i = 0; i < _activeMobs.Count; i++)
            _spatialGrid.Insert(i, _activeMobs[i].AbsolutePosition);

        for (int i = 0; i < _activeMobs.Count; i++)
        {
            PassiveMob mob = _activeMobs[i];
            var mobAbs = mob.AbsolutePosition;
            double nearestDistSq = hostAbs.HasValue ? DistSq(mobAbs, hostAbs.Value) : double.PositiveInfinity;
            MDSM.Worlds.Streaming.WorldPosition? nearestPlayerAbs = hostAbs;
            bool hostAttracts = hostAbs.HasValue && BreedingFood(mob.Species, heldItem) && nearestDistSq <= WheatFollowRange * WheatFollowRange;
            MDSM.Worlds.Streaming.WorldPosition? foodTargetAbs = hostAttracts ? hostAbs : null;
            double foodDistSq = hostAttracts ? nearestDistSq : double.PositiveInfinity;
            if (extraPlayers != null)
            {
                for (int p = 0; p < extraPlayers.Count; p++)
                {
                    double d = DistSq(mobAbs, extraPlayers[p].Position);
                    if (d < nearestDistSq) { nearestDistSq = d; nearestPlayerAbs = extraPlayers[p].Position; }
                    if (BreedingFood(mob.Species, extraPlayers[p].HeldItem) && d <= WheatFollowRange * WheatFollowRange && d < foodDistSq)
                    { foodDistSq = d; foodTargetAbs = extraPlayers[p].Position; }
                }
            }

            Vector3 separation = Vector3.Zero;
            Vector3 deerHerdPull = Vector3.Zero;
            int deerHerdCount = 0;
            Vector3 crowFlockPull = Vector3.Zero;
            int crowFlockCount = 0;
            PassiveMob glanceMate = null;
            double glanceMateDistSq = 36.0;
            bool checkMateGlance = !nearestPlayerAbs.HasValue || nearestDistSq > 8.5 * 8.5;
            int queryRadius = mob.Species is MobSpecies.Deer or MobSpecies.Crow ? 2 : 1;
            _spatialGrid.QueryNeighbors(mobAbs, queryRadius, _neighbors);
            for (int n = 0; n < _neighbors.Count; n++)
            {
                int j = _neighbors[n];
                if (j == i) continue;
                PassiveMob other = _activeMobs[j];
                var otherAbs = other.AbsolutePosition;
                double dy = otherAbs.Y - mobAbs.Y;
                if (Math.Abs(dy) > 1.5) continue;
                double dx = mobAbs.X - otherAbs.X;
                double dz = mobAbs.Z - otherAbs.Z;
                double horizSq = dx * dx + dz * dz;
                if (mob.Species == MobSpecies.Deer && other.Species == MobSpecies.Deer && horizSq > 9.0 && horizSq < 196.0)
                {
                    deerHerdPull.X -= (float)dx;
                    deerHerdPull.Z -= (float)dz;
                    deerHerdCount++;
                }
                else if (mob.Species == MobSpecies.Crow && other.Species == MobSpecies.Crow && horizSq > 6.25 && horizSq < 144.0)
                {
                    crowFlockPull.X -= (float)dx;
                    crowFlockPull.Z -= (float)dz;
                    crowFlockCount++;
                }
                bool breedingPair = mob.LoveSeconds > 0 && other.LoveSeconds > 0
                    && mob.Species == other.Species && !mob.Baby && !other.Baby;
                if (!breedingPair)
                {
                    float sepDist = (mob.EffectiveHalfWidth + other.EffectiveHalfWidth) * 1.45f;
                    if (horizSq < sepDist * sepDist)
                    {
                        if (horizSq > 0.000001)
                        {
                            float dist = (float)Math.Sqrt(horizSq);
                            float push = (1f - dist / sepDist) * 0.55f;
                            separation.X += (float)(dx / dist) * push;
                            separation.Z += (float)(dz / dist) * push;
                        }
                        else
                        {
                            float angle = ((i * 37 + j * 17) & 63) * (MathHelper.TwoPi / 64f);
                            separation.X += MathF.Cos(angle) * 0.45f;
                            separation.Z += MathF.Sin(angle) * 0.45f;
                        }
                    }
                }
                if (checkMateGlance && horizSq > 0.25 && horizSq < glanceMateDistSq)
                {
                    glanceMateDistSq = horizSq;
                    glanceMate = other;
                }
            }
            float sepLenSq = separation.LengthSquared();
            if (sepLenSq > 0.65f * 0.65f) separation *= 0.65f / MathF.Sqrt(sepLenSq);

            using var _ = _world.TemporaryOrigin(mobAbs);
            Vector3? hostLocal = hostAbs.HasValue ? _world.LocalPosition(hostAbs.Value) : null;
            Vector3? direction = LeashSteering(mob, hostLocal, items, extraPlayers);
            float speedMul = 1f;

            // Track nearest non-Creative, alive survival player (host or remote) and their held item.
            bool hasSurvivalHost = hostAbs.HasValue && !playerCreative;
            MDSM.Worlds.Streaming.WorldPosition? survivalAbs = hasSurvivalHost ? hostAbs : null;
            double survivalDistSq = hasSurvivalHost ? DistSq(mobAbs, hostAbs.Value) : double.PositiveInfinity;
            bool survivalCrouching = hasSurvivalHost && playerCrouching;
            bool survivalSprinting = hasSurvivalHost && playerSprinting;
            MDSM.Gameplay.Player survivalPlayer = null;
            ItemId survivalHeldItem = hasSurvivalHost ? heldItem : default;
            if (remotePlayers != null)
            {
                for (int r = 0; r < remotePlayers.Count; r++)
                {
                    MDSM.Gameplay.Player rp = remotePlayers[r];
                    if (rp == null || rp.Creative || rp.IsDead) continue;
                    double d = DistSq(mobAbs, rp.AbsolutePosition);
                    if (d < survivalDistSq)
                    {
                        survivalDistSq = d;
                        survivalAbs = rp.AbsolutePosition;
                        survivalCrouching = rp.Crouching;
                        survivalSprinting = rp.BootSprintActive;
                        survivalPlayer = rp;
                        survivalHeldItem = extraPlayers != null && r < extraPlayers.Count ? extraPlayers[r].HeldItem : default;
                    }
                }
            }
            bool ignoreAllWildlifePlayers = !survivalAbs.HasValue && (playerCreative || (remotePlayers != null && remotePlayers.Count > 0));
            Vector3? survivalLocal = survivalAbs.HasValue ? _world.LocalPosition(survivalAbs.Value) : null;
            if (ignoreAllWildlifePlayers && MobDefinitions.IsWildlife(mob.Species))
                mob.CalmCreativeHostility();

            UpdateWildlifeBehavior(
                mob, elapsed, mobAbs, hostAbs, hostLocal,
                survivalAbs, survivalLocal, survivalDistSq, survivalCrouching, survivalSprinting,
                survivalHeldItem, survivalPlayer,
                deerHerdPull, deerHerdCount, crowFlockPull, crowFlockCount,
                foodTargetAbs, onPlayerHit, onTargetPlayerHit,
                ref direction, ref speedMul);

            if (!direction.HasValue && !mob.IsPanicking && foodTargetAbs.HasValue)
            {
                Vector3 toward = _world.LocalPosition(foodTargetAbs.Value) - mob.Position; toward.Y = 0;
                if (toward.LengthSquared() > WheatStopDistance * WheatStopDistance)
                {
                    float distance = toward.Length(), step = mob.Definition.WalkSpeed * Math.Min(elapsed, .1f);
                    toward *= Math.Min(1, (distance - WheatStopDistance) / step) / distance;
                }
                else toward = Vector3.Zero;
                direction = toward;
            }
            else if (!direction.HasValue && !mob.IsPanicking && mob.LoveSeconds > 0)
            {
                PassiveMob partner = Partner(mob); if (partner != null) direction = partner.Position - mob.Position;
            }
            mob.Update(_world, elapsed, direction, separation: separation, speedMultiplier: speedMul);
            Vector3? lookEye = null;
            if (nearestPlayerAbs.HasValue && nearestDistSq <= 8.5 * 8.5)
                lookEye = _world.LocalPosition(nearestPlayerAbs.Value) + Vector3.Up * MDSM.Gameplay.Player.StandingEyeHeight;
            else if (glanceMate != null)
            {
                float seed = (mob.AnimSeed & 0xFFFF) * 0.00413f;
                if (MathF.Sin(mob.AnimTime * 0.42f + seed) > 0.35f)
                    lookEye = _world.LocalPosition(glanceMate.AbsolutePosition) + Vector3.Up * (glanceMate.EffectiveHeight * 0.78f);
            }
            mob.UpdateHeadTracking(elapsed, lookEye);
            mob.LayEgg(elapsed, items);
        }

        if (_breedingActive && (_breedTick += elapsed) >= .5)
        {
            _breedTick %= .5;
            foreach (var list in _breedingCells.Values) list.Clear();
            _breedingActive = false;
            foreach (var mob in _mobs)
                if (mob.LoveSeconds > 0)
                {
                    _breedingActive = true;
                    Point3 key = BreedingCell(mob.AbsolutePosition);
                    if (!_breedingCells.TryGetValue(key, out var list)) _breedingCells[key] = list = new();
                    list.Add(mob);
                }
            Breed();
        }
        LastSpawnAttempts = 0;
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            MobRespawnState next = _pending[i];
            double remaining = Math.Max(0, next.RemainingSeconds - elapsed);
            _pending[i] = next with { RemainingSeconds = remaining };
            if (remaining > 1e-9 || LastSpawnAttempts >= MaximumSpawnAttemptsPerUpdate) continue;
            if (TryReplace(next.Species, playerPosition ?? _world.Spawn, playerBounds, items)) _pending.RemoveAt(i);
            else _pending[i] = next with { RemainingSeconds = RetrySeconds };
        }
    }

    private bool TryReplace(MobSpecies species, Vector3 player, BoundingBox? playerBounds, DroppedItems items)
    {
        if (_living[(int)species] >= _targets[(int)species] || _mobs.Count >= MaximumMobs) return false;
        int attempts = 0;
        while (LastSpawnAttempts < MaximumSpawnAttemptsPerUpdate)
        {
            LastSpawnAttempts++; attempts++;
            int x = _world.IsInfinite ? (int)player.X + _respawnRandom.Next(-80, 81) : _respawnRandom.Next(2, _world.Width - 2);
            int z = _world.IsInfinite ? (int)player.Z + _respawnRandom.Next(-80, 81) : _respawnRandom.Next(2, _world.Depth - 2);
            if (!Suitable(_world, species, x, z, out Vector3 feet)) continue;
            float distance = attempts <= MaximumSpawnAttemptsPerUpdate / 2 ? 24 : 12;
            if (Vector2.DistanceSquared(new Vector2(feet.X, feet.Z), new Vector2(player.X, player.Z)) < distance * distance) continue;
            BoundingBox bounds = PassiveMob.BoundsAt(species, feet);
            if (playerBounds.HasValue && World.Overlaps(bounds, playerBounds.Value)) continue;
            bool occupied = false;
            foreach (PassiveMob other in _mobs) if (World.Overlaps(bounds, other.Bounds)) { occupied = true; break; }
            if (!occupied && items != null)
                for (int i = 0; i < items.Entities.Count; i++)
                {
                    Vector3 center = items.Entities[i].Position;
                    if (World.Overlaps(bounds, new BoundingBox(center - new Vector3(DroppedItem.Radius), center + new Vector3(DroppedItem.Radius))))
                    { occupied = true; break; }
                }
            if (occupied) continue;
            ItemId mouthItem = species == MobSpecies.DesertFox && _respawnRandom.Next(4) != 0 ? RollDesertFoxMouthItem(_respawnRandom) : default;
            AddSaved(new MobState(species, feet, _respawnRandom.NextSingle() * MathHelper.TwoPi - MathHelper.Pi, MobDefinitions.Get(species).MaximumHealth, CoatVariant: SelectCoatVariant(species, _world.Climate.At(x, z)), MouthItem: mouthItem));
            return true;
        }
        return false;
    }

    public MobState[] CaptureAll()
    {
        var result = new MobState[_mobs.Count];
        for (int i = 0; i < result.Length; i++) result[i] = _mobs[i].CaptureState();
        return result;
    }

    public PigState[] CapturePigs()
    {
        int count = 0; foreach (PassiveMob mob in _mobs) if (mob.Species == MobSpecies.Pig) count++;
        var result = new PigState[count]; int i = 0;
        foreach (PassiveMob mob in _mobs) if (mob.Species == MobSpecies.Pig) result[i++] = new PigState(mob.Position, mob.Yaw, mob.Health, mob.BabySeconds, mob.LoveSeconds, mob.BreedCooldown, mob.Bred, mob.Burning.Capture(), mob.Id, mob.Leash);
        return result;
    }

    public MobState[] CaptureOthers()
    {
        int count = 0; foreach (PassiveMob mob in _mobs) if (mob.Species != MobSpecies.Pig) count++;
        var result = new MobState[count]; int i = 0;
        foreach (PassiveMob mob in _mobs) if (mob.Species != MobSpecies.Pig) result[i++] = mob.CaptureState();
        return result;
    }

    public static void Validate(MobState state, WorldSize size)
    {
        if (!MobDefinitions.IsPassive(state.Species)) throw new InvalidDataException("Invalid passive mob species.");
        MobDefinition d = MobDefinitions.Get(state.Species); Vector3 p = state.Position;
        if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z)
            || size != WorldSize.Infinite && (p.X < d.HalfWidth || p.X > size.Width() - d.HalfWidth || p.Z < d.HalfWidth || p.Z > size.Width() - d.HalfWidth)
            || p.Y < (size == WorldSize.Infinite ? DimensionConfig.Overworld.Bounds.VoidKillY : -16) || p.Y > World.Height + 16 || !float.IsFinite(state.Yaw) || MathF.Abs(state.Yaw) > MathHelper.Pi
            || state.Health < 1 || state.Health > d.MaximumHealth
            || !double.IsFinite(state.WoolSeconds) || state.WoolSeconds < 0 || state.WoolSeconds > 360
            || (state.Sheared ? state.Species != MobSpecies.Sheep || state.WoolSeconds <= 0 : state.WoolSeconds != 0)
            || !double.IsFinite(state.EggSeconds) || state.EggSeconds < 0 || state.EggSeconds > 330) throw new InvalidDataException("Save contains an invalid passive mob.");
        if (!double.IsFinite(state.BabySeconds) || state.BabySeconds < 0 || state.BabySeconds > 2700 || !double.IsFinite(state.LoveSeconds) || state.LoveSeconds < 0 || state.LoveSeconds > 60
            || !double.IsFinite(state.BreedCooldown) || state.BreedCooldown < 0 || state.BreedCooldown > 300 || state.BabySeconds > 0 && (state.LoveSeconds > 0 || state.Sheared)) throw new InvalidDataException("Invalid animal life state.");
    }
}
