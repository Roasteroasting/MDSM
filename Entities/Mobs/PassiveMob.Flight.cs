using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Entities;

public sealed partial class PassiveMob
{
    private WorldPosition _flightTargetAbs;
    private float _flightStateTimer;
    private bool _hasFlightTarget;
    private float _rabbitHopTimer;
    private float _peckCooldown;
    private float _flareCooldown;
    private float _takeoffClimbSeconds;
    private bool _birdInitialized;

    private static readonly (int dx, int dz)[] PerchProbeOffsets =
    {
        (5, 0), (-5, 0), (0, 5), (0, -5),
        (9, 0), (-9, 0), (0, 9), (0, -9),
        (9, 9), (-9, 9), (9, -9), (-9, -9),
        (13, 4), (-13, -4), (4, -17), (-4, 17),
    };

    private Vector3 FlightTargetLocal(World world) => world.LocalPosition(_flightTargetAbs);
    private void SetFlightTargetLocal(World world, Vector3 local)
    {
        _flightTargetAbs = world.AbsolutePosition(local);
        _hasFlightTarget = true;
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
            SetFlightTargetLocal(world, perch);
        }
        else
        {
            float dist = 9f + _random.NextSingle() * 7f;
            float lift = 5.5f + _random.NextSingle() * 3.5f;
            Vector3 target = Position + away * dist + Vector3.Up * lift;
            if (world != null) SetFlightTargetLocal(world, target);
            else { _flightTargetAbs = new WorldPosition(target.X, target.Y, target.Z); _hasFlightTarget = true; }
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

    private static bool IsBirdFluidHazard(World world, int x, int y, int z)
    {
        BlockType b = world.GetBlock(x, y, z);
        return Water.IsWater(b) || Lava.IsLava(b);
    }

    private static bool HasWaterBelow(World world, int x, int y, int z, int depth = 4)
    {
        for (int dy = 0; dy <= depth; dy++)
        {
            int py = y - dy;
            if (py < world.MinY) return false;
            BlockType b = world.GetBlock(x, py, z);
            if (Water.IsWater(b) || Lava.IsLava(b)) return true;
            if (Blocks.IsSolid(b)) return false;
        }
        return false;
    }

    private static bool IsBirdObstacle(World world, int x, int y, int z)
    {
        BlockType b = world.GetBlock(x, y, z);
        return b != BlockType.Air && (WoodContent.IsLeaves(b) || Blocks.IsSolid(b) || Water.IsWater(b) || Lava.IsLava(b));
    }

    internal static bool IsValidOpenPerch(World world, int px, int py, int pz, float minElevatedY)
    {
        if (py < world.MinY + 1 || py + 2 >= world.MaxY) return false;
        if (px < world.LocalMinX + 1 || px >= world.LocalMaxX - 1 || pz < world.LocalMinZ + 1 || pz >= world.LocalMaxZ - 1)
            return false;
        BlockType b = world.GetBlock(px, py, pz);
        if (Water.IsWater(b) || Lava.IsLava(b)) return false;
        bool isPerch = WoodContent.IsLeaves(b) || WoodContent.IsLog(b) || WoodContent.IsFence(b) || WoodContent.IsPlanks(b)
            || (py > minElevatedY && world.IsSolid(px, py, pz));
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
        Vector3 fallback = default;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            float angle = Yaw + (_random.NextSingle() - 0.5f) * (attempt == 0 ? 1.8f : MathHelper.TwoPi) + (highSoar ? 1.1f : 0.4f);
            float radius = highSoar ? 14f + _random.NextSingle() * 6f : 10f + _random.NextSingle() * 6f;
            int tx = (int)MathF.Floor(Position.X - MathF.Sin(angle) * radius);
            int tz = (int)MathF.Floor(Position.Z - MathF.Cos(angle) * radius);
            tx = Math.Clamp(tx, world.LocalMinX + 2, world.LocalMaxX - 3);
            tz = Math.Clamp(tz, world.LocalMinZ + 2, world.LocalMaxZ - 3);
            int surf = Math.Max(world.MinY + 1, world.SurfaceY(tx, tz));
            int waterY = Math.Max(surf, (int)MathF.Ceiling(BlockParticles.FindWaterSurfaceY(world, new Vector3(tx + 0.5f, surf, tz + 0.5f))));
            bool overWater = HasWaterBelow(world, tx, waterY + 1, tz, 6);
            int baseAlt = overWater ? waterY : surf;
            float minAlt = highSoar ? baseAlt + 10f : baseAlt + 6f;
            float maxAlt = highSoar ? baseAlt + 16f : baseAlt + 11f;
            float targetY = Math.Clamp(minAlt + _random.NextSingle() * (maxAlt - minAlt), world.MinY + 3f, world.MaxY - 4f);
            Vector3 candidate = new(tx + 0.5f, targetY, tz + 0.5f);
            if (!overWater) return candidate;
            fallback = candidate;
        }
        return fallback;
    }

    private bool TryFindNearbyPerch(World world, Vector3 preferDir, out Vector3 perchPos)
    {
        perchPos = default;
        int startIdx = _random.Next(PerchProbeOffsets.Length);
        int baseX = (int)MathF.Floor(Position.X);
        int baseZ = (int)MathF.Floor(Position.Z);
        int minSearchY = Math.Max(world.MinY + 1, (int)MathF.Floor(Position.Y) - 4);
        int maxSearchY = Math.Min(world.MaxY - 3, (int)MathF.Floor(Position.Y) + 20);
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
            if (!IsValidOpenPerch(world, px, py, pz, py - 1f))
            {
                FlightState = BirdFlightState.Flying;
                _takeoffClimbSeconds = 0.7f;
                SetFlightTargetLocal(world, PickSoaringTarget(world, isRaven || isOwl));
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
                    SetFlightTargetLocal(world, TryFindNearbyPerch(world, pref, out Vector3 next) ? next : PickSoaringTarget(world, true));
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
                if (!isRaven && _random.Next(10) == 0 && !HasWaterBelow(world, px, py, pz, 16))
                {
                    FlightState = BirdFlightState.Ground;
                    _flightStateTimer = 3.0f + _random.NextSingle() * 2.5f;
                }
                else
                {
                    float a = _random.NextSingle() * MathHelper.TwoPi;
                    Vector3 pref = new(MathF.Cos(a), 0f, MathF.Sin(a));
                    SetFlightTargetLocal(world, TryFindNearbyPerch(world, pref, out Vector3 next) ? next : PickSoaringTarget(world, isRaven));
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

        bool insideObstacle = IsBirdObstacle(world, cx, cy, cz) || IsBirdObstacle(world, cx, cy + 1, cz);
        bool inWaterNow = IsBirdFluidHazard(world, cx, cy, cz) || IsBirdFluidHazard(world, cx, cy - 1, cz);
        if (insideObstacle || inWaterNow)
        {
            float climbRate = inWaterNow ? 5.5f : 4.8f;
            float nyUp = Math.Clamp(Position.Y + climbRate * dt, world.MinY + 1f, world.MaxY - 2f);
            Position = new Vector3(Position.X, nyUp, Position.Z);
            _takeoffClimbSeconds = MathF.Max(_takeoffClimbSeconds, inWaterNow ? 0.55f : 0.4f);
            if (inWaterNow) SetFlightTargetLocal(world, PickSoaringTarget(world, isRaven || isOwl));
            _velocity = new Vector3(0f, climbRate, 0f);
            Grounded = false;
            Walking = false;
            return;
        }

        if (_takeoffClimbSeconds > 0f)
        {
            _takeoffClimbSeconds = Math.Max(0f, _takeoffClimbSeconds - dt);
            float climbY = Math.Clamp(Position.Y + 4.5f * dt, world.MinY + 1f, world.MaxY - 2f);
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
                SetFlightTargetLocal(world, PickSoaringTarget(world, true));
                _flightStateTimer = 5.0f + _random.NextSingle() * 4.0f;
            }
            else if (TryFindNearbyPerch(world, new Vector3(-MathF.Sin(Yaw), 0f, -MathF.Cos(Yaw)), out Vector3 perch))
            {
                SetFlightTargetLocal(world, perch);
                _flightStateTimer = 7.0f;
            }
            else
            {
                SetFlightTargetLocal(world, PickSoaringTarget(world, isRaven || isOwl));
                _flightStateTimer = 4.5f + _random.NextSingle() * 3.5f;
            }
        }

        Vector3 flightTarget = FlightTargetLocal(world);
        Vector3 toTarget = flightTarget - Position;
        float horizDistSq = toTarget.X * toTarget.X + toTarget.Z * toTarget.Z;
        float distSq = toTarget.LengthSquared();
        if (distSq <= 0.75f * 0.75f)
        {
            int tx = (int)MathF.Floor(flightTarget.X);
            int ty = (int)MathF.Floor(flightTarget.Y - 0.1f);
            int tz = (int)MathF.Floor(flightTarget.Z);
            if (IsValidOpenPerch(world, tx, ty, tz, ty - 1f))
            {
                Position = flightTarget;
                _velocity = Vector3.Zero;
                _hasFlightTarget = false;
                FlightBank = 0f;
                FlightState = BirdFlightState.Perched;
                _flightStateTimer = isOwl ? (isDay ? 20f : 6f + _random.NextSingle() * 6f) : (isRaven ? 7f + _random.NextSingle() * 7f : 6f + _random.NextSingle() * 8f);
                OwlSleeping = isOwl && isDay;
            }
            else
            {
                SetFlightTargetLocal(world, TryFindNearbyPerch(world, new Vector3(-MathF.Sin(Yaw), 0f, -MathF.Cos(Yaw)), out Vector3 alt)
                    ? alt
                    : PickSoaringTarget(world, isRaven || isOwl));
                _flightStateTimer = 5.0f;
            }
            return;
        }

        Vector3 steerTarget = flightTarget;
        if (horizDistSq > 2.4f * 2.4f)
            steerTarget.Y = MathF.Max(flightTarget.Y + 2.0f, Position.Y);

        Vector3 toSteer = steerTarget - Position;
        float steerDist = MathF.Max(0.001f, toSteer.Length());
        Vector3 dir = toSteer / steerDist;
        float flightSpeed = isRaven ? 4.8f : isOwl ? 4.2f : isGoldfinch ? 5.6f : Species == MobSpecies.Crow ? 5.0f : 5.2f;
        float targetYaw = MathF.Atan2(-dir.X, -dir.Z);
        float dYaw = MathHelper.WrapAngle(targetYaw - Yaw);
        Yaw = MathHelper.WrapAngle(Yaw + Math.Clamp(dYaw, -4.5f * dt, 4.5f * dt));
        float desiredBank = Math.Clamp(-dYaw * 0.7f, -0.45f, 0.45f);
        FlightBank += (desiredBank - FlightBank) * (1f - MathF.Exp(-6f * dt));

        float fwdX = Position.X - MathF.Sin(Yaw) * 1.1f;
        float fwdZ = Position.Z - MathF.Cos(Yaw) * 1.1f;
        int fx = (int)MathF.Floor(fwdX);
        int fz = (int)MathF.Floor(fwdZ);
        int fx2 = (int)MathF.Floor(Position.X - MathF.Sin(Yaw) * 2.6f);
        int fz2 = (int)MathF.Floor(Position.Z - MathF.Cos(Yaw) * 2.6f);
        bool waterAheadOrBelow = HasWaterBelow(world, cx, cy - 1, cz, 3)
            || HasWaterBelow(world, fx, cy, fz, 3)
            || HasWaterBelow(world, fx2, cy, fz2, 3);
        bool blockedAhead = IsBirdObstacle(world, fx, cy, fz) || IsBirdObstacle(world, fx, cy + 1, fz);

        float undulate = isGoldfinch ? MathF.Sin(AnimTime * 6.5f) * 1.2f : 0f;
        Vector3 vel = blockedAhead
            ? new Vector3(dir.X * flightSpeed * 0.3f, 4.5f, dir.Z * flightSpeed * 0.3f)
            : dir * flightSpeed + Vector3.Up * undulate;
        if (waterAheadOrBelow)
        {
            vel.Y = MathF.Max(vel.Y, 3.8f);
            Yaw = MathHelper.WrapAngle(Yaw + 1.4f * dt);
        }
        _velocity = vel;

        float nx = Math.Clamp(Position.X + vel.X * dt, world.LocalMinX + HalfWidth, world.LocalMaxX - HalfWidth);
        float nz = Math.Clamp(Position.Z + vel.Z * dt, world.LocalMinZ + HalfWidth, world.LocalMaxZ - HalfWidth);
        float ny = Math.Clamp(Position.Y + vel.Y * dt, world.MinY + 1f, world.MaxY - 2f);
        int inx = (int)MathF.Floor(nx), iny = (int)MathF.Floor(ny), inz = (int)MathF.Floor(nz);
        int inyTop = (int)MathF.Floor(ny + Height);
        if (!IsBirdObstacle(world, inx, iny, inz) && !IsBirdObstacle(world, inx, inyTop, inz))
        {
            Position = new Vector3(nx, ny, nz);
            if (blockedAhead) Yaw = MathHelper.WrapAngle(Yaw + 1.8f * dt);
        }
        else
        {
            float upY = Math.Clamp(Position.Y + 4.5f * dt, world.MinY + 1f, world.MaxY - 2f);
            if (!IsBirdObstacle(world, cx, (int)MathF.Floor(upY + Height), cz))
                Position = new Vector3(Position.X, upY, Position.Z);
            Yaw = MathHelper.WrapAngle(Yaw + 2.2f * dt);
            _takeoffClimbSeconds = MathF.Max(_takeoffClimbSeconds, 0.25f);
        }
        Grounded = false;
        Walking = false;
        WalkBlend *= MathF.Exp(-10f * dt);
    }

    private void UpdateFairyFlight(World world, float dt)
    {
        FlightState = BirdFlightState.Flying;
        WingFlapPhase = (WingFlapPhase + dt * 24f) % MathHelper.TwoPi;
        _takeoffClimbSeconds = 0f;

        if (!_hasFlightTarget || (_flightStateTimer -= dt) <= 0f)
        {
            float angle = _random.NextSingle() * MathHelper.TwoPi;
            float radius = 3.0f + _random.NextSingle() * 5.0f;
            int tx = (int)MathF.Floor(Position.X + MathF.Cos(angle) * radius);
            int tz = (int)MathF.Floor(Position.Z + MathF.Sin(angle) * radius);
            tx = Math.Clamp(tx, world.LocalMinX + 2, world.LocalMaxX - 3);
            tz = Math.Clamp(tz, world.LocalMinZ + 2, world.LocalMaxZ - 3);
            int surf = Math.Max(world.MinY + 1, world.SurfaceY(tx, tz));
            float targetY = Math.Clamp(surf + 2.2f + _random.NextSingle() * 2.6f, world.MinY + 2f, world.MaxY - 3f);
            SetFlightTargetLocal(world, new Vector3(tx + 0.5f, targetY, tz + 0.5f));
            _flightStateTimer = 2.6f + _random.NextSingle() * 2.8f;
        }

        Vector3 target = FlightTargetLocal(world);
        Vector3 toTarget = target - Position;
        float dist = toTarget.Length();
        if (dist < 0.7f)
        {
            _flightStateTimer = 0f;
            dist = MathF.Max(dist, 0.001f);
        }
        Vector3 dir = toTarget / dist;
        float speed = IsPanicking ? 3.2f : 1.75f;
        float hover = MathF.Sin(AnimTime * 2.6f + _fairyHoverPhase) * 0.48f;
        float targetYaw = MathF.Atan2(-dir.X, -dir.Z);
        float dYaw = MathHelper.WrapAngle(targetYaw - Yaw);
        Yaw = MathHelper.WrapAngle(Yaw + Math.Clamp(dYaw, -3.5f * dt, 3.5f * dt));
        FlightBank += (Math.Clamp(-dYaw * 0.4f, -0.25f, 0.25f) - FlightBank) * (1f - MathF.Exp(-6f * dt));

        Vector3 vel = dir * speed + Vector3.Up * hover;
        float nx = Math.Clamp(Position.X + vel.X * dt, world.LocalMinX + HalfWidth, world.LocalMaxX - HalfWidth);
        float nz = Math.Clamp(Position.Z + vel.Z * dt, world.LocalMinZ + HalfWidth, world.LocalMaxZ - HalfWidth);
        float ny = Math.Clamp(Position.Y + vel.Y * dt, world.MinY + 1.5f, world.MaxY - 2.5f);
        int inx = (int)MathF.Floor(nx), iny = (int)MathF.Floor(ny), inz = (int)MathF.Floor(nz);
        if (!IsBirdObstacle(world, inx, iny, inz) && !IsBirdObstacle(world, inx, (int)MathF.Floor(ny + Height), inz))
        {
            Position = new Vector3(nx, ny, nz);
            _velocity = vel;
        }
        else
        {
            float upY = Math.Clamp(Position.Y + 2.2f * dt, world.MinY + 1.5f, world.MaxY - 2.5f);
            Position = new Vector3(Position.X, upY, Position.Z);
            _velocity = new Vector3(0f, 2.2f, 0f);
            _flightStateTimer = 0f;
        }
        Grounded = false;
        Walking = false;
        WalkBlend *= MathF.Exp(-8f * dt);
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
        int steps = Math.Max(1, (int)MathF.Ceiling(disp.Length() / 0.15f));
        Vector3 step = disp / steps;
        Grounded = false;
        bool landed = false;
        for (int i = 0; i < steps; i++)
        {
            if (MoveAxis(world, step.X, 0)) { step.X = 0f; _velocity.X = 0f; }
            if (MoveAxis(world, step.Z, 2)) { step.Z = 0f; _velocity.Z = 0f; }
            if (MoveAxis(world, step.Y, 1) && step.Y < 0f)
            {
                Grounded = true;
                landed = true;
                _velocity.Y = 0f;
                step.Y = 0f;
                break;
            }
        }
        if (landed)
        {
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
}
