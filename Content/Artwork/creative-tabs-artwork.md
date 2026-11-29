# Creative tab icons

Generated with the imagegen skill on 2026-11-28. Source sheets live here as
`creative-search-source.png` and `creative-backpack-source.png`.
`Tools/ImportCreativeTabIcons.ps1` nearest-samples each source into a 16x16 icon,
preserving alpha, and packs them into `Content/UI/creative-tabs.png` (32x16).
Tile 0 is Search; tile 1 is Inventory. These are UI-only icons, with no new item
IDs or changes to the block/item atlases. Frames and selected-tab indicators are
drawn in code; the category icons reuse real block/item textures and models.

## Search prompt

> An original inventory SEARCH icon for MDSM retro voxel game: a single magnifying glass, large circular silver rim with pale blue CLEAR lens highlight and a short dark brown wooden handle pointing down-right. Front-facing flat sprite, crisp deliberately chunky 16 by 16 logical pixel grid, no antialiasing, limited muted palette, high readability at 16x16. Centered with one logical transparent pixel margin on every side. True fully transparent background outside the silhouette, lens interior mostly transparent. No lettering, no text, no UI frame, no other objects, no ground or cast shadow.

## Inventory prompt

> An original inventory BACKPACK icon for MDSM retro voxel game: one compact warm brown leather adventurer backpack, front facing, rounded rectangular pack with top flap, brass buckle and small front pocket, dark outline and simple lighter pixel highlights. Crisp deliberately chunky 16 by 16 logical pixel grid sprite, no antialiasing, limited muted palette, high readability at 16x16. Centered with one logical transparent pixel margin on every side. True fully transparent background outside silhouette. No lettering, no text, no UI frame, no other objects, no ground or cast shadow.
