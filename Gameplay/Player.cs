using System;
using Microsoft.Xna.Framework;

using MDSM.Worlds;
using MDSM.Inventories;
using MDSM.Core;
using MDSM.Audio;

namespace MDSM.Gameplay;

public sealed class Player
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
    public const float CreativeFlightBoostMultiplier = 3f;
    public const float Gravity = 28f;
    public const float JumpSpeed = 8.4f;
    public const float TerminalVelocity = 60f;
    public const float StepHeight = .6f;
    public GameSettings Settings { get; set; } = new();
    internal SoundEvents Sounds { get; set; }
    public bool Creative => Settings.GameMode == GameMode.Creative;
    private bool _flightEnabled=true;
    public bool Flying=>Creative&&_flightEnabled;
    private bool _bootSprintEnabled=true;
    internal bool WearingRunningBoots => _equipment?.Equipped((int)ArmorSlot.Boots).Item==Items.RunningBoots;
    internal bool WearingFurBoots => _equipment?.Equipped((int)ArmorSlot.Boots).Item==WildlifeContent.FurBoots;
    internal bool WearingDesertBoots => _equipment?.Equipped((int)ArmorSlot.Boots).Item==WildlifeContent.DesertBoots;
    internal float GoatHornCooldown { get; set; }
    internal bool BootSprintActive => WearingRunningBoots && _bootSprintEnabled && !Flying;
    internal void ToggleBootSprint()
    {
        if (WearingRunningBoots && !Flying) _bootSprintEnabled=!_bootSprintEnabled;
    }
    internal void SetFlightEnabled(bool enabled)
    {if(_flightEnabled==enabled)return;_flightEnabled=enabled;StopMovement();Breath.Reset();}
    public BreathMeter Breath { get; } = new();
    public BurningStatus Burning {get;}=new();
    private bool _wasCreative, _canStep;
    private float _verticalSpeed;
    private Vector3 _horizontalSpeed;
    private float _fluidTickRemaining;
    private bool _latchedInWater;
    private const float BetaTickSeconds = 0.05f;
    public bool InWater { get; private set; }
    public bool InLava { get; private set; }
    public bool InBoat { get; internal set; }
    internal Vector3 Velocity => new(_horizontalSpeed.X, _verticalSpeed, _horizontalSpeed.Z);
    private readonly FallTracker _fall = new();
    private double _health;
    private readonly Inventory _equipment;
    private double _invulnerable,_lavaSeconds;
    public float HurtSeconds { get; private set; }
    public double HealthValue=>_health;
    public int Health => (int)Math.Ceiling(_health);
    public bool IsDead => Health == 0;
    public bool Crouching { get; private set; }

    // Position is the center of the player's feet.
    private FramedPosition _pose;
    public Vector3 Position {get=>_pose.Local;private set=>_pose.Local=value;}
    public MDSM.Worlds.Streaming.WorldPosition AbsolutePosition=>_pose.Absolute;
    internal void Bind(World world)=>_pose.Bind(world);
    internal void SetAbsolute(MDSM.Worlds.Streaming.WorldPosition position){_pose.SetAbsolute(position);StopMovement();Breath.Reset();}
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

    public Player(Vector3 spawn, int health = MaximumHealth,Inventory equipment=null)
    {
        if (health < 0 || health > MaximumHealth) throw new ArgumentOutOfRangeException(nameof(health));
        Position = spawn; _health = health;_equipment=equipment; _fall.Reset(spawn.Y);
    }

    public void ApplyDamage(int amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        TakeDamage(amount,false);
    }
    public bool TakeDamage(double amount,bool invulnerability=true,bool bypassArmor=false,double invulnerabilitySeconds=0.5)
    {
        if(!double.IsFinite(amount)||amount<0)throw new ArgumentOutOfRangeException(nameof(amount));
        if(Creative || amount==0 || IsDead || invulnerability && _invulnerable>0)return false;
        if (!bypassArmor) amount *= Settings.DamageMultiplier;
        double reduction=bypassArmor?0:Math.Min(26,_equipment?.ArmorPoints??0)*.03;
        _health=Math.Max(0,_health-amount*(1-reduction));if(!bypassArmor)_equipment?.WearArmor();
        HurtSeconds = 0.25f;
        Sounds?.Local(IsDead?SoundKind.PlayerDeath:SoundKind.PlayerHurt);
        if(invulnerability)_invulnerable=Math.Max(0,invulnerabilitySeconds);if(IsDead)StopMovement();return true;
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
    {if(!double.IsFinite(health)||health<0||health>20)throw new ArgumentException("Invalid fractional health.");_health=health;}
    // An explicit command death bypasses damage, difficulty, armor and Creative
    // immunity without changing those ordinary gameplay rules or wearing armor.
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
        _verticalSpeed = 0; _horizontalSpeed=Vector3.Zero; _fluidTickRemaining=0; _latchedInWater=false; InWater=false; InLava=false; Grounded = false; Crouching = false; _canStep=false; _fall.Reset(Position.Y);
    }
    internal void SetBoatPose(World world, Vector3 feetPosition)
    {
        Bind(world);
        Position = feetPosition;
        _verticalSpeed = 0;
        _horizontalSpeed = Vector3.Zero;
        _fluidTickRemaining = 0;
        _latchedInWater = false;
        Grounded = false;
        Crouching = false;
        InWater = false;
        InLava = false;
        _fall.Reset(Position.Y);
    }
    internal void PushHorizontal(World world, float dx, float dz)
    {
        if (IsDead || InBoat || Flying || !float.IsFinite(dx) || !float.IsFinite(dz)) return;
        Bind(world);
        bool protectEdge = Crouching && Grounded && HasSupport(world, Position);
        if (dx != 0f)
        {
            Vector3 before = Position;
            MoveAxis(world, dx, 0);
            if (protectEdge && !HasSupport(world, Position)) Position = before;
        }
        if (dz != 0f)
        {
            Vector3 before = Position;
            MoveAxis(world, dz, 2);
            if (protectEdge && !HasSupport(world, Position)) Position = before;
        }
    }
    public void ResolveMobCollisions(World world, MDSM.Entities.PassiveMobPopulation passives, MDSM.Entities.HostilePopulation hostiles, float dt)
    {
        if (world == null || IsDead || InBoat || Flying || !float.IsFinite(dt) || dt <= 0f) return;
        Bind(world);
        float blend = MathF.Min(1f, dt * 18f);
        if (passives != null)
        {
            var list = passives.Entities;
            for (int i = 0; i < list.Count; i++)
                PushAgainstMob(world, list[i], blend);
        }
        if (hostiles != null)
        {
            var list = hostiles.Entities;
            for (int i = 0; i < list.Count; i++)
                PushAgainstMob(world, list[i], blend);
        }
    }
    private void PushAgainstMob(World world, MDSM.Entities.PassiveMob mob, float blend)
    {
        if (mob == null || mob.IsDead) return;
        var playerAbs = AbsolutePosition;
        var mobAbs = mob.AbsolutePosition;
        double mobHeight = mob.EffectiveHeight;
        if (playerAbs.Y >= mobAbs.Y + mobHeight || mobAbs.Y >= playerAbs.Y + BodyHeight) return;
        double dx = playerAbs.X - mobAbs.X;
        double dz = playerAbs.Z - mobAbs.Z;
        double minDist = HalfWidth + mob.EffectiveHalfWidth;
        double distSq = dx * dx + dz * dz;
        if (distSq >= minDist * minDist) return;

        double nx, nz, penetration;
        if (distSq > 0.000001)
        {
            double dist = Math.Sqrt(distSq);
            nx = dx / dist;
            nz = dz / dist;
            penetration = minDist - dist;
        }
        else
        {
            nx = 1.0;
            nz = 0.0;
            penetration = minDist * 0.5;
        }
        float push = MathF.Min((float)penetration, 0.35f) * blend;
        float playerShare = mob.Species == MDSM.Entities.MobSpecies.Cow ? 0.5f : 0.4f;
        float mobShare = 1f - playerShare;
        PushHorizontal(world, (float)nx * push * playerShare, (float)nz * push * playerShare);
        using var _ = world.TemporaryOrigin(mobAbs);
        mob.PushHorizontal(world, -(float)nx * push * mobShare, -(float)nz * push * mobShare);
    }
    public void StopCrouching() => Crouching = false;

    public void Update(World world, Vector3 movement, bool jump, float elapsedSeconds, bool crouch = false, bool swimUp = false, bool fastFlight = false)
    {
        Bind(world);
        if (IsDead || !float.IsFinite(elapsedSeconds) || elapsedSeconds <= 0)
            return;

        Crouching = crouch;
        float dt = MathF.Min(elapsedSeconds, 0.1f);
        if (_wasCreative != Creative) { StopMovement(); Breath.Reset();if(!Creative)_flightEnabled=true; _wasCreative = Creative; }
        // Doors, settling blocks and restored saves can change collision beneath a
        // stationary body. Resolve that overlap before directional motion, including
        // gravity-free flight. A directional sweep must start outside solid geometry.
        if (!ResolvePenetration(world)) return;
        if (Flying)
        {
            Crouching = false;
            movement.Y = 0; if (movement.LengthSquared() > 1) movement.Normalize();
            float flightSpeed = MoveSpeed * (fastFlight ? CreativeFlightBoostMultiplier : 1);
            Vector3 flight = (movement + Vector3.Up * ((swimUp || jump ? 1 : 0) - (crouch ? 1 : 0))) * flightSpeed * dt;
            int flightSteps = Math.Max(1, (int)MathF.Ceiling(flight.Length() / .2f));
            for (int i = 0; i < flightSteps; i++)
            { MoveAxis(world, flight.X / flightSteps, 0); MoveAxis(world, flight.Z / flightSteps, 2); MoveAxis(world, flight.Y / flightSteps, 1); }
            Grounded = false; _fall.Reset(Position.Y); Breath.Reset(); return;
        }
        _invulnerable=Math.Max(0,_invulnerable-elapsedSeconds);
        HurtSeconds=Math.Max(0,HurtSeconds-elapsedSeconds);
        if (!world.IsRemote)
        {
            Breath.Update(this, world, elapsedSeconds);
            if(Lava.Intersects(world,Bounds))
            { _lavaSeconds+=elapsedSeconds;if(_lavaSeconds>=1){_lavaSeconds%=1;TakeDamage(2);} }
            else _lavaSeconds=0;
        }
        movement.Y = 0;
        if (movement.LengthSquared() > 1)
            movement.Normalize();

        // Substep near/in water at 120 Hz so Beta 1.7.3 surface bobbing and shore hops
        // remain consistent across 30/60/120/144/360 Hz callers without artificial stroke states.
        bool nearFluid = Water.Intersects(world, Bounds) || Lava.Intersects(world, Bounds);
        int substeps = nearFluid ? Math.Max(1, (int)MathF.Ceiling(dt * 120f - 0.0001f)) : 1;
        float subDt = dt / substeps;
        bool jumpEdge = jump;
        for (int sub = 0; sub < substeps; sub++)
        {
            StepMotion(world, movement, jumpEdge, subDt, swimUp || jump);
            jumpEdge = false;
        }

        if (!world.IsRemote && !IsDead && Position.Y < -16)
            MoveToSpawn(world); // Existing void recovery grants no healing or new damage type.
    }

    private void StepMotion(World world, Vector3 movement, bool jump, float dt, bool swimUp)
    {
        bool bodyInWater = Water.BodyIntersects(world, Bounds, out Vector3 current);
        // Beta 1.7.3 evaluates isInWater() on a steady 20 Hz (0.05 s) tick clock.
        // Sampling surface crossings on that fixed 0.05 s clock reproduces Beta's exact
        // natural bobbing identically at 30/60/120/144/360 Hz while keeping fall entry instant.
        bool inWater;
        if (!swimUp || _verticalSpeed < -2.5f || (!bodyInWater && !Water.Intersects(world, Bounds)))
        {
            inWater = bodyInWater;
            _latchedInWater = inWater;
            _fluidTickRemaining = 0;
        }
        else
        {
            _fluidTickRemaining += dt;
            if (_fluidTickRemaining >= BetaTickSeconds)
            {
                _fluidTickRemaining %= BetaTickSeconds;
                _latchedInWater = bodyInWater;
            }
            inWater = _latchedInWater;
        }
        bool inLava = !inWater && Lava.BodyIntersects(world, Bounds);
        bool touchingWater = inWater || bodyInWater || Water.Intersects(world, Bounds);
        InWater = inWater;
        InLava = inLava;

        bool jumping = jump && Grounded && !inWater && !inLava;
        bool protectEdge = Crouching && Grounded && !jumping && !inWater && !inLava && HasSupport(world, Position);
        if (jumping)
        {
            _verticalSpeed = JumpSpeed;
            Sounds?.Local(SoundKind.Jump);
        }

        Vector3 displacement;
        if (inWater || inLava)
        {
            // Authentic Minecraft Beta 1.7.3 fluid physics converted to continuous exponential form:
            // Water: drag 0.8/tick (k = -20*ln(0.8)), move thrust 0.02/tick -> 2.0 b/s,
            //        current 0.014/tick -> 1.4 b/s, gravity -0.02/tick -> -2.0 b/s,
            //        hold Space +0.04/tick -> +2.0 b/s net climb.
            // Lava:  drag 0.5/tick (k = -20*ln(0.5)), move thrust 0.02/tick -> 0.8 b/s,
            //        gravity -0.02/tick -> -0.8 b/s, hold Space +0.04/tick -> +0.8 b/s net climb.
            _fall.Reset(Position.Y);
            float drag = inWater ? Water.DragRate : Lava.DragRate;
            float maxSwim = inWater ? 2.0f : 0.8f;
            float sneakScale = Crouching ? 0.3f : 1.0f;
            Vector3 horizTarget = movement * (maxSwim * sneakScale);
            if (inWater) horizTarget += new Vector3(current.X, 0, current.Z) * Water.CurrentSpeed;
            float vertTarget = (swimUp ? maxSwim : -maxSwim) + (inWater ? current.Y * Water.CurrentSpeed : 0f);

            float decay = MathF.Exp(-drag * dt);
            float invDrag = (1f - decay) / drag;
            Vector3 horizDisp = horizTarget * dt + (_horizontalSpeed - horizTarget) * invDrag;
            float vertDisp = vertTarget * dt + (_verticalSpeed - vertTarget) * invDrag;
            _horizontalSpeed = horizTarget + (_horizontalSpeed - horizTarget) * decay;
            _verticalSpeed = vertTarget + (_verticalSpeed - vertTarget) * decay;
            displacement = new Vector3(horizDisp.X, vertDisp, horizDisp.Z);
        }
        else
        {
            if (touchingWater) _fall.Reset(Position.Y);
            else _fall.Observe(Position.Y);

            // Air / dry ground movement (with gentle air control at the crest of a water-surface bob).
            float nextVertical = MathF.Max(_verticalSpeed - Gravity * dt, -TerminalVelocity);
            float vertDisp = 0.5f * (_verticalSpeed + nextVertical) * dt;
            _verticalSpeed = nextVertical;

            bool sprinting = BootSprintActive && !touchingWater && !Crouching;
            bool onIce = Grounded && OnIce(world, Position);
            bool onSand = Grounded && OnSand(world, Position);
            float speed = sprinting ? MoveSpeed * SprintMultiplier : MoveSpeed;
            if (onSand && WearingDesertBoots) speed *= 1.12f;
            float surfaceCap = touchingWater && !Grounded ? 2.0f : speed;
            Vector3 target = movement * surfaceCap * (Crouching ? 0.35f : 1f);
            float iceDecay = WearingFurBoots ? 12f : 2.2f;
            float iceAccel = WearingFurBoots ? 36f : 11.5f;
            if (sprinting && jumping && movement != Vector3.Zero && !onIce) _horizontalSpeed = target;
            else if (movement.LengthSquared() == 0) _horizontalSpeed *= MathF.Exp(-(Grounded ? (onIce ? iceDecay : 24f) : touchingWater ? 4.46f : 2f) * dt);
            else
            {
                Vector3 change = target - _horizontalSpeed;
                float acceleration = (Grounded ? (onIce ? iceAccel : 60f) : touchingWater ? 8.9f : 12f) * dt;
                _horizontalSpeed += change.LengthSquared() <= acceleration * acceleration ? change : Vector3.Normalize(change) * acceleration;
            }
            displacement = new Vector3(_horizontalSpeed.X * dt, vertDisp, _horizontalSpeed.Z * dt);
        }

        // Each step is narrower than a block, so fast falls cannot tunnel through terrain.
        int steps = Math.Max(1, (int)MathF.Ceiling(displacement.Length() / 0.2f));
        Vector3 step = displacement / steps;
        _canStep = Grounded && !jumping && !inWater && !inLava;
        Grounded = false;
        bool collidedHorizontally = false;
        for (int i = 0; i < steps; i++)
        {
            if (MoveAxis(world, protectEdge ? SupportedMovement(world, step.X, 0) : step.X, 0)) { _horizontalSpeed.X = 0; collidedHorizontally = true; }
            if (MoveAxis(world, protectEdge ? SupportedMovement(world, step.Z, 2) : step.Z, 2)) { _horizontalSpeed.Z = 0; collidedHorizontally = true; }
            if (MoveAxis(world, step.Y, 1))
            {
                if (step.Y < 0)
                    Grounded = true;
                _verticalSpeed = 0;
                step.Y = 0;
            }
            if (!touchingWater) _fall.Observe(Position.Y);
        }

        // Beta 1.7.3 EntityLiving shoreline auto-hop: when colliding horizontally in water/lava
        // and the offset (+0.6 Y) is clear of solids and liquids, apply 0.3 b/tick (6.0 b/s) lift.
        if (collidedHorizontally && (inWater || inLava || (touchingWater && swimUp)) && movement.LengthSquared() > 0)
        {
            Vector3 probeDir = Vector3.Normalize(new Vector3(movement.X, 0, movement.Z));
            BoundingBox probeBox = BoundsAt(Position + probeDir * 0.15f + new Vector3(0, 0.6f, 0));
            if (!world.IntersectsSolid(probeBox) && !Water.Intersects(world, probeBox) && !Lava.Intersects(world, probeBox))
                _verticalSpeed = MathF.Max(_verticalSpeed, 6.0f);
        }

        bool wetAfter = inWater || Water.Intersects(world, Bounds);
        if (wetAfter) _fall.Reset(Position.Y);
        else if (Grounded)
        {
            int fallDamage = _fall.Land(Position.Y);
            if (!world.IsRemote) TakeDamage(fallDamage);
        }
    }

    private static bool HasSupport(World world, Vector3 feet) => world.IntersectsSolid(new BoundingBox(
        feet + new Vector3(-HalfWidth + 0.001f, -0.05f, -HalfWidth + 0.001f),
        feet + new Vector3(HalfWidth - 0.001f, 0, HalfWidth - 0.001f)));

    private float SupportedMovement(World world, float amount, int axis)
    {
        if (amount == 0) return 0;
        Vector3 direction = axis == 0 ? Vector3.UnitX : Vector3.UnitZ;
        if (HasSupport(world, Position + direction * amount)) return amount;
        float low = 0, high = 1;
        for (int i = 0; i < 12; i++)
        {
            float middle = (low + high) * 0.5f;
            if (HasSupport(world, Position + direction * (amount * middle))) low = middle;
            else high = middle;
        }
        return amount * low;
    }

    private bool MoveAxis(World world, float amount, int axis)
    {
        if (amount == 0)
            return false;

        Vector3 next = Position;
        if (axis == 0) next.X = Math.Clamp(next.X + amount, world.LocalMinX + HalfWidth, world.LocalMaxX - HalfWidth);
        else if (axis == 1) next.Y = Flying ? Math.Clamp(next.Y + amount, 0f, 1_000_000f) : MathF.Min(1_000_000f, next.Y + amount);
        else next.Z = Math.Clamp(next.Z + amount, world.LocalMinZ + HalfWidth, world.LocalMaxZ - HalfWidth);

        BoundingBox bounds = BoundsAt(next);
        Span<BoundingBox> boxes=stackalloc BoundingBox[9];
        bool collided = false;
        for (int x = Math.Max(world.LocalMinX, (int)MathF.Floor(bounds.Min.X)); x <= Math.Min(world.LocalMaxX - 1, (int)MathF.Floor(bounds.Max.X)); x++)
        for (int y = Math.Max(0, (int)MathF.Floor(bounds.Min.Y)-1); y <= Math.Min(World.Height - 1, (int)MathF.Floor(bounds.Max.Y)); y++)
        for (int z = Math.Max(world.LocalMinZ, (int)MathF.Floor(bounds.Min.Z)); z <= Math.Min(world.LocalMaxZ - 1, (int)MathF.Floor(bounds.Max.Z)); z++)
        {
            int count=world.BlockBoxes(world.GlobalCell(x,y,z),boxes,true);for(int box=0;box<count;box++)
            {
            BoundingBox obstacle=boxes[box];if(!World.Overlaps(bounds,obstacle))continue;
            collided = true;
            // Clamp the moving axis to the nearest blocking face; retain motion on other axes.
            if (axis == 0) next.X = amount > 0 ? Math.Clamp(BeforeFace(obstacle.Min.X, HalfWidth), Position.X, next.X) : Math.Clamp(AfterFace(obstacle.Max.X, HalfWidth), next.X, Position.X);
            else if (axis == 1) next.Y = amount > 0 ? Math.Clamp(BeforeFace(obstacle.Min.Y, BodyHeight), Position.Y, next.Y) : Math.Clamp(obstacle.Max.Y, next.Y, Position.Y);
            else next.Z = amount > 0 ? Math.Clamp(BeforeFace(obstacle.Min.Z, HalfWidth), Position.Z, next.Z) : Math.Clamp(AfterFace(obstacle.Max.Z, HalfWidth), next.Z, Position.Z);
            bounds = BoundsAt(next);
            }
        }

        if (collided && axis != 1 && _canStep && TryStep(world, amount, axis)) return false;
        Position = next;
        return collided;
    }

    // Undoing the body offset can round the reconstructed bound back into the
    // block (especially at the negative edge of a rebased coordinate frame).
    private static float BeforeFace(float face,float offset)
    {
        float position=face-offset;
        return position+offset>face?MathF.BitDecrement(position):position;
    }
    private static float AfterFace(float face,float offset)
    {
        float position=face+offset;
        return position-offset<face?MathF.BitIncrement(position):position;
    }

    private bool ResolvePenetration(World world)
    {
        // Survival void recovery and mode changes can reach the flight boundary
        // from below. Apply those existing world limits before searching for an exit.
        if (!float.IsFinite(Position.X) || !float.IsFinite(Position.Y) || !float.IsFinite(Position.Z)) return false;
        Vector3 bounded = new(Math.Clamp(Position.X, world.LocalMinX + HalfWidth, world.LocalMaxX - HalfWidth),
            Flying ? MathF.Max(0, Position.Y) : Position.Y,
            Math.Clamp(Position.Z, world.LocalMinZ + HalfWidth, world.LocalMaxZ - HalfWidth));
        if (bounded != Position) { Position = bounded; StopMovement(); }
        if (!world.IntersectsSolid(Bounds)) return true;
        Vector3 best = Position;
        const float maximumPush = 1.25f;
        float shortest = maximumPush * maximumPush;
        Span<BoundingBox> boxes = stackalloc BoundingBox[9];
        // Search the six collision-face exits, refreshing the bounds after each
        // displacement. This handles intersecting obstacles without stale bounds or
        // oscillating minimum pushes. Work is local and explicitly bounded.
        for (int direction = 0; direction < 6; direction++)
        {
            int axis = direction / 2;
            bool positive = direction % 2 == 0;
            Vector3 candidate = Position;
            for (int pass = 0; pass < 16; pass++)
            {
                if (candidate.X < world.LocalMinX + HalfWidth || candidate.X > world.LocalMaxX - HalfWidth
                    || candidate.Z < world.LocalMinZ + HalfWidth || candidate.Z > world.LocalMaxZ - HalfWidth
                    || candidate.Y < 0 || (!Flying && candidate.Y > World.Height + 16)) break;
                float distance = Vector3.DistanceSquared(candidate, Position);
                if (distance >= shortest) break;
                BoundingBox bounds = BoundsAt(candidate);
                Vector3 next = candidate;
                bool overlap = false;
                for (int x = Math.Max(world.LocalMinX, (int)MathF.Floor(bounds.Min.X)); x <= Math.Min(world.LocalMaxX - 1, (int)MathF.Floor(bounds.Max.X)); x++)
                for (int y = Math.Max(0, (int)MathF.Floor(bounds.Min.Y) - 1); y <= Math.Min(World.Height - 1, (int)MathF.Floor(bounds.Max.Y)); y++)
                for (int z = Math.Max(world.LocalMinZ, (int)MathF.Floor(bounds.Min.Z)); z <= Math.Min(world.LocalMaxZ - 1, (int)MathF.Floor(bounds.Max.Z)); z++)
                {
                    int count = world.BlockBoxes(world.GlobalCell(x,y,z), boxes, true);
                    for (int i = 0; i < count; i++)
                    {
                        BoundingBox obstacle = boxes[i];
                        if (!World.Overlaps(bounds, obstacle)) continue;
                        overlap = true;
                        if (axis == 0) next.X = positive ? Math.Max(next.X, AfterFace(obstacle.Max.X, HalfWidth)) : Math.Min(next.X, BeforeFace(obstacle.Min.X, HalfWidth));
                        else if (axis == 1) next.Y = positive ? Math.Max(next.Y, obstacle.Max.Y) : Math.Min(next.Y, BeforeFace(obstacle.Min.Y, BodyHeight));
                        else next.Z = positive ? Math.Max(next.Z, AfterFace(obstacle.Max.Z, HalfWidth)) : Math.Min(next.Z, BeforeFace(obstacle.Min.Z, HalfWidth));
                    }
                }
                if (!overlap) { best = candidate; shortest = distance; break; }
                if (next == candidate) break;
                candidate = next;
            }
        }
        // If no bounded exit exists in an unusually deep solid volume, stay put
        // rather than letting directional collision corrections become noclip.
        if (best == Position) return false;
        Position = best;
        _verticalSpeed = 0; _horizontalSpeed = Vector3.Zero; Grounded = false; _canStep = false;
        _fall.Reset(Position.Y);
        return true;
    }

    private bool TryStep(World world, float amount, int axis)
    {
        Vector3 destination = Position + (axis == 0 ? Vector3.UnitX : Vector3.UnitZ) * amount;
        if (destination.X < world.LocalMinX + HalfWidth || destination.Z < world.LocalMinZ + HalfWidth || destination.X > world.LocalMaxX - HalfWidth || destination.Z > world.LocalMaxZ - HalfWidth) return false;
        BoundingBox bounds = BoundsAt(destination);
        Span<BoundingBox> boxes = stackalloc BoundingBox[9];
        float rise = 0;
        for (int x = (int)MathF.Floor(bounds.Min.X); x <= (int)MathF.Floor(bounds.Max.X); x++)
        for (int y = Math.Max(0, (int)MathF.Floor(Position.Y) - 1); y <= (int)MathF.Floor(bounds.Max.Y); y++)
        for (int z = (int)MathF.Floor(bounds.Min.Z); z <= (int)MathF.Floor(bounds.Max.Z); z++)
        {
            int count = world.BlockBoxes(world.GlobalCell(x,y,z), boxes, true);
            for (int i = 0; i < count; i++) if (World.Overlaps(bounds, boxes[i])) rise = Math.Max(rise, boxes[i].Max.Y - Position.Y);
        }
        if (rise <= 0 || rise > StepHeight + .0001f) return false;
        Vector3 raised = Position + Vector3.Up * rise;
        // Check the short upward sweep and raised destination, including headroom.
        for (float h = Math.Min(.05f, rise); h < rise; h += .05f)
            if (world.IntersectsSolid(BoundsAt(Position + Vector3.Up * h))) return false;
        destination.Y += rise;
        // A high-frequency step may reach the new surface by less than the crouch support inset.
        bool supported = world.IntersectsSolid(new BoundingBox(destination + new Vector3(-HalfWidth,-.05f,-HalfWidth),destination + new Vector3(HalfWidth,0,HalfWidth)));
        if (world.IntersectsSolid(BoundsAt(raised)) || world.IntersectsSolid(BoundsAt(destination)) || !supported) return false;
        Position = destination; _verticalSpeed = 0; _fall.Reset(Position.Y); return true;
    }

    internal void Teleport(Vector3 destination)
    {Position=destination;StopMovement();Breath.Reset();}

    public void Respawn(World world)
    {
        Burning.Reset();
        _health = MaximumHealth;_invulnerable=_lavaSeconds=0; Breath.Reset();
        MoveToSpawn(world);
    }

    private void MoveToSpawn(World world)
    {
        if(world.IsInfinite){_pose.SetAbsolute(world.InfiniteSpawn);StopMovement();return;}
        Vector3 spawn = world.Spawn;
        // Edits can obstruct the original spawn. Find clear space above the terrain.
        while (spawn.Y < World.Height && world.IntersectsSolid(BoundsAt(spawn)))
            spawn.Y++;
        Position = spawn;
        StopMovement();
    }

    private static bool OnIce(World world, Vector3 position)
    {
        int y = (int)MathF.Floor(position.Y - 0.08f);
        if (y < 0 || y >= World.Height) return false;
        const float eps = HalfWidth - 0.001f;
        return IceContent.IsIce(world.GetBlock((int)MathF.Floor(position.X), y, (int)MathF.Floor(position.Z)))
            || IceContent.IsIce(world.GetBlock((int)MathF.Floor(position.X - eps), y, (int)MathF.Floor(position.Z - eps)))
            || IceContent.IsIce(world.GetBlock((int)MathF.Floor(position.X + eps), y, (int)MathF.Floor(position.Z - eps)))
            || IceContent.IsIce(world.GetBlock((int)MathF.Floor(position.X - eps), y, (int)MathF.Floor(position.Z + eps)))
            || IceContent.IsIce(world.GetBlock((int)MathF.Floor(position.X + eps), y, (int)MathF.Floor(position.Z + eps)));
    }

    private static bool OnSand(World world, Vector3 position)
    {
        int y = (int)MathF.Floor(position.Y - 0.08f);
        if (y < 0 || y >= World.Height) return false;
        BlockType b = world.GetBlock((int)MathF.Floor(position.X), y, (int)MathF.Floor(position.Z));
        return b is BlockType.Sand or BlockType.Sandstone;
    }

    private static BoundingBox BoundsAt(Vector3 feet) => new(
        feet + new Vector3(-HalfWidth, 0, -HalfWidth),
        feet + new Vector3(HalfWidth, BodyHeight, HalfWidth));
}
