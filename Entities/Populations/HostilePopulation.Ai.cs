using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.Core;
using MDSM.Gameplay;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Entities;

public sealed partial class HostilePopulation
{
    private static double DistSq3(WorldPosition a, WorldPosition b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }

    public void Update(float elapsed, Player player, Projectiles arrows, PassiveMobPopulation passive = null, IReadOnlyList<Player> extraPlayers = null)
    {
        LastSpawnAttempts = 0;
        if (player.Settings.Difficulty == Difficulty.Peaceful) { ApplySettings(player.Settings); return; }
        if (!float.IsFinite(elapsed) || elapsed <= 0) return;
        ActiveCount = 0;
        for (int i = _mobs.Count - 1; i >= 0; i--)
        {
            PassiveMob mob = _mobs[i];
            var mobAbs = mob.AbsolutePosition;
            if (!_world.IsSimulated(World.GlobalCell(mobAbs))) continue;
            double minDistSq = DistSq3(mobAbs, player.AbsolutePosition);
            Player target = (!player.Creative && !player.IsDead) ? player : null;
            double targetDistSq = target != null ? minDistSq : double.PositiveInfinity;
            if (extraPlayers != null)
            {
                for (int p = 0; p < extraPlayers.Count; p++)
                {
                    Player candidate = extraPlayers[p];
                    if (candidate == null) continue;
                    double d = DistSq3(mobAbs, candidate.AbsolutePosition);
                    if (d < minDistSq) minDistSq = d;
                    if (!candidate.Creative && !candidate.IsDead && d < targetDistSq)
                    { targetDistSq = d; target = candidate; }
                }
            }
            if (minDistSq > DespawnRadius * DespawnRadius && !mob.HasImmunity(MobImmunities.Despawn))
            {
                _brains.Remove(mob);
                if (mob.NetworkId != 0) _byNetworkId.Remove(mob.NetworkId);
                _mobs.RemoveAt(i);
                continue;
            }
            if (minDistSq > ActiveRadius * ActiveRadius) { mob.TickLife(elapsed); continue; }
            ActiveCount++;
            using var _ = _world.TemporaryOrigin(mobAbs);
            Vector3 separation = ComputeSeparation(i, mob, mobAbs);
            Brain brain = _brains[mob];
            brain.Attack = Math.Max(0, brain.Attack - elapsed);
            brain.Memory = Math.Max(0, brain.Memory - elapsed);
            brain.AimClock += elapsed;
            brain.Jump = Math.Max(0, brain.Jump - elapsed);
            if (target == null || targetDistSq > ActiveRadius * ActiveRadius)
            {
                brain.Memory = 0; brain.Visible = false; brain.WaypointCount = 0; brain.WaypointIndex = 0;
                mob.Update(_world, elapsed, steering: null, separation: separation);
                mob.UpdateHeadTracking(elapsed, null);
                continue;
            }
            float distance = (float)targetDistSq;
            var targetAbs = target.AbsolutePosition;
            var targetAimAbs = new WorldPosition(targetAbs.X, targetAbs.Y + 1.0, targetAbs.Z);
            if (brain.AimClock >= .5) { brain.AimClock %= .5; brain.OldAim = brain.CurrentAim; brain.CurrentAim = targetAimAbs; }
            if ((brain.Look -= elapsed) <= 0)
            {
                brain.Look = .2;
                Vector3 eye = mob.Position + Vector3.Up * (mob.Definition.Height * .8f), delta = target.EyePosition - eye;
                float length = delta.Length();
                bool daytimeSheltered = _world.Time.SunlightLevel > 0 && brain.Memory <= 0 && mob.IsShelteredFromDaylight(_world);
                brain.Visible = (!daytimeSheltered || distance <= 400f) && (BlockRaycaster.Cast(_world, eye, delta, length, true)?.Distance ?? float.MaxValue) >= length;
                if (brain.Visible)
                {
                    if (brain.Memory <= 0) brain.OldAim = brain.CurrentAim = targetAimAbs;
                    brain.Memory = mob.Species == MobSpecies.Zombie ? 7.0 : 5.0;
                    brain.LastSeen = targetAbs;
                }
            }
            Vector3? steering = null;
            float speedMultiplier = 1f;
            bool allowDeepWater = false;
            Vector3 lastSeenLocal = _world.LocalPosition(brain.LastSeen);
            if (brain.Memory > 0)
            {
                Vector3 toTarget = lastSeenLocal - mob.Position;
                toTarget.Y = 0;
                float toLenSq = toTarget.LengthSquared();
                if (toLenSq > 0.001f) toTarget /= MathF.Sqrt(toLenSq);
                else toTarget = Vector3.Zero;

                if (mob.Species == MobSpecies.Skeleton)
                {
                    brain.StrafeTimer -= elapsed;
                    if (brain.StrafeTimer <= 0)
                    {
                        brain.StrafeSign = -brain.StrafeSign;
                        brain.StrafeTimer = 2.0 + _random.NextDouble() * 1.5;
                    }
                    if (!brain.Visible)
                    {
                        steering = FollowPath(mob, brain, lastSeenLocal, elapsed, canClimb: false);
                        allowDeepWater = true;
                    }
                    else
                    {
                        Vector3 right = new(-toTarget.Z, 0, toTarget.X);
                        if (distance < 36)
                        {
                            float probe = mob.EffectiveHalfWidth + 0.7f;
                            float wallProbe = mob.EffectiveHalfWidth + 0.35f;
                            Vector3 retreat = -toTarget + right * (brain.StrafeSign * 0.35f);
                            if (retreat.LengthSquared() > 0.001f) retreat.Normalize();
                            if (mob.IsDirectionSafe(_world, retreat, probe, false) && !mob.IsHorizontallyBlocked(_world, retreat, wallProbe))
                                steering = retreat;
                            else if (mob.IsDirectionSafe(_world, -toTarget, probe, false) && !mob.IsHorizontallyBlocked(_world, -toTarget, wallProbe))
                                steering = -toTarget;
                            else
                            {
                                Vector3 side = right * brain.StrafeSign;
                                Vector3 opp = -side;
                                if (mob.IsDirectionSafe(_world, side, probe, false) && !mob.IsHorizontallyBlocked(_world, side, wallProbe))
                                    steering = side;
                                else if (mob.IsDirectionSafe(_world, opp, probe, false) && !mob.IsHorizontallyBlocked(_world, opp, wallProbe))
                                { brain.StrafeSign = -brain.StrafeSign; steering = opp; }
                                else steering = Vector3.Zero;
                            }
                        }
                        else if (distance < 144)
                        {
                            float probe = mob.EffectiveHalfWidth + 0.6f;
                            float wallProbe = mob.EffectiveHalfWidth + 0.35f;
                            Vector3 side = right * brain.StrafeSign;
                            Vector3 opp = -side;
                            if (mob.IsDirectionSafe(_world, side, probe, false) && !mob.IsHorizontallyBlocked(_world, side, wallProbe))
                                steering = side * 0.65f;
                            else if (mob.IsDirectionSafe(_world, opp, probe, false) && !mob.IsHorizontallyBlocked(_world, opp, wallProbe))
                            { brain.StrafeSign = -brain.StrafeSign; steering = opp * 0.65f; }
                            else steering = Vector3.Zero;
                        }
                        else
                        {
                            steering = FollowPath(mob, brain, lastSeenLocal, elapsed, canClimb: false);
                            allowDeepWater = true;
                        }
                    }
                }
                else if (mob.Species == MobSpecies.Spider)
                {
                    steering = FollowPath(mob, brain, lastSeenLocal, elapsed, canClimb: true);
                    allowDeepWater = true;
                }
                else
                {
                    steering = FollowPath(mob, brain, lastSeenLocal, elapsed, canClimb: false);
                    speedMultiplier = 1.25f;
                    allowDeepWater = true;
                }
            }
            else
            {
                brain.WaypointCount = 0;
                brain.WaypointIndex = 0;
            }
            mob.Update(_world, elapsed, steering, separation: separation, speedMultiplier: speedMultiplier, allowDeepWater: allowDeepWater);
            mob.UpdateHeadTracking(elapsed, brain.Visible && target != null ? target.EyePosition : null);
            if (mob.Species == MobSpecies.Skeleton && brain.Memory > 0) mob.Face(lastSeenLocal - mob.Position);
            if (mob.Species == MobSpecies.Spider && brain.Visible && brain.Jump <= 0 && mob.Grounded && distance >= 2.25f && distance < 32f)
            {
                Vector3 lungeDir = lastSeenLocal - mob.Position;
                lungeDir.Y = 0;
                float horizDist = lungeDir.Length();
                if (horizDist > 0.01f)
                {
                    lungeDir /= horizDist;
                    Vector3 lowEye = mob.Position + Vector3.Up * 0.45f;
                    float clearDist = BlockRaycaster.Cast(_world, lowEye, lungeDir, horizDist, true)?.Distance ?? float.MaxValue;
                    float landProbe = MathF.Min(2.4f, horizDist * 0.55f);
                    if (clearDist >= horizDist - 0.35f && mob.IsDirectionSafe(_world, lungeDir, landProbe, allowDeepWater: true))
                    {
                        mob.Lunge(lungeDir);
                        brain.Jump = 1.6;
                    }
                }
            }
            if (!brain.Visible || brain.Attack > 0 || target.IsDead) continue;
            bool inSkeletonRange = mob.Species == MobSpecies.Skeleton && distance > 9 && distance < 400;
            bool inMeleeRange = distance < (mob.Species == MobSpecies.Spider ? 3 : 2.5f);
            if (!inSkeletonRange && !inMeleeRange) continue;

            Vector3 attackEye = mob.Position + Vector3.Up * (mob.Definition.Height * .8f), sight = target.EyePosition - attackEye;
            if ((BlockRaycaster.Cast(_world, attackEye, sight, sight.Length(), true)?.Distance ?? float.MaxValue) < sight.Length()) continue;
            if (inSkeletonRange)
            {
                Vector3 origin = mob.Position + Vector3.Up * 1.4f;
                Vector3 aim = _world.LocalPosition(brain.OldAim) + new Vector3(_random.NextSingle() - .5f, (_random.NextSingle() - .5f) * .5f, _random.NextSingle() - .5f);
                Vector3 delta = aim - origin;
                float range = delta.Length();
                if (range > .01f)
                {
                    Vector3 velocity = delta / range * 18;
                    velocity.Y += Projectiles.Gravity * .5f * range / 18;
                    arrows.ShootHostile(origin, velocity);
                    brain.Attack = 2.5;
                }
            }
            else if (inMeleeRange)
            {
                if (target.TakeDamage(mob.Species == MobSpecies.Zombie ? 3 : mob.Species == MobSpecies.Spider ? 2 : 1))
                {
                    brain.Attack = 1.2;
                    mob.TriggerAttackSwing();
                    if (mob.Species == MobSpecies.Spider && mob.Grounded && brain.Jump <= 0)
                    {
                        Vector3 leap = target.Position - mob.Position;
                        leap.Y = 0;
                        if (leap.LengthSquared() > 0.01f && mob.IsDirectionSafe(_world, leap, 1.4f, allowDeepWater: true))
                        {
                            mob.Lunge(leap);
                            brain.Jump = 1.6;
                        }
                    }
                }
            }
        }
        _spawn -= elapsed;
        if (_spawn > 1e-9 || _mobs.Count >= Maximum) return;
        TrySpawnHostile(player, passive, extraPlayers);
    }

    private Vector3 ComputeSeparation(int selfIndex, PassiveMob mob, WorldPosition mobAbs)
    {
        Vector3 sep = Vector3.Zero;
        for (int j = 0; j < _mobs.Count; j++)
        {
            if (j == selfIndex) continue;
            PassiveMob other = _mobs[j];
            var otherAbs = other.AbsolutePosition;
            double dy = otherAbs.Y - mobAbs.Y;
            if (Math.Abs(dy) > 1.5) continue;
            double dx = mobAbs.X - otherAbs.X;
            double dz = mobAbs.Z - otherAbs.Z;
            double horizSq = dx * dx + dz * dz;
            float sepDist = (mob.EffectiveHalfWidth + other.EffectiveHalfWidth) * 1.45f;
            if (horizSq < sepDist * sepDist)
            {
                if (horizSq > 0.000001)
                {
                    float dist = (float)Math.Sqrt(horizSq);
                    float push = (1f - dist / sepDist) * 0.55f;
                    sep.X += (float)(dx / dist) * push;
                    sep.Z += (float)(dz / dist) * push;
                }
                else
                {
                    float angle = ((selfIndex * 37 + j * 17) & 63) * (MathHelper.TwoPi / 64f);
                    sep.X += MathF.Cos(angle) * 0.45f;
                    sep.Z += MathF.Sin(angle) * 0.45f;
                }
            }
        }
        float lenSq = sep.LengthSquared();
        if (lenSq > 0.60f * 0.60f) sep *= 0.60f / MathF.Sqrt(lenSq);
        return sep;
    }

    private Vector3 FollowPath(PassiveMob mob, Brain brain, Vector3 goalLocal, double elapsed, bool canClimb)
    {
        Vector3 toGoal = goalLocal - mob.Position;
        toGoal.Y = 0;
        float distSq = toGoal.LengthSquared();
        if (distSq < 0.0001f) return Vector3.Zero;
        float dist = MathF.Sqrt(distSq);
        Vector3 directDir = toGoal / dist;

        if (dist < 3.0f && brain.Visible
            && !mob.IsHorizontallyBlocked(_world, directDir, mob.EffectiveHalfWidth + 0.45f)
            && mob.IsDirectionSafe(_world, directDir, mob.EffectiveHalfWidth + 0.55f, allowDeepWater: true))
        {
            brain.WaypointCount = 0;
            brain.WaypointIndex = 0;
            return directDir;
        }

        Point3 goalCell = _world.GlobalCell(goalLocal);
        bool goalMoved = Math.Abs(goalCell.X - brain.LastGoalCell.X) + Math.Abs(goalCell.Z - brain.LastGoalCell.Z) > 2;
        brain.PathCooldown -= elapsed;
        if (brain.PathCooldown <= 0 || brain.WaypointIndex >= brain.WaypointCount || goalMoved)
        {
            brain.PathCooldown = 0.35 + _random.NextDouble() * 0.15;
            brain.LastGoalCell = goalCell;
            brain.WaypointCount = _pathfinder.FindPath(_world, mob.Position, goalLocal, mob.EffectiveHeight, mob.EffectiveHalfWidth, canClimb, brain.Waypoints);
            brain.WaypointIndex = 0;
        }

        while (brain.WaypointIndex < brain.WaypointCount)
        {
            Vector3 wpLocal = _world.LocalPosition(brain.Waypoints[brain.WaypointIndex]);
            float wdx = wpLocal.X - mob.Position.X;
            float wdz = wpLocal.Z - mob.Position.Z;
            float wdy = MathF.Abs(wpLocal.Y - mob.Position.Y);
            if (wdx * wdx + wdz * wdz < 0.55f * 0.55f && wdy < 1.5f)
            {
                brain.WaypointIndex++;
                continue;
            }
            Vector3 dir = new(wdx, 0, wdz);
            if (dir.LengthSquared() > 0.0001f)
            {
                dir.Normalize();
                return dir;
            }
            brain.WaypointIndex++;
        }

        return directDir;
    }
}
