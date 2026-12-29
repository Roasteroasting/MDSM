using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;
using MDSM.Inventories;
using MDSM.Core;
using MDSM.Audio;

namespace MDSM.Gameplay;

public sealed partial class Player
{
    public const float BodyHeight = 1.8f;
    public const float HalfWidth = 0.3f;
    public const int MaximumHealth = 20;
    public const float StandingEyeHeight = 1.62f;
    public const float CrouchingEyeHeight = 1.50f;
    // Exact Beta 1.7.3 seated eye height in a boat: boat.posY (minY+0.3) + getMountedYOffset (-0.3) + player.getYOffset (1.62-0.50) = minY + 1.12.
    public const float SeatedEyeHeight = 1.12f;
    public const float MoveSpeed = 4.3f;
    internal const float SprintMultiplier = 1.3f;
    internal const float DesertBootsMultiplier = 1.65f;
    public const float CreativeFlightBoostMultiplier = 3f;
    public const float Gravity = 28f;
    public const float JumpSpeed = 8.4f;
    public const float TerminalVelocity = 60f;
    public const float StepHeight = .6f;
    public GameSettings Settings { get; set; } = new();
    internal SoundEvents Sounds { get; set; }
    public bool Creative => Settings.GameMode == GameMode.Creative;
    private bool _flightEnabled = true;
    public bool Noclip { get; set; }
    public float SpeedMultiplier { get; private set; } = 1f;
    public bool HasCustomSpeed => MathF.Abs(SpeedMultiplier - 1f) > 1e-5f;
    public void SetSpeedMultiplier(float multiplier)
    {
        if (!float.IsFinite(multiplier) || multiplier <= 0f)
            throw new ArgumentOutOfRangeException(nameof(multiplier), "Speed multiplier must be a positive finite number.");
        SpeedMultiplier = MathF.Abs(multiplier - 1f) <= 1e-5f ? 1f : multiplier;
    }
    public bool Flying => (Creative || Noclip) && _flightEnabled;
    private bool _bootSprintEnabled = true;
    private bool _desertBoostAirborne;
    internal bool WearingRunningBoots => _equipment?.Equipped((int)ArmorSlot.Boots).Item == Items.RunningBoots;
    internal bool WearingFurBoots => _equipment?.Equipped((int)ArmorSlot.Boots).Item == WildlifeContent.FurBoots;
    internal bool WearingDesertBoots => _equipment?.Equipped((int)ArmorSlot.Boots).Item == WildlifeContent.DesertBoots;
    internal float GoatHornCooldown { get; set; }
    internal bool BootSprintActive => WearingRunningBoots && _bootSprintEnabled && !Flying;
    internal void ToggleBootSprint()
    {
        if (WearingRunningBoots && !Flying) _bootSprintEnabled = !_bootSprintEnabled;
    }
    internal void SetFlightEnabled(bool enabled)
    { if (_flightEnabled == enabled) return; _flightEnabled = enabled; StopMovement(); Breath.Reset(); }
    public BreathMeter Breath { get; } = new();
    public BurningStatus Burning { get; } = new();
    private bool _wasCreative, _canStep;
    private float _verticalSpeed;
    private Vector3 _horizontalSpeed;
    private float _fluidTickRemaining;
    private bool _latchedInWater;
    private bool _wasTouchingWater;
    private const float BetaTickSeconds = 0.05f;
    public bool InWater { get; private set; }
    public bool InLava { get; private set; }
    public bool InBoat { get; internal set; }
    internal Vector3 Velocity => new(_horizontalSpeed.X, _verticalSpeed, _horizontalSpeed.Z);
    private readonly FallTracker _fall = new();
    private double _health;
    private readonly Inventory _equipment;
    public Inventory Equipment => _equipment;
    private double _invulnerable, _lavaSeconds;
    public bool IsInvulnerable => _invulnerable > 0;
    public float HurtSeconds { get; private set; }
    public double HealthValue => _health;
    public int Health => (int)Math.Ceiling(_health);
    public bool IsDead => Health == 0;
    public bool Crouching { get; private set; }

    // Position is the center of the player's feet.
    private FramedPosition _pose;
    public Vector3 Position { get => _pose.Local; private set => _pose.Local = value; }
    public MDSM.Worlds.Streaming.WorldPosition AbsolutePosition => _pose.Absolute;
    internal void Bind(World world) => _pose.Bind(world);
    internal void SetAbsolute(MDSM.Worlds.Streaming.WorldPosition position) { _pose.SetAbsolute(position); StopMovement(); Breath.Reset(); }
    internal void SetRemotePose(MDSM.Worlds.Streaming.WorldPosition position, bool crouching) { _pose.SetAbsolute(position); Crouching = crouching; }
    internal void TickInvulnerability(double elapsed)
    {
        if (double.IsFinite(elapsed) && elapsed > 0)
        {
            _invulnerable = Math.Max(0, _invulnerable - elapsed);
            HurtSeconds = Math.Max(0, HurtSeconds - (float)elapsed);
        }
    }
    public Vector3 EyePosition => Position + new Vector3(0, InBoat ? SeatedEyeHeight : Crouching ? CrouchingEyeHeight : StandingEyeHeight, 0);
    public bool Grounded { get; private set; }
    public BoundingBox Bounds => BoundsAt(Position);

    public Player(Vector3 spawn, int health = MaximumHealth, Inventory equipment = null)
    {
        if (health < 0 || health > MaximumHealth) throw new ArgumentOutOfRangeException(nameof(health));
        Position = spawn; _health = health; _equipment = equipment; _fall.Reset(spawn.Y);
    }

    public void ApplyDamage(int amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        TakeDamage(amount, false);
    }

    public bool TakeDamage(double amount, bool invulnerability = true, bool bypassArmor = false, double invulnerabilitySeconds = 0.5)
    {
        if (!double.IsFinite(amount) || amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        if (Creative || amount == 0 || IsDead || (invulnerability && _invulnerable > 0)) return false;
        if (!bypassArmor) amount *= Settings.DamageMultiplier;
        int armorPoints = _equipment?.ArmorPoints ?? 0;
        double reduction = bypassArmor ? 0 : armorPoints <= 26
            ? armorPoints * .03
            : Math.Min(.92, .78 + (armorPoints - 26) * .01);
        _health = Math.Max(0, _health - amount * (1 - reduction)); if (!bypassArmor) _equipment?.WearArmor();
        HurtSeconds = 0.25f;
        Sounds?.Local(IsDead ? SoundKind.PlayerDeath : SoundKind.PlayerHurt);
        if (invulnerability) _invulnerable = Math.Max(0, invulnerabilitySeconds); if (IsDead) StopMovement(); return true;
    }

    internal bool ApplyKnockbackHit(World world, Vector3 direction, double invulnerabilitySeconds = 0.5)
    {
        if (Creative || IsDead || _invulnerable > 0) return false;
        HurtSeconds = 0.25f;
        _invulnerable = Math.Max(0, invulnerabilitySeconds);
        Sounds?.Local(SoundKind.PlayerHurt);
        ApplyProjectileKnockback(world, direction, 0.45f, 3.2f);
        return true;
    }

    internal void ApplyProjectileKnockback(World world, Vector3 direction, float horizontalDistance = 0.4f, float liftSpeed = 2.8f)
    {
        if (Creative || IsDead || InBoat || world == null) return;
        Bind(world);
        Vector3 push = new(direction.X, 0, direction.Z);
        if (push.LengthSquared() > 0.0001f)
        {
            push.Normalize();
            MoveAxis(world, push.X * horizontalDistance, 0);
            MoveAxis(world, push.Z * horizontalDistance, 2);
        }
        _verticalSpeed = MathF.Max(_verticalSpeed, liftSpeed);
    }

    internal void RestoreFraction(double health)
    { if (!double.IsFinite(health) || health < 0 || health > 20) throw new ArgumentException("Invalid fractional health."); _health = health; }

    internal bool Kill()
    {
        if (IsDead) return false;
        _health = 0;
        StopMovement();
        Sounds?.Local(SoundKind.PlayerDeath);
        return true;
    }

    public void RestoreHealth(int amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        _health += Math.Min(MaximumHealth - _health, amount);
    }

    public void StopMovement()
    {
        _verticalSpeed = 0; _horizontalSpeed = Vector3.Zero; _fluidTickRemaining = 0; _latchedInWater = false; InWater = false; InLava = false; Grounded = false; Crouching = false; _canStep = false; _fall.Reset(Position.Y);
    }

    internal void SetBoatPose(World world, Vector3 feetPosition)
    {
        Bind(world);
        Position = feetPosition;
        _verticalSpeed = 0;
        _horizontalSpeed = Vector3.Zero;
        _desertBoostAirborne = false;
        _fluidTickRemaining = 0;
        _latchedInWater = false;
        Grounded = false;
        Crouching = false;
        InWater = false;
        InLava = false;
        _fall.Reset(Position.Y);
    }

    public void StopCrouching() => Crouching = false;

    internal void Teleport(Vector3 destination)
    { Position = destination; StopMovement(); Breath.Reset(); }

    public void Respawn(World world)
    {
        Burning.Reset();
        _health = MaximumHealth; _invulnerable = _lavaSeconds = 0; Breath.Reset();
        MoveToSpawn(world);
    }

    private void MoveToSpawn(World world)
    {
        if (world.IsInfinite)
        {
            var abs = world.InfiniteSpawn;
            Point3 spawnCell = World.GlobalCell(abs);
            if (world.IsLoaded(spawnCell))
            {
                using (world.TemporaryOrigin(spawnCell))
                {
                    Vector3 local = world.LocalPosition(abs);
                    while (local.Y < world.MaxY && world.IntersectsSolid(BoundsAt(local)))
                        local.Y++;
                    abs = new MDSM.Worlds.Streaming.WorldPosition(abs.X, local.Y, abs.Z);
                }
            }
            _pose.SetAbsolute(abs);
            StopMovement();
            return;
        }
        Vector3 spawn = world.Spawn;
        while (spawn.Y < world.MaxY && world.IntersectsSolid(BoundsAt(spawn)))
            spawn.Y++;
        Position = spawn;
        StopMovement();
    }

    private static BoundingBox BoundsAt(Vector3 feet) => new(
        feet + new Vector3(-HalfWidth, 0, -HalfWidth),
        feet + new Vector3(HalfWidth, BodyHeight, HalfWidth));
}
