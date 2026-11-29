# Glassmaking artwork

Created with the built-in imagegen tool, then imported by
`Tools/ImportGlassConstructionArt.ps1` using nearest-neighbor pixel sampling.
Generated alpha is preserved. Runtime glass shapes share the original glass tile
18 and railing clips share the existing machine casing tile 116; no glass artwork
is duplicated. New texture aliases are registered through TextureRegistries.

Selected sources (all in this directory):
- glass-cutter-source.png -> items.png tile 109 (208, 96).
- peony-refreshed-source.png -> terrain.png tile 85 (80, 80).
- violet-refreshed-source.png -> terrain.png tile 86 (96, 80).

Prompt set:
- Cutter: original retro voxel-game pixel-art handheld glass cutter, warm copper
  handle, iron shank and small steel scoring wheel; diagonal bottom-left to top-right,
  readable 16x16 logical-pixel silhouette, limited shaded palette, transparent
  background, no labels/frame/shadow.
- Peony: single recognizable rounded pink layered peony blossom with a lighter pink
  bud, green stem and two leaves; coarse 16x16 logical-pixel sprite, hard edges,
  three-tone shading, whole upright plant, true transparent background, no pot.
- Violet: one original violet plant with five broad purple petals, lavender
  highlights, yellow center, smaller bud, green stem and two leaves; extremely
  coarse clean 16x16 pixel art, whole plant with transparent margin; no background,
  checkerboard, glow, shadow, blur, anti-aliasing or labels. A discarded earlier
  reference-based attempt was not imported.
