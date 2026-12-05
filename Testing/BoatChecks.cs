using System;
using System.Linq;
using Microsoft.Xna.Framework;
using MDSM.ContentModel;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class BoatChecks
{
    private static void C(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }

    public static void Run()
    {
        // 1. Registration, item properties, Creative catalog, and U-shape 5-plank recipe.
        var boatItem = BoatContent.WoodenBoat;
        C(Items.IsDefined(boatItem), "Wooden Boat item not registered.");
        var def = Items.Get(boatItem);
        C(def.Name == "WOODEN BOAT" && def.StackLimit == 1 && def.Sprite == BoatContent.WoodenBoatSprite && def.Category == CreativeCategory.Tools,
            "Wooden Boat item metadata mismatch.");
        C(CreativeCatalog.All.Contains(boatItem), "Wooden Boat missing from Creative catalog.");
        var grid = new CraftingGrid(3, CraftingStation.Standard);
        var planks = Items.FromBlock(BlockType.WoodenPlanks);
        grid.SetSlot(3, new(planks, 1));
        grid.SetSlot(5, new(planks, 1));
        grid.SetSlot(6, new(planks, 1));
        grid.SetSlot(7, new(planks, 1));
        grid.SetSlot(8, new(planks, 1));
        C(grid.Preview.Item == boatItem && grid.Preview.Count == 1, "5-plank U-shape recipe did not craft Wooden Boat.");

        // 2. Water placement, consumption, and 5-slice Beta 1.7.3 buoyancy.
        var w = WaterChecks.Floor();
        for (int z = 10; z <= 35; z++)
        for (int x = 10; x <= 95; x++)
        for (int y = 1; y <= 4; y++) w.SetGeneratedBlock(x, y, z, BlockType.WaterSource);
        var inv = new Inventory();
        inv.SetSlot(0, new(boatItem, 1));
        var drops = new DroppedItems(w);
        var boats = new BoatCollection(w);
        var player = new Player(new(18.5f, 6.0f, 20.5f));
        C(boats.TryPlace(inv, new(18.5f, 6.5f, 20.5f), Vector3.Normalize(new(1, -1.2f, 0)), 0, false, out var boat),
            "Failed to place Wooden Boat on water.");
        C(inv[0].IsEmpty && boats.Entities.Count == 1, "Placing Wooden Boat in Survival did not consume item.");

        // Drop a second boat underwater and confirm it floats up to the water surface and exhibits Beta's subtle buoyancy bob.
        var submerged = new Boat(w, new(25.5f, 1.5f, 20.5f), 0);
        for (int i = 0; i < 600; i++) submerged.Update(w, 1f / 120f, Vector3.Zero, false);
        float surface = 4 + Water.Height(BlockType.WaterSource);
        float minBob = float.MaxValue, maxBob = float.MinValue;
        for (int i = 0; i < 240; i++)
        {
            submerged.Update(w, 1f / 120f, Vector3.Zero, false);
            minBob = MathF.Min(minBob, submerged.Position.Y);
            maxBob = MathF.Max(maxBob, submerged.Position.Y);
        }
        C(submerged.InWater && minBob > surface - 0.55f && maxBob < surface + 0.15f && (maxBob - minBob) > 0.005f,
            $"Submerged boat did not float/bob cleanly at water surface: Y={minBob:F4}..{maxBob:F4}, surface={surface:F3}.");

        // 3. Mounting, exact Beta 1.7.3 lowered eye height, sluggish molasses acceleration, wide drift turn, and glide.
        boats.MountLocal(player, boat);
        C(player.InBoat && boats.RidingBoat == boat, "Mounting Wooden Boat failed.");
        C(MathF.Abs(player.EyePosition.Y - (boat.Position.Y + Player.SeatedEyeHeight)) < 0.001f
            && Player.SeatedEyeHeight == Player.StandingEyeHeight - 0.50f,
            $"Seated boat eye height does not match Beta 1.7.3 (minY + 1.12): eyeY={player.EyePosition.Y:F3}, boatY={boat.Position.Y:F3}.");
        // After 1 second of holding forward, Beta 1.7.3 thrust (1.5 b/s^2) is heavy and sluggish (~1.36 b/s).
        for (int i = 0; i < 120; i++) boats.Update(1f / 120f, player, Vector3.UnitX, false, drops, false);
        float speed1s = new Vector2(boat.Velocity.X, boat.Velocity.Z).Length();
        C(speed1s > 1.0f && speed1s < 1.8f, $"Boat accelerated too snappily for Beta 1.7.3: speed after 1s = {speed1s:F2}.");
        // Sustained straight rowing over 7 more seconds builds to cruising speed (~5.5-6.8 b/s).
        for (int i = 0; i < 840; i++) boats.Update(1f / 120f, player, Vector3.UnitX, false, drops, false);
        float cruiseSpeed = new Vector2(boat.Velocity.X, boat.Velocity.Z).Length();
        C(cruiseSpeed > 5.2f && cruiseSpeed <= Boat.MaxWaterSpeed + 0.05f,
            $"Boat Beta cruising speed out of range: speed={cruiseSpeed:F2}.");
        // Attempting a hard 90-degree turn at speed produces a wide, heavy drift (still carrying strong +X momentum after 1s).
        for (int i = 0; i < 120; i++) boats.Update(1f / 120f, player, Vector3.UnitZ, false, drops, false);
        C(boat.Velocity.X > 3.5f && boat.Velocity.Z > 1.0f && boat.Velocity.Z < 2.0f,
            $"Boat turn was too snappy instead of Beta wide drift: vel=({boat.Velocity.X:F2}, {boat.Velocity.Z:F2}).");
        // Verify Beta 0.99/tick glide momentum after releasing WASD.
        float beforeGlide = boat.Position.X;
        for (int i = 0; i < 60; i++) boats.Update(1f / 120f, player, Vector3.Zero, false, drops, false);
        C(boat.Position.X > beforeGlide + 1.5f, $"Boat lost Beta glide momentum: delta={boat.Position.X - beforeGlide:F2}.");

        // 4. Safe dismount via crouch (Left Shift).
        boats.Update(1f / 120f, player, Vector3.Zero, true, drops, false);
        C(!player.InBoat && boats.RidingBoat == null && !w.IntersectsSolid(player.Bounds),
            "Shift dismount failed or clipped player into solid terrain.");

        // 5. Punching drops Wooden Boat item; Creative punch drops nothing.
        for (int i = 0; i < 4 && !boat.Broken; i++) boats.TryHit(boat, drops, default, false, player);
        C(boat.Broken && boats.Entities.Count == 0 && drops.Entities.Any(d => d.Item == boatItem),
            "Breaking Wooden Boat by punching did not drop the Wooden Boat item.");

        // 6. High-speed solid wall crash shatters boat into 3 Wooden Planks + 2 Sticks.
        for (int z = 10; z <= 35; z++) for (int y = 1; y <= 6; y++) w.SetGeneratedBlock(85, y, z, BlockType.Stone);
        inv.SetSlot(0, new(boatItem, 1));
        C(boats.TryPlace(inv, new(18.5f, 6.5f, 20.5f), Vector3.Normalize(new(1, -1.2f, 0)), 0, false, out var crashBoat),
            "Failed to place crash test boat.");
        var crashDrops = new DroppedItems(w);
        boats.MountLocal(player, crashBoat);
        for (int i = 0; i < 1800 && !crashBoat.Broken; i++)
            boats.Update(1f / 120f, player, Vector3.UnitX, false, crashDrops, false);
        int droppedPlanks = crashDrops.Entities.Where(d => d.Item == planks).Sum(d => d.Count);
        int droppedSticks = crashDrops.Entities.Where(d => d.Item == Items.Stick).Sum(d => d.Count);
        C(crashBoat.Broken && crashBoat.Crashed && !player.InBoat && droppedPlanks == 3 && droppedSticks == 2,
            $"High-speed boat crash did not shatter into 3 planks + 2 sticks: broken={crashBoat.Broken}, crashed={crashBoat.Crashed}, planks={droppedPlanks}, sticks={droppedSticks}.");

        // 7. Strong Beta 0.5/tick land friction makes dry-land rowing crawl near-immobile (< 0.2 b/s).
        var landBoat = new Boat(w, new(110.5f, 1.0f, 80.5f), 0);
        for (int i = 0; i < 120; i++) landBoat.Update(w, 1f / 120f, Vector3.UnitX, true);
        float landSpeed = new Vector2(landBoat.Velocity.X, landBoat.Velocity.Z).Length();
        C(landBoat.Grounded && !landBoat.InWater && landSpeed > 0.05f && landSpeed < 0.25f,
            $"Boat land crawl speed did not match Beta 0.5/tick friction: {landSpeed:F3}.");

        // 8. Streamed ChunkGameplay persistence roundtrip.
        var persist = new BoatCollection(w);
        inv.SetSlot(0, new(boatItem, 1));
        C(persist.TryPlace(inv, new(20.5f, 6.5f, 20.5f), Vector3.Normalize(new(0, -1, 0)), 1.25f, true, out var savedBoat),
            "Failed to place boat for persistence test.");
        var chunkAddr = ChunkAddress.At((long)Math.Floor(savedBoat.AbsolutePosition.X), (long)Math.Floor(savedBoat.AbsolutePosition.Z));
        var cg = new ChunkGameplay { Boats = persist.CaptureChunk(chunkAddr) };
        byte[] encoded = StreamingJson.Encode(cg);
        var decoded = StreamingJson.Decode<ChunkGameplay>(encoded);
        ChunkGameplay.Validate(chunkAddr, decoded);
        C(decoded.Boats.Length == 1 && MathF.Abs(decoded.Boats[0].State.Yaw - 1.25f) < 0.001f,
            "Boat chunk persistence roundtrip failed.");
        persist.DetachChunk(chunkAddr);
        C(persist.Entities.Count == 0, "Boat did not detach with unloaded chunk.");
        persist.AttachChunk(decoded.Boats);
        C(persist.Entities.Count == 1 && Vector3.Distance(persist.Entities[0].Position, savedBoat.Position) < 0.001f,
            "Boat did not reattach accurately on chunk reload.");

        // 9. Multiplayer packet codec roundtrip.
        var act = new BoatActionRequestPacket(BoatActionKind.Steer, 7, 2, 0.75f, 0, -0.5f, 1.1f, true);
        C(MultiplayerCodec.TryDecodeBoatAction(MultiplayerCodec.EncodeBoatAction(act), out var decodedAct) && decodedAct == act,
            "BoatAction codec roundtrip failed.");
        var snaps = new[] { new RemoteBoatSnapshot(7, new(123.5, 63.8, -45.25), 1.1f, 15f, 0.3f, 4) };
        C(MultiplayerCodec.TryDecodeBoatStates(MultiplayerCodec.EncodeBoatStates(snaps), out var decodedSnaps)
            && decodedSnaps.Length == 1 && decodedSnaps[0] == snaps[0],
            "BoatStates codec roundtrip failed.");

        Console.WriteLine("PASS: Wooden Boat registration, crafting, buoyancy, steering, crash drops, persistence, and multiplayer codec.");
    }
}
