using System;
using Microsoft.Xna.Framework;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Gameplay;

namespace MDSM.Entities;

// Persistent species IDs. Existing IDs 0..6 are frozen for save compatibility.
public enum MobSpecies : byte
{
    Pig = 0, Cow = 1, Sheep = 2, Chicken = 3,
    Zombie = 4, Skeleton = 5, Spider = 6,
    Deer = 7, GrizzlyBear = 8, MountainGoat = 9, DesertFox = 10,
    MarshFrog = 11, Wolf = 12, Coyote = 13, Slime = 14
}
public readonly record struct MobState(
    MobSpecies Species, Vector3 Position, float Yaw, int Health,
    bool Sheared = false, double WoolSeconds = 0, double BabySeconds = 0,
    double LoveSeconds = 0, double BreedCooldown = 0, bool Bred = false,
    double EggSeconds = 300, BurningState Burning = default, Guid Id = default,
    LeashState Leash = default,
    byte SlimeColor = 0, bool SlimeTamed = false, bool SlimeChilled = false,
    string CustomName = null, byte HornsRemaining = 2);
// Legacy pig-only save representation; binary readers/writers retain its existing fields.
public readonly record struct PigState(Vector3 Position, float Yaw, int Health,double BabySeconds=0,double LoveSeconds=0,double BreedCooldown=0,bool Bred=false,BurningState Burning=default,Guid Id=default,LeashState Leash=default)
{
    public MobState ToMobState() => new(MobSpecies.Pig, Position, Yaw, Health,BabySeconds:BabySeconds,LoveSeconds:LoveSeconds,BreedCooldown:BreedCooldown,Bred:Bred,Burning:Burning,Id:Id,Leash:Leash);
}
public readonly record struct MobDefinition(int MaximumHealth, float HalfWidth, float Height, float WalkSpeed,
    ItemId Drop, int MaximumDrop, string Texture);

public static class MobDefinitions
{
    public const int SpeciesCount = 4; // Classic farm-animal count retained for legacy binary saves & tests.
    public const int LegacyPassiveCount = 4;
    public const int TotalSpeciesCount = 15;
    private static readonly MobDefinition[] Definitions =
    {
        new(10, 0.45f, 1.0f, 1.60f, Items.RawPorkchop, 2, "Mobs/pig"),
        new(10, 0.45f, 1.8f, 1.25f, Items.Leather, 4, "Mobs/cow"),
        new(10, 0.45f, 1.3f, 1.35f, Items.FromBlock(BlockType.WhiteWool), 4, "Mobs/sheep"),
        new(6, 0.30f, 0.95f, 1.85f, Items.Feather, 4, "Mobs/chicken"),
        new(20, 0.30f, 1.80f, 1.40f, Items.RottenFlesh, 4, "Mobs/zombie"),
        new(20, 0.30f, 1.80f, 1.75f, Items.Bone, 4, "Mobs/skeleton"),
        new(16, 0.70f, 0.85f, 2.35f, Items.String, 4, "Mobs/spider"),
        // New biome-specific wildlife (7..13) + Slime pets (14)
        new(10, 0.40f, 1.65f, 2.00f, WildlifeContent.DeerAntler, 2, "Mobs/deer"),
        new(28, 0.65f, 1.45f, 1.45f, WildlifeContent.BearPelt, 2, "Mobs/grizzly_bear"),
        new(12, 0.40f, 1.25f, 1.75f, WildlifeContent.GoatHorn, 1, "Mobs/mountain_goat"),
        new(8,  0.32f, 0.75f, 2.45f, WildlifeContent.FoxPelt, 1, "Mobs/desert_fox"),
        new(6,  0.32f, 0.48f, 1.65f, WildlifeContent.MarshSlime, 2, "Mobs/marsh_frog"),
        new(14, 0.40f, 1.05f, 2.15f, WildlifeContent.WolfPelt, 2, "Mobs/wolf"),
        new(12, 0.36f, 1.00f, 2.25f, WildlifeContent.CoyotePelt, 2, "Mobs/coyote"),
        new(10, 0.50f, 0.55f, 1.65f, default, 0, "Mobs/slime"),
    };
    public static bool IsDefined(MobSpecies species) => (uint)species < Definitions.Length;
    public static bool IsHostile(MobSpecies species) => species is MobSpecies.Zombie or MobSpecies.Skeleton or MobSpecies.Spider;
    public static bool IsPassive(MobSpecies species) => IsDefined(species) && !IsHostile(species);
    public static bool IsClassicFarmAnimal(MobSpecies species) => species is >= MobSpecies.Pig and <= MobSpecies.Chicken;
    public static bool IsWildlife(MobSpecies species) => species is >= MobSpecies.Deer and <= MobSpecies.Coyote;
    public static bool IsSlime(MobSpecies species) => species == MobSpecies.Slime;
    public static MobDefinition Get(MobSpecies species) => IsDefined(species) ? Definitions[(int)species]
        : throw new ArgumentOutOfRangeException(nameof(species));
}
