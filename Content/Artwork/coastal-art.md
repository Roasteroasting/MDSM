# Coastal food and material artwork

Generated with the built-in imagegen skill/tool. Editable source sheets are
`coastal-materials-source.png` (one column, three rows) and
`coastal-items-source.png` (two columns, three rows; last cell empty).
`Tools/ImportCoastalTextures.ps1` copies nearest-neighbor source pixels into the
existing atlases. It paints no procedural artwork. Source alpha is preserved.

Terrain allocations: 99 sugarcane, 127 neutral concrete, 128 smooth stone.
Item allocations: 120 sugarcane, 121 sugar, 122 milk bucket, 123 butter,
124 Scottish shortbread. Existing stone tile 3 is shared by stone shapes.
All concrete dye colors share tile 127; partial stone faces crop existing art.

Material generation prompt:
Production voxel-game pixel-art texture source sheet. Exactly THREE equal square
cells arranged vertically, one column and three rows, no gutters or margins,
total aspect 1:3. Each design is a crisp 16 by 16 pixel design enlarged
nearest-neighbor, restrained retro voxel palette, no antialiasing, no perspective,
no words, no labels. TOP CELL: sugarcane plant sprite on fully transparent
background, several slender vivid green jointed stems extending from exact bottom
edge to exact top edge so identical tiles stack into a continuous tall stalk, with
a few thin angled leaves and pale stem joints, foliage occupies most of the width
but has substantial transparent gaps; front-on flat plant artwork for crossed X
planes, not a 3D block. MIDDLE CELL: opaque full square seamless pale neutral
gray-white concrete surface with sparse fine subtle pixel grain, no cracks, no
brick pattern, no symbols; neutral bright base suited to runtime dye tinting.
BOTTOM CELL: opaque full square smooth gray polished stone with very subtle
mottling and a thin slightly darker beveled edge, classic retro smooth stone slab
material, no brick grid. Every cell fills its square. Preserve real alpha in all
empty spaces of the top cell. Other two cells fully opaque. No drop shadows,
no watermark. Transparent background requested.

Final selected item generation prompt:
Create a transparent PNG sprite sheet of FIVE small flat pixel-art inventory
items. 2 columns and 3 rows of equal squares; bottom-right cell EMPTY. Each
silhouette is tiny and centered with transparent margins. Row 1 green sugarcane
bundle; white sugar pile. Row 2 gray metal bucket containing white milk; yellow
butter pat. Row 3 golden rectangular Scottish shortbread biscuit with fork holes;
EMPTY. Artwork style: old 16x16 pixel video game icons, 8-color palette per icon,
hard pixel edges, simple unlit shapes. Absolutely NO glows, NO lighting effects,
NO halos, NO shadow, NO gradient, NO scenery, NO surface behind items, NO colored
backdrop, NO grid lines. Background MUST be fully transparent alpha zero uniformly
across entire image outside the five small solid item silhouettes, INCLUDING all
corners and all cell borders. Do not put a glow behind the items. Do not put black
behind them. Transparent void only. Transparent background requested.

Selected runtime sprites were checked in the actual inventory renderer; alpha
cutout and transparent item backgrounds pass the focused graphics checks.
