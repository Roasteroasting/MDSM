using System;
using MDSM.Persistence;
using MDSM.Worlds;
namespace MDSM.Inventories;

// Quick moves use the same slot ownership/setters as ordinary clicks. A held
// cursor is never consumed, swapped or copied by a Shift click.
internal static class InventoryTransfers
{
    private static ItemStack Insert(ItemStack stack,int count,Func<int,ItemStack> get,Action<int,ItemStack> set,Func<int,bool> accepts)
    {
        for(int pass=0;pass<2;pass++)for(int i=0;i<count&&!stack.IsEmpty;i++){
            var target=get(i);if(!accepts(i)||(pass==0?target.IsEmpty||!target.Compatible(stack):!target.IsEmpty))continue;
            int take=Math.Min(stack.Count,stack.Limit-target.Count);if(take<=0)continue;
            set(i,target.IsEmpty?stack.WithCount(take):target.WithCount(target.Count+take));stack=stack.WithCount(stack.Count-take);
        }
        return stack;
    }
    private static ItemStack ToPlayer(Inventory inventory,ItemStack stack)
        =>Insert(stack,Inventory.SlotCount,i=>inventory[i<27?i+9:i-27],(i,s)=>inventory.SetSlot(i<27?i+9:i-27,s),_=>true);
    internal static bool FromPlayer(GameSession session,int slot)
        => FromPlayer(session.Inventory, session.InventoryInteraction, session.Crafting, session.ActiveContainer, slot);
    internal static bool FromPlayer(Inventory inv, InventoryInteraction interaction, CraftingGrid crafting, BlockContainer c, int slot)
    {
        if(!interaction.Cursor.IsEmpty)return false;
        var stack=inv[slot];if(stack.IsEmpty)return false;var remaining=stack;bool routed=false;
        if(c!=null&&c.SlotCount>0){
            bool Accept(int i)=>c.CanInsert(i,stack)&&(!Smelting.Machine(c.Block)||Smelting.Result(stack.Item,c.Block)==default||i==0);
            bool accepted=false;for(int i=0;i<c.SlotCount;i++)accepted|=Accept(i);
            if(accepted){routed=true;remaining=Insert(stack,c.SlotCount,i=>c[i],c.SetSlot,Accept);}
            else if(c.Block==BlockType.Chest)return false;
        }else if(c==null&&(crafting.Width==3||crafting.Station==CraftingStation.Mortar)){
            routed=true;remaining=Insert(stack,crafting.SlotCount,i=>crafting[i],crafting.SetSlot,_=>true);
        }else if(c==null&&Items.Get(stack.Item).Armor is >=ArmorSlot.Helmet and <=ArmorSlot.Boots&&inv.Equipped((int)Items.Get(stack.Item).Armor).IsEmpty){
            inv.SetEquipment((int)Items.Get(stack.Item).Armor,stack);remaining=default;
        }
        if(remaining==stack&&!routed&&(c==null||c.Block!=BlockType.Chest)){
            int start=slot<9?9:0,count=slot<9?27:9;
            remaining=Insert(stack,count,i=>inv[start+i],(i,s)=>inv.SetSlot(start+i,s),_=>true);
        }
        if(remaining==stack)return false;inv.SetSlot(slot,remaining);return true;
    }
    internal static bool FromContainer(GameSession session,int slot)
        => FromContainer(session.Inventory, session.InventoryInteraction, session.ActiveContainer, slot);
    internal static bool FromContainer(Inventory inv, InventoryInteraction interaction, BlockContainer c, int slot)
    {
        if(!interaction.Cursor.IsEmpty||c==null)return false;
        var stack=c[slot];var remaining=ToPlayer(inv,stack);if(remaining==stack)return false;c.SetSlot(slot,remaining);return true;
    }
    internal static bool FromCrafting(GameSession session,int slot)
        => FromCrafting(session.Inventory, session.InventoryInteraction, session.Crafting, slot);
    internal static bool FromCrafting(Inventory inv, InventoryInteraction interaction, CraftingGrid g, int slot)
    {
        if(!interaction.Cursor.IsEmpty)return false;var stack=g[slot];var remaining=ToPlayer(inv,stack);
        if(remaining==stack)return false;g.SetSlot(slot,remaining);return true;
    }
    internal static bool FromEquipment(GameSession session,int slot)
        => FromEquipment(session.Inventory, session.InventoryInteraction, slot);
    internal static bool FromEquipment(Inventory inv, InventoryInteraction interaction, int slot)
    {
        if(!interaction.Cursor.IsEmpty)return false;var stack=inv.Equipped(slot);var remaining=ToPlayer(inv,stack);
        if(remaining==stack)return false;inv.SetEquipment(slot,remaining);return true;
    }
    internal static bool Craft(GameSession session)
        => Craft(session.Inventory, session.InventoryInteraction, session.Crafting);
    internal static bool Craft(Inventory inv, InventoryInteraction interaction, CraftingGrid crafting)
    {
        if(!interaction.Cursor.IsEmpty)return false;bool any=false;var item=crafting.Preview.Item;
        for(int i=0;i<1024&&crafting.Preview.Item==item;i++){if(!crafting.TryCraftToInventory(inv))break;any=true;}
        return any;
    }
    internal static bool CollectToCursor(GameSession session, byte primaryRegion, bool creativeHotbarOnly = false)
        => CollectToCursor(session.Inventory, session.InventoryInteraction, session.Crafting, session.ActiveContainer, primaryRegion, creativeHotbarOnly);
    internal static bool CollectToCursor(Inventory inventory, InventoryInteraction interaction, CraftingGrid grid, BlockContainer container, byte primaryRegion, bool creativeHotbarOnly = false)
    {
        if (interaction.Cursor.IsEmpty || interaction.Cursor.Count >= interaction.Cursor.Limit) return false;
        bool Pull(int count, Func<int, ItemStack> get, Action<int, ItemStack> set, bool fullStacks)
        {
            bool moved = false;
            for (int i = 0; i < count && interaction.Cursor.Count < interaction.Cursor.Limit; i++)
            {
                ItemStack source = get(i);
                if (source.IsEmpty || !interaction.Cursor.Compatible(source)) continue;
                bool isFull = source.Count >= source.Limit;
                if (isFull != fullStacks) continue;
                int take = Math.Min(interaction.Cursor.Limit - interaction.Cursor.Count, source.Count);
                if (take <= 0 || !interaction.TryReceive(source.WithCount(take))) break;
                set(i, source.WithCount(source.Count - take));
                moved = true;
            }
            return moved;
        }
        bool PullRegion(byte region)
        {
            if (region == 0)
            {
                int count = creativeHotbarOnly ? Inventory.HotbarSlots : Inventory.SlotCount;
                bool a = Pull(count, i => inventory[i], inventory.SetSlot, false);
                bool b = Pull(count, i => inventory[i], inventory.SetSlot, true);
                return a || b;
            }
            if (region == 1 && container == null && !creativeHotbarOnly)
            {
                bool a = Pull(grid.SlotCount, i => grid[i], grid.SetSlot, false);
                bool b = Pull(grid.SlotCount, i => grid[i], grid.SetSlot, true);
                return a || b;
            }
            if (region == 2 && container != null)
            {
                bool a = Pull(container.SlotCount, i => container[i], container.SetSlot, false);
                bool b = Pull(container.SlotCount, i => container[i], container.SetSlot, true);
                return a || b;
            }
            return false;
        }
        bool changed = PullRegion(primaryRegion);
        if (primaryRegion != 2 && container != null) changed |= PullRegion(2);
        if (primaryRegion != 1 && container == null && !creativeHotbarOnly) changed |= PullRegion(1);
        if (primaryRegion != 0) changed |= PullRegion(0);
        return changed;
    }
}
