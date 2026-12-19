using MDSM.Audio;
using MDSM.ContentModel;
using MDSM.Gameplay;
using MDSM.Inventories;

namespace MDSM.Worlds;

public static class IceContent
{
    static IceContent() { System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle); }

    public const int Tile = 147;
    public static readonly ContentKey Key = new("mdsm:ice");

    public static BlockType Block { get; private set; }
    public static ItemId Item { get; private set; }

    public static bool IsIce(BlockType block) => Block != BlockType.Air && block == Block;

    internal static void Register()
    {
        TextureRegistries.Terrain.Alias(new("mdsm:block/ice"), Tile);
        Block = RuntimeContent.RegisterBlock(
            Key,
            new("ICE", Solid: true, Opaque: false, Shape: BlockShape.Cube, SideTile: Tile, MiningSeconds: 0.5f),
            traits: new BlockTraits(Mining: new(MiningCategory.Fragile, 0.5f), Sound: SoundMaterial.Glass));
        Item = RuntimeContent.RegisterItem(
            Key,
            new("ICE", Category: CreativeCategory.NaturalBlocks),
            Block);
    }
}
