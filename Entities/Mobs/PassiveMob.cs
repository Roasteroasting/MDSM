using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;
using MDSM.Audio;
using MDSM.Gameplay;

namespace MDSM.Entities;

public enum BirdFlightState : byte { Ground = 0, Perched = 1, Flying = 2, FlutterGlide = 3 }

public sealed partial class PassiveMob
{
    private const float Gravity = 18, JumpSpeed = 6.5f;
    public MobSpecies Species { get; }
    public MobArchetype Archetype { get; }
    public bool HasImmunity(MobImmunities flag) => Archetype.HasImmunity(flag);
    public Guid Id { get; internal set; }
    public LeashState Leash { get; internal set; }
    internal uint LeashOwnerPeerId { get; set; }
    internal uint NetworkId { get; set; }
    public MobDefinition Definition { get; }
    private float HalfWidth => !Baby ? Definition.HalfWidth : Archetype.BabyHalfWidth;
    private float Height => !Baby ? Definition.Height : Archetype.BabyHeight;
    internal float EffectiveHalfWidth => HalfWidth;
    internal float EffectiveHeight => Height;
    public bool IsPanicking => _panicSeconds > 0f;

    private FramedPosition _pose;
    private MDSM.Worlds.Streaming.WorldPosition _remoteTarget;
    private float _remoteTargetYaw;
    private bool _remoteHasTarget;
    public Vector3 Position { get => _pose.Local; private set => _pose.Local = value; }
    public MDSM.Worlds.Streaming.WorldPosition AbsolutePosition => _pose.Absolute;
    internal void Bind(World world) => _pose.Bind(world);
    internal void SetAbsolute(MDSM.Worlds.Streaming.WorldPosition position) { _pose.SetAbsolute(position); _cacheRevision = -1; }
    internal void FrameChanged() => _cacheRevision = -1;

    public float Yaw { get; private set; }
    public int Health { get; private set; }
    public bool IsDead => Health == 0;
    public bool Grounded { get; private set; }
    public bool IsSwimming { get; private set; }
    private bool _wasInWater;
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
    public BurningStatus Burning { get; } = new();
    public double EggSeconds { get; private set; }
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
    public MDSM.Inventories.ItemId MouthItem { get; internal set; }
    public float DiscontentSeconds { get; internal set; }
    public BirdFlightState FlightState { get; internal set; }
    public float WingFlapPhase { get; internal set; }
    public float FlightBank { get; internal set; }
    public bool OwlSleeping { get; internal set; }
    public float PeckTimer { get; internal set; }
    public float TailFlare { get; internal set; }
    public bool IsStalking { get; internal set; }
    public float AggroSeconds { get; internal set; }
    public float AttackCooldown { get; internal set; }
    public float CrowdSeconds { get; internal set; }
    public float ChargeWindupSeconds { get; internal set; }
    public float ChargeActiveSeconds { get; internal set; }
    public Vector3 ChargeDirection { get; internal set; }
    public float HeadTilt { get; internal set; }
    public bool IsSlimeSplit => Species == MobSpecies.Slime && SlimeSplitSeconds > 0f;
    public bool IsAggro => AggroSeconds > 0f;
    public bool IsCharging => ChargeActiveSeconds > 0f;
    public bool IsChargeWindingUp => ChargeWindupSeconds > 0f;
    internal bool ReadyForRandomCharge => _nextChargeCooldown <= 0f;
    public bool EggReady => _eggReady;
    public bool Baby => BabySeconds > 0;

    public BoundingBox Bounds => new(Position + new Vector3(-HalfWidth, 0, -HalfWidth), Position + new Vector3(HalfWidth, Height, HalfWidth));
    public BoundingBox RenderBounds
    {
        get
        {
            float radius = Baby ? Species == MobSpecies.Cow ? .75f : Species == MobSpecies.Chicken ? .5f : .7f : Species switch { MobSpecies.Cow => 1.2f, MobSpecies.Pig => 1.05f, MobSpecies.Sheep => 1.0f, MobSpecies.Chicken => .75f, MobSpecies.Spider => 1.25f, MobSpecies.GrizzlyBear => 1.45f, MobSpecies.Deer => 1.15f, MobSpecies.Wolf or MobSpecies.Coyote => 1.25f, MobSpecies.Slime => IsSlimeSplit ? 1.35f : .9f, MobSpecies.Tiger => 1.55f, MobSpecies.Rabbit => .65f, MobSpecies.Pheasant => 1.05f, MobSpecies.Turkey => .95f, MobSpecies.Robin or MobSpecies.Cardinal or MobSpecies.BlueJay or MobSpecies.Goldfinch => .55f, MobSpecies.Crow => .75f, MobSpecies.Raven => .95f, MobSpecies.Owl => .80f, MobSpecies.Fairy => .85f, _ => MathF.Max(1.05f, HalfWidth + 0.4f) };
            float height = Baby ? Height + .15f : Species switch { MobSpecies.Chicken => 1.12f, MobSpecies.Cow => 1.88f, MobSpecies.Deer => 1.85f, MobSpecies.Zombie or MobSpecies.Skeleton => 1.95f, MobSpecies.Rabbit => 0.98f, MobSpecies.Tiger => 1.45f, MobSpecies.Pheasant => 1.15f, MobSpecies.Turkey => 1.38f, MobSpecies.Robin or MobSpecies.Cardinal or MobSpecies.BlueJay or MobSpecies.Goldfinch => 0.92f, MobSpecies.Crow => 1.05f, MobSpecies.Raven => 1.22f, MobSpecies.Owl => 1.22f, MobSpecies.Fairy => 1.05f, _ => Height + .22f };
            return new(Position + new Vector3(-radius, 0, -radius), Position + new Vector3(radius, height, radius));
        }
    }

    // Reflection-tested private fields preserved by exact name:
    // _wandering, _decisionSeconds, _velocity, _cacheRevision, _hopPauseSeconds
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
    private float _idleSoundSeconds, _stepSoundDistance;
    private uint _soundSeed;
    private readonly float _fairyHoverPhase;
    private float _hopPauseSeconds;
    private float _nextChargeCooldown = 6f;
    private float _nextPounceCooldown = 5f;
    private double _forageSeconds;
    private int _cacheRevision = -1;

    internal PassiveMob(MobState state, int aiSeed)
    {
        Species = state.Species;
        Archetype = MobRegistry.Get(Species);
        Id = state.Id;
        Leash = state.Leash;
        Definition = Archetype.Definition;
        Position = state.Position; Yaw = state.Yaw; Health = state.Health;
        _soundSeed = unchecked((uint)aiSeed + (uint)Species * 997 + 1);
        _fairyHoverPhase = (aiSeed & 0xFF) * 0.07f;
        ResetIdleSound();
        Sheared = state.Sheared; WoolSeconds = state.WoolSeconds;
        BabySeconds = state.BabySeconds; LoveSeconds = state.LoveSeconds; BreedCooldown = state.BreedCooldown; Bred = state.Bred;
        EggSeconds = state.EggSeconds; _eggReady = EggSeconds == 0;
        SlimeColor = (byte)(state.SlimeColor & 15);
        SlimeTamed = state.Species == MobSpecies.Slime && state.SlimeTamed;
        SlimeChilled = state.Species == MobSpecies.Slime && SlimeTamed && state.SlimeChilled;
        CustomName = (state.Species == MobSpecies.Slime || Archetype.IsBoss) ? WildlifeContent.SanitizeCustomName(state.CustomName) : null;
        HornsRemaining = state.Species == MobSpecies.MountainGoat ? (byte)Math.Min(state.HornsRemaining, (byte)2) : (byte)0;
        CoatVariant = state.CoatVariant;
        MouthItem = state.Species == MobSpecies.DesertFox && !Baby && IsValidFoxMouthItem(state.MouthItem) ? state.MouthItem : default;
        Burning.Restore(state.Burning);
        _random = new Random(aiSeed);
        _decisionSeconds = 0.5f + _random.NextSingle() * 2;
        _hopPauseSeconds = 0.4f + _random.NextSingle() * 1.1f;
        _flightStateTimer = 2.0f + _random.NextSingle() * 6.0f;
        if (Species == MobSpecies.Fairy) FlightState = BirdFlightState.Flying;
        _rabbitHopTimer = 0.6f + _random.NextSingle() * 1.4f;
        _peckCooldown = 2.0f + _random.NextSingle() * 4.0f;
        _flareCooldown = 4.0f + _random.NextSingle() * 6.0f;
        _forageSeconds = 180.0 + _random.NextDouble() * 180.0;
    }

    public static bool IsValidFoxMouthItem(MDSM.Inventories.ItemId item)
        => item == MDSM.Inventories.Items.Flint
        || item == MDSM.Inventories.Items.Bone
        || item == WildlifeContent.CopperNugget
        || item == WildlifeContent.IronNugget
        || item == WildlifeContent.DiamondNugget
        || item == WildlifeContent.TungstenNugget;

    internal static byte EncodeFoxMouthItem(MDSM.Inventories.ItemId item)
    {
        if (item == MDSM.Inventories.Items.Flint) return 1;
        if (item == MDSM.Inventories.Items.Bone) return 2;
        if (item == WildlifeContent.CopperNugget) return 3;
        if (item == WildlifeContent.IronNugget) return 4;
        if (item == WildlifeContent.DiamondNugget) return 5;
        if (item == WildlifeContent.TungstenNugget) return 6;
        return 0;
    }

    internal static MDSM.Inventories.ItemId DecodeFoxMouthItem(byte code) => code switch
    {
        1 => MDSM.Inventories.Items.Flint,
        2 => MDSM.Inventories.Items.Bone,
        3 => WildlifeContent.CopperNugget,
        4 => WildlifeContent.IronNugget,
        5 => WildlifeContent.DiamondNugget,
        6 => WildlifeContent.TungstenNugget,
        _ => default
    };

    internal void TriggerDiscontent()
    {
        DiscontentSeconds = 1.6f;
        _forageSeconds = 180.0 + _random.NextDouble() * 180.0;
    }

    public MobState CaptureState() => new(Species, Position, Yaw, Health, Sheared, WoolSeconds, BabySeconds, LoveSeconds, BreedCooldown, Bred, EggSeconds, Burning.Capture(), Id, Leash, SlimeColor, SlimeTamed, SlimeChilled, CustomName, HornsRemaining, CoatVariant, MouthItem);

    private void ResetIdleSound()
    {
        _soundSeed = unchecked(_soundSeed * 1664525 + 1013904223);
        _idleSoundSeconds = SoundCatalog.IdleDelay((int)Species, (_soundSeed >> 8) / 16777216f);
    }

    internal void LayEgg(float elapsed, DroppedItems items)
    {
        if (Species != MobSpecies.Chicken || Baby || IsDead || !float.IsFinite(elapsed) || elapsed <= 0) return;
        EggSeconds = Math.Max(0, EggSeconds - elapsed);
        if (EggSeconds > 0) return;
        if (!_eggReady)
        {
            if (_random.NextDouble() >= .5) { EggSeconds = 270 + _random.NextDouble() * 60; return; }
            _eggReady = true;
        }
        _eggRetry -= elapsed; if (_eggRetry > 0) return; _eggRetry = 5;
        if (items?.TrySpawn(new(MDSM.Inventories.Items.Egg, 1), Position + Vector3.Up * .25f, .5f) == true)
        { EggSeconds = 270 + _random.NextDouble() * 60; _eggReady = false; }
    }

    internal void Feed() { LoveSeconds = 60; }
    internal void RefuseFood() { BreedCooldown = 6; }
    internal void Parent() { LoveSeconds = 0; BreedCooldown = 300; }
    internal void Face(Vector3 direction) { if (direction.X * direction.X + direction.Z * direction.Z > .001f) Yaw = MathF.Atan2(-direction.X, -direction.Z); }

    internal void TickLife(float elapsed)
    {
        if (!float.IsFinite(elapsed) || elapsed <= 0) return;
        BabySeconds = Math.Max(0, BabySeconds - elapsed); LoveSeconds = Math.Max(0, LoveSeconds - elapsed); BreedCooldown = Math.Max(0, BreedCooldown - elapsed);
        if (Sheared) { WoolSeconds = Math.Max(0, WoolSeconds - elapsed); if (WoolSeconds <= 0) Sheared = false; }
        HurtSeconds = Math.Max(0, HurtSeconds - elapsed);
    }

    internal bool Shear()
    {
        if (Species != MobSpecies.Sheep || Sheared || IsDead || Baby) return false;
        Sheared = true; WoolSeconds = 180 + _random.NextDouble() * 180; return true;
    }

    internal bool TrySnapHorn()
    {
        if (Species != MobSpecies.MountainGoat || Baby || HornsRemaining == 0) return false;
        HornsRemaining--;
        return true;
    }

    public static BoundingBox BoundsAt(MobSpecies species, Vector3 feet)
    {
        MobDefinition definition = MobDefinitions.Get(species);
        return new(feet + new Vector3(-definition.HalfWidth, 0, -definition.HalfWidth),
            feet + new Vector3(definition.HalfWidth, definition.Height, definition.HalfWidth));
    }

    internal static float WalkPhasePerBlock(MobSpecies species, bool baby)
    {
        float baseRate = MobRegistry.TryGet(species, out var archetype) ? archetype.WalkPhasePerBlock : 3.0f;
        return baby ? baseRate * 1.45f : baseRate;
    }

    internal void ApplyRemoteState(World world, MDSM.Worlds.Streaming.WorldPosition position, float yaw, float walkPhase,
        bool walking, bool hurt, bool sheared, bool baby, int health, bool snap = false,
        MDSM.Inventories.ItemId mouthItem = default, bool discontent = false)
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
        if (Species == MobSpecies.DesertFox)
        {
            MouthItem = !baby && IsValidFoxMouthItem(mouthItem) ? mouthItem : default;
            if (discontent) DiscontentSeconds = MathF.Max(DiscontentSeconds, 1.2f);
        }
    }

    internal void InterpolateRemote(float elapsed)
    {
        if (!_remoteHasTarget || !float.IsFinite(elapsed) || elapsed <= 0) return;
        HurtSeconds = Math.Max(0, HurtSeconds - elapsed);
        if (DiscontentSeconds > 0f) DiscontentSeconds = MathF.Max(0f, DiscontentSeconds - elapsed);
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
}
