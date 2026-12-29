using System;
using Microsoft.Xna.Framework;
using MDSM.Audio;
using MDSM.Worlds;

namespace MDSM.Gameplay;

public sealed partial class Player
{
    internal void PushHorizontal(World world, float dx, float dz)
    {
        if (IsDead || InBoat || Flying || Noclip || !float.IsFinite(dx) || !float.IsFinite(dz)) return;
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
        if (world == null || IsDead || InBoat || Flying || Noclip || !float.IsFinite(dt) || dt <= 0f) return;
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

    public void Update(World world, Vector3 movement, bool jump, float elapsedSeconds, bool crouch = false, bool swimUp = false, bool fastFlight = false)
    {
        Bind(world);
        if (IsDead || !float.IsFinite(elapsedSeconds) || elapsedSeconds <= 0)
            return;

        Crouching = crouch;
        float dt = MathF.Min(elapsedSeconds, 0.1f);
        if (_wasCreative != Creative) { StopMovement(); Breath.Reset(); if (!Creative && !Noclip) _flightEnabled = true; _wasCreative = Creative; }
        if (Noclip)
        {
            Crouching = false;
            movement.Y = 0; if (movement.LengthSquared() > 1) movement.Normalize();
            bool allowFastFlight = fastFlight && !HasCustomSpeed;
            float noclipSpeed = MoveSpeed * SpeedMultiplier * (allowFastFlight ? CreativeFlightBoostMultiplier : 1f);
            Vector3 move = (movement + Vector3.Up * ((swimUp || jump ? 1 : 0) - (crouch ? 1 : 0))) * noclipSpeed * dt;
            Position = new Vector3(
                Math.Clamp(Position.X + move.X, world.LocalMinX + HalfWidth, world.LocalMaxX - HalfWidth),
                Math.Clamp(Position.Y + move.Y, world.MinY, 1_000_000f),
                Math.Clamp(Position.Z + move.Z, world.LocalMinZ + HalfWidth, world.LocalMaxZ - HalfWidth));
            Grounded = false; _fall.Reset(Position.Y); Breath.Reset();
            return;
        }
        if (!ResolvePenetration(world)) return;
        if (Flying)
        {
            Crouching = false;
            movement.Y = 0; if (movement.LengthSquared() > 1) movement.Normalize();
            bool allowFastFlight = fastFlight && !HasCustomSpeed;
            float flightSpeed = MoveSpeed * SpeedMultiplier * (allowFastFlight ? CreativeFlightBoostMultiplier : 1f);
            Vector3 flight = (movement + Vector3.Up * ((swimUp || jump ? 1 : 0) - (crouch ? 1 : 0))) * flightSpeed * dt;
            int flightSteps = Math.Clamp((int)MathF.Ceiling(flight.Length() / .2f), 1, 64);
            for (int i = 0; i < flightSteps; i++)
            { MoveAxis(world, flight.X / flightSteps, 0); MoveAxis(world, flight.Z / flightSteps, 2); MoveAxis(world, flight.Y / flightSteps, 1); }
            Grounded = false; _fall.Reset(Position.Y); Breath.Reset(); return;
        }
        _invulnerable = Math.Max(0, _invulnerable - elapsedSeconds);
        HurtSeconds = Math.Max(0, HurtSeconds - elapsedSeconds);
        if (!world.IsRemote)
        {
            Breath.Update(this, world, elapsedSeconds);
            if (Lava.Intersects(world, Bounds))
            { _lavaSeconds += elapsedSeconds; if (_lavaSeconds >= 1) { _lavaSeconds %= 1; TakeDamage(2); } }
            else _lavaSeconds = 0;
        }
        movement.Y = 0;
        if (movement.LengthSquared() > 1)
            movement.Normalize();

        bool nearFluid = Water.Intersects(world, Bounds) || Lava.Intersects(world, Bounds);
        int substeps = nearFluid ? Math.Max(1, (int)MathF.Ceiling(dt * 120f - 0.0001f)) : 1;
        float subDt = dt / substeps;
        bool jumpEdge = jump;
        for (int sub = 0; sub < substeps; sub++)
        {
            StepMotion(world, movement, jumpEdge, subDt, swimUp || jump);
            jumpEdge = false;
        }

        if (!world.IsRemote && !IsDead && Position.Y < world.MinY - 16)
            MoveToSpawn(world);
    }

    private void StepMotion(World world, Vector3 movement, bool jump, float dt, bool swimUp)
    {
        bool bodyInWater = Water.BodyIntersects(world, Bounds, out Vector3 current);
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
        if (!_wasTouchingWater && touchingWater && _verticalSpeed < -1.4f)
        {
            float surfY = BlockParticles.FindWaterSurfaceY(world, Position);
            float intensity = Math.Clamp(-_verticalSpeed / 7.5f, 0.55f, 1.7f);
            world.WaterSplashes?.Add(world.OriginX + Position.X, surfY, world.OriginZ + Position.Z, intensity);
        }
        _wasTouchingWater = touchingWater;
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
            _fall.Reset(Position.Y);
            float drag = inWater ? Water.DragRate : Lava.DragRate;
            float maxSwim = (inWater ? 2.0f : 0.8f) * SpeedMultiplier;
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

            float nextVertical = MathF.Max(_verticalSpeed - Gravity * dt, -TerminalVelocity);
            float vertDisp = 0.5f * (_verticalSpeed + nextVertical) * dt;
            _verticalSpeed = nextVertical;

            bool sprinting = BootSprintActive && !touchingWater && !Crouching;
            bool onIce = Grounded && OnIce(world, Position);
            bool onSand = Grounded && OnSand(world, Position);
            if (!WearingDesertBoots || touchingWater || Crouching || Flying) _desertBoostAirborne = false;
            else if (Grounded) _desertBoostAirborne = onSand;
            bool desertBoost = WearingDesertBoots && !touchingWater && !Crouching && (onSand || _desertBoostAirborne);
            float armorSpeedMult = Math.Clamp(1f + (_equipment?.ArmorMovementSpeedBonus ?? 0f), 0.5f, 2.0f);
            float speed = (desertBoost ? MoveSpeed * DesertBootsMultiplier : sprinting ? MoveSpeed * SprintMultiplier : MoveSpeed) * SpeedMultiplier * armorSpeedMult;
            float surfaceCap = touchingWater && !Grounded ? 2.0f * SpeedMultiplier : speed;
            Vector3 target = movement * surfaceCap * (Crouching ? 0.35f : 1f);
            float iceDecay = WearingFurBoots ? 12f : 2.2f;
            float iceAccel = WearingFurBoots ? 36f : 11.5f;
            if ((sprinting || desertBoost) && jumping && movement != Vector3.Zero && !onIce) _horizontalSpeed = target;
            else if (movement.LengthSquared() == 0) _horizontalSpeed *= MathF.Exp(-(Grounded ? (onIce ? iceDecay : 24f) : touchingWater ? 4.46f : 2f) * dt);
            else
            {
                Vector3 change = target - _horizontalSpeed;
                float acceleration = (Grounded ? (onIce ? iceAccel : 60f) : touchingWater ? 8.9f : 12f) * dt;
                _horizontalSpeed += change.LengthSquared() <= acceleration * acceleration ? change : Vector3.Normalize(change) * acceleration;
            }
            displacement = new Vector3(_horizontalSpeed.X * dt, vertDisp, _horizontalSpeed.Z * dt);
        }

        int steps = Math.Clamp((int)MathF.Ceiling(displacement.Length() / 0.2f), 1, 64);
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
            if (!world.IsRemote && fallDamage > 0 && !(_equipment?.HasFullFallDamageImmunity ?? false))
                TakeDamage(fallDamage);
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
        else if (axis == 1) next.Y = Flying ? Math.Clamp(next.Y + amount, world.MinY, 1_000_000f) : MathF.Min(1_000_000f, next.Y + amount);
        else next.Z = Math.Clamp(next.Z + amount, world.LocalMinZ + HalfWidth, world.LocalMaxZ - HalfWidth);

        BoundingBox bounds = BoundsAt(next);
        Span<BoundingBox> boxes = stackalloc BoundingBox[9];
        bool collided = false;
        for (int x = Math.Max(world.LocalMinX, (int)MathF.Floor(bounds.Min.X)); x <= Math.Min(world.LocalMaxX - 1, (int)MathF.Floor(bounds.Max.X)); x++)
        for (int y = Math.Max(world.MinY, (int)MathF.Floor(bounds.Min.Y) - 1); y <= Math.Min(world.MaxY - 1, (int)MathF.Floor(bounds.Max.Y)); y++)
        for (int z = Math.Max(world.LocalMinZ, (int)MathF.Floor(bounds.Min.Z)); z <= Math.Min(world.LocalMaxZ - 1, (int)MathF.Floor(bounds.Max.Z)); z++)
        {
            int count = world.BlockBoxes(world.GlobalCell(x, y, z), boxes, true);
            for (int box = 0; box < count; box++)
            {
                BoundingBox obstacle = boxes[box];
                if (!World.Overlaps(bounds, obstacle)) continue;
                collided = true;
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

    private bool ResolvePenetration(World world)
    {
        if (!float.IsFinite(Position.X) || !float.IsFinite(Position.Y) || !float.IsFinite(Position.Z)) return false;
        float targetY = Flying && Position.Y < world.MinY ? world.MinY : Position.Y;
        Vector3 bounded = new(
            Math.Clamp(Position.X, world.LocalMinX + HalfWidth, world.LocalMaxX - HalfWidth),
            targetY,
            Math.Clamp(Position.Z, world.LocalMinZ + HalfWidth, world.LocalMaxZ - HalfWidth));
        if (bounded != Position)
        {
            Position = bounded;
            StopMovement();
        }
        if (!world.IntersectsSolid(Bounds)) return true;
        Vector3 best = Position;
        const float maximumPush = 1.25f;
        float shortest = maximumPush * maximumPush;
        Span<BoundingBox> boxes = stackalloc BoundingBox[9];
        for (int direction = 0; direction < 6; direction++)
        {
            int axis = direction / 2;
            bool positive = direction % 2 == 0;
            Vector3 candidate = Position;
            for (int pass = 0; pass < 16; pass++)
            {
                if (candidate.X < world.LocalMinX + HalfWidth || candidate.X > world.LocalMaxX - HalfWidth
                    || candidate.Z < world.LocalMinZ + HalfWidth || candidate.Z > world.LocalMaxZ - HalfWidth
                    || candidate.Y < world.MinY || (!Flying && candidate.Y > world.MaxY + 16)) break;
                float distance = Vector3.DistanceSquared(candidate, Position);
                if (distance >= shortest) break;
                BoundingBox bounds = BoundsAt(candidate);
                Vector3 next = candidate;
                bool overlap = false;
                for (int x = Math.Max(world.LocalMinX, (int)MathF.Floor(bounds.Min.X)); x <= Math.Min(world.LocalMaxX - 1, (int)MathF.Floor(bounds.Max.X)); x++)
                for (int y = Math.Max(world.MinY, (int)MathF.Floor(bounds.Min.Y) - 1); y <= Math.Min(world.MaxY - 1, (int)MathF.Floor(bounds.Max.Y)); y++)
                for (int z = Math.Max(world.LocalMinZ, (int)MathF.Floor(bounds.Min.Z)); z <= Math.Min(world.LocalMaxZ - 1, (int)MathF.Floor(bounds.Max.Z)); z++)
                {
                    int count = world.BlockBoxes(world.GlobalCell(x, y, z), boxes, true);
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
        for (int y = Math.Max(world.MinY, (int)MathF.Floor(Position.Y) - 1); y <= (int)MathF.Floor(bounds.Max.Y); y++)
        for (int z = (int)MathF.Floor(bounds.Min.Z); z <= (int)MathF.Floor(bounds.Max.Z); z++)
        {
            int count = world.BlockBoxes(world.GlobalCell(x, y, z), boxes, true);
            for (int i = 0; i < count; i++) if (World.Overlaps(bounds, boxes[i])) rise = Math.Max(rise, boxes[i].Max.Y - Position.Y);
        }
        if (rise <= 0 || rise > StepHeight + .0001f) return false;
        Vector3 raised = Position + Vector3.Up * rise;
        for (float h = Math.Min(.05f, rise); h < rise; h += .05f)
            if (world.IntersectsSolid(BoundsAt(Position + Vector3.Up * h))) return false;
        destination.Y += rise;
        bool supported = world.IntersectsSolid(new BoundingBox(destination + new Vector3(-HalfWidth, -.05f, -HalfWidth), destination + new Vector3(HalfWidth, 0, HalfWidth)));
        if (world.IntersectsSolid(BoundsAt(raised)) || world.IntersectsSolid(BoundsAt(destination)) || !supported) return false;
        Position = destination; _verticalSpeed = 0; _fall.Reset(Position.Y); return true;
    }

    private static bool OnIce(World world, Vector3 position)
    {
        int y = (int)MathF.Floor(position.Y - 0.08f);
        if (y < world.MinY || y >= world.MaxY) return false;
        const float eps = HalfWidth - 0.001f;
        return IceContent.IsIce(world.GetBlock((int)MathF.Floor(position.X), y, (int)MathF.Floor(position.Z)))
            || IceContent.IsIce(world.GetBlock((int)MathF.Floor(position.X - eps), y, (int)MathF.Floor(position.Z - eps)))
            || IceContent.IsIce(world.GetBlock((int)MathF.Floor(position.X + eps), y, (int)MathF.Floor(position.Z - eps)))
            || IceContent.IsIce(world.GetBlock((int)MathF.Floor(position.X - eps), y, (int)MathF.Floor(position.Z + eps)))
            || IceContent.IsIce(world.GetBlock((int)MathF.Floor(position.X + eps), y, (int)MathF.Floor(position.Z + eps)));
    }

    internal static bool IsSandOrDerived(BlockType b) =>
        b is BlockType.Sand or BlockType.Sandstone
        || Blocks.GlassCube(b)
        || (GlassProcessing.IsGlass(b) && Blocks.IsSolid(b))
        || GlassConstruction.Shape(b);

    private static bool OnSand(World world, Vector3 position)
    {
        int y = (int)MathF.Floor(position.Y - 0.08f);
        if (y < world.MinY || y >= world.MaxY) return false;
        const float eps = HalfWidth - 0.001f;
        return IsSandOrDerived(world.GetBlock((int)MathF.Floor(position.X), y, (int)MathF.Floor(position.Z)))
            || IsSandOrDerived(world.GetBlock((int)MathF.Floor(position.X - eps), y, (int)MathF.Floor(position.Z - eps)))
            || IsSandOrDerived(world.GetBlock((int)MathF.Floor(position.X + eps), y, (int)MathF.Floor(position.Z - eps)))
            || IsSandOrDerived(world.GetBlock((int)MathF.Floor(position.X - eps), y, (int)MathF.Floor(position.Z + eps)))
            || IsSandOrDerived(world.GetBlock((int)MathF.Floor(position.X + eps), y, (int)MathF.Floor(position.Z + eps)));
    }
}
