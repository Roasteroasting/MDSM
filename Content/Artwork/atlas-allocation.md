# Reclaimed terrain atlas space

The following 16x16 tiles in `Content/Blocks/terrain.png` are vacant and available
for future block artwork. Prefer these reclaimed slots when adding textures;
remove allocations from this list when they are used and register named aliases.
Coordinates below are inclusive pixel bounds; tile numbers are zero-based.

| Tiles | Pixel bounds | Availability |
| --- | --- | --- |
| (none) | — | Available: 0 reclaimed tiles |

Total: **0 reclaimed tiles** (all reclaimed tiles 117–134 are now allocated). Next fresh
terrain allocation starts at tile 149 (`80,144`). Their pixels are transparent and current glass
and wool rendering uses shared glass tile 18 and wool tile 15 with dye tinting.
These positions are not reserved for procedurally drawn artwork.

The last range ends at x=111. **x=112 begins occupied tile 135**, the incandescent
bulb texture. Do not reclaim that tile. Current adjacent allocations are:

- 135–139: bulb, wall lamp, ceiling lamp, electric lantern, outlet.
- 140–141: household cable and light switch.
- 142–144: iron, coal and diamond blocks.
- 145: wooden trapdoor.

This is an allocation note, not a request to move existing artwork or change
runtime handles. Item atlas allocations are separate from terrain tile numbers.

Milestone 5 uses reclaimed tiles 117–120 for the water-wheel axle, battery,
steel support and tower arc lamp. Terrain tiles 99 and 127-128 are now allocated below.
The tower base shares the existing output-panel artwork (108).

Battery-bank wiring uses reclaimed tiles 121-126: plain battery case, positive
and negative battery terminals, panel utility socket, positive and negative panel
terminals. The panel sides share steel case tile 106. Tile 118 is retained as
historical battery artwork; the new casing has no repeated terminal symbols.

Coastal food/materials allocate tile 99 (cross-plane sugarcane), 127 (neutral
concrete shared by all dye colors) and 128 (smooth stone and its shapes).
Stone shapes reuse existing tile 3. Item atlas tiles 120-124 contain sugarcane,
sugar, milk bucket, butter and Scottish shortbread. Sources/importer: coastal-art.md.

Meat items use item atlas slots 125-130: raw beef/steak, raw/cooked chicken,
raw/cooked mutton. Terrain allocations are unchanged. See meat-art.md.

Desert flora uses reclaimed terrain tiles 129-132 (brittlebush, desert marigold,
bare prickly pear, fruiting prickly pear) and item atlas slot 131 (tuna).
Sources/importer: desert-flora-art.md.

Wooden boat uses item atlas slot 132 (wooden boat icon). The 3D boat model reuses
terrain tile 7 (wooden planks) at 16 texels per block. Sources/importer: boat-art.md.

Flint dust and gunpowder use item atlas slots 133 (flint dust) and 134 (gunpowder).
Terrain allocations are unchanged. Sources/importer: powder-art.md.

TNT uses reclaimed terrain tiles 133 (side) and 134 (top) plus terrain tile 146 (bottom).
Sources/importer: tnt-art.md (`Tools/ImportAtlasTiles.ps1`).

Bowl, mashed potatoes, potato knish, and cooked mashed potatoes use item atlas slots
135–138. Terrain allocations are unchanged. Sources/importer: potato-dishes-art.md.

Ice (`mdsm:ice`) uses terrain tile 147 (`48,144`). Sources/importer: ice-art.md.

Cherry Blossom Leaves (`mdsm:cherry_leaves`) uses terrain tile 148 (`64,144`). Sources/importer: cherry-blossom-art.md.
