using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.ContentModel;
using MDSM.Entities;
using MDSM.Inventories;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation.Structures;

/// <summary>
/// Chunk-clipped local-space stamping helper for structure builders.
/// Every write silently clips to the currently generating chunk's 16x128x16 bounds,
/// ensuring zero cross-chunk cascading and chunk-load-order independence.
/// </summary>
internal sealed class StructureStampContext
{
    private readonly ulong[] _touchedCols = new ulong[4];
    private readonly List<Point3> _leaves;
    private readonly List<BlockEntityState> _containers;
    private readonly List<LocatedMob> _animals;
    private readonly List<LocatedMob> _hostiles;
    private readonly List<CellTimer> _caneTimers;
    private readonly List<CropState> _crops;
    private readonly bool[] _removedCrops;
    private bool _anyTouched;

    internal ChunkAddress Address { get; }
    internal int Seed { get; }
    internal byte[] Blocks { get; }
    internal PaletteChunk StateData { get; set; }
    internal StructureAnchor Anchor { get; }
    internal bool AnyCropsRemoved { get; private set; }

    internal StructureStampContext(
        ChunkAddress address,
        int seed,
        byte[] blocks,
        PaletteChunk stateData,
        in StructureAnchor anchor,
        List<Point3> leaves,
        List<BlockEntityState> containers,
        List<LocatedMob> animals,
        List<LocatedMob> hostiles,
        List<CellTimer> caneTimers,
        List<CropState> crops)
    {
        Address = address;
        Seed = seed;
        Blocks = blocks;
        StateData = stateData;
        Anchor = anchor;
        _leaves = leaves;
        _containers = containers;
        _animals = animals;
        _hostiles = hostiles;
        _caneTimers = caneTimers;
        _crops = crops;
        _removedCrops = crops.Count > 0 ? new bool[crops.Count] : null;
    }

    internal static void RotateOffset(int lx, int lz, int rotation, out int rx, out int rz)
    {
        switch (rotation & 3)
        {
            case 0: rx = lx; rz = lz; break;
            case 1: rx = -lz; rz = lx; break;
            case 2: rx = -lx; rz = -lz; break;
            default: rx = lz; rz = -lx; break;
        }
    }

    internal int RotateFacing(int localFacing) => (localFacing + Anchor.Rotation) & 3;

    internal int RotateAxis(int localAxis) => localAxis == 0 ? 0 : (Anchor.Rotation & 1) == 0 ? localAxis : (localAxis == 1 ? 2 : 1);

    internal Point3 RotateSupport(Point3 localSupport)
    {
        if (localSupport.Y != 0) return localSupport;
        RotateOffset((int)localSupport.X, (int)localSupport.Z, Anchor.Rotation, out int rx, out int rz);
        return new(rx, 0, rz);
    }

    private void MarkTouched(int cx, int cz)
    {
        int bit = (cz << 4) | cx;
        _touchedCols[bit >> 6] |= 1UL << (bit & 63);
        _anyTouched = true;
    }

    internal bool ToWorld(int lx, int ly, int lz, out long wx, out int wy, out long wz)
    {
        RotateOffset(lx, lz, Anchor.Rotation, out int rx, out int rz);
        wx = Anchor.Origin.X + rx;
        wy = Anchor.Origin.Y + ly;
        wz = Anchor.Origin.Z + rz;
        return wy > 1 && wy < 127;
    }

    internal bool ToWorldInChunk(int lx, int ly, int lz, out long wx, out int wy, out long wz, out int localIdx, out int cx, out int cz)
    {
        RotateOffset(lx, lz, Anchor.Rotation, out int rx, out int rz);
        wx = Anchor.Origin.X + rx;
        wy = Anchor.Origin.Y + ly;
        wz = Anchor.Origin.Z + rz;
        if (wy <= 1 || wy >= 127)
        {
            localIdx = cx = cz = 0;
            return false;
        }
        long ox = wx - Address.BlockX;
        long oz = wz - Address.BlockZ;
        if ((ulong)ox >= 16 || (ulong)oz >= 16)
        {
            localIdx = cx = cz = 0;
            return false;
        }
        cx = (int)ox;
        cz = (int)oz;
        localIdx = Coordinates.Index(cx, wy, cz);
        return true;
    }

    private BlockType ReadIndex(int idx) => StateData != null ? StateData.TypeAt(idx) : (BlockType)Blocks[idx];

    private void WriteHandle(int idx, int cx, int cz, BlockType block, int handle)
    {
        int defaultHandle = BlockStates.Default(block);
        if ((uint)block >= 242 || handle != defaultHandle)
            StateData ??= PaletteChunk.FromLegacy(Blocks);
        if (StateData != null) StateData[idx] = handle;
        else Blocks[idx] = (byte)block;
        MarkTouched(cx, cz);
    }

    private void WriteRawWorld(int cx, int wy, int cz, BlockType block, int handle)
    {
        if (wy <= 1 || wy >= 127) return;
        int idx = Coordinates.Index(cx, wy, cz);
        WriteHandle(idx, cx, cz, block, handle);
    }

    private void ClearExistingContainerAt(Point3 cell)
    {
        for (int i = _containers.Count - 1; i >= 0; i--)
        {
            if (_containers[i].Cell == cell)
                _containers.RemoveAt(i);
        }
    }

    internal void SetBlock(int lx, int ly, int lz, BlockType block)
    {
        if (!ToWorldInChunk(lx, ly, lz, out long wx, out int wy, out long wz, out int idx, out int cx, out int cz))
            return;
        if (BlockEntities.HasState(ReadIndex(idx)))
            ClearExistingContainerAt(new(wx, wy, wz));
        WriteHandle(idx, cx, cz, block, BlockStates.Default(block));
    }

    internal void SetState(int lx, int ly, int lz, BlockType block, byte facing, bool open = false, Point3 support = default)
    {
        if (!ToWorldInChunk(lx, ly, lz, out long wx, out int wy, out long wz, out int idx, out int cx, out int cz))
            return;
        var cell = new Point3(wx, wy, wz);
        if (BlockEntities.HasState(ReadIndex(idx)))
            ClearExistingContainerAt(cell);
        if (support == default) support = new(0, -1, 0);
        int handle = BlockStates.WithGeometry(BlockStates.Default(block), new StructureState(cell, facing, open, support));
        WriteHandle(idx, cx, cz, block, handle);
    }

    internal void SetLog(int lx, int ly, int lz, BlockType logBlock, int localAxis = 0) =>
        SetState(lx, ly, lz, logBlock, (byte)RotateAxis(localAxis));

    internal void SetStairs(int lx, int ly, int lz, BlockType stairs, int localFacing, bool upper = false) =>
        SetState(lx, ly, lz, stairs, (byte)(RotateFacing(localFacing) | (upper ? 4 : 0)));

    internal void SetSlab(int lx, int ly, int lz, BlockType slab, bool upper = false) =>
        SetState(lx, ly, lz, slab, (byte)(upper ? 4 : 0));

    internal void SetDoor(int lx, int ly, int lz, WoodFamily wood, int localFacing, bool rightHinge = false, bool open = false)
    {
        byte facing = (byte)(RotateFacing(localFacing) | (rightHinge ? 4 : 0));
        SetState(lx, ly, lz, wood.Door, facing, open);
        SetState(lx, ly + 1, lz, wood.DoorUpper, facing, open);
    }

    internal void SetFloorTorch(int lx, int ly, int lz) =>
        SetState(lx, ly, lz, BlockType.Torch, 0, false, new(0, -1, 0));

    /// <summary>
    /// Places a torch attached to the solid wall in direction <paramref name="localSupportDir"/>
    /// from the torch cell (0=N/-Z, 1=E/+X, 2=S/+Z, 3=W/-X).
    /// </summary>
    internal void SetWallTorch(int lx, int ly, int lz, int localSupportDir)
    {
        byte worldDir = (byte)RotateFacing(localSupportDir);
        Point3 support = World.FacingDirection(worldDir);
        SetState(lx, ly, lz, BlockType.Torch, worldDir, false, support);
    }

    /// <summary>
    /// Places an antler trophy mounted on the solid wall in direction <paramref name="localSupportDir"/>
    /// from the trophy cell (0=N/-Z, 1=E/+X, 2=S/+Z, 3=W/-X).
    /// </summary>
    internal void SetWallTrophy(int lx, int ly, int lz, int localSupportDir)
    {
        byte worldDir = (byte)RotateFacing(localSupportDir);
        Point3 support = World.FacingDirection(worldDir);
        SetState(lx, ly, lz, WildlifeContent.AntlerTrophy, worldDir, false, support);
    }

    internal void SetOrientedBlock(int lx, int ly, int lz, BlockType block, int localFacing) =>
        SetState(lx, ly, lz, block, (byte)RotateFacing(localFacing));

    internal void SetFurnace(int lx, int ly, int lz, int localFacing, BlockType machine = BlockType.Furnace, int fuelCount = 3)
    {
        if (!ToWorldInChunk(lx, ly, lz, out long wx, out int wy, out long wz, out int idx, out int cx, out int cz))
            return;
        var cell = new Point3(wx, wy, wz);
        ClearExistingContainerAt(cell);
        byte worldDir = (byte)RotateFacing(localFacing);
        int handle = BlockStates.WithGeometry(BlockStates.Default(machine), new StructureState(cell, worldDir, false, new(0, -1, 0)));
        WriteHandle(idx, cx, cz, machine, handle);

        var slots = new ItemStack[BlockEntities.SlotCount(machine)];
        if (fuelCount > 0 && slots.Length > 1)
        {
            ItemId fuel = (Hash(lx, ly, lz) & 1) == 0 ? Items.Coal : Items.Charcoal;
            slots[1] = new ItemStack(fuel, Math.Clamp(fuelCount, 1, Items.StackLimit(fuel)));
        }
        _containers.Add(new BlockEntityState(cell, machine, slots));
    }

    internal void SetChest(int lx, int ly, int lz, int localFacing, StructureKind lootTable)
    {
        if (!ToWorldInChunk(lx, ly, lz, out long wx, out int wy, out long wz, out int idx, out int cx, out int cz))
            return;
        var cell = new Point3(wx, wy, wz);
        ClearExistingContainerAt(cell);
        byte worldDir = (byte)RotateFacing(localFacing);
        int handle = BlockStates.WithGeometry(BlockStates.Default(BlockType.Chest), new StructureState(cell, worldDir, false, new(0, -1, 0)));
        WriteHandle(idx, cx, cz, BlockType.Chest, handle);

        var slots = StructureLootTables.Populate(Seed, cell, lootTable);
        _containers.Add(new BlockEntityState(cell, BlockType.Chest, slots));
    }

    internal void SetPeltRug(int lx, int ly, int lz, BlockType rugBlock, int localFacing)
    {
        if (!WildlifeContent.IsRug(rugBlock)) return;
        byte worldDir = (byte)RotateFacing(localFacing);
        RotateOffset(lx, lz, Anchor.Rotation, out int rx, out int rz);
        Point3 anchorCell = new(Anchor.Origin.X + rx, Anchor.Origin.Y + ly, Anchor.Origin.Z + rz);
        if (anchorCell.Y <= 1 || anchorCell.Y >= 127) return;
        (int width, int length) = World.RugDimensions(rugBlock);
        int defaultHandle = BlockStates.Default(rugBlock);

        for (int v = 0; v < length; v++)
        for (int u = 0; u < width; u++)
        {
            Point3 off = World.RugOffset(worldDir, u, v);
            Point3 cell = new(anchorCell.X + off.X, anchorCell.Y, anchorCell.Z + off.Z);
            long ox = cell.X - Address.BlockX;
            long oz = cell.Z - Address.BlockZ;
            if ((ulong)ox >= 16 || (ulong)oz >= 16) continue;
            int cx = (int)ox, cz = (int)oz;
            int idx = Coordinates.Index(cx, cell.Y, cz);
            if (BlockEntities.HasState(ReadIndex(idx))) ClearExistingContainerAt(cell);
            int handle = BlockStates.WithGeometry(defaultHandle, new StructureState(cell, worldDir, false, new(u, 0, v)));
            WriteHandle(idx, cx, cz, rugBlock, handle);
        }
    }

    internal void Fill(int x0, int y0, int z0, int x1, int y1, int z1, BlockType block)
    {
        for (int ly = y0; ly <= y1; ly++)
        for (int lz = z0; lz <= z1; lz++)
        for (int lx = x0; lx <= x1; lx++)
            SetBlock(lx, ly, lz, block);
    }

    internal void CarveAir(int x0, int y0, int z0, int x1, int y1, int z1) => Fill(x0, y0, z0, x1, y1, z1, BlockType.Air);

    /// <summary>
    /// Removes only pre-existing natural tree blocks (logs, leaves, saplings) within the box
    /// so carving a structure footprint never leaves floating cut trunks or canopies overhead.
    /// Call before stamping the structure's own logs.
    /// </summary>
    internal void ClearNaturalTrees(int x0, int y0, int z0, int x1, int y1, int z1)
    {
        for (int ly = y0; ly <= y1; ly++)
        for (int lz = z0; lz <= z1; lz++)
        for (int lx = x0; lx <= x1; lx++)
        {
            if (!ToWorldInChunk(lx, ly, lz, out _, out _, out _, out int idx, out int cx, out int cz))
                continue;
            BlockType cur = ReadIndex(idx);
            if (WoodContent.IsLog(cur) || WoodContent.IsLeaves(cur) || CherryContent.IsAnyLeaves(cur) || WoodContent.IsSapling(cur))
                WriteHandle(idx, cx, cz, BlockType.Air, BlockStates.Default(BlockType.Air));
        }
    }

    internal BlockType Weathered(int lx, int ly, int lz, BlockType primary, BlockType alt, double altChance) =>
        alt != BlockType.Air && NoiseMath.Unit(Hash(lx, ly, lz)) < altChance ? alt : primary;

    internal ulong Hash(int lx, int ly, int lz) =>
        NoiseMath.Hash(unchecked((int)Anchor.Hash), lx, ly, lz);

    private static bool IsReplaceableBySupport(BlockType cur) =>
        !Worlds.Blocks.IsSolid(cur)
        || WoodContent.IsLeaves(cur)
        || CherryContent.IsAnyLeaves(cur)
        || cur == BlockType.Snow
        || Water.IsWater(cur);

    internal void ExtendFoundation(int lx, int lyStart, int lz, BlockType primary, BlockType weathered = BlockType.Air, double weatheredChance = 0.0, int maxDepth = 18)
    {
        if (!ToWorldInChunk(lx, lyStart, lz, out _, out int wyStart, out _, out _, out int cx, out int cz))
            return;
        int minY = Math.Max(2, wyStart - maxDepth);
        for (int wy = wyStart; wy >= minY; wy--)
        {
            int idx = Coordinates.Index(cx, wy, cz);
            BlockType cur = ReadIndex(idx);
            if (!IsReplaceableBySupport(cur))
            {
                if (cur == BlockType.Grass)
                {
                    BlockType mat = Weathered(lx, wy - Anchor.Origin.Y, lz, primary, weathered, weatheredChance);
                    WriteRawWorld(cx, wy, cz, mat, BlockStates.Default(mat));
                }
                break;
            }
            BlockType fill = Weathered(lx, wy - Anchor.Origin.Y, lz, primary, weathered, weatheredChance);
            WriteRawWorld(cx, wy, cz, fill, BlockStates.Default(fill));
        }
    }

    internal void ExtendStilt(int lx, int lyStart, int lz, BlockType logBlock, int maxDepth = 20)
    {
        if (!ToWorldInChunk(lx, lyStart, lz, out long wx, out int wyStart, out long wz, out _, out int cx, out int cz))
            return;
        int minY = Math.Max(2, wyStart - maxDepth);
        int logHandle = BlockStates.Default(logBlock);
        for (int wy = wyStart; wy >= minY; wy--)
        {
            int idx = Coordinates.Index(cx, wy, cz);
            BlockType cur = ReadIndex(idx);
            bool replaceable = IsReplaceableBySupport(cur);
            WriteRawWorld(cx, wy, cz, logBlock, logHandle);
            if (!replaceable)
                break; // Embed 1 block into solid marsh bed.
        }
    }

    internal void AddGuard(double lx, double ly, double lz, MobSpecies species, float localYaw = 0f)
    {
        // Rotate continuous offset around (0, 0) in structure local block space.
        double rx, rz;
        switch (Anchor.Rotation & 3)
        {
            case 0: rx = lx; rz = lz; break;
            case 1: rx = -lz; rz = lx; break;
            case 2: rx = -lx; rz = -lz; break;
            default: rx = lz; rz = -lx; break;
        }
        var worldPos = new WorldPosition(Anchor.Origin.X + 0.5 + rx, Anchor.Origin.Y + ly, Anchor.Origin.Z + 0.5 + rz);
        if (!ChunkGameplay.Owns(Address, worldPos)) return;
        if (worldPos.Y <= 2 || worldPos.Y >= 125) return;

        var def = MobDefinitions.Get(species);
        float worldYaw = Math.Clamp(MathHelper.WrapAngle(localYaw + (Anchor.Rotation & 3) * MathHelper.PiOver2), -MathHelper.Pi, MathHelper.Pi);
        Span<byte> idBytes = stackalloc byte[16];
        BinaryPrimitives.WriteUInt64LittleEndian(idBytes, NoiseMath.Hash(Seed ^ 0x47524431, (long)Math.Floor(worldPos.X), (int)Math.Floor(worldPos.Y), (long)Math.Floor(worldPos.Z)));
        BinaryPrimitives.WriteUInt64LittleEndian(idBytes[8..], NoiseMath.Hash(Seed ^ 0x47524432, Anchor.RegionX, (int)species, Anchor.RegionZ));
        var guid = new Guid(idBytes);

        _hostiles.Add(new LocatedMob(
            new MobState(species, Vector3.Zero, worldYaw, def.MaximumHealth, Id: guid),
            worldPos));
    }

    internal void FinalizeChunk()
    {
        if (!_anyTouched) return;

        // Clean stale leaves inside carved/replaced structure cells.
        for (int i = _leaves.Count - 1; i >= 0; i--)
        {
            Point3 p = _leaves[i];
            long ox = p.X - Address.BlockX, oz = p.Z - Address.BlockZ;
            if ((ulong)ox >= 16 || (ulong)oz >= 16) continue;
            if (!IsTouched((int)ox, (int)oz)) continue;
            BlockType b = ReadIndex(Coordinates.Index((int)ox, p.Y, (int)oz));
            if (!WoodContent.IsLeaves(b) && !CherryContent.IsAnyLeaves(b))
                _leaves.RemoveAt(i);
        }

        // Clean stale sugarcane / prickly pear timers overwritten by structures.
        for (int i = _caneTimers.Count - 1; i >= 0; i--)
        {
            Point3 p = _caneTimers[i].Cell;
            long ox = p.X - Address.BlockX, oz = p.Z - Address.BlockZ;
            if ((ulong)ox >= 16 || (ulong)oz >= 16) continue;
            if (!IsTouched((int)ox, (int)oz)) continue;
            BlockType b = ReadIndex(Coordinates.Index((int)ox, p.Y, (int)oz));
            if (b != CoastalContent.Sugarcane && b != DesertFloraContent.PricklyPear)
                _caneTimers.RemoveAt(i);
        }

        // Track overwritten shore crops.
        if (_removedCrops != null)
        {
            for (int i = 0; i < _crops.Count; i++)
            {
                Point3 p = _crops[i].Cell;
                long ox = p.X - Address.BlockX, oz = p.Z - Address.BlockZ;
                if ((ulong)ox >= 16 || (ulong)oz >= 16) continue;
                if (!IsTouched((int)ox, (int)oz)) continue;
                if (!Worlds.Blocks.Crop(ReadIndex(Coordinates.Index((int)ox, p.Y, (int)oz))))
                {
                    _removedCrops[i] = true;
                    AnyCropsRemoved = true;
                }
            }
        }

        // Remove passive mobs buried inside newly stamped solid walls.
        for (int i = _animals.Count - 1; i >= 0; i--)
        {
            Point3 p = World.GlobalCell(_animals[i].Position);
            long ox = p.X - Address.BlockX, oz = p.Z - Address.BlockZ;
            if ((ulong)ox >= 16 || (ulong)oz >= 16 || p.Y < 1 || p.Y >= 127) continue;
            if (!IsTouched((int)ox, (int)oz)) continue;
            if (Worlds.Blocks.IsSolid(ReadIndex(Coordinates.Index((int)ox, p.Y, (int)oz))))
                _animals.RemoveAt(i);
        }

        // Re-apply grass-under-opaque and falling-block support invariants on touched columns.
        for (int cz = 0; cz < 16; cz++)
        for (int cx = 0; cx < 16; cx++)
        {
            if (!IsTouched(cx, cz)) continue;
            for (int y = 1; y < 127; y++)
            {
                int idx = Coordinates.Index(cx, y, cz);
                BlockType cur = ReadIndex(idx);
                if (Worlds.Blocks.Falls(cur) && !Worlds.Blocks.IsSolid(ReadIndex(Coordinates.Index(cx, y - 1, cz))))
                {
                    BlockType brace = Anchor.Kind == StructureKind.ScrublandShrine ? BlockType.Sandstone : BlockType.Dirt;
                    WriteRawWorld(cx, y, cz, brace, BlockStates.Default(brace));
                }
                else if (cur == BlockType.Grass && Worlds.Blocks.IsOpaque(ReadIndex(Coordinates.Index(cx, y + 1, cz))))
                {
                    WriteRawWorld(cx, y, cz, BlockType.Dirt, BlockStates.Default(BlockType.Dirt));
                }
            }
        }
    }

    internal CropState[] FilterCrops(CropState[] original)
    {
        if (!AnyCropsRemoved || _removedCrops == null) return original;
        int keep = 0;
        for (int i = 0; i < original.Length; i++) if (!_removedCrops[i]) keep++;
        if (keep == 0) return Array.Empty<CropState>();
        var result = new CropState[keep];
        int w = 0;
        for (int i = 0; i < original.Length; i++) if (!_removedCrops[i]) result[w++] = original[i];
        return result;
    }

    private bool IsTouched(int cx, int cz)
    {
        int bit = (cz << 4) | cx;
        return (_touchedCols[bit >> 6] & (1UL << (bit & 63))) != 0;
    }
}
