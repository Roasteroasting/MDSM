using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds;
namespace MDSM.Rendering;
internal sealed partial class ChunkMeshBuilder
{
    private static Rectangle ConstructionRegion(Vector3 localMin, Vector3 localMax, Face face, bool centered = false)
    {
        Vector3 extent = localMax - localMin;
        int pw = Math.Clamp((int)MathF.Round((face.Normal.X == 0 ? extent.X : extent.Z) * 16), 1, 16);
        int ph = Math.Clamp((int)MathF.Round((face.Normal.Y == 0 ? extent.Y : extent.Z) * 16), 1, 16);
        if (centered) return new((16 - pw) / 2, (16 - ph) / 2, pw, ph);

        int rx;
        if (pw <= 3)
        {
            if (face.Normal.Y != 0) rx = localMin.X >= 0.5f ? 16 - pw : 0;
            else rx = face.Normal.X + face.Normal.Z < 0 ? 0 : 16 - pw;
        }
        else
        {
            float u = face.Normal.X > 0 ? 1 - localMax.Z : face.Normal.X < 0 ? localMin.Z : face.Normal.Z < 0 ? 1 - localMax.X : localMin.X;
            rx = Math.Clamp((int)MathF.Round(u * 16), 0, 16 - pw);
        }

        int ry;
        if (ph <= 3)
        {
            if (face.Normal.Y != 0) ry = face.Normal.Y > 0 ? (localMin.Z >= 0.5f ? 16 - ph : 0) : (localMax.Z <= 0.5f ? 16 - ph : 0);
            else ry = localMin.Y >= 0.5f ? 0 : 16 - ph;
        }
        else if (face.Normal.Y != 0)
        {
            float v = face.Normal.Y > 0 ? localMin.Z : 1 - localMax.Z;
            ry = Math.Clamp((int)MathF.Round(v * 16), 0, 16 - ph);
        }
        else
        {
            ry = 0;
        }
        return new(rx, ry, pw, ph);
    }

    private void ConstructionBox(Vector3 min, Vector3 max, Vector3 origin, float scale, Color tint, int tile = 18, bool centered = false, int skipFaceY = 0)
    {
        Vector3 extent = max - min;
        Vector3 localMin = new(min.X - MathF.Floor(min.X), min.Y - MathF.Floor(min.Y), min.Z - MathF.Floor(min.Z));
        Vector3 localMax = localMin + extent;
        foreach (var face in Faces)
        {
            if (skipFaceY != 0 && face.Offset.Y == skipFaceY) continue;
            Rectangle region = ConstructionRegion(localMin, localMax, face, centered);
            AddQuad(origin + (min + face.A * extent) * scale, origin + (min + face.B * extent) * scale,
                origin + (min + face.C * extent) * scale, origin + (min + face.D * extent) * scale,
                tile, new Color(tint.ToVector3() * face.Shade), false, region);
        }
    }

    private void AppendConstructionItem(BlockType block, Vector3 origin, float size)
    {
        int tile = WoodenTrapdoors.Is(block) ? WoodContent.TrapdoorTile(block) : 18;
        if (block == GlassConstruction.Door)
        {
            // Subdivide the 2-block-tall door into two 1-block panels so UVs stay at 16 texels/block.
            ConstructionBox(Vector3.Zero, new(1, 1, .125f), origin, size, Color.White, tile, skipFaceY: 1);
            ConstructionBox(new(0, 1, 0), new(1, 2, .125f), origin, size, Color.White, tile, skipFaceY: -1);
            return;
        }
        Vector3 extent = (block == GlassConstruction.Trapdoor || WoodenTrapdoors.Is(block)) ? new(1, .125f, 1) : new(1, .875f, .0625f);
        ConstructionBox(Vector3.Zero, extent, origin, size, Color.White, tile);
        if (block == GlassConstruction.Railing)
            ConstructionBox(new(.4375f, 0, 0), new(.5625f, .125f, .125f), origin, size, Color.White, 116, centered: true);
    }

    private void AppendConstruction(World world, Point3 cell, BlockType block)
    {
        _constructionTint = GlassConstruction.Tint(GlassConstruction.Color(world, cell));
        Span<BoundingBox> boxes = stackalloc BoundingBox[9]; int count = world.GlassBoxes(cell, block, boxes, false);
        var localOrigin = world.LocalPosition(cell);
        var offset = GeometryOrigin(cell) - localOrigin;
        var tint = _singleBlock.HasValue ? _constructionTint : Color.White;
        if (block == GlassConstruction.Railing)
            ConstructionBox(new(.4375f, 0, .4375f), new(.5625f, .125f, .5625f), GeometryOrigin(cell), 1f, Color.White, 116, centered: true);
        int tile = WoodenTrapdoors.Is(block) ? WoodContent.TrapdoorTile(block) : 18;
        for (int i = 0; i < count; i++) foreach (var face in Faces)
        {
            var b = boxes[i]; var center = b.Min + (b.Max - b.Min) * (face.A + face.B + face.C + face.D) * .25f + face.Normal * .001f;
            bool inside = false; for (int j = 0; j < count; j++) if (i != j && boxes[j].Contains(center) == ContainmentType.Contains) inside = true;
            if (inside) continue;
            if (block == GlassConstruction.Door && face.Normal.Y != 0) { var next = cell + face.Offset; if (world.GetBlock(next.X, next.Y, next.Z) == block && GlassConstruction.Color(world, next) == GlassConstruction.Color(world, cell)) continue; }
            if (block == GlassConstruction.Railing && face.Normal.Y == 0)
            {
                var neighbor = cell + face.Offset; if (world.GetBlock(neighbor.X, neighbor.Y, neighbor.Z) == block && GlassConstruction.Color(world, neighbor) == GlassConstruction.Color(world, cell))
                {
                    var local = center - localOrigin; if (local.X < .001f || local.X > .999f || local.Z < .001f || local.Z > .999f) continue;
                }
            }
            Rectangle region = ConstructionRegion(b.Min - localOrigin, b.Max - localOrigin, face);
            AddQuad(offset + b.Min + face.A * (b.Max - b.Min), offset + b.Min + face.B * (b.Max - b.Min),
                offset + b.Min + face.C * (b.Max - b.Min), offset + b.Min + face.D * (b.Max - b.Min),
                tile, new Color(tint.ToVector3() * face.Shade), false, region);
        }
    }
}
