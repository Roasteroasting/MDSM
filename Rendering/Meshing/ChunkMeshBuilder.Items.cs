using System;
using Microsoft.Xna.Framework;
using MDSM.Entities;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal sealed partial class ChunkMeshBuilder
{
    public void AppendItem(BlockType block, Vector3 center)
    {
        float size = DroppedItem.Radius * 2;
        Vector3 origin = center - new Vector3(DroppedItem.Radius);
        BlockDefinition definition = Blocks.Get(block);
        if (definition.Shape is BlockShape.Fence or BlockShape.Gate)
        {
            int first = VertexCount;
            AppendFenceItem(definition.Shape, WoodContent.PlankTile(block));
            for (int i = first; i < VertexCount; i++) Vertices[i].Position = origin + Vertices[i].Position * size;
            return;
        }
        if (definition.Shape == BlockShape.Industrial) { AppendIndustrial(block, origin, scale: size); return; }
        if (HouseholdElectrical.IsBlock(block)) { AppendHousehold(null, default, block, origin, size); return; }
        if (GlassConstruction.Shape(block) || WoodenTrapdoors.Is(block)) { AppendConstructionItem(block, origin, size); return; }
        if (definition.Shape == BlockShape.Vase) AppendVase(block, origin, size);
        else if (definition.Shape is BlockShape.Wire or BlockShape.Solar) AppendElectrical(block, origin, 3, size);
        else if (definition.Shape == BlockShape.Cactus) AppendCactus(origin, size, null);
        else if (definition.Shape is BlockShape.Cross or BlockShape.Torch)
        {
            AddQuad(origin, origin + new Vector3(size, 0, size), origin + new Vector3(size, size, size),
                origin + new Vector3(0, size, 0), definition.SideTile, Color.White, true);
            AddQuad(origin + new Vector3(size, 0, 0), origin + new Vector3(0, 0, size),
                origin + new Vector3(0, size, size), origin + new Vector3(size, size, 0), definition.SideTile, Color.White, true);
        }
        else if (GlassMaterial(block) && definition.Shape is BlockShape.Slab or BlockShape.Stairs)
            AppendGlassMask(definition.Shape == BlockShape.Slab ? 15 : 63, origin, block, size);
        else if (definition.Shape is BlockShape.Slab or BlockShape.Stairs or BlockShape.Sign)
        {
            if (definition.Shape == BlockShape.Sign) { Box(new(0, .5f, .4375f), new(1, 1, .5625f), definition.SideTile, true); Box(new(.4375f, 0, .4375f), new(.5625f, .5f, .5625f), definition.SideTile, true); }
            else { Box(Vector3.Zero, new(1, .5f, 1), definition.SideTile, true); if (definition.Shape == BlockShape.Stairs) Box(new(0, .5f, 0), new(1, 1, .5f), definition.SideTile, true); }
        }
        else if (definition.Shape == BlockShape.Door)
        {
            DoorBox(origin, origin + new Vector3(1, 1, .1875f) * size, definition.SideTile, Vector3.Right);
            DoorBox(origin + Vector3.Up * size, origin + new Vector3(1, 2, .1875f) * size, WoodContent.DoorUpperTile(block), Vector3.Right);
        }
        else if (definition.Shape == BlockShape.Pane)
        {
            Vector3 min = new(0, 0, 7f / 16), max = new(1, 1, 9f / 16);
            foreach (Face face in Faces) PaneFace(origin + min * size, origin + max * size, min, max, face, definition.SideTile, face.Normal.X != 0, block);
        }
        else if (block == BlockType.Carpet || WildlifeContent.IsRug(block) || definition.Shape is BlockShape.Snow or BlockShape.Farmland or BlockShape.Pad)
        {
            float height = block == BlockType.Carpet || WildlifeContent.IsRug(block) ? 1f / 16 : definition.Shape == BlockShape.Snow ? 3f / 16 : definition.Shape == BlockShape.Pad ? SubterraneanContent.TeleporterPadHeight : 15f / 16;
            int rows = block == BlockType.Carpet || WildlifeContent.IsRug(block) ? 1 : definition.Shape == BlockShape.Snow ? 3 : definition.Shape == BlockShape.Pad ? SubterraneanContent.TeleporterPadTexels : 15;
            int cropY = definition.Shape == BlockShape.Pad ? 0 : 16 - rows;
            Vector3 extent = new(1, height, 1);
            foreach (Face face in Faces)
                AddQuad(origin + face.A * extent * size, origin + face.B * extent * size, origin + face.C * extent * size, origin + face.D * extent * size,
                    Blocks.Tile(block, face.Normal), new Color(DyePalette.Tint(block).ToVector3() * face.Shade), false,
                    face.Normal.Y == 0 ? new Rectangle(0, cropY, 16, rows) : null);
        }
        else
            foreach (Face face in Faces)
                AddQuad(origin + face.A * size, origin + face.B * size, origin + face.C * size, origin + face.D * size,
                    Blocks.Tile(block, face.Normal), new Color(DyePalette.Tint(block).ToVector3() * face.Shade), false);

        void Box(Vector3 min, Vector3 max, int tile, bool cropped = false)
        {
            foreach (Face face in Faces)
            {
                Rectangle? region = null;
                if (cropped)
                {
                    Vector3 extent = max - min;
                    float u = face.Normal.X > 0 ? 1 - max.Z : face.Normal.X < 0 ? min.Z : face.Normal.Z < 0 ? 1 - max.X : min.X;
                    float v = face.Normal.Y == 0 ? 1 - max.Y : face.Normal.Y > 0 ? min.Z : 1 - max.Z;
                    region = new((int)MathF.Round(u * 16), (int)MathF.Round(v * 16), Math.Max(1, (int)MathF.Round((face.Normal.X == 0 ? extent.X : extent.Z) * 16)), Math.Max(1, (int)MathF.Round((face.Normal.Y == 0 ? extent.Y : extent.Z) * 16)));
                }
                AddQuad(origin + (min + face.A * (max - min)) * size, origin + (min + face.B * (max - min)) * size, origin + (min + face.C * (max - min)) * size, origin + (min + face.D * (max - min)) * size, tile, new Color(DyePalette.Tint(block).ToVector3() * face.Shade), false, region);
            }
        }
    }

    internal void AppendInventoryItem(BlockType block)
    {
        Clear();
        var shape = Blocks.Get(block).Shape;
        if (shape == BlockShape.Torch) { AppendTorch(null, new(0, 0, 0)); return; }
        if (shape == BlockShape.Bed) { AppendBed(new(0, 0, 0), 0, false); AppendBed(new(0, 0, -1), 0, true); return; }
        if (shape is BlockShape.Fence or BlockShape.Gate) { AppendFenceItem(shape, WoodContent.PlankTile(block)); return; }
        AppendItem(block, Vector3.Zero);
        for (int i = 0; i < VertexCount; i++) Vertices[i].Position = Vertices[i].Position / (DroppedItem.Radius * 2);
        if (shape == BlockShape.Stairs) for (int i = 0; i < VertexCount; i++) Vertices[i].Position = Vector3.Transform(Vertices[i].Position, Matrix.CreateRotationY(MathHelper.Pi));
    }

    private void AppendFenceItem(BlockShape shape, int plankTile = 7)
    {
        Span<BoundingBox> parts = stackalloc BoundingBox[5];
        if (shape == BlockShape.Fence)
        {
            parts[0] = new(new(.375f, 0, .375f), new(.625f, 1, .625f));
            parts[1] = new(new(0, .3f, .4375f), new(.375f, .45f, .5625f));
            parts[2] = new(new(.625f, .3f, .4375f), new(1, .45f, .5625f));
            parts[3] = new(new(0, .7f, .4375f), new(.375f, .85f, .5625f));
            parts[4] = new(new(.625f, .7f, .4375f), new(1, .85f, .5625f));
        }
        else GateParts(parts, new(0, 0, .4375f), new(1, 1, .125f), false);
        AppendWoodModel(parts, Vector3.Zero, plankTile);
    }

    private static void GateParts(Span<BoundingBox> parts, Vector3 origin, Vector3 extent, bool thinX)
    {
        parts[0] = new(new(0, 0, 0), new(.125f, 1, 1));
        parts[1] = new(new(.875f, 0, 0), new(1, 1, 1));
        parts[2] = new(new(.125f, .3f, 0), new(.875f, .45f, 1));
        parts[3] = new(new(.125f, .7f, 0), new(.875f, .85f, 1));
        parts[4] = new(new(.4375f, .45f, 0), new(.5625f, .7f, 1));
        for (int i = 0; i < 5; i++)
        {
            var min = parts[i].Min;
            var max = parts[i].Max;
            if (thinX) { min = new(min.Z, min.Y, min.X); max = new(max.Z, max.Y, max.X); }
            parts[i] = new(origin + min * extent, origin + max * extent);
        }
    }
}
