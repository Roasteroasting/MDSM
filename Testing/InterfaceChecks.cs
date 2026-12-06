using System;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

using MDSM.Core;
using MDSM.Input;
using MDSM.Rendering;
using MDSM.UI;

namespace MDSM.Testing;

internal static class InterfaceChecks
{
    public static void PresentationKeys()
    {
        var input = new PresentationInput();
        KeyboardState previous = default;
        void Update(params Keys[] keys)
        {
            var current = new KeyboardState(keys);
            input.Update(current, previous, true, true);
            previous = current;
        }
        Require(input.HudVisible && !input.DebugEnabled && !input.TakeScreenshotRequest(), "Presentation defaults changed.");
        Update(Keys.F3); Require(input.DebugVisible, "F3 did not enable debug.");
        Update(Keys.F1); Require(!input.HudVisible && input.DebugEnabled && !input.DebugVisible, "F1 reset F3 state.");
        for (int i = 0; i < 10000; i++) Update(Keys.F1);
        Require(!input.HudVisible, "Held F1 toggled repeatedly.");
        Update(); Update(Keys.F1); Require(input.DebugVisible, "Restoring HUD lost enabled debug.");
        Update(); Update(Keys.F1); Update(Keys.F3);
        Require(!input.DebugEnabled && !input.DebugVisible, "F3 could not change while HUD hidden.");
        Update(Keys.F1); Require(input.HudVisible && !input.DebugVisible, "HUD restored disabled debug.");
        Update(Keys.F2); Require(input.TakeScreenshotRequest() && !input.TakeScreenshotRequest(), "F2 request was lost or consumed twice.");
        for (int i = 0; i < 10000; i++) { Update(Keys.F2); Require(!input.TakeScreenshotRequest(), "Held F2 repeated capture."); }
        Update(); Update(Keys.F2); Require(input.TakeScreenshotRequest(), "Second F2 press failed.");
        input.Update(new KeyboardState(Keys.F1, Keys.F2, Keys.F3), default, false, true);
        Require(input.HudVisible && !input.DebugEnabled && !input.TakeScreenshotRequest(), "Inactive window processed shortcuts.");
        input.Update(new KeyboardState(Keys.F1, Keys.F2, Keys.F3), default, true, false);
        Require(input.HudVisible && !input.DebugEnabled && input.TakeScreenshotRequest(), "Menu screenshots or world-only toggles failed.");
    }

    public static void ScreenshotFiles()
    {
        string parent = Path.GetFullPath(AppContext.BaseDirectory);
        string root = Path.Combine(parent, ".mdsm-screenshot-check-" + Guid.NewGuid().ToString("N"));
        // A fixed PNG fixture tests file handling without needing a graphics device.
        // Full framebuffer dimensions/orientation/pixels are checked by DesktopGL.
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a+XcAAAAASUVORK5CYII=");
        try
        {
            var shots = new ScreenshotCapture(Path.Combine(root, "screenshots"));
            Require(!Directory.Exists(shots.RootDirectory), "Screenshot directory should be lazy.");
            var timestamp = new DateTime(2026, 10, 25, 17, 30, 45);
            for (int i = 0; i < 12; i++)
            {
                string file = shots.WritePng(stream => stream.Write(png), timestamp);
                Require(Path.GetDirectoryName(file) == shots.RootDirectory && Path.GetExtension(file) == ".png"
                    && File.ReadAllBytes(file).AsSpan().SequenceEqual(png), "PNG was altered or saved outside screenshots.");
            }
            Require(Directory.GetFiles(shots.RootDirectory).Length == 12, "Colliding timestamps overwrote screenshots.");
            try { shots.WritePng(stream => { stream.WriteByte(0); throw new IOException("Injected encoder failure."); }, timestamp); }
            catch (IOException) { }
            Require(Directory.GetFiles(shots.RootDirectory).Length == 12
                && Directory.GetFiles(shots.RootDirectory).All(path => File.ReadAllBytes(path).AsSpan().SequenceEqual(png)),
                "Failed encoding left a partial image or damaged a prior shot.");
            string blocker = Path.Combine(root, "not-a-directory"); File.WriteAllText(blocker, "untouched");
            try
            {
                new ScreenshotCapture(Path.Combine(blocker, "screenshots")).WritePng(stream => stream.Write(png), timestamp);
                throw new InvalidOperationException("Invalid screenshot directory accepted.");
            }
            catch (IOException) { }
            Require(File.ReadAllText(blocker) == "untouched", "Failed directory creation modified another file.");
        }
        finally
        {
            if (Path.GetDirectoryName(Path.GetFullPath(root)) != Path.TrimEndingDirectorySeparator(parent)) throw new InvalidOperationException("Cleanup escaped root.");
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    public static void InformationAndLayouts()
    {
        foreach (Point size in new[] { new Point(320, 240), new Point(640, 480), new Point(801, 603), new Point(1280, 720), new Point(2560, 1080) })
        {
            var viewport = new Viewport(0, 0, size.X, size.Y);
            Rectangle controlsBtn = SettingsLayout.Information(viewport, 0), aboutBtn = SettingsLayout.Information(viewport, 1);
            Require(controlsBtn.Bottom < aboutBtn.Top && aboutBtn.Bottom < SettingsLayout.Back(viewport).Top
                && controlsBtn.Left >= 0 && aboutBtn.Right <= size.X && !controlsBtn.Intersects(aboutBtn), "Settings information buttons overlap.");
            foreach (GameState state in new[] { GameState.Controls, GameState.About })
            {
                Rectangle area = MenuInformation.Content(viewport), back = MenuInformation.Back(viewport);
                string[] lines = MenuInformation.Lines(state, viewport);
                Require(area.Bottom + 16 < back.Top && back.Bottom <= size.Y
                    && MenuInformation.VisibleRows(viewport) * MenuInformation.LineHeight(viewport) <= MenuInformation.TextArea(viewport).Height,
                    "Information text / scrolling hint / Back overlap.");
                Require(lines.All(line => line.Length * 6 * MenuInformation.Scale(viewport) <= MenuInformation.TextArea(viewport).Width), "Information text leaves the panel.");
                string text = string.Join(' ', lines);
                Rectangle textArea=MenuInformation.TextArea(viewport);
                Require(area.Contains(textArea)&&textArea.Top-area.Top>=8*MenuInformation.Scale(viewport)
                    &&area.Bottom-textArea.Bottom>=8*MenuInformation.Scale(viewport),"Information text overlaps the inset border.");
                if (state == GameState.About)
                {
                    var paragraphs=new System.Collections.Generic.List<string>();
                    var current=new System.Collections.Generic.List<string>();
                    foreach(string line in lines){if(line.Length==0){paragraphs.Add(string.Join(" ",current));current.Clear();}else current.Add(line);}
                    paragraphs.Add(string.Join(" ",current));
                    Require(PixelFont.Ink('\"',0,1)&&PixelFont.Ink('\"',0,3)&&!PixelFont.Ink('\"',0,2),"About quotation marks use a missing-glyph fallback.");
                    Require(paragraphs.SequenceEqual(new[]{
                        "MDSM (Mojang Don't Sue Me) is a voxel sandbox game, inspired in part by Minecraft's \"golden age\" period of Alpha - Beta, and is still in active development. Though the game undoubtedly takes many of its inspirations from Minecraft, it is not intended to be a simple clone, and is quickly developing its own distinct identity as more content is added.",
                        "I, Mark Arnold, known as Rusty or Roasteroasting on various platforms, am the project author. ",
                        "The codebase is a mix of human code, and AI-assisted code with human oversight. Some textures are AI-generated, but these are effectively considered placeholders and will be replaced with human-drawn textures in time."
                    }),"About text differs from the author's supplied paragraphs.");
                }
                else
                    foreach (string phrase in new[] { "W / A / S / D", "Mouse movement", "Left mouse (hold)", "Right mouse", "Space - Jump",
                        "Left Shift (hold)", "E - Open / close inventory", "1-9 or numpad 1-9", "Mouse wheel", "F1", "F2", "F3", "Escape", "F10",
                        "Right click slot", "Left click outside panel", "Ctrl+A", "FPS slider" })
                        Require(text.Contains(phrase, StringComparison.Ordinal), "Implemented binding is undocumented: " + phrase);
            }
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
