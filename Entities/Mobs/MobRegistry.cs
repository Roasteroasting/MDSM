using System;
using System.Collections.Generic;
using MDSM.Inventories;
using MDSM.Worlds;

namespace MDSM.Entities;

/// <summary>
/// Central registry of all mob archetypes. Future mobs and bosses register
/// through <see cref="Register"/> without adding species switch branches.
/// </summary>
public static class MobRegistry
{
    private static readonly Dictionary<MobSpecies, MobArchetype> BySpecies = new();
    private static readonly Dictionary<string, MobArchetype> ByKey = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<MobArchetype> AllList = new();

    static MobRegistry()
    {
        RegisterDefaults();
    }

    public static IReadOnlyList<MobArchetype> All => AllList;

    public static void Register(MobArchetype archetype)
    {
        ArgumentNullException.ThrowIfNull(archetype);
        if (string.IsNullOrWhiteSpace(archetype.Key))
            throw new ArgumentException("Mob archetype key must not be empty.", nameof(archetype));
        if (BySpecies.TryGetValue(archetype.Species, out var existing))
        {
            ByKey.Remove(existing.Key);
            AllList.Remove(existing);
        }
        BySpecies[archetype.Species] = archetype;
        ByKey[archetype.Key] = archetype;
        AllList.Add(archetype);
    }

    public static bool TryGet(MobSpecies species, out MobArchetype archetype)
        => BySpecies.TryGetValue(species, out archetype);

    public static bool TryGetByKey(string key, out MobArchetype archetype)
    {
        if (string.IsNullOrWhiteSpace(key)) { archetype = null; return false; }
        return ByKey.TryGetValue(key, out archetype);
    }

    public static MobArchetype Get(MobSpecies species)
        => BySpecies.TryGetValue(species, out var archetype)
            ? archetype
            : throw new ArgumentOutOfRangeException(nameof(species));

    private static void RegisterDefaults()
    {
        static void Add(
            MobSpecies species, string key, MobDefinition def,
            MobFaction faction, MobLocomotion locomotion, MobImmunities immunities,
            float babyHalfW, float babyH, float walkPhase,
            float idleRange, float idleMin, float idleSpan, bool canBreed)
            => Register(new MobArchetype(species, key, def, faction, locomotion, immunities,
                babyHalfW, babyH, walkPhase, idleRange, idleMin, idleSpan, canBreed));

        // Classic farm animals (0..3)
        Add(MobSpecies.Pig, "mdsm:pig", MobDefinitions.Get(MobSpecies.Pig),
            MobFaction.Passive, MobLocomotion.Ground, MobImmunities.None,
            0.30f, 0.80f, 4.10f, 14f, 16f, 18f, true);
        Add(MobSpecies.Cow, "mdsm:cow", MobDefinitions.Get(MobSpecies.Cow),
            MobFaction.Passive, MobLocomotion.Ground, MobImmunities.None,
            0.32f, 1.20f, 2.70f, 14f, 16f, 18f, true);
        Add(MobSpecies.Sheep, "mdsm:sheep", MobDefinitions.Get(MobSpecies.Sheep),
            MobFaction.Passive, MobLocomotion.Ground, MobImmunities.None,
            0.30f, 0.95f, 2.85f, 14f, 16f, 18f, true);
        Add(MobSpecies.Chicken, "mdsm:chicken", MobDefinitions.Get(MobSpecies.Chicken),
            MobFaction.Passive, MobLocomotion.Ground, MobImmunities.None,
            0.20f, 0.65f, 4.80f, 14f, 16f, 18f, true);

        // Hostile cave mobs (4..6)
        Add(MobSpecies.Zombie, "mdsm:zombie", MobDefinitions.Get(MobSpecies.Zombie),
            MobFaction.Hostile, MobLocomotion.Ground, MobImmunities.None,
            0.30f, 1.80f, 2.85f, 10f, 25f, 30f, false);
        Add(MobSpecies.Skeleton, "mdsm:skeleton", MobDefinitions.Get(MobSpecies.Skeleton),
            MobFaction.Hostile, MobLocomotion.Ground, MobImmunities.None,
            0.30f, 1.80f, 2.90f, 8f, 90f, 90f, false);
        Add(MobSpecies.Spider, "mdsm:spider", MobDefinitions.Get(MobSpecies.Spider),
            MobFaction.Hostile, MobLocomotion.Climber, MobImmunities.None,
            0.70f, 0.85f, 4.40f, 10f, 25f, 30f, false);

        // Wildlife (7..13) + Slime pets (14)
        Add(MobSpecies.Deer, "mdsm:deer", MobDefinitions.Get(MobSpecies.Deer),
            MobFaction.Passive, MobLocomotion.Ground, MobImmunities.None,
            0.28f, 1.05f, 2.65f, 14f, 16f, 18f, true);
        Add(MobSpecies.GrizzlyBear, "mdsm:grizzly_bear", MobDefinitions.Get(MobSpecies.GrizzlyBear),
            MobFaction.Neutral, MobLocomotion.Ground, MobImmunities.None,
            0.30f, 0.65f, 2.35f, 14f, 16f, 18f, false);
        Add(MobSpecies.MountainGoat, "mdsm:mountain_goat", MobDefinitions.Get(MobSpecies.MountainGoat),
            MobFaction.Neutral, MobLocomotion.Ground, MobImmunities.None,
            0.30f, 0.65f, 3.30f, 14f, 16f, 18f, true);
        Add(MobSpecies.DesertFox, "mdsm:desert_fox", MobDefinitions.Get(MobSpecies.DesertFox),
            MobFaction.Passive, MobLocomotion.Ground, MobImmunities.None,
            0.30f, 0.65f, 4.15f, 14f, 16f, 18f, false);
        Add(MobSpecies.MarshFrog, "mdsm:marsh_frog", MobDefinitions.Get(MobSpecies.MarshFrog),
            MobFaction.Passive, MobLocomotion.Hopper, MobImmunities.None,
            0.30f, 0.65f, 0f, 14f, 16f, 18f, false);
        Add(MobSpecies.Wolf, "mdsm:wolf", MobDefinitions.Get(MobSpecies.Wolf),
            MobFaction.Neutral, MobLocomotion.Ground, MobImmunities.None,
            0.30f, 0.65f, 3.05f, 14f, 16f, 18f, false);
        Add(MobSpecies.Coyote, "mdsm:coyote", MobDefinitions.Get(MobSpecies.Coyote),
            MobFaction.Neutral, MobLocomotion.Ground, MobImmunities.None,
            0.30f, 0.65f, 3.20f, 14f, 16f, 18f, false);
        Add(MobSpecies.Slime, "mdsm:slime", MobDefinitions.Get(MobSpecies.Slime),
            MobFaction.Passive, MobLocomotion.Hopper,
            MobImmunities.Fire | MobImmunities.Lava | MobImmunities.Fall | MobImmunities.Drowning | MobImmunities.Heat,
            0.30f, 0.65f, 0f, 14f, 16f, 18f, false);

        // Ecosystem expansion (15..25)
        Add(MobSpecies.Tiger, "mdsm:tiger", MobDefinitions.Get(MobSpecies.Tiger),
            MobFaction.Neutral, MobLocomotion.Ground, MobImmunities.None,
            0.30f, 0.65f, 2.45f, 14f, 16f, 18f, false);
        // Fixed: Baby Rabbit hitbox (0.16 x 0.34) is smaller than adult Rabbit (0.24 x 0.50).
        Add(MobSpecies.Rabbit, "mdsm:rabbit", MobDefinitions.Get(MobSpecies.Rabbit),
            MobFaction.Passive, MobLocomotion.Hopper, MobImmunities.None,
            0.16f, 0.34f, 4.60f, 14f, 16f, 18f, true);
        Add(MobSpecies.Pheasant, "mdsm:pheasant", MobDefinitions.Get(MobSpecies.Pheasant),
            MobFaction.Passive, MobLocomotion.Ground, MobImmunities.None,
            0.30f, 0.65f, 4.10f, 14f, 16f, 18f, false);
        Add(MobSpecies.Turkey, "mdsm:turkey", MobDefinitions.Get(MobSpecies.Turkey),
            MobFaction.Passive, MobLocomotion.Ground, MobImmunities.None,
            0.30f, 0.65f, 3.20f, 14f, 16f, 18f, false);

        // Flying birds (19..25)
        Add(MobSpecies.Robin, "mdsm:robin", MobDefinitions.Get(MobSpecies.Robin),
            MobFaction.Passive, MobLocomotion.Flyer, MobImmunities.Fall,
            0.30f, 0.65f, 5.20f, 14f, 16f, 18f, false);
        Add(MobSpecies.Cardinal, "mdsm:cardinal", MobDefinitions.Get(MobSpecies.Cardinal),
            MobFaction.Passive, MobLocomotion.Flyer, MobImmunities.Fall,
            0.30f, 0.65f, 5.20f, 14f, 16f, 18f, false);
        Add(MobSpecies.BlueJay, "mdsm:blue_jay", MobDefinitions.Get(MobSpecies.BlueJay),
            MobFaction.Passive, MobLocomotion.Flyer, MobImmunities.Fall,
            0.30f, 0.65f, 5.20f, 14f, 16f, 18f, false);
        Add(MobSpecies.Goldfinch, "mdsm:goldfinch", MobDefinitions.Get(MobSpecies.Goldfinch),
            MobFaction.Passive, MobLocomotion.Flyer, MobImmunities.Fall,
            0.30f, 0.65f, 5.20f, 14f, 16f, 18f, false);
        Add(MobSpecies.Crow, "mdsm:crow", MobDefinitions.Get(MobSpecies.Crow),
            MobFaction.Passive, MobLocomotion.Flyer, MobImmunities.Fall,
            0.30f, 0.65f, 4.30f, 14f, 16f, 18f, false);
        Add(MobSpecies.Raven, "mdsm:raven", MobDefinitions.Get(MobSpecies.Raven),
            MobFaction.Passive, MobLocomotion.Flyer, MobImmunities.Fall,
            0.30f, 0.65f, 3.60f, 14f, 16f, 18f, false);
        Add(MobSpecies.Owl, "mdsm:owl", MobDefinitions.Get(MobSpecies.Owl),
            MobFaction.Passive, MobLocomotion.Flyer, MobImmunities.Fall,
            0.30f, 0.65f, 3.50f, 14f, 16f, 18f, false);
        Add(MobSpecies.Fairy, "mdsm:fairy", MobDefinitions.Get(MobSpecies.Fairy),
            MobFaction.Passive, MobLocomotion.Flyer, MobImmunities.Fall,
            0.30f, 0.65f, 3.20f, 14f, 16f, 18f, false);
    }
}
