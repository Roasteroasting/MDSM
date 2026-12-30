using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using MDSM.Core;

namespace MDSM.UI;

internal static class SettingsLayout
{
    private const int HubRows = 4;
    private const int VideoRows = 6;
    private const int ShaderRows = 4;
    private const int SoundRows = 4;
    private const int GameplayRows = 3;

    internal static bool IsSettingsScreen(GameState state) =>
        state is GameState.Settings or GameState.VideoSettings or GameState.ShaderSettings
            or GameState.SoundSettings or GameState.GameplaySettings or GameState.Controls or GameState.About;

    internal static bool IsSubMenu(GameState state) =>
        state is GameState.VideoSettings or GameState.ShaderSettings or GameState.SoundSettings or GameState.GameplaySettings;

    private static Rectangle Row(Viewport v, int rowCount, int row, int column = -1)
    {
        int gap = v.Height < 400 ? 6 : 12;
        int maxHeight = v.Height < 300 ? 24 : v.Height < 400 ? 32 : 42;
        int margin = v.Height < 400 ? 40 : 72;
        int height = Math.Clamp((v.Height - margin - (rowCount - 1) * gap - 12) / rowCount, 14, maxHeight);
        int width = Width(v), x = (v.Width - width) / 2;
        int totalHeight = rowCount * height + (rowCount - 1) * gap;
        int top = Math.Max(margin, (v.Height - totalHeight) / 2);
        if (column >= 0) { width = (width - gap) / 2; x += column * (width + gap); }
        return new(x, top + row * (height + gap), width, height);
    }

    // Settings hub (GameState.Settings)
    public static Rectangle HubButton(Viewport viewport, int index) => index switch
    {
        0 => Row(viewport, HubRows, 0, 0),
        1 => Row(viewport, HubRows, 0, 1),
        2 => Row(viewport, HubRows, 1, 0),
        3 => Row(viewport, HubRows, 1, 1),
        4 => Row(viewport, HubRows, 2),
        _ => Row(viewport, HubRows, 3)
    };
    public static Rectangle Information(Viewport viewport, int index) => index == 0 ? HubButton(viewport, 3) : HubButton(viewport, 4);
    public static Rectangle Back(Viewport viewport) => HubButton(viewport, 5);

    // Video settings sub-menu (GameState.VideoSettings)
    public static Rectangle RenderDistance(Viewport viewport) => Row(viewport, VideoRows, 0, 0);
    public static Rectangle FieldOfView(Viewport viewport) => Row(viewport, VideoRows, 0, 1);
    public static Rectangle Brightness(Viewport viewport) => Row(viewport, VideoRows, 1, 0);
    public static Rectangle Slider(Viewport viewport) => Row(viewport, VideoRows, 1, 1);
    public static Rectangle GraphicsQuality(Viewport viewport) => Row(viewport, VideoRows, 2, 0);
    public static Rectangle SmoothLighting(Viewport viewport) => Row(viewport, VideoRows, 2, 1);
    public static Rectangle Toggle(Viewport viewport) => Row(viewport, VideoRows, 3, 0);
    public static Rectangle VSync(Viewport viewport) => Row(viewport, VideoRows, 3, 1);
    public static Rectangle Bobbing(Viewport viewport) => Row(viewport, VideoRows, 4, 0);
    public static Rectangle ShaderSettings(Viewport viewport) => Row(viewport, VideoRows, 4, 1);
    public static Rectangle VideoBack(Viewport viewport) => Row(viewport, VideoRows, 5);

    // Shader settings sub-menu (GameState.ShaderSettings)
    public static Rectangle SunShadows(Viewport viewport) => Row(viewport, ShaderRows, 0, 0);
    public static Rectangle EnhancedWater(Viewport viewport) => Row(viewport, ShaderRows, 0, 1);
    public static Rectangle PostProcessing(Viewport viewport) => Row(viewport, ShaderRows, 1, 0);
    public static Rectangle RainAtmosphere(Viewport viewport) => Row(viewport, ShaderRows, 1, 1);
    public static Rectangle PsxFilter(Viewport viewport) => Row(viewport, ShaderRows, 2, 0);
    public static Rectangle BiomeBlend(Viewport viewport) => Row(viewport, ShaderRows, 2, 1);
    public static Rectangle ShaderBack(Viewport viewport) => Row(viewport, ShaderRows, 3);

    // Sound settings sub-menu (GameState.SoundSettings)
    public static Rectangle Volume(Viewport viewport, int index) => index switch
    {
        0 => Row(viewport, SoundRows, 0, 0),
        4 => Row(viewport, SoundRows, 0, 1),
        1 => Row(viewport, SoundRows, 1, 0),
        2 => Row(viewport, SoundRows, 1, 1),
        _ => Row(viewport, SoundRows, 2)
    };
    public static Rectangle SoundBack(Viewport viewport) => Row(viewport, SoundRows, 3);

    // Gameplay & Input sub-menu (GameState.GameplaySettings)
    public static Rectangle Sensitivity(Viewport viewport) => Row(viewport, GameplayRows, 0);
    public static Rectangle Choice(Viewport viewport, int index) => Row(viewport, GameplayRows, 1, index);
    public static Rectangle GameplayBack(Viewport viewport) => Row(viewport, GameplayRows, 2);

    // Leave one pixel per FPS increment on wide windows, even in a half-width row.
    private static int Width(Viewport viewport) => Math.Min(756, Math.Max(32, viewport.Width - 32));

    public static int ValueAt(Rectangle slider, int x) => IntValueAt(slider, x, GameSettings.MinimumFps, GameSettings.MaximumFps);
    public static int ThumbX(Rectangle slider, int value) => IntThumbX(slider, value, GameSettings.MinimumFps, GameSettings.MaximumFps);

    public static int IntValueAt(Rectangle slider, int x, int min, int max) => Math.Clamp(min + (int)Math.Round(
        (x - slider.Left - 8) / (double)Math.Max(1, slider.Width - 17) * (max - min)), min, max);

    public static int IntThumbX(Rectangle slider, int value, int min, int max) => slider.Left + 8 + (int)Math.Round(
        (value - min) / (double)(max - min) * (slider.Width - 17));

    public static float SensitivityAt(Rectangle slider, int x)
    {
        double fraction = Math.Clamp((x - slider.Left - 8) / (double)Math.Max(1, slider.Width - 17), 0, 1);
        int percent = (int)Math.Round(20 + fraction * 280);
        return Math.Clamp(percent / 100f, GameSettings.MinimumSensitivity, GameSettings.MaximumSensitivity);
    }

    public static float SensitivityFraction(float sensitivity) =>
        Math.Clamp((sensitivity - GameSettings.MinimumSensitivity) / (GameSettings.MaximumSensitivity - GameSettings.MinimumSensitivity), 0f, 1f);
}
