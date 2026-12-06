using System;
using Microsoft.Xna.Framework;

namespace MDSM.Gameplay;

public sealed class Camera
{
    // Terrain, water and dynamic entities share this fully fogged far plane.
    public const float FarPlane = 160f;
    private const float MouseSensitivity = 0.0025f;
    private float _yaw;
    private float _pitch = -0.3f;
    private float _farPlane = FarPlane;
    private float _fieldOfView = 75f;
    private float _sensitivity = 1f;
    public const float PitchLimit = MathHelper.PiOver2 - 0.01f;
    public float Yaw => _yaw;
    public float Pitch => _pitch;

    internal bool Underwater { get; set; }
    internal bool InLava { get; set; }
    public Vector3 Position { get; set; }
    public Vector3 PresentationOffset { get; set; }
    public Matrix PresentationTransform { get; set; } = Matrix.Identity;
    public Vector3 Forward => new(MathF.Sin(_yaw) * MathF.Cos(_pitch), MathF.Sin(_pitch), -MathF.Cos(_yaw) * MathF.Cos(_pitch));
    public Vector3 HorizontalForward => new(MathF.Sin(_yaw), 0, -MathF.Cos(_yaw));
    public Vector3 Right => new(MathF.Cos(_yaw), 0, MathF.Sin(_yaw));
    public Matrix View => Matrix.CreateLookAt(Position+PresentationOffset, Position+PresentationOffset + Forward, Vector3.Up)*PresentationTransform;

    // Optional historical camera snapping. Narrow ONLY a presentation copy;
    // physics, F3, raycasts, saving and noise always retain their exact frame.
    internal static Vector3 PrecisionOffset(Worlds.Streaming.WorldPosition eye,bool legacy)
        =>legacy?new((float)((double)(float)eye.X-eye.X),(float)((double)(float)eye.Y-eye.Y),(float)((double)(float)eye.Z-eye.Z)):Vector3.Zero;

    public float FieldOfView { get => _fieldOfView; set => _fieldOfView = float.IsFinite(value) ? Math.Clamp(value, 50f, 110f) : 75f; }
    public float ViewFarPlane { get => _farPlane; set => _farPlane = float.IsFinite(value) ? Math.Clamp(value, 64f, 320f) : FarPlane; }
    public float FogStart => MathF.Max(24f, _farPlane * 0.5f);
    public float FogEnd => MathF.Max(40f, _farPlane - 16f);
    public float Sensitivity { get => _sensitivity; set => _sensitivity = float.IsFinite(value) ? Math.Clamp(value, 0.2f, 3.0f) : 1f; }
    public static float FarPlaneForRenderDistance(int chunks) => Math.Clamp(chunks, 4, 16) * 16f;
    public Matrix Projection(float aspectRatio) =>
        Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(Math.Clamp(FieldOfView, 50f, 110f)), aspectRatio, 0.05f, _farPlane);

    public void Look(int deltaX, int deltaY)
    {
        float scale = MouseSensitivity * _sensitivity;
        _yaw = MathHelper.WrapAngle(_yaw + deltaX * scale);
        _pitch = MathHelper.Clamp(_pitch - deltaY * scale, -PitchLimit, PitchLimit);
    }

    public void RestoreOrientation(float yaw, float pitch)
    {
        if (!float.IsFinite(yaw) || MathF.Abs(yaw) > MathHelper.Pi
            || !float.IsFinite(pitch) || MathF.Abs(pitch) > PitchLimit)
            throw new ArgumentOutOfRangeException(nameof(yaw), "Invalid camera orientation.");
        _yaw = yaw;
        _pitch = pitch;
    }
}
