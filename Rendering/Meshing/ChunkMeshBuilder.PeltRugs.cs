using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal sealed partial class ChunkMeshBuilder
{
    private readonly record struct RugRect(int X0, int Z0, int X1, int Z1);

    private static readonly RugRect[] BearMultiRects =
    {
        new(12, 0, 20, 2), new(10, 2, 22, 5), new(9, 5, 23, 8),
        new(8, 3, 10, 5), new(22, 3, 24, 5),
        new(5, 8, 27, 16), new(6, 16, 26, 28), new(5, 28, 27, 38), new(8, 38, 24, 42),
        new(12, 42, 20, 45), new(14, 45, 18, 48),
        new(2, 8, 5, 14), new(0, 7, 2, 13), new(27, 8, 30, 14), new(30, 7, 32, 13),
        new(2, 30, 5, 37), new(0, 32, 2, 38), new(27, 30, 30, 37), new(30, 32, 32, 38),
    };

    private static readonly RugRect[] WolfMultiRects =
    {
        new(13, 0, 19, 2), new(11, 2, 21, 5), new(9, 5, 23, 8),
        new(9, 2, 11, 5), new(21, 2, 23, 5),
        new(6, 8, 26, 14), new(8, 14, 24, 21), new(7, 21, 25, 25),
        new(12, 25, 20, 29), new(13, 29, 19, 32),
        new(3, 8, 6, 13), new(1, 7, 3, 12), new(26, 8, 29, 13), new(29, 7, 31, 12),
        new(3, 20, 7, 24), new(1, 21, 3, 25), new(25, 20, 29, 24), new(29, 21, 31, 25),
    };

    private static readonly RugRect[] CoyoteMultiRects =
    {
        new(6, 0, 10, 2), new(5, 2, 11, 6), new(4, 2, 5, 5), new(11, 2, 12, 5),
        new(3, 6, 13, 16), new(4, 16, 12, 20),
        new(6, 20, 10, 26), new(5, 26, 11, 30), new(6, 30, 10, 32),
        new(1, 7, 3, 11), new(13, 7, 15, 11), new(1, 15, 3, 19), new(13, 15, 15, 19),
    };

    private static readonly RugRect[] FoxMultiRects =
    {
        new(6, 1, 10, 3), new(5, 3, 11, 7), new(3, 2, 5, 6), new(11, 2, 13, 6),
        new(4, 7, 12, 16), new(5, 16, 11, 18),
        new(5, 18, 11, 22), new(4, 22, 12, 28), new(5, 28, 11, 31), new(6, 31, 10, 32),
        new(2, 8, 4, 11), new(12, 8, 14, 11), new(2, 14, 4, 17), new(12, 14, 14, 17),
    };

    private static readonly RugRect[] TigerMultiRects =
    {
        // Sleeker big-cat 2x3 splayed hide with long striped tail extending to z=48.
        new(12, 0, 20, 2), new(10, 2, 22, 6), new(9, 6, 23, 8),
        new(8, 3, 10, 5), new(22, 3, 24, 5),
        new(6, 8, 26, 16), new(7, 16, 25, 28), new(6, 28, 26, 35), new(9, 35, 23, 38),
        new(13, 38, 19, 43), new(14, 43, 18, 48),
        new(3, 9, 6, 14), new(1, 8, 3, 12), new(26, 9, 29, 14), new(29, 8, 31, 12),
        new(3, 29, 6, 34), new(1, 31, 3, 36), new(26, 29, 29, 34), new(29, 31, 31, 36),
    };

    private static bool RugMaskAt(RugRect[] rects, int x, int z)
    {
        for (int i = 0; i < rects.Length; i++)
        {
            RugRect r = rects[i];
            if (x >= r.X0 && x < r.X1 && z >= r.Z0 && z < r.Z1) return true;
        }
        return false;
    }

    private void AppendPeltRug(Vector3 origin, BlockType block, StructureState state)
    {
        int facing = state.Facing & 3;
        const float h = 1f / 16f;
        Vector3 center = new(0.5f, 0f, 0.5f);

        // Legacy 1x1 rug fallback (Support.Y != 0)
        if (state.Support.Y != 0)
        {
            int legacyTile = Blocks.Tile(block, Vector3.Up);
            bool bushyTail = block != WildlifeContent.BearskinRug;
            EmitRugPart(origin, center, facing, legacyTile, 3, 3, 13, 12, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 5, 1, 11, 3, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 6, 0, 10, 1, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 6, 12, 10, 14, true, true, true, true);
            if (bushyTail) EmitRugPart(origin, center, facing, legacyTile, 6, 14, 10, 16, true, true, true, true);
            else EmitRugPart(origin, center, facing, legacyTile, 7, 14, 9, 16, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 1, 2, 3, 5, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 0, 2, 1, 4, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 13, 2, 15, 5, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 15, 2, 16, 4, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 1, 10, 3, 13, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 0, 11, 1, 13, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 13, 10, 15, 13, true, true, true, true);
            EmitRugPart(origin, center, facing, legacyTile, 15, 11, 16, 13, true, true, true, true);
            return;
        }

        // Seamless multi-block splayed hide mesh clipped to tile (u, v).
        int u = (int)state.Support.X, v = (int)state.Support.Z;
        var (rw, rl) = World.RugDimensions(block);
        if (u < 0 || u >= rw || v < 0 || v >= rl) return;
        int tile = WildlifeContent.MultiRugTile(block, u, v);
        RugRect[] rects = block == WildlifeContent.BearskinRug ? BearMultiRects
            : block == WildlifeContent.TigerskinRug ? TigerMultiRects
            : block == WildlifeContent.WolfskinRug ? WolfMultiRects
            : block == WildlifeContent.CoyoteskinRug ? CoyoteMultiRects
            : FoxMultiRects;
        int ox = u * 16, oz = v * 16;
        for (int i = 0; i < rects.Length; i++)
        {
            RugRect r = rects[i];
            int cx0 = Math.Max(r.X0, ox), cz0 = Math.Max(r.Z0, oz);
            int cx1 = Math.Min(r.X1, ox + 16), cz1 = Math.Min(r.Z1, oz + 16);
            if (cx0 >= cx1 || cz0 >= cz1) continue;
            int tx0 = cx0 - ox, tz0 = cz0 - oz, tx1 = cx1 - ox, tz1 = cz1 - oz;
            // Top & bottom faces for the exact clipped sub-rect.
            EmitRugPart(origin, center, facing, tile, tx0, tz0, tx1, tz1, false, false, false, false, true);
            // Exact exposed 1-texel perimeter side runs (zero internal/cross-block seams, zero open gaps).
            EmitSideRunsZ(origin, center, facing, tile, cx1, tx1 - 1, cz0, cz1, oz, +1);
            EmitSideRunsZ(origin, center, facing, tile, cx0 - 1, tx0, cz0, cz1, oz, -1);
            EmitSideRunsX(origin, center, facing, tile, cz1, tz1 - 1, cx0, cx1, ox, +1);
            EmitSideRunsX(origin, center, facing, tile, cz0 - 1, tz0, cx0, cx1, ox, -1);
        }

        void EmitSideRunsZ(Vector3 orig, Vector3 ctr, int rot, int rugTile, int neighborX, int texX, int zStart, int zEnd, int tileOz, int signX)
        {
            int z = zStart;
            while (z < zEnd)
            {
                if (RugMaskAt(rects, neighborX, z)) { z++; continue; }
                int runStart = z;
                while (z < zEnd && !RugMaskAt(rects, neighborX, z)) z++;
                EmitRugPart(orig, ctr, rot, rugTile, texX, runStart - tileOz, texX + 1, z - tileOz, signX > 0, signX < 0, false, false, false);
            }
        }

        void EmitSideRunsX(Vector3 orig, Vector3 ctr, int rot, int rugTile, int neighborZ, int texZ, int xStart, int xEnd, int tileOx, int signZ)
        {
            int x = xStart;
            while (x < xEnd)
            {
                if (RugMaskAt(rects, x, neighborZ)) { x++; continue; }
                int runStart = x;
                while (x < xEnd && !RugMaskAt(rects, x, neighborZ)) x++;
                EmitRugPart(orig, ctr, rot, rugTile, runStart - tileOx, texZ, x - tileOx, texZ + 1, false, false, signZ > 0, signZ < 0, false);
            }
        }

        void EmitRugPart(Vector3 orig, Vector3 ctr, int rot, int rugTile, int tx0, int tz0, int tx1, int tz1, bool drawPosX, bool drawNegX, bool drawPosZ, bool drawNegZ, bool drawTopBottom = true)
        {
            float x0 = tx0 / 16f, z0 = tz0 / 16f;
            float sx = (tx1 - tx0) / 16f, sz = (tz1 - tz0) / 16f;
            int w = tx1 - tx0, d = tz1 - tz0;
            Vector3 mn = new(x0, 0f, z0);
            Vector3 ext = new(sx, h, sz);

            Vector3 Rot(Vector3 local)
            {
                Vector3 p = local - ctr;
                Vector3 rv = rot switch
                {
                    1 => new(-p.Z, p.Y, p.X),
                    2 => new(-p.X, p.Y, -p.Z),
                    3 => new(p.Z, p.Y, -p.X),
                    _ => p
                };
                return orig + ctr + rv;
            }

            foreach (Face face in Faces)
            {
                if (face.Normal.Y != 0 && !drawTopBottom) continue;
                if (face.Normal.X > 0 && !drawPosX) continue;
                if (face.Normal.X < 0 && !drawNegX) continue;
                if (face.Normal.Z > 0 && !drawPosZ) continue;
                if (face.Normal.Z < 0 && !drawNegZ) continue;

                Rectangle reg;
                bool transpose = false, flipU = false;
                if (face.Normal.Y != 0)
                    reg = new(tx0, tz0, w, d);
                else if (face.Normal.Z > 0)
                    reg = new(tx0, tz1 - 1, w, 1);
                else if (face.Normal.Z < 0)
                {
                    reg = new(tx0, tz0, w, 1);
                    flipU = true;
                }
                else if (face.Normal.X > 0)
                {
                    reg = new(tx1 - 1, tz0, 1, d);
                    transpose = true;
                }
                else
                {
                    reg = new(tx0, tz0, 1, d);
                    transpose = true;
                }
                AddQuad(
                    Rot(mn + face.A * ext),
                    Rot(mn + face.B * ext),
                    Rot(mn + face.C * ext),
                    Rot(mn + face.D * ext),
                    rugTile,
                    new Color(new Vector3(face.Shade)),
                    false,
                    reg,
                    transpose,
                    flipU);
            }
        }
    }
}
