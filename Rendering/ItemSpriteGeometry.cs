using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Inventories;

namespace MDSM.Rendering;

internal static class ItemSpriteGeometry
{
    public const int VertexCount = 12;
    public static void Fill(VertexPositionColorTexture[] vertices, int start, Vector3 center, Vector3 right, Vector3 up,ItemId item=default)
    {
        right *= 0.125f; up *= 0.125f;
        int tile=Items.IsSprite(item)?Items.Get(item).Sprite:0;
        Vector2 low=TextureAtlas.ItemUv(tile,0,0),high=TextureAtlas.ItemUv(tile,1,1);
        float left=low.X,rightUv=high.X,top=low.Y,bottom=high.Y;
        var a = new VertexPositionColorTexture(center - right - up, PortableBlockSprites.Tint(item), new(left, bottom));
        var b = new VertexPositionColorTexture(center + right - up, PortableBlockSprites.Tint(item), new(rightUv, bottom));
        var c = new VertexPositionColorTexture(center + right + up, PortableBlockSprites.Tint(item), new(rightUv, top));
        var d = new VertexPositionColorTexture(center - right + up, PortableBlockSprites.Tint(item), new(left, top));
        vertices[start] = a; vertices[start+1] = c; vertices[start+2] = b;
        vertices[start+3] = a; vertices[start+4] = d; vertices[start+5] = c;
        vertices[start+6] = a; vertices[start+7] = b; vertices[start+8] = c;
        vertices[start+9] = a; vertices[start+10] = c; vertices[start+11] = d;
    }
}
