using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.Audio;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Networking;

public sealed partial class MultiplayerClient
{
    private void HandleEvent(World localWorld, Inventory localInventory, GameSession session, NetworkEvent e)
    {
        switch (e.Kind)
        {
            case NetworkEventKind.Connected:
                LocalPeerId = e.ConnectionId;
                _client.Send(LocalPeerId, MessageType.InteractionRequest,
                    MultiplayerCodec.EncodeJoin(new PlayerJoinPacket(_playerId, _playerName, _playerColor)));
                break;
            case NetworkEventKind.Disconnected:
            case NetworkEventKind.Overflow:
                DisconnectedReason = string.IsNullOrEmpty(e.Detail) ? "Disconnected from server." : e.Detail;
                LocalPeerId = 0;
                ServerPeerId = 0;
                _remoteByPeer.Clear();
                _visuals.Clear();
                _subscribed.Clear();
                _reassembler.Clear();
                ClearWorldEntities();
                break;
            case NetworkEventKind.Message:
                HandleMessage(localWorld, localInventory, session, e.Packet);
                break;
        }
    }

    private void HandleMessage(World localWorld, Inventory localInventory, GameSession session, NetworkPacket packet)
    {
        ReadOnlySpan<byte> span = packet.Payload.Span;
        switch (packet.Type)
        {
            case MessageType.WorldState:
                if (span.Length == 0) return;
                switch ((WorldStateKind)span[0])
                {
                    case WorldStateKind.Snapshot:
                        if (MultiplayerCodec.TryDecodeWorldSnapshot(span, out var snap))
                        {
                            WorldSnapshot = snap;
                            if (snap.AssignedPeerId != 0) ServerPeerId = snap.AssignedPeerId;
                            ApplyClock(localWorld, snap.TimeOfDay, snap.WeatherActive, snap.WeatherX, snap.WeatherZ, snap.WeatherRadius, snap.GameMode, snap.Difficulty, snap.CurrentSeason);
                        }
                        break;
                    case WorldStateKind.ClockAndWeather:
                        if (MultiplayerCodec.TryDecodeWorldClock(span, out var clock))
                        {
                            LatestClock = clock;
                            ApplyClock(localWorld, clock.TimeOfDay, clock.WeatherActive, clock.WeatherX, clock.WeatherZ, clock.WeatherRadius, clock.GameMode, clock.Difficulty, clock.CurrentSeason);
                        }
                        break;
                    case WorldStateKind.PlayerCorrection:
                        if (MultiplayerCodec.TryDecodePlayerCorrection(span, out var correction))
                            PendingCorrection = correction;
                        break;
                    case WorldStateKind.BlockDelta:
                        if (MultiplayerCodec.TryDecodeBlockDelta(span, out var delta))
                        {
                            ReceivedBlockDeltas++;
                            ApplyRemoteBlockDelta(localWorld, session, delta, playEffects: true);
                        }
                        break;
                    case WorldStateKind.BlockDeltaBatch:
                        if (MultiplayerCodec.TryDecodeBlockDeltaBatch(span, out var batchDeltas))
                        {
                            bool playEffects = batchDeltas.Length <= 8;
                            for (int d = 0; d < batchDeltas.Length; d++)
                            {
                                ReceivedBlockDeltas++;
                                ApplyRemoteBlockDelta(localWorld, session, batchDeltas[d], playEffects);
                            }
                        }
                        break;
                    case WorldStateKind.InventorySync:
                        if (MultiplayerCodec.TryDecodeInventorySync(span, out var invSync))
                        {
                            ReceivedInventorySyncs++;
                            ApplyInventorySync(localInventory ?? session?.Inventory, session, invSync);
                        }
                        break;
                    case WorldStateKind.ContainerSync:
                        if (MultiplayerCodec.TryDecodeContainerSync(span, out var contSync))
                        {
                            ReceivedContainerSyncs++;
                            ApplyContainerSync(localWorld ?? session?.World, session, contSync);
                        }
                        break;
                    case WorldStateKind.ContainerClose:
                        if (MultiplayerCodec.TryDecodeContainerClose(span, out var contClose))
                        {
                            PendingContainerClose = contClose.Cell;
                            if (session?.ContainerCell == contClose.Cell) session.SetRemoteContainer(null);
                        }
                        break;
                    case WorldStateKind.PlayerVitals:
                        if (MultiplayerCodec.TryDecodePlayerVitals(span, out var vitals))
                            PendingVitals = vitals;
                        break;
                    case WorldStateKind.SleepState:
                        if (MultiplayerCodec.TryDecodeSleepState(span, out var sleep))
                            _pendingSleep = sleep;
                        break;
                    case WorldStateKind.SignSync:
                        if (MultiplayerCodec.TryDecodeSignSync(span, out var signSync))
                        {
                            World w = localWorld ?? session?.World;
                            if (w == null || !w.EditSign(signSync.Cell, signSync.Text))
                                _pendingSigns[signSync.Cell] = signSync.Text;
                            else
                                _pendingSigns.Remove(signSync.Cell);
                        }
                        break;
                    case WorldStateKind.ChatBroadcast:
                        if (MultiplayerCodec.TryDecodeChatBroadcast(span, out var chat))
                            _chatInbox.Enqueue((chat.Sender, chat.Text));
                        break;
                    case WorldStateKind.MachineStats:
                        if (MultiplayerCodec.TryDecodeMachineStats(span, out var mStats))
                            _machineStats[mStats.Cell] = mStats;
                        break;
                    case WorldStateKind.TowerLights:
                        if (MultiplayerCodec.TryDecodeTowerLights(span, out var towers))
                        {
                            _remoteTowerLamps = towers.ActiveLamps;
                            World tw = localWorld ?? session?.World;
                            if (tw?.IsRemote == true)
                            {
                                tw.Lighting.SyncRemoteTowers(_remoteTowerLamps);
                                _remoteTowerLampsDirty = false;
                            }
                            else _remoteTowerLampsDirty = true;
                        }
                        break;
                    case WorldStateKind.BoatStates:
                        if (MultiplayerCodec.TryDecodeBoatStates(span, out var boatSnapshots) && session != null)
                            session.Boats.SyncRemoteBoats(boatSnapshots, ServerPeerId != 0 ? ServerPeerId : LocalPeerId, session.Player);
                        break;
                    case WorldStateKind.TntStates:
                        if (MultiplayerCodec.TryDecodeTntStates(span, out var tntSnapshots) && session != null)
                            session.Tnt.SyncRemote(tntSnapshots);
                        break;
                }
                break;

            case MessageType.ChunkData:
                if (!MultiplayerCodec.TryDecodeChunkSlice(span, out var slice)) return;
                if (!_subscribed.Contains(slice.Address)) return;
                if (_reassembler.Accept(slice, out var completedAddr, out var storage))
                {
                    ReceivedChunks++;
                    if (localWorld?.IsRemote == true)
                    {
                        localWorld.ApplyRemoteChunk(completedAddr, storage);
                        FlushPendingDeltas(localWorld, session, completedAddr);
                        FlushPendingSigns(localWorld, completedAddr);
                    }
                }
                break;

            case MessageType.EntityLifecycle:
                if (span.Length == 0) return;
                switch ((EntityLifecycleKind)span[0])
                {
                    case EntityLifecycleKind.PlayerJoined:
                    case EntityLifecycleKind.PlayerLeft:
                        if (!MultiplayerCodec.TryDecodeEntityLifecycle(span, out var life)) return;
                        uint selfPeerId = ServerPeerId != 0 ? ServerPeerId : LocalPeerId;
                        if (life.Kind == EntityLifecycleKind.PlayerJoined && life.PeerId != selfPeerId)
                        {
                            if (_remoteByPeer.TryGetValue(life.PeerId, out var existing))
                            {
                                existing.Name = life.Name;
                                existing.ColorIndex = life.ColorIndex;
                                existing.ApplyState(life.Position, life.Yaw, life.Pitch, 0, PlayerPoseFlags.None, default, snap: true);
                            }
                            else
                            {
                                var visual = new RemotePlayerVisual(life.PeerId, life.PlayerId, life.Name, life.Position, life.Yaw, life.Pitch, life.ColorIndex);
                                _remoteByPeer[life.PeerId] = visual;
                                _visuals.Add(visual);
                                if (life.PeerId != 0 && session != null)
                                    _notices.Enqueue($"{visual.Name.ToUpperInvariant()} JOINED THE GAME");
                            }
                        }
                        else if (life.Kind == EntityLifecycleKind.PlayerLeft)
                        {
                            if (_remoteByPeer.Remove(life.PeerId, out var removed))
                            {
                                _visuals.Remove(removed);
                                _notices.Enqueue($"{removed.Name.ToUpperInvariant()} LEFT THE GAME");
                            }
                        }
                        break;
                    case EntityLifecycleKind.MobSpawned:
                        if (MultiplayerCodec.TryDecodeMobSpawn(span, out var mobSpawn))
                        {
                            bool hostile = MobDefinitions.IsHostile(mobSpawn.Species) || (mobSpawn.Flags & WorldEntityFlags.Hostile) != 0;
                            _worldEntityKinds[mobSpawn.EntityId] = hostile ? (byte)2 : (byte)1;
                            _mobSpecies[mobSpawn.EntityId] = mobSpawn.Species;
                            if (session != null)
                            {
                                if (hostile)
                                    session.Hostiles.UpsertRemote(mobSpawn.EntityId, mobSpawn.Species, mobSpawn.Position, mobSpawn.Yaw, 0,
                                        (mobSpawn.Flags & WorldEntityFlags.Walking) != 0, (mobSpawn.Flags & WorldEntityFlags.Hurt) != 0, mobSpawn.Health);
                                else
                                    session.Mobs.UpsertRemote(mobSpawn.EntityId, mobSpawn.Species, mobSpawn.Position, mobSpawn.Yaw, 0,
                                        (mobSpawn.Flags & WorldEntityFlags.Walking) != 0, (mobSpawn.Flags & WorldEntityFlags.Hurt) != 0,
                                        (mobSpawn.Flags & WorldEntityFlags.Sheared) != 0, (mobSpawn.Flags & WorldEntityFlags.Baby) != 0, mobSpawn.Health);
                            }
                        }
                        break;
                    case EntityLifecycleKind.DropSpawned:
                        if (MultiplayerCodec.TryDecodeDropSpawn(span, out var dropSpawn))
                        {
                            _worldEntityKinds[dropSpawn.EntityId] = 3;
                            _dropStacks[dropSpawn.EntityId] = dropSpawn.Stack;
                            session?.Items.UpsertRemote(dropSpawn.EntityId, dropSpawn.Stack, dropSpawn.Position, dropSpawn.Phase);
                        }
                        break;
                    case EntityLifecycleKind.ProjectileSpawned:
                        if (MultiplayerCodec.TryDecodeProjectileSpawn(span, out var projSpawn))
                        {
                            _worldEntityKinds[projSpawn.EntityId] = 4;
                            var vel = new Vector3(projSpawn.VelX, projSpawn.VelY, projSpawn.VelZ);
                            _projectileMeta[projSpawn.EntityId] = (projSpawn.Kind, projSpawn.Hostile, vel);
                            session?.Projectiles.UpsertRemote(projSpawn.EntityId, projSpawn.Kind, projSpawn.Position, vel, projSpawn.Hostile);
                        }
                        break;
                    case EntityLifecycleKind.FallingSpawned:
                        if (MultiplayerCodec.TryDecodeFallingSpawn(span, out var fallSpawn)
                            && ContentKey.TryCreate(fallSpawn.BlockKey, out ContentKey fbKey)
                            && RuntimeContent.TryBlock(fbKey, out BlockType fbType))
                        {
                            _worldEntityKinds[fallSpawn.EntityId] = 5;
                            _fallingBlocks[fallSpawn.EntityId] = fbType;
                            (localWorld ?? session?.World)?.Gravity.UpsertRemote(fallSpawn.EntityId, fbType,
                                (long)Math.Floor(fallSpawn.Position.X), fallSpawn.Position.Y, (long)Math.Floor(fallSpawn.Position.Z));
                        }
                        break;
                    case EntityLifecycleKind.EntityRemoved:
                        if (MultiplayerCodec.TryDecodeEntityRemoved(span, out uint removedId))
                        {
                            if (_worldEntityKinds.Remove(removedId, out byte kind))
                            {
                                _dropStacks.Remove(removedId);
                                _projectileMeta.Remove(removedId);
                                _mobSpecies.Remove(removedId);
                                _fallingBlocks.Remove(removedId);
                                _worldEntityLastTick.Remove(removedId);
                                if (session != null)
                                {
                                    if (kind == 1) session.Mobs.RemoveRemote(removedId);
                                    else if (kind == 2) session.Hostiles.RemoveRemote(removedId);
                                    else if (kind == 3) session.Items.RemoveRemote(removedId);
                                    else if (kind == 4) session.Projectiles.RemoveRemote(removedId);
                                    else if (kind == 5) session.World.Gravity.RemoveRemote(removedId);
                                }
                            }
                        }
                        break;
                }
                break;

            case MessageType.EntityState:
                if (span.Length == 44 && MultiplayerCodec.TryDecodeWorldEntityState(span, out var worldEnt))
                {
                    if (_worldEntityLastTick.TryGetValue(worldEnt.EntityId, out uint last) && worldEnt.Tick <= last && last != 0) return;
                    _worldEntityLastTick[worldEnt.EntityId] = worldEnt.Tick;
                    if (session != null && _worldEntityKinds.TryGetValue(worldEnt.EntityId, out byte kind))
                    {
                        if (kind == 1 && _mobSpecies.TryGetValue(worldEnt.EntityId, out var passiveSp))
                            session.Mobs.UpsertRemote(worldEnt.EntityId, passiveSp, worldEnt.Position, worldEnt.Yaw, worldEnt.WalkPhase,
                                (worldEnt.Flags & WorldEntityFlags.Walking) != 0, (worldEnt.Flags & WorldEntityFlags.Hurt) != 0,
                                (worldEnt.Flags & WorldEntityFlags.Sheared) != 0, (worldEnt.Flags & WorldEntityFlags.Baby) != 0, worldEnt.Health,
                                passiveSp == MobSpecies.DesertFox ? PassiveMob.DecodeFoxMouthItem(worldEnt.Count) : default,
                                (worldEnt.Flags & WorldEntityFlags.Discontent) != 0);
                        else if (kind == 2 && _mobSpecies.TryGetValue(worldEnt.EntityId, out var hostileSp))
                            session.Hostiles.UpsertRemote(worldEnt.EntityId, hostileSp, worldEnt.Position, worldEnt.Yaw, worldEnt.WalkPhase,
                                (worldEnt.Flags & WorldEntityFlags.Walking) != 0, (worldEnt.Flags & WorldEntityFlags.Hurt) != 0, worldEnt.Health);
                        else if (kind == 3 && _dropStacks.TryGetValue(worldEnt.EntityId, out var dropStack))
                        {
                            var updated = dropStack.WithCount(Math.Clamp((int)worldEnt.Count, 1, dropStack.Limit));
                            _dropStacks[worldEnt.EntityId] = updated;
                            session.Items.UpsertRemote(worldEnt.EntityId, updated, worldEnt.Position, worldEnt.WalkPhase);
                        }
                        else if (kind == 4 && _projectileMeta.TryGetValue(worldEnt.EntityId, out var meta))
                            session.Projectiles.UpsertRemote(worldEnt.EntityId, meta.Kind, worldEnt.Position, meta.Vel, meta.Hostile);
                        else if (kind == 5 && _fallingBlocks.TryGetValue(worldEnt.EntityId, out var fb))
                            session.World.Gravity.UpsertRemote(worldEnt.EntityId, fb,
                                (long)Math.Floor(worldEnt.Position.X), worldEnt.Position.Y, (long)Math.Floor(worldEnt.Position.Z));
                    }
                    return;
                }
                if (!MultiplayerCodec.TryDecodeEntityState(span, out var state) || state.PeerId == LocalPeerId) return;
                if (!_remoteByPeer.TryGetValue(state.PeerId, out var target)) return;
                if (state.Tick <= target.LastTick && target.LastTick != 0) return;
                target.LastTick = state.Tick;
                ItemId held = !string.IsNullOrEmpty(state.HeldItemKey) && ContentKey.TryCreate(state.HeldItemKey, out ContentKey heldKey) && RuntimeContent.TryItem(heldKey, out var item) ? item : default;
                target.ApplyState(state.Position, state.Yaw, state.Pitch, state.WalkPhase, state.Flags, held);
                break;
        }
    }

    private void ApplyRemoteBlockDelta(World localWorld, GameSession session, BlockDeltaPacket delta, bool playEffects)
    {
        if (localWorld?.IsRemote != true) return;
        if (!localWorld.IsLoaded(delta.Cell))
        {
            ChunkAddress chunk = ChunkAddress.At(delta.Cell.X, delta.Cell.Z);
            if (_subscribed.Contains(chunk))
            {
                if (!_pendingDeltas.TryGetValue(chunk, out var list))
                {
                    if (_pendingDeltas.Count >= 128) return;
                    list = new List<BlockDeltaPacket>(8);
                    _pendingDeltas[chunk] = list;
                }
                if (list.Count < 1024) list.Add(delta);
            }
            return;
        }
        BlockType before = localWorld.GetBlock(delta.Cell.X, delta.Cell.Y, delta.Cell.Z);
        if (!localWorld.ApplyRemoteBlockState(delta.Cell, delta.State) || session == null || !playEffects) return;
        BlockType after = localWorld.GetBlock(delta.Cell.X, delta.Cell.Y, delta.Cell.Z);
        Vector3 center = localWorld.Center(delta.Cell);
        if (before != after)
        {
            if (after == BlockType.Air && Blocks.IsRenderable(before))
            {
                localWorld.Sounds?.Block(SoundKind.Break, before, center);
                localWorld.Particles.Burst(before, center);
            }
            else if (before == BlockType.Air && Blocks.IsRenderable(after))
                localWorld.Sounds?.Block(SoundKind.Place, after, center);
        }
        else if (WoodContent.IsDoor(after) || WoodContent.IsFenceGate(after) || WoodenTrapdoors.Is(after) || after == GlassConstruction.Door || after == GlassConstruction.Trapdoor)
        {
            bool open = localWorld.Structure(delta.Cell).Open;
            bool isGlassDoor = after == GlassConstruction.Door || after == GlassConstruction.Trapdoor;
            SoundKind kind = WoodContent.IsFenceGate(after) ? (open ? SoundKind.GateOpen : SoundKind.GateClose)
                : isGlassDoor ? (open ? SoundKind.GlassDoorOpen : SoundKind.GlassDoorClose)
                : (open ? SoundKind.DoorOpen : SoundKind.DoorClose);
            localWorld.Sounds?.At(kind, center);
        }
    }

    private void FlushPendingDeltas(World world, GameSession session, ChunkAddress chunk)
    {
        if (!_pendingDeltas.Remove(chunk, out var list)) return;
        for (int i = 0; i < list.Count; i++)
            ApplyRemoteBlockDelta(world, session, list[i], playEffects: false);
    }

    private void PruneChunkMetadata(ChunkAddress chunk)
    {
        if (_pendingSigns.Count > 0)
        {
            List<Point3> remove = null;
            foreach (var key in _pendingSigns.Keys)
                if (ChunkAddress.At(key.X, key.Z) == chunk) (remove ??= new()).Add(key);
            if (remove != null) foreach (var cell in remove) _pendingSigns.Remove(cell);
        }
        if (_machineStats.Count > 0)
        {
            List<Point3> remove = null;
            foreach (var key in _machineStats.Keys)
                if (ChunkAddress.At(key.X, key.Z) == chunk) (remove ??= new()).Add(key);
            if (remove != null) foreach (var cell in remove) _machineStats.Remove(cell);
        }
    }

    private void FlushPendingSigns(World world, ChunkAddress chunk)
    {
        if (_pendingSigns.Count == 0) return;
        List<Point3> applied = null;
        foreach (var pair in _pendingSigns)
        {
            if (ChunkAddress.At(pair.Key.X, pair.Key.Z) != chunk) continue;
            if (world.EditSign(pair.Key, pair.Value))
            {
                applied ??= new();
                applied.Add(pair.Key);
            }
        }
        if (applied != null) foreach (var cell in applied) _pendingSigns.Remove(cell);
    }

    private void ApplyInventorySync(Inventory inv, GameSession session, InventorySyncPacket sync)
    {
        if (inv == null) return;
        for (int i = 0; i < sync.Slots.Length; i++)
            inv.SetSlot(sync.StartSlot + i, sync.Slots[i]);
        if (!sync.HasExtras) return;
        if (sync.HasArmorAndCursor)
        {
            if (sync.ForceSelectedSlot)
                inv.SelectedSlot = sync.SelectedSlot;
            if (sync.Armor != null)
                for (int a = 0; a < Math.Min(Inventory.EquipmentSlotCount, sync.Armor.Length); a++)
                    inv.SetEquipment(a, sync.Armor[a]);
            session?.InventoryInteraction.SetCursor(sync.Cursor);
        }
        if (sync.HasCrafting && session != null)
        {
            session.SetRemoteCrafting(sync.CraftWidth, (CraftingStation)sync.CraftStation);
            if (sync.CraftingSlots != null)
                for (int c = 0; c < Math.Min(session.Crafting.SlotCount, sync.CraftingSlots.Length); c++)
                    session.Crafting.SetSlot(c, sync.CraftingSlots[c]);
        }
        if (sync.HasArmorAndCursor)
        {
            int total = sync.Cursor.Count;
            for (int i = 0; i < Inventory.SlotCount; i++) total += inv[i].Count;
            if (_lastInventoryTotal >= 0 && total > _lastInventoryTotal && session?.ActiveContainer == null && sync.Cursor.IsEmpty)
                PendingPickupSound = true;
            _lastInventoryTotal = total;
        }
    }

    private void ApplyContainerSync(World world, GameSession session, ContainerSyncPacket sync)
    {
        if (world == null) return;
        if (ContentKey.TryCreate(sync.BlockKey, out ContentKey blockKey) && RuntimeContent.TryBlock(blockKey, out BlockType block) && world.IsLoaded(sync.Cell) && world.GetBlock(sync.Cell.X, sync.Cell.Y, sync.Cell.Z) != block)
            world.ApplyRemoteBlockState(sync.Cell, new RegisteredBlockState(blockKey));
        BlockContainer container = world.Containers.View(sync.Cell) ?? world.Containers.Get(sync.Cell);
        if (container == null) return;
        for (int i = 0; i < sync.Slots.Length && sync.StartSlot + i < container.SlotCount; i++)
            container.SetSlot(sync.StartSlot + i, sync.Slots[i]);
        container.ApplyRemoteTimers(sync.Progress, sync.Burn, sync.BurnTotal, sync.SelectedRecipe, sync.EnergyWh);
        if (sync.OpenWindow)
        {
            session?.SetRemoteContainer(sync.Cell);
            PendingContainerOpen = sync.Cell;
        }
    }

    private static void ApplyClock(World world, double timeOfDay, bool weatherActive, double weatherX, double weatherZ, float weatherRadius, GameMode mode, Difficulty difficulty, Season season)
    {
        if (world == null) return;
        world.Time.Restore(timeOfDay);
        world.SavedGameMode = mode;
        world.SavedDifficulty = difficulty;
        world.Seasons.ApplyRemote(season);
        var current = world.Weather.Capture();
        double remaining = weatherActive ? Math.Max(current.Remaining, 30.0) : 0;
        float lx = world.IsInfinite ? (float)(weatherX - world.OriginX) : (float)weatherX;
        float lz = world.IsInfinite ? (float)(weatherZ - world.OriginZ) : (float)weatherZ;
        world.Weather.Restore(current with { Remaining = remaining, X = lx, Z = lz, Radius = weatherRadius });
        if (world.IsInfinite) world.Weather.RestoreCenter(new WorldPosition(weatherX, 0, weatherZ));
    }
}
