using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal readonly record struct WaterFace(Vector3 A, Vector3 B, Vector3 C, Vector3 D, float Shade,byte Light=0xe0,bool Side=false)
{
    public Vector3 Center => (A + B + C + D) * 0.25f;
    public void CopyTo(VertexPositionColorTexture[] vertices, int offset)
    {
        Color color = FlatLighting.Encode(new Color(new Vector4(Shade, Shade, Shade, 0.58f)),Light);
        // Standalone tile: stay inside texel centers just like the terrain atlas.
        const float lo = 0.5f / 16, hi = 15.5f / 16;
        var a = new VertexPositionColorTexture(A, color, new Vector2(lo, hi));
        var b = new VertexPositionColorTexture(B, color, new Vector2(hi, hi));
        var c = new VertexPositionColorTexture(C, color, new Vector2(hi, Side ? MathHelper.Lerp(hi,lo,C.Y-B.Y) : lo));
        var d = new VertexPositionColorTexture(D, color, new Vector2(lo, Side ? MathHelper.Lerp(hi,lo,D.Y-A.Y) : lo));
        vertices[offset] = a; vertices[offset + 1] = c; vertices[offset + 2] = b;
        vertices[offset + 3] = a; vertices[offset + 4] = d; vertices[offset + 5] = c;
    }
}

internal static class WaterMeshBuilder
{
    public static void Build(World world, Chunk chunk, List<WaterFace> faces)
    {
        faces.Clear();
        if (chunk.WaterCount == 0&&!world.Industry.HasRim(chunk)) return;
        var light=world.Lighting.GetPage(chunk.X,chunk.Z);
        for (int y = 0; y < World.Height; y++)
        for (long z = chunk.OriginZ; z < chunk.OriginZ + Chunk.Size; z++)
        for (long x = chunk.OriginX; x < chunk.OriginX + Chunk.Size; x++)
        {
            if (!Water.IsWater(world.Industry.WaterAt(new(x,y,z)))) continue;
            bool Visible(long nx, int ny, long nz) => !Water.IsWater(world.Industry.WaterAt(new(nx,ny,nz))) && !Blocks.IsOpaque(world.Industry.WaterAt(new(nx,ny,nz)));
            bool top = Visible(x, y + 1, z), bottom = Visible(x, y - 1, z), near = Visible(x, y, z - 1), far = Visible(x, y, z + 1),
                left = Visible(x - 1, y, z), right = Visible(x + 1, y, z);
            // Deep lakes contain mostly enclosed cells: no corner-height work or geometry for them.
            if (!(top || bottom || near || far || left || right)) continue;
            Vector3 a = new(x, y + Water.CornerHeight(world, x, y, z), z);
            Vector3 b = new(x + 1, y + Water.CornerHeight(world, x + 1, y, z), z);
            Vector3 c = new(x + 1, y + Water.CornerHeight(world, x + 1, y, z + 1), z + 1);
            Vector3 d = new(x, y + Water.CornerHeight(world, x, y, z + 1), z + 1);
            if (top) faces.Add(new WaterFace(d, c, b, a, 1,light.At(x,y+1,z)));
            if (near) faces.Add(new WaterFace(new(x + 1, y, z), new(x, y, z), a, b, 0.9f,light.At(x,y,z-1),Side:true));
            if (far) faces.Add(new WaterFace(new(x, y, z + 1), new(x + 1, y, z + 1), c, d, 0.9f,light.At(x,y,z+1),Side:true));
            if (left) faces.Add(new WaterFace(new(x, y, z), new(x, y, z + 1), d, a, 0.78f,light.At(x-1,y,z),Side:true));
            if (right) faces.Add(new WaterFace(new(x + 1, y, z + 1), new(x + 1, y, z), b, c, 0.78f,light.At(x+1,y,z),Side:true));
            if (bottom) faces.Add(new WaterFace(new(x, y, z), new(x + 1, y, z), new(x + 1, y, z + 1), new(x, y, z + 1), 0.5f,light.At(x,y-1,z)));
        }
    }
}
