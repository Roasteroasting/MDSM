using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.Gameplay;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Entities;

public sealed partial class HostilePopulation
{
    public bool Suitable(MobSpecies species, Vector3 feet, Vector3 player)
        => Reject(species, feet, player) == SpawnRejection.None;

    private SpawnRejection Reject(MobSpecies species, Vector3 feet, Vector3 player)
    {
        if (feet.Y < _world.MinY + 1 || feet.Y + MobDefinitions.Get(species).Height > _world.MaxY || feet.X < _world.LocalMinX + 2 || feet.Z < _world.LocalMinZ + 2 || feet.X >= _world.LocalMaxX - 2 || feet.Z >= _world.LocalMaxZ - 2) return SpawnRejection.OutsideWorld;
        float distance = Vector3.DistanceSquared(feet, player);
        if (distance < MinimumSpawnDistance * MinimumSpawnDistance || distance > SpawnRadius * SpawnRadius) return SpawnRejection.Distance;
        if (!_world.IsSolid((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Y) - 1, (int)MathF.Floor(feet.Z))) return SpawnRejection.NoFloor;
        var bounds = PassiveMob.BoundsAt(species, feet);
        if (_world.IntersectsSolid(bounds)) return SpawnRejection.Blocked;
        if (Water.Intersects(_world, bounds) || Lava.Intersects(_world, bounds)) return SpawnRejection.Fluid;
        Point3 cell = _world.GlobalCell(feet);
        if (!_world.Lighting.TryPacked(cell, out byte packed)) return SpawnRejection.Torch;
        int skyLight = packed >> 4;
        int blockLight = packed & 15;
        int sunlight = _world.Time.SunlightLevel;
        int effective = Math.Max(blockLight, Math.Max(0, skyLight - (BlockLighting.Maximum - sunlight)));
        if (effective != 0) return SpawnRejection.Torch;
        if (sunlight > 0 && (skyLight != 0 || !HasDaytimeCaveOrIndoorCover(cell))) return SpawnRejection.Torch;
        if (sunlight > 0 && MobDefinitions.Get(species).Height > 1f && cell.Y + 1 < _world.MaxY)
        {
            if (!_world.Lighting.TryPacked(new(cell.X, cell.Y + 1, cell.Z), out byte headPacked) || (headPacked >> 4) != 0)
                return SpawnRejection.Torch;
        }
        return SpawnRejection.None;
    }

    internal static bool IsTrueRoofBlock(BlockType block) =>
        Blocks.IsOpaque(block) && !WoodContent.IsLog(block) && !WoodContent.IsLeaves(block);

    private bool IsWallCell(long x, int y, long z)
    {
        if (_world.IsInfinite && !_world.IsLoaded(new(x, y, z))) return false;
        return IsTrueRoofBlock(_world.GetBlock(x, y, z)) && (y + 1 >= _world.MaxY || IsTrueRoofBlock(_world.GetBlock(x, y + 1, z)));
    }

    internal static bool HasTrueRoofAbove(World world, long x, int fromY, long z)
    {
        if (fromY < 0)
        {
            for (int y = fromY; y < 0; y++)
            {
                if (!world.IsLoaded(new Point3(x, y, z))) break;
                if (IsTrueRoofBlock(world.GetBlock(x, y, z))) return true;
            }
        }
        if (world.TryGetChunkAt(x, z, out var chunk))
        {
            int lx = Coordinates.Mod16(x);
            int lz = Coordinates.Mod16(z);
            int topSolid = chunk.SurfaceY(lx, lz);
            if (topSolid >= fromY)
            {
                int colOffset = lz * Chunk.Size + lx;
                for (int y = Math.Max(0, fromY); y <= topSolid; y++)
                    if (IsTrueRoofBlock(chunk.GetLinear(y * 256 + colOffset)))
                        return true;
            }
            return false;
        }
        if (fromY < 0 && world.IsInfinite && world.Heightmaps != null)
        {
            var hm = world.Heightmaps.GetOrCompute(ChunkAddress.At(x, z), world.ChunkLifecycle?.Generator as BetaDensityGenerator);
            return hm.OccluderY(Coordinates.Mod16(x), Coordinates.Mod16(z)) >= 0;
        }
        return false;
    }

    private bool HasTrueRoofAbove(long x, int fromY, long z) => HasTrueRoofAbove(_world, x, fromY, z);

    private bool HasDaytimeCaveOrIndoorCover(Point3 cell)
    {
        if (!HasTrueRoofAbove(cell.X, cell.Y + 1, cell.Z)) return false;
        for (int dir = 0; dir < 4; dir++)
        {
            var (dx, dz) = dir switch
            {
                0 => (1, 0),
                1 => (-1, 0),
                2 => (0, 1),
                _ => (0, -1)
            };
            for (int step = 1; step <= 3; step++)
            {
                long nx = cell.X + dx * step, nz = cell.Z + dz * step;
                if (IsWallCell(nx, cell.Y, nz)) break;
                if (!HasTrueRoofAbove(nx, cell.Y + 1, nz)) return false;
            }
        }
        for (int dir = 0; dir < 4; dir++)
        {
            var (dx, dz) = dir switch
            {
                0 => (1, 1),
                1 => (1, -1),
                2 => (-1, 1),
                _ => (-1, -1)
            };
            for (int step = 1; step <= 2; step++)
            {
                long px = cell.X + dx * (step - 1), pz = cell.Z + dz * (step - 1);
                if (IsWallCell(px + dx, cell.Y, pz) && IsWallCell(px, cell.Y, pz + dz)) break;
                long nx = px + dx, nz = pz + dz;
                if (IsWallCell(nx, cell.Y, nz)) break;
                if (!HasTrueRoofAbove(nx, cell.Y + 1, nz)) return false;
            }
        }
        return true;
    }

    private void TrySpawnHostile(Player player, PassiveMobPopulation passive, IReadOnlyList<Player> extraPlayers)
    {
        _spawn = MinimumSpawnSeconds + _random.NextDouble() * (MaximumSpawnSeconds - MinimumSpawnSeconds);
        Player spawnCenter = player;
        if (extraPlayers is { Count: > 0 })
        {
            int total = 1 + extraPlayers.Count;
            int idx = (_spawnPlayerIndex++) % total;
            if (idx > 0 && extraPlayers[idx - 1] != null && !extraPlayers[idx - 1].IsDead) spawnCenter = extraPlayers[idx - 1];
        }
        using var spawnScope = _world.TemporaryOrigin(spawnCenter.AbsolutePosition);
        Array.Clear(_rejections); int floorChecks = 0, spawned = 0;
        int zombieCount = 0, skeletonCount = 0, spiderCount = 0;
        for (int i = 0; i < _mobs.Count; i++)
        {
            switch (_mobs[i].Species)
            {
                case MobSpecies.Zombie: zombieCount++; break;
                case MobSpecies.Skeleton: skeletonCount++; break;
                case MobSpecies.Spider: spiderCount++; break;
            }
        }
        int minCount = Math.Min(zombieCount, Math.Min(skeletonCount, spiderCount));
        Span<MobSpecies> preferred = stackalloc MobSpecies[3];
        int preferredCount = 0;
        if (zombieCount <= minCount + 1) preferred[preferredCount++] = MobSpecies.Zombie;
        if (skeletonCount <= minCount + 1) preferred[preferredCount++] = MobSpecies.Skeleton;
        if (spiderCount <= minCount + 1) preferred[preferredCount++] = MobSpecies.Spider;
        MobSpecies primarySpecies = preferred[_random.Next(preferredCount)];
        int fallbackStart = MaximumSpawnAttempts / 2;
        for (int attempt = 0; attempt < MaximumSpawnAttempts; attempt++)
        {
            LastSpawnAttempts++;
            MobSpecies species;
            if (attempt < fallbackStart)
                species = primarySpecies;
            else
            {
                if (preferredCount > 1)
                {
                    int pick = _random.Next(preferredCount - 1);
                    int idx = 0;
                    species = preferred[0];
                    for (int k = 0; k < preferredCount; k++)
                    {
                        if (preferred[k] == primarySpecies) continue;
                        if (idx++ == pick) { species = preferred[k]; break; }
                    }
                }
                else
                {
                    species = primarySpecies == MobSpecies.Spider
                        ? (zombieCount <= skeletonCount ? MobSpecies.Zombie : MobSpecies.Skeleton)
                        : primarySpecies;
                }
            }
            float angle = _random.NextSingle() * MathHelper.TwoPi;
            float radius = MathF.Sqrt(MinimumSpawnDistance * MinimumSpawnDistance + _random.NextSingle() * (SpawnRadius * SpawnRadius - MinimumSpawnDistance * MinimumSpawnDistance));
            int x = (int)MathF.Floor(spawnCenter.Position.X + MathF.Cos(angle) * radius);
            int z = (int)MathF.Floor(spawnCenter.Position.Z + MathF.Sin(angle) * radius);
            SpawnRejection rejection = FindFloor(species, x, z, spawnCenter.Position, passive, ref floorChecks, out Vector3 p);
            if (rejection == SpawnRejection.None && extraPlayers is { Count: > 0 })
            {
                var pAbs = _world.AbsolutePosition(p);
                if (DistSq3(pAbs, player.AbsolutePosition) < MinimumSpawnDistance * MinimumSpawnDistance) rejection = SpawnRejection.Distance;
                for (int k = 0; k < extraPlayers.Count && rejection == SpawnRejection.None; k++)
                    if (extraPlayers[k] != null && DistSq3(pAbs, extraPlayers[k].AbsolutePosition) < MinimumSpawnDistance * MinimumSpawnDistance)
                        rejection = SpawnRejection.Distance;
            }
            if (rejection != SpawnRejection.None) { _rejections[(int)rejection]++; continue; }
            Add(new(species, p, _random.NextSingle() * MathHelper.TwoPi - MathHelper.Pi, MobDefinitions.Get(species).MaximumHealth));
            ActiveCount++; spawned = 1; break;
        }
        LastSpawnSearch = new(LastSpawnAttempts, floorChecks, spawned, _rejections[1], _rejections[2], _rejections[3], _rejections[4], _rejections[5], _rejections[6], _rejections[7]);
    }

    private SpawnRejection FindFloor(MobSpecies species, int x, int z, Vector3 player, PassiveMobPopulation passive, ref int checks, out Vector3 feet)
    {
        feet = default;
        if (x < _world.LocalMinX + 2 || z < _world.LocalMinZ + 2 || x >= _world.LocalMaxX - 2 || z >= _world.LocalMaxZ - 2) return SpawnRejection.OutsideWorld;
        int playerY = (int)MathF.Floor(player.Y);
        int maxDelta = (int)MathF.Ceiling(SpawnRadius) + 1;
        int minY = Math.Max(_world.MinY + 1, playerY - maxDelta);
        int maxY = Math.Min(_world.MaxY - 1, playerY + maxDelta);
        int preferred = Math.Clamp(playerY + _random.Next(-8, 9), minY, maxY);
        SpawnRejection last = SpawnRejection.NoFloor;
        int span = Math.Max(preferred - minY, maxY - preferred) + 1;
        for (int delta = 0; delta < span; delta++)
        for (int side = 0; side < (delta == 0 ? 1 : 2); side++)
        {
            int y = preferred + (side == 0 ? -delta : delta);
            if (y < minY || y > maxY) continue;
            checks++;
            if (!_world.IsSolid(x, y - 1, z) || _world.IsSolid(x, y, z)) continue;
            Vector3 candidate = new(x + .5f, y, z + .5f);
            SpawnRejection reason = Reject(species, candidate, player);
            if (reason != SpawnRejection.None) { if (last == SpawnRejection.NoFloor || reason != SpawnRejection.Distance) last = reason; continue; }
            var bounds = PassiveMob.BoundsAt(species, candidate); bool occupied = false;
            foreach (var mob in _mobs) if (World.Overlaps(bounds, mob.Bounds)) { occupied = true; break; }
            if (!occupied && passive != null) foreach (var mob in passive.Entities) if (World.Overlaps(bounds, mob.Bounds)) { occupied = true; break; }
            if (occupied) { last = SpawnRejection.Occupied; continue; }
            feet = candidate; return SpawnRejection.None;
        }
        return last;
    }
}
