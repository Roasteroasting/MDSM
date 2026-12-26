using System;
using MDSM.Core;
using MDSM.Inventories;
using MDSM.Worlds.Streaming;

namespace MDSM.Networking;

// Visual state shared by both host and client renderers for displaying other players.
public sealed class RemotePlayerVisual
{
    public uint PeerId { get; }
    public Guid PlayerId { get; }
    public string Name { get; set; }
    public byte ColorIndex { get; set; }
    public WorldPosition Position { get; set; }
    public WorldPosition TargetPosition { get; set; }
    public float Yaw { get; set; }
    public float TargetYaw { get; set; }
    public float Pitch { get; set; }
    public float TargetPitch { get; set; }
    public float WalkPhase { get; set; }
    public float AnimTime { get; set; }
    public float BodyYaw { get; set; }
    public float WalkBlend { get; set; }
    public float SwingPhase { get; set; }
    public PlayerPoseFlags Flags { get; set; }
    public ItemId HeldItem { get; set; }
    public uint LastTick { get; set; }

    public RemotePlayerVisual(uint peerId, Guid playerId, string name, WorldPosition position, float yaw, float pitch, byte colorIndex = 0)
    {
        PeerId = peerId;
        PlayerId = playerId;
        Name = GameSettings.SanitizePlayerName(name);
        ColorIndex = PlayerColors.Clamp(colorIndex);
        Position = TargetPosition = position;
        Yaw = TargetYaw = BodyYaw = yaw;
        Pitch = TargetPitch = pitch;
    }

    public void ApplyState(WorldPosition position, float yaw, float pitch, float walkPhase, PlayerPoseFlags flags, ItemId heldItem, bool snap = false)
    {
        TargetPosition = position;
        TargetYaw = yaw;
        TargetPitch = pitch;
        WalkPhase = walkPhase;
        Flags = flags;
        HeldItem = heldItem;
        if (snap || DistanceSquared(Position, position) > 64.0)
        {
            Position = position;
            Yaw = BodyYaw = yaw;
            Pitch = pitch;
        }
    }

    public void Interpolate(double elapsedSeconds)
    {
        if (!double.IsFinite(elapsedSeconds) || elapsedSeconds <= 0) return;
        float dt = (float)Math.Min(elapsedSeconds, 0.25);
        AnimTime += dt;
        double t = 1.0 - Math.Exp(-18.0 * dt);
        double yt = 1.0 - Math.Exp(-24.0 * dt);
        double dx = TargetPosition.X - Position.X;
        double dz = TargetPosition.Z - Position.Z;
        Position = new(
            Position.X + dx * t,
            Position.Y + (TargetPosition.Y - Position.Y) * t,
            Position.Z + dz * t);
        float dyaw = WrapAngle(TargetYaw - Yaw);
        Yaw = WrapAngle(Yaw + dyaw * (float)yt);
        Pitch += (TargetPitch - Pitch) * (float)yt;

        bool walking = (Flags & PlayerPoseFlags.Walking) != 0;
        float targetWalk = walking ? 1f : 0f;
        WalkBlend += (targetWalk - WalkBlend) * (1f - MathF.Exp(-10f * dt));

        // Body yaw smoothly follows head yaw when moving, or lags up to +-45 deg while turning in place.
        float headDiff = WrapAngle(Yaw - BodyYaw);
        float bodyRate = walking ? 10f : 4.5f;
        if (MathF.Abs(headDiff) > 0.785f)
            BodyYaw = WrapAngle(Yaw - MathF.Sign(headDiff) * 0.785f);
        else if (walking)
            BodyYaw = WrapAngle(BodyYaw + headDiff * (1f - MathF.Exp(-bodyRate * dt)));

        if ((Flags & PlayerPoseFlags.Swinging) != 0)
            SwingPhase = (SwingPhase + dt * 4.2f) % 1f;
        else if (SwingPhase > 0f)
        {
            SwingPhase += dt * 4.2f;
            if (SwingPhase >= 1f) SwingPhase = 0f;
        }
    }

    private static double DistanceSquared(WorldPosition a, WorldPosition b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }

    private static float WrapAngle(float angle)
    {
        while (angle > MathF.PI) angle -= MathF.Tau;
        while (angle < -MathF.PI) angle += MathF.Tau;
        return angle;
    }
}
