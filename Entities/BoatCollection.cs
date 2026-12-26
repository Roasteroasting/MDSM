using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using MDSM.Audio;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Entities;

public sealed class BoatCollection
{
    public const int Maximum = 128;
    private readonly World _world;
    private readonly List<Boat> _boats = new();
    private readonly HashSet<uint> _syncIds = new();
    private uint _nextNetworkId = 1;

    private static readonly Vector3[] DismountOffsets =
    {
        new(0, Boat.Height + 0.05f, 0),
        new(1.1f, 0.1f, 0),
        new(-1.1f, 0.1f, 0),
        new(0, 0.1f, 1.1f),
        new(0, 0.1f, -1.1f),
        new(1.1f, 1.05f, 0),
        new(-1.1f, 1.05f, 0),
        new(0, 1.05f, 1.1f),
        new(0, 1.05f, -1.1f)
    };

    public IReadOnlyList<Boat> Entities => _boats;
    public Boat RidingBoat { get; private set; }

    public BoatCollection(World world, BoatState[] saved = null)
    {
        _world = world;
        if (saved == null) return;
        foreach (var state in saved)
        {
            if (_boats.Count >= Maximum) break;
            if (!float.IsFinite(state.Position.X) || !float.IsFinite(state.Position.Y) || !float.IsFinite(state.Position.Z)) continue;
            var boat = new Boat(_world, state.Position, state.Yaw, state.DamageTaken) { NetworkId = _nextNetworkId++ };
            _boats.Add(boat);
        }
    }

    public BoatState[] Capture()
    {
        var result = new BoatState[_boats.Count];
        for (int i = 0; i < result.Length; i++) result[i] = _boats[i].CaptureState();
        return result;
    }

    internal LocatedBoat[] CaptureChunk(ChunkAddress a)
    {
        if (_boats.Count == 0) return Array.Empty<LocatedBoat>();
        List<LocatedBoat> list = null;
        for (int i = 0; i < _boats.Count; i++)
        {
            var b = _boats[i];
            if (b.Broken || !ChunkGameplay.Owns(a, b.AbsolutePosition)) continue;
            (list ??= new()).Add(new LocatedBoat(b.CaptureState() with { Position = Vector3.Zero }, b.AbsolutePosition));
        }
        return list == null ? Array.Empty<LocatedBoat>() : list.ToArray();
    }

    internal void AttachChunk(LocatedBoat[] states)
    {
        if (states == null) return;
        foreach (var s in states)
        {
            if (_boats.Count >= Maximum) break;
            bool duplicate = false;
            for (int i = 0; i < _boats.Count; i++)
            {
                if (!_boats[i].HasAnyRider) continue;
                var a = _boats[i].AbsolutePosition;
                double dx = a.X - s.Position.X, dy = a.Y - s.Position.Y, dz = a.Z - s.Position.Z;
                if (dx * dx + dy * dy + dz * dz <= 0.15 * 0.15) { duplicate = true; break; }
            }
            if (duplicate) continue;
            using var _ = _world.TemporaryOrigin(s.Position);
            var boat = new Boat(_world, _world.LocalPosition(s.Position), s.State.Yaw, s.State.DamageTaken) { NetworkId = _nextNetworkId++ };
            boat.SetAbsolute(s.Position);
            _boats.Add(boat);
        }
    }

    internal void DetachChunk(ChunkAddress a)
    {
        for (int i = _boats.Count - 1; i >= 0; i--)
        {
            var boat = _boats[i];
            if (boat.HasAnyRider || !ChunkGameplay.Owns(a, boat.AbsolutePosition)) continue;
            _boats.RemoveAt(i);
        }
    }

    public Boat Raycast(Vector3 origin, Vector3 direction, float reach = BlockRaycaster.Reach, Boat ignore = null)
    {
        if (!float.IsFinite(reach) || reach < 0 || direction.LengthSquared() < 0.000001f) return null;
        direction.Normalize();
        float limit = BlockRaycaster.Cast(_world, origin, direction, reach, solidOnly: true)?.Distance ?? reach + 0.0001f;
        var ray = new Ray(origin, direction);
        Boat selected = null;
        for (int i = 0; i < _boats.Count; i++)
        {
            var boat = _boats[i];
            if (boat.Broken || boat == ignore) continue;
            float? dist = ray.Intersects(boat.Bounds);
            if (!dist.HasValue || dist.Value > reach || dist.Value >= limit - 0.00001f) continue;
            limit = dist.Value;
            selected = boat;
        }
        return selected;
    }

    public Boat FindByNetworkId(uint networkId)
    {
        for (int i = 0; i < _boats.Count; i++)
            if (_boats[i].NetworkId == networkId) return _boats[i];
        return null;
    }

    public Boat FindByRiderPeer(uint peerId)
    {
        if (peerId == 0) return null;
        for (int i = 0; i < _boats.Count; i++)
            if (_boats[i].RiderPeerId == peerId) return _boats[i];
        return null;
    }

    public bool TryPlace(Inventory inventory, Vector3 origin, Vector3 direction, float yaw, bool creative, out Boat spawned)
    {
        spawned = null;
        if (_boats.Count >= Maximum) return false;
        BlockHit? hit = BlockRaycaster.Cast(_world, origin, direction, includeFluids: true);
        if (hit is not BlockHit target) return false;
        BlockType hitBlock = _world.GetBlock(target.Cell.X, target.Cell.Y, target.Cell.Z);
        Vector3 localCell = _world.LocalPosition(new WorldPosition(target.Cell.X + 0.5, target.Cell.Y, target.Cell.Z + 0.5));
        Vector3 pos;
        if (Water.IsWater(hitBlock))
        {
            pos = new Vector3(localCell.X, target.Cell.Y + Water.Height(hitBlock) - 0.1f, localCell.Z);
            if (_world.IntersectsSolid(Boat.BoundsAt(pos)))
                pos.Y = target.Cell.Y + Water.Height(hitBlock) + 0.02f;
        }
        else if (target.HasPlacementFace && target.Normal.Y > 0)
        {
            pos = new Vector3(localCell.X, target.Cell.Y + 1.0f, localCell.Z);
        }
        else return false;

        if (_world.IntersectsSolid(Boat.BoundsAt(pos))) return false;
        for (int i = 0; i < _boats.Count; i++)
            if (World.Overlaps(_boats[i].Bounds, Boat.BoundsAt(pos))) return false;

        var boat = new Boat(_world, pos, yaw) { NetworkId = _nextNetworkId++ };
        _boats.Add(boat);
        spawned = boat;
        if (!creative && inventory != null) inventory.ConsumeSelected();
        _world.Sounds?.Block(SoundKind.Place, BlockType.WoodenPlanks, pos);
        return true;
    }

    public bool TryInteract(Player player, Vector3 origin, Vector3 direction)
    {
        Boat target = Raycast(origin, direction);
        if (target == null) return false;
        if (RidingBoat == target)
        {
            DismountLocal(player);
            return true;
        }
        if (target.HasAnyRider || player.Flying || player.IsDead) return false;
        if (RidingBoat != null) DismountLocal(player);
        MountLocal(player, target);
        return true;
    }

    public void MountLocal(Player player, Boat boat)
    {
        if (boat == null || boat.Broken || boat.HasAnyRider) return;
        RidingBoat = boat;
        boat.HasLocalRider = true;
        player.InBoat = true;
        player.SetBoatPose(_world, boat.SeatPosition);
    }

    public void DismountLocal(Player player)
    {
        if (RidingBoat == null)
        {
            player.InBoat = false;
            return;
        }
        Boat boat = RidingBoat;
        RidingBoat = null;
        boat.HasLocalRider = false;
        player.InBoat = false;
        Vector3 exit = FindSafeDismount(_world, boat);
        player.Teleport(exit);
    }

    internal bool TryToggleRemoteRider(uint peerId, Player peerPlayer, Boat target)
    {
        if (target == null || target.Broken || peerId == 0) return false;
        if (target.RiderPeerId == peerId)
        {
            DismountRemote(peerId, peerPlayer);
            return true;
        }
        if (target.HasAnyRider || peerPlayer.Flying || peerPlayer.IsDead) return false;
        DismountRemote(peerId, peerPlayer);
        target.RiderPeerId = peerId;
        peerPlayer.InBoat = true;
        peerPlayer.SetBoatPose(_world, target.SeatPosition);
        return true;
    }

    internal void DismountRemote(uint peerId, Player peerPlayer)
    {
        Boat current = FindByRiderPeer(peerId);
        if (current != null)
        {
            current.RiderPeerId = 0;
            if (peerPlayer != null)
            {
                using var originScope = _world.TemporaryOrigin(current.AbsolutePosition);
                peerPlayer.InBoat = false;
                Vector3 safe = FindSafeDismount(_world, current);
                WorldPosition abs = _world.AbsolutePosition(safe);
                if (!abs.Valid || !double.IsFinite(abs.X) || !double.IsFinite(abs.Y) || !double.IsFinite(abs.Z))
                    abs = new WorldPosition(current.AbsolutePosition.X, Math.Clamp(current.AbsolutePosition.Y + Boat.Height + 0.1, 0, World.Height + 14), current.AbsolutePosition.Z);
                peerPlayer.SetAbsolute(abs);
            }
        }
        else if (peerPlayer != null)
        {
            peerPlayer.InBoat = false;
        }
    }

    public bool TryHit(Boat target, DroppedItems drops, ItemStack tool, bool creative, Player localPlayer = null)
    {
        if (target == null || target.Broken) return false;
        int attack = Items.Get(tool.Item).AttackDamage;
        float damage = attack > 1 ? 25f : 15f;
        target.Hit(damage, creative);
        if (target.Broken)
        {
            RemoveBroken(target, drops, creative, localPlayer);
            return true;
        }
        _world.Sounds?.Block(SoundKind.Hit, BlockType.WoodenPlanks, target.Position);
        return true;
    }

    public bool BlastDestroy(Boat target, DroppedItems drops, Player localPlayer = null)
    {
        if (target == null || target.Broken) return false;
        target.Hit(Boat.BreakDamageThreshold + 1f, false);
        if (target.Broken)
        {
            RemoveBroken(target, drops, false, localPlayer);
            return true;
        }
        return false;
    }

    internal Action<uint> OnRemoteBoatBroken;

    public int RemoveAll(Player localPlayer = null)
    {
        int count = _boats.Count;
        if (count == 0) return 0;
        if (RidingBoat != null && localPlayer != null) DismountLocal(localPlayer);
        for (int i = 0; i < _boats.Count; i++)
        {
            uint rider = _boats[i].RiderPeerId;
            _boats[i].RiderPeerId = 0;
            _boats[i].HasLocalRider = false;
            if (rider != 0) OnRemoteBoatBroken?.Invoke(rider);
        }
        RidingBoat = null;
        _boats.Clear();
        return count;
    }

    public void Update(float dt, Player localPlayer, Vector3 localMovement, bool localCrouch, DroppedItems drops, bool creative,
        Func<uint, (Player Player, Vector3 Movement, bool Crouch)> remoteRiders = null)
    {
        if (!float.IsFinite(dt) || dt <= 0) return;

        if (RidingBoat != null && (localCrouch || localPlayer.IsDead || localPlayer.Flying || RidingBoat.Broken))
            DismountLocal(localPlayer);

        for (int i = _boats.Count - 1; i >= 0; i--)
        {
            Boat boat = _boats[i];
            if (boat.Broken)
            {
                RemoveBroken(boat, drops, creative, localPlayer);
                continue;
            }

            using var originScope = _world.TemporaryOrigin(boat.AbsolutePosition);
            Vector3 move = Vector3.Zero;
            bool hasRider = false;
            Player remotePlayer = null;
            if (boat.HasLocalRider && boat == RidingBoat)
            {
                move = localMovement;
                hasRider = true;
            }
            else if (boat.RiderPeerId != 0 && remoteRiders != null)
            {
                var remote = remoteRiders(boat.RiderPeerId);
                remotePlayer = remote.Player;
                if (remotePlayer == null || remotePlayer.IsDead || remotePlayer.Flying || remote.Crouch)
                {
                    DismountRemote(boat.RiderPeerId, remotePlayer);
                }
                else
                {
                    move = remote.Movement;
                    hasRider = true;
                }
            }

            if (!hasRider && localPlayer != null && !localPlayer.IsDead && !localPlayer.InBoat && World.Overlaps(localPlayer.Bounds, boat.Bounds))
            {
                Vector3 away = boat.Position - localPlayer.Position;
                away.Y = 0;
                float lenSq = away.LengthSquared();
                if (lenSq > 0.0001f)
                {
                    away /= MathF.Sqrt(lenSq);
                    boat.Nudge(away * (1.8f * dt));
                }
            }

            boat.Update(_world, dt, move, hasRider);
            if (boat.Broken)
            {
                if (boat.RiderPeerId != 0 && remotePlayer != null) DismountRemote(boat.RiderPeerId, remotePlayer);
                RemoveBroken(boat, drops, creative && !boat.Crashed, localPlayer);
                continue;
            }

            if (boat.HasLocalRider && boat == RidingBoat)
            {
                localPlayer.SetBoatPose(_world, boat.SeatPosition);
                localPlayer.Breath.Update(localPlayer, _world, dt);
                localPlayer.TickInvulnerability(dt);
            }
            else if (boat.RiderPeerId != 0 && remotePlayer != null)
            {
                remotePlayer.SetBoatPose(_world, boat.SeatPosition);
            }
        }
    }

    internal void ClearRemoteRide(Player localPlayer)
    {
        if (RidingBoat != null) RidingBoat.HasLocalRider = false;
        RidingBoat = null;
        if (localPlayer != null) localPlayer.InBoat = false;
    }

    internal void SyncRemoteBoats(ReadOnlySpan<RemoteBoatSnapshot> snapshots, uint localPeerId, Player localPlayer)
    {
        RidingBoat = null;
        if (localPlayer != null) localPlayer.InBoat = false;
        _syncIds.Clear();
        for (int i = 0; i < snapshots.Length; i++)
        {
            var s = snapshots[i];
            _syncIds.Add(s.NetworkId);
            Boat boat = FindByNetworkId(s.NetworkId);
            if (boat == null)
            {
                boat = new Boat(_world, _world.LocalPosition(s.Position), s.Yaw, s.DamageTaken) { NetworkId = s.NetworkId };
                boat.SetAbsolute(s.Position);
                _boats.Add(boat);
                boat.ApplyRemoteState(_world, s.Position, s.Yaw, s.DamageTaken, s.HurtTime, s.RiderPeerId, snap: true);
            }
            else
            {
                boat.ApplyRemoteState(_world, s.Position, s.Yaw, s.DamageTaken, s.HurtTime, s.RiderPeerId);
            }
            if (localPeerId != 0 && s.RiderPeerId == localPeerId)
            {
                RidingBoat = boat;
                boat.HasLocalRider = true;
                if (localPlayer != null)
                {
                    localPlayer.InBoat = true;
                    localPlayer.SetBoatPose(_world, boat.SeatPosition);
                }
            }
            else
            {
                boat.HasLocalRider = false;
            }
        }
        for (int i = _boats.Count - 1; i >= 0; i--)
            if (!_syncIds.Contains(_boats[i].NetworkId)) _boats.RemoveAt(i);
    }

    internal void TickRemoteInterpolation(float dt, Player localPlayer)
    {
        for (int i = 0; i < _boats.Count; i++)
        {
            _boats[i].InterpolateRemote(dt);
            if (_boats[i] == RidingBoat && localPlayer != null)
                localPlayer.SetBoatPose(_world, _boats[i].SeatPosition);
        }
    }

    private void RemoveBroken(Boat boat, DroppedItems drops, bool suppressDrops, Player localPlayer)
    {
        if (boat == RidingBoat && localPlayer != null)
            DismountLocal(localPlayer);
        else
            boat.HasLocalRider = false;
        uint brokenRider = boat.RiderPeerId;
        boat.RiderPeerId = 0;
        if (brokenRider != 0) OnRemoteBoatBroken?.Invoke(brokenRider);

        Vector3 center = boat.Position + new Vector3(0, 0.3f, 0);
        _world.Sounds?.Block(SoundKind.Break, BlockType.WoodenPlanks, center);
        _world.Particles.Burst(BlockType.WoodenPlanks, center);
        if (!suppressDrops && drops != null)
        {
            if (boat.Crashed)
            {
                // Classic Beta 1.7.3 high-speed crash: 3 wooden planks + 2 sticks.
                ItemId planks = Items.FromBlock(BlockType.WoodenPlanks);
                for (int p = 0; p < 3; p++) drops.TrySpawn(new(planks, 1), center, 0.25f);
                for (int s = 0; s < 2; s++) drops.TrySpawn(new(Items.Stick, 1), center, 0.25f);
            }
            else
            {
                drops.TrySpawn(new(BoatContent.WoodenBoat, 1), center, 0.25f);
            }
        }
        _boats.Remove(boat);
    }

    internal static Vector3 FindSafeDismount(World world, Boat boat)
    {
        Vector3 basePos = boat.Position;
        // Prefer stepping up cleanly onto the boat top or an adjacent dry bank.
        for (int i = 0; i < DismountOffsets.Length; i++)
        {
            Vector3 c = basePos + DismountOffsets[i];
            if (c.X < world.LocalMinX + Player.HalfWidth || c.X > world.LocalMaxX - Player.HalfWidth
                || c.Z < world.LocalMinZ + Player.HalfWidth || c.Z > world.LocalMaxZ - Player.HalfWidth
                || c.Y < 0 || c.Y > World.Height + 14) continue;
            var box = new BoundingBox(c + new Vector3(-Player.HalfWidth, 0, -Player.HalfWidth), c + new Vector3(Player.HalfWidth, Player.BodyHeight, Player.HalfWidth));
            if (!world.IntersectsSolid(box)) return c;
        }
        return new Vector3(
            Math.Clamp(basePos.X, world.LocalMinX + Player.HalfWidth, world.LocalMaxX - Player.HalfWidth),
            Math.Clamp(basePos.Y + Boat.Height + 0.1f, 0, World.Height + 14),
            Math.Clamp(basePos.Z, world.LocalMinZ + Player.HalfWidth, world.LocalMaxZ - Player.HalfWidth));
    }
}

public readonly record struct RemoteBoatSnapshot(uint NetworkId, WorldPosition Position, float Yaw, float DamageTaken, float HurtTime, uint RiderPeerId);
