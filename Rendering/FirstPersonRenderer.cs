using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using MDSM.Core;
using MDSM.Inventories;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal enum ViewModelKind { Hidden, Arm, Cube, Plant, Sprite }
internal readonly record struct ViewModelSelection(ViewModelKind Kind, ItemId Item)
{
    public static ViewModelSelection Select(GameState state, Inventory inventory)
    {
        if (state != GameState.Playing || inventory == null) return new(ViewModelKind.Hidden, default);
        ItemStack stack = inventory.Selected;
        return SelectItem(state, stack.IsEmpty, stack.Item);
    }

    internal static ViewModelSelection SelectItem(GameState state, bool empty, ItemId item)
    {
        if (state != GameState.Playing) return new(ViewModelKind.Hidden, default);
        if (empty) return new(ViewModelKind.Arm, default);
        if (Items.IsSprite(item) && (!Items.TryGetBlock(item, out var spriteBlock) || !WoodContent.IsSapling(spriteBlock)))
            return new(ViewModelKind.Sprite, item);
        if (!Items.TryGetBlock(item, out BlockType block)) return new(ViewModelKind.Hidden, default);
        return new(Blocks.Get(block).Shape is BlockShape.Cross or BlockShape.Torch ? ViewModelKind.Plant : ViewModelKind.Cube, item);
    }
}

internal static class ViewModelLayout
{
    // Minecraft Beta 1.7.3 renders both held items and the empty hand across the
    // full viewport at 70° FOV (EntityRenderer.renderHand), never inside a cropped box.
    public static Rectangle Bounds(Viewport viewport, bool arm = false) => viewport.Bounds;
}

internal sealed class ViewModelGeometry
{
    private readonly ChunkMeshBuilder _builder = new();
    private readonly VertexPositionColorTexture[] _sprite = new VertexPositionColorTexture[ItemSpriteGeometry.VertexCount];
    private bool _isSprite;
    private readonly CuboidModelBuilder _arm = new(4, 12);
    private bool _isArm;
    internal int[] TexturePages => _isArm || _isSprite ? null : _builder.TexturePages;
    public VertexPositionColorTexture[] Vertices => _isArm ? _arm.Vertices : _isSprite ? _sprite : _builder.Vertices;
    public int VertexCount => _isArm ? _arm.Count : _isSprite ? _sprite.Length : _builder.VertexCount;

    public void Build(ViewModelSelection selection)
    {
        _builder.Clear();
        _isArm = selection.Kind == ViewModelKind.Arm;
        if (_isArm)
        {
            _arm.Clear();
            // Exact Minecraft Beta 1.7.3 ModelBiped.bipedRightArm dimensions at 1/16 block scale:
            // rotationPoint(-5, 2, 0) + box(-3, -2, -2, 4, 12, 4) -> x in [-0.50, -0.25], y in [0, 0.75], z in [-0.125, 0.125].
            // Shoulder end (y=0..0.25) wears the teal sleeve; forearm/hand (y=0.25..0.75) is bare skin.
            _arm.Cuboid(new(-0.50f, 0.00f, -0.125f), new(-0.25f, 0.25f, 0.125f), Matrix.Identity, 0, new Color(55, 138, 153));
            _arm.Cuboid(new(-0.50f, 0.25f, -0.125f), new(-0.25f, 0.75f, 0.125f), Matrix.Identity, 0, new Color(184, 139, 108));
            return;
        }
        _isSprite = selection.Kind == ViewModelKind.Sprite;
        if (selection.Kind == ViewModelKind.Hidden) return;
        if (_isSprite)
        {
            ItemSpriteGeometry.Fill(_sprite, 0, Vector3.Zero, Vector3.Right, Vector3.Up, selection.Item);
            return;
        }
        if (!Items.TryGetBlock(selection.Item, out BlockType block)) return;
        if (WoolMaterials.Item(selection.Item) || StoneMaterials.ConcreteItem(selection.Item))
        {
            // AppendInventoryItem already emits unit 1x1x1 block coordinates centered at the origin.
            _builder.AppendInventoryItem(selection.Item);
            return;
        }
        if (block == BlockType.Torch)
        {
            _builder.AppendInventoryItem(block);
            for (int i = 0; i < _builder.VertexCount; i++)
                _builder.Vertices[i].Position -= new Vector3(0.5f);
            return;
        }
        _builder.AppendItem(block, Vector3.Zero);
        float unitScale = 1f / (MDSM.Entities.DroppedItem.Radius * 2f);
        for (int i = 0; i < _builder.VertexCount; i++)
            _builder.Vertices[i].Position *= unitScale;
    }
}

// Camera-space geometry, drawn after the world and before the HUD. No world entities or mesh invalidations.
internal sealed class FirstPersonRenderer : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly TextureAtlas _atlas; // ContentManager owns all textures.
    private readonly AlphaTestEffect _effect;
    private readonly Texture2D _armTexture;
    private DynamicVertexBuffer _buffer;
    private readonly ViewModelGeometry _geometry = new();
    private readonly HeldSpriteMeshes _sprites;
    private int _drawCount;
    private Texture2D _spriteTexture;
    private TextureBatch[] _batches = Array.Empty<TextureBatch>();
    private ViewModelSelection _previous = new(ViewModelKind.Hidden, default);

    public FirstPersonRenderer(GraphicsDevice device, TextureAtlas atlas)
    {
        _device = device;
        _atlas = atlas;
        _sprites = new HeldSpriteMeshes(device, atlas);
        _armTexture = new Texture2D(device, 4, 12);
        var skin = new Color[48];
        for (int i = 0; i < skin.Length; i++)
        {
            uint hash = unchecked((uint)i * 747796405u + 2891336453u);
            hash = (hash ^ (hash >> 16)) * 2246822519u;
            byte tone = (byte)(245 + hash % 11);
            skin[i] = new Color(tone, tone, tone);
        }
        _armTexture.SetData(skin);
        _effect = new AlphaTestEffect(device)
        {
            VertexColorEnabled = true,
            View = Matrix.Identity,
            AlphaFunction = CompareFunction.GreaterEqual,
            ReferenceAlpha = 128
        };
        _buffer = new DynamicVertexBuffer(device, typeof(VertexPositionColorTexture), 48, BufferUsage.WriteOnly);
    }

    public void Draw(GameState state, Inventory inventory, float light = 1f, Matrix? swing = null,
        Matrix? walkingBob = null, Matrix? equip = null, float bowPower = 0f, float animationTime = 0f,
        float? swingProgress = null, Matrix? lookSway = null, ViewModelSelection? selectionOverride = null)
    {
        ViewModelSelection selection = selectionOverride ?? ViewModelSelection.Select(state, inventory);
        if (selection.Kind == ViewModelKind.Hidden) return;
        bool is2D = selection.Kind is ViewModelKind.Sprite or ViewModelKind.Plant;
        if (selection != _previous)
        {
            VertexPositionColorTexture[] vertices;
            int[] pages = null;
            if (is2D)
            {
                var mesh = _sprites.Get(selection);
                vertices = mesh.Vertices;
                _spriteTexture = mesh.Texture;
                _drawCount = vertices.Length;
            }
            else
            {
                _geometry.Build(selection);
                vertices = _geometry.Vertices;
                pages = _geometry.TexturePages;
                _spriteTexture = null;
                _drawCount = _geometry.VertexCount;
            }
            if (_buffer.VertexCount < _drawCount)
            {
                int capacity = _buffer.VertexCount;
                while (capacity < _drawCount) capacity *= 2;
                var replacement = new DynamicVertexBuffer(_device, typeof(VertexPositionColorTexture), capacity, BufferUsage.WriteOnly);
                _buffer.Dispose();
                _buffer = replacement;
            }
            var prepared = TextureBatches.Prepare(vertices, _drawCount, pages);
            _batches = prepared.Batches;
            _buffer.SetData(prepared.Vertices, 0, _drawCount, SetDataOptions.Discard);
            _previous = selection;
        }

        Viewport original = _device.Viewport;
        BlendState blend = _device.BlendState;
        DepthStencilState depth = _device.DepthStencilState;
        RasterizerState rasterizer = _device.RasterizerState;
        SamplerState sampler = _device.SamplerStates[0];
        try
        {
            Rectangle bounds = ViewModelLayout.Bounds(original, selection.Kind == ViewModelKind.Arm);
            _device.SamplerStates[0] = SamplerState.PointClamp;
            _device.BlendState = BlendState.Opaque;
            _device.DepthStencilState = DepthStencilState.Default;
            // All Beta 1.7.3 held geometry uses positive-determinant transforms and standard CW front winding.
            _device.RasterizerState = RasterizerState.CullCounterClockwise;
            // The world is finished. Clear depth while retaining its color, then draw in camera space.
            _device.Clear(ClearOptions.DepthBuffer, Color.Transparent, 1f, 0);
            _device.Viewport = new Viewport(bounds);
            _effect.Texture = selection.Kind == ViewModelKind.Arm ? _armTexture : is2D ? _spriteTexture : _atlas.Texture;
            // EntityRenderer.renderHand establishes a fresh camera-space bob before the item
            // renderer adds its own transforms. Row-vector order is model * bob, never reusing world View.
            _effect.View = walkingBob ?? Matrix.Identity;
            _effect.DiffuseColor = new Vector3(light);
            _effect.Projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(70f), bounds.Width / (float)bounds.Height, 0.05f, 10f);
            Matrix? bowDraw = selection.Item == Items.Bow && bowPower > 0f ? HeldItemPose.BowDraw(bowPower, animationTime) : null;
            _effect.World = HeldItemPose.World(selection, swing ?? Matrix.Identity, equip ?? Matrix.Identity, swingProgress, lookSway, bowDraw);
            _device.SetVertexBuffer(_buffer);
            foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
            {
                foreach (var batch in _batches)
                {
                    if (selection.Kind == ViewModelKind.Cube) _effect.Texture = _atlas.TerrainPage(batch.Page);
                    pass.Apply();
                    _device.Textures[0] = _effect.Texture;
                    _device.DrawPrimitives(PrimitiveType.TriangleList, batch.Start, batch.Count / 3);
                }
            }
        }
        finally
        {
            _device.Viewport = original;
            _device.BlendState = blend;
            _device.DepthStencilState = depth;
            _device.RasterizerState = rasterizer;
            _device.SamplerStates[0] = sampler;
        }
    }

    public void Dispose() { _buffer.Dispose(); _effect.Dispose(); _armTexture.Dispose(); }
}
