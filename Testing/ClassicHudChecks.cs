using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.UI;
using MDSM.Core;
using MDSM.Inventories;
using MDSM.Rendering;
using MDSM.Worlds;
namespace MDSM.Testing;
internal static class ClassicHudChecks
{
    internal static void Layout()
    {
        SurvivalChecks.HealthAndHearts();
        foreach(var size in new[]{new Point(320,240),new(854,480),new(1280,720),new(1920,1080)})
        {
            var v=new Viewport(0,0,size.X,size.Y);int s=ClassicHudLayout.Scale(v);var b=ClassicHudLayout.Bar(v);var hearts=HealthHud.Bounds(v);var armor=ClassicHudLayout.Armor(v);
            Check(b.Width==182*s&&b.Height==22*s&&b.Bottom==v.Height&&Math.Abs(b.Center.X-v.Width/2)<=1,"Hotbar proportions/anchor differ from Beta.");
            Check(hearts.Y==armor.Y&&hearts.Right<armor.Left&&armor.Right<b.Right,"Health/armor do not share separate left/right halves.");
            Rectangle led=ClassicHudLayout.BootsIndicator(v);
            Check(led.Left>=hearts.Right && led.Right<=armor.Left && led.Center.X==b.Center.X && led.Bottom<=b.Top,
                "Running Boots indicator is outside the center gap.");
            for(int i=0;i<9;i++)Check(b.Contains(InventoryLayout.HotbarSlot(v,i))&&ClassicHudLayout.Selection(v,i).Width==24*s,"Slot or selection layout escaped the strip.");
            Check(BreathHud.Bounds(v,30).Bottom<armor.Y-10*s,"Breath overlaps the additional armor row.");
            Rectangle creativeLabel=ClassicHudLayout.SelectedItemLabel(v,12,true,0,false,false,out int creativeScale);
            Rectangle survivalLabel=ClassicHudLayout.SelectedItemLabel(v,12,false,20,true,true,out int survivalScale);
            Check(creativeScale==s && survivalScale==s,"Hotbar selected-item label did not match HUD UI scale.");
            Check(creativeLabel.Bottom<b.Top && creativeLabel.Left>=0 && creativeLabel.Right<=v.Width,"Creative hotbar label overlapped hotbar or escaped viewport.");
            Check(survivalLabel.Bottom<BreathHud.Bounds(v,20).Top && survivalLabel.Left>=0 && survivalLabel.Right<=v.Width,"Survival hotbar label overlapped breath/status rows.");
            Rectangle tip=InventoryLayout.Tooltip(v,new Point(v.Width/2,v.Height/2),12,s,out Point tipOrigin,out int tipScale);
            Check(tipScale==s && tip.Height==11*s && tipOrigin.X>tip.X && tipOrigin.Y>tip.Y && tip.Left>=0 && tip.Right<=v.Width && tip.Top>=0 && tip.Bottom<=v.Height,
                "Inventory tooltip did not scale with UI scale or escaped viewport.");
            Rectangle edgeTip=InventoryLayout.Tooltip(v,new Point(v.Width-1,1),20,s,out _,out _);
            Check(edgeTip.Left>=0 && edgeTip.Right<=v.Width && edgeTip.Top>=0 && edgeTip.Bottom<=v.Height,"Edge-clamped inventory tooltip escaped viewport.");
            Rectangle shortNotice=ClassicHudLayout.NotificationBox(v,5,1,out Point snOrigin,out int snScale);
            Rectangle longNotice=ClassicHudLayout.NotificationBox(v,16,1,out _,out _);
            Rectangle twoLineNotice=ClassicHudLayout.NotificationBox(v,10,2,out _,out _);
            Check(shortNotice.Width==(5*6-1)*snScale+11*snScale && longNotice.Width>shortNotice.Width && twoLineNotice.Height>shortNotice.Height
                && snOrigin.X>shortNotice.X && snOrigin.Y>shortNotice.Y && v.Bounds.Contains(shortNotice) && v.Bounds.Contains(longNotice) && v.Bounds.Contains(twoLineNotice),
                "HUD notification box did not fit text tightly or escaped viewport.");
        }
        var labelInv=new Inventory();
        labelInv.SetSlot(0,new ItemStack(Items.FromBlock(BlockType.Dirt),10));
        labelInv.SetSlot(1,new ItemStack(Items.FromBlock(BlockType.Stone),4));
        var label=new HotbarItemLabel();
        label.Update(labelInv,true,0.016);
        Check(label.Text=="" && label.Alpha==0f,"Hotbar label should stay quiet on initial frame.");
        labelInv.SelectedSlot=1;
        label.Update(labelInv,true,0.016);
        Check(label.Text==Items.Name(Items.FromBlock(BlockType.Stone)) && label.Alpha==1f,"Hotbar label did not trigger on slot change.");
        label.Update(labelInv,true,1.5);
        Check(label.Alpha==1f,"Hotbar label faded too early.");
        label.Update(labelInv,true,0.25);
        Check(label.Alpha>0.4f && label.Alpha<0.6f,"Hotbar label did not fade smoothly.");
        label.Update(labelInv,true,0.25);
        Check(label.Text=="" && label.Alpha==0f,"Hotbar label did not clear after duration.");
        labelInv.SetSlot(1,new ItemStack(Items.FromBlock(BlockType.Stone),3));
        label.Update(labelInv,true,0.016);
        Check(label.Text=="","Count change of the same selected item should not re-trigger hotbar label.");
        labelInv.SelectedSlot=0;
        label.Update(labelInv,true,0.016);
        Check(label.Text==Items.Name(Items.FromBlock(BlockType.Dirt)),"Hotbar label did not update to newly selected item.");
        label.Update(labelInv,false,0.016);
        Check(label.Text=="","Hotbar label must hide while inventory/menu is open.");
        labelInv.SelectedSlot=1;
        label.Update(labelInv,false,0.016);
        label.Update(labelInv,true,0.016);
        Check(label.Text=="","Inventory-screen hotbar edits should not spuriously trigger the label on close.");
        labelInv.SelectedSlot=2;
        label.Update(labelInv,true,0.016);
        Check(label.Text=="","Selecting an empty hotbar slot should not show a label.");
    }
    private static void Check(bool b,string m){if(!b)throw new Exception(m);}
    internal static int Run(){try{Layout();PresentationChecks.ViewModels();using var game=new Preview();game.Run();Check(game.Passed,"HUD preview did not finish.");return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}}
    private sealed class Preview:Game
    {
        private readonly GraphicsDeviceManager _graphics;internal bool Passed;
        internal Preview(){_graphics=new(this){PreferredBackBufferWidth=854,PreferredBackBufferHeight=480};Content.RootDirectory=Path.Combine(AppContext.BaseDirectory,"Content");IsFixedTimeStep=false;}
        protected override void Draw(GameTime time)
        {
            var atlas=new TextureAtlas(Content);using var hud=new Hud(GraphicsDevice,atlas);using var hand=new FirstPersonRenderer(GraphicsDevice,atlas);var inventory=new Inventory();
            for(int i=0;i<4;i++)inventory.SetEquipment(i,new ItemStack(Items.Armor(ArmorMaterial.Iron,(ArmorSlot)i),1));
            var world=new World(173,WorldSize.Small,false);Color sky=new(130,160,220);
            foreach(var size in new[]{new Point(320,240),new(854,480),new(1280,720)})
            {
                using var target=new RenderTarget2D(GraphicsDevice,size.X,size.Y,false,SurfaceFormat.Color,DepthFormat.Depth24);
                GraphicsDevice.SetRenderTarget(target);GraphicsDevice.Clear(sky);var v=GraphicsDevice.Viewport;
                hand.Draw(GameState.Playing,inventory);
                hud.Draw(v,inventory,true,false,Vector3.Zero,world,new GameTime(),health:19);
                GraphicsDevice.SetRenderTarget(null);var pixels=new Color[size.X*size.Y];target.GetData(pixels);Color center=pixels[size.Y/2*size.X+size.X/2];
                Check(Math.Abs(center.R-(255-sky.R))<=1&&Math.Abs(center.G-(255-sky.G))<=1,"Crosshair does not invert background colors.");
                var slot=InventoryLayout.HotbarSlot(v,4);Color inner=pixels[(slot.Y+slot.Height/2)*size.X+slot.X+slot.Width/2];Check(inner!=sky&&inner.B>10,"Hotbar interior lost alpha/background tint.");
                using var file=File.Create(Path.Combine(AppContext.BaseDirectory,$"classic-hud-{size.X}.png"));target.SaveAsPng(file,size.X,size.Y);
                Rectangle led=ClassicHudLayout.BootsIndicator(v);
                int ledIndex=led.Center.Y*size.X+led.Center.X;
                Check(pixels[ledIndex]==sky,"An unequipped Running Boots indicator appeared.");
                inventory.SetEquipment((int)ArmorSlot.Boots,new(Items.RunningBoots,1));
                foreach (bool enabled in new[] { false,true })
                {
                    GraphicsDevice.SetRenderTarget(target);GraphicsDevice.Clear(sky);
                    hud.Draw(v,inventory,true,false,Vector3.Zero,world,new GameTime(),health:19,bootSprint:enabled);
                    GraphicsDevice.SetRenderTarget(null);target.GetData(pixels);
                    Check(pixels[ledIndex]==(enabled ? new Color(38,227,94) : new Color(25,29,31)),
                        "Running Boots indicator did not show the correct state.");
                }
                inventory.SetEquipment((int)ArmorSlot.Boots,new(Items.Armor(ArmorMaterial.Iron,ArmorSlot.Boots),1));
            }
            using (var labelTarget=new RenderTarget2D(GraphicsDevice,1280,720,false,SurfaceFormat.Color,DepthFormat.Depth24))
            {
                var lv=new Viewport(0,0,1280,720);
                inventory.SetSlot(0,new ItemStack(Items.FromBlock(BlockType.Grass),1));
                inventory.SetSlot(1,new ItemStack(Items.FromBlock(BlockType.Cobblestone),1));
                inventory.SelectedSlot=0;
                hud.ResetSelectionLabel();
                GraphicsDevice.SetRenderTarget(labelTarget);GraphicsDevice.Clear(sky);
                hud.Draw(lv,inventory,true,false,Vector3.Zero,world,new GameTime(TimeSpan.Zero,TimeSpan.FromSeconds(0.016)),health:19);
                inventory.SelectedSlot=1;
                GraphicsDevice.Clear(sky);
                hud.Draw(lv,inventory,true,false,Vector3.Zero,world,new GameTime(TimeSpan.FromSeconds(0.016),TimeSpan.FromSeconds(0.016)),health:19);
                GraphicsDevice.SetRenderTarget(null);
                var labelPixels=new Color[1280*720];labelTarget.GetData(labelPixels);
                string expectedName=Items.Name(Items.FromBlock(BlockType.Cobblestone));
                Rectangle labelBox=ClassicHudLayout.SelectedItemLabel(lv,expectedName.Length,false,inventory.ArmorPoints,false,false,out _);
                int whitePixels=0;
                for(int y=labelBox.Top;y<labelBox.Bottom;y++)for(int x=labelBox.Left;x<labelBox.Right;x++)
                    if(labelPixels[y*1280+x].R>240&&labelPixels[y*1280+x].G>240&&labelPixels[y*1280+x].B>240)whitePixels++;
                Check(whitePixels>50,"Selected hotbar item name did not render in white above the hotbar.");
                using(var file=File.Create(Path.Combine(AppContext.BaseDirectory,"classic-hud-label-1280.png")))labelTarget.SaveAsPng(file,1280,720);
                GraphicsDevice.SetRenderTarget(labelTarget);GraphicsDevice.Clear(sky);
                hud.Draw(lv,inventory,false,false,Vector3.Zero,world,new GameTime(TimeSpan.FromSeconds(0.032),TimeSpan.FromSeconds(0.016)),health:19);
                GraphicsDevice.SetRenderTarget(null);labelTarget.GetData(labelPixels);
                int hiddenWhite=0;
                for(int y=labelBox.Top;y<labelBox.Bottom;y++)for(int x=labelBox.Left;x<labelBox.Right;x++)
                    if(labelPixels[y*1280+x].R>240&&labelPixels[y*1280+x].G>240&&labelPixels[y*1280+x].B>240)hiddenWhite++;
                Check(hiddenWhite==0,"Hotbar item label remained visible when inventory/menu was open.");
                const string noticeText="WORLD SAVED";
                GraphicsDevice.SetRenderTarget(labelTarget);GraphicsDevice.Clear(sky);
                hud.Draw(lv,inventory,true,false,Vector3.Zero,world,new GameTime(TimeSpan.FromSeconds(0.048),TimeSpan.FromSeconds(0.016)),notification:noticeText,health:19);
                GraphicsDevice.SetRenderTarget(null);labelTarget.GetData(labelPixels);
                Rectangle noticeBox=ClassicHudLayout.NotificationBox(lv,noticeText.Length,1,out _,out _);
                int edgeCount=0,accentCount=0,inkCount=0;
                for(int y=noticeBox.Top;y<noticeBox.Bottom;y++)for(int x=noticeBox.Left;x<noticeBox.Right;x++)
                {
                    Color c=labelPixels[y*1280+x];
                    if(c==MdsmUiStyle.Edge)edgeCount++;
                    else if(c==MdsmUiStyle.Accent)accentCount++;
                    else if(c==MdsmUiStyle.Ink)inkCount++;
                }
                Check(edgeCount>40 && accentCount>10 && inkCount>30,
                    $"Notification toast missing UI styling pixels (edge={edgeCount}, accent={accentCount}, ink={inkCount}).");
            }
            Passed=true;Console.WriteLine("PASS: Classic HUD sizes, hearts/armor/breath, selection, inverted crosshair, translucent slots, hotbar item label and real hand previews.");Exit();
        }
    }
}
