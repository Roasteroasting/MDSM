using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Worlds;
using MDSM.Worlds.Generation.Structures;
using MDSM.Worlds.Streaming;

namespace MDSM.Gameplay;

internal static class ExplorationTools
{
    // Select/swap existing stacks first. A new Creative item never overwrites
    // an occupied slot without moving its previous contents somewhere safe.
    internal static bool Pick(GameSession session,BlockHit? hit)
        => Pick(session.World, session.Inventory, session.Player.Creative, hit);
    internal static bool Pick(World world,Inventory inventory,bool creative,BlockHit? hit)
    {
        if(!creative || hit is not BlockHit target)return false;
        BlockType block=world.GetBlock(target.Cell.X,target.Cell.Y,target.Cell.Z);
        if(WoodContent.IsDoorUpper(block))block=WoodContent.DoorLower(block);
        else if(WoodContent.IsDoubleSlab(block))block=WoodContent.SingleSlab(block);
        block=block switch
        {
            BlockType.BedHead=>BlockType.Bed,
            BlockType.DoubleCobblestoneSlab=>BlockType.CobblestoneSlab,
            BlockType.DoubleTallGrassUpper=>BlockType.DoubleTallGrassLower,
            BlockType.FarmlandDry or BlockType.FarmlandWet=>BlockType.Dirt,_=>block
        };
        ItemId item;
        if(Water.IsWater(block) || Lava.IsLava(block))return false;
        if(StoneMaterials.IsDouble(block))item=Items.FromBlock(StoneMaterials.Single(block));
        else if(RockContent.IsDoubleSlab(block))item=Items.FromBlock(RockContent.SingleSlab(block));
        else if(block==StoneMaterials.Concrete)item=StoneMaterials.Drop(world,target.Cell);
        else if(WoolMaterials.Block(block))item=WoolMaterials.Drop(world,target.Cell);
        else if(Blocks.Crop(block))item=block>=BlockType.Potato1?Items.Potato:block>=BlockType.Carrot1?Items.Carrot:Items.WheatSeeds;
        else if(Blocks.IsPlaceable(block)&&Items.TryFromBlock(block,out var registered))item=registered;
        else return false;
        for(int i=0;i<Inventory.HotbarSlots;i++)if(!inventory[i].IsEmpty && inventory[i].Item==item){inventory.SelectedSlot=i;return true;}
        int selected=inventory.SelectedSlot;
        for(int i=Inventory.HotbarSlots;i<Inventory.SlotCount;i++)if(!inventory[i].IsEmpty && inventory[i].Item==item)
        {var old=inventory[selected];inventory.SetSlot(selected,inventory[i]);inventory.SetSlot(i,old);return true;}
        int empty=-1;for(int i=0;i<Inventory.SlotCount;i++)if(inventory[i].IsEmpty){empty=i;break;}
        if(empty<0)return false;
        if(empty<Inventory.HotbarSlots)inventory.SelectedSlot=empty;
        else {inventory.SetSlot(empty,inventory[selected]);}
        inventory.SetSlot(inventory.SelectedSlot,new(item,1));return true;
    }

    // Reconstruct from sparse persisted chests, so old saves work without a new
    // structure index or scanning hundreds of millions of world blocks.
    internal static Point3? NearestDungeon(World world,Vector3 player)
    {
        var tested=new HashSet<Point3>();Point3? nearest=null;float best=float.MaxValue;
        foreach(var pair in world.Containers.Entries)
        {
            if(pair.Value.Block!=BlockType.Chest)continue;
            for(int z=-2;z<=2;z+=4)for(int x=-2;x<=2;x+=4)
            {
                Point3 center=pair.Key+new Point3(x,0,z);
                if(!tested.Add(center))continue;
                float distance=Vector3.DistanceSquared(player,world.Center(center));
                if(distance>=best || !Room(world,center))continue;
                best=distance;nearest=center;
            }
        }
        return nearest;
    }
    private static bool Room(World world,Point3 p)
    {
        if(!world.Contains(p.X-3,p.Y-1,p.Z-3)||!world.Contains(p.X+3,p.Y+5,p.Z+3))return false;
        for(int z=-3;z<=3;z++)for(int x=-3;x<=3;x++)
            if(!Masonry(world.GetBlock(p.X+x,p.Y-1,p.Z+z))||!Masonry(world.GetBlock(p.X+x,p.Y+5,p.Z+z)))return false;
        for(int y=0;y<5;y++)for(int z=-2;z<=2;z++)for(int x=-2;x<=2;x++)
            if(world.GetBlock(p.X+x,p.Y+y,p.Z+z) is not (BlockType.Air or BlockType.Chest))return false;
        return true;
    }
    private static bool Masonry(BlockType block)=>block is BlockType.Cobblestone or BlockType.MossyCobblestone;

    internal static bool NearestStructure(
        World world,
        WorldPosition origin,
        StructureKind? targetKind,
        out StructureAnchor found,
        out int distance,
        out Point3 teleportCell)
    {
        found = default;
        distance = 0;
        teleportCell = default;

        if (!world.IsInfinite || world.ChunkLifecycle?.Generator is not BetaDensityGenerator gen || gen.GenerationVersion < BetaDensityGenerator.Version)
            return false;

        long ox = (long)Math.Floor(origin.X);
        long oz = (long)Math.Floor(origin.Z);
        long originRx = Coordinates.FloorDiv(ox, StructurePlanner.RegionBlocks);
        long originRz = Coordinates.FloorDiv(oz, StructurePlanner.RegionBlocks);

        const int maxRing = 32; // 32 * 256 = 8,192 blocks radius
        double bestDistSq = double.MaxValue;
        bool hasMatch = false;
        int stopRing = maxRing;

        var scratch = gen.RentScratch();
        try
        {
            for (int r = 0; r <= stopRing; r++)
            {
                for (long rz = originRz - r; rz <= originRz + r; rz++)
                for (long rx = originRx - r; rx <= originRx + r; rx++)
                {
                    if (Math.Abs(rx - originRx) != r && Math.Abs(rz - originRz) != r) continue;
                    if (targetKind.HasValue && !StructurePlanner.RegionCouldMatchKind(world.Seed, gen.SurfaceClimate, rx, rz, targetKind.Value))
                        continue;

                    scratch.Reset();
                    var features = new InfiniteFeatures(gen, world.Seed, new ChunkAddress(rx * StructurePlanner.RegionChunks, rz * StructurePlanner.RegionChunks), System.Threading.CancellationToken.None, null, scratch);
                    var ctx = new StructurePlanContext(world.Seed, gen, gen.SurfaceClimate, features.WaterProfile);
                    if (!StructurePlanner.TryPlanRegion(ctx, rx, rz, out var anchor))
                        continue;
                    if (targetKind.HasValue && anchor.Kind != targetKind.Value)
                        continue;

                    double dx = anchor.Origin.X - ox;
                    double dz = anchor.Origin.Z - oz;
                    double distSq = dx * dx + dz * dz;
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        found = anchor;
                        hasMatch = true;
                    }
                }
                if (hasMatch && stopRing == maxRing)
                    stopRing = Math.Min(maxRing, r + 1); // Check one extra ring to avoid corner-diagonal ordering error.
            }
        }
        finally
        {
            gen.ReturnScratch(scratch);
        }

        if (!hasMatch) return false;
        distance = (int)Math.Round(Math.Sqrt(bestDistSq));

        if (found.Kind == StructureKind.BogShack)
        {
            StructureStampContext.RotateOffset(0, 6, found.Rotation, out int dx, out int dz);
            teleportCell = new(found.Origin.X + dx, Math.Clamp(found.Origin.Y + 1, 2, 125), found.Origin.Z + dz);
        }
        else
        {
            StructureStampContext.RotateOffset(0, 9, found.Rotation, out int dx, out int dz);
            long tpX = found.Origin.X + dx;
            long tpZ = found.Origin.Z + dz;
            int tpY = Math.Clamp(Math.Max(found.Origin.Y + 1, gen.PlanSurface(tpX, tpZ) + 2), 2, 125);
            teleportCell = new(tpX, tpY, tpZ);
        }
        return true;
    }

    internal static bool NearestBiome(World world, WorldPosition origin, Biome target, out long foundX, out long foundZ, out int distance)
    {
        foundX = foundZ = 0;
        distance = 0;
        if (!world.Climate.VariedGeneration && target != Biome.Temperate) return false;
        if (!world.Climate.NoiseBiomes && target is not (Biome.Temperate or Biome.Desert or Biome.SnowyForest)) return false;

        long ox = (long)Math.Floor(origin.X);
        long oz = (long)Math.Floor(origin.Z);
        if (world.Climate.At(ox, oz) == target)
        {
            foundX = ox;
            foundZ = oz;
            distance = 0;
            return true;
        }

        long minX = world.IsInfinite ? -MDSM.Worlds.Streaming.Coordinates.MaximumBlock + 16 : 0;
        long maxX = world.IsInfinite ? MDSM.Worlds.Streaming.Coordinates.MaximumBlock - 16 : world.Width - 1;
        long minZ = world.IsInfinite ? -MDSM.Worlds.Streaming.Coordinates.MaximumBlock + 16 : 0;
        long maxZ = world.IsInfinite ? MDSM.Worlds.Streaming.Coordinates.MaximumBlock - 16 : world.Depth - 1;

        (int MaxRadius, int Step)[] bands = { (1024, 16), (8192, 32), (24576, 64) };
        int startRadius = 0;
        foreach (var (maxRadius, step) in bands)
        {
            for (int r = startRadius + step; r <= maxRadius; r += step)
            {
                bool found = false;
                double bestDistSq = double.MaxValue;
                long bestX = 0, bestZ = 0;

                void Check(long wx, long wz)
                {
                    if (wx < minX || wx > maxX || wz < minZ || wz > maxZ) return;
                    if (world.Climate.At(wx, wz) != target) return;
                    double dx = wx - ox, dz = wz - oz;
                    double distSq = dx * dx + dz * dz;
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestX = wx;
                        bestZ = wz;
                        found = true;
                    }
                }

                for (int d = -r; d <= r; d += step)
                {
                    Check(ox + d, oz - r);
                    Check(ox + d, oz + r);
                }
                for (int d = -r + step; d <= r - step; d += step)
                {
                    Check(ox - r, oz + d);
                    Check(ox + r, oz + d);
                }

                if (found)
                {
                    foundX = bestX;
                    foundZ = bestZ;
                    distance = (int)Math.Round(Math.Sqrt(bestDistSq));
                    return true;
                }
            }
            startRadius = maxRadius;
        }
        return false;
    }

    internal static bool Teleport(GameSession session,Vector3 destination,bool allowFluid=false)
    {
        var world=session.World;var player=session.Player;
        if(!float.IsFinite(destination.X)||!float.IsFinite(destination.Y)||!float.IsFinite(destination.Z)
            ||destination.X<world.LocalMinX+Player.HalfWidth||destination.Z<world.LocalMinZ+Player.HalfWidth||destination.X>world.LocalMaxX-Player.HalfWidth||destination.Z>world.LocalMaxZ-Player.HalfWidth
            ||destination.Y<world.MinY||(!player.Creative && destination.Y+Player.BodyHeight>World.Height)||destination.Y>1_000_000)return false;
        var bounds=new BoundingBox(destination+new Vector3(-Player.HalfWidth,0,-Player.HalfWidth),destination+new Vector3(Player.HalfWidth,Player.BodyHeight,Player.HalfWidth));
        if(world.IntersectsSolid(bounds)||(!allowFluid && Water.Intersects(world,bounds))||Lava.Intersects(world,bounds)||world.Fire.Contact(bounds))return false;
        foreach(var mob in session.Mobs.Entities)if(World.Overlaps(bounds,mob.Bounds))return false;
        foreach(var mob in session.Hostiles.Entities)if(World.Overlaps(bounds,mob.Bounds))return false;
        session.Boats.DismountLocal(player);
        player.Teleport(destination);session.Camera.Position=player.EyePosition;
        session.Mining.Reset();session.Bow.Cancel();session.Bobbing.Reset();session.Swing.Reset();session.Hand.Reset();
        return true;
    }
}
