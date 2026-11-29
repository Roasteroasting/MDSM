using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MDSM.Inventories;

namespace MDSM.UI;

internal sealed partial class InventoryScreen
{
    private static readonly ItemStack[] TabIcons=CreateTabIcons();
    private static ItemStack[] CreateTabIcons()
    {
        var icons=new ItemStack[CreativeCategories.Tabs.Length];
        foreach(var tab in CreativeCategories.Tabs){var item=CreativeCategories.Icon(tab);if(item!=default)icons[(int)tab]=new(item,1);}
        return icons;
    }
    private void DrawCreativeTabs(Viewport viewport,MouseState mouse)
    {
        foreach(var category in CreativeCategories.Tabs)
        {
            var tab=InventoryLayout.CreativeTab(viewport,category);
            MdsmUiStyle.Frame(_sprites,_pixel,tab,_menuScale);
            if(category==SelectedCategory)Fill(new(tab.X+2*_menuScale,tab.Bottom-3*_menuScale,tab.Width-4*_menuScale,_menuScale),MdsmUiStyle.Accent);
            if(tab.Contains(mouse.Position))Fill(tab,Color.White*.15f);
            int side=System.Math.Max(1,tab.Width*2/3);
            var icon=new Rectangle(tab.Center.X-side/2,tab.Center.Y-side/2,side,side);
            if(category is CreativeCategory.Search or CreativeCategory.Inventory)
                _sprites.Draw(_atlas.CreativeTabs,icon,new Rectangle(category==CreativeCategory.Search?0:16,0,16,16),Color.White);
            else ItemIcons.Draw(_sprites,_atlas,_pixel,TabIcons[(int)category],icon,false,_menuScale,0);
        }
    }
}
