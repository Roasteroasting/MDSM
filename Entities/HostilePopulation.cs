using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Core;
using MDSM.Audio;

namespace MDSM.Entities;

public readonly record struct HostileSpawnSearch(int CandidateColumns, int FloorChecks, int Spawned,
    int OutsideWorld, int Distance, int NoFloor, int Blocked, int Fluid, int Torch, int Occupied);

public sealed partial class HostilePopulation
{
    public const int Maximum = 36, MaximumSpawnAttempts = 128;
    public const float MinimumSpawnDistance = 24, SpawnRadius = 64, ActiveRadius = 64, DespawnRadius = 128;
    public const double MinimumSpawnSeconds = 2, MaximumSpawnSeconds = 4;
    private enum SpawnRejection { None, OutsideWorld, Distance, NoFloor, Blocked, Fluid, Torch, Occupied }
    private readonly int[] _rejections = new int[8];
    private static readonly object TripwireLock = new();
    private static readonly string TripwireLogPath = Path.Combine(AppContext.BaseDirectory, "surface-hostile-tripwire.log");
    private int _nextMobId;
    private sealed class Brain
    {
        public int MobId;
        public double AgeSeconds;
        public string SpawnSource = "saved";
        public bool SurfaceLogged;
        public double Attack, Look, Memory, AimClock, Jump;
        public bool Visible;
        public MDSM.Worlds.Streaming.WorldPosition LastSeen, OldAim, CurrentAim;
        public readonly MDSM.Worlds.Streaming.WorldPosition[] Waypoints = new MDSM.Worlds.Streaming.WorldPosition[32];
        public int WaypointCount, WaypointIndex;
        public double PathCooldown, StrafeTimer;
        public float StrafeSign = 1f;
        public Point3 LastGoalCell;
    }
    private readonly World _world;private readonly List<PassiveMob> _mobs=new();private readonly Dictionary<PassiveMob,Brain> _brains=new();
    private readonly MobPathfinder _pathfinder = new();
    private readonly Random _random;private double _spawn=5;private int _spawnPlayerIndex;
    public IReadOnlyList<PassiveMob> Entities=>_mobs;
    public int ActiveCount { get; private set; }
    public HostileSpawnSearch LastSpawnSearch { get; private set; }
    public double SpawnSecondsRemaining => Math.Max(0, _spawn);
    public void ApplySettings(GameSettings settings)
    {
        if (settings.Difficulty == Difficulty.Peaceful) { _mobs.Clear(); _brains.Clear(); ActiveCount=0; _spawn = 5; }
        else if (settings.GameMode == GameMode.Creative)
            foreach (Brain brain in _brains.Values) { brain.Memory = 0; brain.Visible = false; brain.Attack = 0; }
    }
    public int LastSpawnAttempts { get; private set; }
    public HostilePopulation(World world,MobState[] saved=null)
    {
        _world=world;_random=new(unchecked(world.Seed^0x484f5354));if(saved==null)return;if(saved.Length>Maximum)throw new InvalidDataException("Too many hostile mobs.");foreach(var state in saved){Validate(state,world);Add(state,"saved");}
    }
    private void Add(MobState state,string spawnSource="saved"){var mob=new PassiveMob(state,_random.Next());mob.Bind(_world);_mobs.Add(mob);var abs=mob.AbsolutePosition;_brains[mob]=new(){MobId=++_nextMobId,AgeSeconds=0.0,SpawnSource=spawnSource,SurfaceLogged=false,LastSeen=abs,OldAim=abs,CurrentAim=abs,StrafeSign=_random.Next(2)==0?1f:-1f,StrafeTimer=2.0+_random.NextDouble()*1.5};}
    internal bool TrySummon(MobSpecies species, Vector3 feet)
    {
        if (species is < MobSpecies.Zombie or > MobSpecies.Spider || _mobs.Count >= Maximum) return false;
        Add(new(species, feet, 0, MobDefinitions.Get(species).MaximumHealth), "summon");
        return true;
    }
    internal PassiveMob FindByNetworkId(uint networkId)
    {
        for (int i = 0; i < _mobs.Count; i++) if (_mobs[i].NetworkId == networkId) return _mobs[i];
        return null;
    }
    internal void UpsertRemote(uint networkId, MobSpecies species, MDSM.Worlds.Streaming.WorldPosition position, float yaw,
        float walkPhase, bool walking, bool hurt, int health)
    {
        var existing = FindByNetworkId(networkId);
        if (existing != null)
        {
            existing.ApplyRemoteState(_world, position, yaw, walkPhase, walking, hurt, false, false, health);
            return;
        }
        if (_mobs.Count >= Maximum || species is < MobSpecies.Zombie or > MobSpecies.Spider) return;
        var def = MobDefinitions.Get(species);
        var mob = new PassiveMob(new MobState(species, _world.LocalPosition(position), yaw, Math.Clamp(health, 1, def.MaximumHealth)), unchecked((int)networkId));
        mob.NetworkId = networkId;
        mob.Bind(_world);
        mob.ApplyRemoteState(_world, position, yaw, walkPhase, walking, hurt, false, false, health, snap: true);
        _mobs.Add(mob);
        _brains[mob] = new() { LastSeen = position, OldAim = position, CurrentAim = position, StrafeSign = _random.Next(2) == 0 ? 1f : -1f, StrafeTimer = 2.0 };
    }
    internal void TickRemoteInterpolation(float elapsed)
    {
        for (int i = 0; i < _mobs.Count; i++) _mobs[i].InterpolateRemote(elapsed);
    }
    internal bool RemoveRemote(uint networkId)
    {
        for (int i = 0; i < _mobs.Count; i++)
            if (_mobs[i].NetworkId == networkId) { _brains.Remove(_mobs[i]); _mobs.RemoveAt(i); return true; }
        return false;
    }
    public bool Suitable(MobSpecies species,Vector3 feet,Vector3 player)
        => Reject(species, feet, player) == SpawnRejection.None;
    private SpawnRejection Reject(MobSpecies species, Vector3 feet, Vector3 player)
    {
        if (feet.Y<1 || feet.Y+MobDefinitions.Get(species).Height>World.Height || feet.X<_world.LocalMinX+2 || feet.Z<_world.LocalMinZ+2 || feet.X>=_world.LocalMaxX-2 || feet.Z>=_world.LocalMaxZ-2) return SpawnRejection.OutsideWorld;
        float distance=Vector3.DistanceSquared(feet,player);
        if (distance<MinimumSpawnDistance*MinimumSpawnDistance || distance>SpawnRadius*SpawnRadius) return SpawnRejection.Distance;
        if (!_world.IsSolid((int)MathF.Floor(feet.X),(int)MathF.Floor(feet.Y)-1,(int)MathF.Floor(feet.Z))) return SpawnRejection.NoFloor;
        var bounds=PassiveMob.BoundsAt(species,feet);
        if (_world.IntersectsSolid(bounds)) return SpawnRejection.Blocked;
        if (Water.Intersects(_world,bounds) || Lava.Intersects(_world,bounds)) return SpawnRejection.Fluid;
        Point3 cell = _world.GlobalCell(feet);
        if (!_world.Lighting.TryPacked(cell, out byte packed)) return SpawnRejection.Torch;
        int skyLight = packed >> 4;
        int blockLight = packed & 15;
        int sunlight = _world.Time.SunlightLevel;
        int effective = Math.Max(blockLight, Math.Max(0, skyLight - (BlockLighting.Maximum - sunlight)));
        if (effective != 0) return SpawnRejection.Torch;
        if (sunlight > 0 && (skyLight != 0 || !HasDaytimeCaveOrIndoorCover(cell))) return SpawnRejection.Torch;
        if (sunlight > 0 && MobDefinitions.Get(species).Height > 1f && cell.Y + 1 < World.Height)
        {
            if (!_world.Lighting.TryPacked(new(cell.X, cell.Y + 1, cell.Z), out byte headPacked) || (headPacked >> 4) != 0)
                return SpawnRejection.Torch;
        }
        return SpawnRejection.None;
    }

    internal static bool IsTrueRoofBlock(BlockType block) =>
        Blocks.IsOpaque(block) && !WoodContent.IsLog(block) && !WoodContent.IsLeaves(block);

    private bool IsWallCell(long x, int y, long z)
    {
        if (_world.IsInfinite && !_world.TryGetChunkAt(x, z, out _)) return false;
        return IsTrueRoofBlock(_world.GetBlock(x, y, z)) && (y + 1 >= World.Height || IsTrueRoofBlock(_world.GetBlock(x, y + 1, z)));
    }

    internal static bool HasTrueRoofAbove(World world, long x, int fromY, long z)
    {
        if (!world.TryGetChunkAt(x, z, out var chunk)) return false;
        int lx = MDSM.Worlds.Streaming.Coordinates.Mod(x, Chunk.Size);
        int lz = MDSM.Worlds.Streaming.Coordinates.Mod(z, Chunk.Size);
        int topSolid = chunk.SurfaceY(lx, lz);
        if (topSolid < fromY) return false;
        int colOffset = lz * Chunk.Size + lx;
        for (int y = Math.Max(0, fromY); y <= topSolid; y++)
            if (IsTrueRoofBlock(chunk.GetLinear(y * 256 + colOffset)))
                return true;
        return false;
    }

    private bool HasTrueRoofAbove(long x, int fromY, long z) => HasTrueRoofAbove(_world, x, fromY, z);

    private bool HasDaytimeCaveOrIndoorCover(Point3 cell)
    {
        if (!HasTrueRoofAbove(cell.X, cell.Y + 1, cell.Z)) return false;
        for (int dir = 0; dir < 4; dir++)
        {
            var (dx, dz) = dir switch
            {
                0 => (1, 0),
                1 => (-1, 0),
                2 => (0, 1),
                _ => (0, -1)
            };
            for (int step = 1; step <= 3; step++)
            {
                long nx = cell.X + dx * step, nz = cell.Z + dz * step;
                if (IsWallCell(nx, cell.Y, nz)) break;
                if (!HasTrueRoofAbove(nx, cell.Y + 1, nz)) return false;
            }
        }
        for (int dir = 0; dir < 4; dir++)
        {
            var (dx, dz) = dir switch
            {
                0 => (1, 1),
                1 => (1, -1),
                2 => (-1, 1),
                _ => (-1, -1)
            };
            for (int step = 1; step <= 2; step++)
            {
                long px = cell.X + dx * (step - 1), pz = cell.Z + dz * (step - 1);
                if (IsWallCell(px + dx, cell.Y, pz) && IsWallCell(px, cell.Y, pz + dz)) break;
                long nx = px + dx, nz = pz + dz;
                if (IsWallCell(nx, cell.Y, nz)) break;
                if (!HasTrueRoofAbove(nx, cell.Y + 1, nz)) return false;
            }
        }
        return true;
    }
    public void Update(float elapsed,Player player,Projectiles arrows,PassiveMobPopulation passive=null,IReadOnlyList<Player> extraPlayers=null)
    {
        LastSpawnAttempts=0;
        if (player.Settings.Difficulty == Difficulty.Peaceful) { ApplySettings(player.Settings); return; }
        if(!float.IsFinite(elapsed)||elapsed<=0)return;
        ActiveCount=0;
        static double DistSq(MDSM.Worlds.Streaming.WorldPosition a, MDSM.Worlds.Streaming.WorldPosition b)
        { double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z; return dx * dx + dy * dy + dz * dz; }
        for(int i=_mobs.Count-1;i>=0;i--)
        {
            PassiveMob mob=_mobs[i];
            var mobAbs = mob.AbsolutePosition;
            if(!_world.IsSimulated(World.GlobalCell(mobAbs)))continue;
            double minDistSq=DistSq(mobAbs,player.AbsolutePosition);
            Player target=(!player.Creative && !player.IsDead)?player:null;
            double targetDistSq=target!=null?minDistSq:double.PositiveInfinity;
            if(extraPlayers!=null)
            {
                for(int p=0;p<extraPlayers.Count;p++)
                {
                    Player candidate=extraPlayers[p];
                    if(candidate==null)continue;
                    double d=DistSq(mobAbs,candidate.AbsolutePosition);
                    if(d<minDistSq)minDistSq=d;
                    if(!candidate.Creative && !candidate.IsDead && d<targetDistSq)
                    {targetDistSq=d;target=candidate;}
                }
            }
            if(minDistSq>DespawnRadius*DespawnRadius){_brains.Remove(mob);_mobs.RemoveAt(i);continue;}
            if(minDistSq>ActiveRadius*ActiveRadius){_brains[mob].AgeSeconds+=elapsed;mob.TickLife(elapsed);continue;}
            ActiveCount++;
            using var _ = _world.TemporaryOrigin(mobAbs);
            Vector3 separation = ComputeSeparation(i, mob, mobAbs);
            Brain brain=_brains[mob];brain.Attack=Math.Max(0,brain.Attack-elapsed);brain.Memory=Math.Max(0,brain.Memory-elapsed);brain.AimClock+=elapsed;brain.Jump=Math.Max(0,brain.Jump-elapsed);
            var prevAbs = mob.AbsolutePosition;
            double ageBefore = brain.AgeSeconds;
            if (target == null || targetDistSq > ActiveRadius * ActiveRadius)
            {
                brain.Memory = 0; brain.Visible = false; brain.WaypointCount = 0; brain.WaypointIndex = 0;
                mob.Update(_world, elapsed, steering: null, separation: separation);
                mob.UpdateHeadTracking(elapsed, null);
                brain.AgeSeconds += elapsed;
                CheckSurfaceTripwire(mob, brain, prevAbs, ageBefore, false);
                continue;
            }
            float distance = (float)targetDistSq;
            var targetAbs = target.AbsolutePosition;
            var targetAimAbs = new MDSM.Worlds.Streaming.WorldPosition(targetAbs.X, targetAbs.Y + 1.0, targetAbs.Z);
            if(brain.AimClock>=.5){brain.AimClock%=.5;brain.OldAim=brain.CurrentAim;brain.CurrentAim=targetAimAbs;}
            if((brain.Look-=elapsed)<=0)
            {
                brain.Look=.2;Vector3 eye=mob.Position+Vector3.Up*(mob.Definition.Height*.8f),delta=target.EyePosition-eye;
                float length=delta.Length();
                bool daytimeSheltered = _world.Time.SunlightLevel > 0 && brain.Memory <= 0 && mob.IsShelteredFromDaylight(_world);
                brain.Visible=(!daytimeSheltered || distance<=400f) && (BlockRaycaster.Cast(_world,eye,delta,length,true)?.Distance??float.MaxValue)>=length;
                if(brain.Visible)
                {
                    if(brain.Memory<=0)brain.OldAim=brain.CurrentAim=targetAimAbs;
                    brain.Memory=mob.Species==MobSpecies.Zombie?7.0:5.0;
                    brain.LastSeen=targetAbs;
                }
            }
            Vector3? steering = null;
            float speedMultiplier = 1f;
            bool allowDeepWater = false;
            Vector3 lastSeenLocal=_world.LocalPosition(brain.LastSeen);
            if(brain.Memory>0)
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
            if(mob.Species==MobSpecies.Skeleton && brain.Memory>0)mob.Face(lastSeenLocal-mob.Position);
            if(mob.Species==MobSpecies.Spider && brain.Visible && brain.Jump<=0 && mob.Grounded && distance>=2.25f && distance<32f)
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
            brain.AgeSeconds += elapsed;
            CheckSurfaceTripwire(mob, brain, prevAbs, ageBefore, brain.Memory > 0);
            if(!brain.Visible || brain.Attack>0 || target.IsDead)continue;
            Vector3 attackEye=mob.Position+Vector3.Up*(mob.Definition.Height*.8f),sight=target.EyePosition-attackEye;
            if((BlockRaycaster.Cast(_world,attackEye,sight,sight.Length(),true)?.Distance??float.MaxValue)<sight.Length())continue;
            if(mob.Species==MobSpecies.Skeleton && distance>9 && distance<400)
            {
                Vector3 origin=mob.Position+Vector3.Up*1.4f,aim=_world.LocalPosition(brain.OldAim)+new Vector3(_random.NextSingle()-.5f,(_random.NextSingle()-.5f)*.5f,_random.NextSingle()-.5f);
                Vector3 delta=aim-origin;float range=delta.Length();if(range>.01f){Vector3 velocity=delta/range*18;velocity.Y+=Projectiles.Gravity*.5f*range/18;arrows.ShootHostile(origin,velocity);brain.Attack=2.5;}
            }
            else if(distance<(mob.Species==MobSpecies.Spider?3:2.5f))
            {
                if(target.TakeDamage(mob.Species==MobSpecies.Zombie?3:mob.Species==MobSpecies.Spider?2:1))
                {
                    brain.Attack=1.2;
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
        _spawn-=elapsed;if(_spawn>1e-9 || _mobs.Count>=Maximum)return;
        _spawn=MinimumSpawnSeconds+_random.NextDouble()*(MaximumSpawnSeconds-MinimumSpawnSeconds);
        Player spawnCenter=player;
        if(extraPlayers is { Count: > 0 })
        {
            int total=1+extraPlayers.Count;
            int idx=(_spawnPlayerIndex++)%total;
            if(idx>0 && extraPlayers[idx-1]!=null && !extraPlayers[idx-1].IsDead)spawnCenter=extraPlayers[idx-1];
        }
        using var spawnScope = _world.TemporaryOrigin(spawnCenter.AbsolutePosition);
        Array.Clear(_rejections); int floorChecks=0, spawned=0;
        // Count live hostile species so spawns stay balanced even when wider Spiders face tighter footprints
        // or ranged Skeletons survive longer than melee mobs.
        int zombieCount = 0, skeletonCount = 0, spiderCount = 0;
        for (int i = 0; i < _mobs.Count; i++)
        {
            switch (_mobs[i].Species)
            {
                case MobSpecies.Zombie: zombieCount++; break;
                case MobSpecies.Skeleton: skeletonCount++; break;
                case MobSpecies.Spider: spiderCount++; break;
            }
        }
        int minCount = Math.Min(zombieCount, Math.Min(skeletonCount, spiderCount));
        Span<MobSpecies> preferred = stackalloc MobSpecies[3];
        int preferredCount = 0;
        if (zombieCount <= minCount + 1) preferred[preferredCount++] = MobSpecies.Zombie;
        if (skeletonCount <= minCount + 1) preferred[preferredCount++] = MobSpecies.Skeleton;
        if (spiderCount <= minCount + 1) preferred[preferredCount++] = MobSpecies.Spider;
        MobSpecies primarySpecies = preferred[_random.Next(preferredCount)];
        int fallbackStart = MaximumSpawnAttempts / 2;
        for(int attempt=0;attempt<MaximumSpawnAttempts;attempt++)
        {
            LastSpawnAttempts++;
            MobSpecies species;
            if (attempt < fallbackStart)
                species = primarySpecies;
            else
            {
                // If primarySpecies (e.g., wide Spider in tight corridors) could not fit in half the budget,
                // fall back to the remaining least-represented species to keep overall spawn rate healthy.
                if (preferredCount > 1)
                {
                    int pick = _random.Next(preferredCount - 1);
                    int idx = 0;
                    species = preferred[0];
                    for (int k = 0; k < preferredCount; k++)
                    {
                        if (preferred[k] == primarySpecies) continue;
                        if (idx++ == pick) { species = preferred[k]; break; }
                    }
                }
                else
                {
                    species = primarySpecies == MobSpecies.Spider
                        ? (zombieCount <= skeletonCount ? MobSpecies.Zombie : MobSpecies.Skeleton)
                        : primarySpecies;
                }
            }
            // Uniform annulus sampling avoids wasting most attempts outside the useful AI range.
            float angle=_random.NextSingle()*MathHelper.TwoPi;
            float radius=MathF.Sqrt(MinimumSpawnDistance*MinimumSpawnDistance+_random.NextSingle()*(SpawnRadius*SpawnRadius-MinimumSpawnDistance*MinimumSpawnDistance));
            int x=(int)MathF.Floor(spawnCenter.Position.X+MathF.Cos(angle)*radius),z=(int)MathF.Floor(spawnCenter.Position.Z+MathF.Sin(angle)*radius);
            SpawnRejection rejection=FindFloor(species,x,z,spawnCenter.Position,passive,ref floorChecks,out Vector3 p);
            if(rejection==SpawnRejection.None && extraPlayers is { Count: > 0 })
            {
                var pAbs = _world.AbsolutePosition(p);
                if(DistSq(pAbs,player.AbsolutePosition)<MinimumSpawnDistance*MinimumSpawnDistance)rejection=SpawnRejection.Distance;
                for(int k=0;k<extraPlayers.Count&&rejection==SpawnRejection.None;k++)
                    if(extraPlayers[k]!=null && DistSq(pAbs,extraPlayers[k].AbsolutePosition)<MinimumSpawnDistance*MinimumSpawnDistance)
                        rejection=SpawnRejection.Distance;
            }
            if(rejection!=SpawnRejection.None){_rejections[(int)rejection]++;continue;}
            Add(new(species,p,_random.NextSingle()*MathHelper.TwoPi-MathHelper.Pi,MobDefinitions.Get(species).MaximumHealth),"natural");
            ActiveCount++;spawned=1;break;
        }
        // Retain the last search, rather than clearing diagnostics on every intervening frame.
        LastSpawnSearch=new(LastSpawnAttempts,floorChecks,spawned,_rejections[1],_rejections[2],_rejections[3],_rejections[4],_rejections[5],_rejections[6],_rejections[7]);
    }
    private void CheckSurfaceTripwire(PassiveMob mob, Brain brain, MDSM.Worlds.Streaming.WorldPosition prevAbs, double ageSeconds, bool chasing)
    {
        if (brain.SurfaceLogged || _world.Time.SunlightLevel <= 0) return;
        var currAbs = mob.AbsolutePosition;
        Point3 cell = World.GlobalCell(currAbs);
        byte packed = _world.Lighting.PackedForRendering(mob.Position + Vector3.Up * 0.1f);
        int skyLight = packed >> 4;
        int blockLight = packed & 15;
        int effective = Math.Max(blockLight, Math.Max(0, skyLight - (BlockLighting.Maximum - _world.Time.SunlightLevel)));
        bool hasRoof = HasTrueRoofAbove(_world, cell.X, cell.Y + 1, cell.Z);
        if (skyLight < 10 && hasRoof) return;
        brain.SurfaceLogged = true;
        string state = chasing ? "chasing" : "idle";
        if (!mob.Grounded && mob.VelocityY > 0.5f) state += "+leaping";
        if (mob.Burning.Remaining > 0) state += "+burning";
        if (mob.Species == MobSpecies.Spider && !mob.Grounded && chasing) state += "+climbing";
        string line = $"[{DateTime.Now:HH:mm:ss.fff}] [SURFACE-HOSTILE] species={mob.Species} mobId={brain.MobId} age={ageSeconds:F2}s prev=({prevAbs.X:F2},{prevAbs.Y:F2},{prevAbs.Z:F2}) -> curr=({currAbs.X:F2},{currAbs.Y:F2},{currAbs.Z:F2}) surfY={_world.SurfaceY(cell.X, cell.Z)} sky={skyLight} eff={effective} roof={hasRoof} src={brain.SpawnSource} state={state}";
        try
        {
            lock (TripwireLock)
            {
                File.AppendAllText(TripwireLogPath, line + Environment.NewLine);
            }
        }
        catch
        {
        }
    }
    private Vector3 ComputeSeparation(int selfIndex, PassiveMob mob, MDSM.Worlds.Streaming.WorldPosition mobAbs)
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

    private SpawnRejection FindFloor(MobSpecies species,int x,int z,Vector3 player,PassiveMobPopulation passive,ref int checks,out Vector3 feet)
    {
        feet=default;
        if(x<_world.LocalMinX+2 || z<_world.LocalMinZ+2 || x>=_world.LocalMaxX-2 || z>=_world.LocalMaxZ-2)return SpawnRejection.OutsideWorld;
        int preferred=Math.Clamp((int)MathF.Floor(player.Y)+_random.Next(-8,9),1,World.Height-1);
        SpawnRejection last=SpawnRejection.NoFloor;
        // Bounded full-height floor search includes night surfaces and dark structures.
        for(int delta=0;delta<World.Height;delta++)for(int side=0;side<(delta==0?1:2);side++)
        {
            int y=preferred+(side==0?-delta:delta);if(y<1 || y>=World.Height)continue;
            checks++;
            if(!_world.IsSolid(x,y-1,z) || _world.IsSolid(x,y,z))continue;
            Vector3 candidate=new(x+.5f,y,z+.5f);SpawnRejection reason=Reject(species,candidate,player);
            if(reason!=SpawnRejection.None){if(last==SpawnRejection.NoFloor || reason!=SpawnRejection.Distance)last=reason;continue;}
            var bounds=PassiveMob.BoundsAt(species,candidate);bool occupied=false;
            foreach(var mob in _mobs)if(World.Overlaps(bounds,mob.Bounds)){occupied=true;break;}
            if(!occupied && passive!=null)foreach(var mob in passive.Entities)if(World.Overlaps(bounds,mob.Bounds)){occupied=true;break;}
            if(occupied){last=SpawnRejection.Occupied;continue;}
            feet=candidate;return SpawnRejection.None;
        }
        return last;
    }
    public bool Hit(PassiveMob mob,int damage,Vector3 attacker,DroppedItems drops,bool knockback=true)
    {
        if(mob==null||!_mobs.Contains(mob)||mob.IsDead||damage<=0)return false;
        if(damage>=mob.Health)
        {
            if(!drops.CanSpawn(3))return false;Vector3 position=mob.Position+Vector3.Up*.3f;
            drops.Spawn(mob.Definition.Drop,_random.Next(1,5),position);
            if(mob.Species==MobSpecies.Skeleton)
            {
                if(_random.NextDouble()<.25)drops.Spawn(Items.Arrow,_random.Next(1,5),position);
                if(_random.NextDouble()<.05)drops.TrySpawn(new(Items.Bow,1,1+(int)(_random.NextDouble()*_random.NextDouble()*383)),position,.35f);
            }
        }
        mob.Damage(damage,mob.Position-attacker,knockback);_world.Sounds?.Mob(mob.IsDead?SoundKind.MobDeath:SoundKind.MobHurt,mob);
        if(mob.IsDead){_mobs.Remove(mob);_brains.Remove(mob);}return true;
    }
    public MobState[] Capture(){var states=new MobState[_mobs.Count];for(int i=0;i<states.Length;i++)states[i]=_mobs[i].CaptureState();return states;}
    public static void Validate(MobState state,World world)
    {
        if(state.Species is <MobSpecies.Zombie or >MobSpecies.Spider)throw new InvalidDataException("Invalid hostile species.");
        float half=MobDefinitions.Get(state.Species).HalfWidth;
        if(!float.IsFinite(state.Position.LengthSquared()) || !float.IsFinite(state.Yaw)||Math.Abs(state.Yaw)>MathHelper.Pi
            || state.Health<1||state.Health>MobDefinitions.Get(state.Species).MaximumHealth || state.Position.X<world.LocalMinX+half || state.Position.Z<world.LocalMinZ+half || state.Position.X>world.LocalMaxX-half || state.Position.Z>world.LocalMaxZ-half || state.Position.Y< -16 || state.Position.Y>World.Height+16
            || state.BabySeconds!=0||state.Sheared||state.WoolSeconds!=0||state.LoveSeconds!=0||state.BreedCooldown!=0||state.Bred)throw new InvalidDataException("Invalid hostile mob.");
    }
}
