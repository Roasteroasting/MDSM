using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Input;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Worlds;
using MDSM.Worlds.Generation.Structures;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class StructureGenerationChecks
{
    private static void Require(bool cond, string message)
    {
        if (!cond) throw new InvalidOperationException(message);
    }

    internal static Dictionary<StructureKind, StructureAnchor> FindAllStructures(int seed, int maxRadius = 22)
    {
        var found = new Dictionary<StructureKind, StructureAnchor>();
        var gen = new BetaDensityGenerator(seed);
        for (int r = 0; r <= maxRadius && found.Count < 5; r++)
        {
            for (long rz = -r; rz <= r && found.Count < 5; rz++)
            for (long rx = -r; rx <= r && found.Count < 5; rx++)
            {
                if (Math.Abs(rx) != r && Math.Abs(rz) != r) continue;
                var scratch = gen.RentScratch();
                try
                {
                    var features = new InfiniteFeatures(gen, seed, new ChunkAddress(rx * 16, rz * 16), CancellationToken.None, null, scratch);
                    var ctx = new StructurePlanContext(seed, gen, gen.SurfaceClimate, features.WaterProfile);
                    if (StructurePlanner.TryPlanRegion(ctx, rx, rz, out var anchor))
                    {
                        Require(Math.Abs(anchor.Origin.X) >= StructurePlanner.SpawnExclusionBlocks || Math.Abs(anchor.Origin.Z) >= StructurePlanner.SpawnExclusionBlocks,
                            $"Structure {anchor.Kind} violated spawn exclusion at {anchor.Origin}.");
                        if (!found.ContainsKey(anchor.Kind))
                            found[anchor.Kind] = anchor;
                    }
                }
                finally { gen.ReturnScratch(scratch); }
            }
        }
        return found;
    }

    private static List<ChunkAddress> OverlappingChunks(in StructureAnchor anchor)
    {
        var list = new List<ChunkAddress>();
        long cMinX = Coordinates.FloorDiv(anchor.Bounds.MinX, Chunk.Size);
        long cMaxX = Coordinates.FloorDiv(anchor.Bounds.MaxX, Chunk.Size);
        long cMinZ = Coordinates.FloorDiv(anchor.Bounds.MinZ, Chunk.Size);
        long cMaxZ = Coordinates.FloorDiv(anchor.Bounds.MaxZ, Chunk.Size);
        for (long cz = cMinZ; cz <= cMaxZ; cz++)
        for (long cx = cMinX; cx <= cMaxX; cx++)
            list.Add(new(cx, cz));
        return list;
    }

    private static int StateHandleAt(ChunkSnapshot snap, int lx, int wy, int lz)
    {
        int idx = Coordinates.Index(lx, wy, lz);
        return snap.StateData != null ? snap.StateData[idx] : BlockStates.Default((BlockType)snap.Blocks[idx]);
    }

    private static void VerifySnapshotEqual(ChunkSnapshot a, ChunkSnapshot b, string label)
    {
        Require(a.Address == b.Address, $"{label}: address mismatch.");
        for (int y = 0; y < 128; y++)
        for (int z = 0; z < 16; z++)
        for (int x = 0; x < 16; x++)
        {
            int ha = StateHandleAt(a, x, y, z);
            int hb = StateHandleAt(b, x, y, z);
            Require(ha == hb, $"{label}: block state mismatch at {a.Address} ({x},{y},{z}): {ha} vs {hb}.");
        }
        var ma = a.DecodedMetadata ?? ChunkGameplay.Decode(a.Metadata);
        var mb = b.DecodedMetadata ?? ChunkGameplay.Decode(b.Metadata);
        Require(ma.Containers.Length == mb.Containers.Length, $"{label}: container count mismatch at {a.Address}.");
        for (int i = 0; i < ma.Containers.Length; i++)
        {
            Require(ma.Containers[i].Cell == mb.Containers[i].Cell && ma.Containers[i].Block == mb.Containers[i].Block,
                $"{label}: container identity mismatch.");
            Require(ma.Containers[i].Slots.Length == mb.Containers[i].Slots.Length, $"{label}: container slot length mismatch.");
            for (int s = 0; s < ma.Containers[i].Slots.Length; s++)
                Require(ma.Containers[i].Slots[s] == mb.Containers[i].Slots[s],
                    $"{label}: loot mismatch at {ma.Containers[i].Cell} slot {s}.");
        }
        Require(ma.Hostile.Length == mb.Hostile.Length, $"{label}: hostile guard count mismatch at {a.Address}.");
        for (int i = 0; i < ma.Hostile.Length; i++)
            Require(ma.Hostile[i].State.Species == mb.Hostile[i].State.Species
                && ma.Hostile[i].State.Id == mb.Hostile[i].State.Id
                && ma.Hostile[i].Position == mb.Hostile[i].Position,
                $"{label}: hostile guard mismatch.");
    }

    internal static void RunCore()
    {
        const int seed = 173;
        var found = FindAllStructures(seed, 28);
        foreach (StructureKind kind in Enum.GetValues<StructureKind>())
        {
            Require(found.ContainsKey(kind), $"Failed to locate natural {kind} within search radius on seed {seed}.");
            var anchor = found[kind];
            Require(StructureRegistry.Get(kind).MatchesBiome(anchor.Biome),
                $"Structure {kind} placed in non-matching biome {anchor.Biome}.");
        }

        // Verify spawn exclusion region (0, 0) never places inside +/-48 blocks.
        var gen = new BetaDensityGenerator(seed);
        var scratch0 = gen.RentScratch();
        try
        {
            var f0 = new InfiniteFeatures(gen, seed, new ChunkAddress(0, 0), CancellationToken.None, null, scratch0);
            var ctx0 = new StructurePlanContext(seed, gen, gen.SurfaceClimate, f0.WaterProfile);
            for (long rz = -1; rz <= 1; rz++)
            for (long rx = -1; rx <= 1; rx++)
            {
                if (StructurePlanner.TryPlanRegion(ctx0, rx, rz, out var a))
                    Require(Math.Abs(a.Origin.X) >= StructurePlanner.SpawnExclusionBlocks || Math.Abs(a.Origin.Z) >= StructurePlanner.SpawnExclusionBlocks,
                        $"Spawn exclusion violated at {a.Origin}.");
            }
        }
        finally { gen.ReturnScratch(scratch0); }

        // Check multi-chunk generation order independence on every found structure.
        int multiChunkVerified = 0;
        foreach (var (kind, anchor) in found)
        {
            var chunks = OverlappingChunks(in anchor);
            if (chunks.Count >= 2) multiChunkVerified++;

            var forward = new Dictionary<ChunkAddress, ChunkSnapshot>();
            var genFwd = new BetaDensityGenerator(seed);
            foreach (var c in chunks)
                forward[c] = genFwd.GenerateComplete(c);

            var reverse = new Dictionary<ChunkAddress, ChunkSnapshot>();
            var genRev = new BetaDensityGenerator(seed);
            for (int i = chunks.Count - 1; i >= 0; i--)
                reverse[chunks[i]] = genRev.GenerateComplete(chunks[i]);

            foreach (var c in chunks)
            {
                VerifySnapshotEqual(forward[c], reverse[c], $"{kind} fwd vs rev");
                var fresh = new BetaDensityGenerator(seed).GenerateComplete(c);
                VerifySnapshotEqual(forward[c], fresh, $"{kind} fwd vs fresh");
            }
        }
        Require(multiChunkVerified >= 2, $"Expected >=2 multi-chunk structures, got {multiChunkVerified}.");

        // Stream each structure into a real Infinite World to validate containers, grounding, rugs, and guards.
        string parent = Path.GetFullPath(AppContext.BaseDirectory);
        string root = Path.Combine(parent, ".mdsm-struct-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var (kind, anchor) in found)
            {
                string worldDir = Path.Combine(root, kind.ToString());
                var world = World.OpenStreamed(seed, worldDir, loaded: 6, render: 4, simulation: 4);
                try
                {
                    world.SetOrigin(Coordinates.FloorDiv(anchor.Origin.X, 16) * 16, Coordinates.FloorDiv(anchor.Origin.Z, 16) * 16);
                    world.Time.Restore(0.25 * WorldTime.DaySeconds);
                    var centerChunk = ChunkAddress.At(anchor.Origin.X, anchor.Origin.Z);
                    LoadRadius(world, centerChunk, 2);

                    // Verify loot chests and furnace entities inside structure bounds.
                    int chests = 0, furnaces = 0;
                    for (long wz = anchor.Bounds.MinZ; wz <= anchor.Bounds.MaxZ; wz++)
                    for (long wx = anchor.Bounds.MinX; wx <= anchor.Bounds.MaxX; wx++)
                    for (int wy = anchor.Bounds.MinY; wy <= anchor.Bounds.MaxY; wy++)
                    {
                        BlockType b = world.GetBlock(wx, wy, wz);
                        if (b == BlockType.Chest)
                        {
                            chests++;
                            var c = world.Containers.Get(new Point3(wx, wy, wz));
                            Require(c != null, $"{kind} chest at ({wx},{wy},{wz}) missing container entity.");
                            int nonEmpty = 0;
                            for (int s = 0; s < c.SlotCount; s++)
                                if (!c[s].IsEmpty)
                                {
                                    nonEmpty++;
                                    Require(Items.IsDefined(c[s].Item), $"{kind} chest holds undefined item {c[s].Item}.");
                                    if (Items.Get(c[s].Item).Durability > 0)
                                        Require(c[s].InstanceId != Guid.Empty, $"{kind} durability item missing Guid.");
                                }
                            Require(nonEmpty >= 4 && nonEmpty <= 8, $"{kind} chest expected 4..8 items, got {nonEmpty}.");
                        }
                        else if (b is BlockType.Furnace or BlockType.Smoker)
                        {
                            furnaces++;
                            var f = world.Containers.Get(new Point3(wx, wy, wz));
                            Require(f != null && f.SlotCount == 3, $"{kind} furnace at ({wx},{wy},{wz}) invalid.");
                        }
                        else if (WildlifeContent.IsRug(b))
                        {
                            bool ok = world.TryGetRugAnchor(new Point3(wx, wy, wz), b, out Point3 rugAnchor, out _, out int u, out int v);
                            Require(ok, $"{kind} pelt rug tile ({wx},{wy},{wz}) failed TryGetRugAnchor.");
                            var (rw, rl) = World.RugDimensions(b);
                            Require(u >= 0 && u < rw && v >= 0 && v < rl, $"{kind} rug UV out of range.");
                            Require(world.GetBlock(rugAnchor.X, rugAnchor.Y, rugAnchor.Z) == b, $"{kind} rug anchor mismatch.");
                        }
                    }
                    Require(chests >= 1, $"{kind} must contain at least 1 supply/loot chest.");
                    if (kind is StructureKind.TrappersCabin or StructureKind.BogShack or StructureKind.AlpineRefuge)
                        Require(furnaces >= 1, $"{kind} must contain a furnace/smoker hearth.");

                    // Verify foundation / stilt grounding on key structural columns.
                    VerifyGrounding(world, in anchor);

                    // Verify roof completeness, unobstructed window exteriors, and watchtower stair headroom.
                    VerifyStructureGeometry(world, in anchor);

                    // Verify daytime guard roof cover + Peaceful stripping.
                    if (kind is StructureKind.MossyWatchtower or StructureKind.ScrublandShrine)
                    {
                        var gChunk = new BetaDensityGenerator(seed).GenerateComplete(centerChunk);
                        var meta = gChunk.DecodedMetadata ?? ChunkGameplay.Decode(gChunk.Metadata);
                        var allHostiles = new List<LocatedMob>();
                        foreach (var c in OverlappingChunks(in anchor))
                        {
                            var snap = new BetaDensityGenerator(seed).GenerateComplete(c);
                            var m = snap.DecodedMetadata ?? ChunkGameplay.Decode(snap.Metadata);
                            allHostiles.AddRange(m.Hostile);
                        }
                        Require(allHostiles.Count >= 1, $"{kind} must spawn at least 1 hostile guard.");
                        foreach (var h in allHostiles)
                        {
                            Point3 cell = World.GlobalCell(h.Position);
                            bool hasRoof = false;
                            for (int y = cell.Y + 2; y <= anchor.Bounds.MaxY; y++)
                                if (Blocks.IsOpaque(world.GetBlock(cell.X, y, cell.Z))) { hasRoof = true; break; }
                            Require(hasRoof, $"{kind} hostile guard at {cell} lacks solid roof cover.");
                        }
                    }
                }
                finally
                {
                    world.ChunkLifecycle.CloseAsync(checkpointIsCurrent: true).AsTask().GetAwaiter().GetResult();
                }
            }
        }
        finally
        {
            if (Path.GetDirectoryName(Path.GetFullPath(root)) == Path.TrimEndingDirectorySeparator(parent) && Directory.Exists(root))
                Directory.Delete(root, true);
        }

        // Verify Peaceful difficulty strips structure guards on restore.
        var peacefulDir = Path.Combine(parent, ".mdsm-struct-peaceful-" + Guid.NewGuid().ToString("N"));
        try
        {
            var shrine = found[StructureKind.ScrublandShrine];
            var pWorld = World.OpenStreamed(seed, peacefulDir, loaded: 5, render: 3, simulation: 3);
            try
            {
                pWorld.SavedDifficulty = Difficulty.Peaceful;
                pWorld.SetOrigin(Coordinates.FloorDiv(shrine.Origin.X, 16) * 16, Coordinates.FloorDiv(shrine.Origin.Z, 16) * 16);
                LoadRadius(pWorld, ChunkAddress.At(shrine.Origin.X, shrine.Origin.Z), 1);
                var hostiles = pWorld.CaptureGameplay(ChunkAddress.At(shrine.Origin.X, shrine.Origin.Z)).Hostile;
                Require(hostiles.Length == 0, "Peaceful difficulty must strip structure hostile guards.");
            }
            finally
            {
                pWorld.ChunkLifecycle.CloseAsync(checkpointIsCurrent: true).AsTask().GetAwaiter().GetResult();
            }
        }
        finally
        {
            if (Path.GetDirectoryName(Path.GetFullPath(peacefulDir)) == Path.TrimEndingDirectorySeparator(parent) && Directory.Exists(peacefulDir))
                Directory.Delete(peacefulDir, true);
        }

        VerifyLocateCommand(seed, parent);
        VerifyGuardYawAndErrorRecovery(seed, found, parent);

        Console.WriteLine($"PASS: Structure framework & 5 biome structures verified (all 5 kinds found, {multiChunkVerified} multi-chunk, deterministic order, grounded, loot & guards valid, /locate structure verified, guard yaw & error recovery verified).");
    }

    private static void VerifyGuardYawAndErrorRecovery(int seed, Dictionary<StructureKind, StructureAnchor> found, string parent)
    {
        // 1. Validate AddGuard yaw wrapping across all 4 rotations and non-zero localYaw values.
        string yawRoot = Path.Combine(parent, ".mdsm-struct-yaw-" + Guid.NewGuid().ToString("N"));
        try
        {
            var yWorld = World.OpenStreamed(seed, yawRoot, loaded: 4, render: 2, simulation: 2);
            try
            {
                var dummyBytes = new byte[16 * 128 * 16];
                var emptyLeaves = new List<Point3>();
                var emptyContainers = new List<BlockEntityState>();
                var emptyAnimals = new List<LocatedMob>();
                var emptyTimers = new List<CellTimer>();
                var emptyCrops = new List<CropState>();
                float[] localYaws = { 0f, 1.5f, -1.5f, 3.0f, -3.0f, 6.2f };
                for (int rot = 0; rot < 4; rot++)
                {
                    var anchor = new StructureAnchor(
                        StructureKind.MossyWatchtower, 1, 1, new Point3(300, 70, 300), rot, 123UL, Biome.Temperate,
                        new StructureBounds(290, 60, 290, 310, 90, 310));
                    var addr = ChunkAddress.At(300, 300);
                    foreach (float localYaw in localYaws)
                    {
                        var hostiles = new List<LocatedMob>();
                        var ctx = new StructureStampContext(addr, seed, dummyBytes, null, in anchor,
                            emptyLeaves, emptyContainers, emptyAnimals, hostiles, emptyTimers, emptyCrops);
                        ctx.AddGuard(0.0, 1.0, 0.0, MobSpecies.Skeleton, localYaw);
                        Require(hostiles.Count == 1, $"Expected 1 guard for rot={rot}, localYaw={localYaw}.");
                        var mobState = hostiles[0].State with { Position = new Microsoft.Xna.Framework.Vector3(8.5f, 71f, 8.5f) };
                        HostilePopulation.Validate(mobState, yWorld);
                    }
                }
            }
            finally
            {
                yWorld.ChunkLifecycle.CloseAsync(checkpointIsCurrent: true).AsTask().GetAwaiter().GetResult();
            }
        }
        finally
        {
            if (Path.GetDirectoryName(Path.GetFullPath(yawRoot)) == Path.TrimEndingDirectorySeparator(parent) && Directory.Exists(yawRoot))
                Directory.Delete(yawRoot, true);
        }

        // 2. Verify live GameSession loads ScrublandShrine and MossyWatchtower with zero ChunkLifecycle.Error
        //    and also verify a non-fatal failed-chunk recovery does not deadlock AdvanceStreaming.
        string root = Path.Combine(parent, ".mdsm-struct-recover-" + Guid.NewGuid().ToString("N"));
        GameSession session = null;
        try
        {
            var manager = new WorldSaveManager(root);
            var made = manager.CreateInfinite(seed, "Guard & Recovery Test", true, Difficulty.Normal, GameMode.Creative);
            session = new GameSession(made.Id, made.Save);
            foreach (var kind in new[] { StructureKind.ScrublandShrine, StructureKind.MossyWatchtower })
            {
                var anchor = found[kind];
                var tp = new WorldPosition(anchor.Origin.X + 0.5, anchor.Origin.Y + 4, anchor.Origin.Z + 0.5);
                Require(session.RequestTeleport(tp, allowFluid: true), $"RequestTeleport failed for {kind}.");
                var deadline = DateTime.UtcNow.AddSeconds(30);
                while (session.PendingTeleport.HasValue && DateTime.UtcNow < deadline)
                {
                    session.AdvanceStreaming(out _);
                    Require(session.World.ChunkLifecycle.Error == null, $"Unexpected streaming error loading {kind} (rot={anchor.Rotation}): {session.World.ChunkLifecycle.Error?.Message}");
                    Thread.Sleep(1);
                }
                Require(!session.PendingTeleport.HasValue, $"Teleport to {kind} timed out.");
            }

            // Simulate a corrupt save on a remote chunk to verify graceful non-blocking recovery.
            var badAddr = new ChunkAddress(200, 200);
            var life = session.World.ChunkLifecycle;
            var regionsDir = Path.Combine(root, made.Id, "regions");
            Directory.CreateDirectory(regionsDir);
            string badFile = Path.Combine(regionsDir, $"r.{Coordinates.FloorDiv(badAddr.X, 32)}.{Coordinates.FloorDiv(badAddr.Z, 32)}.mdr");
            File.WriteAllBytes(badFile, new byte[] { 0xDE, 0xAD, 0xBE, 0xEF });

            Require(session.RequestTeleport(new WorldPosition(badAddr.BlockX + 8.5, 90, badAddr.BlockZ + 8.5), allowFluid: true),
                "Failed to request teleport to corrupt chunk.");
            bool cancelled = false;
            var badDeadline = DateTime.UtcNow.AddSeconds(15);
            while (DateTime.UtcNow < badDeadline)
            {
                session.AdvanceStreaming(out _);
                if (!session.PendingTeleport.HasValue) { cancelled = true; break; }
                Thread.Sleep(1);
            }
            Require(cancelled, "Teleport to corrupt chunk should cancel gracefully instead of locking forever.");
            Require(life.HasFailed(badAddr) || session.StreamingNotice?.Contains("CANCELLED") == true || session.StreamingNotice?.Contains("FAILED") == true,
                $"Expected cancellation/error notice for corrupt chunk, got '{session.StreamingNotice}'.");

            // Request teleport back to safe spawn origin and verify recovery clears transient error.
            Require(session.RequestTeleport(new WorldPosition(0.5, 100, 0.5), allowFluid: true), "Recovery teleport failed.");
            var recDeadline = DateTime.UtcNow.AddSeconds(30);
            bool recovered = false;
            while (DateTime.UtcNow < recDeadline)
            {
                if (session.AdvanceStreaming(out _)) { recovered = true; break; }
                Thread.Sleep(1);
            }
            Require(recovered && life.Error == null, $"Streaming did not recover cleanly after teleporting away (error={life.Error?.Message}).");
        }
        finally
        {
            session?.CloseStreaming();
            if (Path.GetDirectoryName(Path.GetFullPath(root)) == Path.TrimEndingDirectorySeparator(parent) && Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    private static void VerifyLocateCommand(int seed, string parent)
    {
        // Parsing canonical keys, mdsm: prefixes, and aliases.
        foreach (StructureKind kind in Enum.GetValues<StructureKind>())
        {
            string key = StructureRegistry.Key(kind);
            Require(StructureRegistry.TryParse(key, out var parsed) && parsed == kind, $"Failed to parse key '{key}'.");
            Require(StructureRegistry.TryParse("mdsm:" + key, out var prefixed) && prefixed == kind, $"Failed to parse prefixed key 'mdsm:{key}'.");
        }
        Require(StructureRegistry.TryParse("cabin", out var c) && c == StructureKind.TrappersCabin, "Alias 'cabin' failed.");
        Require(StructureRegistry.TryParse("watchtower", out var w) && w == StructureKind.MossyWatchtower, "Alias 'watchtower' failed.");
        Require(StructureRegistry.TryParse("bog", out var b) && b == StructureKind.BogShack, "Alias 'bog' failed.");
        Require(StructureRegistry.TryParse("shrine", out var s) && s == StructureKind.ScrublandShrine, "Alias 'shrine' failed.");
        Require(StructureRegistry.TryParse("cairn", out var a) && a == StructureKind.AlpineRefuge, "Alias 'cairn' failed.");
        Require(!StructureRegistry.TryParse("nonexistent_structure", out _), "Invalid structure key should fail to parse.");

        // Tab completion.
        var locateOpts = CommandCompletion.Candidates("/locate ", 8, out _, out _);
        Require(locateOpts.Contains("structure") && locateOpts.Contains("biome") && !locateOpts.Contains("dungeon"),
            "/locate completion should offer 'biome' and 'structure' only.");
        var structOpts = CommandCompletion.Candidates("/locate structure ", 18, out _, out _);
        foreach (string key in StructureRegistry.LocateStructureKeys)
            Require(structOpts.Contains(key), $"/locate structure completion missing '{key}'.");

        // Non-Infinite world returns clean error for overworld structures and standalone /locate dungeon.
        var commands = new WorldCommands();
        var legacySession = CommandChecks.Session();
        var settings = new GameSettings { GameMode = GameMode.Creative };
        Require(!commands.Execute("/locate structure cabin", legacySession, settings).Success,
            "/locate structure cabin should fail cleanly on non-Infinite worlds.");
        Require(!commands.Execute("/locate dungeon", legacySession, settings).Success,
            "Standalone /locate dungeon should no longer be accepted.");

        // Real Infinite world session tests.
        string root = Path.Combine(parent, ".mdsm-struct-locate-" + Guid.NewGuid().ToString("N"));
        GameSession session = null;
        try
        {
            var manager = new WorldSaveManager(root);
            var made = manager.CreateInfinite(seed, "Locate Structure Test", true, Difficulty.Normal, GameMode.Creative);
            session = new GameSession(made.Id, made.Save);

            var anyRes = commands.Execute("/locate structure", session, settings);
            Require(anyRes.Success && anyRes.Message.Contains("/tp @p "), $"/locate structure failed: {anyRes.Message}");

            var explicitAnyRes = commands.Execute("/locate structure any", session, settings);
            Require(explicitAnyRes.Success && explicitAnyRes.Message.Contains("/tp @p "), $"/locate structure any failed: {explicitAnyRes.Message}");

            foreach (StructureKind kind in Enum.GetValues<StructureKind>())
            {
                string key = StructureRegistry.Key(kind);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var res = commands.Execute("/locate structure " + key, session, settings);
                sw.Stop();
                Require(res.Success && res.Message.Contains($"({key})") && res.Message.Contains("/tp @p "),
                    $"/locate structure {key} failed: {res.Message}");
                Require(sw.Elapsed.TotalSeconds < 10.0,
                    $"/locate structure {key} took too long: {sw.Elapsed.TotalSeconds:F2}s");
            }

            Require(!commands.Execute("/locate structure invalid_name", session, settings).Success,
                "/locate structure should reject unknown names.");
            Require(!commands.Execute("/locate structure cabin extra", session, settings).Success,
                "/locate structure should reject extra arguments.");

            session.World.AllowCheats = false;
            Require(!commands.Execute("/locate structure cabin", session, settings).Success,
                "/locate structure must respect AllowCheats = false.");
        }
        finally
        {
            session?.CloseStreaming();
            if (Path.GetDirectoryName(Path.GetFullPath(root)) == Path.TrimEndingDirectorySeparator(parent) && Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    private static BlockType LocalBlock(World world, in StructureAnchor anchor, int lx, int ly, int lz)
    {
        StructureStampContext.RotateOffset(lx, lz, anchor.Rotation, out int rx, out int rz);
        return world.GetBlock(anchor.Origin.X + rx, anchor.Origin.Y + ly, anchor.Origin.Z + rz);
    }

    private static void VerifyStructureGeometry(World world, in StructureAnchor anchor)
    {
        switch (anchor.Kind)
        {
            case StructureKind.TrappersCabin:
            {
                (int Lz, int Ly)[] profile = { (-4, 3), (-3, 4), (-2, 5), (-1, 6), (0, 6), (0, 7), (1, 6), (2, 5), (3, 4), (4, 3) };
                for (int lx = -5; lx <= 5; lx++)
                foreach (var (lz, ly) in profile)
                {
                    BlockType b = LocalBlock(world, in anchor, lx, ly, lz);
                    Require(b != BlockType.Air, $"TrappersCabin roof hole at local ({lx},{ly},{lz}).");
                }
                ((int Wx, int Wy, int Wz), (int Ox, int Oy, int Oz))[] windows =
                {
                    ((-4, 2, 0), (-5, 2, 0)),
                    ((-4, 2, -1), (-5, 2, -1)),
                    ((-2, 2, -3), (-2, 2, -4)),
                    ((2, 2, -3), (2, 2, -4)),
                    ((-2, 2, 3), (-2, 2, 4)),
                    ((2, 2, 3), (2, 2, 4))
                };
                foreach (var (win, ext) in windows)
                {
                    Require(LocalBlock(world, in anchor, win.Wx, win.Wy, win.Wz) == BlockType.GlassPane, $"TrappersCabin missing window at {win}.");
                    BlockType outside = LocalBlock(world, in anchor, ext.Ox, ext.Oy, ext.Oz);
                    Require(outside == BlockType.Air, $"TrappersCabin window {win} blocked outside at {ext} by {outside}.");
                }
                break;
            }
            case StructureKind.BogShack:
            {
                (int Lx, int Ly)[] profile = { (-3, 3), (-2, 4), (-1, 5), (0, 5), (0, 6), (1, 5), (2, 4), (3, 3) };
                for (int lz = -3; lz <= 3; lz++)
                foreach (var (lx, ly) in profile)
                {
                    BlockType b = LocalBlock(world, in anchor, lx, ly, lz);
                    Require(b != BlockType.Air, $"BogShack roof hole at local ({lx},{ly},{lz}).");
                }
                ((int Wx, int Wy, int Wz), (int Ox, int Oy, int Oz))[] windows =
                {
                    ((-2, 2, 0), (-3, 2, 0)),
                    ((2, 2, 0), (3, 2, 0)),
                    ((0, 2, -2), (0, 2, -3))
                };
                foreach (var (win, ext) in windows)
                {
                    Require(LocalBlock(world, in anchor, win.Wx, win.Wy, win.Wz) == BlockType.GlassPane, $"BogShack missing window at {win}.");
                    BlockType outside = LocalBlock(world, in anchor, ext.Ox, ext.Oy, ext.Oz);
                    Require(outside == BlockType.Air, $"BogShack window {win} blocked outside at {ext} by {outside}.");
                }
                break;
            }
            case StructureKind.AlpineRefuge:
            {
                (int Lx, int Ly)[] profile = { (-4, 3), (-3, 4), (-2, 5), (-1, 6), (0, 6), (0, 7), (1, 6), (2, 5), (3, 4), (4, 3) };
                for (int lz = -4; lz <= 3; lz++)
                foreach (var (lx, ly) in profile)
                {
                    BlockType b = LocalBlock(world, in anchor, lx, ly, lz);
                    Require(b != BlockType.Air, $"AlpineRefuge roof hole at local ({lx},{ly},{lz}).");
                }
                ((int Wx, int Wy, int Wz), (int Ox, int Oy, int Oz))[] windows =
                {
                    ((-3, 2, -1), (-4, 2, -1)),
                    ((0, 2, -3), (0, 2, -4))
                };
                foreach (var (win, ext) in windows)
                {
                    Require(LocalBlock(world, in anchor, win.Wx, win.Wy, win.Wz) == BlockType.GlassPane, $"AlpineRefuge missing window at {win}.");
                    BlockType outside = LocalBlock(world, in anchor, ext.Ox, ext.Oy, ext.Oz);
                    Require(outside == BlockType.Air, $"AlpineRefuge window {win} blocked outside at {ext} by {outside}.");
                }
                break;
            }
            case StructureKind.MossyWatchtower:
            {
                (int Lx, int Ly, int Lz, bool IsStair)[] flightCells =
                {
                    // Flight 1 (Ground -> Floor 1)
                    (-2, 0, 2, false), (-2, 1, 1, true), (-2, 2, 0, true), (-2, 3, -1, true),
                    // Flight 2 (Floor 1 -> Floor 2)
                    (-2, 4, -2, false), (-1, 5, -2, true), (0, 6, -2, true), (1, 7, -2, true),
                    // Flight 3 (Floor 2 -> Lookout Deck)
                    (2, 8, -2, false), (2, 9, -1, true), (2, 10, 0, true), (2, 11, 1, true)
                };
                foreach (var (lx, ly, lz, isStair) in flightCells)
                {
                    BlockType baseBlock = LocalBlock(world, in anchor, lx, ly, lz);
                    if (isStair)
                        Require(baseBlock == BlockType.CobblestoneStairs, $"MossyWatchtower expected stair at ({lx},{ly},{lz}), got {baseBlock}.");
                    else
                        Require(Blocks.IsSolid(baseBlock), $"MossyWatchtower expected solid stair entry at ({lx},{ly},{lz}), got {baseBlock}.");
                    for (int h = 1; h <= 3; h++)
                    {
                        BlockType above = LocalBlock(world, in anchor, lx, ly + h, lz);
                        Require(above == BlockType.Air, $"MossyWatchtower stair headroom blocked at ({lx},{ly + h},{lz}) above ({lx},{ly},{lz}): found {above}.");
                    }
                }
                break;
            }
        }
    }

    private static void VerifyGrounding(World world, in StructureAnchor anchor)
    {
        (int Lx, int Lz)[] probes = anchor.Kind switch
        {
            StructureKind.TrappersCabin => new[] { (-4, -3), (4, -3), (-4, 3), (4, 3), (-2, 5), (2, 5) },
            StructureKind.MossyWatchtower => new[] { (-3, -3), (3, -3), (-3, 3), (3, 3) },
            StructureKind.BogShack => new[] { (-3, -3), (3, -3), (-3, 3), (3, 3), (-1, 7), (1, 7) },
            StructureKind.ScrublandShrine => new[] { (-4, -4), (4, -4), (-4, 4), (4, 4) },
            StructureKind.AlpineRefuge => new[] { (-3, -3), (3, -3), (-3, 2), (3, 2), (-4, 3) },
            _ => Array.Empty<(int, int)>()
        };
        foreach (var (lx, lz) in probes)
        {
            StructureStampContext.RotateOffset(lx, lz, anchor.Rotation, out int rx, out int rz);
            long wx = anchor.Origin.X + rx;
            long wz = anchor.Origin.Z + rz;
            int yTop = anchor.Origin.Y - 1;
            bool hitNaturalGround = false;
            for (int y = yTop; y >= Math.Max(2, yTop - 20); y--)
            {
                BlockType b = world.GetBlock(wx, y, wz);
                if (!Blocks.IsSolid(b) || Water.IsWater(b) || WoodContent.IsLeaves(b))
                    throw new InvalidOperationException($"{anchor.Kind} floating column at ({wx},{y},{wz}) found {b}.");
                if (RockContent.IsNaturalHostRock(b) || b is BlockType.Dirt or BlockType.Sand or BlockType.Gravel or BlockType.Clay or BlockType.Grass)
                {
                    hitNaturalGround = true;
                    break;
                }
            }
            if (!hitNaturalGround && !Blocks.IsSolid(world.GetBlock(wx, Math.Max(2, yTop - 20), wz)))
                throw new InvalidOperationException($"{anchor.Kind} support column at ({wx},{wz}) did not reach ground.");
        }
    }

    private static void LoadRadius(World world, ChunkAddress center, int radius)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            world.UpdateStreaming(center);
            if (world.ChunkLifecycle.Error is Exception err) throw err;
            bool ready = true;
            for (int dz = -radius; dz <= radius && ready; dz++)
            for (int dx = -radius; dx <= radius && ready; dx++)
                ready = world.IsLoaded(new(center.BlockX + dx * Chunk.Size, 0, center.BlockZ + dz * Chunk.Size));
            if (ready) return;
            Thread.Sleep(1);
        }
        throw new TimeoutException($"Timed out loading chunks around {center}.");
    }

    internal static int Run()
    {
        RunCore();
        return 0;
    }
}
