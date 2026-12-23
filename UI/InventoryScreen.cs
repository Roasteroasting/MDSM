using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

using MDSM.ContentModel;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.Worlds;
using MDSM.Audio;

namespace MDSM.UI;

internal static class InventoryLayout
{
    private static float Scale(Viewport v,bool creative,int rows=0)
    {float value=Math.Min((v.Width-16f)/(creative?195:176),(v.Height-16f)/(creative?192:(rows>0?167:166)+Math.Max(0,rows-3)*18));return value>=1?Math.Min(ClassicHudLayout.Scale(v),MathF.Floor(value)):Math.Max(.5f,value);}
    public static int SlotSize(Viewport v,bool creative=false,int rows=0)=>(int)MathF.Round(18*Scale(v,creative,rows));
    public static Rectangle Panel(Viewport v,bool creative=false,int rows=0)
    {float s=Scale(v,creative,rows);int w=(int)(s*(creative?195:176)),h=(int)(s*(creative?192:(rows>0?167:166)+Math.Max(0,rows-3)*18));return new(v.X+(v.Width-w)/2,v.Y+(v.Height-h)/2,w,h);}
    internal static Rectangle At(Viewport v,bool creative,int x,int y,int w,int h,int rows=0)
    {var p=Panel(v,creative,rows);float s=Scale(v,creative,rows);return new(p.X+(int)MathF.Round(x*s),p.Y+(int)MathF.Round(y*s),(int)MathF.Round(w*s),(int)MathF.Round(h*s));}
    public static Rectangle Slot(Viewport v,int slot,bool creative=false,int rows=0)
    {int extra=Math.Max(0,rows-3)*18;return At(v,creative,(creative?8:7)+slot%9*18,slot<9?(creative?139:rows>0?142:141)+extra:(creative?81:rows>0?84:83)+(slot-9)/9*18+extra,18,18,rows);}
    public static Rectangle CraftingSlot(Viewport v,int width,int slot,bool creative=false)=>At(v,creative,(width==2?90:29)+slot%width*18,(width==2?28:16)+slot/width*18,18,18);
    public static Rectangle Output(Viewport v,int width,bool creative=false)=>At(v,creative,width==2?146:119,width==2?38:30,width==2?18:26,width==2?18:26);
    public static Rectangle Arrow(Viewport v,int width,bool creative=false)=>At(v,creative,width==2?128:90,width==2?40:35,width==2?16:22,14);
    public static Rectangle ContainerSlot(Viewport v,BlockType block,int slot,bool creative=false,int rows=0)
        =>block==BlockType.ElectricFurnace?At(v,creative,slot<4?7+slot%2*18:130+(slot-4)%2*18,24+(slot%4/2)*18,18,18):
        block==BlockType.ElectricGlassKiln?At(v,creative,slot==0?7:151,39,18,18):
        block==BlockType.ElectricCooker?At(v,creative,slot<3?7:151,25+slot%3*18,18,18):block==BlockType.CoalGenerator?At(v,creative,7,26,18,18):block==BlockType.Chest?At(v,creative,7+slot%9*18,17+slot/9*18,18,18,rows):At(v,creative,slot==2?111:55,slot==0?16:slot==1?52:30,slot==2?26:18,slot==2?26:18);
    internal static Rectangle ElectricRecipeButton(Viewport v,int direction)=>At(v,false,direction<0?7:157,16,12,12);
    public static Rectangle HotbarSlot(Viewport viewport, int slot)
    {
        return ClassicHudLayout.Slot(viewport,slot);
    }
    public static Rectangle Equipment(Viewport v,int slot,bool creative=false)=>creative?At(v,true,slot<2?53:107,slot%2==0?33:60,18,18):At(v,false,7,7+slot*18,18,18);
    public static Rectangle Browser(Viewport v)=>Panel(v,true);
    public static Rectangle BrowserSearch(Viewport v)=>At(v,true,80,32,89,11);
    internal static Rectangle CreativeDelete(Viewport v)=>At(v,true,173,139,18,18);
    internal static Rectangle BrowserTrack(Viewport v)
    {
        var track=At(v,true,174,45,12,112);
        track.X=(int)MathF.Round((BrowserSlot(v,8).Right+Panel(v,true).Right-track.Width)/2f);
        return track;
    }
    public static int BrowserRows(Viewport v)=>5;
    public static Rectangle BrowserSlot(Viewport v,int slot)=>At(v,true,8+slot%9*18,45+slot/9*18,18,18);
    internal static Rectangle CreativeTab(Viewport v,bool items)=>CreativeTab(v,items?CreativeCategory.Search:CreativeCategory.Inventory);
    internal static Rectangle CreativeTab(Viewport v,CreativeCategory tab)
    {int index=(int)tab;return At(v,true,8+(index<6?index:index-6)*26,index<6?2:162,24,29);}
    internal static Rectangle Tooltip(Viewport v, Point mouse, int characters, int scale, out Point textOrigin, out int textScale)
    {
        int s = Math.Max(1, scale);
        while (s > 1 && characters * 6 * s + 6 * s + 4 > v.Width) s--;
        int padX = 3 * s, padY = 2 * s;
        int width = characters * 6 * s + padX * 2;
        int height = 7 * s + padY * 2;
        int x = Math.Clamp(mouse.X + 8 * s - padX, 2, Math.Max(2, v.Width - width - 2));
        int y = Math.Clamp(mouse.Y - height - 4 * s, 2, Math.Max(2, v.Height - height - 2));
        textOrigin = new(x + padX, y + padY);
        textScale = s;
        return new(x, y, width, height);
    }

}

internal static class ItemIcons
{
    private static readonly string[] Counts = CreateCounts();
    private static string[] CreateCounts()
    {
        var values = new string[65];
        for (int i = 1; i < values.Length; i++) values[i] = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return values;
    }
    public static void Draw(SpriteBatch sprites, TextureAtlas atlas, Texture2D pixel, ItemStack stack, Rectangle bounds, bool showCount = true,int? guiScale=null,int? iconInset=null)
    {
        if (stack.IsEmpty || !Items.IsDefined(stack.Item)) return;
        int inset = iconInset??(guiScale.HasValue?2*guiScale.Value:Math.Max(3, bounds.Width / 6));
        int side=Math.Max(1,Math.Min(bounds.Width,bounds.Height)-inset*2);
        Rectangle icon=new(bounds.Center.X-side/2,bounds.Center.Y-side/2,side,side);
        if(atlas.Icons.IsModel(stack.Item))sprites.Draw(atlas.Icons.ModelTexture(stack.Item),icon,atlas.Icons.ModelSource(stack.Item),Color.White);
        else
        {
            Rectangle source=atlas.Icons.SpriteSource(stack.Item,atlas.ItemSource(stack.Item));
            int width=Math.Max(1,(int)MathF.Round(side*source.Width/16f)),height=Math.Max(1,(int)MathF.Round(side*source.Height/16f));
            sprites.Draw(atlas.ItemTexture(stack.Item),new Rectangle(icon.Center.X-width/2,icon.Center.Y-height/2,width,height),source,PortableBlockSprites.Tint(stack.Item));
        }
        string count = Counts[stack.Count];
        int scale = guiScale??(bounds.Width >= 42 ? 2 : 1);
        int x = bounds.Right - 3 - count.Length * 6 * scale, y = bounds.Bottom - 3 - 7 * scale;
        if(showCount && stack.Limit>1)
        {
            PixelFont.Draw(sprites, pixel, count, x + 1, y + 1, scale, Color.Black);
            PixelFont.Draw(sprites, pixel, count, x, y, scale, Color.White);
        }
        int maximum=Items.Get(stack.Item).Durability;
        if(maximum>0 && stack.Durability<maximum)
        {
            float fraction=stack.Durability/(float)maximum;var bar=new Rectangle(bounds.X+3,bounds.Bottom-4,bounds.Width-6,3);
            sprites.Draw(pixel,bar,Color.Black);
            sprites.Draw(pixel,new Rectangle(bar.X,bar.Y,Math.Max(1,(int)(bar.Width*fraction)),2),new Color(1-fraction,fraction,0));
        }
    }
}

internal sealed partial class InventoryScreen : IDisposable
{
    private readonly SpriteBatch _sprites;
    private readonly Texture2D _pixel;
    private readonly TextureAtlas _atlas;
    public string Message { get; private set; } = "";
    private ItemStack _hovered,_tooltipStack;
    private string _tooltip="";
    private int _creativeScroll;
    public CreativeCategory SelectedCategory {get;private set;}=CreativeCategory.Search;
    private bool _creativeItems=>SelectedCategory!=CreativeCategory.Inventory;
    private int _menuScale=1;
    private int? _scrollGrabOffset;
    private readonly record struct DragSlot(byte Region, int Index);
    private bool _rightDragging;
    private readonly System.Collections.Generic.HashSet<DragSlot> _dragVisited = new();
    private const double DoubleClickWindowSeconds = 0.15;
    private DragSlot? _lastLeftClickSlot;
    private double _doubleClickRemaining;
    private void EndRightDrag() { _rightDragging = false; _dragVisited.Clear(); }
    private void ClearDoubleClick() { _lastLeftClickSlot = null; _doubleClickRemaining = 0; }
    private readonly int[] _filtered=new int[CreativeCatalog.All.Length];
    private int _filteredCount;
    public bool SearchFocused {get;private set;}
    public string SearchText {get;private set;}="";
    public void PasteSearch(string text)
    {
        if (!SearchFocused || string.IsNullOrEmpty(text) || SearchText.Length >= 32) return;
        string updated = SearchText;
        int scanned = 0;
        foreach (char c in text)
        {
            if (++scanned > 1024 || c is '\r' or '\n') break;
            if (c >= ' ' && c <= '~')
            {
                updated += c;
                if (updated.Length >= 32) break;
            }
        }
        if (updated != SearchText)
        {
            SearchText = updated;
            Filter();
        }
    }
    public void TextInput(char c)
    {
        if(!SearchFocused)return;
        if(c=='\b'){if(SearchText.Length>0)SearchText=SearchText[..^1];}
        else if(c>=' ' && c<='~' && SearchText.Length<32)SearchText+=c;
        else return;
        Filter();
    }
    private void Filter()
    {
        _filteredCount=0;_creativeScroll=0;
        _scrollGrabOffset=null;
        for(int i=0;i<CatalogIcons.Length;i++)if(CreativeCategories.Contains(SelectedCategory,CatalogIcons[i].Item)
            &&(SelectedCategory!=CreativeCategory.Search||CreativeCatalog.Matches(CatalogIcons[i].Item,SearchText)))_filtered[_filteredCount++]=i;
    }
    private int MaximumScroll(int visibleRows) => Math.Max(0,(_filteredCount+8)/9-visibleRows);
    private Rectangle ScrollThumb(Rectangle track,int visibleRows)
    {
        int max=MaximumScroll(visibleRows);
        int height=Math.Clamp(track.Height*visibleRows/(visibleRows+max),Math.Min(8,track.Height),track.Height);
        int top=max==0 ? 0 : (track.Height-height)*_creativeScroll/max;
        return new(track.X,track.Y+top,track.Width,height);
    }
    private static readonly ItemStack[] CatalogIcons = CreateCatalogIcons();
    private static ItemStack[] CreateCatalogIcons()
    { var icons=new ItemStack[CreativeCatalog.All.Length]; for(int i=0;i<icons.Length;i++)icons[i]=new(CreativeCatalog.All[i],1);return icons; }
    public InventoryScreen(GraphicsDevice device, TextureAtlas atlas)
    {
        _atlas = atlas;
        _sprites = new SpriteBatch(device);
        _pixel = new Texture2D(device, 1, 1);
        _pixel.SetData(new[] { Color.White });
        Filter();
    }
    public void Open() {SelectedCategory=CreativeCategory.Search;Message="";SearchFocused=false;SearchText="";EndRightDrag();ClearDoubleClick();Filter();}
    public void CannotClose() => Message = "MAKE ROOM FOR HELD ITEMS AND INGREDIENTS.";
    public void Update(GameSession session, MouseState mouse, MouseState previous, Viewport viewport, bool shift = false, bool dropPressed = false, double elapsedSeconds = 0, MultiplayerClient remoteClient = null, bool quickDeletePressed = false)
    {
        if (_doubleClickRemaining > 0 && elapsedSeconds > 0 && double.IsFinite(elapsedSeconds))
        {
            _doubleClickRemaining -= elapsedSeconds;
            if (_doubleClickRemaining <= 0) ClearDoubleClick();
        }
        if (quickDeletePressed)
        {
            if (!session.Player.Creative) return;
            EndRightDrag(); ClearDoubleClick();
            if (remoteClient != null)
            {
                SendRemoteQuickDeleteHovered(session, remoteClient, mouse.Position, viewport, _creativeItems);
                return;
            }
            if (TryQuickDeleteHovered(session, mouse.Position, viewport, _creativeItems))
            {
                session.Sounds.Local(SoundKind.InventoryMove);
                Message = "";
            }
            return;
        }
        if (dropPressed)
        {
            EndRightDrag(); ClearDoubleClick();
            if (remoteClient != null)
            {
                SendRemoteDropHovered(session, remoteClient, mouse.Position, viewport, shift, _creativeItems);
                return;
            }
            bool? dropped = TryDropHovered(session, mouse.Position, viewport, shift,_creativeItems);
            if (dropped.HasValue)
            {
                Message = dropped.Value ? "" : "NO ROOM TO DROP ITEMS.";
                if (dropped.Value) session.Sounds.Local(SoundKind.Drop);
            }
            return; // One input action; simultaneous clicks must not transfer/drop twice.
        }
        InventoryInteraction interaction = session.InventoryInteraction;
        bool left = mouse.LeftButton == ButtonState.Pressed && previous.LeftButton == ButtonState.Released;
        bool right = mouse.RightButton == ButtonState.Pressed && previous.RightButton == ButtonState.Released;
        bool rightHeld = mouse.RightButton == ButtonState.Pressed;
        if (!rightHeld || left || interaction.Cursor.IsEmpty) EndRightDrag();
        if (right) ClearDoubleClick();
        bool creative = session.Player.Creative && session.ActiveContainer==null && session.Crafting.Width==2 && session.Crafting.Station==CraftingStation.Standard;
        if (!creative) SearchFocused = false;
        if (!creative || !_creativeItems || mouse.LeftButton==ButtonState.Released) _scrollGrabOffset=null;
        if (creative && _creativeItems)
        {
            Rectangle track=InventoryLayout.BrowserTrack(viewport);
            int visibleRows=InventoryLayout.BrowserRows(viewport);
            Rectangle thumb=ScrollThumb(track,visibleRows);
            if (left && track.Contains(mouse.Position))
                _scrollGrabOffset=thumb.Contains(mouse.Position) ? mouse.Y-thumb.Top : thumb.Height/2;
            if (_scrollGrabOffset is int grab)
            {
                EndRightDrag();
                int travel=track.Height-thumb.Height;
                _creativeScroll=travel>0 ? (int)Math.Round(Math.Clamp((mouse.Y-track.Top-grab)/(double)travel,0,1)
                    *MaximumScroll(visibleRows)) : 0;
                return;
            }
        }
        int rows=session.ActiveContainer?.Block==BlockType.Chest?session.ActiveContainer.SlotCount/9:0;
        if(creative&&!_creativeItems&&(left||right)&&InventoryLayout.CreativeDelete(viewport).Contains(mouse.Position))
        {
            EndRightDrag(); ClearDoubleClick();
            if (remoteClient != null)
            {
                if (!interaction.Cursor.IsEmpty) { remoteClient.SendInventoryAction(new(InventoryActionKind.DeleteCursor)); session.Sounds.Local(SoundKind.InventoryMove); }
                Message = ""; return;
            }
            if(interaction.DeleteCursor())session.Sounds.Local(SoundKind.InventoryMove);
            Message="";return;
        }
        if(left&&creative)foreach(var tab in CreativeCategories.Tabs)if(InventoryLayout.CreativeTab(viewport,tab).Contains(mouse.Position))
        {EndRightDrag();ClearDoubleClick();SelectedCategory=tab;SearchFocused=false;Message="";Filter();return;}
        if(left)SearchFocused=creative && SelectedCategory==CreativeCategory.Search && InventoryLayout.BrowserSearch(viewport).Contains(mouse.Position);
        if(creative && SelectedCategory==CreativeCategory.Search && InventoryLayout.BrowserSearch(viewport).Contains(mouse.Position))return;
        if (creative && _creativeItems && InventoryLayout.Browser(viewport).Contains(mouse.Position) && mouse.Y<InventoryLayout.Slot(viewport,0,true).Y)
        {
            int browserRows = InventoryLayout.BrowserRows(viewport);
            _creativeScroll = Math.Clamp(_creativeScroll - (mouse.ScrollWheelValue-previous.ScrollWheelValue)/120,0,MaximumScroll(browserRows));
            if (left||right) for (int slot=0;slot<browserRows*9;slot++)
            {
                int visible=_creativeScroll*9+slot;if(visible>=_filteredCount)break;int index=_filtered[visible];
                if(!InventoryLayout.BrowserSlot(viewport,slot).Contains(mouse.Position))continue;
                EndRightDrag(); ClearDoubleClick();
                if (remoteClient != null)
                {
                    if (!interaction.Cursor.IsEmpty) { remoteClient.SendInventoryAction(new(InventoryActionKind.DeleteCursor)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return; }
                    if (!left) return;
                    remoteClient.SendInventoryAction(new(InventoryActionKind.CreativeGrant, Flags: (byte)(shift ? 1 : 0), ItemKey: RuntimeContent.Key(CatalogIcons[index].Item).Value));
                    session.Sounds.Local(SoundKind.InventoryMove);
                    Message = "";
                    return;
                }
                if(interaction.DeleteCursor()){session.Sounds.Local(SoundKind.InventoryMove);Message="";return;}
                if(!left)return;
                int granted=CreativeCatalog.Grant(interaction.Inventory,CatalogIcons[index].Item,shift);
                if(granted>0)session.Sounds.Local(SoundKind.InventoryMove);
                Message=granted==0?"INVENTORY FULL.":$"GRANTED {granted} {Items.Name(CatalogIcons[index].Item)}";
                return;
            }
            // Browser clicks never fall through to cursor dropping or ordinary slots.
            return;
        }
        if (_rightDragging)
        {
            TryDragPlace(session, mouse.Position, viewport, creative, rows, remoteClient);
            return;
        }
        if (!left && !right) return;
        CraftingGrid crafting = session.Crafting;BlockContainer container=session.ActiveContainer;
        if (right && !left && !interaction.Cursor.IsEmpty)
        {
            if (container == null && crafting.Width == 2 && crafting.Station == CraftingStation.Standard && (!creative || !_creativeItems))
                for (int slot = 0; slot < 4; slot++)
                    if (InventoryLayout.Equipment(viewport, slot, creative).Contains(mouse.Position))
                    {
                        if (remoteClient != null)
                        {
                            remoteClient.SendInventoryAction(new(InventoryActionKind.Click, 3, (short)slot, 1));
                            session.Sounds.Local(SoundKind.Equip); Message = ""; return;
                        }
                        var before = interaction.Inventory.Equipped(slot); var cursor = interaction.Cursor;
                        interaction.Inventory.ClickEquipment(slot, interaction, true);
                        if (before != interaction.Inventory.Equipped(slot) || cursor != interaction.Cursor) session.Sounds.Local(SoundKind.Equip);
                        Message = ""; return;
                    }
            if (container != null)
                for (int slot = 0; slot < container.SlotCount; slot++)
                    if (InventoryLayout.ContainerSlot(viewport, container.Block, slot, creative, rows).Contains(mouse.Position)
                        && !container.CanInsert(slot, interaction.Cursor))
                    {
                        if (remoteClient != null)
                        {
                            remoteClient.SendInventoryAction(new(InventoryActionKind.Click, 2, (short)slot, 1));
                            session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return;
                        }
                        var before = container[slot]; var cursor = interaction.Cursor;
                        container.Click(slot, interaction, true);
                        if (before != container[slot] || cursor != interaction.Cursor) session.Sounds.Local(SoundKind.InventoryMove);
                        Message = ""; return;
                    }
            if (!creative && container == null && InventoryLayout.Output(viewport, crafting.Width, creative).Contains(mouse.Position))
            {
                if (remoteClient != null)
                {
                    remoteClient.SendInventoryAction(new(InventoryActionKind.CraftOutput, Flags: (byte)(shift ? 1 : 0)));
                    session.Sounds.Local(SoundKind.Craft); Message = ""; return;
                }
                if (shift ? InventoryTransfers.Craft(session) : crafting.TryCraft(interaction)) session.Sounds.Local(SoundKind.Craft);
                Message = ""; return;
            }
            _rightDragging = true;
            _dragVisited.Clear();
            TryDragPlace(session, mouse.Position, viewport, creative, rows, remoteClient);
            return;
        }
        for (int slot = 0; slot < Inventory.SlotCount; slot++)
            if ((!creative||!_creativeItems||slot<9) && InventoryLayout.Slot(viewport, slot, creative,rows).Contains(mouse.Position))
            {
                if(shift&&left)
                {
                    ClearDoubleClick();
                    if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.ShiftClick, 0, (short)slot)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return; }
                    if(InventoryTransfers.FromPlayer(session,slot))session.Sounds.Local(SoundKind.InventoryMove);Message="";return;
                }
                int captured = slot;
                HandleSlotClick(session, new DragSlot(0, captured), interaction.Inventory[captured], () => interaction.Inventory[captured],
                    () => interaction.Click(captured, right && !left), left, right, creative && _creativeItems, remoteClient);
                return;
            }
        if(container==null && crafting.Width==2 && crafting.Station==CraftingStation.Standard && (!creative||!_creativeItems))for(int slot=0;slot<4;slot++)if(InventoryLayout.Equipment(viewport,slot,creative).Contains(mouse.Position))
        {
            ClearDoubleClick();
            if (remoteClient != null)
            {
                remoteClient.SendInventoryAction(shift && left
                    ? new(InventoryActionKind.ShiftClick, 3, (short)slot)
                    : new(InventoryActionKind.Click, 3, (short)slot, (byte)(right && !left ? 1 : 0)));
                session.Sounds.Local(SoundKind.Equip); Message = ""; return;
            }
            if(shift&&left){if(InventoryTransfers.FromEquipment(session,slot))session.Sounds.Local(SoundKind.Equip);Message="";return;}var before=interaction.Inventory.Equipped(slot);var cursor=interaction.Cursor;interaction.Inventory.ClickEquipment(slot,interaction,right && !left);
            if(before!=interaction.Inventory.Equipped(slot) || cursor!=interaction.Cursor)session.Sounds.Local(SoundKind.Equip);Message="";return;
        }
        if(container!=null)
        {
            if(left&&AdvancedProcessing.Machine(container.Block)&&AdvancedProcessing.Choices(container.Block)>1)
            for(int direction=-1;direction<=1;direction+=2)if(InventoryLayout.ElectricRecipeButton(viewport,direction).Contains(mouse.Position))
            {
                ClearDoubleClick();
                int choice=AdvancedProcessing.NextChoice(container.Block,container.SelectedRecipe,direction);
                if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.SelectRecipe, Argument: choice)); Message = ""; return; }
                Message=container.SelectRecipe(choice)?"":"FINISH CURRENT WORK FIRST.";return;
            }
            for(int slot=0;slot<container.SlotCount;slot++)if(InventoryLayout.ContainerSlot(viewport,container.Block,slot,creative,rows).Contains(mouse.Position))
            {
                if(shift&&left)
                {
                    ClearDoubleClick();
                    if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.ShiftClick, 2, (short)slot)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return; }
                    if(InventoryTransfers.FromContainer(session,slot))session.Sounds.Local(SoundKind.InventoryMove);Message="";return;
                }
                int captured = slot;
                HandleSlotClick(session, new DragSlot(2, captured), container[captured], () => container[captured],
                    () => container.Click(captured, interaction, right && !left), left, right, false, remoteClient);
                return;
            }
        }
        else if(!creative)
        {
        for (int slot = 0; slot < crafting.SlotCount; slot++)
            if (InventoryLayout.CraftingSlot(viewport, crafting.Width, slot, creative).Contains(mouse.Position))
            {
                if(shift&&left)
                {
                    ClearDoubleClick();
                    if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.ShiftClick, 1, (short)slot)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return; }
                    if(InventoryTransfers.FromCrafting(session,slot))session.Sounds.Local(SoundKind.InventoryMove);Message="";return;
                }
                int captured = slot;
                HandleSlotClick(session, new DragSlot(1, captured), crafting[captured], () => crafting[captured],
                    () => crafting.Click(captured, interaction, right && !left), left, right, false, remoteClient);
                return;
            }
        if (InventoryLayout.Output(viewport, crafting.Width, creative).Contains(mouse.Position))
        {
            ClearDoubleClick();
            if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.CraftOutput, Flags: (byte)(shift ? 1 : 0))); session.Sounds.Local(SoundKind.Craft); Message = ""; return; }
            if(shift?InventoryTransfers.Craft(session):crafting.TryCraft(interaction))session.Sounds.Local(SoundKind.Craft); Message = ""; return;
        }
        }
        ClearDoubleClick();
        if (left && !interaction.Cursor.IsEmpty && !InventoryLayout.Panel(viewport, creative,rows).Contains(mouse.Position))
        {
            if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.DropCursor, Flags: 1)); session.Sounds.Local(SoundKind.Drop); Message = ""; return; }
            bool dropped=session.DropCursor();Message = dropped ? "" : "NO ROOM TO DROP ITEMS.";if(dropped)session.Sounds.Local(SoundKind.Drop);
        }
    }
    private void HandleSlotClick(GameSession session, DragSlot key, ItemStack current, Func<ItemStack> read, Action click, bool left, bool right, bool creativeHotbarOnly, MultiplayerClient remoteClient = null)
    {
        InventoryInteraction interaction = session.InventoryInteraction;
        if (left && !right && _lastLeftClickSlot == key && _doubleClickRemaining > 0
            && (interaction.Cursor.IsEmpty || current.IsEmpty || interaction.Cursor.Compatible(current)))
        {
            ClearDoubleClick();
            if (remoteClient != null)
            {
                remoteClient.SendInventoryAction(new(InventoryActionKind.DoubleClick, key.Region, (short)key.Index, (byte)(creativeHotbarOnly ? 1 : 0)));
                session.Sounds.Local(SoundKind.InventoryMove);
                Message = "";
                return;
            }
            var cursorBefore = interaction.Cursor;
            if (interaction.Cursor.IsEmpty && !current.IsEmpty) click();
            bool collected = InventoryTransfers.CollectToCursor(session, key.Region, creativeHotbarOnly);
            if (collected || interaction.Cursor != cursorBefore) session.Sounds.Local(SoundKind.InventoryMove);
            Message = "";
            return;
        }
        if (remoteClient != null)
        {
            remoteClient.SendInventoryAction(new(InventoryActionKind.Click, key.Region, (short)key.Index, (byte)(right && !left ? 1 : 0)));
            session.Sounds.Local(SoundKind.InventoryMove);
            if (left && !right)
            {
                _lastLeftClickSlot = key;
                _doubleClickRemaining = DoubleClickWindowSeconds;
            }
            else ClearDoubleClick();
            Message = "";
            return;
        }
        var cursor = interaction.Cursor;
        click();
        bool changed = current != read() || cursor != interaction.Cursor;
        if (changed) session.Sounds.Local(SoundKind.InventoryMove);
        if (left && !right && changed && (!interaction.Cursor.IsEmpty || !read().IsEmpty))
        {
            _lastLeftClickSlot = key;
            _doubleClickRemaining = DoubleClickWindowSeconds;
        }
        else ClearDoubleClick();
        Message = "";
    }
    private void TryDragPlace(GameSession session, Point mouse, Viewport viewport, bool creative, int rows, MultiplayerClient remoteClient = null)
    {
        InventoryInteraction interaction = session.InventoryInteraction;
        if (interaction.Cursor.IsEmpty) { EndRightDrag(); return; }
        for (int slot = 0; slot < Inventory.SlotCount; slot++)
            if ((!creative || !_creativeItems || slot < 9) && InventoryLayout.Slot(viewport, slot, creative, rows).Contains(mouse))
            {
                if (!_dragVisited.Add(new DragSlot(0, slot))) return;
                if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.Click, 0, (short)slot, 1)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return; }
                var before = interaction.Inventory[slot];
                var cursor = interaction.Cursor;
                interaction.Click(slot, true);
                if (before != interaction.Inventory[slot] || cursor != interaction.Cursor)
                    session.Sounds.Local(SoundKind.InventoryMove);
                Message = "";
                if (interaction.Cursor.IsEmpty) EndRightDrag();
                return;
            }
        BlockContainer container = session.ActiveContainer;
        if (container != null)
        {
            for (int slot = 0; slot < container.SlotCount; slot++)
                if (InventoryLayout.ContainerSlot(viewport, container.Block, slot, creative, rows).Contains(mouse))
                {
                    if (!container.CanInsert(slot, interaction.Cursor)) return;
                    if (!_dragVisited.Add(new DragSlot(2, slot))) return;
                    if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.Click, 2, (short)slot, 1)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return; }
                    var before = container[slot];
                    var cursor = interaction.Cursor;
                    container.Click(slot, interaction, true);
                    if (before != container[slot] || cursor != interaction.Cursor)
                        session.Sounds.Local(SoundKind.InventoryMove);
                    Message = "";
                    if (interaction.Cursor.IsEmpty) EndRightDrag();
                    return;
                }
        }
        else if (!creative)
        {
            CraftingGrid crafting = session.Crafting;
            for (int slot = 0; slot < crafting.SlotCount; slot++)
                if (InventoryLayout.CraftingSlot(viewport, crafting.Width, slot, creative).Contains(mouse))
                {
                    if (!_dragVisited.Add(new DragSlot(1, slot))) return;
                    if (remoteClient != null) { remoteClient.SendInventoryAction(new(InventoryActionKind.Click, 1, (short)slot, 1)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; return; }
                    var before = crafting[slot];
                    var cursor = interaction.Cursor;
                    crafting.Click(slot, interaction, true);
                    if (before != crafting[slot] || cursor != interaction.Cursor)
                        session.Sounds.Local(SoundKind.InventoryMove);
                    Message = "";
                    if (interaction.Cursor.IsEmpty) EndRightDrag();
                    return;
                }
        }
    }
    private void SendRemoteQuickDeleteHovered(GameSession session, MultiplayerClient client, Point mouse, Viewport viewport, bool creativeItems)
    {
        if (!session.Player.Creative) return;
        if (!session.InventoryInteraction.Cursor.IsEmpty)
        {
            client.SendInventoryAction(new(InventoryActionKind.DeleteCursor));
            session.Sounds.Local(SoundKind.InventoryMove);
            Message = "";
            return;
        }
        bool creative = session.ActiveContainer == null && session.Crafting.Width == 2 && session.Crafting.Station == CraftingStation.Standard;
        int rows = session.ActiveContainer?.Block == BlockType.Chest ? session.ActiveContainer.SlotCount / 9 : 0;
        for (int slot = 0; slot < Inventory.SlotCount; slot++)
            if ((!creative || !creativeItems || slot < 9) && InventoryLayout.Slot(viewport, slot, creative, rows).Contains(mouse))
            {
                if (!session.Inventory[slot].IsEmpty) { client.SendInventoryAction(new(InventoryActionKind.QuickDelete, 0, (short)slot)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; }
                return;
            }
        BlockContainer container = session.ActiveContainer;
        if (container == null && session.Crafting.Width == 2 && session.Crafting.Station == CraftingStation.Standard && (!creative || !creativeItems))
            for (int slot = 0; slot < 4; slot++)
                if (InventoryLayout.Equipment(viewport, slot, creative).Contains(mouse))
                {
                    if (!session.Inventory.Equipped(slot).IsEmpty) { client.SendInventoryAction(new(InventoryActionKind.QuickDelete, 3, (short)slot)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; }
                    return;
                }
        if (container != null)
        {
            for (int slot = 0; slot < container.SlotCount; slot++)
                if (InventoryLayout.ContainerSlot(viewport, container.Block, slot, creative, rows).Contains(mouse))
                {
                    if (!container[slot].IsEmpty) { client.SendInventoryAction(new(InventoryActionKind.QuickDelete, 2, (short)slot)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; }
                    return;
                }
        }
        else if (!creative)
            for (int slot = 0; slot < session.Crafting.SlotCount; slot++)
                if (InventoryLayout.CraftingSlot(viewport, session.Crafting.Width, slot, creative).Contains(mouse))
                {
                    if (!session.Crafting[slot].IsEmpty) { client.SendInventoryAction(new(InventoryActionKind.QuickDelete, 1, (short)slot)); session.Sounds.Local(SoundKind.InventoryMove); Message = ""; }
                    return;
                }
    }
    internal static bool TryQuickDeleteHovered(GameSession session, Point mouse, Viewport viewport, bool creativeItems = false)
    {
        if (!session.Player.Creative) return false;
        if (!session.InventoryInteraction.Cursor.IsEmpty) return session.InventoryInteraction.DeleteCursor();
        bool creative = session.ActiveContainer == null && session.Crafting.Width == 2 && session.Crafting.Station == CraftingStation.Standard;
        int rows = session.ActiveContainer?.Block == BlockType.Chest ? session.ActiveContainer.SlotCount / 9 : 0;
        for (int slot = 0; slot < Inventory.SlotCount; slot++)
            if ((!creative || !creativeItems || slot < 9) && InventoryLayout.Slot(viewport, slot, creative, rows).Contains(mouse))
            {
                if (session.Inventory[slot].IsEmpty) return false;
                session.Inventory.SetSlot(slot, default);
                return true;
            }
        BlockContainer container = session.ActiveContainer;
        if (container == null && session.Crafting.Width == 2 && session.Crafting.Station == CraftingStation.Standard && (!creative || !creativeItems))
            for (int slot = 0; slot < 4; slot++)
                if (InventoryLayout.Equipment(viewport, slot, creative).Contains(mouse))
                {
                    if (session.Inventory.Equipped(slot).IsEmpty) return false;
                    session.Inventory.SetEquipment(slot, default);
                    return true;
                }
        if (container != null)
        {
            for (int slot = 0; slot < container.SlotCount; slot++)
                if (InventoryLayout.ContainerSlot(viewport, container.Block, slot, creative, rows).Contains(mouse))
                {
                    if (container[slot].IsEmpty) return false;
                    container.SetSlot(slot, default);
                    return true;
                }
        }
        else if (!creative)
            for (int slot = 0; slot < session.Crafting.SlotCount; slot++)
                if (InventoryLayout.CraftingSlot(viewport, session.Crafting.Width, slot, creative).Contains(mouse))
                {
                    if (session.Crafting[slot].IsEmpty) return false;
                    session.Crafting.SetSlot(slot, default);
                    return true;
                }
        return false;
    }
    private void SendRemoteDropHovered(GameSession session, MultiplayerClient client, Point mouse, Viewport viewport, bool wholeStack, bool creativeItems)
    {
        byte flags = (byte)(wholeStack ? 1 : 0);
        if (!session.InventoryInteraction.Cursor.IsEmpty)
        {
            client.SendInventoryAction(new(InventoryActionKind.DropCursor, Flags: flags));
            session.Sounds.Local(SoundKind.Drop);
            return;
        }
        bool creative = session.Player.Creative && session.ActiveContainer == null && session.Crafting.Width == 2 && session.Crafting.Station == CraftingStation.Standard;
        int rows = session.ActiveContainer?.Block == BlockType.Chest ? session.ActiveContainer.SlotCount / 9 : 0;
        for (int slot = 0; slot < Inventory.SlotCount; slot++)
            if ((!creative || !creativeItems || slot < 9) && InventoryLayout.Slot(viewport, slot, creative, rows).Contains(mouse))
            {
                if (!session.Inventory[slot].IsEmpty) { client.SendInventoryAction(new(InventoryActionKind.DropHovered, 0, (short)slot, flags)); session.Sounds.Local(SoundKind.Drop); }
                return;
            }
        BlockContainer container = session.ActiveContainer;
        if (container == null && session.Crafting.Width == 2 && session.Crafting.Station == CraftingStation.Standard && (!creative || !creativeItems))
            for (int slot = 0; slot < 4; slot++)
                if (InventoryLayout.Equipment(viewport, slot, creative).Contains(mouse))
                {
                    if (!session.Inventory.Equipped(slot).IsEmpty) { client.SendInventoryAction(new(InventoryActionKind.DropHovered, 3, (short)slot, flags)); session.Sounds.Local(SoundKind.Drop); }
                    return;
                }
        if (container != null)
        {
            for (int slot = 0; slot < container.SlotCount; slot++)
                if (InventoryLayout.ContainerSlot(viewport, container.Block, slot, creative, rows).Contains(mouse))
                {
                    if (!container[slot].IsEmpty) { client.SendInventoryAction(new(InventoryActionKind.DropHovered, 2, (short)slot, flags)); session.Sounds.Local(SoundKind.Drop); }
                    return;
                }
        }
        else if (!creative)
            for (int slot = 0; slot < session.Crafting.SlotCount; slot++)
                if (InventoryLayout.CraftingSlot(viewport, session.Crafting.Width, slot, creative).Contains(mouse))
                {
                    if (!session.Crafting[slot].IsEmpty) { client.SendInventoryAction(new(InventoryActionKind.DropHovered, 1, (short)slot, flags)); session.Sounds.Local(SoundKind.Drop); }
                    return;
                }
    }
    // Hit-test the current mouse/layout, never the previous rendered tooltip.
    // Null means there is no real stack here (including previews/catalog entries).
    internal static bool? TryDropHovered(GameSession session, Point mouse, Viewport viewport, bool wholeStack,bool creativeItems=false)
    {
        if (!session.InventoryInteraction.Cursor.IsEmpty) return session.DropCursor(wholeStack,thrown:true);
        bool creative = session.Player.Creative && session.ActiveContainer==null && session.Crafting.Width==2 && session.Crafting.Station==CraftingStation.Standard;
        int rows=session.ActiveContainer?.Block==BlockType.Chest?session.ActiveContainer.SlotCount/9:0;
        bool? Drop(ItemStack stack, out ItemStack remaining)
        {
            remaining = stack;
            return stack.IsEmpty ? null : session.TryDropStack(stack, wholeStack, out remaining);
        }
        for (int slot = 0; slot < Inventory.SlotCount; slot++)
            if ((!creative||!creativeItems||slot<9)&&InventoryLayout.Slot(viewport, slot, creative,rows).Contains(mouse))
            {
                bool? result = Drop(session.Inventory[slot], out var remaining);
                if (result == true) session.Inventory.SetSlot(slot, remaining);
                return result;
            }
        BlockContainer container = session.ActiveContainer;
        if (container == null && session.Crafting.Width == 2 && session.Crafting.Station==CraftingStation.Standard &&(!creative||!creativeItems))
            for (int slot = 0; slot < 4; slot++)
                if (InventoryLayout.Equipment(viewport, slot, creative).Contains(mouse))
                {
                    bool? result = Drop(session.Inventory.Equipped(slot), out var remaining);
                    if (result == true) session.Inventory.SetEquipment(slot, remaining);
                    return result;
                }
        if (container != null)
        {
            for (int slot = 0; slot < container.SlotCount; slot++)
                if (InventoryLayout.ContainerSlot(viewport, container.Block, slot, creative,rows).Contains(mouse))
                {
                    bool? result = Drop(container[slot], out var remaining);
                    if (result == true) container.SetSlot(slot, remaining);
                    return result;
                }
        }
        else if(!creative)
            for (int slot = 0; slot < session.Crafting.SlotCount; slot++)
                if (InventoryLayout.CraftingSlot(viewport, session.Crafting.Width, slot, creative).Contains(mouse))
                {
                    bool? result = Drop(session.Crafting[slot], out var remaining);
                    if (result == true) session.Crafting.SetSlot(slot, remaining);
                    return result;
                }
        return null;
    }
    private void DrawElectrical(GameSession session,BlockContainer container,Viewport viewport,MachineStatsPacket? remoteStats=null)
    {
        double prod, cons, avail, req; int sources, outputs, consumers;
        if (remoteStats is MachineStatsPacket rs)
        { prod = rs.Production; cons = rs.Consumption; avail = rs.Available; req = rs.Requested; sources = rs.Sources; outputs = rs.Outputs; consumers = rs.Consumers; }
        else
        { var stats = session.World.Electricity.Statistics(container.Cell); prod = stats.Production; cons = stats.Consumption; avail = stats.Available; req = stats.Requested; sources = stats.Sources; outputs = stats.Outputs; consumers = stats.Consumers; }
        bool generator=container.Block==BlockType.CoalGenerator;
        int x=generator?33:7;
        void Label(string text,int y,Color color)
        {var at=InventoryLayout.At(viewport,false,x,y,138,8);Text(text,at.X,at.Y,_menuScale,color);}
        Label("PROD "+ElectricalBalance.Power(prod),19,MdsmUiStyle.Ink);
        Label("USED "+ElectricalBalance.Power(cons),30,MdsmUiStyle.Ink);
        Label("FREE "+ElectricalBalance.Power(avail),41,MdsmUiStyle.Accent);
        if(generator)
        {
            double reserves=container.Burn+(container[0].IsEmpty?0:container[0].Count*ElectricalBalance.CoalBurnSeconds*Smelting.CoalUnits(container[0].Item));
            Label($"FUEL {reserves:0} S",52,MdsmUiStyle.Ink);
            int width=(int)(136*container.Burn/Math.Max(1,container.BurnTotal));
            Fill(InventoryLayout.At(viewport,false,33,64,136,3),MdsmUiStyle.Inset);
            if(width>0)Fill(InventoryLayout.At(viewport,false,33,64,width,3),Color.OrangeRed);
        }
        else
        {
            Label($"{sources} SOURCES / {outputs} OUT",52,MdsmUiStyle.Ink);
            Label($"{consumers} LOADS / "+ElectricalBalance.Power(req),63,MdsmUiStyle.Ink);
        }
    }

    public void Draw(GameSession session, MouseState mouse, Viewport viewport, MachineStatsPacket? remoteStats = null)
    {
        _hovered=default;
        bool creative=session.Player.Creative&&session.ActiveContainer==null&&session.Crafting.Width==2 && session.Crafting.Station==CraftingStation.Standard;
        int rows=session.ActiveContainer?.Block==BlockType.Chest?session.ActiveContainer.SlotCount/9:0;
        InventoryInteraction interaction = session.InventoryInteraction;
        CraftingGrid crafting = session.Crafting;
        BlockContainer container=session.ActiveContainer;
        _sprites.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
        Fill(new Rectangle(0, 0, viewport.Width, viewport.Height), Color.Black * 0.6f);
        _menuScale=Math.Max(1,(int)Math.Round(InventoryLayout.SlotSize(viewport,creative,rows)/18.0));
        Rectangle panel=InventoryLayout.Panel(viewport,creative,rows);
        if(creative)
        {
            MdsmUiStyle.Frame(_sprites,_pixel,InventoryLayout.At(viewport,true,0,29,195,133),_menuScale);
            DrawCreativeTabs(viewport,mouse);
            var title=InventoryLayout.At(viewport,true,8,34,160,9);Text(SelectedCategory==CreativeCategory.Inventory?"PACK":CreativeCategories.Name(SelectedCategory),title.X,title.Y,_menuScale,MdsmUiStyle.Ink);
        }
        else
        {
            MdsmUiStyle.Frame(_sprites,_pixel,panel,_menuScale);
            string title=container!=null?(container.Block==BlockType.Chest?(rows==6?"LARGE CHEST":"CHEST"):Blocks.Get(container.Block).Name):crafting.Station switch { CraftingStation.Mortar=>"MORTAR AND PESTLE", CraftingStation.Metalworking=>"METALWORKING BENCH", _=>crafting.Width==3?"WORKBENCH":"PACK" };
            var heading=InventoryLayout.At(viewport,false,container==null&&crafting.Width==2&&crafting.Station==CraftingStation.Standard?31:7,6,140,9,rows);Text(title,heading.X,heading.Y,_menuScale,MdsmUiStyle.Ink);
            if(container==null){var caption=InventoryLayout.At(viewport,false,crafting.Width==2?90:29,crafting.Width==2?17:6,80,8);if(crafting.Width==2)Text(crafting.Station==CraftingStation.Mortar?"GRIND / MIX":"ASSEMBLE",caption.X,caption.Y,_menuScale,MdsmUiStyle.Accent);MdsmUiStyle.Arrow(_sprites,_pixel,InventoryLayout.Arrow(viewport,crafting.Width),MdsmUiStyle.Accent);}
            else if(Smelting.Machine(container.Block))MdsmUiStyle.Arrow(_sprites,_pixel,InventoryLayout.At(viewport,false,79,35,24,17),MdsmUiStyle.Light);
            if(container!=null||crafting.Width==3){var captionPack=InventoryLayout.At(viewport,false,container?.Block==BlockType.ElectricCooker?65:7,(rows>0?74+(rows-3)*18:73),100,8,rows);Text("INVENTORY",captionPack.X,captionPack.Y,_menuScale,MdsmUiStyle.Light);}
        }
        if(!creative&&container==null)
        {
            for(int slot=0;slot<crafting.SlotCount;slot++)DrawSlot(crafting[slot],InventoryLayout.CraftingSlot(viewport,crafting.Width,slot),mouse,false);
            DrawSlot(crafting.Preview,InventoryLayout.Output(viewport,crafting.Width),mouse,false);
        }
        if(container==null&&(!creative||!_creativeItems)&&crafting.Width==2&&crafting.Station==CraftingStation.Standard)
            for(int slot=0;slot<4;slot++)
            {
                var bounds=InventoryLayout.Equipment(viewport,slot,creative);var stack=interaction.Inventory.Equipped(slot);
                DrawSlot(stack,bounds,mouse,false);
                if(stack.IsEmpty)Text(slot switch{0=>"H",1=>"C",2=>"L",_=>"B"},bounds.Center.X-3*_menuScale,bounds.Center.Y-3*_menuScale,_menuScale,MdsmUiStyle.Light);
            }
        if(container!=null)
        {
            for(int slot=0;slot<container.SlotCount;slot++)DrawSlot(container[slot],InventoryLayout.ContainerSlot(viewport,container.Block,slot,false,rows),mouse,false);
            if(IndustrialContent.Controller(container.Block)||IndustrialContent.Storage(container.Block))DrawIndustrial(session,container,viewport,remoteStats);
            if(AdvancedProcessing.Machine(container.Block))DrawElectricMachine(session,container,viewport,remoteStats);
            if(container.Block is BlockType.CoalGenerator or BlockType.AccessPanel or BlockType.OutputPanel)
                DrawElectrical(session,container,viewport,remoteStats);
            if(Smelting.Machine(container.Block))
            {
                int progress=(int)(24*container.Progress/Smelting.Seconds);
                for(int x=0;x<progress;x++)for(int y=0;y<17;y++)
                    if(x<15?y>=6&&y<=10:Math.Abs(y-8)<=23-x)Fill(InventoryLayout.At(viewport,false,79+x,35+y,1,1),Color.White);
                int lit=(int)(12*container.Burn/Math.Max(1,container.BurnTotal));
                for(int y=12-lit;y<12;y++)for(int x=0;x<12;x++)
                    if(Math.Abs(x-5.5f)<(y<5?y*.65f+1:5.5f))Fill(InventoryLayout.At(viewport,false,56+x,38+y,1,1),y>7&&x>3&&x<8?Color.Yellow:Color.OrangeRed);

            }
        }
        for(int slot=0;slot<36;slot++)if(!creative||!_creativeItems||slot<9)
            DrawSlot(interaction.Inventory[slot],InventoryLayout.Slot(viewport,slot,creative,rows),mouse,false);
        if(creative)
        {
            // Catalog and inventory tabs show real game data.
            if(!_creativeItems)
            {
                Rectangle trash=InventoryLayout.CreativeDelete(viewport);int edge=_menuScale;
                Fill(trash,new Color(23,13,12));
                Fill(new(trash.X+edge,trash.Y+edge,trash.Width-edge,trash.Height-edge),new Color(140,63,39));
                Fill(new(trash.X+edge,trash.Y+edge,trash.Width-edge*2,trash.Height-edge*2),new Color(67,17,5));
                if(trash.Contains(mouse.Position))Fill(trash,Color.White*.15f);
                for(int n=-3;n<=3;n++)
                {
                    Fill(new(trash.Center.X+n*edge,trash.Center.Y+n*edge,edge,edge),new Color(180,71,35));
                    Fill(new(trash.Center.X+n*edge,trash.Center.Y-n*edge,edge,edge),new Color(180,71,35));
                }
            }

            if(_creativeItems)
            {
                if(SelectedCategory==CreativeCategory.Search){Rectangle search=InventoryLayout.BrowserSearch(viewport);Fill(search,SearchFocused?MdsmUiStyle.Light:MdsmUiStyle.Inset);
                Text(PixelFont.Fit(SearchText.Length==0?"SEARCH...":SearchText.ToUpperInvariant(),Math.Max(1,(search.Width-4*_menuScale)/(6*_menuScale))),search.X+2*_menuScale,search.Center.Y-7*_menuScale/2,_menuScale,Color.White);}
                int browserRows=InventoryLayout.BrowserRows(viewport);_creativeScroll=Math.Clamp(_creativeScroll,0,MaximumScroll(browserRows));
                var track=InventoryLayout.BrowserTrack(viewport);Fill(track,MdsmUiStyle.Inset);
                MdsmUiStyle.ScrollThumb(_sprites,_pixel,ScrollThumb(track,browserRows),_menuScale);
                for(int slot=0;slot<browserRows*9;slot++)
                {
                    int visible=_creativeScroll*9+slot;var bounds=InventoryLayout.BrowserSlot(viewport,slot);
                    Fill(bounds,MdsmUiStyle.Inset);
                    DrawSlot(visible<_filteredCount?CatalogIcons[_filtered[visible]]:default,bounds,mouse,false,true);
                }
            }
        }
        if(Message.Length>0)Text(PixelFont.Fit(Message,Math.Max(1,(viewport.Width-16)/6)),8,viewport.Height-12,1,Color.Salmon);
        if(interaction.Cursor.IsEmpty && !_hovered.IsEmpty)
        {
            if(_tooltipStack!=_hovered){_tooltipStack=_hovered;_tooltip=_hovered.CustomName!=null?$"NAMETAG: {_hovered.CustomName}":Items.Name(_hovered.Item)+(_hovered.Durability>0?$" {_hovered.Durability}/{Items.Get(_hovered.Item).Durability}":"");}
            Rectangle box=InventoryLayout.Tooltip(viewport,mouse.Position,_tooltip.Length,_menuScale,out Point origin,out int tooltipScale);
            Fill(box,Color.Black*.9f);Text(_tooltip,origin.X,origin.Y,tooltipScale,Color.White);
        }
        ItemIcons.Draw(_sprites, _atlas, _pixel, interaction.Cursor, new Rectangle(mouse.X + 8, mouse.Y + 8, 42, 42));
        _sprites.End();
    }
    private void DrawSlot(ItemStack stack, Rectangle bounds, MouseState mouse, bool selected, bool catalog = false,bool frame=true)
    {
        if(bounds.Contains(mouse.Position) && !stack.IsEmpty)_hovered=stack;
        if(frame)
        {
            Fill(bounds,MdsmUiStyle.Edge);int edge=_menuScale;
            Fill(new(bounds.X+edge,bounds.Y+edge,bounds.Width-edge,bounds.Height-edge),MdsmUiStyle.Light);
            Fill(new(bounds.X+edge,bounds.Y+edge,bounds.Width-edge*2,bounds.Height-edge*2),MdsmUiStyle.Inset);
        }
        if(bounds.Contains(mouse.Position))Fill(bounds,Color.White*.22f);
        ItemIcons.Draw(_sprites, _atlas, _pixel, stack, bounds, !catalog&&stack.Count>1,_menuScale,Math.Max(1,(bounds.Width-16*_menuScale)/2));
    }
    private void Text(string text, int x, int y, int scale, Color color) => PixelFont.Draw(_sprites, _pixel, text, x, y, scale, color);
    private void Fill(Rectangle rectangle, Color color) => _sprites.Draw(_pixel, rectangle, color);
    public void Dispose() { _sprites.Dispose(); _pixel.Dispose(); }
}
