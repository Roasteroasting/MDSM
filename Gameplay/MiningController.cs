using System;
using Microsoft.Xna.Framework;

using MDSM.Entities;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Audio;

namespace MDSM.Gameplay;

public sealed class MiningController
{
    public const double BreakCooldownSeconds=.15;
    public double CooldownRemaining { get; private set; }
    public Point3? Target { get; private set; }
    public float Progress { get; private set; }
    private BlockType _block;
    private float _elapsed;
    private float _hitSoundSeconds;
    private float _failedHitSeconds;
    private Point3? _failedHitCell;
    private ItemStack _tool;
    private int _slot=-1;
    private readonly Random _random;
    public MiningController(int? seed=null)=>_random=seed.HasValue?new Random(seed.Value):Random.Shared;

    public void Reset() { Target = null; Progress = _elapsed = _hitSoundSeconds = 0; _block = BlockType.Air; }

    public bool Update(World world, DroppedItems items, BlockHit? selection, bool held, float elapsed,Inventory inventory=null,bool creative=false,bool fastCreative=false)
    {
        double dt=float.IsFinite(elapsed) && elapsed>0?elapsed:0;
        _failedHitSeconds=Math.Max(0,_failedHitSeconds-(float)dt);
        double blocked=Math.Min(CooldownRemaining,dt);
        CooldownRemaining=Math.Max(0,CooldownRemaining-dt);
        elapsed=(float)(dt-blocked);
        if(CooldownRemaining>1e-9){Reset();return false;}
        if (!held || selection is not BlockHit hit || !float.IsFinite(hit.Distance) || hit.Distance < 0 || hit.Distance > BlockRaycaster.Reach
            || !world.Contains(hit.Cell.X, hit.Cell.Y, hit.Cell.Z)) { Reset(); return false; }
        BlockType block = world.GetBlock(hit.Cell.X, hit.Cell.Y, hit.Cell.Z);
        ItemStack tool=inventory?.Selected??default;
        if(block==BlockType.Fire)
        {
            bool extinguished=world.RemoveHarvestedBlock(hit.Cell,items,0,true);
            Reset();if(extinguished)CooldownRemaining=BreakCooldownSeconds;return extinguished;
        }
        if (creative && Blocks.IsRenderable(block) && !Lava.Fluid(block))
        {
            BlockContainer contents = world.Containers.Get(hit.Cell);
            int contentDrops = 0;
            if (contents != null)
                for (int i = 0; i < contents.SlotCount; i++)
                    if (!contents[i].IsEmpty) contentDrops++;
            if (contentDrops > 0 && items != null && !items.CanSpawn(contentDrops)) return false;
            world.Containers.Detach(hit.Cell);
            bool changed = world.RemoveHarvestedBlock(hit.Cell, items, contentDrops, creative: true);
            if (!changed) world.Containers.Reattach(contents);
            if (changed)
            {
                if (block == SubterraneanContent.TeleporterBlock) world.Teleporters.UnregisterBroken(hit.Cell, out _);
                Vector3 creativeCenter = world.Center(hit.Cell);
                world.Sounds?.Block(SoundKind.Break, block, creativeCenter);
                world.Particles.Burst(block, creativeCenter);
                if (contents != null && items != null)
                    for (int i = 0; i < contents.SlotCount; i++)
                        if (!contents[i].IsEmpty) items.TrySpawn(contents[i], creativeCenter, .35f);
            }
            Reset(); if (changed) CooldownRemaining = fastCreative ? 0 : BreakCooldownSeconds; return changed;
        }
        float seconds = MiningRules.Seconds(block,tool);
        if (!Blocks.IsRenderable(block) || seconds < 0)
        {
            // An unharvestable solid can still be struck. Throttle this feedback
            // independently of the repeatedly reset (invalid) mining progress.
            if(Blocks.IsSolid(block) && (_failedHitCell!=hit.Cell || _failedHitSeconds<=0))
            {world.Sounds?.Block(SoundKind.Hit,block,world.Center(hit.Cell));_failedHitCell=hit.Cell;_failedHitSeconds=.22f;}
            Reset();return false;
        }
        if (Target != hit.Cell || _block != block || _tool!=tool || _slot!=(inventory?.SelectedSlot??-1))
        { Reset(); Target = hit.Cell; _block = block;_tool=tool;_slot=inventory?.SelectedSlot??-1; }
        if(seconds>0 && (_hitSoundSeconds-=elapsed)<=0)
        {world.Sounds?.Block(SoundKind.Hit,block,world.Center(hit.Cell));_hitSoundSeconds=.22f;}
        if (float.IsFinite(elapsed) && elapsed > 0) _elapsed += elapsed;
        Progress = seconds == 0 ? 1 : Math.Clamp(_elapsed / seconds, 0, 1);
        if (Progress < 1) return false;
        if(CherryContent.IsAnyLeaves(block) && !items.CanSpawn(3))return false;
        Span<ItemId> loot=stackalloc ItemId[5];
        int lootCount=MiningRules.Drops(block,tool,_random,loot,Blocks.Crop(block) && world.WinterCrop(hit.Cell));
        if(GlassConstruction.Shape(block)&&Items.Get(tool.Item).Tool==ToolKind.GlassCutter){loot[0]=GlassConstruction.Item(block,GlassConstruction.Color(world,hit.Cell));lootCount=1;}
        if(block==StoneMaterials.Concrete&&lootCount>0)loot[0]=StoneMaterials.Drop(world,hit.Cell);
        if(WoolMaterials.Block(block)){loot[0]=WoolMaterials.Drop(world,hit.Cell);lootCount=1;}
        if(DesertFloraContent.IsFruiting(world,hit.Cell)&&lootCount<loot.Length)loot[lootCount++]=DesertFloraContent.Tuna;
        BlockContainer container=world.Containers.Get(hit.Cell);
        int drops=lootCount;
        if(container!=null)for(int i=0;i<container.SlotCount;i++)if(!container[i].IsEmpty)drops++;
        if (!items.CanSpawn(drops)) return false;
        world.Containers.Detach(hit.Cell);
        bool removed=world.RemoveHarvestedBlock(hit.Cell,items,drops);
        if (!removed) { world.Containers.Reattach(container);Reset(); return false; }
        Guid brokenTelePair = Guid.Empty;
        if (block == SubterraneanContent.TeleporterBlock)
            world.Teleporters.UnregisterBroken(hit.Cell, out brokenTelePair);
        if (IceContent.IsIce(block) && hit.Cell.Y > 0)
        {
            BlockType below = world.GetBlock(hit.Cell.X, hit.Cell.Y - 1, hit.Cell.Z);
            if (Blocks.IsSolid(below) || Water.IsWater(below))
                world.SetBlock(hit.Cell.X, hit.Cell.Y, hit.Cell.Z, BlockType.WaterSource);
        }
        world.Sounds?.Block(SoundKind.Break,block,world.Center(hit.Cell));
        world.Particles.Burst(block,world.Center(hit.Cell));
        Vector3 center = world.Center(hit.Cell);
        if (block == SubterraneanContent.TeleporterBlock)
            items.TrySpawn(new ItemStack(SubterraneanContent.TeleporterItem, 1, pairId: brokenTelePair), center, 0.35f);
        else
            for(int i=0;i<lootCount;i++)items.Spawn(loot[i],1,center);
        if(container!=null)for(int i=0;i<container.SlotCount;i++)if(!container[i].IsEmpty)items.TrySpawn(container[i],center,.35f);
        if(inventory!=null && (MiningRules.Wears(tool) || (DepthHeatSystem.IsWoodTool(tool.Item) && DepthHeatSystem.IsHeatedDepth(hit.Cell.Y)) || GlassConstruction.Fragile(block)&&Items.Get(tool.Item).Tool==ToolKind.GlassCutter || (CherryContent.IsAnyLeaves(block) || block==BlockType.DeadBush) && tool.Item==Items.Shears))inventory.WearSelectedAtDepth(hit.Cell.Y);
        Reset();
        CooldownRemaining=BreakCooldownSeconds;
        return true;
    }
}

public static class BlockPlacement
{
    public static Point3 PlacementCell(World world,BlockHit hit)
    {
        BlockType occupied=world.GetBlock(hit.Cell.X,hit.Cell.Y,hit.Cell.Z);
        return occupied!=BlockType.Air && Blocks.Replaceable(occupied) ? hit.Cell : hit.PlacementCell;
    }
    public static bool TryPlace(World world, Inventory inventory, BlockHit hit, BoundingBox playerBounds,bool creative=false,float yaw=0)
    {
        if(!hit.HasPlacementFace)return false;
        Point3 destination=PlacementCell(world,hit);
        bool replacing=destination==hit.Cell;
        Point3 attachment=replacing?new(0,-1,0):new(-hit.Normal.X,-hit.Normal.Y,-hit.Normal.Z);
        if(Items.TryGetBlock(inventory.Selected.Item,out var block) && World.OrientedBuilding(block))
        {
            Point3 cell=destination;bool upper=!replacing && (hit.Normal.Y<0 || hit.Normal.Y==0 && hit.Position is Vector3 p && p.Y-MathF.Floor(p.Y)>.5f);
            if(Blocks.Get(block).Shape==BlockShape.Slab && world.GetBlock(hit.Cell.X,hit.Cell.Y,hit.Cell.Z)==block
                && (hit.Normal.Y>0 && (world.Structure(hit.Cell).Facing&4)==0 || hit.Normal.Y<0 && (world.Structure(hit.Cell).Facing&4)!=0))
            {cell=hit.Cell;upper=(world.Structure(cell).Facing&4)==0;}
            byte facing=(byte)(((int)MathF.Round(yaw/MathHelper.PiOver2)+4)%4);
            Point3 support=attachment;
            if(WoodContent.IsSign(block) && support.Y==0)facing=(byte)(support.X<0?1:support.X>0?3:support.Z<0?2:0);
            else if(WoodContent.IsSign(block))
            {int octant=((int)MathF.Round(yaw/MathHelper.PiOver4)%8+8)%8;facing=(byte)(octant/2+((octant&1)<<3));}
            if(!world.PlaceBuilding(cell,block,facing,upper,playerBounds,support))return false;
            if(!creative)inventory.ConsumeSelected();return true;
        }
        // Camera yaw points from the player toward the block, so the front faces back.
        byte front=(byte)(((int)MathF.Round(yaw/MathHelper.PiOver2)+2)&3);
        if((block==GlassConstruction.Trapdoor||WoodenTrapdoors.Is(block))&&!replacing&&hit.Normal.Y==0&&hit.Position is Vector3 trapHit&&trapHit.Y-MathF.Floor(trapHit.Y)>.5f)front|=4;
        if(WoodContent.IsLog(block))attachment=new(-hit.Normal.X,-hit.Normal.Y,-hit.Normal.Z);
        return TryPlace(world,inventory,destination,playerBounds,creative,attachment,front);
    }
    public static bool TryPlace(World world, Inventory inventory, Point3 cell, BoundingBox playerBounds,bool creative=false,Point3? support=null,byte frontFacing=0)
    {
        ItemStack stack = inventory.Selected;
        if (stack.IsEmpty || !Items.TryGetBlock(stack.Item, out BlockType block)
            || !(block==StoneMaterials.Concrete?StoneMaterials.Place(world,cell,stack.Item,playerBounds,support):HouseholdElectrical.IsBlock(block)?HouseholdElectrical.Place(world,cell,block,support??new(0,1,0),playerBounds):(GlassConstruction.Shape(block)||WoodenTrapdoors.Is(block))?world.PlaceGlass(cell,block,GlassConstruction.Product(stack.Item,out _,out int glassColor)?glassColor:0,frontFacing&3,playerBounds,support,upper:(frontFacing&4)!=0):block==BlockType.Bed?world.PlaceBed(cell,0,playerBounds):WildlifeContent.IsRug(block)?world.PlaceRug(cell,block,(byte)(frontFacing&3),playerBounds,support):(WoodContent.IsDoorLower(block)||WoodContent.IsFenceGate(block)||block==BlockType.Torch)?world.PlaceStructure(cell,block,0,support??new(0,-1,0),playerBounds):world.TryPlace(cell, block, playerBounds,support,WoolMaterials.Item(stack.Item)?(byte)WoolMaterials.Color(stack.Item):frontFacing))) return false;
        if (block == SubterraneanContent.TeleporterBlock)
            world.Teleporters.RegisterPlaced(cell, stack.PairId != Guid.Empty ? stack.PairId : Guid.NewGuid());
        if (!creative) inventory.ConsumeSelected();
        return true;
    }
}
