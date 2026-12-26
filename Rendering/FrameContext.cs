using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

/// <summary>
/// Lightweight per-frame rendering context shared across passes so matrices and
/// atmospheric parameters are evaluated once per frame.
/// </summary>
internal readonly struct FrameContext
{
    public readonly Matrix View;
    public readonly Matrix Projection;
    public readonly Matrix ViewProjection;
    public readonly Vector3 CameraPosition;
    public readonly Vector3 CameraForward;
    public readonly Vector3 CameraRight;
    public readonly float AspectRatio;
    public readonly WorldAtmosphere Atmosphere;
    public readonly float Brightness;
    public readonly bool RainAtmosphere;
    public readonly long OriginX;
    public readonly long OriginZ;

    public FrameContext(
        Matrix view,
        Matrix projection,
        Matrix viewProjection,
        Vector3 cameraPosition,
        Vector3 cameraForward,
        Vector3 cameraRight,
        float aspectRatio,
        in WorldAtmosphere atmosphere,
        float brightness,
        bool rainAtmosphere,
        long originX,
        long originZ)
    {
        View = view;
        Projection = projection;
        ViewProjection = viewProjection;
        CameraPosition = cameraPosition;
        CameraForward = cameraForward;
        CameraRight = cameraRight;
        AspectRatio = aspectRatio;
        Atmosphere = atmosphere;
        Brightness = brightness;
        RainAtmosphere = rainAtmosphere;
        OriginX = originX;
        OriginZ = originZ;
    }

    public static FrameContext From(Camera camera, GraphicsDevice device, World world, float brightness, bool rainAtmosphere)
    {
        float aspect = device.Viewport.AspectRatio;
        Matrix view = camera.View;
        Matrix projection = camera.Projection(aspect);
        Matrix viewProjection = view * projection;
        WorldAtmosphere atmosphere = world != null ? WorldAtmosphere.Evaluate(world.Time, rainAtmosphere) : default;
        return new FrameContext(
            view,
            projection,
            viewProjection,
            camera.ViewPosition,
            camera.Forward,
            camera.Right,
            aspect,
            in atmosphere,
            brightness,
            rainAtmosphere,
            world?.OriginX ?? 0,
            world?.OriginZ ?? 0);
    }
}
