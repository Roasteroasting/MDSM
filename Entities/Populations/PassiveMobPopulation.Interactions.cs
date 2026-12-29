using System;
using Microsoft.Xna.Framework;
using MDSM.Audio;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Entities;

public sealed partial class PassiveMobPopulation
{
    private double _breedTick;

    public bool Punch(PassiveMob mob, Vector3 attacker, DroppedItems items, bool creativeAttacker = false)
        => Hit(mob, _random.Next(1, 3), attacker, items, true, creativeAttacker);

    public bool Hit(PassiveMob mob, int damage, Vector3 attacker, DroppedItems items, bool knockback = true, bool creativeAttacker = false)
    {
        if (mob == null || mob.IsDead || !_mobs.Contains(mob) || damage <= 0) return false;
        if (mob.Species == MobSpecies.Slime)
        {
            if (mob.IsSlimeSplit) return false;
            mob.TriggerSlimeSplit();
            _world.Sounds?.Mob(SoundKind.MobHurt, mob);
            return true;
        }
        if (damage >= mob.Health)
        {
            int count = mob.Species == MobSpecies.Fairy ? _random.Next(2, 5) : mob.Baby || mob.Species == MobSpecies.Sheep && mob.Sheared || mob.Definition.Drop == default ? 0 : _random.Next(1, mob.Definition.MaximumDrop + 1);
            if (mob.Species == MobSpecies.MountainGoat && mob.HornsRemaining == 0) count = 0;
            int limit = count > 0 ? Items.StackLimit(mob.Definition.Drop) : 1, entities = count > 0 ? (count + limit - 1) / limit : 0;
            ItemId meat = MeatContent.Drop(mob.Species); int meatCount = mob.Baby || meat == default ? 0 : _random.Next(1, 3);
            entities += meatCount;
            ItemId bonus = default;
            int bonusCount = 0;
            if (mob.Species == MobSpecies.DesertFox && mob.MouthItem != default)
            {
                bonus = mob.MouthItem;
                bonusCount = 1;
                entities++;
            }
            else if (mob.Species == MobSpecies.Tiger && !mob.Baby)
            {
                bonus = WildlifeContent.TigerFang;
                bonusCount = _random.Next(1, 3);
                entities += bonusCount;
            }
            else if (mob.Species == MobSpecies.Crow && !mob.Baby && _random.Next(4) == 0)
            {
                bonus = _random.Next(3) switch { 0 => WildlifeContent.CopperNugget, 1 => Items.Flint, _ => Items.Coal };
                bonusCount = 1;
                entities++;
            }
            else if (mob.Species == MobSpecies.Raven && !mob.Baby && _random.Next(4) == 0)
            {
                bonus = _random.Next(2) == 0 ? WildlifeContent.CopperNugget : Items.IronIngot;
                bonusCount = 1;
                entities++;
            }
            if (!items.CanSpawn(entities + (mob.Leash.OwnsLead ? 1 : 0))) return false;
            if (mob.Leash.OwnsLead && !TryUnleash(mob, null, items)) return false;
            while (count > 0) { int take = Math.Min(count, limit); items.TrySpawn(new ItemStack(mob.Definition.Drop, take), mob.Position + Vector3.Up * .25f, .35f); count -= take; }
            for (int i = 0; i < meatCount; i++) items.TrySpawn(new ItemStack(meat, 1), mob.Position + Vector3.Up * .25f, .35f);
            for (int i = 0; i < bonusCount; i++) items.TrySpawn(new ItemStack(bonus, 1), mob.Position + Vector3.Up * .25f, .35f);
            if (mob.Species == MobSpecies.DesertFox && bonusCount > 0) mob.MouthItem = default;
        }
        mob.Damage(damage, mob.Position - attacker, knockback, creativeAttacker);
        _world.Sounds?.Mob(mob.IsDead ? SoundKind.MobDeath : SoundKind.MobHurt, mob);
        if (mob.IsDead && _mobs.Remove(mob))
        {
            _ids.Remove(mob.Id);
            if (mob.NetworkId != 0) _byNetworkId.Remove(mob.NetworkId);
            if (!mob.Bred)
            {
                _living[(int)mob.Species]--;
                _pending.Add(new MobRespawnState(mob.Species, MinimumRespawnSeconds + _respawnRandom.NextDouble() * (MaximumRespawnSeconds - MinimumRespawnSeconds), _world.IsInfinite ? _world.GlobalCell(mob.Position) : null));
            }
        }
        return true;
    }

    public bool TryMilk(PassiveMob mob, Inventory inventory)
    {
        if (mob == null || !_mobs.Contains(mob) || mob.IsDead || mob.Species is not (MobSpecies.Cow or MobSpecies.MountainGoat) || inventory.Selected.Item != Items.Bucket)
            return false;
        int selected = inventory.SelectedSlot;
        ItemStack held = inventory.Selected;
        if (held.Count == 1)
        {
            inventory.SetSlot(selected, new(CoastalContent.Milk, 1));
        }
        else
        {
            int milkSlot = -1;
            int milkLimit = Items.StackLimit(CoastalContent.Milk);
            for (int i = 0; i < Inventory.SlotCount; i++)
            {
                ItemStack slot = inventory[i];
                if (slot.Item == CoastalContent.Milk && slot.Count < milkLimit && string.IsNullOrEmpty(slot.CustomName))
                { milkSlot = i; break; }
            }
            if (milkSlot < 0)
            {
                for (int i = 0; i < Inventory.SlotCount; i++)
                    if (inventory[i].IsEmpty) { milkSlot = i; break; }
            }
            if (milkSlot < 0) return false;
            inventory.ConsumeSelected();
            ItemStack existing = inventory[milkSlot];
            inventory.SetSlot(milkSlot, existing.IsEmpty
                ? new(CoastalContent.Milk, 1)
                : new(CoastalContent.Milk, existing.Count + 1));
        }
        _world.Sounds?.At(SoundKind.Milk, mob.Position);
        return true;
    }

    public bool TryTakeFoxItem(PassiveMob mob, Inventory inventory, DroppedItems drops)
    {
        if (mob == null || !_mobs.Contains(mob) || mob.IsDead || mob.Species != MobSpecies.DesertFox || mob.MouthItem == default)
            return false;
        ItemStack stack = new(mob.MouthItem, 1);
        ItemStack leftover = inventory.Add(stack);
        if (!leftover.IsEmpty)
        {
            if (drops == null || !drops.CanSpawn(1)) return false;
            if (!drops.TrySpawn(leftover, mob.Position + Vector3.Up * 0.45f, 0.35f)) return false;
        }
        mob.MouthItem = default;
        mob.TriggerDiscontent();
        _world.Sounds?.At(SoundKind.FoxGrumble, mob.Position);
        return true;
    }

    public bool TryInteractSlime(PassiveMob mob, Inventory inventory, bool creative = false)
    {
        if (mob == null || !_mobs.Contains(mob) || mob.Species != MobSpecies.Slime) return false;
        ItemStack held = inventory.Selected;
        if (held.Item == CoastalContent.Sugar)
        {
            bool changed = !mob.SlimeTamed || mob.SlimeChilled;
            if (!changed) return false;
            mob.SlimeTamed = true;
            mob.SlimeChilled = false;
            if (!creative) inventory.ConsumeSelected();
            _world.Sounds?.At(SoundKind.Feed, mob.Position);
            return true;
        }
        if (held.Item == WildlifeContent.Lavender && mob.SlimeTamed)
        {
            if (mob.SlimeChilled) return false;
            mob.SlimeChilled = true;
            if (!creative) inventory.ConsumeSelected();
            _world.Sounds?.At(SoundKind.Feed, mob.Position);
            return true;
        }
        if (held.Item == WildlifeContent.Nametag && !string.IsNullOrEmpty(held.CustomName))
        {
            mob.CustomName = held.CustomName;
            if (!creative) inventory.ConsumeSelected();
            _world.Sounds?.At(SoundKind.Click, mob.Position);
            return true;
        }
        return false;
    }

    public bool TryShear(PassiveMob mob, Inventory inventory, DroppedItems drops)
    {
        if (mob == null || !_mobs.Contains(mob) || mob.IsDead || mob.Baby || mob.Species != MobSpecies.Sheep || mob.Sheared
            || inventory.Selected.Item != Items.Shears || !drops.CanSpawn(1)) return false;
        int count = _random.Next(1, 5);
        if (!drops.TrySpawn(new ItemStack(Items.FromBlock(BlockType.WhiteWool), count), mob.Position + Vector3.Up * .4f, .7f)) return false;
        mob.Shear();
        inventory.WearSelectedAtDepth((int)Math.Floor(mob.Position.Y));
        _world.Sounds?.At(SoundKind.Shear, mob.Position);
        return true;
    }

    private PassiveMob Partner(PassiveMob mob)
    {
        WorldPosition aAbs = mob.AbsolutePosition;
        Point3 key = BreedingCell(aAbs);
        for (int y = key.Y - 1; y <= key.Y + 1; y++)
        for (long z = key.Z - 1; z <= key.Z + 1; z++)
        for (long x = key.X - 1; x <= key.X + 1; x++)
        {
            if (!_breedingCells.TryGetValue(new(x, y, z), out var list)) continue;
            foreach (PassiveMob candidate in list)
            {
                if (candidate == mob || candidate.IsDead || candidate.Species != mob.Species || candidate.Baby || candidate.LoveSeconds <= 0)
                    continue;
                if (DistSq3(candidate.AbsolutePosition, aAbs) <= 64.0) return candidate;
            }
        }
        return null;
    }

    private static Point3 BreedingCell(WorldPosition p) =>
        new(Coordinates.FloorDiv((long)Math.Floor(p.X), 8),
            (int)Coordinates.FloorDiv((long)Math.Floor(p.Y), 8),
            Coordinates.FloorDiv((long)Math.Floor(p.Z), 8));

    private void Breed()
    {
        int cap = 0; foreach (int target in _targets) cap += target; cap = Math.Min(MaximumMobs, Math.Max(32, cap * 2));
        if (_mobs.Count + _pending.Count >= cap) return;
        for (int i = 0; i < _mobs.Count; i++)
        {
            PassiveMob a = _mobs[i];
            if (a.Baby || a.LoveSeconds <= 0) continue;
            PassiveMob b = Partner(a);
            if (b == null) continue;
            WorldPosition aAbs = a.AbsolutePosition;
            WorldPosition bAbs = b.AbsolutePosition;
            if (DistSq3(aAbs, bAbs) > 2.25) continue;
            WorldPosition midAbs = new((aAbs.X + bAbs.X) * 0.5, (aAbs.Y + bAbs.Y) * 0.5, (aAbs.Z + bAbs.Z) * 0.5);
            using var _ = _world.TemporaryOrigin(midAbs);
            Vector3 p = _world.LocalPosition(midAbs);
            BoundingBox box = PassiveMob.BoundsAt(a.Species, p);
            if (_world.IntersectsSolid(box) || Water.Intersects(_world, box) || Lava.Intersects(_world, box)) continue;
            a.Parent(); b.Parent();
            if ((WinterOutdoors(a) || WinterOutdoors(b)) && _random.NextDouble() >= SeasonManager.WinterBreedingChance) continue;
            byte coat = _random.Next(2) == 0 ? a.CoatVariant : b.CoatVariant;
            AddSaved(new(a.Species, p, 0, a.Definition.MaximumHealth, BabySeconds: 900 + _random.NextDouble() * 1800, Bred: true, CoatVariant: coat));
            _mobs[^1].SetAbsolute(midAbs);
            if (_mobs.Count + _pending.Count >= cap) break;
        }
    }

    internal static bool BreedingFood(MobSpecies species, ItemId item) => species switch
    {
        MobSpecies.Cow or MobSpecies.Sheep or MobSpecies.MountainGoat => item == Items.Wheat,
        MobSpecies.Deer => item == Items.Wheat || item == Items.Apple,
        MobSpecies.Pig => item == Items.Carrot || item == Items.Potato,
        MobSpecies.Rabbit => item == Items.Carrot,
        MobSpecies.Chicken => item == Items.WheatSeeds,
        _ => false
    };

    internal static bool IsBreedingFood(ItemId item) =>
        item == Items.Wheat || item == Items.Apple || item == Items.Carrot || item == Items.Potato || item == Items.WheatSeeds;

    public bool Feed(PassiveMob mob, Inventory inventory)
    {
        if (mob == null || !_mobs.Contains(mob) || mob.Baby || mob.IsDead || mob.LoveSeconds > 0 || mob.BreedCooldown > 0 || !BreedingFood(mob.Species, inventory.Selected.Item)) return false;
        if (WinterOutdoors(mob) && _random.NextDouble() >= SeasonManager.WinterFeedChance) { mob.RefuseFood(); return false; }
        mob.Feed(); _breedingActive = true; inventory.ConsumeSelected(); _world.Sounds?.At(SoundKind.Feed, mob.Position); return true;
    }

    private bool WinterOutdoors(PassiveMob mob) =>
        _world.Seasons.Winter && _world.Shelters.At(_world.GlobalCell(mob.Position + Vector3.Up * .1f)) == ShelterKind.Outdoors;
}
