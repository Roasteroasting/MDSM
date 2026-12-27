using System;
using Microsoft.Xna.Framework;

namespace MDSM.Worlds;

/// <summary>
/// Random-tick grass spread and covered-grass reversion between the unified
/// <c>mdsm:dirt[grass=true]</c> (Grass) and <c>mdsm:dirt[grass=false]</c> (Dirt) states.
/// Strictly isolated from <c>TallGrass</c> / <c>DoubleTallGrass</c> foliage.
/// </summary>
public sealed class GrassSimulation
{
    public const double TickInterval = 0.25;
    private const int SamplesPerTick = 4;
    private const int Radius = 32;
    private readonly World _world;
    private readonly Random _random;
    private double _timer;

    internal GrassSimulation(World world, int seed = 0x47524153)
    {
        _world = world;
        _random = new Random(unchecked(world.Seed ^ seed));
    }

    public void Update(double dt, Vector3 playerLocal)
    {
        if (_world.IsRemote || dt <= 0) return;
        _timer += Math.Min(dt, 1.0);
        if (_timer < TickInterval) return;
        _timer -= TickInterval;

        Point3 center = _world.GlobalCell(playerLocal);
        for (int i = 0; i < SamplesPerTick; i++)
        {
            long x = center.X + _random.Next(-Radius, Radius + 1);
            long z = center.Z + _random.Next(-Radius, Radius + 1);
            if (!_world.IsLoaded(new Point3(x, 64, z))) continue;

            // Sample mostly column surfaces for natural spread, plus occasional near-player Y for indoor reversion.
            int y = i == SamplesPerTick - 1
                ? Math.Clamp(center.Y + _random.Next(-6, 5), _world.MinY + 1, _world.MaxY - 2)
                : _world.SurfaceY(x, z);
            if (y < _world.MinY + 1 || y >= _world.MaxY - 1) continue;
            TickCell(new Point3(x, y, z));
        }
    }

    public bool TickCell(Point3 cell)
    {
        if (!_world.Contains(cell.X, cell.Y, cell.Z) || !_world.IsLoaded(cell)) return false;
        if (_world.GetBlock(cell.X, cell.Y, cell.Z) != BlockType.Grass) return false;

        if (ShouldRevert(cell))
            return _world.SetBlock(cell.X, cell.Y, cell.Z, BlockType.Dirt);

        if (cell.Y + 1 >= World.Height) return false;
        if (!_world.Lighting.TryCachedEffective(new Point3(cell.X, cell.Y + 1, cell.Z), out int aboveLight)) return false;
        if (aboveLight < 9) return false;

        for (int attempt = 0; attempt < 4; attempt++)
        {
            int dx = _random.Next(-1, 2);
            int dy = _random.Next(-3, 2);
            int dz = _random.Next(-1, 2);
            if (dx == 0 && dy == 0 && dz == 0) continue;

            var target = new Point3(cell.X + dx, cell.Y + dy, cell.Z + dz);
            if (!_world.Contains(target.X, target.Y, target.Z) || !_world.IsLoaded(target)) continue;
            if (_world.GetBlock(target.X, target.Y, target.Z) != BlockType.Dirt) continue;
            if (ShouldRevert(target)) continue;
            if (target.Y + 1 >= World.Height) continue;
            if (!_world.Lighting.TryCachedEffective(new Point3(target.X, target.Y + 1, target.Z), out int targetLight)) continue;
            if (targetLight < 4) continue;
            return _world.SetBlock(target.X, target.Y, target.Z, BlockType.Grass);
        }

        return false;
    }

    private bool ShouldRevert(Point3 cell)
    {
        if (cell.Y + 1 >= World.Height) return false;
        BlockType above = _world.GetBlock(cell.X, cell.Y + 1, cell.Z);
        return Blocks.IsOpaque(above) || Water.IsWater(above) || Lava.IsLava(above);
    }
}
