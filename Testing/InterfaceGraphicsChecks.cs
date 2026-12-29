using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

using MDSM.Core;
using MDSM.Rendering;
using MDSM.Input;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.UI;
using MDSM.Worlds;

namespace MDSM.Testing;

// Optional real DesktopGL verification; synthetic input, isolated saves/preferences.
internal static class InterfaceGraphicsChecks
{
    public static int Run(bool includeLegacySuites = false) => RunMode(includeLegacySuites ? Mode.All : Mode.InterfaceOnly);
    public static int RunLegacySuites() => RunMode(Mode.LegacyOnly);

    private enum Mode { InterfaceOnly, LegacyOnly, All }

    private static int RunMode(Mode mode)
    {
        string parent = Path.GetFullPath(AppContext.BaseDirectory);
        string root = Path.Combine(parent, ".mdsm-interface-check-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var game = new CheckGame(root, mode);
            game.Run();
            Require(game.Verified, "Graphics checks did not finish.");
            Console.WriteLine(mode == Mode.LegacyOnly
                ? "PASS: Survival, refinement, hostile model, torch, pane/door, completion and Creative GPU suites."
                : "PASS: Final-frame PNG pixels/dimensions/orientation, F1/F3, held items, menus, resizing, FPS modes, and screenshot failures.");
            return 0;
        }
        catch (Exception exception) { Console.Error.WriteLine(exception); return 1; }
        finally
        {
            if (Path.GetDirectoryName(Path.GetFullPath(root)) != Path.TrimEndingDirectorySeparator(parent)) throw new InvalidOperationException("Cleanup escaped root.");
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class CheckGame : Game1
    {
        private readonly string _root;
        private readonly Mode _mode;
        private int _frame, _shots;
        private bool _capture;
        private Color[] _withHud, _hidden;
        private Color[] _regressionHidden, _regressionVisible;
        private Color[] _resizeBaseline;
        private int _resizeDraws;
        private readonly List<(string Path, Color[] Pixels, int Width, int Height)> _regressionShots = new();
        public bool Verified { get; private set; }
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private T Field<T>(string name) => (T)typeof(Game1).GetField(name, Private).GetValue(this);
        private object Call(string name, params object[] args) => typeof(Game1).GetMethod(name, Private).Invoke(this, args);
        private void WarmRenderer() => RenderingPerformanceChecks.Warm(Field<WorldRenderer>("_renderer"), Session.Camera);
        private GameSession Session => Field<GameSession>("_session");
        private MenuController Menu => Field<MenuController>("_menu");
        private GameSettings Settings => Field<GameSettings>("_settings");
        private PresentationInput Presentation => Field<PresentationInput>("_presentation");
        private string Shots => Path.Combine(_root, "screenshots");

        public CheckGame(string root, Mode mode) : base(new WorldSaveManager(Path.Combine(root, "Worlds")), new SettingsStore(Path.Combine(root, "settings.json")))
        {
            _root = root;
            _mode = mode;
            Content.RootDirectory = Path.Combine(AppContext.BaseDirectory, "Content");
            Components.Add(new FrameMarkers(this, () => _frame));
        }

        protected override void Update(GameTime time) { } // No physical keyboard/mouse input.
        private void Input(params Keys[] keys) => Call("ProcessInput", new KeyboardState(keys), default(MouseState), false,
            new GameTime(TimeSpan.Zero, TimeSpan.Zero), Point.Zero);
        private void Press(params Keys[] keys) { Input(); Input(keys); }
        private void Click(int button)
        {
            Input();
            Rectangle bounds = (Rectangle)typeof(MenuController).GetMethod("ButtonBounds", Private).Invoke(Menu, new object[] { GraphicsDevice.Viewport, button });
            var mouse = new MouseState(bounds.Center.X, bounds.Center.Y, 0, ButtonState.Pressed, ButtonState.Released,
                ButtonState.Released, ButtonState.Released, ButtonState.Released);
            Call("ProcessInput", default(KeyboardState), mouse, false, new GameTime(), Point.Zero);
        }
        private void VerifyCreationSizes()
        {
            Call("SetState", GameState.WorldCreation);
            Require(Menu.SelectedSize == WorldSize.Infinite, "Creation did not default to Infinite.");
            Press(Keys.Tab); Press(Keys.Tab); Press(Keys.Right);
            Require(Menu.SelectedSize == WorldSize.Large, "Legacy creation cannot be selected.");
            Press(Keys.Right);
            Require(Menu.SelectedSize == WorldSize.Infinite, "Creation size cycling exposed a retired option.");
            Call("SetState",GameState.MainMenu);Input();
            Console.WriteLine("PASS: Infinite defaults and Legacy/Infinite creation navigation.");
        }
        private void VerifyCrafting()
        {
            World world = PigChecks.Flat(); world.SetGeneratedBlock(64,1,62,BlockType.CraftingTable);
            var inventory = new Inventory(); inventory.SetSlot(0,new ItemStack(Items.RawPorkchop,1));
            inventory.SetSlot(1,new ItemStack(Items.FromBlock(BlockType.WoodenPlanks),12));
            var save = new WorldSave(world,"Crafting graphics",new Vector3(64.5f,1,64.5f),0,-.5f,inventory,Health:10);
            Call("BeginWorld",Field<WorldSaveManager>("_saves").Create(save),save); WarmRenderer(); Input();
            using(var modelTarget=new RenderTarget2D(GraphicsDevice,320,240,false,SurfaceFormat.Color,DepthFormat.Depth24))
            {
                GraphicsDevice.SetRenderTarget(modelTarget);GraphicsDevice.Clear(WorldRenderer.SkyColor);
                Field<WorldRenderer>("_renderer").Draw(Session.Camera,null);
                GraphicsDevice.SetRenderTarget(null);var pixels=new Color[320*240];modelTarget.GetData(pixels);
                int wood=0;for(int y=70;y<170;y++)for(int x=110;x<210;x++)
                    if(pixels[y*320+x].R>pixels[y*320+x].G*1.15f && pixels[y*320+x].G>pixels[y*320+x].B*1.2f)wood++;
                Require(wood>100,"Placed crafting table top/side textures did not render.");
                using(var png=File.Create(Path.Combine(AppContext.BaseDirectory,"crafting-table-world.png")))modelTarget.SaveAsPng(png,320,240);
                GraphicsDevice.Textures[0]=null;GraphicsDevice.Textures[0]=Field<TextureAtlas>("_atlas").Texture;
            }
            void MouseAt(Rectangle bounds,bool right=false,bool release=true)
            {
                if(release)Input();
                var mouse = new MouseState(bounds.Center.X,bounds.Center.Y,0,right?ButtonState.Released:ButtonState.Pressed,
                    ButtonState.Released,right?ButtonState.Pressed:ButtonState.Released,ButtonState.Released,ButtonState.Released);
                Call("ProcessInput",default(KeyboardState),mouse,false,new GameTime(),Point.Zero);
            }
            MouseAt(new Rectangle(0,0,1,1),true);
            Require(State==GameState.Inventory && Session.Crafting.Width==3 && Session.Player.Health==10 && Session.Inventory[0].Count==1,
                "Crafting table did not override food/placement through real RMB input.");
            MouseAt(InventoryLayout.Slot(GraphicsDevice.Viewport,1));
            foreach(int slot in new[]{0,1,3,4})for(int click=0;click<2;click++)MouseAt(InventoryLayout.CraftingSlot(GraphicsDevice.Viewport,3,slot),true);
            MouseAt(InventoryLayout.Output(GraphicsDevice.Viewport,3));
            Require(Session.InventoryInteraction.Cursor.Count==4 && Session.Crafting[0].Count==2,"Incompatible crafting cursor consumed inputs.");
            MouseAt(InventoryLayout.Slot(GraphicsDevice.Viewport,1));
            Rectangle output=InventoryLayout.Output(GraphicsDevice.Viewport,3);MouseAt(output);MouseAt(output,release:false);
            Require(Session.InventoryInteraction.Cursor.Count==1 && Session.Crafting[0].Count==1,"Held output click repeated crafting.");
            MouseAt(output);Require(Session.InventoryInteraction.Cursor.Count==2 && Session.Crafting.Preview.IsEmpty,"Release/repress did not craft exactly once.");
            Press(Keys.E);Require(State==GameState.Playing && Session.Inventory[2].Count==2,"Closing table lost cursor output.");
            Press(Keys.E);Require(State==GameState.Inventory && Session.Crafting.Width==2,"E did not open personal 2x2 crafting.");
            // Right-click drag: holding RMB with a cursor stack places 1 item per visited slot, never twice in one drag.
            Session.Inventory.SetSlot(4,new ItemStack(Items.FromBlock(BlockType.WoodenPlanks),10));
            Session.Inventory.SetSlot(6,new ItemStack(Items.RawPorkchop,1));
            MouseAt(InventoryLayout.Slot(GraphicsDevice.Viewport,4));
            Require(Session.InventoryInteraction.Cursor.Count==10,"Could not pick up stack for right-click drag.");
            MouseAt(InventoryLayout.CraftingSlot(GraphicsDevice.Viewport,2,0),true,release:true);
            MouseAt(InventoryLayout.CraftingSlot(GraphicsDevice.Viewport,2,1),true,release:false);
            MouseAt(InventoryLayout.CraftingSlot(GraphicsDevice.Viewport,2,2),true,release:false);
            MouseAt(InventoryLayout.CraftingSlot(GraphicsDevice.Viewport,2,3),true,release:false);
            MouseAt(InventoryLayout.CraftingSlot(GraphicsDevice.Viewport,2,1),true,release:false);
            MouseAt(InventoryLayout.Slot(GraphicsDevice.Viewport,5),true,release:false);
            MouseAt(InventoryLayout.Slot(GraphicsDevice.Viewport,6),true,release:false);
            MouseAt(InventoryLayout.Slot(GraphicsDevice.Viewport,7),true,release:false);
            Input();
            Require(Session.Crafting[0].Count==1&&Session.Crafting[1].Count==1&&Session.Crafting[2].Count==1&&Session.Crafting[3].Count==1,
                "Right-click drag did not place exactly 1 item in each visited crafting slot.");
            Require(Session.Inventory[5].Count==1&&Session.Inventory[6].Item==Items.RawPorkchop&&Session.Inventory[7].Count==1&&Session.InventoryInteraction.Cursor.Count==4,
                "Right-click drag across inventory/incompatible slots produced unexpected counts.");
            MouseAt(InventoryLayout.Slot(GraphicsDevice.Viewport,4));
            // Splitting an empty cursor with RMB and dragging while still holding must not paint items.
            MouseAt(InventoryLayout.Slot(GraphicsDevice.Viewport,4),true,release:true);
            MouseAt(InventoryLayout.Slot(GraphicsDevice.Viewport,8),true,release:false);
            Input();
            Require(Session.InventoryInteraction.Cursor.Count==2&&Session.Inventory[4].Count==2&&Session.Inventory[8].IsEmpty,
                "RMB split-drag unexpectedly placed items into another slot.");
            MouseAt(InventoryLayout.Slot(GraphicsDevice.Viewport,4));
            for(int s=0;s<4;s++)Session.Crafting.SetSlot(s,default);
            Session.Inventory.SetSlot(4,default);Session.Inventory.SetSlot(5,default);Session.Inventory.SetSlot(6,default);Session.Inventory.SetSlot(7,default);
            // Double-click item collection in inventory/crafting (with 64 cap) and slow-click non-trigger.
            void MouseAtTimed(Rectangle bounds, double elapsed)
            {
                Call("ProcessInput",default(KeyboardState),default(MouseState),false,new GameTime(TimeSpan.Zero,TimeSpan.FromSeconds(elapsed)),Point.Zero);
                var mouse = new MouseState(bounds.Center.X,bounds.Center.Y,0,ButtonState.Pressed,ButtonState.Released,ButtonState.Released,ButtonState.Released,ButtonState.Released);
                Call("ProcessInput",default(KeyboardState),mouse,false,new GameTime(TimeSpan.Zero,TimeSpan.FromSeconds(0.016)),Point.Zero);
            }
            Session.Inventory.SetSlot(4,new ItemStack(Items.Coal,20));
            Session.Inventory.SetSlot(5,new ItemStack(Items.Coal,30));
            Session.Inventory.SetSlot(6,new ItemStack(Items.Coal,25));
            Session.Crafting.SetSlot(0,new ItemStack(Items.Coal,10));
            Rectangle slot4=InventoryLayout.Slot(GraphicsDevice.Viewport,4);
            MouseAtTimed(slot4,0.5); // Click 1: pick up 20 Coal
            MouseAtTimed(slot4,0.05); // Click 2 within window: gather up to 64
            Input();
            Require(Session.InventoryInteraction.Cursor==new ItemStack(Items.Coal,64)
                && Session.Inventory[4].IsEmpty && Session.Inventory[5].IsEmpty && Session.Inventory[6]==new ItemStack(Items.Coal,11) && Session.Crafting[0]==new ItemStack(Items.Coal,10),
                "Double-click collect did not gather matching stacks up to 64.");
            // Slow second click (>0.15s) puts the stack down instead of double-clicking.
            MouseAtTimed(slot4,0.2);
            Input();
            Require(Session.InventoryInteraction.Cursor.IsEmpty && Session.Inventory[4]==new ItemStack(Items.Coal,64),
                "Slow second click did not behave as a normal placement click.");
            Session.Inventory.SetSlot(4,default);Session.Inventory.SetSlot(6,default);Session.Crafting.SetSlot(0,default);
            // Scaled inventory tooltip at 1280x720 (UI scale 3).
            using(var tipTarget=new RenderTarget2D(GraphicsDevice,1280,720,false,SurfaceFormat.Color,DepthFormat.Depth24))
            {
                var tipViewport=new Viewport(0,0,1280,720);
                Rectangle hoverSlot=InventoryLayout.Slot(tipViewport,0);
                var hoverMouse=new MouseState(hoverSlot.Center.X,hoverSlot.Center.Y,0,ButtonState.Released,ButtonState.Released,ButtonState.Released,ButtonState.Released,ButtonState.Released);
                GraphicsDevice.SetRenderTarget(tipTarget);GraphicsDevice.Clear(Color.Black);
                InventoryScreen tipScreen=Field<InventoryScreen>("_inventoryScreen");
                tipScreen.Draw(Session,hoverMouse,tipViewport);
                GraphicsDevice.SetRenderTarget(null);
                var tipPixels=new Color[1280*720];tipTarget.GetData(tipPixels);
                string tipName=Items.Name(Session.Inventory[0].Item);
                Rectangle tipBox=InventoryLayout.Tooltip(tipViewport,hoverMouse.Position,tipName.Length,InventoryLayout.TooltipScale(ClassicHudLayout.Scale(tipViewport)),out _,out int tipScale);
                Require(tipScale==2,"Expected inventory tooltip scale 2 at 1280x720.");
                int tipWhite=0;
                for(int y=tipBox.Top;y<tipBox.Bottom;y++)for(int x=tipBox.Left;x<tipBox.Right;x++)
                    if(tipPixels[y*1280+x].R>240&&tipPixels[y*1280+x].G>240&&tipPixels[y*1280+x].B>240)tipWhite++;
                Require(tipWhite>80,"Scaled inventory tooltip text did not render at UI scale.");
                using(var png=File.Create(Path.Combine(AppContext.BaseDirectory,"inventory-tooltip-1280.png")))tipTarget.SaveAsPng(png,1280,720);
            }
            void RenderGrid(int width,int w,int h,bool blocked=false)
            {
                Require(Session.TryOpenCrafting(width),"Could not switch empty crafting grids.");
                for(int y=0;y<2;y++)for(int x=0;x<2;x++)Session.Crafting.SetSlot(y*width+x,new ItemStack(Items.FromBlock(BlockType.WoodenPlanks),1));
                using var target=new RenderTarget2D(GraphicsDevice,w,h,false,SurfaceFormat.Color,DepthFormat.Depth24);
                GraphicsDevice.SetRenderTarget(target);GraphicsDevice.Clear(Color.Black);
                InventoryScreen screen=Field<InventoryScreen>("_inventoryScreen");screen.Open();if(blocked)screen.CannotClose();
                screen.Draw(Session,default,GraphicsDevice.Viewport);
                Rectangle result=InventoryLayout.Output(GraphicsDevice.Viewport,width);
                Rectangle panel=InventoryLayout.Panel(GraphicsDevice.Viewport);
                GraphicsDevice.SetRenderTarget(null);var pixels=new Color[w*h];target.GetData(pixels);
                int colored=0;for(int y=result.Top+3;y<result.Bottom-3;y++)for(int x=result.Left+3;x<result.Right-3;x++)
                    if(pixels[y*w+x].R>pixels[y*w+x].B*1.4f)colored++;
                Require(colored>5,"Crafting result pixels missing.");
                if(blocked)Require(pixels.Skip((h-12)*w).Take(w*7).Count(c=>c==Color.Salmon)>20,"Recovery message leaves the small window.");
                using(var png=File.Create(Path.Combine(AppContext.BaseDirectory,$"crafting-{width}x{width}-{w}{(blocked?"-blocked":"")}.png")))target.SaveAsPng(png,w,h);
                GraphicsDevice.Textures[0]=null;GraphicsDevice.Textures[0]=Field<TextureAtlas>("_atlas").Texture;
                Require(Session.Crafting[0].Count==1,"Rendering consumed crafting preview ingredients.");
                Require(Session.TryReturnInterfaceItems(),"Rendering fixture could not return ingredients.");
            }
            RenderGrid(2,320,240);RenderGrid(3,320,240);RenderGrid(3,1280,720);RenderGrid(3,320,240,true);
            Session.Crafting.SetSlot(0,new ItemStack(Items.FromBlock(BlockType.WoodenPlanks),3));
            Session.Crafting.Click(0,Session.InventoryInteraction,true);
            string craftingId=Session.Id;
            Call("HandleMenuAction",MenuAction.SaveAndReturn);
            Require(State==GameState.MainMenu && Session==null,"Save/return with crafting items did not close safely.");
            WorldSave restored=Field<WorldSaveManager>("_saves").Load(craftingId);
            Require(Enumerable.Range(0,36).Where(i=>restored.Inventory[i].Item==Items.FromBlock(BlockType.WoodenPlanks)).Sum(i=>restored.Inventory[i].Count)==23
                && restored.Inventory[2].Count==2 && restored.World.GetBlock(64,1,62)==BlockType.CraftingTable,"Crafting save/return lost inputs, cursor, output or table.");
            Console.WriteLine("PASS: RMB table priority, 2x2/3x3 UI slots/output, press edges, full cursor safety, E close, responsive GPU pixels and safe crafting save/return.");
        }
        private void Capture() { Press(Keys.F2); _capture = true; }
        private void Resize(int width, int height)
        {
            var graphics = Field<GraphicsDeviceManager>("_graphics");
            graphics.PreferredBackBufferWidth = width; graphics.PreferredBackBufferHeight = height;
            graphics.ApplyChanges();
        }
        private void Fixture()
        {
            var world = new World(173, WorldSize.Small, false);
            for (int z = 45; z < 78; z++)
            for (int x = 45; x < 78; x++) world.SetBlock(x, 0, z, BlockType.Bedrock);
            world.SetBlock(64, 2, 61, BlockType.Stone);
            world.SetBlock(62,1,61,BlockType.Glass);world.SetBlock(66,1,61,BlockType.Furnace);world.SetBlock(65,1,60,BlockType.Chest);
            var inventory=Inventory.CreateStarter();var bow=new ItemStack(Items.Bow,1,123);inventory.SetSlot(8,bow);
            var save = new WorldSave(world, "Interface check", new Vector3(64.5f, 1, 64.5f), 0, 0, inventory,
                Arrows:new[]{new MDSM.Entities.ArrowState(new Vector3(63,2,61),Vector3.Forward*5,.2f,3,bow.InstanceId)});
            var store = Field<WorldSaveManager>("_saves");
            Call("BeginWorld", store.Create(save), save); WarmRenderer();
        }

        protected override void Draw(GameTime time)
        {
            _frame++;
            Require(IsActive, "Graphics check window lost focus.");
            if (_frame >= 18) { DrawScreenshotRegression(time); return; }
            switch (_frame)
            {
                case 1:
                    if (_mode != Mode.InterfaceOnly)
                    {
                        ProgressionGraphicsChecks.Verify(this);
                        RefinementGraphicsChecks.Verify(this);
                        CompletionGraphicsChecks.Verify(this);
                        GameplayRefinementGraphicsChecks.Verify(this);
                        if (_mode == Mode.LegacyOnly) { Verified = true; Exit(); return; }
                    }
                    VerifyCrafting();
                    VerifyCreationSizes();
                    Click(2); Require(State == GameState.Settings, "Main menu Settings entry failed.");
                    // Video settings sub-menu (focus: 0=RD, 1=FOV, 2=Bright, 3=FPS, 4=Graphics, 5=Smooth, 6=Uncapped, 7=VSync, 8=Bobbing, 9=Back)
                    Click(0); Require(State == GameState.VideoSettings, "Video Settings sub-menu entry failed.");
                    Press(Keys.End); Require(Settings.RenderDistance == GameSettings.MaximumRenderDistance, "Render distance slider did not reach max.");
                    Press(Keys.Tab); Press(Keys.End); Require(Settings.FieldOfView == GameSettings.MaximumFov, "FOV slider did not reach max.");
                    Press(Keys.Tab); Press(Keys.Tab); Press(Keys.End); Require(Settings.FpsCap == 360, "FPS slider no longer reaches 360.");
                    Press(Keys.Tab); Press(Keys.Space); Require(!Settings.FancyGraphics, "Graphics quality toggle did not switch to Fast.");
                    Press(Keys.Tab); Press(Keys.Space); Require(Settings.SmoothLighting, "Keyboard Smooth Lighting entry failed.");
                    Press(Keys.Tab); Press(Keys.Space); Require(Settings.UncappedFps, "Uncapped toggle failed.");
                    Press(Keys.Tab); Press(Keys.Space); Require(Settings.VSync && Field<GraphicsDeviceManager>("_graphics").SynchronizeWithVerticalRetrace, "Keyboard VSync toggle failed.");
                    Press(Keys.Escape); Require(State == GameState.Settings, "Video Settings Escape skipped Settings hub.");
                    // Sound settings sub-menu (focus: 0=Master, 1=Music, 2=Effects, 3=Mobs, 4=Interface, 5=Back)
                    Click(1); Require(State == GameState.SoundSettings, "Sound Settings sub-menu entry failed.");
                    Press(Keys.Tab); Press(Keys.Home); Require(Settings.MusicVolume == 0, "Keyboard Music slider did not reach zero.");
                    Click(0); Require(State == GameState.Settings, "Sound Settings Back skipped Settings hub.");
                    // Gameplay & Input sub-menu (focus: 0=Sensitivity, 1=Difficulty, 2=Mode, 3=Back)
                    Click(2); Require(State == GameState.GameplaySettings, "Gameplay Settings sub-menu entry failed.");
                    Press(Keys.End); Require(MathF.Abs(Settings.MouseSensitivity - GameSettings.MaximumSensitivity) < 1e-4f, "Mouse sensitivity slider did not reach max.");
                    Press(Keys.Escape); Require(State == GameState.Settings, "Gameplay Settings Escape skipped Settings hub.");
                    // Controls & About
                    Click(3); Require(State == GameState.Controls, "Controls entry failed.");
                    Press(Keys.End); Require(FieldScroll() > 0, "Controls cannot scroll to last binding.");
                    Click(0); Require(State == GameState.Settings, "Controls Back skipped Settings.");
                    for (int navigation = 0; navigation < 4; navigation++) Press(Keys.Tab);
                    Press(Keys.Enter);
                    Require(State == GameState.About, "Keyboard About entry failed.");
                    Capture(); break;
                case 2:
                    Input(Keys.F2); break; // Holding must not request a second PNG.
                case 3:
                    Press(Keys.Escape); Require(State == GameState.Settings, "About Escape skipped Settings.");
                    Click(5); Require(State == GameState.MainMenu, "Settings Back lost main-menu origin.");
                    Require(Settings.FpsCap == 360 && Settings.UncappedFps, "Information navigation changed FPS preferences.");
                    GameSettings persisted = new SettingsStore(Path.Combine(_root, "settings.json")).Load();
                    Require(persisted.FpsCap == 360 && persisted.UncappedFps && persisted.VSync && persisted.SmoothLighting && persisted.MusicVolume == 0
                        && persisted.RenderDistance == GameSettings.MaximumRenderDistance && persisted.FieldOfView == GameSettings.MaximumFov
                        && !persisted.FancyGraphics && MathF.Abs(persisted.MouseSensitivity - GameSettings.MaximumSensitivity) < 1e-4f,
                        "Settings navigation did not preserve persisted preferences.");
                    Settings.VSync = false; Call("ApplyPresentationSettings");
                    Settings.UncappedFps = false; Settings.FpsCap = 60;
                    Settings.RenderDistance = GameSettings.DefaultRenderDistance; Settings.FieldOfView = GameSettings.DefaultFov;
                    Settings.MouseSensitivity = GameSettings.DefaultSensitivity; Settings.FancyGraphics = true;
                    Require(Field<GlFramePacer>("_framePacer").Available, "OpenGL frame pacer did not initialize.");
                    Fixture(); Capture(); break;
                case 4:
                    Input(Keys.F2); break;
                case 5:
                    Settings.FpsCap = 144; Press(Keys.F3);
                    Require(Presentation.DebugVisible, "F3 failed to enable debug."); Capture(); break;
                case 6:
                    Settings.FpsCap = 240; Press(Keys.F1); Press(Keys.D2);
                    Require(!Presentation.HudVisible && Presentation.DebugEnabled && Session.Inventory.SelectedSlot == 1,
                        "F1 disabled selection or reset debug."); Capture(); break;
                case 7:
                    Settings.FpsCap = 360; Press(Keys.F3); Press(Keys.D3);
                    Require(!Presentation.DebugEnabled && !Presentation.DebugVisible, "Hidden F3 toggle failed."); Capture(); break;
                case 8:
                    Settings.UncappedFps = true; Press(Keys.F1);
                    Session.Inventory.SetSlot(8, default); Press(Keys.D9);
                    Require(Presentation.HudVisible && !Presentation.DebugVisible, "Restoring HUD reset F3."); Capture(); break;
                case 9:
                    Resize(801, 603); Press(Keys.F3); Capture(); break;
                case 10:
                    Resize(320, 240); Press(Keys.Escape); Click(3); Click(3);
                    Require(State == GameState.Controls && IsMouseVisible, "Pause Settings Controls resumed or captured gameplay.");
                    Press(Keys.End); Require(FieldScroll() > 0, "Small Controls cannot scroll."); Capture(); break;
                case 11:
                    Click(0); Click(4); Press(Keys.End);
                    Require(State == GameState.About && IsMouseVisible, "Pause About entry/cursor failed."); Capture(); break;
                case 12:
                    Click(0); Click(5); Require(State == GameState.Paused, "Settings Back lost pause origin.");
                    Require(Settings.FpsCap == 360 && Settings.UncappedFps && Session.Player.Position == new Vector3(64.5f, 1, 64.5f),
                        "Menus changed FPS preferences or simulated gameplay.");
                    Click(0); Require(State == GameState.Playing && !IsMouseVisible, "Resume failed to capture mouse.");
                    Resize(1280, 720); Press(Keys.D1); Capture(); break;
                case 13:
                    Press(Keys.E); Require(State == GameState.Inventory, "Inventory failed."); Capture(); break;
                case 14:
                    Session.Player.ApplyDamage(20); Input(); Require(State == GameState.Death, "Death screen failed."); Capture(); break;
                case 15:
                    Directory.Move(Shots, Shots + ".saved"); File.WriteAllText(Shots, "block directory creation");
                    Press(Keys.F2); break;
                case 16:
                    string message = (string)typeof(MenuController).GetField("_message", Private).GetValue(Menu);
                    Require(State == GameState.Death && message.StartsWith("SCREENSHOT NOT SAVED.", StringComparison.Ordinal),
                        "Screenshot failure crashed or lacked feedback.");
                    Input(Keys.F2); File.Delete(Shots); Directory.Move(Shots + ".saved", Shots); break;
                case 17:
                    Capture(); break;
            }
            base.Draw(time);
            string[] files = Directory.Exists(Shots) ? Directory.GetFiles(Shots, "*.png") : Array.Empty<string>();
            if (_frame is 15 or 16) return; // Intentionally unavailable/restored directory.
            Require(files.Length == _shots + (_capture ? 1 : 0), "Screenshot press repeated, overwrote a file, or was missed.");
            if (!_capture) return;
            _capture = false; _shots++;
            int width = GraphicsDevice.PresentationParameters.BackBufferWidth, height = GraphicsDevice.PresentationParameters.BackBufferHeight;
            Require(width == Window.ClientBounds.Width && height == Window.ClientBounds.Height, "Backbuffer does not match client area.");
            var expected = new Color[width * height]; GraphicsDevice.GetBackBufferData(expected);
            using (var stream = File.OpenRead(files.OrderBy(path => File.GetLastWriteTimeUtc(path)).Last()))
            using (var png = Texture2D.FromStream(GraphicsDevice, stream))
            {
                Require(png.Width == width && png.Height == height, "Screenshot was resized or cropped.");
                var actual = new Color[expected.Length]; png.GetData(actual);
                Require(actual.AsSpan().SequenceEqual(expected), "PNG differs from composed backbuffer: orientation, stale frame, or pixel conversion.");
            }
            if (_frame == 3) _withHud = expected;
            if (_frame == 6)
            {
                _hidden = expected;
                Require(expected[height / 2 * width + width / 2] != Color.White, "F1 left the crosshair visible.");
                Require(!expected.AsSpan().SequenceEqual(_withHud), "F1 did not change rendering.");
                for (int y = 8; y < 80; y++)
                for (int x = 8; x < 590; x++) Require(expected[y * width + x] == _withHud[y * width + x], "Permanent controls overlay remains.");
            }
            if (_frame == 7)
                Require(expected.AsSpan(width * 5).SequenceEqual(_hidden.AsSpan(width * 5)), "Hidden HUD/debug/held item still rendered.");
            Console.WriteLine($"PASS: Frame {_frame}, {State}, {width}x{height}, HUD {Presentation.HudVisible}, debug {Presentation.DebugEnabled}, exact PNG pixels.");
        }

        private int FieldScroll() => (int)typeof(MenuController).GetField("_informationScroll", Private).GetValue(Menu);

        private void DrawScreenshotRegression(GameTime time)
        {
            // SpriteBatch markers and PNG decoding both change texture bindings.
            // Keep them out of consecutive frames, otherwise they mask this bug.
            if (_frame == 18)
            {
                Components.OfType<FrameMarkers>().Single().Visible = false;
                Fixture();
                if (Presentation.DebugEnabled) Press(Keys.F3);
                if (Presentation.HudVisible) Press(Keys.F1);
            }
            if (_frame is 23 or 27 or 30) Press(Keys.F1);
            if (_frame == 31 && _resizeDraws++ == 0) { Resize(801, 603); Press(Keys.F1); }
            if (_frame == 36) { Directory.Move(Shots, Shots + ".saved"); File.WriteAllText(Shots, "blocked"); }
            bool capture = _frame is 19 or 21 or 25 or 28 or 30 or 32 or 34 or 38;
            if (capture || _frame == 36) Press(Keys.F2);
            else Input();

            base.Draw(time);
            int width = GraphicsDevice.PresentationParameters.BackBufferWidth, height = GraphicsDevice.PresentationParameters.BackBufferHeight;
            var pixels = new Color[width * height];
            GraphicsDevice.GetBackBufferData(pixels);
            if (_frame == 31)
            {
                // X11 can apply the drawable resize after the first draw. Establish the
                // reference before the first screenshot, with matching size and pixels.
                bool resized = width == 801 && height == 603
                    && Window.ClientBounds.Width == width && Window.ClientBounds.Height == height;
                if (resized && _resizeBaseline != null && pixels.AsSpan().SequenceEqual(_resizeBaseline))
                    _regressionHidden = pixels;
                else
                {
                    Require(_resizeDraws < 120, "Resized backbuffer did not stabilize before screenshot capture.");
                    _resizeBaseline = resized ? pixels : null;
                    _frame--;
                }
                return;
            }
            if (_frame == 18) _regressionHidden = pixels;
            if (_frame == 24) _regressionVisible = pixels;
            // Allow one frame when showing the HUD to obtain a clean visible baseline.
            if (_frame != 23 && _frame != 40)
            {
                Color[] expected = Presentation.HudVisible ? _regressionVisible : _regressionHidden;
                Require(expected != null && pixels.AsSpan().SequenceEqual(expected),
                    $"Screenshot changed world rendering on frame {_frame}, HUD {Presentation.HudVisible}.");
            }
            if (capture)
            {
                string[] files = Directory.GetFiles(Shots, "*.png");
                Require(files.Length == ++_shots, "Regression screenshot was missed or repeated.");
                _regressionShots.Add((files.OrderBy(File.GetLastWriteTimeUtc).Last(), pixels, width, height));
            }
            if (_frame == 37) { File.Delete(Shots); Directory.Move(Shots + ".saved", Shots); }
            if (_frame != 40) return;

            // Only decode after the following frames have been compared to their
            // pre-capture baselines, so texture readback cannot repair/mask a failure.
            foreach (var shot in _regressionShots)
            {
                using var stream = File.OpenRead(shot.Path);
                using var png = Texture2D.FromStream(GraphicsDevice, stream);
                Require(png.Width == shot.Width && png.Height == shot.Height, "Regression PNG resolution changed.");
                var actual = new Color[shot.Pixels.Length]; png.GetData(actual);
                Require(actual.AsSpan().SequenceEqual(shot.Pixels), "Regression PNG pixels changed.");
            }
            Console.WriteLine("PASS: Consecutive unmodified frames remain pixel-identical after repeated/alternating F1/F2, resize, and failed capture; all 8 regression PNGs match.");
            Verified = true; Exit();
        }
    }

    // Asymmetric final-pass corner pixels plus a frame marker detect flipped rows,
    // incomplete composition, and stale captures. These exist only in this check.
    private sealed class FrameMarkers : DrawableGameComponent
    {
        private readonly Func<int> _frame;
        private SpriteBatch _sprites;
        private Texture2D _pixel;
        public FrameMarkers(Game game, Func<int> frame) : base(game) => _frame = frame;
        protected override void LoadContent()
        {
            _sprites = new SpriteBatch(GraphicsDevice); _pixel = new Texture2D(GraphicsDevice, 1, 1); _pixel.SetData(new[] { Color.White });
        }
        public override void Draw(GameTime time)
        {
            Viewport v = GraphicsDevice.Viewport;
            _sprites.Begin(samplerState: SamplerState.PointClamp);
            _sprites.Draw(_pixel, new Rectangle(0, 0, 7, 3), Color.Red);
            _sprites.Draw(_pixel, new Rectangle(v.Width - 5, 0, 5, 4), Color.Lime);
            _sprites.Draw(_pixel, new Rectangle(0, v.Height - 4, 3, 4), Color.Blue);
            _sprites.Draw(_pixel, new Rectangle(v.Width - 4, v.Height - 2, 4, 2), Color.Yellow);
            _sprites.Draw(_pixel, new Rectangle(v.Width / 2, 0, 7, 3), new Color(_frame(), 37, 93));
            _sprites.End();
        }
        protected override void UnloadContent() { _sprites.Dispose(); _pixel.Dispose(); }
    }
}
