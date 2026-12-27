using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.Audio;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Entities;

public readonly record struct RemoteTntSnapshot(uint NetworkId, WorldPosition Position, float FuseSeconds);

public sealed class PrimedTnt
{
    public const float DefaultFuseSeconds = 4.0f;
    public const float ExplosionPower = 4.0f;
    public const float HalfSize = 0.49f;
    private const float Gravity = 18.0f;

    private FramedPosition _pose;
    private WorldPosition _remoteTarget;
    private bool _remoteHasTarget;

    internal uint NetworkId { get; set; }
    public Vector3 Position { get => _pose.Local; private set => _pose.Local = value; }
    public WorldPosition AbsolutePosition => _pose.Absolute;
    public Vector3 Velocity { get; internal set; }
    public float FuseSeconds { get; internal set; }
    public bool Grounded { get; private set; }
    public bool Detonated { get; internal set; }

    public BoundingBox Bounds => BoundsAt(Position);

    public PrimedTnt(World world, Vector3 centerPosition, float fuseSeconds = DefaultFuseSeconds, Vector3 velocity = default)
    {
        _pose.Bind(world);
        Position = centerPosition;
        FuseSeconds = float.IsFinite(fuseSeconds) ? MathF.Max(0f, fuseSeconds) : DefaultFuseSeconds;
        Velocity = velocity;
    }

    internal void SetAbsolute(WorldPosition position) => _pose.SetAbsolute(position);

    public static BoundingBox BoundsAt(Vector3 center) => new(
        center + new Vector3(-HalfSize, -HalfSize, -HalfSize),
        center + new Vector3(HalfSize, HalfSize, HalfSize));

    internal void UpdatePhysics(World world, float dt)
    {
        if (Detonated || !float.IsFinite(dt) || dt <= 0) return;
        FuseSeconds = MathF.Max(0f, FuseSeconds - dt);

        Velocity = new Vector3(Velocity.X, MathF.Max(-40f, Velocity.Y - Gravity * dt), Velocity.Z);
        Vector3 disp = Velocity * dt;
        int steps = Math.Max(1, (int)MathF.Ceiling(disp.Length() / 0.2f));
        Vector3 step = disp / steps;
        Grounded = false;

        for (int i = 0; i < steps; i++)
        {
            if (MoveAxis(world, step.X, 0)) { Velocity = new Vector3(0, Velocity.Y, Velocity.Z); step.X = 0; }
            if (MoveAxis(world, step.Z, 2)) { Velocity = new Vector3(Velocity.X, Velocity.Y, 0); step.Z = 0; }
            if (MoveAxis(world, step.Y, 1))
            {
                if (step.Y < 0) Grounded = true;
                Velocity = new Vector3(Velocity.X, 0, Velocity.Z);
                step.Y = 0;
            }
        }

        float hDrag = Grounded ? MathF.Exp(-7.1335f * dt) : MathF.Exp(-0.4041f * dt);
        Velocity = new Vector3(Velocity.X * hDrag, Velocity.Y, Velocity.Z * hDrag);
    }

    private bool MoveAxis(World world, float amount, int axis)
    {
        if (amount == 0) return false;
        Vector3 next = Position;
        if (axis == 0) next.X = Math.Clamp(next.X + amount, world.LocalMinX + HalfSize, world.LocalMaxX - HalfSize);
        else if (axis == 1) next.Y = MathF.Max(-64f, next.Y + amount);
        else next.Z = Math.Clamp(next.Z + amount, world.LocalMinZ + HalfSize, world.LocalMaxZ - HalfSize);

        if (world.IntersectsSolid(BoundsAt(next)))
        {
            // Step halfway down to settle cleanly near the surface.
            float lo = 0f, hi = 1f;
            for (int iter = 0; iter < 6; iter++)
            {
                float mid = (lo + hi) * 0.5f;
                Vector3 probe = Position;
                if (axis == 0) probe.X += amount * mid;
                else if (axis == 1) probe.Y += amount * mid;
                else probe.Z += amount * mid;
                if (world.IntersectsSolid(BoundsAt(probe))) hi = mid; else lo = mid;
            }
            Vector3 settled = Position;
            if (axis == 0) settled.X += amount * lo;
            else if (axis == 1) settled.Y += amount * lo;
            else settled.Z += amount * lo;
            Position = settled;
            return true;
        }
        Position = next;
        return false;
    }

    internal void ApplyRemoteState(World world, WorldPosition pos, float fuse, bool snap = false)
    {
        _pose.Bind(world);
        FuseSeconds = MathF.Max(0f, fuse);
        _remoteTarget = pos;
        _remoteHasTarget = true;
        double dx = pos.X - AbsolutePosition.X, dy = pos.Y - AbsolutePosition.Y, dz = pos.Z - AbsolutePosition.Z;
        if (snap || dx * dx + dy * dy + dz * dz > 16.0)
            SetAbsolute(pos);
    }

    internal void InterpolateRemote(float dt)
    {
        if (!_remoteHasTarget || !float.IsFinite(dt) || dt <= 0) return;
        FuseSeconds = MathF.Max(0f, FuseSeconds - dt);
        double t = 1.0 - Math.Exp(-18.0 * Math.Min(dt, 0.25));
        WorldPosition cur = AbsolutePosition;
        SetAbsolute(new WorldPosition(
            cur.X + (_remoteTarget.X - cur.X) * t,
            cur.Y + (_remoteTarget.Y - cur.Y) * t,
            cur.Z + (_remoteTarget.Z - cur.Z) * t));
    }
}

public sealed class TntCollection
{
    public const int Maximum = 64;
    private readonly World _world;
    private readonly List<PrimedTnt> _active = new();
    private readonly HashSet<uint> _syncIds = new();
    private readonly Random _random = new();
    private uint _nextNetworkId = 1;

    public IReadOnlyList<PrimedTnt> Active => _active;

    public TntCollection(World world)
    {
        _world = world;
    }

    public bool TryPrimeBlock(Point3 cell, float fuseSeconds = PrimedTnt.DefaultFuseSeconds)
    {
        if (_active.Count >= Maximum) return false;
        if (!_world.IsLoaded(cell) || _world.GetBlock(cell.X, cell.Y, cell.Z) != TntContent.Block) return false;
        if (!_world.SetBlock(cell.X, cell.Y, cell.Z, BlockType.Air)) return false;

        Vector3 center = _world.Center(cell);
        double angle = _random.NextDouble() * Math.Tau;
        Vector3 hop = new((float)Math.Cos(angle) * 0.4f, 4.0f, (float)Math.Sin(angle) * 0.4f);
        var primed = new PrimedTnt(_world, center, fuseSeconds, hop) { NetworkId = _nextNetworkId++ };
        _active.Add(primed);
        _world.Sounds?.At(SoundKind.Ignite, center);
        _world.Sounds?.At(SoundKind.Fizz, center);
        return true;
    }

    public PrimedTnt FindByNetworkId(uint networkId)
    {
        for (int i = 0; i < _active.Count; i++)
            if (_active[i].NetworkId == networkId) return _active[i];
        return null;
    }

    public int RemoveAll()
    {
        int count = _active.Count;
        _active.Clear();
        return count;
    }

    internal void DetachChunk(ChunkAddress address)
    {
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            var abs = _active[i].AbsolutePosition;
            if (ChunkAddress.At((long)Math.Floor(abs.X), (long)Math.Floor(abs.Z)) == address)
                _active.RemoveAt(i);
        }
    }

    public void Update(float dt, DroppedItems drops, Player localPlayer = null, IReadOnlyList<Player> extraPlayers = null,
        PassiveMobPopulation mobs = null, HostilePopulation hostiles = null, BoatCollection boats = null,
        Action<Player> onPlayerBlastHit = null)
    {
        if (!float.IsFinite(dt) || dt <= 0 || _active.Count == 0) return;
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            PrimedTnt tnt = _active[i];
            if (tnt.Detonated) { _active.RemoveAt(i); continue; }
            WorldPosition abs = tnt.AbsolutePosition;
            if (_world.IsInfinite && !_world.IsSimulated(World.GlobalCell(abs))) continue;

            using var originScope = _world.TemporaryOrigin(abs);
            tnt.UpdatePhysics(_world, dt);
            if (tnt.Position.Y < _world.MinY - 16f)
            {
                tnt.Detonated = true;
                _active.RemoveAt(i);
                continue;
            }
            if (tnt.FuseSeconds <= 0f)
            {
                tnt.Detonated = true;
                _active.RemoveAt(i);
                Detonate(tnt.Position, PrimedTnt.ExplosionPower, drops, localPlayer, extraPlayers, mobs, hostiles, boats, onPlayerBlastHit);
            }
        }
    }

    internal void SyncRemote(ReadOnlySpan<RemoteTntSnapshot> snapshots)
    {
        _syncIds.Clear();
        for (int i = 0; i < snapshots.Length; i++)
        {
            var s = snapshots[i];
            _syncIds.Add(s.NetworkId);
            PrimedTnt tnt = FindByNetworkId(s.NetworkId);
            if (tnt == null)
            {
                tnt = new PrimedTnt(_world, _world.LocalPosition(s.Position), s.FuseSeconds) { NetworkId = s.NetworkId };
                tnt.SetAbsolute(s.Position);
                _active.Add(tnt);
                tnt.ApplyRemoteState(_world, s.Position, s.FuseSeconds, snap: true);
            }
            else
            {
                tnt.ApplyRemoteState(_world, s.Position, s.FuseSeconds);
            }
        }
        for (int i = _active.Count - 1; i >= 0; i--)
            if (!_syncIds.Contains(_active[i].NetworkId)) _active.RemoveAt(i);
    }

    internal void TickRemoteInterpolation(float dt)
    {
        for (int i = 0; i < _active.Count; i++)
            _active[i].InterpolateRemote(dt);
    }

    // Minecraft 16x16x16 raycast explosion (power = 4.0) with lower block resistance for mining operations,
    // Bedrock immunity, chain-ignited TNT, and 100% block drops merged into clean stacks.
    private void Detonate(Vector3 center, float power, DroppedItems drops, Player localPlayer,
        IReadOnlyList<Player> extraPlayers, PassiveMobPopulation mobs, HostilePopulation hostiles,
        BoatCollection boats, Action<Player> onPlayerBlastHit)
    {
        var destroyed = new HashSet<Point3>();
        const int grid = 16;
        const float stepSize = 0.3f;
        const float airDecay = 0.225f;

        for (int gx = 0; gx < grid; gx++)
        for (int gy = 0; gy < grid; gy++)
        for (int gz = 0; gz < grid; gz++)
        {
            if (gx != 0 && gx != grid - 1 && gy != 0 && gy != grid - 1 && gz != 0 && gz != grid - 1) continue;
            var dir = new Vector3(gx / (float)(grid - 1) * 2f - 1f, gy / (float)(grid - 1) * 2f - 1f, gz / (float)(grid - 1) * 2f - 1f);
            float len = dir.Length();
            if (len < 1e-5f) continue;
            dir /= len;

            float intensity = power * (0.7f + _random.NextSingle() * 0.6f);
            Vector3 pos = center;
            while (intensity > 0f)
            {
                Point3 cell = _world.GlobalCell((int)MathF.Floor(pos.X), (int)MathF.Floor(pos.Y), (int)MathF.Floor(pos.Z));
                if (cell.Y < _world.MinY)
                {
                    if (dir.Y <= 0f) break;
                    pos += dir * stepSize;
                    intensity -= airDecay;
                    continue;
                }
                if (cell.Y >= World.Height)
                {
                    if (dir.Y >= 0f) break;
                    pos += dir * stepSize;
                    intensity -= airDecay;
                    continue;
                }
                if (!_world.IsLoaded(cell)) break;
                BlockType block = _world.GetBlock(cell.X, cell.Y, cell.Z);
                if (block != BlockType.Air)
                {
                    float resistance = BlastResistance(block);
                    if (float.IsPositiveInfinity(resistance)) break;
                    intensity -= (resistance + 0.3f) * stepSize;
                    if (intensity > 0f) destroyed.Add(cell);
                }
                pos += dir * stepSize;
                intensity -= airDecay;
            }
        }

        // Collect 100% of drops from destroyed blocks (aggregated by ItemId for clean stacking).
        var stackableDrops = new Dictionary<ItemId, int>();
        var uniqueDrops = new List<ItemStack>();
        var chainTnt = new List<Point3>();
        ItemStack blastHarvester = new(Items.Tool(ToolTier.Diamond, ToolKind.Pickaxe), 1);
        Span<ItemId> loot = stackalloc ItemId[8];

        // Process non-solid/dependent blocks before solid supports so dependents inside the blast
        // radius are harvested cleanly before their supporting block disappears.
        var orderedDestroyed = new List<Point3>(destroyed);
        orderedDestroyed.Sort((a, b) =>
        {
            bool solidA = Blocks.IsSolid(_world.GetBlock(a.X, a.Y, a.Z));
            bool solidB = Blocks.IsSolid(_world.GetBlock(b.X, b.Y, b.Z));
            int cmp = solidA.CompareTo(solidB);
            return cmp != 0 ? cmp : b.Y.CompareTo(a.Y);
        });

        foreach (Point3 cell in orderedDestroyed)
        {
            BlockType block = _world.GetBlock(cell.X, cell.Y, cell.Z);
            if (block == BlockType.Air || block == BlockType.Bedrock || Water.IsWater(block) || Lava.IsLava(block)) continue;
            if (block == TntContent.Block)
            {
                chainTnt.Add(cell);
                continue;
            }

            // Preserve any container contents before removing the block.
            BlockContainer container = _world.Containers.Get(cell);
            if (container != null)
            {
                for (int s = 0; s < container.SlotCount; s++)
                {
                    ItemStack stored = container[s];
                    if (stored.IsEmpty) continue;
                    if (stored.Limit > 1 && stored.Durability == 0 && stored.InstanceId == Guid.Empty)
                        stackableDrops[stored.Item] = stackableDrops.GetValueOrDefault(stored.Item) + stored.Count;
                    else
                        uniqueDrops.Add(stored);
                }
                _world.Containers.Detach(cell);
            }

            // Determine 100% block drop (normal mined loot with Diamond-tier harvest, falling back to self item for fragile/special blocks).
            if (!Water.IsWater(block) && !Lava.IsLava(block) && block != BlockType.Fire)
            {
                int count = 0;
                if (GlassConstruction.Shape(block))
                {
                    loot[0] = GlassConstruction.Item(block, GlassConstruction.Color(_world, cell));
                    count = 1;
                }
                else if (GlassProcessing.IsDouble(block))
                {
                    loot[0] = loot[1] = Items.FromBlock(GlassProcessing.Single(block));
                    count = 2;
                }
                else if (block == StoneMaterials.Concrete)
                {
                    loot[0] = StoneMaterials.Drop(_world, cell);
                    count = 1;
                }
                else if (WoolMaterials.Block(block))
                {
                    loot[0] = WoolMaterials.Drop(_world, cell);
                    count = 1;
                }
                else
                {
                    count = MiningRules.Drops(block, blastHarvester, _random, loot, Blocks.Crop(block) && _world.WinterCrop(cell));
                    if (DesertFloraContent.IsFruiting(_world, cell) && count < loot.Length)
                        loot[count++] = DesertFloraContent.Tuna;
                    if (count == 0 && Items.TryFromBlock(block, out ItemId selfItem))
                    {
                        loot[0] = selfItem;
                        count = 1;
                    }
                }

                for (int k = 0; k < count; k++)
                {
                    ItemId item = loot[k];
                    if (!Items.IsDefined(item)) continue;
                    if (Items.StackLimit(item) > 1)
                        stackableDrops[item] = stackableDrops.GetValueOrDefault(item) + 1;
                    else
                        uniqueDrops.Add(new ItemStack(item, 1));
                }
            }

            _world.RemoveHarvestedBlock(cell, drops, 0, creative: false);
        }

        // Chain-ignite any TNT blocks caught in the blast.
        foreach (Point3 tntCell in chainTnt)
            TryPrimeBlock(tntCell, 0.5f + _random.NextSingle() * 1.0f);

        // Spawn all collected drops cleanly in stacks at the blast center.
        if (drops != null)
        {
            foreach (var pair in stackableDrops)
            {
                int remaining = pair.Value;
                int limit = Items.StackLimit(pair.Key);
                while (remaining > 0)
                {
                    int take = Math.Min(remaining, limit);
                    Vector3 offset = new((_random.NextSingle() - 0.5f) * 1.6f, 0.3f, (_random.NextSingle() - 0.5f) * 1.6f);
                    Vector3 toss = new((_random.NextSingle() - 0.5f) * 3.5f, 2.5f + _random.NextSingle() * 2.0f, (_random.NextSingle() - 0.5f) * 3.5f);
                    drops.TrySpawn(new ItemStack(pair.Key, take), center + offset, 0.35f, toss);
                    remaining -= take;
                }
            }
            foreach (var stack in uniqueDrops)
            {
                Vector3 offset = new((_random.NextSingle() - 0.5f) * 1.6f, 0.3f, (_random.NextSingle() - 0.5f) * 1.6f);
                Vector3 toss = new((_random.NextSingle() - 0.5f) * 3.5f, 2.5f + _random.NextSingle() * 2.0f, (_random.NextSingle() - 0.5f) * 3.5f);
                drops.TrySpawn(stack, center + offset, 0.35f, toss);
            }
        }

        // Blast damage & knockback to players, mobs, and boats within 2 * power (8 blocks).
        float damageRadius = power * 2.0f;
        void DamagePlayer(Player p)
        {
            if (p == null || p.IsDead || p.Creative) return;
            Vector3 delta = (p.Position + Vector3.Up * 0.9f) - center;
            float dist = delta.Length();
            if (dist >= damageRadius) return;
            float impact = 1f - dist / damageRadius;
            double dmg = Math.Max(1.0, Math.Round((impact * impact + impact) * 7.0 * power + 1.0));
            if (p.TakeDamage(dmg, invulnerability: true, bypassArmor: false, invulnerabilitySeconds: 0.5))
            {
                Vector3 pushDir = dist > 0.01f ? delta / dist : Vector3.Up;
                p.ApplyProjectileKnockback(_world, pushDir, 0.9f * impact, 5.5f * impact);
                onPlayerBlastHit?.Invoke(p);
            }
        }
        DamagePlayer(localPlayer);
        if (extraPlayers != null)
            for (int i = 0; i < extraPlayers.Count; i++) DamagePlayer(extraPlayers[i]);

        void DamageMobs(PassiveMobPopulation pop)
        {
            if (pop == null) return;
            for (int i = pop.Entities.Count - 1; i >= 0; i--)
            {
                var mob = pop.Entities[i];
                if (mob.IsDead) continue;
                float dist = Vector3.Distance(mob.Position + Vector3.Up * 0.5f, center);
                if (dist >= damageRadius) continue;
                float impact = 1f - dist / damageRadius;
                int dmg = Math.Max(1, (int)MathF.Round((impact * impact + impact) * 7f * power + 1f));
                pop.Hit(mob, dmg, center, drops);
            }
        }
        DamageMobs(mobs);
        if (hostiles != null)
        {
            for (int i = hostiles.Entities.Count - 1; i >= 0; i--)
            {
                var mob = hostiles.Entities[i];
                if (mob.IsDead) continue;
                float dist = Vector3.Distance(mob.Position + Vector3.Up * 0.5f, center);
                if (dist >= damageRadius) continue;
                float impact = 1f - dist / damageRadius;
                int dmg = Math.Max(1, (int)MathF.Round((impact * impact + impact) * 7f * power + 1f));
                hostiles.Hit(mob, dmg, center, drops);
            }
        }
        if (boats != null)
        {
            for (int i = boats.Entities.Count - 1; i >= 0; i--)
            {
                var boat = boats.Entities[i];
                if (boat.Broken) continue;
                if (Vector3.Distance(boat.Position, center) < damageRadius * 0.75f)
                    boats.BlastDestroy(boat, drops, localPlayer);
            }
        }

        // Visual debris burst & audio feedback.
        _world.Particles.Burst(TntContent.Block, center);
        _world.Particles.Burst(BlockType.Stone, center + new Vector3(0.8f, 0.4f, 0f));
        _world.Particles.Burst(BlockType.Stone, center + new Vector3(-0.8f, 0.4f, 0f));
        _world.Sounds?.At(SoundKind.Explode, center);
        _world.Sounds?.Block(SoundKind.Break, BlockType.Stone, center);
    }

    // Much lower blast resistance than vanilla Minecraft so TNT carves large, useful mining pockets,
    // while Bedrock remains completely indestructible.
    internal static float BlastResistance(BlockType block)
    {
        if (block == BlockType.Bedrock) return float.PositiveInfinity;
        if (block is BlockType.Air or BlockType.Fire) return 0f;
        if (Water.IsWater(block) || Lava.IsLava(block)) return 500f;
        if (Blocks.Get(block).MiningSeconds < 0) return float.PositiveInfinity;
        if (block == BlockType.Obsidian) return 1200f;
        var profile = MiningRules.Profile(block);
        return profile.Category switch
        {
            MiningCategory.Mineral => 0.80f,
            MiningCategory.Wood => 0.25f,
            MiningCategory.Earth => 0.15f,
            _ => 0.10f
        };
    }
}
