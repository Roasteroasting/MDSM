using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Entities;

/// <summary>
/// Bounded, zero-allocation local grid A* pathfinder for hostile mobs.
/// Operates inside the caller's TemporaryOrigin frame and emits absolute waypoints.
/// </summary>
internal sealed class MobPathfinder
{
    public const int Radius = 14;
    public const int Size = Radius * 2 + 1;
    public const int CellCount = Size * Size;
    public const int MaxExpandedNodes = 112;
    private const float DiagonalCost = 1.41421356f;
    private const float ElevationPenalty = 0.25f;
    private const float WaterPenalty = 0.90f;

    private static readonly int[] StepX = { 1, -1, 0, 0, 1, 1, -1, -1 };
    private static readonly int[] StepZ = { 0, 0, 1, -1, 1, -1, 1, -1 };

    private readonly int[] _cellY = new int[CellCount];
    private readonly float[] _gScore = new float[CellCount];
    private readonly int[] _parent = new int[CellCount];
    private readonly int[] _visitedGen = new int[CellCount];
    private readonly int[] _closedGen = new int[CellCount];
    private readonly int[] _heapNode = new int[CellCount];
    private readonly float[] _heapF = new float[CellCount];
    private readonly int[] _reversePath = new int[MaxExpandedNodes + 2];
    private int _generation;

    public int FindPath(
        World world,
        Vector3 startPos,
        Vector3 goalPos,
        float height,
        float halfWidth,
        bool canClimb,
        WorldPosition[] outputWaypoints)
    {
        if (outputWaypoints == null || outputWaypoints.Length == 0) return 0;

        int originCellX = (int)MathF.Floor(startPos.X);
        int originCellZ = (int)MathF.Floor(startPos.Z);
        int startY = Math.Clamp((int)MathF.Floor(startPos.Y + 0.05f), world.MinY, world.MaxY - 1);

        int relGoalX = (int)MathF.Floor(goalPos.X) - originCellX;
        int relGoalZ = (int)MathF.Floor(goalPos.Z) - originCellZ;
        int goalY = Math.Clamp((int)MathF.Floor(goalPos.Y + 0.05f), world.MinY, world.MaxY - 1);

        // Clamp distant targets onto the local window border so long chases route around local obstacles.
        const int maxGoalOffset = Radius - 1;
        if (Math.Abs(relGoalX) > maxGoalOffset || Math.Abs(relGoalZ) > maxGoalOffset)
        {
            float dx = goalPos.X - startPos.X;
            float dz = goalPos.Z - startPos.Z;
            float scale = maxGoalOffset / Math.Max(MathF.Abs(dx), MathF.Abs(dz));
            relGoalX = Math.Clamp((int)MathF.Round(dx * scale), -maxGoalOffset, maxGoalOffset);
            relGoalZ = Math.Clamp((int)MathF.Round(dz * scale), -maxGoalOffset, maxGoalOffset);
        }

        if (relGoalX == 0 && relGoalZ == 0 && Math.Abs(goalY - startY) <= 1) return 0;

        if (++_generation == int.MaxValue)
        {
            Array.Clear(_visitedGen);
            Array.Clear(_closedGen);
            _generation = 1;
        }
        int gen = _generation;

        int bodyHeight = Math.Max(1, (int)MathF.Ceiling(height - 0.01f));
        int minLocalX = world.LocalMinX;
        int maxLocalX = world.LocalMaxX;
        int minLocalZ = world.LocalMinZ;
        int maxLocalZ = world.LocalMaxZ;
        Span<BoundingBox> boxes = stackalloc BoundingBox[9];

        int startNode = NodeIndex(Radius, Radius);
        _visitedGen[startNode] = gen;
        _cellY[startNode] = startY;
        _gScore[startNode] = 0f;
        _parent[startNode] = -1;

        int heapSize = 0;
        HeapPush(ref heapSize, startNode, Heuristic(0, 0, relGoalX, relGoalZ));

        int bestNode = startNode;
        float bestH = Heuristic(0, 0, relGoalX, relGoalZ);
        int goalNode = -1;
        int expanded = 0;

        while (heapSize > 0 && expanded < MaxExpandedNodes)
        {
            int current = HeapPop(ref heapSize);
            if (_closedGen[current] == gen) continue;
            _closedGen[current] = gen;
            expanded++;

            int cx = current % Size;
            int cz = current / Size;
            int rx = cx - Radius;
            int rz = cz - Radius;
            int cy = _cellY[current];

            if (rx == relGoalX && rz == relGoalZ && Math.Abs(cy - goalY) <= 2)
            {
                goalNode = current;
                break;
            }

            float curH = Heuristic(rx, rz, relGoalX, relGoalZ);
            if (curH < bestH - 0.001f || (MathF.Abs(curH - bestH) <= 0.001f && _gScore[current] < _gScore[bestNode]))
            {
                bestH = curH;
                bestNode = current;
            }

            float curG = _gScore[current];
            for (int dir = 0; dir < 8; dir++)
            {
                int sx = StepX[dir];
                int sz = StepZ[dir];
                int nx = cx + sx;
                int nz = cz + sz;
                if ((uint)nx >= Size || (uint)nz >= Size) continue;

                int worldX = originCellX + nx - Radius;
                int worldZ = originCellZ + nz - Radius;
                if (worldX < minLocalX || worldX >= maxLocalX || worldZ < minLocalZ || worldZ >= maxLocalZ) continue;

                int neighbor = NodeIndex(nx, nz);
                if (_closedGen[neighbor] == gen) continue;

                if (!TryStep(world, worldX, worldZ, cy, bodyHeight, halfWidth, canClimb, boxes, out int landY, out bool inWater))
                    continue;

                // Require both orthogonal cardinal neighbors to be walkable for diagonal moves so mobs do not snag corners.
                if (dir >= 4)
                {
                    if (!TryStep(world, originCellX + (cx + sx) - Radius, originCellZ + cz - Radius, cy, bodyHeight, halfWidth, canClimb, boxes, out int sideY1, out _)
                        || !TryStep(world, originCellX + cx - Radius, originCellZ + (cz + sz) - Radius, cy, bodyHeight, halfWidth, canClimb, boxes, out int sideY2, out _))
                        continue;
                    if (Math.Abs(sideY1 - cy) > 1 || Math.Abs(sideY2 - cy) > 1)
                        continue;
                }

                float moveCost = dir < 4 ? 1f : DiagonalCost;
                if (landY != cy) moveCost += ElevationPenalty * Math.Abs(landY - cy);
                if (inWater) moveCost += WaterPenalty;

                float tentativeG = curG + moveCost;
                if (_visitedGen[neighbor] == gen && tentativeG >= _gScore[neighbor])
                    continue;

                _visitedGen[neighbor] = gen;
                _cellY[neighbor] = landY;
                _gScore[neighbor] = tentativeG;
                _parent[neighbor] = current;
                float f = tentativeG + Heuristic(nx - Radius, nz - Radius, relGoalX, relGoalZ);
                HeapPush(ref heapSize, neighbor, f);
            }
        }

        int endNode = goalNode >= 0 ? goalNode : bestNode;
        if (endNode == startNode) return 0;

        int revCount = 0;
        for (int node = endNode; node >= 0 && node != startNode && revCount < _reversePath.Length; node = _parent[node])
            _reversePath[revCount++] = node;

        if (revCount == 0) return 0;

        int written = 0;
        for (int i = revCount - 1; i >= 0 && written < outputWaypoints.Length; i--)
        {
            int node = _reversePath[i];
            int wx = originCellX + (node % Size) - Radius;
            int wz = originCellZ + (node / Size) - Radius;
            int wy = _cellY[node];
            outputWaypoints[written++] = world.AbsolutePosition(new Vector3(wx + 0.5f, wy, wz + 0.5f));
        }

        return written;
    }

    private static bool TryStep(
        World world,
        int x,
        int z,
        int fromY,
        int bodyHeight,
        float halfWidth,
        bool canClimb,
        Span<BoundingBox> boxes,
        out int landY,
        out bool inWater)
    {
        inWater = false;
        landY = fromY;

        float maxStepTop = fromY + (canClimb ? 2.001f : 1.001f);
        int maxRise = canClimb ? 2 : 1;
        for (int dy = 0; dy <= maxRise; dy++)
        {
            int y = fromY + dy;
            if (y < world.MinY || y >= world.MaxY) continue;
            if (!IsStandable(world, x, y, z, bodyHeight, halfWidth, maxStepTop, boxes, out bool water)) continue;
            landY = y;
            inWater = water;
            return true;
        }

        for (int dy = -1; dy >= -3; dy--)
        {
            int y = fromY + dy;
            if (y < world.MinY || y >= world.MaxY) continue;
            bool blockedDrop = false;
            for (int midY = fromY; midY > y; midY--)
            {
                BlockType mid = world.GetBlock(x, midY, z);
                if (mid == BlockType.Fire || Lava.IsLava(mid) || world.IsSolid(x, midY, z))
                { blockedDrop = true; break; }
            }
            if (blockedDrop) break;
            if (!IsStandable(world, x, y, z, bodyHeight, halfWidth, maxStepTop, boxes, out bool water)) continue;
            landY = y;
            inWater = water;
            return true;
        }

        return false;
    }

    private static bool IsStandable(
        World world,
        int x,
        int y,
        int z,
        int bodyHeight,
        float halfWidth,
        float maxStepTop,
        Span<BoundingBox> boxes,
        out bool inWater)
    {
        inWater = false;
        if (y < world.MinY || y + bodyHeight > world.MaxY) return false;

        // Check body clearance and hazards.
        for (int h = 0; h < bodyHeight; h++)
        {
            BlockType block = world.GetBlock(x, y + h, z);
            if (block == BlockType.Fire || Lava.IsLava(block)) return false;
            if (Water.IsWater(block)) inWater = true;
            if (world.IsSolid(x, y + h, z)) return false;
        }

        // For wider entities (e.g., spiders or large bosses), check physical footprint clearance.
        if (halfWidth > 0.48f)
        {
            float cx = x + 0.5f, cz = z + 0.5f;
            BoundingBox footprint = new(
                new Vector3(cx - halfWidth, y + 0.05f, cz - halfWidth),
                new Vector3(cx + halfWidth, y + bodyHeight, cz + halfWidth));
            if (world.IntersectsSolid(footprint)) return false;
        }

        if (y == world.MinY) return false;
        int supportY = y - 1;
        BlockType support = world.GetBlock(x, supportY, z);
        if (support == BlockType.Fire || Lava.IsLava(support)) return false;
        if (Water.IsWater(support))
        {
            // Swimming hostiles can traverse across water surfaces.
            inWater = true;
            return true;
        }
        if (!world.IsSolid(x, supportY, z)) return false;

        // Reject tall collision boxes like fences (1.5 high) that cannot be stepped onto as a 1-block climb.
        int count = world.BlockBoxes(world.GlobalCell(x, supportY, z), boxes, true);
        float maxTop = supportY;
        for (int i = 0; i < count; i++)
            if (boxes[i].Max.Y > maxTop) maxTop = boxes[i].Max.Y;
        return maxTop <= maxStepTop;
    }

    private static int NodeIndex(int x, int z) => z * Size + x;

    private static float Heuristic(int rx, int rz, int gx, int gz)
    {
        int dx = Math.Abs(rx - gx);
        int dz = Math.Abs(rz - gz);
        int diag = Math.Min(dx, dz);
        return diag * DiagonalCost + (dx + dz - 2 * diag);
    }

    private void HeapPush(ref int size, int node, float f)
    {
        int i = size++;
        while (i > 0)
        {
            int p = (i - 1) >> 1;
            if (_heapF[p] <= f) break;
            _heapNode[i] = _heapNode[p];
            _heapF[i] = _heapF[p];
            i = p;
        }
        _heapNode[i] = node;
        _heapF[i] = f;
    }

    private int HeapPop(ref int size)
    {
        int top = _heapNode[0];
        int last = --size;
        if (last <= 0) return top;
        int node = _heapNode[last];
        float f = _heapF[last];
        int i = 0;
        while (true)
        {
            int left = (i << 1) + 1;
            if (left >= last) break;
            int right = left + 1;
            int smallest = right < last && _heapF[right] < _heapF[left] ? right : left;
            if (f <= _heapF[smallest]) break;
            _heapNode[i] = _heapNode[smallest];
            _heapF[i] = _heapF[smallest];
            i = smallest;
        }
        _heapNode[i] = node;
        _heapF[i] = f;
        return top;
    }
}
