using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.ContentModel;
using MDSM.Inventories;
using MDSM.Worlds;

namespace MDSM.Rendering;

// First-person 2D extruded item/plant geometry matching Minecraft Beta 1.7.3's ItemRenderer.renderItemIn2D:
// unit quad in [0..1, 0..1, -0.0625..0] with U mapped right-to-left (x=0 -> uMax, x=1 -> uMin)
// and exposed pixel edges extruded to 1/16 block thickness. Built once per selection and cached.
internal sealed class HeldSpriteMeshes
{
    internal const float Thickness = 0.0625f;

    private readonly record struct PageKey(bool Terrain, int Page);
    private readonly record struct CacheKey(ViewModelKind Kind, ItemId Item);
    internal readonly record struct SpriteMesh(VertexPositionColorTexture[] Vertices, Texture2D Texture);

    private readonly Dictionary<PageKey, (bool[] Opaque, int Width, int Height, Texture2D Texture)> _pages = new();
    private readonly Dictionary<CacheKey, SpriteMesh> _cache = new();
    private readonly TextureAtlas _atlas;
    private readonly GraphicsDevice _device;

    internal HeldSpriteMeshes(GraphicsDevice device, TextureAtlas atlas)
        : this(device, atlas.ItemAtlas)
    {
        _atlas = atlas;
    }

    internal HeldSpriteMeshes(GraphicsDevice device, Texture2D itemAtlas)
    {
        _device = device;
        _pages[new PageKey(false, 0)] = ReadAlpha(itemAtlas);
    }

    private (bool[] Opaque, int Width, int Height, Texture2D Texture) ReadAlpha(Texture2D texture)
    {
        var previous = _device.Textures[0];
        try
        {
            var pixels = new Color[texture.Width * texture.Height];
            texture.GetData(pixels);
            var opaque = new bool[pixels.Length];
            for (int i = 0; i < pixels.Length; i++) opaque[i] = pixels[i].A >= 128;
            return (opaque, texture.Width, texture.Height, texture);
        }
        finally
        {
            _device.Textures[0] = null;
            _device.Textures[0] = previous;
        }
    }

    private (bool[] Opaque, int Width, int Height, Texture2D Texture, Rectangle Region, Color Tint) Resolve(ViewModelKind kind, ItemId item)
    {
        bool terrain = kind == ViewModelKind.Plant;
        int page;
        Rectangle pixels;
        Color tint;
        if (terrain && Items.TryGetBlock(item, out BlockType block))
        {
            var region = TextureRegistries.Terrain.Region(Blocks.Get(block).SideTile);
            page = region.Page;
            pixels = region.Pixels;
            tint = DyePalette.Tint(block);
        }
        else
        {
            terrain = false;
            var region = TextureRegistries.Items.Region(Items.Get(item).Sprite);
            page = region.Page;
            pixels = region.Pixels;
            tint = PortableBlockSprites.Tint(item);
        }

        var key = new PageKey(terrain, page);
        if (!_pages.TryGetValue(key, out var pageData))
        {
            Texture2D texture = terrain ? _atlas.TerrainPage(page) : _atlas.ItemPage(page);
            pageData = ReadAlpha(texture);
            _pages.Add(key, pageData);
        }
        return (pageData.Opaque, pageData.Width, pageData.Height, pageData.Texture, pixels, tint);
    }

    internal VertexPositionColorTexture[] Get(ItemId item) => Get(new ViewModelSelection(ViewModelKind.Sprite, item)).Vertices;

    internal SpriteMesh Get(ViewModelSelection selection)
    {
        var key = new CacheKey(selection.Kind, selection.Item);
        if (_cache.TryGetValue(key, out var cached)) return cached;

        var (opaque, width, height, texture, region, tint) = Resolve(selection.Kind, selection.Item);
        int tx = region.X, ty = region.Y;
        int tileW = region.Width, tileH = region.Height;
        var vertices = new List<VertexPositionColorTexture>(768);

        bool Solid(int x, int y) => x >= 0 && x < tileW && y >= 0 && y < tileH && opaque[(ty + y) * width + tx + x];
        // Beta 1.7.3 renderItemIn2D maps x=0 -> uMax (px=tileW), x=1 -> uMin (px=0),
        // y=0 -> vMax (py=tileH), y=1 -> vMin (py=0), z=0 front to z=-0.0625 back.
        Vector3 P(int px, int py, float z) => new(1f - px / (float)tileW, 1f - py / (float)tileH, z);

        // Clockwise front-facing winding for RasterizerState.CullCounterClockwise.
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
        {
            vertices.Add(new(a, color, uvA));
            vertices.Add(new(b, color, uvB));
            vertices.Add(new(c, color, uvC));
            vertices.Add(new(a, color, uvA));
            vertices.Add(new(c, color, uvC));
            vertices.Add(new(d, color, uvD));
        }

        float insetU = TextureAtlas.EdgeInset / width;
        float insetV = TextureAtlas.EdgeInset / height;
        float uMin = tx / (float)width + insetU;
        float uMax = (tx + tileW) / (float)width - insetU;
        float vMin = ty / (float)height + insetV;
        float vMax = (ty + tileH) / (float)height - insetV;

        // Front face (z = 0, outward +Z): TL(0,1)->TR(1,1)->BR(1,0)->BL(0,0)
        // x=0 is px=tileW (uMax), x=1 is px=0 (uMin); y=1 is py=0 (vMin), y=0 is py=tileH (vMax).
        Quad(
            new(0f, 1f, 0f), new(1f, 1f, 0f), new(1f, 0f, 0f), new(0f, 0f, 0f),
            Color.White,
            new(uMax, vMin), new(uMin, vMin), new(uMin, vMax), new(uMax, vMax));

        // Back face (z = -Thickness, outward -Z): TR(1,1)->TL(0,1)->BL(0,0)->BR(1,0)
        Quad(
            new(1f, 1f, -Thickness), new(0f, 1f, -Thickness), new(0f, 0f, -Thickness), new(1f, 0f, -Thickness),
            new Color(235, 235, 235),
            new(uMin, vMin), new(uMax, vMin), new(uMax, vMax), new(uMin, vMax));

        // Exposed pixel side walls (outward clockwise winding).
        for (int py = 0; py < tileH; py++)
        {
            for (int px = 0; px < tileW; px++)
            {
                if (!Solid(px, py)) continue;
                Vector2 uv = new((tx + px + 0.5f) / width, (ty + py + 0.5f) / height);

                // Top edge (py - 1 empty, outward +Y): (xLo,yHi,-d)->(xHi,yHi,-d)->(xHi,yHi,0)->(xLo,yHi,0)
                if (!Solid(px, py - 1))
                    Quad(P(px + 1, py, -Thickness), P(px, py, -Thickness), P(px, py, 0f), P(px + 1, py, 0f),
                        new Color(245, 245, 245), uv, uv, uv, uv);

                // Bottom edge (py + 1 empty, outward -Y): (xLo,yLo,0)->(xHi,yLo,0)->(xHi,yLo,-d)->(xLo,yLo,-d)
                if (!Solid(px, py + 1))
                    Quad(P(px + 1, py + 1, 0f), P(px, py + 1, 0f), P(px, py + 1, -Thickness), P(px + 1, py + 1, -Thickness),
                        new Color(155, 155, 155), uv, uv, uv, uv);

                // +X edge (px - 1 empty, x = xHi, outward +X): (xHi,yHi,0)->(xHi,yHi,-d)->(xHi,yLo,-d)->(xHi,yLo,0)
                if (!Solid(px - 1, py))
                    Quad(P(px, py, 0f), P(px, py, -Thickness), P(px, py + 1, -Thickness), P(px, py + 1, 0f),
                        new Color(205, 205, 205), uv, uv, uv, uv);

                // -X edge (px + 1 empty, x = xLo, outward -X): (xLo,yHi,-d)->(xLo,yHi,0)->(xLo,yLo,0)->(xLo,yLo,-d)
                if (!Solid(px + 1, py))
                    Quad(P(px + 1, py, -Thickness), P(px + 1, py, 0f), P(px + 1, py + 1, 0f), P(px + 1, py + 1, -Thickness),
                        new Color(180, 180, 180), uv, uv, uv, uv);
            }
        }

        Vector3 tintVec = tint.ToVector3();
        if (tintVec != Vector3.One)
        {
            for (int i = 0; i < vertices.Count; i++)
            {
                var v = vertices[i];
                v.Color = new Color(v.Color.ToVector3() * tintVec);
                vertices[i] = v;
            }
        }

        var result = new SpriteMesh(vertices.ToArray(), texture);
        _cache[key] = result;
        return result;
    }
}
