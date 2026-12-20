using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.ContentModel;

namespace MDSM.Rendering;

public sealed class TextureAtlas : IDisposable
{
    public const int TileSize = 16;
    public const int TilesPerRow = 16;
    public const int TileCount = TilesPerRow * TilesPerRow;
    public const int AtlasSize = TileSize * TilesPerRow;
    public const int ItemAtlasMargin = 1;
    public const int ItemTileStride = 17;
    public const int ItemAtlasSize = ItemAtlasMargin + TilesPerRow * ItemTileStride;

    internal static int TerrainWidth=256,TerrainHeight=256,ItemsWidth=ItemAtlasSize,ItemsHeight=ItemAtlasSize;
    private Texture2D[] _terrainPages,_itemPages;
    internal Texture2D TerrainPage(int page,Season season=Season.Summer,bool fancy=true)=>page==0?Terrain(season,fancy):_terrainPages[page];
    internal Texture2D ItemPage(int page)=>_itemPages[page];
    // Owned by the ContentManager supplied to the constructor, not by this wrapper.
    public Texture2D Texture { get; }
    public Texture2D Water { get; }
    internal Texture2D DestroyStages { get; }
    public Texture2D ItemAtlas { get; }
    public Texture2D Text { get; }
    internal Texture2D CreativeTabs {get;}
    internal Effect LightingEffect { get; }
    internal Effect CrackEffect { get; }
    internal Effect ShadowDepthEffect { get; }
    internal Effect WaterEffect { get; }
    internal Effect SkyEffect { get; }
    internal Effect PostProcessEffect { get; }
    internal InventoryIconAtlas Icons {get;}
    private bool _disposed;
    private readonly Texture2D[] _seasonalTerrain=new Texture2D[4];
    private readonly Texture2D[] _fastTerrain=new Texture2D[4];
    internal Texture2D Terrain(Season season,bool fancy=true)=>fancy
        ?(season==Season.Summer?Texture:_seasonalTerrain[(int)season]??=SeasonalArtwork.Variant(Texture,season))
        :_fastTerrain[(int)season]??=SeasonalArtwork.Variant(Texture,season,opaqueLeaves:true);

    public Texture2D ItemTexture(ItemId item) => Items.IsSprite(item)?ItemPage(TextureRegistries.Items.Region(Items.Get(item).Sprite).Page):Items.TryGetBlock(item,out var block)?TerrainPage(TextureRegistries.Terrain.Region(Blocks.Get(block).FrontTile>=0?Blocks.Get(block).FrontTile:Blocks.Tile(block,Vector3.Up)).Page):Texture;
    public Rectangle ItemSource(ItemId item) => Items.IsSprite(item)?TextureRegistries.Items.Region(Items.Get(item).Sprite).Pixels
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
        ShadowDepthEffect=content.Load<Effect>("Effects/ShadowDepth");
        WaterEffect=content.Load<Effect>("Effects/WaterSurface");
        SkyEffect=content.Load<Effect>("Effects/SkyAtmosphere");
        PostProcessEffect=content.Load<Effect>("Effects/PostProcess");

        if(Text.Width!=AtlasSize || Text.Height!=AtlasSize)throw new ContentLoadException("text.png must be 256x256.");
        if (Water.Width != 16 || Water.Height != 16) throw new ContentLoadException("water.png must be 16x16.");
        _terrainPages=LoadPages(TextureRegistries.Terrain);_itemPages=LoadPages(TextureRegistries.Items);
        TerrainWidth=Texture.Width;TerrainHeight=Texture.Height;ItemsWidth=ItemAtlas.Width;ItemsHeight=ItemAtlas.Height;
        Texture2D[] LoadPages(TextureRegistry registry)
        {
            var pages=new Texture2D[registry.PageCount];for(int i=0;i<pages.Length;i++){pages[i]=content.Load<Texture2D>(registry.GetPage(i).Asset);registry.ActualDimensions(i,pages[i].Width,pages[i].Height);}return pages;
        }
        Icons=new InventoryIconAtlas(this);
        Texture.Disposing+=DisposeIcons;
    }
    private void DisposeIcons(object sender,EventArgs args)=>Dispose();
    public void Dispose(){if(_disposed)return;_disposed=true;Texture.Disposing-=DisposeIcons;Icons?.Dispose();foreach(var atlas in _seasonalTerrain)atlas?.Dispose();foreach(var atlas in _fastTerrain)atlas?.Dispose();}

    public static Rectangle Source(int tile)
    {
        if((uint)tile<256)return new Rectangle(tile%16*16,tile/16*16,16,16);
        return TextureRegistries.Terrain.Region(tile).Pixels;
    }

    public static Rectangle ItemTileSource(int tile)
    {
        if((uint)tile<256)return new Rectangle(ItemAtlasMargin+tile%16*ItemTileStride,ItemAtlasMargin+tile/16*ItemTileStride,TileSize,TileSize);
        return TextureRegistries.Items.Region(tile).Pixels;
    }

    public const float EdgeInset = TextureRegion.EdgeInset;

    public static Vector2 Uv(int tile, float u, float v)
    {
        if((uint)tile<256)return new Vector2((tile%16*16+EdgeInset+u*(16f-2f*EdgeInset))/TerrainWidth,(tile/16*16+EdgeInset+v*(16f-2f*EdgeInset))/TerrainHeight);
        return TextureRegistries.Terrain.Uv(tile,u,v);
    }
    internal static Vector2 CroppedUv(int tile,Rectangle crop,float u,float v,bool text=false)
    {
        var source=Source(tile);int width=text?256:TerrainWidth,height=text?256:TerrainHeight;
        if(!text&&tile>=256){var region=TextureRegistries.Terrain.Region(tile);width=region.Width;height=region.Height;}
        return new((source.X+crop.X+EdgeInset+u*(crop.Width-2f*EdgeInset))/width,(source.Y+crop.Y+EdgeInset+v*(crop.Height-2f*EdgeInset))/height);
    }
    internal static Vector2 ItemUv(int tile,float u,float v)=>TextureRegistries.Items.Uv(tile,u,v);
}
