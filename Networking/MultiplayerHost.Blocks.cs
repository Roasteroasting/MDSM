using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Networking;

public sealed partial class MultiplayerHost
{
    private void OnWorldSignChanged(Point3 cell, string text)
    {
        if (_visuals.Count == 0) return;
        ChunkAddress chunk = ChunkAddress.At(cell.X, cell.Z);
        byte[] encoded = MultiplayerCodec.EncodeSignSync(new SignSyncPacket(cell, text ?? ""));
        foreach (var peer in _peers.Values)
            if (peer.Joined && peer.SentChunks.Contains(chunk))
                EnqueueControl(peer, MessageType.WorldState, encoded);
    }

    private void OnWorldBlockChanged(Point3 cell)
    {
        if (_visuals.Count > 0 && _dirtyBlocks.Count < 32768) _dirtyBlocks.Add(cell);
        foreach (var peer in _peers.Values)
        {
            if (peer.Joined && peer.ContainerCell is Point3 open
                && (open == cell || (open.Y == cell.Y && Math.Abs(open.X - cell.X) + Math.Abs(open.Z - cell.Z) == 1)))
                peer.ContainerDirty = true;
        }
    }

    private void FlushDirtyBlocks(World world)
    {
        if (_dirtyBlocks.Count > 0 && _visuals.Count > 0)
        {
            _dirtyByChunk.Clear();
            foreach (Point3 cell in _dirtyBlocks)
            {
                if (cell.Y < world.MinY || cell.Y >= world.MaxY || !world.IsLoaded(cell)) continue;
                ChunkAddress chunk = ChunkAddress.At(cell.X, cell.Z);
                if (!_dirtyByChunk.TryGetValue(chunk, out var list))
                {
                    list = new List<(ushort, RegisteredBlockState)>(8);
                    _dirtyByChunk[chunk] = list;
                }
                int lx = Coordinates.Mod(cell.X, Chunk.Size);
                int lz = Coordinates.Mod(cell.Z, Chunk.Size);
                ushort localIdx = (ushort)((cell.Y * Chunk.Size + lz) * Chunk.Size + lx);
                list.Add((localIdx, world.BlockState(cell)));
            }

            foreach (var (chunk, changes) in _dirtyByChunk)
            {
                if (changes.Count == 0) continue;
                List<byte[]> packets = null;
                byte[] single = null;
                foreach (var peer in _peers.Values)
                {
                    if (!peer.Joined || (!peer.SentChunks.Contains(chunk) && !IsCompressing(peer.ConnectionId, chunk))) continue;
                    if (peer.PendingWorldState.Count >= 2048)
                    {
                        peer.SentChunks.Remove(chunk);
                        continue;
                    }
                    if (changes.Count == 1)
                    {
                        if (single == null)
                        {
                            ushort idx = changes[0].LocalIndex;
                            int lx = idx % Chunk.Size, lz = (idx / Chunk.Size) % Chunk.Size, y = idx / (Chunk.Size * Chunk.Size);
                            single = MultiplayerCodec.EncodeBlockDelta(new BlockDeltaPacket(new Point3(chunk.BlockX + lx, y, chunk.BlockZ + lz), changes[0].State));
                        }
                        peer.PendingWorldState.Enqueue((chunk, single));
                    }
                    else
                    {
                        packets ??= MultiplayerCodec.EncodeBlockDeltaBatches(chunk, changes);
                        for (int p = 0; p < packets.Count; p++)
                            peer.PendingWorldState.Enqueue((chunk, packets[p]));
                    }
                }
            }
            _dirtyByChunk.Clear();
        }
        _dirtyBlocks.Clear();

        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined) continue;
            int budget = MaximumWorldStatePerPeerPerUpdate;
            while (budget > 0 && peer.PendingWorldState.TryPeek(out var item))
            {
                if (item.Chunk is ChunkAddress ch && !peer.SubscribedChunks.Contains(ch))
                {
                    peer.PendingWorldState.Dequeue();
                    continue;
                }
                if (!_server.Send(peer.ConnectionId, MessageType.WorldState, item.Data)) break;
                peer.PendingWorldState.Dequeue();
                budget--;
            }
        }
    }

    private void HandleBlockBreak(GameSession session, RemotePlayerSession peer, BlockBreakRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead) return;
        World world = session.World;
        if (!WithinReach(world, peer, req.Cell)) return;
        using var _ = world.TemporaryOrigin(peer.Player.AbsolutePosition);
        BlockType block = world.GetBlock(req.Cell.X, req.Cell.Y, req.Cell.Z);
        if (!Blocks.IsRenderable(block) && block != BlockType.Fire) return;
        bool creative = peer.Player.Settings.GameMode == GameMode.Creative;
        bool prevSuppress = world.SuppressSupportDrops;
        world.SuppressSupportDrops = creative;
        try
        {
            HandleBlockBreakCore(session, peer, req, block, creative);
        }
        finally
        {
            world.SuppressSupportDrops = prevSuppress;
        }
    }

    private void HandleBlockBreakCore(GameSession session, RemotePlayerSession peer, BlockBreakRequestPacket req, BlockType block, bool creative)
    {
        World world = session.World;
        ItemStack held = peer.Inventory.Selected;
        if (block == BlockType.Fire)
        {
            world.RemoveHarvestedBlock(req.Cell, session.Items, 0, true);
            return;
        }
        if (creative && !Lava.Fluid(block))
        {
            BlockContainer contents = world.Containers.Get(req.Cell);
            int contentDrops = 0;
            if (contents != null)
                for (int i = 0; i < contents.SlotCount; i++)
                    if (!contents[i].IsEmpty) contentDrops++;
            if (contentDrops > 0 && !session.Items.CanSpawn(contentDrops)) return;
            world.Containers.Detach(req.Cell);
            bool removedCreative = world.RemoveHarvestedBlock(req.Cell, session.Items, contentDrops, creative: true);
            if (!removedCreative) world.Containers.Reattach(contents);
            else
            {
                if (block == SubterraneanContent.TeleporterBlock) world.Teleporters.UnregisterBroken(req.Cell, out _);
                Vector3 creativeCenter = world.Center(req.Cell);
                world.Sounds?.Block(MDSM.Audio.SoundKind.Break, block, creativeCenter);
                world.Particles.Burst(block, creativeCenter);
                if (contents != null)
                    for (int i = 0; i < contents.SlotCount; i++)
                        if (!contents[i].IsEmpty) session.Items.TrySpawn(contents[i], creativeCenter, 0.35f);
            }
            return;
        }
        if (MiningRules.Seconds(block, held) < 0) return;

        Span<ItemId> loot = stackalloc ItemId[8];
        int lootCount = MiningRules.Drops(block, held, _dropRandom, loot, Blocks.Crop(block) && world.WinterCrop(req.Cell));
        if (GlassConstruction.Shape(block) && Items.Get(held.Item).Tool == ToolKind.GlassCutter)
        { loot[0] = GlassConstruction.Item(block, GlassConstruction.Color(world, req.Cell)); lootCount = 1; }
        if (block == StoneMaterials.Concrete && lootCount > 0) loot[0] = StoneMaterials.Drop(world, req.Cell);
        if (WoolMaterials.Block(block)) { loot[0] = WoolMaterials.Drop(world, req.Cell); lootCount = 1; }
        if (DesertFloraContent.IsFruiting(world, req.Cell) && lootCount < loot.Length) loot[lootCount++] = DesertFloraContent.Tuna;

        BlockContainer container = world.Containers.Get(req.Cell);
        int totalDrops = lootCount;
        if (container != null)
            for (int i = 0; i < container.SlotCount; i++)
                if (!container[i].IsEmpty) totalDrops++;
        if (!session.Items.CanSpawn(totalDrops)) return;

        world.Containers.Detach(req.Cell);
        bool removed = world.RemoveHarvestedBlock(req.Cell, session.Items, totalDrops);
        if (!removed) { world.Containers.Reattach(container); return; }
        Guid brokenTelePair = Guid.Empty;
        if (block == SubterraneanContent.TeleporterBlock)
            world.Teleporters.UnregisterBroken(req.Cell, out brokenTelePair);

        Vector3 center = world.Center(req.Cell);
        world.Sounds?.Block(MDSM.Audio.SoundKind.Break, block, center);
        world.Particles.Burst(block, center);
        if (block == SubterraneanContent.TeleporterBlock)
            session.Items.TrySpawn(new ItemStack(SubterraneanContent.TeleporterItem, 1, pairId: brokenTelePair), center, 0.35f);
        else
            for (int i = 0; i < lootCount; i++) session.Items.Spawn(loot[i], 1, center);
        if (container != null)
            for (int i = 0; i < container.SlotCount; i++)
                if (!container[i].IsEmpty) session.Items.TrySpawn(container[i], center, 0.35f);

        if (MiningRules.Wears(held)
            || (DepthHeatSystem.IsWoodTool(held.Item) && DepthHeatSystem.IsHeatedDepth(req.Cell.Y))
            || (GlassConstruction.Fragile(block) && Items.Get(held.Item).Tool == ToolKind.GlassCutter)
            || (block is BlockType.Leaves or BlockType.DeadBush && held.Item == Items.Shears))
        {
            peer.Inventory.WearSelectedAtDepth(req.Cell.Y);
            peer.InventoryDirty = true;
        }
    }

    private bool AnyPlayerOverlaps(GameSession session, Point3 cell, BoundingBox box)
    {
        var center = new WorldPosition(cell.X + 0.5, cell.Y + 0.5, cell.Z + 0.5);
        if (HorizontalDistanceSq(session.Player.AbsolutePosition, center) < 16.0 && World.Overlaps(session.Player.Bounds, box)) return true;
        foreach (var other in _peers.Values)
            if (other.Joined && other.Player != null && HorizontalDistanceSq(other.Player.AbsolutePosition, center) < 16.0 && World.Overlaps(other.Player.Bounds, box)) return true;
        return false;
    }

    private void HandleBlockPlace(GameSession session, RemotePlayerSession peer, BlockPlaceRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead) return;
        World world = session.World;
        if (!WithinReach(world, peer, req.Cell)) return;
        using var _ = world.TemporaryOrigin(peer.Player.AbsolutePosition);
        peer.Inventory.SelectedSlot = req.HotbarSlot;
        bool creative = peer.Player.Settings.GameMode == GameMode.Creative;
        if (creative && peer.Inventory.Selected.IsEmpty && !string.IsNullOrEmpty(req.ItemKey)
            && ContentKey.TryCreate(req.ItemKey, out ContentKey creativeKey)
            && RuntimeContent.TryItem(creativeKey, out var creativeItem))
            peer.Inventory.SetSlot(req.HotbarSlot, new ItemStack(creativeItem, 1));
        ItemStack held = peer.Inventory.Selected;
        if (held.IsEmpty) return;

        Vector3? hitPos = req.Normal.Y == 0
            ? world.LocalPosition(req.Cell) + new Vector3(0.5f, req.UpperHalf ? 0.75f : 0.25f, 0.5f)
            : null;
        var hit = new BlockHit(req.Cell, req.Normal, 1f, hitPos);
        Point3 dest = BlockPlacement.PlacementCell(world, hit);
        byte facing = (byte)(((int)MathF.Round(req.Yaw / MathHelper.PiOver2) + 4) % 4);
        Point3 support = new(-req.Normal.X, -req.Normal.Y, -req.Normal.Z);

        if (held.Item == Items.FlintAndSteel)
        {
            if (world.GetBlock(req.Cell.X, req.Cell.Y, req.Cell.Z) == TntContent.Block)
            {
                if (session.Tnt.TryPrimeBlock(req.Cell))
                {
                    if (!creative) peer.Inventory.WearSelectedAtDepth(req.Cell.Y);
                    peer.InventoryDirty = true;
                    BroadcastTnt(session);
                }
                return;
            }
            if (world.IsLoaded(hit.PlacementCell) && world.Fire.Ignite(hit.PlacementCell, support))
            {
                if (!creative) peer.Inventory.WearSelectedAtDepth(hit.PlacementCell.Y);
                peer.InventoryDirty = true;
            }
            return;
        }

        if (Items.Get(held.Item).Tool == ToolKind.Hoe)
        {
            if (world.Farming.Till(req.Cell, peer.Inventory, creative)) peer.InventoryDirty = true;
            return;
        }

        if (held.Item == Items.WheatSeeds || ((held.Item == Items.Carrot || held.Item == Items.Potato) && Blocks.Soil(world.GetBlock(req.Cell.X, req.Cell.Y, req.Cell.Z))))
        {
            if (world.Farming.Plant(req.Cell, peer.Inventory, creative)) peer.InventoryDirty = true;
            return;
        }

        if (held.Item == Items.Bucket || held.Item == Items.WaterBucket || held.Item == Items.LavaBucket)
        {
            if (HandleRemoteBucket(world, peer, hit, creative)) peer.InventoryDirty = true;
            return;
        }

        if (Items.TryGetBlock(held.Item, out BlockType special))
        {
            if (special == BlockType.Bed)
            {
                Point3 headCell = hit.PlacementCell + World.BedDirection(facing);
                if (world.IsLoaded(hit.PlacementCell)
                    && !AnyPlayerOverlaps(session, hit.PlacementCell, world.LocalBounds(hit.PlacementCell))
                    && !AnyPlayerOverlaps(session, headCell, world.LocalBounds(headCell))
                    && world.PlaceBed(hit.PlacementCell, facing, peer.Player.Bounds))
                {
                    if (!creative) peer.Inventory.ConsumeSelected();
                    peer.InventoryDirty = true;
                }
                return;
            }
            if (WildlifeContent.IsRug(special))
            {
                byte rugFacing = (byte)(((int)MathF.Round(req.Yaw / MathHelper.PiOver2) + 2) & 3);
                var (rw, rl) = World.RugDimensions(special);
                bool canPlace = true;
                for (int rv = 0; rv < rl && canPlace; rv++)
                for (int ru = 0; ru < rw && canPlace; ru++)
                {
                    Point3 ro = World.RugOffset(rugFacing, ru, rv);
                    Point3 rp = new(dest.X + ro.X, dest.Y, dest.Z + ro.Z);
                    if (!world.IsLoaded(rp) || AnyPlayerOverlaps(session, rp, new(world.LocalPosition(rp), world.LocalPosition(rp) + new Vector3(1, 1f / 16f, 1))))
                        canPlace = false;
                }
                if (canPlace && world.PlaceRug(dest, special, rugFacing, peer.Player.Bounds, support))
                {
                    if (!creative) peer.Inventory.ConsumeSelected();
                    peer.InventoryDirty = true;
                }
                return;
            }
            if (WoodContent.IsDoorLower(special) || WoodContent.IsFenceGate(special) || special == BlockType.Torch)
            {
                Point3 upperDoor = hit.PlacementCell + new Point3(0, 1, 0);
                if (world.IsLoaded(hit.PlacementCell)
                    && (special == BlockType.Torch
                        || (!AnyPlayerOverlaps(session, hit.PlacementCell, world.LocalBounds(hit.PlacementCell))
                            && (!WoodContent.IsDoorLower(special) || !AnyPlayerOverlaps(session, upperDoor, world.LocalBounds(upperDoor)))))
                    && world.PlaceStructure(hit.PlacementCell, special, facing, support, peer.Player.Bounds))
                {
                    if (!creative) peer.Inventory.ConsumeSelected();
                    peer.InventoryDirty = true;
                }
                return;
            }
        }

        if (!world.IsLoaded(dest)) return;
        var destBounds = world.LocalBounds(dest);
        if (Items.TryGetBlock(held.Item, out BlockType placeType) && Blocks.IsSolid(placeType))
        {
            if (AnyPlayerOverlaps(session, dest, destBounds)) return;
            if (placeType == GlassConstruction.Door && AnyPlayerOverlaps(session, dest + new Point3(0, 1, 0), world.LocalBounds(dest + new Point3(0, 1, 0))))
                return;
        }

        if (BlockPlacement.TryPlace(world, peer.Inventory, hit, peer.Player.Bounds, creative, req.Yaw))
            peer.InventoryDirty = true;
    }

    private static bool HandleRemoteBucket(World world, RemotePlayerSession peer, BlockHit hit, bool creative)
    {
        ItemStack held = peer.Inventory.Selected;
        Point3 cell;
        BlockType next;
        ItemId receive;
        if (held.Item == Items.Bucket)
        {
            BlockType b = world.GetBlock(hit.Cell.X, hit.Cell.Y, hit.Cell.Z);
            if (b is not (BlockType.WaterSource or BlockType.LavaSource)) return false;
            cell = hit.Cell;
            next = BlockType.Air;
            receive = b == BlockType.WaterSource ? Items.WaterBucket : Items.LavaBucket;
        }
        else
        {
            cell = hit.PlacementCell;
            if (!world.IsLoaded(cell)) return false;
            BlockType before = world.GetBlock(cell.X, cell.Y, cell.Z);
            if (before is BlockType.WaterSource or BlockType.LavaSource || (before != BlockType.Air && !Lava.Fluid(before) && !Blocks.Get(before).NeedsGrass))
                return false;
            next = held.Item == Items.WaterBucket ? BlockType.WaterSource : BlockType.LavaSource;
            receive = Items.Bucket;
        }
        if (creative) return world.SetBlock(cell.X, cell.Y, cell.Z, next);
        var copy = peer.Inventory.Clone();
        if (copy.Selected.Count == 1) copy.SetSlot(copy.SelectedSlot, new ItemStack(receive, 1));
        else { copy.ConsumeSelected(); if (!copy.Add(new ItemStack(receive, 1)).IsEmpty) return false; }
        if (!world.SetBlock(cell.X, cell.Y, cell.Z, next)) return false;
        for (int i = 0; i < Inventory.SlotCount; i++) peer.Inventory.SetSlot(i, copy[i]);
        return true;
    }

    private void HandleBlockUse(GameSession session, RemotePlayerSession peer, BlockUseRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead) return;
        World world = session.World;
        if (!WithinReach(world, peer, req.Cell)) return;
        using var _ = world.TemporaryOrigin(peer.Player.AbsolutePosition);
        if (WoodContent.IsFence(world.GetBlock(req.Cell.X, req.Cell.Y, req.Cell.Z))
            && session.Mobs.InteractFence(req.Cell, peer.Inventory, session.Items, peer.ConnectionId))
        { peer.InventoryDirty = true; return; }
        if (world.UseVase(req.Cell, peer.Inventory, peer.Player.Settings.GameMode == GameMode.Creative))
        { peer.InventoryDirty = true; return; }
        if (DesertFloraContent.TryHarvest(world, req.Cell, peer.Inventory, session.Items, peer.Player.Settings.GameMode == GameMode.Creative, _dropRandom))
        { peer.InventoryDirty = true; return; }
        if (world.Toggle(req.Cell)) return;
        if (world.ToggleGlass(req.Cell)) return;
        HouseholdElectrical.ToggleSwitch(world, req.Cell);
    }

    private void HandleSignEdit(GameSession session, RemotePlayerSession peer, SignEditRequestPacket req)
    {
        if (peer.Player == null || peer.Player.IsDead || !WithinReach(session.World, peer, req.Cell)) return;
        if (!WoodContent.IsSign(session.World.GetBlock(req.Cell.X, req.Cell.Y, req.Cell.Z))) return;
        if (!World.ValidSignText(req.Text)) return;
        session.World.EditSign(req.Cell, req.Text);
    }

    private void SendChunkSigns(World world, RemotePlayerSession peer, ChunkAddress chunk)
    {
        foreach (var pair in world.Signs)
        {
            if (string.IsNullOrEmpty(pair.Value)) continue;
            if (ChunkAddress.At(pair.Key.X, pair.Key.Z) == chunk)
                EnqueueControl(peer, MessageType.WorldState, MultiplayerCodec.EncodeSignSync(new SignSyncPacket(pair.Key, pair.Value)));
        }
    }

    private void SendTowerLights(World world, uint peerId)
    {
        world.Lighting.CopyTowerSources(_towerLampsScratch);
        byte[] bytes = MultiplayerCodec.EncodeTowerLights(new TowerLightsPacket(_towerLampsScratch.ToArray()));
        if (_peers.TryGetValue(peerId, out var peer)) EnqueueControl(peer, MessageType.WorldState, bytes);
        else _server.Send(peerId, MessageType.WorldState, bytes);
    }

    private void BroadcastTowerLights(World world)
    {
        if (_visuals.Count == 0) return;
        world.Lighting.CopyTowerSources(_towerLampsScratch);
        byte[] bytes = MultiplayerCodec.EncodeTowerLights(new TowerLightsPacket(_towerLampsScratch.ToArray()));
        foreach (var peer in _peers.Values)
            if (peer.Joined) EnqueueControl(peer, MessageType.WorldState, bytes);
    }
}
