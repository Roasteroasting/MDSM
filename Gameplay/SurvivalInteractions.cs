using System;
using Microsoft.Xna.Framework;
using MDSM.Entities;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Worlds;
using MDSM.Audio;

namespace MDSM.Gameplay;

public static class SurvivalInteractions
{
    public static bool BeforeBlocks(GameSession session)
    {
        if(session.Boats.TryInteract(session.Player,session.Camera.Position,session.Camera.Forward))return true;
        ItemId item=session.Inventory.Selected.Item;
        if(item==BoatContent.WoodenBoat)
        {
            if(session.Boats.TryPlace(session.Inventory,session.Camera.Position,session.Camera.Forward,session.Camera.Yaw,session.Player.Creative,out _))
                session.Swing.Trigger();
            return true;
        }
        if(item==WildlifeContent.GoatHorn)
        {
            if(session.Player.GoatHornCooldown<=0f)
            {
                session.Player.GoatHornCooldown=2.5f;
                session.Sounds.At(SoundKind.GoatHorn,session.Player.Position);
                session.Swing.Trigger();
            }
            return true;
        }
        if(item==CoastalContent.Sugar || item==WildlifeContent.Lavender || (item==WildlifeContent.Nametag && !string.IsNullOrEmpty(session.Inventory.Selected.CustomName)))
        {
            PassiveMob slime=EntityRaycaster.Cast(session.World,session.Mobs,session.Camera.Position,session.Camera.Forward);
            if(slime?.Species==MobSpecies.Slime)
            {
                if(session.Mobs.TryInteractSlime(slime,session.Inventory,session.Player.Creative))
                    session.Swing.Trigger();
                return true;
            }
        }
        if(item!=Items.Lead)
        {
            PassiveMob fox=EntityRaycaster.Cast(session.World,session.Mobs,session.Camera.Position,session.Camera.Forward);
            if(fox?.Species==MobSpecies.DesertFox && fox.MouthItem!=default)
            {
                if(session.Mobs.TryTakeFoxItem(fox,session.Inventory,session.Items))
                    session.Swing.Trigger();
                return true;
            }
        }
        if(item==Items.Lead || item==default)
        {
            var target=EntityRaycaster.Cast(session.World,session.Mobs,session.Camera.Position,session.Camera.Forward);
            if(target!=null)
            {
                if(target.Leash.OwnsLead){session.Mobs.TryUnleash(target,session.Inventory,session.Items);return true;}
                if(session.Mobs.TryLeash(target,session.Inventory))return true;
            }
        }
        if(item==Items.FlintAndSteel)
        {
            BlockHit? target=BlockRaycaster.Cast(session.World,session.Camera.Position,session.Camera.Forward);
            if(target is BlockHit h)
            {
                if(session.World.GetBlock(h.Cell.X,h.Cell.Y,h.Cell.Z)==TntContent.Block)
                {
                    if(session.Tnt.TryPrimeBlock(h.Cell))
                    {if(!session.Player.Creative)session.Inventory.WearSelectedAtDepth(h.Cell.Y);session.Swing.Trigger();}
                    return true;
                }
                if(h.HasPlacementFace && session.World.Fire.Ignite(h.PlacementCell,new(-h.Normal.X,-h.Normal.Y,-h.Normal.Z)))
                {if(!session.Player.Creative)session.Inventory.WearSelectedAtDepth(h.PlacementCell.Y);session.Swing.Trigger();session.Sounds.Local(SoundKind.Ignite);}
            }
            return true;
        }
        if(item==Items.Snowball){if(session.Projectiles.ThrowSnowball(session.Inventory,session.Camera.Position,session.Camera.Forward,session.Player.Creative,session.Player))session.Swing.Trigger();return true;}
        if(PassiveMobPopulation.IsBreedingFood(item))
        {
            PassiveMob mob=EntityRaycaster.Cast(session.World,session.Mobs,session.Camera.Position,session.Camera.Forward);
            if(mob!=null && PassiveMobPopulation.BreedingFood(mob.Species,item))
            {session.Mobs.Feed(mob,session.Inventory);return true;}
        }
        if(item==Items.Bucket)
        {
            var milkable=EntityRaycaster.Cast(session.World,session.Mobs,session.Camera.Position,session.Camera.Forward);
            if(milkable?.Species is MobSpecies.Cow or MobSpecies.MountainGoat){if(session.Mobs.TryMilk(milkable,session.Inventory))session.Swing.Trigger();return true;}
            var hit=BlockRaycaster.Cast(session.World,session.Camera.Position,session.Camera.Forward,includeFluids:true);
            if(hit is BlockHit fluid && session.World.GetBlock(fluid.Cell.X,fluid.Cell.Y,fluid.Cell.Z) is BlockType.WaterSource or BlockType.LavaSource)
            {UseBucket(session,null);return true;}
        }
        return false;
    }
    public static bool Use(GameSession session,BlockHit? hit,bool bypassBlockInteraction=false)
    {
        ItemStack held=session.Inventory.Selected;World world=session.World;
        if(!bypassBlockInteraction&&hit is BlockHit vase && world.UseVase(vase.Cell,session.Inventory,session.Player.Creative))return true;
        if(!bypassBlockInteraction&&hit is BlockHit pear && DesertFloraContent.TryHarvest(world,pear.Cell,session.Inventory,session.Items,session.Player.Creative)){session.Swing.Trigger();return true;}
        if(!bypassBlockInteraction&&hit is BlockHit bed && Blocks.Bed(world.GetBlock(bed.Cell.X,bed.Cell.Y,bed.Cell.Z)))
        {session.Sleep.TryBegin(session,bed);return true;}
        if(!bypassBlockInteraction&&hit is BlockHit post && session.Mobs.InteractFence(post.Cell,session.Inventory,session.Items))return true;
        if(!bypassBlockInteraction&&hit is BlockHit structure && world.Toggle(structure.Cell))return true;
        if (session.Inventory.TryEquipSelectedArmor())
        {
            session.Sounds.Local(SoundKind.Equip);
            return true;
        }
        if(held.Item==Items.Bucket || held.Item==Items.WaterBucket || held.Item==Items.LavaBucket)
        {UseBucket(session,hit);return true;}
        if(hit is not BlockHit block)return false;
        if(Items.TryGetBlock(held.Item,out var bedBlock) && bedBlock==BlockType.Bed)
        {
            if(block.HasPlacementFace && world.PlaceBed(block.PlacementCell,(byte)(((int)MathF.Round(session.Camera.Yaw/MathHelper.PiOver2)+4)%4),session.Player.Bounds))
            {if(!session.Player.Creative)session.Inventory.ConsumeSelected();session.Swing.Trigger();}return true;
        }
        if(held.Item==Items.WheatSeeds || (held.Item==Items.Carrot || held.Item==Items.Potato) && Blocks.Soil(world.GetBlock(block.Cell.X,block.Cell.Y,block.Cell.Z)))
        {if(world.Farming.Plant(block.Cell,session.Inventory,session.Player.Creative))session.Swing.Trigger();return true;}
        if(Items.Get(held.Item).Tool==ToolKind.Hoe){if(world.Farming.Till(block.Cell,session.Inventory,session.Player.Creative))session.Swing.Trigger();return true;}
        if(Items.TryGetBlock(held.Item,out BlockType type) && (WoodContent.IsDoorLower(type)||WoodContent.IsFenceGate(type)||type==BlockType.Torch||type==WildlifeContent.AntlerTrophy))
        {
            if(block.HasPlacementFace && world.PlaceStructure(block.PlacementCell,type,(byte)(((int)MathF.Round(session.Camera.Yaw/MathHelper.PiOver2)+4)%4),new(-block.Normal.X,-block.Normal.Y,-block.Normal.Z),session.Player.Bounds))
            {if(!session.Player.Creative)session.Inventory.ConsumeSelected();session.Swing.Trigger();}
            return true;
        }
        return false;
    }
    public static bool UseBucket(GameSession session,BlockHit? solidHit)
    {
        Inventory inventory=session.Inventory;ItemStack held=inventory.Selected;World world=session.World;var copy=inventory.Clone();
        Point3 cell;BlockType next,targetBlock=BlockType.Air;ItemId receive;
        if(held.Item==Items.Bucket)
        {
            BlockHit? target=BlockRaycaster.Cast(world,session.Camera.Position,session.Camera.Forward,includeFluids:true);
            if(target is not BlockHit fluid)return false;BlockType block=world.GetBlock(fluid.Cell.X,fluid.Cell.Y,fluid.Cell.Z);
            if(block is not (BlockType.WaterSource or BlockType.LavaSource))return false;
            cell=fluid.Cell;targetBlock=block;next=BlockType.Air;receive=block==BlockType.WaterSource?Items.WaterBucket:Items.LavaBucket;
        }
        else
        {
            if(held.Item!=Items.WaterBucket && held.Item!=Items.LavaBucket || solidHit is not BlockHit target || !target.HasPlacementFace)return false;
            cell=target.PlacementCell;BlockType before=world.GetBlock(cell.X,cell.Y,cell.Z);
            if(!world.Contains(cell.X,cell.Y,cell.Z) || before is BlockType.WaterSource or BlockType.LavaSource || before!=BlockType.Air && !Lava.Fluid(before) && !Blocks.Get(before).NeedsGrass)return false;
            next=held.Item==Items.WaterBucket?BlockType.WaterSource:BlockType.LavaSource;receive=Items.Bucket;
        }
        if(session.Player.Creative)
        {bool changed=world.SetBlock(cell.X,cell.Y,cell.Z,next);if(changed)session.Sounds.At(next==BlockType.Air?(held.Item==Items.Bucket&&targetBlock==BlockType.LavaSource?SoundKind.LavaScoop:SoundKind.Scoop):(next==BlockType.LavaSource?SoundKind.LavaPour:SoundKind.Pour),world.Center(cell));return changed;}
        if(held.Count==1)copy.SetSlot(copy.SelectedSlot,new(receive,1));
        else {copy.ConsumeSelected();if(!copy.Add(new ItemStack(receive,1)).IsEmpty)return false;}
        if(!world.SetBlock(cell.X,cell.Y,cell.Z,next))return false;
        for(int i=0;i<Inventory.SlotCount;i++)inventory.SetSlot(i,copy[i]);session.Sounds.At(next==BlockType.Air?(targetBlock==BlockType.LavaSource?SoundKind.LavaScoop:SoundKind.Scoop):(next==BlockType.LavaSource?SoundKind.LavaPour:SoundKind.Pour),world.Center(cell));return true;
    }
}
