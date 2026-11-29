using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Inventories;
using MDSM.Worlds;

namespace MDSM.Rendering;

public sealed class TextureAtlas : IDisposable
{
    public const int TileSize = 16;
    public const int TilesPerRow = 16;
    public const int TileCount = TilesPerRow * TilesPerRow;
    public const int AtlasSize = TileSize * TilesPerRow;

    // Owned by the ContentManager supplied to the constructor, not by this wrapper.
    public Texture2D Texture { get; }
    public Texture2D Water { get; }
    internal Texture2D DestroyStages { get; }
    public Texture2D ItemAtlas { get; }
    public Texture2D Text { get; }
    internal Texture2D CreativeTabs {get;}
    internal Effect LightingEffect { get; }
    internal Effect CrackEffect { get; }
    internal InventoryIconAtlas Icons {get;}
    private bool _disposed;
    private readonly Texture2D[] _seasonalTerrain=new Texture2D[4];
    internal Texture2D Terrain(Season season)=>season==Season.Summer?Texture:
        _seasonalTerrain[(int)season]??=SeasonalArtwork.Variant(Texture,season);

    public Texture2D ItemTexture(ItemId item) => Items.IsSprite(item)?ItemAtlas:Texture;
    public Rectangle ItemSource(ItemId item) => Items.IsSprite(item)?Source(Items.Get(item).Sprite)
        : Items.TryGetBlock(item, out BlockType block) ? Source(Blocks.Get(block).FrontTile>=0?Blocks.Get(block).FrontTile:Blocks.Tile(block, Vector3.Up)) : Rectangle.Empty;

    public TextureAtlas(ContentManager content)
    {
        Texture = content.Load<Texture2D>("Blocks/terrain");
        Water = content.Load<Texture2D>("Blocks/water");
        DestroyStages=content.Load<Texture2D>("Blocks/destroy_stages");
        if(DestroyStages.Width!=160||DestroyStages.Height!=16)throw new ContentLoadException("destroy_stages.png must contain ten 16x16 tiles horizontally.");
        ItemAtlas=content.Load<Texture2D>("Items/items");
        Text=content.Load<Texture2D>("UI/text");
        CreativeTabs=content.Load<Texture2D>("UI/creative-tabs");
        if(CreativeTabs.Width!=32||CreativeTabs.Height!=16)throw new ContentLoadException("creative-tabs.png must contain two 16x16 UI icons.");
        LightingEffect=content.Load<Effect>("Effects/BlockLighting");
        CrackEffect=content.Load<Effect>("Effects/MiningCracks");
        if(ItemAtlas.Width!=AtlasSize || ItemAtlas.Height!=AtlasSize)throw new ContentLoadException("items.png must be 256x256.");
        if(Text.Width!=AtlasSize || Text.Height!=AtlasSize)throw new ContentLoadException("text.png must be 256x256.");
        if (Water.Width != 16 || Water.Height != 16) throw new ContentLoadException("water.png must be 16x16.");
        if (Texture.Width != AtlasSize || Texture.Height != AtlasSize)
            throw new ContentLoadException($"terrain.png must be {AtlasSize}x{AtlasSize} pixels with {TileSize}x{TileSize} tiles.");
        Icons=new InventoryIconAtlas(this);
        Texture.Disposing+=DisposeIcons;
    }
    private void DisposeIcons(object sender,EventArgs args)=>Dispose();
    public void Dispose(){if(_disposed)return;_disposed=true;Texture.Disposing-=DisposeIcons;Icons?.Dispose();foreach(var atlas in _seasonalTerrain)atlas?.Dispose();}

    public static Rectangle Source(int tile)
    {
        if ((uint)tile >= TileCount)
            throw new ArgumentOutOfRangeException(nameof(tile), tile, $"Tile index must be between 0 and {TileCount - 1}.");

        return new Rectangle(tile % TilesPerRow * TileSize, tile / TilesPerRow * TileSize, TileSize, TileSize);
    }

    public static Vector2 Uv(int tile, float u, float v)
    {
        Rectangle source = Source(tile);
        // Sample inside texel centers to keep adjacent atlas tiles from bleeding.
        return new Vector2((source.X + 0.5f + u * (TileSize - 1)) / AtlasSize,
            (source.Y + 0.5f + v * (TileSize - 1)) / AtlasSize);
    }
}
