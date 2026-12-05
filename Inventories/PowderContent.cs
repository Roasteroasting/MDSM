using MDSM.ContentModel;

namespace MDSM.Inventories;

public static class PowderContent
{
    static PowderContent() { System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle); }

    public const int FlintDustSprite = 133;
    public const int GunpowderSprite = 134;

    public static ItemId FlintDust { get; private set; }
    public static ItemId Gunpowder { get; private set; }

    internal static void Register()
    {
        TextureRegistries.Items.Alias(new("mdsm:item/flint_dust"), FlintDustSprite);
        TextureRegistries.Items.Alias(new("mdsm:item/gunpowder"), GunpowderSprite);

        FlintDust = RuntimeContent.RegisterItem(
            new("mdsm:flint_dust"),
            new("FLINT DUST", StackLimit: 64, Sprite: FlintDustSprite, Category: CreativeCategory.Ingredients));
        Gunpowder = RuntimeContent.RegisterItem(
            new("mdsm:gunpowder"),
            new("GUNPOWDER", StackLimit: 64, Sprite: GunpowderSprite, Category: CreativeCategory.Ingredients));
    }
}
