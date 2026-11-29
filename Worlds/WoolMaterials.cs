using System;
using System.Collections.Generic;
using MDSM.Inventories;

namespace MDSM.Worlds;

// Color is an explicit static block-state property, independent of orientation.
public static class WoolMaterials
{
    public const int CarpetItemStart=378;
    public static bool Block(BlockType b)=>b is BlockType.WhiteWool or BlockType.Carpet;
    public static bool Item(ItemId i)=>i.Value==23||i.Value is >=363 and <=393;
    public static bool Carpet(ItemId i)=>i.Value is >=378 and <=393;
    public static int Color(ItemId i)=>i.Value==23?0:i.Value<378?i.Value-362:i.Value-378;
    public static ItemId Wool(int c)=>c==0?new(23):new((ushort)(362+c));
    public static ItemId Rug(int c)=>new((ushort)(378+c));
    public static int Tile(int c)=>15;
    public static Microsoft.Xna.Framework.Color Tint(int c)=>DyePalette.WoolTint(c);
    public static ItemId Drop(World w,Point3 p)=>w.GetBlock(p.X,p.Y,p.Z)==BlockType.Carpet?Rug(w.WoolColor(p)):Wool(w.WoolColor(p));
    public static ShapedRecipe DyeRecipe(CraftingGrid grid)
    {
        if(grid.Station!=CraftingStation.Standard)return null;
        int dye=-1,quantity=0,dyes=0;bool? carpet=null;var ingredients=new List<CraftingIngredient>();
        for(int i=0;i<grid.SlotCount;i++)
        {
            var s=grid[i];if(s.IsEmpty)continue;
            if(Item(s.Item)){
                if(carpet.HasValue&&carpet.Value!=Carpet(s.Item))return null;
                carpet=Carpet(s.Item);quantity+=s.Count;
            }else if(s.Item.Value is >=344 and <=359){int color=s.Item.Value-344;if(dye>=0&&dye!=color)return null;dye=color;dyes+=s.Count;}
            else return null;
            ingredients.Add(new(s.Item,s.Count));
        }
        if(dye<0||quantity<1||quantity>64||quantity!=dyes)return null;
        // A shapeless recipe records the complete current batch, consumed atomically.
        var cells=new CraftingIngredient[grid.SlotCount];ingredients.CopyTo(cells);
        return new(grid.Width,grid.Width,cells,new(carpet==true?Rug(dye):Wool(dye),quantity),true);
    }
}
