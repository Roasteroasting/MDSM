# Household cable and light-switch artwork

Created with the built-in imagegen skill. Selected original source images:

- `household-cable-source.png`: terrain tile 140, top-left (192, 128).
- `light-switch-source.png`: terrain tile 141, top-left (208, 128).

`Tools/ImportDomesticCableTextures.ps1` samples each source into its 16x16
destination using nearest-neighbor selection. It preserves every other atlas
pixel. Models load the named PNG texture aliases; no runtime artwork generation
is used. Inventory and held models share the block textures.

Generation prompts (opaque square tiles, original retro-industrial voxel art):

- Cable: muted charcoal woven electrical insulation, subtle longitudinal ridges
  and small thread specks, restrained low-contrast palette, 16x16 logical pixels;
  material surface only, no connectors, text, scenery or perspective.
- Light switch: warm ivory porcelain face plate, central dark gray rocker,
  tiny mounting screws and restrained copper highlights, 16x16 logical pixels;
  straight-on opaque texture, no labels, scenery or perspective.

The cable model uses a cropped one-texel band to keep its fine surface from
stretching. The switch combines the new plate artwork with existing metal
casing artwork for its raised moving rocker.
