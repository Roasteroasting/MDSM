# Industrialization milestone 5 artwork

Generated with the built-in imagegen skill/tool (no API/CLI fallback).

Sources retained in this directory:

- `industrial-final-materials-source.png`: one four-quadrant material sheet.
- `steel-ingot-source.png`: one transparent steel inventory sprite.

`Tools/ImportIndustrialFinalTextures.ps1` samples exact source pixels at nearest
pixel centers into terrain tiles 117-120 and item tile 119. It does not draw or
synthesize artwork. Reclaimed terrain allocation is recorded in
`atlas-allocation.md`; the tower base aliases existing output-panel tile 108.
The atlas pages already belong to Content.mgcb; no additional runtime PNG page
or runtime source-sheet dependency was introduced.

Pixel comparison against the starting atlases: 1,024 changed terrain pixels,
all within 117-120; 156 changed item pixels, all within 119; zero changes outside
these allocations. The item has 37 pixels at alpha >= 128 and clear margins.

Material sheet prompt:

> Use case: stylized-concept. Asset type: one material atlas source sheet for an original retro voxel survival game Industrialization Update. A square, perfectly aligned 2 by 2 grid, four equally sized square material patches, no gutters, no labels, no text, no perspective, no objects casting shadows. Top left: primitive water wheel axle end, dark oak wood end grain with an iron circular hub and four iron bolts, flat front-facing square texture. Top right: electrical lead-acid battery casing front, charcoal metal, two copper terminal details near upper corners, small cream ceramic label with three simple horizontal dark stripes (no letters). Bottom left: structural steel girder material, cool gray brushed steel with riveted edges and subtle diagonal cross bracing, completely opaque background steel. Bottom right: electric carbon arc lamp face, cream ceramic circular reflector inside dark steel square housing, white-blue center and dark carbon electrode details. Deliberate crisp low-resolution pixel-art as if four 16x16 textures enlarged nearest-neighbor, subdued classic voxel palette, no smooth gradients, flat lighting. Each quadrant is a full square artwork suitable for sampling into a separate 16x16 terrain tile. No Minecraft branding or copied artwork.

Steel item prompt (transparent background requested):

> Use case: stylized-concept. Asset type: single inventory item sprite for an original retro voxel survival game. One steel ingot, a squat trapezoidal metal bar in a simple three quarter view, cool neutral gray steel with a light top and darker sides, crisp pixel-art designed as a 16x16 sprite enlarged nearest-neighbor, limited 6-color palette. Center the ingot at about 75 percent of canvas width and 40 percent of canvas height with generous transparent margins, silhouette clean and readable. Transparent background, no shadow outside the ingot, no text, no outline frame, no other objects. Not a gold or silver ingot: matte industrial steel.
