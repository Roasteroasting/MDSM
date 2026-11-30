using MDSM.ContentModel;
using MDSM.Worlds;
namespace MDSM.Inventories;

internal static class PortableBlockSprites
{
    internal static Microsoft.Xna.Framework.Color Tint(ItemId item)=>GlassConstruction.Product(item,out _,out int color)?GlassConstruction.Tint(color):Microsoft.Xna.Framework.Color.White;
    internal static void Register()
    {
        foreach(var (block,tile) in new[]{(BlockType.Door,110),(BlockType.Sign,111),(BlockType.SolarPanel,112),(HouseholdElectrical.Cable,113),(HouseholdElectrical.Outlet,114),(HouseholdElectrical.LightSwitch,115)}){
            var item=RuntimeContent.FromBlock(block);RuntimeContent.SetSprite(item,tile);
            TextureRegistries.Items.Alias(new(RuntimeContent.Key(item).Value.Replace(":",":item/")),tile);
        }
        // Copper wire keeps its existing editable item artwork at tile 85.
        foreach(var item in RuntimeContent.Catalog)if(GlassConstruction.Product(item,out var block,out _)&&(block==GlassConstruction.Door||block==GlassConstruction.Trapdoor))RuntimeContent.SetSprite(item,block==GlassConstruction.Door?116:117);
        TextureRegistries.Items.Alias(new("mdsm:item/glass_door"),116);
        TextureRegistries.Items.Alias(new("mdsm:item/glass_trapdoor"),117);
    }
}
