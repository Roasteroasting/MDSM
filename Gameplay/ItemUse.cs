using MDSM.Inventories;
using MDSM.Audio;
using MDSM.Worlds;

namespace MDSM.Gameplay;

public static class ItemUse
{
    public static bool TryConsume(Player player, Inventory inventory, bool rightDown, bool previousRightDown)
    {
        if (!rightDown || previousRightDown || player.IsDead
            || inventory.Selected.IsEmpty) return false;
        if(inventory.Selected.Item==Items.RottenFlesh){player.TakeDamage(1,false,true);inventory.ConsumeSelected();player.Sounds?.Local(SoundKind.Eat);return true;}
        if(player.HealthValue>=Player.MaximumHealth)return false;
        int healing = MeatContent.Healing(inventory.Selected.Item)>0?MeatContent.Healing(inventory.Selected.Item):inventory.Selected.Item==Items.RawPorkchop?2:inventory.Selected.Item==Items.CookedPorkchop?8:inventory.Selected.Item==Items.Apple?4:inventory.Selected.Item==Items.Bread?5
            :inventory.Selected.Item==CoastalContent.Milk?4:inventory.Selected.Item==CoastalContent.Shortbread?8:inventory.Selected.Item==Items.RoastedCarrot?4:inventory.Selected.Item==Items.FriedEgg?4:inventory.Selected.Item==Items.VegetableStew?8:inventory.Selected.Item==Items.Carrot?3:inventory.Selected.Item==Items.Potato?1:inventory.Selected.Item==Items.BakedPotato?5:0;
        if(healing==0)return false;
        player.RestoreHealth(healing);
        if(inventory.Selected.Item==CoastalContent.Milk)inventory.SetSlot(inventory.SelectedSlot,new(Items.Bucket,1));else if(inventory.Selected.Item==Items.VegetableStew)inventory.SetSlot(inventory.SelectedSlot,new(Items.CeramicPot,1));else inventory.ConsumeSelected();
        player.Sounds?.Local(SoundKind.Eat);
        return true;
    }
}
