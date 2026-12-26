using MDSM.Inventories;
using MDSM.Audio;
using MDSM.Worlds;

namespace MDSM.Gameplay;

public static class ItemUse
{
    public static bool TryConsume(Player player, Inventory inventory, bool rightDown, bool previousRightDown)
    {
        if (!rightDown || previousRightDown || player.IsDead || player.Creative
            || inventory.Selected.IsEmpty) return false;
        if(inventory.Selected.Item==Items.RottenFlesh){player.TakeDamage(1,false,true);inventory.ConsumeSelected();player.Sounds?.Local(SoundKind.Eat);return true;}
        if(player.HealthValue>=Player.MaximumHealth)return false;
        ItemDefinition def = Items.Get(inventory.Selected.Item);
        if (def.FoodHealing <= 0) return false;
        player.RestoreHealth(def.FoodHealing);
        if (def.FoodContainer != default) inventory.SetSlot(inventory.SelectedSlot, new(def.FoodContainer, 1));
        else inventory.ConsumeSelected();
        player.Sounds?.Local(def.FoodContainer == Items.Bucket ? SoundKind.Drink : SoundKind.Eat);
        return true;
    }
}
