# Household electrical textures

Created with the built-in imagegen skill. Original selected outputs are saved here:
- household-bulb-source.png -> terrain tile 135 (112, 128).
- household-wall-source.png -> terrain tile 136 (128, 128).
- household-ceiling-source.png -> terrain tile 137 (144, 128).
- household-lantern-source.png -> terrain tile 138 (160, 128).
- household-outlet-source.png -> terrain tile 139 (176, 128).

`Tools/ImportHouseholdTextures.ps1` performs nearest-neighbor pixel sampling into
these atlas regions only. Materials and model textures are loaded from the PNG;
no texture artwork is synthesized at runtime. Existing casing and copper textures
are shared by brackets, caps and cages. Block and inventory geometry share the
same page-aware rendering and named texture aliases.

Prompt set (one built-in generation per material, opaque square tiles):
- Bulb: original retro voxel 16x16 logical-pixel frosted incandescent globe surface,
  off-white glass, small warm amber central filament highlight, subtle gray edges,
  clean hard pixel shading, no lettering, frame, scenery or perspective.
- Wall lamp: retro-industrial amber pressed-glass diffuser, subtle vertical ribbing,
  tiny ivory highlights and greyed edges, limited hard-pixel palette, opaque square
  material rather than an illustration of a complete sconce.
- Ceiling lamp: frosted white porcelain-glass material, concentric square stepped
  ridges, cream center and cool gray edges, coarse limited-palette pixel art,
  orthographic square surface without labels, scenery or perspective.
- Lantern: warm golden frosted glass, vertical ribbing, ivory central highlight and
  dark amber edges, simple six-color hard-pixel shading. No external cage in the
  image; its metal frame comes from model geometry.
- Outlet: warm ivory porcelain socket face, two dark vertical pin slots, grounding
  hole, tiny top/bottom screws and restrained old copper accents. Straight-on
  opaque retro-industrial pixel texture without labels, wall scenery or perspective.
