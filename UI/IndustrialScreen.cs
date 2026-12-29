using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Networking;
using MDSM.Worlds;
using MDSM.Persistence;
namespace MDSM.UI;
internal sealed partial class InventoryScreen
{
    private void DrawIndustrial(GameSession session,BlockContainer container,Viewport viewport,MachineStatsPacket? remoteStats=null)
    {
        void Label(string text,int y,Color color){var r=InventoryLayout.At(viewport,false,7,y,162,8);Text(text,r.X,r.Y,_menuScale,color);}
        if(container.Block==IndustrialContent.BatteryPanel){
            if(container.IsOverheated){
                DrawOverheatBanner(viewport,7,17,162,twoLine:false);
                if(remoteStats is MachineStatsPacket rso){
                    Label(IndustrialBalance.Energy(rso.Allocated)+" / "+IndustrialBalance.Energy(rso.CapacityWh),33,MdsmUiStyle.Light);
                    Label("MAX OUT 0 W",44,MdsmUiStyle.Light);
                    Label("FLOW 0 W",55,MdsmUiStyle.Light);
                }else{
                    var bank=session.World.Electricity.BankAt(container.Cell);
                    Label(IndustrialBalance.Energy(bank?.EnergyWh??0)+" / "+IndustrialBalance.Energy(bank?.CapacityWh??0),33,MdsmUiStyle.Light);
                    Label("MAX OUT 0 W",44,MdsmUiStyle.Light);
                    Label("FLOW 0 W",55,MdsmUiStyle.Light);
                }
            }else if(remoteStats is MachineStatsPacket rs){
                Label((string.IsNullOrEmpty(rs.Status)?"NOT READY":rs.Status)+(rs.Ready?$" {rs.BatteryCount} BATTERIES":""),19,MdsmUiStyle.Accent);
                Label(IndustrialBalance.Energy(rs.Allocated)+" / "+IndustrialBalance.Energy(rs.CapacityWh),30,MdsmUiStyle.Ink);
                Label("MAX OUT "+ElectricalBalance.Power(rs.Supply),41,MdsmUiStyle.Ink);
                double flow=rs.FlowWatts;
                Label("FLOW "+ElectricalBalance.Power(System.Math.Abs(flow)),52,MdsmUiStyle.Ink);
                Label(flow>1e-6?"CHARGING":flow< -1e-6?"DISCHARGING":"IDLE",63,MdsmUiStyle.Light);
            }else{
                var bank=session.World.Electricity.BankAt(container.Cell);
                Label((bank?.Status??"NOT READY")+(bank?.Ready==true?$" {bank.Count} BATTERIES":""),19,MdsmUiStyle.Accent);
                Label(IndustrialBalance.Energy(bank?.EnergyWh??0)+" / "+IndustrialBalance.Energy(bank?.CapacityWh??0),30,MdsmUiStyle.Ink);
                Label("MAX OUT "+ElectricalBalance.Power(bank?.OutputWatts??0),41,MdsmUiStyle.Ink);
                double flow=bank?.FlowWatts??0;
                Label("FLOW "+ElectricalBalance.Power(System.Math.Abs(flow)),52,MdsmUiStyle.Ink);
                Label(flow>1e-6?"CHARGING":flow< -1e-6?"DISCHARGING":"IDLE",63,MdsmUiStyle.Light);
            }
        }else if(container.Block==IndustrialContent.Battery){
            if(container.IsOverheated){
                DrawOverheatBanner(viewport,7,17,162,twoLine:false);
                Label(IndustrialBalance.Energy(container.EnergyWh)+" / "+IndustrialBalance.Energy(IndustrialBalance.Capacity),33,MdsmUiStyle.Light);
                Label("FLOW 0 W",45,MdsmUiStyle.Light);
            }else{
                Label(IndustrialBalance.Energy(container.EnergyWh)+" / "+IndustrialBalance.Energy(IndustrialBalance.Capacity),19,MdsmUiStyle.Ink);
                double flow=remoteStats?.FlowWatts??container.BatteryFlowWatts;
                Label(flow>1e-6?"CHARGING":flow< -1e-6?"DISCHARGING":"IDLE",30,MdsmUiStyle.Accent);
                Label("FLOW "+ElectricalBalance.Power(System.Math.Abs(flow)),41,MdsmUiStyle.Ink);
                Label("IN "+ElectricalBalance.Power(IndustrialBalance.BatteryChargeWatts)+" OUT "+ElectricalBalance.Power(IndustrialBalance.BatteryDischargeWatts),52,MdsmUiStyle.Light);
            }
            Fill(InventoryLayout.At(viewport,false,7,65,162,3),MdsmUiStyle.Inset);
            int width=(int)(162*container.EnergyWh/IndustrialBalance.Capacity);if(width>0)Fill(InventoryLayout.At(viewport,false,7,65,width,3),MdsmUiStyle.Accent);
        }else{
            if(container.IsOverheated)DrawOverheatBanner(viewport,7,17,162,twoLine:false);
            else{
                bool complete=remoteStats?.Ready ?? session.World.Industry.At(container.Cell)?.Complete==true;
                Label(complete?"READY":"NOT READY",19,MdsmUiStyle.Accent);
            }
            if(container.Block==IndustrialContent.Axle){
                double prod=container.IsOverheated?0:remoteStats?.Production ?? session.World.Electricity.Statistics(container.Cell).Production;
                double cons=container.IsOverheated?0:remoteStats?.Consumption ?? session.World.Electricity.Statistics(container.Cell).Consumption;
                Label("OUTPUT "+ElectricalBalance.Power(prod),35,MdsmUiStyle.Ink);
                Label("DELIVERED "+ElectricalBalance.Power(cons),49,MdsmUiStyle.Ink);
            }else{
                double have=container.IsOverheated?0:remoteStats?.Supply ?? session.World.Electricity.SupplyAt(container.Cell,IndustrialBalance.TowerWatts);
                Label("HAVE "+ElectricalBalance.Power(have),35,MdsmUiStyle.Ink);
                Label("NEED "+ElectricalBalance.Power(IndustrialBalance.TowerWatts),49,MdsmUiStyle.Ink);
            }
        }
    }
}
