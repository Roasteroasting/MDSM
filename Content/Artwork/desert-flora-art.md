# Desert flora artwork

Generated with the built-in `image-generator` tool and keyed/sampled cleanly to exact
16x16 alpha-cutout retro voxel sprites. Editable transparent PNG source sheets:

- `desert-flora-terrain-source.png` (64x16 horizontal strip of four 16x16 plant sprites):
  - Tile 129: Brittlebush (`mdsm:block/brittlebush/side`) — low pale silvery-sage desert shrub with golden-yellow blossoms.
  - Tile 130: Desert Marigold (`mdsm:block/desert_marigold/side`) — slender sage-green stems with golden-amber marigold blooms.
  - Tile 131: Prickly Pear bare (`mdsm:block/prickly_pear/bare`) — low branching oval-padded green cactus grounded at row 16.
  - Tile 132: Prickly Pear fruiting (`mdsm:block/prickly_pear/fruiting`) — identical cactus pad silhouette topped with three magenta-crimson prickly pear fruits.
- `desert-flora-item-source.png` (16x16 transparent inventory sprite):
  - Item tile 131: Prickly Pear Fruit (`mdsm:item/prickly_pear_fruit`) — vibrant magenta-crimson pear-shaped cactus fruit with 1px dark outline and green stem nub.

`Tools/ImportDesertFloraTextures.ps1` copies exact pixels from the source sheets into
`Content/Blocks/terrain.png` (reclaimed tiles 129–132) and `Content/Items/items.png`
(tile 131), preserving all neighboring atlas artwork.
