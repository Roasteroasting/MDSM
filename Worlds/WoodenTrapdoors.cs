using MDSM.Audio;
using MDSM.ContentModel;
using MDSM.Gameplay;
using MDSM.Inventories;
namespace MDSM.Worlds;

public static class WoodenTrapdoors
{
    static WoodenTrapdoors(){System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle);}
    public static BlockType Block {get;private set;}
    public static bool Is(BlockType block)=>WoodContent.IsTrapdoor(block);
    internal static void Register()
    {
        TextureRegistries.Terrain.Alias(new("mdsm:block/wooden_trapdoor/side"),145);
        TextureRegistries.Items.Alias(new("mdsm:item/wooden_trapdoor"),118);
        var schema=new BlockStateSchema(new[]{("color","clear",new[]{"clear"}),("facing","north",new[]{"north","east","south","west"}),("open","false",new[]{"false","true"}),("half","bottom",new[]{"bottom","top"}),("hinge","left",new[]{"left","right"})});
        Block=RuntimeContent.RegisterBlock(new("mdsm:wooden_trapdoor"),new("WOODEN TRAPDOOR",true,false,BlockShape.WoodenTrapdoor,145,MiningSeconds:3),schema,
            new(Mining:new(MiningCategory.Wood,2),Sound:SoundMaterial.Wood));
        RuntimeContent.RegisterItem(new("mdsm:wooden_trapdoor"),new("WOODEN TRAPDOOR",Sprite:118,Category:CreativeCategory.FunctionalBlocks),Block);
    }
}
