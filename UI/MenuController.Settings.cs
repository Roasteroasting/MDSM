using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MDSM.Core;

namespace MDSM.UI;

internal sealed partial class MenuController
{
    private MenuAction UpdateSettingsSubMenu(KeyboardState keyboard, KeyboardState previousKeyboard, MouseState mouse, Viewport viewport, bool click)
    {
        bool Pressed(Keys key) => keyboard.IsKeyDown(key) && previousKeyboard.IsKeyUp(key);
        if (mouse.LeftButton == ButtonState.Released) _activeSlider = -1;

        if (_screen == GameState.VideoSettings)
        {
            int oldRd = _settings.RenderDistance, oldFov = _settings.FieldOfView, oldCap = _settings.FpsCap;
            float oldBrightness = _settings.Brightness;
            bool oldFancy = _settings.FancyGraphics, oldSmooth = _settings.SmoothLighting,
                oldUncapped = _settings.UncappedFps, oldVSync = _settings.VSync, oldBobbing = _settings.ViewBobbing;

            Rectangle rdSlider = SettingsLayout.RenderDistance(viewport);
            if (click && rdSlider.Contains(_mouse)) { _focus = 0; _activeSlider = 0; }
            if (_activeSlider == 0) _settings.RenderDistance = SettingsLayout.IntValueAt(rdSlider, _mouse.X, GameSettings.MinimumRenderDistance, GameSettings.MaximumRenderDistance);
            if (_focus == 0)
            {
                if (Pressed(Keys.Left)) _settings.RenderDistance--;
                if (Pressed(Keys.Right)) _settings.RenderDistance++;
                if (Pressed(Keys.Home)) _settings.RenderDistance = GameSettings.MinimumRenderDistance;
                if (Pressed(Keys.End)) _settings.RenderDistance = GameSettings.MaximumRenderDistance;
            }

            Rectangle fovSlider = SettingsLayout.FieldOfView(viewport);
            if (click && fovSlider.Contains(_mouse)) { _focus = 1; _activeSlider = 1; }
            if (_activeSlider == 1) _settings.FieldOfView = SettingsLayout.IntValueAt(fovSlider, _mouse.X, GameSettings.MinimumFov, GameSettings.MaximumFov);
            if (_focus == 1)
            {
                if (Pressed(Keys.Left)) _settings.FieldOfView--;
                if (Pressed(Keys.Right)) _settings.FieldOfView++;
                if (Pressed(Keys.Home)) _settings.FieldOfView = GameSettings.MinimumFov;
                if (Pressed(Keys.End)) _settings.FieldOfView = GameSettings.MaximumFov;
            }

            Rectangle brightSlider = SettingsLayout.Brightness(viewport);
            if (click && brightSlider.Contains(_mouse)) { _focus = 2; _activeSlider = 2; }
            if (_activeSlider == 2) _settings.Brightness = SoundSettingsLayout.ValueAt(brightSlider, _mouse.X);
            if (_focus == 2)
            {
                if (Pressed(Keys.Left)) _settings.Brightness -= 0.01f;
                if (Pressed(Keys.Right)) _settings.Brightness += 0.01f;
                if (Pressed(Keys.Home)) _settings.Brightness = 0f;
                if (Pressed(Keys.End)) _settings.Brightness = 1f;
            }

            Rectangle fpsSlider = SettingsLayout.Slider(viewport);
            if (click && fpsSlider.Contains(_mouse)) { _focus = 3; _activeSlider = 3; }
            if (_activeSlider == 3) _settings.FpsCap = SettingsLayout.ValueAt(fpsSlider, _mouse.X);
            if (_focus == 3)
            {
                if (Pressed(Keys.Left)) _settings.FpsCap--;
                if (Pressed(Keys.Right)) _settings.FpsCap++;
                if (Pressed(Keys.Home)) _settings.FpsCap = GameSettings.MinimumFps;
                if (Pressed(Keys.End)) _settings.FpsCap = GameSettings.MaximumFps;
            }

            if (click && SettingsLayout.GraphicsQuality(viewport).Contains(_mouse)) { _focus = 4; _settings.FancyGraphics = !_settings.FancyGraphics; }
            else if (_focus == 4 && (Pressed(Keys.Space) || Pressed(Keys.Enter) || Pressed(Keys.Left) || Pressed(Keys.Right))) _settings.FancyGraphics = !_settings.FancyGraphics;

            if (click && SettingsLayout.SmoothLighting(viewport).Contains(_mouse)) { _focus = 5; _settings.SmoothLighting = !_settings.SmoothLighting; }
            else if (_focus == 5 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) _settings.SmoothLighting = !_settings.SmoothLighting;

            if (click && SettingsLayout.Toggle(viewport).Contains(_mouse)) { _focus = 6; _settings.UncappedFps = !_settings.UncappedFps; }
            else if (_focus == 6 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) _settings.UncappedFps = !_settings.UncappedFps;

            if (click && SettingsLayout.VSync(viewport).Contains(_mouse)) { _focus = 7; _settings.VSync = !_settings.VSync; }
            else if (_focus == 7 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) _settings.VSync = !_settings.VSync;

            if (click && SettingsLayout.Bobbing(viewport).Contains(_mouse)) { _focus = 8; _settings.ViewBobbing = !_settings.ViewBobbing; }
            else if (_focus == 8 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) _settings.ViewBobbing = !_settings.ViewBobbing;

            if (click && SettingsLayout.ShaderSettings(viewport).Contains(_mouse)) { _focus = 9; return MenuAction.OpenShaderSettings; }
            if (_focus == 9 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) return MenuAction.OpenShaderSettings;

            if (oldRd != _settings.RenderDistance || oldFov != _settings.FieldOfView || oldBrightness != _settings.Brightness
                || oldCap != _settings.FpsCap || oldFancy != _settings.FancyGraphics || oldSmooth != _settings.SmoothLighting
                || oldUncapped != _settings.UncappedFps || oldVSync != _settings.VSync || oldBobbing != _settings.ViewBobbing)
                return MenuAction.SettingsChanged;
            return MenuAction.None;
        }

        if (_screen == GameState.ShaderSettings)
        {
            bool oldSunShadows = _settings.SunShadows, oldWater = _settings.EnhancedWater,
                oldPost = _settings.PostProcessing, oldRainAtmo = _settings.RainAtmosphere;
            PsxFilterMode oldPsx = _settings.PsxFilter;
            int oldBiomeBlend = _settings.BiomeBlendRadius;

            if (click && SettingsLayout.SunShadows(viewport).Contains(_mouse)) { _focus = 0; _settings.SunShadows = !_settings.SunShadows; }
            else if (_focus == 0 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) _settings.SunShadows = !_settings.SunShadows;

            if (click && SettingsLayout.EnhancedWater(viewport).Contains(_mouse)) { _focus = 1; _settings.EnhancedWater = !_settings.EnhancedWater; }
            else if (_focus == 1 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) _settings.EnhancedWater = !_settings.EnhancedWater;

            if (click && SettingsLayout.PostProcessing(viewport).Contains(_mouse)) { _focus = 2; _settings.PostProcessing = !_settings.PostProcessing; }
            else if (_focus == 2 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) _settings.PostProcessing = !_settings.PostProcessing;

            if (click && SettingsLayout.RainAtmosphere(viewport).Contains(_mouse)) { _focus = 3; _settings.RainAtmosphere = !_settings.RainAtmosphere; }
            else if (_focus == 3 && (Pressed(Keys.Space) || Pressed(Keys.Enter))) _settings.RainAtmosphere = !_settings.RainAtmosphere;

            if (click && SettingsLayout.PsxFilter(viewport).Contains(_mouse)) { _focus = 4; _settings.PsxFilter = (PsxFilterMode)(((int)_settings.PsxFilter + 1) % 4); }
            else if (_focus == 4)
            {
                if (Pressed(Keys.Left)) _settings.PsxFilter = (PsxFilterMode)(((int)_settings.PsxFilter + 3) % 4);
                else if (Pressed(Keys.Right) || Pressed(Keys.Space) || Pressed(Keys.Enter)) _settings.PsxFilter = (PsxFilterMode)(((int)_settings.PsxFilter + 1) % 4);
            }

            const int blendCount = GameSettings.MaximumBiomeBlend - GameSettings.MinimumBiomeBlend + 1;
            if (click && SettingsLayout.BiomeBlend(viewport).Contains(_mouse)) { _focus = 5; _settings.BiomeBlendRadius = (_settings.BiomeBlendRadius + 1) % blendCount; }
            else if (_focus == 5)
            {
                if (Pressed(Keys.Left)) _settings.BiomeBlendRadius = (_settings.BiomeBlendRadius + blendCount - 1) % blendCount;
                else if (Pressed(Keys.Right) || Pressed(Keys.Space) || Pressed(Keys.Enter)) _settings.BiomeBlendRadius = (_settings.BiomeBlendRadius + 1) % blendCount;
            }

            if (oldSunShadows != _settings.SunShadows || oldWater != _settings.EnhancedWater
                || oldPost != _settings.PostProcessing || oldPsx != _settings.PsxFilter || oldRainAtmo != _settings.RainAtmosphere
                || oldBiomeBlend != _settings.BiomeBlendRadius)
                return MenuAction.SettingsChanged;
            return MenuAction.None;
        }

        if (_screen == GameState.SoundSettings)
        {
            bool changed = false;
            for (int slot = 0; slot < SoundFocusOrder.Length; slot++)
            {
                int index = SoundFocusOrder[slot];
                Rectangle slider = SettingsLayout.Volume(viewport, index);
                float before = SoundSettingsLayout.Get(_settings, index);
                if (click && slider.Contains(_mouse)) { _focus = slot; _activeSlider = slot; }
                float value = before;
                if (_activeSlider == slot) value = SoundSettingsLayout.ValueAt(slider, _mouse.X);
                if (_focus == slot)
                {
                    if (Pressed(Keys.Left)) value -= 0.01f;
                    if (Pressed(Keys.Right)) value += 0.01f;
                    if (Pressed(Keys.Home)) value = 0f;
                    if (Pressed(Keys.End)) value = 1f;
                }
                SoundSettingsLayout.Set(_settings, index, value);
                changed |= before != SoundSettingsLayout.Get(_settings, index);
            }
            return changed ? MenuAction.SettingsChanged : MenuAction.None;
        }

        if (_screen == GameState.GameplaySettings)
        {
            float oldSensitivity = _settings.MouseSensitivity;
            Difficulty oldDifficulty = _settings.Difficulty;
            GameMode oldMode = _settings.GameMode;

            Rectangle sensSlider = SettingsLayout.Sensitivity(viewport);
            if (click && sensSlider.Contains(_mouse)) { _focus = 0; _activeSlider = 0; }
            if (_activeSlider == 0) _settings.MouseSensitivity = SettingsLayout.SensitivityAt(sensSlider, _mouse.X);
            if (_focus == 0)
            {
                if (Pressed(Keys.Left)) _settings.MouseSensitivity = MathF.Round((_settings.MouseSensitivity - 0.05f) * 100f) / 100f;
                if (Pressed(Keys.Right)) _settings.MouseSensitivity = MathF.Round((_settings.MouseSensitivity + 0.05f) * 100f) / 100f;
                if (Pressed(Keys.Home)) _settings.MouseSensitivity = GameSettings.MinimumSensitivity;
                if (Pressed(Keys.End)) _settings.MouseSensitivity = GameSettings.MaximumSensitivity;
            }

            for (int option = 0; option < 2; option++)
            {
                int focus = option + 1;
                bool clicked = click && SettingsLayout.Choice(viewport, option).Contains(_mouse);
                if (clicked) _focus = focus;
                int change = clicked || (_focus == focus && (Pressed(Keys.Enter) || Pressed(Keys.Space) || Pressed(Keys.Right))) ? 1
                    : _focus == focus && Pressed(Keys.Left) ? -1 : 0;
                if (change == 0 || !WorldOptionsEnabled) continue;
                if (option == 0) _settings.Difficulty = (Difficulty)(((int)_settings.Difficulty + change + 4) % 4);
                else _settings.GameMode = (GameMode)(((int)_settings.GameMode + change + 2) % 2);
            }

            if (oldSensitivity != _settings.MouseSensitivity || oldDifficulty != _settings.Difficulty || oldMode != _settings.GameMode)
                return MenuAction.SettingsChanged;
        }
        return MenuAction.None;
    }

    private void DrawSettingsSubMenu(Viewport viewport, int scale)
    {
        if (_screen == GameState.VideoSettings)
        {
            Rectangle rdBounds = SettingsLayout.RenderDistance(viewport);
            string rdLabel = rdBounds.Width >= 180 ? $"RENDER DISTANCE: {_settings.RenderDistance} CHUNKS" : $"RENDER DIST: {_settings.RenderDistance}";
            DrawSlider(rdBounds, rdLabel,
                (_settings.RenderDistance - GameSettings.MinimumRenderDistance) / (float)(GameSettings.MaximumRenderDistance - GameSettings.MinimumRenderDistance), 0);
            DrawSlider(SettingsLayout.FieldOfView(viewport), $"FOV: {_settings.FieldOfView}",
                (_settings.FieldOfView - GameSettings.MinimumFov) / (float)(GameSettings.MaximumFov - GameSettings.MinimumFov), 1);
            DrawSlider(SettingsLayout.Brightness(viewport), $"BRIGHTNESS: {MathF.Round(_settings.Brightness * 100)}%", _settings.Brightness, 2);
            DrawSlider(SettingsLayout.Slider(viewport), $"FPS CAP: {_settings.FpsCap}",
                (_settings.FpsCap - GameSettings.MinimumFps) / (float)(GameSettings.MaximumFps - GameSettings.MinimumFps), 3);
            Choice(SettingsLayout.GraphicsQuality(viewport), _settings.FancyGraphics ? "GRAPHICS: FANCY" : "GRAPHICS: FAST", 4);
            Choice(SettingsLayout.SmoothLighting(viewport), "SMOOTH LIGHTING", 5, _settings.SmoothLighting);
            Choice(SettingsLayout.Toggle(viewport), "UNCAPPED FPS", 6, _settings.UncappedFps);
            Choice(SettingsLayout.VSync(viewport), "VSYNC", 7, _settings.VSync);
            Choice(SettingsLayout.Bobbing(viewport), "VIEW BOBBING", 8, _settings.ViewBobbing);
            Choice(SettingsLayout.ShaderSettings(viewport), "SHADER SETTINGS", 9);
        }
        else if (_screen == GameState.ShaderSettings)
        {
            Choice(SettingsLayout.SunShadows(viewport), "SUN SHADOWS", 0, _settings.SunShadows);
            Choice(SettingsLayout.EnhancedWater(viewport), "WATER SHADER", 1, _settings.EnhancedWater);
            Choice(SettingsLayout.PostProcessing(viewport), "BLOOM / TONEMAP", 2, _settings.PostProcessing);
            Choice(SettingsLayout.RainAtmosphere(viewport), "WEATHER ATMOSPHERE", 3, _settings.RainAtmosphere);
            Choice(SettingsLayout.PsxFilter(viewport), $"PSX FILTER: {_settings.PsxFilter.ToString().ToUpperInvariant()}", 4);
            string blendLabel = _settings.BiomeBlendRadius == 0 ? "BIOME BLEND: OFF" : $"BIOME BLEND: {_settings.BiomeBlendRadius * 2 + 1}X{_settings.BiomeBlendRadius * 2 + 1}";
            Choice(SettingsLayout.BiomeBlend(viewport), blendLabel, 5);
        }
        else if (_screen == GameState.SoundSettings)
        {
            for (int slot = 0; slot < SoundFocusOrder.Length; slot++)
            {
                int index = SoundFocusOrder[slot];
                float value = SoundSettingsLayout.Get(_settings, index);
                DrawSlider(SettingsLayout.Volume(viewport, index), $"{SoundSettingsLayout.Labels[index]}: {MathF.Round(value * 100)}%", value, slot);
            }
        }
        else if (_screen == GameState.GameplaySettings)
        {
            DrawSlider(SettingsLayout.Sensitivity(viewport), $"MOUSE SENSITIVITY: {MathF.Round(_settings.MouseSensitivity * 100)}%",
                SettingsLayout.SensitivityFraction(_settings.MouseSensitivity), 0);
            Choice(SettingsLayout.Choice(viewport, 0), $"DIFFICULTY: {_settings.Difficulty}", 1, enabled: WorldOptionsEnabled);
            Choice(SettingsLayout.Choice(viewport, 1), $"MODE: {_settings.GameMode}", 2, enabled: WorldOptionsEnabled);
        }

        void Choice(Rectangle bounds, string label, int focus, bool? checkedValue = null, bool enabled = true)
        {
            MenuChrome.Control(_sprites, _pixel, bounds, bounds.Contains(_mouse), enabled, keyboardFocus: _keyboardNavigation && _focus == focus);
            int indent = checkedValue.HasValue ? 26 : 6;
            int textScale = Math.Clamp((bounds.Width - indent - 6) / Math.Max(1, label.Length * 6), 1, scale);
            if (checkedValue.HasValue)
            {
                Fill(new(bounds.X + 6, bounds.Center.Y - 6, 12, 12), Color.LightGray);
                Fill(new(bounds.X + 8, bounds.Center.Y - 4, 8, 8), checkedValue.Value ? MdsmUiStyle.Accent : MdsmUiStyle.Inset);
            }
            int x = checkedValue.HasValue ? bounds.X + indent : bounds.Center.X - label.Length * 3 * textScale;
            Text(label, x, bounds.Center.Y - 3 * textScale, textScale, enabled ? Color.White : Color.Gray);
        }

        void DrawSlider(Rectangle bounds, string label, float value, int focus)
        {
            MenuChrome.Control(_sprites, _pixel, bounds, bounds.Contains(_mouse), inset: true, keyboardFocus: _keyboardNavigation && _focus == focus);
            Fill(new(bounds.X + 8, bounds.Center.Y - 2, bounds.Width - 16, 4), MdsmUiStyle.Edge);
            int thumb = bounds.Left + 8 + (int)MathF.Round(Math.Clamp(value, 0f, 1f) * (bounds.Width - 17));
            Fill(new(thumb - 5, bounds.Y + 3, 11, bounds.Height - 6), MdsmUiStyle.Light);
            Fill(new(thumb - 2, bounds.Y + 5, 4, 2), MdsmUiStyle.Accent);
            int textScale = Math.Clamp((bounds.Width - 16) / Math.Max(1, label.Length * 6), 1, scale);
            Text(label, bounds.Center.X - label.Length * 3 * textScale, bounds.Center.Y - 3 * textScale, textScale, Color.White);
        }
    }
}
