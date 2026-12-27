using System;
using Microsoft.Xna.Framework;
using MDSM.Gameplay;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Entities;

public readonly record struct BoatState(Vector3 Position, float Yaw, float DamageTaken = 0);

public sealed class Boat
{
    // Exact Minecraft Beta 1.7.3 EntityBoat dimensions and physics constants.
    public const float HalfWidth = 0.75f;
    public const float Height = 0.6f;
    // Beta 1.7.3: boat.posY (minY + 0.3) + getMountedYOffset (-0.3) = boat.minY; Player.SeatedEyeHeight adds +1.12.
    public const float SeatOffsetY = 0f;
    // Beta 1.7.3: max speed 0.4 b/tick (8.0 b/s), rider thrust = riddenByEntity.motion (0.02*0.91) * 0.2 per 20 Hz tick -> ~1.50 b/s^2.
    public const float MaxWaterSpeed = 8.0f;
    public const float RiderAcceleration = 1.50f;
    public const float CrashSpeedThreshold = 5.2f;
    public const float BreakDamageThreshold = 40f;
    // Beta 1.7.3 drag: 0.99/tick in water -> -20*ln(0.99); 0.5/tick on ground -> -20*ln(0.5).
    private const float WaterDragRate = 0.2010067f;
    private const float LandDragRate = 13.8629436f;
    private const float VerticalDragRate = 1.0258659f; // -20 * ln(0.95)
    private const float WaterBuoyancyRate = 16.0f; // 0.04 b/tick at 20 Hz -> 16 b/s^2
    private const float SubmergedRiseAccel = 2.8f; // 0.007 b/tick at 20 Hz -> 2.8 b/s^2
    private const float BetaTickSeconds = 0.05f;
    private float _buoyancyTickElapsed;
    private float _sampledSubmersion;
    private bool _hasBuoyancySample;

    public Guid Id { get; internal set; }
    internal uint NetworkId { get; set; }
    internal uint RiderPeerId { get; set; }
    public bool HasLocalRider { get; internal set; }
    public bool HasAnyRider => HasLocalRider || RiderPeerId != 0;

    private FramedPosition _pose;
    private WorldPosition _remoteTarget;
    private float _remoteTargetYaw;
    private bool _remoteHasTarget;

    public Vector3 Position { get => _pose.Local; private set => _pose.Local = value; }
    public WorldPosition AbsolutePosition => _pose.Absolute;
    internal void Bind(World world) => _pose.Bind(world);
    internal void SetAbsolute(WorldPosition position) => _pose.SetAbsolute(position);

    public float Yaw { get; private set; }
    public Vector3 Velocity { get; private set; }
    public float DamageTaken { get; private set; }
    public float HurtTime { get; private set; }
    public int RockDirection { get; private set; } = 1;
    public bool Grounded { get; private set; }
    public bool InWater { get; private set; }
    public bool Broken { get; private set; }
    public bool Crashed { get; private set; }

    public float RockAngle => HurtTime > 0 ? MathF.Sin(HurtTime * 26f) * HurtTime * 0.28f * RockDirection : 0f;
    public BoundingBox Bounds => BoundsAt(Position);
    public Vector3 SeatPosition => Position + new Vector3(0, SeatOffsetY, 0);

    public Boat(World world, Vector3 position, float yaw, float damageTaken = 0, Guid? id = null)
    {
        Id = id is { } g && g != Guid.Empty ? g : Guid.NewGuid();
        Bind(world);
        Position = position;
        Yaw = MathHelper.WrapAngle(float.IsFinite(yaw) ? yaw : 0);
        DamageTaken = float.IsFinite(damageTaken) ? Math.Clamp(damageTaken, 0, BreakDamageThreshold) : 0;
    }

    public BoatState CaptureState() => new(Position, Yaw, DamageTaken);

    public static BoundingBox BoundsAt(Vector3 baseCenter) => new(
        baseCenter + new Vector3(-HalfWidth, 0, -HalfWidth),
        baseCenter + new Vector3(HalfWidth, Height, HalfWidth));

    internal void Hit(float damage, bool creative)
    {
        if (Broken) return;
        RockDirection = -RockDirection;
        HurtTime = 0.5f;
        DamageTaken += MathF.Max(0, damage);
        if (creative || DamageTaken > BreakDamageThreshold)
        {
            Broken = true;
            Crashed = false;
        }
    }

    internal void ApplyRemoteState(World world, WorldPosition position, float yaw, float damageTaken, float hurtTime, uint riderPeerId, bool snap = false)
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
        if (damageTaken > DamageTaken + 0.5f) RockDirection = -RockDirection;
        DamageTaken = damageTaken;
        HurtTime = MathF.Max(HurtTime, hurtTime);
        RiderPeerId = riderPeerId;
    }

    internal void InterpolateRemote(float elapsed)
    {
        if (!_remoteHasTarget || !float.IsFinite(elapsed) || elapsed <= 0) return;
        HurtTime = MathF.Max(0, HurtTime - elapsed);
        DamageTaken = MathF.Max(0, DamageTaken - 20f * elapsed);
        double t = 1.0 - Math.Exp(-18.0 * Math.Min(elapsed, 0.25f));
        var cur = _pose.Absolute;
        _pose.SetAbsolute(new(
            cur.X + (_remoteTarget.X - cur.X) * t,
            cur.Y + (_remoteTarget.Y - cur.Y) * t,
            cur.Z + (_remoteTarget.Z - cur.Z) * t));
        Yaw = MathHelper.WrapAngle(Yaw + MathHelper.WrapAngle(_remoteTargetYaw - Yaw) * (float)t);
    }

    internal void Nudge(Vector3 impulse)
    {
        if (Broken) return;
        Velocity = new Vector3(Velocity.X + impulse.X, Velocity.Y, Velocity.Z + impulse.Z);
    }

    internal void Update(World world, float elapsedSeconds, Vector3 riderMovement, bool hasRider)
    {
        Bind(world);
        if (Broken || !float.IsFinite(elapsedSeconds) || elapsedSeconds <= 0) return;
        float dt = MathF.Min(elapsedSeconds, 0.1f);

        HurtTime = MathF.Max(0, HurtTime - dt);
        DamageTaken = MathF.Max(0, DamageTaken - 20f * dt);

        // Exact Beta 1.7.3 5-slice buoyancy sampled on the 20 Hz (0.05 s) tick clock.
        // Because 5 discrete slices yield 0.4 or 0.6 (never 0.5) against light 0.95/tick
        // vertical drag, the boat naturally exhibits Beta 1.7.3's subtle waterline bobbing.
        _buoyancyTickElapsed += dt;
        if (!_hasBuoyancySample || _buoyancyTickElapsed >= BetaTickSeconds)
        {
            if (_hasBuoyancySample) _buoyancyTickElapsed %= BetaTickSeconds;
            else _buoyancyTickElapsed = 0;
            _hasBuoyancySample = true;
            float sampled = 0f;
            const int slices = 5;
            float sliceHeight = Height / slices;
            for (int i = 0; i < slices; i++)
            {
                float lo = Position.Y - 0.125f + i * sliceHeight;
                float hi = lo + sliceHeight;
                var sliceBox = new BoundingBox(
                    new Vector3(Position.X - HalfWidth + 0.05f, lo, Position.Z - HalfWidth + 0.05f),
                    new Vector3(Position.X + HalfWidth - 0.05f, hi, Position.Z + HalfWidth - 0.05f));
                if (Water.Intersects(world, sliceBox)) sampled += 1f / slices;
            }
            _sampledSubmersion = sampled;
        }
        float submersion = _sampledSubmersion;
        InWater = submersion > 0f;

        Vector3 current = Vector3.Zero;
        if (InWater) Water.Intersects(world, Bounds, out current);

        Vector3 vel = Velocity;
        // Exact Beta 1.7.3 vertical buoyancy + 0.95/tick vertical drag.
        if (submersion < 1f)
        {
            float buoy = WaterBuoyancyRate * (submersion * 2.0f - 1.0f);
            vel.Y = MathF.Max(vel.Y + buoy * dt, -30f);
        }
        else
        {
            // Beta 1.7.3 submerged rise: halve downward velocity per tick, add +0.007 b/tick.
            if (vel.Y < 0f) vel.Y *= MathF.Exp(-13.8629436f * dt);
            vel.Y = MathF.Min(vel.Y + SubmergedRiseAccel * dt, 3.0f);
        }
        vel.Y *= MathF.Exp(-VerticalDragRate * dt);

        // River/stream current gently pushes boats (Beta Entity.handleWaterMovement 0.014/tick).
        if (InWater && current.LengthSquared() > 0.0001f)
        {
            vel.X += current.X * Water.CurrentSpeed * 1.0f * dt;
            vel.Z += current.Z * Water.CurrentSpeed * 1.0f * dt;
        }

        // Exact Beta 1.7.3 look-relative WASD steering:
        // Player's airborne 0.02 b/tick thrust is transferred at *0.2 into boat velocity (~1.50 b/s^2),
        // creating heavy inertia, wide turning arcs, and sluggish dry-land crawling against 0.5/tick ground drag.
        riderMovement.Y = 0;
        if (hasRider && riderMovement.LengthSquared() > 0.0001f)
        {
            if (riderMovement.LengthSquared() > 1f) riderMovement.Normalize();
            vel.X += riderMovement.X * RiderAcceleration * dt;
            vel.Z += riderMovement.Z * RiderAcceleration * dt;
        }

        // Horizontal drag (exact Beta 0.99/tick water glide vs 0.5/tick ground friction).
        float horizDrag = (Grounded && !InWater) ? LandDragRate : WaterDragRate;
        float decay = MathF.Exp(-horizDrag * dt);
        vel.X *= decay;
        vel.Z *= decay;

        float horizSpeedSq = vel.X * vel.X + vel.Z * vel.Z;
        if (horizSpeedSq > MaxWaterSpeed * MaxWaterSpeed)
        {
            float scale = MaxWaterSpeed / MathF.Sqrt(horizSpeedSq);
            vel.X *= scale;
            vel.Z *= scale;
        }
        else if (!hasRider && current == Vector3.Zero && horizSpeedSq < 0.0004f)
        {
            vel.X = 0;
            vel.Z = 0;
        }

        float preImpactSpeed = MathF.Sqrt(vel.X * vel.X + vel.Z * vel.Z);
        Vector3 displacement = vel * dt;
        int steps = Math.Max(1, (int)MathF.Ceiling(displacement.Length() / 0.2f));
        Vector3 step = displacement / steps;

        Grounded = false;
        bool hitWallX = false, hitWallZ = false;
        for (int i = 0; i < steps; i++)
        {
            if (MoveAxis(world, step.X, 0)) { hitWallX = true; vel.X = 0; step.X = 0; }
            if (MoveAxis(world, step.Z, 2)) { hitWallZ = true; vel.Z = 0; step.Z = 0; }
            if (MoveAxis(world, step.Y, 1))
            {
                if (step.Y < 0) Grounded = true;
                vel.Y = 0;
                step.Y = 0;
            }
        }

        // Classic Beta 1.7.3 high-speed horizontal crash into a solid wall shatters the boat.
        if ((hitWallX || hitWallZ) && preImpactSpeed >= CrashSpeedThreshold)
        {
            Broken = true;
            Crashed = true;
            Velocity = Vector3.Zero;
            return;
        }

        // Beta 1.7.3 yaw alignment: only rotates once moving meaningfully (> 0.63 b/s, i.e., dx^2+dz^2 > 0.001 at 20 Hz),
        // swinging heavily and lazily along the wide drift arc.
        float finalSpeedSq = vel.X * vel.X + vel.Z * vel.Z;
        if (finalSpeedSq > 0.40f)
        {
            float targetYaw = MathF.Atan2(-vel.X, -vel.Z);
            float diff = MathHelper.WrapAngle(targetYaw - Yaw);
            float maxTurn = 1.8f * dt;
            Yaw = MathHelper.WrapAngle(Yaw + Math.Clamp(diff, -maxTurn, maxTurn));
        }

        Velocity = vel;
    }

    private bool MoveAxis(World world, float amount, int axis)
    {
        if (amount == 0) return false;
        Vector3 next = Position;
        if (axis == 0) next.X = Math.Clamp(next.X + amount, world.LocalMinX + HalfWidth, world.LocalMaxX - HalfWidth);
        else if (axis == 1) next.Y = Math.Clamp(next.Y + amount, world.MinY, world.MaxY + 16);
        else next.Z = Math.Clamp(next.Z + amount, world.LocalMinZ + HalfWidth, world.LocalMaxZ - HalfWidth);

        BoundingBox bounds = BoundsAt(next);
        Span<BoundingBox> boxes = stackalloc BoundingBox[9];
        bool collided = false;
        for (int x = Math.Max(world.LocalMinX, (int)MathF.Floor(bounds.Min.X)); x <= Math.Min(world.LocalMaxX - 1, (int)MathF.Floor(bounds.Max.X)); x++)
        for (int y = Math.Max(world.MinY, (int)MathF.Floor(bounds.Min.Y) - 1); y <= Math.Min(world.MaxY - 1, (int)MathF.Floor(bounds.Max.Y)); y++)
        for (int z = Math.Max(world.LocalMinZ, (int)MathF.Floor(bounds.Min.Z)); z <= Math.Min(world.LocalMaxZ - 1, (int)MathF.Floor(bounds.Max.Z)); z++)
        {
            int count = world.BlockBoxes(world.GlobalCell(x, y, z), boxes, true);
            for (int b = 0; b < count; b++)
            {
                BoundingBox obstacle = boxes[b];
                if (!World.Overlaps(bounds, obstacle)) continue;
                collided = true;
                if (axis == 0) next.X = amount > 0 ? Math.Clamp(BeforeFace(obstacle.Min.X, HalfWidth), Position.X, next.X) : Math.Clamp(AfterFace(obstacle.Max.X, HalfWidth), next.X, Position.X);
                else if (axis == 1) next.Y = amount > 0 ? Math.Clamp(BeforeFace(obstacle.Min.Y, Height), Position.Y, next.Y) : Math.Clamp(obstacle.Max.Y, next.Y, Position.Y);
                else next.Z = amount > 0 ? Math.Clamp(BeforeFace(obstacle.Min.Z, HalfWidth), Position.Z, next.Z) : Math.Clamp(AfterFace(obstacle.Max.Z, HalfWidth), next.Z, Position.Z);
                bounds = BoundsAt(next);
            }
        }
        Position = next;
        return collided;
    }

    private static float BeforeFace(float face, float offset)
    {
        float p = face - offset;
        return p + offset > face ? MathF.BitDecrement(p) : p;
    }

    private static float AfterFace(float face, float offset)
    {
        float p = face + offset;
        return p - offset < face ? MathF.BitIncrement(p) : p;
    }
}
