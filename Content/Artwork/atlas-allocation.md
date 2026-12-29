# MDSM Texture Atlas Allocation & Block/Item Texture Reference

Authoritative reference for both primary RGBA texture atlases (`Content/Blocks/terrain.png` `256×256` packed and `Content/Items/items.png` `273×273` gridded), how every block and item maps onto atlas tiles, all shared/reused tiles, UV cropping rules, tinting/seasonal pipelines, and non-atlas runtime textures.

Treat the current C# source and PNG files as authoritative if a discrepancy is ever discovered.

---

## 1. Atlas Specifications, Conventions & Allocation Rules

### Grid & Coordinate Math
Both primary atlases are **RGBA PNGs** containing a **16×16 grid of 16×16-pixel tiles** (`256` zero-based tiles per page, indexed `0..255` left-to-right, top-to-bottom):

- **`Content/Blocks/terrain.png` (`256×256`, packed):** `margin = 0`, `stride = 16`.
  - Inclusive pixel bounds: `(col * 16, row * 16)` to `(col * 16 + 15, row * 16 + 15)` (`TextureAtlas.Source(tile)`).
- **`Content/Items/items.png` (`273×273`, visually gridded):** `margin = 1`, `stride = 17`, framed by `1px` opaque `#4A4A52` grid lines at every `x % 17 == 0` and `y % 17 == 0` (outer border + dividers).
  - Inclusive `16×16` interior bounds: `(1 + col * 17, 1 + row * 17)` to `(16 + col * 17, 16 + row * 17)` (`TextureAtlas.ItemTileSource(tile)` / `TextureRegistries.Items`).
- `col = tile % 16` (`0..15`), `row = tile / 16` (`0..15`, integer division)
- Terrain and item atlas indices are completely independent namespaces (`terrain.png` tile `133` is TNT side; `items.png` tile `133` is Flint Dust).

### Sampling & UV Conventions (`Rendering/TextureAtlas.cs`, `ContentModel/AtlasLayout.cs`)
- **Filtering:** `SamplerState.PointClamp` (nearest-neighbor, no mipmaps, `PremultiplyAlpha=True` in `Content/Content.mgcb`).
- **UV inset:** `TextureAtlas.EdgeInset = TextureRegion.EdgeInset = 0.002f` texels, keeping full `16×16` faces edge-to-edge without border clipping or neighboring-tile bleeding.
- **16 texels per world block rule:** Never stretch a full `16×16` material tile onto a non-full block or face. Fractional faces must sample pixel-sized crops via `TextureAtlas.CroppedUv` / `MaterialCrop` / `ConstructionRegion`; faces longer than 1 block must subdivide and repeat at 16 texels/block (applies to placed blocks, inventory models, held items, dropped items, and entities such as the wooden boat).
- **Alpha handling:**
  - **Opaque:** `alpha = 255` on every pixel.
  - **Cutout:** binary `0` or `255` alpha. World rendering uses `BlockLighting.fx` (`AlphaCutoff = 0.5`); `InventoryIconAtlas` uses `AlphaTestEffect` (`ReferenceAlpha = 128`).
  - **Semi-transparent (`0 < alpha < 255`):** In `terrain.png`, tiles `18, 127, 128, 147` contain intermediate alpha pixels. **Only `Ice` (`147`) renders in the dedicated translucent chunk pass** (`AlphaCutoff < 0.25`, drawn after water). All other terrain tiles render in the main opaque/cutout chunk pass (`AlphaCutoff = 0.5`). In `items.png`, all original pre-overhaul sprites are preserved pixel-for-pixel inside transparent `16×16` interiors separated by opaque `#4A4A52` `1px` grid borders.

### Extension & Allocation Workflow
- Store source sheets, scripts, and supporting documentation in `Content/Artwork/` (never inside `Content/Blocks/` or `Content/Items/`).
- Import 16×16 tiles pixel-exactly with `Tools/ImportAtlasTiles.ps1` (do not shift existing tiles or overwrite neighboring tiles).
- Register named aliases through `TextureRegistries` before graphics loading.
- If a page fills up, additional named pages may be registered as `Content/Blocks/terrain-*.png` or `Content/Items/items-*.png`, added explicitly to `Content/Content.mgcb`, and rendered page-aware.
- **Critical test invariant:** `Testing/OvernightChecks.cs` (line 127) asserts that `Content/Blocks/terrain.png` tiles **`149..174`** remain completely transparent until allocated. Update that test's starting tile index whenever allocating tile `149` or higher.

---

## 2. Available / Vacant Atlas Slots

### `Content/Blocks/terrain.png` (`256×256`, Page `0`, handles `0..255`)
- **Occupied:** `256` tiles (`0..255` — **page full**).
- **Reclaimed slots remaining:** **`0`**.
- **Vacant / Available:** **`0` tiles** (use `Content/Blocks/terrain-2.png` below for new block textures).
- Note: **tile `118`** (`col 6, row 7`) holds retained historical battery artwork. It is unreferenced by active blocks (replaced by `121–123`) but is not currently cleared or marked vacant.

### `Content/Blocks/terrain-2.png` (`256×256`, Page `1`, handles `256..511`)
- **Registered via:** `TextureRegistries.Terrain` (`mdsm:terrain-2`, asset `Blocks/terrain-2`, `margin = 0`, `stride = 16`, `Content/Content.mgcb` explicit entry).
- **Occupied:** `48` tiles (local slots **`0..15`**, global handles **`256..271`**, original 4 ore host-rock texture variants; local slots **`16..45`**, global handles **`272..301`**, Phase 2 deep ores × 6 host rocks; local slots **`46..47`**, global handles **`302..303`**, Teleporter top and side).
- **Vacant / Available:** **`208` tiles** (global handles **`304..511`**, local slots **`48..255`**, registered as `mdsm:terrain-2/unused_48` .. `mdsm:terrain-2/unused_255`).
- All vacant tiles are blank/transparent (`RGBA(0,0,0,0)`) and guarded by `Testing/OvernightChecks.cs` and `Testing/ContentRegistrationChecks.cs`.
- Import into this page with `Tools/ImportAtlasTiles.ps1 -Atlas terrain-2 ...` using local slot indices `0..255`.

### `Content/Items/items.png` (`273×273`, Page `0`, handles `0..255`, `1px` `#4A4A52` grid, `stride = 17`)
- **Occupied:** `217` tiles (`0..85`, `87..217`).
- **Vacant / Available:** `39` tiles (`86` retired, plus `218..255`).

### `Content/Items/items-2.png` (`273×273`, Page `1`, handles `256..511`, `1px` `#4A4A52` grid, `stride = 17`)
- **Registered via:** `TextureRegistries.Items` (`mdsm:items-2`, asset `Items/items-2`, `margin = 1`, `stride = 17`, `Content/Content.mgcb` explicit entry).
- **Occupied:** `57` tiles (local slots **`0..50`**, global handles **`256..306`**: `0..5` deep ingots/alloys, `6..14` Titanium gear, `15..23` Hardened Steel gear, `24..32` Tantalum gear, `33..41` Tungsten Carbide gear, `42..50` Tantalum Hafnium Carbide gear; local slots **`51..53`**, global handles **`307..309`**: `51` Obsidian Sack, `52` Locator Glasses, `53` Fairy Dust; local slots **`54..56`**, global handles **`310..312`**: `54` Iron Nugget, `55` Diamond Nugget, `56` Tungsten Nugget).
- **Vacant / Available:** **`199` tiles** (local slots **`57..255`**, global handles **`313..511`**, registered as `mdsm:items-2/unused_57..255`). Guarded transparent by `Testing/ItemAtlasChecks.cs`.
- Import into this page with `Tools/ImportAtlasTiles.ps1 -Atlas items-2 ...` using local slot indices `0..255`.

---

## 3. Complete `Content/Blocks/terrain.png` Tile Map (`0..255`)

`Alpha` reflects actual pixels measured directly in `Content/Blocks/terrain.png`: **Opaque** (all `A=255`), **Cutout** (binary `A=0/255`), **Semi** (contains `0 < A < 255`), or **Vacant** (all `A=0`).

| Tile | Col,Row | Pixel Bounds (incl.) | Alpha | Texture Content | Used By (Blocks / Faces / Aliases / Notes) |
| ---: | :---: | :---: | :---: | :--- | :--- |
| 0 | 0,0 | `0,0`–`15,15` | Opaque | Grass top | `Grass` top. `SeasonalArtwork` tints green pixels per season. |
| 1 | 1,0 | `16,0`–`31,15` | Opaque | Grass side (dirt + green fringe) | `Grass` sides. `SeasonalArtwork` tints green fringe per season; swapped to tile `84` when `Snow` is directly above (`y+1`). |
| 2 | 2,0 | `32,0`–`47,15` | Opaque | Dirt | `Dirt` all faces; `Grass` bottom; `FarmlandDry` & `FarmlandWet` sides (cropped `0,1,16,15`) & bottom. |
| 3 | 3,0 | `48,0`–`63,15` | Opaque | Stone (layered rock) | `Stone` all faces; reused by `StoneSlab`, `DoubleStoneSlab`, `StoneStairs` (cropped 8×8 on slab/stairs). |
| 4 | 4,0 | `64,0`–`79,15` | Opaque | Wood Log side (bark) | `WoodLog` sides (rotates on placement axis). |
| 5 | 5,0 | `80,0`–`95,15` | Opaque | Wood Log top/bottom (rings) | `WoodLog` top & bottom. |
| 6 | 6,0 | `96,0`–`111,15` | Cutout | Leaves | `Leaves` all faces. `SeasonalArtwork` tints per season & fills `A<128` with opaque seasonal backing in Fast mode. Vertex-tinted white in `SnowyForest`, multi-tone crimson/orange/gold + per-leaf variation in `Autumn`, ash-grey in `NuclearWinter`. |
| 7 | 7,0 | `112,0`–`127,15` | Opaque | Wooden Planks | `WoodenPlanks` all faces; **widely reused** by `WoodenSlab`, `DoubleWoodenSlab`, `WoodenStairs`, `CraftingTable` bottom, `MetalworkingBench` bottom, `Fence` (3D posts/rails), `FenceGate` (3D frame/bars), `Sign` (3D board/post), `WaterWheel` rotating wheel (`AppendWheel`), and 3D `Boat` hull (`BoatRenderer`). |
| 8 | 8,0 | `128,0`–`143,15` | Opaque | Cobblestone | `Cobblestone` all faces; reused by `CobblestoneSlab`, `DoubleCobblestoneSlab`, `CobblestoneStairs`. |
| 9 | 9,0 | `144,0`–`159,15` | Opaque | Sand | `Sand` all faces & `FallingBlockRenderer`. |
| 10 | 10,0 | `160,0`–`175,15` | Opaque | Gravel | `Gravel` all faces & `FallingBlockRenderer`. |
| 11 | 11,0 | `176,0`–`191,15` | Opaque | Bedrock | `Bedrock` all faces. |
| 12 | 12,0 | `192,0`–`207,15` | Cutout | Tall Grass | `TallGrass` (`Cross`). `SeasonalArtwork` tints per season; withered tint in `NuclearWinter`. |
| 13 | 13,0 | `208,0`–`223,15` | Cutout | Red Flower | `RedFlower` (`Cross`). Winter/NuclearWinter tint; displays in `GlassVase`. |
| 14 | 14,0 | `224,0`–`239,15` | Cutout | Yellow Flower | `YellowFlower` (`Cross`). Winter/NuclearWinter tint; displays in `GlassVase`. |
| 15 | 15,0 | `240,0`–`255,15` | Opaque | White Wool | **Shared base tile** for all 16 dyed `Wool` colors (`WhiteWool` + color state) and all 16 `Carpet` colors (`1/16` tall, side cropped `0,15,16,1`) via `DyePalette.WoolTint`. |
| 16 | 0,1 | `0,16`–`15,31` | Opaque | Crafting Table top | `CraftingTable` top (rotates with facing). |
| 17 | 1,1 | `16,16`–`31,31` | Opaque | Crafting Table side | `CraftingTable` sides & front (bottom reuses `7`); also fallback tile for missing blocks (`RuntimeContent`). |
| 18 | 2,1 | `32,16`–`47,31` | Semi | Glass | **Shared base tile** for Clear + all 16 stained variants of `Glass`, `GlassPane`, `GlassSlab`, `DoubleGlassSlab`, `GlassStairs`, `GlassVase`, `GlassDoor`, `GlassTrapdoor`, `GlassRailing` (floor bracket reuses `116`), and retired `DecorativeGlassTile`, via `DyePalette.GlassTint`. |
| 19 | 3,1 | `48,16`–`63,31` | Opaque | Iron Ore | `IronOre` all faces. |
| 20 | 4,1 | `64,16`–`79,31` | Opaque | Coal Ore | `CoalOre` all faces. |
| 21 | 5,1 | `80,16`–`95,31` | Opaque | Diamond Ore | `DiamondOre` all faces. |
| 22 | 6,1 | `96,16`–`111,31` | Opaque | Furnace top/bottom | `Furnace` top & bottom. |
| 23 | 7,1 | `112,16`–`127,31` | Opaque | Furnace side | `Furnace` sides & back. |
| 24 | 8,1 | `128,16`–`143,31` | Opaque | Furnace front | `Furnace` front (`FrontTile`). |
| 25 | 9,1 | `144,16`–`159,31` | Opaque | Chest top/bottom | `Chest` top & bottom. |
| 26 | 10,1 | `160,16`–`175,31` | Opaque | Chest side | `Chest` sides & back. |
| 27 | 11,1 | `176,16`–`191,31` | Opaque | Chest front (with latch) | `Chest` front (`FrontTile`). |
| 28 | 12,1 | `192,16`–`207,31` | Cutout | Sapling | `Sapling` (`Cross` world block). Inventory/held icon uses `items.png` tile `28`. |
| 29 | 13,1 | `208,16`–`223,31` | Opaque | Obsidian | `Obsidian` all faces. |
| 30 | 14,1 | `224,16`–`239,31` | Opaque | Dry Farmland top | `FarmlandDry` top (`15/16` tall; sides/bottom reuse `2`). |
| 31 | 15,1 | `240,16`–`255,31` | Opaque | Wet Farmland top | `FarmlandWet` top (`15/16` tall; sides/bottom reuse `2`). |
| 32 | 0,2 | `0,32`–`15,47` | Cutout | Wheat stage 0 | `Wheat1` (`Crop`, bottom-cropped `0,12,16,4`, seated `-1/16` on farmland). |
| 33 | 1,2 | `16,32`–`31,47` | Cutout | Wheat stage 1 | `Wheat2` (`Crop`, bottom-cropped `0,10,16,6`). |
| 34 | 2,2 | `32,32`–`47,47` | Cutout | Wheat stage 2 | `Wheat3` (`Crop`, bottom-cropped `0,8,16,8`). |
| 35 | 3,2 | `48,32`–`63,47` | Cutout | Wheat stage 3 | `Wheat4` (`Crop`, bottom-cropped `0,6,16,10`). |
| 36 | 4,2 | `64,32`–`79,47` | Cutout | Wheat stage 4 | `Wheat5` (`Crop`, bottom-cropped `0,4,16,12`). |
| 37 | 5,2 | `80,32`–`95,47` | Cutout | Wheat stage 5 | `Wheat6` (`Crop`, bottom-cropped `0,2,16,14`). |
| 38 | 6,2 | `96,32`–`111,47` | Cutout | Wheat stage 6 (mature) | `Wheat7` (`Crop`, bottom-cropped `0,1,16,15`). |
| 39 | 7,2 | `112,32`–`127,47` | Opaque | Fence (legacy tile) | `Fence` `SideTile` metadata, `TextureRegistries` alias & `BlockParticles` break particles only. Actual 3D fence mesh reuses **tile `7`**. |
| 40 | 8,2 | `128,32`–`143,47` | Opaque | Fence Gate (legacy tile) | `FenceGate` `SideTile` metadata, `TextureRegistries` alias & `BlockParticles` break particles only. Actual 3D gate mesh reuses **tile `7`**. |
| 41 | 9,2 | `144,32`–`159,47` | Opaque | Wooden Door lower | `Door` lower half (`3/16` thick; edge/top/bottom cropped 3 px). Inventory/held icon uses `items.png` tile `110`. |
| 42 | 10,2 | `160,32`–`175,47` | Cutout | Wooden Door upper (windows) | `DoorUpper` upper half (`3/16` thick; edge/top/bottom cropped 3 px). |
| 43 | 11,2 | `176,32`–`191,47` | Cutout | Torch | `Torch`. Placed cuboid crops cols `7..8` × rows `6..15` (sides), `6..7` (top cap), `14..15` (bottom cap). Dropped cross uses full tile. |
| 44 | 12,2 | `192,32`–`207,47` | Opaque | Smoker top/bottom | `Smoker` top & bottom. |
| 45 | 13,2 | `208,32`–`223,47` | Opaque | Smoker side | `Smoker` sides & back. |
| 46 | 14,2 | `224,32`–`239,47` | Opaque | Smoker front | `Smoker` front (`FrontTile`). |
| 47 | 15,2 | `240,32`–`255,47` | Opaque | Blast Furnace top/bottom | `BlastFurnace` top & bottom. |
| 48 | 0,3 | `0,48`–`15,63` | Opaque | Blast Furnace side | `BlastFurnace` sides & back. |
| 49 | 1,3 | `16,48`–`31,63` | Opaque | Blast Furnace front | `BlastFurnace` front (`FrontTile`). |
| 50 | 2,3 | `32,48`–`47,63` | Opaque | Lava | `LavaSource`, `LavaFlow1..7`, `LavaFalling`, `LavaFalling1..7` (chunk mesh) and `UnderwaterView` in-lava screen overlay. |
| 51 | 3,3 | `48,48`–`63,63` | Cutout | Double Tall Grass lower | `DoubleTallGrassLower` (`Cross`). `SeasonalArtwork` seasonal tint + `NuclearWinter` tint. |
| 52 | 4,3 | `64,48`–`79,63` | Cutout | Double Tall Grass upper | `DoubleTallGrassUpper` (`Cross`). `SeasonalArtwork` seasonal tint + `NuclearWinter` tint. |
| 53 | 5,3 | `80,48`–`95,63` | Opaque | Bed head top | `BedHead` top (`6/16` high mattress elevated `3/16` above floor). Inventory/held icon uses `items.png` tile `73`. |
| 54 | 6,3 | `96,48`–`111,63` | Opaque | Bed foot top | `Bed` top. |
| 55 | 7,3 | `112,48`–`127,63` | Opaque | Bed head side | `BedHead` ±X side faces, cropped **`0,3,16,6`** (rows `3..8` only). |
| 56 | 8,3 | `128,48`–`143,63` | Opaque | Bed foot side | `Bed` ±X side faces, cropped **`0,3,16,6`**. |
| 57 | 9,3 | `144,48`–`159,63` | Opaque | Bed head end | `BedHead` outer ±Z end face, cropped **`0,3,16,6`**. |
| 58 | 10,3 | `160,48`–`175,63` | Opaque | Bed foot end | `Bed` outer ±Z end face, cropped **`0,3,16,6`**. |
| 59 | 11,3 | `176,48`–`191,63` | Opaque | Bed underside / wooden frame | `Bed` & `BedHead` underside (full `16×16`) and all 4 corner legs (cropped `0,0,3,3`). |
| 60 | 12,3 | `192,48`–`207,63` | Opaque | Mossy Cobblestone | `MossyCobblestone` all faces. |
| 61 | 13,3 | `208,48`–`223,63` | Opaque | Snow layer | `Snow` (`3/16` tall; side faces cropped `0,13,16,3`). |
| 62 | 14,3 | `224,48`–`239,63` | Cutout | Fire | `Fire` (`BlockShape.Fire` floor/wall quads) and `BurningRenderer` burning-mob flames. |
| 63 | 15,3 | `240,48`–`255,63` | Cutout | Carrots stage 0 | `Carrot1` (`Crop`, bottom-cropped `0,12,16,4`, seated `-1/16` on farmland). |
| 64 | 0,4 | `0,64`–`15,79` | Cutout | Carrots stage 1 | `Carrot2` (`Crop`, bottom-cropped `0,10,16,6`). |
| 65 | 1,4 | `16,64`–`31,79` | Cutout | Carrots stage 2 | `Carrot3` (`Crop`, bottom-cropped `0,9,16,7`). |
| 66 | 2,4 | `32,64`–`47,79` | Cutout | Carrots stage 3 | `Carrot4` (`Crop`, bottom-cropped `0,7,16,9`). |
| 67 | 3,4 | `48,64`–`63,79` | Cutout | Carrots stage 4 | `Carrot5` (`Crop`, bottom-cropped `0,6,16,10`). |
| 68 | 4,4 | `64,64`–`79,79` | Cutout | Carrots stage 5 | `Carrot6` (`Crop`, bottom-cropped `0,4,16,12`). |
| 69 | 5,4 | `80,64`–`95,79` | Cutout | Carrots stage 6 (mature) | `Carrot7` (`Crop`, bottom-cropped `0,2,16,14`). |
| 70 | 6,4 | `96,64`–`111,79` | Cutout | Potatoes stage 0 | `Potato1` (`Crop`, bottom-cropped `0,13,16,3`, seated `-1/16` on farmland). |
| 71 | 7,4 | `112,64`–`127,79` | Cutout | Potatoes stage 1 | `Potato2` (`Crop`, bottom-cropped `0,9,16,7`). |
| 72 | 8,4 | `128,64`–`143,79` | Cutout | Potatoes stage 2 | `Potato3` (`Crop`, bottom-cropped `0,8,16,8`). |
| 73 | 9,4 | `144,64`–`159,79` | Cutout | Potatoes stage 3 | `Potato4` (`Crop`, bottom-cropped `0,7,16,9`). |
| 74 | 10,4 | `160,64`–`175,79` | Cutout | Potatoes stage 4 | `Potato5` (`Crop`, bottom-cropped `0,5,16,11`). |
| 75 | 11,4 | `176,64`–`191,79` | Cutout | Potatoes stage 5 | `Potato6` (`Crop`, bottom-cropped `0,4,16,12`). |
| 76 | 12,4 | `192,64`–`207,79` | Cutout | Potatoes stage 6 (mature) | `Potato7` (`Crop`, bottom-cropped `0,2,16,14`). |
| 77 | 13,4 | `208,64`–`223,79` | Opaque | Cactus side | `Cactus` sides (`14/16` wide, cropped `1,0,14,16`). |
| 78 | 14,4 | `224,64`–`239,79` | Opaque | Cactus top | `Cactus` top (`14/16` square, cropped `1,1,14,14`). |
| 79 | 15,4 | `240,64`–`255,79` | Opaque | Cactus bottom | `Cactus` bottom (`14/16` square, cropped `1,1,14,14`). |
| 80 | 0,5 | `0,80`–`15,95` | Cutout | Dead Bush | `DeadBush` (`Cross`, rendered height `0.7` blocks). |
| 81 | 1,5 | `16,80`–`31,95` | Opaque | Sandstone side | `Sandstone` sides. |
| 82 | 2,5 | `32,80`–`47,95` | Opaque | Sandstone top | `Sandstone` top. |
| 83 | 3,5 | `48,80`–`63,95` | Opaque | Sandstone bottom | `Sandstone` bottom. |
| 84 | 4,5 | `64,80`–`79,95` | Opaque | Snowy Grass side | `Blocks.SnowyGrassTile`. Automatically substituted on `Grass` side faces when `Snow` sits directly above (`y+1`). |
| 85 | 5,5 | `80,80`–`95,95` | Cutout | Peony | `Peony` (`Cross`). Winter/NuclearWinter tint; displays in `GlassVase`. |
| 86 | 6,5 | `96,80`–`111,95` | Cutout | Violet | `Violet` (`Cross`). Winter/NuclearWinter tint; displays in `GlassVase`. |
| 87 | 7,5 | `112,80`–`127,95` | Opaque | Copper Ore | `CopperOre` all faces. |
| 88 | 8,5 | `128,80`–`143,95` | Opaque | Copper Block | `CopperBlock` all faces; also reused for `IncandescentBulb` metallic screw base (`HouseholdMeshes`). |
| 89 | 9,5 | `144,80`–`159,95` | Opaque | Clay | `Clay` all faces. |
| 90 | 10,5 | `160,80`–`175,95` | Opaque | Bricks | `BrickBlock` all faces; also reused for `BrickKiln` bottom. |
| 91 | 11,5 | `176,80`–`191,95` | Opaque | Brick Kiln side | `BrickKiln` sides & back. |
| 92 | 12,5 | `192,80`–`207,95` | Opaque | Brick Kiln top | `BrickKiln` top (bottom reuses `90`). |
| 93 | 13,5 | `208,80`–`223,95` | Opaque | Brick Kiln front | `BrickKiln` front (`FrontTile`). |
| 94 | 14,5 | `224,80`–`239,95` | Opaque | Metalworking Bench side | `MetalworkingBench` sides & front. |
| 95 | 15,5 | `240,80`–`255,95` | Opaque | Metalworking Bench top | `MetalworkingBench` top (bottom reuses `7`). |
| 96 | 0,6 | `0,96`–`15,111` | Cutout | Cornflower | `Cornflower` (`Cross`). Winter/NuclearWinter tint; displays in `GlassVase`. |
| 97 | 1,6 | `16,96`–`31,111` | Cutout | Daisy | `Daisy` (`Cross`). Winter/NuclearWinter tint; displays in `GlassVase`. |
| 98 | 2,6 | `32,96`–`47,111` | Cutout | Marigold | `Marigold` (`Cross`). Winter/NuclearWinter tint; displays in `GlassVase`. |
| 99 | 3,6 | `48,96`–`63,111` | Cutout | Sugarcane | `mdsm:sugarcane` (`Cross`). Inventory/held icon uses `items.png` tile `120`. |
| 100 | 4,6 | `64,96`–`79,111` | Opaque | Copper Wire | `CopperWire` (`BlockShape.Wire`) and `SolarPanel` terminal riser cables. Crops a 2-texel band starting at `y=4` (`(16-len)/2, 4, len, thickness`), transposed for vertical/Z runs. Inventory/held icon uses `items.png` tile `85`. |
| 101 | 5,6 | `80,96`–`95,111` | Opaque | Solar Panel top | `SolarPanel` top (`BlockShape.Solar`). Inventory/held icon uses `items.png` tile `112`. |
| 102 | 6,6 | `96,96`–`111,111` | Opaque | Solar Panel side/bottom | `SolarPanel` sides & bottom. |
| 103 | 7,6 | `112,96`–`127,111` | Opaque | Coal Generator side | `CoalGenerator` sides & back. |
| 104 | 8,6 | `128,96`–`143,111` | Opaque | Steel machine/panel top & bottom | Shared top & bottom of `CoalGenerator`, `AccessPanel`, `OutputPanel`, `PowerSwitch`. |
| 105 | 9,6 | `144,96`–`159,111` | Opaque | Coal Generator front | `CoalGenerator` front (`FrontTile`). |
| 106 | 10,6 | `160,96`–`175,111` | Opaque | Steel casing side | Shared sides of `AccessPanel`, `OutputPanel`, `PowerSwitch`, and `BatteryOutputPanel`. |
| 107 | 11,6 | `176,96`–`191,111` | Opaque | Access Panel front | `AccessPanel` front (`FrontTile`; back auto-swaps to `111`). |
| 108 | 12,6 | `192,96`–`207,111` | Opaque | Output Panel front | `OutputPanel` front (`FrontTile`; back auto-swaps to `111`). Also reused on **all 6 faces** of `mdsm:moonlight_tower_base`. |
| 109 | 13,6 | `208,96`–`223,111` | Opaque | Power Switch OFF front | `PowerSwitch` front when OFF (`!Structure.Open`; back auto-swaps to `111`). |
| 110 | 14,6 | `224,96`–`239,111` | Opaque | Power Switch ON front | `PowerSwitch` front when ON (dynamically substituted for `109` in `ChunkMeshBuilder`). |
| 111 | 15,6 | `240,96`–`255,111` | Opaque | Electrical gate back | Automatically substituted on back (`normal.Z > 0`) of `AccessPanel`, `OutputPanel`, and `PowerSwitch` (`ElectricalNetwork.IsGate`). |
| 112 | 0,7 | `0,112`–`15,127` | Opaque | Electric Furnace front | `ElectricFurnace` front (`FrontTile`). |
| 113 | 1,7 | `16,112`–`31,127` | Opaque | Electric Glass Kiln front | `ElectricGlassKiln` front (`FrontTile`). |
| 114 | 2,7 | `32,112`–`47,127` | Opaque | Electric Cooker front | `ElectricCooker` front (`FrontTile`). |
| 115 | 3,7 | `48,112`–`63,127` | Opaque | Electric machine side | Shared sides & back of `ElectricFurnace`, `ElectricGlassKiln`, `ElectricCooker`. |
| 116 | 4,7 | `64,112`–`79,127` | Opaque | Electric machine top/bottom (dark steel trim) | Shared top & bottom of `ElectricFurnace`, `ElectricGlassKiln`, `ElectricCooker`. **Also reused** for `GlassRailing` floor bracket (`GlassConstructionMeshes`) and metal housings/brackets/cages/levers of `WallLamp`, `CeilingLamp`, `ElectricLantern`, `ElectricalOutlet`, and `LightSwitch` (`HouseholdMeshes`). |
| 117 | 5,7 | `80,112`–`95,127` | Opaque | Water Wheel Axle | `mdsm:water_wheel_axle` (`BlockShape.Industrial`, centered `MaterialBox` crops; rotating wheel blades/spokes reuse `7`). |
| 118 | 6,7 | `96,112`–`111,127` | Opaque | Historical Battery artwork | Retained legacy artwork (unreferenced in active gameplay; superseded by `121–123`). |
| 119 | 7,7 | `112,112`–`127,127` | Opaque | Steel Support | `mdsm:steel_support` (`BlockShape.Industrial`, 6-box truss frame via centered `MaterialBox` crops). |
| 120 | 8,7 | `128,112`–`143,127` | Opaque | Tower Arc Lamp | `mdsm:tower_arc_lamp` (`BlockShape.Industrial`, 2-box lamp & pedestal via centered `MaterialBox` crops). |
| 121 | 9,7 | `144,112`–`159,127` | Opaque | Electrical Battery casing | `mdsm:electrical_battery` sides, top & bottom (plain case with no terminal symbols). |
| 122 | 10,7 | `160,112`–`175,127` | Opaque | Electrical Battery `+` terminal | `mdsm:electrical_battery` front (`FrontTile`). |
| 123 | 11,7 | `176,112`–`191,127` | Opaque | Electrical Battery `-` terminal | `mdsm:electrical_battery` back (`Blocks.Tile` when `normal.Z > 0`). |
| 124 | 12,7 | `192,112`–`207,127` | Opaque | Battery Output Panel utility socket | `mdsm:battery_output_panel` top & bottom. |
| 125 | 13,7 | `208,112`–`223,127` | Opaque | Battery Output Panel `+` terminal | `mdsm:battery_output_panel` front (`FrontTile`). |
| 126 | 14,7 | `224,112`–`239,127` | Opaque | Battery Output Panel `-` terminal | `mdsm:battery_output_panel` back (`Blocks.Tile` when `normal.Z > 0`; sides reuse `106`). |
| 127 | 15,7 | `240,112`–`255,127` | Semi | Neutral Concrete | **Shared base tile** for undyed + all 16 dyed `mdsm:concrete` states via `StoneMaterials.Tint` (renders as opaque cube in world). |
| 128 | 0,8 | `0,128`–`15,143` | Semi | Smooth Stone | **Shared base tile** for `mdsm:smooth_stone`, `mdsm:smooth_stone_slab`, `mdsm:double_smooth_stone_slab`, and `mdsm:smooth_stone_stairs` (renders as opaque cube/shapes). |
| 129 | 1,8 | `16,128`–`31,143` | Cutout | Brittlebush | `mdsm:brittlebush` (`Cross`). `NuclearWinter` tint. |
| 130 | 2,8 | `32,128`–`47,143` | Cutout | Desert Marigold | `mdsm:desert_marigold` (`Cross`). `NuclearWinter` tint. |
| 131 | 3,8 | `48,128`–`63,143` | Cutout | Prickly Pear (bare) | `mdsm:prickly_pear` (`Cross`) when `fruiting = false`. |
| 132 | 4,8 | `64,128`–`79,143` | Cutout | Prickly Pear (fruiting) | `mdsm:prickly_pear` (`Cross`) when `fruiting = true` (swapped dynamically by `DesertFloraContent.CrossTile`). |
| 133 | 5,8 | `80,128`–`95,143` | Opaque | TNT side | `mdsm:tnt` sides & `TntRenderer` primed TNT entity. |
| 134 | 6,8 | `96,128`–`111,143` | Opaque | TNT top | `mdsm:tnt` top & `TntRenderer` (bottom is tile `146`). |
| 135 | 7,8 | `112,128`–`127,143` | Opaque | Incandescent Bulb diffuser | `mdsm:incandescent_bulb` glass globe (dims `0.25..1.0` with power; screw base reuses `88`, leads reuse `140`). |
| 136 | 8,8 | `128,128`–`143,143` | Opaque | Wall Lamp diffuser | `mdsm:wall_lamp` glass shade (dims with power; mount/arm/hood reuse `116`, leads reuse `140`). |
| 137 | 9,8 | `144,128`–`159,143` | Opaque | Ceiling Lamp diffuser | `mdsm:ceiling_lamp` glass dome (dims with power; mount plate reuses `116`, leads reuse `140`). |
| 138 | 10,8 | `160,128`–`175,143` | Opaque | Electric Lantern diffuser | `mdsm:electric_lantern` glass core (dims with power; cap/base/4 cage bars reuse `116`, leads reuse `140`). |
| 139 | 11,8 | `176,128`–`191,143` | Opaque | Electrical Outlet front | `mdsm:electrical_outlet` front face (box sides/back reuse `116`, leads reuse `140`). Inventory/held icon uses `items.png` tile `114`. |
| 140 | 12,8 | `192,128`–`207,143` | Opaque | Household Cable | `mdsm:household_cable` and terminal cable leads on all household fixtures. Samples a 1-texel strip at `y=7` (`Rectangle(0, 7, lenPx, 1)`), transposed for vertical runs. Inventory/held icon uses `items.png` tile `113`. |
| 141 | 13,8 | `208,128`–`223,143` | Opaque | Light Switch front | `mdsm:light_switch` wallplate front (sides/back/toggle lever reuse `116`, leads reuse `140`). Inventory/held icon uses `items.png` tile `115`. |
| 142 | 14,8 | `224,128`–`239,143` | Opaque | Iron Block | `mdsm:iron_block` all faces. |
| 143 | 15,8 | `240,128`–`255,143` | Opaque | Coal Block | `mdsm:coal_block` all faces. |
| 144 | 0,9 | `0,144`–`15,159` | Opaque | Diamond Block | `mdsm:diamond_block` all faces. |
| 145 | 1,9 | `16,144`–`31,159` | Opaque | Wooden Trapdoor | `mdsm:wooden_trapdoor` (`2/16` thick, `ConstructionRegion` cropped). Inventory/held icon uses `items.png` tile `118`. |
| 146 | 2,9 | `32,144`–`47,159` | Opaque | TNT bottom | `mdsm:tnt` bottom & `TntRenderer`. |
| 147 | 3,9 | `48,144`–`63,159` | Semi | Ice | `mdsm:ice` all faces. Renders in the dedicated translucent chunk pass (drawn after water). |
| 148 | 4,9 | `64,144`–`79,159` | Cutout | Cherry Blossom Leaves | `mdsm:cherry_leaves` all faces. Per-leaf blush/pink/white vertex tint; `NuclearWinter` ash-rose tint; opaque backing `#5C2A3E` in Fast mode (`SeasonalArtwork`). |
| 149–156 | 5,9–12,9 | `80,144`–`207,159` | Mixed | Maple wood family | `149` Log Side, `150` Log Top, `151` Planks (warm honey), `152` Leaves (cutout; Fast backing `#244416`), `153` Door Lower, `154` Door Upper (cutout), `155` Trapdoor (cutout), `156` Sapling (cutout). |
| 157–164 | 13,9–4,10 | `208,144`–`79,175` | Mixed | Sycamore wood family | `157` Log Side (mottled peeling bark), `158` Log Top, `159` Planks (pale creamy), `160` Leaves (cutout; Fast backing `#365026`), `161` Door Lower, `162` Door Upper (cutout), `163` Trapdoor (cutout), `164` Sapling (cutout). |
| 165–172 | 5,10–12,10 | `80,160`–`207,175` | Mixed | Willow wood family | `165` Log Side (gnarled olive), `166` Log Top, `167` Planks (soft olive-tan), `168` Leaves (drooping strands, cutout; Fast backing `#264222`), `169` Door Lower, `170` Door Upper (cutout), `171` Trapdoor (cutout), `172` Sapling (cutout). |
| 173–179 | 13,10–3,11 | `208,160`–`63,191` | Mixed | Cherry wood family | `173` Log Side (mahogany + lenticels), `174` Log Top, `175` Planks (rosy pink-blush), `176` Door Lower, `177` Door Upper (cutout), `178` Trapdoor (cutout), `179` Sapling (cutout). Reuses `148` for leaves. |
| 180–187 | 4,11–11,11 | `64,176`–`191,191` | Mixed | Spruce wood family | `180` Log Side (flaky bark), `181` Log Top, `182` Planks (pale cool-tan), `183` Needles (cutout; Fast backing `#16302E`), `184` Door Lower, `185` Door Upper (cutout), `186` Trapdoor (cutout), `187` Sapling (cutout). |
| 188–195 | 12,11–3,12 | `192,176`–`63,207` | Mixed | Fir wood family | `188` Log Side (fissured bark), `189` Log Top, `190` Planks (warm golden-tan), `191` Needles (cutout; Fast backing `#162C1A`), `192` Door Lower, `193` Door Upper (cutout), `194` Trapdoor (cutout), `195` Sapling (cutout). |
| 196–203 | 4,12–11,12 | `64,192`–`191,207` | Mixed | Pine wood family | `196` Log Side (puzzle bark), `197` Log Top, `198` Planks (warm amber), `199` Needles (tufted, cutout; Fast backing `#2A3C18`), `200` Door Lower, `201` Door Upper (cutout), `202` Trapdoor (cutout), `203` Sapling (cutout). |
| 204–211 | 12,12–3,13 | `192,192`–`63,223` | Mixed | Larch wood family | `204` Log Side (furrowed reddish bark), `205` Log Top, `206` Planks (reddish-brown), `207` Needles (cutout; Fast backing `#30561C`, golden in Autumn), `208` Door Lower, `209` Door Upper (cutout), `210` Trapdoor (cutout), `211` Sapling (cutout). |
| 212 | 4,13 | `64,208`–`79,223` | Cutout | Grass side fringe overlay | Grayscale grass-fringe cutout extracted from tile `1` (`luminance = clamp(0.72 + maxRGB * 0.42)`), overlaid onto untinted Dirt (`2`) for biome-tinted non-snowy `Grass` sides (`Blocks.GrassSideOverlayTile`). |
| 213 | 5,13 | `80,208`–`95,223` | Cutout | Lavender | `mdsm:lavender` (`Cross` cutout, violet-purple spikes + sage stems). |
| 214 | 6,13 | `96,208`–`111,223` | Opaque | Antler Trophy | `mdsm:antler_trophy` wooden mounting plaque + ivory antler motif. |
| 215 | 7,13 | `112,208`–`127,223` | Cutout | Bearskin Rug (legacy 1×1) | Legacy 1×1 `mdsm:bearskin_rug` (`Support.Y != 0`). Multi-block uses `221–226`. |
| 216 | 8,13 | `128,208`–`143,223` | Cutout | Foxskin Rug (legacy 1×1) | Legacy 1×1 `mdsm:foxskin_rug` (`Support.Y != 0`). Multi-block uses `233–234`. |
| 217 | 9,13 | `144,208`–`159,223` | Cutout | Wolfskin Rug (legacy 1×1) | Legacy 1×1 `mdsm:wolfskin_rug` (`Support.Y != 0`). Multi-block uses `227–230`. |
| 218 | 10,13 | `160,208`–`175,223` | Cutout | Coyoteskin Rug (legacy 1×1) | Legacy 1×1 `mdsm:coyoteskin_rug` (`Support.Y != 0`). Multi-block uses `231–232`. |
| 219 | 11,13 | `176,208`–`191,223` | Opaque | Marsh Lantern Side | `mdsm:marsh_lantern` glowing chartreuse-gold bog lantern side. |
| 220 | 12,13 | `192,208`–`207,223` | Opaque | Marsh Lantern Top/Bottom | `mdsm:marsh_lantern` top/bottom cap. |
| 221–226 | 13,13–2,14 | `208,208`–`47,239` | Cutout | Bearskin Rug (`2×3` multi-block) | Unified `32×48` splayed bear hide (`221 + v*2 + u`). |
| 227–230 | 3,14–6,14 | `48,224`–`111,239` | Cutout | Wolfskin Rug (`2×2` multi-block) | Unified `32×32` splayed timber wolf hide (`227 + v*2 + u`). |
| 231–232 | 7,14–8,14 | `112,224`–`143,239` | Cutout | Coyoteskin Rug (`1×2` multi-block) | Unified `16×32` splayed coyote hide (`231 + v`). |
| 233–234 | 9,14–10,14 | `144,224`–`175,239` | Cutout | Foxskin Rug (`1×2` multi-block) | Unified `16×32` splayed desert fox hide (`233 + v`). |
| 235 | 11,14 | `176,224`–`191,239` | Cutout | Tigerskin Rug (legacy 1×1) | Legacy 1×1 `mdsm:tigerskin_rug` (`Support.Y != 0`). Multi-block uses `236–241`. |
| 236–241 | 12,14–1,15 | `192,224`–`31,255` | Cutout | Tigerskin Rug (`2×3` multi-block) | Unified `32×48` splayed striped tiger hide (`236 + v*2 + u`). |
| 242 | 2,15 | `32,240`–`47,255` | Opaque | Limestone | `Limestone` all faces (`mdsm:limestone`). |
| 243 | 3,15 | `48,240`–`63,255` | Opaque | Limestone Bricks | `LimestoneBricks`, `LimestoneBrickSlab`, `DoubleLimestoneBrickSlab`, `LimestoneBrickStairs`. |
| 244 | 4,15 | `64,240`–`79,255` | Opaque | Slate | `Slate` all faces (`mdsm:slate`). |
| 245 | 5,15 | `80,240`–`95,255` | Opaque | Slate Tiles | `SlateTiles`, `SlateTileSlab`, `DoubleSlateTileSlab`, `SlateTileStairs`. |
| 246 | 6,15 | `96,240`–`111,255` | Opaque | Granite | `Granite` all faces (`mdsm:granite`). |
| 247 | 7,15 | `112,240`–`127,255` | Opaque | Polished Granite | `PolishedGranite`, `PolishedGraniteSlab`, `DoublePolishedGraniteSlab`, `PolishedGraniteStairs`. |
| 248 | 8,15 | `128,240`–`143,255` | Opaque | Basalt | `Basalt` all faces (`mdsm:basalt`). |
| 249 | 9,15 | `144,240`–`159,255` | Opaque | Basalt Bricks | `BasaltBricks`, `BasaltBrickSlab`, `DoubleBasaltBrickSlab`, `BasaltBrickStairs`. |
| 250 | 10,15 | `160,240`–`175,255` | Opaque | Marble | `Marble` all faces (`mdsm:marble`). |
| 251 | 11,15 | `176,240`–`191,255` | Opaque | Polished Marble | `PolishedMarble`, `PolishedMarbleSlab`, `DoublePolishedMarbleSlab`, `PolishedMarbleStairs`. |
| 252 | 12,15 | `192,240`–`207,255` | Opaque | Limestone Iron Ore | Dynamic mesh-time variant (`mdsm:block/limestone_iron_ore/side`). |
| 253 | 13,15 | `208,240`–`223,255` | Opaque | Slate Iron Ore | Dynamic mesh-time variant (`mdsm:block/slate_iron_ore/side`). |
| 254 | 14,15 | `224,240`–`239,255` | Opaque | Granite Iron Ore | Dynamic mesh-time variant (`mdsm:block/granite_iron_ore/side`). |
| 255 | 15,15 | `240,240`–`255,255` | Opaque | Basalt Iron Ore | Dynamic mesh-time variant (`mdsm:block/basalt_iron_ore/side`). |

### `Content/Blocks/terrain-2.png` Tile Map (Page `1`, global `256..511`, local `0..255`)

| Global Tiles | Local Slots | Pixel Bounds (incl.) | Alpha | Texture Content | Notes |
| :---: | :---: | :---: | :---: | :--- | :--- |
| 256 | 0 | `0,0`–`15,15` | Opaque | Marble Iron Ore | `mdsm:block/marble_iron_ore/side` |
| 257 | 1 | `16,0`–`31,15` | Opaque | Limestone Coal Ore | `mdsm:block/limestone_coal_ore/side` |
| 258 | 2 | `32,0`–`47,15` | Opaque | Slate Coal Ore | `mdsm:block/slate_coal_ore/side` |
| 259 | 3 | `48,0`–`63,15` | Opaque | Granite Coal Ore | `mdsm:block/granite_coal_ore/side` |
| 260 | 4 | `64,0`–`79,15` | Opaque | Basalt Coal Ore | `mdsm:block/basalt_coal_ore/side` |
| 261 | 5 | `80,0`–`95,15` | Opaque | Marble Coal Ore | `mdsm:block/marble_coal_ore/side` |
| 262 | 6 | `96,0`–`111,15` | Opaque | Limestone Diamond Ore | `mdsm:block/limestone_diamond_ore/side` |
| 263 | 7 | `112,0`–`127,15` | Opaque | Slate Diamond Ore | `mdsm:block/slate_diamond_ore/side` |
| 264 | 8 | `128,0`–`143,15` | Opaque | Granite Diamond Ore | `mdsm:block/granite_diamond_ore/side` |
| 265 | 9 | `144,0`–`159,15` | Opaque | Basalt Diamond Ore | `mdsm:block/basalt_diamond_ore/side` |
| 266 | 10 | `160,0`–`175,15` | Opaque | Marble Diamond Ore | `mdsm:block/marble_diamond_ore/side` |
| 267 | 11 | `176,0`–`191,15` | Opaque | Limestone Copper Ore | `mdsm:block/limestone_copper_ore/side` |
| 268 | 12 | `192,0`–`207,15` | Opaque | Slate Copper Ore | `mdsm:block/slate_copper_ore/side` |
| 269 | 13 | `208,0`–`223,15` | Opaque | Granite Copper Ore | `mdsm:block/granite_copper_ore/side` |
| 270 | 14 | `224,0`–`239,15` | Opaque | Basalt Copper Ore | `mdsm:block/basalt_copper_ore/side` |
| 271 | 15 | `240,0`–`255,15` | Opaque | Marble Copper Ore | `mdsm:block/marble_copper_ore/side` |
| 272–277 | 16–21 | row 1–1 | Opaque | Titanium Ore (Stone, Limestone, Slate, Granite, Basalt, Marble) | `mdsm:block/*titanium_ore/side` |
| 278–283 | 22–27 | row 1 | Opaque | Molybdenum Ore (Stone..Marble) | `mdsm:block/*molybdenum_ore/side` |
| 284–289 | 28–33 | row 1–2 | Opaque | Tantalum Ore (Stone..Marble) | `mdsm:block/*tantalum_ore/side` |
| 290–295 | 34–39 | row 2 | Opaque | Tungsten Ore (Stone..Marble) | `mdsm:block/*tungsten_ore/side` |
| 296–301 | 40–45 | row 2 | Opaque | Hafnium Ore (Stone..Marble) | `mdsm:block/*hafnium_ore/side` |
| 302–511 | 46–255 | `224,32`–`255,255` | Vacant | *(unused / transparent)* | **210 available fresh tiles** registered as `mdsm:terrain-2/unused_46..255`. Guarded transparent by `Testing/OvernightChecks.cs`. |

---

## 4. Block → Texture Usage, Face Mapping & Reuse Architecture

Use this section before editing any `terrain.png` tile to see every downstream block, partial shape, or entity affected.

### A. Multi-Face Full Cubes & Runtime Face Overrides
Blocks whose faces do not all share `SideTile`:

| Block | Side | Top | Bottom | Front (`normal.Z < 0`) | Back (`normal.Z > 0`) / Dynamic Overrides |
| :--- | :---: | :---: | :---: | :---: | :--- |
| `Grass` | `1` *(or `2` + `212`)* | `0` | `2` | `1` | Side swaps to **`84`** when `Snow` sits at `y+1`. In biome-tinted non-snowy columns, emits untinted Dirt (`2`) + biome-tinted grayscale fringe overlay (`212`, `tintMode = 0`) sharing the top face's exact biome tint. |
| `WoodLog` | `4` | `5` | `5` | `4` | Corners & UVs rotate with placement axis (`RotateCube`). |
| `CraftingTable` | `17` | `16` | `7` | `17` | Top rotates with facing (`FrontTile=17`). |
| `Furnace` | `23` | `22` | `22` | `24` | Rotates with facing. |
| `Chest` | `26` | `25` | `25` | `27` | Rotates with facing. |
| `Smoker` | `45` | `44` | `44` | `46` | Rotates with facing. |
| `BlastFurnace` | `48` | `47` | `47` | `49` | Rotates with facing. |
| `Sandstone` | `81` | `82` | `83` | `81` | Fixed vertical orientation. |
| `BrickKiln` | `91` | `92` | `90` | `93` | Bottom reuses Bricks (`90`). |
| `MetalworkingBench` | `94` | `95` | `7` | `94` | Bottom reuses Wooden Planks (`7`). |
| `CoalGenerator` | `103` | `104` | `104` | `105` | Rotates with facing. |
| `AccessPanel` | `106` | `104` | `104` | `107` | Back auto-swaps to **`111`** (`ElectricalNetwork.IsGate`). |
| `OutputPanel` | `106` | `104` | `104` | `108` | Back auto-swaps to **`111`** (`ElectricalNetwork.IsGate`). |
| `PowerSwitch` | `106` | `104` | `104` | `109` / `110` | Front swaps `109` (OFF) ↔ **`110`** (ON); back swaps to **`111`**. |
| `ElectricFurnace` | `115` | `116` | `116` | `112` | Rotates with facing. |
| `ElectricGlassKiln` | `115` | `116` | `116` | `113` | Rotates with facing. |
| `ElectricCooker` | `115` | `116` | `116` | `114` | Rotates with facing. |
| `ElectricalBattery` | `121` | `121` | `121` | `122` (`+`) | Back auto-swaps to **`123`** (`-`, `IndustrialContent.Storage`). |
| `BatteryOutputPanel` | `106` | `124` | `124` | `125` (`+`) | Back auto-swaps to **`126`** (`-`, `IndustrialContent.Storage`). |
| `TNT` | `133` | `134` | `146` | `133` | Primed entity also uses `133/134/146` + white flash. |

### B. Shared-Tile & Vertex-Tinted Material Families
Instead of duplicating tiles per color or shape, MDSM shares neutral base tiles and applies RGB vertex tinting (packed into UV offset bits during world meshing for `BlockLighting.fx`, or vertex RGB in `InventoryIconAtlas`/held meshes):

- **Tile `7` (Wooden Planks):** `WoodenPlanks`, `WoodenSlab`, `DoubleWoodenSlab`, `WoodenStairs`, `CraftingTable` bottom, `MetalworkingBench` bottom, `Fence` (world/inventory 3D model), `FenceGate` (world/inventory 3D model), `Sign` (board & post), `WaterWheel` spinning wheel blades/spokes (`IndustrialMeshes.AppendWheel`), and 3D `Boat` hull (`BoatRenderer`).
- **Tile `3` (Stone):** `Stone`, `StoneSlab`, `DoubleStoneSlab`, `StoneStairs`.
- **Tile `8` (Cobblestone):** `Cobblestone`, `CobblestoneSlab`, `DoubleCobblestoneSlab`, `CobblestoneStairs`.
- **Tile `128` (Smooth Stone):** `SmoothStone`, `SmoothStoneSlab`, `DoubleSmoothStoneSlab`, `SmoothStoneStairs`.
- **Tile `15` (White Wool):** All 16 `Wool` blocks (`WoolTint(0)` is `Color.White`, `1..15` use `DyePalette`) and all 16 `Carpet` blocks.
- **Tile `127` (Neutral Concrete):** Undyed (`Color.White`) + all 16 dyed `mdsm:concrete` states (`StoneMaterials.Tint` delegates to `DyePalette.WoolTint`).
- **Tile `18` (Glass):** Clear + all 16 stained variants of `Glass`, `GlassPane`, `GlassSlab`, `DoubleGlassSlab`, `GlassStairs`, `GlassVase`, `GlassDoor`, `GlassTrapdoor`, `GlassRailing` (floor bracket reuses `116`), and retired `DecorativeGlassTile`. All use `DyePalette.GlassTint` (`Clear` = `Color.White`, stained = palette RGB including `White = (236,235,222)`).
- **Tile `108` (Output Panel front):** `OutputPanel` front and **all 6 faces** of `mdsm:moonlight_tower_base`.
- **Tile `116` (Dark Steel Trim):** Top/bottom of `ElectricFurnace`/`ElectricGlassKiln`/`ElectricCooker`, `GlassRailing` floor bracket, and metal housings/mounts/hoods/cage bars/levers of `WallLamp`, `CeilingLamp`, `ElectricLantern`, `ElectricalOutlet`, and `LightSwitch`.

#### `DyeColor` Order & RGB Palette (`Worlds/DyePalette.cs`)
Applies uniformly to Dyes (`items.png` `90..105`), Wool, Carpets, Concrete, and Stained Glass families:

| Index | `DyeColor` | RGB | Index | `DyeColor` | RGB |
| ---: | :--- | :--- | ---: | :--- | :--- |
| 0 | White | `(236, 235, 222)` *(Wool/Concrete = pure white)* | 8 | Light Gray | `(177, 182, 183)` |
| 1 | Orange | `(243, 142, 52)` | 9 | Cyan | `(58, 172, 170)` |
| 2 | Magenta | `(205, 80, 179)` | 10 | Purple | `(135, 78, 198)` |
| 3 | Light Blue | `(111, 183, 228)` | 11 | Blue | `(71, 99, 218)` |
| 4 | Yellow | `(247, 210, 63)` | 12 | Brown | `(145, 91, 54)` |
| 5 | Lime | `(156, 206, 58)` | 13 | Green | `(76, 146, 65)` |
| 6 | Pink | `(244, 152, 177)` | 14 | Red | `(214, 64, 61)` |
| 7 | Gray | `(104, 110, 117)` | 15 | Black | `(56, 57, 66)` |

### C. Partial-Block UV Cropping & Geometry Rules
Keep important pixel detail inside the cropped regions listed below when redesigning tiles:

- **Slabs & Stairs** (`Wooden`, `Cobblestone`, `Stone`, `SmoothStone`, `Glass`): Meshed as 2×2×2 sub-voxels (`0.5` block octants), sampling matching `8×8` pixel quadrants of the base tile (`ChunkMeshBuilder.AppendBuilding` / `ProcessedGlassMeshes.AppendGlassMask`).
- **Farmland (`30`, `31`, sides/bottom `2`):** `15/16` tall. Top uses full `16×16` tile `30`/`31`; sides crop tile `2` to `(0, 1, 16, 15)`.
- **Snow layer (`61`):** `3/16` tall. Side faces crop `(0, 13, 16, 3)` (bottom 3 rows).
- **Carpet (`15`):** `1/16` tall. Side faces crop `(0, 15, 16, 1)` (bottom 1 row).
- **Bed (`53–59`):** Mattress sits at `Y = 3/16..9/16`. Top (`53`/`54`) and underside (`59`) use full `16×16`; side/end faces (`55–58`) crop **`(0, 3, 16, 6)`** (rows `3..8` only); 4 corner legs (`3×3×3` px) crop tile `59` at **`(0, 0, 3, 3)`**.
- **Torch (`43`):** Placed stick is `2×10×2` px. Sides crop cols `7..8` × rows `6..15`; top cap crops `(7, 6, 2, 2)`; bottom cap crops `(7, 14, 2, 2)`.
- **Cactus (`77–79`):** `14/16` wide. Sides crop tile `77` to `(1, 0, 14, 16)`; top/bottom crop `78`/`79` to `(1, 1, 14, 14)`.
- **Wooden Door (`41`, `42`):** `3/16` thick. Broad faces use full `16×16`; thin edges crop `3×16` at left/right edge; top/bottom crop `16×3` at top/bottom edge (transposed per axis).
- **Glass Pane (`18`):** `2/16` thick. Thin caps crop `2×16` at `x=0` or `x=14`; top/bottom crop `length×2` at `y=0` or `y=14`.
- **Glass Door / Glass Trapdoor / Wooden Trapdoor / Glass Railing (`18`, `145`, bracket `116`):** `2/16` thick (railing `1/16` thick). Edge-aligned crops via `ConstructionRegion` (edge thickness `<= 3` px snaps to tile borders `0` or `16-size`). Glass Door item subdivides its 2-block height into two 1-block panels.
- **Sign (`7`):** Board (`16×8×2` px) and post (`2×8×2` px) sample `(0, 0, w, h)` from tile `7`. Sign lettering renders separately from `Content/UI/text.png` (`5×7` glyph crops).
- **Fence & Gate (`7`):** Posts/rails/bars are unioned (`AppendWoodModel`) and cropped from tile `7` at exact 16 texels/block. Tiles `39`/`40` remain metadata & break-particle sources only.
- **Copper Wire (`100`) & Solar Panel risers:** Crops a 2-texel band starting at **`y = 4`** (`Rectangle((16 - len) / 2, 4, len, thickness)`), transposed for vertical/Z runs.
- **Household Cable (`140`) & fixture leads:** Crops a 1-texel tall horizontal strip at **`y = 7`** (`Rectangle(0, 7, lenPx, 1)`), transposed for vertical runs.
- **Household Fixtures (`135–141`):** Multi-box assemblies (`HouseholdMeshes`) mixing diffuser/front tile (`135–141`), cable leads (`140`), screw base (`88` on Bulb), and dark steel trim (`116` on all others). Diffuser boxes dim brightness `0.25..1.0` based on delivered watts.
- **Industrial Partial Blocks (`117`, `119`, `120`):** `MaterialBox` crops centered sub-regions `((16-pw)/2, (16-ph)/2, pw, ph)`. `WaterWheel` spinning wheel blades/spokes repeat/crop tile `7`.
- **Crops (`32–38`, `63–69`, `70–76`):** Rendered as four `#`-aligned planes seated `-1/16` block flush onto farmland tops, cropped from the bottom edge to exact visual heights (`Blocks.CropVisualPixels`):

| Crop | Stage 0 | Stage 1 | Stage 2 | Stage 3 | Stage 4 | Stage 5 | Stage 6 (Mature) |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| **Wheat (`32–38`)** | 4 px | 6 px | 8 px | 10 px | 12 px | 14 px | 15 px |
| **Carrots (`63–69`)** | 4 px | 6 px | 7 px | 9 px | 10 px | 12 px | 14 px |
| **Potatoes (`70–76`)** | 3 px | 7 px | 8 px | 9 px | 11 px | 12 px | 14 px |

### D. Seasonal Recoloring, Fast Graphics Backing & Biome/Weather Tinting
- **`SeasonalArtwork.cs` (CPU atlas variants):** Generates seasonal copies of `terrain.png` recoloring green pixels (`G > R && G > B`) on tiles **`0, 1, 6, 12, 51, 52`** for `Spring`, `Autumn`, and `Winter` (`Summer` uses raw `terrain.png`).
- **Fast Graphics opaque leaf backing:** When `FancyGraphics = false`, `SeasonalArtwork` fills transparent (`A < 128`) pixels with solid seasonal backing on **tile `6`** (`#0E2204` Summer, `#16240F` Spring, `#261408` Autumn, `#261C12` Winter) and rose backing (`#5C2A3E`) on **tile `148`** (`CherryLeaves`).
- **Per-block / per-biome vertex tinting (`ChunkMeshBuilder`):**
  - `Leaves` (`6`) in `SnowyForest` → frosty white recolor `(248, 250, 255)`.
  - `Leaves` (`6`) in `Autumn` (non-snowy) → macro + detail noise across crimson `(204,44,34)`, burnt orange `(234,114,32)`, and gold `(244,198,52)` plus per-block hash hue/brightness offsets (`±13%` / `±12%`).
  - `CherryLeaves` (`148`) → per-leaf hash blush `(255,218,232)` / sakura `(255,236,244)` / white `(255,252,255)`.
  - `Flower` blocks (`13, 14, 85, 86, 96, 97, 98`) in `Winter` → cool frost tint `(168, 186, 216)`.
  - `NuclearWinter` → withered muted tints on `Leaves` (`(116,112,104)` / snowy `(142,144,140)`), `CherryLeaves` `(138,126,128)`, Flowers/Desert Marigold/Brittlebush `(124,120,112)`, and Tall Grass/Double Tall Grass/Sapling `(110,110,100)`.
- **Dynamic state tile swaps:** `Grass` side `1 ↔ 84` (snow above), `PowerSwitch` front `109 ↔ 110` (ON/OFF), `PricklyPear` `131 ↔ 132` (bare/fruiting).

### E. Non-Block Entity, Particle & Overlay Reuse of `terrain.png`
- **`BoatRenderer`:** Wooden boat 5-panel hull reuses **tile `7`** (Wooden Planks), subdivided/cropped at 16 texels/block.
- **`FallingBlockRenderer`:** Falling Sand & Gravel entities reuse **tiles `9` & `10`**.
- **`TntRenderer`:** Primed TNT entity reuses **tiles `133` (side), `134` (top), `146` (bottom)** plus a solid white flash overlay.
- **`BurningRenderer`:** Burning mob flames reuse **tile `62`** (Fire).
- **`UnderwaterView`:** In-lava screen overlay samples **tile `50`** (Lava).
- **`BlockParticles` / `ParticleRenderer`:** Block-break chips sample random `2×2` texel patches from `Blocks.Tile(block, Vector3.Up)` (so `Fence`/`Gate` break particles still come from tiles `39`/`40`).

---

## 5. Complete `Content/Items/items.png` Tile Map (`0..255`)

### How Inventory & Held Items Choose Their Texture
1. **`Items.IsSprite(item)` (`Sprite >= 0`):** Renders the 2D sprite from `items.png` (alpha-cropped to tight non-transparent bounds in `InventoryIconAtlas`) and builds a `1/16`-thick extruded 3D handheld mesh in `HeldSpriteMeshes`.
2. **Placeable `BlockShape.Cross` blocks without an `items.png` sprite:** `TallGrass`, `RedFlower`, `YellowFlower`, `Peony`, `Violet`, `Cornflower`, `Daisy`, `Marigold`, `DeadBush`, `Brittlebush`, `DesertMarigold`, and `PricklyPear` sample their `terrain.png` `SideTile` directly as 2D inventory sprites and extruded held meshes.
3. **All other placeable blocks without a sprite override:** Pre-baked into `32×32` isometric 3D icons inside `InventoryIconAtlas` (rendered from `terrain.png` using `ChunkMeshBuilder.AppendInventoryItem`).
4. **Blocks with explicit `items.png` sprite overrides:**
   - `Sapling` → `28` | `Bed` → `73` | `CopperWire` → `85` | `Door` → `110` | `Sign` → `111` | `SolarPanel` → `112`
   - `HouseholdCable` → `113` | `ElectricalOutlet` → `114` | `LightSwitch` → `115`
   - `GlassDoor` (clear + 16 dye colors) → `116` (tinted via `PortableBlockSprites.Tint`)
   - `GlassTrapdoor` (clear + 16 dye colors) → `117` (tinted via `PortableBlockSprites.Tint`)
   - `WoodenTrapdoor` → `118` | `Sugarcane` → `120`

`Alpha` reflects actual `16×16` interior pixels in `Content/Items/items.png` (excluding `#4A4A52` grid lines): **Cutout** (binary `0/255`), **Semi** (contains `0 < A < 255`), or **Vacant** (all `A=0`). No tile interior is fully opaque.

| Tile | Col,Row | Pixel Bounds (incl.) | Alpha | Item Name / Key | Notes / Usage |
| ---: | :---: | :---: | :---: | :--- | :--- |
| 0 | 0,0 | `1,1`–`16,16` | Cutout | Raw Porkchop | Food (2 HP, stack 1) |
| 1 | 1,0 | `18,1`–`33,16` | Cutout | Leather | Material |
| 2 | 2,0 | `35,1`–`50,16` | Cutout | Feather | Material |
| 3 | 3,0 | `52,1`–`67,16` | Cutout | Iron Ingot | Material |
| 4 | 4,0 | `69,1`–`84,16` | Cutout | Coal | Fuel / material |
| 5 | 5,0 | `86,1`–`101,16` | Cutout | Flint | Material |
| 6 | 6,0 | `103,1`–`118,16` | Cutout | Diamond | Material |
| 7 | 7,0 | `120,1`–`135,16` | Semi | Stick | Material |
| 8 | 8,0 | `137,1`–`152,16` | Semi | Arrow | Ammo |
| 9 | 9,0 | `154,1`–`169,16` | Cutout | String | Material |
| 10 | 10,0 | `171,1`–`186,16` | Cutout | Charcoal | Fuel / gunpowder ingredient |
| 11 | 11,0 | `188,1`–`203,16` | Semi | Wooden Pickaxe | Tool (dur 59) |
| 12 | 12,0 | `205,1`–`220,16` | Semi | Wooden Axe | Tool (dur 59) |
| 13 | 13,0 | `222,1`–`237,16` | Semi | Wooden Sword | Tool (dur 59) |
| 14 | 14,0 | `239,1`–`254,16` | Semi | Wooden Shovel | Tool (dur 59) |
| 15 | 15,0 | `256,1`–`271,16` | Semi | Stone Pickaxe | Tool (dur 131) |
| 16 | 0,1 | `1,18`–`16,33` | Semi | Stone Axe | Tool (dur 131) |
| 17 | 1,1 | `18,18`–`33,33` | Semi | Stone Sword | Tool (dur 131) |
| 18 | 2,1 | `35,18`–`50,33` | Semi | Stone Shovel | Tool (dur 131) |
| 19 | 3,1 | `52,18`–`67,33` | Semi | Iron Pickaxe | Tool (dur 250) |
| 20 | 4,1 | `69,18`–`84,33` | Semi | Iron Axe | Tool (dur 250) |
| 21 | 5,1 | `86,18`–`101,33` | Semi | Iron Sword | Tool (dur 250) |
| 22 | 6,1 | `103,18`–`118,33` | Semi | Iron Shovel | Tool (dur 250) |
| 23 | 7,1 | `120,18`–`135,33` | Semi | Diamond Pickaxe | Tool (dur 1561) |
| 24 | 8,1 | `137,18`–`152,33` | Semi | Diamond Axe | Tool (dur 1561) |
| 25 | 9,1 | `154,18`–`169,33` | Semi | Diamond Sword | Tool (dur 1561) |
| 26 | 10,1 | `171,18`–`186,33` | Semi | Diamond Shovel | Tool (dur 1561) |
| 27 | 11,1 | `188,18`–`203,33` | Semi | Bow | Tool (dur 384). **Also rendered in 3D on Skeleton mobs** (`PassiveMobModels`). |
| 28 | 12,1 | `205,18`–`220,33` | Semi | Sapling (item icon) | Block-item sprite override for `BlockType.Sapling` (world block uses `terrain.png` `28`). |
| 29 | 13,1 | `222,18`–`237,33` | Cutout | Apple | Food (4 HP) |
| 30 | 14,1 | `239,18`–`254,33` | Semi | Shears | Tool (dur 238) |
| 31 | 15,1 | `256,18`–`271,33` | Cutout | Cooked Porkchop | Food (8 HP, stack 1) |
| 32 | 0,2 | `1,35`–`16,50` | Cutout | Wheat Seeds | Farming seed |
| 33 | 1,2 | `18,35`–`33,50` | Cutout | Wheat | Crop harvest |
| 34 | 2,2 | `35,35`–`50,50` | Semi | Bread | Food (5 HP) |
| 35 | 3,2 | `52,35`–`67,50` | Semi | Rotten Flesh | Mob drop |
| 36 | 4,2 | `69,35`–`84,50` | Semi | Bone | Mob drop |
| 37 | 5,2 | `86,35`–`101,50` | Semi | Bucket | Empty container |
| 38 | 6,2 | `103,35`–`118,50` | Semi | Water Bucket | Fluid container (stack 1) |
| 39 | 7,2 | `120,35`–`135,50` | Semi | Lava Bucket | Fluid container (stack 1) |
| 40 | 8,2 | `137,35`–`152,50` | Semi | Wooden Hoe | Tool (dur 59) |
| 41 | 9,2 | `154,35`–`169,50` | Semi | Stone Hoe | Tool (dur 131) |
| 42 | 10,2 | `171,35`–`186,50` | Semi | Iron Hoe | Tool (dur 250) |
| 43 | 11,2 | `188,35`–`203,50` | Semi | Diamond Hoe | Tool (dur 1561) |
| 44 | 12,2 | `205,35`–`220,50` | Semi | Obsidian Hoe | Tool (dur 10000, lava-resistant) |
| 45 | 13,2 | `222,35`–`237,50` | Semi | Obsidian Pickaxe | Tool (dur 10000, lava-resistant) |
| 46 | 14,2 | `239,35`–`254,50` | Semi | Obsidian Axe | Tool (dur 10000, lava-resistant) |
| 47 | 15,2 | `256,35`–`271,50` | Semi | Obsidian Sword | Tool (dur 10000, lava-resistant) |
| 48 | 0,3 | `1,52`–`16,67` | Semi | Obsidian Shovel | Tool (dur 10000, lava-resistant) |
| 49 | 1,3 | `18,52`–`33,67` | Semi | Leather Helmet | Armor (1 pt, dur 55) |
| 50 | 2,3 | `35,52`–`50,67` | Semi | Leather Chestplate | Armor (2 pts, dur 80) |
| 51 | 3,3 | `52,52`–`67,67` | Semi | Leather Leggings | Armor (2 pts, dur 75) |
| 52 | 4,3 | `69,52`–`84,67` | Semi | Leather Boots | Armor (1 pt, dur 50) |
| 53 | 5,3 | `86,52`–`101,67` | Semi | Wood Helmet | Armor (1 pt, dur 80) |
| 54 | 6,3 | `103,52`–`118,67` | Semi | Wood Chestplate | Armor (3 pts, dur 120) |
| 55 | 7,3 | `120,52`–`135,67` | Semi | Wood Leggings | Armor (3 pts, dur 110) |
| 56 | 8,3 | `137,52`–`152,67` | Semi | Wood Boots | Armor (1 pt, dur 75) |
| 57 | 9,3 | `154,52`–`169,67` | Semi | Stone Helmet | Armor (2 pts, dur 150) |
| 58 | 10,3 | `171,52`–`186,67` | Semi | Stone Chestplate | Armor (4 pts, dur 220) |
| 59 | 11,3 | `188,52`–`203,67` | Semi | Stone Leggings | Armor (3 pts, dur 200) |
| 60 | 12,3 | `205,52`–`220,67` | Semi | Stone Boots | Armor (2 pts, dur 140) |
| 61 | 13,3 | `222,52`–`237,67` | Semi | Iron Helmet | Armor (2 pts, dur 180) |
| 62 | 14,3 | `239,52`–`254,67` | Semi | Iron Chestplate | Armor (6 pts, dur 250) |
| 63 | 15,3 | `256,52`–`271,67` | Semi | Iron Leggings | Armor (5 pts, dur 225) |
| 64 | 0,4 | `1,69`–`16,84` | Semi | Iron Boots | Armor (2 pts, dur 165) |
| 65 | 1,4 | `18,69`–`33,84` | Semi | Diamond Helmet | Armor (3 pts, dur 380) |
| 66 | 2,4 | `35,69`–`50,84` | Semi | Diamond Chestplate | Armor (8 pts, dur 550) |
| 67 | 3,4 | `52,69`–`67,84` | Semi | Diamond Leggings | Armor (6 pts, dur 500) |
| 68 | 4,4 | `69,69`–`84,84` | Semi | Diamond Boots | Armor (3 pts, dur 350) |
| 69 | 5,4 | `86,69`–`101,84` | Semi | Obsidian Helmet | Armor (4 pts, dur 2800, lava-resistant) |
| 70 | 6,4 | `103,69`–`118,84` | Semi | Obsidian Chestplate | Armor (10 pts, dur 4000, lava-resistant) |
| 71 | 7,4 | `120,69`–`135,84` | Semi | Obsidian Leggings | Armor (8 pts, dur 3600, lava-resistant) |
| 72 | 8,4 | `137,69`–`152,84` | Semi | Obsidian Boots | Armor (4 pts, dur 2500, lava-resistant) |
| 73 | 9,4 | `154,69`–`169,84` | Semi | Bed (item icon) | Block-item sprite override for `BlockType.Bed` (stack 1). |
| 74 | 10,4 | `171,69`–`186,84` | Cutout | Egg | Ingredient / throwable |
| 75 | 11,4 | `188,69`–`203,84` | Cutout | Carrot | Food (3 HP) / crop |
| 76 | 12,4 | `205,69`–`220,84` | Cutout | Potato | Food (1 HP) / crop |
| 77 | 13,4 | `222,69`–`237,84` | Cutout | Baked Potato | Food (5 HP) |
| 78 | 14,4 | `239,69`–`254,84` | Cutout | Flint and Steel | Tool (dur 64) |
| 79 | 15,4 | `256,69`–`271,84` | Cutout | Snowball | Throwable (stack 16) |
| 80 | 0,5 | `1,86`–`16,101` | Cutout | Lead | Mob leash item |
| 81 | 1,5 | `18,86`–`33,101` | Semi | Running Boots | Mobility armor (Iron Boots stats) |
| 82 | 2,5 | `35,86`–`50,101` | Cutout | Copper Ingot | Material |
| 83 | 3,5 | `52,86`–`67,101` | Cutout | Clay Ball | Material |
| 84 | 4,5 | `69,86`–`84,101` | Cutout | Brick | Material |
| 85 | 5,5 | `86,86`–`101,101` | Cutout | Copper Wire | Block-item sprite override for `BlockType.CopperWire` (canonical item ID `339`). |
| 86 | 6,5 | `103,86`–`118,101` | Vacant | *(VACANT / RETIRED)* | Item ID `340` retired. Explicitly available for new artwork (`Inventories/Items.cs`). |
| 87 | 7,5 | `120,86`–`135,101` | Cutout | Mortar and Pestle | Crafting tool (stack 1) |
| 88 | 8,5 | `137,86`–`152,101` | Cutout | Unfired Clay Pot | Ceramic ingredient |
| 89 | 9,5 | `154,86`–`169,101` | Cutout | Ceramic Pot | Container (returned by Vegetable Stew) |
| 90 | 10,5 | `171,86`–`186,101` | Cutout | White Dye | `DyeColor.White` (0) |
| 91 | 11,5 | `188,86`–`203,101` | Cutout | Orange Dye | `DyeColor.Orange` (1) |
| 92 | 12,5 | `205,86`–`220,101` | Cutout | Magenta Dye | `DyeColor.Magenta` (2) |
| 93 | 13,5 | `222,86`–`237,101` | Cutout | Light Blue Dye | `DyeColor.LightBlue` (3) |
| 94 | 14,5 | `239,86`–`254,101` | Cutout | Yellow Dye | `DyeColor.Yellow` (4) |
| 95 | 15,5 | `256,86`–`271,101` | Cutout | Lime Dye | `DyeColor.Lime` (5) |
| 96 | 0,6 | `1,103`–`16,118` | Cutout | Pink Dye | `DyeColor.Pink` (6) |
| 97 | 1,6 | `18,103`–`33,118` | Cutout | Gray Dye | `DyeColor.Gray` (7) |
| 98 | 2,6 | `35,103`–`50,118` | Cutout | Light Gray Dye | `DyeColor.LightGray` (8) |
| 99 | 3,6 | `52,103`–`67,118` | Cutout | Cyan Dye | `DyeColor.Cyan` (9) |
| 100 | 4,6 | `69,103`–`84,118` | Cutout | Purple Dye | `DyeColor.Purple` (10) |
| 101 | 5,6 | `86,103`–`101,118` | Cutout | Blue Dye | `DyeColor.Blue` (11) |
| 102 | 6,6 | `103,103`–`118,118` | Cutout | Brown Dye | `DyeColor.Brown` (12) |
| 103 | 7,6 | `120,103`–`135,118` | Cutout | Green Dye | `DyeColor.Green` (13) |
| 104 | 8,6 | `137,103`–`152,118` | Cutout | Red Dye | `DyeColor.Red` (14) |
| 105 | 9,6 | `154,103`–`169,118` | Cutout | Black Dye | `DyeColor.Black` (15) |
| 106 | 10,6 | `171,103`–`186,118` | Semi | Roasted Carrot | Food (4 HP, stack 1) |
| 107 | 11,6 | `188,103`–`203,118` | Semi | Fried Egg | Food (4 HP, stack 1) |
| 108 | 12,6 | `205,103`–`220,118` | Semi | Vegetable Stew | Food (8 HP, stack 1, returns Ceramic Pot) |
| 109 | 13,6 | `222,103`–`237,118` | Semi | Glass Cutter | `mdsm:glass_cutter` (Tool dur 256) |
| 110 | 14,6 | `239,103`–`254,118` | Semi | Wooden Door (item icon) | `PortableBlockSprites` override for `BlockType.Door`. |
| 111 | 15,6 | `256,103`–`271,118` | Semi | Sign (item icon) | `PortableBlockSprites` override for `BlockType.Sign`. |
| 112 | 0,7 | `1,120`–`16,135` | Semi | Solar Panel (item icon) | `PortableBlockSprites` override for `BlockType.SolarPanel`. |
| 113 | 1,7 | `18,120`–`33,135` | Semi | Household Cable (item icon) | `PortableBlockSprites` override for `HouseholdElectrical.Cable`. |
| 114 | 2,7 | `35,120`–`50,135` | Semi | Electrical Outlet (item icon) | `PortableBlockSprites` override for `HouseholdElectrical.Outlet`. |
| 115 | 3,7 | `52,120`–`67,135` | Semi | Light Switch (item icon) | `PortableBlockSprites` override for `HouseholdElectrical.LightSwitch`. |
| 116 | 4,7 | `69,120`–`84,135` | Semi | Glass Door (item icon) | Shared `PortableBlockSprites` override for Clear + all 16 stained `mdsm:glass_door` items (tinted). |
| 117 | 5,7 | `86,120`–`101,135` | Semi | Glass Trapdoor (item icon) | Shared `PortableBlockSprites` override for Clear + all 16 stained `mdsm:glass_trapdoor` items (tinted). |
| 118 | 6,7 | `103,120`–`118,135` | Semi | Wooden Trapdoor (item icon) | `WoodenTrapdoors` override for `mdsm:wooden_trapdoor`. |
| 119 | 7,7 | `120,120`–`135,135` | Cutout | Steel Ingot | `mdsm:steel_ingot` (Industrial material) |
| 120 | 8,7 | `137,120`–`152,135` | Semi | Sugarcane (item icon) | `mdsm:sugarcane` override (world block uses `terrain.png` `99`). |
| 121 | 9,7 | `154,120`–`169,135` | Semi | Sugar | `mdsm:sugar` |
| 122 | 10,7 | `171,120`–`186,135` | Semi | Milk Bucket | `mdsm:milk_bucket` (4 HP, stack 1, returns Bucket) |
| 123 | 11,7 | `188,120`–`203,135` | Semi | Butter | `mdsm:butter` |
| 124 | 12,7 | `205,120`–`220,135` | Semi | Scottish Shortbread | `mdsm:scottish_shortbread` (8 HP, stack 1) |
| 125 | 13,7 | `222,120`–`237,135` | Semi | Raw Beef | `mdsm:raw_beef` (2 HP, stack 1) |
| 126 | 14,7 | `239,120`–`254,135` | Semi | Steak | `mdsm:steak` (8 HP, stack 1) |
| 127 | 15,7 | `256,120`–`271,135` | Semi | Raw Chicken | `mdsm:raw_chicken` (2 HP, stack 1) |
| 128 | 0,8 | `1,137`–`16,152` | Semi | Cooked Chicken | `mdsm:cooked_chicken` (6 HP, stack 1) |
| 129 | 1,8 | `18,137`–`33,152` | Semi | Raw Mutton | `mdsm:raw_mutton` (2 HP, stack 1) |
| 130 | 2,8 | `35,137`–`50,152` | Semi | Cooked Mutton | `mdsm:cooked_mutton` (6 HP, stack 1) |
| 131 | 3,8 | `52,137`–`67,152` | Cutout | Tuna (Prickly Pear fruit) | `mdsm:tuna` (3 HP, harvested from fruiting Prickly Pear) |
| 132 | 4,8 | `69,137`–`84,152` | Cutout | Wooden Boat | `mdsm:wooden_boat` (stack 1; 3D boat reuses `terrain.png` `7`) |
| 133 | 5,8 | `86,137`–`101,152` | Cutout | Flint Dust | `mdsm:flint_dust` (ingredient) |
| 134 | 6,8 | `103,137`–`118,152` | Cutout | Gunpowder | `mdsm:gunpowder` (TNT ingredient) |
| 135 | 7,8 | `120,137`–`135,152` | Cutout | Bowl | `mdsm:bowl` (container) |
| 136 | 8,8 | `137,137`–`152,152` | Cutout | Mashed Potatoes | `mdsm:mashed_potatoes` (raw dish) |
| 137 | 9,8 | `154,137`–`169,152` | Cutout | Potato Knish | `mdsm:potato_knish` (7 HP, stack 1) |
| 138 | 10,8 | `171,137`–`186,152` | Cutout | Cooked Mashed Potatoes | `mdsm:cooked_mashed_potatoes` (6 HP, stack 1, returns Bowl) |
| 139–142 | 11,8–14,8 | `188,137`–`254,152` | Cutout | Maple items | `139` Door, `140` Trapdoor, `141` Sign, `142` Sapling |
| 143–146 | 15,8–2,9 | `256,137`–`50,169` | Cutout | Sycamore items | `143` Door, `144` Trapdoor, `145` Sign, `146` Sapling |
| 147–150 | 3,9–6,9 | `52,154`–`118,169` | Cutout | Willow items | `147` Door, `148` Trapdoor, `149` Sign, `150` Sapling |
| 151–154 | 7,9–10,9 | `120,154`–`186,169` | Cutout | Cherry items | `151` Door, `152` Trapdoor, `153` Sign, `154` Sapling |
| 155–158 | 11,9–14,9 | `188,154`–`254,169` | Cutout | Spruce items | `155` Door, `156` Trapdoor, `157` Sign, `158` Sapling |
| 159–162 | 15,9–2,10 | `256,154`–`50,186` | Cutout | Fir items | `159` Door, `160` Trapdoor, `161` Sign, `162` Sapling |
| 163–166 | 3,10–6,10 | `52,171`–`118,186` | Cutout | Pine items | `163` Door, `164` Trapdoor, `165` Sign, `166` Sapling |
| 167–170 | 7,10–10,10 | `120,171`–`186,186` | Cutout | Larch items | `167` Door, `168` Trapdoor, `169` Sign, `170` Sapling |
| 171–178 | 11,10–2,11 | `188,171`–`50,203` | Cutout | Wildlife meats | `171` Raw Venison, `172` Cooked Venison, `173` Raw Bear Meat, `174` Cooked Bear Steak, `175` Raw Chevon, `176` Cooked Chevon, `177` Raw Frog Legs, `178` Cooked Frog Legs |
| 179–187 | 3,11–11,11 | `52,188`–`203,203` | Cutout | Wildlife drops & materials | `179` Deer Antler, `180` Bone Meal, `181` Bear Pelt, `182` Goat Horn, `183` Fox Pelt, `184` Copper Nugget, `185` Marsh Slime, `186` Wolf Pelt, `187` Coyote Pelt |
| 188–190 | 12,11–14,11 | `205,188`–`254,203` | Cutout | Wildlife gear | `188` Fur-Lined Boots, `189` Fur-Lined Coat, `190` Desert Boots |
| 191–194 | 15,11–2,12 | `256,188`–`50,220` | Cutout | Utility & decor | `191` Lavender, `192` Paper, `193` Nametag, `194` Antler Trophy |
| 195–198 | 3,12–6,12 | `52,205`–`118,220` | Cutout | Pelt rug sprites | `195` Bearskin Rug, `196` Foxskin Rug, `197` Wolfskin Rug, `198` Coyoteskin Rug |
| 199–201 | 7,12–9,12 | `120,205`–`169,220` | Cutout | Tiger drops & rug | `199` Tiger Pelt, `200` Tigerskin Rug, `201` Tiger Fang |
| 202–210 | 10,12–2,13 | `171,205`–`50,237` | Cutout | Rabbit, Pheasant & Turkey | `202` Raw Rabbit, `203` Cooked Rabbit, `204` Rabbit Pelt, `205` Raw Pheasant, `206` Cooked Pheasant, `207` Pheasant Feather, `208` Raw Turkey, `209` Roast Turkey, `210` Turkey Feather |
| 211–217 | 3,13–9,13 | `52,222`–`169,237` | Cutout | Bird feathers | `211` Songbird, `212` Crimson, `213` Blue Jay, `214` Golden, `215` Black, `216` Raven, `217` Owl |
| 218–255 | 10,13–15,15 | `171,222`–`271,271` | Vacant | *(unused / transparent)* | **38 available fresh item slots.** |

---

## 6. Non-Atlas Runtime Textures & Supporting Artwork Sources

### Standalone Runtime Textures (`Content/Content.mgcb`)
| Asset Path | Dimensions | Purpose / Consumer |
| :--- | :---: | :--- |
| `Content/Blocks/water.png` | `16×16` | Animated/shaded water surface (`WaterRenderer` / `WaterSurface.fx`) and underwater overlay (`UnderwaterView`). |
| `Content/Blocks/destroy_stages.png` | `160×16` | Ten horizontal `16×16` mining crack frames (`MiningCracks.fx`). |
| `Content/UI/text.png` | `256×256` | Bitmap UI font and 3D `Sign` lettering (`5×7` glyph crops via `PixelFont.SignTile`). |
| `Content/UI/creative-tabs.png` | `32×16` | Two `16×16` Creative inventory tab icons (backpack & search). |
| `Content/Mobs/pig.png` | `64×64` | Box UV sheet paired with `Content/Models/Mobs/pig.bbmodel`. |
| `Content/Mobs/cow.png` | `64×64` | Box UV sheet paired with `Content/Models/Mobs/cow.bbmodel`. |
| `Content/Mobs/sheep.png` | `64×64` | Box UV sheet paired with `Content/Models/Mobs/sheep.bbmodel`. |
| `Content/Mobs/chicken.png` | `64×64` | Box UV sheet paired with `Content/Models/Mobs/chicken.bbmodel`. |
| `Content/Mobs/zombie.png` | `64×64` | Box UV sheet paired with `Content/Models/Mobs/zombie.bbmodel`. |
| `Content/Mobs/skeleton.png` | `64×64` | Box UV sheet paired with `Content/Models/Mobs/skeleton.bbmodel` (also holds `items.png` Bow `27`). |
| `Content/Mobs/spider.png` | `64×64` | Box UV sheet paired with `Content/Models/Mobs/spider.bbmodel`. |
| `Content/UI/Panorama/0..5.png` | cubemap | Six main-menu skybox panorama faces (recaptured via `Testing/MenuPanoramaCapture.cs`). |

### Supporting Artwork Docs & Generators in `Content/Artwork/`
- **Batch importers & generators:** `Tools/ImportAtlasTiles.ps1`, `Content/Artwork/generate_terrain_overhaul.py`, `Content/Artwork/build_mob_models.py`, `Content/Artwork/generate_mob_textures.py`.
- **Feature-specific artwork notes:** `battery-bank-art.md`, `bed-artwork.md`, `boat-art.md`, `cherry-blossom-art.md`, `coastal-art.md`, `construction-sprites-art.md`, `crafting-table-artwork.md`, `creative-tabs-artwork.md`, `desert-artwork.md`, `desert-flora-art.md`, `domestic-cable-art.md`, `final-survival-artwork.md`, `gameplay-refinements-artwork.md`, `glassmaking-art.md`, `household-art.md`, `ice-art.md`, `industrial-final-art.md`, `meat-art.md`, `passive-mob-artwork.md`, `pig-artwork.md`, `potato-dishes-art.md`, `powder-art.md`, `refinements-artwork.md`, `survival-additions-artwork.md`, `survival-artwork.md`, `texture-artwork.md`, `tnt-art.md`, `water-artwork.md`, `wooden-trapdoor-art.md`, `wool-recolors.md`.

---

## 7. Historical Allocation Log (Summary)
- **Milestone 5:** Allocated reclaimed tiles `117–120` (water-wheel axle, historical battery, steel support, tower arc lamp).
- **Battery-bank wiring:** Allocated reclaimed tiles `121–126` (plain battery, `+`/`-` battery terminals, panel utility socket, `+`/`-` panel terminals). Tile `118` retained as historical artwork.
- **Coastal food/materials:** Terrain `99` (sugarcane), `127` (neutral concrete), `128` (smooth stone); items `120–124` (sugarcane, sugar, milk bucket, butter, Scottish shortbread).
- **Meats:** Items `125–130` (raw/cooked beef, chicken, mutton).
- **Desert flora:** Terrain `129–132` (brittlebush, desert marigold, bare/fruiting prickly pear); item `131` (tuna).
- **Wooden boat:** Item `132` (reuses terrain tile `7`).
- **Powders & TNT:** Items `133–134` (flint dust, gunpowder); terrain `133–134` (TNT side/top) and `146` (TNT bottom).
- **Potato dishes:** Items `135–138` (bowl, mashed potatoes, potato knish, cooked mashed potatoes).
- **Ice & Cherry Blossom Leaves:** Terrain `147` (`mdsm:ice`), `148` (`mdsm:cherry_leaves`).
- **Terrain overhaul:** Redrew existing slots `3`, `32–38`, `99`, `100–126`, `131–132`, and `135–141` in place via `generate_terrain_overhaul.py` without changing any tile indices.
- **Unified terrain & items pass:** Refreshed 98 `terrain.png` tiles (`0–2, 4–14, 16–17, 19–31, 39–49, 50–62, 63–76, 77–98, 129–130, 133–134, 142–146`, building ores `19/20/21/87` directly onto Stone `3`, fixing Bed `55–58` to opaque & Peony/Violet `85–86` to binary cutout) via `generate_terrain_unified.py` + `Tools/ImportAtlasTiles.ps1`. Reverted `items.png` pixel-for-pixel to pre-overhaul `HEAD` artwork and converted it to a visually gridded `273×273` atlas (`margin = 1`, `stride = 17`, `#4A4A52` `1px` borders; `terrain.png` remains `256×256` packed).
- **8 new wood families:** Allocated `terrain.png` tiles `149–211` (Maple `149–156`, Sycamore `157–164`, Willow `165–172`, Cherry `173–179` reusing `148` leaves, Spruce `180–187`, Fir `188–195`, Pine `196–203`, Larch `204–211`) and `items.png` sprites `139–170` (Door/Trapdoor/Sign/Sapling per wood) via `generate_wood_textures.py` (all prior tiles and `#4A4A52` grid lines preserved byte-for-byte; `OvernightChecks.cs` guard moved to `212–255`).
