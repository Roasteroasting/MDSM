using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Core;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal readonly record struct WaterFace(Vector3 A, Vector3 B, Vector3 C, Vector3 D, float Shade, byte Light = 0xe0, bool Side = false, byte Depth = 1, Color Tint = default)
{
    public Vector3 Center => (A + B + C + D) * 0.25f;
    public void CopyTo(VertexPositionColorTexture[] vertices, int offset)
    {
        byte shadeByte = (byte)Math.Clamp((int)MathF.Round(Shade * 255f), 0, 255);
        byte g = (byte)((Math.Clamp((int)Depth, 1, 15) << 4) | ((Light >> 4) & 15));
        byte b = (byte)(Light & 15);
        var color = new Color(shadeByte, g, b, (byte)148);
        // Standalone tile: map full 16x16 edge-to-edge with minimal inset inside texel bounds.
        const float lo = TextureAtlas.EdgeInset / 16f, hi = (16f - TextureAtlas.EdgeInset) / 16f;
        float sideTop = Side ? MathHelper.Lerp(hi, lo, C.Y - B.Y) : lo;
        float sideTopD = Side ? MathHelper.Lerp(hi, lo, D.Y - A.Y) : lo;
        Vector2 uva = new(lo, hi), uvb = new(hi, hi), uvc = new(hi, sideTop), uvd = new(lo, sideTopD);
        if (Tint.A > 0 && Tint != Color.White)
        {
            // Pack RGB565 into integer UVs identical to ChunkMeshBuilder (keep frac <= 0.9992f for float32 safety).
            Vector2 tintOffset = new(1 + (Tint.R >> 3) * 64 + (Tint.G >> 2), Tint.B >> 3);
            uva = new Vector2(MathF.Min(uva.X, 0.9992f), MathF.Min(uva.Y, 0.9992f)) + tintOffset;
            uvb = new Vector2(MathF.Min(uvb.X, 0.9992f), MathF.Min(uvb.Y, 0.9992f)) + tintOffset;
            uvc = new Vector2(MathF.Min(uvc.X, 0.9992f), MathF.Min(uvc.Y, 0.9992f)) + tintOffset;
            uvd = new Vector2(MathF.Min(uvd.X, 0.9992f), MathF.Min(uvd.Y, 0.9992f)) + tintOffset;
        }
        var a = new VertexPositionColorTexture(A, color, uva);
        var bVert = new VertexPositionColorTexture(B, color, uvb);
        var c = new VertexPositionColorTexture(C, color, uvc);
        var d = new VertexPositionColorTexture(D, color, uvd);
        vertices[offset] = a; vertices[offset + 1] = c; vertices[offset + 2] = bVert;
        vertices[offset + 3] = a; vertices[offset + 4] = d; vertices[offset + 5] = c;
    }
}

internal static class WaterMeshBuilder
{
    [ThreadStatic] private static BiomeColorBlender t_waterBlender;

    public static void Build(World world, Chunk chunk, List<WaterFace> faces, int biomeBlendRadius = GameSettings.DefaultBiomeBlend)
    {
        faces.Clear();
        bool hasRim = world.Industry.HasRim(chunk);
        if (chunk.WaterCount == 0 && !hasRim) return;
        var light = world.Lighting.GetPage(chunk.X, chunk.Z);
        long ox = chunk.OriginX, oz = chunk.OriginZ;
        var blender = t_waterBlender ??= new BiomeColorBlender();
        blender.PrepareWater(world.Climate, world.MeshOriginX + ox, world.MeshOriginZ + oz, biomeBlendRadius);
        if (hasRim)
        {
            for (int y = 0; y < World.Height; y++)
            for (long z = oz; z < oz + Chunk.Size; z++)
            for (long x = ox; x < ox + Chunk.Size; x++)
            {
                if (!Water.IsWater(world.Industry.WaterAt(new(x, y, z)))) continue;
                bool Visible(long nx, int ny, long nz) { BlockType b = world.Industry.WaterAt(new(nx, ny, nz)); return !Water.IsWater(b) && !Blocks.IsOpaque(b); }
                Color tint = blender.GetWaterTint((int)(x - ox), (int)(z - oz));
                EmitCell(world, light, faces, x, y, z, Visible(x, y + 1, z), Visible(x, y - 1, z), Visible(x, y, z - 1), Visible(x, y, z + 1), Visible(x - 1, y, z), Visible(x + 1, y, z), tint);
            }
            return;
        }
        bool anyRims = world.Industry.HasAnyRims;
        Chunk nPosX = world.TryGetChunkAt(ox + Chunk.Size, oz, out var px) ? px : null;
        Chunk nNegX = world.TryGetChunkAt(ox - Chunk.Size, oz, out var nxChunk) ? nxChunk : null;
        Chunk nPosZ = world.TryGetChunkAt(ox, oz + Chunk.Size, out var pz) ? pz : null;
        Chunk nNegZ = world.TryGetChunkAt(ox, oz - Chunk.Size, out var nzChunk) ? nzChunk : null;
        bool isInfinite = world.IsInfinite;
        bool atEdge = isInfinite && (!MDSM.Worlds.Streaming.Coordinates.Valid(ox - 16, oz - 16) || !MDSM.Worlds.Streaming.Coordinates.Valid(ox + 31, oz + 31));

        BlockType Neighbor(int lx, int ly, int lz)
        {
            if ((uint)ly >= World.Height) return BlockType.Air;
            if ((uint)lx < Chunk.Size && (uint)lz < Chunk.Size) return chunk.GetBlock(lx, ly, lz);
            if (anyRims) return world.Industry.WaterAt(new(ox + lx, ly, oz + lz));
            Chunk c = lx < 0 ? nNegX : lx >= Chunk.Size ? nPosX : lz < 0 ? nNegZ : nPosZ;
            if (c != null) return c.GetBlock(lx & 15, ly, lz & 15);
            if (!isInfinite) return BlockType.Air;
            return atEdge && !MDSM.Worlds.Streaming.Coordinates.Valid(ox + lx, oz + lz) ? BlockType.Air : BlockType.Bedrock;
        }
        bool VisibleFast(int lx, int ly, int lz)
        {
            BlockType b = Neighbor(lx, ly, lz);
            return !Water.IsWater(b) && !Blocks.IsOpaque(b);
        }

        int sectionCount = chunk.Storage.SectionCount;
        for (int s = 0; s < sectionCount; s++)
        {
            if (!chunk.Storage.TryGetSection(s, out var section)) continue;
            if (!section.ContainsTypeRange((int)BlockType.WaterSource, (int)BlockType.WaterFlow7)) continue;
            bool uniformWater = section.BitsPerCell == 0 && Water.IsWater(section.TypeAt(0));
            int yBase = s * 16;
            for (int ly = 0; ly < 16; ly++)
            {
                int y = yBase + ly;
                bool innerY = uniformWater && ly > 0 && ly < 15;
                for (int lz = 0; lz < Chunk.Size; lz++)
                {
                    int xStep = innerY && lz > 0 && lz < 15 ? 15 : 1;
                    long z = oz + lz;
                    for (int lx = 0; lx < Chunk.Size; lx += xStep)
                    {
                        if (!uniformWater && !Water.IsWater(chunk.GetBlock(lx, y, lz))) continue;
                        bool top = VisibleFast(lx, y + 1, lz), bottom = VisibleFast(lx, y - 1, lz),
                            near = VisibleFast(lx, y, lz - 1), far = VisibleFast(lx, y, lz + 1),
                            left = VisibleFast(lx - 1, y, lz), right = VisibleFast(lx + 1, y, lz);
                        if (!(top || bottom || near || far || left || right)) continue;
                        EmitCell(world, light, faces, ox + lx, y, z, top, bottom, near, far, left, right, blender.GetWaterTint(lx, lz));
                    }
                }
            }
        }
    }

    internal static void BuildSection(World world, CubicSection section, List<WaterFace> faces, int biomeBlendRadius = GameSettings.DefaultBiomeBlend)
    {
        faces.Clear();
        if (section.WaterCount == 0 && !world.Industry.HasAnyRims) return;
        var storage = section.Storage;
        if (!storage.ContainsTypeRange((int)BlockType.WaterSource, (int)BlockType.WaterFlow7) && !world.Industry.HasAnyRims)
            return;
        var light = world.Lighting.GetSectionPage(section.Coord);
        long ox = section.OriginX, oz = section.OriginZ;
        int oy = section.OriginY;
        var blender = t_waterBlender ??= new BiomeColorBlender();
        blender.PrepareWater(world.Climate, world.MeshOriginX + ox, world.MeshOriginZ + oz, biomeBlendRadius);
        bool hasAnyRims = world.Industry.HasAnyRims;
        bool uniformWater = storage.BitsPerCell == 0 && Water.IsWater(storage.TypeAt(0));
        bool isInfinite = world.IsInfinite;
        bool atEdge = isInfinite && (!MDSM.Worlds.Streaming.Coordinates.Valid(ox - 16, oz - 16) || !MDSM.Worlds.Streaming.Coordinates.Valid(ox + 31, oz + 31));
        int minSecY = world.MinY >> 4;
        int maxSecY = (world.MaxY >> 4) - 1;
        CubicSection nPosX = world.TryGetCubicSection(new(section.Coord.X + 1, section.Coord.Y, section.Coord.Z), out var px) ? px : null;
        CubicSection nNegX = world.TryGetCubicSection(new(section.Coord.X - 1, section.Coord.Y, section.Coord.Z), out var nx) ? nx : null;
        CubicSection nPosZ = world.TryGetCubicSection(new(section.Coord.X, section.Coord.Y, section.Coord.Z + 1), out var pz) ? pz : null;
        CubicSection nNegZ = world.TryGetCubicSection(new(section.Coord.X, section.Coord.Y, section.Coord.Z - 1), out var nz) ? nz : null;
        CubicSection nPosY = section.Coord.Y + 1 <= maxSecY && world.TryGetCubicSection(new(section.Coord.X, section.Coord.Y + 1, section.Coord.Z), out var py) ? py : null;
        CubicSection nNegY = section.Coord.Y - 1 >= minSecY && world.TryGetCubicSection(new(section.Coord.X, section.Coord.Y - 1, section.Coord.Z), out var ny) ? ny : null;

        BlockType Neighbor(int lx, int ly, int lz)
        {
            int wy = oy + ly;
            if (wy >= world.MaxY) return BlockType.Air;
            if (wy < world.MinY) return isInfinite ? BlockType.Bedrock : BlockType.Air;
            if ((uint)lx < 16 && (uint)ly < 16 && (uint)lz < 16) return section.GetBlock(lx, ly, lz);
            if (hasAnyRims) return world.Industry.WaterAt(new(ox + lx, wy, oz + lz));
            CubicSection s = lx < 0 ? nNegX : lx >= 16 ? nPosX : lz < 0 ? nNegZ : lz >= 16 ? nPosZ : ly < 0 ? nNegY : nPosY;
            if (s != null) return s.GetBlock(lx & 15, ly & 15, lz & 15);
            if (!isInfinite) return BlockType.Air;
            return atEdge && !MDSM.Worlds.Streaming.Coordinates.Valid(ox + lx, oz + lz) ? BlockType.Air : BlockType.Bedrock;
        }
        bool VisibleFast(int lx, int ly, int lz)
        {
            BlockType b = Neighbor(lx, ly, lz);
            return !Water.IsWater(b) && !Blocks.IsOpaque(b);
        }

        for (int ly = 0; ly < 16; ly++)
        {
            int wy = oy + ly;
            bool innerY = uniformWater && ly > 0 && ly < 15;
            for (int lz = 0; lz < 16; lz++)
            {
                int xStep = innerY && lz > 0 && lz < 15 ? 15 : 1;
                long wz = oz + lz;
                for (int lx = 0; lx < 16; lx += xStep)
                {
                    if (!uniformWater && !Water.IsWater(section.GetBlock(lx, ly, lz))) continue;
                    bool top = VisibleFast(lx, ly + 1, lz), bottom = VisibleFast(lx, ly - 1, lz),
                        near = VisibleFast(lx, ly, lz - 1), far = VisibleFast(lx, ly, lz + 1),
                        left = VisibleFast(lx - 1, ly, lz), right = VisibleFast(lx + 1, ly, lz);
                    if (!(top || bottom || near || far || left || right)) continue;
                    EmitCellSection(world, light, faces, ox + lx, wy, wz, lx, lz, top, bottom, near, far, left, right, blender.GetWaterTint(lx, lz));
                }
            }
        }
    }

    private static void EmitCellSection(World world, BlockLighting.SectionPage light, List<WaterFace> faces, long x, int y, long z, float vx, float vz,
        bool top, bool bottom, bool near, bool far, bool left, bool right, Color tint)
    {
        if (!(top || bottom || near || far || left || right)) return;
        byte depth = 1;
        for (int dy = 1; dy < 15 && y - dy >= world.MinY; dy++)
        {
            if (!Water.IsWater(world.GetBlock(x, y - dy, z))) break;
            depth++;
        }
        Vector3 a = new(vx, y + Water.CornerHeight(world, x, y, z), vz);
        Vector3 b = new(vx + 1, y + Water.CornerHeight(world, x + 1, y, z), vz);
        Vector3 c = new(vx + 1, y + Water.CornerHeight(world, x + 1, y, z + 1), vz + 1);
        Vector3 d = new(vx, y + Water.CornerHeight(world, x, y, z + 1), vz + 1);
        if (top) faces.Add(new WaterFace(d, c, b, a, 1, light.At(x, y + 1, z), Depth: depth, Tint: tint));
        if (near) faces.Add(new WaterFace(new(vx + 1, y, vz), new(vx, y, vz), a, b, 0.9f, light.At(x, y, z - 1), Side: true, Depth: depth, Tint: tint));
        if (far) faces.Add(new WaterFace(new(vx, y, vz + 1), new(vx + 1, y, vz + 1), c, d, 0.9f, light.At(x, y, z + 1), Side: true, Depth: depth, Tint: tint));
        if (left) faces.Add(new WaterFace(new(vx, y, vz), new(vx, y, vz + 1), d, a, 0.78f, light.At(x - 1, y, z), Side: true, Depth: depth, Tint: tint));
        if (right) faces.Add(new WaterFace(new(vx + 1, y, vz + 1), new(vx + 1, y, vz), b, c, 0.78f, light.At(x + 1, y, z), Side: true, Depth: depth, Tint: tint));
        if (bottom) faces.Add(new WaterFace(new(vx, y, vz), new(vx + 1, y, vz), new(vx + 1, y, vz + 1), new(vx, y, vz + 1), 0.5f, light.At(x, y - 1, z), Depth: depth, Tint: tint));
    }

    private static void EmitCell(World world, BlockLighting.Page light, List<WaterFace> faces, long x, int y, long z,
        bool top, bool bottom, bool near, bool far, bool left, bool right, Color tint)
    {
        if (!(top || bottom || near || far || left || right)) return;
        byte depth = 1;
        for (int dy = 1; dy < 15 && y - dy >= 0; dy++)
        {
            if (!Water.IsWater(world.GetBlock(x, y - dy, z))) break;
            depth++;
        }
        Vector3 a = new(x, y + Water.CornerHeight(world, x, y, z), z);
        Vector3 b = new(x + 1, y + Water.CornerHeight(world, x + 1, y, z), z);
        Vector3 c = new(x + 1, y + Water.CornerHeight(world, x + 1, y, z + 1), z + 1);
        Vector3 d = new(x, y + Water.CornerHeight(world, x, y, z + 1), z + 1);
        if (top) faces.Add(new WaterFace(d, c, b, a, 1, light.At(x, y + 1, z), Depth: depth, Tint: tint));
        if (near) faces.Add(new WaterFace(new(x + 1, y, z), new(x, y, z), a, b, 0.9f, light.At(x, y, z - 1), Side: true, Depth: depth, Tint: tint));
        if (far) faces.Add(new WaterFace(new(x, y, z + 1), new(x + 1, y, z + 1), c, d, 0.9f, light.At(x, y, z + 1), Side: true, Depth: depth, Tint: tint));
        if (left) faces.Add(new WaterFace(new(x, y, z), new(x, y, z + 1), d, a, 0.78f, light.At(x - 1, y, z), Side: true, Depth: depth, Tint: tint));
        if (right) faces.Add(new WaterFace(new(x + 1, y, z + 1), new(x + 1, y, z), b, c, 0.78f, light.At(x + 1, y, z), Side: true, Depth: depth, Tint: tint));
        if (bottom) faces.Add(new WaterFace(new(x, y, z), new(x + 1, y, z), new(x + 1, y, z + 1), new(x, y, z + 1), 0.5f, light.At(x, y - 1, z), Depth: depth, Tint: tint));
    }
}
