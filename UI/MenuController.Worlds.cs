using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MDSM.Core;
using MDSM.Persistence;
using MDSM.Worlds;

namespace MDSM.UI;

internal sealed partial class MenuController
{
    public void SetWorlds(IReadOnlyList<WorldEntry> worlds, string selectedId = null)
    {
        _worlds = worlds;
        _worldDetails = new string[worlds.Count];
        _selected = _scroll = 0;
        for (int i = 0; i < worlds.Count; i++)
        {
            if (worlds[i].Id == selectedId) _selected = i;
            WorldSize size = worlds[i].Size ?? WorldSize.Normal;
            _worldDetails[i] = worlds[i].Error == null
                ? $"{size.Dimensions()} / SEED {worlds[i].Seed} / {worlds[i].ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}"
                : "UNAVAILABLE - SELECT LOAD FOR DETAILS";
        }
        _scroll = _selected;
    }

    private void CycleSize(int direction) => SelectedSize = WorldSizes.NextCreation(SelectedSize, direction);

    private void CycleCreationOption(int option, int direction)
    {
        if (option == 0) SelectedCheats = !SelectedCheats;
        else if (option == 1) SelectedDifficulty = (Difficulty)(((int)SelectedDifficulty + direction + 4) % 4);
        else if (option == 2) SelectedMode = (GameMode)(((int)SelectedMode + direction + 2) % 2);
        else SelectedSeasons = (SeasonsMode)(((int)SelectedSeasons + direction + 3) % 3);
    }

    private void EnsureVisible(Viewport viewport)
    {
        int rows = ListBounds(viewport).Height / 60;
        _scroll = Math.Clamp(_scroll, Math.Max(0, _selected - rows + 1), _selected);
    }

    private static Rectangle ListBounds(Viewport viewport) => viewport.Height < 400
        ? new(Math.Max(10, (viewport.Width - 300) / 2), 42, Math.Min(300, viewport.Width - 20), Math.Max(60, viewport.Height - 150))
        : new(Math.Max(16, (viewport.Width - 620) / 2), 110, Math.Min(620, viewport.Width - 32),
            Math.Max(60, Math.Min(360, (viewport.Height - 390) / 60 * 60)));

    private Rectangle FieldBounds(Viewport viewport, int index) => _screen == GameState.WorldCreation ? WorldCreationLayout.Field(viewport, index) :
        new((viewport.Width - Math.Min(520, viewport.Width - 32)) / 2, viewport.Height / 2 - 110 + index * 70,
            Math.Min(520, viewport.Width - 32), 42);

    private bool UpdateWorldScreens(KeyboardState keyboard, KeyboardState previousKeyboard, MouseState mouse, MouseState previousMouse, Viewport viewport, bool click)
    {
        bool Pressed(Keys key) => keyboard.IsKeyDown(key) && previousKeyboard.IsKeyUp(key);
        if (click && (_screen is GameState.WorldCreation or GameState.WorldRename))
            for (int i = 0; i < (_screen == GameState.WorldCreation ? 3 : 1); i++)
                if (FieldBounds(viewport, i).Contains(_mouse))
                {
                    _focus = i; _selectAll = false;
                    if (i == 2) CycleSize(1);
                }
        if (_screen == GameState.WorldCreation && _focus == 2)
        {
            if (Pressed(Keys.Left)) CycleSize(-1);
            if (Pressed(Keys.Right)) CycleSize(1);
        }
        if (_screen == GameState.WorldCreation)
        {
            for (int option = 0; option < 4; option++)
                if (click && WorldCreationLayout.Option(viewport, option).Contains(_mouse))
                { _focus = option + 3; CycleCreationOption(option, 1); return true; }
            if (_focus is >= 3 and < 7)
            {
                if (Pressed(Keys.Left)) CycleCreationOption(_focus - 3, -1);
                if (Pressed(Keys.Right) || Pressed(Keys.Space) || Pressed(Keys.Enter)) CycleCreationOption(_focus - 3, 1);
                if (Pressed(Keys.Enter)) return true;
            }
        }
        if (_screen == GameState.WorldSelection)
        {
            Rectangle area = ListBounds(viewport);
            int rows = area.Height / 60;
            _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _worlds.Count - rows));
            if (area.Contains(_mouse))
            {
                _scroll = Math.Clamp(_scroll - (mouse.ScrollWheelValue - previousMouse.ScrollWheelValue) / 120,
                    0, Math.Max(0, _worlds.Count - rows));
                int row = (_mouse.Y - area.Y) / 60 + _scroll;
                if (click && row < _worlds.Count) { _selected = row; _focus = 0; _message = ""; }
            }
        }
        return false;
    }

    private void DrawWorldScreens(Viewport viewport, int scale)
    {
        if (_screen == GameState.WorldCreation)
        {
            DrawField(viewport, 0, "WORLD NAME", NameText, "ENTER A NAME", scale);
            DrawField(viewport, 1, "SEED (OPTIONAL)", SeedText, "RANDOM", scale);
            DrawField(viewport, 2, "WORLD SIZE - CLICK OR LEFT/RIGHT", SelectedSize.Dimensions(), "", scale);
            for (int option = 0; option < 4; option++)
            {
                Rectangle bounds = WorldCreationLayout.Option(viewport, option);
                string label = option == 0 ? "ALLOW CHEATS" : option == 1 ? "DIFFICULTY" : option == 2 ? "GAMEMODE" : "SEASONS";
                string value = option switch
                {
                    0 => SelectedCheats ? "ON" : "OFF", 1 => SelectedDifficulty.ToString(), 2 => SelectedMode.ToString(),
                    _ => SelectedSeasons == SeasonsMode.NuclearWinter ? "Nuclear Winter" : SelectedSeasons.ToString()
                };
                MenuChrome.Control(_sprites, _pixel, bounds, bounds.Contains(_mouse), keyboardFocus: _keyboardNavigation && _focus == option + 3);
                Text(label, bounds.Center.X - label.Length * 3 * scale, bounds.Center.Y - 8 * scale, scale, Color.LightGray);
                Text(value, bounds.Center.X - value.Length * 3 * scale, bounds.Center.Y + 2 * scale, scale, Color.White);
            }
            DrawSeasonsWarning(viewport, scale);
            if (WorldCreationLayout.NoticeVisible(_screen, SelectedSize))
            {
                var size = new Point(viewport.Width, viewport.Height);
                if (_noticeSize != size) { _noticeSize = size; _noticeLines = WorldCreationLayout.Lines(viewport); }
                Rectangle panel = WorldCreationLayout.Notice(viewport);
                Fill(panel, Color.Black * .6f);
                for (int row = 0; row < _noticeLines.Length; row++)
                    Text(_noticeLines[row], panel.X + 8, panel.Y + 6 + row * 10 * WorldCreationLayout.NoticeScale(viewport),
                        WorldCreationLayout.NoticeScale(viewport), new Color(220, 203, 151));
            }
        }
        if (_screen == GameState.WorldRename)
        {
            Center(PixelFont.Fit(ManagedWorld.Name, 48), viewport, viewport.Height / 2 - 160, scale, Color.LightGray);
            DrawField(viewport, 0, "NEW WORLD NAME", NameText, "ENTER A NAME", scale);
        }
        if (_screen == GameState.WorldDeleteConfirmation)
        {
            Center("PERMANENTLY DELETE THIS WORLD?", viewport, viewport.Height / 2 - 110, scale, Color.White);
            Center(ManagedWorld.Name, viewport, viewport.Height / 2 - 65, scale, Color.LightGoldenrodYellow);
            Center("THIS CANNOT BE UNDONE.", viewport, viewport.Height / 2 - 20, scale, Color.Salmon);
        }
        if (_screen == GameState.WorldSelection)
        {
            Rectangle area = ListBounds(viewport);
            MenuChrome.Control(_sprites, _pixel, area, inset: true);
            int rows = area.Height / 60;
            if (_worlds.Count == 0) Center("NO SAVED WORLDS YET", viewport, area.Y + 22, scale, Color.LightGray);
            for (int row = 0; row < rows && row + _scroll < _worlds.Count; row++)
            {
                int index = row + _scroll;
                var bounds = new Rectangle(area.X + 2, area.Y + row * 60 + 2, area.Width - 4, 56);
                MenuChrome.Control(_sprites, _pixel, bounds, bounds.Contains(_mouse), keyboardFocus: index == _selected);
                Text(PixelFont.Fit(_worlds[index].Name, (bounds.Width - 16) / (6 * scale)), bounds.X + 8, bounds.Y + 8, scale, Color.White);
                Text(PixelFont.Fit(_worldDetails[index], (bounds.Width - 16) / 6), bounds.X + 8, bounds.Y + 35, 1,
                    _worlds[index].Error == null ? Color.LightGray : Color.Salmon);
            }
        }
    }

    private void DrawSeasonsWarning(Viewport viewport, int scale)
    {
        Rectangle icon = WorldCreationLayout.SeasonsWarningIcon(viewport);
        bool hovered = icon.Contains(_mouse);
        Color gold = hovered ? Color.LightGoldenrodYellow : MdsmUiStyle.Accent;
        int triangleHeight = icon.Height - 3;
        for (int row = 0; row < triangleHeight; row++)
        {
            int halfWidth = row * (icon.Width / 2 - 1) / (triangleHeight - 1);
            Fill(new(icon.Center.X - halfWidth, icon.Top + 1 + row, 2 * halfWidth + 1, 1), gold);
        }
        Fill(new(icon.Center.X - 1, icon.Top + 5, 2, icon.Height - 13), MdsmUiStyle.Edge);
        Fill(new(icon.Center.X - 1, icon.Bottom - 6, 2, 2), MdsmUiStyle.Edge);

        if (!hovered) return;
        Rectangle tooltip = WorldCreationLayout.SeasonsTooltip(viewport);
        MenuChrome.Control(_sprites, _pixel, tooltip, inset: true);
        Text(WorldCreationLayout.SeasonsWarning, tooltip.X + 6, tooltip.Y + 4, scale, Color.White);
    }

    private void DrawField(Viewport viewport, int index, string label, string value, string placeholder, int scale)
    {
        Rectangle bounds = FieldBounds(viewport, index);
        Text(label, bounds.X, bounds.Y - (bounds.Height < 30 ? 9 : 22), scale, Color.LightGray);
        MenuChrome.Control(_sprites, _pixel, bounds, bounds.Contains(_mouse), inset: true, keyboardFocus: _keyboardNavigation && _focus == index);
        if (_selectAll && _focus == index)
            Fill(new Rectangle(bounds.X + 7, bounds.Y + 8, bounds.Width - 14, bounds.Height - 16), new Color(55, 75, 100));
        string display = value.Length == 0 ? placeholder : value;
        display = PixelFont.Fit(display, (bounds.Width - 28) / (6 * scale));
        Text(display, bounds.X + 8, bounds.Y + (bounds.Height < 30 ? 7 : 13), scale, value.Length == 0 ? Color.Gray : Color.White);
        if (_focus == index && index < 2)
            Fill(new Rectangle(bounds.X + 8 + (value.Length == 0 ? 0 : display.Length) * 6 * scale, bounds.Y + (bounds.Height < 30 ? 5 : 10), scale, bounds.Height < 30 ? 12 : 18), Color.White);
    }
}
