using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Inventories;

namespace MDSM.Rendering;

// Small reusable CPU mesh for textured cuboid models. One batch can contain many mobs.
internal sealed class CuboidModelBuilder(int textureWidth, int textureHeight)
{
    public VertexPositionColorTexture[] Vertices = new VertexPositionColorTexture[4096];
    public int Count { get; private set; }
    public void Clear() => Count = 0;

    internal void Sprite(ItemId item,Vector3 center,Vector3 right,Vector3 up,Color tint)
    {
        if(Count+ItemSpriteGeometry.VertexCount>Vertices.Length)Array.Resize(ref Vertices,Vertices.Length*2);
        ItemSpriteGeometry.Fill(Vertices,Count,center,right,up,item);
        int end=Count+ItemSpriteGeometry.VertexCount;
        for(;Count<end;Count++)Vertices[Count].Color=tint;
    }

    public void Cuboid(Vector3 min, Vector3 max, Matrix transform, int tile, Color tint, int frontTile = -1, Rectangle? region = null)
    {
        if (Count + 36 > Vertices.Length) Array.Resize(ref Vertices, Vertices.Length * 2);
        Quad(new(max.X,min.Y,max.Z), new(max.X,min.Y,min.Z), new(max.X,max.Y,min.Z), new(max.X,max.Y,max.Z), tile, 0.78f);
        Quad(new(min.X,min.Y,min.Z), new(min.X,min.Y,max.Z), new(min.X,max.Y,max.Z), new(min.X,max.Y,min.Z), tile, 0.78f);
        Quad(new(min.X,max.Y,max.Z), new(max.X,max.Y,max.Z), new(max.X,max.Y,min.Z), new(min.X,max.Y,min.Z), tile, 1);
        Quad(new(min.X,min.Y,min.Z), new(max.X,min.Y,min.Z), new(max.X,min.Y,max.Z), new(min.X,min.Y,max.Z), tile, 0.5f);
        Quad(new(min.X,min.Y,max.Z), new(max.X,min.Y,max.Z), new(max.X,max.Y,max.Z), new(min.X,max.Y,max.Z), tile, 0.86f);
        Quad(new(max.X,min.Y,min.Z), new(min.X,min.Y,min.Z), new(min.X,max.Y,min.Z), new(max.X,max.Y,min.Z), frontTile < 0 ? tile : frontTile, 0.86f);

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int faceTile, float shade)
        {
            int columns = Math.Max(1,textureWidth / 16);
            Rectangle source = region ?? new Rectangle(faceTile % columns * 16, faceTile / columns * 16, Math.Min(16,textureWidth), Math.Min(16,textureHeight));
            Vector2 Uv(float u, float v) => new((source.X + TextureAtlas.EdgeInset + u * (source.Width - 2f * TextureAtlas.EdgeInset)) / textureWidth,
                (source.Y + TextureAtlas.EdgeInset + v * (source.Height - 2f * TextureAtlas.EdgeInset)) / textureHeight);
            Color color = new(tint.ToVector3() * shade);
            var va = new VertexPositionColorTexture(Vector3.Transform(a, transform), color, Uv(0, 1));
            var vb = new VertexPositionColorTexture(Vector3.Transform(b, transform), color, Uv(1, 1));
            var vc = new VertexPositionColorTexture(Vector3.Transform(c, transform), color, Uv(1, 0));
            var vd = new VertexPositionColorTexture(Vector3.Transform(d, transform), color, Uv(0, 0));
            Vertices[Count++] = va; Vertices[Count++] = vc; Vertices[Count++] = vb;
            Vertices[Count++] = va; Vertices[Count++] = vd; Vertices[Count++] = vc;
        }
    }

    public void Sphere(Vector3 center, float radius, Matrix transform, Color tint, int stacks = 6, int slices = 10)
    {
        int needed = stacks * slices * 6;
        while (Count + needed > Vertices.Length) Array.Resize(ref Vertices, Vertices.Length * 2);
        Vector2 uv = new(0.5f / Math.Max(1, textureWidth), 0.5f / Math.Max(1, textureHeight));
        Vector3 Point(int stack, int slice, out Vector3 normal)
        {
            float phi = MathHelper.Pi * stack / stacks; // 0 = +Y pole, Pi = -Y pole
            float theta = MathHelper.TwoPi * slice / slices;
            float sinPhi = MathF.Sin(phi);
            normal = new Vector3(sinPhi * MathF.Cos(theta), MathF.Cos(phi), sinPhi * MathF.Sin(theta));
            return center + normal * radius;
        }
        Color Shade(Vector3 n)
        {
            float s = Math.Clamp(0.70f + 0.25f * n.Y - 0.10f * n.Z, 0.45f, 1f);
            return new Color(tint.ToVector3() * s);
        }
        void Tri(Vector3 p0, Vector3 n0, Vector3 p1, Vector3 n1, Vector3 p2, Vector3 n2)
        {
            Vector3 avgN = n0 + n1 + n2;
            // CullCounterClockwise keeps clockwise screen triangles: (p1-p0)x(p2-p0) points inward.
            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), avgN) > 0)
            {
                (p1, p2) = (p2, p1);
                (n1, n2) = (n2, n1);
            }
            Vertices[Count++] = new VertexPositionColorTexture(Vector3.Transform(p0, transform), Shade(n0), uv);
            Vertices[Count++] = new VertexPositionColorTexture(Vector3.Transform(p1, transform), Shade(n1), uv);
            Vertices[Count++] = new VertexPositionColorTexture(Vector3.Transform(p2, transform), Shade(n2), uv);
        }
        for (int st = 0; st < stacks; st++)
        {
            for (int sl = 0; sl < slices; sl++)
            {
                Vector3 a = Point(st, sl, out Vector3 na);
                Vector3 b = Point(st + 1, sl, out Vector3 nb);
                Vector3 c = Point(st + 1, sl + 1, out Vector3 nc);
                Vector3 d = Point(st, sl + 1, out Vector3 nd);
                if (st > 0) Tri(a, na, b, nb, d, nd);
                if (st < stacks - 1) Tri(b, nb, c, nc, d, nd);
            }
        }
    }
}
