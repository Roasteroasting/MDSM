using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;

namespace MDSM.Worlds;

public sealed partial class World
{
    private int _blockChangeDepth;
    private Point3 _blockChangeRoot;
    private Random _supportLootRandom;
    private readonly record struct SupportChange(Point3 Cell,BlockType Previous,BlockType Next,bool Drops);
    private readonly record struct SupportDrop(Point3 Cell,BlockType Previous,ItemId Item);

    // Mining/decay already own the root's loot. Reserve those entities as well as
    // the dependent removals before making any edit; nested callbacks share one plan.
    internal bool RemoveHarvestedBlock(Point3 cell,DroppedItems items,int reservedDrops,bool creative=false)
        => ChangeWithSupportDrops(cell,BlockType.Air,items,reservedDrops,creative,true);

    internal bool SpreadFluid(Point3 cell,BlockType next,bool lava)
    {
        BlockType previous=GetBlock(cell.X,cell.Y,cell.Z);
        if (previous==BlockType.Air || Lava.Fluid(previous))
            return SetBlock(cell.X,cell.Y,cell.Z,next);
        Span<ItemId> loot=stackalloc ItemId[5];
        int count=0;
        if (!lava && LiveDrops!=null && !SuppressSupportDrops)
        {
            _supportLootRandom??=new Random(unchecked(Seed^0x53555050));
            count=MiningRules.Drops(previous,default,_supportLootRandom,loot,Blocks.Crop(previous) && WinterCrop(cell));
            if(previous==StoneMaterials.Concrete&&count>0)loot[0]=StoneMaterials.Drop(this,cell);
            if(WoolMaterials.Block(previous)){loot[0]=WoolMaterials.Drop(this,cell);count=1;}
            if(DesertFloraContent.IsFruiting(this,cell)&&count<loot.Length)loot[count++]=DesertFloraContent.Tuna;
        }
        if (!ChangeWithSupportDrops(cell,next,LiveDrops,count,false,true)) return false;
        using (TemporaryOrigin(cell))
            for (int i=0;i<count;i++) LiveDrops.Spawn(loot[i],1,Center(cell));
        return true;
    }

    private bool ChangeWithSupportDrops(Point3 cell,BlockType next,DroppedItems items,int reservedDrops,bool suppress,bool rootHarvested)
    {
        if(_blockChangeDepth!=0)return SetBlockCore(cell.X,cell.Y,cell.Z,next);
        if(!Contains(cell.X,cell.Y,cell.Z) || !Blocks.IsDefined(next))return false;
        BlockType previous=GetBlock(cell.X,cell.Y,cell.Z);
        if(previous==next)return false;
        List<SupportDrop> drops=items!=null && !suppress && !SuppressSupportDrops
            ? PlanSupportDrops(cell,previous,next,rootHarvested):null;
        if(items!=null && !items.CanSpawn(reservedDrops+(drops?.Count??0)))return false;
        bool changed;
        _blockChangeRoot=cell;_blockChangeDepth++;
        try { changed=SetBlockCore(cell.X,cell.Y,cell.Z,next); }
        finally { _blockChangeDepth--; }
        if(changed && !rootHarvested && previous==SubterraneanContent.TeleporterBlock && next!=SubterraneanContent.TeleporterBlock)
            Teleporters.UnregisterBroken(cell, out _);
        if(changed && drops!=null)
            foreach(var drop in drops)
                if(GetBlock(drop.Cell.X,drop.Cell.Y,drop.Cell.Z)!=drop.Previous)
                    using (TemporaryOrigin(drop.Cell))
                        items.Spawn(drop.Item,1,Center(drop.Cell));
        return changed;
    }

    private List<SupportDrop> PlanSupportDrops(Point3 cell,BlockType previous,BlockType next,bool rootHarvested)
    {
        BlockType above=GetBlock(cell.X,cell.Y+1,cell.Z);
        bool cropRemoved=Blocks.Crop(previous) && !Blocks.Crop(next);
        bool cactus=above==BlockType.Cactus;for(int i=0;i<4 && !cactus;i++){Point3 d=FacingDirection(i);cactus=GetBlock(cell.X+d.X,cell.Y,cell.Z+d.Z)==BlockType.Cactus;}
        // Most fluid-level/terrain changes cannot remove dependents. No allocation
        // or world scan is needed in that common path.
        if(!(Water.IsWater(previous)&&!Water.IsWater(next)) && !cactus && !cropRemoved && !WoodContent.IsDoor(previous) && previous!=GlassConstruction.Door && !Blocks.DoubleGrass(previous) && !Blocks.Bed(previous) && !WildlifeContent.IsRug(previous)
            && !(Blocks.IsSolid(previous) && !Blocks.IsSolid(next))
            && !(Blocks.Get(above).NeedsGrass && !Blocks.SupportsPlant(next,above)))return null;
        var changes=new List<SupportChange>{new(cell,previous,next,cropRemoved && !rootHarvested)};
        var seen=new HashSet<Point3>{cell};
        List<SupportDrop> drops=null;
        Span<ItemId> loot=stackalloc ItemId[5];
        for(int index=0;index<changes.Count;index++)
        {
            var change=changes[index];Point3 p=change.Cell;
            if(change.Drops)
            {
                _supportLootRandom??=new Random(unchecked(Seed^0x53555050));
                int count=MiningRules.Drops(change.Previous,default,_supportLootRandom,loot,Blocks.Crop(change.Previous) && WinterCrop(p));
                if(change.Previous==StoneMaterials.Concrete&&count>0)loot[0]=StoneMaterials.Drop(this,p);
                if(WoolMaterials.Block(change.Previous)){loot[0]=WoolMaterials.Drop(this,p);count=1;}
                if(GlassConstruction.Shape(change.Previous)){loot[0]=GlassConstruction.Item(change.Previous,GlassConstruction.Color(this,p));count=1;}
                if(DesertFloraContent.IsFruiting(this,p)&&count<loot.Length)loot[count++]=DesertFloraContent.Tuna;
                for(int i=0;i<count;i++)(drops??=new()).Add(new(p,change.Previous,loot[i]));
            }
            // The second half is structural cleanup, never another logical harvest.
            if(WoodContent.IsDoor(change.Previous))
            {
                Point3 other=p+new Point3(0,WoodContent.IsDoorLower(change.Previous)?1:-1,0);
                if(WoodContent.IsDoor(GetBlock(other.X,other.Y,other.Z)))Remove(other,false);
            }
            if(change.Previous==GlassConstruction.Door)
            {
                Point3 other=GlassConstruction.Partner(this,p);
                if(GetBlock(other.X,other.Y,other.Z)==GlassConstruction.Door)Remove(other,false);
            }
            if(Blocks.Bed(change.Previous))
            {
                Point3 other=BedPartner(p,change.Previous);
                if(Blocks.Bed(GetBlock(other.X,other.Y,other.Z)))Remove(other,false);
            }
            if(WildlifeContent.IsRug(change.Previous) && TryGetRugAnchor(p,change.Previous,out Point3 rugAnchor,out byte rugFacing,out _,out _))
            {
                (int rw,int rl)=RugDimensions(change.Previous);
                for(int rv=0;rv<rl;rv++)for(int ru=0;ru<rw;ru++)
                {
                    Point3 ro=RugOffset(rugFacing,ru,rv);
                    Point3 sib=new(rugAnchor.X+ro.X,rugAnchor.Y,rugAnchor.Z+ro.Z);
                    if(sib!=p && GetBlock(sib.X,sib.Y,sib.Z)==change.Previous
                        && TryGetRugAnchor(sib,change.Previous,out Point3 sibAnchor,out _,out _,out _)
                        && sibAnchor==rugAnchor)
                        Remove(sib,false);
                }
            }
            if(Blocks.DoubleGrass(change.Previous))
            {
                Point3 other=p+new Point3(0,change.Previous==BlockType.DoubleTallGrassLower?1:-1,0);
                BlockType expected=change.Previous==BlockType.DoubleTallGrassLower?BlockType.DoubleTallGrassUpper:BlockType.DoubleTallGrassLower;
                if(GetBlock(other.X,other.Y,other.Z)==expected)Remove(other,false);
            }
            if(!Blocks.IsSolid(change.Next))foreach(Point3 direction in Adjacent)
            {
                Point3 neighbor=p+direction;BlockType block=GetBlock(neighbor.X,neighbor.Y,neighbor.Z);
                if((block==BlockType.Torch||WoodContent.IsSign(block)||block==WildlifeContent.AntlerTrophy) && neighbor+Structure(neighbor).Support==p
                    || direction.Y==1 && (WoodContent.IsDoorLower(block) || block==GlassConstruction.Door && (!BlockState(neighbor).Properties.TryGetValue("half",out var half)||half!="top")) || direction.Y==1 && Blocks.Bed(block) || direction.Y==1 && WildlifeContent.IsRug(block)
                    || HouseholdElectrical.IsBlock(block)&&neighbor+HouseholdElectrical.Mount(this,neighbor)==p&&!HouseholdElectrical.Supports(change.Next))
                {
                    bool partnerPlanned=Blocks.Bed(block) && seen.Contains(BedPartner(neighbor,block));
                    if(!partnerPlanned && WildlifeContent.IsRug(block) && TryGetRugAnchor(neighbor,block,out Point3 ra,out byte rf,out _,out _))
                    {
                        (int rw,int rl)=RugDimensions(block);
                        for(int rv=0;rv<rl && !partnerPlanned;rv++)for(int ru=0;ru<rw && !partnerPlanned;ru++)
                        {
                            Point3 ro=RugOffset(rf,ru,rv);
                            if(seen.Contains(new(ra.X+ro.X,ra.Y,ra.Z+ro.Z)))partnerPlanned=true;
                        }
                    }
                    Remove(neighbor,!partnerPlanned);
                }
            }
            Point3 upper=p+new Point3(0,1,0);BlockType plant=GetBlock(upper.X,upper.Y,upper.Z);
            if(Blocks.Get(plant).NeedsGrass && !Blocks.SupportsPlant(change.Next,plant))Remove(upper,true);
            if(Water.IsWater(change.Previous)&&!Water.IsWater(change.Next))for(int i=0;i<4;i++){var cane=p+FacingDirection(i)+new Point3(0,1,0);if(GetBlock(cane.X,cane.Y,cane.Z)==CoastalContent.Sugarcane&&CaneSupport(cane,p,change.Next)==false)Remove(cane,true);}
            foreach(Point3 d in Adjacent){Point3 candidate=p+d;if(GetBlock(candidate.X,candidate.Y,candidate.Z)==BlockType.Cactus && !CanCactus(candidate,p,change.Next))Remove(candidate,true);}
        }
        return drops;

        void Remove(Point3 p,bool harvest)
        {
            if(seen.Add(p))changes.Add(new(p,GetBlock(p.X,p.Y,p.Z),BlockType.Air,harvest));
        }
    }
}
