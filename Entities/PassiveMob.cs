using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;
using MDSM.Audio;
using MDSM.Gameplay;

namespace MDSM.Entities;

public enum BirdFlightState : byte { Ground = 0, Perched = 1, Flying = 2, FlutterGlide = 3 }

public sealed class PassiveMob
{
    private const float Gravity = 18, JumpSpeed = 6.5f;
    public MobSpecies Species { get; }
    public Guid Id { get; internal set; }
    public LeashState Leash {get;internal set;}
    internal uint LeashOwnerPeerId { get; set; }
    internal uint NetworkId { get; set; }
    public MobDefinition Definition { get; }
    private float HalfWidth => !Baby?Definition.HalfWidth:Species switch{MobSpecies.Cow=>.32f,MobSpecies.Chicken=>.2f,MobSpecies.Deer=>.28f,_=>.3f};
    private float Height => !Baby?Definition.Height:Species switch{MobSpecies.Pig=>.8f,MobSpecies.Cow=>1.2f,MobSpecies.Sheep=>.95f,MobSpecies.Deer=>1.05f,_=>.65f};
    internal float EffectiveHalfWidth => HalfWidth;
    internal float EffectiveHeight => Height;
    public bool IsPanicking => _panicSeconds > 0f;
    private static readonly float[] SafeAngleOffsets = { 0.61f, -0.61f, 1.22f, -1.22f, 1.83f, -1.83f, 2.44f, -2.44f, MathHelper.Pi };
    private static readonly float[] AwayAngleOffsets = { 1.13f, -1.13f, 2.18f, -2.18f, 2.62f, -2.62f, MathHelper.Pi };
    private static readonly float[] SteerDeflectOffsets = { 0.61f, -0.61f, 1.22f, -1.22f, 1.83f, -1.83f };
    private FramedPosition _pose;
    private MDSM.Worlds.Streaming.WorldPosition _remoteTarget;
    private float _remoteTargetYaw;
    private bool _remoteHasTarget;
    public Vector3 Position {get=>_pose.Local;private set=>_pose.Local=value;}
    public MDSM.Worlds.Streaming.WorldPosition AbsolutePosition=>_pose.Absolute;
    internal void Bind(World world)=>_pose.Bind(world);
    internal void SetAbsolute(MDSM.Worlds.Streaming.WorldPosition position){_pose.SetAbsolute(position);_cacheRevision=-1;}
    internal void FrameChanged()=>_cacheRevision=-1;
    public float Yaw { get; private set; }
    public int Health { get; private set; }
    public bool IsDead => Health == 0;
    public bool Grounded { get; private set; }
    public bool IsSwimming { get; private set; }
    public float LandingSquash { get; private set; }
    public float HopCrouch { get; private set; }
    private bool _wasGrounded;
    public bool Walking { get; private set; }
    public float WalkPhase { get; private set; }
    public float AnimTime { get; private set; }
    public float HeadYawOffset { get; private set; }
    public float HeadPitch { get; private set; }
    public float WalkBlend { get; private set; }
    public float AttackSwingProgress { get; private set; }
    internal const float AttackSwingDuration = 0.32f;
    private float _attackSwingSeconds;
    public float VelocityY => _velocity.Y;
    public uint AnimSeed => _soundSeed;
    public float HurtSeconds { get; private set; }
    public bool Sheared { get; private set; }
    public double WoolSeconds { get; private set; }
    public double BabySeconds { get; private set; }
    public double LoveSeconds { get; private set; }
    public double BreedCooldown { get; private set; }
    public bool Bred { get; }
    public BurningStatus Burning {get;}=new();
    public double EggSeconds {get;private set;}
    private bool _eggReady;
    private double _eggRetry;
    public byte SlimeColor { get; internal set; }
    public bool SlimeTamed { get; internal set; }
    public bool SlimeChilled { get; internal set; }
    public float SlimeSplitSeconds { get; internal set; }
    public const float SlimeSplitDuration = 3.2f;
    public string CustomName { get; internal set; }
    public byte HornsRemaining { get; internal set; } = 2;
    public byte CoatVariant { get; internal set; }
    public BirdFlightState FlightState { get; internal set; }
    public float WingFlapPhase { get; internal set; }
    public float FlightBank { get; internal set; }
    public bool OwlSleeping { get; internal set; }
    public float PeckTimer { get; internal set; }
    public float TailFlare { get; internal set; }
    public bool IsStalking { get; internal set; }
    private Vector3 _flightTarget;
    private float _flightStateTimer;
    private bool _hasFlightTarget;
    private float _rabbitHopTimer;
    private float _peckCooldown;
    private float _flareCooldown;
    private float _takeoffClimbSeconds;
    private bool _birdInitialized;
    public float AggroSeconds { get; internal set; }
    public float AttackCooldown { get; internal set; }
    public float CrowdSeconds { get; internal set; }
    public float ChargeWindupSeconds { get; internal set; }
    public float ChargeActiveSeconds { get; internal set; }
    public Vector3 ChargeDirection { get; internal set; }
    private float _hopPauseSeconds;
    private float _nextChargeCooldown = 6f;
    private float _nextPounceCooldown = 5f;
    public float HeadTilt { get; internal set; }
    public bool IsSlimeSplit => Species == MobSpecies.Slime && SlimeSplitSeconds > 0f;
    public bool IsAggro => AggroSeconds > 0f;
    public bool IsCharging => ChargeActiveSeconds > 0f;
    public bool IsChargeWindingUp => ChargeWindupSeconds > 0f;
    internal bool ReadyForRandomCharge => _nextChargeCooldown <= 0f;
    public bool EggReady => _eggReady;
    public bool Baby=>BabySeconds>0;
    public BoundingBox Bounds => new(Position+new Vector3(-HalfWidth,0,-HalfWidth),Position+new Vector3(HalfWidth,Height,HalfWidth));
    public BoundingBox RenderBounds
    {
        get
        {
            float radius=Baby?Species==MobSpecies.Cow?.75f:Species==MobSpecies.Chicken?.5f:.7f:Species switch{MobSpecies.Cow=>1.2f,MobSpecies.Pig=>1.05f,MobSpecies.Sheep=>1.0f,MobSpecies.Chicken=>.75f,MobSpecies.Spider=>1.25f,MobSpecies.GrizzlyBear=>1.45f,MobSpecies.Deer=>1.15f,MobSpecies.Wolf or MobSpecies.Coyote=>1.25f,MobSpecies.Slime=>IsSlimeSplit?1.35f:.9f,MobSpecies.Tiger=>1.55f,MobSpecies.Rabbit=>.65f,MobSpecies.Pheasant=>1.05f,MobSpecies.Turkey=>.95f,MobSpecies.Robin or MobSpecies.Cardinal or MobSpecies.BlueJay or MobSpecies.Goldfinch=>.55f,MobSpecies.Crow=>.75f,MobSpecies.Raven=>.95f,MobSpecies.Owl=>.80f,_=>1.05f};
            float height=Baby?Height+.15f:Species switch{MobSpecies.Chicken=>1.12f,MobSpecies.Cow=>1.88f,MobSpecies.Deer=>1.85f,MobSpecies.Zombie or MobSpecies.Skeleton=>1.95f,MobSpecies.Rabbit=>0.98f,MobSpecies.Tiger=>1.45f,MobSpecies.Pheasant=>1.15f,MobSpecies.Turkey=>1.38f,MobSpecies.Robin or MobSpecies.Cardinal or MobSpecies.BlueJay or MobSpecies.Goldfinch=>0.92f,MobSpecies.Crow=>1.05f,MobSpecies.Raven=>1.22f,MobSpecies.Owl=>1.22f,_=>Height+.22f};
            return new(Position+new Vector3(-radius,0,-radius),Position+new Vector3(radius,height,radius));
        }
    }
    private readonly Random _random;
    private Vector3 _velocity;
    private float _decisionSeconds;
    private float _shoreHopSeconds;
    private bool _wandering;
    private bool _wanderHopping;
    private float _obstacleChoiceSeconds;
    private float _panicSeconds;
    private float _panicTurnCooldown;
    private Vector3 _panicDirection;
    private float _idleSoundSeconds,_stepSoundDistance;
    private uint _soundSeed;
    // Tiny local voxel cache, not a simulation throttle: all AI/physics still run at 120 Hz.
    // Conservative world revision invalidation preserves immediate edits/fluid changes.
    private readonly bool[] _solidCells = new bool[216];
    private int _cacheRevision = -1, _minX, _minY, _minZ, _maxX, _maxY, _maxZ, _cacheWidth, _cacheDepth;
    private long _cacheOriginX, _cacheOriginZ;

    internal PassiveMob(MobState state, int aiSeed)
    {
        Species = state.Species;
        Id=state.Id;
        Leash=state.Leash;
        Definition = MobDefinitions.Get(Species);
        Position = state.Position; Yaw = state.Yaw; Health = state.Health;
        _soundSeed=unchecked((uint)aiSeed+(uint)Species*997+1);
        ResetIdleSound();
        Sheared=state.Sheared;WoolSeconds=state.WoolSeconds;
        BabySeconds=state.BabySeconds;LoveSeconds=state.LoveSeconds;BreedCooldown=state.BreedCooldown;Bred=state.Bred;
        EggSeconds=state.EggSeconds;_eggReady=EggSeconds==0;
        SlimeColor=(byte)(state.SlimeColor&15);
        SlimeTamed=state.Species==MobSpecies.Slime && state.SlimeTamed;
        SlimeChilled=state.Species==MobSpecies.Slime && SlimeTamed && state.SlimeChilled;
        CustomName=state.Species==MobSpecies.Slime?WildlifeContent.SanitizeCustomName(state.CustomName):null;
        HornsRemaining=state.Species==MobSpecies.MountainGoat?(byte)Math.Min(state.HornsRemaining,(byte)2):(byte)0;
        CoatVariant=state.CoatVariant;
        Burning.Restore(state.Burning);
        _random = new Random(aiSeed);
        _decisionSeconds = 0.5f + _random.NextSingle() * 2;
        _hopPauseSeconds = 0.4f + _random.NextSingle() * 1.1f;
        _flightStateTimer = 2.0f + _random.NextSingle() * 6.0f;
        _rabbitHopTimer = 0.6f + _random.NextSingle() * 1.4f;
        _peckCooldown = 2.0f + _random.NextSingle() * 4.0f;
        _flareCooldown = 4.0f + _random.NextSingle() * 6.0f;
    }

    public MobState CaptureState() => new(Species, Position, Yaw, Health,Sheared,WoolSeconds,BabySeconds,LoveSeconds,BreedCooldown,Bred,EggSeconds,Burning.Capture(),Id,Leash,SlimeColor,SlimeTamed,SlimeChilled,CustomName,HornsRemaining,CoatVariant);
    private void ResetIdleSound()
    {
        _soundSeed=unchecked(_soundSeed*1664525+1013904223);
        _idleSoundSeconds=SoundCatalog.IdleDelay((int)Species,(_soundSeed>>8)/16777216f);
    }
    internal void LayEgg(float elapsed,DroppedItems items)
    {
        if(Species!=MobSpecies.Chicken || Baby || IsDead || !float.IsFinite(elapsed)||elapsed<=0)return;
        EggSeconds=Math.Max(0,EggSeconds-elapsed);
        if(EggSeconds>0)return;
        if(!_eggReady)
        {
            if(_random.NextDouble()>=.5){EggSeconds=270+_random.NextDouble()*60;return;}
            _eggReady=true;
        }
        _eggRetry-=elapsed;if(_eggRetry>0)return;_eggRetry=5;
        if(items?.TrySpawn(new(MDSM.Inventories.Items.Egg,1),Position+Vector3.Up*.25f,.5f)==true)
        {EggSeconds=270+_random.NextDouble()*60;_eggReady=false;}
    }
    internal void Feed(){LoveSeconds=60;}
    internal void RefuseFood(){BreedCooldown=6;}
    internal void Parent(){LoveSeconds=0;BreedCooldown=300;}
    internal void Lunge(Vector3 direction)
    {if(!Grounded)return;direction.Y=0;if(direction.LengthSquared()>.001f)direction.Normalize();_velocity=direction*5.6f+Vector3.Up*5.2f;}
    internal void TriggerAttackSwing()
    {
        _attackSwingSeconds = AttackSwingDuration;
        AttackSwingProgress = 0.001f;
    }
    internal void PushHorizontal(World world, float dx, float dz)
    {
        if (IsDead || !float.IsFinite(dx) || !float.IsFinite(dz)) return;
        MoveAxis(world, dx, 0);
        MoveAxis(world, dz, 2);
    }
    internal void Face(Vector3 direction){if(direction.X*direction.X+direction.Z*direction.Z>.001f)Yaw=MathF.Atan2(-direction.X,-direction.Z);}
    internal void TickLife(float elapsed)
    {
        if(!float.IsFinite(elapsed)||elapsed<=0)return;
        BabySeconds=Math.Max(0,BabySeconds-elapsed);LoveSeconds=Math.Max(0,LoveSeconds-elapsed);BreedCooldown=Math.Max(0,BreedCooldown-elapsed);
        if(Sheared){WoolSeconds=Math.Max(0,WoolSeconds-elapsed);if(WoolSeconds<=0)Sheared=false;}
        HurtSeconds=Math.Max(0,HurtSeconds-elapsed);
    }
    internal bool Shear()
    {
        if(Species!=MobSpecies.Sheep || Sheared || IsDead || Baby)return false;
        Sheared=true;WoolSeconds=180+_random.NextDouble()*180;return true;
    }
    internal bool TrySnapHorn()
    {
        if (Species != MobSpecies.MountainGoat || Baby || HornsRemaining == 0) return false;
        HornsRemaining--;
        return true;
    }
    internal void TriggerSlimeSplit()
    {
        if (Species != MobSpecies.Slime || SlimeSplitSeconds > 0f) return;
        SlimeSplitSeconds = SlimeSplitDuration;
        HurtSeconds = 0.15f;
        _velocity.Y = 3.2f;
    }
    internal void ForcePanic(Vector3 away, float duration = 4.0f)
    {
        if (IsDead || Species == MobSpecies.Slime) return;
        away.Y = 0;
        if (away.LengthSquared() > 0.000001f) away.Normalize();
        else
        {
            float randYaw = _random.NextSingle() * MathHelper.TwoPi - MathHelper.Pi;
            away = new Vector3(-MathF.Sin(randYaw), 0, -MathF.Cos(randYaw));
        }
        _panicSeconds = MathF.Max(_panicSeconds, duration);
        _panicTurnCooldown = 0f;
        _wandering = true;
        _panicDirection = away;
        Yaw = MathF.Atan2(-away.X, -away.Z);
    }
    internal void StartCharge(Vector3 toward)
    {
        if (Species != MobSpecies.MountainGoat || IsCharging || IsChargeWindingUp) return;
        toward.Y = 0;
        if (toward.LengthSquared() < 0.0001f) toward = new Vector3(-MathF.Sin(Yaw), 0, -MathF.Cos(Yaw));
        else toward.Normalize();
        ChargeDirection = toward;
        ChargeWindupSeconds = 0.85f;
        ChargeActiveSeconds = 0f;
        Yaw = MathF.Atan2(-toward.X, -toward.Z);
    }
    internal void StopCharge()
    {
        ChargeWindupSeconds = 0f;
        ChargeActiveSeconds = 0f;
        _nextChargeCooldown = 16.0f + _random.NextSingle() * 12.0f;
    }
    public static BoundingBox BoundsAt(MobSpecies species, Vector3 feet)
    {
        MobDefinition definition = MobDefinitions.Get(species);
        return new(feet + new Vector3(-definition.HalfWidth, 0, -definition.HalfWidth),
            feet + new Vector3(definition.HalfWidth, definition.Height, definition.HalfWidth));
    }

    internal void CalmCreativeHostility()
    {
        AggroSeconds = 0f;
        CrowdSeconds = 0f;
        _panicSeconds = 0f;
        IsStalking = false;
        StopCharge();
    }

    internal static float WalkPhasePerBlock(MobSpecies species, bool baby)
    {
        float baseRate = species switch
        {
            MobSpecies.GrizzlyBear => 2.35f,
            MobSpecies.Tiger => 2.45f,
            MobSpecies.Deer => 2.65f,
            MobSpecies.Cow => 2.70f,
            MobSpecies.Sheep => 2.85f,
            MobSpecies.Zombie => 2.85f,
            MobSpecies.Skeleton => 2.90f,
            MobSpecies.Wolf => 3.05f,
            MobSpecies.Coyote => 3.20f,
            MobSpecies.Turkey => 3.20f,
            MobSpecies.MountainGoat => 3.30f,
            MobSpecies.Owl => 3.50f,
            MobSpecies.Raven => 3.60f,
            MobSpecies.Pig => 4.10f,
            MobSpecies.Pheasant => 4.10f,
            MobSpecies.DesertFox => 4.15f,
            MobSpecies.Crow => 4.30f,
            MobSpecies.Spider => 4.40f,
            MobSpecies.Rabbit => 4.60f,
            MobSpecies.Chicken => 4.80f,
            MobSpecies.Robin or MobSpecies.Cardinal or MobSpecies.BlueJay or MobSpecies.Goldfinch => 5.20f,
            MobSpecies.MarshFrog or MobSpecies.Slime => 0f,
            _ => 3.0f
        };
        return baby ? baseRate * 1.45f : baseRate;
    }

    internal void StartleToFlight(Vector3 away, World world = null)
    {
        if (IsDead || !MobDefinitions.IsFlyingBird(Species)) return;
        away.Y = 0f;
        if (away.LengthSquared() < 0.0001f)
            away = new Vector3(-MathF.Sin(Yaw), 0f, -MathF.Cos(Yaw));
        else away.Normalize();
        OwlSleeping = false;
        _birdInitialized = true;
        FlightState = BirdFlightState.Flying;
        _takeoffClimbSeconds = MathF.Max(_takeoffClimbSeconds, 0.65f);
        _flightStateTimer = 4.0f + _random.NextSingle() * 3.5f;
        if (world != null && TryFindNearbyPerch(world, away, out Vector3 perch))
        {
            _flightTarget = perch;
            _hasFlightTarget = true;
        }
        else
        {
            float dist = 9f + _random.NextSingle() * 7f;
            float lift = 5.5f + _random.NextSingle() * 3.5f;
            _flightTarget = Position + away * dist + Vector3.Up * lift;
            _hasFlightTarget = true;
        }
        _velocity.Y = MathF.Max(_velocity.Y, 4.2f);
        Yaw = MathF.Atan2(-away.X, -away.Z);
    }

    internal void StartFlutterGlide(Vector3 away)
    {
        if (IsDead || !MobDefinitions.IsGroundGameBird(Species)) return;
        away.Y = 0f;
        if (away.LengthSquared() < 0.0001f)
            away = new Vector3(-MathF.Sin(Yaw), 0f, -MathF.Cos(Yaw));
        else away.Normalize();
        FlightState = BirdFlightState.FlutterGlide;
        _flightStateTimer = 1.6f + _random.NextSingle() * 0.8f;
        float speed = Species == MobSpecies.Pheasant ? 4.4f : 3.4f;
        _velocity.X = away.X * speed;
        _velocity.Z = away.Z * speed;
        _velocity.Y = Species == MobSpecies.Pheasant ? 5.2f : 4.2f;
        Yaw = MathF.Atan2(-away.X, -away.Z);
        Grounded = false;
    }

    private static readonly (int dx, int dz)[] PerchProbeOffsets =
    {
        (5, 0), (-5, 0), (0, 5), (0, -5),
        (9, 0), (-9, 0), (0, 9), (0, -9),
        (9, 9), (-9, 9), (9, -9), (-9, -9),
        (13, 4), (-13, -4), (4, -17), (-4, 17),
    };

    private static bool IsBirdObstacle(World world, int x, int y, int z)
    {
        BlockType b = world.GetBlock(x, y, z);
        return b != BlockType.Air && (WoodContent.IsLeaves(b) || Blocks.IsSolid(b));
    }

    internal static bool IsValidOpenPerch(World world, int px, int py, int pz, float minElevatedY)
    {
        if (py < 1 || py + 2 >= World.Height) return false;
        if (px < world.LocalMinX + 1 || px >= world.LocalMaxX - 1 || pz < world.LocalMinZ + 1 || pz >= world.LocalMaxZ - 1)
            return false;
        BlockType b = world.GetBlock(px, py, pz);
        bool isPerch = WoodContent.IsLeaves(b) || WoodContent.IsLog(b) || b == BlockType.Fence || b == BlockType.WoodenPlanks
            || (py > minElevatedY && world.IsSolid(px, py, pz) && !Water.IsWater(b) && !Lava.IsLava(b));
        if (!isPerch) return false;
        // Require 2 clear Air blocks directly above the perch.
        if (world.GetBlock(px, py + 1, pz) != BlockType.Air || world.GetBlock(px, py + 2, pz) != BlockType.Air)
            return false;
        // Require at least 2 of the 4 cardinal neighbors at perch+1 to be Air (open canopy top/edge with takeoff corridor).
        int openNeighbors = 0;
        if (world.GetBlock(px + 1, py + 1, pz) == BlockType.Air) openNeighbors++;
        if (world.GetBlock(px - 1, py + 1, pz) == BlockType.Air) openNeighbors++;
        if (world.GetBlock(px, py + 1, pz + 1) == BlockType.Air) openNeighbors++;
        if (world.GetBlock(px, py + 1, pz - 1) == BlockType.Air) openNeighbors++;
        return openNeighbors >= 2;
    }

    private Vector3 PickSoaringTarget(World world, bool highSoar)
    {
        float angle = Yaw + (_random.NextSingle() - 0.5f) * 1.8f + (highSoar ? 1.1f : 0.4f);
        float radius = highSoar ? 14f + _random.NextSingle() * 6f : 10f + _random.NextSingle() * 6f;
        int tx = (int)MathF.Floor(Position.X - MathF.Sin(angle) * radius);
        int tz = (int)MathF.Floor(Position.Z - MathF.Cos(angle) * radius);
        tx = Math.Clamp(tx, world.LocalMinX + 2, world.LocalMaxX - 3);
        tz = Math.Clamp(tz, world.LocalMinZ + 2, world.LocalMaxZ - 3);
        int surf = Math.Max(1, world.SurfaceY(tx, tz));
        float minAlt = highSoar ? surf + 10f : surf + 6f;
        float maxAlt = highSoar ? surf + 16f : surf + 11f;
        float targetY = Math.Clamp(minAlt + _random.NextSingle() * (maxAlt - minAlt), 3f, World.Height - 4f);
        return new Vector3(tx + 0.5f, targetY, tz + 0.5f);
    }

    private bool TryFindNearbyPerch(World world, Vector3 preferDir, out Vector3 perchPos)
    {
        perchPos = default;
        int startIdx = _random.Next(PerchProbeOffsets.Length);
        int baseX = (int)MathF.Floor(Position.X);
        int baseZ = (int)MathF.Floor(Position.Z);
        int minSearchY = Math.Max(1, (int)MathF.Floor(Position.Y) - 4);
        int maxSearchY = Math.Min(World.Height - 3, (int)MathF.Floor(Position.Y) + 20);
        float minElevY = Position.Y + 2f;
        bool hasPrefer = preferDir.LengthSquared() > 0.01f;
        for (int i = 0; i < PerchProbeOffsets.Length; i++)
        {
            var (dx, dz) = PerchProbeOffsets[(startIdx + i) % PerchProbeOffsets.Length];
            if (hasPrefer && dx * preferDir.X + dz * preferDir.Z < -2f) continue;
            int px = baseX + dx;
            int pz = baseZ + dz;
            if (px < world.LocalMinX + 1 || px >= world.LocalMaxX - 1 || pz < world.LocalMinZ + 1 || pz >= world.LocalMaxZ - 1)
                continue;
            for (int py = maxSearchY; py >= minSearchY; py--)
            {
                if (!IsValidOpenPerch(world, px, py, pz, minElevY)) continue;
                perchPos = new Vector3(px + 0.5f, py + 1.0f, pz + 0.5f);
                return true;
            }
        }
        return false;
    }

    private void UpdateBirdFlight(World world, float dt)
    {
        bool isOwl = Species == MobSpecies.Owl;
        bool isRaven = Species == MobSpecies.Raven;
        bool isGoldfinch = Species == MobSpecies.Goldfinch;
        bool isDay = world.Time.SunlightLevel >= 10;

        if (FlightState == BirdFlightState.Perched)
        {
            _velocity = Vector3.Zero;
            Walking = false;
            FlightBank *= MathF.Exp(-8f * dt);
            WingFlapPhase *= MathF.Exp(-6f * dt);
            int px = (int)MathF.Floor(Position.X);
            int py = (int)MathF.Floor(Position.Y - 0.1f);
            int pz = (int)MathF.Floor(Position.Z);
            if (!IsValidOpenPerch(world, px, py, pz, float.MaxValue))
            {
                // Perch disappeared or became enclosed in leaves: launch upward cleanly.
                FlightState = BirdFlightState.Flying;
                _takeoffClimbSeconds = 0.7f;
                _flightTarget = PickSoaringTarget(world, isRaven || isOwl);
                _hasFlightTarget = true;
                _flightStateTimer = 4.5f;
                OwlSleeping = false;
                return;
            }
            if (isOwl)
            {
                OwlSleeping = isDay;
                if (!isDay && (_flightStateTimer -= dt) <= 0f)
                {
                    Vector3 pref = new(-MathF.Sin(Yaw), 0f, -MathF.Cos(Yaw));
                    _flightTarget = TryFindNearbyPerch(world, pref, out Vector3 next) ? next : PickSoaringTarget(world, true);
                    _hasFlightTarget = true;
                    FlightState = BirdFlightState.Flying;
                    _takeoffClimbSeconds = 0.65f;
                    _flightStateTimer = 5f + _random.NextSingle() * 5f;
                    OwlSleeping = false;
                }
                return;
            }
            OwlSleeping = false;
            if ((_flightStateTimer -= dt) <= 0f)
            {
                // Ravens & Owls never drop to the ground; songbirds & Crows only land briefly ~10% of the time.
                if (!isRaven && _random.Next(10) == 0)
                {
                    FlightState = BirdFlightState.Ground;
                    _flightStateTimer = 3.0f + _random.NextSingle() * 2.5f;
                }
                else
                {
                    float a = _random.NextSingle() * MathHelper.TwoPi;
                    Vector3 pref = new(MathF.Cos(a), 0f, MathF.Sin(a));
                    _flightTarget = TryFindNearbyPerch(world, pref, out Vector3 next) ? next : PickSoaringTarget(world, isRaven);
                    _hasFlightTarget = true;
                    FlightState = BirdFlightState.Flying;
                    _takeoffClimbSeconds = 0.65f;
                    _flightStateTimer = isRaven ? 6f + _random.NextSingle() * 5f : 4f + _random.NextSingle() * 4f;
                }
            }
            return;
        }

        // BirdFlightState.Flying
        OwlSleeping = false;
        float flapSpeed = isOwl ? 7.0f : isRaven ? 8.5f : isGoldfinch ? 22f : 19f;
        WingFlapPhase = (WingFlapPhase + dt * flapSpeed) % MathHelper.TwoPi;

        int cx = (int)MathF.Floor(Position.X);
        int cy = (int)MathF.Floor(Position.Y + 0.05f);
        int cz = (int)MathF.Floor(Position.Z);

        // Leaf unsticking: if ever inside leaves or solid blocks, rise straight up into open air.
        bool insideObstacle = IsBirdObstacle(world, cx, cy, cz) || IsBirdObstacle(world, cx, cy + 1, cz);
        if (insideObstacle)
        {
            float nyUp = Math.Clamp(Position.Y + 4.8f * dt, 1f, World.Height - 2f);
            Position = new Vector3(Position.X, nyUp, Position.Z);
            _takeoffClimbSeconds = MathF.Max(_takeoffClimbSeconds, 0.4f);
            _velocity = new Vector3(0f, 4.8f, 0f);
            Grounded = false;
            Walking = false;
            return;
        }

        if (_takeoffClimbSeconds > 0f)
        {
            _takeoffClimbSeconds = Math.Max(0f, _takeoffClimbSeconds - dt);
            float climbY = Math.Clamp(Position.Y + 4.5f * dt, 1f, World.Height - 2f);
            float driftX = Math.Clamp(Position.X - MathF.Sin(Yaw) * 1.1f * dt, world.LocalMinX + HalfWidth, world.LocalMaxX - HalfWidth);
            float driftZ = Math.Clamp(Position.Z - MathF.Cos(Yaw) * 1.1f * dt, world.LocalMinZ + HalfWidth, world.LocalMaxZ - HalfWidth);
            if (!IsBirdObstacle(world, (int)MathF.Floor(driftX), (int)MathF.Floor(climbY), (int)MathF.Floor(driftZ)))
                Position = new Vector3(driftX, climbY, driftZ);
            else if (!IsBirdObstacle(world, cx, (int)MathF.Floor(climbY), cz))
                Position = new Vector3(Position.X, climbY, Position.Z);
            _velocity = new Vector3(0f, 4.5f, 0f);
            Grounded = false;
            Walking = false;
            return;
        }

        if (!_hasFlightTarget || (_flightStateTimer -= dt) <= 0f)
        {
            if (isRaven && _random.Next(3) != 0)
            {
                _flightTarget = PickSoaringTarget(world, true);
                _hasFlightTarget = true;
                _flightStateTimer = 5.0f + _random.NextSingle() * 4.0f;
            }
            else if (TryFindNearbyPerch(world, new Vector3(-MathF.Sin(Yaw), 0f, -MathF.Cos(Yaw)), out Vector3 perch))
            {
                _flightTarget = perch;
                _hasFlightTarget = true;
                _flightStateTimer = 7.0f;
            }
            else
            {
                // Never dump to Ground when no perch is nearby—soar cleanly overhead instead!
                _flightTarget = PickSoaringTarget(world, isRaven || isOwl);
                _hasFlightTarget = true;
                _flightStateTimer = 4.5f + _random.NextSingle() * 3.5f;
            }
        }

        Vector3 toTarget = _flightTarget - Position;
        float horizDistSq = toTarget.X * toTarget.X + toTarget.Z * toTarget.Z;
        float distSq = toTarget.LengthSquared();
        if (distSq <= 0.75f * 0.75f)
        {
            int tx = (int)MathF.Floor(_flightTarget.X);
            int ty = (int)MathF.Floor(_flightTarget.Y - 0.1f);
            int tz = (int)MathF.Floor(_flightTarget.Z);
            if (IsValidOpenPerch(world, tx, ty, tz, float.MaxValue))
            {
                Position = _flightTarget;
                _velocity = Vector3.Zero;
                _hasFlightTarget = false;
                FlightBank = 0f;
                FlightState = BirdFlightState.Perched;
                _flightStateTimer = isOwl ? (isDay ? 20f : 6f + _random.NextSingle() * 6f) : (isRaven ? 7f + _random.NextSingle() * 7f : 6f + _random.NextSingle() * 8f);
                OwlSleeping = isOwl && isDay;
            }
            else
            {
                // Not a valid open perch: keep flying to another open canopy top or soaring loop.
                _flightTarget = TryFindNearbyPerch(world, new Vector3(-MathF.Sin(Yaw), 0f, -MathF.Cos(Yaw)), out Vector3 alt)
                    ? alt
                    : PickSoaringTarget(world, isRaven || isOwl);
                _hasFlightTarget = true;
                _flightStateTimer = 5.0f;
            }
            return;
        }

        // High-arc approach: fly above canopies until horizontally close to the perch, then descend cleanly.
        Vector3 steerTarget = _flightTarget;
        if (horizDistSq > 2.4f * 2.4f)
            steerTarget.Y = MathF.Max(_flightTarget.Y + 2.0f, Position.Y);

        Vector3 toSteer = steerTarget - Position;
        float steerDist = MathF.Max(0.001f, toSteer.Length());
        Vector3 dir = toSteer / steerDist;
        float flightSpeed = isRaven ? 4.8f : isOwl ? 4.2f : isGoldfinch ? 5.6f : Species == MobSpecies.Crow ? 5.0f : 5.2f;
        float targetYaw = MathF.Atan2(-dir.X, -dir.Z);
        float dYaw = MathHelper.WrapAngle(targetYaw - Yaw);
        Yaw = MathHelper.WrapAngle(Yaw + Math.Clamp(dYaw, -4.5f * dt, 4.5f * dt));
        float desiredBank = Math.Clamp(-dYaw * 0.7f, -0.45f, 0.45f);
        FlightBank += (desiredBank - FlightBank) * (1f - MathF.Exp(-6f * dt));

        // Forward obstacle/canopy avoidance probe.
        float fwdX = Position.X - MathF.Sin(Yaw) * 1.1f;
        float fwdZ = Position.Z - MathF.Cos(Yaw) * 1.1f;
        int fx = (int)MathF.Floor(fwdX);
        int fz = (int)MathF.Floor(fwdZ);
        bool blockedAhead = IsBirdObstacle(world, fx, cy, fz) || IsBirdObstacle(world, fx, cy + 1, fz);

        float undulate = isGoldfinch ? MathF.Sin(AnimTime * 6.5f) * 1.2f : 0f;
        Vector3 vel = blockedAhead
            ? new Vector3(dir.X * flightSpeed * 0.3f, 4.5f, dir.Z * flightSpeed * 0.3f)
            : dir * flightSpeed + Vector3.Up * undulate;
        _velocity = vel;

        float nx = Math.Clamp(Position.X + vel.X * dt, world.LocalMinX + HalfWidth, world.LocalMaxX - HalfWidth);
        float nz = Math.Clamp(Position.Z + vel.Z * dt, world.LocalMinZ + HalfWidth, world.LocalMaxZ - HalfWidth);
        float ny = Math.Clamp(Position.Y + vel.Y * dt, 1f, World.Height - 2f);
        int inx = (int)MathF.Floor(nx), iny = (int)MathF.Floor(ny), inz = (int)MathF.Floor(nz);
        int inyTop = (int)MathF.Floor(ny + Height);
        if (!IsBirdObstacle(world, inx, iny, inz) && !IsBirdObstacle(world, inx, inyTop, inz))
        {
            Position = new Vector3(nx, ny, nz);
            if (blockedAhead) Yaw = MathHelper.WrapAngle(Yaw + 1.8f * dt);
        }
        else
        {
            // Steer upward over the canopy and deflect slightly instead of ramming leaves.
            float upY = Math.Clamp(Position.Y + 4.5f * dt, 1f, World.Height - 2f);
            if (!IsBirdObstacle(world, cx, (int)MathF.Floor(upY + Height), cz))
                Position = new Vector3(Position.X, upY, Position.Z);
            Yaw = MathHelper.WrapAngle(Yaw + 2.2f * dt);
            _takeoffClimbSeconds = MathF.Max(_takeoffClimbSeconds, 0.25f);
        }
        Grounded = false;
        Walking = false;
        WalkBlend *= MathF.Exp(-10f * dt);
    }

    private void UpdateFlutterGlide(World world, float dt)
    {
        WingFlapPhase = (WingFlapPhase + dt * 22f) % MathHelper.TwoPi;
        _flightStateTimer -= dt;
        _velocity.Y = MathF.Max(-2.2f, _velocity.Y - 7.5f * dt);
        float drag = MathF.Exp(-1.2f * dt);
        _velocity.X *= drag;
        _velocity.Z *= drag;
        Vector3 disp = _velocity * dt;
        MoveAxis(world, disp.X, 0);
        MoveAxis(world, disp.Z, 2);
        Grounded = false;
        if (MoveAxis(world, disp.Y, 1) && disp.Y < 0f)
        {
            Grounded = true;
            _velocity.Y = 0f;
            FlightState = BirdFlightState.Ground;
            _flightStateTimer = 2f + _random.NextSingle() * 3f;
        }
        else if (_flightStateTimer <= 0f)
        {
            FlightState = BirdFlightState.Ground;
            _flightStateTimer = 2f;
        }
        Walking = false;
    }

    internal void Damage(int amount, Vector3 away, bool knockback = true, bool creativeAttacker = false)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        if (IsDead || amount == 0) return;
        if (Species == MobSpecies.Slime) { TriggerSlimeSplit(); return; }
        Health -= Math.Min(Health, amount);
        HurtSeconds = 0.25f;
        away.Y = 0;
        if (away.LengthSquared() > 0.000001f) away.Normalize();
        if (knockback) _velocity = away * 6.8f + Vector3.Up * 4.8f;
        if (IsDead || creativeAttacker) return;
        if (Species == MobSpecies.GrizzlyBear)
        {
            AggroSeconds = 18f;
            return;
        }
        if (Species == MobSpecies.Tiger)
        {
            AggroSeconds = 22f;
            IsStalking = false;
            return;
        }
        if (Species is MobSpecies.Wolf or MobSpecies.Coyote)
        {
            AggroSeconds = 20f;
            return;
        }
        if (Species == MobSpecies.MountainGoat)
        {
            if (away.LengthSquared() > 0.001f) StartCharge(-away);
            return;
        }
        if (MobDefinitions.IsGroundGameBird(Species))
        {
            StartFlutterGlide(away);
            return;
        }
        if (MobDefinitions.IsFlyingBird(Species))
        {
            StartleToFlight(away);
            return;
        }
        if (MobDefinitions.IsPassive(Species))
        {
            _panicSeconds = 3.5f + _random.NextSingle() * 1.5f;
            _panicTurnCooldown = 0f;
            _wandering = true;
            float baseYaw = away.LengthSquared() > 0.000001f
                ? MathF.Atan2(-away.X, -away.Z) + (_random.NextSingle() - 0.5f) * 0.5f
                : _random.NextSingle() * MathHelper.TwoPi - MathHelper.Pi;
            _panicDirection = new Vector3(-MathF.Sin(baseYaw), 0, -MathF.Cos(baseYaw));
            Yaw = MathHelper.WrapAngle(baseYaw);
        }
    }
    internal void Knockback(Vector3 attacker)
    {
        if(IsDead)return;Vector3 away=Position-attacker;away.Y=0;
        if(away.LengthSquared()>.00001f)away.Normalize();_velocity=away*6.8f+Vector3.Up*4.8f;
    }

    internal void ApplyRemoteState(World world, MDSM.Worlds.Streaming.WorldPosition position, float yaw, float walkPhase,
        bool walking, bool hurt, bool sheared, bool baby, int health, bool snap = false)
    {
        Bind(world);
        _remoteTarget = position;
        _remoteTargetYaw = yaw;
        double dx = position.X - _pose.Absolute.X, dy = position.Y - _pose.Absolute.Y, dz = position.Z - _pose.Absolute.Z;
        if (snap || !_remoteHasTarget || dx * dx + dy * dy + dz * dz > 64.0)
        {
            _pose.SetAbsolute(position);
            Yaw = yaw;
            _remoteHasTarget = true;
        }
        WalkPhase = walkPhase;
        Walking = walking;
        HurtSeconds = hurt ? 0.25f : Math.Max(0f, HurtSeconds);
        Sheared = sheared;
        BabySeconds = baby ? Math.Max(BabySeconds, 60.0) : 0;
        Health = Math.Clamp(health, 0, Definition.MaximumHealth);
    }

    internal void InterpolateRemote(float elapsed)
    {
        if (!_remoteHasTarget || !float.IsFinite(elapsed) || elapsed <= 0) return;
        HurtSeconds = Math.Max(0, HurtSeconds - elapsed);
        float dt = Math.Min(elapsed, 0.25f);
        AnimTime += dt;
        float blendRate = 1f - MathF.Exp(-10f * dt);
        WalkBlend += ((Walking ? 1f : 0f) - WalkBlend) * blendRate;
        double t = 1.0 - Math.Exp(-16.0 * dt);
        var cur = _pose.Absolute;
        _pose.SetAbsolute(new(
            cur.X + (_remoteTarget.X - cur.X) * t,
            cur.Y + (_remoteTarget.Y - cur.Y) * t,
            cur.Z + (_remoteTarget.Z - cur.Z) * t));
        float dyaw = MathHelper.WrapAngle(_remoteTargetYaw - Yaw);
        Yaw = MathHelper.WrapAngle(Yaw + dyaw * (float)t);
    }

    internal void SetAnimationState(float animTime, float headYawOffset = 0f, float headPitch = 0f, float walkBlend = -1f, float attackSwing = -1f)
    {
        float yawLim = Species == MobSpecies.Owl ? 2.35f : 1.05f;
        AnimTime = Math.Max(0f, animTime);
        HeadYawOffset = Math.Clamp(headYawOffset, -yawLim, yawLim);
        HeadPitch = Math.Clamp(headPitch, -0.55f, 0.55f);
        if (walkBlend >= 0f) WalkBlend = Math.Clamp(walkBlend, 0f, 1f);
        if (attackSwing >= 0f)
        {
            AttackSwingProgress = Math.Clamp(attackSwing, 0f, 1f);
            _attackSwingSeconds = AttackSwingProgress > 0f ? (1f - AttackSwingProgress) * AttackSwingDuration : 0f;
        }
    }

    internal void UpdateHeadTracking(float elapsed, Vector3? targetEye)
    {
        if (!float.IsFinite(elapsed) || elapsed <= 0f) return;
        float dt = Math.Min(elapsed, 0.1f);
        float desiredYaw = 0f, desiredPitch = 0f;
        float maxYaw = Species == MobSpecies.Owl ? 2.35f : 1.05f;
        float detectYaw = Species == MobSpecies.Owl ? 2.55f : 1.25f;
        if (Species == MobSpecies.Owl && OwlSleeping)
        {
            desiredYaw = 0f;
            desiredPitch = -0.10f;
        }
        else if (targetEye.HasValue)
        {
            Vector3 eye = Position + Vector3.Up * (Height * 0.78f);
            Vector3 delta = targetEye.Value - eye;
            float distSq = delta.LengthSquared();
            if (distSq > 0.04f && distSq <= 8.5f * 8.5f)
            {
                float worldYaw = MathF.Atan2(-delta.X, -delta.Z);
                float relYaw = MathHelper.WrapAngle(worldYaw - Yaw);
                if (MathF.Abs(relYaw) <= detectYaw)
                {
                    float horiz = MathF.Sqrt(delta.X * delta.X + delta.Z * delta.Z);
                    // Positive X rotation tips forward (-Z) upward/downward? Check: (0,0,-1) * Rx(a) has y' = +sin(a).
                    // So looking UP (+delta.Y) needs positive X rotation.
                    desiredYaw = Math.Clamp(relYaw, -maxYaw, maxYaw);
                    desiredPitch = Math.Clamp(MathF.Atan2(delta.Y, Math.Max(0.25f, horiz)), -0.55f, 0.55f);
                }
            }
        }
        else if (AnimTime > 0.01f)
        {
            float seed = (_soundSeed & 0xFFFF) * 0.00413f;
            float glance = MathF.Sin(AnimTime * 0.48f + seed);
            if (MathF.Abs(glance) > 0.72f)
                desiredYaw = MathF.Sign(glance) * (MathF.Abs(glance) - 0.72f) * 1.1f;
            if (Grounded && !Walking)
            {
                if (Species is MobSpecies.Cow or MobSpecies.Sheep or MobSpecies.Pig or MobSpecies.Deer)
                {
                    float graze = MathF.Sin(AnimTime * 0.31f + seed * 1.7f);
                    if (graze > 0.55f)
                    {
                        float t = Math.Clamp((graze - 0.55f) / 0.30f, 0f, 1f);
                        desiredPitch = (Species == MobSpecies.Deer ? -0.38f : -0.28f) * t;
                    }
                }
                else if (Species == MobSpecies.GrizzlyBear)
                {
                    float sniff = MathF.Sin(AnimTime * 0.24f + seed * 1.3f);
                    if (sniff > 0.50f)
                    {
                        float t = Math.Clamp((sniff - 0.50f) / 0.35f, 0f, 1f);
                        desiredPitch = -0.30f * t;
                    }
                }
                else if (Species == MobSpecies.MountainGoat)
                {
                    float chew = MathF.Sin(AnimTime * 0.36f + seed * 1.9f);
                    if (chew > 0.45f)
                        desiredPitch = -0.10f - MathF.Abs(MathF.Sin(AnimTime * 3.8f)) * 0.06f;
                }
            }
        }
        float smooth = 1f - MathF.Exp(-7f * dt);
        HeadYawOffset += (desiredYaw - HeadYawOffset) * smooth;
        HeadPitch += (desiredPitch - HeadPitch) * smooth;
        float desiredTilt = 0f;
        if (Species == MobSpecies.DesertFox && targetEye.HasValue && !Walking)
        {
            float sign = ((_soundSeed & 1) == 0) ? 1f : -1f;
            float wave = MathF.Sin(AnimTime * 0.42f + (_soundSeed & 0xFF) * 0.031f);
            if (MathF.Abs(wave) > 0.35f) sign = MathF.Sign(wave);
            desiredTilt = 0.35f * sign;
        }
        HeadTilt += (desiredTilt - HeadTilt) * smooth;
    }

    private static bool IsCellDaylit(World world, int localX, int y, int localZ)
    {
        Point3 cell = world.GlobalCell(localX, y, localZ);
        if (world.SurfaceY(cell.X, cell.Z) <= y) return true;
        if (!HostilePopulation.HasTrueRoofAbove(world, cell.X, y + 1, cell.Z)) return true;
        byte packed = world.Lighting.PackedForRendering(new Vector3(localX + 0.5f, y + 0.1f, localZ + 0.5f));
        return (packed >> 4) >= 6;
    }

    internal bool IsShelteredFromDaylight(World world)
    {
        int cx = (int)MathF.Floor(Position.X);
        int cy = (int)MathF.Floor(Position.Y + 0.05f);
        int cz = (int)MathF.Floor(Position.Z);
        if (cy < 0 || cy >= World.Height) return false;
        return !IsCellDaylit(world, cx, cy, cz);
    }

    internal bool IsDirectionSafe(World world, Vector3 direction, float lookAhead, bool allowDeepWater, bool avoidDaylight = false)
    {
        direction.Y = 0;
        float lenSq = direction.LengthSquared();
        if (lenSq < 0.000001f) return true;
        direction /= MathF.Sqrt(lenSq);

        float nearProbe = HalfWidth + 0.25f;
        if (!IsProbeSafe(world, Position + direction * nearProbe, allowDeepWater, avoidDaylight)) return false;
        if (lookAhead > nearProbe + 0.05f)
        {
            float distance = nearProbe + 0.5f;
            while (distance < lookAhead - 0.05f)
            {
                if (!IsProbeSafe(world, Position + direction * distance, allowDeepWater, avoidDaylight)) return false;
                distance += 0.5f;
            }
            if (!IsProbeSafe(world, Position + direction * lookAhead, allowDeepWater, avoidDaylight)) return false;
        }
        return true;
    }

    private bool IsProbeSafe(World world, Vector3 probe, bool allowDeepWater, bool avoidDaylight = false)
    {
        if (probe.X < world.LocalMinX || probe.X >= world.LocalMaxX || probe.Z < world.LocalMinZ || probe.Z >= world.LocalMaxZ)
            return false;

        int cx = (int)MathF.Floor(probe.X);
        int cz = (int)MathF.Floor(probe.Z);
        int feetY = (int)MathF.Floor(Position.Y + 0.05f);
        if (feetY < 0 || feetY >= World.Height) return false;

        BlockType atFeet = world.GetBlock(cx, feetY, cz);
        if (Species != MobSpecies.Slime && (atFeet == BlockType.Fire || Lava.IsLava(atFeet))) return false;
        if (feetY + 1 < World.Height && Species != MobSpecies.Slime)
        {
            BlockType atHead = world.GetBlock(cx, feetY + 1, cz);
            if (atHead == BlockType.Fire || Lava.IsLava(atHead)) return false;
        }

        // A solid cell at feet height is a step-up or wall (blocked separately by obstacle logic),
        // safe unless topped with fire or lava (or stepping directly into daylight for cave hostiles).
        if (world.IsSolid(cx, feetY, cz))
        {
            if (avoidDaylight && feetY + 1 < World.Height && !world.IsSolid(cx, feetY + 1, cz)
                && IsCellDaylit(world, cx, feetY + 1, cz))
                return false;
            return true;
        }
        if (avoidDaylight && IsCellDaylit(world, cx, feetY, cz))
            return false;

        int maxDrop = Species == MobSpecies.MountainGoat ? 8 : 3;
        int minDropY = Math.Max(0, feetY - maxDrop - 1);
        for (int y = feetY - 1; y >= minDropY; y--)
        {
            BlockType block = world.GetBlock(cx, y, cz);
            if (Species != MobSpecies.Slime && (block == BlockType.Fire || Lava.IsLava(block))) return false;
            if (Water.IsWater(block) || (Species == MobSpecies.Slime && Lava.IsLava(block)))
            {
                if (!allowDeepWater && Species is not (MobSpecies.MarshFrog or MobSpecies.Slime) && y > 0 && Water.IsWater(world.GetBlock(cx, y - 1, cz)))
                    return false;
                return true;
            }
            if (world.IsSolid(cx, y, cz))
            {
                if (avoidDaylight && y + 1 < World.Height && IsCellDaylit(world, cx, y + 1, cz))
                    return false;
                return true; // Drop distance <= maxDrop.
            }
        }
        return false; // Drop exceeds maxDrop or void.
    }

    internal bool IsHorizontallyBlocked(World world, Vector3 direction, float probeDistance, bool includeOneBlock = false)
    {
        direction.Y = 0;
        float lenSq = direction.LengthSquared();
        if (lenSq < 0.000001f) return false;
        direction /= MathF.Sqrt(lenSq);

        Vector3 next = Position + direction * probeDistance;
        if (next.X - HalfWidth < world.LocalMinX || next.X + HalfWidth > world.LocalMaxX
            || next.Z - HalfWidth < world.LocalMinZ || next.Z + HalfWidth > world.LocalMaxZ)
            return true;

        BoundingBox probe = new(next + new Vector3(-HalfWidth, 0, -HalfWidth), next + new Vector3(HalfWidth, Height, HalfWidth));
        Span<BoundingBox> boxes = stackalloc BoundingBox[9];
        int minX = Math.Max(world.LocalMinX, (int)MathF.Floor(probe.Min.X));
        int maxX = Math.Min(world.LocalMaxX - 1, (int)MathF.Floor(probe.Max.X));
        int minY = Math.Max(0, (int)MathF.Floor(probe.Min.Y));
        int maxY = Math.Min(World.Height - 1, (int)MathF.Floor(probe.Max.Y));
        int minZ = Math.Max(world.LocalMinZ, (int)MathF.Floor(probe.Min.Z));
        int maxZ = Math.Min(world.LocalMaxZ - 1, (int)MathF.Floor(probe.Max.Z));
        for (int x = minX; x <= maxX; x++)
        for (int y = minY; y <= maxY; y++)
        for (int z = minZ; z <= maxZ; z++)
        {
            if (!world.IsSolid(x, y, z)) continue;
            int count = world.BlockBoxes(world.GlobalCell(x, y, z), boxes, true);
            for (int i = 0; i < count; i++)
                if (World.Overlaps(probe, boxes[i]) && (includeOneBlock || boxes[i].Max.Y > Position.Y + 1.001f))
                    return true;
        }
        return false;
    }

    private bool IsInDangerCell(World world)
    {
        int cx = (int)MathF.Floor(Position.X);
        int cz = (int)MathF.Floor(Position.Z);
        int feetY = (int)MathF.Floor(Position.Y + 0.05f);
        if (feetY < 0 || feetY >= World.Height) return false;
        BlockType feet = world.GetBlock(cx, feetY, cz);
        if (feet == BlockType.Fire || Lava.IsLava(feet)) return true;
        if (feetY + 1 < World.Height)
        {
            BlockType head = world.GetBlock(cx, feetY + 1, cz);
            if (head == BlockType.Fire || Lava.IsLava(head)) return true;
        }
        return false;
    }

    private bool TryChooseSafeDirection(World world, Vector3 preferred, float lookAhead, bool allowDeepWater, out Vector3 safeDir, bool requireAway = false, bool avoidDaylight = false)
    {
        preferred.Y = 0;
        if (preferred.LengthSquared() < 0.000001f)
        {
            preferred = new Vector3(-MathF.Sin(Yaw), 0, -MathF.Cos(Yaw));
        }
        float baseYaw = MathF.Atan2(-preferred.X, -preferred.Z);
        float sign = _random.Next(2) == 0 ? 1f : -1f;
        float[] offsets = requireAway ? AwayAngleOffsets : SafeAngleOffsets;
        for (int i = 0; i < offsets.Length; i++)
        {
            float angle = baseYaw + offsets[i] * sign;
            Vector3 candidate = new(-MathF.Sin(angle), 0, -MathF.Cos(angle));
            if (requireAway && MathF.Abs(offsets[i]) < MathHelper.PiOver2
                && IsHorizontallyBlocked(world, candidate, HalfWidth + 0.5f, includeOneBlock: true))
                continue;
            if (!IsDirectionSafe(world, candidate, lookAhead, allowDeepWater, avoidDaylight))
                continue;
            safeDir = candidate;
            return true;
        }
        safeDir = Vector3.Zero;
        return false;
    }

    internal void Update(World world, float elapsed,Vector3? steering=null,bool life=true,Vector3 separation=default,float speedMultiplier=1f,bool allowDeepWater=false)
    {
        if (IsDead || !float.IsFinite(elapsed) || elapsed <= 0) return;
        float dt = Math.Min(elapsed, 0.1f);
        AnimTime += dt;
        if(world.Sounds is { } sounds && sounds.Nearby(Position,SoundCatalog.IdleRange((int)Species)) && (_idleSoundSeconds-=dt)<=0)
        {
            ResetIdleSound();
            if(sounds.IdleAudible(world,Position+Vector3.Up*(Definition.Height*.7f)))
                sounds.Mob(SoundKind.MobIdle,this);
        }
        if(life)TickLife(elapsed);
        _shoreHopSeconds = Math.Max(0, _shoreHopSeconds - dt);
        _obstacleChoiceSeconds = Math.Max(0, _obstacleChoiceSeconds - dt);
        _panicTurnCooldown = Math.Max(0, _panicTurnCooldown - dt);
        if (_panicSeconds > 0f) _panicSeconds = Math.Max(0f, _panicSeconds - dt);
        if (SlimeSplitSeconds > 0f) SlimeSplitSeconds = Math.Max(0f, SlimeSplitSeconds - dt);
        if (AggroSeconds > 0f) AggroSeconds = Math.Max(0f, AggroSeconds - dt);
        if (AttackCooldown > 0f) AttackCooldown = Math.Max(0f, AttackCooldown - dt);
        if (_nextChargeCooldown > 0f) _nextChargeCooldown = Math.Max(0f, _nextChargeCooldown - dt);
        if (_nextPounceCooldown > 0f) _nextPounceCooldown = Math.Max(0f, _nextPounceCooldown - dt);
        if (PeckTimer > 0f) PeckTimer = Math.Max(0f, PeckTimer - dt);
        if (TailFlare > 0f) TailFlare = Math.Max(0f, TailFlare - dt * 0.55f);
        if (_attackSwingSeconds > 0f)
        {
            _attackSwingSeconds = Math.Max(0f, _attackSwingSeconds - dt);
            AttackSwingProgress = _attackSwingSeconds <= 0f ? 0f : 1f - (_attackSwingSeconds / AttackSwingDuration);
        }

        // Flying birds & ground game-bird flutter-glide bypass ground walking while airborne/perched.
        if (MobDefinitions.IsFlyingBird(Species))
        {
            if (!_birdInitialized)
            {
                _birdInitialized = true;
                if (FlightState == BirdFlightState.Ground)
                {
                    int bx = (int)MathF.Floor(Position.X);
                    int by = (int)MathF.Floor(Position.Y + 0.05f);
                    int bz = (int)MathF.Floor(Position.Z);
                    if (IsValidOpenPerch(world, bx, by - 1, bz, float.MaxValue))
                    {
                        FlightState = BirdFlightState.Perched;
                        _flightStateTimer = 6.0f + _random.NextSingle() * 8.0f;
                        OwlSleeping = Species == MobSpecies.Owl && world.Time.SunlightLevel >= 10;
                    }
                    else if (by > 1 && world.GetBlock(bx, by - 1, bz) == BlockType.Air)
                    {
                        FlightState = BirdFlightState.Flying;
                        _takeoffClimbSeconds = 0.25f;
                        Vector3 pref = new(-MathF.Sin(Yaw), 0f, -MathF.Cos(Yaw));
                        _flightTarget = TryFindNearbyPerch(world, pref, out Vector3 p) ? p : PickSoaringTarget(world, Species is MobSpecies.Raven or MobSpecies.Owl);
                        _hasFlightTarget = true;
                        _flightStateTimer = 5.0f + _random.NextSingle() * 4.0f;
                    }
                    else
                    {
                        _flightStateTimer = 2.0f + _random.NextSingle() * 2.5f;
                    }
                }
            }
            if (FlightState is BirdFlightState.Flying or BirdFlightState.Perched)
            {
                UpdateBirdFlight(world, dt);
                return;
            }
            if (Species == MobSpecies.Owl && world.Time.SunlightLevel >= 10 && (_flightStateTimer -= dt) <= 0f)
            {
                StartleToFlight(new Vector3(-MathF.Sin(Yaw), 0f, -MathF.Cos(Yaw)), world);
                return;
            }
            if (Grounded && !steering.HasValue && (_flightStateTimer -= dt) <= 0f)
            {
                Vector3 pref = new(-MathF.Sin(Yaw), 0f, -MathF.Cos(Yaw));
                _flightTarget = TryFindNearbyPerch(world, pref, out Vector3 perch)
                    ? perch
                    : PickSoaringTarget(world, Species is MobSpecies.Raven or MobSpecies.Owl);
                _hasFlightTarget = true;
                FlightState = BirdFlightState.Flying;
                _takeoffClimbSeconds = 0.85f;
                _flightStateTimer = 5.5f + _random.NextSingle() * 3.5f;
                return;
            }
            if (Grounded && !Walking && (_peckCooldown -= dt) <= 0f)
            {
                PeckTimer = 0.55f;
                _peckCooldown = 2.5f + _random.NextSingle() * 4.0f;
            }
        }
        else if (MobDefinitions.IsGroundGameBird(Species))
        {
            if (FlightState == BirdFlightState.FlutterGlide)
            {
                UpdateFlutterGlide(world, dt);
                return;
            }
            if (Grounded && !Walking && (_peckCooldown -= dt) <= 0f)
            {
                PeckTimer = 0.65f;
                _peckCooldown = 2.5f + _random.NextSingle() * 4.5f;
            }
            if (Species == MobSpecies.Turkey && (_flareCooldown -= dt) <= 0f)
            {
                TailFlare = 1.0f;
                _flareCooldown = 7.0f + _random.NextSingle() * 6.0f;
            }
        }
        else if (Species == MobSpecies.Rabbit && Grounded && (_wandering || _panicSeconds > 0f || steering.HasValue))
        {
            _rabbitHopTimer -= dt;
            if (_rabbitHopTimer <= 0f)
            {
                _velocity.Y = _panicSeconds > 0f ? 4.9f : 4.2f;
                if (_panicSeconds > 0f)
                {
                    float zigzag = (_random.Next(2) == 0 ? 1f : -1f) * 0.48f;
                    float a = MathF.Atan2(-_panicDirection.X, -_panicDirection.Z) + zigzag;
                    _panicDirection = new Vector3(-MathF.Sin(a), 0f, -MathF.Cos(a));
                }
                _rabbitHopTimer = _panicSeconds > 0f ? 0.42f + _random.NextSingle() * 0.25f : 0.95f + _random.NextSingle() * 1.15f;
            }
        }

        bool isSlime = Species == MobSpecies.Slime;
        bool inLava = Lava.Intersects(world, Bounds);
        bool swimming = Water.Intersects(world, Bounds, out Vector3 current);
        IsSwimming = swimming;
        bool inDanger = !isSlime && IsInDangerCell(world);
        bool allowWaterForMove = swimming || allowDeepWater || Species is MobSpecies.MarshFrog or MobSpecies.Slime;
        bool avoidDaylight = !steering.HasValue && MobDefinitions.IsHostile(Species) && world.Time.SunlightLevel > 0 && IsShelteredFromDaylight(world);

        if (isSlime)
        {
            if (inLava) Burning.Reset();
            if (SlimeChilled && !steering.HasValue)
            {
                _wandering = false;
                steering = Vector3.Zero;
            }
        }

        // Handle Mountain Goat telegraphed charge windup & active sprint.
        bool goatCharging = false;
        if (Species == MobSpecies.MountainGoat)
        {
            if (ChargeWindupSeconds > 0f)
            {
                ChargeWindupSeconds = Math.Max(0f, ChargeWindupSeconds - dt);
                if (ChargeWindupSeconds <= 0f) ChargeActiveSeconds = 1.1f;
                steering = Vector3.Zero;
                _wandering = false;
            }
            else if (ChargeActiveSeconds > 0f)
            {
                ChargeActiveSeconds = Math.Max(0f, ChargeActiveSeconds - dt);
                steering = ChargeDirection;
                speedMultiplier = 2.4f;
                goatCharging = true;
            }
        }

        // Hop-only locomotion for Slimes (land & water/lava) and Marsh Frogs (land; water uses normal swimming).
        bool hopOnly = isSlime || (Species == MobSpecies.MarshFrog && !swimming);
        // Desert Fox playful pounce-hop.
        if (Species == MobSpecies.DesertFox && Grounded && _nextPounceCooldown <= 0f && (_wandering || steering.HasValue))
        {
            _nextPounceCooldown = 4.5f + _random.NextSingle() * 4.5f;
            _velocity.Y = 4.6f;
        }

        float jumpImpulse = Species == MobSpecies.MountainGoat ? 8.2f : JumpSpeed;

        if ((_decisionSeconds -= dt) <= 0)
        {
            _wandering = !_wandering;
            _decisionSeconds = 1 + _random.NextSingle() * (_wandering ? 4 : 3);
            if (_wandering && _panicSeconds <= 0f)
            {
                float chosenYaw = _random.NextSingle() * MathHelper.TwoPi - MathHelper.Pi;
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    float candidateYaw = attempt == 0 ? chosenYaw : _random.NextSingle() * MathHelper.TwoPi - MathHelper.Pi;
                    Vector3 candidateDir = new(-MathF.Sin(candidateYaw), 0, -MathF.Cos(candidateYaw));
                    if (inDanger || !Grounded || IsDirectionSafe(world, candidateDir, HalfWidth + 0.6f, swimming, avoidDaylight))
                    { chosenYaw = candidateYaw; break; }
                }
                Yaw = chosenYaw;
            }
        }
        Vector3 before = Position;
        Vector3 walking = Vector3.Zero;
        bool panickingNow = _panicSeconds > 0f && !steering.HasValue;
        if (panickingNow)
        {
            Vector3 fleeDir = _panicDirection;
            fleeDir.Y = 0;
            if (fleeDir.LengthSquared() < 0.000001f)
                fleeDir = new Vector3(-MathF.Sin(Yaw), 0, -MathF.Cos(Yaw));
            else fleeDir.Normalize();
            if (Grounded && !inDanger && !IsDirectionSafe(world, fleeDir, HalfWidth + 0.6f, swimming))
            {
                if (TryChooseSafeDirection(world, fleeDir, HalfWidth + 0.6f, swimming, out Vector3 safeFlee))
                {
                    fleeDir = safeFlee;
                    _panicDirection = safeFlee;
                }
                else fleeDir = Vector3.Zero;
            }
            walking = fleeDir * (Definition.WalkSpeed * 1.60f);
            if (fleeDir.LengthSquared() > 0.001f) Yaw = MathF.Atan2(-fleeDir.X, -fleeDir.Z);
        }
        else if (steering.HasValue)
        {
            Vector3 desired = steering.Value; desired.Y = 0;
            float mag = desired.Length();
            if (mag > 1f) desired /= mag;
            if (mag > 0.001f)
            {
                Yaw = MathF.Atan2(-desired.X, -desired.Z);
                if (Grounded && !inDanger && !IsDirectionSafe(world, desired, HalfWidth + 0.55f, allowWaterForMove))
                {
                    float baseYaw = MathF.Atan2(-desired.X, -desired.Z);
                    float speedFactor = Math.Min(1f, mag);
                    bool found = false;
                    for (int i = 0; i < SteerDeflectOffsets.Length; i++)
                    {
                        float angle = baseYaw + SteerDeflectOffsets[i];
                        Vector3 alt = new(-MathF.Sin(angle), 0, -MathF.Cos(angle));
                        if (IsDirectionSafe(world, alt, HalfWidth + 0.55f, allowWaterForMove))
                        {
                            desired = alt * speedFactor;
                            found = true;
                            break;
                        }
                    }
                    if (!found) desired = Vector3.Zero;
                }
            }
            walking = desired * (Definition.WalkSpeed * speedMultiplier);
        }
        else if (_wandering)
        {
            Vector3 wanderDir = new(-MathF.Sin(Yaw), 0, -MathF.Cos(Yaw));
            if (Grounded && !inDanger && !IsDirectionSafe(world, wanderDir, HalfWidth + 0.6f, swimming, avoidDaylight))
            {
                if (TryChooseSafeDirection(world, wanderDir, HalfWidth + 0.6f, swimming, out Vector3 safeWander, avoidDaylight: avoidDaylight))
                {
                    wanderDir = safeWander;
                    Yaw = MathF.Atan2(-safeWander.X, -safeWander.Z);
                }
                else
                {
                    wanderDir = Vector3.Zero;
                    _wandering = false;
                    _decisionSeconds = 0.75f;
                }
            }
            walking = wanderDir * Definition.WalkSpeed;
        }
        separation.Y = 0;
        float sepLenSq = separation.LengthSquared();
        if (sepLenSq > 0.0001f)
        {
            float sepLen = MathF.Sqrt(sepLenSq);
            if (sepLen > 0.65f) separation *= 0.65f / sepLen;
            if (!Grounded || inDanger || IsDirectionSafe(world, separation, HalfWidth + 0.55f, allowWaterForMove, avoidDaylight))
                walking += separation * Definition.WalkSpeed;
        }
        Vector3 hopIntent = Vector3.Zero;
        if (hopOnly)
        {
            hopIntent = walking;
            hopIntent.Y = 0f;
            walking = Vector3.Zero;
            bool canLaunch = Grounded || (isSlime && (swimming || inLava));
            if (canLaunch)
            {
                if (_hopPauseSeconds > 0f && HurtSeconds <= 0.2f)
                {
                    float restDamp = MathF.Exp(-24f * dt);
                    _velocity.X *= restDamp;
                    _velocity.Z *= restDamp;
                    if (MathF.Abs(_velocity.X) < 0.01f) _velocity.X = 0f;
                    if (MathF.Abs(_velocity.Z) < 0.01f) _velocity.Z = 0f;
                }
                _hopPauseSeconds -= dt;
                bool wantHop = hopIntent.LengthSquared() > 0.0001f && !(isSlime && SlimeChilled);
                if (wantHop)
                {
                    float intentSpeed = hopIntent.Length();
                    Vector3 dir = hopIntent / intentSpeed;
                    Yaw = MathF.Atan2(-dir.X, -dir.Z);
                    if (_hopPauseSeconds <= 0f)
                    {
                        float hopHoriz = Math.Clamp(intentSpeed * (isSlime ? 1.55f : 1.75f), isSlime ? 1.8f : 2.1f, isSlime ? 4.0f : 4.4f);
                        _velocity.X = dir.X * hopHoriz;
                        _velocity.Z = dir.Z * hopHoriz;
                        // Apex ~1.25 / ~1.21 blocks (Gravity=18), clearing a full 1-block ledge even from flush contact.
                        _velocity.Y = isSlime ? 6.7f : 6.6f;
                        _hopPauseSeconds = isSlime ? 0.55f + _random.NextSingle() * 0.45f : 0.65f + _random.NextSingle() * 0.85f;
                        HopCrouch = 0f;
                    }
                    else if (Grounded && _hopPauseSeconds <= 0.18f)
                    {
                        HopCrouch = Math.Clamp(1f - (_hopPauseSeconds / 0.18f), 0f, 1f);
                    }
                    else HopCrouch *= MathF.Exp(-10f * dt);
                }
                else HopCrouch *= MathF.Exp(-10f * dt);
            }
            else HopCrouch *= MathF.Exp(-10f * dt);
            if (HopCrouch < 0.005f) HopCrouch = 0f;
        }
        else
        {
            HopCrouch *= MathF.Exp(-10f * dt);
            if (HopCrouch < 0.005f) HopCrouch = 0f;
        }
        if (isSlime && (swimming || inLava))
        {
            // Buoyant: keep Slimes bobbing cleanly right across Water and Lava surfaces!
            bool deep = Water.Intersects(world, new BoundingBox(Position + new Vector3(-0.2f, 0.25f, -0.2f), Position + new Vector3(0.2f, 0.45f, 0.2f)))
                || Lava.Intersects(world, new BoundingBox(Position + new Vector3(-0.2f, 0.25f, -0.2f), Position + new Vector3(0.2f, 0.45f, 0.2f)));
            _velocity.Y = deep ? Math.Max(3.6f, _velocity.Y + 8f * dt) : Math.Max(0.0f, _velocity.Y - Gravity * 0.45f * dt);
        }
        else if (swimming)
        {
            walking *= Species == MobSpecies.MarshFrog ? 0.9f : 0.45f;
            bool submerged = Water.Intersects(world, new BoundingBox(Position + new Vector3(-0.1f, Height * 0.55f, -0.1f),
                Position + new Vector3(0.1f, Height * 0.65f, 0.1f)));
            _velocity.Y = submerged ? Math.Max(1.5f, _velocity.Y - 4 * dt) : Math.Max(-2, _velocity.Y * MathF.Exp(-3 * dt) - 4 * dt);
        }
        else _velocity.Y = Math.Max(-40, _velocity.Y - Gravity * dt);
        Vector3 displacement = (walking + _velocity + current*Water.CurrentSpeed) * dt;
        int steps = Math.Max(1, (int)MathF.Ceiling(displacement.Length() / 0.15f));
        Vector3 step = displacement / steps;
        Grounded = false;
        bool blocked = false;
        for (int i = 0; i < steps; i++)
        {
            blocked |= MoveAxis(world, step.X, 0);
            blocked |= MoveAxis(world, step.Z, 2);
            if (MoveAxis(world, step.Y, 1))
            {
                if (step.Y < 0) Grounded = true;
                step.Y = 0; _velocity.Y = 0;
            }
        }
        if (!_wasGrounded && Grounded)
        {
            LandingSquash = 1f;
            if (hopOnly && HurtSeconds <= 0.2f) { _velocity.X = 0f; _velocity.Z = 0f; }
        }
        else LandingSquash *= MathF.Exp(-9f * dt);
        if (LandingSquash < 0.005f) LandingSquash = 0f;
        _wasGrounded = Grounded;
        if (Grounded || steering.HasValue || swimming) _wanderHopping = false;
        if (blocked && steering.HasValue)
        {
            if (Species == MobSpecies.Spider)
                _velocity.Y = Grounded && CanWanderHop(world, walking) ? 5.5f : 3.8f;
            else if (Grounded && !goatCharging)
                _velocity.Y = jumpImpulse;
        }
        if (blocked && goatCharging && HornsRemaining > 0)
        {
            int px = (int)MathF.Floor(Position.X + ChargeDirection.X * (HalfWidth + 0.35f));
            int py = (int)MathF.Floor(Position.Y + 0.6f);
            int pz = (int)MathF.Floor(Position.Z + ChargeDirection.Z * (HalfWidth + 0.35f));
            BlockType hitBlock = world.GetBlock(px, py, pz);
            if (hitBlock is BlockType.Stone or BlockType.Cobblestone || WoodContent.IsLog(hitBlock))
            {
                if (TrySnapHorn())
                    world.LiveDrops?.TrySpawn(new MDSM.Inventories.ItemStack(WildlifeContent.GoatHorn, 1), Position + Vector3.Up * 0.8f, 0.3f);
                world.Sounds?.Block(SoundKind.Hit, hitBlock, world.Center(world.GlobalCell(px, py, pz)));
                StopCharge();
            }
        }
        if (blocked && (_wandering || panickingNow) && !steering.HasValue)
        {
            // A small swimming hop lets wandering mobs leave a one-block shore instead of getting trapped.
            if (swimming) { _velocity.Y = Math.Max(_velocity.Y, 4.5f); _shoreHopSeconds = 0.7f; }
            else if (panickingNow)
            {
                if (Grounded && _panicTurnCooldown <= 0f)
                {
                    _panicTurnCooldown = 0.35f;
                    Vector3 moveIntent = hopOnly ? hopIntent : walking;
                    if (CanWanderHop(world, moveIntent))
                        _velocity.Y = hopOnly ? (isSlime ? 6.7f : 6.6f) : JumpSpeed;
                    else if (TryChooseSafeDirection(world, moveIntent, HalfWidth + 0.6f, swimming, out Vector3 safeEscape, requireAway: true))
                    {
                        _panicDirection = safeEscape;
                        Yaw = MathF.Atan2(-safeEscape.X, -safeEscape.Z);
                    }
                    else
                    {
                        Yaw = MathHelper.WrapAngle(Yaw + MathHelper.Pi + (_random.NextSingle() - 0.5f) * MathHelper.PiOver2);
                        _panicDirection = new Vector3(-MathF.Sin(Yaw), 0, -MathF.Cos(Yaw));
                    }
                }
            }
            else if (_shoreHopSeconds == 0)
            {
                // Decide once at a grounded encounter, not once per blocked frame.
                // Keep the chosen heading throughout the airborne part of a hop.
                if (Grounded && !_wanderHopping && _obstacleChoiceSeconds == 0)
                {
                    _obstacleChoiceSeconds = .5f; // Bounded retries if enclosed or caught at a corner.
                    Vector3 moveIntent = hopOnly ? hopIntent : walking;
                    if (CanWanderHop(world, moveIntent) && (!avoidDaylight || IsDirectionSafe(world, moveIntent, HalfWidth + 0.6f, swimming, avoidDaylight: true)) && _random.Next(2) == 0)
                    { _velocity.Y = hopOnly ? (isSlime ? 6.7f : 6.6f) : jumpImpulse; _wanderHopping = true; _decisionSeconds = Math.Max(_decisionSeconds, .9f); }
                    else if (TryChooseSafeDirection(world, moveIntent, HalfWidth + 0.6f, swimming, out Vector3 safeTurn, requireAway: true, avoidDaylight: avoidDaylight))
                    {
                        Yaw = MathF.Atan2(-safeTurn.X, -safeTurn.Z);
                        _decisionSeconds = Math.Max(_decisionSeconds, 1);
                    }
                    else
                    {
                        Yaw = MathHelper.WrapAngle(Yaw + MathHelper.Pi + (_random.NextSingle() - .5f) * MathHelper.PiOver2);
                        _decisionSeconds = Math.Max(_decisionSeconds, 1);
                    }
                }
            }
        }
        float decay = Grounded
            ? MathF.Exp(-(hopOnly ? 24f : 5.5f) * dt)
            : MathF.Exp(-(hopOnly ? 0.85f : 3.2f) * dt);
        if (!(hopOnly && Grounded && HurtSeconds <= 0.2f)) { _velocity.X *= decay; _velocity.Z *= decay; }
        if (hopOnly && Grounded && HurtSeconds <= 0.2f)
        {
            if (MathF.Abs(_velocity.X) < 0.01f) _velocity.X = 0f;
            if (MathF.Abs(_velocity.Z) < 0.01f) _velocity.Z = 0f;
        }
        if (Position.Y < -16) { Position = new Vector3(Position.X, -16, Position.Z); _velocity.Y = 0; }
        float distance = new Vector2(Position.X - before.X, Position.Z - before.Z).Length();
        Walking = !hopOnly && distance > 0.00001f;
        if (Walking)
        {
            float speed = dt > 0.0001f ? distance / dt : 0f;
            float speedRatio = Definition.WalkSpeed > 0.01f ? speed / Definition.WalkSpeed : 1f;
            float sprintDamp = speedRatio > 1.05f ? 1f / (1f + 0.25f * (speedRatio - 1.05f)) : 1f;
            float phaseStep = distance * WalkPhasePerBlock(Species, Baby) * sprintDamp;
            if (phaseStep > 0f) WalkPhase = (WalkPhase + phaseStep) % MathHelper.TwoPi;
        }
        WalkBlend += ((Walking ? 1f : 0f) - WalkBlend) * (1f - MathF.Exp(-10f * dt));
        if(Grounded && Walking && world.Sounds?.Nearby(Position,16)==true)
        {
            _stepSoundDistance+=distance;float stride=Species==MobSpecies.Chicken?.65f:1.7f;
            if(_stepSoundDistance>=stride){_stepSoundDistance%=stride;world.Sounds.Block(SoundKind.Step,BlockSounds.Surface(world,Position),Position,.35f);}
        }
    }

    private bool CanWanderHop(World world, Vector3 walking)
    {
        walking.Y = 0;
        if (walking.LengthSquared() < .0001f) return false;
        walking.Normalize();
        Vector3 ahead = Position + walking * .25f;
        BoundingBox probe = new(ahead + new Vector3(-HalfWidth,0,-HalfWidth), ahead + new Vector3(HalfWidth,Height,HalfWidth));
        bool obstacleFound = false;
        Span<BoundingBox> boxes = stackalloc BoundingBox[9];
        for (int x=Math.Max(world.LocalMinX,(int)MathF.Floor(probe.Min.X));x<=Math.Min(world.LocalMaxX-1,(int)MathF.Floor(probe.Max.X));x++)
        for (int y=Math.Max(0,(int)MathF.Floor(probe.Min.Y)-1);y<=Math.Min(World.Height-1,(int)MathF.Floor(probe.Max.Y));y++)
        for (int z=Math.Max(world.LocalMinZ,(int)MathF.Floor(probe.Min.Z));z<=Math.Min(world.LocalMaxZ-1,(int)MathF.Floor(probe.Max.Z));z++)
        {
            int count = world.BlockBoxes(world.GlobalCell(x,y,z), boxes, true);
            for (int i=0;i<count;i++)
                if (World.Overlaps(probe,boxes[i]))
                {
                    obstacleFound = true;
                    if (boxes[i].Max.Y > Position.Y + 1.001f) return false;
                }
        }
        if (!obstacleFound) return false; // Finite boundaries are not jumpable obstacles.
        float jSpeed = Species == MobSpecies.MountainGoat ? 8.2f : JumpSpeed;
        float rise = jSpeed * jSpeed / (2 * Gravity);
        BoundingBox overhead = Bounds; overhead.Max.Y += rise;
        if (world.IntersectsSolid(overhead)) return false;
        probe.Min.Y += rise; probe.Max.Y += rise;
        return !world.IntersectsSolid(probe);
    }

    private static float BeforeFace(float face, float offset)
    {
        float position = face - offset;
        return position + offset > face ? MathF.BitDecrement(position) : position;
    }

    private static float AfterFace(float face, float offset)
    {
        float position = face + offset;
        return position - offset < face ? MathF.BitIncrement(position) : position;
    }

    private bool MoveAxis(World world, float amount, int axis)
    {
        if (amount == 0) return false;
        Vector3 next = Position;
        if (axis == 0) next.X = Math.Clamp(next.X + amount, world.LocalMinX + HalfWidth, world.LocalMaxX - HalfWidth);
        else if (axis == 2) next.Z = Math.Clamp(next.Z + amount, world.LocalMinZ + HalfWidth, world.LocalMaxZ - HalfWidth);
        else next.Y += amount;
        BoundingBox bounds = new(next+new Vector3(-HalfWidth,0,-HalfWidth),next+new Vector3(HalfWidth,Height,HalfWidth));
        Span<BoundingBox> boxes=stackalloc BoundingBox[9];
        CacheCollisionCells(world, bounds);
        bool blocked = axis == 0 ? next.X != Position.X + amount : axis == 2 && next.Z != Position.Z + amount;
        for (int x = Math.Max(world.LocalMinX, (int)MathF.Floor(bounds.Min.X)); x <= Math.Min(world.LocalMaxX - 1, (int)MathF.Floor(bounds.Max.X)); x++)
        for (int y = Math.Max(0, (int)MathF.Floor(bounds.Min.Y)-1); y <= Math.Min(World.Height - 1, (int)MathF.Floor(bounds.Max.Y)); y++)
        for (int z = Math.Max(world.LocalMinZ, (int)MathF.Floor(bounds.Min.Z)); z <= Math.Min(world.LocalMaxZ - 1, (int)MathF.Floor(bounds.Max.Z)); z++)
        {
            if (!_solidCells[((y - _minY) * _cacheDepth + z - _minZ) * _cacheWidth + x - _minX]) continue;
            int count=world.BlockBoxes(world.GlobalCell(x,y,z),boxes,true);for(int box=0;box<count;box++)
            {
                BoundingBox obstacle=boxes[box];if(!World.Overlaps(bounds,obstacle))continue;
                blocked = true;
                if (axis == 0)
                    next.X = amount > 0
                        ? Math.Clamp(BeforeFace(obstacle.Min.X, HalfWidth), Position.X, next.X)
                        : Math.Clamp(AfterFace(obstacle.Max.X, HalfWidth), next.X, Position.X);
                else if (axis == 2)
                    next.Z = amount > 0
                        ? Math.Clamp(BeforeFace(obstacle.Min.Z, HalfWidth), Position.Z, next.Z)
                        : Math.Clamp(AfterFace(obstacle.Max.Z, HalfWidth), next.Z, Position.Z);
                else
                    next.Y = amount > 0
                        ? Math.Clamp(BeforeFace(obstacle.Min.Y, Height), Position.Y, next.Y)
                        : Math.Clamp(obstacle.Max.Y, next.Y, Position.Y);
                bounds = new(next + new Vector3(-HalfWidth, 0, -HalfWidth), next + new Vector3(HalfWidth, Height, HalfWidth));
            }
        }
        Position = next;
        return blocked;
    }

    private void CacheCollisionCells(World world, BoundingBox bounds)
    {
        int minX = (int)MathF.Floor(bounds.Min.X), minY = (int)MathF.Floor(bounds.Min.Y)-1, minZ = (int)MathF.Floor(bounds.Min.Z);
        int maxX = (int)MathF.Floor(bounds.Max.X), maxY = (int)MathF.Floor(bounds.Max.Y), maxZ = (int)MathF.Floor(bounds.Max.Z);
        if (_cacheRevision == world.Revision && _cacheOriginX == world.OriginX && _cacheOriginZ == world.OriginZ
            && minX >= _minX && minY >= _minY && minZ >= _minZ
            && maxX <= _maxX && maxY <= _maxY && maxZ <= _maxZ) return;
        _cacheOriginX = world.OriginX; _cacheOriginZ = world.OriginZ;
        _minX = (int)MathF.Floor(bounds.Min.X - .25f); _maxX = (int)MathF.Floor(bounds.Max.X + .25f);
        _minY = (int)MathF.Floor(bounds.Min.Y)-1; _maxY = (int)MathF.Floor(bounds.Max.Y + .25f);
        _minZ = (int)MathF.Floor(bounds.Min.Z - .25f); _maxZ = (int)MathF.Floor(bounds.Max.Z + .25f);
        _cacheWidth = _maxX - _minX + 1; _cacheDepth = _maxZ - _minZ + 1;
        int i = 0;
        for (int y = _minY; y <= _maxY; y++) for (int z = _minZ; z <= _maxZ; z++) for (int x = _minX; x <= _maxX; x++)
            _solidCells[i++] = world.IsSolid(x, y, z);
        _cacheRevision = world.Revision;
    }
}
