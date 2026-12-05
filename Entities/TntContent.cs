using MDSM.Audio;
using MDSM.ContentModel;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;

namespace MDSM.Entities;

public static class TntContent
{
    static TntContent() { System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle); }

    public const int SideTile = 133;
    public const int TopTile = 134;
    public const int BottomTile = 146;

    public static BlockType Block { get; private set; }
    public static ItemId Item { get; private set; }

    internal static void Register()
    {
        TextureRegistries.Terrain.Alias(new("mdsm:block/tnt/side"), SideTile);
        TextureRegistries.Terrain.Alias(new("mdsm:block/tnt/top"), TopTile);
        TextureRegistries.Terrain.Alias(new("mdsm:block/tnt/bottom"), BottomTile);

        Block = RuntimeContent.RegisterBlock(
            new("mdsm:tnt"),
            new("TNT", Solid: true, Opaque: true, Shape: BlockShape.Cube, SideTile: SideTile, TopTile: TopTile, BottomTile: BottomTile, MiningSeconds: 0f),
            traits: new(Mining: new(MiningCategory.Fragile, 0f), Sound: SoundMaterial.Grass));
        Item = RuntimeContent.RegisterItem(
            new("mdsm:tnt"),
            new("TNT", StackLimit: 64, Category: CreativeCategory.FunctionalBlocks),
            Block);
    }
}
