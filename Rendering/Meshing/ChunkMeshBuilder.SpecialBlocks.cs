using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.UI;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal sealed partial class ChunkMeshBuilder
{
    private bool EmitNonCubeBlock(
        World world,
        BlockDefinition definition,
        BlockType block,
        Vector3 position,
        long worldX,
        int y,
        long worldZ,
        Span<BoundingBox> boxes,
        Span<BoundingBox> gateParts)
    {
        if (definition.Shape == BlockShape.Industrial) { AppendIndustrial(block, position, (world.Structure(new(worldX, y, worldZ)).Facing & 1) != 0); return true; }
        if (HouseholdElectrical.IsBlock(block)) { AppendHousehold(world, new(worldX, y, worldZ), block, position); return true; }
        if (GlassConstruction.Shape(block) || WoodenTrapdoors.Is(block)) { AppendConstruction(world, new(worldX, y, worldZ), block); return true; }
        if (definition.Shape is BlockShape.Wire or BlockShape.Solar)
        {
            var cell = new Point3(worldX, y, worldZ);
            AppendElectrical(block, position, ElectricalGeometry.Connections(world, cell), raised: ElectricalGeometry.RaisedConnections(world, cell));
            return true;
        }
        if (definition.Shape == BlockShape.Vase) { AppendVase(block, position, cell: new(worldX, y, worldZ)); return true; }
        if (World.OrientedBuilding(block))
        {
            AppendBuilding(world, new(worldX, y, worldZ), block, boxes);
            return true;
        }
        if (definition.Shape == BlockShape.Cactus) { AppendCactus(position, 1, world); return true; }
        if (definition.Shape == BlockShape.Bed)
        {
            AppendBed(new(worldX, y, worldZ), world.Structure(new(worldX, y, worldZ)).Facing, block == BlockType.BedHead);
            return true;
        }
        if (definition.Shape == BlockShape.Torch)
        {
            AppendTorch(world, new(worldX, y, worldZ));
            return true;
        }
        if (definition.Shape == BlockShape.Pane)
        {
            int connections = world.PaneConnections(new(worldX, y, worldZ));
            var renderCell = _singleBlock.HasValue ? new Point3(worldX - world.OriginX, y, worldZ - world.OriginZ) : new Point3(worldX, y, worldZ);
            int count = World.PaneBoxes(renderCell, connections, boxes), direction = -1;
            for (int box = 0; box < count; box++)
            {
                if (box > 0) { do { direction++; } while ((connections & (1 << direction)) == 0); }
                foreach (Face face in Faces)
                {
                    int bit = face.Offset.X < 0 ? 1 : face.Offset.X > 0 ? 2 : face.Offset.Z < 0 ? 4 : face.Offset.Z > 0 ? 8 : 0;
                    if (box == 0 && (connections & bit) != 0 || box > 0 && (bit == (1 << direction) || bit == (1 << (direction ^ 1)))) continue;
                    bool endCap = box == 0 && bit != 0 && (bit <= 2 ? (connections & 12) == 0 : (connections & 3) == 0);
                    PaneFace(boxes[box].Min, boxes[box].Max, boxes[box].Min - position, boxes[box].Max - position, face, definition.SideTile, endCap, block);
                }
            }
            return true;
        }
        if (definition.Shape == BlockShape.Pad)
        {
            Vector3 padSize = new(1f, MDSM.Worlds.SubterraneanContent.TeleporterPadHeight, 1f);
            foreach (Face face in Faces)
            {
                BlockType adjacent = SampleHaloBlock(worldX + face.Offset.X, y + face.Offset.Y, worldZ + face.Offset.Z);
                if (face.Normal.Y < 0 && Blocks.IsOpaque(adjacent)
                    || face.Normal.Y == 0 && (Blocks.IsOpaque(adjacent) || adjacent == block))
                    continue;
                AddQuad(position + face.A * padSize, position + face.B * padSize, position + face.C * padSize, position + face.D * padSize,
                    Blocks.Tile(block, face.Normal), new Color(new Vector3(face.Shade)), false,
                    face.Normal.Y == 0 ? new Rectangle(0, 0, 16, MDSM.Worlds.SubterraneanContent.TeleporterPadTexels) : null);
            }
            return true;
        }
        if (definition.Shape is BlockShape.Farmland or BlockShape.Snow or BlockShape.Fence or BlockShape.Gate or BlockShape.Door)
        {
            int count = world.BlockBoxes(new(worldX, y, worldZ), boxes);
            if (definition.Shape == BlockShape.Door)
            {
                var state = world.Structure(new(worldX, y, worldZ));
                int facing = ((state.Facing & 3) + (state.Open ? (state.Facing & 4) != 0 ? 3 : 1 : 0)) % 4;
                Vector3 hinge = facing switch { 0 => Vector3.Right, 1 => Vector3.Backward, 2 => Vector3.Left, _ => Vector3.Forward };
                if ((state.Facing & 4) != 0) hinge = -hinge;
                if (state.Open) hinge = -hinge;
                for (int i = 0; i < count; i++) DoorBox(boxes[i].Min, boxes[i].Max, definition.SideTile, hinge);
                return true;
            }
            if (definition.Shape == BlockShape.Gate)
            {
                var bounds = boxes[0];
                Vector3 extent = bounds.Max - bounds.Min;
                bool thinX = extent.X < extent.Z;
                GateParts(gateParts, bounds.Min, extent, thinX);
                AppendWoodModel(gateParts, position, WoodContent.PlankTile(block));
                return true;
            }
            if (definition.Shape == BlockShape.Fence)
            {
                for (int i = 1; i < count; i++)
                {
                    var rail = boxes[i];
                    if (rail.Max.X - rail.Min.X > rail.Max.Z - rail.Min.Z)
                    {
                        if (rail.Min.X < boxes[0].Min.X) rail.Max.X = boxes[0].Min.X; else rail.Min.X = boxes[0].Max.X;
                    }
                    else
                    {
                        if (rail.Min.Z < boxes[0].Min.Z) rail.Max.Z = boxes[0].Min.Z; else rail.Min.Z = boxes[0].Max.Z;
                    }
                    boxes[i] = rail;
                }
                AppendWoodModel(boxes[..count], position, WoodContent.PlankTile(block));
                return true;
            }
            for (int i = 0; i < count; i++) foreach (Face face in Faces)
            {
                if (definition.Shape == BlockShape.Snow)
                {
                    BlockType adjacent = SampleHaloBlock(worldX + face.Offset.X, y + face.Offset.Y, worldZ + face.Offset.Z);
                    // The block in the voxel above starts well above this
                    // layer's top, so it cannot occlude the exposed snow face.
                    if (face.Normal.Y <= 0 && Blocks.IsOpaque(adjacent)
                        || face.Normal.Y == 0 && (adjacent == BlockType.Snow || IsSnowLoggedPlant(adjacent, worldX + face.Offset.X, y, worldZ + face.Offset.Z)))
                        continue;
                }
                Vector3 size = boxes[i].Max - boxes[i].Min;
                AddQuad(boxes[i].Min + face.A * size, boxes[i].Min + face.B * size, boxes[i].Min + face.C * size, boxes[i].Min + face.D * size, Blocks.Tile(block, face.Normal), new Color(new Vector3(face.Shade)), false,
                    definition.Shape == BlockShape.Snow && face.Normal.Y == 0 ? new Rectangle(0, 13, 16, 3)
                    : definition.Shape == BlockShape.Farmland && face.Normal.Y == 0 ? new Rectangle(0, 1, 16, 15) : null);
            }
            return true;
        }
        if (definition.Shape == BlockShape.Crop)
        {
            int heightPx = Blocks.CropVisualPixels(block);
            float height = heightPx / 16f;
            float baseY = Blocks.Soil(SampleHaloBlock(worldX, y - 1, worldZ)) ? -1f / 16f : 0f;
            var region = new Rectangle(0, 16 - heightPx, 16, heightPx);
            for (int plane = 0; plane < 2; plane++)
            {
                float offset = plane == 0 ? .25f : .75f;
                AddQuad(position + new Vector3(offset, baseY, 0), position + new Vector3(offset, baseY, 1),
                    position + new Vector3(offset, baseY + height, 1), position + new Vector3(offset, baseY + height, 0), definition.SideTile, Color.White, true, region);
                AddQuad(position + new Vector3(0, baseY, offset), position + new Vector3(1, baseY, offset),
                    position + new Vector3(1, baseY + height, offset), position + new Vector3(0, baseY + height, offset), definition.SideTile, Color.White, true, region);
            }
            return true;
        }
        if (definition.Shape == BlockShape.Fire) { AppendFire(world, new(worldX, y, worldZ)); return true; }
        if (definition.Shape == BlockShape.Cross)
        {
            if (IsSnowLoggedPlant(block, worldX, y, worldZ))
            {
                Vector3 snowSize = new(1f, 3f / 16f, 1f);
                foreach (Face face in Faces)
                {
                    BlockType adjacent = SampleHaloBlock(worldX + face.Offset.X, y + face.Offset.Y, worldZ + face.Offset.Z);
                    if (face.Normal.Y <= 0 && Blocks.IsOpaque(adjacent)
                        || face.Normal.Y == 0 && (adjacent == BlockType.Snow || IsSnowLoggedPlant(adjacent, worldX + face.Offset.X, y, worldZ + face.Offset.Z)))
                        continue;
                    AddQuad(position + face.A * snowSize, position + face.B * snowSize, position + face.C * snowSize, position + face.D * snowSize,
                        Blocks.Tile(BlockType.Snow, face.Normal), new Color(new Vector3(face.Shade)), false,
                        face.Normal.Y == 0 ? new Rectangle(0, 13, 16, 3) : null);
                }
            }
            float height = block == BlockType.DeadBush ? Blocks.PlantHeight(block) : 1;
            int tile = DesertFloraContent.CrossTile(world, new(worldX, y, worldZ), block, definition.SideTile);
            AddQuad(position + new Vector3(0.1f, 0, 0.1f), position + new Vector3(0.9f, 0, 0.9f),
                position + new Vector3(0.9f, height, 0.9f), position + new Vector3(0.1f, height, 0.1f), tile, Color.White, true);
            AddQuad(position + new Vector3(0.9f, 0, 0.1f), position + new Vector3(0.1f, 0, 0.9f),
                position + new Vector3(0.1f, height, 0.9f), position + new Vector3(0.9f, height, 0.1f), tile, Color.White, true);
            return true;
        }
        return false;
    }

    private void AppendMarshLantern(Vector3 position)
    {
        Vector3 mn = position + new Vector3(.25f, 0, .25f), size = new(.5f, .625f, .5f);
        foreach (Face face in Faces)
        {
            int tile = face.Normal.Y != 0 ? WildlifeContent.MarshLanternTopTile : WildlifeContent.MarshLanternSideTile;
            Rectangle reg = face.Normal.Y != 0 ? new Rectangle(4, 4, 8, 8) : new Rectangle(4, 3, 8, 10);
            AddQuad(mn + face.A * size, mn + face.B * size, mn + face.C * size, mn + face.D * size, tile, Color.White, false, reg);
        }
    }

    private void AppendAntlerTrophy(World world, Point3 cell, Vector3 position)
    {
        Point3 s = world.Structure(cell).Support;
        Vector3 mn, sz;
        if (s.Z < 0) { mn = position + new Vector3(.125f, .25f, 0); sz = new(.75f, .5625f, .125f); }
        else if (s.Z > 0) { mn = position + new Vector3(.125f, .25f, .875f); sz = new(.75f, .5625f, .125f); }
        else if (s.X < 0) { mn = position + new Vector3(0, .25f, .125f); sz = new(.125f, .5625f, .75f); }
        else { mn = position + new Vector3(.875f, .25f, .125f); sz = new(.125f, .5625f, .75f); }
        foreach (Face face in Faces)
        {
            Rectangle reg = face.Normal.Y != 0 ? new Rectangle(2, 0, 12, 2) : (s.Z != 0 ? (face.Normal.Z != 0 ? new Rectangle(2, 3, 12, 9) : new Rectangle(0, 3, 2, 9)) : (face.Normal.X != 0 ? new Rectangle(2, 3, 12, 9) : new Rectangle(0, 3, 2, 9)));
            AddQuad(mn + face.A * sz, mn + face.B * sz, mn + face.C * sz, mn + face.D * sz, WildlifeContent.AntlerTrophyTile, new(new Vector3(face.Shade)), false, reg);
        }
        // Branching 3D antlers projecting cleanly outward from the plaque
        Vector3 c = position + new Vector3(.5f, .56f, .5f);
        Vector3 outDir = new(-s.X, 0, -s.Z);
        if (outDir == Vector3.Zero) outDir = new(0, 0, 1);
        Vector3 side = new(outDir.Z, 0, -outDir.X);
        Vector3 baseP = c - outDir * .375f;
        const int boneTile = 5; // pale wood/ivory fallback cropped to thin beam
        for (int sgn = -1; sgn <= 1; sgn += 2)
        {
            Vector3 b1 = baseP + side * (sgn * .18f) + outDir * .08f, s1 = new(.0625f, .1875f, .0625f);
            foreach (Face face in Faces)
                AddQuad(b1 - s1 * .5f + face.A * s1, b1 - s1 * .5f + face.B * s1, b1 - s1 * .5f + face.C * s1, b1 - s1 * .5f + face.D * s1, boneTile, new(new Vector3(face.Shade) * .96f), false, new Rectangle(7, 7, 1, 3));
            Vector3 b2 = baseP + side * (sgn * .28f) + outDir * .14f + new Vector3(0, .12f, 0), s2 = new(.0625f, .1875f, .0625f);
            foreach (Face face in Faces)
                AddQuad(b2 - s2 * .5f + face.A * s2, b2 - s2 * .5f + face.B * s2, b2 - s2 * .5f + face.C * s2, b2 - s2 * .5f + face.D * s2, boneTile, new(new Vector3(face.Shade)), false, new Rectangle(7, 7, 1, 3));
        }
    }

    private void AppendTorch(World world, Point3 cell)
    {
        // Tile 43's existing sprite is two pixels wide and ten tall. The item keeps
        // using the full tile; only the placed cuboid samples these narrow regions.
        const float halfWidth = 1f / 16, height = 10f / 16;
        Point3 support = world == null ? new(0, -1, 0) : world.Structure(cell).Support;
        Vector3 pivot = new(.5f, 0, .5f);
        Matrix rotation = Matrix.Identity;
        if (support.Y == 0)
        {
            const float angle = MathHelper.PiOver4 / 2; // 22.5 degrees from vertical.
            Vector3 towardWall = new(support.X, 0, support.Z);
            rotation = Matrix.CreateFromAxisAngle(Vector3.Cross(Vector3.Up, -towardWall), angle);
            // Rotate about the lower end; its inner edge touches the supporting wall.
            pivot += towardWall * (.5f - halfWidth * MathF.Cos(angle));
            pivot.Y = .2f; // Preserve the existing wall attachment height.
        }
        Matrix transform = rotation * Matrix.CreateTranslation(GeometryOrigin(cell) + pivot);
        Vector3 min = new(-halfWidth, 0, -halfWidth), size = new(halfWidth * 2, height, halfWidth * 2);
        Rectangle tile = TextureAtlas.Source(Blocks.Get(BlockType.Torch).SideTile);
        bool skipShadow = _world != null && !_singleBlock.HasValue;
        foreach (Face face in Faces)
        {
            int firstRow = face.Normal.Y < 0 ? 14 : 6;
            int rows = face.Normal.Y == 0 ? 10 : 2;
            float left = (tile.X + 7f + TextureAtlas.EdgeInset) / TextureAtlas.TerrainWidth, right = (tile.X + 9f - TextureAtlas.EdgeInset) / TextureAtlas.TerrainWidth;
            float top = (tile.Y + firstRow + TextureAtlas.EdgeInset) / TextureAtlas.TerrainHeight, bottom = (tile.Y + firstRow + rows - TextureAtlas.EdgeInset) / TextureAtlas.TerrainHeight;
            Color color = Lit(new Color(new Vector3(face.Shade)), new(cell.X + .5f, cell.Y + .5f, cell.Z + .5f));
            Vector3 At(Vector3 corner) => Vector3.Transform(min + corner * size, transform);
            var a = new VertexPositionColorTexture(At(face.A), color, new(left, bottom));
            var b = new VertexPositionColorTexture(At(face.B), color, new(right, bottom));
            var c = new VertexPositionColorTexture(At(face.C), color, new(right, top));
            var d = new VertexPositionColorTexture(At(face.D), color, new(left, top));
            if (VertexCount + 6 > _vertices.Length) Array.Resize(ref _vertices, _vertices.Length * 2);
            if (_texturePages.Length < _vertices.Length) Array.Resize(ref _texturePages, _vertices.Length);
            if (_noShadow.Length < _vertices.Length) Array.Resize(ref _noShadow, _vertices.Length);
            Array.Fill(_texturePages, 0, VertexCount, 6);
            Array.Fill(_noShadow, skipShadow, VertexCount, 6);
            if (skipShadow) HasNonShadowGeometry = true;
            _vertices[VertexCount++] = a; _vertices[VertexCount++] = c; _vertices[VertexCount++] = b;
            _vertices[VertexCount++] = a; _vertices[VertexCount++] = d; _vertices[VertexCount++] = c;
        }
    }

    private void AppendCactus(Vector3 origin, float scale, World world)
    {
        Vector3 min = new(1f / 16, 0, 1f / 16), extent = new(14f / 16, 1, 14f / 16);
        foreach (var face in Faces)
        {
            if (world != null && face.Offset.Y != 0)
            {
                BlockType neighbor = world.GetBlock((int)origin.X, (int)origin.Y + face.Offset.Y, (int)origin.Z);
                if (neighbor == BlockType.Cactus || Blocks.IsOpaque(neighbor)) continue;
            }
            Rectangle region = face.Normal.Y == 0 ? new(1, 0, 14, 16) : new(1, 1, 14, 14);
            AddQuad(origin + (min + face.A * extent) * scale, origin + (min + face.B * extent) * scale, origin + (min + face.C * extent) * scale, origin + (min + face.D * extent) * scale,
                Blocks.Get(BlockType.Cactus).Tile(face.Normal), new Color(new Vector3(face.Shade)), false, region);
        }
    }

    private void AppendBuilding(World world, Point3 cell, BlockType block, Span<BoundingBox> boxes)
    {
        Vector3 origin = GeometryOrigin(cell);
        int tile = Blocks.Get(block).SideTile;
        if (WoodContent.IsSign(block))
        {
            var state = world.Structure(cell);
            var renderCell = _singleBlock.HasValue ? new Point3(cell.X - world.OriginX, cell.Y, cell.Z - world.OriginZ) : cell;
            Matrix transform = World.SignTransform(renderCell, state);
            bool wall = state.Support.Y == 0;
            SignBox(new(-.5f, wall ? .25f : .5f, -.0625f), new(.5f, wall ? .75f : 1, .0625f));
            if (!wall) SignBox(new(-.0625f, 0, -.0625f), new(.0625f, .5f, .0625f));
            if (world.Signs.TryGetValue(cell, out string text))
            {
                string[] lines = text.Split('\n');
                for (int line = 0; line < lines.Length; line++) for (int ch = 0; ch < lines[line].Length; ch++)
                {
                    if (lines[line][ch] == ' ') continue;
                    float dot = SignTextPixelSize(lines[line].Length);
                    float left = (ch * 6 - lines[line].Length * 3) * dot, top = (wall ? .725f : .975f) - line * .12f;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 a = Vector3.Transform(new(left * side, top - dot * 7, .0635f * side), transform),
                            b = Vector3.Transform(new((left + dot * 5) * side, top - dot * 7, .0635f * side), transform),
                            c = Vector3.Transform(new((left + dot * 5) * side, top, .0635f * side), transform),
                            d = Vector3.Transform(new(left * side, top, .0635f * side), transform);
                        AddQuad(a, b, c, d, PixelFont.SignTile(lines[line][ch]), Color.Black, false, new(0, 0, 5, 7), text: true);
                    }
                }
            }
            void SignBox(Vector3 min, Vector3 max)
            {
                Vector3 size = max - min;
                foreach (var face in Faces)
                {
                    int width = Math.Max(1, (int)MathF.Round((face.Normal.X == 0 ? size.X : size.Z) * 16)), height = Math.Max(1, (int)MathF.Round((face.Normal.Y == 0 ? size.Y : size.Z) * 16));
                    AddQuad(Vector3.Transform(min + face.A * size, transform), Vector3.Transform(min + face.B * size, transform), Vector3.Transform(min + face.C * size, transform), Vector3.Transform(min + face.D * size, transform), tile, new Color(new Vector3(face.Shade)), false, new(0, 0, width, height));
                }
            }
            return;
        }
        int count = world.BlockBoxes(cell, boxes);
        int mask = 0;
        for (int y = 0; y < 2; y++) for (int z = 0; z < 2; z++) for (int x = 0; x < 2; x++)
        {
            Vector3 p = origin + new Vector3(x * .5f + .25f, y * .5f + .25f, z * .5f + .25f);
            for (int i = 0; i < count; i++) if (boxes[i].Contains(p) != ContainmentType.Disjoint) { mask |= 1 << (x + 2 * z + 4 * y); break; }
        }
        for (int y = 0; y < 2; y++) for (int z = 0; z < 2; z++) for (int x = 0; x < 2; x++)
        {
            if ((mask & (1 << (x + 2 * z + 4 * y))) == 0) continue;
            Vector3 min = new(x * .5f, y * .5f, z * .5f), max = min + new Vector3(.5f);
            foreach (var face in Faces)
            {
                long nx = x + face.Offset.X, nz = z + face.Offset.Z;
                int ny = y + face.Offset.Y;
                if (nx >= 0 && nx < 2 && ny >= 0 && ny < 2 && nz >= 0 && nz < 2)
                {
                    if ((mask & (1 << checked((int)(nx + 2 * nz + 4 * ny)))) != 0) continue;
                }
                else if (Blocks.IsOpaque(world.GetBlock(cell.X + face.Offset.X, cell.Y + face.Offset.Y, cell.Z + face.Offset.Z))) continue;
                float u = face.Normal.X > 0 ? 1 - max.Z : face.Normal.X < 0 ? min.Z : face.Normal.Z < 0 ? 1 - max.X : min.X;
                float v = face.Normal.Y == 0 ? 1 - max.Y : face.Normal.Y > 0 ? min.Z : 1 - max.Z;
                AddQuad(origin + min + face.A * .5f, origin + min + face.B * .5f, origin + min + face.C * .5f, origin + min + face.D * .5f, tile, new Color(new Vector3(face.Shade)), false, new((int)(u * 16), (int)(v * 16), 8, 8));
            }
        }
    }

    private void AppendWoodFace(Vector3 min, Vector3 max, Vector3 origin, Face face, int plankTile = 7)
    {
        Vector3 size = max - min, localMin = min - origin, localMax = max - origin;
        float u = face.Normal.X > 0 ? 1 - localMax.Z : face.Normal.X < 0 ? localMin.Z : face.Normal.Z < 0 ? 1 - localMax.X : localMin.X;
        float v = face.Normal.Y == 0 ? 1 - localMax.Y : face.Normal.Y > 0 ? localMin.Z : 1 - localMax.Z;
        int width = Math.Max(1, (int)MathF.Round((face.Normal.X == 0 ? size.X : size.Z) * 16));
        int height = Math.Max(1, (int)MathF.Round((face.Normal.Y == 0 ? size.Y : size.Z) * 16));
        var region = new Rectangle(Math.Clamp((int)MathF.Round(u * 16), 0, 16 - width), Math.Clamp((int)MathF.Round(v * 16), 0, 16 - height), width, height);
        AddQuad(min + face.A * size, min + face.B * size, min + face.C * size, min + face.D * size, plankTile, new Color(new Vector3(face.Shade)), false, region);
    }

    private void DoorBox(Vector3 min, Vector3 max, int tile, Vector3 hinge)
    {
        Vector3 size = max - min;
        bool thinX = size.X < size.Z;
        foreach (Face face in Faces)
        {
            Rectangle? region = null;
            bool transpose = false, flipU = false;
            if (face.Normal.Y != 0)
            {
                region = new(0, face.Normal.Y > 0 ? 0 : 13, 16, 3);
                transpose = thinX;
                flipU = thinX ? (face.Normal.Y > 0 ? hinge.Z > 0 : hinge.Z < 0) : hinge.X > 0;
            }
            else if (thinX ? face.Normal.Z != 0 : face.Normal.X != 0)
                region = new(Vector3.Dot(face.Normal, hinge) > 0 ? 13 : 0, 0, 3, 16);
            AddQuad(min + face.A * size, min + face.B * size, min + face.C * size, min + face.D * size, tile, new Color(new Vector3(face.Shade)), false, region, transpose, flipU);
        }
    }

    private void PaneFace(Vector3 min, Vector3 max, Vector3 localMin, Vector3 localMax, Face face, int tile, bool endCap, BlockType block)
    {
        Rectangle region;
        bool transpose = false;
        if (face.Normal.Y != 0)
        {
            transpose = localMax.Z - localMin.Z > localMax.X - localMin.X;
            float start = transpose ? localMin.Z : localMin.X, end = transpose ? localMax.Z : localMax.X;
            region = new((int)MathF.Round(start * 16), face.Normal.Y > 0 ? 0 : 14, Math.Max(1, (int)MathF.Round((end - start) * 16)), 2);
        }
        else if (endCap) region = new(face.Normal.X + face.Normal.Z < 0 ? 0 : 14, 0, 2, 16);
        else
        {
            float start, end;
            if (face.Normal.X > 0) { start = 1 - localMax.Z; end = 1 - localMin.Z; }
            else if (face.Normal.X < 0) { start = localMin.Z; end = localMax.Z; }
            else if (face.Normal.Z > 0) { start = localMin.X; end = localMax.X; }
            else { start = 1 - localMax.X; end = 1 - localMin.X; }
            region = new((int)MathF.Round(start * 16), 0, Math.Max(1, (int)MathF.Round((end - start) * 16)), 16);
        }
        Vector3 size = max - min;
        Color color = new((_world == null || _singleBlock.HasValue ? DyePalette.Tint(block).ToVector3() : Vector3.One) * face.Shade);
        AddQuad(min + face.A * size, min + face.B * size, min + face.C * size, min + face.D * size, tile, color, false, region, transpose);
    }

    internal static float SignTextPixelSize(int characters) => Math.Min(1f / 64, .94f / Math.Max(1, characters * 6));

    private void AppendFire(World world, Point3 cell)
    {
        Vector3 origin = GeometryOrigin(cell);
        FireAttachment attachment = world.Fire.Attachment(cell);
        if (attachment == FireAttachment.Automatic) return;
        if (attachment != FireAttachment.Floor) { Side(FireSimulation.Direction(attachment)); return; }
        for (int facing = 0; facing < 4; facing++)
        {
            Point3 d = World.FacingDirection(facing);
            Vector3 outward = new(d.X, 0, d.Z), tangent = new(-d.Z, 0, d.X);
            Vector3 a = origin + new Vector3(.5f, .02f, .5f) + outward * .22f - tangent * .45f;
            Vector3 b = a + tangent * .9f, c = b + Vector3.Up * .88f + outward * .25f, dv = c - tangent * .9f;
            AddQuad(a, b, c, dv, 62, Color.White, true);
        }
        void Side(Point3 direction)
        {
            Vector3 toward = new(direction.X, 0, direction.Z), tangent = new(-direction.Z, 0, direction.X);
            Vector3 a = origin + new Vector3(.5f, .02f, .5f) + toward * .485f - tangent * .48f, b = a + tangent * .96f;
            Vector3 c = b + Vector3.Up * .9f - toward * .32f, d = c - tangent * .96f;
            AddQuad(a, b, c, d, 62, Color.White, true);
        }
    }

    private void AppendBed(Point3 cell, byte facing, bool head)
    {
        Matrix transform = Matrix.CreateTranslation(-.5f, 0, -.5f) * Matrix.CreateRotationY(-(facing & 3) * MathHelper.PiOver2)
            * Matrix.CreateTranslation(GeometryOrigin(cell) + new Vector3(.5f, 0, .5f));
        Vector3 min = new(0, 3f / 16, 0), size = new(1, 6f / 16, 1);
        foreach (Face face in Faces)
        {
            if (face.Offset.Z == (head ? 1 : -1)) continue; // No internal seam between halves.
            int tile = face.Normal.Y > 0 ? head ? 53 : 54 : face.Normal.Y < 0 ? 59 : face.Normal.Z != 0 ? head ? 57 : 58 : head ? 55 : 56;
            Rectangle region = face.Normal.Y != 0 ? new(0, 0, 16, 16) : new(0, 3, 16, 6);
            Vector3 At(Vector3 p) => Vector3.Transform(min + p * size, transform);
            AddQuad(At(face.A), At(face.B), At(face.C), At(face.D), tile, new Color(new Vector3(face.Shade)), false, region, flipU: face.Normal.X > 0);
        }
        // Two outer corner legs per half, original wood underside mapped in texel scale.
        for (int leg = 0; leg < 2; leg++)
        {
            min = new(leg == 0 ? 0 : 13f / 16, 0, head ? 0 : 13f / 16);
            size = new(3f / 16, 3f / 16, 3f / 16);
            foreach (Face face in Faces)
            {
                Vector3 At(Vector3 p) => Vector3.Transform(min + p * size, transform);
                AddQuad(At(face.A), At(face.B), At(face.C), At(face.D), 59, new Color(new Vector3(face.Shade)), false, new(0, 0, 3, 3));
            }
        }
    }

    private bool IsSnowLoggedPlant(BlockType block, long worldX, int y, long worldZ)
    {
        if (block != BlockType.DeadBush && block != BlockType.TallGrass && !Blocks.Flower(block))
            return false;
        int snowNeighbors = 0;
        if (SampleHaloBlock(worldX + 1, y, worldZ) == BlockType.Snow) snowNeighbors++;
        if (SampleHaloBlock(worldX - 1, y, worldZ) == BlockType.Snow) snowNeighbors++;
        if (SampleHaloBlock(worldX, y, worldZ + 1) == BlockType.Snow) snowNeighbors++;
        if (SampleHaloBlock(worldX, y, worldZ - 1) == BlockType.Snow) snowNeighbors++;
        return snowNeighbors >= 2;
    }

    private float LavaCornerHeight(long cornerX, int y, long cornerZ)
    {
        float sum = 0;
        int weight = 0;
        for (long z = cornerZ - 1; z <= cornerZ; z++)
        for (long x = cornerX - 1; x <= cornerX; x++)
        {
            bool known = TrySampleHaloBlock(x, y, z, out BlockType block);
            if (!Lava.IsLava(block))
            {
                if (!Blocks.IsSolid(block) && known) weight++;
                continue;
            }
            if (Lava.IsLava(SampleHaloBlock(x, y + 1, z))) return 1f;
            int level = Lava.Decay(block);
            int w = level == 0 || level >= 8 ? 11 : 1;
            sum += (8 - (level >= 8 ? 0 : level)) / 9f * w;
            weight += w;
        }
        return weight == 0 ? 0f : sum / weight;
    }

    private Vector3 LavaVertex(Point3 cell, Vector3 emitOrigin, Vector3 point)
        => emitOrigin + new Vector3(point.X, point.Y == 0 ? 0 : LavaCornerHeight(cell.X + (long)point.X, cell.Y, cell.Z + (long)point.Z), point.Z);
}
