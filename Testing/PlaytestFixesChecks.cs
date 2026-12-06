using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Input;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.UI;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class PlaytestFixesChecks
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static readonly (string Name, Action Check)[] All =
    {
        ("Playtest fixes offline: host color layout, quoted commands, wrong-tool mining, arrow drops, Shift+X, uncapped flight, pick-block and non-full block UVs", RunOffline),
        ("Multiplayer loopback playtest fixes: host color sync, quoted commands, remote boats, PvP projectiles, I-frames, hurt flash, dead hiding and Shift+X", CheckMultiplayerBoatsCombatAndDeadVisibility)
    };

    internal static void Run()
    {
        RunOffline();
        CheckMultiplayerBoatsCombatAndDeadVisibility();
        Console.WriteLine("PASS: Playtest fixes (host color, quoted commands, MP boats/combat/hurt/death, wrong-tool mining, arrow drops, Shift+X, uncapped flight, pick-block, proportional UVs).");
    }

    internal static void RunOffline()
    {
        CheckHostColorLayout();
        CheckQuotedCommandsAndCompletion();
        CheckWrongToolBreaking();
        CheckArrowBlockDrops();
        CheckCreativeQuickDelete();
        CheckUncappedCreativeFlightAndPersistence();
        CheckPickBlockThroughFluids();
        CheckNonFullBlockUvDensity();
        CheckTntBehavior();
    }

    private static void CheckHostColorLayout()
    {
        foreach (var vp in new[] { new Viewport(0, 0, 1280, 720), new Viewport(0, 0, 320, 240) })
        {
            Rectangle prev = default;
            for (int c = 0; c < PlayerColors.Count; c++)
            {
                Rectangle sw = MenuController.HostColorSwatchBounds(vp, c);
                Require(sw.Width >= 12 && sw.Height >= 14 && sw.X >= 0 && sw.Right <= vp.Width && sw.Bottom <= vp.Height,
                    $"Host color swatch {c} out of bounds on {vp.Width}x{vp.Height}: {sw}");
                if (c > 0) Require(sw.X >= prev.Right, $"Host color swatch {c} overlaps previous swatch.");
                prev = sw;
            }
        }
    }

    private static void CheckQuotedCommandsAndCompletion()
    {
        Require(WorldCommands.TryTokenize("/op \"wd gaster\"", out var t1, out _) && t1.Length == 2 && t1[0] == "/op" && t1[1] == "wd gaster",
            "Quoted player name failed tokenization.");
        Require(WorldCommands.TryTokenize("/tp \"wd gaster\" \"player two\"", out var t2, out _) && t2.Length == 3 && t2[1] == "wd gaster" && t2[2] == "player two",
            "Multiple quoted tokens failed tokenization.");
        Require(!WorldCommands.TryTokenize("/op \"wd gaster", out _, out string err) && !string.IsNullOrWhiteSpace(err),
            "Unclosed quote did not fail cleanly.");

        string cmd = "/give \"wd gaster\" sto";
        string[] candidates = CommandCompletion.Candidates(cmd, cmd.Length, out int start, out int end);
        Require(Array.Exists(candidates, s => s == "stone") && start == cmd.Length - 3 && end == cmd.Length,
            "Tab completion miscounted argument index after quoted player name.");
    }

    private static void CheckWrongToolBreaking()
    {
        var world = PigChecks.Flat();
        var items = new DroppedItems(world);
        var inv = new Inventory();
        var mining = new MiningController(173);
        var cell = new Point3(15, 4, 16);
        var hit = new BlockHit(cell, new Point3(0, 1, 0), 2);

        // Wrong tool (Diamond Shovel) breaks Stone slowly and drops nothing.
        inv.SetSlot(0, new ItemStack(Items.Tool(ToolTier.Diamond, ToolKind.Shovel), 1));
        world.SetBlock(cell.X, cell.Y, cell.Z, BlockType.Stone);
        float shovelSeconds = MiningRules.Seconds(BlockType.Stone, inv.Selected);
        float pickSeconds = MiningRules.Seconds(BlockType.Stone, new ItemStack(Items.Tool(ToolTier.Wood, ToolKind.Pickaxe), 1));
        Require(shovelSeconds > pickSeconds * 3f, $"Wrong tool mined Stone too fast: {shovelSeconds}s vs {pickSeconds}s.");
        int beforeDrops = items.Entities.Count;
        Require(mining.Update(world, items, hit, true, 50f, inv) && world.GetBlock(cell.X, cell.Y, cell.Z) == BlockType.Air,
            "Wrong tool could not break Stone.");
        Require(items.Entities.Count == beforeDrops, "Wrong tool dropped Cobblestone from Stone.");

        // Bedrock stays unbreakable.
        Require(MiningRules.Seconds(BlockType.Bedrock, default) < 0 && MiningRules.Seconds(BlockType.Bedrock, new ItemStack(Items.Tool(ToolTier.Obsidian, ToolKind.Pickaxe), 1)) < 0,
            "Bedrock must remain unbreakable.");
    }

    private static void CheckArrowBlockDrops()
    {
        var world = PigChecks.Flat();
        for (int y = 1; y <= 6; y++)
            for (int z = 18; z <= 22; z++)
                world.SetBlock(24, y, z, BlockType.Stone);
        var mobs = new PassiveMobPopulation(world);
        var drops = new DroppedItems(world);
        var projectiles = new Projectiles(world) { DropRandom = new Random(173) };
        var inv = new Inventory();
        var bow = new ItemStack(Items.Bow, 1);
        inv.SetSlot(0, bow);

        int dropped = 0;
        for (int shot = 0; shot < 300; shot++)
        {
            inv.SetSlot(1, new ItemStack(Items.Arrow, 64));
            drops.RemoveAll();
            Require(projectiles.Shoot(inv, new Vector3(20f, 3f, 20.5f), Vector3.UnitX, 1f, bow.InstanceId, creative: false),
                "Survival arrow failed to fire.");
            for (int step = 0; step < 20 && projectiles.Arrows.Count > 0; step++)
                projectiles.Update(0.05f, mobs, drops, _ => { });
            if (drops.Entities.Count == 1 && drops.Entities[0].Item == Items.Arrow) dropped++;
        }
        Require(dropped is >= 70 and <= 130, $"Expected ~33% (100/300) arrow block drops, got {dropped}/300.");

        // Creative and skeleton arrows must not drop collectible arrows.
        drops.RemoveAll();
        for (int shot = 0; shot < 30; shot++)
        {
            Require(projectiles.Shoot(inv, new Vector3(20f, 3f, 20.5f), Vector3.UnitX, 1f, bow.InstanceId, creative: true),
                "Creative arrow failed to fire.");
            projectiles.ShootHostile(new Vector3(20f, 3f, 20.5f), Vector3.UnitX * 25f);
            for (int step = 0; step < 20 && projectiles.Arrows.Count > 0; step++)
                projectiles.Update(0.05f, mobs, drops, _ => { });
        }
        Require(drops.Entities.Count == 0, "Creative or hostile arrows dropped collectible arrows.");
    }

    private static void CheckCreativeQuickDelete()
    {
        var session = CommandChecks.Session();
        var vp = new Viewport(0, 0, 1280, 720);
        session.Inventory.SetSlot(0, new ItemStack(Items.FromBlock(BlockType.Stone), 64));
        session.Inventory.SetSlot(10, new ItemStack(Items.Stick, 32));

        // Survival mode must ignore quick-delete.
        session.Player.Settings.GameMode = GameMode.Survival;
        Point slot0Survival = InventoryLayout.Slot(vp, 0, creative: false).Center;
        Require(!InventoryScreen.TryQuickDeleteHovered(session, slot0Survival, vp, creativeItems: false),
            "Shift+X quick-delete worked in Survival mode.");
        Require(session.Inventory[0].Count == 64, "Survival slot was modified by quick-delete.");

        // Creative mode deletes hovered hotbar/inventory slots and cursor stack.
        session.Player.Settings.GameMode = GameMode.Creative;
        Point slot0Creative = InventoryLayout.Slot(vp, 0, creative: true).Center;
        Require(InventoryScreen.TryQuickDeleteHovered(session, slot0Creative, vp, creativeItems: false) && session.Inventory[0].IsEmpty,
            "Shift+X failed to delete hovered Creative hotbar slot.");

        Point slot10Creative = InventoryLayout.Slot(vp, 10, creative: true).Center;
        Require(InventoryScreen.TryQuickDeleteHovered(session, slot10Creative, vp, creativeItems: false) && session.Inventory[10].IsEmpty,
            "Shift+X failed to delete hovered Creative main inventory slot.");

        // Cursor stack deletion takes priority over hovered slot.
        session.Inventory.SetSlot(0, new ItemStack(Items.Stick, 10));
        session.InventoryInteraction.Click(0, false); // Pick up onto cursor.
        Require(!session.InventoryInteraction.Cursor.IsEmpty, "Cursor setup failed.");
        Require(InventoryScreen.TryQuickDeleteHovered(session, slot0Creative, vp, creativeItems: false) && session.InventoryInteraction.Cursor.IsEmpty,
            "Shift+X failed to delete Creative cursor stack.");
    }

    private static void CheckUncappedCreativeFlightAndPersistence()
    {
        var world = PigChecks.Flat();
        var player = new Player(new Vector3(20, 130, 20)) { Settings = new() { GameMode = GameMode.Creative } };
        for (int i = 0; i < 400; i++)
            player.Update(world, Vector3.Zero, false, 0.1f, swimUp: true, fastFlight: true);
        Require(player.Position.Y > 300f, $"Creative player could not fly well above old 144 ceiling: Y={player.Position.Y}");

        // Arrows can also be fired at high Creative altitude.
        var inv = new Inventory();
        var bow = new ItemStack(Items.Bow, 1);
        inv.SetSlot(0, bow);
        var proj = new Projectiles(world);
        Require(proj.Shoot(inv, new Vector3(20, 350, 20), Vector3.UnitX, 1f, bow.InstanceId, creative: true),
            "Failed to shoot arrow at Y=350 in Creative.");

        // Infinite world persistence accepts high-altitude Creative player position.
        string tempDir = Path.Combine(Path.GetTempPath(), "mdsm-flight-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDir);
            var infWorld = World.OpenStreamed(173, Path.Combine(tempDir, "regions"));
            try
            {
                infWorld.InfiniteSpawn = new WorldPosition(0.5, 70, 0.5);
                infWorld.SavedGameMode = GameMode.Creative;
                var save = new WorldSave(infWorld, "HighFlight", new Vector3(0.5f, 350f, 0.5f), 0, 0,
                    Inventory.CreateNewWorld(), ExactPosition: new WorldPosition(0.5, 350.0, 0.5));
                InfiniteWorldPersistence.Save(tempDir, save);
                var loaded = InfiniteWorldPersistence.Load(tempDir);
                try
                {
                    Require(loaded.ExactPosition.HasValue && Math.Abs(loaded.ExactPosition.Value.Y - 350.0) < 0.01,
                        "High-altitude Creative position failed Infinite persistence round-trip.");
                }
                finally { loaded.World.ChunkLifecycle?.CloseAsync(false).AsTask().GetAwaiter().GetResult(); }
            }
            finally { infWorld.ChunkLifecycle?.CloseAsync(false).AsTask().GetAwaiter().GetResult(); }
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    private static void CheckPickBlockThroughFluids()
    {
        var session = CommandChecks.Session();
        session.Player.Settings.GameMode = GameMode.Creative;
        session.World.SetGeneratedBlock(20, 2, 20, BlockType.WaterSource);
        session.World.SetGeneratedBlock(21, 2, 20, BlockType.LavaSource);
        session.World.SetGeneratedBlock(22, 2, 20, BlockType.Cobblestone);

        Require(!ExplorationTools.Pick(session, new BlockHit(new Point3(20, 2, 20), new Point3(-1, 0, 0), 1)),
            "Direct pick-block on water must fail.");
        Require(!ExplorationTools.Pick(session, new BlockHit(new Point3(21, 2, 20), new Point3(-1, 0, 0), 1)),
            "Direct pick-block on lava must fail.");

        BlockHit? ray = BlockRaycaster.Cast(session.World, new Vector3(19.2f, 2.5f, 20.5f), Vector3.UnitX, includeFluids: false);
        Require(ray is BlockHit hit && hit.Cell == new Point3(22, 2, 20),
            "Pick-block raycast did not pass through water and lava to Cobblestone.");
        Require(ExplorationTools.Pick(session, ray) && session.Inventory.Selected.Item == Items.FromBlock(BlockType.Cobblestone),
            "Pick-block did not select Cobblestone behind water and lava.");
    }

    private static void CheckNonFullBlockUvDensity()
    {
        var builder = new ChunkMeshBuilder();
        var world = PigChecks.Flat();

        static void VerifyQuads(ChunkMeshBuilder b, string label, float worldScale = 1f)
        {
            Require(b.VertexCount > 0 && b.VertexCount % 6 == 0, $"{label}: empty or malformed quad mesh.");
            for (int i = 0; i < b.VertexCount; i += 6)
            {
                // AddQuad emits triangles (a,c,b) and (a,d,c) or (a,d,b) and (b,d,c).
                // Gather the 4 unique corners of the quad to check world spans vs UV texel spans.
                var verts = new List<VertexPositionColorTexture>(4);
                for (int k = 0; k < 6; k++)
                {
                    var v = b.Vertices[i + k];
                    bool dup = false;
                    for (int m = 0; m < verts.Count; m++)
                        if (Vector3.DistanceSquared(verts[m].Position, v.Position) < 1e-8f) { dup = true; break; }
                    if (!dup) verts.Add(v);
                }
                Require(verts.Count == 4, $"{label}: quad did not have 4 unique corners.");
                // Find two orthogonal edges from verts[0] (the two shortest distances to the other 3 corners).
                var edges = new List<(float WorldLen, float TexelLen)>(3);
                for (int m = 1; m < 4; m++)
                {
                    float wLen = Vector3.Distance(verts[0].Position, verts[m].Position) / worldScale;
                    Vector2 duv = verts[m].TextureCoordinate - verts[0].TextureCoordinate;
                    // Strip tint offset (> 1 in U) by taking fractional delta modulo 1 only when > 0.5? No, same quad has same tintOffset!
                    float du = MathF.Abs(duv.X) * TextureAtlas.TerrainWidth;
                    float dv = MathF.Abs(duv.Y) * TextureAtlas.TerrainHeight;
                    float tLen = MathF.Sqrt(du * du + dv * dv);
                    edges.Add((wLen, tLen));
                }
                edges.Sort((a, c) => a.WorldLen.CompareTo(c.WorldLen));
                for (int e = 0; e < 2; e++)
                {
                    float wLen = edges[e].WorldLen;
                    float tLen = edges[e].TexelLen;
                    if (wLen < 0.01f) continue;
                    // CroppedUv insets by 0.25 texels on each edge (total -0.5 texel), so expected texel span is (round(wLen*16) - 0.5) for single-texel+ crops.
                    float expectedPx = Math.Clamp(MathF.Round(wLen * 16f), 1f, 16f);
                    float expectedSpan = MathF.Max(0f, expectedPx - 0.5f);
                    Require(MathF.Abs(tLen - expectedSpan) <= 0.75f,
                        $"{label}: stretched UV on edge len={wLen:0.###} blocks -> {tLen:0.##} texels (expected ~{expectedSpan:0.##} for {expectedPx}px).");
                }
            }
        }

        // 1. Inventory models for all fixed non-full blocks.
        foreach (BlockType block in new[]
        {
            WoodenTrapdoors.Block, GlassConstruction.Trapdoor, GlassConstruction.Door, GlassConstruction.Railing,
            BlockType.Door, BlockType.FarmlandDry, BlockType.FarmlandWet, BlockType.Snow, BlockType.Carpet
        })
        {
            builder.AppendInventoryItem(block);
            VerifyQuads(builder, $"Inventory {block}");
        }

        // 2. Dropped item models (scaled by DroppedItem.Radius * 2).
        float dropScale = DroppedItem.Radius * 2f;
        foreach (BlockType block in new[]
        {
            WoodenTrapdoors.Block, GlassConstruction.Trapdoor, GlassConstruction.Door, GlassConstruction.Railing,
            BlockType.Door, BlockType.FarmlandDry, BlockType.Snow, BlockType.Carpet
        })
        {
            builder.Clear();
            builder.AppendItem(block, Vector3.Zero);
            VerifyQuads(builder, $"Dropped {block}", dropScale);
        }

        // 3. Placed world blocks in multiple orientations (closed/open trapdoors, glass doors, railings, farmland, snow, carpet).
        var cell = new Point3(16, 2, 16);
        // Wooden trapdoor: closed bottom, closed top, open north, open east
        foreach (var (upper, open, facing) in new[] { (false, false, 0), (true, false, 0), (false, true, 0), (false, true, 1) })
        {
            world.SetBlock(cell.X, cell.Y, cell.Z, WoodenTrapdoors.Block);
            world.SetBlockState(cell, GlassConstruction.State(WoodenTrapdoors.Block, 0, facing, open: open, upper: upper));
            builder.BuildBlock(world, cell);
            VerifyQuads(builder, $"Placed WoodenTrapdoor u={upper} o={open} f={facing}");
        }
        // Glass trapdoor & glass door
        foreach (BlockType gb in new[] { GlassConstruction.Trapdoor, GlassConstruction.Door })
        {
            for (int f = 0; f < 4; f++)
            {
                world.SetBlock(cell.X, cell.Y, cell.Z, gb);
                world.SetBlockState(cell, GlassConstruction.State(gb, 0, f, open: f % 2 == 1));
                builder.BuildBlock(world, cell);
                VerifyQuads(builder, $"Placed {gb} f={f}");
            }
        }
        // Glass railing standalone + corner
        world.SetBlock(cell.X, cell.Y, cell.Z, GlassConstruction.Railing);
        world.SetBlockState(cell, GlassConstruction.State(GlassConstruction.Railing, 0, 0));
        builder.BuildBlock(world, cell);
        VerifyQuads(builder, "Placed GlassRailing standalone");
        world.SetBlock(cell.X + 1, cell.Y, cell.Z, GlassConstruction.Railing);
        world.SetBlock(cell.X, cell.Y, cell.Z + 1, GlassConstruction.Railing);
        builder.BuildBlock(world, cell);
        VerifyQuads(builder, "Placed GlassRailing corner");
        world.SetBlock(cell.X + 1, cell.Y, cell.Z, BlockType.Air);
        world.SetBlock(cell.X, cell.Y, cell.Z + 1, BlockType.Air);

        // Farmland, Snow, Carpet placed
        foreach (BlockType b in new[] { BlockType.FarmlandDry, BlockType.FarmlandWet, BlockType.Snow, BlockType.Carpet })
        {
            world.SetBlock(cell.X, cell.Y, cell.Z, b);
            builder.BuildBlock(world, cell);
            VerifyQuads(builder, $"Placed {b}");
        }
    }

    private static void CheckTntBehavior()
    {
        var session = CommandChecks.Session();
        var world = session.World;
        // Build a solid 11x11x11 Stone cube with a Bedrock floor directly under TNT and one adjacent chain TNT.
        for (int x = 15; x <= 25; x++)
        for (int y = 2; y <= 12; y++)
        for (int z = 15; z <= 25; z++)
            world.SetBlock(x, y, z, y == 2 ? BlockType.Bedrock : BlockType.Stone);

        var tntCell = new Point3(20, 6, 20);
        var chainCell = new Point3(22, 6, 20);
        var bedrockBelow = new Point3(20, 5, 20);
        world.SetBlock(bedrockBelow.X, bedrockBelow.Y, bedrockBelow.Z, BlockType.Bedrock);
        world.SetBlock(tntCell.X, tntCell.Y, tntCell.Z, TntContent.Block);
        world.SetBlock(chainCell.X, chainCell.Y, chainCell.Z, TntContent.Block);
        // Clear a pocket for player to stand and prime TNT with Flint & Steel.
        world.SetBlock(20, 6, 18, BlockType.Air);
        world.SetBlock(20, 7, 18, BlockType.Air);
        world.SetBlock(20, 6, 19, BlockType.Air);
        world.SetBlock(20, 7, 19, BlockType.Air);
        session.Player.Teleport(new Vector3(20.5f, 6f, 18.5f));
        session.Camera.Position = new Vector3(20.5f, 6.5f, 18.5f);
        session.Camera.RestoreOrientation(MathF.PI, 0f); // Look toward +Z (20, 6, 20)
        session.Inventory.SetSlot(0, new ItemStack(Items.FlintAndSteel, 1));
        session.Inventory.SelectedSlot = 0;
        int durBefore = session.Inventory[0].Durability;

        int stoneBefore = 0;
        for (int x = 15; x <= 25; x++)
        for (int y = 2; y <= 12; y++)
        for (int z = 15; z <= 25; z++)
            if (world.GetBlock(x, y, z) == BlockType.Stone) stoneBefore++;

        Require(SurvivalInteractions.BeforeBlocks(session), "Flint and Steel did not prime TNT.");
        Require(world.GetBlock(tntCell.X, tntCell.Y, tntCell.Z) == BlockType.Air, "Primed TNT block was not removed.");
        Require(session.Inventory[0].Durability == durBefore - 1, "Priming TNT did not wear Flint and Steel.");
        Require(session.Tnt.Active.Count == 1 && MathF.Abs(session.Tnt.Active[0].FuseSeconds - 4.0f) < 0.01f,
            "Primed TNT did not spawn with 4.0s fuse.");

        // Advance 3.8s: must not have detonated yet.
        for (int i = 0; i < 76; i++) session.Tnt.Update(0.05f, session.Items);
        Require(session.Tnt.Active.Count == 1, "TNT detonated before 4.0 seconds.");

        // Advance another 0.3s: detonates, destroys stone cavern, preserves bedrock, drops 100%, and chain-ignites adjacent TNT!
        for (int i = 0; i < 6; i++) session.Tnt.Update(0.05f, session.Items);
        Require(world.GetBlock(bedrockBelow.X, bedrockBelow.Y, bedrockBelow.Z) == BlockType.Bedrock, "TNT destroyed Bedrock!");
        Require(session.Tnt.Active.Count == 1, "Adjacent TNT was not chain-ignited by blast.");

        int stoneAfter = 0;
        for (int x = 15; x <= 25; x++)
        for (int y = 2; y <= 12; y++)
        for (int z = 15; z <= 25; z++)
            if (world.GetBlock(x, y, z) == BlockType.Stone) stoneAfter++;
        int destroyedStone = stoneBefore - stoneAfter;
        Require(destroyedStone >= 60, $"TNT blast in solid stone was too weak ({destroyedStone} stone destroyed).");

        int droppedCobble = 0;
        ItemId cobble = Items.FromBlock(BlockType.Cobblestone);
        foreach (var d in session.Items.Entities)
            if (d.Item == cobble) droppedCobble += d.Count;
        Require(droppedCobble == destroyedStone,
            $"TNT did not drop 100% of destroyed stone ({droppedCobble} cobblestone dropped vs {destroyedStone} stone destroyed).");

        // Codec round-trip for multiplayer TntStates.
        var snaps = new[] { new RemoteTntSnapshot(7, new WorldPosition(20.5, 6.5, 20.5), 2.75f) };
        byte[] encoded = MultiplayerCodec.EncodeTntStates(snaps);
        Require(MultiplayerCodec.TryDecodeTntStates(encoded, out var decoded) && decoded.Length == 1
            && decoded[0].NetworkId == 7 && MathF.Abs(decoded[0].FuseSeconds - 2.75f) < 1e-4f,
            "TntStates multiplayer codec failed.");

        // Obsidian must survive point-blank TNT; water & lava must absorb blasts and never be destroyed.
        var fluidWorld = PigChecks.Flat();
        var fluidTnt = new TntCollection(fluidWorld);
        var fluidDrops = new DroppedItems(fluidWorld);
        // 1. Obsidian directly next to TNT survives detonation.
        fluidWorld.SetBlock(20, 2, 20, BlockType.Obsidian);
        fluidWorld.SetBlock(21, 2, 20, TntContent.Block);
        Require(fluidTnt.TryPrimeBlock(new Point3(21, 2, 20), 0.05f), "Could not prime obsidian-test TNT.");
        for (int i = 0; i < 4; i++) fluidTnt.Update(0.05f, fluidDrops);
        Require(fluidWorld.GetBlock(20, 2, 20) == BlockType.Obsidian, "TNT destroyed Obsidian!");

        // 2. TNT detonated inside water destroys zero surrounding stone and preserves water & lava.
        for (int x = 35; x <= 41; x++)
        for (int y = 1; y <= 5; y++)
        for (int z = 35; z <= 41; z++)
            fluidWorld.SetBlock(x, y, z, BlockType.Stone);
        for (int x = 37; x <= 39; x++)
        for (int y = 2; y <= 4; y++)
        for (int z = 37; z <= 39; z++)
            fluidWorld.SetBlock(x, y, z, BlockType.WaterSource);
        fluidWorld.SetBlock(38, 3, 38, TntContent.Block);
        Require(fluidTnt.TryPrimeBlock(new Point3(38, 3, 38), 0.05f), "Could not prime underwater TNT.");
        fluidWorld.SetBlock(38, 3, 38, BlockType.WaterSource); // Submerge primed TNT completely in water.
        for (int i = 0; i < 4; i++) fluidTnt.Update(0.05f, fluidDrops);
        Require(fluidWorld.GetBlock(37, 3, 38) == BlockType.WaterSource && fluidWorld.GetBlock(39, 3, 38) == BlockType.WaterSource,
            "TNT destroyed Water blocks!");
        Require(fluidWorld.GetBlock(36, 2, 38) == BlockType.Stone && fluidWorld.GetBlock(40, 3, 38) == BlockType.Stone,
            "Underwater TNT destroyed blocks through water!");

        // 2b. TNT next to Lava preserves Lava blocks and does not destroy through Lava.
        fluidWorld.SetBlock(48, 2, 38, BlockType.LavaSource);
        fluidWorld.SetBlock(49, 2, 38, BlockType.Stone);
        fluidWorld.SetBlock(47, 2, 38, TntContent.Block);
        Require(fluidTnt.TryPrimeBlock(new Point3(47, 2, 38), 0.05f), "Could not prime lava-test TNT.");
        for (int i = 0; i < 4; i++) fluidTnt.Update(0.05f, fluidDrops);
        Require(fluidWorld.GetBlock(48, 2, 38) == BlockType.LavaSource, "TNT destroyed Lava blocks!");

        // 3. In-lava camera submersion detection.
        var lavaCam = new Camera { Position = new Vector3(48.5f, 2.2f, 38.5f) };
        Require(UnderwaterView.SubmergedInLava(fluidWorld, lavaCam), "SubmergedInLava missed camera inside lava.");
        lavaCam.Position = new Vector3(48.5f, 3.5f, 38.5f);
        Require(!UnderwaterView.SubmergedInLava(fluidWorld, lavaCam), "SubmergedInLava false-positive above lava.");

        // 4. Clipboard Ctrl+V paste in CommandLineInput.
        try
        {
            MDSM.Input.ClipboardInput.OverrideProvider = () => "192.168.1.42:26950\nignored";
            var cmd = new MDSM.Input.CommandLineInput();
            cmd.Open();
            var prev = new Microsoft.Xna.Framework.Input.KeyboardState(Microsoft.Xna.Framework.Input.Keys.LeftControl);
            var curr = new Microsoft.Xna.Framework.Input.KeyboardState(Microsoft.Xna.Framework.Input.Keys.LeftControl, Microsoft.Xna.Framework.Input.Keys.V);
            cmd.Update(curr, prev);
            Require(cmd.Text == "192.168.1.42:26950", $"CommandLineInput Ctrl+V paste failed: '{cmd.Text}'.");
        }
        finally { MDSM.Input.ClipboardInput.OverrideProvider = null; }

        // 5. BlockDeltaBatch codec compresses 250 deltas into 1 packet and round-trips cleanly.
        var batchChunk = new ChunkAddress(2, -3);
        var airState = MDSM.ContentModel.BlockStates.Get(MDSM.ContentModel.BlockStates.Default(BlockType.Air)).State;
        var batchList = new List<(ushort, MDSM.ContentModel.RegisteredBlockState)>(250);
        for (int idx = 0; idx < 250; idx++) batchList.Add(((ushort)(idx * 7), airState));
        var batchPackets = MultiplayerCodec.EncodeBlockDeltaBatches(batchChunk, batchList);
        Require(batchPackets.Count == 1 && batchPackets[0].Length <= NetworkProtocol.MaximumPayloadBytes,
            $"BlockDeltaBatch failed to pack 250 air deltas into 1 packet (count={batchPackets.Count}).");
        Require(MultiplayerCodec.TryDecodeBlockDeltaBatch(batchPackets[0], out var decodedBatch) && decodedBatch.Length == 250,
            "BlockDeltaBatch decode failed.");
        Require(decodedBatch[10].Cell == new Point3(batchChunk.BlockX + (70 % 16), 70 / 256, batchChunk.BlockZ + ((70 / 16) % 16)),
            "BlockDeltaBatch decoded wrong global cell.");
    }

    private static void CheckMultiplayerBoatsCombatAndDeadVisibility()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "mdsm-mp-playtest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var hostWorld = PigChecks.Flat();
            hostWorld.AllowCheats = true;
            hostWorld.SavedGameMode = GameMode.Survival;
            for (int x = 10; x <= 18; x++)
                for (int z = 6; z <= 14; z++)
                {
                    hostWorld.SetBlock(x, 0, z, BlockType.WaterSource);
                    hostWorld.SetBlock(x, 1, z, BlockType.Air);
                }
            var spawn = new WorldPosition(6.5, 1.0, 10.5);

            var hostSave = new WorldSave(hostWorld, "PlaytestMP", new Vector3(6.5f, 1f, 10.5f), 0, 0, Inventory.CreateNewWorld());
            var hostSession = new GameSession("mp-playtest", hostSave);
            hostSession.Player.Settings.GameMode = GameMode.Survival;
            Guid hostGuid = Guid.NewGuid();

            var store = new RemotePlayerStore(tempDir);
            using var host = new MultiplayerHost(new NetworkOptions { BindAddress = IPAddress.Loopback, Port = 0, MaximumClients = 4, PacketsPerSecond = 2048, MaximumQueuedEvents = 4096, PacketsPerPump = 256 }, store);
            host.Start();

            using var client1 = new MultiplayerClient { ChunkRadius = 1 };
            using var client2 = new MultiplayerClient { ChunkRadius = 1 };
            var ep = new IPEndPoint(IPAddress.Loopback, host.LocalPort);
            client1.Connect(ep, Guid.NewGuid(), "wd gaster", 2);
            client2.Connect(ep, Guid.NewGuid(), "Bob", 4);

            GameSession c1Session = null, c2Session = null;
            var remotePlayers = new List<Player>();
            byte hostColor = 5;
            void Pump(int ticks = 1)
            {
                for (int t = 0; t < ticks; t++)
                {
                    host.Update(hostSession, hostGuid, "HOST", false, 0, false, 0.05, hostColor);
                    hostSession.Boats.Update(0.05f, hostSession.Player, Vector3.Zero, false, hostSession.Items, hostSession.Player.Creative, host.GetRemoteBoatInput);
                    host.FillRemotePlayers(remotePlayers);
                    hostSession.Projectiles.Update(0.05f, hostSession.Mobs, hostSession.Items, hostSession.ProjectileWear,
                        hostSession.Hostiles, hostSession.Player, remotePlayers,
                        pvpEnabled: host.PvpEnabled, onPlayerHit: (v, k) => host.NotifyProjectileHitPlayer(hostSession, v, k));

                    client1.Update(c1Session?.Player, c1Session?.Camera, c1Session?.Inventory, c1Session?.World, false, 0, false, 0.05, c1Session);
                    client2.Update(c2Session?.Player, c2Session?.Camera, c2Session?.Inventory, c2Session?.World, false, 0, false, 0.05, c2Session);
                    if (c1Session != null && client1.TakeCorrection() is PlayerCorrectionPacket corr1) c1Session.Player.SetAbsolute(corr1.Position);
                    if (c2Session != null && client2.TakeCorrection() is PlayerCorrectionPacket corr2) c2Session.Player.SetAbsolute(corr2.Position);
                    if (c1Session == null && client1.WorldSnapshot is WorldSnapshotPacket s1)
                    {
                        var w1 = World.OpenRemote(s1.Seed); w1.SetOrigin(0, 0);
                        c1Session = new GameSession("c1", new WorldSave(w1, "c1", w1.LocalPosition(s1.Spawn), 0, 0, Inventory.CreateNewWorld(), ExactPosition: s1.Spawn));
                    }
                    if (c2Session == null && client2.WorldSnapshot is WorldSnapshotPacket s2)
                    {
                        var w2 = World.OpenRemote(s2.Seed); w2.SetOrigin(0, 0);
                        c2Session = new GameSession("c2", new WorldSave(w2, "c2", w2.LocalPosition(s2.Spawn), 0, 0, Inventory.CreateNewWorld(), ExactPosition: s2.Spawn));
                    }
                    Thread.Sleep(5);
                }
            }

            for (int i = 0; i < 80 && (c1Session == null || c2Session == null || host.PlayerCount < 2); i++) Pump(1);
            Require(c1Session != null && c2Session != null && host.PlayerCount == 2, "Clients failed to join loopback host.");
            Require(client1.ServerPeerId != 0 && client2.ServerPeerId != 0 && client1.ServerPeerId != client2.ServerPeerId,
                $"Clients did not receive distinct ServerPeerIds: c1={client1.ServerPeerId}, c2={client2.ServerPeerId}");

            // 1. Quoted command on player name with space ("wd gaster").
            var commands = new WorldCommands();
            var opRes = commands.Execute("/op \"wd gaster\"", hostSession, hostSession.Player.Settings, host, "HOST");
            Require(opRes.Success, "Failed /op \"wd gaster\": " + opRes.Message);
            var gmRes = commands.Execute("/gamemode creative \"wd gaster\"", hostSession, hostSession.Player.Settings, host, "HOST");
            Require(gmRes.Success, "Failed /gamemode creative \"wd gaster\": " + gmRes.Message);

            // 2. Host color update live broadcast.
            hostColor = 7;
            Pump(10);
            bool hostColorSynced = false;
            foreach (var v in client1.RemoteVisuals) if (v.PeerId == 0 && v.ColorIndex == 7) hostColorSynced = true;
            Require(hostColorSynced, "Host live color update did not replicate to connected client.");

            // 3. Creative client #1 ("wd gaster") and Survival client #2 ("Bob") can both enter & ride boats!
            hostSession.Boats.TryPlace(null, new Vector3(11.5f, 2.5f, 10.5f), -Vector3.UnitY, 0, true, out Boat boat1);
            hostSession.Boats.TryPlace(null, new Vector3(14.5f, 2.5f, 10.5f), -Vector3.UnitY, 0, true, out Boat boat2);
            Require(boat1 != null && boat2 != null, "Failed to place test boats.");

            // Move both clients within reach of their respective boats.
            RemotePlayerSession peer1 = null, peer2 = null;
            foreach (var p in host.Peers.Values) { if (p.Name == "wd gaster") peer1 = p; else if (p.Name == "Bob") peer2 = p; }
            Require(peer1 != null && peer2 != null, "Could not locate peer sessions.");
            host.TeleportPeer(hostSession, peer1, new WorldPosition(boat1.AbsolutePosition.X, 1.0, boat1.AbsolutePosition.Z - 1.5), true);
            host.TeleportPeer(hostSession, peer2, new WorldPosition(boat2.AbsolutePosition.X, 1.0, boat2.AbsolutePosition.Z - 1.5), true);
            c1Session.Player.SetAbsolute(new WorldPosition(boat1.AbsolutePosition.X, 1.0, boat1.AbsolutePosition.Z - 1.5));
            c2Session.Player.SetAbsolute(new WorldPosition(boat2.AbsolutePosition.X, 1.0, boat2.AbsolutePosition.Z - 1.5));
            Pump(10);

            client1.SendBoatAction(new(BoatActionKind.ToggleMount, boat1.NetworkId, 0, 0, 0, 0, 0));
            client2.SendBoatAction(new(BoatActionKind.ToggleMount, boat2.NetworkId, 0, 0, 0, 0, 0));
            for (int i = 0; i < 30 && (c1Session.Boats.RidingBoat == null || c2Session.Boats.RidingBoat == null); i++) Pump(1);
            Require(peer1.Player.InBoat && c1Session.Boats.RidingBoat?.NetworkId == boat1.NetworkId,
                $"Creative client #1 could not mount boat (hostInBoat={peer1.Player.InBoat}, flying={peer1.Player.Flying}, clientBoat={c1Session.Boats.RidingBoat?.NetworkId}).");
            Require(peer2.Player.InBoat && c2Session.Boats.RidingBoat?.NetworkId == boat2.NetworkId,
                $"Survival client #2 could not mount boat (hostInBoat={peer2.Player.InBoat}, clientBoat={c2Session.Boats.RidingBoat?.NetworkId}).");

            // Dismount Bob via ToggleMount, and dismount wd gaster via Shift (Steer Flag=true) to verify no crash/stuck state!
            client2.SendBoatAction(new(BoatActionKind.ToggleMount, boat2.NetworkId, 0, 0, 0, 0, 0));
            client1.SendBoatAction(new(BoatActionKind.Steer, boat1.NetworkId, 0, 0, 0, 0, 0, Flag: true));
            Pump(10);
            Require(!peer2.Player.InBoat && c2Session.Boats.RidingBoat == null, "Client #2 failed to dismount boat.");
            Require(!peer1.Player.InBoat && c1Session.Boats.RidingBoat == null && client1.IsConnected, "Client #1 Shift boat dismount failed or disconnected.");

            // Wait for clients to receive chunk (0,0) so door & TNT delta sync tests run on loaded remote chunks.
            for (int i = 0; i < 60 && (!c1Session.World.IsLoaded(new Point3(8, 1, 10)) || !c2Session.World.IsLoaded(new Point3(8, 1, 10))); i++) Pump(1);
            Require(c1Session.World.IsLoaded(new Point3(8, 1, 10)) && c2Session.World.IsLoaded(new Point3(8, 1, 10)), "Clients did not load spawn chunk.");

            // 3b. Multiplayer Doors: placing + toggling via upper & lower half replicates Open state to all clients!
            var doorCell = new Point3(8, 1, 10);
            var doorUpper = new Point3(8, 2, 10);
            Require(hostWorld.PlaceStructure(doorCell, BlockType.Door, 0, new Point3(0, -1, 0), new BoundingBox()), "Host failed to place test door.");
            Pump(6);
            Require(c1Session.World.GetBlock(doorCell.X, doorCell.Y, doorCell.Z) == BlockType.Door && !c1Session.World.Structure(doorCell).Open, "Client #1 did not receive closed door.");
            host.TeleportPeer(hostSession, peer1, new WorldPosition(8.5, 1.0, 12.0), true);
            c1Session.Player.SetAbsolute(new WorldPosition(8.5, 1.0, 12.0));
            Pump(4);
            client1.SendBlockUse(doorUpper); // Toggle via upper half!
            Pump(6);
            Require(hostWorld.Structure(doorCell).Open && c1Session.World.Structure(doorCell).Open && c2Session.World.Structure(doorCell).Open,
                "Multiplayer door toggle via upper half did not replicate Open=true.");
            client1.SendBlockUse(doorCell); // Toggle closed via lower half!
            Pump(6);
            Require(!hostWorld.Structure(doorCell).Open && !c1Session.World.Structure(doorCell).Open && !c2Session.World.Structure(doorCell).Open,
                "Multiplayer door toggle via lower half did not replicate Open=false.");

            // 3c. Hotbar scroll wheel (client-owned SelectedSlot must NOT rubberband when host syncs inventory).
            c1Session.Inventory.SelectedSlot = 4;
            client1.SendInventoryAction(new(InventoryActionKind.SelectHotbar, Slot: 4));
            peer1.Inventory.SetSlot(4, new ItemStack(Items.Stick, 5));
            peer1.InventoryDirty = true;
            Pump(6);
            Require(peer1.Inventory.SelectedSlot == 4 && c1Session.Inventory.SelectedSlot == 4,
                $"Multiplayer hotbar slot rubberbanded (host={peer1.Inventory.SelectedSlot}, client={c1Session.Inventory.SelectedSlot}).");

            // 3d. 4 simultaneous TNT explosions must batch deltas cleanly without kicking or overflowing either client!
            for (int x = 2; x <= 12; x++)
            for (int y = 1; y <= 6; y++)
            for (int z = 2; z <= 6; z++)
                hostWorld.SetBlock(x, y, z, BlockType.Stone);
            Pump(8);
            foreach (var tc in new[] { new Point3(4, 3, 4), new Point3(6, 3, 4), new Point3(8, 3, 4), new Point3(10, 3, 4) })
            {
                hostWorld.SetBlock(tc.X, tc.Y, tc.Z, TntContent.Block);
                hostSession.Tnt.TryPrimeBlock(tc, 0.05f);
            }
            for (int i = 0; i < 4; i++) hostSession.Tnt.Update(0.05f, hostSession.Items);
            Pump(15);
            Require(client1.IsConnected && client2.IsConnected,
                $"Multi-TNT explosion disconnected client (c1={client1.DisconnectedReason}, c2={client2.DisconnectedReason}).");
            Require(hostWorld.GetBlock(6, 3, 4) == BlockType.Air && c1Session.World.GetBlock(6, 3, 4) == BlockType.Air && c2Session.World.GetBlock(6, 3, 4) == BlockType.Air,
                "Multi-TNT batched block deltas did not replicate crater to clients.");

            // 4. Projectiles (arrows & snowballs) hit other players, respect 0.5s I-frames, single clean hurt flash, and dead hiding!
            var bobPos = new WorldPosition(22.5, 1.0, 10.5);
            host.TeleportPeer(hostSession, peer2, bobPos, true);
            c2Session.Player.SetAbsolute(bobPos);
            Pump(5);

            // Host shoots arrow at Bob -> Bob takes damage, gets Hurt flag, and incoming PlayerInput does NOT clear Hurt!
            var hostBow = new ItemStack(Items.Bow, 1);
            hostSession.Inventory.SetSlot(0, hostBow);
            hostSession.Inventory.SetSlot(1, new ItemStack(Items.Arrow, 64));
            double bobHpBefore = peer2.Player.HealthValue;
            Require(hostSession.Projectiles.Shoot(hostSession.Inventory, new Vector3(19.5f, 2.0f, 10.5f), Vector3.UnitX, 1f, hostBow.InstanceId, creative: false, owner: hostSession.Player),
                "Host failed to shoot PvP arrow.");
            Pump(4);
            Require(peer2.Player.HealthValue < bobHpBefore, $"Host arrow did not damage remote player Bob (hp={peer2.Player.HealthValue}/{bobHpBefore}).");
            Require((peer2.Visual.Flags & PlayerPoseFlags.Hurt) != 0, "Remote player visual did not retain Hurt flag after arrow hit (flicker regression).");

            // Rapid second arrow within 0.5s I-frames must NOT damage Bob again!
            double hpAfterFirst = peer2.Player.HealthValue;
            Require(hostSession.Projectiles.Shoot(hostSession.Inventory, new Vector3(21.0f, 2.0f, 10.5f), Vector3.UnitX, 1f, hostBow.InstanceId, creative: false, owner: hostSession.Player),
                "Host failed to shoot rapid second arrow.");
            Pump(3);
            Require(Math.Abs(peer2.Player.HealthValue - hpAfterFirst) < 1e-6,
                $"Rapid arrow bypassed 0.5s I-frames (hp {hpAfterFirst} -> {peer2.Player.HealthValue}).");

            // Wait for I-frames to expire, then throw a snowball at Bob -> knockback + Hurt flash, no HP loss!
            Pump(14);
            hostSession.Inventory.SetSlot(2, new ItemStack(Items.Snowball, 16));
            hostSession.Inventory.SelectedSlot = 2;
            double hpBeforeSnowball = peer2.Player.HealthValue;
            double xBeforeSnowball = peer2.Player.AbsolutePosition.X;
            Require(hostSession.Projectiles.ThrowSnowball(hostSession.Inventory, new Vector3(20.5f, 2.0f, 10.5f), Vector3.UnitX, false, hostSession.Player),
                "Host failed to throw snowball.");
            Pump(4);
            Require(Math.Abs(peer2.Player.HealthValue - hpBeforeSnowball) < 1e-6, "Snowball dealt HP damage.");
            Require(peer2.Player.AbsolutePosition.X > xBeforeSnowball + 0.1, "Snowball did not knock back remote player.");
            Require((peer2.Visual.Flags & PlayerPoseFlags.Hurt) != 0, "Snowball did not trigger Hurt flash on remote player.");

            // Kill Bob -> Dead flag must be set on visual and broadcast so dead model hides and cannot be attacked.
            peer2.Player.Kill();
            Pump(5);
            Require((peer2.Visual.Flags & PlayerPoseFlags.Dead) != 0, "Dead remote player did not get Dead pose flag.");
            bool client1SeesBobDead = false;
            foreach (var v in client1.RemoteVisuals)
                if (v.Name == "Bob" && (v.Flags & PlayerPoseFlags.Dead) != 0) client1SeesBobDead = true;
            Require(client1SeesBobDead, "Other clients did not receive Dead flag for dead player.");
            Require(!host.HostAttackRemotePlayer(hostSession, peer2.ConnectionId), "Host was able to hit a dead player.");

            // Creative QuickDelete over multiplayer (Creative peer1 deletes slot).
            peer1.Inventory.SetSlot(0, new ItemStack(Items.Stick, 16));
            client1.SendInventoryAction(new(InventoryActionKind.QuickDelete, 0, 0));
            Pump(5);
            Require(peer1.Inventory[0].IsEmpty, "Multiplayer Creative QuickDelete failed.");

            // Far Lands teleport: client stays connected and re-subscribes without timeout/rate-limit kick!
            var farLandsPos = new WorldPosition(12550824.5, 100.0, 12550824.5);
            Require(host.TeleportPeer(hostSession, peer1, farLandsPos, true), "Far Lands teleport failed on host.");
            Pump(20);
            Require(client1.IsConnected && c1Session.Player.AbsolutePosition.X > 12550000.0,
                $"Far Lands teleport disconnected or failed (connected={client1.IsConnected}, reason={client1.DisconnectedReason}, x={c1Session.Player.AbsolutePosition.X}).");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }
}
