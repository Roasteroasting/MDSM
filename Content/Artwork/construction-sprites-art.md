# Portable construction sprites and material blocks

Created with the built-in imagegen skill. Full selected originals are stored alongside this file in `Content/Artwork/`.

Terrain artwork: iron-block-source.png (tile142, 224,128), coal-block-source.png (tile143, 240,128), diamond-block-source.png (tile144, 0,144).

Item artwork, tiles110–117 in order: `wooden-door-item-source.png`, `sign-item-source.png`, `solar-panel-item-source.png`, `household-cable-item-source.png`, `outlet-item-source.png`, `light-switch-item-source.png`, `glass-door-item-source.png`, `glass-trapdoor-item-source.png`. Copper wire reuses its existing item tile85. Stained door/hatch items share the clear artwork with renderer-applied dye tint.

`Tools/ImportConstructionSprites.ps1` copies nearest-neighbor samples into these atlas tiles only. Existing pixels elsewhere remain unchanged. Item sources preserve their generated transparent backgrounds; block sources are opaque. Geometry remains in code, while all artwork comes from editable PNGs.

## Prompts

- **iron-block**: Opaque seamless 16x16 logical-pixel square face texture for an original retro voxel iron storage block. Brushed pale silvery iron, restrained charcoal bevel border, subtle broad forged metal highlights, minimal four rivet accents. Flat front surface only, no perspective, no cube, no text. Coarse hard pixel art limited palette, all pixels opaque.
- **coal-block**: Opaque seamless 16x16 logical-pixel square material texture for an original retro voxel compressed coal storage block. Dense charcoal black chunks packed together, irregular subtle dark graphite seams and small grey mineral facets. Readable at tiny scale, restrained hard pixel art limited palette. Flat square surface only, no perspective, no cube, no text, all pixels opaque.
- **diamond-block**: Opaque seamless 16x16 logical-pixel square face texture for an original retro voxel diamond storage block. Crystalline cyan turquoise diamond, broad icy blue facets with a few pale glints, subtle darker beveled perimeter. Hard pixel art limited palette, readable at small scale, flat surface only, no perspective, no cube, no text, all pixels opaque.

Each item prompt begins “Create a single original retro voxel game inventory item sprite:”, uses the subject below, then adds: “Coarse hard-edged 16x16 logical pixel art, simple limited palette, crisp silhouette, centered with transparent padding all around on a genuinely transparent background. No scene, ground, shadow, labels, lettering or multiple objects. Straight readable small item icon, consistent classic voxel survival-game art.”

- **wooden-door-item**: one upright honey-brown wooden plank door with little dark iron handle and two small upper window openings, entire door visible.
- **sign-item**: one small wooden signboard on a short wooden post, blank warm oak planks without any text.
- **solar-panel-item**: one rectangular deep navy solar panel, pale metallic rim and small square blue photovoltaic cells, slight diagonal tilt for readable item silhouette.
- **household-cable-item**: one loose compact coil of thin charcoal insulated household electrical cable with two short loose ends, copper tips.
- **outlet-item**: one little upright warm ivory porcelain electrical wall outlet plate with two dark vertical pin slots, a grounding hole and tiny screws.
- **light-switch-item**: one little upright warm ivory porcelain household light-switch plate, central dark grey rocker and two tiny screws.
- **glass-door-item**: one tall upright clear pale icy glass door with narrow silver hinges and small handle; sparse pale cyan glass reflections, transparent interior.
- **glass-trapdoor-item**: one square clear pale icy glass hatch with narrow silver hinges and small handle; sparse pale cyan glass reflections, transparent interior.

