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
    private readonly World _world;
    private readonly Random _random;
    private readonly Random _respawnRandom;
    private readonly int[] _living = new int[MobDefinitions.TotalSpeciesCount];
    private readonly int[] _targets = new int[MobDefinitions.TotalSpeciesCount];
    private readonly List<MobRespawnState> _pending = new();
    private readonly List<PassiveMob> _activeMobs = new(64);
    private readonly Dictionary<Point3,List<PassiveMob>> _breedingCells=new();
    private bool _breedingActive;
    public IReadOnlyList<PassiveMob> Entities => _mobs;
    public IReadOnlyList<MobRespawnState> PendingRespawns => _pending;
    public int LastSpawnAttempts { get; private set; }
    public int Target(MobSpecies species) => _targets[(int)species];
    public static int InitialBudget(World world) => world.Width * world.Depth / 2048; // 32 / 128 / 512 / 2048 combined.

    public PassiveMobPopulation(World world, ReadOnlySpan<MobState> saved = default, MobPopulationState population = null)
    {
        _world = world; _random = new Random(unchecked(world.Seed ^ 0x504947));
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
        if (state == null) _living.CopyTo(_targets, 0); // One-time migration: survivors become the baseline.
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
        // Like bred animals, explicit additions do not change natural population targets
        // or schedule replacements when killed. This flag already persists in saves.
        AddSaved(new(species, feet, 0, MobDefinitions.Get(species).MaximumHealth, Bred: true, SlimeColor: color));
        return true;
    }
    internal PassiveMob FindByNetworkId(uint networkId)
    {
        for (int i = 0; i < _mobs.Count; i++) if (_mobs[i].NetworkId == networkId) return _mobs[i];
        return null;
    }
    internal void UpsertRemote(uint networkId, MobSpecies species, MDSM.Worlds.Streaming.WorldPosition position, float yaw,
        float walkPhase, bool walking, bool hurt, bool sheared, bool baby, int health)
    {
        var existing = FindByNetworkId(networkId);
        if (existing != null)
        {
            existing.ApplyRemoteState(_world, position, yaw, walkPhase, walking, hurt, sheared, baby, health);
            return;
        }
        if (_mobs.Count >= MaximumMobs || !MobDefinitions.IsPassive(species)) return;
        var def = MobDefinitions.Get(species);
        var mob = new PassiveMob(new MobState(species, _world.LocalPosition(position), yaw, Math.Clamp(health, 1, def.MaximumHealth),
            Sheared: sheared, BabySeconds: baby ? 60 : 0, Bred: true), unchecked((int)networkId));
        mob.NetworkId = networkId;
        mob.Bind(_world);
        mob.ApplyRemoteState(_world, position, yaw, walkPhase, walking, hurt, sheared, baby, health, snap: true);
        _mobs.Add(mob);
    }
    internal void TickRemoteInterpolation(float elapsed)
    {
        for (int i = 0; i < _mobs.Count; i++) _mobs[i].InterpolateRemote(elapsed);
    }
    internal bool RemoveRemote(uint networkId)
    {
        for (int i = 0; i < _mobs.Count; i++)
            if (_mobs[i].NetworkId == networkId) { _ids.Remove(_mobs[i].Id); _mobs.RemoveAt(i); return true; }
        return false;
    }
    private void AddSaved(MobState state)
    {
        if (_mobs.Count >= MaximumMobs) throw new InvalidDataException("Too many passive mobs.");
        Validate(state, _world.Size);
        state.Leash.Validate(state.Id);
        if(state.Leash.Anchor==LeashAnchor.Fence && !_world.Contains(state.Leash.Fence.X,state.Leash.Fence.Y,state.Leash.Fence.Z))
            throw new InvalidDataException("Leash anchor is outside the world.");
        var mob=new PassiveMob(state,_random.Next());
        if(mob.Id!=Guid.Empty && !_ids.Add(mob.Id))throw new InvalidDataException("Duplicate passive mob identity.");
        mob.Bind(_world);_mobs.Add(mob);
        if(!state.Bred)_living[(int)state.Species]++;
        if(mob.LoveSeconds>0)_breedingActive=true;
    }

    public static MobState[] Generate(World world) => Generate(world, null);
    // Pig-only fixtures/readers use exactly the same placement checks and seeded sequence.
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
            // Mild balancing leaves random local variation while preventing a missing species.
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
        if (feet.Y + definition.Height > World.Height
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
            MobSpecies.MarshFrog or MobSpecies.Slime => ground is BlockType.Grass or BlockType.Dirt or BlockType.Clay || Water.IsWater(ground),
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
    public void Update(float elapsed, Vector3? playerPosition = null, BoundingBox? playerBounds = null, DroppedItems items = null, ItemId heldItem = default,
        IReadOnlyList<(uint PeerId, MDSM.Worlds.Streaming.WorldPosition Position, ItemId HeldItem)> extraPlayers = null,
        Action<int, Vector3> onPlayerHit = null, bool playerCrouching = false, bool playerSprinting = false,
        bool playerCreative = false, IReadOnlyList<MDSM.Gameplay.Player> remotePlayers = null)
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
            if (!followPet && !_world.IsSimulated(World.GlobalCell(mobAbs))) continue;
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
                if (minDistSq > 32 * 32)
                {
                    mob.TickLife(elapsed);
                    mob.LayEgg(elapsed, items);
                    continue;
                }
            }
            _activeMobs.Add(mob);
        }
        for (int i = 0; i < _activeMobs.Count; i++)
        {
            PassiveMob mob = _activeMobs[i];
            var mobAbs = mob.AbsolutePosition;
            double nearestDistSq=hostAbs.HasValue?DistSq(mobAbs,hostAbs.Value):double.PositiveInfinity;
            MDSM.Worlds.Streaming.WorldPosition? nearestPlayerAbs=hostAbs;
            bool hostAttracts = hostAbs.HasValue && BreedingFood(mob.Species, heldItem) && nearestDistSq <= WheatFollowRange * WheatFollowRange;
            MDSM.Worlds.Streaming.WorldPosition? foodTargetAbs=hostAttracts?hostAbs:null;
            double foodDistSq=hostAttracts?nearestDistSq:double.PositiveInfinity;
            if(extraPlayers!=null)
            {
                for(int p=0;p<extraPlayers.Count;p++)
                {
                    double d=DistSq(mobAbs,extraPlayers[p].Position);
                    if(d<nearestDistSq){nearestDistSq=d;nearestPlayerAbs=extraPlayers[p].Position;}
                    if(BreedingFood(mob.Species,extraPlayers[p].HeldItem)&&d<=WheatFollowRange*WheatFollowRange&&d<foodDistSq)
                    {foodDistSq=d;foodTargetAbs=extraPlayers[p].Position;}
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
            for (int j = 0; j < _activeMobs.Count; j++)
            {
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

            // Find nearest non-Creative, alive survival player for wildlife threat/flee/aggro checks.
            bool hasSurvivalHost = hostAbs.HasValue && !playerCreative;
            MDSM.Worlds.Streaming.WorldPosition? survivalAbs = hasSurvivalHost ? hostAbs : null;
            double survivalDistSq = hasSurvivalHost ? DistSq(mobAbs, hostAbs.Value) : double.PositiveInfinity;
            bool survivalCrouching = hasSurvivalHost && playerCrouching;
            bool survivalSprinting = hasSurvivalHost && playerSprinting;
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
                    }
                }
            }
            bool ignoreAllWildlifePlayers = !survivalAbs.HasValue && (playerCreative || (remotePlayers != null && remotePlayers.Count > 0));
            Vector3? survivalLocal = survivalAbs.HasValue ? _world.LocalPosition(survivalAbs.Value) : null;
            if (ignoreAllWildlifePlayers && MobDefinitions.IsWildlife(mob.Species))
                mob.CalmCreativeHostility();

            // --- Tamed Slime pet follow & auto-teleport (works in Creative too!) ---
            if (mob.Species == MobSpecies.Slime && mob.SlimeTamed && !mob.SlimeChilled && hostAbs.HasValue && hostLocal.HasValue)
            {
                double petDistSq = DistSq(mobAbs, hostAbs.Value);
                if (petDistSq > 18.0 * 18.0)
                {
                    TeleportSlimeNear(mob, hostAbs.Value);
                }
                else if (petDistSq > 3.0 * 3.0)
                {
                    Vector3 toOwner = hostLocal.Value - mob.Position; toOwner.Y = 0;
                    if (toOwner.LengthSquared() > 0.01f) { toOwner.Normalize(); direction = toOwner; speedMul = 1.35f; }
                }
                else direction = Vector3.Zero;
            }
            // --- Wildlife species-specific behaviors (100% allocation-free; ignore Creative players) ---
            else if (mob.Species == MobSpecies.Deer && !direction.HasValue && !mob.IsPanicking)
            {
                if (survivalAbs.HasValue && survivalLocal.HasValue && !survivalCrouching && !BreedingFood(MobSpecies.Deer, heldItem))
                {
                    float fleeR = survivalSprinting ? 10.0f : 6.5f;
                    if (survivalDistSq <= fleeR * fleeR)
                        mob.ForcePanic(mob.Position - survivalLocal.Value, 3.8f);
                }
                if (!mob.IsPanicking && deerHerdCount > 0 && !foodTargetAbs.HasValue)
                {
                    deerHerdPull /= deerHerdCount;
                    if (deerHerdPull.LengthSquared() > 1f) { deerHerdPull.Normalize(); direction = deerHerdPull * 0.65f; }
                }
            }
            else if (mob.Species == MobSpecies.GrizzlyBear && !direction.HasValue && survivalAbs.HasValue && survivalLocal.HasValue)
            {
                double dSq = survivalDistSq;
                if (dSq < 3.5 * 3.5) { mob.CrowdSeconds += elapsed; if (mob.CrowdSeconds >= 2.8f) mob.AggroSeconds = MathF.Max(mob.AggroSeconds, 12f); }
                else mob.CrowdSeconds = Math.Max(0f, mob.CrowdSeconds - elapsed * 0.5f);
                if (mob.IsAggro)
                {
                    Vector3 toP = survivalLocal.Value - mob.Position; toP.Y = 0;
                    if (toP.LengthSquared() > 0.001f) { direction = toP; speedMul = 1.45f; }
                    if (dSq <= 2.35 * 2.35 && mob.AttackCooldown <= 0f)
                    {
                        mob.TriggerAttackSwing();
                        mob.AttackCooldown = 1.35f;
                        onPlayerHit?.Invoke(6, mob.Position);
                    }
                }
            }
            else if (mob.Species == MobSpecies.MountainGoat && !direction.HasValue && survivalAbs.HasValue && survivalLocal.HasValue)
            {
                double dSq = survivalDistSq;
                if (mob.IsCharging && dSq <= 1.5 * 1.5 && mob.AttackCooldown <= 0f)
                {
                    mob.AttackCooldown = 1.2f;
                    onPlayerHit?.Invoke(3, mob.Position);
                    mob.StopCharge();
                }
                else if (!mob.IsCharging && !mob.IsChargeWindingUp && mob.ReadyForRandomCharge
                    && dSq >= 3.5 * 3.5 && dSq <= 9.5 * 9.5 && _random.Next(180) == 0)
                {
                    mob.StartCharge(survivalLocal.Value - mob.Position);
                }
            }
            else if (mob.Species == MobSpecies.DesertFox && !direction.HasValue && !mob.IsPanicking && survivalAbs.HasValue && survivalLocal.HasValue)
            {
                float fleeR = survivalSprinting ? 7.0f : 4.5f;
                if (!survivalCrouching && survivalDistSq <= fleeR * fleeR)
                    mob.ForcePanic(mob.Position - survivalLocal.Value, 2.5f);
            }
            else if (mob.Species is MobSpecies.Wolf or MobSpecies.Coyote && !direction.HasValue && survivalAbs.HasValue && survivalLocal.HasValue)
            {
                double dSq = survivalDistSq;
                if (mob.IsAggro)
                {
                    Vector3 toP = survivalLocal.Value - mob.Position; toP.Y = 0;
                    float dist = toP.Length();
                    if (dist > 0.01f) { direction = toP / dist; speedMul = 1.35f; }
                    if (dist is > 1.8f and < 4.5f && mob.Grounded && mob.AttackCooldown <= 0.4f)
                        mob.Lunge(toP);
                    if (dSq <= 1.9 * 1.9 && mob.AttackCooldown <= 0f)
                    {
                        mob.TriggerAttackSwing();
                        mob.AttackCooldown = 1.15f;
                        onPlayerHit?.Invoke(mob.Species == MobSpecies.Wolf ? 4 : 3, mob.Position);
                    }
                }
                else if (!mob.IsPanicking && !survivalCrouching && dSq <= 7.5 * 7.5)
                {
                    mob.ForcePanic(mob.Position - survivalLocal.Value, 3.0f);
                }
            }
            else if (mob.Species == MobSpecies.Tiger && (direction.HasValue || !survivalAbs.HasValue || !survivalLocal.HasValue))
            {
                mob.IsStalking = false;
            }
            else if (mob.Species == MobSpecies.Tiger && !direction.HasValue && survivalAbs.HasValue && survivalLocal.HasValue)
            {
                double dSq = survivalDistSq;
                Vector3 toP = survivalLocal.Value - mob.Position; toP.Y = 0;
                float dist = toP.Length();
                if (mob.IsAggro)
                {
                    mob.IsStalking = false;
                    if (dist > 0.01f) { direction = toP / dist; speedMul = 1.48f; }
                    if (dist is > 2.2f and < 5.5f && mob.Grounded && mob.AttackCooldown <= 0.35f)
                        mob.Lunge(toP);
                    if (dSq <= 2.3f * 2.3f && mob.AttackCooldown <= 0f)
                    {
                        mob.TriggerAttackSwing();
                        mob.AttackCooldown = 1.25f;
                        onPlayerHit?.Invoke(7, mob.Position);
                    }
                }
                else if (dSq < 4.5 * 4.5)
                {
                    mob.AggroSeconds = 20f;
                    mob.IsStalking = false;
                }
                else if (dSq <= 8.5 * 8.5)
                {
                    mob.IsStalking = true;
                    if (dist > 0.01f) { direction = toP / dist; speedMul = 0.78f; }
                }
                else mob.IsStalking = false;
            }
            else if (mob.Species == MobSpecies.Rabbit && !direction.HasValue && !mob.IsPanicking && survivalAbs.HasValue && survivalLocal.HasValue)
            {
                float fleeR = survivalSprinting ? 6.0f : 3.8f;
                if (!survivalCrouching && !BreedingFood(MobSpecies.Rabbit, heldItem) && survivalDistSq <= fleeR * fleeR)
                    mob.ForcePanic(mob.Position - survivalLocal.Value, 3.2f);
            }
            else if (MobDefinitions.IsGroundGameBird(mob.Species) && !direction.HasValue && mob.FlightState == BirdFlightState.Ground && survivalAbs.HasValue && survivalLocal.HasValue)
            {
                float startleR = survivalSprinting ? 6.0f : 3.4f;
                if (!survivalCrouching && survivalDistSq <= startleR * startleR)
                    mob.StartFlutterGlide(mob.Position - survivalLocal.Value);
            }
            else if (MobDefinitions.IsFlyingBird(mob.Species) && !direction.HasValue && mob.FlightState == BirdFlightState.Ground)
            {
                if (survivalAbs.HasValue && survivalLocal.HasValue)
                {
                    float startleR = MobDefinitions.IsSongbird(mob.Species) ? (survivalSprinting ? 5.5f : 3.0f) : (survivalSprinting ? 7.0f : 4.0f);
                    if (!survivalCrouching && survivalDistSq <= startleR * startleR)
                        mob.StartleToFlight(mob.Position - survivalLocal.Value, _world);
                }
                if (mob.Species == MobSpecies.Crow && mob.FlightState == BirdFlightState.Ground && crowFlockCount > 0)
                {
                    crowFlockPull /= crowFlockCount;
                    if (crowFlockPull.LengthSquared() > 1f) { crowFlockPull.Normalize(); direction = crowFlockPull * 0.55f; }
                }
            }

            if(!direction.HasValue && !mob.IsPanicking && foodTargetAbs.HasValue)
            {
                Vector3 toward=_world.LocalPosition(foodTargetAbs.Value)-mob.Position;toward.Y=0;
                if(toward.LengthSquared()>WheatStopDistance*WheatStopDistance)
                {
                    float distance=toward.Length(),step=mob.Definition.WalkSpeed*Math.Min(elapsed,.1f);
                    toward*=Math.Min(1,(distance-WheatStopDistance)/step)/distance;
                }
                else toward=Vector3.Zero;
                direction=toward; // Overrides wandering, including standing still near the player.
            }
            else if(!direction.HasValue && !mob.IsPanicking && mob.LoveSeconds>0)
            {
                PassiveMob partner=Partner(mob);if(partner!=null)direction=partner.Position-mob.Position;
            }
            mob.Update(_world,elapsed,direction,separation:separation,speedMultiplier:speedMul);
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
            mob.LayEgg(elapsed,items);
        }
        if(_breedingActive && (_breedTick+=elapsed)>=.5)
        {
            _breedTick%=.5;foreach(var list in _breedingCells.Values)list.Clear();_breedingActive=false;
            foreach(var mob in _mobs)if(mob.LoveSeconds>0)
            {_breedingActive=true;Point3 key=BreedingCell(mob.Position);if(!_breedingCells.TryGetValue(key,out var list))_breedingCells[key]=list=new();list.Add(mob);}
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
        if (_living[(int)species] >= _targets[(int)species] || _mobs.Count>=MaximumMobs) return false;
        int attempts = 0;
        while (LastSpawnAttempts < MaximumSpawnAttemptsPerUpdate)
        {
            LastSpawnAttempts++; attempts++;
            int x = _world.IsInfinite?(int)player.X+_respawnRandom.Next(-80,81):_respawnRandom.Next(2, _world.Width - 2), z = _world.IsInfinite?(int)player.Z+_respawnRandom.Next(-80,81):_respawnRandom.Next(2, _world.Depth - 2);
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
            AddSaved(new MobState(species, feet, _respawnRandom.NextSingle() * MathHelper.TwoPi - MathHelper.Pi, MobDefinitions.Get(species).MaximumHealth, CoatVariant: SelectCoatVariant(species, _world.Climate.At(x, z))));
            return true;
        }
        return false;
    }
    private void TeleportSlimeNear(PassiveMob slime, MDSM.Worlds.Streaming.WorldPosition ownerAbs)
    {
        for (int attempt = 0; attempt < 8; attempt++)
        {
            long tx = (long)Math.Floor(ownerAbs.X) + (attempt % 3 - 1) * 2;
            long tz = (long)Math.Floor(ownerAbs.Z) + ((attempt / 3) - 1) * 2;
            int ty = _world.SurfaceY(tx, tz) + 1;
            if (ty is < 1 or >= World.Height - 1) continue;
            var candidate = new MDSM.Worlds.Streaming.WorldPosition(tx + 0.5, ty, tz + 0.5);
            slime.SetAbsolute(candidate);
            return;
        }
        slime.SetAbsolute(new(ownerAbs.X + 1.5, ownerAbs.Y + 0.25, ownerAbs.Z + 1.5));
    }
    public bool Punch(PassiveMob mob, Vector3 attacker, DroppedItems items, bool creativeAttacker = false)
        =>Hit(mob,_random.Next(1,3),attacker,items,true,creativeAttacker);
    public bool Hit(PassiveMob mob,int damage,Vector3 attacker,DroppedItems items,bool knockback=true,bool creativeAttacker=false)
    {
        if (mob == null || mob.IsDead || !_mobs.Contains(mob) || damage<=0) return false;
        // Slimes are 100% invincible: hitting an unsplit Slime splits it into two halves
        // that cannot be hit until they merge back together.
        if (mob.Species == MobSpecies.Slime)
        {
            if (mob.IsSlimeSplit) return false;
            mob.TriggerSlimeSplit();
            _world.Sounds?.Mob(SoundKind.MobHurt, mob);
            return true;
        }
        if(damage>=mob.Health)
        {
            int count=mob.Baby || mob.Species==MobSpecies.Sheep && mob.Sheared || mob.Definition.Drop==default?0:_random.Next(1,mob.Definition.MaximumDrop+1);
            if (mob.Species == MobSpecies.MountainGoat && mob.HornsRemaining == 0) count = 0;
            int limit=count>0?Items.StackLimit(mob.Definition.Drop):1,entities=count>0?(count+limit-1)/limit:0;
            ItemId meat=MeatContent.Drop(mob.Species);int meatCount=mob.Baby||meat==default?0:_random.Next(1,3);
            entities+=meatCount; // Meat is nonstackable, like existing porkchops.
            ItemId bonus = default;
            int bonusCount = 0;
            if (mob.Species == MobSpecies.DesertFox && !mob.Baby && _random.Next(4) == 0)
            {
                bonus = _random.Next(3) switch { 0 => Items.Flint, 1 => Items.Bone, _ => WildlifeContent.CopperNugget };
                bonusCount = 1;
                entities++;
            }
            else if (mob.Species == MobSpecies.Tiger && !mob.Baby)
            {
                bonus = WildlifeContent.TigerFang;
                bonusCount = _random.Next(1, 3);
                entities += bonusCount;
            }
            else if (mob.Species == MobSpecies.Crow && !mob.Baby && _random.Next(4) == 0)
            {
                bonus = _random.Next(3) switch { 0 => WildlifeContent.CopperNugget, 1 => Items.Flint, _ => Items.Coal };
                bonusCount = 1;
                entities++;
            }
            else if (mob.Species == MobSpecies.Raven && !mob.Baby && _random.Next(4) == 0)
            {
                bonus = _random.Next(2) == 0 ? WildlifeContent.CopperNugget : Items.IronIngot;
                bonusCount = 1;
                entities++;
            }
            if(!items.CanSpawn(entities+(mob.Leash.OwnsLead?1:0)))return false;
            if(mob.Leash.OwnsLead && !TryUnleash(mob,null,items))return false;
            while(count>0){int take=Math.Min(count,limit);items.TrySpawn(new ItemStack(mob.Definition.Drop,take),mob.Position+Vector3.Up*.25f,.35f);count-=take;}
            for(int i=0;i<meatCount;i++)items.TrySpawn(new ItemStack(meat,1),mob.Position+Vector3.Up*.25f,.35f);
            for(int i=0;i<bonusCount;i++)items.TrySpawn(new ItemStack(bonus, 1), mob.Position+Vector3.Up*.25f,.35f);
        }
        mob.Damage(damage, mob.Position - attacker, knockback, creativeAttacker);
        _world.Sounds?.Mob(mob.IsDead?SoundKind.MobDeath:SoundKind.MobHurt,mob);
        if (mob.IsDead && _mobs.Remove(mob))
        {
            _ids.Remove(mob.Id);
            if(!mob.Bred){_living[(int)mob.Species]--;
            _pending.Add(new MobRespawnState(mob.Species, MinimumRespawnSeconds + _respawnRandom.NextDouble() * (MaximumRespawnSeconds - MinimumRespawnSeconds),_world.IsInfinite?_world.GlobalCell(mob.Position):null));}
        }
        return true;
    }
    public bool TryMilk(PassiveMob mob,Inventory inventory)
    {
        if(mob==null||!_mobs.Contains(mob)||mob.IsDead||mob.Species is not (MobSpecies.Cow or MobSpecies.MountainGoat)||inventory.Selected.Item!=Items.Bucket)return false;
        var copy=inventory.Clone();if(copy.Selected.Count==1)copy.SetSlot(copy.SelectedSlot,new(CoastalContent.Milk,1));
        else {copy.ConsumeSelected();if(!copy.Add(new(CoastalContent.Milk,1)).IsEmpty)return false;}
        for(int i=0;i<Inventory.SlotCount;i++)inventory.SetSlot(i,copy[i]);_world.Sounds?.At(SoundKind.Scoop,mob.Position);return true;
    }
    public bool TryInteractSlime(PassiveMob mob, Inventory inventory, bool creative = false)
    {
        if (mob == null || !_mobs.Contains(mob) || mob.Species != MobSpecies.Slime) return false;
        ItemStack held = inventory.Selected;
        if (held.Item == CoastalContent.Sugar)
        {
            bool changed = !mob.SlimeTamed || mob.SlimeChilled;
            if (!changed) return false;
            mob.SlimeTamed = true;
            mob.SlimeChilled = false;
            if (!creative) inventory.ConsumeSelected();
            _world.Sounds?.At(SoundKind.Feed, mob.Position);
            return true;
        }
        if (held.Item == WildlifeContent.Lavender && mob.SlimeTamed)
        {
            if (mob.SlimeChilled) return false;
            mob.SlimeChilled = true;
            if (!creative) inventory.ConsumeSelected();
            _world.Sounds?.At(SoundKind.Feed, mob.Position);
            return true;
        }
        if (held.Item == WildlifeContent.Nametag && !string.IsNullOrEmpty(held.CustomName))
        {
            mob.CustomName = held.CustomName;
            if (!creative) inventory.ConsumeSelected();
            _world.Sounds?.At(SoundKind.Click, mob.Position);
            return true;
        }
        return false;
    }
    public bool TryShear(PassiveMob mob,Inventory inventory,DroppedItems drops)
    {
        if(mob==null || !_mobs.Contains(mob) || mob.IsDead || mob.Baby || mob.Species!=MobSpecies.Sheep || mob.Sheared
            || inventory.Selected.Item!=Items.Shears || !drops.CanSpawn(1))return false;
        int count=_random.Next(1,5);
        if(!drops.TrySpawn(new ItemStack(Items.FromBlock(BlockType.WhiteWool),count),mob.Position+Vector3.Up*.4f,.7f))return false;
        mob.Shear();inventory.WearSelected();_world.Sounds?.At(SoundKind.Shear,mob.Position);return true;
    }
    public MobState[] CaptureAll()
    {
        var result = new MobState[_mobs.Count]; for (int i = 0; i < result.Length; i++) result[i] = _mobs[i].CaptureState(); return result;
    }
    public PigState[] CapturePigs()
    {
        int count = 0; foreach (PassiveMob mob in _mobs) if (mob.Species == MobSpecies.Pig) count++;
        var result = new PigState[count]; int i = 0;
        foreach (PassiveMob mob in _mobs) if (mob.Species == MobSpecies.Pig) result[i++] = new PigState(mob.Position, mob.Yaw, mob.Health,mob.BabySeconds,mob.LoveSeconds,mob.BreedCooldown,mob.Bred,mob.Burning.Capture(),mob.Id,mob.Leash);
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
            || size!=WorldSize.Infinite && (p.X < d.HalfWidth || p.X > size.Width() - d.HalfWidth || p.Z < d.HalfWidth || p.Z > size.Width() - d.HalfWidth)
            || p.Y < -16 || p.Y > World.Height + 16 || !float.IsFinite(state.Yaw) || MathF.Abs(state.Yaw) > MathHelper.Pi
            || state.Health < 1 || state.Health > d.MaximumHealth
            || !double.IsFinite(state.WoolSeconds) || state.WoolSeconds<0 || state.WoolSeconds>360
            || (state.Sheared ? state.Species!=MobSpecies.Sheep || state.WoolSeconds<=0 : state.WoolSeconds!=0)
            || !double.IsFinite(state.EggSeconds) || state.EggSeconds<0 || state.EggSeconds>330) throw new InvalidDataException("Save contains an invalid passive mob.");
        if(!double.IsFinite(state.BabySeconds)||state.BabySeconds<0||state.BabySeconds>2700||!double.IsFinite(state.LoveSeconds)||state.LoveSeconds<0||state.LoveSeconds>60
            ||!double.IsFinite(state.BreedCooldown)||state.BreedCooldown<0||state.BreedCooldown>300 || state.BabySeconds>0 && (state.LoveSeconds>0||state.Sheared))throw new InvalidDataException("Invalid animal life state.");
    }
    private PassiveMob Partner(PassiveMob mob)
    {
        Point3 key=BreedingCell(mob.Position);
        for(int y=key.Y-1;y<=key.Y+1;y++)for(long z=key.Z-1;z<=key.Z+1;z++)for(long x=key.X-1;x<=key.X+1;x++)
        if(_breedingCells.TryGetValue(new(x,y,z),out var list))foreach(PassiveMob candidate in list)if(candidate!=mob && !candidate.IsDead && candidate.Species==mob.Species && !candidate.Baby && candidate.LoveSeconds>0 && Vector3.DistanceSquared(candidate.Position,mob.Position)<=64)return candidate;
        return null;
    }
    private static Point3 BreedingCell(Vector3 p)=>new((int)p.X/8,(int)p.Y/8,(int)p.Z/8);
    private double _breedTick;
    private void Breed()
    {
        int cap=0;foreach(int target in _targets)cap+=target;cap=Math.Min(MaximumMobs,Math.Max(32,cap*2));
        if(_mobs.Count+_pending.Count>=cap)return;
        for(int i=0;i<_mobs.Count;i++)
        {
            PassiveMob a=_mobs[i];if(a.Baby||a.LoveSeconds<=0)continue;PassiveMob b=Partner(a);
            if(b==null || Vector3.DistanceSquared(a.Position,b.Position)>2.25f)continue;
            Vector3 p=(a.Position+b.Position)*.5f;BoundingBox box=PassiveMob.BoundsAt(a.Species,p);
            if(_world.IntersectsSolid(box)||Water.Intersects(_world,box)||Lava.Intersects(_world,box))continue;
            a.Parent();b.Parent();
            if((WinterOutdoors(a)||WinterOutdoors(b)) && _random.NextDouble()>=SeasonManager.WinterBreedingChance)continue;
            AddSaved(new(a.Species,p,0,a.Definition.MaximumHealth,BabySeconds:900+_random.NextDouble()*1800,Bred:true));
            if(_mobs.Count+_pending.Count>=cap)break;
        }
    }
    internal static bool BreedingFood(MobSpecies species,ItemId item) => species switch
    {
        MobSpecies.Cow or MobSpecies.Sheep or MobSpecies.MountainGoat => item==Items.Wheat,
        MobSpecies.Deer => item==Items.Wheat || item==Items.Apple,
        MobSpecies.Pig => item==Items.Carrot || item==Items.Potato,
        MobSpecies.Rabbit => item==Items.Carrot,
        MobSpecies.Chicken => item==Items.WheatSeeds,
        _ => false
    };
    internal static bool IsBreedingFood(ItemId item) =>
        item==Items.Wheat || item==Items.Apple || item==Items.Carrot || item==Items.Potato || item==Items.WheatSeeds;

    public bool Feed(PassiveMob mob,Inventory inventory)
    {
        if(mob==null||!_mobs.Contains(mob)||mob.Baby||mob.IsDead||mob.LoveSeconds>0||mob.BreedCooldown>0||!BreedingFood(mob.Species,inventory.Selected.Item))return false;
        if(WinterOutdoors(mob) && _random.NextDouble()>=SeasonManager.WinterFeedChance){mob.RefuseFood();return false;}
        mob.Feed();_breedingActive=true;inventory.ConsumeSelected();_world.Sounds?.At(SoundKind.Feed,mob.Position);return true;
    }
    private bool WinterOutdoors(PassiveMob mob) =>
        _world.Seasons.Winter && _world.Shelters.At(_world.GlobalCell(mob.Position+Vector3.Up*.1f))==ShelterKind.Outdoors;
}
