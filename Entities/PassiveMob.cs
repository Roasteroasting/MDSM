using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;
using MDSM.Audio;
using MDSM.Gameplay;

namespace MDSM.Entities;

public sealed class PassiveMob
{
    private const float Gravity = 18, JumpSpeed = 6.5f;
    public MobSpecies Species { get; }
    public Guid Id { get; internal set; }
    public LeashState Leash {get;internal set;}
    internal uint LeashOwnerPeerId { get; set; }
    internal uint NetworkId { get; set; }
    public MobDefinition Definition { get; }
    private float HalfWidth => !Baby?Definition.HalfWidth:Species switch{MobSpecies.Cow=>.32f,MobSpecies.Chicken=>.2f,_=>.3f};
    private float Height => !Baby?Definition.Height:Species switch{MobSpecies.Pig=>.8f,MobSpecies.Cow=>1.2f,MobSpecies.Sheep=>.95f,_=>.65f};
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
    public bool Walking { get; private set; }
    public float WalkPhase { get; private set; }
    public float AnimTime { get; private set; }
    public float HeadYawOffset { get; private set; }
    public float HeadPitch { get; private set; }
    public float WalkBlend { get; private set; }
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
    public bool Baby=>BabySeconds>0;
    public BoundingBox Bounds => new(Position+new Vector3(-HalfWidth,0,-HalfWidth),Position+new Vector3(HalfWidth,Height,HalfWidth));
    public BoundingBox RenderBounds
    {
        get
        {
            float radius=Baby?Species==MobSpecies.Cow?.75f:Species==MobSpecies.Chicken?.5f:.7f:Species switch{MobSpecies.Cow=>1.2f,MobSpecies.Pig=>1.05f,MobSpecies.Sheep=>1.0f,MobSpecies.Chicken=>.75f,MobSpecies.Spider=>1.25f,_=>1.05f};
            float height=Baby?Height+.15f:Species switch{MobSpecies.Chicken=>1.12f,MobSpecies.Cow=>1.88f,MobSpecies.Zombie or MobSpecies.Skeleton=>1.95f,_=>Height+.18f};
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
        Burning.Restore(state.Burning);
        _random = new Random(aiSeed);
        _decisionSeconds = 0.5f + _random.NextSingle() * 2;
    }

    public MobState CaptureState() => new(Species, Position, Yaw, Health,Sheared,WoolSeconds,BabySeconds,LoveSeconds,BreedCooldown,Bred,EggSeconds,Burning.Capture(),Id,Leash);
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
    {if(!Grounded)return;direction.Y=0;if(direction.LengthSquared()>.001f)direction.Normalize();_velocity=direction*2+Vector3.Up*5;}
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
    public static BoundingBox BoundsAt(MobSpecies species, Vector3 feet)
    {
        MobDefinition definition = MobDefinitions.Get(species);
        return new(feet + new Vector3(-definition.HalfWidth, 0, -definition.HalfWidth),
            feet + new Vector3(definition.HalfWidth, definition.Height, definition.HalfWidth));
    }

    internal void Damage(int amount, Vector3 away,bool knockback=true)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        if (IsDead || amount == 0) return;
        Health -= Math.Min(Health, amount);
        HurtSeconds = 0.25f;
        away.Y = 0;
        if (away.LengthSquared() > 0.000001f) away.Normalize();
        if(knockback)_velocity = away * 2.5f + Vector3.Up * 4;
        // Neither the idle/wander decision nor facing changes in response to damage.
    }
    internal void Knockback(Vector3 attacker)
    {
        if(IsDead)return;Vector3 away=Position-attacker;away.Y=0;
        if(away.LengthSquared()>.00001f)away.Normalize();_velocity=away*2.5f+Vector3.Up*4;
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

    internal void SetAnimationState(float animTime, float headYawOffset = 0f, float headPitch = 0f, float walkBlend = -1f)
    {
        AnimTime = Math.Max(0f, animTime);
        HeadYawOffset = Math.Clamp(headYawOffset, -1.05f, 1.05f);
        HeadPitch = Math.Clamp(headPitch, -0.55f, 0.55f);
        if (walkBlend >= 0f) WalkBlend = Math.Clamp(walkBlend, 0f, 1f);
    }

    internal void UpdateHeadTracking(float elapsed, Vector3? targetEye)
    {
        if (!float.IsFinite(elapsed) || elapsed <= 0f) return;
        float dt = Math.Min(elapsed, 0.1f);
        float desiredYaw = 0f, desiredPitch = 0f;
        if (targetEye.HasValue)
        {
            Vector3 eye = Position + Vector3.Up * (Height * 0.78f);
            Vector3 delta = targetEye.Value - eye;
            float distSq = delta.LengthSquared();
            if (distSq > 0.04f && distSq <= 8.5f * 8.5f)
            {
                float worldYaw = MathF.Atan2(-delta.X, -delta.Z);
                float relYaw = MathHelper.WrapAngle(worldYaw - Yaw);
                if (MathF.Abs(relYaw) <= 1.25f)
                {
                    float horiz = MathF.Sqrt(delta.X * delta.X + delta.Z * delta.Z);
                    // Positive X rotation tips forward (-Z) upward/downward? Check: (0,0,-1) * Rx(a) has y' = +sin(a).
                    // So looking UP (+delta.Y) needs positive X rotation.
                    desiredYaw = Math.Clamp(relYaw, -1.05f, 1.05f);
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
        }
        float smooth = 1f - MathF.Exp(-7f * dt);
        HeadYawOffset += (desiredYaw - HeadYawOffset) * smooth;
        HeadPitch += (desiredPitch - HeadPitch) * smooth;
    }

    internal void Update(World world, float elapsed,Vector3? steering=null,bool life=true)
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
        if ((_decisionSeconds -= dt) <= 0)
        {
            _wandering = !_wandering;
            _decisionSeconds = 1 + _random.NextSingle() * (_wandering ? 4 : 3);
            if (_wandering) Yaw = _random.NextSingle() * MathHelper.TwoPi - MathHelper.Pi;
        }
        Vector3 before = Position;
        Vector3 walking = _wandering ? new Vector3(-MathF.Sin(Yaw), 0, -MathF.Cos(Yaw)) * Definition.WalkSpeed : Vector3.Zero;
        if(steering.HasValue)
        {
            Vector3 desired=steering.Value;desired.Y=0;if(desired.LengthSquared()>1)desired.Normalize();walking=desired*Definition.WalkSpeed;
            if(desired.LengthSquared()>.001f)Yaw=MathF.Atan2(-desired.X,-desired.Z);
        }
        bool swimming = Water.Intersects(world, Bounds, out Vector3 current);
        if (swimming)
        {
            walking *= 0.45f;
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
        if (Grounded || steering.HasValue || swimming) _wanderHopping = false;
        if(blocked && steering.HasValue && Grounded)_velocity.Y=Species==MobSpecies.Spider?5:JumpSpeed;
        if(blocked && Species==MobSpecies.Spider && steering.HasValue)_velocity.Y=3;
        if (blocked && _wandering && !steering.HasValue)
        {
            // A small swimming hop lets wandering pigs leave a one-block shore instead of getting trapped.
            if (swimming) { _velocity.Y = Math.Max(_velocity.Y, 4.5f); _shoreHopSeconds = 0.7f; }
            else if (_shoreHopSeconds == 0 && Species < MobSpecies.Zombie)
            {
                // Decide once at a grounded encounter, not once per blocked frame.
                // Keep the chosen heading throughout the airborne part of a hop.
                if (Grounded && !_wanderHopping && _obstacleChoiceSeconds == 0)
                {
                    _obstacleChoiceSeconds = .5f; // Bounded retries if enclosed or caught at a corner.
                    if (CanWanderHop(world, walking) && _random.Next(2) == 0)
                    { _velocity.Y = JumpSpeed; _wanderHopping = true; _decisionSeconds = Math.Max(_decisionSeconds, .9f); }
                    else
                    {
                        Yaw = MathHelper.WrapAngle(Yaw + MathHelper.Pi + (_random.NextSingle() - .5f) * MathHelper.PiOver2);
                        _decisionSeconds = Math.Max(_decisionSeconds, 1);
                    }
                }
            }
            else if (_shoreHopSeconds == 0) { _wandering = false; _decisionSeconds = 0.5f; }
        }
        float decay = MathF.Exp(-8 * dt);
        _velocity.X *= decay; _velocity.Z *= decay;
        if (Position.Y < -16) { Position = new Vector3(Position.X, -16, Position.Z); _velocity.Y = 0; }
        float distance = new Vector2(Position.X - before.X, Position.Z - before.Z).Length();
        Walking = distance > 0.00001f;
        if (Walking) WalkPhase = (WalkPhase + distance * 4.8f) % MathHelper.TwoPi;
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
        float rise = JumpSpeed * JumpSpeed / (2 * Gravity);
        BoundingBox overhead = Bounds; overhead.Max.Y += rise;
        if (world.IntersectsSolid(overhead)) return false;
        probe.Min.Y += rise; probe.Max.Y += rise;
        return !world.IntersectsSolid(probe);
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
            if (axis == 0) next.X = amount > 0 ? Math.Min(next.X, obstacle.Min.X - HalfWidth) : Math.Max(next.X, obstacle.Max.X + HalfWidth);
            else if (axis == 2) next.Z = amount > 0 ? Math.Min(next.Z, obstacle.Min.Z - HalfWidth) : Math.Max(next.Z, obstacle.Max.Z + HalfWidth);
            else next.Y = amount > 0 ? Math.Min(next.Y, obstacle.Min.Y - Height) : Math.Max(next.Y, obstacle.Max.Y);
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
