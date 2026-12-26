using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;

namespace MDSM.Gameplay;

// Tracks local player body orientation, walk phase, and animation blends for third-person rendering.
public sealed class PlayerVisualTracker
{
    private Vector3 _lastPosition;
    private bool _initialized;

    public float BodyYaw { get; private set; }
    public float WalkPhase { get; private set; }
    public float WalkBlend { get; private set; }
    public float SprintBlend { get; private set; }
    public float AnimTime { get; private set; }

    public void Reset(Vector3 position, float yaw)
    {
        _lastPosition = position;
        BodyYaw = yaw;
        WalkPhase = 0f;
        WalkBlend = 0f;
        SprintBlend = 0f;
        AnimTime = 0f;
        _initialized = true;
    }

    internal void Reframe(Vector3 delta)
    {
        _lastPosition += delta;
    }

    public void Update(Player player, Camera camera, float dt)
    {
        if (player == null || camera == null || !float.IsFinite(dt) || dt <= 0f) return;
        if (!_initialized)
        {
            Reset(player.Position, camera.Yaw);
            return;
        }

        AnimTime += dt;
        float dx = player.Position.X - _lastPosition.X;
        float dz = player.Position.Z - _lastPosition.Z;
        _lastPosition = player.Position;

        float dist = MathF.Sqrt(dx * dx + dz * dz);
        float speed = dist / dt;
        bool teleported = dist > 4.0f;
        if (teleported)
        {
            dist = 0f;
            speed = 0f;
        }

        bool moving = speed > 0.15f && !player.InBoat;
        float targetWalk;
        if (player.Flying)
        {
            // Keep flight limb/bob phase calm at 3x creative boost speed without altering grounded Running Boots.
            if (moving)
            {
                float animDist = MathF.Min(dist, Player.MoveSpeed * dt);
                WalkPhase += animDist * 1.15f;
            }
            targetWalk = moving ? Math.Clamp(speed / Player.MoveSpeed, 0f, 1.0f) : 0f;
        }
        else
        {
            if (moving)
                WalkPhase += dist * 2.35f;
            targetWalk = moving ? Math.Clamp(speed / 3.8f, 0f, 1.25f) : 0f;
        }
        WalkBlend += (targetWalk - WalkBlend) * (1f - MathF.Exp(-10f * dt));

        bool sprinting = moving && player.BootSprintActive && !player.Crouching;
        float targetSprint = sprinting ? 1f : 0f;
        SprintBlend += (targetSprint - SprintBlend) * (1f - MathF.Exp(-8f * dt));

        if (player.InBoat)
        {
            float boatDiff = WrapAngle(camera.Yaw - BodyYaw);
            BodyYaw = WrapAngle(BodyYaw + boatDiff * (1f - MathF.Exp(-12f * dt)));
            return;
        }

        // Classic torso follow: align toward movement/look direction when moving, lag up to +-45 deg when standing.
        float targetYaw = camera.Yaw;
        if (moving && speed > 0.5f)
        {
            float moveYaw = MathF.Atan2(dx, -dz);
            float moveLookDiff = WrapAngle(moveYaw - camera.Yaw);
            if (MathF.Abs(moveLookDiff) <= MathHelper.PiOver2 + 0.15f)
                targetYaw = moveYaw;
            else
                targetYaw = WrapAngle(moveYaw + MathF.PI); // Walking backward keeps torso facing camera look.
        }

        float diff = WrapAngle(targetYaw - BodyYaw);
        if (moving)
            BodyYaw = WrapAngle(BodyYaw + diff * (1f - MathF.Exp(-10f * dt)));
        else if (MathF.Abs(diff) > 0.785f)
            BodyYaw = WrapAngle(targetYaw - MathF.Sign(diff) * 0.785f);
    }

    private static float WrapAngle(float angle)
    {
        while (angle > MathF.PI) angle -= MathF.Tau;
        while (angle < -MathF.PI) angle += MathF.Tau;
        return angle;
    }
}
