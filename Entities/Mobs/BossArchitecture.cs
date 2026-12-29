using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace MDSM.Entities;

public enum MobFaction : byte
{
    Passive = 0,
    Neutral = 1,
    Hostile = 2,
    Boss = 3
}

public enum MobLocomotion : byte
{
    Ground = 0,
    Hopper = 1,
    Climber = 2,
    Swimmer = 3,
    Flyer = 4,
    Floating = 5
}

[Flags]
public enum MobImmunities : ushort
{
    None = 0,
    Fire = 1 << 0,
    Lava = 1 << 1,
    Fall = 1 << 2,
    Drowning = 1 << 3,
    Knockback = 1 << 4,
    PeacefulClear = 1 << 5,
    Despawn = 1 << 6,
    Heat = 1 << 7
}

public enum DamageKind : byte
{
    Melee = 0,
    Projectile = 1,
    Explosion = 2,
    Fire = 3,
    Lava = 4,
    Fall = 5,
    Drowning = 6,
    Contact = 7,
    Command = 8,
    Heat = 9
}

public readonly record struct DamageSource(
    DamageKind Kind,
    Vector3 Origin,
    bool IsCreative = false,
    bool BypassArmor = false);

public readonly record struct HitboxPart(
    string Name,
    Vector3 LocalOffset,
    Vector3 HalfExtents,
    float DamageMultiplier = 1f);

public readonly record struct BossBarSnapshot(
    Guid Id,
    string Title,
    int Health,
    int MaxHealth,
    int Phase,
    uint AccentColorRgba)
{
    public float Fraction => MaxHealth > 0 ? Math.Clamp(Health / (float)MaxHealth, 0f, 1f) : 0f;
}

/// <summary>
/// Extension seam for multi-phase boss encounters without modifying population loops.
/// </summary>
public interface IBossBehavior
{
    string Title { get; }
    int Phase { get; }
    uint AccentColorRgba { get; }
    void OnSpawn(PassiveMob boss);
    void OnTick(PassiveMob boss, float dt);
    void OnDamaged(PassiveMob boss, int amount, DamageSource source);
    void OnDeath(PassiveMob boss);
    ReadOnlySpan<HitboxPart> GetHitboxParts(PassiveMob boss);
}

/// <summary>
/// Tracks active boss encounters for HUD boss bars and encounter-scoped lifecycle hooks.
/// Zero overhead when no boss encounters are active.
/// </summary>
public sealed class BossEncounterTracker
{
    private readonly Dictionary<Guid, (PassiveMob Mob, IBossBehavior Behavior)> _entries = new();
    private readonly List<BossBarSnapshot> _bars = new();

    public int ActiveCount => _entries.Count;

    public void Register(PassiveMob boss, IBossBehavior behavior)
    {
        if (boss == null || behavior == null) return;
        Guid id = boss.Id != Guid.Empty ? boss.Id : (boss.Id = Guid.NewGuid());
        _entries[id] = (boss, behavior);
        behavior.OnSpawn(boss);
    }

    public bool Unregister(Guid id) => _entries.Remove(id);

    public bool TryGetBehavior(Guid id, out IBossBehavior behavior)
    {
        if (_entries.TryGetValue(id, out var entry))
        {
            behavior = entry.Behavior;
            return true;
        }
        behavior = null;
        return false;
    }

    public void Tick(float dt)
    {
        if (_entries.Count == 0 || !float.IsFinite(dt) || dt <= 0f) return;
        List<Guid> dead = null;
        foreach (var pair in _entries)
        {
            PassiveMob mob = pair.Value.Mob;
            IBossBehavior behavior = pair.Value.Behavior;
            if (mob.IsDead)
            {
                (dead ??= new()).Add(pair.Key);
                behavior.OnDeath(mob);
                continue;
            }
            behavior.OnTick(mob, dt);
        }
        if (dead != null)
            for (int i = 0; i < dead.Count; i++) _entries.Remove(dead[i]);
    }

    public IReadOnlyList<BossBarSnapshot> ActiveBars()
    {
        _bars.Clear();
        if (_entries.Count == 0) return _bars;
        List<Guid> dead = null;
        foreach (var pair in _entries)
        {
            PassiveMob mob = pair.Value.Mob;
            IBossBehavior behavior = pair.Value.Behavior;
            if (mob.IsDead)
            {
                (dead ??= new()).Add(pair.Key);
                behavior.OnDeath(mob);
                continue;
            }
            string title = !string.IsNullOrEmpty(mob.CustomName) ? mob.CustomName : behavior.Title;
            _bars.Add(new BossBarSnapshot(
                pair.Key,
                title,
                mob.Health,
                mob.Definition.MaximumHealth,
                behavior.Phase,
                behavior.AccentColorRgba));
        }
        if (dead != null)
            for (int i = 0; i < dead.Count; i++) _entries.Remove(dead[i]);
        return _bars;
    }

    public void Clear() => _entries.Clear();
}
