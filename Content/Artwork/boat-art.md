# Wooden boat artwork

Generated with the built-in `image-generator` tool and keyed/sampled cleanly to an exact
16x16 alpha-cutout retro voxel inventory sprite.

- `boat-item-source.png` (16x16 transparent inventory sprite):
  - Item tile 132: Wooden Boat (`mdsm:item/wooden_boat`) — classic 3/4 oak rowboat icon with tan rim, recessed dark wood interior, center thwart seat, and 1px dark brown outline.
- World 3D model: Reuses the existing `WoodenPlanks` terrain tile (tile 7 in `Content/Blocks/terrain.png`) mapped proportionally at 16 texels per world block (cropped for thin hull walls and subdivided/repeated for spans exceeding one block).

`Tools/ImportBoatTexture.ps1` copies exact pixels from `Content/Artwork/boat-item-source.png`
into `Content/Items/items.png` (tile 132), preserving all neighboring atlas artwork.
