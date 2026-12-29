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
    MarshFrog = 11, Wolf = 12, Coyote = 13, Slime = 14,
    Tiger = 15, Rabbit = 16, Pheasant = 17, Turkey = 18,
    Robin = 19, Cardinal = 20, BlueJay = 21, Goldfinch = 22,
    Crow = 23, Raven = 24, Owl = 25, Fairy = 26
}
public readonly record struct MobState(
    MobSpecies Species, Vector3 Position, float Yaw, int Health,
    bool Sheared = false, double WoolSeconds = 0, double BabySeconds = 0,
    double LoveSeconds = 0, double BreedCooldown = 0, bool Bred = false,
    double EggSeconds = 300, BurningState Burning = default, Guid Id = default,
    LeashState Leash = default,
    byte SlimeColor = 0, bool SlimeTamed = false, bool SlimeChilled = false,
    string CustomName = null, byte HornsRemaining = 2, byte CoatVariant = 0, ItemId MouthItem = default);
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
    public const int LegacyWildlifeCount = 15;
    public const int TotalSpeciesCount = 27;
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
        // Ecosystem expansion (15..25)
        new(24, 0.50f, 1.05f, 2.35f, WildlifeContent.TigerPelt, 2, "Mobs/tiger"),
        new(4,  0.24f, 0.50f, 2.30f, WildlifeContent.RabbitPelt, 1, "Mobs/rabbit"),
        new(6,  0.28f, 0.72f, 1.95f, WildlifeContent.PheasantFeather, 3, "Mobs/pheasant"),
        new(10, 0.42f, 0.98f, 1.55f, WildlifeContent.TurkeyFeather, 4, "Mobs/turkey"),
        new(4,  0.20f, 0.42f, 1.55f, WildlifeContent.SongbirdFeather, 2, "Mobs/robin"),
        new(4,  0.20f, 0.44f, 1.60f, WildlifeContent.CrimsonFeather, 2, "Mobs/cardinal"),
        new(4,  0.20f, 0.44f, 1.65f, WildlifeContent.BlueJayFeather, 2, "Mobs/blue_jay"),
        new(3,  0.18f, 0.38f, 1.60f, WildlifeContent.GoldenFeather, 2, "Mobs/goldfinch"),
        new(6,  0.26f, 0.58f, 1.75f, WildlifeContent.BlackFeather, 2, "Mobs/crow"),
        new(8,  0.34f, 0.72f, 1.65f, WildlifeContent.RavenFeather, 3, "Mobs/raven"),
        new(8,  0.30f, 0.78f, 1.45f, WildlifeContent.OwlFeather, 3, "Mobs/owl"),
        new(6,  0.34f, 0.68f, 2.20f, SubterraneanContent.FairyDust, 4, "Mobs/fairy"),
    };
    public static bool IsDefined(MobSpecies species) => (uint)species < Definitions.Length;
    public static bool IsHostile(MobSpecies species) => species is MobSpecies.Zombie or MobSpecies.Skeleton or MobSpecies.Spider;
    public static bool IsPassive(MobSpecies species) => IsDefined(species) && !IsHostile(species);
    public static bool IsClassicFarmAnimal(MobSpecies species) => species is >= MobSpecies.Pig and <= MobSpecies.Chicken;
    public static bool IsWildlife(MobSpecies species) => species is >= MobSpecies.Deer and <= MobSpecies.Coyote or >= MobSpecies.Tiger and <= MobSpecies.Owl;
    public static bool IsSlime(MobSpecies species) => species == MobSpecies.Slime;
    public static bool IsFairy(MobSpecies species) => species == MobSpecies.Fairy;
    public static bool IsFlyingBird(MobSpecies species) => species is >= MobSpecies.Robin and <= MobSpecies.Owl;
    public static bool IsGroundGameBird(MobSpecies species) => species is MobSpecies.Pheasant or MobSpecies.Turkey;
    public static bool IsSongbird(MobSpecies species) => species is >= MobSpecies.Robin and <= MobSpecies.Goldfinch;
    public static MobDefinition Get(MobSpecies species) => IsDefined(species) ? Definitions[(int)species]
        : throw new ArgumentOutOfRangeException(nameof(species));
}
