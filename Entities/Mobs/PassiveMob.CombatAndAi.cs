using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;
using MDSM.Audio;

namespace MDSM.Entities;

public sealed partial class PassiveMob
{
    internal void Lunge(Vector3 direction)
    {
        if (!Grounded) return;
        direction.Y = 0;
        if (direction.LengthSquared() > .001f) direction.Normalize();
        _velocity = direction * 5.6f + Vector3.Up * 5.2f;
    }

    internal void TriggerAttackSwing()
    {
        _attackSwingSeconds = AttackSwingDuration;
        AttackSwingProgress = 0.001f;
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

    internal void CalmCreativeHostility()
    {
        AggroSeconds = 0f;
        CrowdSeconds = 0f;
        _panicSeconds = 0f;
        IsStalking = false;
        StopCharge();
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
        if (knockback && !HasImmunity(MobImmunities.Knockback)) _velocity = away * 6.8f + Vector3.Up * 4.8f;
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
        if (Species == MobSpecies.Fairy)
        {
            ForcePanic(away, 2.8f);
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
        if (IsDead || HasImmunity(MobImmunities.Knockback)) return;
        Vector3 away = Position - attacker;
        away.Y = 0;
        if (away.LengthSquared() > .00001f) away.Normalize();
        _velocity = away * 6.8f + Vector3.Up * 4.8f;
    }

    internal void Update(World world, float elapsed, Vector3? steering = null, bool life = true, Vector3 separation = default, float speedMultiplier = 1f, bool allowDeepWater = false)
    {
        if (IsDead || !float.IsFinite(elapsed) || elapsed <= 0) return;
        float dt = Math.Min(elapsed, 0.1f);
        AnimTime += dt;
        if (world.Sounds is { } sounds && sounds.Nearby(Position, SoundCatalog.IdleRange((int)Species)) && (_idleSoundSeconds -= dt) <= 0)
        {
            ResetIdleSound();
            if (sounds.IdleAudible(world, Position + Vector3.Up * (Definition.Height * .7f)))
                sounds.Mob(SoundKind.MobIdle, this);
        }
        if (life) TickLife(elapsed);
        _shoreHopSeconds = Math.Max(0, _shoreHopSeconds - dt);
        _obstacleChoiceSeconds = Math.Max(0, _obstacleChoiceSeconds - dt);
        _panicTurnCooldown = Math.Max(0, _panicTurnCooldown - dt);
        if (_panicSeconds > 0f) _panicSeconds = Math.Max(0f, _panicSeconds - dt);
        if (SlimeSplitSeconds > 0f) SlimeSplitSeconds = Math.Max(0f, SlimeSplitSeconds - dt);
        if (DiscontentSeconds > 0f) DiscontentSeconds = Math.Max(0f, DiscontentSeconds - dt);
        if (Species == MobSpecies.DesertFox && !Baby && MouthItem == default && (_forageSeconds -= dt) <= 0)
        {
            MouthItem = PassiveMobPopulation.RollDesertFoxMouthItem(_random);
            _forageSeconds = 180.0 + _random.NextDouble() * 180.0;
        }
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

        if (Species == MobSpecies.Fairy)
        {
            UpdateFairyFlight(world, dt);
            return;
        }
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
                    else if (by > world.MinY + 1 && world.GetBlock(bx, by - 1, bz) == BlockType.Air)
                    {
                        FlightState = BirdFlightState.Flying;
                        _takeoffClimbSeconds = 0.25f;
                        Vector3 pref = new(-MathF.Sin(Yaw), 0f, -MathF.Cos(Yaw));
                        SetFlightTargetLocal(world, TryFindNearbyPerch(world, pref, out Vector3 p) ? p : PickSoaringTarget(world, Species is MobSpecies.Raven or MobSpecies.Owl));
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
                SetFlightTargetLocal(world, TryFindNearbyPerch(world, pref, out Vector3 perch)
                    ? perch
                    : PickSoaringTarget(world, Species is MobSpecies.Raven or MobSpecies.Owl));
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
        if (!_wasInWater && swimming && _velocity.Y < -0.9f)
        {
            float surfY = BlockParticles.FindWaterSurfaceY(world, Position);
            float intensity = Math.Clamp((-_velocity.Y / 6.5f) * (0.55f + HalfWidth), 0.45f, 1.6f);
            world.WaterSplashes?.Add(world.OriginX + Position.X, surfY, world.OriginZ + Position.Z, intensity);
        }
        _wasInWater = swimming;
        IsSwimming = swimming;
        if (MobDefinitions.IsFlyingBird(Species) && swimming)
        {
            StartleToFlight(new Vector3(-MathF.Sin(Yaw), 0f, -MathF.Cos(Yaw)), world);
            UpdateBirdFlight(world, dt);
            return;
        }
        bool inDanger = !HasImmunity(MobImmunities.Fire) && IsInDangerCell(world);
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

        bool hopOnly = isSlime || (Species == MobSpecies.MarshFrog && !swimming);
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

        Vector3 displacement = (walking + _velocity + current * Water.CurrentSpeed) * dt;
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
                if (Grounded && !_wanderHopping && _obstacleChoiceSeconds == 0)
                {
                    _obstacleChoiceSeconds = .5f;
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
        int voidFloor = world.MinY - 16;
        if (Position.Y < voidFloor) { Position = new Vector3(Position.X, voidFloor, Position.Z); _velocity.Y = 0; }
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
        if (Grounded && Walking && world.Sounds?.Nearby(Position, 16) == true)
        {
            _stepSoundDistance += distance;
            float stride = Species == MobSpecies.Chicken ? .65f : 1.7f;
            if (_stepSoundDistance >= stride) { _stepSoundDistance %= stride; world.Sounds.Block(SoundKind.Step, BlockSounds.Surface(world, Position), Position, .35f); }
        }
    }
}
