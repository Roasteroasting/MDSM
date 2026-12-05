using MDSM.ContentModel;
using MDSM.Inventories;

namespace MDSM.Entities;

public static class BoatContent
{
    static BoatContent() { System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle); }

    public const int WoodenBoatSprite = 132;
    public static ItemId WoodenBoat { get; private set; }

    internal static void Register()
    {
        TextureRegistries.Items.Alias(new("mdsm:item/wooden_boat"), WoodenBoatSprite);
        WoodenBoat = RuntimeContent.RegisterItem(
            new("mdsm:wooden_boat"),
            new("WOODEN BOAT", StackLimit: 1, Sprite: WoodenBoatSprite, Category: CreativeCategory.Tools));
    }
}
