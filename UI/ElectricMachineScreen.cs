using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Networking;
using MDSM.Worlds;
using MDSM.Inventories;
using MDSM.Persistence;

namespace MDSM.UI;

internal sealed partial class InventoryScreen
{
    private void DrawElectricMachine(GameSession session,BlockContainer machine,Viewport viewport,MachineStatsPacket? remoteStats=null)
    {
        double supply = remoteStats?.Supply ?? session.World.Electricity.SupplyAt(machine.Cell,machine.MaximumWatts);
        double allocated = remoteStats?.Allocated ?? machine.AllocatedWatts;
        bool furnace=machine.Block==BlockType.ElectricFurnace;
        int left=furnace?49:29,width=furnace?78:116;
        void Label(string text,int y,Color color)
        {var r=InventoryLayout.At(viewport,false,left,y,width,8);Text(text,r.X,r.Y,_menuScale,color);}
        if(!furnace)
        {
            for(int direction=-1;direction<=1;direction+=2)
            {
                var button=InventoryLayout.ElectricRecipeButton(viewport,direction);
                MdsmUiStyle.Frame(_sprites,_pixel,button,_menuScale);
                Text(direction<0?"<":">",button.X+3*_menuScale,button.Y+2*_menuScale,_menuScale,MdsmUiStyle.Ink);
            }
            var name=InventoryLayout.At(viewport,false,26,18,124,8);
            string product=AdvancedProcessing.ProductName(machine.Block,machine.SelectedRecipe);
            Text(PixelFont.Fit(product,20),name.X,name.Y,_menuScale,MdsmUiStyle.Ink);
            var recipe=machine.PreviewRecipe;
            string material=machine.Block==BlockType.ElectricGlassKiln?$"{recipe.Amount} GLASS > {recipe.Quantity}":
                machine.SelectedRecipe==10?"MASHED POTATO+WHEAT":machine.SelectedRecipe==11?"MASHED POTATO+BOWL":
                machine.SelectedRecipe==7?"1 RAW BEEF":machine.SelectedRecipe==8?"1 RAW CHICKEN":machine.SelectedRecipe==9?"1 RAW MUTTON":machine.SelectedRecipe==5?"1 MILK > 3 BUTTER":machine.SelectedRecipe==6?"SUGAR+2 BUTTER+3 WHT":machine.SelectedRecipe==4?"CARROT+POTATO+POT":machine.SelectedRecipe==0?"1 RAW PORK":machine.SelectedRecipe==1?"1 POTATO":machine.SelectedRecipe==2?"1 CARROT":"1 EGG";
            Label(material,28,MdsmUiStyle.Ink);
            if(machine.IsOverheated)
            {
                DrawOverheatBanner(viewport,27,38,122,twoLine:true);
            }
            else
            {
                Label("MIN "+ElectricalBalance.Power(machine.MinimumWatts),38,MdsmUiStyle.Light);
                Label("HAVE "+ElectricalBalance.Power(supply),48,MdsmUiStyle.Ink);
                Label("USING "+ElectricalBalance.Power(allocated),58,MdsmUiStyle.Accent);
            }

        }
        else
        {
            if(machine.IsOverheated)
            {
                DrawOverheatBanner(viewport,47,16,82,twoLine:true);
                Label("USING 0 W",41,MdsmUiStyle.Light);
            }
            else
            {
                Label("MIN "+ElectricalBalance.Power(machine.MinimumWatts),18,MdsmUiStyle.Light);
                Label("HAVE "+ElectricalBalance.Power(supply),29,MdsmUiStyle.Ink);
                Label("USING "+ElectricalBalance.Power(allocated),40,MdsmUiStyle.Accent);
            }
            Label($"{100*machine.Progress/Math.Max(.001,machine.ProcessingSeconds):0}%",59,MdsmUiStyle.Ink);
        }
        int y=furnace?52:69;
        Fill(InventoryLayout.At(viewport,false,left,y,width,3),MdsmUiStyle.Inset);
        int filled=(int)Math.Clamp(width*machine.Progress/Math.Max(.001,machine.ProcessingSeconds),0,width);
        if(filled>0)Fill(InventoryLayout.At(viewport,false,left,y,filled,3),MdsmUiStyle.Accent);
    }
}
