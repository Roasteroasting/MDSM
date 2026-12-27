using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using MDSM.Audio;
using MDSM.Core;
using MDSM.Inventories;
using MDSM.Worlds;

namespace MDSM.Entities;

public readonly record struct HostileSpawnSearch(int CandidateColumns, int FloorChecks, int Spawned,
    int OutsideWorld, int Distance, int NoFloor, int Blocked, int Fluid, int Torch, int Occupied);

public sealed partial class HostilePopulation
{
    public const int Maximum = 36, MaximumSpawnAttempts = 128;
    public const float MinimumSpawnDistance = 24, SpawnRadius = 64, ActiveRadius = 64, DespawnRadius = 128;
    public const double MinimumSpawnSeconds = 2, MaximumSpawnSeconds = 4;

    private enum SpawnRejection { None, OutsideWorld, Distance, NoFloor, Blocked, Fluid, Torch, Occupied }
    private readonly int[] _rejections = new int[8];

    private sealed class Brain
    {
        public double Attack, Look, Memory, AimClock, Jump;
        public bool Visible;
        public MDSM.Worlds.Streaming.WorldPosition LastSeen, OldAim, CurrentAim;
        public readonly MDSM.Worlds.Streaming.WorldPosition[] Waypoints = new MDSM.Worlds.Streaming.WorldPosition[32];
        public int WaypointCount, WaypointIndex;
        public double PathCooldown, StrafeTimer;
        public float StrafeSign = 1f;
        public Point3 LastGoalCell;
    }

    private readonly World _world;
    private readonly List<PassiveMob> _mobs = new();
    private readonly Dictionary<uint, PassiveMob> _byNetworkId = new();
    private readonly Dictionary<PassiveMob, Brain> _brains = new();
    private readonly MobPathfinder _pathfinder = new();
    private readonly Random _random;
    private double _spawn = 5;
    private int _spawnPlayerIndex;

    public IReadOnlyList<PassiveMob> Entities => _mobs;
    public int ActiveCount { get; private set; }
    public HostileSpawnSearch LastSpawnSearch { get; private set; }
    public double SpawnSecondsRemaining => Math.Max(0, _spawn);
    public int LastSpawnAttempts { get; private set; }

    public HostilePopulation(World world, MobState[] saved = null)
    {
        _world = world;
        _random = new(unchecked(world.Seed ^ 0x484f5354));
        if (saved == null) return;
        if (saved.Length > Maximum) throw new InvalidDataException("Too many hostile mobs.");
        foreach (var state in saved) { Validate(state, world); Add(state); }
    }

    public void ApplySettings(GameSettings settings)
    {
        if (settings.Difficulty == Difficulty.Peaceful)
        {
            for (int i = _mobs.Count - 1; i >= 0; i--)
            {
                PassiveMob mob = _mobs[i];
                if (mob.HasImmunity(MobImmunities.PeacefulClear)) continue;
                _brains.Remove(mob);
                if (mob.NetworkId != 0) _byNetworkId.Remove(mob.NetworkId);
                _mobs.RemoveAt(i);
            }
            ActiveCount = 0;
            _spawn = 5;
        }
        else if (settings.GameMode == GameMode.Creative)
        {
            foreach (Brain brain in _brains.Values) { brain.Memory = 0; brain.Visible = false; brain.Attack = 0; }
        }
    }

    private void Add(MobState state)
    {
        var mob = new PassiveMob(state, _random.Next());
        mob.Bind(_world);
        _mobs.Add(mob);
        var abs = mob.AbsolutePosition;
        _brains[mob] = new()
        {
            LastSeen = abs, OldAim = abs, CurrentAim = abs,
            StrafeSign = _random.Next(2) == 0 ? 1f : -1f,
            StrafeTimer = 2.0 + _random.NextDouble() * 1.5
        };
    }

    internal bool TrySummon(MobSpecies species, Vector3 feet)
    {
        if (species is < MobSpecies.Zombie or > MobSpecies.Spider || _mobs.Count >= Maximum) return false;
        Add(new(species, feet, 0, MobDefinitions.Get(species).MaximumHealth));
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

    internal void UpsertRemote(uint networkId, MobSpecies species, MDSM.Worlds.Streaming.WorldPosition position, float yaw,
        float walkPhase, bool walking, bool hurt, int health)
    {
        var existing = FindByNetworkId(networkId);
        if (existing != null)
        {
            existing.ApplyRemoteState(_world, position, yaw, walkPhase, walking, hurt, false, false, health);
            return;
        }
        if (_mobs.Count >= Maximum || species is < MobSpecies.Zombie or > MobSpecies.Spider) return;
        var def = MobDefinitions.Get(species);
        var mob = new PassiveMob(new MobState(species, _world.LocalPosition(position), yaw, Math.Clamp(health, 1, def.MaximumHealth)), unchecked((int)networkId));
        mob.NetworkId = networkId;
        mob.Bind(_world);
        mob.ApplyRemoteState(_world, position, yaw, walkPhase, walking, hurt, false, false, health, snap: true);
        _mobs.Add(mob);
        if (networkId != 0) _byNetworkId[networkId] = mob;
        _brains[mob] = new() { LastSeen = position, OldAim = position, CurrentAim = position, StrafeSign = _random.Next(2) == 0 ? 1f : -1f, StrafeTimer = 2.0 };
    }

    internal void TickRemoteInterpolation(float elapsed)
    {
        for (int i = 0; i < _mobs.Count; i++) _mobs[i].InterpolateRemote(elapsed);
    }

    internal bool RemoveRemote(uint networkId)
    {
        if (networkId != 0) _byNetworkId.Remove(networkId);
        for (int i = 0; i < _mobs.Count; i++)
            if (_mobs[i].NetworkId == networkId) { _brains.Remove(_mobs[i]); _mobs.RemoveAt(i); return true; }
        return false;
    }

    public bool Hit(PassiveMob mob, int damage, Vector3 attacker, DroppedItems drops, bool knockback = true)
    {
        if (mob == null || !_mobs.Contains(mob) || mob.IsDead || damage <= 0) return false;
        if (damage >= mob.Health && drops != null)
        {
            if (!drops.CanSpawn(3)) return false;
            Vector3 position = mob.Position + Vector3.Up * .3f;
            drops.Spawn(mob.Definition.Drop, _random.Next(1, 5), position);
            if (mob.Species == MobSpecies.Skeleton)
            {
                if (_random.NextDouble() < .25) drops.Spawn(Items.Arrow, _random.Next(1, 5), position);
                if (_random.NextDouble() < .05) drops.TrySpawn(new(Items.Bow, 1, 1 + (int)(_random.NextDouble() * _random.NextDouble() * 383)), position, .35f);
            }
        }
        mob.Damage(damage, mob.Position - attacker, knockback);
        _world.Sounds?.Mob(mob.IsDead ? SoundKind.MobDeath : SoundKind.MobHurt, mob);
        if (mob.IsDead)
        {
            _mobs.Remove(mob);
            _brains.Remove(mob);
            if (mob.NetworkId != 0) _byNetworkId.Remove(mob.NetworkId);
        }
        return true;
    }

    public MobState[] Capture()
    {
        var states = new MobState[_mobs.Count];
        for (int i = 0; i < states.Length; i++) states[i] = _mobs[i].CaptureState();
        return states;
    }

    public static void Validate(MobState state, World world)
    {
        if (state.Species is < MobSpecies.Zombie or > MobSpecies.Spider) throw new InvalidDataException("Invalid hostile species.");
        float half = MobDefinitions.Get(state.Species).HalfWidth;
        if (!float.IsFinite(state.Position.LengthSquared()) || !float.IsFinite(state.Yaw) || Math.Abs(state.Yaw) > MathHelper.Pi
            || state.Health < 1 || state.Health > MobDefinitions.Get(state.Species).MaximumHealth || state.Position.X < world.LocalMinX + half || state.Position.Z < world.LocalMinZ + half || state.Position.X > world.LocalMaxX - half || state.Position.Z > world.LocalMaxZ - half || state.Position.Y < world.MinY - 16 || state.Position.Y > world.MaxY + 16
            || state.BabySeconds != 0 || state.Sheared || state.WoolSeconds != 0 || state.LoveSeconds != 0 || state.BreedCooldown != 0 || state.Bred) throw new InvalidDataException("Invalid hostile mob.");
    }
}
