using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using MDSM.Core;

namespace MDSM.UI;

internal static class MenuInformation
{
    private static readonly string[] Controls =
    {
        "W / A / S / D - Move",
        "Mouse movement - Look around",
        "Left mouse (hold) - Mine / break blocks or punch passive mobs",
        "Right mouse - Use table/chest/furnace, place block or eat",
        "Shift+Right mouse - Place held block against functional blocks",
        "Right mouse a Metalworking Bench or Brick Kiln - Open station",
        "Right mouse while holding a Mortar and Pestle - Grind / mix dyes",
        "Shears: Right mouse a Sheep to collect wool; hold Left mouse on Leaves",
        "Right mouse an adult to breed. Cows and sheep take Wheat.",
        "Pigs take Carrots or Potatoes. Chickens take Wheat Seeds.",
        "Right mouse with a Lead - Leash a passive mob",
        "Right mouse a Fence - Tie or untie leads",
        "Right mouse a leashed mob with an empty hand or Lead - Release it",
        "Hoe: Right mouse Dirt / Grass; Seeds: Right mouse Farmland",
        "Bucket: Right mouse source to collect; filled bucket places source",
        "Right mouse a Door or Gate - Open / close",
        "Right mouse a Bed - Sleep when sunlight is 11 or lower",
        "Sleeping: Leave bed button / Escape / E - Cancel",
        "Bow: hold Right mouse to draw; release to fire (needs arrows)",
        "Space - Jump (hold to repeat) / hold to swim upward",
        "Left Shift (hold) - Crouch",
        "Left Alt - Toggle sprint with Running Boots equipped",
        "Creative flight: Space - Ascend / Left Shift - Descend",
        "Creative: double-tap Space - Toggle flight / normal gravity",
        "Left / Right Ctrl - Toggle faster flight in Creative only",
        "E - Open / close inventory",
        "Q - Drop one held item; Shift+Q - Drop held stack",
        "T - Open command bar; Enter - Run; Escape - Close",
        "Command bar: /help - Syntax and IDs; Up / Down - History",
        "Command bar: Tab / Shift+Tab - Complete / cycle suggestions",
        "Right mouse a Sign - Edit text; Enter / arrows - Select line",
        "Signs: Escape or Done - Finish editing",
        "Snowball: Right mouse - Throw (knockback, no damage)",
        "Flint and Steel: Right mouse - Ignite; Left mouse Fire - Extinguish",
        "1-9 or numpad 1-9 - Select hotbar slot",
        "Mouse wheel - Down: next slot / Up: previous slot",
        "Creative: Middle mouse - Pick targeted block (preserves inventory)",
        "F1 - Toggle HUD visibility",
        "F2 - Take screenshot",
        "F3 - Toggle debug overlay",
        "Escape - Pause / resume or close interface",
        "F10 or gamepad Back - Save and quit",
        "",
        "INVENTORY",
        "Left click slot - Pick up / place / merge / swap stack",
        "Right click slot - Take half / place one item",
        "Shift+Left click slot - Quick transfer stack / equip armor",
        "Shift+Left click crafting result - Craft all that fits",
        "Click crafting result - Craft once (cursor must have room)",
        "Armor slots: place matching Helmet / Chestplate / Leggings / Boots",
        "Right mouse with held armor - Equip or swap matching piece",
        "Left click outside panel - Drop cursor stack",
        "Q / Shift+Q - Drop one / stack from cursor or hovered real slot",
        "Creative browser: Left click - Grant one / Shift+Left click - Full stack",
        "Creative inventory: Shift+X - Quick-delete hovered slot or cursor stack",
        "Creative browser: mouse wheel - Scroll items",
        "Creative browser: click Search and type an item name or ID",
        "",
        "MENUS",
        "Mouse click - Select / activate",
        "Up / Down / Tab / Shift+Tab - Navigate",
        "Enter - Activate / Escape - Back",
        "World list: Up / Down or mouse wheel - Browse",
        "Text fields: Ctrl+A - Select all; Backspace - Erase",
        "World size: Left / Right or click - Change size",
        "FPS slider: Drag or Left / Right - Adjust by 1",
        "FPS slider: Home / End - Minimum / maximum",
        "Uncapped FPS: Click / Space / Enter - Toggle",
        "View Bobbing: Click / Space / Enter - Toggle",
        "Difficulty / Game Mode: Click, Left/Right, Space or Enter - Cycle",
        "Controls / About: Wheel / Up / Down / Page Up / Page Down / Home / End - Scroll"
    };

    private static readonly string[] About =
    {
        "MDSM (Mojang Don't Sue Me) is a voxel sandbox game, inspired in part by Minecraft's \"golden age\" period of Alpha - Beta, and is still in active development. Though the game undoubtedly takes many of its inspirations from Minecraft, it is not intended to be a simple clone, and is quickly developing its own distinct identity as more content is added.",
        "",
        "I, Mark Arnold, known as Rusty or Roasteroasting on various platforms, am the project author. ",
        "",
        "The codebase is a mix of human code, and AI-assisted code with human oversight. Some textures are AI-generated, but these are effectively considered placeholders and will be replaced with human-drawn textures in time."
    };

    public static bool IsInformation(GameState state) => state is GameState.Controls or GameState.About;
    public static int Scale(Viewport viewport) => viewport.Width >= 900 ? 2 : 1;
    public static int LineHeight(Viewport viewport) => 11 * Scale(viewport);
    public static Rectangle Content(Viewport viewport) => new(
        Math.Max(16, (viewport.Width - 760) / 2), 58,
        Math.Min(760, Math.Max(32, viewport.Width - 32)), Math.Max(11, viewport.Height - 134));
    public static Rectangle Back(Viewport viewport) => new(
        (viewport.Width - Math.Min(300, viewport.Width - 32)) / 2, viewport.Height - 46,
        Math.Min(300, viewport.Width - 32), 34);
    public static Rectangle TextArea(Viewport viewport)
    {
        Rectangle area = Content(viewport);
        int padding = 8 * Scale(viewport);
        return new(area.X + padding, area.Y + padding,
            Math.Max(1, area.Width - 2 * padding), Math.Max(1, area.Height - 2 * padding));
    }
    public static int VisibleRows(Viewport viewport) => Math.Max(1, TextArea(viewport).Height / LineHeight(viewport));

    // Rebuilt only on menu entry or resize, never once per rendered frame.
    public static string[] Lines(GameState state, Viewport viewport)
    {
        if (!IsInformation(state)) throw new ArgumentException("Expected an information screen.", nameof(state));
        int width = Math.Max(1, TextArea(viewport).Width / (6 * Scale(viewport)));
        var lines = new List<string>();
        foreach (string paragraph in state == GameState.Controls ? Controls : About)
        {
            string remaining = paragraph;
            while (remaining.Length > width)
            {
                int length = remaining.LastIndexOf(' ', width - 1, width);
                if (length <= 0) length = width;
                lines.Add(remaining[..length]);
                remaining = remaining[length..].TrimStart();
            }
            lines.Add(remaining);
        }
        return lines.ToArray();
    }
}
