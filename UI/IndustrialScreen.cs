using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Worlds;
using MDSM.Persistence;
namespace MDSM.UI;
internal sealed partial class InventoryScreen
{
    private void DrawIndustrial(GameSession session,BlockContainer container,Viewport viewport)
    {
        void Label(string text,int y,Color color){var r=InventoryLayout.At(viewport,false,7,y,162,8);Text(text,r.X,r.Y,_menuScale,color);}
        if(container.Block==IndustrialContent.BatteryPanel){
            var bank=session.World.Electricity.BankAt(container.Cell);
            Label((bank?.Status??"NOT READY")+(bank?.Ready==true?$" {bank.Count} BATTERIES":""),19,MdsmUiStyle.Accent);
            Label(IndustrialBalance.Energy(bank?.EnergyWh??0)+" / "+IndustrialBalance.Energy(bank?.CapacityWh??0),30,MdsmUiStyle.Ink);
            Label("MAX OUT "+ElectricalBalance.Power(bank?.OutputWatts??0),41,MdsmUiStyle.Ink);
            double flow=bank?.FlowWatts??0;
            Label("FLOW "+ElectricalBalance.Power(System.Math.Abs(flow)),52,MdsmUiStyle.Ink);
            Label(flow>1e-6?"CHARGING":flow< -1e-6?"DISCHARGING":"IDLE",63,MdsmUiStyle.Light);
        }else if(container.Block==IndustrialContent.Battery){
            Label(IndustrialBalance.Energy(container.EnergyWh)+" / "+IndustrialBalance.Energy(IndustrialBalance.Capacity),19,MdsmUiStyle.Ink);
            double flow=container.BatteryFlowWatts;
            Label(flow>1e-6?"CHARGING":flow< -1e-6?"DISCHARGING":"IDLE",30,MdsmUiStyle.Accent);
            Label("FLOW "+ElectricalBalance.Power(System.Math.Abs(flow)),41,MdsmUiStyle.Ink);
            Label("IN "+ElectricalBalance.Power(IndustrialBalance.BatteryChargeWatts)+" OUT "+ElectricalBalance.Power(IndustrialBalance.BatteryDischargeWatts),52,MdsmUiStyle.Light);
            Fill(InventoryLayout.At(viewport,false,7,65,162,3),MdsmUiStyle.Inset);
            int width=(int)(162*container.EnergyWh/IndustrialBalance.Capacity);if(width>0)Fill(InventoryLayout.At(viewport,false,7,65,width,3),MdsmUiStyle.Accent);
        }else{
            var s=session.World.Industry.At(container.Cell);
            Label(s?.Complete==true?"READY":"NOT READY",19,MdsmUiStyle.Accent);
            if(container.Block==IndustrialContent.Axle){
                var power=session.World.Electricity.Statistics(container.Cell);
                Label("OUTPUT "+ElectricalBalance.Power(power.Production),35,MdsmUiStyle.Ink);
                Label("DELIVERED "+ElectricalBalance.Power(power.Consumption),49,MdsmUiStyle.Ink);
            }else{
                Label("HAVE "+ElectricalBalance.Power(session.World.Electricity.SupplyAt(container.Cell,IndustrialBalance.TowerWatts)),35,MdsmUiStyle.Ink);
                Label("NEED "+ElectricalBalance.Power(IndustrialBalance.TowerWatts),49,MdsmUiStyle.Ink);
            }
        }
    }
}
