using MDSM.Audio;
using MDSM.ContentModel;
using MDSM.Gameplay;
using MDSM.Inventories;

namespace MDSM.Worlds;

public static class CherryContent
{
    static CherryContent() { System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle); }

    public const int Tile = 148;
    public static readonly ContentKey Key = new("mdsm:cherry_leaves");

    public static BlockType Leaves { get; private set; }
    public static ItemId LeavesItem { get; private set; }

    public static bool IsLeaves(BlockType block) => Leaves != BlockType.Air && block == Leaves;
    public static bool IsAnyLeaves(BlockType block) => block == BlockType.Leaves || IsLeaves(block);

    internal static void Register()
    {
        TextureRegistries.Terrain.Alias(new("mdsm:block/cherry_leaves"), Tile);
        Leaves = RuntimeContent.RegisterBlock(
            Key,
            new("CHERRY LEAVES", Solid: true, Opaque: false, Shape: BlockShape.Cube, SideTile: Tile, MiningSeconds: 0.3f),
            traits: new BlockTraits(Mining: new(MiningCategory.Fragile, 0.2f), Sound: SoundMaterial.Grass));
        LeavesItem = RuntimeContent.RegisterItem(
            Key,
            new("CHERRY LEAVES", Category: CreativeCategory.NaturalBlocks),
            Leaves);
    }
}
