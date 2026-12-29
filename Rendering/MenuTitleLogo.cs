using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace MDSM.Rendering;

// 3D voxel-extruded geology & molten-heat "MDSM" title monument.
// Uses exact back-to-front painter's order so it renders identically on DepthFormat.None and DepthFormat.Depth24,
// sampling real terrain.png tiles (zero procedural texture synthesis) with phase-locked 4x4 sub-tile crops.
internal sealed class MenuTitleLogo : IDisposable
{
    private const int GridW = 62;
    private const int GridH = 20;
    private const int GridD = 12;

    // Terrain.png tile indices (Page 0, all 100% opaque).
    private const int TileStone = 3;
    private const int TileCobble = 8;
    private const int TileBedrock = 11;
    private const int TileCoalOre = 20;
    private const int TileObsidian = 29;
    private const int TileLava = 50;
    private const int TileSlate = 244;
    private const int TileBasalt = 248;

    private enum VoxelKind : byte
    {
        Empty = 0,
        Letter = 1,
        Rock = 2,
        Coal = 3,
        EmberCoal = 4,
    }

    private readonly struct VoxelCell
    {
        public readonly VoxelKind Kind;
        public readonly int Tile;
        public readonly float Heat;       // 0..1 molten glow intensity
        public readonly float Speckle;    // -1..+1 mineral/slag/ember fleck bias
        public readonly bool BrightEmber; // hot incandescent fleck

        public VoxelCell(VoxelKind kind, int tile, float heat, float speckle, bool brightEmber)
        {
            Kind = kind;
            Tile = tile;
            Heat = heat;
            Speckle = speckle;
            BrightEmber = brightEmber;
        }
    }

    private readonly struct EmberSpec
    {
        public readonly float BaseX;
        public readonly float BaseY;
        public readonly float BaseZ;
        public readonly float RiseHeight;
        public readonly float Speed;
        public readonly float Phase;
        public readonly float SwayAmp;
        public readonly float SwayFreq;
        public readonly float Size;
        public readonly Color Color;

        public EmberSpec(float bx, float by, float bz, float rise, float speed, float phase, float swayAmp, float swayFreq, float size, Color color)
        {
            BaseX = bx; BaseY = by; BaseZ = bz;
            RiseHeight = rise; Speed = speed; Phase = phase;
            SwayAmp = swayAmp; SwayFreq = swayFreq;
            Size = size; Color = color;
        }
    }

    // Tall 13-voxel bold monumental letterforms (row 0 = top y=17, row 12 = bottom y=5).
    private static readonly string[] GlyphM =
    {
        "11100000111",
        "11110001111",
        "11111011111",
        "11101110111",
        "11101110111",
        "11100100111",
        "11100000111",
        "11100000111",
        "11100000111",
        "11100000111",
        "11100000111",
        "11100000111",
        "11100000111",
    };

    private static readonly string[] GlyphD =
    {
        "1111111100",
        "1111111110",
        "1110001111",
        "1110000111",
        "1110000111",
        "1110000111",
        "1110000111",
        "1110000111",
        "1110000111",
        "1110000111",
        "1110001111",
        "1111111110",
        "1111111100",
    };

    private static readonly string[] GlyphS =
    {
        "0111111110",
        "1111111111",
        "1110000111",
        "1110000000",
        "1110000000",
        "0111111110",
        "0111111110",
        "0000000111",
        "0000000111",
        "0000000111",
        "1110000111",
        "1111111111",
        "0111111110",
    };

    private readonly GraphicsDevice _device;
    private readonly Texture2D _atlasTexture;
    private readonly BasicEffect _solidEffect;
    private readonly BasicEffect _shadowEffect;
    private readonly BasicEffect _glowEffect;
    private readonly BasicEffect _emberEffect;
    private readonly VertexBuffer _solidBuffer;
    private readonly int _solidPrimitives;
    private readonly VertexBuffer _glowBuffer;
    private readonly int _glowPrimitives;

    private readonly Vector3 _camPos;
    private readonly Matrix _view;
    private readonly float _modelAspect;
    private readonly BoundingBox _projectedBounds;

    private readonly EmberSpec[] _embers;
    private readonly VertexPositionColor[] _emberVerts;
    private double _seconds;

    internal void Update(double elapsed)
    {
        if (double.IsFinite(elapsed) && elapsed > 0)
            _seconds = (_seconds + elapsed) % 10000.0;
    }

    internal MenuTitleLogo(GraphicsDevice device, TextureAtlas atlas)
    {
        _device = device;
        _atlasTexture = atlas.Texture;

        var grid = BuildVoxelMonument();

        // Symmetrical Minecraft-inspired hero perspective: elevated enough to show crisp sunlit top ledges
        // and the cradling rock/coal bed, low enough that the tall front faces read proud and monumental.
        Vector3 center = new(GridW * 0.5f, 8.6f, 5.5f);
        _camPos = new(GridW * 0.5f, center.Y + 8.6f, center.Z + 50.0f);
        _view = Matrix.CreateLookAt(_camPos, center, Vector3.Up);

        BuildMeshes(grid, _camPos, out var solidVerts, out var glowVerts);
        _solidPrimitives = solidVerts.Length / 3;
        _glowPrimitives = glowVerts.Length / 3;

        _solidBuffer = new VertexBuffer(device, typeof(VertexPositionColorTexture), solidVerts.Length, BufferUsage.WriteOnly);
        _solidBuffer.SetData(solidVerts);

        if (glowVerts.Length > 0)
        {
            _glowBuffer = new VertexBuffer(device, typeof(VertexPositionColorTexture), glowVerts.Length, BufferUsage.WriteOnly);
            _glowBuffer.SetData(glowVerts);
        }

        Matrix refProj = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(42f), 1f, 5f, 160f);
        Matrix refVp = _view * refProj;
        Vector3 minNdc = new(float.MaxValue), maxNdc = new(float.MinValue);
        for (int z = 0; z < GridD; z++)
        for (int y = 0; y < GridH; y++)
        for (int x = 0; x < GridW; x++)
        {
            if (grid[x, y, z].Kind == VoxelKind.Empty) continue;
            for (int cz = 0; cz <= 1; cz++)
            for (int cy = 0; cy <= 1; cy++)
            for (int cx = 0; cx <= 1; cx++)
            {
                Vector3 wp = new(x + cx, y + cy, z + cz);
                Vector4 clip = Vector4.Transform(wp, refVp);
                if (clip.W <= 0.001f) continue;
                Vector3 ndc = new(clip.X / clip.W, clip.Y / clip.W, clip.Z / clip.W);
                minNdc = Vector3.Min(minNdc, ndc);
                maxNdc = Vector3.Max(maxNdc, ndc);
            }
        }
        minNdc.X -= 0.018f; maxNdc.X += 0.018f;
        minNdc.Y -= 0.024f; maxNdc.Y += 0.024f;
        _projectedBounds = new BoundingBox(minNdc, maxNdc);
        _modelAspect = MathF.Max(1.0f, (maxNdc.X - minNdc.X) / MathF.Max(0.001f, maxNdc.Y - minNdc.Y));

        _embers = CreateEmbers(grid);
        _emberVerts = new VertexPositionColor[_embers.Length * 6];

        _solidEffect = new BasicEffect(device)
        {
            TextureEnabled = true,
            VertexColorEnabled = true,
            Texture = _atlasTexture,
            World = Matrix.Identity,
            View = _view,
            DiffuseColor = Vector3.One,
            LightingEnabled = false,
            FogEnabled = false,
        };
        _shadowEffect = new BasicEffect(device)
        {
            TextureEnabled = false,
            VertexColorEnabled = false,
            World = Matrix.CreateTranslation(0.45f, -0.85f, -1.0f),
            View = _view,
            DiffuseColor = Vector3.Zero,
            Alpha = 0.55f,
            LightingEnabled = false,
            FogEnabled = false,
        };
        _glowEffect = new BasicEffect(device)
        {
            TextureEnabled = true,
            VertexColorEnabled = true,
            Texture = _atlasTexture,
            World = Matrix.Identity,
            View = _view,
            DiffuseColor = Vector3.One,
            LightingEnabled = false,
            FogEnabled = false,
        };
        _emberEffect = new BasicEffect(device)
        {
            TextureEnabled = false,
            VertexColorEnabled = true,
            World = Matrix.Identity,
            View = _view,
            DiffuseColor = Vector3.One,
            LightingEnabled = false,
            FogEnabled = false,
        };
    }

    internal void Draw(Viewport viewport, int buttonTop)
    {
        if (viewport.Width <= 0 || viewport.Height <= 0 || _solidPrimitives == 0) return;

        int topMargin = viewport.Height < 300 ? 6 : Math.Clamp(viewport.Height / 28, 12, 26);
        int bottomGap = viewport.Height < 300 ? 8 : Math.Clamp(viewport.Height / 24, 14, 28);
        int availH = Math.Max(40, buttonTop - topMargin - bottomGap);
        int availW = Math.Max(80, (int)(viewport.Width * (viewport.Width < 500 ? 0.96f : 0.88f)));

        float targetW = Math.Min(availW, availH * _modelAspect);
        float targetH = targetW / _modelAspect;
        float rectLeft = (viewport.Width - targetW) * 0.5f;
        float rectTop = topMargin + (availH - targetH) * 0.52f;

        float ndcW = MathF.Max(0.001f, _projectedBounds.Max.X - _projectedBounds.Min.X);
        float ndcH = MathF.Max(0.001f, _projectedBounds.Max.Y - _projectedBounds.Min.Y);
        float targetLeftNdc = (rectLeft / viewport.Width) * 2f - 1f;
        float targetRightNdc = ((rectLeft + targetW) / viewport.Width) * 2f - 1f;
        float targetTopNdc = 1f - (rectTop / viewport.Height) * 2f;
        float targetBottomNdc = 1f - ((rectTop + targetH) / viewport.Height) * 2f;

        float sx = (targetRightNdc - targetLeftNdc) / ndcW;
        float sy = (targetTopNdc - targetBottomNdc) / ndcH;
        float ox = targetLeftNdc - _projectedBounds.Min.X * sx;
        float oy = targetBottomNdc - _projectedBounds.Min.Y * sy;

        Matrix refProj = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(42f), 1f, 5f, 160f);
        Matrix clipMap = new(
            sx, 0, 0, 0,
            0, sy, 0, 0,
            0, 0, 1, 0,
            ox, oy, 0, 1);
        Matrix projection = refProj * clipMap;

        BlendState prevBlend = _device.BlendState;
        DepthStencilState prevDepth = _device.DepthStencilState;
        RasterizerState prevRaster = _device.RasterizerState;
        SamplerState prevSampler = _device.SamplerStates[0];
        Texture prevTex = _device.Textures[0];

        try
        {
            _device.DepthStencilState = DepthStencilState.None;
            _device.RasterizerState = RasterizerState.CullCounterClockwise;
            _device.SamplerStates[0] = SamplerState.PointClamp;
            _device.SetVertexBuffer(_solidBuffer);

            // Pass 1: Perspective drop shadow for crisp separation off bright sky & clouds.
            _device.BlendState = BlendState.AlphaBlend;
            _shadowEffect.Projection = projection;
            foreach (EffectPass pass in _shadowEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawPrimitives(PrimitiveType.TriangleList, 0, _solidPrimitives);
            }

            // Pass 2: Sculpted 3D voxel monument (exact painter's order, cohesive terrain.png Stone/Lava/Basalt/Slate/Coal).
            _device.BlendState = BlendState.Opaque;
            _solidEffect.Projection = projection;
            _solidEffect.Texture = _atlasTexture;
            foreach (EffectPass pass in _solidEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawPrimitives(PrimitiveType.TriangleList, 0, _solidPrimitives);
            }

            // Pass 3: Occlusion-tested additive heat glow across lower letters & smoldering coal pockets.
            float pulse = 0.88f + 0.12f * MathF.Sin((float)(_seconds * 2.1));
            if (_glowBuffer != null && _glowPrimitives > 0)
            {
                _device.BlendState = BlendState.Additive;
                _device.SetVertexBuffer(_glowBuffer);
                _glowEffect.Projection = projection;
                _glowEffect.Texture = _atlasTexture;
                _glowEffect.Alpha = pulse;
                foreach (EffectPass pass in _glowEffect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    _device.DrawPrimitives(PrimitiveType.TriangleList, 0, _glowPrimitives);
                }
            }

            // Pass 4: Crisp rising ember sparks drifting from the coals up past the hot letters.
            _device.SetVertexBuffer(null);
            _device.BlendState = BlendState.Additive;
            _device.RasterizerState = RasterizerState.CullNone;
            FillEmberVertices((float)_seconds);
            _emberEffect.Projection = projection;
            foreach (EffectPass pass in _emberEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawUserPrimitives(PrimitiveType.TriangleList, _emberVerts, 0, _embers.Length * 2);
            }
        }
        finally
        {
            _device.SetVertexBuffer(null);
            _device.BlendState = prevBlend;
            _device.DepthStencilState = prevDepth;
            _device.RasterizerState = prevRaster;
            _device.SamplerStates[0] = prevSampler;
            _device.Textures[0] = prevTex;
        }
    }

    private void FillEmberVertices(float time)
    {
        Vector3 right = Vector3.Normalize(Vector3.Cross(new Vector3(GridW * 0.5f, 8.6f, 5.5f) - _camPos, Vector3.Up));
        Vector3 up = Vector3.Up;
        for (int i = 0; i < _embers.Length; i++)
        {
            ref readonly EmberSpec e = ref _embers[i];
            float t = (time * e.Speed + e.Phase) % 1f;
            float fade = t < 0.14f ? t / 0.14f : t > 0.72f ? (1f - t) / 0.28f : 1f;
            float flicker = 0.78f + 0.22f * MathF.Sin(time * 8.5f + e.Phase * 23f);
            float alpha = Math.Clamp(fade * flicker, 0f, 1f);
            float px = e.BaseX + MathF.Sin(time * e.SwayFreq + e.Phase * 17f) * e.SwayAmp;
            float py = e.BaseY + t * e.RiseHeight;
            float pz = e.BaseZ;
            Vector3 c = new(px, py, pz);
            float s = e.Size * (1f - t * 0.30f);
            Color col = e.Color * alpha;

            Vector3 a = c - right * s + up * s;
            Vector3 b = c + right * s + up * s;
            Vector3 d = c + right * s - up * s;
            Vector3 f = c - right * s - up * s;
            int o = i * 6;
            _emberVerts[o] = new VertexPositionColor(a, col);
            _emberVerts[o + 1] = new VertexPositionColor(b, col);
            _emberVerts[o + 2] = new VertexPositionColor(d, col);
            _emberVerts[o + 3] = new VertexPositionColor(a, col);
            _emberVerts[o + 4] = new VertexPositionColor(d, col);
            _emberVerts[o + 5] = new VertexPositionColor(f, col);
        }
    }

    private static VoxelCell[,,] BuildVoxelMonument()
    {
        var grid = new VoxelCell[GridW, GridH, GridD];

        // 1. Tall, ultra-legible M D S M letters (13 tall, y=5..17, 4 thick z=4..7, 3-voxel clear gaps).
        PlaceGlyph(grid, GlyphM, 5, 5, 4, 7, 0);
        PlaceGlyph(grid, GlyphD, 19, 5, 4, 7, 1);
        PlaceGlyph(grid, GlyphS, 32, 5, 4, 7, 2);
        PlaceGlyph(grid, GlyphM, 45, 5, 4, 7, 3);

        // 2. Sculpt a wildly jagged, irregular rocky outcrop & dark coal base cradling the bottom (y=0..5).
        //    Carves deep uneven recesses on the underside so it reads as torn volcanic bedrock, NOT a flat barge!
        for (int z = 2; z <= 9; z++)
        for (int x = 1; x < GridW - 1; x++)
        {
            float nx = (x - (GridW - 1) * 0.5f) / ((GridW - 2) * 0.5f); // -1..+1
            float edge = MathF.Abs(nx);
            if (edge > 0.96f) continue;

            float lowNoise = ValueNoise(x * 0.23f, z * 0.36f, 17);
            float ridgeWave = MathF.Sin(x * 0.36f + 0.6f) * 0.5f + 0.5f;
            float spike = ValueNoise(x * 0.52f, z * 0.48f, 43);

            // Asymmetric ragged underside: dips to y=0 under peaks/crags, rises to y=2..3 in carved notches.
            int yMin = 2;
            if (edge < 0.85f && (ridgeWave > 0.45f || lowNoise > 0.48f)) yMin = 1;
            if (edge < 0.72f && z is >= 3 and <= 7 && ridgeWave > 0.68f && spike > 0.42f) yMin = 0;
            if (z is 2 or 9) yMin = Math.Max(yMin, 2);
            if (edge > 0.84f) yMin = Math.Max(yMin, 2 + (spike < 0.45f ? 1 : 0));

            // Keep base LOW beneath letter bodies (yMax <= 4..5) so the entire glowing bottom bars of D & S stay visible!
            bool inGap = x is (>= 15 and <= 19) or (>= 28 and <= 32) or (>= 41 and <= 45);
            bool outerFlank = x is <= 6 or >= 55;
            float hFloat = 3.1f + lowNoise * 1.6f + (inGap ? 1.15f : 0f) + (outerFlank ? 1.0f : 0f);
            if (z == 9) hFloat -= 1.0f;
            if (z == 2) hFloat -= 0.7f;
            int yMax = Math.Clamp((int)MathF.Round(hFloat), yMin, inGap ? 5 : outerFlank ? 6 : 4);

            // Taper jagged air holes at extreme front/back corners.
            if ((z is 2 or 9) && lowNoise < 0.34f) continue;
            if (edge > 0.90f && spike < 0.48f) continue;

            for (int y = yMin; y <= yMax; y++)
            {
                if (grid[x, y, z].Kind == VoxelKind.Letter) continue;
                grid[x, y, z] = MakeRockOrCoal(x, y, z, yMax);
            }
        }

        // 3. Asymmetric foreground rock knuckles hugging ONLY the outer feet and gap crevices
        //    (keeps 100% of D and S lower glowing bars clearly exposed and blazing!).
        StampBoulder(grid, cx: 4, cy: 5, cz: 8, rx: 2.8f, ry: 2.8f, rz: 2.0f, hotCore: false, seed: 101, maxY: 7);
        StampBoulder(grid, cx: 17, cy: 4, cz: 8, rx: 2.3f, ry: 2.0f, rz: 1.8f, hotCore: true, seed: 102, maxY: 6);
        StampBoulder(grid, cx: 30, cy: 4, cz: 8, rx: 2.2f, ry: 2.0f, rz: 1.8f, hotCore: true, seed: 103, maxY: 6);
        StampBoulder(grid, cx: 43, cy: 4, cz: 8, rx: 2.4f, ry: 2.2f, rz: 1.8f, hotCore: true, seed: 104, maxY: 6);
        StampBoulder(grid, cx: 57, cy: 5, cz: 8, rx: 2.9f, ry: 2.8f, rz: 2.0f, hotCore: false, seed: 105, maxY: 7);

        // Low craggy rock teeth along the front underside to break up any horizontal flatness.
        StampBoulder(grid, cx: 11, cy: 2, cz: 7, rx: 2.6f, ry: 2.3f, rz: 1.9f, hotCore: true, seed: 111, maxY: 4);
        StampBoulder(grid, cx: 24, cy: 2, cz: 7, rx: 2.5f, ry: 2.2f, rz: 1.9f, hotCore: false, seed: 112, maxY: 4);
        StampBoulder(grid, cx: 37, cy: 2, cz: 7, rx: 2.7f, ry: 2.4f, rz: 1.9f, hotCore: true, seed: 113, maxY: 4);
        StampBoulder(grid, cx: 50, cy: 2, cz: 7, rx: 2.6f, ry: 2.2f, rz: 1.9f, hotCore: true, seed: 114, maxY: 4);

        // 4. Rear dark volcanic crags framing ONLY outer shoulders and low gaps (strictly below y<=6 behind gaps
        //    so every interior counter of D, S, and M remains 100% open to the sky!).
        StampBoulder(grid, cx: 3, cy: 6, cz: 2, rx: 2.8f, ry: 3.0f, rz: 1.9f, hotCore: false, seed: 201, maxY: 8);
        StampBoulder(grid, cx: 17, cy: 5, cz: 2, rx: 2.2f, ry: 2.0f, rz: 1.6f, hotCore: false, seed: 202, maxY: 6);
        StampBoulder(grid, cx: 30, cy: 5, cz: 2, rx: 2.2f, ry: 2.0f, rz: 1.6f, hotCore: false, seed: 203, maxY: 6);
        StampBoulder(grid, cx: 43, cy: 5, cz: 2, rx: 2.2f, ry: 2.0f, rz: 1.6f, hotCore: false, seed: 204, maxY: 6);
        StampBoulder(grid, cx: 58, cy: 6, cz: 2, rx: 2.8f, ry: 3.2f, rz: 1.9f, hotCore: false, seed: 205, maxY: 8);

        // 5. Targeted smoldering coal pockets (~25% of seam/crevice voxels) so dark rock & black coal dominate the base
        //    and the glowing red-hot bottoms of the LETTERS remain the dramatic hero focal point!
        for (int z = 2; z <= 9; z++)
        for (int y = 1; y <= 5; y++)
        for (int x = 3; x < GridW - 3; x++)
        {
            if (grid[x, y, z].Kind is not (VoxelKind.Rock or VoxelKind.Coal)) continue;
            bool touchesLetter = HasNeighbor(grid, x, y, z, VoxelKind.Letter);
            uint h = Hash(x, y, z, 919);
            if (touchesLetter && y <= 4 && (h % 5) == 0)
            {
                grid[x, y, z] = new VoxelCell(VoxelKind.EmberCoal, TileLava, 0.90f, 0.45f, true);
            }
            else if (y <= 3 && (h % 19) == 0)
            {
                grid[x, y, z] = new VoxelCell(VoxelKind.EmberCoal, TileLava, 0.80f, 0.35f, true);
            }
            else if (y <= 4 && (h % 5) <= 1)
            {
                grid[x, y, z] = new VoxelCell(VoxelKind.Coal, (h & 1) == 0 ? TileCoalOre : TileObsidian, 0.05f, -0.35f, false);
            }
        }

        return grid;
    }

    private static void PlaceGlyph(VoxelCell[,,] grid, string[] glyph, int startX, int startY, int z0, int z1, int letterIndex)
    {
        int rows = glyph.Length;
        for (int row = 0; row < rows; row++)
        {
            int y = startY + (rows - 1 - row);
            string line = glyph[row];
            for (int col = 0; col < line.Length; col++)
            {
                if (line[col] != '1') continue;
                int x = startX + col;
                for (int z = z0; z <= z1; z++)
                {
                    uint h = Hash(x, y, z, 71 + letterIndex * 29);
                    float n = (h & 255) / 255f;
                    float wave = ValueNoise(x * 0.25f + letterIndex * 1.9f, z * 0.35f, 97);
                    // Heat front spans y = 10.1..11.7 so the ENTIRE lower 45–50% of every letter blazes red-hot!
                    float crackTongue = ValueNoise(x * 0.68f, y * 0.28f, 151) > 0.78f ? 1.15f : 0f;
                    float heatLine = 10.3f + wave * 1.4f + crackTongue;
                    float heat = Math.Clamp((heatLine - y) / 5.4f, 0f, 1f);

                    bool brightEmber = false;
                    float speckle = 0f;
                    // Cohesive carved Stone tile across the whole letter body (NO birch-like Marble/CoalOre patchwork!).
                    // Switch to Lava tile only on the fiercest molten bottom or isolated hot ember speckles.
                    int tile = TileStone;
                    if (heat > 0.70f)
                    {
                        tile = n < 0.76f ? TileLava : TileStone;
                        if (n > 0.80f) { speckle = -0.65f; tile = TileStone; } // dark cooled slag fleck!
                        else if (n < 0.28f) { speckle = 0.65f; brightEmber = true; }
                    }
                    else if (heat > 0.22f)
                    {
                        if (n < 0.14f) { tile = TileLava; brightEmber = true; speckle = 0.65f; heat = MathF.Max(heat, 0.82f); }
                        else if (n > 0.82f) { speckle = -0.62f; } // crisp dark cooled crust fleck
                        else if (n < 0.24f) { speckle = 0.32f; brightEmber = true; }
                        else { speckle = (n - 0.5f) * 0.14f; }
                    }
                    else
                    {
                        // Cool upper stone: clean, readable, subtle mineral grain + occasional tiny rising ember fleck.
                        if (n < 0.045f && y <= 13) { tile = TileLava; heat = 0.58f; brightEmber = true; speckle = 0.55f; }
                        else if (n > 0.87f) { speckle = -0.24f; } // gentle dark mineral speckle
                        else if (n < 0.16f) { speckle = 0.08f; }  // faint light quartz speckle
                        else { speckle = (n - 0.5f) * 0.08f; }
                    }

                    grid[x, y, z] = new VoxelCell(VoxelKind.Letter, tile, heat, speckle, brightEmber);
                }
            }
        }
    }

    private static VoxelCell MakeRockOrCoal(int x, int y, int z, int yMax)
    {
        uint h = Hash(x, y, z, 555);
        float n = (h & 255) / 255f;
        float vein = ValueNoise(x * 0.36f, y * 0.42f + z * 0.25f, 88);
        if (vein > 0.77f && n < 0.34f)
            return new VoxelCell(VoxelKind.EmberCoal, TileLava, 0.86f, 0.4f, true);
        if (vein > 0.62f || n < 0.28f)
            return new VoxelCell(VoxelKind.Coal, n < 0.14f ? TileObsidian : TileCoalOre, 0.08f, -0.35f, false);
        int tile = n < 0.45f ? TileBasalt : n < 0.76f ? TileSlate : n < 0.90f ? TileCobble : TileBedrock;
        return new VoxelCell(VoxelKind.Rock, tile, 0f, (n - 0.5f) * 0.22f, false);
    }

    private static void StampBoulder(VoxelCell[,,] grid, int cx, int cy, int cz, float rx, float ry, float rz, bool hotCore, int seed, int maxY)
    {
        int x0 = Math.Max(0, (int)MathF.Floor(cx - rx - 1));
        int x1 = Math.Min(GridW - 1, (int)MathF.Ceiling(cx + rx + 1));
        int y0 = Math.Max(0, (int)MathF.Floor(cy - ry - 1));
        int y1 = Math.Min(Math.Min(GridH - 1, maxY), (int)MathF.Ceiling(cy + ry + 1));
        int z0 = Math.Max(0, (int)MathF.Floor(cz - rz - 1));
        int z1 = Math.Min(GridD - 1, (int)MathF.Ceiling(cz + rz + 1));

        for (int z = z0; z <= z1; z++)
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            float dx = (x - cx) / rx;
            float dy = (y - cy) / ry;
            float dz = (z - cz) / rz;
            float d2 = dx * dx + dy * dy + dz * dz;
            float jitter = (ValueNoise(x * 0.55f, y * 0.55f + z * 0.4f, seed) - 0.5f) * 0.52f;
            if (d2 + jitter > 0.90f) continue;

            if (grid[x, y, z].Kind == VoxelKind.Letter) continue;

            uint h = Hash(x, y, z, seed * 31);
            float n = (h & 255) / 255f;
            if (hotCore && d2 < 0.42f && n < 0.30f)
                grid[x, y, z] = new VoxelCell(VoxelKind.EmberCoal, TileLava, 0.88f, 0.45f, true);
            else if (n < 0.34f)
                grid[x, y, z] = new VoxelCell(VoxelKind.Coal, n < 0.17f ? TileObsidian : TileCoalOre, 0.06f, -0.35f, false);
            else
            {
                int tile = n < 0.56f ? TileBasalt : n < 0.78f ? TileSlate : n < 0.92f ? TileCobble : TileBedrock;
                grid[x, y, z] = new VoxelCell(VoxelKind.Rock, tile, 0f, (n - 0.5f) * 0.20f, false);
            }
        }
    }

    private static bool HasNeighbor(VoxelCell[,,] grid, int x, int y, int z, VoxelKind kind)
    {
        if (x > 0 && grid[x - 1, y, z].Kind == kind) return true;
        if (x + 1 < GridW && grid[x + 1, y, z].Kind == kind) return true;
        if (y > 0 && grid[x, y - 1, z].Kind == kind) return true;
        if (y + 1 < GridH && grid[x, y + 1, z].Kind == kind) return true;
        if (z > 0 && grid[x, y, z - 1].Kind == kind) return true;
        if (z + 1 < GridD && grid[x, y, z + 1].Kind == kind) return true;
        return false;
    }

    private static void BuildMeshes(VoxelCell[,,] grid, Vector3 camPos, out VertexPositionColorTexture[] solidVerts, out VertexPositionColorTexture[] glowVerts)
    {
        var solid = new List<VertexPositionColorTexture>(26000);
        var glow = new List<VertexPositionColorTexture>(6144);

        int camX = (int)MathF.Floor(camPos.X);
        int camY = (int)MathF.Floor(camPos.Y);
        int camZ = (int)MathF.Floor(camPos.Z);

        int[] zOrder = AxisOrder(GridD, camZ);
        int[] xOrder = AxisOrder(GridW, camX);
        int[] yOrder = AxisOrder(GridH, camY);

        foreach (int z in zOrder)
        foreach (int x in xOrder)
        foreach (int y in yOrder)
        {
            VoxelCell cell = grid[x, y, z];
            if (cell.Kind == VoxelKind.Empty) continue;

            EmitFaceIfVisible(grid, solid, glow, camPos, x, y, z, 0, 1, 0, cell);
            EmitFaceIfVisible(grid, solid, glow, camPos, x, y, z, 0, -1, 0, cell);
            EmitFaceIfVisible(grid, solid, glow, camPos, x, y, z, -1, 0, 0, cell);
            EmitFaceIfVisible(grid, solid, glow, camPos, x, y, z, 1, 0, 0, cell);
            EmitFaceIfVisible(grid, solid, glow, camPos, x, y, z, 0, 0, 1, cell);
            EmitFaceIfVisible(grid, solid, glow, camPos, x, y, z, 0, 0, -1, cell);
        }

        solidVerts = solid.ToArray();
        glowVerts = glow.ToArray();
    }

    private static int[] AxisOrder(int length, int camCell)
    {
        var order = new int[length];
        for (int i = 0; i < length; i++) order[i] = i;
        Array.Sort(order, (a, b) => Math.Abs(b - camCell).CompareTo(Math.Abs(a - camCell)));
        return order;
    }

    private static void EmitFaceIfVisible(
        VoxelCell[,,] grid,
        List<VertexPositionColorTexture> solid,
        List<VertexPositionColorTexture> glow,
        Vector3 camPos,
        int x, int y, int z,
        int nx, int ny, int nz,
        VoxelCell cell)
    {
        int ax = x + nx, ay = y + ny, az = z + nz;
        if ((uint)ax < GridW && (uint)ay < GridH && (uint)az < GridD && grid[ax, ay, az].Kind != VoxelKind.Empty)
            return;

        Vector3 faceCenter = new(x + 0.5f + nx * 0.5f, y + 0.5f + ny * 0.5f, z + 0.5f + nz * 0.5f);
        Vector3 normal = new(nx, ny, nz);
        if (Vector3.Dot(normal, camPos - faceCenter) <= 0.001f) return;

        Vector3 p0, p1, p2, p3;
        int uPhase, vPhase;
        if (nz == 1)
        {
            p0 = new(x, y + 1, z + 1); p1 = new(x, y, z + 1); p2 = new(x + 1, y, z + 1); p3 = new(x + 1, y + 1, z + 1);
            uPhase = x; vPhase = GridH - 1 - y;
        }
        else if (nz == -1)
        {
            p0 = new(x + 1, y + 1, z); p1 = new(x + 1, y, z); p2 = new(x, y, z); p3 = new(x, y + 1, z);
            uPhase = GridW - 1 - x; vPhase = GridH - 1 - y;
        }
        else if (nx == 1)
        {
            p0 = new(x + 1, y + 1, z + 1); p1 = new(x + 1, y, z + 1); p2 = new(x + 1, y, z); p3 = new(x + 1, y + 1, z);
            uPhase = GridD - 1 - z; vPhase = GridH - 1 - y;
        }
        else if (nx == -1)
        {
            p0 = new(x, y + 1, z); p1 = new(x, y, z); p2 = new(x, y, z + 1); p3 = new(x, y + 1, z + 1);
            uPhase = z; vPhase = GridH - 1 - y;
        }
        else if (ny == 1)
        {
            p0 = new(x, y + 1, z); p1 = new(x, y + 1, z + 1); p2 = new(x + 1, y + 1, z + 1); p3 = new(x + 1, y + 1, z);
            uPhase = x; vPhase = z;
        }
        else
        {
            p0 = new(x, y, z + 1); p1 = new(x, y, z); p2 = new(x + 1, y, z); p3 = new(x + 1, y, z + 1);
            uPhase = x; vPhase = GridD - 1 - z;
        }

        var crop = new Rectangle((uPhase & 3) * 4, (vPhase & 3) * 4, 4, 4);
        Vector2 uv0 = TextureAtlas.CroppedUv(cell.Tile, crop, 0f, 0f);
        Vector2 uv1 = TextureAtlas.CroppedUv(cell.Tile, crop, 0f, 1f);
        Vector2 uv2 = TextureAtlas.CroppedUv(cell.Tile, crop, 1f, 1f);
        Vector2 uv3 = TextureAtlas.CroppedUv(cell.Tile, crop, 1f, 0f);

        float ao = ComputeFaceAo(grid, x, y, z, nx, ny, nz);
        Color baseCol = ShadeCell(cell, ny, nx, nz, ao);

        float topEdgeBoost = ny == 1 ? 1.02f : (nz == 1 ? 1.04f : 0.96f);
        float bottomEdgeDim = ny == 1 ? 0.92f : (nz == 1 ? 0.92f : 0.86f);
        Color cTop = MultiplyRgb(baseCol, topEdgeBoost);
        Color cBot = MultiplyRgb(baseCol, bottomEdgeDim);

        // Warm fiery bounce glow on downward overhangs and lower inner letter side walls.
        if (cell.Kind == VoxelKind.Letter && (ny == -1 || (nx != 0 && y <= 10)))
        {
            float bounce = Math.Clamp((13f - y) / 8f, 0.15f, 1f) * (ny == -1 ? 0.72f : 0.34f);
            cTop = LerpColor(cTop, new Color(255, 86, 24), bounce);
            cBot = LerpColor(cBot, new Color(255, 118, 36), bounce);
        }

        // Write CW quad (MonoGame CullCounterClockwise treats CW winding as front-facing).
        solid.Add(new VertexPositionColorTexture(p0, cTop, uv0));
        solid.Add(new VertexPositionColorTexture(p3, cTop, uv3));
        solid.Add(new VertexPositionColorTexture(p2, cBot, uv2));
        solid.Add(new VertexPositionColorTexture(p0, cTop, uv0));
        solid.Add(new VertexPositionColorTexture(p2, cBot, uv2));
        solid.Add(new VertexPositionColorTexture(p1, cBot, uv1));

        // Emit occlusion-tested additive incandescent glow across red-hot letter bottoms & ember coals.
        bool isDarkSlag = cell.Speckle < -0.45f;
        if (!isDarkSlag && (cell.Heat > 0.25f || cell.Kind == VoxelKind.EmberCoal || cell.BrightEmber))
        {
            float strength = cell.Kind == VoxelKind.EmberCoal ? 0.88f
                : cell.BrightEmber ? MathF.Max(0.70f, cell.Heat * 0.96f)
                : (cell.Heat - 0.22f) * 1.18f;
            strength *= (ny == 1 ? 0.70f : nz == 1 ? 1.0f : 0.72f);

            Color glowCol = cell.Heat > 0.72f || cell.Kind == VoxelKind.EmberCoal
                ? new Color(255, 148, 36) * Math.Clamp(strength, 0f, 1f)
                : cell.Heat > 0.45f
                    ? new Color(255, 76, 16) * Math.Clamp(strength * 0.92f, 0f, 1f)
                    : new Color(224, 38, 12) * Math.Clamp(strength * 0.82f, 0f, 1f);

            for (int sy = 0; sy < 2; sy++)
            for (int sx = 0; sx < 2; sx++)
            {
                float u0 = sx * 0.5f, u1 = u0 + 0.5f;
                float v0 = sy * 0.5f, v1 = v0 + 0.5f;
                Vector3 q0 = Bilinear(p0, p3, p1, p2, u0, v0);
                Vector3 q1 = Bilinear(p0, p3, p1, p2, u0, v1);
                Vector3 q2 = Bilinear(p0, p3, p1, p2, u1, v1);
                Vector3 q3 = Bilinear(p0, p3, p1, p2, u1, v0);
                Vector3 qc = (q0 + q1 + q2 + q3) * 0.25f + normal * 0.04f;
                if (IsRayOccluded(grid, qc, camPos, x, y, z)) continue;

                Vector3 off = normal * 0.015f;
                Vector2 gu0 = Vector2.Lerp(Vector2.Lerp(uv0, uv3, u0), Vector2.Lerp(uv1, uv2, u0), v0);
                Vector2 gu1 = Vector2.Lerp(Vector2.Lerp(uv0, uv3, u0), Vector2.Lerp(uv1, uv2, u0), v1);
                Vector2 gu2 = Vector2.Lerp(Vector2.Lerp(uv0, uv3, u1), Vector2.Lerp(uv1, uv2, u1), v1);
                Vector2 gu3 = Vector2.Lerp(Vector2.Lerp(uv0, uv3, u1), Vector2.Lerp(uv1, uv2, u1), v0);

                glow.Add(new VertexPositionColorTexture(q0 + off, glowCol, gu0));
                glow.Add(new VertexPositionColorTexture(q3 + off, glowCol, gu3));
                glow.Add(new VertexPositionColorTexture(q2 + off, glowCol, gu2));
                glow.Add(new VertexPositionColorTexture(q0 + off, glowCol, gu0));
                glow.Add(new VertexPositionColorTexture(q2 + off, glowCol, gu2));
                glow.Add(new VertexPositionColorTexture(q1 + off, glowCol, gu1));
            }
        }
    }

    private static bool IsRayOccluded(VoxelCell[,,] grid, Vector3 origin, Vector3 target, int selfX, int selfY, int selfZ)
    {
        Vector3 delta = target - origin;
        float dist = delta.Length();
        if (dist < 0.05f) return false;
        Vector3 dir = delta / dist;
        int steps = (int)MathF.Ceiling(Math.Min(dist, 24f) / 0.28f);
        for (int i = 1; i <= steps; i++)
        {
            float d = i * 0.28f;
            if (d >= dist) break;
            Vector3 p = origin + dir * d;
            int ix = (int)MathF.Floor(p.X);
            int iy = (int)MathF.Floor(p.Y);
            int iz = (int)MathF.Floor(p.Z);
            if (ix == selfX && iy == selfY && iz == selfZ) continue;
            if ((uint)ix >= GridW || (uint)iy >= GridH || (uint)iz >= GridD) return false;
            if (grid[ix, iy, iz].Kind != VoxelKind.Empty) return true;
        }
        return false;
    }

    private static float ComputeFaceAo(VoxelCell[,,] grid, int x, int y, int z, int nx, int ny, int nz)
    {
        int ax = x + nx, ay = y + ny, az = z + nz;
        int occ = 0;
        for (int da = -1; da <= 1; da += 2)
        for (int db = -1; db <= 1; db += 2)
        {
            int sx = ax + (nx == 0 ? da : 0);
            int sy = ay + (ny == 0 ? (nx != 0 ? da : db) : 0);
            int sz = az + (nz == 0 ? db : 0);
            if ((uint)sx < GridW && (uint)sy < GridH && (uint)sz < GridD && grid[sx, sy, sz].Kind != VoxelKind.Empty)
                occ++;
        }
        return 1f - occ * 0.07f;
    }

    private static Color ShadeCell(VoxelCell cell, int ny, int nx, int nz, float ao)
    {
        // High-contrast directional monument shading: bright sunlit top, clean front face, deep sculpted side walls.
        float dirShade = ny == 1 ? 1.12f : nz == 1 ? 0.98f : nx == -1 ? 0.56f : nx == 1 ? 0.48f : ny == -1 ? 0.45f : 0.40f;
        float shade = Math.Clamp(dirShade * ao, 0.24f, 1.14f);

        Vector3 baseRgb;
        if (cell.Kind == VoxelKind.EmberCoal)
        {
            baseRgb = new Vector3(1.0f, 0.48f, 0.12f);
            shade = MathF.Max(shade, 0.88f);
        }
        else if (cell.Kind == VoxelKind.Coal)
        {
            baseRgb = new Vector3(0.28f, 0.26f, 0.29f) + new Vector3(cell.Speckle * 0.16f);
        }
        else if (cell.Kind == VoxelKind.Rock)
        {
            baseRgb = new Vector3(0.48f, 0.46f, 0.50f) + new Vector3(cell.Speckle * 0.20f);
        }
        else
        {
            // Clean uniform carved stone transitioning across the lower 45-50% into blazing speckled crimson-orange-gold!
            Vector3 coolStone = new Vector3(0.88f, 0.89f, 0.92f) + new Vector3(cell.Speckle * 0.30f);
            if (ny == 1) coolStone = Vector3.Lerp(coolStone, new Vector3(1.0f, 0.99f, 0.96f), 0.45f);

            if (cell.Heat <= 0.01f)
            {
                baseRgb = coolStone;
            }
            else if (cell.Heat < 0.34f)
            {
                float t = cell.Heat / 0.34f;
                Vector3 cherryRed = new(0.90f, 0.17f, 0.06f);
                baseRgb = Vector3.Lerp(coolStone, cherryRed, t);
            }
            else if (cell.Heat < 0.70f)
            {
                float t = (cell.Heat - 0.34f) / 0.36f;
                Vector3 cherryRed = new(0.90f, 0.17f, 0.06f);
                Vector3 fieryOrange = new(1.0f, 0.46f, 0.09f);
                baseRgb = Vector3.Lerp(cherryRed, fieryOrange, t);
                shade = MathF.Max(shade, 0.78f);
            }
            else
            {
                float t = (cell.Heat - 0.70f) / 0.30f;
                Vector3 fieryOrange = new(1.0f, 0.56f, 0.14f);
                Vector3 moltenGold = new(1.0f, 0.88f, 0.38f);
                baseRgb = Vector3.Lerp(fieryOrange, moltenGold, t);
                shade = MathF.Max(shade, 0.94f);
            }

            // Crisp dark cooled-slag speckles contrast sharply against the blazing red-hot stone!
            if (cell.Speckle < -0.45f && cell.Heat > 0.18f)
            {
                baseRgb = new Vector3(0.32f, 0.12f, 0.08f);
                shade = MathF.Min(shade, 0.95f);
            }
            else if (cell.BrightEmber)
            {
                baseRgb = Vector3.Lerp(baseRgb, new Vector3(1.0f, 0.78f, 0.24f), 0.55f);
                shade = MathF.Max(shade, 0.95f);
            }
        }

        Vector3 final = Vector3.Clamp(baseRgb * shade, Vector3.Zero, Vector3.One);
        return new Color(final.X, final.Y, final.Z, 1f);
    }

    private static EmberSpec[] CreateEmbers(VoxelCell[,,] grid)
    {
        var list = new List<EmberSpec>(18);
        var rng = new Random(20261229);
        for (int tries = 0; tries < 250 && list.Count < 18; tries++)
        {
            int x = rng.Next(4, GridW - 4);
            int y = rng.Next(2, 6);
            int z = rng.Next(4, 10);
            if (grid[x, y, z].Kind != VoxelKind.EmberCoal && rng.Next(4) != 0) continue;
            float size = 0.22f + (float)rng.NextDouble() * 0.12f;
            Color col = rng.Next(3) switch
            {
                0 => new Color(255, 224, 110),
                1 => new Color(255, 138, 42),
                _ => new Color(255, 76, 22),
            };
            list.Add(new EmberSpec(
                bx: x + 0.5f,
                by: y + 0.7f,
                bz: Math.Max(8.4f, z + 0.55f),
                rise: 7.5f + (float)rng.NextDouble() * 9.0f,
                speed: 0.10f + (float)rng.NextDouble() * 0.12f,
                phase: (float)rng.NextDouble(),
                swayAmp: 0.4f + (float)rng.NextDouble() * 0.65f,
                swayFreq: 1.4f + (float)rng.NextDouble() * 1.7f,
                size: size,
                color: col));
        }
        return list.ToArray();
    }

    private static Vector3 Bilinear(Vector3 p00, Vector3 p10, Vector3 p01, Vector3 p11, float u, float v)
        => Vector3.Lerp(Vector3.Lerp(p00, p10, u), Vector3.Lerp(p01, p11, u), v);

    private static Color MultiplyRgb(Color c, float factor)
        => new(Math.Clamp((int)(c.R * factor), 0, 255), Math.Clamp((int)(c.G * factor), 0, 255), Math.Clamp((int)(c.B * factor), 0, 255), c.A);

    private static Color LerpColor(Color a, Color b, float t) => Color.Lerp(a, b, Math.Clamp(t, 0f, 1f));

    private static uint Hash(int x, int y, int z, int seed)
    {
        uint h = (uint)(x * 374761393 + y * 668265263 + z * 2147483647 + seed * 1274126177);
        h = (h ^ (h >> 13)) * 1274126177u;
        return h ^ (h >> 16);
    }

    private static float ValueNoise(float x, float y, int seed)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float fx = x - ix, fy = y - iy;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        float v00 = (Hash(ix, iy, 0, seed) & 1023) / 1023f;
        float v10 = (Hash(ix + 1, iy, 0, seed) & 1023) / 1023f;
        float v01 = (Hash(ix, iy + 1, 0, seed) & 1023) / 1023f;
        float v11 = (Hash(ix + 1, iy + 1, 0, seed) & 1023) / 1023f;
        return MathHelper.Lerp(MathHelper.Lerp(v00, v10, fx), MathHelper.Lerp(v01, v11, fx), fy);
    }

    public void Dispose()
    {
        _solidBuffer?.Dispose();
        _glowBuffer?.Dispose();
        _solidEffect?.Dispose();
        _shadowEffect?.Dispose();
        _glowEffect?.Dispose();
        _emberEffect?.Dispose();
    }
}
