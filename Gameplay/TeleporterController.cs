using System;
using Microsoft.Xna.Framework;
using MDSM.Audio;
using MDSM.Persistence;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Gameplay;

/// <summary>
/// Tracks step-on teleport cooldown and arrival step-off latch so players
/// never ping-pong back and forth between paired teleporters.
/// </summary>
public sealed class TeleporterController
{
    public const double ArrivalCooldownSeconds = 1.5;

    private double _cooldownSeconds;
    private Point3? _latchedCell;

    public double CooldownRemaining => _cooldownSeconds;
    public Point3? LatchedCell => _latchedCell;

    public void Reset()
    {
        _cooldownSeconds = 0;
        _latchedCell = null;
    }

    public void ArmArrival(Point3 destinationCell)
    {
        _cooldownSeconds = ArrivalCooldownSeconds;
        _latchedCell = destinationCell;
    }

    public bool Update(GameSession session, double elapsedSeconds)
    {
        if (session == null || session.Player == null || session.World == null) return false;
        if (double.IsFinite(elapsedSeconds) && elapsedSeconds > 0)
            _cooldownSeconds = Math.Max(0, _cooldownSeconds - elapsedSeconds);

        if (session.Player.IsDead || session.Sleep.IsSleeping || session.PendingTeleport.HasValue)
            return false;

        World world = session.World;
        WorldPosition abs = session.Player.AbsolutePosition;
        Point3 underfoot = new((long)Math.Floor(abs.X), (int)Math.Floor(abs.Y - 0.08), (long)Math.Floor(abs.Z));

        if (_latchedCell.HasValue && underfoot != _latchedCell.Value)
            _latchedCell = null;

        if (_cooldownSeconds > 0 || _latchedCell.HasValue)
            return false;

        double heightAboveTop = abs.Y - (underfoot.Y + 1.0);
        if (heightAboveTop is < -0.05 or > 0.25)
            return false;

        if (!world.Contains(underfoot.X, underfoot.Y, underfoot.Z)
            || world.GetBlock(underfoot.X, underfoot.Y, underfoot.Z) != SubterraneanContent.TeleporterBlock)
            return false;

        if (!world.Teleporters.TryGetPartner(underfoot, out Point3 partner, out _))
            return false;

        WorldPosition dest = new(partner.X + 0.5, partner.Y + 1.01, partner.Z + 0.5);
        if (world.IsInfinite)
        {
            return session.RequestTeleporterArrival(dest, partner);
        }

        if (!world.Contains(partner.X, partner.Y, partner.Z)
            || world.GetBlock(partner.X, partner.Y, partner.Z) != SubterraneanContent.TeleporterBlock)
            return false;
        if (partner.Y + 2 < world.MaxY && (world.IsSolid(partner.X, partner.Y + 1, partner.Z) || world.IsSolid(partner.X, partner.Y + 2, partner.Z)))
            return false;

        session.Player.SetAbsolute(dest);
        session.Player.StopMovement();
        session.Camera.Position = session.Player.EyePosition;
        ArmArrival(partner);
        session.Sounds?.At(SoundKind.Click, session.Player.Position);
        return true;
    }
}
