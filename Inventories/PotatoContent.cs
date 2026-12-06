using MDSM.ContentModel;

namespace MDSM.Inventories;

public static class PotatoContent
{
    static PotatoContent() { System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle); }

    public const int BowlSprite = 135;
    public const int MashedPotatoesSprite = 136;
    public const int PotatoKnishSprite = 137;
    public const int CookedMashedPotatoesSprite = 138;

    public static ItemId Bowl { get; private set; }
    public static ItemId MashedPotatoes { get; private set; }
    public static ItemId PotatoKnish { get; private set; }
    public static ItemId CookedMashedPotatoes { get; private set; }

    internal static void Register()
    {
        TextureRegistries.Items.Alias(new("mdsm:item/bowl"), BowlSprite);
        TextureRegistries.Items.Alias(new("mdsm:item/mashed_potatoes"), MashedPotatoesSprite);
        TextureRegistries.Items.Alias(new("mdsm:item/potato_knish"), PotatoKnishSprite);
        TextureRegistries.Items.Alias(new("mdsm:item/cooked_mashed_potatoes"), CookedMashedPotatoesSprite);

        Bowl = RuntimeContent.RegisterItem(
            new("mdsm:bowl"),
            new("BOWL", StackLimit: 64, Sprite: BowlSprite, Category: CreativeCategory.Ingredients));
        MashedPotatoes = RuntimeContent.RegisterItem(
            new("mdsm:mashed_potatoes"),
            new("MASHED POTATOES", StackLimit: 64, Sprite: MashedPotatoesSprite, Category: CreativeCategory.Food));
        PotatoKnish = RuntimeContent.RegisterItem(
            new("mdsm:potato_knish"),
            new("POTATO KNISH", StackLimit: 1, Sprite: PotatoKnishSprite, Category: CreativeCategory.Food, FoodHealing: 7));
        CookedMashedPotatoes = RuntimeContent.RegisterItem(
            new("mdsm:cooked_mashed_potatoes"),
            new("COOKED MASHED POTATOES", StackLimit: 1, Sprite: CookedMashedPotatoesSprite, Category: CreativeCategory.Food, FoodHealing: 6, FoodContainer: Bowl));
    }
}
