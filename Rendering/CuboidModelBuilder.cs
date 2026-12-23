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

    public int TextureWidth { get; private set; } = textureWidth;
    public int TextureHeight { get; private set; } = textureHeight;

    public void SetTextureSize(int width, int height)
    {
        TextureWidth = Math.Max(1, width);
        TextureHeight = Math.Max(1, height);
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
            int columns = Math.Max(1, TextureWidth / 16);
            Rectangle source = region ?? new Rectangle(faceTile % columns * 16, faceTile / columns * 16, Math.Min(16, TextureWidth), Math.Min(16, TextureHeight));
            Vector2 Uv(float u, float v) => new((source.X + TextureAtlas.EdgeInset + u * (source.Width - 2f * TextureAtlas.EdgeInset)) / TextureWidth,
                (source.Y + TextureAtlas.EdgeInset + v * (source.Height - 2f * TextureAtlas.EdgeInset)) / TextureHeight);
            Color color = new(tint.ToVector3() * shade);
            var va = new VertexPositionColorTexture(Vector3.Transform(a, transform), color, Uv(0, 1));
            var vb = new VertexPositionColorTexture(Vector3.Transform(b, transform), color, Uv(1, 1));
            var vc = new VertexPositionColorTexture(Vector3.Transform(c, transform), color, Uv(1, 0));
            var vd = new VertexPositionColorTexture(Vector3.Transform(d, transform), color, Uv(0, 0));
            Vertices[Count++] = va; Vertices[Count++] = vc; Vertices[Count++] = vb;
            Vertices[Count++] = va; Vertices[Count++] = vd; Vertices[Count++] = vc;
        }
    }

    public void CuboidBoxUv(
        Vector3 min,
        Vector3 max,
        Vector3 rawSizeUnits,
        Vector2 uvOffset,
        Matrix transform,
        Matrix shadeRotation,
        Color tint,
        BlockbenchFaceUvs? faceOverrides = null,
        bool unshaded = false)
    {
        if (Count + 36 > Vertices.Length) Array.Resize(ref Vertices, Vertices.Length * 2);

        float dx = MathF.Round(rawSizeUnits.X);
        float dy = MathF.Round(rawSizeUnits.Y);
        float dz = MathF.Round(rawSizeUnits.Z);
        float u = MathF.Round(uvOffset.X);
        float v = MathF.Round(uvOffset.Y);

        Vector3 tintVec = tint.ToVector3();
        float invW = 1f / TextureWidth;
        float invH = 1f / TextureHeight;
        float eps = TextureAtlas.EdgeInset;

        BlockbenchFaceUv uvUp = faceOverrides?.Up ?? new BlockbenchFaceUv(u + dz, v, u + dz + dx, v + dz);
        BlockbenchFaceUv uvDown = faceOverrides?.Down ?? new BlockbenchFaceUv(u + dz + dx, v, u + dz + dx + dx, v + dz);
        BlockbenchFaceUv uvEast = faceOverrides?.East ?? new BlockbenchFaceUv(u, v + dz, u + dz, v + dz + dy);                  // +X
        BlockbenchFaceUv uvNorth = faceOverrides?.North ?? new BlockbenchFaceUv(u + dz, v + dz, u + dz + dx, v + dz + dy);      // -Z (front)
        BlockbenchFaceUv uvWest = faceOverrides?.West ?? new BlockbenchFaceUv(u + dz + dx, v + dz, u + dz + dx + dz, v + dz + dy); // -X
        BlockbenchFaceUv uvSouth = faceOverrides?.South ?? new BlockbenchFaceUv(u + dz + dx + dz, v + dz, u + 2f * dz + 2f * dx, v + dz + dy); // +Z (back)

        // Left (+X, East) — meets Front (-Z) seamlessly at minZ (u1).
        EmitFace(
            new(max.X, min.Y, max.Z), new(max.X, min.Y, min.Z), new(max.X, max.Y, min.Z), new(max.X, max.Y, max.Z),
            Vector3.UnitX, uvEast, bottomLeft: true);
        // Right (-X, West) — meets Front (-Z) seamlessly at minZ (u0) and Back (+Z) at maxZ (u1).
        EmitFace(
            new(min.X, min.Y, min.Z), new(min.X, min.Y, max.Z), new(min.X, max.Y, max.Z), new(min.X, max.Y, min.Z),
            -Vector3.UnitX, uvWest, bottomLeft: true);
        // Top (+Y, Up) — minZ edge maps to v1 so it connects seamlessly with the forehead top (v0) of Front (-Z).
        EmitFaceTop(
            new(min.X, max.Y, max.Z), new(max.X, max.Y, max.Z), new(max.X, max.Y, min.Z), new(min.X, max.Y, min.Z),
            Vector3.UnitY, uvUp);
        // Bottom (-Y, Down)
        EmitFaceBottom(
            new(min.X, min.Y, min.Z), new(max.X, min.Y, min.Z), new(max.X, min.Y, max.Z), new(min.X, min.Y, max.Z),
            -Vector3.UnitY, uvDown);
        // Back (+Z, South)
        EmitFace(
            new(min.X, min.Y, max.Z), new(max.X, min.Y, max.Z), new(max.X, max.Y, max.Z), new(min.X, max.Y, max.Z),
            Vector3.UnitZ, uvSouth, bottomLeft: true);
        // Front (-Z, North) — viewer looking at front sees maxX on left (u0), minX on right (u1), maxY at top (v0).
        EmitFace(
            new(max.X, min.Y, min.Z), new(min.X, min.Y, min.Z), new(min.X, max.Y, min.Z), new(max.X, max.Y, min.Z),
            -Vector3.UnitZ, uvNorth, bottomLeft: true);

        Color FaceShade(Vector3 localNormal)
        {
            if (unshaded) return tint;
            Vector3 n = shadeRotation == Matrix.Identity ? localNormal : Vector3.TransformNormal(localNormal, shadeRotation);
            if (shadeRotation != Matrix.Identity)
            {
                float lenSq = n.LengthSquared();
                if (lenSq > 1e-6f) n /= MathF.Sqrt(lenSq);
            }
            float shade = Math.Clamp((n.Y >= 0f ? 0.84f + 0.16f * n.Y : 0.84f + 0.30f * n.Y) - 0.06f * MathF.Abs(n.X), 0.52f, 1.0f);
            return new Color(tintVec * shade);
        }

        Vector2 Inset(float px, float py, float maxPx, float maxPy, bool isMinX, bool isMinY)
        {
            float sx = MathF.Abs(maxPx - px) > 0.01f ? (isMinX ? px + eps : px - eps) : px;
            float sy = MathF.Abs(maxPy - py) > 0.01f ? (isMinY ? py + eps : py - eps) : py;
            return new Vector2(sx * invW, sy * invH);
        }

        void EmitFace(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, BlockbenchFaceUv uv, bool bottomLeft)
        {
            if (MathF.Abs(uv.U2 - uv.U1) < 0.001f || MathF.Abs(uv.V2 - uv.V1) < 0.001f) return;
            Color color = FaceShade(normal);
            Vector2 uvA = Inset(uv.U1, uv.V2, uv.U2, uv.V1, true, false);
            Vector2 uvB = Inset(uv.U2, uv.V2, uv.U1, uv.V1, false, false);
            Vector2 uvC = Inset(uv.U2, uv.V1, uv.U1, uv.V2, false, true);
            Vector2 uvD = Inset(uv.U1, uv.V1, uv.U2, uv.V2, true, true);
            _ = bottomLeft;
            var va = new VertexPositionColorTexture(Vector3.Transform(a, transform), color, uvA);
            var vb = new VertexPositionColorTexture(Vector3.Transform(b, transform), color, uvB);
            var vc = new VertexPositionColorTexture(Vector3.Transform(c, transform), color, uvC);
            var vd = new VertexPositionColorTexture(Vector3.Transform(d, transform), color, uvD);
            Vertices[Count++] = va; Vertices[Count++] = vc; Vertices[Count++] = vb;
            Vertices[Count++] = va; Vertices[Count++] = vd; Vertices[Count++] = vc;
        }

        void EmitFaceTop(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, BlockbenchFaceUv uv)
        {
            if (MathF.Abs(uv.U2 - uv.U1) < 0.001f || MathF.Abs(uv.V2 - uv.V1) < 0.001f) return;
            Color color = FaceShade(normal);
            // a=(minX,maxY,maxZ)->(U2,V1), b=(maxX,maxY,maxZ)->(U1,V1), c=(maxX,maxY,minZ)->(U1,V2), d=(minX,maxY,minZ)->(U2,V2)
            var va = new VertexPositionColorTexture(Vector3.Transform(a, transform), color, Inset(uv.U2, uv.V1, uv.U1, uv.V2, false, true));
            var vb = new VertexPositionColorTexture(Vector3.Transform(b, transform), color, Inset(uv.U1, uv.V1, uv.U2, uv.V2, true, true));
            var vc = new VertexPositionColorTexture(Vector3.Transform(c, transform), color, Inset(uv.U1, uv.V2, uv.U2, uv.V1, true, false));
            var vd = new VertexPositionColorTexture(Vector3.Transform(d, transform), color, Inset(uv.U2, uv.V2, uv.U1, uv.V1, false, false));
            Vertices[Count++] = va; Vertices[Count++] = vc; Vertices[Count++] = vb;
            Vertices[Count++] = va; Vertices[Count++] = vd; Vertices[Count++] = vc;
        }

        void EmitFaceBottom(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, BlockbenchFaceUv uv)
        {
            if (MathF.Abs(uv.U2 - uv.U1) < 0.001f || MathF.Abs(uv.V2 - uv.V1) < 0.001f) return;
            Color color = FaceShade(normal);
            // a=(minX,minY,minZ)->(U2,V1), b=(maxX,minY,minZ)->(U1,V1), c=(maxX,minY,maxZ)->(U1,V2), d=(minX,minY,maxZ)->(U2,V2)
            var va = new VertexPositionColorTexture(Vector3.Transform(a, transform), color, Inset(uv.U2, uv.V1, uv.U1, uv.V2, false, true));
            var vb = new VertexPositionColorTexture(Vector3.Transform(b, transform), color, Inset(uv.U1, uv.V1, uv.U2, uv.V2, true, true));
            var vc = new VertexPositionColorTexture(Vector3.Transform(c, transform), color, Inset(uv.U1, uv.V2, uv.U2, uv.V1, true, false));
            var vd = new VertexPositionColorTexture(Vector3.Transform(d, transform), color, Inset(uv.U2, uv.V2, uv.U1, uv.V1, false, false));
            Vertices[Count++] = va; Vertices[Count++] = vc; Vertices[Count++] = vb;
            Vertices[Count++] = va; Vertices[Count++] = vd; Vertices[Count++] = vc;
        }
    }

    public void Sphere(Vector3 center, float radius, Matrix transform, Color tint, int stacks = 6, int slices = 10)
    {
        int needed = stacks * slices * 6;
        while (Count + needed > Vertices.Length) Array.Resize(ref Vertices, Vertices.Length * 2);
        Vector2 uv = new(0.5f / Math.Max(1, TextureWidth), 0.5f / Math.Max(1, TextureHeight));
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
