using System;
using Microsoft.Xna.Framework;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Entities;

public sealed partial class PassiveMobPopulation
{
    private void UpdateWildlifeBehavior(
        PassiveMob mob,
        float elapsed,
        WorldPosition mobAbs,
        WorldPosition? hostAbs,
        Vector3? hostLocal,
        WorldPosition? survivalAbs,
        Vector3? survivalLocal,
        double survivalDistSq,
        bool survivalCrouching,
        bool survivalSprinting,
        ItemId survivalHeldItem,
        Player survivalPlayer,
        Vector3 deerHerdPull,
        int deerHerdCount,
        Vector3 crowFlockPull,
        int crowFlockCount,
        WorldPosition? foodTargetAbs,
        Action<int, Vector3> onPlayerHit,
        Action<Player, int, Vector3> onTargetPlayerHit,
        ref Vector3? direction,
        ref float speedMul)
    {
        void DealHit(int damage, Vector3 sourcePos)
        {
            if (survivalPlayer != null && onTargetPlayerHit != null)
                onTargetPlayerHit(survivalPlayer, damage, sourcePos);
            else if (survivalPlayer == null && onTargetPlayerHit != null)
                onTargetPlayerHit(null, damage, sourcePos);
            else if (survivalPlayer == null)
                onPlayerHit?.Invoke(damage, sourcePos);
            else
                onPlayerHit?.Invoke(damage, sourcePos);
        }

        // Tamed Slime pet follow & auto-teleport (works in Creative too).
        // Slimes refuse to follow or teleport into heated depths below y = 0.
        if (mob.Species == MobSpecies.Slime && mob.SlimeTamed && !mob.SlimeChilled && hostAbs.HasValue && hostLocal.HasValue)
        {
            if (DepthHeatSystem.IsHeatedDepth(hostAbs.Value.Y))
            {
                direction = Vector3.Zero;
                return;
            }
            double petDistSq = DistSq3(mobAbs, hostAbs.Value);
            if (petDistSq > 18.0 * 18.0)
            {
                TeleportSlimeNear(mob, hostAbs.Value);
            }
            else if (petDistSq > 3.0 * 3.0)
            {
                Vector3 toOwner = hostLocal.Value - mob.Position; toOwner.Y = 0;
                if (toOwner.LengthSquared() > 0.01f) { toOwner.Normalize(); direction = toOwner; speedMul = 1.35f; }
            }
            else direction = Vector3.Zero;
            return;
        }

        if (mob.Species == MobSpecies.Deer && !direction.HasValue && !mob.IsPanicking)
        {
            if (survivalAbs.HasValue && survivalLocal.HasValue && !survivalCrouching && !BreedingFood(MobSpecies.Deer, survivalHeldItem))
            {
                float fleeR = survivalSprinting ? 10.0f : 6.5f;
                if (survivalDistSq <= fleeR * fleeR)
                    mob.ForcePanic(mob.Position - survivalLocal.Value, 3.8f);
            }
            if (!mob.IsPanicking && deerHerdCount > 0 && !foodTargetAbs.HasValue)
            {
                deerHerdPull /= deerHerdCount;
                if (deerHerdPull.LengthSquared() > 1f) { deerHerdPull.Normalize(); direction = deerHerdPull * 0.65f; }
            }
            return;
        }

        if (mob.Species == MobSpecies.GrizzlyBear && !direction.HasValue && survivalAbs.HasValue && survivalLocal.HasValue)
        {
            double dSq = survivalDistSq;
            if (dSq < 3.5 * 3.5) { mob.CrowdSeconds += elapsed; if (mob.CrowdSeconds >= 2.8f) mob.AggroSeconds = MathF.Max(mob.AggroSeconds, 12f); }
            else mob.CrowdSeconds = Math.Max(0f, mob.CrowdSeconds - elapsed * 0.5f);
            if (mob.IsAggro)
            {
                Vector3 toP = survivalLocal.Value - mob.Position; toP.Y = 0;
                if (toP.LengthSquared() > 0.001f) { direction = toP; speedMul = 1.45f; }
                if (dSq <= 2.35 * 2.35 && mob.AttackCooldown <= 0f)
                {
                    mob.TriggerAttackSwing();
                    mob.AttackCooldown = 1.35f;
                    DealHit(6, mob.Position);
                }
            }
            return;
        }

        if (mob.Species == MobSpecies.MountainGoat && !direction.HasValue && survivalAbs.HasValue && survivalLocal.HasValue)
        {
            double dSq = survivalDistSq;
            if (mob.IsCharging && dSq <= 1.5 * 1.5 && mob.AttackCooldown <= 0f)
            {
                mob.AttackCooldown = 1.2f;
                DealHit(3, mob.Position);
                mob.StopCharge();
            }
            else if (!mob.IsCharging && !mob.IsChargeWindingUp && mob.ReadyForRandomCharge
                && dSq >= 3.5 * 3.5 && dSq <= 9.5 * 9.5
                && _random.NextDouble() < 1.0 - Math.Exp(-elapsed / 1.5))
            {
                mob.StartCharge(survivalLocal.Value - mob.Position);
            }
            return;
        }

        if (mob.Species == MobSpecies.DesertFox && !direction.HasValue && !mob.IsPanicking && survivalAbs.HasValue && survivalLocal.HasValue)
        {
            float fleeR = survivalSprinting ? 7.0f : 4.5f;
            if (!survivalCrouching && survivalDistSq <= fleeR * fleeR)
                mob.ForcePanic(mob.Position - survivalLocal.Value, 2.5f);
            return;
        }

        if (mob.Species is MobSpecies.Wolf or MobSpecies.Coyote && !direction.HasValue && survivalAbs.HasValue && survivalLocal.HasValue)
        {
            double dSq = survivalDistSq;
            if (mob.IsAggro)
            {
                Vector3 toP = survivalLocal.Value - mob.Position; toP.Y = 0;
                float dist = toP.Length();
                if (dist > 0.01f) { direction = toP / dist; speedMul = 1.35f; }
                if (dist is > 1.8f and < 4.5f && mob.Grounded && mob.AttackCooldown <= 0.4f)
                    mob.Lunge(toP);
                if (dSq <= 1.9 * 1.9 && mob.AttackCooldown <= 0f)
                {
                    mob.TriggerAttackSwing();
                    mob.AttackCooldown = 1.15f;
                    DealHit(mob.Species == MobSpecies.Wolf ? 4 : 3, mob.Position);
                }
            }
            else if (!mob.IsPanicking && !survivalCrouching && dSq <= 7.5 * 7.5)
            {
                mob.ForcePanic(mob.Position - survivalLocal.Value, 3.0f);
            }
            return;
        }

        if (mob.Species == MobSpecies.Tiger)
        {
            if (direction.HasValue || !survivalAbs.HasValue || !survivalLocal.HasValue)
            {
                mob.IsStalking = false;
                return;
            }
            double dSq = survivalDistSq;
            Vector3 toP = survivalLocal.Value - mob.Position; toP.Y = 0;
            float dist = toP.Length();
            if (mob.IsAggro)
            {
                mob.IsStalking = false;
                if (dist > 0.01f) { direction = toP / dist; speedMul = 1.48f; }
                if (dist is > 2.2f and < 5.5f && mob.Grounded && mob.AttackCooldown <= 0.35f)
                    mob.Lunge(toP);
                if (dSq <= 2.3f * 2.3f && mob.AttackCooldown <= 0f)
                {
                    mob.TriggerAttackSwing();
                    mob.AttackCooldown = 1.25f;
                    DealHit(7, mob.Position);
                }
            }
            else if (dSq < 4.5 * 4.5)
            {
                mob.AggroSeconds = 20f;
                mob.IsStalking = false;
            }
            else if (dSq <= 8.5 * 8.5)
            {
                mob.IsStalking = true;
                if (dist > 0.01f) { direction = toP / dist; speedMul = 0.78f; }
            }
            else mob.IsStalking = false;
            return;
        }

        if (mob.Species == MobSpecies.Rabbit && !direction.HasValue && !mob.IsPanicking && survivalAbs.HasValue && survivalLocal.HasValue)
        {
            float fleeR = survivalSprinting ? 6.0f : 3.8f;
            if (!survivalCrouching && !BreedingFood(MobSpecies.Rabbit, survivalHeldItem) && survivalDistSq <= fleeR * fleeR)
                mob.ForcePanic(mob.Position - survivalLocal.Value, 3.2f);
            return;
        }

        if (MobDefinitions.IsGroundGameBird(mob.Species) && !direction.HasValue && mob.FlightState == BirdFlightState.Ground && survivalAbs.HasValue && survivalLocal.HasValue)
        {
            float startleR = survivalSprinting ? 6.0f : 3.4f;
            if (!survivalCrouching && survivalDistSq <= startleR * startleR)
                mob.StartFlutterGlide(mob.Position - survivalLocal.Value);
            return;
        }

        if (MobDefinitions.IsFlyingBird(mob.Species) && !direction.HasValue && mob.FlightState == BirdFlightState.Ground)
        {
            if (survivalAbs.HasValue && survivalLocal.HasValue)
            {
                float startleR = MobDefinitions.IsSongbird(mob.Species) ? (survivalSprinting ? 5.5f : 3.0f) : (survivalSprinting ? 7.0f : 4.0f);
                if (!survivalCrouching && survivalDistSq <= startleR * startleR)
                    mob.StartleToFlight(mob.Position - survivalLocal.Value, _world);
            }
            if (mob.Species == MobSpecies.Crow && mob.FlightState == BirdFlightState.Ground && crowFlockCount > 0)
            {
                crowFlockPull /= crowFlockCount;
                if (crowFlockPull.LengthSquared() > 1f) { crowFlockPull.Normalize(); direction = crowFlockPull * 0.55f; }
            }
        }
    }

    private static double DistSq3(WorldPosition a, WorldPosition b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }

    private void TeleportSlimeNear(PassiveMob slime, WorldPosition ownerAbs)
    {
        if (DepthHeatSystem.IsHeatedDepth(ownerAbs.Y)) return;
        long ox = (long)Math.Floor(ownerAbs.X);
        long oz = (long)Math.Floor(ownerAbs.Z);
        int oy = (int)Math.Floor(ownerAbs.Y);
        int surfaceAtOwner = _world.SurfaceY(ox, oz);
        bool underground = oy < surfaceAtOwner - 3;

        using var scope = _world.TemporaryOrigin(ownerAbs);
        for (int attempt = 0; attempt < 9; attempt++)
        {
            int dx = (attempt % 3 - 1) * 2;
            int dz = (attempt / 3 - 1) * 2;
            if (dx == 0 && dz == 0) continue;
            long tx = ox + dx;
            long tz = oz + dz;
            if (underground)
            {
                for (int dy = 0; dy <= 3; dy++)
                {
                    int py = oy + (dy == 0 ? 0 : (dy == 1 ? -1 : dy - 1));
                    if (py < DepthHeatSystem.HeatStartY || py <= _world.MinY || py + 1 >= _world.MaxY) continue;
                    var local = _world.LocalPosition(new WorldPosition(tx + 0.5, py, tz + 0.5));
                    var box = PassiveMob.BoundsAt(slime.Species, local);
                    if (_world.IsSolid((int)MathF.Floor(local.X), py - 1, (int)MathF.Floor(local.Z))
                        && !_world.IntersectsSolid(box))
                    {
                        slime.SetAbsolute(new WorldPosition(tx + 0.5, py, tz + 0.5));
                        return;
                    }
                }
            }
            else
            {
                int ty = _world.SurfaceY(tx, tz) + 1;
                if (ty < DepthHeatSystem.HeatStartY || ty <= _world.MinY || ty >= _world.MaxY - 1) continue;
                slime.SetAbsolute(new WorldPosition(tx + 0.5, ty, tz + 0.5));
                return;
            }
        }
        slime.SetAbsolute(new(ownerAbs.X + 1.5, Math.Max(DepthHeatSystem.HeatStartY, ownerAbs.Y + 0.25), ownerAbs.Z + 1.5));
    }
}
