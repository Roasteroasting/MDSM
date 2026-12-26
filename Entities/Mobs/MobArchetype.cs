namespace MDSM.Entities;

/// <summary>
/// Declarative descriptor for a mob species, unifying physics, combat, sound,
/// breeding, and boss/faction metadata in one registry entry.
/// </summary>
public sealed record MobArchetype(
    MobSpecies Species,
    string Key,
    MobDefinition Definition,
    MobFaction Faction,
    MobLocomotion Locomotion,
    MobImmunities Immunities,
    float BabyHalfWidth,
    float BabyHeight,
    float WalkPhasePerBlock,
    float IdleSoundRange,
    float IdleDelayMin,
    float IdleDelaySpan,
    bool CanBreed)
{
    public bool IsBoss => Faction == MobFaction.Boss;
    public bool IsHostile => Faction == MobFaction.Hostile;
    public bool IsPassive => Faction != MobFaction.Hostile;
    public bool HasImmunity(MobImmunities flag) => (Immunities & flag) == flag;
}
