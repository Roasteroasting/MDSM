# MDSM development summary

Consolidated from the former root `CODEX-SUMMARY.md` and this file. The earlier
record below preserves historical descriptions; later dated updates supersede
older behavior, limits and verification claims. Consult current source for the
current implementation.

# MDSM

A finite-world, early-Minecraft-inspired survival sandbox in C# and MonoGame DesktopGL. The game has finite worlds in four sizes, terrain/decorations/water, bounded chunk rendering, persistent inventories, shaped crafting, tiered tools and durability, underground ores, chests, furnaces, bows/arrows, passive mobs, health/death/respawning and food for healing, leaf decay, sapling growth, and sheep shearing. New worlds start with empty inventories. Caves, Lava/Obsidian, farming, breeding and babies, underground hostile mobs, Armor, building structures, Buckets and specialized Furnaces are implemented. See [FINAL-SURVIVAL.md](./FINAL-SURVIVAL.md) for current recipes, balance, IDs, persistence and verification. See [SURVIVAL-PROGRESSION.md](./SURVIVAL-PROGRESSION.md) for the complete Milestone 11 recipes, IDs, mechanics, measurements and verification report.

Terrain and water geometry now use bounded camera-centered residency with prefetching, hysteresis and incremental rebuilds. The complete finite world stays in CPU memory. A shared 160-block view-space far plane and 80-144-block fog transition apply to terrain and dynamic entities. F3 includes buffer estimates, rendering counts and CPU timing diagnostics. See [PERFORMANCE.md](./PERFORMANCE.md) for the investigation, measured GTX 970 results, regression coverage and reproducible benchmark commands.

## Build and run

Current survival controls: **E** opens inventory/crafting and four matching Armor slots. **RMB** with a Hoe tills clear Dirt/Grass, Seeds plant tilled soil, Wheat feeds adult animals for breeding, an Empty Bucket collects a fluid source, and a filled Bucket places a source. RMB opens/closes Doors and Gates. Torches prevent nearby hostile spawning; they do **not** emit light. The existing movement, combat, mouse, hotbar, HUD, screenshots and Settings controls remain.

Farmland hydrates within horizontal radius two and vertical distance one of source/flowing Water. Wheat has seven stages and takes 10–40 wet gameplay minutes to mature; dry soil pauses growth. Tall Grass drops a Seed 10% of the time. Immature crops return one Seed; mature crops guarantee one Wheat plus 1–4 Seeds. Bread heals five health; Rotten Flesh instead causes one Armor-bypassing damage.

Animals fed Wheat seek a same-species mate within eight blocks, produce one baby, then wait five minutes before breeding again. Unpaired breeding mode expires after one minute. Babies have small bodies/adult-sized heads, no drops or breeding/shearing, and mature after 15–45 active minutes. Breeding has a bounded extra population allowance and reserves pending natural replacements.

Zombies (20 HP), Skeletons (20 HP) and Spiders (16 HP) spawn in clear spaces below Y=50, 24–128 blocks from the player, with a global cap of eight. Torches exclude spawning within 15 blocks in 3D. Distant behavioral AI stops beyond 32 blocks; hostile despawning beyond 128 remains immediate. Lava causes two damage per second and destroys ordinary dropped items. Water/Lava contact makes Obsidian; dropped Obsidian blocks/tools/Armor survive Lava. Armor reduces damage by 3% per point, up to 78%, and wears on accepted damage events.

See [FINAL-SURVIVAL.md](./FINAL-SURVIVAL.md) for all recipes, Armor values, machine rules and limitations. New checks run with `dotnet run --no-build -- --completion-test`; controlled CPU/state profiling uses `--completion-performance-test`. The existing `--self-test`, `--graphics-test` and gameplay benchmarks include the new systems.

Install a .NET SDK that supports the project's existing `net9.0` target and a graphics driver with OpenGL support. The project retains its original MonoGame DesktopGL packages and allows major runtime roll-forward.

```powershell
dotnet build
dotnet run --no-build
```

The MonoGame build task restores the MGCB tool from the existing local tool manifest and compiles [Content/Blocks/terrain.png](../Content/Blocks/terrain.png) through [Content/Content.mgcb](../Content/Content.mgcb). The resulting atlas texture is copied into the build output and owned by the game's ContentManager. The small UI font remains generated in code and needs no installed system fonts.

## Placement and building
Six Glass blocks arranged in two rows of three craft 16 Glass Panes. Panes stack to 64, are available in Creative, and connect horizontally to other panes and solid full blocks. Their collision and targeting follow the thin connected shape. Like ordinary Glass, panes drop nothing when mined.
Torches, Tall Grass and Flowers cannot be placed against block undersides. Valid floor and wall placement remains available under the existing support rules. Door edges use narrow strips of the existing artwork, while front/back textures remain unchanged.
Both Survival and Creative apply a 150 ms cooldown after each successful block break. Holding LMB continues mining/breaking after the cooldown; Creative's first break is still instant when ready. Other mining times and tool rules are unchanged.


## Settings and frame rate

Settings now also includes **Difficulty** (Peaceful, Easy, Normal, Hard) and **Game Mode** (Survival, Creative). Both are application-wide preferences saved alongside FPS settings and apply immediately to the active world. Normal/Survival are the defaults. Fall, Lava, hostile attacks and drowning use 0.5× damage on Peaceful/Easy, 1× on Normal and 1.5× on Hard, applied before unchanged Armor protection. Fractional health is retained. Rotten Flesh still causes exactly one Armor-bypassing damage in Survival. Peaceful immediately removes all hostiles and prevents their spawning; passive populations are unchanged.

Creative enables collision-aware flight: **WASD** moves horizontally, **Space** ascends and **Left Shift** descends. Hold either **Left Ctrl** or **Right Ctrl** for 3x flight speed (12.9 blocks/second along one axis); releasing Ctrl restores normal flight speed. Ctrl does not increase movement speed in Survival. Health is retained but hidden; damage, drowning and damage-related Armor wear are disabled. Mining is instant, including Bedrock, with no block drops or mining durability cost; block placement does not consume items. Chests, Furnaces, crafting, Doors and Gates retain their interactions. Hostiles can spawn outside Peaceful but do not pursue or attack a Creative player. Switching back restores Survival behavior without changing inventory or equipped Armor.

In Creative, **E** shows a separate item browser beside the ordinary inventory. Use the wheel over that panel to scroll, **LMB** to grant one item and **Shift+LMB** to grant its actual maximum stack. Equipment is fresh and fully durable; full slots are never overwritten. All granted items remain ordinary usable items after switching to Survival and persist in that world's inventory. New worlds still start empty.

Underwater breathing begins only when the logical head position is below the Water surface. Ten bubbles appear above Armor (or above the health row without Armor), deplete over 15 gameplay seconds, then drowning causes two health points per second on Normal before Armor. Surfacing immediately restores air and hides the meter; paused gameplay does not advance it. Creative does not consume breath.

Wheat uses four vertical cutout planes in a **#** pattern, with seven stage-dependent heights. Flowers, Tall Grass, Saplings and Wheat have smaller selection bounds and remain non-solid. New worlds have abundant, patchy Tall Grass and occasional two-block plants: either half breaks the whole plant and rolls once for Seeds (20%, versus ordinary grass's 10%). Both halves persist as blocks; existing worlds are not regenerated. Walking automatically steps up ledges up to 0.6 blocks, including Farmland's 1/16-block lip, when headroom permits. Full-block walls and 1.5-block Fences/Gates remain barriers.

These changes retain world save format 10 and existing block/item IDs; double-height grass adds block IDs 58/59 and terrain atlas tiles 51/52. Difficulty and Game Mode use the existing application settings file, not a new world-save extension. Infinite worlds are not implemented.

**View Bobbing** is enabled by default. Toggle it in Settings to disable the walking-only camera motion. Bobbing uses a smooth three-block travel cycle (about 1.43 cycles/second at normal speed), broader horizontal/vertical sway, and fades fully to rest when stopping or airborne. It shares the existing application settings file; logical aiming, collision and projectile rays do not bob.

Choose **Settings** from the main menu or the pause menu. Both entry points share the same preferences. **Back** or Escape returns to the screen that opened Settings; returning to the pause menu keeps gameplay suspended and the mouse cursor available.

Settings also contains **Controls** and **About**. Controls lists the implemented gameplay, inventory, and menu bindings; it does not change them. About identifies MDSM (Mojang Don't Sue Me), its author Mark Arnold (Roasteroasting), and explicitly acknowledges that the codebase was written using GPT-6.1 Sol and the game textures were AI-generated. Each screen's Back button or Escape returns to Settings, preserving its main-menu or pause-menu origin and all FPS preferences. Text wraps with the window; use the mouse wheel, Up/Down, Page Up/Page Down, or Home/End to scroll longer information screens.

The **FPS Cap** slider supports every whole number from **5 to 360**, defaulting to **60**. Click or drag it, or focus it with Tab/Up/Down and use Left/Right for one-FPS changes; Home/End select the endpoints. The current numerical value is shown above the slider. **Uncapped FPS** defaults off and can be clicked or toggled with Space/Enter when focused. Changes apply immediately in gameplay and every menu. While uncapped, the slider remains editable and retains its value, but does not limit rendering until uncapped is turned off.

Preferences are application-wide in `%LOCALAPPDATA%/MDSM/settings.json` on Windows, alongside the existing `Worlds` directory. The equivalent per-user application-data location is used elsewhere. They are independent of world saves and survive world switches and application restarts. Missing settings use defaults; malformed/oversized files fall back safely, and out-of-range integers are clamped. Changes save after a short idle delay and on Back/exit using a temporary file and atomic replacement. Write failures keep the selected preferences active for the current session and display an error without replacing the previous valid file.

[FrameTiming.cs](../Core/FrameTiming.cs) separates rendering from a **120 Hz fixed simulation clock**. The render limiter uses stopwatch deadlines and sleeping, compensating for small timer overshoots without busy-waiting and rebasing after slow frames. Uncapped mode skips the limiter. MonoGame's outer fixed-step timing and presentation synchronization are disabled so they do not impose the former 60 FPS ceiling; its inactive sleep is also disabled so the same preference applies throughout menus and focus changes. See [MonoGame's timing loop](https://github.com/MonoGame/MonoGame/blob/v3.8.6/MonoGame.Framework/Game.cs) for the outer-loop behavior. There is no additional VSync setting.

The simulation consumes elapsed time in fixed steps, including multiple steps per rendered frame at low FPS. Player physics, fall tracking, mining, item motion, pickup delays, and merging therefore use the same simulation rate at every render cap. Autosave remains based on active elapsed time. Jump presses are retained until the next simulation step; mouse look uses mouse displacement once per rendered frame. Menus clear fractional simulation time without resetting an in-progress fall. MonoGame's existing half-second maximum elapsed-time safeguard remains in place for exceptional stalls. A chosen cap is a rendering target/upper limit, not a promise of hardware performance; operating-system scheduling, drivers, and world complexity affect achieved FPS.

## Screenshots and HUD visibility

Press **F2** once to save a lossless PNG of the final composed frame, including whichever world, held item, HUD, debug overlay, inventory, or menu is visible. Holding F2 does not repeat captures. Screenshots use the actual rendered client-area resolution, without scaling, cropping, filtering, or color changes. Capture runs after all draw passes, before presentation, using MonoGame's backbuffer readback and PNG encoder. It does not reconstruct the scene or temporarily enable hidden HUD elements.

Screenshots are stored in **`%LOCALAPPDATA%/MDSM/screenshots/`** on Windows, alongside `Worlds` and `settings.json`; the equivalent per-user application-data location is used elsewhere. The directory is created on the first capture. Filenames use `yyyy-MM-dd_HH-mm-ss_fff.png`, with numbered suffixes for collisions and exclusive file creation to prevent overwriting. Write failures display an error using the existing menu/gameplay notification and leave gameplay running; an incomplete file from a failed encoding is removed. GPU readback and PNG writing are synchronous only when requested, so taking a screenshot can briefly pause rendering at large resolutions.

Press **F1** to hide or restore the gameplay HUD: hotbar, selected-item name, hearts, Armor, breath bubbles, crosshair, targeting/mining feedback, held-item model, notifications, and debug overlay. This changes rendering only; movement, mining, placement, and hotbar selection remain active. Inventory and menu interfaces remain usable and visible. HUD visibility resets to visible on application launch and is not saved.

**F3** retains its independent debug toggle. Hiding the HUD preserves the F3 state; restoring it reveals debug again if enabled. F3 can also change that state while the HUD is hidden. The former permanent upper-left controls panel is removed; bindings are available in **Settings → Controls** instead.

## Finite world and seed

Each world retains its creation size. **Normal** is the default; click the size field or use Left/Right/Enter while focused to cycle all four options. Worlds stay entirely in memory. Chunks are **16 x 128 x 16**, with one byte per block; metadata and GPU buffers require additional memory.

Selecting **Massive** displays a compact performance notice on the creation screen. It is informational: creation requires no extra confirmation. The notice hides immediately when another size is selected.

| Size | Dimensions (X x Y x Z) | Chunk grid | Total chunks | Raw block storage |
| --- | --- | --- | --- | --- |
| Small | 256 x 128 x 256 | 16 x 16 | 256 | 8 MiB |
| Normal | 512 x 128 x 512 | 32 x 32 | 1,024 | 32 MiB |
| Large | 1024 x 128 x 1024 | 64 x 64 | 4,096 | 128 MiB |
| Massive | 2048 x 128 x 2048 | 128 x 128 | 16,384 | 512 MiB |

Valid Y coordinates are 0-127; X/Z are zero through width/depth minus one. All indexing, boundaries, chunk bounds, metadata and F3 values use these dimensions. Massive worlds require substantially more RAM/GPU memory than raw storage alone; use a 64-bit environment. There is no chunk streaming or new render-distance setting.

Choose **Create New World**, enter a name and optionally a signed 32-bit seed. Blank seeds are randomized. The same seed/size produces the same complete world. [TerrainGenerator.cs](../Worlds/TerrainGenerator.cs) combines broad 280-block hills, 110-block variation and restrained 44-block detail in global coordinates. Natural land heights are clamped to **Y=63-114**, with most terrain near Y=88 and gentle neighboring gradients. Grass covers 3-5 dirt layers, deeper stone and one complete bedrock layer at Y=0. Water beds may extend below 63. New worlds include branching narrow caves, occasional entrances, protected low Lava pools and a modest exposed-ore bonus; existing saved terrain is never regenerated.

[World.CreateNew](../Worlds/World.cs) generates terrain, water features, then [WorldDecorator.cs](../Worlds/WorldDecorator.cs) adds trees and vegetation. Their existing per-area seeded density, varying 4-6-block trunks, 5 x 5 canopy limits, clearance checks and spawn clearing scale across all sizes. Submerged beds do not support vegetation. All generation changes apply only to new worlds. Loading restores saved bytes without running generation.

The player spawns safely near the center with a dry, unobstructed neighborhood. Blocks outside the finite world return air; edits are rejected. No blocks are stored above Y=127. Existing void recovery below Y=-16 resets movement/fall tracking while preserving health.

New-world CPU generation and the initial safe save run on a worker task while the menu displays phase progress. Input is suspended during creation; closing waits for creation to finish. Initial chunk meshes are prepared in batches with a visible counter on the main thread before gameplay. The existing GPU buffers, exposed-face meshing, alpha-tested vegetation, frustum culling, water pass and selective edit rebuilds remain. All graphics operations stay on the main thread. Loading, manual saving and autosaving remain synchronous. A one-byte-per-column solid-height cache avoids repeated vertical surface scans and is maintained by edits/restoration.

### Existing-world height expansion

Legacy **256 x 64 x 256** worlds become **Small**, and **512 x 64 x 512** become **Normal**. Each stored chunk's lower 64 layers is restored at exactly the original coordinates; Y=64-127 is initialized to air. Terrain/decorations are never regenerated or shifted. Player pose, inventories, health, water, mobs, original population targets, outstanding respawn delays, dropped items and falling objects remain intact according to their save version. The next save writes height 128. Header-only listings identify the mapped size without reading blocks.

The obsolete **128 x 64 x 128 (Legacy Small)** size is unsupported and appears unavailable with a load error. It is not offered for creation. Other malformed dimensions are rejected. The existing version-7 format already stores dimensions explicitly, so no version/layout change was needed. Older game builds do not understand the new dimensions.

## Ponds, rivers and lakes

All sizes generate ponds. **Large and Massive additionally generate rivers and rare large lakes**. [LakeGenerator.cs](../Worlds/LakeGenerator.cs) uses deterministic, bounded attempts and validates entire footprints before carving:

| Feature | Small | Normal | Large | Massive | Shape/depth |
| --- | --- | --- | --- | --- | --- |
| Ponds | 4 | 16 | 64 | 256 | Irregular stretched basins, radius 3-7 (up to 9 in larger sizes), depth 1-3 |
| Rivers | 0 | 0 | 4 | 12 | Curving routes roughly 90-220 blocks long, varying widths, depth 1-3 |
| Large lakes | 0 | 0 | 2-3 | 6-9 | Compound organic basins; typical spans about 50 / 100 blocks, rare exceptional spans about 100 / 150; depth scales with width |

Pond and river algorithms, dimensions and density budgets are unchanged. Major lakes use a separate compound-basin generator: overlapping smooth lobes, broad coves, gentle coordinate warping, graded shallows and deeper interiors. Exceptional dimensions have a **1-in-64 chance per lake**, so most worlds contain none. Typical depths are about 4-7 blocks in Large and 9-13 in Massive; exceptional lakes are proportionally deeper. Deterministic ranked candidates favor broad lowlands; terrain-aware excavation and bounded shoreline grading replace the old five-block whole-footprint relief restriction. Lake counts are actual population targets, with bounded candidate searches; genuinely unsuitable terrain can still produce fewer. Reservations follow modified terrain rather than oversized bounding rectangles, preserving room for ponds and rivers. Features avoid finite edges and the protected spawn area. Beds use gravel/dirt and occasional sand, with mixed beaches and grassy banks. Sand/Gravel has solid support, and decoration runs afterward so plants cannot appear underwater. See [LAKES.md](./LAKES.md) for size/rarity measurements, implementation details and verification results.

Basins have solid rims/beds and are filled with source blocks, making them stable initially. Dry air above water is excluded from the initial frontier because water cannot flow upward; flow rules are otherwise unchanged. Existing worlds receive no new water features.

Water is non-solid, cannot be mined or held in inventory, and does not obstruct targeting blocks or mobs behind it. Place a solid block into water to displace it. Digging into a bank or lake bed opens a path for water. Sources continuously supply downward flow first, and supported water spreads horizontally with levels 1-7, losing one level per horizontal step. Falling columns reach their floor before spreading sideways. Water routes around obstacles within that reach, never travels upward, and flowing water recedes when no valid supply remains. Two adjacent horizontal sources can regenerate a source only over solid support or another source; ordinary spreading never creates sources on its own. Original lake basins are sealed and source-filled, so they remain stable until edited.

[FluidSimulation.cs](../Worlds/FluidSimulation.cs) maintains a deterministic, deduplicated frontier with a **0.2-second water tick** and a **2,048-cell budget per tick**. Decisions use a snapshot and apply together, preventing update order from accelerating flow. Creation/loading scans water-bearing chunks once to schedule active flow and exposed frontiers; stable lakes then do no work. The queue uses one bit per block only when needed. Updates pause with gameplay. Fluid-only changes rebuild affected water geometry, without rebuilding opaque terrain or scanning the entire world each frame.

[WaterRenderer.cs](../Rendering/WaterRenderer.cs) caches water faces per chunk, frustum-culls chunks, sorts visible faces back-to-front, and batches them into a reusable GPU buffer. Shared corner heights join differing flow levels across chunk boundaries; sources are substantially full, weak flows are shallower, and falling columns join vertically. Internal water faces and faces against opaque terrain are omitted. The pass runs after opaque terrain/items/mobs and before held items/HUD, with point sampling, alpha blending, depth testing and **no depth writes**. It restores texture bindings and graphics states, retaining the screenshot binding fix. [Content/Blocks/water.png](../Content/Blocks/water.png) is a separate editable 16 x 16 tile; existing terrain artwork is unchanged. Edit, rebuild and restart to change it. Its built-in image-generation prompt and one-time preparation are recorded in [Content/Artwork/water-artwork.md](../Content/Artwork/water-artwork.md).

Entering water reduces horizontal movement and falling speed and cancels accumulated fall damage. **Hold Space to swim upward**; normal jumping outside water is unchanged. Passive mobs slow down, float, and can hop against a shoreline while wandering to avoid being trapped. There are no water currents, drowning, oxygen, underwater effects, buckets, or oceans.

## Worlds and saving

MDSM starts at the main menu, with a large centered title and a tiled dirt background sampled directly from the editable atlas. The background repeats at 64 screen pixels per tile using point sampling and adapts to the window size. Other menu screens share this background; pause and death retain the darkened gameplay view.

**Create New World** generates and immediately saves a new world. **Select World** lists existing world names, sizes, seeds, and local last-modified times. Mouse clicks select buttons and list rows. Up/Down and Tab move keyboard focus, Enter activates an option, and Escape returns or resumes. In creation/rename fields, type text, use Backspace to erase, and Ctrl+A to replace the field. The world list supports mouse-wheel scrolling. The built-in pixel font displays basic Latin characters and punctuation; other characters are preserved in saves but may appear as question marks.

Select a world, then choose **Rename World** to edit its display name. Saving the name uses the same atomic replacement as gameplay saves, retaining block bytes, seed, size, player pose, health, inventory, dropped items, and the GUID directory. **Delete World** opens a separate confirmation naming the world and explaining that deletion cannot be undone. Cancel has initial keyboard focus; only **Delete Permanently** removes the selected directory. Cancel or Escape returns to the list. The list refreshes after either operation. A loaded world's ID is protected from rename/deletion. Filesystem errors remain visible in the menu.

**Open Saves Folder** creates and opens the save manager's actual root directory in File Explorer on Windows, `open` on macOS, or `xdg-open` on Linux. Unsupported platforms or launch failures produce a menu error.

Escape during gameplay opens a pause menu with **Resume**, **Save World**, and **Save and Main Menu**. Movement, mining, item physics/pickup, and block placement stop while paused or in the inventory. Saving displays confirmation; save-and-return releases the world's GPU buffers after saving succeeds. Autosave runs every **five minutes of active gameplay**. F10, gamepad Back, and closing the window also attempt a save. Saving first returns any cursor-held stack; if there is insufficient room, closing/exiting is canceled and the inventory remains open until the stack is placed. If a write fails, the world stays open and the pause menu shows an error. Losing focus pauses gameplay; an already-open inventory stays suspended. Resuming consumes held mouse buttons until released, preventing an accidental mining or placement action.

Production saves use the per-user `Environment.SpecialFolder.LocalApplicationData` directory, with a home-directory `.local/share` fallback where needed. On Windows the location is:

```text
%LOCALAPPDATA%/MDSM/Worlds/
  <32-character world GUID>/
    world.dat
```

Each world has an independent generated directory ID. Display names are metadata, never paths; blank names, control characters, path separators, and invalid path characters are rejected. Names can contain up to 48 UTF-16 characters. Two worlds may share a display name. Saves are kept outside the source repository and build output. Management validates GUIDs and direct-child paths; symbolic links/junctions in save paths are rejected, and deletion checks descendants without following links. Directories are never renamed or migrated. No duplication or import/export UI is implemented.

### Binary format, version 10

[WorldSerializer.cs](../Persistence/WorldSerializer.cs) uses little-endian fields and no compression. Each save contains 8, 32, 128, or 512 MiB of block data, depending on size, plus its header, inventory, dropped items, and checksum:

| Field | Representation |
| --- | --- |
| Signature | Four ASCII bytes: `MDSM` |
| Format version | 32-bit integer, currently 10; versions 1-9 remain readable |
| Dimensions | Three 32-bit integers: X/Z=256, 512, 1024, or 2048; Y=128. Legacy Y=64 is supported only for widths 256/512 |
| World seed | Signed 32-bit integer |
| World name | 32-bit UTF-8 byte length, then UTF-8 bytes |
| Player feet position | X/Y/Z, three 32-bit floats |
| Camera orientation | Yaw/pitch, two 32-bit floats in radians |
| Block byte count | 32-bit integer, exactly X * Y * Z |
| Block data | One byte per block, all chunks in chunk-Z/chunk-X order; within each chunk X varies fastest, then Z, then Y |
| Selected hotbar slot | 32-bit integer, 0-8 |
| Inventory slot count | 32-bit integer, exactly 36 |
| Inventory slots | 36 entries in hotbar-first order, each a 16-bit unsigned item ID and 8-bit quantity; empty is ID 0 / quantity 0, otherwise quantity 1-64 |
| Dropped-item count | 32-bit integer, 0-1,000,000 |
| Dropped items | Each entry: 16-bit item ID, 8-bit quantity, three 32-bit position floats, 32-bit vertical-velocity float, 32-bit remaining pickup-delay float (23 bytes per entity) |
| Player health | 32-bit integer, 0-20; added in version 3 |
| Passive mob count | 32-bit integer, 0-4096 combined across species |
| Passive mobs | Each entry: 8-bit species (0 pig, 1 cow, 2 sheep, 3 chicken), three 32-bit feet-position floats, 32-bit yaw float, 32-bit health integer; 21 bytes per mob |
| Population targets | Four 32-bit counts in pig/cow/sheep/chicken order; living plus pending must equal each target |
| Pending respawn count | 32-bit integer, 0-4096 |
| Pending respawns | Each entry: 8-bit species and 64-bit remaining gameplay seconds, finite and between 0 and 60 (9 bytes) |
| Pending gravity column count | 32-bit integer, 0 to X * Z |
| Pending gravity columns | Unique 32-bit column indices, Z * width + X, in processing order |
| Active falling-block count | 32-bit integer, 0-4096; added in version 7 |
| Active falling blocks | Each entry: 8-bit block ID (Sand/Gravel only), 32-bit X and Z, 64-bit feet Y, 64-bit downward speed (25 bytes); source voxel is already empty |
| Equipment metadata | 32-bit count, then owner byte (0 inventory / 1 dropped item), 32-bit slot/entity index, 32-bit remaining durability, 16-byte instance GUID (25 bytes per equipment record) |
| Block containers | 32-bit count, then X/Y/Z, block ID, slot count, stacks and three 64-bit progress/burn/total-burn timers; each stack is item ID + quantity + durability + GUID (23 bytes) |
| Active arrows | 32-bit count (0-256), then position/velocity, age, damage and originating Bow GUID (48 bytes per arrow) |
| Natural leaves | 32-bit count and sparse 32-bit cell keys; player-placed Leaves are absent |
| Vegetation timers | Two counted lists (leaf decay, saplings), each entry a 32-bit cell key and 64-bit remaining gameplay seconds |
| Sheared sheep | Count, then non-pig mob-array index and 64-bit remaining wool-regrowth seconds |
| Version-10 survival state | Precise health; four Armor stacks; sparse structure orientation/open/support data; crop timers and pending hydration; animal age/love/cooldowns/bred flags; hostile poses/health; hostile-projectile ownership indices |
| Checksum | SHA-256 of all preceding bytes, 32 bytes |

Version 9 adds sparse natural-Leaf ownership, pending decay/growth deadlines, and sheared-Sheep regrowth state after the unchanged version-8 extension. All block/item IDs remain stable: new Sapling block/item=31, Apple=284, Shears=285, Cooked Porkchop=286. Older formats 1–8 and supported legacy height migration remain readable. Leaves in older saves are conservatively treated as player-placed/non-decaying because provenance was not stored; no terrain is changed or regenerated. Their inventories retain all item quantities, including stacked-food migration. Save paths, streamed block IO, checksums, atomic replacement, and GPU mesh residency are unchanged. Save/exit's **World Saved** menu message now expires after **8 seconds** of menu update time.

Loading validates the signature, version, supported dimensions, name, finite player pose, health range, block/item IDs, slot and entity counts, stack quantities, finite bounded item positions/velocities/delays, exact length, and checksum. Pickup delays must be between zero and one second. Allocation follows validated dimensions and bounded entity counts rather than arbitrary file lengths. Chunk blocks are streamed through incremental SHA-256 on writing/reading; no additional full-world payload array is staged. Migration reads only each stored 64-layer chunk and zero-fills its upper half. Stored blocks are copied directly into empty chunk storage; terrain is never regenerated over saved edits. Chunk meshes are rebuilt from restored blocks. Unknown versions, missing files, and corrupt data produce a menu error. Listing obtains size from the unchanged small header without deserializing block or inventory arrays; full checksum validation happens on load.

Milestone 7 writes **format version 4**, appending a pig count and pig records after the existing version-3 health integer and before the checksum. Versions 1-3 remain readable. Versions 1 and 2 default to 20 health; versions 2 and 3 retain their exact inventory and dropped items without a stock refill. Version 1 has the same header and raw block layout, followed immediately by its checksum, and receives the existing 13-block starter inventory on first load. **Older worlds receive no pigs and no starting porkchops.** An empty pig list is saved on upgrade, so later loads never silently repopulate them. Milestone 3/4 saves display as Normal; later Small/Large saves retain their own dimensions. All older terrain, seed, names, player pose, canopies, and bottom layers are preserved. Block IDs, GUID directories, atomic replacement, and world generation are unchanged. Earlier game builds cannot read version-4 saves.

[WorldSaveManager.cs](../Persistence/WorldSaveManager.cs) writes `world.dat.<random GUID>.tmp` in the same world directory, flushes it to disk, then atomically replaces `world.dat` (or renames it for the first save). Failed writes leave the previous valid save intact. Temporary files left by an interrupted process are ignored. No background save thread is used: save/load can briefly pause the UI; new-world generation uses the progress workflow above. Player position/orientation, health, all 36 inventory slots, selected hotbar slot, and uncollected items including remaining pickup delays persist per world. Partial mining progress, player velocity/fall tracking, F3 visibility, and cursor UI state are not serialized; cursor items must return safely before saving. Loading a save with zero health respawns the player with full health and its saved empty inventory, retaining the already-saved death drops without creating them again.

Milestone 8 keeps **version 4 and the exact binary layout**. New block bytes 14-22 encode all water states directly; no extra fluid array/tail is required. Loading schedules the restored fluid frontier once and resumes simulation without creating lakes or sources through generation. Existing v1-v4 saves retain terrain and all player/entity data. Water-free saves retain their block bytes exactly. Earlier game builds do not recognize water IDs and cannot load worlds containing them. Queue order, fractional tick time and temporary mesh data are not saved; the saved fluid configuration settles to its valid equilibrium after loading.

Milestone 9 writes **version 5**, adding a species byte to each former pig record and using one combined mob count. Version-4 records remain 20-byte pig records and load as pigs without changing pose or health. Versions 1-3 still load with no mobs. Loading any older world never adds cows/sheep/chickens or replenishes inventory, including White Wool: existing raw porkchops and all other slots remain intact. Existing water bytes, terrain, player health/pose, dropped items and metadata retain their layouts. Species IDs and species-specific health/bounds are validated; the combined count is limited to 256. Older builds cannot read version-5 saves. GUID paths, atomic replacement, and storage locations are unchanged.

The population/gravity update writes **version 6**, appending per-species targets, independent remaining respawn delays, and pending gravity columns after the unchanged version-5 mob records. Saves made before this update remain readable: each species' surviving count becomes its initial target once, with no pending replacements inferred for historical deaths. Thus pig-only worlds stay pig-only, and empty older worlds stay empty. Saving persists that baseline for future deaths; loading never recalculates a version-6 target from survivors alone. Pending timers resume without advancing while the game is closed or paused. Legacy terrain is restored exactly without activating a global gravity scan; later support edits enable gravity in their affected columns. New queued gravity edits survive saving before settlement. The old header-only metadata reader, GUID directories, checksum, and temporary-file/atomic replacement strategy remain intact. Earlier builds cannot read version-6 saves.

Smooth falling writes **version 7**, appending active Sand/Gravel types, columns, continuous heights, and velocities after the version-6 gravity queue. Loading resumes those objects without recreating their source blocks, changing their types, settling them prematurely, or creating item drops. The reader rejects invalid counts, block types, non-finite/out-of-range values, overlapping falling objects, and intersections with stored solid terrain. Version-6 queues now launch animated falls; versions 1-5 retain the conservative unchanged-terrain policy above. All existing world/player/mob/inventory/water fields and paths remain intact, and atomic replacement is unchanged. Earlier game builds cannot read version-7 saves.

## Editing block textures

All non-block item artwork and the Sapling icon now use [Content/Items/items.png](../Content/Items/items.png): a **256×256** editable PNG, with a **16×16 grid of 16×16 tiles**. Item tile indices are distinct from persistent item IDs. Tiles 0–27 contain the previous artwork copied pixel-exactly; 28=Sapling, 29=Apple, 30=Shears, 31=Cooked Porkchop. [The artwork notes](../Content/Artwork/refinements-artwork.md) list every tile and the built-in imagegen prompt for the four new icons. The former sheets remain uncompiled historical references. Edit the new atlas and rebuild normally; no runtime artwork generation occurs.

Open [Content/Blocks/terrain.png](../Content/Blocks/terrain.png) in an ordinary image editor. Keep the image at **256 x 256 pixels**, arranged as a **16 x 16 grid of 16 x 16 pixel tiles**. Tiles are numbered from 0 to 255 in row-major order: left to right, then top to bottom. Tile 16 begins the second row, and tile 255 is at the bottom right.

| Tile index | Texture | Pixel origin (x, y) |
| --- | --- | --- |
| 0 | Grass top | (0, 0) |
| 1 | Grass side | (16, 0) |
| 2 | Dirt / grass bottom | (32, 0) |
| 3 | Stone | (48, 0) |
| 4 | Log bark | (64, 0) |
| 5 | Log end grain | (80, 0) |
| 6 | Leaves, with transparent holes | (96, 0) |
| 7 | Wooden planks | (112, 0) |
| 8 | Cobblestone | (128, 0) |
| 9 | Sand | (144, 0) |
| 10 | Gravel | (160, 0) |
| 11 | Bedrock | (176, 0) |
| 12 | Tall grass | (192, 0) |
| 13 | Red flower | (208, 0) |
| 14 | Yellow flower | (224, 0) |
| 15 | White Wool | (240, 0) |
| 16 | Crafting Table top | (0, 16) |
| 17 | Crafting Table side | (16, 16) |
| 18 | Glass | (32, 16) |
| 19-21 | Iron / Coal / Diamond Ore | (48 / 64 / 80, 16) |
| 22-24 | Furnace top / side / front | (96 / 112 / 128, 16) |
| 25-27 | Chest top / side / front | (144 / 160 / 176, 16) |
| 28-255 | Unused, transparent | `(index % 16 * 16, index / 16 * 16)` using integer division |

The first four tiles were exported once from the original seed-173 algorithm and remain pixel-for-pixel unchanged. Milestone 4 artwork occupies tiles 4-14; its generation prompt and one-time preparation are recorded in [Content/Artwork/texture-artwork.md](../Content/Artwork/texture-artwork.md). White Wool occupies tile 15, documented in [Content/Artwork/passive-mob-artwork.md](../Content/Artwork/passive-mob-artwork.md); all other existing atlas pixels are unchanged. The PNG is the source artwork; builds and game launches never regenerate or overwrite it. Edit a tile, save the PNG, then run `dotnet build` followed by `dotnet run --no-build` (or simply `dotnet run`, which builds first). Restarting an existing build without rebuilding will continue to use its previously compiled texture. Replacing existing textures requires no C# changes.

For a future material, draw its texture in an unused slot and assign that index in the centralized [block definitions](../Worlds/Blocks.cs). Each definition owns its name, collision solidity, opacity, mesh shape, placement eligibility, and side/top/bottom tiles. Grass retains its existing face mappings; logs use end grain on top/bottom and bark on their sides. Both world rendering and the hotbar use point sampling, with mipmaps disabled and world UVs inset to texel centers to prevent tile bleeding. For leaves and plants, use alpha 0 for holes/backgrounds and alpha 255 for visible pixels; intermediate alpha is treated as a binary cutout rather than translucency.

## Block identifiers

These numeric IDs are persistent save data and must not be reordered or reused:

| ID | Block | Atlas tiles | Collision / opacity |
| --- | --- | --- | --- |
| 0 | Air | None | Non-solid / invisible |
| 1 | Grass | 0 top, 1 sides, 2 bottom | Solid / opaque |
| 2 | Dirt | 2 | Solid / opaque |
| 3 | Stone | 3 | Solid / opaque |
| 4 | Wood log | 4 sides, 5 ends | Solid / opaque |
| 5 | Leaves | 6 | Solid / cutout |
| 6 | Wooden planks | 7 | Solid / opaque |
| 7 | Cobblestone | 8 | Solid / opaque |
| 8 | Sand | 9 | Solid / opaque |
| 9 | Gravel | 10 | Solid / opaque |
| 10 | Bedrock | 11 | Solid / opaque |
| 11 | Tall grass | 12 | Non-solid / cutout cross |
| 12 | Red flower | 13 | Non-solid / cutout cross |
| 13 | Yellow flower | 14 | Non-solid / cutout cross |
| 14 | Water source | Separate water tile | Non-solid / translucent, not an item |
| 15-21 | Flowing water levels 1-7 | Separate water tile | Non-solid / translucent, not items |
| 22 | Falling water | Separate water tile | Non-solid / translucent, not an item |
| 23 | White Wool | 15 | Solid / opaque, mineable and placeable |
| 24 | Crafting Table | 16 top, 17 sides, 7 bottom | Solid / opaque, mineable and placeable |
| 25 | Glass | 18 | Solid / clear cutout, no block drop |
| 26 | Iron Ore | 19 | Solid / opaque, requires Stone Pickaxe to harvest |
| 27 | Coal Ore | 20 | Solid / opaque, requires Wooden Pickaxe to harvest |
| 28 | Diamond Ore | 21 | Solid / opaque, requires Iron Pickaxe to harvest |
| 29 | Furnace | 22 top/bottom, 23 sides, 24 front | Solid / opaque, persistent processing inventory |
| 30 | Chest | 25 top/bottom, 26 sides, 27 front | Solid / opaque, persistent 27-slot inventory |
| 31 | Sapling | 28 (item icon also uses items tile 28) | Non-solid / cutout cross, Grass or Dirt support |

Blocks 1-13 and 23-31 have corresponding items and remain placeable when held in the hotbar. Water states are not inventory items. Bedrock is unbreakable in Survival through mining. Flowers/Tall Grass require Grass; Saplings also accept Dirt. Support removal returns flowers/Saplings, while Tall Grass drops nothing. Leaves retain solid collision. Sand and Gravel generate in lake beds/shorelines and underground deposits and fall when unsupported. Planks and Cobblestone remain available as items without generating naturally. White Wool does not generate as terrain; sheep provide it. It uses 1.25-second placeholder hand mining and drops itself. Crafting Tables take 2.5 seconds to mine by hand and drop themselves. Bedrock generates only at Y=0.

[FallingBlockSimulation.cs](../Worlds/FallingBlockSimulation.cs) queues only changed horizontal columns, deduplicates them, and checks at most 32 columns every 0.05 gameplay seconds. Each bounded bottom-up pass removes unsupported Sand/Gravel from storage and transfers it into a [FallingBlock](../Worlds/FallingBlock.cs) with continuous height and downward velocity. Blocks accelerate at 24 blocks/second squared, capped at 20 blocks/second. Swept collision finds the first solid surface even during a large elapsed-time step; falling stacks also support each other without passing through or changing order. Landing restores exactly one ordinary block of the same type, without creating item drops. Up to 4096 falling objects can be active; excess unsupported blocks stay queued in storage until capacity becomes available.

[FallingBlockRenderer.cs](../Rendering/FallingBlockRenderer.cs) translates cached full-size Sand/Gravel cube geometry into a reusable batch, using the existing atlas, face shading, point sampling, depth testing and fog. Render interpolation between the 120 Hz simulation steps keeps high-FPS movement smooth. Only launch/landing changes terrain geometry; animation does not rebuild chunk meshes. The pass runs before translucent water and restores graphics/texture state, including DesktopGL binding-cache invalidation. Menus freeze physics and the interpolated view. Saving and loading retains active motion; no new textures are needed.

Water does not support falling material: intermediate water cells remain intact and only the final destination displaces water, notifying the existing fluid queue. Placement into a moving cube is rejected without consuming an inventory item; placement below it can create new support. The finite Y=0 plane catches blocks if a fixture or edit removes bottom support. Generated Sand/Gravel still requires solid support at placement; lake shapes and shore materials remain unchanged, with no initial falling cascade or global activation of old terrain.

## Mining and dropped items

Tall Grass now drops nothing. Leaves normally roll independent drops: **5% Sapling, 2% Stick, 0.5% Apple**; multiple drops are possible. Shears collect the Leaf block instead. Naturally generated/grown Leaves gradually decay over randomized 20–45-second gameplay timers when no Log is reachable through at most four face-neighbor steps. Existing saved countdowns retain their remaining time. Player-placed Leaves never decay. Unsupported branches are checked through localized, budgeted gameplay timers.

Hold **LMB** on a block within six blocks to mine it. The outline/progress bar shows progress. Releasing LMB, changing targets, switching tools, losing reach or opening a menu discards progress. Holding LMB continues onto subsequent targets. [MiningRules.cs](../Gameplay/MiningRules.cs) centralizes categories, hardness, harvesting and drops.

Hands can break wood, earth, leaves, plants and Glass; they cannot break Stone, Cobblestone, Ores or Furnaces. Bedrock remains unbreakable in Survival. Pickaxes work on mineral blocks, axes on wooden blocks, and shovels on earth. Suitable efficiencies are Wood 2x, Stone 4x, Iron 6x, Diamond 8x. Matching tiered tools now take `hardness * 1.5 * 1.6 / efficiency`, with the existing 4x penalty for under-tier pickaxes. Hand and mismatched-tool base times remain unchanged. Mineral hardness is Stone 1.5, Cobblestone 2, Ores 3, Furnace 3.5. Plants are instant and Grass/Dirt retain matching hand durations.

Representative matching-tool mining seconds, before → after (all tiers take 1.6× longer):

| Block / tool | Wood | Stone | Iron | Diamond |
| --- | --- | --- | --- | --- |
| Stone / Pickaxe | 1.125 → 1.800 | 0.563 → 0.900 | 0.375 → 0.600 | 0.281 → 0.450 |
| Log / Axe | 1.250 → 2.000 | 0.625 → 1.000 | 0.417 → 0.667 | 0.313 → 0.500 |
| Dirt / Shovel | 0.625 → 1.000 | 0.313 → 0.500 | 0.208 → 0.333 | 0.156 → 0.250 |

Wooden Pickaxe harvests Stone/Cobblestone/Coal Ore; Stone or better harvests Iron Ore; Iron or better harvests Diamond Ore. An under-tier Pickaxe can slowly destroy a block but grants no valuable drop. Wrong tool categories cannot bypass mineral restrictions. Stone drops Cobblestone; Coal Ore drops Coal; Iron Ore drops the Ore block; Diamond Ore drops Diamond. Gravel drops exactly one Flint 10% of the time, otherwise exactly one Gravel. Glass breaks without a block drop. Other blocks keep their own drops, and breaking filled Chests/Furnaces also releases their actual stored stacks.

A tiered tool loses one use per successfully broken block or successful mob hit, including mining with an unsuitable tool where physically allowed. Interruptions, misses, invalid targets and blocked transactions do not wear it. Wood/Stone/Iron/Diamond have 59/131/250/1561 uses; Bows have 384. Last use removes the tool, with a short break notice for carried equipment. Swords deal 4/5/6/7 damage by tier; other tools deal 1-3 and fists retain random 1-2 damage. The shared 0.4-second attack cooldown, red flashes, knockback and passive behavior remain.

Dropped blocks render as small atlas cubes; plants use cutout quads; materials/tools use the new point-sampled sprite sheet. Gravity, terrain collision, depth testing and chunk-independent dynamic rendering remain unchanged. Dropped equipment retains its instance identity and damage.
After a short 0.35-second pickup delay for mined items, approaching within 1.25 blocks of an item's center from the player's collision box collects it automatically. Manual drops and death drops instead have a one-second delay. Timers use elapsed active gameplay time and stop with the rest of gameplay in menus. Compatible inventory stacks fill before empty slots. Any quantity that does not fit stays in the world and can be collected later. Dead players cannot collect items.

Nearby compatible stackable entities merge within 0.75 blocks, up to 64 items per stack; 40 + 40 becomes 64 + 16. Both resulting stacks keep the longer remaining pickup delay, preventing merges from bypassing it. A reusable spatial index checks nearby cells every quarter-second, without comparing every entity pair each frame. Entities do not expire. Items falling through a hole below the world remain at their original X/Z at the lower simulation limit (Y=-15.875), rather than teleporting to spawn or disappearing. A defensive one-million-entity save/allocation bound prevents further mining at that limit without removing blocks or items.

## Inventory

**Saplings** may be planted on Grass or Dirt in a clear cell. They return themselves when broken. After **1–30 active minutes**, a Sapling attempts to grow the existing oak-style tree. Blocked growth waits **30–60 seconds** and retries without overwriting nearby blocks. Growth/decay and Sheep regrowth pause with gameplay and survive saving/loading.

**Apples** restore **4 health**, **Raw Porkchops** restore **2**, and Furnace-cooked **Cooked Porkchops** restore **8**. Press RMB once per item; holding does not repeatedly eat, and full-health players consume nothing. Both kinds of Porkchop occupy one slot per item. Old stacked Raw Porkchops are split on load without losing quantity: free inventory/chest slots are filled, and overflow becomes saved dropped items nearby. New worlds and respawns still receive no starting supplies.

Press **E** to open the inventory: 27 main slots in three rows above the same nine hotbar slots used by the HUD. Opening it releases the mouse and freezes player/world motion; Furnaces continue processing; **E** or **Escape** closes it and recaptures the mouse. The layout scales with the viewport. **1-9** or the **mouse wheel** selects the gameplay hotbar slot. **Scroll down moves right (1 toward 9); scroll up moves left (9 toward 1)**, wrapping at both ends and supporting multiple increments. Scrolling in menus/inventory does not change it. Tab no longer changes hotbar pages.

Materials/blocks and Apples stack to 64. Raw and Cooked Porkchops are nonstackable. Tools, Shears and Bows are individual nonstackable items, with their own persistent identity and durability. Stackable items show quantities; damaged equipment shows a green-to-red durability bar, with a concise name/remaining-uses hover label. Empty slots contain no item and no quantity. Mouse actions are single clicks, with no drag distribution or shift transfers:

| Click | Empty cursor | Holding a stack |
| --- | --- | --- |
| Left | Pick up the whole slot | Place in an empty slot, merge up to 64 with the same type, or swap with a different type |
| Right | Pick up half, rounded down; pick up the single item when quantity is 1 | Place one into an empty/compatible non-full slot; incompatible/full slots stay unchanged |

**Left-click outside the inventory panel while holding items to drop the whole cursor stack near the player**, preferably in front. The inventory stays open. Empty-cursor clicks and clicks in panel gaps do nothing. Drops require nearby clearance outside the player's body and are removed from the cursor only after spawning succeeds; a failed drop leaves the stack held with a message. Closing returns cursor-held items and crafting inputs to compatible stacks/empty inventory slots, preferring the cursor's original inventory slot. Overflow is dropped nearby with the existing pickup delay. If clearance or the entity limit prevents a safe drop, the items remain owned and the interface stays open for recovery. Saving/exiting uses the same safe-return rule.

**RMB** placement consumes exactly one item from the selected hotbar slot only when placement succeeds. Empty slots cannot place anything. Failed placement, including player overlap, occupied cells, invalid plant support, and world boundaries, consumes nothing. Bedrock remains placeable from inventory.

Every newly created world now starts with **all 36 inventory/hotbar slots empty**, in every world size. No blocks, Crafting Tables, food or resources are granted. Acquire items by mining and collecting drops. Respawning never grants supplies. Existing saved inventories are preserved exactly, including former testing stacks. The pre-existing version-1 compatibility migration still grants its original 13 stacks only when reading a world with no inventory data; subsequent saves preserve that inventory normally. Each world has independent contents and hotbar selection.

## Crafting

**Shears** use two Iron Ingots diagonally in either orientation in a 2×2 pattern (valid offsets also work in a 3×3 table). They have **238 uses**. RMB an unsheared Sheep to obtain 1–4 White Wool without killing it; its fleece disappears and regrows after **3–6 active minutes**. Killing a sheared Sheep yields no additional Wool until regrowth. One use is deducted per successful shearing or collected Leaf; failed interactions do not wear Shears. Shears take **0.10 seconds** to collect Leaves, bypassing normal leaf loot.

Press **E** for the personal **2x2 crafting grid**, shown above the existing 27 main slots and nine-slot hotbar. **Right-click a placed Crafting Table** within six blocks to use a **3x3 grid**, even when holding a block or food; table interaction takes priority. Both interfaces pause gameplay and use the same cursor and existing left/right stack operations. **E or Escape** closes them and returns unused ingredients/cursor items safely.

Recipes now cover planks (1 Log -> 4), sticks (2 vertical Planks -> 4), the existing four-Plank Crafting Table, an eight-Plank Chest, an eight-Cobblestone Furnace, all 16 tools, wool-to-string (1 -> 2), bows and arrows (Flint/Stick/Feather vertical -> 4). Tool and Bow recipes use their classic shaped arrangements; axes and bows explicitly support horizontal mirrors. Required empty cells and all cells outside a translated pattern must be empty. Small recipes work anywhere they fit in the 2x2 inventory grid; taller/wider recipes require a table. Full patterns and IDs are listed in [SURVIVAL-PROGRESSION.md](./SURVIVAL-PROGRESSION.md).

The output is only a preview. Clicking it with either mouse button performs exactly one operation, consuming the registered ingredient quantities and transferring the complete result to an empty/compatible cursor. An incompatible/full cursor prevents the operation; holding the button does not repeat it. Crafted equipment receives a fresh identity and full durability and never stacks. Releasing/clicking again crafts another result if ingredients remain. [Crafting.cs](../Inventories/Crafting.cs) centralizes shaped recipes, quantities, output and translated matching.

Crafting grids are transient. Closing, saving and exiting return their real inputs, dropping only overflow; previews are never saved, returned or dropped. Death drops crafting ingredients/cursor items alongside ordinary inventory exactly once, retaining equipment metadata. Chest/Furnace contents stay in their world-coordinate registry. Version **8** preserves the older prefix and adds validated equipment, container and projectile state; old worlds are never regenerated or given new items. Original artwork prompts/preparation are in [crafting-table-artwork.md](../Content/Artwork/crafting-table-artwork.md) and [survival-artwork.md](../Content/Artwork/survival-artwork.md); existing atlas pixels 0-17 are preserved.

The five crafting check groups cover strict patterns/quantities/offsets, preview safety, atomic outputs, stack limits, mixed inventory/grid accounting, closing/overflow/failure recovery, death, all-size table persistence and empty starts, and responsive layouts. These original crafting checks remain in the expanded survival suite. Scripted graphics checks cover RMB table priority over food/placement, single-click output edges, 2x2/3x3 input/output rendering, a 320x240 recovery message, placed-table top/side pixels, save/return with held inputs, and the existing screenshot/state regressions. UI and table-render snapshots were inspected. Build and Release publish completed with zero warnings/errors. Physical keyboard/mouse use and extended survival sessions still require manual playtesting.

## Ores and survival progression

New worlds also contain moderately uncommon, irregular underground Sand/Gravel deposits of **10–30 blocks**. They replace covered Stone only, with solid support. Deposits run before ores, so ores take priority and can replace Stone, Sand or Gravel within their existing Y bands. Existing saved terrain is never regenerated.

Start empty: collect Logs, craft Planks/Sticks and a table, make a Wooden Pickaxe, obtain Cobblestone, then craft a Stone Pickaxe and Furnace. Find Coal and Iron Ore, smelt ingots and make an Iron Pickaxe, then search deep underground for Diamonds. All sixteen tools and the Bow are available through shaped crafting. The full recipe/ID tables are in [SURVIVAL-PROGRESSION.md](./SURVIVAL-PROGRESSION.md).

[OreGenerator.cs](../Worlds/OreGenerator.cs) replaces underground Stone, Sand and Gravel in new worlds with compact irregular connected veins of 2-8 cells, including across chunk seams. Coal and Iron use Y=4-60; Diamond uses Y=4-20. Per horizontal chunk, generation proposes 18 Coal veins, 10 Iron and one Diamond vein, rejecting invalid/non-replaceable/adjacent deposits rather than producing merged oversized veins. No Bedrock, surface profile, water, decorations or old saved terrain is overwritten. Ores are not retroactively added to existing worlds. Generation visits bounded proposals rather than rescanning all blocks; no ore-generation work occurs during normal gameplay.

## Chests, Furnaces, and smelting

**RMB** a Chest or Furnace within six blocks to open it. A Chest has 27 private storage slots above the same player inventory/hotbar. All transfers use the existing whole/half/single-item cursor rules and preserve damaged equipment. Closing leaves stored items in place. Chests are independent single containers; there is no double-chest joining.

A Furnace has input (upper left), fuel (lower left), output (right), a progress bar and burn indicator. Only valid smelting ingredients/fuels can be inserted, and output can only be taken. One Sand produces one Glass, one Iron Ore produces one Iron Ingot, one Log produces one Charcoal, and one Raw Porkchop produces one Cooked Porkchop. Each operation takes **10 active seconds**. Input is consumed only at completion. Coal and Charcoal are distinct items with identical **80-second** fuel value (eight operations); Logs/Planks burn **15 seconds**, allowing Charcoal to be made before finding Coal. Remaining fuel powers subsequent operations. Full/incompatible output pauses processing; already-lit fuel continues burning, but new fuel is not consumed without a valid operation. Starved progress waits for fuel; changing/removing the input resets progress.

Furnaces continue while any inventory-style interface is open, including when their chunk has no resident GPU mesh. Player movement/combat, mobs and item motion retain their menu suspension. Actual Pause/Settings/death/main-menu states stop processing. There is no offline/wall-clock smelting. Save/load retains all contents, partial progress and remaining burn without restarting fuel. Breaking a Chest/Furnace drops the block plus each stored stack; incomplete smelting creates no free product. A sparse [block-entity registry](../Worlds/BlockEntities.cs) owns this state by world coordinates; only active Furnaces tick.

## Bow and arrows

Hold **RMB** with a Bow selected to draw (up to one second), then release to fire. The HUD shows draw power. A valid release consumes exactly one Arrow from the inventory/hotbar; no ammunition means no drawing and no shot. Arrow crafting uses Flint above Stick above Feather to make four; Spiders provide String; four String in a 2×2 square craft White Wool. The former Wool-to-String recipe is removed. Bows are nonstackable, with 384 uses.

Arrows follow the camera aim and gravity, use swept block/mob collision, and deal 1-5 damage depending on power. They never target the player. A mob impact removes the projectile and charges exactly one use to the originating Bow's stable identity, even after storage/drop/slot changes; a missing/broken Bow is never replaced with another instance. Misses and releases do not wear the Bow. Arrows despawn on block impact, finite bounds or after 12 gameplay seconds, with at most 256 active. Active flights persist through saving/loading. Menus cancel unfinished drawing; player combat and arrow motion remain suspended there. No retrieval, critical hits or special arrows are added.

## Passive mobs, resources, and raw porkchops

New Small, Normal, Large, and Massive worlds attempt to spawn **32, 128, 512, and 2048 passive mobs total**, respectively, sharing that budget across all four species. A separate seeded species sequence allows small variations while keeping a balanced mixture. Seeded positions require clear, level grass, no water, spacing between mobs, room for their species-specific bounds, and at least 12 horizontal blocks of clearance from the player's initial spawn. Extremely obstructed terrain can yield fewer mobs. Initial spawning runs once after terrain/decorations, without modifying terrain or rebuilding meshes for individual mobs. The actual initial counts become independent per-species population targets, rather than applying a new budget after deaths. The defensive runtime/save limit is **4096 combined**, preserving valid older pig populations. There is no breeding, despawning, or population growth beyond these targets.

Each killed animal schedules exactly one same-species replacement after an independent random **30-60 seconds of active gameplay**. Replacement candidates reuse the grass, water, clearance, and species-bound checks and exclude other mobs, dropped items, and the player's body. The first candidates prefer at least 24 horizontal blocks from the player, relaxing to 12 for later attempts. Work is bounded to 32 candidate positions per simulation update across all ready replacements. A failed search waits five gameplay seconds before retrying; pending animals are never abandoned and cannot exceed their species' saved target. Pausing, inventory, death, and other menus suspend these timers. Saving preserves targets and remaining delays, so loading neither loses a replacement nor creates it twice.

| Species / saved ID | Maximum health | Walking speed | Death drop |
| --- | --- | --- | --- |
| Pig / 0 | 10 | 0.8 blocks/second | 1-2 Raw Porkchops |
| Cow / 1 | 10 | 0.7 blocks/second | 1-4 Leather |
| Sheep / 2 | 10 | 0.75 blocks/second | 1-4 White Wool |
| Chicken / 3 | 6 | 0.9 blocks/second | 1-4 Feathers |

All four species share the original pig idle/wander, gravity, terrain collision, water flotation/shore hopping, and damage logic in [PassiveMob.cs](../Entities/PassiveMob.cs). Their health, dimensions, speeds, textures and drops are centralized in [MobDefinitions.cs](../Entities/MobDefinitions.cs). They stop at obstacles and choose a later direction, without pathfinding, pursuing, fleeing, attacking, or automatic land-block climbing. Damage does not change their AI decision. The original seven-cuboid pig model/texture/animation remains intact. Cows have a larger body, head, muzzle, horns and four legs; sheep have a fleece body, head/cap and four legs; chickens have a small body/head, beak, red wattle, wings and two legs. Distance-driven leg swings (and chicken wing motion) stop while idle. [PassiveMobRenderer.cs](../Rendering/PassiveMobRenderer.cs) frustum-culls and batches dynamic cuboids by species, issuing at most four mob draws and reusing GPU capacity without touching chunk meshes. It restores texture/sampler/blend/depth/culling state, and the F1/F2 binding regression remains covered.

Hold **LMB** while aiming at a mob within the normal six-block reach to punch it. Each successful punch randomly deals **1 or 2 health**, with a **0.4-second cooldown**, a brief red flash, and modest upward/backward knockback. Solid terrain occludes entity targeting; non-solid plants and water do not. The nearest valid mob takes priority over mining the block behind it, using its species-specific bounds. When it leaves the ray or dies, holding LMB continues ordinary block mining. Death creates one stack of the designated resource and quantity, exactly once. Like mining, a fatal transfer waits if the defensive dropped-entity capacity limit prevents creating its drop. Mobs never flee or retaliate.

**Leather (item ID 257)** and **Feather (item ID 258)** are non-placeable, non-food items. **White Wool (block/item ID 23)** is a normal solid opaque cube using atlas tile 15. All stack to 64 and support the existing inventory clicks, splitting, cursor/manual/death drops, pickup, stacking, and per-world persistence. Leather/Feather use cutout held/drop sprites and separate editable 16 x 16 icons; Wool uses textured cubes in the world, hotbar/inventory, held view, and dropped entities. No shearing or colored wool is implemented.

**Raw Porkchop uses item ID 256**, outside the existing byte-valued block IDs. It is non-placeable and nonstackable. Existing inventory clicks, merging, splitting, manual/death drops, pickup, and per-world persistence apply. Its cutout icon also appears as a flat held item and camera-facing dropped sprite. Select it in the hotbar and **press RMB to consume one and restore 2 health**, capped at 20. Full-health/dead players consume nothing. Holding RMB does not repeat eating; release and press again. Ordinary block placement still uses RMB for placeable items. Cooked Porkchops restore 8 health and Apples restore 4. There is no hunger, regeneration, eating animation, or consumption timer.

Living mob species, positions, yaw, and remaining health persist with each world, together with population targets and pending replacement delays. AI timers, walk phase, knockback velocity, and hurt flash are temporary. Killed mobs are removed before saving; loading or player respawn never restores the dead entity, and its scheduled replacement still waits for the remaining gameplay delay. Mobs and dropped resources freeze while gameplay is paused or inventory/menus are open. Editable [pig.png](../Content/Mobs/pig.png) and [raw-porkchop.png](../Content/Items/raw-porkchop.png) remain unchanged. The new [cow.png](../Content/Mobs/cow.png), [sheep.png](../Content/Mobs/sheep.png), [chicken.png](../Content/Mobs/chicken.png), [leather.png](../Content/Items/leather.png) and [feather.png](../Content/Items/feather.png) use the existing Content pipeline. [Artwork notes](../Content/Artwork/passive-mob-artwork.md) record their built-in image-generation prompts and one-time preparation. Only previously unused terrain atlas tile 15 was filled; world/lake generation and water mechanics are unchanged.

## Health, death, and movement

Movement now uses 4.3 blocks/second walking speed, responsive ground acceleration/friction, lower air control, gravity 28 blocks/second², an 8.4 blocks/second jump impulse and a 60 blocks/second terminal fall speed. Jump height is about 1.23 blocks; crouching retains 35% walking speed and the same jump impulse. Swimming, support-based crouch edges, collisions and vertical-distance fall damage remain in effect. All simulation uses the existing 120 Hz clock.

The player has a maximum of **20 health points**, shown as ten pixel-art hearts above the hotbar in Survival. Fractional damage from Difficulty and Armor is preserved internally. Full hearts represent two points; half hearts represent one. Damage and health restoration are clamped to 0-20 through centralized methods. Raw porkchops provide direct healing; there is no natural regeneration.

Survival damage sources include falls, Lava, hostile attacks, drowning, and Rotten Flesh. On landing on a solid surface, base fall damage before Difficulty and Armor is `max(0, floor(fallDistance - 3))`, with a small floating-point tolerance at integer thresholds. Distances of 3, 4, 5, 13, and 23 blocks cause 0, 1, 2, 10, and 20 damage respectively. Distance is vertical feet descent from the highest point reached during the airborne movement, independent of horizontal motion or impact velocity. Ordinary jumps cause no damage; jumping to a lower surface measures from the apex. Each landing resets tracking, while pausing or opening inventory during a fall preserves it.

At zero health, **You died!** appears with exactly **Respawn** and **Main Menu**. Gameplay input and item simulation stop. Every occupied inventory/hotbar slot and any cursor-held stack drops near death, preserving its type and quantity; one stack creates one entity, rather than one per item. Transfers clear inventory only after spawning succeeds. If the entity limit or lack of clearance prevents a drop, those items are explicitly retained with a message. A retained cursor that cannot fit blocks saving until the player respawns and organizes it.

**Respawn** restores 20 health above the current center surface, clears fall/movement state, and recaptures the mouse. Inventory remains empty after normal death, with no testing-stock refill. Death drops stay at the death location for recovery. **Main Menu** safely saves zero health, empty inventory, and death drops before releasing the session; a save failure leaves the death screen and session available to retry or respawn. Reloading a dead save automatically respawns with full health without repeating its drops or refilling inventory.

Hold **Left Shift** to crouch at 35% walking speed with a lower camera. Normal jumping height and mouse look remain available. Grounded crouch movement checks support under the player's feet along both horizontal axes, including diagonal approaches, allowing a close approach to platform edges without walking off. Jumping intentionally leaves the edge; releasing Shift permits walking off. Removing the supporting block still allows the player to fall. Crouching changes speed and eye height; the standing collision body is retained.

The eye height is 1.62 blocks while standing and **1.50 while crouching**, a subtle 0.12-block reduction instead of the previous 0.37. The existing immediate transition is retained; crouch speed, collision, edge protection, and jump height are unchanged.

## First-person held items and mouse capture

During gameplay, an empty selected hotbar slot renders **nothing**. Occupied slots show the actual selected item: ordinary blocks are textured 3D cubes, while flowers/tall grass use transparent crossed planes. Number keys and the mouse wheel update the model immediately. The empty-hand model and its texture have been removed. There is no separate held-item selection or inventory copy, player body, third-person mode, or animation.

[FirstPersonRenderer.cs](../Rendering/FirstPersonRenderer.cs) reuses the existing cube/plant geometry and block atlas, caches geometry/uploads until the selected item changes, and draws one small camera-space model after the world and before the HUD. A depth reset keeps nearby terrain from clipping it while preserving the world color; the model uses its own perspective, depth testing, backface culling, alpha testing, and point sampling. Its viewport is restored before the HUD. The existing held-item scale, rotation, perspective, and responsive lower-right placement are unchanged. Models are suppressed in every menu, inventory, and death screen, whenever the selected slot is empty, and when F1 hides the HUD. The atlas, world generation, world save format, and FPS preferences are unchanged by this update.

[MouseLookInput.cs](../Input/MouseLookInput.cs) captures native relative motion through **SDL2 already shipped by MonoGame DesktopGL**, without an extra package. The previous loop repeatedly read an absolute OS cursor position, subtracted the window center, and called `Mouse.SetPosition` every frame. [MonoGame 3.8.6's implementation](https://github.com/MonoGame/MonoGame/blob/v3.8.6/MonoGame.Framework/Platform/Input/Mouse.SDL.cs) reads global OS position even after setting its cached window coordinates, leaving cursor warps and subsequent polls as separate operations. A stale or warp-induced non-center sample could therefore be applied as genuine movement at high rendering rates. A baseline run reproduced small rightward jumps at 240/360/uncapped FPS.

Gameplay now uses [SDL_GetRelativeMouseState](https://wiki.libsdl.org/SDL2/SDL_GetRelativeMouseState) once per input update: it returns accumulated motion since the previous read, and repeated reads without new motion return zero. [SDL relative mode](https://wiki.libsdl.org/SDL2/SDL_SetRelativeMouseMode) hides/confines the pointer without the game's per-frame recentering. Menus, inventory, focus loss, death, and exit release it and restore the prior menu cursor position. Capturing/releasing and window resizing discard transition motion; the first subsequent genuine movement is processed immediately. Buttons and scrolling retain MonoGame's existing input path. Angular sensitivity stays at 0.0025 radians per delta unit, with no dead zone, smoothing, elapsed-time multiplier, or FPS restriction.

## Controls

| Input | Action |
| --- | --- |
| W / A / S / D | Move forward / left / backward / right |
| Mouse | Look around |
| Space | Jump while on the ground / hold to swim upward in water |
| Hold Left Shift | Crouch; slower movement, lower camera, and grounded edge protection |
| Hold left mouse button | Punch a targeted passive mob, or mine the outlined block; release to discard mining progress |
| Right click | Place/interact with blocks, shear a Sheep with Shears, or eat selected food when below full health |
| 1-9 (or numpad) | Select the corresponding hotbar slot |
| Mouse wheel during gameplay | Down: select right / Up: select left; wraps at slots 1 and 9 |
| E | Open / close inventory |
| Left / right click in inventory | Move whole stacks / split or place one item |
| Left click outside inventory panel while holding items | Drop the entire held stack; inventory stays open |
| F1 | Hide / restore the gameplay HUD and held item, preserving the F3 state |
| F2 | Save the final rendered frame as a PNG in the application's screenshots directory |
| F3 | Toggle player coordinates, chunk coordinates, approximate FPS, seed, chunk count, and dimensions |
| Escape | Open pause / resume; close inventory if its held stack can return safely |
| Pause menu Resume | Resume and capture the mouse |
| Main/pause menu Settings | Open the shared FPS preferences, Controls, and About options |
| Controls / About wheel, Up/Down, Page Up/Down, Home/End | Scroll informational text; Back or Escape returns to Settings |
| Settings Left/Right, Home/End | Change the focused FPS slider by one / select its minimum or maximum |
| F10 or gamepad Back | Save the active world and quit |

Block interaction reaches six blocks from the camera. Each RMB press attempts one placement. Placement requires an empty cell inside the world; solid blocks cannot overlap the player's body. Raycasts use compact vegetation selection bounds and stage-sized crop bounds; individual transparent texels are not tested. Movement includes gravity, solid-block collision, and sliding along walls; diagonal movement has the same speed as forward movement. Collision and raycasts operate in world coordinates across chunk seams.

Block edits, health, collected inventory, and uncollected items persist together. Infinite terrain and a lighting engine are not implemented.

## Code layout

Source files use file-scoped namespaces matching their directories, rooted at `MDSM`. The plural `Worlds` and `Inventories` and the `Gameplay` grouping avoid collisions with the existing `World`, `Inventory`, and `Player` class names. Existing companion types remain together in their original files.

| Directory / namespace | Responsibility |
| --- | --- |
| [Core/](../Core/) — `MDSM.Core` | Game coordination, application state, frame timing, and application settings |
| [Worlds/](../Worlds/) — `MDSM.Worlds` | World/chunk storage, block definitions, sizes, terrain, and decoration |
| [Rendering/](../Rendering/) — `MDSM.Rendering` | World/item rendering, meshes, atlas loading, held models, and screenshots |
| [Gameplay/](../Gameplay/) — `MDSM.Gameplay` | Player/camera state, movement, fall tracking, mining, placement, and raycasting |
| [Inventories/](../Inventories/) — `MDSM.Inventories` | Item definitions, stacks, inventory operations, and hotbar selection |
| [Entities/](../Entities/) — `MDSM.Entities` | Passive-mob definitions, shared behavior/populations, respawn metadata, dropped-item physics, and drop-position checks |
| [UI/](../UI/) — `MDSM.UI` | HUD, inventory interface, menus, layouts, and pixel font |
| [Input/](../Input/) — `MDSM.Input` | Relative mouse capture and presentation shortcuts |
| [Persistence/](../Persistence/) — `MDSM.Persistence` | World serialization, save management, and saved/session state |
| [Testing/](../Testing/) — `MDSM.Testing` | All existing headless checks and optional DesktopGL regression checks |

[Program.cs](../Program.cs) remains at the project root as the application/check-runner entry point, alongside [MDSM.csproj](../MDSM.csproj) and the existing configuration, documentation, and icon files. SDK recursive source inclusion compiles the organized directories without explicit compile entries. Build and check commands still run from the project root. Application-data locations and save/settings formats are unchanged.

Source assets under [Content/](../Content/) are grouped into [Blocks/](../Content/Blocks/) (terrain atlas and water), [Mobs/](../Content/Mobs/) (four animal skins), [Items/](../Content/Items/) (unified editable item atlas, with former sheets retained as pixel-exact references), and [Artwork/](../Content/Artwork/) (existing creation notes). [Content.mgcb](../Content/Content.mgcb) remains at the Content root and builds matching grouped content keys, such as `Blocks/terrain`, `Mobs/pig`, and `Items/items`. The item atlas consolidates former sheets without changing their source pixels; point filtering and content processing are preserved. Normal builds and publish include the grouped compiled assets. Generated content directories are managed by MonoGame.

The targeted cleanup removed the old Pig and PigPopulation inheritance wrappers: all species now use [PassiveMob.cs](../Entities/PassiveMob.cs) and [PassiveMobPopulation.cs](../Entities/PassiveMobPopulation.cs) directly. The legacy `PigState` record remains in [MobDefinitions.cs](../Entities/MobDefinitions.cs), preserving its fields and the existing binary readers/writers. [MobPopulationState.cs](../Entities/MobPopulationState.cs) retains its distinct population-target/timer validation role. [PassiveMobModels.cs](../Rendering/PassiveMobModels.cs) owns all four species' unchanged geometry and shared transform/tint/leg setup; [PassiveMobRenderer.cs](../Rendering/PassiveMobRenderer.cs) continues to own GPU batching, culling and graphics-state restoration. The former PigRenderer was a geometry helper, not a separate rendering pass. No save identifiers, layouts or version numbers changed.

| File | Responsibility |
| --- | --- |
| [Game1.cs](../Core/Game1.cs) | Lifecycle, state transitions, save/autosave/exit orchestration, input, and renderer lifetime |
| [GameSettings.cs](../Core/GameSettings.cs) | Shared FPS preferences, bounded loading, and atomic application-settings persistence |
| [FrameTiming.cs](../Core/FrameTiming.cs) | Sleeping render limiter and independent fixed simulation clock |
| [SettingsLayout.cs](../UI/SettingsLayout.cs) | Responsive slider/toggle/Back geometry and integer slider conversion |
| [PresentationInput.cs](../Input/PresentationInput.cs) | Independent F1/F3 visibility and single-press F2 requests |
| [ScreenshotCapture.cs](../Rendering/ScreenshotCapture.cs) | Final backbuffer PNG capture, exclusive filenames, and failed-write cleanup |
| [MenuInformation.cs](../UI/MenuInformation.cs) | Controls/About text, responsive wrapping, and scroll layout |
| [FirstPersonRenderer.cs](../Rendering/FirstPersonRenderer.cs) | Inventory-driven cube/plant selection, empty-slot suppression, cached geometry, and isolated camera-space rendering |
| [MouseLookInput.cs](../Input/MouseLookInput.cs) | Consumed SDL relative deltas and capture-transition flushing using the existing native SDL library |
| [GameState.cs](../Core/GameState.cs) | Main menu, world management, gameplay, inventory, pause, death, Settings, Controls, and About states |
| [MenuController.cs](../UI/MenuController.cs) | Atlas dirt background, title, size selector, world management layouts, navigation, and feedback |
| [WorldSave.cs](../Persistence/WorldSave.cs) | Saved state and isolated session, one-time death transfers, respawn, and manual drop orchestration |
| [WorldSerializer.cs](../Persistence/WorldSerializer.cs) | Versioned binary format, validation, and checksums |
| [WorldSaveManager.cs](../Persistence/WorldSaveManager.cs) | Per-user world directories, header listing, safe rename/deletion, folder opening, and atomic replacement |
| [Camera.cs](../Gameplay/Camera.cs) | First-person orientation, view, and perspective projection |
| [Player.cs](../Gameplay/Player.cs) | Health, player bounds, movement, crouch support checks, gravity, jump, collision, and respawn |
| [FallTracker.cs](../Gameplay/FallTracker.cs) | Vertical apex/landing tracking and distance-only fall damage |
| [HealthHud.cs](../UI/HealthHud.cs) | Pixel-art full/half/empty hearts above the hotbar |
| [Blocks.cs](../Worlds/Blocks.cs) | Stable IDs, centralized block properties, mining durations, shapes, and face textures |
| [Items.cs](../Inventories/Items.cs) | Item IDs, block-item mapping, and validated immutable stacks |
| [Inventory.cs](../Inventories/Inventory.cs) | 36-slot storage, stacking, cursor operations/safe transfers, and accumulated wheel selection |
| [Crafting.cs](../Inventories/Crafting.cs) | Shaped recipe definitions/matching, real input stacks, preview and atomic output transfers |
| [InventoryScreen.cs](../UI/InventoryScreen.cs) | Shared 2x2/3x3 crafting layouts, inventory/hotbar slots, point-sampled icons/counts and mouse interface |
| [MiningController.cs](../Gameplay/MiningController.cs) | Target-bound elapsed mining, drops, resets, and inventory placement |
| [DroppedItems.cs](../Entities/DroppedItems.cs) | Entity state, gravity/collision, pickup delays, spatial merging, insertion remainders, and validation |
| [DropPlacement.cs](../Entities/DropPlacement.cs) | Nearby clear spawn positions for deliberate item drops |
| [DroppedItemRenderer.cs](../Rendering/DroppedItemRenderer.cs) | Batched cube/cutout item rendering with reusable GPU capacity |
| [World.cs](../Worlds/World.cs) | Finite world, chunk lookup/invalidation, safe reads/edits, placement, and collision queries |
| [WorldSize.cs](../Worlds/WorldSize.cs) | Supported per-world size options and dimension validation |
| [Chunk.cs](../Worlds/Chunk.cs) | Compact local block storage, world bounds, and mesh revision |
| [TerrainGenerator.cs](../Worlds/TerrainGenerator.cs) | Unchanged seeded height generation, grass/dirt/stone layering, and a single bedrock layer |
| [WorldDecorator.cs](../Worlds/WorldDecorator.cs) | Deterministic trees and plants after base terrain generation |
| [BlockRaycaster.cs](../Gameplay/BlockRaycaster.cs) | Voxel grid traversal and hit-face selection |
| [TextureAtlas.cs](../Rendering/TextureAtlas.cs) | ContentManager atlas loading, grid tile rectangles, and texel-center UVs |
| [Content/Blocks/terrain.png](../Content/Blocks/terrain.png) | Editable 256 x 256 block texture atlas |
| [ChunkMeshBuilder.cs](../Rendering/ChunkMeshBuilder.cs) | Shared cube/cross geometry for chunks and small items, with chunk opacity checks |
| [ChunkMesh.cs](../Rendering/ChunkMesh.cs) | Per-chunk GPU buffer, revision tracking, uploads, and disposal |
| [WorldRenderer.cs](../Rendering/WorldRenderer.cs) | Chunk frustum culling, alpha testing, depth testing, backface culling, fog, and selection outline |
| [Hud.cs](../UI/Hud.cs) | Visibility-aware crosshair, hotbar, health, notifications, and cached F3 debug text |
| [PixelFont.cs](../UI/PixelFont.cs) | Shared bitmap lettering for the HUD and menus |
| [PrototypeChecks.cs](../Testing/PrototypeChecks.cs) | Automated checks that run without a graphics device |
| [PersistenceChecks.cs](../Testing/PersistenceChecks.cs) | Edited-world restoration, corruption validation, safe paths, and failed-save checks |
| [DecorationChecks.cs](../Testing/DecorationChecks.cs) | Block definitions, deterministic decorations, bounds, cutout geometry, interactions, and legacy/new save restoration |
| [WorldManagementChecks.cs](../Testing/WorldManagementChecks.cs) | All-size generation, indexing, bounds, canopies, restoration, header-only metadata, and safe management |
| [InventoryChecks.cs](../Testing/InventoryChecks.cs) | Mining, item physics/pickup, accounting, mouse operations, placement, migration, and persistence checks |
| [SurvivalChecks.cs](../Testing/SurvivalChecks.cs) | Health/hearts, fall distances, death accounting, respawn, deliberate drops, delays/merges, v1/v2 compatibility, crouching, and wheel checks |
| [PresentationChecks.cs](../Testing/PresentationChecks.cs) | FPS range/override, settings persistence/corruption, render-rate independence, crouch camera, and model geometry/visibility/layout checks |
| [MouseInputChecks.cs](../Testing/MouseInputChecks.cs) | Stationary/moving high-frequency input, unchanged sensitivity, consumed deltas, and capture/release resets |
| [MobDefinitions.cs](../Entities/MobDefinitions.cs), [PassiveMob.cs](../Entities/PassiveMob.cs), [PassiveMobPopulation.cs](../Entities/PassiveMobPopulation.cs) | Central species properties and legacy save record, shared simulation, spawning, combat and replenishment |
| [CombatController.cs](../Gameplay/CombatController.cs), [ItemUse.cs](../Gameplay/ItemUse.cs) | Entity ray targeting/occlusion, attack cooldown/mining priority, and press-edge food consumption |
| [CuboidModelBuilder.cs](../Rendering/CuboidModelBuilder.cs), [PassiveMobModels.cs](../Rendering/PassiveMobModels.cs) | Reusable textured cuboids/UV regions and unchanged species models/animation |
| [ItemSpriteGeometry.cs](../Rendering/ItemSpriteGeometry.cs) | Shared cutout geometry for held and dropped non-block items |
| [PigChecks.cs](../Testing/PigChecks.cs), [PigGraphicsChecks.cs](../Testing/PigGraphicsChecks.cs) | Pig/food simulation, persistence, input paths, and actual GPU regressions |
| [InterfaceChecks.cs](../Testing/InterfaceChecks.cs) | F1/F3/F2 input edges, screenshot storage/failures, and information text/layout checks |
| [InterfaceGraphicsChecks.cs](../Testing/InterfaceGraphicsChecks.cs) | Optional real DesktopGL PNG pixel comparisons, HUD states, resizing, menu navigation, and failure recovery |

All chunks remain loaded for the active world. There is no chunk streaming, multithreaded generation, armor, tree growth, or vegetation growth.

The water update adds [Water.cs](../Worlds/Water.cs) for fluid-state/height queries, [FluidSimulation.cs](../Worlds/FluidSimulation.cs) for scheduled flow, [LakeGenerator.cs](../Worlds/LakeGenerator.cs) for new-world basins, [WaterMeshBuilder.cs](../Rendering/WaterMeshBuilder.cs) and [WaterRenderer.cs](../Rendering/WaterRenderer.cs) for translucent geometry, and [WaterChecks.cs](../Testing/WaterChecks.cs) / [WaterGraphicsChecks.cs](../Testing/WaterGraphicsChecks.cs) for regression coverage. Integration changes are limited to existing world/chunk storage, creation/load orchestration, rendering, targeting/placement, player/pig water motion, and the Controls text.

Milestone 8 changes 26 files (9 added, 17 modified):

| System | Added | Modified |
| --- | --- | --- |
| World and simulation | [Water.cs](../Worlds/Water.cs), [FluidSimulation.cs](../Worlds/FluidSimulation.cs), [LakeGenerator.cs](../Worlds/LakeGenerator.cs) | [World.cs](../Worlds/World.cs), [Chunk.cs](../Worlds/Chunk.cs), [Blocks.cs](../Worlds/Blocks.cs) |
| Rendering | [WaterMeshBuilder.cs](../Rendering/WaterMeshBuilder.cs), [WaterRenderer.cs](../Rendering/WaterRenderer.cs) | [WorldRenderer.cs](../Rendering/WorldRenderer.cs), [ChunkMeshBuilder.cs](../Rendering/ChunkMeshBuilder.cs), [TextureAtlas.cs](../Rendering/TextureAtlas.cs) |
| Integration and movement | None | [Game1.cs](../Core/Game1.cs), [Player.cs](../Gameplay/Player.cs), [BlockRaycaster.cs](../Gameplay/BlockRaycaster.cs), `Pig.cs` (legacy wrapper, now consolidated), `PigPopulation.cs` (legacy wrapper, now consolidated), [MenuInformation.cs](../UI/MenuInformation.cs) |
| Persistence | None | [WorldSerializer.cs](../Persistence/WorldSerializer.cs) |
| Assets | [water.png](../Content/Blocks/water.png), [water-artwork.md](../Content/Artwork/water-artwork.md) | [Content.mgcb](../Content/Content.mgcb) |
| Checks | [WaterChecks.cs](../Testing/WaterChecks.cs), [WaterGraphicsChecks.cs](../Testing/WaterGraphicsChecks.cs) | [PrototypeChecks.cs](../Testing/PrototypeChecks.cs), [Program.cs](../Program.cs) |
| Documentation | None | This README |

## Verification

```powershell
dotnet run --no-build -- --self-test
```

The **117 check groups** include independent F1/F3 state, repeated F2 input without duplicate captures, screenshot directory creation, collision-safe filenames and write failures, accurate Controls/About acknowledgements, and responsive information layouts. Existing coverage includes FPS defaults and all integer slider values, uncapped override/value retention, settings reload/validation/write failures, identical fixed simulation outcomes at 5/30/60/144/240/360/997 rendered FPS, reduced crouch camera height, and selected cube/plant geometry, empty-slot suppression/switching, menu visibility, UVs, and layout. Mouse regressions check zero stationary rotation at 60-2000 updates/second, identical movement/sensitivity across rates, no replayed deltas, one-unit motion without a dead zone, and capture/release/resize flushing without first-sample latency. Health, fall tracking, death/respawn, dropped items, inventory accounting/placement, persistence, v1/v2 compatibility, crouch support/jumps, generation/restoration, geometry, atlas, checksums, atomic saving, management, and world-size checks remain included. A bounded non-seekable stream verifies that metadata reading stops before block data. Persistence fixtures stay under the test build and are cleaned up; they never touch real saves. A failing check returns a nonzero exit code. These checks do not open a window or exercise operating-system input.

Optional graphics verification opens a real DesktopGL window and requires focus and an OpenGL-capable desktop:

```powershell
dotnet run --no-build -- --graphics-test
```

This check uses synthetic input and temporary saves/preferences/screenshots under the build directory, cleaned up afterward. It verified 13 PNG captures at 1280x720, 801x603, and 320x240 against the final backbuffer, pixel-for-pixel. Asymmetric corners and a final-pass frame marker detect inverted/aligned rows, stale frames, missing draw passes, and changed pixels. Coverage includes HUD shown/hidden with independent debug states, occupied/empty selected slots, resizing, inventory/death screens, main/pause Settings navigation through Controls/About, scrolling, persistent FPS preferences, captures at 60/144/240/360/uncapped configurations, and an injected screenshot directory failure followed by recovery. It also checks removal of the permanent controls panel and hotbar selection while the HUD is hidden. It does not measure sustained FPS or exercise physical keys/mice.

An additional screenshot regression compares consecutive frames before and after repeated captures, alternating HUD visibility, resizing, and a failed write. It disables the test's SpriteBatch markers and defers PNG decoding until after the comparisons: both operations change texture bindings and could mask the black-texture bug. Before the correction, the first hidden-HUD frame after capture failed; with the correction, world pixels remain identical and all eight additional PNGs match their original resolution and pixel data. [ScreenshotCapture.cs](../Rendering/ScreenshotCapture.cs) restores and invalidates the previous texture binding in a `finally` block so DesktopGL's temporary screenshot texture cannot leave MonoGame's binding cache stale, including when writing fails.

A separate scripted DesktopGL run verified actual GPU heart states at 1280x720, 640x480, and 320x240; cube/plant item cutouts and terrain depth; input-path inventory drops and wheel selection; diagonal crouch edges and jumping; fatal falls, death input suspension and cursor transfers; respawn; failed/successful death saves and automatic respawn on reload; a real pre-Milestone-6 v2 save; autosaving health; and world creation, selection, renaming, and confirmed deletion. It used isolated temporary saves and synthetic input, rather than physical keyboard/mouse playtesting.

The six pig/food headless groups cover deterministic all-size populations, gravity/collisions, passive AI, render-independent motion/combat, knockback, health/death/drop accounting, terrain-occluded targeting, cooldown/mining priority, RMB healing edges/limits, inventory operations/full-inventory remainders, new/old-world stock, all-size persistence/corruption, and model geometry/animation. All original 59 groups remain. The graphics command also runs pig/food checks: textured pink cuboids, red hurt tint, foreground-depth occlusion, restored graphics state, held/dropped cutout food, three additional screenshots and unmodified following F1-hidden frames, real input-path punching/eating/cooldowns, saved kills/drops/health, empty respawn inventory, and actual Create World menu stock/population. It uses synthetic input and isolated data, not physical-input or visual playtesting.

The FPS update's scripted DesktopGL checks covered Settings entry/Back, every keyboard slider value and mouse dragging/toggling, fresh preference loading, paused-world suspension, input-path movement/mining, foreground-depth obstruction, preserved terrain, and HUD clearance. Short render-only samples measured approximately 60/144/360/5 FPS at those menu caps and above 60 when uncapped. These samples establish limiter behavior, not sustained performance with normal or Large terrain.

The corrective update compared cube/log/leaf/plant renders pixel-for-pixel against pre-correction images at 320x240, 640x480, 1280x720, and 2560x1080. Empty slots draw no pixels, switching back restores the same item render, and all menus suppress models. A native Windows/SDL run verified zero stationary rotation and exact rotation from injected movement at 60, 144, 240, 360, and uncapped (roughly 2800 achieved) FPS. It also rejected 10,000 stale absolute-position samples and exercised inventory, pause, Settings, injected SDL focus events, death, and respawn capture transitions. An isolated run of the previous build reproduced stationary rightward jumps at 240/360/uncapped, while 60/144 stayed still during that sample.

Manual testing is still needed for physical F1/F2/F3 presses and menu scrolling, screenshots on other drivers/platforms and high-DPI displays, physical mice at different polling rates/DPI, real Alt-Tab/focus changes and cursor restoration, Linux/macOS relative capture, and sustained high-FPS play in all sizes. Also exercise slider/mouse-wheel controls, held-item alignment on other displays/aspect ratios, irregular crouch edges, falls across menu transitions, death-drop recovery, many simultaneous items, inventory placement/accounting, save-on-window-close, filesystem errors, and folder opening. Scripted injected input is not physical mouse playtesting. Save/load remain synchronous; new-world generation displays phase progress and prepares initial meshes in batches.


The nine water groups preserve all 65 previous groups. They verify source/falling/level bytes, non-inventory water, placement displacement, downward priority, seven-block horizontal reach, obstacle routing, supported source regeneration, complete recession and remaining supplies, cross-chunk/world boundaries, bounded/idle queues and render-independent ticking, shared surface heights and face visibility, swimming/fall resistance, pig flotation and shoreline escape, deterministic/stable all-size lakes with restrained sizes and patchy beds/beaches, extreme seeds, actual bank/bed excavation, all-size active-flow round trips, and unchanged v4 compatibility. Existing tests continue exercising older v1-v3 readers and all previous systems.

The graphics command additionally checks water on a real DesktopGL device: blue alpha blending over different backgrounds, visible lake beds, foreground terrain depth, absence of water depth writes, restored blend/depth/raster/sampler/texture state, repeated HUD-hidden captures and following unchanged frames, F1/F3 independence, exact PNG pixels at 1280x720 and 801x603, held-Space swimming through the real input path, and a rendered/saved newly generated lake. These are scripted pixel/input checks; physical controls, shoreline appearance while exploring, unusual waterfalls, other graphics drivers, and sustained Large-world fluid/rendering performance still require manual playtesting.

## Milestone 9 source changes and verification

37 files changed: 13 added and 24 modified. Existing classes were extended/extracted rather than introducing a new entity framework; all previous check groups remain enabled.

| System | Added | Modified |
| --- | --- | --- |
| Passive behavior/population | [MobDefinitions.cs](../Entities/MobDefinitions.cs), [PassiveMob.cs](../Entities/PassiveMob.cs), [PassiveMobPopulation.cs](../Entities/PassiveMobPopulation.cs) | `Pig.cs` (legacy wrapper, now consolidated), `PigPopulation.cs` (legacy wrapper, now consolidated) |
| Rendering | [PassiveMobModels.cs](../Rendering/PassiveMobModels.cs), [PassiveMobRenderer.cs](../Rendering/PassiveMobRenderer.cs) | `PigRenderer.cs` (geometry now in [PassiveMobModels.cs](../Rendering/PassiveMobModels.cs)), [CuboidModelBuilder.cs](../Rendering/CuboidModelBuilder.cs), [DroppedItemRenderer.cs](../Rendering/DroppedItemRenderer.cs), [FirstPersonRenderer.cs](../Rendering/FirstPersonRenderer.cs), [TextureAtlas.cs](../Rendering/TextureAtlas.cs) |
| Integration, items and saves | None | [Game1.cs](../Core/Game1.cs), [CombatController.cs](../Gameplay/CombatController.cs), [Items.cs](../Inventories/Items.cs), [Inventory.cs](../Inventories/Inventory.cs), [Blocks.cs](../Worlds/Blocks.cs), [WorldSave.cs](../Persistence/WorldSave.cs), [WorldSerializer.cs](../Persistence/WorldSerializer.cs), [MenuInformation.cs](../UI/MenuInformation.cs) |
| Assets | [cow.png](../Content/Mobs/cow.png), [sheep.png](../Content/Mobs/sheep.png), [chicken.png](../Content/Mobs/chicken.png), [leather.png](../Content/Items/leather.png), [feather.png](../Content/Items/feather.png), [passive-mob-artwork.md](../Content/Artwork/passive-mob-artwork.md) | [terrain.png](../Content/Blocks/terrain.png) (tile 15 only), [Content.mgcb](../Content/Content.mgcb) |
| Checks | [MobChecks.cs](../Testing/MobChecks.cs), [MobGraphicsChecks.cs](../Testing/MobGraphicsChecks.cs) | [DecorationChecks.cs](../Testing/DecorationChecks.cs), [PigChecks.cs](../Testing/PigChecks.cs), [PigGraphicsChecks.cs](../Testing/PigGraphicsChecks.cs), [WaterChecks.cs](../Testing/WaterChecks.cs), [PrototypeChecks.cs](../Testing/PrototypeChecks.cs), [Program.cs](../Program.cs) |
| Documentation | None | This README |

The eight new headless groups cover all species' health/AI/physics/knockback, rendered-frame independence, finite boundaries and water flotation; deterministic balanced shared populations across all three generated world sizes; per-species ray bounds/occlusion/cooldowns/mining priority; exact single death drops and all quantity ranges; Leather/Feather stack operations, partial pickup and non-placeable/non-food behavior; White Wool timing/placement/self-drops/UVs; revised new-world stock and empty respawn; all-size mixed-entity/resource/water saves; killed-entity restoration; independent version-4 pig/food fixtures; and invalid species, health, coordinates and combined counts. Older check groups were updated only for the explicitly revised starting stock, version number, species-byte offsets, and shared APIs. The water group's legacy fixture now independently encodes the actual version-4 layout.

The full DesktopGL command also runs [MobGraphicsChecks.cs](../Testing/MobGraphicsChecks.cs). Scripted checks render all four models and their walking/hurt states, test foreground depth and restored graphics state, display held/dropped Leather/Feather/Wool, render a placed wool block, compare six full-frame PNGs including water and HUD-hidden consecutive frames, punch/kill each new species through the real game input path, save/reload its death/resources while retaining existing porkchops, and exercise actual new-world menu population/stock. The previous interface, pig/food, water and screenshot regressions remain included. Test data stays isolated under temporary test-build directories and is cleaned up; no real player saves/preferences are used.

Physical-input playtesting, model proportions/orientation while exploring normal terrain, crowded mixed mobs around irregular shores, resource recovery during longer play, other GPU drivers, and sustained Large-world rendering still require manual verification. The checks do not claim human visual review or extended gameplay.

## Population, falling blocks, and scroll correction

This intermediate update adds four source files and extends the existing systems:

| System | Files |
| --- | --- |
| Population targets, delays, valid bounded replacement attempts | Added [MobPopulationState.cs](../Entities/MobPopulationState.cs); extended [PassiveMobPopulation.cs](../Entities/PassiveMobPopulation.cs) |
| Queued column gravity and generation support guard | Added [FallingBlockSimulation.cs](../Worlds/FallingBlockSimulation.cs); extended [World.cs](../Worlds/World.cs), [Blocks.cs](../Worlds/Blocks.cs) |
| Gameplay ticking and new-world population capture | [Game1.cs](../Core/Game1.cs) |
| Version-6 persistence and backward-compatible population baseline | [WorldSave.cs](../Persistence/WorldSave.cs), [WorldSerializer.cs](../Persistence/WorldSerializer.cs) |
| Wheel direction and accurate control text | [Inventory.cs](../Inventories/Inventory.cs), [MenuInformation.cs](../UI/MenuInformation.cs) |
| Regression checks and legacy binary offsets | Added [WorldUpdateChecks.cs](../Testing/WorldUpdateChecks.cs), [SaveLayout.cs](../Testing/SaveLayout.cs); extended [PrototypeChecks.cs](../Testing/PrototypeChecks.cs), [MobGraphicsChecks.cs](../Testing/MobGraphicsChecks.cs), [MobChecks.cs](../Testing/MobChecks.cs), [PigChecks.cs](../Testing/PigChecks.cs), [DecorationChecks.cs](../Testing/DecorationChecks.cs), [WaterChecks.cs](../Testing/WaterChecks.cs), [SurvivalChecks.cs](../Testing/SurvivalChecks.cs) |
| Documentation | This README |

`dotnet build` completes with zero warnings/errors; all **90/90 headless groups** pass, including every previous group. Eight additional groups cover independent species targets and 30-60-second delays, quantity-preserving deaths, bounded failed-spawn retries, water/player/entity exclusion, exact all-size population/timer restoration, independent version-4/5 compatibility fixtures and corrupt metadata, stationary/support-removed/mixed stacked gravity at chunk and world edges, water displacement and preserved intermediate sources, queued-gravity restoration and unchanged legacy terrain, all-size generated Sand/Gravel support, work budgets, render-rate independence, and explicit wheel direction/wraparound. Existing assertions changed only for the intentional save-version/scroll-direction changes and independent binary-record offsets.

The complete `--graphics-test` suite also passes. Its added scripted input checks exercise paused and inventory-suspended respawn timers, resumed fixed-step stacked gravity, down/right and up/left wheel wrapping, preserved number keys, suppressed inventory scrolling, menu-return save/load of pending replacements, and exactly one subsequent replacement through the actual game loop. Existing mixed-mob, water, depth/state, screenshot/HUD-hidden consecutive-frame and exact PNG regressions remain passing. These checks use isolated temporary saves and injected input; they are not physical-input or visual playtesting.

Manual playtesting remains appropriate for physical scrolling, watching replenishment on irregular natural terrain over longer sessions, support removal around lakes and edited structures, and sustained Large-world performance. The population/scroll update did not change artwork, AI behavior, lake generation, fluid rules, inventory contents, rendering passes, or save locations; smooth falling adds the dynamic pass described below.

## Smooth falling-block refinement

Added [FallingBlock.cs](../Worlds/FallingBlock.cs), [FallingBlockRenderer.cs](../Rendering/FallingBlockRenderer.cs), and [FallingBlockChecks.cs](../Testing/FallingBlockChecks.cs). Extended [FallingBlockSimulation.cs](../Worlds/FallingBlockSimulation.cs), [World.cs](../Worlds/World.cs) (placement clearance), [ChunkMeshBuilder.cs](../Rendering/ChunkMeshBuilder.cs) (unit cube template), [WorldRenderer.cs](../Rendering/WorldRenderer.cs), [Game1.cs](../Core/Game1.cs), [FrameTiming.cs](../Core/FrameTiming.cs) (interpolation fraction), and [WorldSerializer.cs](../Persistence/WorldSerializer.cs). Updated [WorldUpdateChecks.cs](../Testing/WorldUpdateChecks.cs), [MobGraphicsChecks.cs](../Testing/MobGraphicsChecks.cs), [PrototypeChecks.cs](../Testing/PrototypeChecks.cs), [DecorationChecks.cs](../Testing/DecorationChecks.cs), [WaterChecks.cs](../Testing/WaterChecks.cs), and [MobChecks.cs](../Testing/MobChecks.cs), plus this README. Existing settlement assertions now wait for animation completion while retaining all material-count, support, water, boundary, mesh and save guarantees.

The headless suite includes five added groups for continuous/accelerated/interpolated motion, terminal velocity, first-surface swept collision with unusually large steps, mixed and staggered stacks, identical half-second positions at 30/60/144/360 FPS, placement accounting/new support, all-size exact mid-fall save/load, independent version-6 queue compatibility, invalid serialized states, and a 4200-block case that exercises the active cap, deferred stacks, persistence, and exact final type/order/counts. No previous group was disabled.

Verification: `dotnet build` succeeds with zero warnings/errors; **95/95 headless check groups** and the complete `--graphics-test` suite pass.

The complete DesktopGL suite checks full-size Sand/Gravel at distinct fractional heights, interpolation pixels, foreground depth, unchanged terrain revisions during flight, and restored graphics/texture state. Repeated full-frame F1/F2 regressions now also include active falling cubes alongside water and mobs. Injected gameplay input verifies that pause freezes an active fall, safe saving/loading retains its exact state, and resumed gameplay settles it once. These are scripted GPU/input checks, not physical-input or human visual playtesting. Manually assess animation feel while removing supports, tall mixed stacks and unusual edited lake shores, plus sustained performance with many simultaneous falls on other hardware. No new assets, dependencies, terrain algorithms, fluid rules, or mob mechanics were introduced.

## Expanded world generation verification

The height/dimension update changes [WorldSize.cs](../Worlds/WorldSize.cs), [World.cs](../Worlds/World.cs), [Chunk.cs](../Worlds/Chunk.cs), [TerrainGenerator.cs](../Worlds/TerrainGenerator.cs), [LakeGenerator.cs](../Worlds/LakeGenerator.cs), [FluidSimulation.cs](../Worlds/FluidSimulation.cs) (initial frontier only), [PassiveMobPopulation.cs](../Entities/PassiveMobPopulation.cs) (area budgets/shared safety cap), [WorldSave.cs](../Persistence/WorldSave.cs), [WorldSerializer.cs](../Persistence/WorldSerializer.cs), [MenuController.cs](../UI/MenuController.cs), [Game1.cs](../Core/Game1.cs), and [WorldRenderer.cs](../Rendering/WorldRenderer.cs) (initial preparation batches). Content assets and normal rendering algorithms are unchanged. Existing checks were adjusted for intentionally revised dimensions, limits and asynchronous creation; none of the original 95 check groups was removed.

[WorldExpansionChecks.cs](../Testing/WorldExpansionChecks.cs) adds three groups. Every size gets full storage allocation, chunk/index/boundary checks, high-Y placement/raycasting and height-cache invalidation; terrain strips cover multiple seeds and full-resolution chunk seams. Independent 64-layer fixtures exercise both supported legacy widths across versions 1-7, checking exact block hashes, upper-air layers, pose, inventory, health, entities, targets/timers, queued/active gravity, and subsequent 128-layer saves. Standard per-mechanic fixtures continue exercising the two supported legacy horizontal extents, 256 and 512; the obsolete 128 extent is intentionally rejected. Large/Massive integration uses one world at a time and streamed temporary files rather than keeping several large memory-stream copies.

The complete integration matrix generates **all four full worlds**, checks natural material support, strata, spawn, tree/plant/population scaling and stable source water, and independently classifies connected pond/river/lake shapes, water levels, depth, elongation, original site slopes and dry bank gradients. It regenerates each complete world and compares SHA-256 hashes. It then saves/restores all block bytes, inventory slots, health/pose, mobs, pending respawns, dropped items and falling objects with exact hashes/state comparisons. Metadata remains header-only. Temporary test files stay under the test build and never touch real player data.

Historical height-expansion verification (before the major-lake update documented in [LAKES.md](./LAKES.md)): `dotnet build` completes with zero warnings/errors, all **98/98** headless groups pass, Release publish succeeds, and the complete graphics suite passes. Seed 173 produces 4/16/64/256 ponds, 0/0/4/12 rivers and 0/0/2/5 lakes. The tested Large/Massive worlds have 3065/12615 trees and 512/2048 passive mobs respectively. Timings depend on hardware; the Massive generated/validated/initial-save portion took about 26 seconds on the test machine, excluding full-world GPU preparation and extended gameplay.

The graphics command also runs [WorldExpansionGraphicsChecks.cs](../Testing/WorldExpansionGraphicsChecks.cs): fully generated Large and Massive worlds provide representative 25/20-chunk natural terrain-and-water GPU views. Existing checks exercise all four menu size selections, new-world progress/completion, prepared Small-world meshes, screenshots, water, mobs, physics, inventory and persistence. Representative GPU draws are **not** verification of all-world GPU allocation or sustained Large/Massive gameplay. Physical-input playtesting, landscape exploration, unusual edited banks, and full-world GPU memory/performance on target hardware remain manual checks. Large/Massive creation can take appreciable time; phase/counter feedback remains visible. Saving remains synchronous; loading now uses background CPU preparation and incremental nearby meshes (see the performance update). No streaming, caves, ores, new blocks or gameplay systems were introduced.

## Creative collision and mob-aware placement correction

The Creative Door failure was reproduced before the fix using scripted RMB and Space through the actual DesktopGL game loop. Closing an open Door around a stationary player left the player intersecting its new collision geometry. Creative flight skipped zero-motion axes, unlike Survival's always-active gravity. The directional collision solver assumed a clear starting position and used stale bounds; when already embedded, its face corrections could reverse requested movement and exceed the requested displacement. In the reproduced sequence, Space moved the player from Y=1 to Y=-1.8 in one rendered frame, without changing camera yaw or pitch. This placed the player beneath the floor rather than applying ordinary flight.

[Player.cs](../Gameplay/Player.cs) now resolves existing intersections before either movement mode runs. A bounded six-direction search selects the closest clear collision-face exit, refreshes bounds as it encounters obstacles, respects finite-world limits, and resets movement/fall tracking after external displacement. If an unusually deep solid volume has no exit within the bounded search, movement remains suspended rather than becoming inverted or allowing noclip. Ordinary axis sweeps refresh their bounds and keep their result within the requested movement interval. Flight controls/speeds, Ctrl boost, gravity, crouching, stepping, and Survival balance values are unchanged.

Placement previously checked only player and falling-block overlap. [PlacementCollision.cs](../Worlds/PlacementCollision.cs) now checks the proposed solid geometry against living passive and hostile mob bounds before any edit or item consumption. It uses the same shape definitions as movement, including both Door halves, facing-specific Gates, connected Panes, and 1.5-block Fence collision. It also previews neighboring Pane/Fence arms that a new block would connect, including across chunk boundaries. Non-solid decorations retain their previous placement behavior. The population checks run only on placement attempts, without per-frame population scans or changes to mob physics/AI.

Files changed:

- [Player.cs](../Gameplay/Player.cs): penetration recovery and stable axis sweeps.
- [World.cs](../Worlds/World.cs), [WorldDetails.cs](../Worlds/WorldDetails.cs), [PaneGeometry.cs](../Worlds/PaneGeometry.cs), and new [PlacementCollision.cs](../Worlds/PlacementCollision.cs): shared geometry previews and atomic mob-aware placement validation.
- [WorldSave.cs](../Persistence/WorldSave.cs): bind the session's existing populations to runtime-only world placement context. Binary serialization, format version 10, IDs, and save locations are unchanged.
- New [CollisionUpdateChecks.cs](../Testing/CollisionUpdateChecks.cs) and [CollisionGraphicsChecks.cs](../Testing/CollisionGraphicsChecks.cs), plus [PrototypeChecks.cs](../Testing/PrototypeChecks.cs) and [Program.cs](../Program.cs): five new headless regression groups, actual game-input checks, and test/diagnostic commands.

Focused verification passes all five new groups, the ten existing gameplay-refinement groups, and the ten placement-update checks. Coverage includes all Door facings/hinges, saved intersections, embedded solids/world edges, bounded failure, walls/floors/ceilings, sliding, camera-relative axes and flight speed, mode switching, 5/30/60/144/360/2000 rendered FPS with the existing fixed simulation, all seven mob species, stationary/fractional/airborne bounds, live movement out of a placement cell, thin shapes, and neighboring connection growth. Rejected placements preserve blocks, revisions, metadata, inventory quantities, and mob positions.

The same scripted Door-close/Space sequence after the fix moves sideways out of the Door and upward at normal flight speed: Y=1 to approximately Y=1.07167, with unchanged camera orientation. Actual W/S and Space/Shift inputs retain normal directions/speeds afterward. Actual RMB rejects placement through a Cow and a Zombie and succeeds after each walks away. These are automated input and GPU checks, not physical-input or extended manual playtesting.

Verification: `dotnet build` succeeds with zero warnings/errors. The full headless suite reports **167/168 passing**; its sole failure is the pre-existing historical item-atlas RGBA comparison at tile 0, pixel (0,0), involving RGB under a fully transparent pixel. The original and consolidated artwork hashes remain unchanged, and this check was not modified or bypassed. All five new groups pass. The complete `--graphics-test` suite passes with confirmed native exit code 0, including the new live Door/mob-placement input sequences, existing inventory/menus, water, screenshots/F1/F2, and Large/Massive bounded mesh residency, edits/re-entry, and GPU cleanup. PowerShell initially interpreted the deliberately triggered screenshot-write failure's stderr as a command error; a complete rerun with native redirection confirmed the suite's successful exit.

Physical-input playtesting remains appropriate for crowded Door/Gate structures, unusual edited/enclosed spaces, and longer Creative/Survival sessions. No publishing or distribution commands were run, and README.md was not edited.

## Support-dependent block drop correction

The original bug was reproduced before the fix: Survival mining removed Dirt and its supported Torch but produced only the Dirt item. Mining used a global harvest-suppression flag throughout recursive neighbor removal, then manually recreated only its own loot and the plant immediately above. Torch/Door support callbacks therefore never emitted their items. Flowers, Saplings, and single/double Tall Grass also lacked a shared loot path when support changed through ordinary neighbor updates rather than mining. Crop drops already had a separate callback and needed to retain their existing rules without being duplicated.

New [SupportDrops.cs](../Worlds/SupportDrops.cs) supplies one context for each outer block change. It previews the local removal chain, visits each cell once, treats Door/paired-plant cleanup as one logical harvest, rolls the existing [MiningRules.cs](../Gameplay/MiningRules.cs) tables, and reserves space for both collateral loot and the caller's directly harvested items before changing blocks. It emits dependent loot only after successful removal. No loot tables, item/block IDs, placement requirements, or save layouts changed.

- Survival support loss yields one item per Torch and complete Door. Flowers/Saplings return themselves; Tall Grass and double-height grass retain their existing 10%/20% seed chances and no-drop outcomes; immature Wheat returns one Seed and mature Wheat returns one Wheat plus 1-4 Seeds.
- Creative mode suppresses collateral drops, including ambient support updates. Changing back to Survival restores them immediately.
- Generation and loading have no live drop context and cannot create unintended attachment drops. Direct mining still owns its original block/container loot, mining duration, tool wear, and cooldown.
- Door partner cleanup now guards the specific counterpart rather than suppressing every nested Door cleanup, preventing orphaned segments in chained/stacked Door removals.
- Falling-block startup adds its temporary entity only after voxel removal succeeds and retries failed removals, preventing duplication if support loot has no available entity capacity. Leaf decay also reserves its own loot together with attachment drops and retries a blocked removal; its timing/support/loot rules remain unchanged.

Runtime files changed: new [SupportDrops.cs](../Worlds/SupportDrops.cs), [World.cs](../Worlds/World.cs), [WorldDetails.cs](../Worlds/WorldDetails.cs), [MiningController.cs](../Gameplay/MiningController.cs), [FarmingSimulation.cs](../Worlds/FarmingSimulation.cs), [FallingBlockSimulation.cs](../Worlds/FallingBlockSimulation.cs), [VegetationSimulation.cs](../Worlds/VegetationSimulation.cs), and [WorldSave.cs](../Persistence/WorldSave.cs) (runtime mode context only). Added [SupportDropChecks.cs](../Testing/SupportDropChecks.cs) and registered its six groups in [PrototypeChecks.cs](../Testing/PrototypeChecks.cs) and [Program.cs](../Program.cs), including the focused `--support-drops-test` command. Previous uncommitted collision changes were preserved.

Focused verification: all six new groups pass, including all five Torch attachments, one-per-Door drops, appropriate positions and automatic collection, all Wheat stages, 2,000 single/double grass support removals, chained Doors/Torches, repeated neighbor updates, both modes, direct breaking/no-drop Glass, exact save/load restoration, generation/load safety, and full-capacity atomic rejection/retry with container contents and falling blocks. The existing completion (13 groups), gameplay-refinement (10 groups), and placement-update (10 checks) suites pass. The DesktopGL interface/interaction graphics suite passes with native exit code 0, including existing direct mining/structures, inventories, menus, water and F1/F2 screenshot-state regressions. No physical-input or extended manual playtesting is claimed.

Final verification: `dotnet build` completes with zero warnings/errors. The full `--self-test` suite reports **173/174 passing**, including all six new support-drop groups and every previous gameplay/world/save check. Its sole failure is the previously documented historical item-atlas comparison at tile 0, pixel (0,0); neither its test nor its artwork was changed. The interface graphics suite passes. Physical-input checks of unusual player-built attachment chains, farming supports, and falling supports remain appropriate; no manual playtesting is claimed. No publishing commands were run; README.md and texture assets were not edited.

## Editable artwork test cleanup

Removed obsolete pixel-equality assertions from [ItemAtlasChecks.cs](../Testing/ItemAtlasChecks.cs): the consolidated item atlas no longer needs to reproduce the historical Raw Porkchop, Leather, Feather, or survival-sheet pixels. Also removed the same group's requirement that the Sapling's block and inventory artwork be byte-identical; these are independently editable textures, and matching their pixels is not a rendering requirement. No artwork or runtime behavior was changed.

Retained the functional checks for a 256x256 atlas, valid tile indices, and opaque/transparent pixels in all 73 registered item sprite tiles. Renamed the check and its [RefinementChecks.cs](../Testing/RefinementChecks.cs) registration to describe these checks accurately, including the dynamic sprite count instead of the outdated count of 32.

Verification: `dotnet build` succeeds with zero warnings/errors; `--refinement-test` passes all 15/15 groups, including the updated atlas check. The complete long-running regression and graphics suites were not rerun for this test-only change. No texture assets or README.md were edited, and no publishing commands were run.

## Procedural sound system

Added a centralized [Audio/](../Audio/) subsystem: [SoundCatalog.cs](../Audio/SoundCatalog.cs) defines 112 reusable groups, [BlockSounds.cs](../Audio/BlockSounds.cs) maps existing blocks to eleven material families, [SoundEvents.cs](../Audio/SoundEvents.cs) provides bounded transient requests, [PlayerAudio.cs](../Audio/PlayerAudio.cs) derives footsteps/landing/swimming from actual movement, and [AudioManager.cs](../Audio/AudioManager.cs) owns MonoGame SoundEffect resources, pre-created playback instances and mixing.

The independent [Tools/SoundGenerator/](../Tools/SoundGenerator/) .NET utility generated 279 original WAVs under [Content/Sounds/](../Content/Sounds/), grouped by Blocks, Mobs, Player, Water, Interface and Interactions. They total 3,205,644 bytes (about 3.06 MiB), use mono PCM16 at 22,050 Hz, have clean endpoints/DC correction and conservative normalized peak headroom. Synthesis combines oscillators, harmonics/formants, filtered noise, grain envelopes and modulation; seeds are stable per path/variation. The runtime never synthesizes or overwrites assets. The main project excludes tool sources, and [Content.mgcb](../Content/Content.mgcb) copies WAVs unchanged into the regular build/deployment output. No packages or external services were added.

Material-specific hit, break, place, step and land effects cover Stone, Dirt, Grass, Wood, Sand, Gravel, Glass, Metal, Wool, Leaves and Plants. Every current mob species has distinct idle/hurt/death effects. Other cues cover player damage/death, pickups, jumping, swimming and water transitions/flow, Doors/Gates/Chests, inventories/crafting/equipment, eating/manual drops, tool breakage, bows/arrows/melee, shearing/feeding, tilling/planting, buckets, Furnace processing and water/Lava contact. Trigger hooks run at existing successful actions; failed placements/crafts/damage/pickups remain silent. Unbreakable or unharvestable solids can make throttled hit sounds without changing mining rules. Paired structures emit one break per logical object, and bulk pickups coalesce to one pickup event per update.

Playback is capped at 32 voices and 256 queued world events, with two pre-created instances per clip, per-group cooldowns, priority eviction, nonrepeating variants and small pitch variation. Positional events use stereo pan and squared range attenuation; listener motion updates existing voices. Nearby mob sounds reuse existing active updates with their own audio randomness, preserving AI randomness and avoiding a separate full-world entity scan. Idle queues/mixer produce no per-update managed allocations in the focused checks. World playback stops on pause/focus loss, while UI/death/container-processing cues use appropriate interface exceptions. Missing clips are skipped; unavailable audio hardware disables playback gracefully. Resources are reused across worlds and disposed on shutdown.

Added Settings > Sounds with Master, Effects, Mobs and Interface volume sliders, including mouse dragging and keyboard one-percent steps/Home/End. Existing Controls/About/Back entry indices and both Main Menu/Pause navigation origins remain supported. Audio defaults are Master 80%, category volumes 100%; preferences persist in the existing application-wide settings file and take effect immediately. Existing settings without volume fields retain their other preferences and receive these defaults. World format 10, block/item identifiers, terrain, artwork and gameplay balance remain unchanged; audio queues/state are never serialized.

Integration extends existing game/session coordination, mining and successful placement/support removal, player damage/jumps, dropped-item pickup, mob events, projectiles/bows, inventory interactions, farming/containers/fluids, leaf decay and falling-block settlement. Those systems retain ownership of gameplay decisions; audio follows their results. [AudioChecks.cs](../Testing/AudioChecks.cs) adds five headless groups and [AudioGraphicsChecks.cs](../Testing/AudioGraphicsChecks.cs) adds real MonoGame sound/input checks, registered through [Program.cs](../Program.cs) and the existing suites. [SoundSettingsLayout.cs](../UI/SoundSettingsLayout.cs), [SettingsLayout.cs](../UI/SettingsLayout.cs), [MenuController.cs](../UI/MenuController.cs), [GameSettings.cs](../Core/GameSettings.cs) and [GameState.cs](../Core/GameState.cs) provide the settings interface. Detailed category, architecture and regeneration instructions are in [SOUNDS.md](../Content/Sounds/SOUNDS.md).

Focused verification passes 5/5 audio groups: all 279 source/build WAV copies, format/length, zero endpoints, clipping/DC/silence bounds, distinct hashes, material/species coverage, event conditions and duplicate prevention, unbreakable hits, tool/food/Furnace feedback, distance-driven movement and 30–2000 render-FPS independence, category/pan/range calculations, bounded allocation-free queues, settings persistence/layout and unchanged save bytes. The generator's `--verify` confirms every WAV byte-for-byte without rewriting it. Real DesktopGL checks loaded all 279 assets and started all 112 groups, checked pooled variation/pitch/pan/volume/mute, 32-voice high-water, pause/focus handling, no idle mixer allocations, graphics-state preservation, both Sounds navigation origins and actual mining/crafting input feedback. These tests establish playback and numerical behavior, not human listening or physical-input playtesting.

Final verification: `dotnet build` succeeds with zero warnings/errors. The complete `--self-test` suite passes **179/179 groups**, including all prior checks and the five new audio groups. The complete `--graphics-test` suite passes with native exit code 0, including the audio playback/input checks, prior menus/inventory/world interactions, exact screenshot/F1/F2 regressions, water and entities, and Large/Massive bounded mesh residency, movement/re-entry, edits and GPU cleanup. All 279 WAVs are present unchanged in the development build output, and standalone generation verification passes. These representative graphics/performance checks are not a sustained real-world hardware benchmark.

Remaining manual work is listening on speakers/headphones to assess timbre, relative loudness, many nearby entities/edits, motion/spatial balance and other sound devices/drivers. No human listening or physical-input playtesting is claimed. No publishing commands ran, and README.md was not edited.

## Lossless compressed world saves (version 11)

Added [SaveContainer.cs](../Persistence/SaveContainer.cs), [CompressedSaveStreams.cs](../Persistence/CompressedSaveStreams.cs) and [SaveCompression.cs](../Persistence/SaveCompression.cs). [WorldSerializer.cs](../Persistence/WorldSerializer.cs) now writes compressed version-11 containers by default and dispatches both new and legacy inputs transparently. Zstandard level 3 is implemented through the pinned managed [ZstdSharp.Port 0.8.8](https://github.com/oleg-st/ZstdSharp) dependency in [MDSM.csproj](../MDSM.csproj). Brotli quality 3 and stored records remain supported for testing/format flexibility; normal gameplay writes Zstandard and uses stored bytes if a record would not shrink.

Compression is independent per 32 full-height chunks (1 MiB); core metadata remains directly readable for world listings. Tagged sections have independent versions, required/optional flags, sequences, codec/length fields and decoded SHA-256 checksums. A metadata checksum and complete-container checksum protect headers and encoded data, and the existing v10 checksum/semantic validation remain active. The current validated v10 payload is retained behind streaming adapters, preserving every existing field without a serialization rewrite. Future lighting, sunlight or world-time sections can be added with their own schemas and budgets; none of these features or placeholder arrays were implemented. Unknown required data is rejected rather than discarded; explicitly ignorable optional records are validated and skipped and are not preserved on resaving. Full layout details: [SAVE-FORMAT.md](../Persistence/SAVE-FORMAT.md).

Legacy uncompressed versions 1-10 remain supported, including the existing 64-to-128 height migration for supported older dimensions. Loading does not regenerate terrain, repopulate entities, modify inventories or rewrite files. The next successful save uses v11. GUID directories, world.dat names, application settings, block/item IDs and gameplay systems remain unchanged. [WorldSaveManager.cs](../Persistence/WorldSaveManager.cs) retains its existing same-directory temporary-file, durable flush and atomic replacement/rename behavior; compression/checksums complete before replacement. No current world data is optional.

Writers/readers use approximately two MiB of bounded staging plus reusable codec workspace, with decoded/encoded lengths, counts, order, schemas and window limits validated. There is no second 512 MiB world buffer. Actual CPU world storage remains one byte per block (512 MiB for Massive), and rendering/simulation are unchanged.

### Measurements

Fresh-process, single-pass pipeline runs on this Windows x64 i5-11400 (11th Gen, 2.60 GHz), .NET 10 hosting the net9.0 application. All cases use the same seed-173 fully generated world per size, scattered deterministic block edits, inventory/tool durability, dropped items and normal area-scaled passive populations. Every compressed result was restored and compared by complete v10 serialized-payload SHA-256. Files were cached/local; these are not cold-storage guarantees or sustained gameplay benchmarks. Save time includes validation, hashing, compression, flush and rename; load time includes decoding, validation and world reconstruction. Source-fixture preparation/loading and the final comparison hash are excluded.

| World | Storage | File MiB | Save s | Load s | Write peak working-set MiB | Read peak working-set MiB |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Small | Original raw v10 | 8.051 | 0.175 | 0.074 | 37.3 | 39.3 |
| Small | Zstandard 3 | 0.210 | 0.154 | 0.120 | 44.8 | 46.4 |
| Small | Brotli 3 | 0.197 | 0.087 | 0.091 | 40.1 | 40.9 |
| Normal | Original raw v10 | 32.177 | 0.376 | 0.310 | 63.8 | 67.3 |
| Normal | Zstandard 3 | 0.864 | 0.245 | 0.398 | 70.6 | 72.3 |
| Normal | Brotli 3 | 0.819 | 0.155 | 0.369 | 65.8 | 67.7 |
| Large | Original raw v10 | 128.683 | 1.180 | 1.258 | 168.7 | 168.5 |
| Large | Zstandard 3 | 3.467 | 0.437 | 1.429 | 175.1 | 176.3 |
| Large | Brotli 3 | 3.329 | 0.590 | 1.508 | 170.5 | 170.8 |
| Massive | Original raw v10 | 514.775 | 3.711 | 5.272 | 590.6 | 597.4 |
| Massive | Zstandard 3 | 13.950 | 1.440 | 5.916 | 597.1 | 606.8 |
| Massive | Brotli 3 | 13.358 | 1.950 | 6.090 | 592.4 | 599.8 |

Peak figures are process working sets sampled every 10 ms, including the world and runtime; brief peaks may be missed. They are not raw block-array sizes or VRAM. Massive pre-write working sets were about 589.3-589.4 MiB in all modes. Sampled managed write/read peaks were 544.3/558.2 MiB raw, 545.9/567.0 MiB Zstandard, and 546.0/567.0 MiB Brotli. Thus the compression increment is small and bounded, rather than another full-world copy.

Zstandard reduced the representative Massive file by about 97.3%. Brotli yielded roughly 4.2% smaller files there, but Zstandard used about 26% less save time and loaded about 3% faster than Brotli; it also won the Large pipeline comparison. Brotli was faster and smaller for Small/Normal in these runs. Given the requested preference and Large/Massive responsiveness, Zstandard 3 was selected globally. Compression adds some load CPU time relative to raw (Massive 5.27 to 5.92 s); it does not reduce block RAM.

The standalone codec comparison on the same Massive data used 13.937 MiB / 1.349 s encode / 0.819 s decode for Zstandard 3 versus 13.351 MiB / 1.690 s / 1.015 s for Brotli 3. These timings include file/hash work but exclude world reconstruction and therefore must not be confused with the pipeline table. Large 4 MiB frames provided no useful improvement over 1 MiB (Zstandard 3.524 vs 3.465 MiB; Brotli 3.327 vs 3.321 MiB) and required more scratch memory, supporting the smaller independent-group choice.

Added [CompressionChecks.cs](../Testing/CompressionChecks.cs), [CompressionBenchmarks.cs](../Testing/CompressionBenchmarks.cs) and the standalone [Tools/SaveCompressionBench/](../Tools/SaveCompressionBench/) project. Existing fixed-offset corruption/legacy fixture encoders now explicitly use the unchanged v10 writer, while current-format direct calls and the new checks exercise v11. The bounded metadata test includes the new options/checksum bytes while still rejecting any payload read. No prior check group was removed or bypassed.

Verification: `dotnet build` completes with zero warnings/errors. All **9/9** focused compression/persistence checks pass, including all four sizes, complete-state hashes, Zstandard/Brotli/stored frames, non-seekable reads, header-only listings, corrupted/truncated data, future-section policy, v1-v10 migration, interrupted temporary files and failed write/replacement safety. The full regression suite reports **182/183 passing**, including all four new compression groups and every existing world/persistence check. The sole failure is unrelated: the unchanged audio asset check requires 22,050 Hz but the current unchanged `Content/Sounds/Mobs/pig/idle-0.wav` is mono PCM16 at 44,100 Hz. Both test and clip were verified unchanged from HEAD; neither was altered to make the suite pass.

The existing DesktopGL interface suite passes with native exit code 0 using compressed creation/save/load/menu paths and preserving screenshots/render state. No physical-input or extended gameplay testing, forced power-cut test, or cold-disk performance claim is made. Manual verification can include opening a personal legacy world, checking modifications/entities, saving, closing and reloading. Large temporary benchmark worlds/codecs were removed after measurement; commands regenerate them on demand, while the small benchmark logs/results remain. No publishing commands were run and README.md was not edited.


## Lighting, day/night, Beds and Settings update (2026-11-06)

Implemented on top of the existing compressed-save changes; no previous work was reset, no new dependency was added, and README.md remains unchanged.

### Lighting and world time

- Added [BlockLighting.cs](../Worlds/BlockLighting.cs): separate integer sky/block light channels, each 0-14, packed into one byte per cached cell. Torches and Lava emit 14; burning Furnaces/Smokers/Blast Furnaces emit 13. Opaque blocks block propagation, Leaves/Water attenuate it, and Glass/thin geometry transmit it. Artificial light loses one level per air-cell step. Full vertical sunlight stays at 14 until obstructed/attenuated, then spreads with normal attenuation.
- Lighting is reconstructible from existing blocks/container burn state. There is no full-world light array or startup world scan. Each queried chunk is solved with a 15-cell horizontal halo and a one-cell sampling border; a bounded queue propagates the two channels. Shared source removal, roof edits, fluids and source changes invalidate only the local chunk neighborhood, including boundaries. The CPU cache holds at most 1,536 pages (60.75 MiB of packed light), enough for the normal 1080p mesh region plus a margin; scratch storage is reused. It is independent of total world size and contains no CPU terrain mesh cache.
- Added [WorldTime.cs](../Worlds/WorldTime.cs): a 1,200-second active-gameplay day, new-world daytime at 60 seconds, continuous sky/celestial motion, dusk/dawn transitions and a night-only skip to morning. Normal pause/menu behavior stops this clock.
- Added [BlockLighting.fx](../Content/Effects/BlockLighting.fx), [FlatLighting.cs](../Rendering/FlatLighting.cs), and [SkyRenderer.cs](../Rendering/SkyRenderer.cs). Terrain and water faces encode flat light and existing directional shade in their unchanged vertex layout. Daylight and Brightness are shader uniforms, so time/brightness changes rebuild neither light pages nor chunk meshes. No smooth lighting or AO is introduced. The minimum visual intensity ranges from .025 to .145 across Brightness settings; actual light/spawn eligibility is unaffected.
- Terrain/water retain alpha cutouts/translucency, depth behavior, atlas sampling, fog distances and bounded GPU mesh residency. Moving mobs/items/falling blocks/projectiles and held items receive corresponding local light tint. Sun and Moon are simple moving, untextured squares. Texture bindings are explicitly invalidated/rebound to preserve the DesktopGL screenshot fix.
- Hostiles now require effective light **exactly 0** at their spawn position. Removed the low-Y cutoff and fixed-radius Torch test from spawn eligibility. The bounded search covers the full height, including night surfaces and dark structures. The 36 cap, 2-4-second cycles, 128 candidate columns, player distances, collision/fluid safeguards, Peaceful behavior, AI suspension/despawning and existing mobs remain unchanged. The existing diagnostic `Torch` rejection field now counts light rejection generally.

### Beds, settings and interface behavior

- Added [Beds.cs](../Worlds/Beds.cs). Persistent IDs **61 Bed foot / 62 Bed head** append to existing IDs. Four orientations, both supports/clearances, player/mob-aware placement, shared 9/16-height collision/targeting, paired removal, one logical item/drop and one logical break/place sound are handled through the existing structure/support systems. Bed items stack to one. Creative placement/breaking uses existing consumption/drop rules.
- Added the 3-Wool-over-3-Planks recipe and the registered Creative item. Bed interaction takes priority over item placement/food and skips only at night. Respawning deliberately continues to use the existing default world spawn.
- Added original Bed artwork, with terrain tiles **53-59** and item tile **73**. The editable source, prompt/packing details and per-face regions are documented in [bed-artwork.md](../Content/Artwork/bed-artwork.md); [Pack.ps1](../Tools/BedArtwork/Pack.ps1) repacks offline. Mattress/frame sides use six-pixel strips, top/end/bottom faces are distinct, legs use wood subregions, and internal joining faces are omitted. All pre-existing atlas pixels outside these new tiles were verified unchanged.
- New worlds explicitly start Survival. Active mode changes persist per-world without altering inventory/Armor/health. Older saves, which lacked a per-world mode, retain the previous application-preference inheritance policy until played. Merely renaming an old save preserves this inheritance instead of forcing a new mode.
- Brightness (0-100%, default 50%) persists through the existing settings store. Master/Effects/Mobs/Interface volume sliders now live directly in Settings; the separate Sound screen/action is removed, with preferences and audio behavior retained. FPS, uncapped rendering, view bobbing, difficulty, game mode and information-menu navigation remain available. The compact two-column layout is checked at 320x240 and larger sizes.
- Both HUD/menu World Saved notices now expire after three elapsed seconds, including while paused. Repeated saves refresh the timer. Storage errors retain their existing behavior.

### Save compatibility

[The format documentation](../Persistence/SAVE-FORMAT.md) now describes **compressed version 12**. It retains Zstandard level 3, independently compressed chunk groups, the v10 core payload, checksums, bounded buffers and safe temporary-file/atomic replacement. One required, schema-versioned ten-byte environment record stores Float64 world time, mode (Survival/Creative/legacy inheritance), and lighting-rules version. Packed lighting is deterministically reconstructed, avoiding redundant disk/RAM data. Bed orientations use the existing validated structure metadata layout. Uncompressed versions 1-10 and compressed v11 remain readable, including existing height migration, inventories, containers, entities and pending simulation state. Old terrain is not regenerated; unsupported/corrupt/missing required environment data is rejected.

### Measured performance

Isolated Windows x64 measurements on an i5-11400 with DesktopGL reporting **NVIDIA GeForce GTX 970/PCIe/SSE2**. Seed 173, complete generated worlds, existing populations, 1920x1080 configured backbuffer, uncapped rendering. Each gameplay phase lasts 15 seconds with synthetic input and begins after initial mesh preparation. These are short representative samples, not prolonged physical playtesting or guarantees for every scene/seed.

| World | Stationary turns FPS / p95 frame ms | Walking turns FPS / p95 frame ms | Estimated terrain buffers, stationary / walking | Process working set, stationary / walking |
| --- | --- | --- | --- | --- |
| Large | 920.0 / 1.54 | 704.0 / 1.76 | 327.2 / 355.3 MiB | 645.5 / 681.2 MiB |
| Massive | 584.3 / 2.22 | 491.7 / 2.44 | 329.1 / 357.1 MiB | 1083.2 / 1112.1 MiB |

Both use 1,373 resident chunks initially and 1,487 during the walking sample; populations remain 512/2,048. Buffer estimates are application buffer-capacity sums, **not driver-reported VRAM**. Walking travel was 15.5/16.4 blocks while turning; this does not represent rapid cross-map travel.

Separate isolated CPU checks generated Large/Massive in 6.21/24.75 seconds. Preparing 64 light pages took 504.31/549.51 ms total and 2.53 MiB of cached light. A complete nine-chunk local Torch relight took 52.90/55.37 ms total; ordinary rendering distributes these builds across frames using the existing maximum-four/soft-three-millisecond build budget. One completed page can exceed that soft budget. Advancing 1,000 simulated seconds took 1.92/1.85 ms and rebuilt nothing. Incremental allocations for the 64-page/relight scenario were 4.38 MiB. Scanning contiguous block rows and reusing opacity/source/queue scratch data reduced the initial measured 64-page cost from approximately 660/685 ms. Initial world/mesh preparation remains a noticeable load-time cost.

### Verification

- `dotnet build`: zero warnings/errors.
- Focused lighting checks: **6/6 passed**, including packed propagation/removal, opacity/transmission, sunlight shafts, Furnace/Lava sources, cross-chunk/finite bounds, clock/brightness, four-way Beds/recipe/collision/drops/sounds, v11/v10 compatibility, required environment validation, legacy mode inheritance, zero-versus-one spawning, layouts/settings, cache eviction/distant edits/local invalidation and allocation-free repeated clock/light queries.
- Compression/persistence checks: **9/9 passed** with native exit 0, including all four sizes, full payload hashes, legacy schemas/migration, metadata-only listing, corrupted/truncated files, non-seekable streams, failed writes/replacements and interrupted temporary files.
- Complete existing regression suite: **188/189 passed**. The sole unchanged failure is the procedural-WAV assertion requiring 22,050 Hz while the existing Pig idle clip is 44,100 Hz. That clip was verified unchanged; runtime audio loading/playback graphics checks pass. No existing check group was removed or disabled; recipe/palette/icon counts and UI fixtures were updated for the explicitly added content and layout.
- Focused real DesktopGL lighting checks: passed with native exit 0. Verified darkness versus maximum Brightness, unchanged actual light/mesh counts, Torch removal and readback binding restoration, visible Sun/Moon, all four textured Bed orientations, combined Settings mouse/layout behavior, paused clocks and refreshed three-second messages. Generated images were inspected. Physical input was not tested.

The final full `--graphics-test` rerun passed with native exit 0: real audio, Creative collision/mob-aware placement, Door acquisition, all held items, inventory/crafting/settings, F1/F2/F3 exact PNG/readback regressions, mobs, water, interpolated gravity, and generated Large/Massive terrain/lake rendering. Large/Massive residency tests verified turning/elevation/edges, edits/re-entry, water eviction and GPU cleanup. Screenshot-error messages in this suite are intentional write-failure injections. After the final bottom-height spawn correction, the focused lighting suite passed 6/6 again and the existing completion suite passed 13/13, including its generated-cave spawn/cap/occlusion checks. No check was weakened to bypass the unrelated WAV failure. Manual follow-up should include ordinary cave exploration with Torch/roof edits, a full-length day/night transition, nighttime Bed use in all orientations, and extended movement through Large/Massive worlds. No publishing/distribution commands were run.


## Audio sample-rate assertion removal (2026-11-06)

Removed only the hardcoded 22,050 Hz condition from [AudioChecks.cs](../Testing/AudioChecks.cs), allowing the replacement Pig recording's 44,100 Hz rate. Audio assets and playback code are unchanged; existing PCM, content-copy, envelope, variation and interaction checks remain in place.

Verification: `dotnet build --no-restore` passed with zero warnings/errors. `--audio-test` reports **4/5 passing**. After removing the rate condition, the asset group reaches a separate pre-existing length/envelope assertion. The replacement Pig idle recording contains a valid 33,506-byte PCM data chunk followed by LIST/ID3 metadata; the test assumes the complete WAV ends immediately after its data chunk and has zero-valued endpoint samples. The file is 33,896 bytes, while that assertion expects 33,550. This independent assertion was inspected but left unchanged to keep the edit limited to the requested sample-rate requirement. README.md was not edited; no publishing commands were run.


## Replacement-audio test cleanup (2026-11-06)

Updated [AudioChecks.cs](../Testing/AudioChecks.cs) at the user's request to remove assumptions specific to the original synthesized recordings: canonical header/chunk offsets, mono PCM16 encoding, minimum sample count, metadata-free file length, zero endpoint samples, fixed peak/RMS/DC ranges, and unique file hashes across variations/materials. The fixed sample-rate requirement was already removed. Replacement recordings may have metadata, different levels/envelopes or supported encodings, and reused sound files without failing these generator-specific assertions.

Retained WAV signatures, required asset/material/species coverage, byte-identical source/build copies, content-pipeline inclusion, queue/rate/spatial/mixing tests, gameplay triggers, movement timing, settings persistence and missing-asset handling. Existing real-device checks still require every clip to decode through MonoGame and every sound group to play. No audio files or runtime playback code changed.

Verification: `dotnet build --no-restore` passed with zero warnings/errors; `--audio-test` passed **5/5**, native exit 0. `--audio-graphics-test` passed with native exit 0, loading all **279** clips and playing all **112** groups, including voice limits, positional mixing, volume/mute, pause, UI, mining and crafting. The missing-asset warning in the CPU suite is its intentional injected-loader failure test, not a failure to load the actual assets. The full non-audio regression suite was not rerun for this test-only cleanup. README.md was unchanged and no publishing commands were run.


## Passive mobs following held Wheat (2026-11-07)

[PassiveMobPopulation.cs](../Entities/PassiveMobPopulation.cs) now steers Pigs, Cows, Sheep and Chickens (including babies) toward a player holding selected Wheat within an inclusive 10-block, three-dimensional range. They use their existing species speeds, movement animation, gravity, swimming and collision/obstacle-hopping code, stopping within approximately two horizontal blocks rather than crowding the player. Held Wheat takes steering priority while in range; switching away or leaving range immediately restores ordinary idle/wander/breeding steering. Attraction neither consumes Wheat nor puts animals into breeding mode. Feeding, breeding, health, drops, population targets, respawn timers, distant suspension and persistence layouts remain unchanged.

[Game1.cs](../Core/Game1.cs) passes the actual selected hotbar item into the existing fixed-step population update. No additional world scans, mesh rebuilds, persistent pursuit state or per-tick allocations are introduced.

Added [WheatFollowChecks.cs](../Testing/WheatFollowChecks.cs), registered its four groups in the existing full regression harness, and added `--wheat-test` / `--wheat-input-test` runners. Verification: `dotnet build --no-restore` passed with zero warnings/errors; **8/8** focused/new-and-existing checks passed. Coverage includes all species and babies, exact/outside/vertical range boundaries, Wheat versus Seeds/other items, switching/range loss, stopping and animations, walls, one-block hopping, breeding priority, identical fixed-step outcomes at 30/60/144/360 rendered FPS, item/population/terrain accounting, pause/invalid time, save/load, allocation-free updates, and existing AI/combat/drops/respawning/breeding checks. The scripted DesktopGL `Game1` input test also passed: real number-key selection distinguishes Wheat from Seeds, all four species approach without consuming Wheat, and pausing suspends following. Physical playtesting and the complete non-targeted regression suite were not performed for this focused change. No publishing commands were run; README.md was unchanged.


## Bed sleep presentation and monster safety (2026-11-07)

Replaced the immediate RMB time jump with [BedSleepController.cs](../Gameplay/BedSleepController.cs), a transient four-second, smoothstep fade managed through a new Sleeping game state. Using either half resolves the complete Bed and its facing, puts the camera 0.3 blocks above the head/pillow surface looking toward the foot, and suspends ordinary gameplay/world simulation. The physical player remains at the original position. Completing the fade skips to morning once and restores the original camera position, yaw and pitch; cancelling restores the view without changing world time. Movement/look/mining/placement/inventory input is suspended, and captured mouse motion/held clicks cannot leak into gameplay when waking.

The existing menu renderer draws an always-visible **Leave bed** button after the dark overlay, sharing the same button rendering/style as every other menu. Mouse click, Enter, Escape or E can leave. The ordinary HUD/held model is hidden during sleep independently of F1/F3 state; screenshots still capture the final composed sleeping frame. [WorldTime.cs](../Worlds/WorldTime.cs) now exposes the actual discrete sunlight level, shared with gameplay lighting; sleeping becomes available at level **11 or lower**, once at least three levels have been lost from maximum 14. Brightness and artificial light do not affect this threshold.

All living hostile entities are checked, including behind walls, against a three-dimensional ten-block radius around the entire two-half Bed (nearest collision-box separation). Passive animals do not block sleep. A denied attempt displays exactly `you may not sleep now; there are monsters nearby` for three elapsed seconds; repeated attempts refresh it. A nearby monster or removed/invalid Bed also safely interrupts an ongoing transition. Added the semicolon font glyph and allocation-free notification wrapping for readable status text at smaller sizes.

Focus loss, saving/exiting, death, respawn and world switching restore/cancel the transient camera state. Capturing a session during sleep serializes the original view, and loading resumes normal gameplay at the original player location with the unskipped time. Existing save format 12, Bed IDs/textures/crafting/drops, inventory, health and default respawning remain unchanged. The transition uses elapsed time with bounded checks over at most 36 hostiles and no full-world scans or extra chunk-light/mesh invalidation. Prior Wheat-following changes were preserved. No assets, dependencies or publication outputs were added.

Main files: [Core/Game1.cs](../Core/Game1.cs), [Core/GameState.cs](../Core/GameState.cs), [Gameplay/SurvivalInteractions.cs](../Gameplay/SurvivalInteractions.cs), [Persistence/WorldSave.cs](../Persistence/WorldSave.cs), [Worlds/WorldTime.cs](../Worlds/WorldTime.cs), [Worlds/BlockLighting.cs](../Worlds/BlockLighting.cs), [Worlds/Beds.cs](../Worlds/Beds.cs), and the existing MenuController/Hud/PixelFont/MenuInformation UI components. Added [BedSleepChecks.cs](../Testing/BedSleepChecks.cs) and [BedSleepGraphicsChecks.cs](../Testing/BedSleepGraphicsChecks.cs), registered the four new groups in the existing full harness, and added `--bed-sleep-test` / `--bed-sleep-graphics-test` commands. The earlier lighting Bed-interaction check now verifies the transition rather than requiring an immediate time jump.

Verification: final `dotnet build --no-restore` passes with zero warnings/errors. **6/6 Bed checks**, **8/8 Wheat checks**, and **6/6 lighting checks** passed. CPU checks cover the precise dusk/dawn threshold, all four orientations and both halves, fade progression/completion at 5/30/60/144/360 FPS, exact restoration, cancellation, the spherical ten-block boundary across species/axes/halves, occluded/removed/arriving monsters, saving mid-fade, death, missing Beds, and allocation-free repeated updates. The dedicated real DesktopGL input/graphics check passed with native exit 0: actual RMB entry, blocked gameplay inputs, Leave Bed/Escape/E/Enter, cursor/capture restoration, no click-through mining, visible fade/button at 320x240 and 1280x720, exact sleeping PNG pixels with F1 hidden, morning/return, focus/death/save interruption, and refreshed three-second monster notices. The existing full interface graphics suite also passed with native exit 0, including menus, crafting/inventory, held models, F1/F2/F3, resizing and screenshot texture-binding regressions. Generated fade and status images were inspected; physical-input or extended playtesting was not performed. The complete non-targeted CPU suite was not rerun for this focused update. README.md was not edited; no publishing commands were run.

## In-world command bar (2026-11-07)

Press **T** during ordinary gameplay to open an initially empty command line. Type a slash command and press **Enter** to run it; the bar remains open for subsequent commands. **Escape** returns to gameplay. **Up/Down** recall up to 32 submitted commands; Left/Right/Home/End, Backspace/Delete and Ctrl+A edit the line. Text uses the existing pixel font, wraps help/errors to the viewport, scrolls long input horizontally around the caret, and is capped at 256 characters. Small tinted responses distinguish errors from success without modal dialogs. The interface remains available with F1-hidden HUD and is included in final-frame F2 screenshots. Gameplay simulation, movement, look, interactions, hotbar changes and autosave timers pause while typing; focus loss enters the existing pause menu. Mouse capture and held-button suppression resume safely on closing. Command history/results are transient and reset when another world begins.

Implemented only five commands through [WorldCommands.cs](../Gameplay/WorldCommands.cs):

| Syntax | Behavior |
| --- | --- |
| `/help [give\|spawn\|time\|gamemode\|items [page]\|mobs]` | Syntax/examples, paginated complete obtainable-item names/IDs, and all mob names/IDs. |
| `/give @p <item> [quantity]` | Grant the local player 1–2304 items (default 1). Accept the existing persistent item ID, registry name with underscores, or placeable-block enum name, case-insensitively. Fill compatible stacks first; respect actual stack limits. Preflight all capacity and reject the entire operation without modifying inventory if it cannot fit. Durability-bearing items receive independent identities and full durability. |
| `/spawn <mob> [quantity]` | Spawn 1–32 mobs (default 1), using species names or existing IDs: Pig 0, Cow 1, Sheep 2, Chicken 3, Zombie 4, Skeleton 5, Spider 6. Search safe ground within roughly 3–12 horizontal blocks and 16 vertical blocks of the player; avoid solid/fluid/player/mob intersections and finite boundaries. Search is bounded, stops on failure/cap, and reports the exact number spawned. Hostiles respect the existing 36-mob cap and Peaceful prohibition; passive summons respect the existing 4096-entity safety limit, including reserved respawns. Explicit summons bypass natural darkness/minimum-distance rules. |
| `/time set <0-23999\|sunrise\|day\|noon\|sunset\|night\|midnight>` | Set exact time of day. Native world clock remains gameplay seconds; numeric command ticks map 20:1 to seconds, preserving the 1200-second day. Presets: sunrise 0, day 1000, noon 6000, sunset 12000, night 14000, midnight 18000. Updates lighting/sky through existing dynamic time logic without advancing other simulation. |
| `/time query` | Report the current numeric time of day. |
| `/gamemode <survival\|creative>` | Use the same settings/session pathway as the existing menu, preserving player inventory/equipment and persisting preferences normally. |

Commands are available in either game mode in this single-player game. Unknown commands, malformed arguments, invalid IDs, out-of-range quantities/times, full inventories and unavailable summon positions produce readable errors rather than silent changes. Summoned passive animals use the existing persisted bred/additional-animal flag: they retain normal adult behavior/drops but do not increase natural population targets or schedule replacement on death. Existing naturally generated populations and respawn queues are unchanged.

Added [CommandLineInput.cs](../Input/CommandLineInput.cs), [CommandBar.cs](../UI/CommandBar.cs), and [MobCommandPlacement.cs](../Entities/MobCommandPlacement.cs). Integration changes are limited to [Game1.cs](../Core/Game1.cs), [GameState.cs](../Core/GameState.cs), small internal insertion methods in the existing passive/hostile population owners, [PixelFont.cs](../UI/PixelFont.cs) punctuation, and [MenuInformation.cs](../UI/MenuInformation.cs) controls. Commands reuse the obtainable-item registry, stack insertion, species configuration and existing session/settings/save systems. No new dependencies, persistent IDs, terrain-generation changes, GPU residency changes, or save-format changes: format 12 already preserves granted items/equipment, summoned mobs, population metadata, world time and game mode.

Added [CommandChecks.cs](../Testing/CommandChecks.cs) (seven groups, registered in the full regression suite) and [CommandGraphicsChecks.cs](../Testing/CommandGraphicsChecks.cs), with `--command-test` and `--command-graphics-test` runners in [Program.cs](../Program.cs). Focused checks cover validation without mutation, every obtainable item name/ID, atomic capacity rejection, stack limits/food, independent full-durability tools, numeric/named time, all seven species, collision/fluids/headroom/bounds, failed bounded searches, caps/Peaceful, unchanged respawn targets, persistence and editor behavior. Scripted real DesktopGL verification passed for actual Game1 text/keyboard routing, all commands, paused simulation, capture, held Enter, error pixels, 320x240/800x600/1280x720 layouts, exact composed F2 pixels, saved settings, session save/load and world switching. Saved help images at 320 and 1280 widths were inspected. These use synthetic input, not physical-input playtesting.

Final verification: `dotnet build --no-restore` passed with **zero warnings/errors**; `--command-test` passed **7/7**; `--command-graphics-test` and the existing `--interface-graphics-test` both passed with native exit **0**. The **complete `--self-test` suite passed 204/204**, including the prior Wheat-following and Bed-sleep groups, all four complete generated-world/save/restore cases, compressed and legacy saves, lighting, water, entities, survival/Creative, movement, crafting, inventory, audio and rendering-geometry checks. Expected injected screenshot-file errors in the interface test are intentional failure-path coverage, not actual capture failures. Physical keyboard/mouse playtesting and extended gameplay were not performed. README.md was unchanged; no publishing commands or distribution builds were run.

## Kill command and entity filters (2026-11-07)

Extended [WorldCommands.cs](../Gameplay/WorldCommands.cs) with `/kill @p`, `/kill @e`, and `/kill @e type=<entity>`, plus `/help kill`. Selectors/filter names are case-insensitive. Filters support `mob` (all seven species), `passive`, `hostile`, `player`, `item` (dropped stacks), `arrow`, `falling_block`, and individual species names or existing numeric species IDs: `pig`/0, `cow`/1, `sheep`/2, `chicken`/3, `zombie`/4, `skeleton`/5, `spider`/6. Examples: `/kill @e type=pig`, `/kill @e type=mob`, `/kill @e type=item`. Invalid selectors, types, duplicate/trailing arguments and malformed filters fail before any state changes. Feedback reports affected entity counts (an item stack counts as one entity).

`/kill @p` and `type=player` explicitly bypass Creative immunity, armor, difficulty and damage invulnerability, without wearing armor or changing ordinary damage rules. [Player.cs](../Gameplay/Player.cs) provides a small internal command-death operation; the existing idempotent session death path handles cursor, crafting inputs, inventory, armor, drops and movement. [Game1.cs](../Core/Game1.cs) immediately transitions to the Death screen after execution and preserves exceptional undropped-item warnings even when death was already handled synchronously. Ordinary respawn/dead-save automatic respawn behavior remains intact; no starter items are granted.

Filtered mob kills go through the existing passive/hostile `Hit` paths, preserving species loot, sheared/baby exceptions, sounds, removal and natural 30–60-second replacement scheduling. Explicitly summoned/bred animals still do not create natural replacement targets. If an exceptional item-entity limit prevents normal loot insertion, those mobs remain alive and the command reports the failed count instead of silently deleting loot or claiming every target died.

Unfiltered `/kill @e` is intentionally a complete entity wipe: clear existing drops first, kill mobs/player through their normal death bookkeeping, then clear newly produced death loot as well. All living mobs, the player, dropped item entities, arrows and active falling Sand/Gravel are removed. Natural population targets/pending respawns remain valid, so naturally killed animals can be replenished after gameplay resumes. `type=item`, `type=arrow` and `type=falling_block` remove only those transient entity collections through small internal owner APIs in [DroppedItems.cs](../Entities/DroppedItems.cs), [Projectiles.cs](../Entities/Projectiles.cs) and [FallingBlockSimulation.cs](../Worlds/FallingBlockSimulation.cs). Falling-entity removal intentionally deletes their carried blocks; it clears active collision-column indexes so they cannot later settle or reappear. It does not delete placed terrain or pending terrain-update checks. No full-world block scans, mesh changes, asset changes, new IDs or save-format changes were added.

Added [KillCommandChecks.cs](../Testing/KillCommandChecks.cs) and registered four additional groups through the existing command/full-suite harness. Extended [CommandGraphicsChecks.cs](../Testing/CommandGraphicsChecks.cs) to exercise actual command routing for sheep-only kills, Creative kill-all, immediate Death/cursor state, respawning without regenerated loot, player-only normal death drops and saving from the death screen. Input is synthetic; no physical-input playtesting was performed.

Verification: final `dotnet build --no-restore` passed with **zero warnings/errors**. `--command-test` passed **11/11**, including the existing ordinary death/respawn check invoked by the new player-death tests. `--command-graphics-test` passed with native exit **0**, covering the actual synthetic Game1 acquisition/command/death/respawn path and composed screenshots. Existing `--survival-test` passed all **9** groups (equipment, recipes, mining, containers, melee, projectiles, persistence, ores and progression); `--wheat-test` passed **8/8**, including passive combat/drops and original population/respawn/breeding behavior. `git diff --check` passed. The full non-targeted suite was not rerun for this extension; its earlier **204/204** result above predates `/kill`. No README.md edits, publishing commands or distribution builds were made. Manual typing/playtesting remains recommended.

## Q / Shift+Q item dropping (2026-11-07)

Added **Q** to drop exactly one item and **Left or Right Shift+Q** to drop the entire source stack. During gameplay the source is the actual selected hotbar slot. In an inventory/container interface, a nonempty cursor-held stack takes priority; otherwise the current mouse position selects a real inventory/hotbar, armor, crafting-input, Chest or Furnace slot. Real Furnace outputs may be dropped, while crafting output previews and Creative browser catalog entries are excluded: Q does not craft, grant catalog items, or create copies of previews. Empty slots/outside areas do nothing. The inventory stays open after dropping. Holding Q does not auto-repeat; each release/press performs one action, independently of simulation/render frame rates. Q typed in the command bar and Q in paused/menu states do not drop gameplay items.

[Game1.cs](../Core/Game1.cs) handles the key edge in gameplay or passes it to [InventoryScreen.cs](../UI/InventoryScreen.cs) with the existing Shift state. The interface hit-tests the current layout rather than a stale rendered hover/tooltip; a Q action takes priority over simultaneous mouse transfers to prevent double operations. Successful gameplay drops cancel pending mining/bow use and play the existing Drop sound; interface drops use the same existing sound and failure notice. No movement, selection, placement, mining, or ordinary mouse-click conventions were changed.

[WorldSave.cs](../Persistence/WorldSave.cs) reuses safe nearby [DropPlacement.cs](../Entities/DropPlacement.cs), `DroppedItems.TrySpawn` and the existing one-second deliberate pickup delay. Source contents change only after successful item creation. [Inventory.cs](../Inventories/Inventory.cs) now supports a single-item cursor drop while preserving the cursor's original return slot until empty. The existing outside-left-click drop still defaults to the whole cursor stack. All paths preserve stack limits, worn durability and equipment instance IDs; unstackable items drop once under either shortcut. No save format, item IDs, assets or world simulation changes were needed. Updated the existing Controls information in [MenuInformation.cs](../UI/MenuInformation.cs).

Added [DropControlChecks.cs](../Testing/DropControlChecks.cs), four groups registered in the complete regression harness, and [DropControlGraphicsChecks.cs](../Testing/DropControlGraphicsChecks.cs). New runners: `--drop-control-test` and `--drop-control-graphics-test`. CPU coverage includes selected/cursor quantities, Survival/Creative, worn equipment identity, cursor return, hovered selection across 320x240/800x600/1280x720 layouts, armor/crafting/Chest/Furnace contents, preview/browser exclusion, blocked/empty/dead-source safety and save/load quantities/metadata/pickup delays. The scripted DesktopGL test passed with native exit 0: actual Game1 Q and both Shift paths, no held-key repeat at 30/60/144/360 render rates, hovered/cursor priority, interface staying open, command/pause isolation, nonstackable items, interface rendering and saved item accounting. Input was synthetic; physical-input playtesting was not performed.

Verification: final `dotnet build --no-restore` passed with **zero warnings/errors**. `--drop-control-test` passed **4/4**, including the pre-existing full-cursor manual-drop/pickup-delay regression; `--drop-control-graphics-test` passed with native exit **0**. The existing `--crafting-test` passed, and `--command-test` passed **11/11**, including kill/death/cursor/crafting item accounting. `git diff --check` passed. The complete non-targeted suite was not rerun for this focused control addition. No README.md edits, publishing commands or distribution builds were made.

## World creation rules and locked cheats (2026-11-07)

Added three creation controls: **Allow Cheats ON/OFF**, **Difficulty Peaceful/Easy/Normal/Hard**, and **Gamemode Survival/Creative**. New-world defaults are cheats **OFF**, **Normal**, **Survival**. All three are selectable before creation, including choosing Creative or Peaceful with cheats off; those selections become that world's fixed rules afterward. Controls support mouse clicks and keyboard navigation/Left/Right/Space/Enter. The generation task captures the selections before starting and saves them in the initial world. [WorldCreationLayout.cs](../UI/WorldCreationLayout.cs) adapts compact layouts with side-by-side name/seed fields and a row of three labeled choices; the Massive-only performance notice and Create/Back buttons remain visible without overlap at 320x240 and larger sizes.

[World.cs](../Worlds/World.cs) owns AllowCheats, SavedDifficulty and SavedGameMode. [Game1.cs](../Core/Game1.cs) restores all active-world values on entry, independently of the previously played world's rules, and resets inactive menu defaults when returning to the main menu. [MenuController.cs](../UI/MenuController.cs) keeps the existing Settings difficulty/mode controls present but grey and noninteractive when no world is active or its cheats are off. Mouse, Left/Right, Space and Enter cannot activate disabled choices; FPS, brightness, bobbing, audio and informational menus remain usable. Cheats-on worlds can change difficulty/mode immediately using the existing settings/session pathway, including Peaceful hostile removal and Creative behavior. There is no post-creation cheats toggle.

Enforcement is also below the UI: [WorldCommands.cs](../Gameplay/WorldCommands.cs) rejects every command for cheats-off worlds, and pressing T in ordinary gameplay displays a short disabled notice rather than opening command entry. [GameSession.ApplySettings](../Persistence/WorldSave.cs) restores locked world values before applying attempted settings, preventing an indirect mode/difficulty change while still allowing presentation settings changes. Mode/difficulty remain active-world runtime values but are no longer read from or written to application-wide settings JSON by [GameSettings.cs](../Core/GameSettings.cs). Existing global FPS/audio/brightness/View Bobbing preferences and their storage path are preserved. Switching worlds cannot transfer mode/difficulty to the next save.

Compressed save **format 13** extends the existing required environment record from 10 to **12 bytes**, retaining time, mode and lighting-rules bytes and appending one validated allow-cheats byte (0/1) and one difficulty byte (0–3). Existing chunk compression, checksums, bounds, temporary-file/atomic replacement, block/entity IDs and every other gameplay payload remain unchanged. All pre-13 saves (raw v1–10, compressed v11 and v12) default to **cheats ON, Normal, Survival**, even if a v12 file previously stored Creative. V12 time is retained; formats lacking time retain the existing morning default. No terrain, inventory, player pose, health, entities, population targets/timers or other state is regenerated. Once saved as v13, a world's chosen rules persist normally instead of being reset again. Updated [SAVE-FORMAT.md](../Persistence/SAVE-FORMAT.md); an old world's rename/resave also retains the migrated rules.

Added [WorldRuleChecks.cs](../Testing/WorldRuleChecks.cs), three groups registered in the full existing harness, and [WorldRuleGraphicsChecks.cs](../Testing/WorldRuleGraphicsChecks.cs), with `--world-rules-test` and `--world-rules-graphics-test` runners. CPU checks cover all 16 combinations of cheats/difficulty/mode, exact save/load, command gating, backend locks, global preference separation, genuine generated v12 fixtures with all old mode markers, v11/v10 migration, exact legacy payload hashes, one-time migration and corruption with repaired checksums. Existing version/legacy/settings assertions were updated for the explicitly requested new behavior, keeping their original terrain/state/integrity checks. Scripted DesktopGL testing actually creates a Small world with cheats off/Hard/Creative and verifies the asynchronous creation selections, empty inventory, greyed Settings, mouse/keyboard locks, other graphics controls, T denial, live allowed-world changes, isolated world switching, saving/loading and inactive main-menu Settings. Creation images at 320x240, 640x480 and 1280x720 and locked Settings images at 320x240 and 1280x720 were generated; compact creation/locked screenshots were inspected. Input was synthetic, not physical playtesting.

Final verification: `dotnet build --no-restore` passed with **zero warnings/errors**; all **215/215** complete `--self-test` regression groups passed, including all-size generation/streamed restoration, compressed saves, older formats, height migration, lighting, prior command/kill/drop controls and gameplay. All three focused world-rule groups passed again after the final layout adjustment preserving the original wide-screen notice font. `--world-rules-graphics-test`, the existing `--interface-graphics-test` and `--command-graphics-test` each passed with native exit **0**. These cover actual synthetic creation/locked/enabled interactions, independent rules, commands and deaths, menu/inventory/rendering behavior, and exact composed F1/F2 screenshot pixels. The interface suite's injected screenshot-write errors are expected failure-path tests. Final responsive creation images were inspected; `git diff --check` passed. Physical-input or extended manual playtesting was not performed. README.md remained unchanged; no publishing commands or distribution builds were run.

## Faster mobs and passive obstacle choices (2026-11-07)

Increased all seven species' ordinary walking speeds in [MobDefinitions.cs](../Entities/MobDefinitions.cs), keeping them below the player's unchanged **4.3 blocks/second** normal walking speed:

| Species | Before | After (blocks/second) |
| --- | --- | --- |
| Pig | 0.8 | 3.6 |
| Cow | 0.7 | 3.4 |
| Sheep | 0.75 | 3.5 |
| Chicken | 0.9 | 3.7 |
| Zombie | 1.6 | 3.5 |
| Skeleton | 1.5 | 3.4 |
| Spider | 2.0 | 3.8 |

Walking speeds are now approximately 79–88% of the player's speed. Existing idle/wander durations, distance-based walking animation, swimming slowdown, damage, knockback, attack cooldowns, population targets/respawns, simulation/activation ranges and all other species data remain unchanged. Existing saved mobs immediately use the new registry speeds without a format change or respawning/regenerating them.

[PassiveMob.cs](../Entities/PassiveMob.cs) now gives unsteered, grounded Pig/Cow/Sheep/Chicken wandering a **50/50 jump-or-turn choice** at an obstacle no more than one block above their feet. A bounded local probe uses actual block collision shapes, verifies jump headroom and clearance at the raised forward position, and rejects taller walls, 1.5-block Fences, low ceilings and finite-world edges. Jumping uses the existing 6.5 vertical impulse and gravity 18, preserving the chosen direction through the airborne portion. Choosing not to jump turns roughly backward with up to 45 degrees of random variation and continues wandering. A half-second decision cooldown prevents per-frame rerolls/spinning when enclosed or caught in a corner. Existing Wheat/breeding steering and hostile pursuit/climbing retain their prior obstacle-hop rules; swimming/shore behavior is preserved. The helper uses stack-allocated collision boxes and local cell queries only, with no terrain scans, allocations or mesh changes per animation frame.

The increased speed exposed an existing final-step overshoot in Wheat following. [PassiveMobPopulation.cs](../Entities/PassiveMobPopulation.cs) now limits the final steering displacement to the remaining distance before the existing two-block stopping boundary. This preserves the original stopping-distance tests without loosening their tolerance; normal approach speed remains the species' new full walking speed.

Added [MobMovementChecks.cs](../Testing/MobMovementChecks.cs) and registered four new groups in the existing full regression harness. `--mob-movement-test` runs these plus existing species/Pig movement, damage, water/collision, cache equivalence, Wheat hopping/stopping and respawn-accounting checks. Across 48 seeds, every tested adult/baby species produced **23 jumps / 25 turns** over both full Stone and sub-block Farmland obstacles, without penetration. Checks cover actual speed measurements, completed traversal versus away turns, tall barriers/headroom/Fences/edges, bounded enclosed retries and identical results at 30/60/144/360/997 rendered FPS. `--mob-movement-graphics-test` runs the existing mixed-mob and Pig DesktopGL suites.

Verification: final `dotnet build --no-restore` passed with **zero warnings/errors**; movement checks **10/10**, Wheat following **8/8**, gameplay refinements **10/10**, and existing hostile-spawn safeguards/compatibility checks passed. Both existing mob graphics suites passed with native exit **0**, covering models, gait/hurt animation, depth/state preservation, screenshots, actual synthetic input combat/eating, deaths, respawn timers and persistence. After the Wheat stopping correction, the real Game1 selected-Wheat/Seeds input and pause check also passed (synthetic input, native exit 0). No existing tests were weakened. The full non-targeted world-generation regression suite was not rerun for this focused movement change. Physical-input/subjective movement-feel playtesting was not performed. No README.md edits, new assets, dependencies, save-format changes, publishing commands or distribution builds were made.

## Uniform mob walking speed correction (2026-11-07)

Following playtesting feedback, set ordinary WalkSpeed to **1.5 blocks/second for all seven species** (Pig, Cow, Sheep, Chicken, Zombie, Skeleton and Spider) in [MobDefinitions.cs](../Entities/MobDefinitions.cs), superseding the previous 3.4–3.8 tuning. Preserved the existing random low-obstacle jump/turn behavior, Wheat stopping correction, swimming modifiers, knockback, lunges, animations and other gameplay rules. Updated [MobMovementChecks.cs](../Testing/MobMovementChecks.cs) to require and measure 1.5 blocks/second rather than the former near-player-speed range. No save-format changes or world regeneration are needed.

Verification: `dotnet build --no-restore` passed with zero warnings/errors; `--mob-movement-test` passed **10/10** and `--wheat-test` passed **8/8**, including obstacle traversal, clearance, deterministic frame-rate handling, collision, following/stopping and population accounting. No additional runtime/manual playtesting or full non-targeted suite was performed for this value-only correction. README.md was unchanged; no publishing commands were run.

## Overnight gameplay, building, climate and presentation update (2026-11-08)

Implemented the requested features sequentially within the existing finite-world, 120 Hz simulation, inventory, compressed persistence and bounded mesh-residency architecture. README.md was deliberately left untouched. No new dependencies, publishing commands, distribution builds or Git commits were introduced.

### Block-edit hitch investigation and correction

The confirmed CPU bottleneck was overlapping full lighting-neighborhood rebuilds: one block edit invalidated nearby cached pages, and each page independently rebuilt its overlapping 46x46x128 light field. The reproducible Small-world lighting benchmark initially measured **37.78 ms per attempted alternating edit and 54 neighborhood builds**. Chunk vertex buffers also used ordinary replacement uploads, allowing unnecessary synchronization with previously submitted GPU work.

[BlockLighting.cs](../Worlds/BlockLighting.cs) now coalesces edits by chunk and incrementally relaxes the affected sunlight/block-light field from cached values and recomputed direct-light/emission bases. The region includes an unchanged boundary halo; source removal cannot sustain itself through a stale light cycle. Missing pages use the exact full-field fallback. Only pages with changed light dirty their terrain/water geometry. Remote edits retain revisions without computing invisible lighting; bulk edits have a bounded fallback. [WorldRenderer.cs](../Rendering/WorldRenderer.cs) flushes pending lighting changes independently of HUD/actor queries, including Furnace light changes. [ChunkMesh.cs](../Rendering/ChunkMesh.cs) uses reusable DynamicVertexBuffer storage with Discard uploads. Light levels, propagation rules, mesh residency, fog and rendering distance remain unchanged.

The corrected Debug CPU benchmark measured approximately **3.12 ms/edit with zero neighborhood rebuilds**. The actual DesktopGL edit prepare/upload scene improved from approximately **18.98 ms mean / 20.30 ms maximum** after the first optimization to **4.39 ms mean / 6.06 ms maximum** with the final incremental path. These are CPU timings, including upload submission, not GPU execution time or driver VRAM measurements; concurrent test load varied. Exact cold-cache comparisons cover source insertion/removal, opacity changes, water/leaves, seams and randomized edit sequences.

### Presentation, Creative browser and commands

- [FirstPersonRenderer.cs](../Rendering/FirstPersonRenderer.cs) displays a rectangular 3D skin/sleeve arm when the actual selected hotbar slot is empty. Occupied slots retain their existing held-item transforms and textures. [ViewModelSwing.cs](../Gameplay/ViewModelSwing.cs) adds a smooth 0.32-second camera-space arc for mining/punching and successful placement. Menus, HUD hiding and pause suppress/reset the view model; camera aim and player physics are unaffected.
- [BlockParticles.cs](../Worlds/BlockParticles.cs) and [ParticleRenderer.cs](../Rendering/ParticleRenderer.cs) use a fixed 384-particle pool for textured break debris and small real-landing bursts. Particles update only during gameplay, expire, and do not dirty chunk meshes.
- [SkyRenderer.cs](../Rendering/SkyRenderer.cs) draws slowly drifting, seeded blocky clouds above terrain using a bounded nearby grid, daytime tint and fog.
- [CreativeCatalog.cs](../Inventories/CreativeCatalog.cs) sorts the complete registry-derived catalog into block groups, all five tools together within each tier (including Hoes and Obsidian), and equipment sets. [InventoryScreen.cs](../UI/InventoryScreen.cs) adds a focused, case-insensitive name/ID search field, filtered scrolling and safe grants. Search text does not trigger E/Q gameplay shortcuts. Catalog ordering does not change persistent IDs or inventory ownership.
- [CommandCompletion.cs](../Input/CommandCompletion.cs) and [CommandLineInput.cs](../Input/CommandLineInput.cs) implement context-aware **Tab** completion and cycling, **Shift+Tab** reverse cycling, token/caret handling, item names, species, selectors, time presets and existing command grammar. Numeric commands remain supported. `/kill @e type=snowball` is integrated without conflating Snowballs with Arrows.

### Signs, slabs and stairs

[BuildingBlocks.cs](../Worlds/BuildingBlocks.cs) centralizes metadata and actual collision/selection geometry. Wooden and Cobblestone Slabs support top/bottom placement and combining into a double slab; mining a double returns two original slabs. Stairs support four facings, upright/upside-down placement, straight sections and automatically joined inner/outer corners. Placement considers the hit height, clicked face and camera orientation, including collision changes to adjacent stairs and mob/player exclusion. Partial blocks provide proper full-top support checks; Sand/Gravel landing on a lower partial surface safely become one collectible block item instead of floating or being lost.

Signs are non-solid, standing or wall-mounted, and have four editable lines of up to 24 printable characters each. Placement opens [SignEditor.cs](../UI/SignEditor.cs); right-clicking an existing sign edits it. Enter/Up/Down select lines, Backspace edits, and Escape/Done returns to gameplay. Normal simulation and input capture are paused while editing. Sign text persists and is rendered on the board with the existing pixel font. Support loss produces exactly one Sign under normal support-drop rules.

Recipes added to the existing centralized matcher:

- Six Planks in two rows of three, with a Stick below the middle: **3 Signs**.
- Three Planks or three Cobblestone in one horizontal row: **6 matching Slabs**.
- **Three** Planks or Cobblestone in a 2x2 L, including the mirrored L: **4 matching Stairs**. The three-ingredient count follows the request; it is intentionally different from Minecraft's six-ingredient staircase.
- One Iron Ingot and one Flint, **shapeless**: one full-durability Flint and Steel.

Building faces crop the existing material textures to their physical face sizes. The Sign uses Plank texture subregions and an offline-baked copy of the existing UI font, one quad per character. No full texture is stretched across a slab edge or sign post. No starter items are added; worlds still begin with empty inventories.

### Eggs, crops, cooking and dungeons

Adult Chickens attempt to lay an Egg every randomized **270-330 gameplay seconds**, succeeding with **50% probability**. Eggs stack to 64. Babies do not lay; failed item-entity insertion keeps the pending egg and retries. Timers persist and pause with gameplay.

Carrots and Potatoes plant on existing Farmland and use seven non-solid # growth stages, existing hydration/growth scheduling and produce harvests. Immature crops return one produce item, mature crops 2-4. Raw Carrots restore **3 HP**, Potatoes **1 HP**, Baked Potatoes **5 HP**, capped without consumption at full health. Furnace Potato -> Baked Potato takes **10 seconds**, Smoker **5 seconds** with ordinary fuel/input/output accounting. No existing food behavior was changed.

[DungeonGenerator.cs](../Worlds/DungeonGenerator.cs) chooses bounded deterministic candidates from existing cave paths, rejects sealed solid-stone sites, fluids, Bedrock, unsafe footing, spawn protection and boundaries, and preserves an opening to the cave. Rooms have **5x5x5 interiors**, mixed Cobblestone/Mossy Cobblestone shells, **1-3 Chests**, and randomized iron equipment/ingots, String, Bread, Carrots, Potatoes, Arrows, Coal, Apples and Sticks. Mossy Cobblestone is ordinary mineable/placeable stone with no crafting recipe. Target room budgets are **2/8/32/128** for Small/Normal/Large/Massive, with bounded suitability retries; generated Small and Large probes achieved 2 and 32. Dungeons are only generated in new worlds and never repopulate on load.

### Climate, weather, snow and mountains

[Climate.cs](../Worlds/Climate.cs) provides seeded broad climate patches: Temperate, Desert and Snowy Forest. Deserts use supported Sand over Stone and exclude ordinary grass-based decorations; snowy forest patches increase tree density and add non-colliding **3/16-block Snow** on exposed terrain/canopies. Existing worlds retain their terrain and temperate climate identity.

Regional weather chooses bounded circular areas, skips Desert entirely, rains in Temperate areas and snows in Snowy Forest. Storms last **120-240 active seconds**, with randomized dry intervals and roof exposure checks. Only eight nearby snow-column attempts per second can add Snow; there are no per-frame whole-world weather scans. Weather scheduling, region and RNG persist. Snow itself has no physical collision, has a shallow selection shape, and drops one Snowball only when mined with a Shovel. Snowballs stack to 16; an RMB press throws one, using shared swept projectile collision and knockback without damage. Survival consumes exactly one, Creative preserves inventory.

[TerrainGenerator.cs](../Worlds/TerrainGenerator.cs) preserves the old rolling basis and adds occasional isolated, broad but steep-shouldered mountain peaks for new-world generation, with exposed Stone on steep/high sides and a protected spawn. Natural peaks reach up to Y=121, leaving height for trees. Mountains are seeded, irregular and deliberately avoided by water footprints plus a blending margin: this prevents newly steep shoulders from cutting existing water shorelines. Pond/river/lake frequency and algorithms retain their previous targets and generally gentle placement rules. Actual full-world seed-173 generation retained **64 ponds / 4 rivers / 3 lakes in Large** and **256 ponds / 12 rivers / 8 lakes in Massive**. Several terrain-field seeds cover all biomes, highlands and actual two-block cliff gradients. Existing saved terrain is never regenerated.

### Fire and burning

[FireSimulation.cs](../Worlds/FireSimulation.cs) owns sparse scheduled flames: **4,096 active maximum**, **64 due updates per simulation tick**, one-second flame ticks, 9-18 second lifetimes, and conservative **6% spread attempts per flame tick** onto nearby flammable material. Logs, Leaves, Wool and wood-derived building blocks burn; **Chests are excluded**. Rain reaching a flame or adjacent Water extinguishes it, and LMB extinguishes without drops or tool wear. Lava contact queues nearby flammable-block ignition without scanning the world. Flint and Steel costs one of its **64 durability** on successful Survival ignition only.

[BurningStatus.cs](../Gameplay/BurningStatus.cs) and [EnvironmentalHazards.cs](../Gameplay/EnvironmentalHazards.cs) apply **1 HP/second for 9 seconds** after Fire contact, refreshing on renewed exposure. Water/rain extinguish immediately. Exposed hostile mobs ignite in bright direct sunlight; passive mobs do not ignite merely from sunlight. Existing difficulty/Armor and Creative invulnerability rules remain in force. Fire does not add a second contact-damage source on top of Lava's existing 2 HP/second. Actor fire updates use the fixed simulation; mob exposure is budgeted to four checks/second. Death/drop/population handling remains centralized, without duplicate kills or fire knockback. Fire and entity burn timers persist; the temporary fire-spread random sequence may restart after loading. [BurningRenderer.cs](../Rendering/BurningRenderer.cs) draws bounded nearby flame cutouts on burning mobs.

### IDs, assets and persistence

Old block IDs 0-62 and item IDs 256-327 are unchanged. Appended block IDs: 63 Wooden Slab, 64 Cobblestone Slab, 65 Wooden Stairs, 66 Cobblestone Stairs, 67 Sign, 68/69 internal double slabs, 70 Mossy Cobblestone, 71-77 Carrot stages, 78-84 Potato stages, 85 Snow, 86 Fire. Appended item IDs: 328 Egg, 329 Carrot, 330 Potato, 331 Baked Potato, 332 Flint and Steel, 333 Snowball. Internal double slabs, crop stages, Snow and Fire are not independent Creative catalog items.

Original new pixel artwork was generated once, stored with its source and import script, and packed into unused atlas positions. Existing art was preserved. [survival-additions-artwork.md](../Content/Artwork/survival-additions-artwork.md) documents generation, source files, offline import and precise tile assignments: item tiles 74-79, terrain 60-76 and existing-font glyphs 80-174. MGCB/runtime asset names, point filtering and screenshot texture restoration remain unchanged. No image generation runs during gameplay/build.

Compressed save **format 14** retains the validated version-10 core, Zstandard level 3, environment/rules section, streaming chunk groups, checksums and atomic temporary-file replacement. New required feature section 5/schema 1 stores sign text, egg timers, climate/weather, Snowballs, actor burn states and flame deadlines. It is split into <=1 MiB compressed frames with a 16 MiB decoded feature budget. Existing structure metadata stores stair/slab/sign orientation; no per-block metadata arrays were added. Validation rejects missing/duplicate sign/fire state, invalid timers, IDs, projectile totals, flags and trailing data. The full layout is documented in [SAVE-FORMAT.md](../Persistence/SAVE-FORMAT.md).

Formats 1-13 remain readable, including legacy height migration and all prior inventory, equipment, mob, population, fluid, container, vegetation and falling-block state. Version-13 rules remain intact; pre-13 rules retain the prior documented migration policy. Old worlds receive no new terrain, biomes, dungeons, items or regenerated animals. Their Chickens gain normal egg timers; old worlds can use all new crafted/obtained blocks and items. Authoritative state is restored only after checksums validate. Saving upgrades the file safely; older game binaries cannot read new v14 saves.

### Final verification and measured limits

Both `dotnet build --no-restore` and `dotnet build -c Release --no-restore` passed with **zero warnings and errors**. Release was built for local verification only; no publish/distribution commands were run. The complete existing `--self-test` suite passed **237/237 groups**, including the 18 added groups and full Small/Normal/Large/Massive creation, legacy migration, compressed round trips, exact streamed block hashes, water shapes/stability, ores, populations, inventory, movement, UI, lighting and prior gameplay. Following the last presentation/lifecycle refinements, the focused new checks passed again (**6/6 presentation/lighting/catalog groups, 12/12 gameplay groups**), as did **13/13 completion** and **6/6 lighting** groups.

The complete Release `--graphics-test` finished with native exit **0**, including audio, Creative Door collision/placement, all inventory/held models, all mob models/animations, terrain/water, gravity, UI/crafting, repeated/alternating F1/F2/F3, exact PNG pixels, resizes, injection of screenshot-write failures, Large/Massive mesh eviction/edit/re-entry and GPU resource cleanup. Older graphics fixtures were corrected to select their per-world Creative mode, use the reordered catalog and derive the atlas icon count from the registry; their original collision/pixel/state assertions were retained. Separate lighting, sleep, commands, world-rule navigation, Q-drop and Wheat-following DesktopGL checks also passed.

The new `--overnight-graphics-test` passed again on the final code: real Game1 synthetic LMB mining/swing/particles, RMB Sign editing, sign text/lifecycle, Creative search/grants, Tab completion, arm/held switching, crops, snow, Fire and burning Cow models, Snowball rendering, rain, pause, natural Small generation, resized browser layouts and safe saving. Closing the Sign editor explicitly clears its World reference, so it cannot retain a previously edited Massive world's block arrays after a world switch. Saved render images of the arm, signs, stairs, crops, Snowballs, Fire, snowy forests and mountains were inspected. Physical keyboard/mouse input and extended manual gameplay were **not** tested.

A final isolated run measured **3.05 ms per attempted Debug lighting edit, zero full neighborhood builds** (original 37.78 ms/54 builds). The cold Release CPU-only run measured 4.36 ms/edit; first-use JIT/setup is included in these short samples. In the warmed real DesktopGL scene, final Release edit prepare/upload submission averaged **0.91 ms**, maximum **1.10 ms**. These CPU figures are not GPU timer queries. Both modified atlases were compared with HEAD: **zero changed pixels outside the new assigned tiles**, including preservation of the user's existing artwork.

Full new-world seed-173 checks preserved water counts: Small **4/0/0**, Normal **16/0/0**, Large **64/4/3**, Massive **256/12/8** ponds/rivers/lakes. A separate final Release Massive probe generated **128 dungeons in 11.92 seconds** and passed the unchanged water-placement/shoreline assertions. Debug full-world generation/check/save took approximately 13 seconds for Large and 53 seconds for Massive under the test load; those are different configurations/workloads and are not a before/after generation benchmark.

Final isolated Release `--gameplay-performance-test` runs used actual Game1 update/draw, seed 173, 1920x1080, uncapped rendering, the unchanged 120 Hz simulation, synthetic input and all normal stored populations. Each phase lasted 15 seconds, 30 seconds per world, on the available NVIDIA GeForce GTX 970 DesktopGL device:

| World / phase | Average FPS | p95 frame ms | Mean Update / Draw CPU ms | Resident chunks | Estimated terrain buffers |
| --- | ---: | ---: | ---: | ---: | ---: |
| Large, stationary turns | 1308.8 | 1.09 | 0.022 / 0.712 | 1373 | 301.3 MiB |
| Large, walking turns | 1115.4 | 1.26 | 0.021 / 0.799 | 1487 | 326.4 MiB |
| Massive, stationary turns | 1061.7 | 1.28 | 0.064 / 0.773 | 1373 | 326.2 MiB |
| Massive, walking turns | 1029.1 | 1.24 | 0.060 / 0.800 | 1482 | 352.3 MiB |

Large retained **512** passives, Massive **2048**; hostile spawning remained active under ordinary rules. Final water/lava frontiers were **0**, and there were no terrain rebuilds in the sampled final frames. Walking phases allocated approximately **383/384 managed bytes per rendered frame**. Sampled process working sets were about **729/1170 MiB**; these are whole-process RAM snapshots, not peaks. Terrain buffer figures are estimated live vertex storage, **not driver-reported VRAM**; water/texture/driver allocations are separate. The independent lake views used up to about 296 MiB terrain and 1.76 MiB water estimates, with resident meshes bounded at roughly 1,400 rather than Massive's 16,384 total chunks.

These are short representative scenes, not promises for every camera, dungeon, fire cluster or hardware configuration. Rain/fire/particles were exercised in focused graphics checks; the 30-second gameplay benchmarks did not wait for naturally scheduled storms or egg cycles. Recommended manual checks: subjective arm swing/particle/cloud appearance, stairs and slab placement while building, sign readability, five-minute egg cycles, dungeon exploration/loot balance, crop progression, regional rain/snow, Fire spread/extinguishing/sunburn over several minutes, and repeated saves/world switches during those events. No known failing automated check remains. `git diff --check` passed; README.md is unchanged.

## Sign font separation, larger text, diagonal signs and stronger surface fire (2026-11-08)

The previous sign font was inappropriately stored in terrain-atlas tiles 80-174. Moved those **95 complete 16x16 tiles / 24,320 pixels** into independent [Content/UI/text.png](../Content/UI/text.png), preserving every RGBA value and original grid coordinate, including transparent RGB values. Those terrain tiles are now clear; every terrain pixel outside them was verified unchanged. [ExtractSignText.ps1](../Tools/ExtractSignText.ps1) performs the one-time extraction, verifies both saved PNGs against the original pixels and refuses to overwrite an existing text atlas. The concatenated original/migrated glyph pixel SHA-256 is `08f9b8a85e39d46a6273e95a2d27461250934f617232586dc7e344a3224f7c14`. This was a direct copy, with no image regeneration, resampling or filtering.

Updated [Content.mgcb](../Content/Content.mgcb) and [TextureAtlas.cs](../Rendering/TextureAtlas.cs) to build/load `UI/text` with the existing crisp texture settings. [ImportSurvivalArtwork.ps1](../Tools/ImportSurvivalArtwork.ps1) no longer writes font data into terrain.png. [survival-additions-artwork.md](../Content/Artwork/survival-additions-artwork.md) documents the current asset ownership. Existing procedural UI font rendering never sampled the terrain glyph tiles and is unchanged.

[ChunkMeshBuilder.cs](../Rendering/ChunkMeshBuilder.cs) now emits glyphs into a separate reusable text vertex array, with **one quad per character per board side**. [ChunkMesh.cs](../Rendering/ChunkMesh.cs) uploads a small separate DynamicVertexBuffer only in chunks containing text, releases it when text is cleared, includes it in all live-buffer/vertex estimates, and disposes it with the chunk on eviction/world switching. [WorldRenderer.cs](../Rendering/WorldRenderer.cs) draws these batches with the dedicated font texture and existing flat-lighting/fog/alpha-test/depth conventions. The terrain texture is explicitly rebound afterward; every subsequent frame also restores the appropriate binding. There is no per-frame full-world Sign scan or new CPU mesh cache.

Normal short sign glyphs increased from **1/160 to 1/64 block per font pixel**, a **2.5x** size increase. Four lines have 0.12-block spacing and fit within the existing board. Long lines shrink only as necessary to stay inside 0.94 blocks of width, preserving all existing text and the 24-character limit. No sign text, board dimensions, collision behavior or editing controls were discarded or changed.

Standing Signs now snap to **eight directions at 45-degree intervals** using actual placement yaw. Wall Signs remain cardinal and flush with their supporting faces. Their shared model/text transform uses a new half-cardinal flag in bit 3 of the existing structure-facing byte; low two bits retain cardinal meaning, and existing unused bit 2 on older Signs remains ignored. Reader and writer validate the Sign-specific expanded range. Save format **14**, byte layout, block/item IDs and all old Sign orientations/text remain compatible without migration or terrain changes. Updated [SAVE-FORMAT.md](../Persistence/SAVE-FORMAT.md). Selection bounds now transform all eight box corners correctly rather than only two opposite corners, preventing diagonal boards from having clipped targeting bounds.

Fire block geometry no longer uses the vegetation X-shaped cross. It uses double-sided, texture-mapped sheets whose lower edge attaches near a burning/supporting wall face and whose upper edge tilts **0.32 blocks outward over 0.90 blocks of height** (about 20 degrees). All four directions are derived from neighboring blocks. Floor fires use four low outward-leaning perimeter sheets rather than planes through the center; ceiling fires reflect that arrangement. Existing entity-burning overlays, artwork, fire damage, duration and extinguishing behavior remain unchanged.

[FireSimulation.cs](../Worlds/FireSimulation.cs) increases the centralized spread chance from **6% to 25% per one-second gameplay tick** and searches actual adjacent flammable fuel instead of wasting most rolls on Air. A flame can still create **at most one** new fire per tick. The **4,096 active-fire limit / 64 due-update budget**, local neighbor queries, Chest immunity, rain/water extinguishing and fixed-gameplay timing are retained. Across 48 deterministic focused test seeds, **32 sources spread within four active seconds**. This is deliberately more aggressive; extended forest/building fire balance remains a manual-playtesting recommendation.

Added [SignFireChecks.cs](../Testing/SignFireChecks.cs), registered three additional groups in the full harness and exposed `--sign-fire-test`. Checks cover text/terrain vertex separation, fitted larger glyphs, clearing text, all eight placement angles including negative yaw, old cardinal flags, diagonal selection corners, exact orientation/text persistence, four outward wall-fire directions, floor-fire geometry, stronger actual spread and unchanged work limits. Updated the existing font-source check to read text.png and assert the old terrain glyph slots remain clear.

Extended [OvernightGraphicsChecks.cs](../Testing/OvernightGraphicsChecks.cs): real DesktopGL images of all eight sign angles, an oblique diagonal view, larger text and all four wall flames; actual F2 captures match every composed backbuffer pixel at native dimensions with visible Signs and HUD shown/hidden; repeated readbacks preserve terrain/font textures; separate text buffers are tracked, released on clearing and completely disposed. These scripted renders were visually inspected. Physical-input or extended manual playtesting was not performed.

Verification: Debug and Release builds passed with **zero warnings/errors**. Focused Sign/fire checks passed **3/3**; existing overnight groups passed **6/6 + 12/12**. The full Release regression suite passed **240/240** and the complete Release `--graphics-test` finished with native exit **0**, including Large/Massive bounded residency, buffer lifecycle, water, alpha-tested blocks, mobs, menus and existing F1/F2 screenshot regressions. The expanded new-feature DesktopGL check also passed with native exit **0**, with actual edit preparation/upload averaging about **1.03 ms** in its short scene. Existing Massive lake GPU testing retained roughly 296 MiB estimated terrain and 1.76 MiB water buffers; these are estimates, not driver VRAM measurements. Expected injected audio/screenshot error-path messages in the full suites are not test failures. README.md is unchanged; no publishing commands, distribution builds, commits, new dependencies or new artwork were introduced.

## Empty-arm size and right-edge framing (2026-11-08)

Adjusted only the empty-hotbar arm in [FirstPersonRenderer.cs](../Rendering/FirstPersonRenderer.cs): model scale **1.35 -> 1.65** (approximately 22% larger), and the arm-specific viewport now reaches the right edge instead of using the held-item inset. The existing viewport bottom, height, perspective, arm rotation, swing and HUD clearance are preserved. Occupied-slot models retain their original scale, transform and viewport. Added layout assertions in [PresentationChecks.cs](../Testing/PresentationChecks.cs) for right-edge anchoring, unchanged bottom alignment and HUD clearance at 320x240 through 2560x1080.

Verification: `dotnet build --no-restore` passed with **zero warnings/errors**; `--overnight-test` passed all **6** focused groups, including view-model selection/layout and swing checks. The real DesktopGL `--overnight-graphics-test` passed with native exit **0**, including arm/held switching, swings, screenshots, HUD visibility and menus. The new arm image was visually inspected. At 640x480, the isolated skin region grew from 5,337 to 8,091 rendered pixels and now reaches X=639; the existing compact-screen vertical anchor still clears the hotbar. The occupied-slot reference PNG was **byte-identical** to its pre-adjustment reference. No physical-input or extended manual playtesting was performed; the full non-targeted suite was not rerun for this presentation-only adjustment. No README.md edits, save changes, new assets, publishing commands or commits were made.

## Textured clouds, fire attachment bounds, command suggestions, desert plants, sharper mountains and frame pacing (2026-11-08)

### Clouds, fire and commands

[SkyRenderer.cs](../Rendering/SkyRenderer.cs) now textures the existing moving cloud cuboids with **Snow tile 61** from the terrain atlas. Geometry, drift, point filtering and lighting/shading remain simple; there is no new cloud artwork. The pass restores its effect settings and explicitly binds its texture, retaining the terrain/entity/screenshot graphics-state contract.

[FireSimulation.cs](../Worlds/FireSimulation.cs) records actual floor/cardinal-wall attachment. Only floor fires retain full-voxel selection bounds; wall fires use thin **0.32-block** bounds around their outward-leaning sheet, also used for contact detection. They remain non-solid. Explicit underside ignition is rejected even if another potential support is nearby; automatic spread and lava ignition obey the same rule. Ceiling-only support is invalid. Existing floor/wall geometry and the established spread rate are preserved.

The outer compressed save format remains **14**, while the independently versioned feature payload advances **1 -> 2**, adding one validated attachment byte per existing fire record. Payload-1 saves remain readable and infer their previous valid wall/floor support. A regression constructs and loads an actual schema-1 compressed container with recomputed checksums. No terrain or old worlds regenerate, previous IDs are unchanged, and all existing timers/state remain. See [SAVE-FORMAT.md](../Persistence/SAVE-FORMAT.md).

[CommandLineInput.cs](../Input/CommandLineInput.cs) caches matching autocomplete candidates as text/caret changes. [CommandBar.cs](../UI/CommandBar.cs) displays up to six choices before Tab is pressed and highlights the current choice during forward/reverse cycling, scrolling the small popup when needed. Existing history, editing and command execution are unchanged. This was exercised through real UI rendering at 320x240, 640x480 and 1280x720.

### Desert generation and terrain

Appended persistent block/item IDs **87 Cactus / 88 Dead Bush**. Cactus columns generate **2-4 blocks high**, only on clear desert Sand, with horizontal clearance and spawn/boundary protection. Cactus has inset solid/targeting geometry, separate side/top/bottom artwork, normal placement/mining/self-drops, and exact support-loss accounting for stacked columns. Dead Bush uses transparent **X-shaped double-sided planes**, a smaller non-solid selection box, Sand/Dirt support, and existing plant inventory/held/dropped rendering. Shears collect the bush itself; ordinary breaking yields 0-2 Sticks. Both are registered automatically in the Creative catalog. No cactus contact-damage mechanic was added.

[DesertVegetation.cs](../Worlds/DesertVegetation.cs) uses deterministic local hashes and runs only during new varied-world generation. Three Small raw-terrain seed probes produced cactus-column/bush counts **173: 0/0, 137: 82/293, -907: 0/0**; seeds without desert legitimately have neither plant. All generated tested columns had valid height/support/clearance. Desert pond/river-start/major-lake center candidates pass a deterministic **15%** acceptance filter (measured **14.8%** over more than 1,000 desert samples). Non-desert acceptance remains unchanged; existing feature targets, river/pond shapes and bounded placement attempts are retained. Reduced desert likelihood does not prohibit water entering from neighboring biomes.

New original pixel artwork occupies terrain tiles **77-80**, documented in [desert-artwork.md](../Content/Artwork/desert-artwork.md). The built-in image-generation skill supplied two reference sheets, retained under `Content/Artwork`; [ImportDesertArtwork.ps1](../Tools/ImportDesertArtwork.ps1) packs only the four new tiles offline. Existing textures are not regenerated or redrawn. Sign text remains exclusively in `Content/UI/text.png`.

[TerrainGenerator.cs](../Worlds/TerrainGenerator.cs) retains the rolling baseline outside isolated mountain masks and blends **low/high multi-octave Perlin fields using a third selector field** within them. Shorter-scale ridges add steep rock faces, valleys and irregular peaks instead of enlarging a smooth cone. Existing protected spawn, mountain bounds (Y<=121), biome layering, cave/ore pipeline and water-feature mountain avoidance remain. In the dedicated seed-173 sample, **2,874 sampled edges rose at least three blocks; maximum sampled step was nine**, providing real cliffs rather than only configured noise amplitudes. A temporary horizontal height map (up to **16 MiB** for Massive) avoids recomputing the expensive surface field repeatedly for neighboring material checks. It is generation scratch, not persistent storage. Existing worlds retain their exact saved terrain.

### Frame pacing investigation and implementation

The old per-frame mesh budget was checked only **after an entire chunk**. Cold lighting plus whole-chunk geometry could therefore exceed that budget; residency crossings also disposed many GPU buffers together. The changes preserve render distance/fog, finite CPU block storage, normal simulation/populations, frustum culling and graphics-thread uploads:

- [BlockLighting.cs](../Worlds/BlockLighting.cs): resumable cold-light preparation, local dependency revision checks/cancellation, exact synchronous foreground fallback, and recycling of bounded light-page arrays/LRU nodes instead of repeated 41-KiB allocations. Partial fields are never published. Cached/incremental lighting remains exact.
- [ChunkMeshBuilder.cs](../Rendering/ChunkMeshBuilder.cs): one resumable CPU geometry job, advancing by short row batches using the existing reusable staging arrays; no full-world CPU mesh cache. Its completed triangles/UVs/lighting match synchronous builds exactly.
- [WorldRenderer.cs](../Rendering/WorldRenderer.cs): approximately 0.35-ms cold-light / 0.55-ms normal geometry slices, with up to 2 ms for nearby dirty existing meshes to retain responsive edits. Initial preparation retains larger slices. Old meshes remain until replacement is ready; revision/residency changes cancel stale work. Water-only revisions skip opaque geometry. At most four uploads and four retired-chunk disposals occur per frame. Pending retirement bytes are included in live buffer estimates and the queue is flushed on world disposal. These are cooperative budgets, not hard real-time guarantees for driver calls or individual work batches.

[GameplayPerformanceChecks.cs](../Testing/GameplayPerformanceChecks.cs) adds `--traversal-performance-test Large|Massive`: full generated seed 173, normal mobs/simulation, 1920x1080 uncapped, two-second graphics warmup, 15-second stationary phase and **35-second straight fast Creative flight (~452 blocks)**. It reports 1%/0.1% lows (reciprocal of mean slowest 1%/0.1% frame times), p99/p99.9, worst frame, frames over 16.7 ms, preparation stages, allocations, active chunks and estimated live terrain bytes. Samples include moving chunk-boundary stalls. Startup/phase-report transition intervals are excluded. No diagnostic readbacks/logging were added to ordinary gameplay.

Same old terrain, same isolated route, before changing terrain/artwork (actual DesktopGL, NVIDIA GTX 970):

| Massive fast traversal | Average FPS | 1% low | 0.1% low | p99 / p99.9 ms | Worst ms | Allocated bytes/frame |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Before | 864.6 | 158.6 | 132.8 | 5.88 / 6.88 | 10.38 | 1,878 |
| Resumable light + geometry, before final deferred disposal | 901.7 | 398.6 | 284.0 | 2.25 / 2.74 | 9.88 | 425 |

The largest measured geometry preparation dropped **8.00 -> 0.96 ms**; complete preparation max **8.17 -> 5.22 ms**, motivating deferred retirement as the final step. Estimated terrain storage stayed bounded at roughly 362-366 MiB, with about 1,499 active chunks and all **2,048** passive mobs retained. Before-change Large traversal measured average **1,158.5**, 1% **174.5**, 0.1% **150.5 FPS**, p99 **5.42** / p99.9 **6.13 ms**, worst **8.89 ms**. These buffer sizes are live vertex-buffer estimates, **not driver-reported VRAM**. Short scenes and uncapped diagnostic FPS do not guarantee the same performance on every CPU, route or gameplay event.

### Verification

Added six focused [LandscapeUpdateChecks.cs](../Testing/LandscapeUpdateChecks.cs) groups and extended the existing lighting cache/lifecycle, palette, mining/placement and graphics checks without removing any group. The mining/placement fixtures now use valid Sand support for Cactus/Dead Bush rather than assuming every palette block can grow on Grass. New tests cover exact incremental lighting/geometry, command suggestions/cycling, all fire attachments/underneath rejection/contact bounds and legacy payload reading, desert column support/drop accounting, bush cutout geometry/registration/save state, deterministic plants/water filtering and measured mountain gradients.

The expanded real DesktopGL new-feature check passed, including actual command suggestions, cactus/bush/held models, Snow-textured clouds, four wall-fire targeting outlines, repeated native-resolution F2 screenshots with HUD shown/hidden and exact final-frame pixels, Sign/terrain texture restoration, pause and natural Small-world generation. Its cactus/bush, cloud, command-popup and mountain screenshots were visually inspected; no physical-input or extended manual playtesting was performed. A new full Large seed-173 generation probe retained **64 ponds / 4 rivers / 3 lakes / 32 dungeons**, completing in approximately **3.03 seconds** in the isolated Release probe; its feature/material/stability assertions passed.

Final verification: Debug and Release builds passed with **zero warnings/errors**. The full Release regression suite passed **246/246**. Focused landscape checks passed **6/6**. The complete Release `--graphics-test` finished with native exit **0**, including the new retirement-accounting/drain assertions, Large/Massive movement/edges/re-entry/edits/world-switch cleanup, water, transparency, mobs and repeated F1/F2 regressions. Expanded `--overnight-graphics-test`, `--command-graphics-test` and `--lighting-graphics-test` each finished with native exit **0**. Expected injected audio/screenshot error messages are error-path coverage, not failures. The final Release edit/upload scene averaged **0.95 ms**, maximum **1.16 ms**. The full newly generated Massive seed-173 probe passed with **256 ponds / 12 rivers / 8 lakes / 128 dungeons**, in **11.36 seconds** (run alongside a graphics suite, so not an isolated generation benchmark).

Final isolated traversal measurements, now including the new terrain/plants and deferred retirement (same seed/route/resolution; new terrain means this is not a byte-identical scene to the earlier controlled architecture comparison):

| Size / phase | Average FPS | 1% low | 0.1% low | p99 / p99.9 ms | Worst ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| Large stationary | 1476.1 | 751.4 | 629.9 | 1.25 / 1.42 | 3.82 |
| Large fast Creative traversal | 1143.1 | 451.7 | 320.7 | 1.95 / 2.46 | 7.23 |
| Massive stationary | 1270.8 | 647.1 | 493.5 | 1.35 / 1.76 | 4.36 |
| Massive fast Creative traversal | 902.6 | 391.5 | 277.8 | 2.28 / 2.85 | 7.26 |

All four measured phases had **zero frames over 16.7 ms**. Moving phases covered **451.6 / 451.5 blocks**, rebuilt **1,173 / 1,185 chunks**, retained **512 / 2,048 passives**, and ended with **1,468 / 1,499 resident chunks** and no queued retirements. Terrain buffers were estimated **352.9 / 365.2 MiB** (including any live pending retirements), water/lava simulation frontiers were zero, and moving managed allocations averaged **349 / 428 bytes per rendered frame**. Maximum full preparation **4.78 / 4.56 ms**, geometry **0.92 / 0.90 ms**, and water **0.40 / 0.49 ms**. Whole-process working-set snapshots were approximately **739 / 1,240 MiB**, not memory peaks or VRAM. Massive ended with one ordinarily spawned hostile. These are actual rendering/simulation runs, not unit-test-only shortcuts or reduced populations.

Recommended manual checks: longer walks and fast flights through many regions at ordinary FPS caps, sudden turns/high viewpoints, busy fluid/fire/weather/combat scenes, subjective mountain traversal, desert plant density, command-list readability and all wall-fire views. Individual driver calls, foreground cold-light queries, water uploads and simulation/OS stalls can still exceed cooperative budgets; the results do not establish universal stutter elimination. No physical-input or extended manual gameplay verification was performed. `git diff --check` passed. README.md remains unchanged. No publishing commands, distribution builds, commits or new runtime dependencies were introduced.
## Cave-relative dungeon frequency (2026-11-14)

Investigated the actual new-world cave/dungeon pipeline. The old dungeon cap was
horizontal area / 32,768, allowing only **8 rooms in Normal worlds**, despite
roughly 175-197 original cave walks in the sampled seeds. Baseline full-generation
measurements: Normal seed 173 **8/193**, seed 137 **8/175**, seed -907 **8/197**
(rooms/cave walks), only about 4-5%. The old loop reached its cap; increasing
candidate retries alone would not fix the scarcity.

[CaveGenerator.cs](../Worlds/CaveGenerator.cs) now records small temporary ranges
into its existing sparse candidate list, one range per original cave walk plus
its branch. This adds no random draws and leaves cave carving unchanged.
[DungeonGenerator.cs](../Worlds/DungeonGenerator.cs) deterministically shuffles
those walks and targets **ceil(cave-walk count / 2)** rooms, trying at most **48
sites/height variants per walk** and placing at most one room from each walk.
Rejected walks fall through to other candidates. It does not force unsafe rooms
to reach the target. Cave walks can intersect into larger connected networks, so
this is not a promise of one room per two independently connected cave networks.

The existing 5x5x5 interior, cave-air requirement, two-block-high entrance, solid
foundation, fluid/Bedrock/container rejection, spawn protection, boundaries,
18-block minimum spacing, original materials and 1-3 loot chests remain unchanged.
A small spatial bucket map replaces scanning every previous room during spacing
checks, keeping the increased population practical on Massive worlds. There are
no full-volume searches or runtime generation scans. Temporary cave ranges are
cleared after room placement and are never serialized.

Measured full generated worlds after the change:

| Size | Seed | Dungeons | Cave walks | Fraction |
| --- | ---: | ---: | ---: | ---: |
| Small | 173 | 21 | 41 | 51.2% |
| Small | 137 | 23 | 45 | 51.1% |
| Small | -907 | 27 | 54 | 50.0% |
| Normal | 173 | 97 | 193 | 50.3% |
| Normal | 137 | 88 | 175 | 50.3% |
| Normal | -907 | 99 | 197 | 50.3% |
| Large | 173 | 372 | 744 | 50.0% |
| Massive | 173 | 1465 | 2930 | 50.0% |

Normal generation took approximately **0.69-0.74 seconds**, Large **2.97 seconds**,
and Massive **12.41 seconds** in the focused run; these are short local CPU
measurements, not universal timing guarantees. Generation/runtime rendering
architecture, residency, AI and save formats are unchanged. **Only newly created
worlds receive these dungeons. Existing saves are never retroactively populated
or regenerated.**

Added [DungeonFrequencyChecks.cs](../Testing/DungeonFrequencyChecks.cs), registered
in the full regression harness, with `--dungeon-test` and
`--dungeon-generation-probe <Small|Normal|Large|Massive>` entry points in Program.
Checks measure real populations across all four sizes, validate bounds/spawn
protection/entrances/floors/chest budgets/spacing, compare repeated generation and
loot, and save/load all rooms and exact chest contents without regeneration.
Generated equipment correctly receives fresh instance GUIDs per separate world;
determinism compares item/quantity/durability, while save/load compares the exact
identity too. Existing room-safety checks remain and their old area-cap assertion
now verifies the new cave-relative density policy.

Debug and Release builds passed with **zero warnings/errors**; the focused
all-size tests and real DesktopGL `--overnight-graphics-test` passed. The latter
generated/rendered an actual Small world with **21 dungeons**, retaining existing
water, screenshot and texture-state checks. The full Release regression suite
passed **247/247**, with native exit **0**, including all-size generated-world
compressed roundtrips, legacy compatibility, water/terrain and gameplay checks.
`git diff --check` passed. No manual cave exploration or physical-input playtesting was
performed. README.md is unchanged; no publishing commands or commits were made.

## Three building/exploration quality-of-life additions (2026-11-14)

Chosen under the user's open-ended authorization: **Creative middle-click pick
block**, **`/locate dungeon`**, and **safe `/tp @p <x> <y> <z>`**. These build on
the current registry, finite-world exploration, command UI and collision systems
without adding assets, progression tiers, persistent formats or background work.

[ExplorationTools.cs](../Gameplay/ExplorationTools.cs) centralizes the operations.
Middle-click during Creative gameplay first selects an existing matching hotbar
stack, then swaps a matching main-inventory stack into the selected hotbar slot.
Otherwise it grants one item into a free hotbar slot, or safely moves the selected
stack to an empty main slot before replacing it. Full inventories reject the pick
without deleting or overwriting anything. Existing quantities, durability and
instance identity survive moves. No items are granted in Survival or menus;
holding middle mouse does not repeat grants. Picking uses the ordinary reach and
ray geometry, including fluid targeting: Water/Lava become their filled Buckets,
crop stages become Seeds/Carrots/Potatoes, upper Door/Bed halves become their
ordinary item, and double slabs become single slabs. Ordinary Stone picks Stone,
not its Survival Cobblestone drop. Fire has no inventory item and is rejected.
[Game1.cs](../Core/Game1.cs) routes the press edge and resets mining/bow state;
the Controls menu documents the new binding.

`/locate dungeon` finds the nearest **intact chest-bearing dungeon-style room**
and prints floor-center coordinates plus a `/tp` command. It examines existing
persisted Chest entries, validates candidate room floors/roofs/interiors and
deduplicates centers. It never scans the whole block array or relies on the
non-persisted `GeneratedDungeons` diagnostic list, so older saved dungeons work.
Rooms with no remaining chests or altered shells/interiors may no longer match;
a player-built identical room can match too. The command does not generate
structures, grant loot or move the player.

`/tp @p <x> <y> <z>` uses feet coordinates, decimal absolute values, `~` to keep
an axis and `~5` / `~-5` for relative offsets. Examples:
`/tp @p 100.5 30 120.5`, `/tp @p ~10 ~ ~-5`. Invalid/nonfinite coordinates,
finite-world boundaries, solid collision geometry, passive/hostile mob boxes,
Water, Lava and Fire reject the whole operation without changing state. Clear
air destinations are permitted: normal Survival falling still applies afterward.
Successful teleports preserve health, equipment, inventories and facing, synchronize
the camera, and reset velocity, old fall distance, breath, mining, bow and visual
bobbing/swing state. Existing burning state is not healed or erased. The location
persists through the existing player-position save field.

Both commands use the established **Allow Cheats** gate. Help topics `/help tp`
and `/help locate`, the overview and visible Tab autocomplete were updated in
[WorldCommands.cs](../Gameplay/WorldCommands.cs) and
[CommandCompletion.cs](../Input/CommandCompletion.cs). No save-format, world
generation, population, chunk residency or Survival item-acquisition rules changed.

Added three [ExplorationChecks.cs](../Testing/ExplorationChecks.cs) regression
groups and `--exploration-test`: inventory preservation/capacity/special block
mapping/Survival isolation; absolute/relative/invalid/unsafe teleport, mobs,
fall reset, permissions and persisted position; nearest-room selection, edited
rooms, geometry-based lookup after save/load without generation metadata, usable
reported destinations and autocomplete. Expanded actual DesktopGL
[CommandGraphicsChecks.cs](../Testing/CommandGraphicsChecks.cs) to route Enter
through absolute/relative teleports and real middle-button press/hold/release
through Game1, verifying the selected Stone item and preservation of Door stacks.
Its existing menu, capture, resize, screenshot, persistence, death and world-switch
checks still pass. Input is scripted, not physical manual playtesting.

Debug/Release builds passed with zero warnings/errors; focused tests and the
expanded `--command-graphics-test` passed with native exit 0. The full Release
regression suite passed **250/250** with native exit 0. After strengthening the
nearest-room and in-flight teleport-reset fixtures, the final Release build,
focused tests and scripted graphics/input test were rerun successfully.
`git diff --check` passed.
README.md is unchanged; no publishing commands, commits, dependencies or new
artwork were introduced. Manual recommendations: middle-click common/special
blocks and fluids while building, inspect located dungeons in existing saves,
and test long-distance teleports and subsequent movement on representative worlds.
## Infinite-world request: incomplete foundations (2026-11-14)

**The complete Infinite-world feature has not been implemented.** Added isolated
coordinate/noise/3D-density, compressed-region and bounded async lifecycle kernels
under `Worlds/Streaming`, `Persistence/ChunkRegionStore.cs`, plus CPU/GPU test
entry points. The actual game still uses finite arrays and float gameplay
positions. Infinite is deliberately not exposed in world creation. Existing
finite worlds and their save format are unchanged.

See [INFINITE-WORLD-IMPLEMENTATION.md](./INFINITE-WORLD-IMPLEMENTATION.md) for the
actual code, primary research sources, measured noise/GPU probes, recovery tests,
limits and the substantial unfinished gameplay/rendering/simulation/persistence
integration. The kernels must not be mistaken for completed infinite gameplay.
The full regression suite passed **254/254** (the prior 250 plus four foundation
groups). Builds and final focused/GPU checks pass; detailed final verification is
recorded in the implementation document. No sustained Infinite-world performance,
live precision, entity persistence or manual exploration claim is made.

## Integrated Infinite-world continuation (2026-11-15)

This supersedes the foundation-only status above: **Infinite is now selectable
and playable through the ordinary creation, selection, loading and gameplay
flow.** Existing finite worlds, dimensions, terrain generation, compressed v14
saves and legacy readers remain on their established path; they are not converted.
README.md is unchanged.

Extended World/Chunk storage with sparse Int64 addresses and shared resident block
arrays, using the existing streaming coordinator and region store. Default chunk
radii are loaded 12, rendered 10 and simulated 6: at most 625 loaded chunks, 441
initial terrain meshes and at most 529 with the retained reversal margin. Nearby
requests, cancellation, bounded workers, revision checks, async CPU meshing and
main-thread GPU uploads/disposal connect to the existing renderer. Worker meshes
use immutable local halos; world-origin subtraction precedes float vertex output.
Authoritative player/mob/drop/projectile coordinates are doubles, with the existing
physics operating in a small moving local frame. Local/absolute block queries,
raycasting, specialized collision/placement, commands, bobbing, audio, particles,
weather/clouds and diagnostics now follow that frame. Missing terrain blocks
movement/edits; teleportation loads its destination before applying it.

The new Infinite-only, versioned generator combines the original density/noise
foundations with deterministic coordinate-owned biome, cave/lava, deposit/ore,
pond/river/lake, tree/vegetation, desert/snow, dungeon/chest and passive-animal
passes. Java-style saturating noise coordinates genuinely produce Edge/Corner
Far Lands; no artificial wall or reset to ordinary terrain is used. Generation
continues beyond them. Signed indexing/physics/targeting were checked around the
Far Lands, 1e12 and the actual engine-coordinate limits.

Chunk snapshots now preserve gameplay ownership: natural leaves/decay, Saplings,
crops/hydration, fire, fluids, falling blocks, containers, signs/orientations,
animals/respawn timers, hostiles, dropped stacks and projectiles. Dormant states
freeze and resume; neighbor removals reconcile frozen block state, and Peaceful
also clears dormant loaded hostiles. High-coordinate death/automatic respawn
preserves empty inventory and distant drops without generating them twice.

WorldSaveManager dispatches Infinite worlds to a checksummed version-1 manifest
and independently Zstandard-3-compressed 32x32 indexed regions. The manifest keeps
inventory/equipment identities and durability, exact health, player/spawn poses,
world options, time and weather. Lighting is reconstructed using the bounded
packed light cache. Chunk schema 2 extends the block-only schema-1 reader.
Prepared checkpoints have checksummed immutable records and an atomic replay plan;
interrupted/failed commits recover without silently regenerating corrupt data.
Checkpoint I/O/compression is asynchronous. Save and Return/exit wait for success,
and request a fresh final checkpoint if an older autosave was already running.
Finite serialization retains its original field widths/layout.

Verification on the final source:

- Debug and Release dotnet build: zero warnings, zero errors.
- Final complete Release regression suite: **258/258 passed**; focused native
  lifecycle/checkpoint/generation tests passed, including failed replacement,
  recovery, corruption, snapshot isolation, dormant edits, Peaceful, death and
  extreme-coordinate boundaries.
- The existing full graphics aggregate passed. Lighting, commands, Bed sleep,
  world rules, item dropping, mob movement, overnight feature graphics and all
  six density GPU probes also passed. Two old menu fixtures now explicitly
  verify Infinite in the five-size cycle, retaining their finite-world assertions.
- The native DesktopGL test passed through the real creation menu, exploration,
  Far Lands/farther teleports, hidden-HUD F2 PNG comparisons, async saves, actual
  selection-menu reload at 1e12, inventory preservation and GPU cleanup.
- GTX 970, 1920x1080, scripted 20-second Creative-flight route: 37,316 frames,
  184.6 blocks traveled, mean interval 0.54 ms, 1% low 288.2 FPS and 0.1% low
  114.4 FPS. Loaded chunks stayed within 625. Maximum estimated terrain/item/
  falling/water buffers: 138,289,152 bytes (~132 MiB). Managed memory sample:
  71,984,792 bytes. Warming every initial nearby mesh took 19.19 seconds; this
  is not a claim that first playable terrain requires that entire warm-up.
  Buffer estimates exclude textures/backbuffers/driver overhead and are not a
  per-process VRAM measurement. Results apply to this scripted route only.
- git diff --check passed. No publishing, commits, new dependencies or new artwork.

See [INFINITE-WORLD-IMPLEMENTATION.md](./INFINITE-WORLD-IMPLEMENTATION.md) for the
component map, storage/generation design, primary noise references and limits.
The engine uses a practical +/-2^40 coordinate constraint, fixed distance defaults,
active-area simulation and a 1 MiB decoded chunk-record budget; exceptionally
dense metadata can produce a safe save error. Selectors/locate use the available
area, not every region on disk. Optional legacy visual-precision artifacts were
not added. Extended manual Survival play, terrain/water horizon inspection,
complex farms/fluid/fire edits, physical controls and sustained Far Lands
exploration remain recommended; scripted tests are not manual playtesting.

## Infinite teleport and streaming corrections — 2026-11-15

Reproduced the reported failure through the actual command UI with
`/tp @p 12550824 128 0`: after 20 seconds the player remained at
`(9.5, 80.01, 8.5)`, origin `(0, 0)`, with the correct destination still pending.
The command screen paused the gameplay method that loads and commits teleports.
Earlier tests called the executor and streaming coordinator directly and missed
this integration defect.

- Pending teleports now finish while the command screen remains open, without
  advancing simulation time. Requested airborne feet coordinates are preserved.
  `/tp x y z` and `/tp @p x y z` both work, including relative coordinates.
  Feedback distinguishes loading from completion. Infinite accepts Y=128 in
  either game mode; ordinary Survival gravity resumes after closing the screen.
  F3 now reads authoritative doubles directly, avoiding a float round-trip while
  a pending teleport has temporarily moved the rendering origin.
- Retiring chunks have two bounded save slots separate from the two terrain-read/
  generation slots. CPU lighting now runs with geometry in the existing two mesh
  jobs, using immutable nine-chunk snapshots and pooled scratch arrays. Burning
  Furnaces are copied as emitters. Validated results populate the live light cache
  before graphics-thread uploads. Previously, unrelated arrivals and changing
  priorities repeatedly restarted lighting; its tiny main-thread budget also
  starved capped airborne rendering. Block-data revisions are separate from mesh
  invalidations. Simulation ownership scans require a changed center/resident set.
- Checkpoints share one durably flushed staging journal and commit region records
  in batches of at most 64, sharing data/index flushes. Recovery remains
  checksummed/idempotent and supports old per-chunk journals. Shutdown reuses a
  completed current final checkpoint instead of writing every chunk again.
  Permanent manifest, chunk, region, generator and finite save formats are unchanged.
- The soil counter could become negative underground and restart a Grass/Dirt
  layer inside solid terrain. Soil now begins only at real surface transitions;
  covered and underwater surfaces receive Dirt. Features cannot leave Grass
  beneath opaque blocks. Density/noise shapes are unchanged; only newly generated
  chunks change, preserving saved terrain. Desert checks skip ineligible cells.
- The previously requested legacy visual precision mode was absent. It is now
  available through `/precision legacy`; `/precision modern` restores the default.
  This application preference persists. Moving along a large-coordinate axis
  demonstrates float camera snapping. Physics, targeting, F3, saves and the
  existing Java-overflow Far Lands noise remain independent and precise. This
  approximates camera jitter, not every historical vertex/texture artifact.

Verification:

- Debug and Release builds: zero warnings/errors. Full CPU suite: 259/259 checks
  passed. Added coverage includes exposed soil, exact airborne Edge/Corner
  teleports, pooled/live Torch and Furnace lighting equality, streaming lighting
  progress, bounded multi-region batches, corrupt consolidated journals, old
  recovery journals, and precision preference persistence. Existing checks remain.
- Complete graphics aggregate, lighting graphics and command graphics passed.
  The default-distance Infinite run covered F1/F2 pixels/texture restoration,
  creation, flight, real command-bar submission, exact F3 text, negative Corner
  rendering, rendering at 1e12, precision isolation, save/reload and GPU cleanup.
  A rebuilt-executable teleport/F3 smoke test also passed. The short teleport-only
  probe is not used for performance or residency measurements.
- Standalone Release, GTX 970, 1920x1080: all 625 chunks/441 initial meshes warmed
  in 18.20 s (first playable terrain arrives earlier). The 20-second uncapped
  route covered 257.9 blocks, mean interval 2.04 ms, 1% low 87.0 FPS, 0.1% low
  39.3 FPS. Airborne 60/144-cap runs each covered about 258 blocks with zero
  loading-paused frames. At cap 60: mean 16.66 ms, lows 52.4/41.3 FPS. At cap 144:
  mean 6.96 ms, lows 93.6/67.3 FPS. Peak residency was 625; estimated renderer
  buffers peaked at 144,654,336 bytes (about 138 MiB), not driver-reported VRAM.
  Managed memory sample: 119,206,400 bytes.
- The unfixed Debug route advanced only 184.6 blocks in 20 seconds; corrected
  runs advance the expected approximately 258. Direct FPS comparisons would be
  misleading because the old run skipped gameplay updates and explored less.
- Two checkpoints plus Save and Return took 9.74 s, compared with 27.98 s using
  the first smaller-batch implementation. The earlier unbatched extended run
  exhausted its overall test deadline while saving; its exact save duration was
  not measured.

Changed components: Core/Game1 and GameSettings; Gameplay/Camera and WorldCommands;
Input/CommandCompletion; UI/Hud; Persistence/StreamingSession,
InfiniteWorldPersistence and ChunkRegionStore; Rendering/StreamedWorldRenderer
and StreamedMeshJob; Worlds/Chunk, BlockLighting, MeshSnapshot, StreamedGameplay
and Streaming/{StreamingChunks,BetaDensityGenerator,InfiniteFeatures}; the three
Infinite/streaming check files; and implementation summaries. README, artwork,
dependencies, finite generation and physics constants are unchanged.

Cold loading and checkpoints still take time, and measurable frame-time dips
remain. These short scripted routes are not an endurance or physical-input
playtest. Manual follow-up: command-bar teleports in existing Infinite saves;
longer flights, turns and terrain horizons; water/mining across fresh boundaries;
and walking inside Edge/Corner Far Lands. No publishing or commits were performed.

## Classic walking view bob � 2026-11-15

Replaced the elliptical world-space camera offset with classic synchronized
camera-local view transforms: sideways sine sway, downward absolute-cosine dip,
sine roll and phase-offset absolute-cosine pitch. Uses the classic 0.6 walking
distance multiplier (one sway cycle per 3.333 blocks), capped amplitude 0.1,
translation ratio 0.5, roll factor 3 degrees and pitch factor 5 degrees. Normal
walking measures approximately 1.29 sway cycles/second; vertical dips occur twice
per cycle. No forward/backward translation is introduced.

Phase is bounded independently of world coordinates. Exponential amplitude fades
and previous/current fixed-step history are interpolated at rendering time.
Grounded swimming and Creative are explicitly ineligible; jumping/falling fade
out without advancing the walking phase. Disabled settings/menu states apply an
identity transform. Logical camera position, mouse aim, physics, raycasts, legacy
precision presentation and the separate hand renderer remain unchanged.

Files: Gameplay/ViewBobbing.cs, Gameplay/Camera.cs, Core/Game1.cs,
Testing/ClassicBobbingChecks.cs, Testing/RefinementChecks.cs and Program.cs.
Added --bobbing-test and registered reference-transform coverage in the normal
suite. Updated the old cadence/amplitude expectations for the new classic model;
restart bounds now verify the exponential envelope rather than a fixed value.

Verification: dotnet build passed with zero warnings/errors. Focused existing
movement/jump/collision/setting checks and bob cadence/fade checks passed at
30/60/144/360 update rates. New checks passed for exact transform formulas/order,
interpolation across those render rates at fixed 120 Hz simulation, rotation,
no orbit/forward translation, logical aim isolation, disabling/reset, and
swimming/Creative suppression. DesktopGL lighting/camera/Bed/settings regression
passed. Full CPU suite was not rerun for this focused presentation change.
Manual walking/turning/jumping and subjective visual comfort remain to be checked;
no physical-input playtest or publishing was performed. README was not edited.

## Beta 1.7.3 HUD presentation � 2026-11-15

Reworked the gameplay HUD around the supplied Beta screenshot. Uses a centered,
bottom-aligned 182x22 logical-pixel hotbar, 20-pixel slot pitch, silver 24x24
selection frame, and point-filtered integer GUI scaling. Hearts occupy the left
half of the row above the bar; armor fills from the right, with the existing
extra armor row retained for protection above 20 points. Breath appears above
armor when submerged. Half/empty states and Creative health/breath suppression
remain functional. Removed gameplay slot-number labels, permanent item-name text,
and the redundant mining progress bar; existing world cracking still shows
mining progress, and Bow feedback is retained. The crosshair uses destination
color inversion rather than an outlined white sprite.

User supplied three PNGs after the initial visual-only reference; those reference
originals now reside in UI/UIReferences/ (moved there from the project root).
Copied Isolated-Hotbar.png and Isolated-HUD-Parts.png byte-for-byte to
Content/UI/classic-hotbar.png and classic-status.png and registered both with
Content.mgcb/TextureAtlas. Source files and alpha were preserved; SHA-256 pairs
match. At the reference 854x480 resolution the 364x44 hotbar renders at its
original dimensions. Only armor (0,0,18,18), hearts (0,20,18,18), and breath
(204,0,18,18) regions are sampled from the status sheet. Hunger and XP pixels
remain unused: no corresponding bars or gameplay systems were added.

The empty arm now has a subtle pixel skin variation, warmer tint, and larger
bottom-right framing approximating the reference. Held-item transforms and all
existing swing behavior are retained. Narrow windows keep compact arm framing;
HUD is composited over the view model. No gameplay, inventory accounting,
world-generation, saves, lighting, controls or bobbing physics changed.

Files: UI/ClassicHudLayout.cs, Hud.cs, HealthHud.cs, ArmorHud.cs, BreathHud.cs,
InventoryScreen.cs (HUD slot layout and optional HUD icon scale only),
Rendering/TextureAtlas.cs and FirstPersonRenderer.cs, Content/Content.mgcb and
the two supplied UI PNG copies. Testing/ClassicHudChecks.cs adds --classic-hud-test
and joins the regular CPU suite; PresentationChecks, CompletionGraphicsChecks,
GameplayRefinementGraphicsChecks and RefinementChecks follow the new layout/art.
Old exact-color assertions were replaced with spatial visibility/suppression
checks so the supplied artwork is tested without assuming the former palette.

Verification: dotnet build passed with zero warnings/errors; focused HUD layout,
health and view-model checks passed. Actual DesktopGL previews at 320x240,
854x480 and 1280x720 verified inverse crosshair pixel values, translucent hotbar
interiors, selected-slot framing and arm rendering. Layout additionally covers
1920x1080. Inspected the 854x480 rendered preview. Preview PNGs are in the build
output as classic-hud-320.png, classic-hud-854.png and classic-hud-1280.png.
The broader interface graphics suite passed (24 logged scenarios), including
26-point armor/overflow rendering, health and breath suppression in Creative,
inventory and equipment interactions, held sprites, resizing, F1/F3, exact PNG
pixels, failed-capture handling and all eight alternating F1/F2 regression images.
At 854x480, measured red heart rows match the reference (418 through 429).
Physical-input/extended gameplay and subjective visual comfort remain manual
checks. README was not changed; no publishing performed.

Reference: supplied Beta 1.7.3 screenshot and isolated sprites; Minecraft Wiki
https://minecraft.wiki/w/Heads-up_display (historical HUD layout and inverted
crosshair behavior). No modern hunger, XP, or offhand interface was introduced.

## Reference container menus, Creative tabs, double chests and hand bob — 2026-11-15

Integrated all seven supplied menu PNGs as byte-identical copies under
Content/UI/Menus/, loaded through Content.mgcb and TextureAtlas. Originals in
UI/UIReferences/ remain untouched. Inventory/crafting, 27-slot Chest, 54-slot
Large Chest and Furnace-family screens now use the supplied frames with native
slot coordinates, GUI scaling consistent with the hotbar, point sampling and
matching mouse hitboxes. Smoker/Blast Furnace use the shared Furnace artwork with
appropriate dynamic titles; burn/progress visualization follows real machine
state. Icons, quantities, tool wear, previews and tooltips use actual game data.

Per the user's clarification, Creative now uses the two provided tabs rather
than the old side-by-side browser. The compass tab shows the nine-column item
catalog/search/scrollbar and real player hotbar; the chest tab shows the player
inventory and equipment. Scrolling, scrollbar dragging, single/full-stack grants,
fresh equipment metadata, normal slot interactions, Q dropping and outside-click
cursor drops remain supported. The reference's baked example items are covered
by live registry entries; its delete button is masked rather than introducing an
unrequested deletion operation. Survival keeps its 2x2 grid; workbenches retain
3x3 crafting in both modes. Creative inventory tabs intentionally have no 2x2
crafting section, matching the supplied artwork.

The user also explicitly requested functional double chests. Two horizontally
adjacent, mutually unambiguous Chest blocks expose a shared 54-slot write-through
view from either half. Each physical block still owns/persists 27 slots, so the
save format, container IDs and chunk ownership do not change. Stable Z/X ordering
keeps the view consistent from either side. New placement rejects triples/larger
clusters; legacy ambiguous clusters remain individually accessible without data
loss. Removing either half drops only that half's contents, leaves the other as a
27-slot chest, and permits rejoining later. Existing world Chest block geometry
is retained; this adds combined storage/menu behavior, not new world-model art.

FirstPersonRenderer receives the same interpolated walking-bob matrix sampled
for the world camera. Its fresh camera-space view is that bob matrix exactly
once; model pose, swing, optional equip transform and placement precede it in
MonoGame row-vector order. It does not reuse the world camera's view matrix or
apply an inverse bob. Settings, walking/airborne eligibility, pause/menu hiding,
legacy precision, aiming and physics are unchanged. Existing swing behavior is
retained. Inspection found no pre-existing equip animation; an independent equip
matrix input is supported/tested without inventing new equip timing.

Verification:
- Debug and Release builds passed with zero warnings/errors. Complete CPU suite
  passed 262/262 (exit 0), including legacy saves and all existing subsystems.
- Focused --menu-update-test passed: recipes/layouts, write-through transfers,
  both-half opening, slot 53 mouse interaction, 54-slot save/load, actual mining
  drops without duplication, rejoining, chunk-edge placement, and triple rejection.
- Actual DesktopGL previews rendered all seven interfaces at 320x240 and 1280x720.
  Inspected Inventory, both Creative tabs, Furnace and Double Chest previews.
  Tests verify real catalog grants and independent arm/item bob/swing/equip
  matrices, including no accumulated bob when disabled. --bobbing-test passed.
- Broader interface graphics suite passed all 24 logged scenarios, including
  crafting, containers, equipment, menus, F1/F3, resizing, exact final PNG pixels,
  failed screenshots and eight alternating F1/F2 texture-state regression images.
  Prior side-by-side, old recovery-message position and Creative 2x2-grid fixture
  assumptions were updated to the explicitly requested tabs/current layouts;
  drop tests still cover Survival inventory and Creative workbench ingredients.
- Seven source/reference PNG hash pairs matched. git diff --check passed.

Main changes: UI/InventoryScreen.cs; Worlds/BlockEntities.cs and World.cs;
Persistence/WorldSave.cs; Rendering/FirstPersonRenderer.cs and TextureAtlas.cs;
Core/Game1.cs; Content/Content.mgcb and seven UI/Menus assets; Program.cs;
Testing/MenuUpdateChecks.cs, RefinementChecks.cs, GameplayRefinementChecks.cs,
DropControlChecks.cs and InterfaceGraphicsChecks.cs. Generated preview files are
menu-<interface>-320.png and menu-<interface>-1280.png in the build output.

Recommended manual checks: tab/search/scrollbar comfort, moving stacks and armor
at preferred resolutions, pairing/opening/breaking chests from either side,
walking/turning/jumping while holding blocks, sprites or an empty hand, and bob
setting toggles. Scripted checks are not physical-input or endurance playtests.
README, world generation, block/item IDs and save versions were not changed.
No publishing or commits performed.

Rendering reference reviewed for the renderer/item-renderer separation:
https://github.com/Marcelektro/MavenMCP-1.8.9/blob/master/src/main/java/net/minecraft/client/renderer/EntityRenderer.java
(the retained classic relationship, not a claim of identical Beta source).

## Original procedural MDSM interface — 2026-11-15

Supersedes the direct-reference-art presentation above. The user requested using
UI/UIReferences as inspiration only and specifically preferred code-native pixel
art. No image-generation tool was used.

Added UI/MdsmUiStyle.cs as the shared procedural art/palette foundation: deep
slate/teal panels, restrained copper accents, recessed slots, small frame notches,
original grid/backpack tab symbols and a corner-bracket hotbar selection. All
menu headings/arrows/decorations now use code and MDSM's existing PixelFont.
Status icons are procedural coral hearts, shield-shaped armor and turquoise air
bubbles, with the existing full/half/empty accounting preserved. There are no
copied menu labels, compass/chest tab sprites, slot backgrounds or status icons.

Kept the recent organization and functionality: inventory and crafting positions,
Creative tabs/search/scrollbar/grants, equipment, Furnace-family displays,
54-slot double chests, tooltips, world save behavior and hand/item bobbing. Fixed
heading placement so the pack title and inventory caption do not overlap the
armor slots. Empty equipment slots have understated H/C/L/B markers.

Removed the nine direct PNG copies from Content and their Content.mgcb entries,
plus obsolete copies in the development build output. Removal was restricted to
files whose hashes matched the untouched reference originals. TextureAtlas no
longer loads any reference UI textures. All originals remain in UI/UIReferences
for study, outside the compiled content pipeline. MGCB cleaned obsolete generated
resources; the compiled UI directory now contains only the existing text.xnb.

Changed: UI/MdsmUiStyle.cs, ClassicHudLayout.cs, Hud.cs, HealthHud.cs, ArmorHud.cs,
BreathHud.cs, InventoryScreen.cs, Rendering/TextureAtlas.cs and Content/Content.mgcb.
No gameplay, persistence, first-person motion, block/item IDs or controls changed.

Verification: dotnet build passed with zero warnings/errors. Focused menu/chest/
crafting/persistence/bob checks and HUD/layout/view-model checks passed. Inspected
new 854x480 HUD and 1280x720 Inventory/Creative previews, then corrected a title
collision and reran the checks. Broader interface graphics suite passed, including
Creative transfers, 26-point armor, breath/Creative visibility, inventory/crafting,
resizing, F1/F3, exact screenshots, failure handling, and eight alternating F1/F2
texture-state regression captures. The full CPU suite was not repeated for this
presentation-only change. Physical-input comfort and extended play remain manual
checks. README was not edited; no publishing or commits performed.

Rendered previews (build output): classic-hud-854.png, menu-inventory-1280.png,
menu-creative-items-1280.png, menu-creative-inventory-1280.png,
menu-double-1280.png and corresponding small-window cases. The retained classic
layout helper/test names describe the layout history, not imported runtime art.

### Silent natural leaf decay - 2026-11-15

Removed the explicit block-break audio request from VegetationSimulation's natural
leaf-decay path. Removal, loot, support checks and timers are unchanged; mined
leaves retain their breaking sounds. Added a regression covering both paths.
Verification: dotnet build --no-restore passed with zero warnings/errors;
--audio-test passed 6/6 and --refinement-test passed 18/18. The missing-clip
warning is expected from the audio suite's deliberate missing-assets fixture.
No manual listening check, publishing or README edits.

### Infinite terrain/cave balance correction - 2026-11-15

Diagnosis and reference:
- The prior Infinite density shaping used a symmetric (surface-y)*relief/16
  term, with relief near 12. It lacked Beta's fourfold negative vertical
  adjustment below the regional center, allowing density noise to hollow out
  ordinary underground rock. The original elevation input also effectively
  varied at enormous scales after octave weighting.
- Infinite caves were intersections of two broad value-noise fields, limited
  to Y=5..58, rather than curved tunnel walks. Every carved cell below Y=10
  became lava. These fields could form broad connected sheets and chambers.
- Technical references (Beta-era source mirror, not modern aquifer generation):
  https://raw.githubusercontent.com/MadMockers/mc-dev/master/net/minecraft/server/ChunkProviderGenerate.java
  https://raw.githubusercontent.com/MadMockers/mc-dev/master/net/minecraft/server/MapGenCaves.java

Implementation:
- BetaDensityGenerator version 2 retains the exact lower/upper/selector noise
  frequencies, octave seeds and historical saturating lattice/extrapolation
  behavior. Adds asymmetric underground density shaping, broad depth/stretch
  controls, smooth regional mountainous relief and blended desert suppression.
  Terrain remains interpolated 3D density, not a solid heightmap. Height, sea
  level, top clearance and bedrock remain unchanged.
- InfiniteCaves replays deterministically seeded neighboring owners, nested
  system frequency, curved pitch/yaw walks, tapered sections, occasional rooms,
  and branching tunnels. Only actual carved rock below Y=10 becomes lava.
  Sections test pre-carve terrain water before carving. Each chunk writes its
  own mask only; request order cannot change paths or boundary decisions.
- Existing bounded lakes/ponds, rivers, ores, dungeons, vegetation and animals
  continue through InfiniteFeatures. Terrain-before/after-carving diagnostics
  reuse the production stage, without decorative structures skewing counts.
- Separate shared FIFO caches retain at most 64 terrain arrays and 64 cave masks
  per generator (about 2 MiB payload each); work remains on existing bounded
  generation workers. No renderer, lighting or fluid simulation rewrite.

Compatibility:
- New Infinite worlds use generator 2. Existing Infinite worlds retain their
  explicit manifest generator 1 for both saved and unexplored chunks, avoiding
  terrain seams and regeneration. Finite worlds are unchanged.
- Existing manifest/chunk schemas and compression remain unchanged. Both
  generator IDs are accepted, a chunk must match its world's generator, and
  every checkpoint/retirement writes the pinned version. No automatic upgrade.

Measured diagnostics (six fixed chunks per seed, 1,536 columns each):
Seed     old surface range/mean   new surface range/mean   base void Y31..45 old/new
173      35..112 / 81.5           59..80 / 69.1             4.41% / 0.00%
-907     10..113 / 55.5           58..82 / 64.2            27.28% / 0.00%
137      31..112 / 73.2           58..96 / 70.6            14.40% / 0.00%
Y46..60 new base void fractions are 0.02%, 1.55%, 2.33%, respectively,
versus 15.13%, 47.87%, 34.80%. Y1..30 is solid in these base samples.
These are representative fixed samples, not a universal biome/seed guarantee.
Deep lava volume is not uniformly reduced for every seed (seed 173 has more
lava in its carved tunnels); the change confines it to bounded tunnel sections.
121 regional chunks (seed 173): 99 gentle chunks, 2 high-terrain chunks and
17 sampled overhang columns. Artificial all-stone masks across 25 chunks contain
80,508 carved cells and 4,530 face-adjacent X-boundary passage connections.

Scripted DesktopGL check on GTX 970: passed real world creation, exploration,
exact +/-12.55 million and 1e12 coordinate rendering, F3, hidden-HUD screenshots,
checkpoints, return/reload and GPU cleanup. Initial default residency reached
625 chunks / 441 meshes after 137 seconds; peak estimated mesh payload during
exploration was 143,952,288 bytes (not measured driver VRAM). Twenty-second
exploration: mean 1.55 ms, 1% low 61.3 FPS, 0.1% low 19.4 FPS; concurrent full
CPU regression work makes these unsuitable for isolated performance comparison.
At 60/144 FPS caps, scripted airborne travel covered all 258 intended blocks
with zero loading frames. Generation/startup latency and frame-time tails remain
practical limitations; this does not claim stutter-free sustained gameplay.

Changed production files: Worlds/Streaming/BetaDensityGenerator.cs,
InfiniteFeatures.cs, InfiniteCaves.cs, StreamingChunks.cs; Worlds/StreamedWorld.cs;
Persistence/InfiniteWorldPersistence.cs. Tests: Testing/TerrainBalanceChecks.cs,
Testing/PrototypeChecks.cs; CLI --terrain-balance-test in Program.cs.
No README edits, publishing, dependency changes or terrain regeneration.

Final carver/performance refinement: uses a local Java-compatible 48-bit LCG
instead of allocating System.Random seed tables for every neighboring owner.
Regional depth/stretch are sampled once per coarse X/Z column, not once per Y.
Final sampled cave masks contain 19,250 cells and 1,018 cross-boundary contacts
in 25 all-stone chunks (superseding the earlier prototype carver counts above).
Final same-workload Debug measurements, six complete production chunks:
version 1 = 710 ms / 5.3 MiB cumulative allocation;
version 2 = 1,065 ms / 10.6 MiB cumulative allocation.
This improves the initial version-2 implementation's 1,841 ms / 27.0 MiB,
but remains about 50% more CPU work than version 1 in this small sample.
These are microbenchmarks, not peak RAM, VRAM or sustained exploration results.

Final DesktopGL rerun after allocation refinement also passed on GTX 970:
625 chunks / 441 meshes reached in 96.58 s; sampled exploration peaked at
130,699,968 estimated buffer bytes, with 129,246,584 managed bytes reported.
20-second exploration mean 1.21 ms, 1% low 78.4 FPS, 0.1% low 25.6 FPS.
60/144 FPS airborne traversal again had zero loading frames; +/-Far Lands and
1e12 rendering, command teleport, hidden-HUD screenshots, checkpoints, reload
and GPU disposal passed. This ran concurrently with Release CPU regression
checks, so these are not isolated benchmarks or a stutter-free guarantee.
No subjective visual or physical-input playtesting was performed. The earlier
runtime figures above describe the initial carver, not the final rerun.

Final verification: Debug and Release builds passed with zero warnings/errors;
final Release --self-test passed 265/265 checks. Debug --terrain-balance-test,
--streaming-foundation-test and --infinite-integration-test passed; the final
full suite also includes their checks. --infinite-graphics-test passed both
before and after the carver allocation refinement. git diff --check passed.
No publishing commands were run. Remaining manual work: assess ordinary cave
finding, mountain/ocean aesthetics and long-session exploration on varied seeds.
Logs: bin/terrain-before.log, terrain-final.log, terrain-final-regression.log,
terrain-final-graphics.log, terrain-build.log and terrain-release-build.log.

### Infinite water and shoreline refinement (generator 3) - 2026-11-15

Diagnosis: the base density fill, fixed-level shared pond/river influence and
independent lake fill competed. Rivers could cut as much as eight blocks of
land before their own depth, and beds/shores used per-block hash mixtures.
There was no unified beach rule for ordinary sea filling. Generator 3 now uses
one InfiniteWaterTerrain geometry/material stage before caves and decoration.
The old feature rules remain reachable only for version-1/2 compatibility.

Water geometry:
- Sea filling stays at Y=62 (the existing SeaLevel=63 exclusive convention).
  Lowland sea floors deepen toward interiors based on distance from actual
  land, with broad bed variation. A bounded bracket/bisection search avoids
  coarse probe-distance bands becoming underwater steps. Beds stay at Y>=42;
  water edits touch no more than a 16-block surface cap, not deep cave density.
- Separate coordinate-owned pond/lake plans choose a containing sampled rim
  and stable water level. Their centers deepen gradually, with irregular
  margins and blended banks. High intruding land remains islands/peninsulas.
  Protected bank rings prevent a lower river from cutting an elevated pond
  open. Intersecting water profiles do not independently raise water levels.
- Rivers use jittered lowland nodes, three curved route candidates and one
  whole-link acceptance decision. The winning corridor is checked at roughly
  three-block intervals across its width. A ridge rejects the whole link, not
  isolated columns. River half-width is roughly 2.2-4.2 blocks, center depth
  3 blocks, with four-block blended banks. Lowland routes can meet sea-level
  water and one another; no full hydrology or new fluid behavior was added.

Materials:
- Gentle shallow shores/beaches favor sand. Deeper beds use spatially coherent
  dirt/gravel patches (36-block noise scale), not per-voxel random mixtures.
  Rivers favor sediment with occasional broad sand patches. Steep wet coasts
  preserve stone. Exposed banks above beaches return to grass or desert sand.
  Materials are applied before ores, structures and vegetation, so structures
  and player edits cannot be overwritten by the shoreline painter.
- Existing generated gravity-block support safeguards remain active.

Performance and organization:
- New Worlds/Streaming/InfiniteWaterTerrain.cs contains immutable plan records,
  their bounded shared cache and a request-local geometry/material context.
  No world-wide scans, persistent full-world masks or GPU changes were added.
- Plan probes sample the exact same interpolated density field without making
  whole remote chunks. Regression checks compare these heights with real tiles.
  Coarse density columns are shared by planning and chunk generation. Hot
  cache-hit paths avoid factory/loop closure allocations; deep cave wetness
  probes bypass surface planning below the bounded excavation cap.
- Per-generator limits: 256 plans, 8,192 scalar heights, 512 coarse density
  columns, 128 raw terrain chunks for v3 (4 MiB raw payload), and the existing
  64 cave masks. Working column/material maps belong only to the active request.
  GPU residency, fog, rendering distance and finite-world generation unchanged.

Compatibility: generator field advances to 3 for newly created Infinite worlds.
The existing manifest/chunk schemas, compression, IDs and storage are unchanged.
Existing v1/v2 worlds stay pinned to their version for saved AND unexplored
chunks; there is no regeneration or automatic upgrade. Density arrays for v3
are byte-identical to v2. The Far Lands frequencies, octave sequence and Java
saturation/extrapolation remain unchanged.

Files added: Worlds/Streaming/InfiniteWaterTerrain.cs,
Testing/InfiniteWaterChecks.cs. Modified: Worlds/Streaming/BetaDensityGenerator.cs,
Worlds/Streaming/InfiniteFeatures.cs, Testing/TerrainBalanceChecks.cs,
Testing/PrototypeChecks.cs, Program.cs, and this summary. README not edited.

Diagnostics: across flat 512x512 profile fixtures sampled every two blocks,
seeds 173/-907/137 retained separate lake, pond and river water (these are wet
column samples, not feature counts). Lake maximum depth=9; maximum river cut=5.
A gradual coast's maximum adjacent floor step=2; deep sediment transitions
were 0, 0, 1 over each tested 29-block interval. Broad one-block flooding is
explicitly checked to become >=8 blocks deep away from shores. Natural basin
probes on three seeds reached max depths 16,16,17; real pond/lake/river/sea
profiles passed sampled containment, cap bounds and sediment support checks.

The new tests cover reverse-order/chunk-edge profile and material consistency,
no hill trenching, no deep-rock opening, rocky coasts, coherent patches, source
containment, exact planning heights, full production determinism, generated
sediment support, v3 snapshot roundtrips and v2 record compatibility. Existing
version-pinning tests now save/load and compare every block for both v1 and v2.
CLI: --infinite-water-test; all checks also join --self-test.

Final verification: Debug and Release dotnet build passed with zero warnings or
errors; final Release --self-test passed 268/268. The focused water suite passed
all three check groups. Final --infinite-graphics-test passed on GTX 970 at
1080p, including generation, exploration, negative/positive Far Lands and 1e12
positions, F3, hidden-HUD screenshots, checkpoint/reload and GPU disposal.
Scripted initial default residency: 625 chunks / 441 meshes in 32.07 s.
20-second exploration: mean 0.71 ms, 1% low 453.1 FPS, 0.1% low 138.9 FPS;
peak estimated renderer payload 132,520,752 bytes, managed sample 119,899,528
bytes. These are estimates/samples, not actual driver VRAM or peak process RAM.
Airborne 60/144 FPS traversals recorded zero loading frames. Graphics ran
alongside CPU regression work; this is not a sustained isolated benchmark.

Generation cost remains a limitation: same six complete Release chunks measured
v2 387 ms / 12.7 MiB cumulative allocation, v3 1,473 ms / 20.5 MiB. This cold,
partly scattered sample includes new regional route/basin planning. Caches and
worker counts are bounded, but do not interpret stable short gameplay samples
as proof that generation has no additional cost. No baseline-vs-final isolated
long-session performance claim is made.

Logs: bin/infinite-water-final.log, bin/water-final-regression.log,
bin/water-final-graphics.log, bin/water-build.log, bin/water-release-build.log.
No manual physical-input or subjective visual playtesting performed. Remaining
manual checks: long river walks and confluences, beach widths and rocky shores,
desert/forest transitions, and prolonged fast exploration over varied seeds.
No publishing commands, distribution builds, dependencies, artwork, save schema
changes, README edits or existing-world regeneration.

### Fix cross-shaped underwater ridges and dry sea-level dirt - 2026-11-15

Confirmed causes:
- The four cardinal-only coast-distance rays raised the sea floor in narrow
  north/south/east/west arms around small land features. Sediment painting then
  capped that retained terrain with gravel. These were unintended generated
  ridges, not intentional structures. Before-fix reproduction: seed 173, twelve
  blocks from an isolated island, axial floor Y=56 versus diagonal Y=49.
- Base surface painting required Y>=63 even though solid terrain at Y=62 is
  above the existing sea surface. The dry-land material fallback returned that
  inherited Dirt unchanged. Snow/vegetation placement consequently skipped it.

Correction:
- Replace ray probing with an exact 2D Euclidean shoreline distance field.
  Build only requested 16x16 output tiles, using a 36-block halo and two linear
  squared-distance passes. Test solid land at sea level rather than treating
  floating overhangs as shores. Cache at most 64 tiles (64 KiB float payload),
  pool the bounded temporary field, and retain existing generation workers.
  Geometry stays deterministic across signed chunk boundaries and cache order.
- Permit sky-exposed Grass at Y=62 in the v3 base painter. Restore dry exposed
  Dirt to Grass in the shoreline fallback, preserving desert Sand, true wet
  sediments, beaches and rocky shores. Lower soil and buried soil remain Dirt.
- No density/cave/Far Lands algorithm, block ID, save layout or renderer changes.
  This is a v3 generation bugfix: v1/v2 behavior remains pinned and unchanged.
  Already saved terrain is preserved, so stored pillars/dirt are not rewritten.

Files: Worlds/Streaming/InfiniteWaterTerrain.cs,
Worlds/Streaming/BetaDensityGenerator.cs, Testing/InfiniteWaterChecks.cs,
and this summary. Existing uncommitted work was retained; README not edited.

Regression checks cover radial versus axial isolated-island bed heights on
three seeds, exact distance against brute-force Euclidean values across signed
chunk boundaries/cache reuse, floating overhang exclusion, dry Y=62 soil, and
all existing water profiles/production/containment checks. Density comparison
allows exactly the intended exposed Y=62 Dirt-to-Grass change; all other base
block differences still fail. The old ray regression failed before the fix.

Debug and Release builds passed with zero warnings/errors. Scripted Release
DesktopGL check passed on GTX 970 at 1080p: default residency 625 chunks / 441
meshes, initial preparation 42.13s; 20s exploration mean 0.76ms, 1% low 367.7 FPS,
0.1% low 115.3 FPS, maximum estimated renderer buffer payload 136,428,336 bytes.
Airborne 60/144 FPS checks recorded zero loading frames; exact Far Lands/1e12
teleports, hidden-HUD screenshots, checkpoints, reload and GPU cleanup passed.
These are short scripted samples concurrent with CPU tests, not isolated
long-session performance results or measured driver VRAM. No physical-input
or subjective visual playtesting was performed; no publishing commands run.

Final full Release regression suite passed 270/270 checks, including the new
island-ridge, exact-distance/seam and exposed soil cases. git diff --check passed.
Logs: bin/shore-before.log (reproduced failure), bin/shore-after.log,
bin/shore-regression.log, bin/shore-graphics.log, bin/shore-fix-build.log,
bin/shore-release-build.log. Saved-world edits were not performed.

### Creative fast-flight toggle - 2026-11-15

Left or Right Ctrl now toggles the existing 3x Creative flight speed on each
fresh key press. Holding/releasing Ctrl leaves the selected speed unchanged.
Input is sampled once per gameplay frame, outside fixed simulation steps; no
Survival sprinting was added. Inventory/pause Ctrl presses do not toggle flight.
New world entry and leaving Creative reset to normal flight. No save changes.

Added Input/CreativeFlightInput.cs; integrated it in Core/Game1.cs and updated
the Controls menu in UI/MenuInformation.cs. Extended GameplayRefinementChecks
for both Ctrl keys, held/released input, repeated presses at 30/60/144/360 input
updates per second, mode transitions and reset. Existing movement tests verify
normal/boosted speed, collision and unchanged Survival walking/crouching.
Build passed with zero warnings/errors; --gameplay-refinement-test passed 10/10;
git diff --check passed. No physical-input playtest, publishing or README edits.

### Double-tap Creative flight / gravity - 2026-11-15

Two distinct Space presses within 0.3 seconds toggle Creative flight. Disabling
flight reuses ordinary gravity, terminal velocity, ground movement, jumping,
crouching, edge protection, stepping, swimming and collisions. Creative mode
itself remains active, retaining invulnerability and all inventory/mining rules.
Flight changes reset movement/fall tracking; the second tap does not queue a
normal jump. Held Space cannot repeatedly toggle. Menus cancel a pending tap;
world entry resets to flight. Flight state is transient, not new save data.
Ctrl's speed toggle only affects actual flight. Walking Creative gets normal
walking bob and movement audio. Existing Survival movement remains unchanged.

Updated Input/CreativeFlightInput.cs, Core/Game1.cs, Gameplay/Player.cs,
Gameplay/ViewBobbing.cs, Audio/PlayerAudio.cs, UI/MenuInformation.cs and
Testing/GameplayRefinementChecks.cs. Tests cover double/slow/held taps, menus,
mode reset, gravity matching Survival, safe landing, jumping, resumed hovering
and 30/60/144/360-update timing. Build: zero warnings/errors; gameplay refinement
10/10, collision 5/5, audio 6/6 and bobbing checks passed. Missing-asset audio
warning is the expected fixture. No physical-input playtest, publishing or
README edits; the full expensive world-generation suite was not repeated.

### Infinite-first world creation and Legacy option - 2026-11-15

World creation now defaults to Infinite and offers only Infinite and
Legacy (1024x1024), in that order. Labels no longer show Infinite's height or
the Legacy world's 128-block vertical dimension. Legacy still uses the existing
WorldSize.Large identity and actual 1024x128x1024 dimensions.

WorldSizes.Creatable is separate from the unchanged four-entry finite-size
registry. Existing Small, Normal, Large and Massive enum IDs, dimension
validation, older height migration, generation and serializers are unchanged.
World listing/loading is not filtered by the new creation list. Existing Large
worlds also display the Legacy label; player-assigned world names are untouched.
No existing world was resized, regenerated, renamed or deleted.

Updated Worlds/WorldSize.cs and UI/MenuController.cs. Added focused checks in
Testing/WorldRuleChecks.cs for defaults, exact labels, both wrapping directions,
all supported saved dimensions and persistent IDs. Updated Infinite/Mob/UI/world-
rule graphics fixtures to the two-option selector; the isolated Massive notice
artwork regression remains tested without exposing Massive as a creation option.
Mob creation assertions now use Legacy's established 512-mob shared budget.
The world-rule graphics harness uses a bounded 120-second elapsed deadline,
rather than the old rendered-frame count, for creating the larger Legacy world.
The interface graphics check's stale hold-Ctrl assumptions were updated to the
already-implemented Ctrl toggle; no gameplay behavior changed for this task.

Build passed with zero warnings/errors; --world-rules-test passed all 4 groups.
README not edited. No save-format changes or publishing commands.

Final graphical verification passed: --world-rules-graphics-test created and
loaded the actual Legacy world, and --interface-graphics-test passed creation
navigation, menu rendering, existing interfaces and all eight F1/F2 regression
captures. Screenshot-failure messages are expected negative fixtures. No manual
physical-input playtest was performed. git diff --check passed. Logs are
bin/creation-sizes-build.log, creation-sizes-tests.log,
creation-sizes-graphics.log and creation-sizes-interface.log.

### Cached 3D inventory block icons - 2026-11-16

Inventory/Creative flat block tiles now use classic-style orthographic models.
Rendering/InventoryIconAtlas.cs bakes every registered block icon once during
TextureAtlas content initialization into a transparent 512x512 target with 32px
tiles. UI rendering remains SpriteBatch draws: no per-frame geometry generation,
3D icon rendering, texture readbacks or per-slot GPU targets. Models share one
orientation, auto-fit their projected bounds with margins, point sampling,
alpha testing, depth testing and the existing directional face shading.

ChunkMeshBuilder.AppendInventoryItem reuses existing item geometry, face tile
mappings, Door edges, Pane UVs, cactus geometry and the complete two-half Bed.
Torches use the existing narrow cuboid/cap UVs; Slabs/Stairs keep their shape;
Fence/Gate posts/rails crop texture subregions instead of compressing full tiles.
Stairs face toward the inventory camera; furnace/chest fronts are visible.
This new entry point leaves world/held/dropped-item geometry paths unchanged.

The shared ItemIcons.Draw path supplies Creative catalogs, hotbars, inventories,
crafting/output previews, equipment, chests/furnaces and cursor-held stacks.
Quantity labels/durability bars and all UI layout/interaction code are retained.
Non-block tools, equipment, food and crossed vegetation remain original 2D
sprites. Cached alpha bounds center visible pixels without enlarging tiny art
or altering its atlas tile, original colors, pixel shapes or texel scale.

TextureAtlas owns the generated icon resource and disposes it on explicit game
shutdown or Content terrain disposal. External ContentManager textures remain
owned by ContentManager. Baking restores the target, viewport/scissor, blend,
depth, rasterizer, sampler, index and texture bindings; the texture slot is
explicitly rebound for DesktopGL. Baking happens only at content initialization,
when no terrain vertex buffer is bound, and clears its temporary vertex binding.
No original reference artwork, terrain/item textures, Content entries, saves,
item IDs, world rendering, UI skins or gameplay systems were modified.

Files: Rendering/InventoryIconAtlas.cs (new), Rendering/TextureAtlas.cs,
Rendering/ChunkMeshBuilder.cs, UI/InventoryScreen.cs, Core/Game1.cs,
Testing/InventoryIconChecks.cs (new), Testing/PrototypeChecks.cs, Program.cs.
CLI: --inventory-icon-test; CPU geometry checks join --self-test.

Verification: dotnet build passed with zero warnings/errors. Icon GPU/geometry
checks passed: all model types nonempty, transparent margins, per-face tile
coverage, UV bounds, slab/door/torch proportions, 2D crop pixel preservation,
previous-target contents/state restoration and idempotent resource disposal.
--menu-update-test passed including double-chest ownership and persistence.
--interface-graphics-test passed existing menus, crafting/containers, item and
world rendering, resize/HUD controls, and all 8 repeated/alternating F1/F2 PNG
texture-state regression captures. Intentional screenshot-write failure output
is expected. The final fence UV/lifetime refinement was followed by rerunning
the icon and menu checks. The full expensive CPU generation suite was not rerun.
git diff --check passed. No publishing commands or README edits.

Inspected generated inventory-icons-preview.png and menu-creative-items-1280.png
in bin/Debug/net9.0; the transparent cache is inventory-icon-atlas.png. These are
scripted previews, not physical-input or extended gameplay tests. Remaining
manual check: preferred icon sizing/appearance across personal UI scales and
prolonged inventory usage. Reference PNGs were inspected for layout/style only.

### Sandstone - 2026-11-16

Added stable block/item ID 89, leaving all previous IDs intact. Ordinary opaque,
solid, non-falling cube; stacks to 64. Hardness 0.8, wooden-or-better pickaxe
required to collect; hand breaking is possible but yields nothing. Drops itself
with a valid pickaxe, uses existing stone sounds, and automatically appears in
the Creative catalog, held/dropped rendering and cached 3D inventory icons.
Classic shaped recipe: four Sand in a 2x2 square -> one Sandstone, with normal
2x2/3x3 offset, preview and atomic consumption behavior.

Added original deterministic 16x16 art to existing terrain atlas slots 81 (banded
side), 82 (pale top), 83 (rough bottom), and Tools/GenerateSandstoneArtwork.ps1
to reproduce it. Exact RGBA comparison against the previous atlas confirmed all
768 changed pixels are within those three formerly unused tiles. Existing art
is pixel-identical. No new content dependency or texture filtering change.

SandstoneSurface.Thickness selects 0..3 from seed and absolute X/Z (independent
of chunk generation order). Infinite v3's existing surface-material pass places
it just after its three-block natural sand filler, on underlying Dirt/Stone;
non-sand columns and unrelated materials are unchanged. High desert surfaces
use the same rule. Existing finite terrain deserts and natural lake/beach
placement sites also receive the filler without a separate whole-world scan.
This is not an ore pass, runtime sand conversion, or gravity simulation update.
No player-placed sand is converted. Sources, coast geometry, 3D density, cave
paths, historical Far Lands noise and existing saved blocks remain intact.
Existing save schemas/compression need no change for the new registered ID.

Changed: Worlds/Blocks.cs, SandstoneSurface.cs (new), TerrainGenerator.cs,
LakeGenerator.cs, MajorLakeGenerator.cs, Streaming/InfiniteWaterTerrain.cs;
Gameplay/MiningRules.cs; Inventories/Crafting.cs; terrain.png; artwork tool;
Testing/SandstoneChecks.cs (new), CraftingChecks.cs (expected recipe count
89->90), PrototypeChecks.cs and Program.cs (--sandstone-test).

Verification: build zero warnings/errors; sandstone checks cover registry,
recipe offsets/preview/consumption, pickaxe/hand behavior, every filler thickness,
1,024 desert columns, World/inventory and chunk roundtrips, negative/chunk-edge
coordinates and a Far Lands chunk. Texture comparison passed. Crafting suite,
GPU inventory/icon suite and all infinite-water regression groups passed.
Inspected the new 3D sandstone preview. No manual physical-input playtest or
publishing performed; full expensive CPU generation suite was not repeated.
README untouched. Existing saved terrain is not regenerated by this addition.
Reference properties/history: https://minecraft.wiki/w/Sandstone . The random
0..3 filler requirement follows the requested Beta surface-layer behavior;
MDSM keeps coordinate hashing rather than introducing chunk-order RNG state.

### Placed fence/gate texture correction - 2026-11-16

The inventory bake had cropped plank UVs, but world meshes still drew entire
legacy Fence/Gate sprite tiles across each bounding-box face. Corrected placed
Fence posts and connected rails to use the same cropped plank mapping as the
inventory. Gates now render actual posts and rails within their existing
oriented/open bounding envelope instead of a solid sprite-textured panel.

AppendWoodBox is shared by world and inventory Fence/Gate meshes, with per-face
pixel regions determined by physical cuboid dimensions. Texture sampling,
directional shading and world light remain on the existing path. Geometry is
built only during chunk meshing, not every frame. Fence connections, all gate
facings/open states, 1.5-block collision barriers, placement, interaction,
save metadata and assets are unchanged. Existing placed blocks get the new
rendering on chunk rebuild/reload; terrain regeneration is not required.

Files: Rendering/ChunkMeshBuilder.cs and Testing/PlacementUpdateChecks.cs.
New checks cover all 16 Fence connection masks and all four open/closed Gate
orientations, exact UV span vs face dimensions, post/rail geometry counts and
unchanged Gate collisions. Build passed with zero warnings/errors; all placement
update/mining/held-model/combat regressions passed; --inventory-icon-test passed.
Inspected complete-world-models.png from the scripted GPU scene. No physical-
input playtest, README edits, publishing, save changes or unrelated asset edits.

Final --interface-graphics-test passed, including actual placed Fence/Gate
rendering and open-state changes, other special blocks, world/entity/UI texture
state preservation and all eight F1/F2 PNG regressions. Screenshot failure text
is the expected negative fixture. git diff --check passed. Logs:
bin/fence-uv-build.log, fence-uv-tests.log, fence-uv-icons.log,
fence-uv-graphics.log. The full CPU generation suite was not repeated.

### Held Fence / Fence Gate model follow-up - 2026-11-16

Removed the stale fence/gate branch from AppendItem. Held and dropped Fence /
Fence Gate models now use the same AppendFenceItem cuboids and cropped plank
UVs as inventory icons: center-post fence vs two-post, five-part gate. Existing
first-person placement, scale, swing/equip transforms and lighting are unchanged.
The shared append path preserves previously appended dropped-item geometry.
Placed-block geometry/collision and all other items are unchanged.

Files: Rendering/ChunkMeshBuilder.cs, Testing/InventoryIconChecks.cs,
Testing/PresentationChecks.cs (gate representation is now 180 vertices rather
than the obsolete 108-vertex fence copy). Added direct first-person geometry/UV/
color comparisons against the canonical icon model, multi-drop append safety,
real first-person GPU renders and wood-color visibility checks for both items.
Saved held-fence.png and held-gate.png in bin/Debug/net9.0 and inspected the gate
render. The preview explicitly restores texture binding after its own readbacks.

Build zero warnings/errors; --inventory-icon-test and --placement-update-test
passed including existing held-model, placement, mining and combat regressions.
No physical-input playtesting, publishing or README edits; no save/asset changes.

### About menu wording - 2026-11-16
Replaced Settings > About with the three paragraphs supplied by the project
owner, preserving their wording. Existing responsive wrapping and scrolling
remain intact. Updated the About acknowledgement regression expectations.
README, gameplay, saves and assets were not changed. No publishing performed.
Verification: dotnet build --no-restore succeeded with zero warnings/errors.
--interface-graphics-test passed, including main/pause information navigation,
responsive menus and screenshot regressions. Expected failure fixtures logged
screenshot write errors. No physical-input manual playtesting was performed.

### Menu visual refresh and generated panorama - 2026-11-16
Compared old gray/yellow menus with MdsmUiStyle used by the hotbar, inventory,
chests and crafting screens. MenuChrome now reuses their teal frames, dark
insets, brass focus indicators and bevels for buttons, sliders, choices,
text fields, information panels and world lists. Input/layout rules remain.
The main title uses code-drawn bevelled/extruded MDSM lettering; the proposed
subtitle was removed at the owner's request. No image generation was used.

MenuPanorama renders six actual world screenshots as a rotating sky cube,
with an elapsed-time/bounded phase (~349 seconds per revolution). Contrast
curtains preserve legibility. Pause/death/sleep and in-world Settings keep
existing gameplay backdrops. Only six 1024-square images (~24 MiB uncompressed
texture pixels) remain resident; no background world or simulation runs.
Textures and effect are disposed with menus, including partial-load failures.
Content.mgcb copies the six PNGs into the normal Content/UI/Panorama path.

Development capture tool: --capture-menu-panorama from the project root.
Generated random Normal world seed 1866941503; spawn (256.5,95.01,256.5),
photograph eye (220.5,99,240.5), near-spawn forest/desert/cliff landscape.
Camera's internal capture FOV uses 90 degrees; gameplay defaults remain 75.
Capture metadata is in Content/UI/Panorama/capture.txt. No player saves were
created or changed by capture; world generation and gameplay are unchanged.

Verification: dotnet build --no-restore: zero warnings/errors. New
--menu-style-test passed elapsed-time rotation at 30/360 Hz, all-direction
background coverage, information layout checks, and menu render previews at
320x240, 854x480 and 1280x720. Inspected main menu and small Settings PNGs.
--interface-graphics-test passed navigation, actual final-frame screenshots,
resizing, and all eight F1/F2 graphics-state regressions (write-failure fixtures
intentionally log errors). --menu-update-test passed existing inventory,
crafting/chest layouts, double-chest persistence and hand/item bob checks.
Final subtitle-free build and preview checks passed. No physical-input or
long-duration animation playtest; no publishing; README remains untouched.

### UI reference refinements - 2026-11-16
Inspected both current/improvement PNG pairs (including pixel-level differences).
Removed the dotted trim in shared MdsmUiStyle.Frame; this applies to main/pause
menus, Settings, information/world-management panels, inventory, crafting,
containers and Creative tabs. Kept the existing palette, bevels and geometry.
Main-menu MDSM lettering and panorama images/animation were not modified.

Split hover from keyboard focus in MenuChrome and MenuController. Orange side
bars appear only for actual mouse hover on enabled controls. Initial focus no
longer highlights Create New World. Keyboard navigation retains a quiet teal
underline after navigation input; activation/selection behavior is preserved.

Creative search text now uses scale-aware padding and vertical centering;
inventory/container headings gained breathing room below the top border.
Centered the Creative scrollbar between the item grid and panel edge, with
recessed grip ridges matching the improvement reference. BrowserTrack is shared
by drawing and mouse hit-testing so scrollbar dragging follows the new position.
No assets were generated, redrawn or changed. All UI changes are drawn in code.

Build: zero warnings/errors. --menu-style-test passed, with new actual-menu
startup/hover/hover-exit/keyboard-activation pixel checks, clean frame checks at
scales 1/2/3, centered track and grip checks, and existing panorama/layout tests.
--menu-update-test passed inventory/crafting/single+double chest/furnace/Creative
previews and existing input/persistence checks. Inspected main menu and Creative
preview PNGs against the references. No physical-input manual playtest.
README unchanged. No publishing or distribution builds.
--interface-graphics-test also passed existing menu navigation, resizing,
final-frame PNG checks and all eight alternating F1/F2 render-state regressions.
Screenshot write-failure fixture messages are expected. Final diff check passed.

### Water-surface swimming bob - 2026-11-16
Root cause: holding Space reset vertical speed to 2.8 blocks/s on every water
contact; feet leaving water immediately switched to gravity 28, repeatedly
launching the player across the surface. Player now uses momentum-preserving,
gently damped surface buoyancy while swim-up is held, with a ~1.8 second natural
bob period. The analytic spring step keeps its motion independent of timestep.
Deep swimming ascent, release-to-sink, normal land jumps, Creative flight and
horizontal movement remain on their existing paths. Surface contact queries are
bounded to nearby foot cells and use existing fluid corner heights, including
local/absolute coordinate translation for streamed worlds. No camera-only motion,
new timers, save changes, or world-wide scans were introduced.

Added WaterChecks.SurfaceBobbing to the full CPU suite and --swimming-test for
focused execution with existing swimming/fall resistance/pig checks. At 30, 60,
144 and 360 updates/s the tests observed seven direction reversals over the
six-second measured surface interval, with matching Y ranges 5.362..6.308 on
a source-water surface Y=5.889 (initial ascent oscillation damps toward floating).
Tests cover collision/health, bounded amplitude, slower oscillation, matching
trajectory and release-to-sink. Build: zero warnings/errors. Existing swimming
checks passed; --collision-test passed 5/5 and --gameplay-refinement-test passed
10/10, including normal jumping/step-up/flight and mode transitions.
No physical-input/visual playtest; the subjective bobbing feel remains a manual
check. README not edited. No publishing.

### Tighter water-surface buoyancy - 2026-11-16
Retuned surface restoring strength from 12.25 to 28 and damping from 0.6 to
2.2. Reduced above-water buoyancy reach from one block to 0.45 blocks; beyond
that normal gravity applies. This shortens lift, arrests upward momentum and
settles quickly while preserving continuous buoyancy across the surface.
Deep ascent/release sinking/land physics/Creative flight remain unchanged.
Strengthened the surface regression with a 0.2-block above-water peak limit
and a settling tolerance after four seconds. At 30/60/144/360 updates per
second measured surface interval Y was approximately 5.658..5.911 versus the
previous 5.362..6.308 (water surface 5.889). Build zero warnings/errors;
--swimming-test, 5/5 collision checks and 10/10 gameplay refinements passed.
Subjective in-game feel has not been manually playtested. No publishing or
README changes.

### Sustained surface swim strokes - 2026-11-16
The damped spring was the wrong model for the requested continuous in/out motion:
it necessarily settled at a floating equilibrium. Replaced it with a repeating
stroke with explicit rise/return phases. Swim-up pushes upward at 2.2 blocks/s;
airborne motion uses normal gravity 28. Water brakes the returning descent toward
0.65 blocks/s. Another stroke starts only after feet dip 0.28 blocks beneath the
surface, preventing rapid contact-triggered relaunches. No idle sinusoid/camera
animation or spring equilibrium remains. Local integration steps are bounded at
240 Hz within the existing capped player update; collision still sweeps the final
motion. Releasing Space, mode/position resets and leaving water cancel the stroke.

Replaced the prior settling expectation with 30-second stationary AND moving
surface tests at 30/60/144/360 updates/s. Every two-second window after initial
ascent must include both below-water and above-water motion. Measured periods
0.608-0.613 seconds and feet Y approximately 5.606..5.981 on surface Y=5.889,
matching between stationary/travelling cases; tested bounded height, intact
health/collision, release-to-sink and continued horizontal travel.
Build zero warnings/errors; --swimming-test passed existing swimming checks and
all eight sustained cases; --collision-test 5/5; --gameplay-refinement-test 10/10.
No manual visual/physical-input test, README edits or publishing.

### Shore exits and softer recurring water splashes - 2026-11-16
Raised open-water stroke ascent to 3.6 blocks/s (observed ~0.24 blocks above
source-water height). When swimming toward a low solid bank with clearance,
the exit stroke uses the existing jump impulse; normal swept collision still
handles headroom and landing. This permits climbing onto banks a block above
the water voxel instead of remaining stuck against them. Open-water strokes
remain separate from the stronger deliberate shoreline exit.

Transition audio now uses actual water crossings at gain 0.35 (65% quieter)
and a shared one-second gameplay-time cooldown. Per the owner's clarification,
bobbing remains audibly splashy at reduced frequency; the initially attempted
silent/hysteretic water-state filter was removed. No delayed sounds or periodic
fake events: only real crossings trigger sounds. Game1 passes simulation dt to
PlayerAudio; pause does not advance its clock. Existing WAV assets are unchanged.

Build zero warnings/errors. --swimming-test passed 30-second stationary/moving
bobs at 30/60/144/360 Hz plus full-block shoreline exits and blocked-headroom
cases at each rate. --audio-test passed 6/6, including sustained bob splashes
that are non-silent, rate-limited and quieter across all four rates, plus real
entry/exit events. Expected missing-audio fixture warning remains intentional.
Collision checks 5/5 and gameplay refinement checks 10/10 passed. No manual
listening/visual playtest or publishing. README unchanged.

### Beta-reference held-item presentation - 2026-11-16
Inspected the six supplied Coal/Cobblestone/Dirt/Log/Sword/Torch screenshots.
Held items now use the full camera viewport and a 70-degree projection rather
than the old small inset viewport. Shared HeldItemPose defines block, tool,
loose-item/vegetation and torch poses, with large lower-right framing and top/
side visibility for cubes. Existing specialized block geometry is preserved.
Held torches now reuse the real narrow cuboid with cropped side/cap UVs instead
of crossed planes. Empty-arm geometry/framing was preserved.

Added HeldSpriteMeshes: cached thin extrusion of each item's existing 16x16
sprite silhouette. Front/back use unchanged artwork, exposed pixel edges use
matching texel colors and directional shading. Atlas alpha is read once at
renderer initialization, restoring the native GL texture binding afterward;
meshes are cached lazily by registered item and upload only on selection change.
Face UVs align to pixel boundaries to prevent cracks against edge geometry.
No asset edits, new textures, persistent IDs, save changes or dependencies.

Local swing/equip transforms remain before placement and camera-local walking
bob remains in View exactly once. All graphics operations stay on the rendering
thread. Viewport, blend, depth, rasterizer and point sampler are restored as
before; world/HUD visibility logic is unchanged. HUD elements draw afterward.

Owner feedback identified incorrect sword/coal angles in the initial previews.
Adjusted sprite yaw to -0.15 radians and gave tools/loose items distinct roll
baselines (0.10/0.25 radians); recentered these categories to retain the reference
lower-right framing after the yaw correction. Block/torch poses unchanged.
Current previews: bin/Debug/net9.0/held-reference-{item ID}.png, including sword
273, coal 260, dirt 2, cobblestone 7, log 4 and torch 46.

Verification: final dotnet build --no-restore zero warnings/errors. New
--held-item-test checks all obtainable item selections, sprite cache reuse and
extrusion/UV bounds, six real GPU reference renders, 320x240/1280x720/2560x1080
rendering, clear crosshair, single bob application, swing/equip and device state.
Updated prior presentation checks for the intentional full-viewport projection
and 36-vertex solid torch. --classic-hud-test passed, including empty arm framing.
--bobbing-test, --inventory-icon-test and --menu-update-test passed, including
previous corrected fence/gate meshes and double-chest persistence. The full
--interface-graphics-test passed world/entity/material/menu and all eight F1/F2
pixel/state regressions before the final sprite-angle-only adjustment; focused
held tests and bob/icon/menu checks were rerun after that adjustment. A build
attempt during the running graphics suite hit an executable lock; after the
suite exited the clean build passed without warnings. Static GPU previews were
inspected; no physical-input animated playtest or claim of pixel-identical
Minecraft artwork. README untouched. No publishing or distribution builds.

### In-place held-item handedness correction - 2026-11-16
Owner clarified the orientation issue requires reflection, not further rotation.
HeldItemPose now reflects the posed geometry in camera-local X before swing,
equip and camera placement. The screen anchor is unchanged, so the model stays
on the right while its handedness is reversed. The empty arm is unchanged.
Reflected solid models use reversed face culling; sprite extrusion remains
explicitly double-sided. Artwork/meshes, positions, scales and animations were
not otherwise altered in this correction. Re-rendered and inspected sword and
coal previews; mirror is visible around the same right-side anchor.
Added registry-wide negative-determinant/right-side checks and explicit retained
coal/sword anchor checks. Final build zero warnings/errors; --held-item-test,
--bobbing-test and --inventory-icon-test passed. No publishing or README edits.

### Correct sword grip against explicit side-by-side reference - 2026-11-16
Compared MDSM-Sword-Held-Item-Reference.png directly with the supplied Beta sword
screenshot. The previous blanket reflection made the blade point up-left;
the reference blade rises up-right from a low right-hand grip. Removed the
reflection for tool sprites specifically. Corrected tool yaw/roll to 0.12/0.35
radians and moved its camera-space anchor to (1.05,-0.55,-1), retaining scale
1.65, the existing artwork/extrusion, and all animation composition. Other
representation categories (blocks, torches, loose items and arm) are unchanged.

Added projected grip-to-tip tests for every sword tier, requiring up-right
orientation and a 10-35 degree projected blade axis from vertical. Added a GPU
stone-sword footprint check for right-edge framing and blade height. Current
1280x720 preview: leftmost pixel X=932 and top Y=247; reference at that scale is
approximately X=960, Y=236. These compare pose/framing, not differing artwork.
Inspected the final GPU preview at bin/Debug/net9.0/held-reference-273.png.
Final build zero warnings/errors; --held-item-test, --bobbing-test and
--menu-update-test passed. No animated physical-input test or publishing.
README unchanged.

### Facing correction from explicit wrong/corrected item pair - 2026-11-16
Inspected MDSM-SwordFacingDirection-Wrong-Reference.png and its Corrected pair.
They demonstrate an in-place horizontal image reflection, not the up-right blade
target assumed in the preceding pass. Both supplied files are actually 3440x1369;
previews now include that exact client size plus 3440x1440 and other aspect ratios.

Added a presentation-only camera-space reflection after the base item pose. It
reflects projected X/-Z about the visible painted-face center, preserving Y and
Z. A simple negative X scale about the world anchor was not equivalent under
perspective. Framing points use the sprite's painted mid-plane, with pure-black
outline/padding excluded (falling back to opaque pixels for all-black artwork).
Vertical clipping prevents an off-screen handle from shifting the visible pivot.
The correction is computed on selection change and cached alongside sprite data;
there is no per-frame geometry generation, readback or full-frame render target.

Only non-block held items receive the new correction. Tools, food, loose resources
and other item sprites share it; every item with a block mapping bypasses it,
including sprite-based Bed items. Held block and empty-arm poses are unchanged.
Swing/equip animations are applied after the facing correction at the original
anchor, and walking bob remains in View once. No world/HUD/physics/assets/save
changes. Source updates: HeldItemPose, HeldSpriteMeshes, FirstPersonRenderer and
HeldItemChecks. This supersedes the prior up-right-only sword regression.

Tests now cover every non-block item's horizontal projected reflection with
unchanged projected Y/Z across 4:3, 16:9 and ultrawide; assert every held block's
actual effect World matrix remains unchanged; and render dirt/sword/coal at
320x240,1280x720,2560x1080,3440x1440,3440x1369 with animation/state checks.
Saved and inspected held-facing-273-3440x1369.png and 3440x1440.png under
bin/Debug/net9.0, against the corrected reference. No pixel-identical reference
match is claimed; orientation, framing and projection were the comparison.
Final build zero warnings/errors; --held-item-test, --bobbing-test,
--inventory-icon-test and --menu-update-test passed. No physical-input animated
playtest or publishing. README untouched.

### Creative cursor deletion and trash slot - 2026-11-16
Added explicit InventoryInteraction.DeleteCursor, clearing the whole cursor stack
and its original-slot bookkeeping. Only Creative UI actions invoke it.
In the Items tab, clicking a real catalog item with an occupied cursor deletes
that cursor stack and returns immediately: no simultaneous grant, inventory
transfer or world drop. Empty-cursor left/Shift clicks retain existing catalog
grants; right clicks with an occupied cursor also delete. Empty catalog cells,
search, tabs and normal inventory transfers do not act as trash.

The Creative Pack tab now has a code-drawn red inset slot and X immediately to
the right of the hotbar, following Creative-Inventory-Delete-Slot-Reference.png.
Left/right click deletes the entire held cursor stack, including tools and their
metadata; empty clicks do nothing. The slot does not exist or delete in Survival,
containers or workbench interfaces. The Items tab retains its existing scrollbar
in this region; catalog-click deletion serves that tab.

Files: Inventories/Inventory.cs, UI/InventoryScreen.cs,
Testing/CreativeDeletionChecks.cs, Testing/MenuUpdateChecks.cs, this summary.
No saves, IDs, artwork files, dependencies, gameplay drops or README changes.

Verification: dotnet build --no-restore zero warnings/errors; --menu-update-test
passed new actual UI-input deletion checks at 320x240,854x480,1280x720, including
whole stacks, tools, right/Shift clicks, held mouse, full inventory, no dropped
entities or cursor resurrection, continued empty-cursor grants and Survival item
accounting. Existing inventory/crafting/chest/furnace/Creative preview and double
chest persistence checks passed. --crafting-test passed all checks. Inspected
menu-creative-inventory-1280.png for trash-slot placement/appearance. No physical
mouse manual playtest or publishing.

### Underwater presentation, ten-stage mining cracks and wooden joints - 2026-11-16

Added Rendering/UnderwaterView.cs. Actual rendered eye position (including camera
presentation transforms) is tested against the interpolated water surface. Below
water, terrain/water use blue exponential fog with density 0.1; nearby dynamic
entities use the corresponding short-range blue fog. Sky/weather are hidden
underwater. A subtle point-sampled repeating water-texture overlay follows mouse
look, after first-person rendering and before the HUD. Surfacing restores normal
fog and sky immediately. Gameplay breath, lighting levels and physics are unchanged.
Historical rendering references: EntityRenderer.updateFogColor/setupFog and
ItemRenderer.renderWaterOverlayTexture in the publicly available Java renderer:
https://github.com/Marcelektro/MavenMCP-1.8.9/blob/master/src/main/java/net/minecraft/client/renderer/EntityRenderer.java
https://github.com/Marcelektro/MavenMCP-1.8.9/blob/master/src/main/java/net/minecraft/client/renderer/ItemRenderer.java
These inform the classic visual behavior; no claim of exact Beta source equivalence.

A quantitative GPU distance probe exposed zero fog distance from the separate
View uniform, optimized to a non-square matrix by the DesktopGL shader compiler.
BlockLighting.fx now uses perspective clip W for eye-space depth and removes that
uniform; streamed per-chunk ViewProjection translation remains intact. Near/far
GPU color contrast now verifies actual distance fog rather than merely settings.

The supplied destroy_stages.png is 160x16: ten horizontal 16x16 tiles. Its pixels
are unchanged and the content pipeline preserves its non-premultiplied alpha.
Rendering/MiningCracks.cs and Effects/MiningCracks.fx draw stage floor(progress*10)
for progress [0,1), masking against the original block's cutout texture. Selected
geometry/UVs are reused from ChunkMeshBuilder; no chunk remesh is needed as progress
changes. A 0.001-block outward face offset avoids equal-depth faces, with depth
testing and no depth writes. The shader multiplies cracks into existing lighting.
Changing/stopping/completing mining removes the pass; it remains a world effect
when F1 hides the HUD. Cached target geometry is invalidated by chunk revisions and
floating-origin changes. Special shapes including panes preserve local rendering
coordinates at large positive/negative world origins.

Rendering/WoodModelGeometry.cs emits exterior surfaces of touching wooden parts.
Fence rails terminate at post faces; covered post patches/internal rail caps are
omitted, including joints between neighboring fences. The gate center upright
only spans the gap between its two rails. Shared inventory, held/dropped and placed
models retain texture scale/UV conventions and silhouette. Fence item vertex count
changes from 108 to 204 because exterior post faces are split around rail joints.
Gate item count remains 180. No depth bias or polygon offset is used for fences or
gates. Collision, placement, connections, gate states, IDs and save data are unchanged.

Files: Core/Game1.cs, Gameplay/Camera.cs, Program.cs; Rendering/WorldRenderer.cs,
StreamedWorldRenderer.cs, FlatLighting.cs, ChunkMeshBuilder.cs, TextureAtlas.cs,
BurningRenderer.cs, ParticleRenderer.cs, PassiveMobRenderer.cs,
DroppedItemRenderer.cs, FallingBlockRenderer.cs, ProjectileRenderer.cs; the three
new rendering files listed above; Content/Content.mgcb and both effects; new
Testing/VisualRefinementChecks.cs, plus existing icon/presentation count assertions
and PrototypeChecks registration. No README edits or publishing.

Verification:
- dotnet build --no-restore: 0 warnings, 0 errors.
- --visual-refinement-test passed CPU and GPU checks for all ten stages, exact
  stop/reset pixels, six viewing directions, cutout holes, 0.001 offset, no chunk
  remeshing, floating-origin shape alignment, eye-level water/surfacing, look UVs,
  actual fog contrast, overlay and dual-texture/sampler/depth/blend restoration.
- All 16 fence connection masks and all eight gate facing/open combinations have
  no overlapping coplanar face areas; gate collision behavior remains unchanged.
- --placement-update-test passed pane/Torch placement, connectivity, UVs,
  door states, save/load, mining clocks/durability/drops and mob combat regressions.
- --inventory-icon-test and --held-item-test passed shared model/cache/state checks.
- --swimming-test and --gameplay-refinement-test passed (10/10 latter checks).
- --interface-graphics-test passed all eight exact final-frame screenshot cases,
  including alternating F1/F2, resizing, FPS modes and intentional write failures.
- --streaming-graphics-test passed normal/positive/negative Edge and Corner Far
  Lands GPU generation, geometry uploads, visible pixels and resource cleanup.
- Inspected generated PNGs for first/last cracks, leaf cutouts, connected fences,
  open/closed gates and underwater fog/overlay. All four gate orientations have
  scripted preview captures. Physical-input animated playtesting, long-distance
  shimmering checks and subjective underwater visibility tuning remain manual.

### Replaceable placement, dropped items, flowers and coherent clouds - 2026-11-16

Placement now resolves a targeted occupied replaceable voxel before considering
its adjacent face. Blocks.Replaceable covers thin Snow, crossed vegetation
(including both tall-grass halves, flowers, saplings and dead bushes), crops and
Air. World placement validation, oriented building blocks, Doors and Beds share
the replacement permission; player/mob geometry checks and item consumption still
run before the mutation. Ordinary solid-face placement and slab joining are
preserved. Replacing a paired plant uses the existing whole-plant cleanup. Sign
editing opens at the resolved placement cell. Changes use normal SetBlock updates
for lighting, neighboring terrain/water meshes, collision and vegetation timers.

Snow holes had two face-occlusion assumptions: supporting terrain tops were hidden
by a non-opaque Snow voxel, and an opaque block in the voxel ABOVE a Snow layer
culled the Snow top even though that full block starts 13/16 block above the layer.
Supporting terrain tops now remain present under thin Snow, and overhead blocks
cannot cull that exposed Snow top. Snow's underside/side occlusion is retained.
Tests cover overhead blocks, replacement, removal and exact restored ground pixels.

Dropped blocks now use cached miniature inventory-model geometry (including thin
models and tall Door geometry), rotated about their center. Ordinary items retain
their existing two-sided atlas sprites. A bounded gameplay phase drives a 1 rad/s
rotation and gentle 0.06-block bob around a 0.13-block visual lift; a per-item phase
offset avoids synchronized motion. Previous/current physical positions and phases
are interpolated for rendering, with floating-origin-safe previous positions.
Tall models receive sufficient extra lift to keep their visual foot above ground.
Physics and pickup positions do not bob. Soft code-generated 16x16 shadow masks
project clipped patches onto actual ground/slab top faces, fading over distance.
The dropped-item pass restores texture, sampler, depth, blend and raster states.

Q and Shift+Q, including hovered/cursor inventory paths, use view-directed toss
velocity (2.5 blocks/s forward plus 2 upward, with minimum 0.75 upward when looking
down). Horizontal drag, existing gravity 18/terminal speed 40, and bounded swept
substeps stop tosses against real block collision shapes. Outside-click cursor
releases and death drops retain their previous non-thrown behavior. Collision and
presentation are separate; pickup delays, quantities, identities and merging stay
unchanged. Save records/formats are unchanged: position and vertical velocity
persist as before; horizontal toss velocity and visual phase reset after reload.

Both existing flower loot definitions were already correct in Survival. Added
full raycast -> mining -> one matching drop -> pickup -> replant verification for
Red and Yellow Flowers rather than duplicating or altering working loot rules.
Their dropped plant models now benefit from the visible floating/rotating pass.
Creative flower mining remains drop-free; grass and other vegetation loot is intact.

CloudPattern uses deterministic broad/detail smooth value noise in absolute
8-block cells to create connected, irregular silhouettes with gaps. SkyRenderer
caches a bounded 45x45-cell region and merges cells into rectangles, rebuilding
only when the moving cloud region changes. Drift remains 0.5 blocks/s, altitude
140/thickness 3 and fog distances 90-155 are unchanged. Geometry extends beyond
the camera far plane. Origin subtraction occurs before float conversion; chunk
loading does not influence coverage. Existing Snow texels are copied once into a
16x16 owned texture for seamless point wrapping across larger faces, with no new
artwork or per-frame readbacks. Representative GPU previews had 2,196-2,304 cloud
vertices; these are fixture measurements, not a whole-game FPS benchmark.

Files: Worlds/Blocks.cs, World.cs, WorldDetails.cs, Beds.cs;
Gameplay/MiningController.cs; Core/Game1.cs; Entities/DropPlacement.cs and
DroppedItems.cs; Persistence/WorldSave.cs; Inventories/Inventory.cs;
UI/InventoryScreen.cs; Rendering/ChunkMeshBuilder.cs, DroppedItemRenderer.cs,
WorldRenderer.cs, SkyRenderer.cs and new CloudPattern.cs; Program.cs;
new Testing/PlacementDropCloudChecks.cs, PrototypeChecks.cs and the updated
Snow-pixel assertion in OvernightGraphicsChecks.cs. No terrain-generation, IDs, save-layout,
content-artwork, UI layout, Far Lands or README changes. No publishing.

Reference reading: the replaceable-position rule and classic bob/rotation style
were checked against ItemBlock and RenderEntityItem in the available Java source:
https://github.com/Marcelektro/MavenMCP-1.8.9/blob/master/src/main/java/net/minecraft/item/ItemBlock.java
https://github.com/Marcelektro/MavenMCP-1.8.9/blob/master/src/main/java/net/minecraft/client/renderer/entity/RenderEntityItem.java
The implementation is adapted to MDSM; exact Beta implementation equivalence is
not claimed.

Verification: final dotnet build --no-restore succeeded with zero warnings/errors.
--placement-drop-cloud-test passed CPU/GPU checks for all replacement directions,
Survival/Creative item safety, paired plants, chunk seams, Snow top visibility,
exact removal pixels, flower lifecycle, throw direction/arc, gravity at 30/60/144/
360 FPS, wall tunneling, slab landing, save accounting, rotating models/sprites,
tall model clearance, flat/slab shadow heights, graphics-state restoration,
cloud coherence/determinism/gaps and exact Snow pixels.
Existing suites passed: --drop-control-test (4/4), --support-drops-test (6/6),
--placement-update-test, --collision-test (5/5), --gameplay-refinement-test (10/10),
--visual-refinement-test, --inventory-icon-test, --held-item-test,
--streaming-graphics-test (normal and positive/negative Far Lands/beyond),
--drop-control-graphics-test (actual Game1 synthetic Q input at four frame rates),
--overnight-graphics-test and --interface-graphics-test (all eight exact F1/F2 PNG
cases, resizing and intentional capture failures). Inspected drop/rotation/shadow
and connected/overhead cloud preview PNGs. No physical-input manual playtest or
sustained Large/Massive frame-time benchmark was performed; moving-camera cloud
appearance, item feel and edge shadows remain useful manual checks.

### Optional classic Smooth Lighting - 2026-11-16

Added application-wide GameSettings.SmoothLighting, default OFF, saved through the
existing atomic settings JSON. Missing or non-boolean legacy fields safely leave
it OFF. The checkbox is beside Brightness in the existing Settings video controls;
no duplicate Video submenu was introduced. Mouse and keyboard navigation use the
existing menu style. Settings labels choose the largest fitting integer font scale
so the new half-width row stays legible. FPS, sound, game mode and difficulty state
are preserved. Startup meshes honor the saved preference immediately.

Research: Beta 1.7.3 RenderBlocks.renderStandardBlockWithAmbientOcclusion samples
outside each face, combines adjacent/diagonal brightness into four corner colors,
and retains directional face multipliers. The new CPU stencil follows those
principles and guards sealed diagonal corners rather than exposing bright light
through two touching opaque neighbors. References:
https://raw.githubusercontent.com/jacobo-mc/mc_b1.7.3_release/main/1.7.3-LTS/src/minecraft/net/minecraft/src/RenderBlocks.java
https://minecraft.wiki/w/Beta_1.3
This adapts the classic appearance to MDSM's existing 0-14 light/brightness curve;
it does not claim a byte-identical recreation of Minecraft's lighting table.

Rendering/SmoothLighting.cs contains the bounded outside-face stencil and corner
encoding. Four sky/block samples are averaged separately, with opaque neighbors
receiving consistent available-light fallback plus AO. Full opaque cubes occlude;
Leaves contribute mild occlusion; Glass, fluids and non-full shapes do not behave
like opaque cubes. Thin axis-aligned model faces interpolate the same canonical
corner field at their actual vertex positions. Crossed plants, text, fluids,
Torches and luminous faces retain their appropriate existing flat/emissive paths.
An adaptive face diagonal reduces asymmetric AO creases without increasing vertex
or triangle counts. Atlas UVs, alpha masks, point filtering and geometry are intact.

The existing 24-byte terrain vertex remains unchanged in size. Smooth vertices
use unused block-light byte values 64-120 as a marker and store quarter-level sky
and block samples; directional shade/AO stays in the red byte. As clarified by the
user, the existing BlockLighting.fx effect was minimally extended: marked vertices
evaluate the existing day/brightness curve in the vertex stage, then interpolate
brightness across each triangle. Unmarked flat vertices retain the original
fragment math. No new effect file, pass, screen-space AO, dynamic shadow or shader
system was introduced. Day/night and Brightness changes need no geometry uploads.

WorldRenderer invalidates only resident meshes when the setting changes, retains
old geometry until replacements are ready, and uses existing build/upload budgets.
Streamed workers capture the mode and reject stale results after toggles. Current
water geometry is reused during terrain-lighting-only refreshes. Optional mesh
change subscriptions invalidate the diagonal chunk at corner edits while Smooth
Lighting is ON; OFF retains the old face-neighbor dependency behavior. Disposal
unsubscribes. Immutable mesh snapshots record missing neighbors; AO uses a known
sample fallback rather than fictitious Bedrock occlusion there. Physics still
treats unloaded terrain as solid. Publishing/retiring chunks uses the existing
light/mesh invalidation path to refresh neighboring corners.

No changes to light propagation, packed world light storage, time, gameplay light
levels, hostile spawning, terrain generation, Far Lands noise, block/item IDs,
collision, inventory or world/region save formats. Smooth data is GPU presentation
only. No whole-world mesh cache or full-world light recalculation was added.

Files: Core/GameSettings.cs, Core/Game1.cs; UI/SettingsLayout.cs, MenuController.cs;
Rendering/SmoothLighting.cs (new), ChunkMeshBuilder.cs, ChunkMesh.cs,
WorldRenderer.cs, StreamedWorldRenderer.cs; Content/Effects/BlockLighting.fx;
Worlds/World.cs and MeshSnapshot.cs; Program.cs; new Testing/SmoothLightingChecks.cs,
SmoothLightingCpuChecks.cs, SmoothLightingGpuChecks.cs; PrototypeChecks.cs,
InterfaceGraphicsChecks.cs, LightingGraphicsChecks.cs; this summary. README and
artwork are untouched. No publishing.

Verification:
- Final dotnet build --no-restore: zero warnings/errors; git diff --check clean.
- --smooth-lighting-test passed corner values/AO, sealed diagonals, adaptive
  triangulation, transparent/thin blocks, shared vertex/page boundaries, unknown
  neighbors, positive/negative distant snapshots, settings defaults/validation/
  persistence/layout/input, and exact flat mesh restoration.
- Before changing the effect, --smooth-lighting-reference captured three flat
  day/night/Brightness GPU frames. All three remain pixel-identical after the
  change; disabling Smooth Lighting also restores the exact flat frame. These
  development reference PNGs stay under bin, not source assets. On a clean build
  without prior captures the test reports that explicitly and still checks CPU
  byte equality, live restoration and the remaining GPU assertions.
- GPU interpolation samples were 79/139/198 across a controlled linear gradient;
  flipping the triangle diagonal changes channels by at most one byte. Sky and
  artificial light respond independently to night. Torch-lit interior and exposed
  terrain previews show soft gradients/contact corners; inspected these images
  and the new Settings checkbox.
- Toggle/day/night/Brightness tests verify unchanged propagated light bytes,
  vertex counts and terrain buffer capacities, with no day/night/Brightness mesh
  rebuilds. Diagonal edit invalidation is active only for smooth meshes.
- Representative CPU chamber chunk: 8,862 vertices in both modes, approximately
  1.72 ms flat versus 4.65 ms smooth in the final five-build sample. Each five-build
  measurement allocated 40 managed bytes (the Stopwatch), not per-face objects.
  These are isolated CPU measurements, not gameplay frame-rate guarantees.
- Actual asynchronous Far Lands fixture at positive X/negative Z: 49 loaded
  chunks, nine GPU meshes, estimated terrain buffers 7,077,888 bytes, about 2.74 s
  fixture total. Rapid toggles, stale jobs, diagonal edits and GPU cleanup passed;
  also rendered and inspected smooth-farlands.png. Estimates are buffer capacities,
  not driver-reported VRAM. The existing two-worker/four-upload test bounds held.
- Existing suites passed: --lighting-test (6/6), --menu-update-test,
  --menu-style-test, --visual-refinement-test, --placement-drop-cloud-test,
  --placement-update-test, --gameplay-refinement-test (10/10), --bobbing-test,
  --streaming-foundation-test, --streaming-graphics-test, --lighting-graphics-test,
  and --interface-graphics-test, including all eight exact F1/F2 regression PNGs
  with Smooth Lighting enabled, resize/menu/death states and capture failures.
- Updated the real keyboard Settings navigation check for the added checkbox;
  it now toggles/persists Smooth Lighting before continuing to About. The older
  Sun/Moon test was legitimately obscured by the previously added cloud layer;
  its camera probe moved above clouds to Y=150, preserving the pixel assertions.
  No runtime sky code or assertions were removed to make it pass.

Static rendered previews and synthetic input were verified. Physical-input cave
exploration, subjective AO strength, extended streaming and sustained Large/Massive
frame pacing remain manual playtesting/performance checks. No sustained 1080p FPS
claim is made from these small controlled GPU fixtures.

### Cactus side damage and quiet fire ambience/sparks - 2026-11-16

EnvironmentalHazards now detects horizontal contact with the Cactus block's real
inset collision bounds. It uses a small horizontal contact tolerance and requires
positive vertical overlap; top/bottom-only contact is harmless. Sustained contact
causes one base HP per second of active gameplay, through existing difficulty,
Armor and Creative immunity rules. Leaving contact resets the partial tick. No
mob damage or ordinary collision/movement behavior was changed.

FireSimulation.UpdatePresentation is a separate gameplay-time presentation clock,
called by Game1. Four times per second it checks the existing bounded fire registry,
selects the nearest audible flame within 16 blocks, and occasionally emits tiny
sparks within 32 blocks. A separate FX random generator preserves gameplay fire
randomness/timers. At most four sparks are emitted per presentation tick, using
the existing 384-slot particle pool. Sparks rise, fade and render full-bright
orange in a small untextured batch; normal block debris retains its existing
textured path. The mixed pass restores graphics state and native texture binding.
No particle entities, persistent data or chunk remeshing are introduced.

Added SoundKind.FireCrackle at the end of the transient sound enum and two original
procedural ~2.8-second PCM WAV clips under Content/Sounds/Ambient/. The effects
category gain is 0.14 with positional attenuation/pan and existing volume controls.
AudioManager refreshes one looping voice rather than stacking flame voices. It
stops during menus/focus loss/muting or when no longer refreshed; absent fire has
at most a 0.65-second grace, fading during the final 0.25 seconds. The ordinary
32-voice budget and low ambient priority still apply.

The development SoundGenerator gained --only <SoundKind>, allowing generation of
just the new clips without overwriting user-replaced recordings. Generated with:
  dotnet run --project Tools/SoundGenerator -- D:\MDSM\MDSM --only FireCrackle
Only the two new WAV assets and their /copy entries were added; existing recordings
were not regenerated. No world save or settings formats changed.

Files for this follow-up: Gameplay/EnvironmentalHazards.cs; Core/Game1.cs;
Worlds/FireSimulation.cs and BlockParticles.cs; Rendering/ParticleRenderer.cs;
Audio/AudioManager.cs and SoundCatalog.cs; Tools/SoundGenerator/Program.cs and
Synthesizer.cs; Content/Content.mgcb and Sounds/Ambient/firecrackle-{0,1}.wav;
new Testing/CactusFireChecks.cs, Program.cs, Testing/PrototypeChecks.cs; this
summary. Earlier uncommitted Smooth Lighting work is preserved. README untouched.

Verification: final dotnet build --no-restore succeeded with zero warnings/errors;
git diff --check clean. --cactus-fire-test passed all four sides at 30/60/144/360
updates/sec, top/bottom/inset-gap exclusion, timer reset, Creative immunity, real
walking collision, safe standing on top, fire presentation timer isolation,
nearby/distant/paused/extinguished emission, actual MonoGame looping/pan/quiet gain,
heartbeat refresh without extra voices, pause/mute/stale-loop stop, mixed spark/
debris pixels and graphics-state restoration. Inspected fire-sparks.png.
Existing --audio-test (6/6), --sign-fire-test, --collision-test (5/5),
--gameplay-refinement-test (10/10), --smooth-lighting-test and --audio-graphics-test
passed. Runtime audio loaded all 281 WAV clips and played all 113 sound groups;
voice high-water remained 32/32. No subjective listening or physical-input manual
playtest is claimed. Final crackle loudness/tone and natural spark frequency are
useful manual checks. No publishing.

### World music, rain atmosphere, and quieter mobs - 2026-11-18

The original six recordings remain in Content/Sounds/References. Content.mgcb
copies only the prepared runtime tracks from Sounds/Music and Sounds/Ambient.
The MP3, WAV, and Ogg source recordings were decoded offline and prepared as
stereo Ogg Vorbis for MonoGame DesktopGL streaming. FFmpeg is a preparation tool
for these assets. The game uses its existing MonoGame dependencies for playback.

FFmpeg EBU R128 measurements put the original songs at -37.9 to -14.1 LUFS.
The five runtime copies measure -23.0 to -22.9 LUFS, with true peaks of
-10.9 to -5.8 dBFS. Rain is attenuated and prepared with a two-second loop
crossfade. Its prepared file measures -26.5 LUFS with a -5.7 dBFS true peak
before the in-game ambience gain.

WorldSoundtrack uses one MonoGame streamed channel alongside the existing
one-shot effects mixer. It shuffles all five songs and avoids an immediate
repeat between shuffles. Entering a world and finishing a song each schedule
5-15 minutes of active gameplay before another song. Local temperate rain
takes priority over music. If a song was playing, it fades out, ends early
and starts a fresh delay. Rain fades out when the player leaves the local
rain area, enters snow or desert, or returns to the main menu. Music and
rain use four-second fades. Music tails use the actual stream position.
Pausing fades and pauses the stream. Losing window focus pauses it immediately.

Settings has a persistent Music slider, default 65 percent. Master Volume
scales both streams and Effects Volume scales rain. The sky, clouds, celestial
sprites and distance fog blend toward darker gray over five seconds using the
same local rain predicate. The visual blend uses the existing day/night colors.

Mob idle calls are scheduled per nearby mob. Passive animals use 16-34 seconds
and a 14-block range. Zombies and spiders use 25-55 seconds and 10 blocks.
Skeletons use 90-180 seconds and 8 blocks. Group cooldowns also limit choruses.
A short solid-geometry ray check at the time of a call prevents idle voices
from carrying through cave roofs and walls. All 28 hurt/death WAV variants were
derived from their corresponding idle recordings using species-specific pitch
adjustments. Hurt sounds are higher, death sounds lower. The originals remain
in place. Derived clips use mono PCM16, short fades and a 1.2-second length cap.

MonoGame's streaming API reference
https://docs.monogame.net/articles/getting_to_know/howto/audio/HowTo_PlayASong.html

The build succeeded with zero warnings and errors. The dedicated world soundtrack
test exercised all five streams and rain on DesktopGL, both volume controls,
shuffle and silence scheduling, playback-position fades, priority, focus and
pause behavior through the mixer, world exit and missing files. It also checked
local weather across all biomes, cave-roof idle occlusion, and sky transition
pixels. Clear, transition and overcast preview frames were inspected. Scheduling
tests advance the gameplay clock directly to exercise minute-scale waits.

The audio CPU and graphics suites passed. DesktopGL loaded all 281 WAV clips
and played all 113 effects groups within the 32-voice budget. The Settings,
interface screenshot, lighting, gameplay refinement, cactus/fire and sign/fire
regressions passed. Keyboard Music control and persistence were exercised in the
interface suite. Subjective listening balance remains a playtest check.

### Settings layout adjustment - 2026-11-18

Moved Music beside Brightness. FPS Cap now sits to the left of Smooth Lighting,
with Smooth Lighting directly above View Bobbing. Removed the empty row and
widened the two-column layout on large windows to preserve one mouse position
per integer FPS cap at desktop widths. Layout checks account for Music's new row.

Build, audio, lighting, menu style, and audio graphics checks passed. The
320-by-240 Settings preview confirmed the order and label fit.

### Underground movement, mob art, and survival generation - 2026-11-18

Player collision clamps account for floating-point rounding at contact faces.
Overlap recovery picks a nearby clear position within 1.25 blocks, so a mine
ceiling cannot act as a path to the surface. Fence and gate meshes retain the
exposed parts of touching faces by clipping only the neighboring rail or post.

Hostile textures use smaller palettes at load time, preserving existing pixel
placement and transparency. The skeleton draws the Bow item sprite from the
item atlas, anchored to its hand and lit with the rest of the model.

Breed cows and sheep with Wheat, pigs with Carrots or Potatoes, and chickens
with Wheat Seeds. Restored animals resume breeding timers. Streamed worlds
already persist all passive animals when chunks unload. The regression verifies
that an animal in a closed fence-and-gate pen survives both eviction and a
save/reload, without adding new despawning rules for free-roaming animals.

New Infinite worlds use generator version 4. Dungeon candidate rates are a
quarter of version 3, and dungeon chest loot occupies random distinct slots.
Legacy world creation uses the same reduced density and scattered loot. Diamond
veins target 2-5 blocks, averaging 3.27-3.53 ore blocks per chunk across the
two 256-chunk Infinite samples. Those samples produced 8 dungeon chests compared
with 38 in version 3. Existing worlds retain their saved generator versions and
terrain.

Rare temperate pond banks can have 2-5 wet, planted carrot or potato soils and
nearby sandy banks blend into grass. Generated crops use the normal persisted
growth timers. Deterministic pond tests found patches in seeds 173, -907, and
137 and advanced their restored growth timers. Collision, hostile-model and
fence graphics, dungeon density, water generation, and streaming persistence
checks passed. The broader run flagged existing recipe-count, placeable-palette,
and sign-atlas assertions. The mine fix used scripted collision fixtures.
The final build passed without warnings. The corrected finite generation check
passed for all four sizes, including complete save/load checksums.

### Shore crop frequency

Raised Infinite crop-patch candidates from one in eight chunks to one in six
by keeping the old candidate set and adding another deterministic group.
Legacy generation now considers one in four ponds instead of one in five.
The forest shore requirements, patch sizes, and growth timers stay the same.

### Biomes, seasons, snowy grass, and leads

New worlds classify their biomes from independently seeded, multi-octave
temperature and humidity fields in world coordinates. Infinite generator v5
applies the new climate to terrain materials and decoration. Density, Far Lands
noise, basin planning, cave logic, and ore/dungeon rules remain in place.
Already saved worlds keep their original terrain and biome version.

World creation offers Off, On, and Nuclear Winter. Seasons are a world rule
with no runtime setting or command. On reads the local calendar and refreshes
during play. Atlas variants recolor grass and foliage without remeshing terrain.
Spring adds Peonies and Violets to newly generated forests. New winter trees
grow larger branches with sparse foliage, while sapling-grown trees use the
original form. Snow on grass selects a dedicated snowy side tile.

Outdoor winter crops grow at one quarter speed and have lower yields.
Greenhouses require a bounded, enclosed interior with a predominantly glass
ceiling and artificial light at the crop. Enclosure results are cached and
invalidated on nearby edits, door toggles, and chunk residency changes.
Winter animals sometimes refuse food or fail to reproduce outdoors. Enclosed
livestock keep their normal breeding behavior.

Craft one Lead from leather/leather/empty, leather/string/empty,
empty/empty/string. Right-click an animal with a Lead to attach it and
right-click a Fence to tie nearby leashes there. Release a mob by right-clicking
with a Lead or empty hand. Ropes sag and stretch, steer the animal through its
normal collision, and return one item on disconnect. Stable leashed mob IDs,
wide fence coordinates, and pending returns survive chunk retirement and saves.

Finite save format 15 adds the season setting, biome flag, and leash data.
Earlier saves default to seasons Off. Infinite manifests add the setting and
existing chunk records carry the new mob fields without changing block IDs.
Relevant build, seasonal, graphics, lighting, crafting, save and streaming
tests passed, including cross-chunk leash ownership and Far Lands rendering.
Finite generation and complete save/load checksums passed for all four sizes.
Calendar boundaries were exercised with supplied dates and the new world rules
were also selected through scripted mouse and keyboard input.

### Infinite-first development

Infinite is the primary implementation, regression, and performance target.
Small, Normal, and Massive are out of the active test and benchmark cycle.
The CPU and graphics suite entry points exercise Infinite and shared checks
with compact hand-built fixtures. Shared fixture dimensions do not imply
support for a retired world tier.

Legacy (1024x1024) has an opt-in --legacy-smoke-test for generation, editing,
save/load, and a spawn-area terrain mesh. The panorama capture utility now
uses streamed Infinite terrain. Historical finite test code and the existing
save-loading behavior are retained. See AGENTS.md for the ongoing policy.

Verification: dotnet build completed without warnings or errors. The CPU suite
passed 263/263 checks, the compression suite passed 7/7, and the graphics
suite and opt-in Legacy smoke test passed. Infinite panorama capture produced
six 1024x1024 PNGs in a scratch directory.

### World creation layout

World rules now use an equal-width two-by-two grid with consistent label sizes.
A warning triangle immediately to the left of Seasons shows its permanence
message on hover. Verified with dotnet build, world-rule checks, and rendered
hover checks at 320x240 and 1280x720.

Moved the Seasons warning triangle to the right of the button. The options
remain centered, with enough room for the icon at 320x240.

### Season command

With Seasons: On and cheats enabled, /season winter, /season summer,
/season spring, or /season autumn overrides the calendar for the current world
session. Reloading resumes the local calendar. The creation mode and save
format stay the same. /help season and Tab completion list the choices.

### Beta fluid simulation

Water and lava now schedule individual cells at five and thirty 20 Hz ticks,
respectively. The active queue represents moving fluid, and stable cells sleep
until a neighbor changes. Flow gives drops priority, searches up to four steps
past the first horizontal neighbor, preserves all falling levels, and retracts
when supply disappears. Water regenerates over solid floors between sources.
Lava thins twice as fast, hardens on side or upper water contact according to its
level, and can be displaced by normal solid placement. Water currents use the
Beta level-gradient rules with drift adapted to MDSM's movement system.

The existing terrain generator and save layout remain in use. New falling-depth
IDs are appended and existing block IDs remain valid. Infinite chunk publication
wakes exposed fluid edges, and saved pending cells resume on a fresh fluid
deadline. Water and lava surfaces share weighted corner heights, with water
side UVs following the height of the surface.

Verified with a clean build using the cached MGCB entry point, --fluid-test,
--water-graphics-test, and --infinite-water-test. The fluid suite includes a
signed Infinite chunk seam, unloaded frontier, stationary pool, and saved
waterfall resuming and retracting after reload.

### Cactus contact, fluid frame pacing, and Running Boots

Water can run along a supported cactus without invalidating it. Walking into a
cactus side deals one base damage immediately and every 0.8 seconds thereafter.

Fluid updates share a 96-cell budget per gameplay frame, with smaller slices
across fixed steps. Unfinished work stays queued. Infinite rendering reads the
last published light page during an edit, reuses clean pages in workers, and
keeps water-only mesh updates separate from terrain uploads.

Running Boots use the F-F / L-L / I-I table recipe and iron boots protection and
durability. Equipping them enables 1.3x dry, uncrouched movement outside flight.
Left Alt toggles the session setting. The hotbar center LED is green when the
boost is enabled outside flight and dark otherwise.

Holding Space now repeats jumps after landing. Verified through scripted
in-game Survival input, including settling after release.

Sprint jumps launch at the 1.3x horizontal speed when movement and jump are
pressed together. A fixed-step regression verifies 5.59 blocks per second
through diagonal takeoffs, airtime, and repeated landings on level ground.

Right-click now equips held armor or swaps it with the matching equipped piece.
The old piece returns to the selected slot with its durability intact. Block
interactions retain priority. Build, scripted input, and completion checks passed.

Running Boots artwork now comes from tile 81 of Content/Items/items.png.
The migration verified every sprite pixel and every pixel outside the tile.
The runtime sprite generator was removed. UI can be drawn in code. Item and
block artwork belongs in editable PNG files.

Lead artwork now lives in tile 80 of Content/Items/items.png. The one-time
pixel check matched the old runtime sprite and confirmed that all other tiles,
including the Running Boots, kept their pixels. The runtime Lead writer was removed.

Creative catalog dragging now uses the scrollbar thumb's travel and retains
its grab offset until release, including beyond the item grid. Dragging and
the wheel share the same last-row limit.

## Industrialization milestone 1

Copper veins and clay deposits appear in newly generated Infinite chunks.
Copper requires a stone-tier pickaxe or better and smelts in the Furnace or
Blast Furnace. Nine ingots make a Copper Block and the block unpacks to nine
ingots. Clay yields four clay balls. The Furnace can fire the first bricks, and
four bricks make a brick block. Eight brick blocks around an empty center create
the fuel-fired Brick Kiln. It fires bricks and ceramic pots in five gameplay
seconds per item with fuel. Three clay balls in a V make an unfired pot.

Craft the Metalworking Bench with an iron ingot, crafting table, and iron ingot
over a row of planks. Right-click the placed bench to use it. Three copper
ingots in a horizontal row make six Copper Wire.

Three bricks in a V make a reusable Mortar and Pestle. Hold it and right-click
to open the grinder. Use its input slots, then click the result. Red and yellow
flowers, violets, peonies, cornflowers, daisies, marigolds, and cactus give red,
yellow, purple, pink, blue, white, orange, and green dye respectively. Charcoal
gives black. Mix two different dyes to get two of the resulting color.

| Ingredients | Dye |
| --- | --- |
| Blue + green | Cyan |
| Green + white | Lime |
| Blue + white | Light blue |
| Purple + pink | Magenta |
| Black + white | Gray |
| Gray + white | Light gray |
| Red + green | Brown |

Surround a dye with eight clear glass blocks or eight clear panes on a crafting
table to stain all eight. Six matching stained blocks in two rows also make
sixteen stained panes. The 16 colors use a shared cutout texture and palette in
the world, held models, item drops, and inventory icons. All new artwork is in
terrain tiles 87-99 and item tiles 82-105 in the editable PNG atlases.

Clay placement follows the Beta water-seeded, tapering clump approach and also
allows wet riverbed gravel and dirt. Flower patches group several flowers around
local deterministic anchors, while spring peonies and violets retain their
previous wide distribution. Existing saved terrain loads as stored. The new
features are generated when unexplored Infinite chunks are created. Block and
item identifiers were appended, and kiln inventory and work progress use the
existing compressed container state.

Run `dotnet run --no-build -- --industrial-test` for focused checks. The
scripted right-click checks and stained-glass draw checks are included in
`dotnet run --no-build -- --collision-graphics-test`.

Verification: Build passed with zero warnings and errors. All 272 Infinite and
shared CPU regressions passed. The focused industrial checks sampled 18 chunks
across three seeds and found 1,021 copper ore blocks, 765 clay blocks, and all
three new flowers. The scripted graphics checks passed for right-click station
access, both lighting modes, cached inventory icons, crafting, and screenshots.

The generic Mechanical Parts item and its recipe were retired. Its persisted
item ID 340 remains reserved. Older inventories, containers, and dropped
stacks recover one Iron Ingot per part. Item atlas tile 86 is unused and can
be assigned to future artwork.


## HTML wiki

Open Wiki/index.html directly in a browser. It works offline and includes
searchable crafting and smelting recipes, individual block and item entries,
world generation, farming, mobs, seasons, and commands. Expand technical
states in the catalog to browse all registered block IDs.

Regenerate Wiki/data.js and its copied game artwork from the project root with
dotnet run --project Tools/WikiExport -- .
The exporter reads current game registries. Wiki/notes.js and the HTML guide
pages contain the accompanying hand-maintained explanations. The site is
kept local for manual publication.


## Directional station and log placement

Placed crafting tables, metalworking benches, furnaces, smokers, blast
furnaces, brick kilns and chests face the player. The crafting table and
metalworking bench use their existing detailed artwork for the front.
Logs follow the clicked face normal and can stand upright or lie along
either horizontal axis. Rotated cube faces retain their world-side lighting.

The existing structure records store non-default orientations in finite
and Infinite saves. Unannotated blocks keep north-facing stations and
vertical logs. Placement, mesh UVs, save/load, and Infinite chunk eviction
and reload are covered by --placement-update-test.

## Agent development instructions

Expanded `AGENTS.md` with project context and guidance for implementation,
streamed worlds, compatibility, rendering, testing, and Git attribution.
Preserved the Infinite-first development targets and documented .NET 9 to
match `MDSM.csproj`. This change affects documentation only.

---

# Subsequent development updates

## 2026-11-23 · Workbench face textures

The crafting table and metalworking bench now use their dedicated textures on all four vertical faces. Both retain their original top and bottom tiles and saved placement orientation. The furnace, smoker, blast furnace, and brick kiln retain their directional face mappings.

The placement regression checks all four lateral faces and verifies both benches' full face mappings after an Infinite chunk unload and reload. `dotnet build`, `--placement-update-test`, `--crafting-test`, and `--interface-graphics-test` passed.

Run CPU regressions in the background and keep graphics tests off the active Windows desktop. All 273 checks in `dotnet run --no-build -- --self-test` passed in the background. On this host, SDL's Windows offscreen driver could not initialize OpenGL, and several graphics checks require a focused window.

## Background graphics runner

The Windows checkout builds the game and MonoGame content with `dotnet build`. [RunHeadlessGraphics.sh](../Tools/RunHeadlessGraphics.sh) copies that build to a temporary Linux directory so WSL reads an independent copy of the assembly. It uses .NET 10 through the project's major roll-forward setting, starts a private Xvfb display with Openbox, and runs the existing graphics suite with Mesa llvmpipe and a silent audio device. Exported PNGs go to `bin/headless-graphics-artifacts`.

From an administrator PowerShell, install Ubuntu 24.04 on WSL and restart Windows if prompted.

```powershell
wsl --install --distribution Ubuntu-24.04 --no-launch
```

Install the runner dependencies as root in Ubuntu, then create an unprivileged account for the graphics runs if the distro has no regular account.

```bash
apt-get update
apt-get install --no-install-recommends dotnet-runtime-10.0 xvfb xauth openbox x11-utils mesa-utils libgl1-mesa-dri libglx-mesa0
/usr/sbin/useradd --create-home --shell /bin/bash mdsm-runner
```

From the repository in PowerShell, run the default graphics suite or pass a focused test switch such as `--interface-graphics-test`.

```powershell
wsl --distribution Ubuntu-24.04 --user mdsm-runner --exec bash Tools/RunHeadlessGraphics.sh
```

The Linux aggregate runs each graphics suite in a fresh process because the in-process aggregate crashed after the seasonal suite. Interface, water, and mob screenshot checks let the SDL/X11 drawable resize complete before comparing exact pixels. The runner is installed on Ubuntu 24.04 under the unprivileged `mdsm-runner` account.

`dotnet build`, Bash syntax validation, ShellCheck, the focused water and mob movement checks, and all ten suites in the headless graphics aggregate passed. The aggregate log is in `bin/headless-graphics.log`.

## 2026-11-28 · Industrialization milestone 2: electricity

Implemented placeable copper wire, solar panels, coal generators, full-block access
and output panels, and right-click power switches. New block IDs 147–152 are
appended; wire retains its original item ID 339, sprite and bench recipe. There is
no duplicate wire item. The other five blocks have inventory/held/drop models,
Creative entries, mining rules, recipes and persisted state. README.md is untouched.

### Building and operation

Wire is a thin, non-colliding cable with a targetable central joint and automatic
arms in all six directions. It can run vertically. Solar panels are low plates;
access/output panels and generators/switches occupy full blocks. Output panels
and switches face the player on placement. Their marked rear is the input, their
front is the output, and side faces do not connect. Other electrical blocks accept
connections on all faces. Place wire alongside the intended ports.

Solar panels need an access panel on their supply circuit to generate. Feed that
circuit into the rear of an output panel; connect consumers to its front, optionally
through switches. Coal generators feed output panels without an access panel.
Multiple generators, access panels and output panels share their actual supply;
loops and parallel paths do not create additional electricity.

Right-click access/output panels for production, consumption, free power, source,
output and consumer totals. Right-click a generator for its coal/charcoal intake,
remaining fuel seconds, active-fuel bar, production, consumption and free power.
Generator consumption is attributed to that generator; the access panel reports
its supply circuit. No consumers have been added, so zero consumption and positive
free power are meaningful. Free power is unused instantaneous output, not stored
energy. Generators burn fuel while idle, including when disconnected. Burning
generators use the existing ignition sound and level-13 furnace lighting.

Right-click a switch to open/close its route; its front artwork changes between
red and green. Each switch supports five reachable machines, chosen in stable
coordinate order if more are attached. Additional machines can use another
switch or output branch. A separately wired live route can still power a machine
when another route is switched off.

All five new block recipes use the Metalworking Bench. Rows below use I=iron
ingot, C=copper ingot, W=existing copper wire, G=glass, B=black dye, S=stick,
F=ordinary furnace. Only existing obtainable materials are used.

- Solar panel: GGG / BCB / IWI.
- Coal generator: III / WFW / ICI.
- Access panel: IGI / WCW.
- Output panel: IWI / WCW.
- Power switch: ISI / WCW.

### Network and extension contract

`Worlds/ElectricalBalance.cs` centralizes the 750 W solar maximum, 6,000 W coal
maximum, 80 active seconds per coal/charcoal, 30% overcast output, 0.25-second
network cadence and five-machine switch limit. Solar output follows the existing
sun direction/daylight and regional precipitation, with cached direct sky
exposure. Any occupied cell above a solar panel blocks it, including glass and
snow. Column edits invalidate only affected solar exposure entries.

`World.Electricity` indexes resident electrical cells as chunks publish or blocks
change. Ordinary terrain is rejected using a vectorized byte-range check during
publication. Terrain is never scanned during an electrical tick. Cached topology
is rebuilt after electrical edits, registration changes, residency changes or
simulation-window movement. Wires and supply blocks form undirected buses;
output panels and switches have separate input/output ports and directed routes.

`ElectricalAllocation` allocates each unique source's watts once and each unique
consumer's request once. It progressively fills requested-power fractions using
residual max-flow cuts, so proportional shortages respect restricted source
reachability while unrelated circuits can use their spare power. No voltage,
resistance, loss, capacity limits, batteries, or fictional consumer blocks were
introduced. Quiet networks keep their topology; circuits with no demand skip the
allocation solver.

Future real machines implement `IElectricalConsumer` with an absolute `Point3`
cell, a finite requested wattage, and `ReceivePower(watts, elapsedSeconds)`.
Register after placement/restoration on the world thread and unregister when
ownership ends. One machine endpoint is allowed per cell. Scale actual machine
work by the delivered/requested fraction, and do not accumulate work during a
zero-elapsed reset callback. Block replacement and owner-chunk retirement reset
and remove registered endpoints. Asynchronous mesh snapshots copy only terminal
geometry, not live consumer objects. Future machine persistence remains the
responsibility of the owning machine's chunk state.

Only resident, simulated circuits operate. Unloaded/dormant wires interrupt the
route; dormant sources consume no fuel. Reentry, publication, cancelled
retirement, splitting and merging rebuild the network from actual loaded blocks.
Generator stacks/burn reserves use existing block-container records, panel state
uses empty containers, and switch orientation/open state uses existing structure
records. Existing save versions and IDs remain readable; no format bump is needed.

### Original artwork

The built-in imagegen skill generated `Content/Artwork/electrical-source.png`, an
original 4×3 texture sheet. `Tools/ImportElectricalTextures.ps1` imports its tiles
with nearest sampling into terrain tiles 100–111. The editable terrain atlas is
the runtime source. Pixel comparison verified all 3,072 new texels and every
unchanged texel outside those tiles, including partially transparent glass RGB.
The importer clones bitmap data and saves through a temporary PNG to preserve it.

Final imagegen prompt (built-in tool):

Create ONE production game texture sprite sheet for an original retro voxel survival
game, flat orthographic pixel artwork, NOT a rendered scene. Exactly 4 columns by 3 rows
of equally sized square tiles, flush edge-to-edge, NO gutters, no captions or text, no
perspective, no outer margin. Canvas aspect ratio 4:3. Each tile is a single 16x16 pixel
art block face scaled up with nearest neighbor crisp pixels, muted classic earthy game
palette, restrained weathered industrial look, designs original, no logos. Tile order
row-major: 1) bright copper cable surface, warm orange brown with longitudinal
highlights and dark sheath edges; 2) blue-black solar photovoltaic panel top with silver
frame and fine copper cell grid; 3) solar panel rim and underside, dark steel ribbed
edge; 4) coal generator side, weathered gray iron with small dark vents; 5) steel
machine top with corner rivets and brushed metal; 6) coal generator front, small coal-
burning furnace intake at bottom and bronze rotor/vent at top; 7) electrical panel side
with weathered gray metal and one copper rear input socket; 8) access panel front with
dark green CRT display showing tiny abstract mint bars, no text, inset bronze bezel; 9)
output panel front with prominent copper output socket and small amber arrow shape; 10)
power switch front ON, dark metal plate with central bronze lever raised and green
indicator; 11) power switch front OFF same plate lever lowered and red indicator; 12)
electrical panel REAR input, prominent copper recessed socket and blue inward arrow. All
are opaque textures. Fill each whole tile square with artwork. One coherent atlas sheet.

### Verification

Focused checks are available with `--electrical-test` and included in `--self-test`.
They cover proportional allocation, restricted/overlapping sources, solar weather,
night and roofs, access requirements, switch limits/toggles, parallel output paths,
splits/merges, canonical wire placement/drops, recipes, fuel exhaustion and restored
validation, targeting/collision and inventory geometry, signed Infinite seams,
simulation-window dormancy, chunk retirement and reload, switch orientation and
fuel reserves, plus immutable worker mesh construction.

Electrical UI and right-click checks are part of `--collision-graphics-test`.
Screenshots at 320×240 and 1280×720 and world views in both lighting modes are
exported into `bin/headless-graphics-artifacts`. The private WSL runner also accepts
`MDSM_GRAPHICS_BUILD_DIR` for a separate validation build, avoiding Windows locks
while an existing test executable is running.

Final verification:

- `dotnet build`: passed, zero warnings and errors.
- `--self-test`: all 277/277 Infinite and shared CPU checks passed on the final build.
- `--graphics-test`: all ten suites passed on the private WSL/Xvfb display.
- Final `--collision-graphics-test`: passed after generator-lighting and lossless-atlas
  changes, including fueled generator statistics and responsive electrical screens.
- Focused `--electrical-test`, `--lighting-test` (6/6), `--completion-test` (12/12)
  and `--crafting-test` passed. Shell syntax and `git diff --check` passed.

The first broad run exposed three exact recipe-count assertions, the obsolete
unused-atlas range, and a duplicate raw wire item identity. These were corrected;
the final CPU run has no failures. Intermediate overlapping build/test runs hit
Windows executable/DLL copy locks; the final standard build succeeded after the
running tests released their files. No outstanding failures remain. Circuits
intentionally stop at the simulation boundary and resume when the chunks become
active again.
No publishing, commits, tags or releases were performed.

## 2026-11-28 · Baked seasonal block artwork

The three formerly blank terrain tiles at (64,80), (80,80), and (96,80) are
snowy grass sides (84), peonies (85), and violets (86). Captured the original
runtime atlas before changing the loader, copied those exact RGBA pixels into
`Content/Blocks/terrain.png`, and removed `SeasonalArtwork.Extend`, its flower
painting routine, and the loader call. These tiles now come directly from the
editable PNG. Existing seasonal color tinting and code-drawn UI remain intact.

All 768 tile pixels, including transparent pixels, match the captured originals.
Every pixel outside the three tiles matches the atlas from the start of this task;
384 formerly transparent texels changed. Frozen SHA-256 checks verify the source
PNG and the compiled GPU atlas against the original runtime pixels. No migration
capture code or runtime sprite generator remains.

`AGENTS.md` now requires the imagegen skill for new block/item artwork, block
textures in `Content/Blocks/terrain.png`, item textures in `Content/Items/items.png`,
and no procedural painting of block/item artwork. Existing generated artwork must
be migrated pixel-exactly. UI remains drawn in code.

Verification: `dotnet build` passed with zero warnings/errors. All eight focused
`--season-lead-test` CPU checks passed, including the new exact-artwork check.
`--season-lead-graphics-test` passed on the private WSL/Xvfb display, including
exact compiled pixel hashes and existing seasonal tint/snow-white checks.
No outstanding issues; no publishing or Git commits performed.

## 2026-11-28 · Grounded cables and live interfaces

Copper wire now runs along the bottom of its voxel at 1/8-block thickness instead
of floating at the voxel centre. Horizontal connections meet low solar-panel edges;
connections to full-block electrical terminals rise against their faces. Vertical
runs remain continuous. A panel with a top-connected cable draws a cable lead from
its low plate to the next voxel boundary. That lead is targetable but does not add
solid collision above the panel. Thin copper wire above a panel no longer counts
as a complete sky obstruction; ordinary roofs/glass/snow retain their prior rules.
Network topology, power allocation, item IDs and save layouts are unchanged.

World meshes and targeting share the same cable boxes, with all connections and
terminal risers fitting the existing nine-box shape budget. Meshing clips buried
joint faces and omits caps against connected neighbors. Cable UVs sample a narrow
band of the existing copper artwork, rotate it along each run, and retain block
texel density rather than compressing a whole 16x16 tile onto each thin face.
Panel sides also use appropriately cropped UVs. No atlas artwork was generated,
redrawn, or changed.

Inventory, crafting, chests, furnaces, industrial panels and other stations now
use the ordinary fixed-step world simulation with neutral player controls.
Day/night, weather, solar wattage, machines, fluids, farming, gravity, mobs,
projectiles, pickups and player hazards remain live. Keyboard/mouse UI actions do
not become movement, jumping, flight toggles, hotbar changes, mining or attacks.
Command and sign interfaces likewise keep the world running. Streaming continues
while interfaces are open, including main-thread chunk publication and reframing.
Physics still waits for safe nearby terrain if streaming is not ready.

The actual pause menu and its settings screens freeze simulation. Escape closes
an open interface as before; Escape during gameplay opens the pause menu. Losing
window focus opens the pause menu, including from inventory, and resuming restores
that inventory with its cursor/crafting ownership intact. Death and environmental
damage work while an interface is open. Weather presentation and game audio also
continue in live interfaces.

Autosave elapsed time advances with live simulation. A due autosave waits while
the cursor or crafting slots contain stacks, avoiding silently clearing an active
recipe or returning/dropping the held stack. Saving resumes when those transient
items are returned; explicit save/exit retains existing item-return behavior.

Regression coverage now exercises all cable masks, floor/solar contact, terminal
risers, the nine-box budget, UV density, top-panel wiring, and Infinite seams.
Scripted Game1 input covers inventory and all placed stations, changing solar
wattage, fuel, time/weather, neutral controls, gravity, damage/death, pause/resume,
and autosave-owned stacks. An Infinite fixture opens inventory before chunk
publication and verifies live cross-seam access-panel monitoring afterward. The
existing mob graphics test now expects replacement timers to advance in inventory
and remain frozen in the pause menu. Updated world screenshots show cables beside
panels and terminals at actual ground level in both lighting modes.

Verification: `dotnet build` passed with zero warnings and errors. All 278/278
Infinite/shared CPU regressions passed. The focused electrical checks passed again
after the final connected-cap adjustment. All ten suites in the final private
WSL/Xvfb `--graphics-test` run passed, including the new live-interface and streamed
panel checks and the updated mob-timer check. The earlier graphics run exposed the
old expectation that inventory freezes replacement timers; that regression now
checks the requested live behavior and passes. `git diff --check` passed.

Logs: `bin/wire-live-self-test.log`, `bin/wire-live-graphics-final.log`; current wire
views and station screenshots are in `bin/headless-graphics-artifacts`.
No outstanding failures. README.md and texture atlas pixels were not changed.
No publishing, commits, tags or releases were performed.

## 2026-11-28 · Industrialization milestone 3: electric processing

Added electric furnace (block 153), electric glass kiln (154), and electric cooker
(155), using the existing `IElectricalConsumer`, output-panel routes, five-machine
switches, proportional allocator, electrical cadence and simulation window. There
is no parallel power system. Machines register when placed/published/restored and
unregister on removal/retirement; snapshot wire ports include them.

`Worlds/AdvancedProcessing.cs` centralizes ratings, recipe definitions, durations,
inventory sizes and product names. Nominal ratings are 2,000 W / 2,500 W / 400 W.
The furnace processes all ordinary-furnace recipes in 2.5 seconds at full power
(four times the ordinary furnace speed), with four input and four output slots.
Inputs may hold different smelting materials, processed in slot order. Cooker
simple dishes take two seconds; vegetable stew takes four. The fuel-based furnace
still works without infrastructure, while ceramic pots still require the primitive
brick kiln. No new generic components or raw ingredients were added.

All machines show rated power, current demand, allocated power and a progress bar.
Kiln/cooker arrows select products and show ingredient/output requirements.
Selections remain fixed during partial work; finishing the work or removing its
ingredients allows reselection. Work scales with delivered/nominal watts.
Disconnected, shaded or switched-off machines preserve partial work; blocked
outputs pause without drawing power. Ingredients are retained until an entire
transaction can complete, then consumed together with output insertion. Output
slots only allow withdrawal. Mixed batches use all compatible output slots.

### Recipes and products

All three machine recipes use the existing Metalworking Bench. Rows below use
I=iron ingot, C=copper ingot, W=copper wire, P=ceramic pot, F=furnace, K=brick kiln,
S=smoker, G=ordinary glass, B=brick item.

- Electric furnace: IPI / WFW / ICI.
- Electric glass kiln: IGI / WKW / BCB.
- Electric cooker: IPI / WSW / ICI.

The glass kiln accepts clear glass or any existing stained-glass block and
preserves its color. Its selectable products are:

- 1 glass -> 2 slabs, four seconds.
- 3 glass -> 4 stairs, six seconds.
- 3 glass -> 8 panes, four seconds.
- 1 glass -> 1 decorative tile block, four seconds.
- 2 glass -> 1 flower vase, five seconds.

Slabs, stairs, decorative glass and vases each have clear plus sixteen stained
variants. Existing panes and their dye recipes are reused. Eight clear new shapes
around an existing dye yield eight colored shapes at the crafting table; all 64
new staining recipes are covered. Slabs join into matching double slabs, which
drop their two original slabs. Stairs reuse existing orientation, inverted
placement and corner logic. New glass mesh faces merge half-cell regions and
cull matching-color shared surfaces, including partial slab/stair intersections;
collision/targeting use the existing oriented building boxes. Decorative tiles
are full transparent glass blocks. Dye tint works in world, inventory, held and
dropped meshes without new procedural artwork.

Vases are hollow five-part glass models with matching collision and flower
targeting. Right-click with any existing flower to insert one; right-click with
an empty hand to retrieve it when inventory has space. Contents survive finite
and Infinite saves and are included in asynchronous mesh snapshots. Survival
mining drops the vase and its flower through the existing container-drop path.

Cooker choices are cooked pork, baked potato, roasted carrot, fried egg, and
vegetable stew. Stew uses one carrot, one potato and one ceramic pot; eating it
returns the pot. The three new food items (IDs 360–362, sprites 106–108) heal
4 / 4 / 8 and follow existing single-serving food conventions. No new ingredients
are needed. Existing fuel-based food recipes remain available.

### Integration and persistence

Block IDs 156–240 append five contiguous 17-color families (slab, stairs,
decorative tile, vase, joined slab). Joined slabs have no standalone inventory
item. All obtainable new blocks/items have Creative entries, atlas-backed held
and dropped models, crafting/mining integration and save validation.

`BlockEntityState` adds optional recipe-selection and work-item metadata.
Infinite JSON metadata saves it through the existing resident-container pipeline.
Finite binary records append those two fields only for the three new machine
IDs; old container records keep their layout. Power allocations are transient and
recomputed after load. Corrected `Chunk.RestoreBlocks` to count all registered
oriented building shapes, rather than just the old fixed slab/stair ID range,
so newly saved shaped glass restores its orientation metadata correctly.

### Artwork

Used the imagegen skill for original textures, retained the source sheets as
`Content/Artwork/advanced-processing-source.png` and
`Content/Artwork/advanced-food-source.png`, and imported them with
`Tools/ImportAdvancedTextures.ps1`. The importer only crops/nearest-samples
generated artwork into 16x16 atlas tiles; it does not synthesize pixels. It
preserves unassociated transparent RGB by cloning the existing atlas bitmap.

Terrain slots 112–119 hold three machine fronts, shared side/top, decorative
glass, vase glass and a reserved glass-edge variant. Item slots 106–108 hold the
three new foods. Every pixel outside those assigned slots matches the pre-task
atlases exactly, including transparent pixels: zero unexpected changes in either
PNG. Existing artwork, including the previously baked seasonal tiles, is intact.
UI remains code-drawn.

Exact block-sheet imagegen prompt:

> Production texture atlas sheet for original retro voxel survival game MDSM. Exactly FOUR columns and TWO rows of square tiles, flush edge-to-edge, NO margins, gutters, labels, captions, text, perspective or 3D scene. Crisp 16x16-style pixel art with muted weathered iron, copper and cream ceramic, consistent industrial palette. Order row-major: 1 electric furnace front, square insulated oven door with orange warm window and tiny green power lamp, no burning coal; 2 electric glass kiln front, deep dark crucible window and amber heat gauge, pale ceramic insulation; 3 electric cooker front, small oven hatch with dark glass window, copper knobs and tiny green lamp; 4 shared machine side, riveted grey iron with neat dark cooling vents; 5 shared machine top, dark iron rim and pale ceramic centre inset; 6 DECORATIVE GLASS TILE block-face texture: very thin neutral WHITE/PALE GRAY square outer border and fine white diamond/diagonal etched lines, truly TRANSPARENT empty interior, no colored backdrop; 7 GLASS VASE wall texture: delicate WHITE/pale gray rim and clear glass highlight streaks, truly TRANSPARENT interior, no colored backdrop, a texture face not an illustration of a whole vase; 8 GLASS EDGE texture: thin pale white glass border and small diagonal highlight on truly transparent interior. Tiles 1-5 must be fully opaque square block faces. Tiles 6-8 must have genuine alpha transparency throughout their interiors, suitable for a voxel cutout glass renderer and neutral enough for sixteen dye tints. No checkerboard pixels or background color baked into transparent regions. One coherent texture-sheet asset. All designs original.

Exact food-sheet imagegen prompt:

> A single game food sprite-sheet asset, exactly THREE equal square tiles in ONE horizontal row, aspect ratio 3:1, flush edge-to-edge no gutters or outer margins, each sprite centred with at least one logical transparent pixel around it. Crisp original 16x16-style pixel art, warm earthy palette, readable retro voxel survival inventory style. Left: one roasted carrot, orange-gold carrot with browned ridges and a tiny green stem. Centre: one fried egg, creamy irregular white with bright golden yolk and a brown cooked edge. Right: a small reddish-brown ceramic pot full of vegetable stew, orange carrot and pale potato chunks visible at its open top, no cutlery. Genuine fully transparent background outside each silhouette, no plate, no cast shadow, no checkerboard, no captions or text. No perspective scene; these are small clear inventory sprites. One coherent sprite sheet.

### Verification

- `dotnet build`: passed with zero warnings/errors.
- `dotnet run --no-build -- --self-test`: 283/283 Infinite/shared checks passed.
- Final `--advanced-processing-test`: all five focused checks passed, including
  all kiln colors/products, machine and dye recipes, full and partial power,
  atomic batches, output blocking, source/switch interruptions, finite work saves,
  and repeated Infinite chunk retirement/reload of work, completed products,
  input reserves, saved-off switches and vase flowers across signed chunk seams.
- `--crafting-test`: passed; catalog now has 236 recipes.
- All ten suites in the private WSL/Xvfb `--graphics-test` aggregate passed.
  Final `--collision-graphics-test` and `--door-graphics-test` runs also passed
  after sharing exposed-face glass geometry with inventory/held models.
- Final focused `--industrial-test` and `--electrical-test` checks passed.
- Atlas pixel preservation and `git diff --check`: passed.

The broad graphics run exposed a fixed sprite-count assertion (105) that needed
the three new food sprites (108); the check now also reports its actual count.
Graphics checks exercise actual RMB station opening, selector/input/output clicks,
live production, vase flower insertion/removal, 320x240 and 1280x720 interfaces,
all obtainable held models, and stained shapes in both lighting modes. Screenshots
are in `bin/headless-graphics-artifacts`; logs are
`bin/milestone3-self-test.log`, `bin/milestone3-processing-test.log` and
`bin/milestone3-graphics-test.log`. Final geometry/input logs are
`bin/milestone3-collision-final.log` and `bin/milestone3-held-final.log`.

Resident machines intentionally stop outside the simulation window and resume
when active again; no offline catch-up is introduced. No publishing, commits,
tags or releases were performed. README.md is unchanged.

## 2026-11-28 · Wiki catch-up for electrical infrastructure and machinery

Updated the local `Wiki/` site for industrialization milestones 2 and 3, grounded
cables, baked flower artwork and live interfaces. The gameplay guide now explains
solar/coal generation, panel direction, wiring, five-machine switches, proportional
power sharing, monitoring, fuel use, machine inventories/timings, interruptions,
chunk/save behavior, all glass products and dyes, vase flowers, cooker recipes,
food healing and ceramic-pot return. Homepage links and catalog descriptions point
to the new content; obsolete "wire reserved for future use" text is removed.

Extended `Tools/WikiExport/Program.cs` to export electric-furnace smelting times,
all 85 clear/stained kiln recipes, five cooker recipes, electrical balance values,
machine input/output sizes and glass-family metadata from the existing game APIs.
Refreshed `Wiki/data.js` and its atlas copies: 241 block IDs, 265 inventory entries
(105 standalone items), 236 crafting patterns, eight smelting recipes and 90
additional electric processing recipes. Repeated export is byte-identical.

Recipe browsing now filters electric machines, glass kilns and cookers, searches
ingredients/results/machines, displays power and full-power timings, and groups
the stained variants in expandable tables. Item and machine pages link their
electric production/use recipes. The canonical wire item (339) now resolves its
properties and crafting links correctly from block 147. New shaped glass has
correct drop/interaction descriptions rather than the old no-drop glass fallback.
Peony and violet icons use the atlas artwork instead of placeholders. Updated
global search and guide anchors connect the new topics.

For future registry/recipe changes, run
`dotnet run --project Tools/WikiExport -- .`, then update the player-facing
`Wiki/guide.html` and `Wiki/notes.js` descriptions as needed. The export refreshes
`Wiki/data.js` and copies the current PNG atlases; no publication is performed.

Verification: `dotnet build` and `dotnet build Tools/WikiExport/WikiExport.csproj`
passed with zero warnings/errors. The reusable
`Tools/WikiExport/CheckWiki.html` checker passed in headless Edge with a separate
profile and `--allow-file-access-from-files`: 362 offline pages, 5,191 item/block
links, all catalog entries, new recipes/filters, canonical wire identity, baked
flower icons, new food notes, guide/search integration and 390/1280-pixel layouts.
Static checks passed for all six wiki HTML pages and 127 local file/fragment/asset
links. Both wiki atlas PNGs exactly match their current Content sources.
Desktop and narrow-window screenshots were reviewed. `git diff --check` passed.
No gameplay source changed, so the full gameplay regression suite was not rerun.

Artifacts: `bin/wiki-check-dom.html`, `bin/wiki-cooker-desktop.png` and
`bin/wiki-glass-mobile.png`. No outstanding failures. README.md is unchanged;
no publishing, Git commits, tags or releases were performed.

## 2026-11-28 · GitHub Pages deployment for the static wiki

Added `.github/workflows/deploy-wiki.yml`. Pushes to `main` affecting `Wiki/**`
or the workflow itself deploy the existing `Wiki/` contents directly through
GitHub's configure/upload/deploy Pages actions. Manual dispatch is available,
with the deploy job restricted to `main`. The workflow has read-only repository
contents permission, Pages/OIDC write permissions, the `github-pages` environment
and deployment URL, and serialized deployments without canceling an active run.
Its artifact root is `Wiki`, not the repository, so the site is served at the
repository Pages base path without an extra `/Wiki/` directory. No game build,
wiki export, package installation or game publishing occurs in the workflow.

The current HTML navigation, CSS references, JavaScript-generated links and atlas
URLs are already relative and work unchanged at `/MDSM/`. Kept all wiki files in
their current directory. Extended `Tools/WikiExport/CheckWiki.html` with a `site`
query parameter for HTTP/project-site testing, resource/subpath assertions and
full-page navigation checks, while preserving its default offline-file mode.

Verification: workflow YAML parsed and its branch/path filters, permissions,
environment, action sequence and artifact scope passed focused assertions.
Headless Edge passed all 362 pages and 8,087 navigation/item/block links both
over HTTP under `/MDSM/` and as offline files, including CSS/JS/assets, search,
processing filters, registry entries and 390/1280-pixel layouts. The HTTP fixture
served only `Wiki/` under `/MDSM/`; domain-root assets returned 404. All 129
static HTML/CSS references resolved successfully inside the subpath.
`dotnet build` passed with zero warnings/errors; `git diff --check` passed.
Reports are `bin/wiki-pages-check-dom.html` and
`bin/wiki-pages-offline-check-dom.html`.

Repository setup still requires Settings > Pages > Build and deployment > Source
to be GitHub Actions. No remote settings were changed and no live Actions run or
deployment was attempted: the requested files remain local for the owner to
commit and push. After that setup, the expected project URL is
`https://roasteroasting.github.io/MDSM/` (unless a custom domain is configured).
No game source or README changes, commits, pushes, game builds published, or
releases were made.

## 2026-11-28 · Pages artifact visibility fix

The owner reported deploy-pages finding zero artifacts. Read-only inspection of
public run 46146708580 (attempt 2) confirmed the upload step succeeded and a
non-expired `github-pages` artifact exists. The upload/deploy-in-one-job layout
matches the upstream artifact visibility race reported at
https://github.com/actions/deploy-pages/issues/451. The separate Node punycode
warning also occurs on successful deployments (upstream issue 434).

Changed `.github/workflows/deploy-wiki.yml` to upload in one job and deploy in a
second job with `needs: upload`, providing an artifact-finalization/job boundary.
Made the matching `github-pages` artifact names explicit and scoped upload to
contents/Pages read permissions and deployment to Pages/OIDC write permissions.
The main/path restrictions, wiki-only artifact and manual trigger remain intact.
No retries or arbitrary sleeps were added. A fresh workflow run after the owner
commits/pushes this change is required to exercise the corrected layout.

Validation: YAML/job dependency, artifact names, permissions, triggers and
wiki-only publication assertions passed. `dotnet build` passed with zero
warnings/errors, and `git diff --check` passed. The revised workflow has not
been exercised on GitHub yet. No commits, pushes or deployment attempts were
made by the agent, and no game source or wiki content was changed.

## 2026-11-28 · Opt-in multiplayer networking foundation

Installed and pinned LiteNetLib **2.1.5**, selected by NuGet as its latest stable
release on this date. Added `Networking/NetworkClient`, `ListenServer`, shared
`NetworkEndpoint`, configurable `NetworkOptions` and `NetworkProtocol`. These
components are independent of Core, Gameplay, World, rendering and save services.
Normal startup never creates or starts them; construction opens no socket.
Explicit `Start()` uses manually polled IPv4 UDP with no networking worker threads.
Default server bind is loopback port 26950, client bind is ephemeral port 0; the
caller can configure a LAN bind address/port explicitly.

The three-step handshake validates magic/protocol version, a per-connect nonce,
server-session identity and an acknowledgement before server admission. Unique
application connection IDs survive LiteNetLib peer-ID reuse. Implemented bounded
packet encoding/decoding with explicit little-endian fields, direction/channel
rules, fixed handshake layouts, a 1,024-byte complete message limit, strict header/
length/type checks, peer limits, handshake deadlines, rate limits and bounded
owned event queues. A queue overflow stops the endpoint rather than dropping
reliable application commands silently. Wrong/malformed packets and forged or
out-of-order handshakes disconnect offending peers; pending connection timeouts
emit a single disconnect event. Stop/dispose close sockets and are safe to repeat.

Reliable control uses ordered channel 0, replaceable input/entity-state traffic
reserves sequenced channel 1, and bulk chunk delivery reserves reliable unordered
channel 2. Only reliable/unreliable diagnostic payloads are currently enabled.
Player input, interaction, chunk, world/entity and discovery message IDs have
direction/delivery policies but are rejected until their schemas are implemented.
No actual discovery, gameplay replication, remote entities, menus, world
simulation ownership changes or save-format changes were added.

Endpoints enforce a single creating-thread owner. `Pump()` polls a configured
maximum number of datagrams and queues validated owned events without invoking
gameplay callbacks. Future simulation integration will drain those events at a
bounded owner-thread boundary; asynchronous generation workers remain isolated.
During testing, corrected LiteNetLib manual-mode synchronous Accept callback
ordering so the server registers its session before sending Welcome.

`Networking/NETWORKING.md` documents opt-in use, wire format, channel plan,
resource limits, authoritative-server extension, input validation, multiple-player
identities, bounded/revisioned Infinite chunk transfers, entity synchronization,
direct-IP/LAN-discovery extension and exclusive server persistence ownership.
The handshake checks compatibility/correlation, not authentication or encryption;
those require a separate design before publicly exposed multiplayer gameplay.

Added `--network-test` and three suites in routine `--self-test`. Checks exercise
packet corruption/truncation/oversize/fuzzing, reserved types, channel/direction
rules, two real localhost clients, reliable ordering and unreliable replies,
peer isolation, reconnection identity, clean disconnect, owner-thread rejection,
port reuse after disposal, incompatible clients, pending/forged handshakes,
wrong-channel and packet-flood rejection, client limits and event-queue overflow.
The test uses loopback ephemeral ports and needs no renderer or external server.

Verification: `dotnet build` passed with zero warnings/errors. All 286/286
Infinite/shared CPU regressions passed. The final focused `--network-test` passed
again after the direction/nonce refinements and single-timeout-event correction.
`git diff --check` passed. Logs: `bin/network-foundation-self-test.log` and
`bin/network-foundation-focused.log`. Graphics tests were not rerun because no
rendering/UI code changed. README.md and the player wiki are unchanged: this is
developer infrastructure, not a playable multiplayer feature. No publishing or
Git commits, pushes, tags or releases were performed.

## 2026-11-28 · Keep source artwork under Content/Artwork

Moved `advanced-processing-source.png`, `electrical-source.png` and
`advanced-food-source.png` from the Blocks/Items directories into
`Content/Artwork/`. Updated both industrialization import scripts and the source
paths in these notes. `AGENTS.md` now requires generated source sheets, references
and other supporting artwork to live in `Content/Artwork/`, outside runtime
texture directories, with corresponding script/documentation references updated.

Verification: SHA-256 hashes confirm all three moved files are byte-identical
and both runtime atlases are unchanged. Both modified PowerShell scripts parse
successfully, no old source paths remain in tracked text, and `dotnet build`
passed with zero warnings/errors. `git diff --check` passed. No artwork was
regenerated or reimported; no gameplay changes, publishing or Git commits.

## 2026-11-28 · Creative category tabs and textured navigation icons

Added eleven icon-only Creative tabs in two rows around the existing panel:
Search, Colored Blocks, Natural Blocks, Building Blocks, Functional Blocks,
Electrical Blocks, Tools, Combat, Food, Ingredients and Inventory. The original
search browser retains the complete obtainable registry and name/ID search.
`Inventories/CreativeCategories.cs` gives every obtainable item exactly one of the
nine category tabs. This includes all stained shapes, electrical machinery,
existing wire identity, armor/running boots, new cooked foods, dyes and materials.
Technical block states without inventory items remain excluded, as before.

Categories use real grass/planks/glass/station/solar block models and real
pickaxe/sword/apple/ingot item textures. Search uses a generated magnifying glass;
Inventory uses a generated leather backpack. Applied the imagegen skill separately
to both icons; raw images and exact prompts are in `Content/Artwork/` and
`Content/Artwork/creative-tabs-artwork.md`. `Tools/ImportCreativeTabIcons.ps1`
only nearest-samples the generated images into a transparent 32x16 UI sheet at
`Content/UI/creative-tabs.png`. The UI content pipeline loads this sheet through
TextureAtlas. No placeholder items, item IDs or changes to the block/item atlases
were introduced. Frames and selected indicators remain code-drawn, with no text
labels on individual tabs; the content heading names the selected category.

The panel, item grid, hotbar, equipment, cursor and deletion controls retain their
existing layout/behavior. Switching tabs resets category scrolling, releases a
scrollbar drag and clears search focus while preserving the search query for
returning to Search. Categories do not inherit the hidden search filter. Item
grants retain normal stack limits and fresh equipment metadata. Tab icon stacks
are cached so rendering does not generate new equipment identities per frame.
The player wiki's Creative guide now describes all tabs and the backpack view.

Focused verification: `dotnet build` passed with zero warnings/errors, and
`--creative-category-test` passed complete registry/category/icon coverage and
non-overlapping tab layouts at 320x240, 854x480, 1280x720 and 1920x1080.
The private WSL/Xvfb `--menu-update-test` passed actual tab/search clicks, category
grants and full stacks, deep category scrolling and reset, preserved search text,
hidden-search typing protection, cursor ownership/deletion, existing Creative
trash behavior and all station previews. Rendered every tab at 320x240 and
1280x720; inspected Search, Colored Blocks and Inventory screenshots. Both icons
have visible silhouettes and genuine transparent pixels, and repeated imports
are byte-identical. No publishing or Git commits were performed.

Final broad verification: all **287/287** Infinite/shared CPU regressions passed,
and all ten suites in the private WSL/Xvfb `--graphics-test` aggregate passed.
The final focused menu/category/deletion graphics run also passed. Wiki validation
passed all six HTML pages and 127 local links/resources/anchors, and
`git diff --check` passed. Logs are `bin/creative-tabs-self-test.log`,
`bin/creative-tabs-graphics.log` and `bin/creative-tabs-all-graphics.log`.
Per-tab screenshots are `bin/headless-graphics-artifacts/creative-*.png`.
No outstanding failures; README.md is unchanged. No publishing, commits, pushes,
tags or releases were performed.

## 2026-11-28 · Colored wool and carpets

Added wool and carpet variants for all sixteen existing dye colors. Colored wool
preserves the exact white wool pattern: the offline `Tools/RecolorWool.ps1`
multiplies its pixels by the existing dye palette, writing fifteen terrain atlas
tiles (120–134); white tile 15 stays unchanged. Pixel comparison found 3,840
changed pixels and none outside those fifteen tiles. The user's requested exact
recoloring uses existing artwork rather than newly generated artwork; provenance
is recorded in `Content/Artwork/wool-recolors.md`. Runtime code loads atlas art.

Carpets are solid, nonreplaceable 1/16-block plates with matching thin world,
inventory, held and dropped models. Side UVs use one texture row instead of
stretching a full square. They inherit wool sounds and flammability. Sixteen
standard recipes turn two matching wool horizontally into three matching carpets
in either crafting grid. Dynamic dye recipes accept up to 64 wool or carpets
and an equal quantity of one dye color, consuming the batch atomically. Existing
colors can be mixed within a material family and re-dyed, including back to white.
Blocked output leaves all inputs untouched. Wool and carpet cannot be mixed in
the same dye recipe.

Preserved byte block IDs and save compatibility: full wool remains block 23,
carpet uses block 241, and color occupies existing optional placement metadata.
Missing metadata remains white. Colored wool inventory IDs are 363–377; carpets
are 378–393. Extended inventory model atlas height and model bookkeeping to cover
these IDs. Placement, mining/support drops, Creative middle-click, Colored Blocks
category, mesh snapshots and finite/streamed persistence retain exact colors.
The wiki exporter, catalog sprites, material notes and recipe guide now describe
all variants and batch dyeing; exported data contains 252 standard recipes.

Verification: `dotnet build` passed with zero warnings/errors. All 288/288 shared
and Infinite CPU regressions and all ten aggregate graphics suites passed.
Focused `--wool-test` covers all colors, both crafting grids, batch quantities,
blocked output, collision, nonreplacement, colored mining/Creative picking,
inventory/world save/load and Infinite chunk seam unload/reload. It passed again
after final integrations, as did `--exploration-test`. The focused menu graphics
run passed all colored wool/carpet models; world and inventory screenshots were
visually inspected. Wiki browser validation passed 393 pages and 8,446 links.
Logs and screenshots are under ignored `bin/` (`wool-self-test.log`,
`wool-graphics.log`, `wool-graphics-focused.log`, `wool-wiki-check.html` and
`headless-graphics-artifacts/wool-carpet-*.png`). `git diff --check` passed.
No outstanding failures. README.md is unchanged. No publishing, commits or pushes.

## 2026-11-28 · Registered content groundwork (requested overhaul incomplete)

This is a partial infrastructure stage, not completion of the requested overhaul.
The remaining migration boundaries and required recovery strategy are documented
in `Summaries/REGISTERED-CONTENT-MIGRATION.md`. In particular, gameplay still uses
byte BlockType and ushort ItemId; registered static states are not yet the world
authority, wool still uses structure metadata, terrain/item rendering still uses
the original fixed atlases, and no new world format/converter has been enabled.
Do not describe this stage as eliminating all game content limits or migrating
installed worlds.

Implemented immutable, namespaced content registries with deterministic dense
32-bit handles, independent block/item identity maps and frozen legacy names.
Registered block states canonicalize property order. Legacy-state translation
separates wool/glass color, orientation, axes, shape half and hinge, support and
open properties from dynamic machine data. The schema-1 section codec serializes
names/properties and local palette indices, preserving unknown states without
resolving their definitions. Bounds, padding and truncated data are validated.
This codec is not yet wired into world saves.

Integrated vertical packed palette storage into finite and Infinite resident
chunks without changing 16x128x16 dimensions, generation versions or streaming
radii. The owner world and streaming coordinator share a palette chunk. Lighting
reads it directly, mesh snapshots clone it, and electrical publication checks
small palettes before scanning cells. Compatibility byte views reject wide
handles and use invalidated weak caches. Old save readers and writers remain in
place. Byte exports for asynchronous saving are independent snapshots.

Removed fixed 512-entry inventory icon arrays and direct item-ID render-target
addressing. Model slots are dense and allocate additional 512x512 pages as needed;
UI selects the relevant page/rectangle. Source PNG artwork is unchanged.
Added a named AtlasLayout with independent page dimensions and texel-center
addressing; integration into the terrain/item effects is still outstanding.

Focused checks pass 70,000 registry entries, deterministic mappings, canonical
properties, all wool color translations, unknown-state roundtrip, malformed
section data, local-palette growth through 4,096 distinct states, repeated edits,
compaction, independent snapshots, legacy conversion and non-square/multiple
atlas pages. This is core coverage, not proof that the game can place/save/render
70,000 content types. `--content-registration-test` runs it, and it is also in the
full CPU suite. `--wool-test` and `--electrical-test` passed after integration.

Copied both installed world directories into ignored `bin/registry-world-copies`
and ran `--registered-save-copy-test` there: both loaded, streamed, saved and
reloaded with player inventory intact. Original directories were never written.
This verifies old-format compatibility, not conversion to a registered format.

Release storage diagnostic, seed 173 origin terrain: 100 raw block payloads are
3,276,800 bytes; the measured retained palette heap delta was about 500,008 bytes
including palette objects, with 2,560 packed cell bytes per chunk. In a synthetic
layered fixture, two million cell reads took 1.91 ms for bytes and 9.10 ms for
palettes. Results are samples rather than universal memory/FPS claims. No matched
before/after live rendering benchmark has been completed. Diagnostics are in
`bin/registry-release-storage.log`; slow Debug microbenchmarks are separate.

Final ordinary `dotnet build` passed with zero warnings/errors; Release build
also passed. All ten aggregate graphics suites passed (exit 0), including
Infinite/Far Lands streaming, seasons, world rules, inventory/held models, fluids,
mob and machine rendering, and state restoration. All **289/289** Infinite/shared
CPU regressions passed in `bin/registry-verified-self-test.log`; graphics results are in
`bin/registry-verified-graphics.log`.
The PowerShell CPU wrapper reported exit 1 after treating the expected optional
audio fallback warning (281 missing manifest assets skipped) as NativeCommandError;
the test aggregate itself reported 289/289 and no failed checks. Graphics exited 0.
Earlier redundant CPU runs were stopped after a repeated legacy-view allocation
issue was diagnosed and fixed. Two attempts to rebuild into a running test
directory failed on file locks; isolated builds and the final ordinary build
succeeded. No commits, publishing, pushes or README changes.


## 2026-11-29 ? Registered-content overhaul integrated

Completed the remaining registration/state/texture/persistence integrations from
REGISTERED-CONTENT-MIGRATION.md. RuntimeContent is the authoritative live block/item
registry, with independent namespaced identities, 32-bit handles and explicit
placement links. Built-in aliases and frozen legacy names preserve existing rules
and terrain. Item catalogs, Creative categories, picking, crafting, mining/drops,
lighting and rendering no longer depend on byte block IDs, ushort item IDs or a
512-entry icon table. Unmapped technical blocks do not invent inventory items.

Chunk palettes now contain interned static states. BlockStates resolves canonical
properties into existing geometry/material views; StructureStateMap is a sparse
projection backed by chunk state storage. Wool color is separate from orientation.
Axes, facing, halves, hinges, open/support state and glass color are named
properties. Declared BlockStateSchema domains add defaults without expanding all
combinations. Dynamic inventories/fuel/progress/electrical allocation remain
separate. Nested geometry scopes preserve prior state through recursive mutations,
including lava reactions and paired Bed removal. Paired vegetation validation
handles mixed chunks with high-ID content without byte expansion.

TextureRegistries supplies named, shared PNG rectangles with independent page
dimensions. Terrain/item atlases may grow or add pages. Chunk construction carries
an integer page sidecar, preserving exact UV precision; prepared geometry batches
by page while retaining the existing vertex layout. World, inventory, held,
extruded sprite, dropped-item and particle paths select source pages. Seasonal and
wool UV paths use actual dimensions. Dense icon slots allocate extra render-target
pages. Both original terrain.png and items.png are byte-for-byte unchanged.

Finite saves now write v16 registered records; Infinite manifests write v2, chunk
snapshots schema 3 and gameplay JSON v2. All block/item identities, including nested
machine work items, drops, inventories/equipment and active falling blocks, are
named. Legacy numeric/object encodings remain readable. Unknown names/properties,
container extension JSON and unknown equipment durability/GUIDs are retained.
Missing content stays inactive; no obtainable placeholder content is registered.
Named generator factories accept palette snapshots, and generator/dimension keys
are persisted for future dimensions without adding dimension gameplay.

Legacy world conversion uses a complete sibling copy, semantic verification and
original-file fingerprints before a durable journal and directory switch. Original
directories are retained as <id>.pre-registry-<token>; incomplete stages are never
activated. Infinite conversion processes unloaded region records one at a time,
reopens and compares each canonical record, and compacts only the converted copy.
Finite conversion compares registered serialization fingerprints. World selection
recovers switches interrupted between renames. Active-world conversion is rejected.
Existing registered worlds do not convert again. No installed originals were opened
for writing during this task.

Regression additions include actual high-ID placement/meshing and finite/Infinite
save/load beyond 255 blocks and 65,535 items, shape/property domains, seams and
retirement, unknown entity/equipment data, failed conversion, exact original backups
and interrupted-switch recovery. A separate process reorders registrations and
loads the same data with block/item handles 242/394 instead of the original large
handles. CPU overhaul tests run in isolated children from --self-test so synthetic
registrations cannot pollute other registry checks. The graphics aggregate now
includes an eleventh registered-content case: multiple world/item/held/drop pages,
more than 512 item handles, dense icon pagination and shared original PNG uploads.

Fresh copies of both installed saves passed conversion, streaming, saving and
reloading. SHA-256 checks confirmed all 12 installed source files unchanged.
Diagnostic copies and retained backups are under ignored bin/registered-fresh-copies-*
(the earlier bin/registry-world-copies fixtures were also checked).

Matched Release/Mesa profiling against the prior palette-groundwork checkout used
49 loaded/9 rendered Infinite chunks, 960x540 and 240 measured frames after warmup.
Geometry was identical: 97,410 vertices / 2,433,024 GPU buffer bytes. Median frame
interval was 5.052 ms before and 4.490 ms after; p95 5.779/5.139 ms. Managed heap was
27,462,864/28,110,944 bytes (about 0.65 MB additional registry/state infrastructure).
This sample shows no rendering regression, not a universal speedup guarantee. Logs:
bin/registered-matched-before.log and bin/registered-matched-after.log. The baseline
already contained the previous palette-memory savings.

Updated AGENTS.md and Persistence/SAVE-FORMAT.md; rewrote the technical migration
notes around the integrated architecture and recovery behavior. README.md is
unchanged. Historical corruption fixtures explicitly use legacy writers; they no
longer assume the default writer emits the old environment/byte layout. Build and
final aggregate verification results are recorded below. No publishing, commits,
pushes, tags or releases were performed.


Final verification: ordinary and Release `dotnet build` completed with zero
warnings/errors. All **290/290** Infinite/shared CPU regressions passed, including
the isolated high-ID/reordered-handle/migration cases; all **11** aggregate graphics
suites passed, including registered content. Both aggregates exited 0. Logs are
`bin/registered-release-final-self-test.log` and
`bin/registered-release-final-graphics.log`. Final focused runs additionally passed
active-world conversion rejection, high-ID content mixed with paired vegetation,
no invented drops for unmapped blocks, seam retirement and restored dimension/item
identities. `git diff --check` passed. Source atlas bytes and README.md are unchanged.
No outstanding test failures or planned overhaul stages remain. Original installed
world files were only read/copied; all conversion/write tests used ignored bin.

## 2026-11-29: Registered-content loading and streaming regression fixes

The earlier completion statement above predates the subsequently reported loading
failure and performance regressions. Reproduced `State cell is not resident` against
the committed pre-fix source with a streamed fixture containing oriented logs at
the mesh halo boundaries. MeshSnapshot copied a 3x3 chunk halo (-16 through 31),
but its structure loop accepted cells as far as -32 and +32. The registered-state
map setter then tried to write those cells into chunks absent from the snapshot.
Snapshots now copy sparse index membership within the actual half-open halo and
retain the already-cloned static states without re-interning or rewriting them.
Signs use the same corrected bounds. The new CPU regression covers both axes at
-17, -16, 31 and 32, repeated snapshots, untouched palette revisions and meshing.

Registered section encoding now resolves/hash-compares named states once per used
local palette entry instead of once per voxel. Decoding validates and adopts packed
indices directly instead of reconstructing sections through thousands of setters
and repeated repacking. Saved schemas and canonical entry ordering are unchanged.
Cloning handles distinct saved states that normalize to the same runtime handle.
Section lookup caches bit-packing parameters and immutable palette-local block
types; clones share only the immutable type cache. Chunk cache rebuilding classifies
local palettes once and handles uniform sections in bulk. Structure indexing skips
sections containing no relevant state entries.

Retirement encoding runs on workers using owner-captured immutable snapshots.
Stored-chunk decoding and generated-byte-to-palette conversion explicitly run on
workers as well. Shutdown uses the existing bounded durable region batch writer
instead of individually opening/flushing the region for every chunk. Checksums,
durable flushes, recovery and migration behavior are retained.

Matched Release diagnostics against HEAD (same seed, 49 chunks, local filesystem):
100 chunk encodes 124.08 -> 42.37 ms; decodes 87.68 -> 23.95 ms; encoding allocations
17,836,000 -> 12,984,800 bytes; decoding allocations 28,596,864 -> 6,722,464 bytes.
Encoded sample size remains 7,684 bytes. Saved-world loading was essentially flat
(424.26 -> 420.34 ms); maximum owner Update 2.91 -> 1.13 ms; close/save 5,040.72 ->
467.78 ms. These are diagnostic samples, not general hardware performance promises.
Logs: bin/stream-timing-before.log and bin/stream-timing-verified.log. The new
--streaming-codec-benchmark reproduces the sample; --streaming-regression-test runs
the crash fixture independently.

The sustained Infinite test exposed a separate synthetic-input bug: direct calls
to UpdateGameplay did not remember the keyboard state, so held Control alternated
fast flight every frame. The helper now mirrors ProcessInput's RememberInput and
the flight phase explicitly resets its controller and asserts sustained fast flight.
The distance threshold is unchanged. The initial failed run is retained in
bin/stream-fix-live.log; it must not be counted as a passing live regression.

Ordinary and Release dotnet build passed with zero warnings/errors. All 291/291
Infinite/shared CPU regressions and all 11 aggregate graphics suites passed (both
exit 0); logs: bin/stream-fix-final-self-test.log and bin/stream-fix-graphics.log.
Installed save originals were not written; copied-world checks also construct mesh
snapshots before saving and reloading. No publishing or Git commits were performed.

Corrected sustained --infinite-graphics-test also passed (exit 0), using the private
WSL/Xvfb Mesa llvmpipe software renderer: initialized 625 chunks/441 meshes; explored
1,200 frames while respecting residency bounds; boosted flight traveled 258.3/258.4
and 258.2/258.2 requested blocks at the 60/144 cap settings, with zero loading-paused
frames. Actual command input, positive/negative Far Lands and 1e12 rendering, F3,
checkpoints, Save and Return, menu reload and GPU disposal passed. Two checkpoints
and Save and Return took 0.38 seconds in this fixture. Log:
bin/stream-fix-live-final.log. Software frame times are not native-GPU performance
verification, and the corrected input makes its exploration sample unsuitable for
a direct before/after FPS comparison with the initial failed run.

Final matched stationary renderer samples against committed HEAD retained identical
97,410 vertices and 2,433,024 GPU bytes. Before/after median frame interval was
3.987/3.981 ms, p95 4.454/4.350 ms, retained managed heap 28,071,856/28,042,384 bytes;
49-chunk generation/initial meshing 2,159.10/1,969.41 ms. This shows essentially
unchanged steady rendering in that small fixture, not measured elimination of all
native-Windows stuttering. Logs: bin/stream-render-before.log and
bin/stream-render-after.log. Both benchmark processes exited 0. Final binary also
passed mesh/saving/reloading checks on both bin/registry-world-copies worlds and a
fresh standalone halo regression. git diff --check passed.


## 2026-11-29: Shared glass/wool artwork and retired decorative glass tiles

Decorative glass tiles and all 16 stained versions are excluded from Creative,
crafting, new placement, kiln selection and wiki content. Frozen block/item keys
and definitions remain readable for existing saves and stacks. Legacy tile kiln
work (stable selection 3) cancels without consuming its inputs or deleting output;
the existing vase selection stays 4, with menu arrows skipping retired selection 3.
Regression coverage checks navigation, retirement and preservation of stored stacks.

All retained clear/stained glass shapes and vases now reference original glass
terrain tile 18. Colored wool/carpet reference original white wool tile 15, with
world tint encoded through the existing terrain shader and item/held/drop tint
applied through model vertex colors. White wool and clear glass keep untinted
sampling. No atlas artwork was generated or modified by this task: terrain.png
already contained the author's removals at the start. Wiki assets copy that atlas.
The old procedural wool recoloring utility was removed; the advanced artwork import
now stops at machine tile 116 and cannot restore the deleted glass textures.

Wiki data and descriptions were regenerated/updated; colored wool sprites now use
the shared texture and dye tint there too. Crafting recipe count is 236 (16 retired
tile dye recipes removed). Build, focused advanced-processing and wool regressions
passed. Final verification results follow below. No commits or publishing.


Graphics aggregate passed all 11 suites (exit 0). Final focused collision/interface
and menu-update suites also exited 0, covering shared glass textures in both light
modes, kiln/vase interactions and all 16 wool/carpet GPU models and icons. Inspected
wool-carpet-world.png and wool-carpet-icons.png: original wool pattern and distinct
colors are visible. Logs: bin/glass-wool-graphics.log,
bin/glass-wool-final-collision.log, bin/glass-wool-icons.log. Wiki export and JSON
checks confirm no retired products and shared wool tile/tint values. The earlier
CPU runs found stale exact recipe-count/catalog assumptions; those expectations
were updated to distinguish obtainable content from retained save identities.


Final ordinary dotnet build succeeded with zero warnings/errors. All 291/291 CPU
regressions passed (exit 0), including preserved manifest identities versus hidden
retired items, updated crafting counts, pane geometry/UVs, registered migration,
Infinite streaming and wool/machine persistence. Log:
bin/glass-wool-verified-self-test.log. Shared-tile tinting explicitly skips white
tint so clear glass/white wool retain original UVs and pixels. git diff --check
passed. No outstanding test failures; original saves were not opened for writing.


2026-11-29: Added the requested gameplay-content interpretation guidance verbatim
to AGENTS.md development principles. Documentation-only change; no build needed.


## 2026-11-29: Glass recovery, registered construction shapes and flower artwork

Added a survival Glass Cutter: one iron ingot and one copper ingot in a diagonal
2x2 inventory/crafting-table recipe, 256 durability, no machine dependency. Added
ToolKind.GlassCutter at the end of the enum, with stable mdsm:glass_cutter item
registration and named texture alias. All glass (including kiln shapes/vases and
double slabs) now shatters without intact drops under ordinary Survival mining.
Cutter recovery preserves clear/stained shape identities, returns two single slabs
from double slabs and one item per two-block glass door. Durability is charged once
per successful logical harvest. Vases retain independent flower drops regardless
of whether their glass is recovered; capacity reservation precedes mutations.

New kiln selections 5/6/7 produce doors/trapdoors/railings, preserving the retired
selection 3 gap and existing vase selection 4. Respective full-power recipes are
6 glass -> 1 door / 8s; 4 glass -> 1 trapdoor / 6s; 3 glass -> 4 railings / 6s.
All retain the existing 2.5 kW allocation/proportional-speed machine path. Clear
shapes can also be dyed eight at a time with the existing dyes. There are now 285
crafting recipes, 331 obtainable items, and 124 electric processing recipes.

Only three block identities were registered: mdsm:glass_door, glass_trapdoor and
glass_railing. Color and applicable pose properties live in registered block
states; item variants have explicit placement links. Both door halves share one
block identity, with half/hinge/open properties. Mutations capture the old partner
before replacing a half, so mining/support removal clean up both without duplicate
loot. Door toggles synchronize halves. Trapdoors support top/bottom and side-face
attachment, open against their mounting face and act as closed glass skylights in
the existing shelter cache. Opening invalidates enclosure. New glass uses glass
sounds and the existing opening/closing cues.

Railings use thin frameless connected panels, visible height 7/8 block and collision
height 1.5 blocks, with small metal base clips. Connections join railings of different
colors and opaque neighbors; faces at different-color boundaries remain visible.
Neighbor placement previews prevent extending rails through players/mobs. Geometry,
selection and collision share boxes. Rendering uses existing page-aware batches,
original glass tile 18 and casing tile 116 for clips. Named texture aliases share
those regions; no additional glass textures or per-color block IDs were allocated.
Inventory/held/drop models use item tints; placed models retain terrain lighting
with the existing UV-encoded dye tint path. Chunk snapshots preserve static state.

The built-in imagegen skill produced cutter, peony and violet source PNGs under
Content/Artwork. Prompts/provenance and exact destinations are in
Content/Artwork/glassmaking-art.md; Tools/ImportGlassConstructionArt.ps1 samples
selected images into the editable atlases with generated alpha preserved. Pixel
comparison against HEAD confirms 166 changed pixels inside terrain tiles 85/86
and 45 changed pixels inside item tile 109, with zero changes outside those tiles.
Flower identities, generation and gameplay remain unchanged. Artwork regression
hashes now cover the approved PNGs and their premultiplied runtime equivalents;
alpha visibility checks match the renderer's 128 threshold. The sprite-count
assertion was updated from 108 to 109.

Wiki data, copied atlas assets, shape descriptions, glass recovery guidance, recipes
and cutter instructions were updated. Source artwork/prompts remain in Artwork;
no README edits, installed-save writes, publishing or Git commits were performed.

Verification: build succeeded with zero warnings/errors. Full CPU aggregate passed
292/292 and all 11 graphics suites passed (exit 0): bin/glassmaking-final-self-test.log
and bin/glassmaking-final-graphics.log. After final hatch/shelter/audio refinements,
focused construction checks and the final collision/interface graphics suite passed
again: bin/glassmaking-complete-collision.log. Expanded construction regression
covers all 51 kiln variants, partial/zero power, normal and cutter mining, upper-half
door cleanup, support removal, last cutter use, rail corners/heights, colored item
and tool-durability serialization, vase flowers, greenhouse skylights, asynchronous
chunk retirement/reload and a resumed stained-hatch kiln job. Inspected the GPU
scene in bin/headless-graphics-artifacts/advanced-glass-True.png. Software-rendered
checks do not establish native-GPU FPS. No outstanding failures.

Final review also added an explicit world-height guard before any door placement
mutation. A streamed regression verifies that placing a door at Y=127 rejects
without leaving a lower half. Final ordinary build and the expanded focused
construction suite passed again; git diff --check passed.


## 2026-11-29: Industrialization milestone 4 ? household electricity

Added registered incandescent bulbs (40 W), wall sconces (50 W), ceiling fixtures
(60 W), hanging electric lanterns (40 W), and passive wall outlets. Balance values
and maximum block light are centralized in HouseholdElectrical. All fixtures use
the existing IElectricalConsumer interface and ElectricalNetwork allocator; no
parallel network, voltage, losses, local fuel or batteries were introduced.

Each fixture has one registered block/item identity and a validated static mount
property. Bulbs accept six mounting faces; sconces/outlets require a wall; ceiling
lamps and lanterns hang beneath a full supporting block. Support removal uses the
existing reserved cascade/drop plan. Fixtures are non-solid (torch-like), with
selection boxes matching their distinct copper socket, bracket, diffuser, cage or
socket-plate geometry. Normal mining recovers their functional fixture item.

Outlets are passive bus nodes. A bounded bidirectional connection joins a mounted
outlet or fixture to a compatible conductor immediately behind its one supporting
block. This supports concealed wall runs, floor sockets and wires above ceilings.
Ordinary adjacent connections remain available for appliances and fixtures. Full
support blocks that are output panels or switches never act as bridge walls:
traversal must still cross their directed ports. RequireOutput remains enforced.
Existing switches retain their five-device limit, counting fixtures and industrial
consumers together. One output supports multiple outlets/circuits; no new switch
or output panel per lamp is required. Topology is still rebuilt only on edits,
registration/publication/retirement or simulation-window changes.

HouseholdPower holds reconstructible resident runtime wattage and integer emission
levels, separate from static palettes. Nominal allocation yields level 14; shortages
scale down to integer levels 1?13 and zero allocation emits zero. Only an integer
level change invalidates the existing block-light cache. Quiet allocation does not
remesh/repropagate light or rebuild topology. Source initialization and incremental
lighting both read fixture emission through the existing block-light path. Workers
receive an immutable snapshot of light levels and existing consumer ports; fixture
models use the same page-aware batching and lighting shader. No per-frame terrain
scans, procedural texture generation or unbounded per-world lamp history was added.

ElectricalNetwork publication recognizes household palettes and registers fixture
consumers idempotently. Retirement unregisters them and forgets derived runtime
light/watts; re-publication/reload reconstructs power from source/gate state. Save
formats remain unchanged: names and static mounts use registered section palettes,
while existing generator fuel and switch states retain their established records.
Unknown registered-content behavior and original saves were not modified.

Five survival recipes use existing glass, iron, copper, wire, bulbs and a fired
ceramic pot. Bulb and outlet recipes fit inventory crafting; larger fixtures use
standard crafting tables. No generic electrical components or new ingredients.
There are now 290 crafting recipes and 336 obtainable items; all household items
belong to the existing Creative electrical category and use actual block models.
Wiki data, source atlas copies, placement/circuit guidance and fixture demand values
were updated. README.md remains untouched.

The built-in imagegen skill created five original material/source textures in
Content/Artwork. See household-art.md there for selected sources, prompts and
atlas destinations. Tools/ImportHouseholdTextures.ps1 samples those images into
terrain tiles 135?139 with exact pixel copying after nearest-neighbor selection.
Comparison to bin/household-terrain-before.png confirms exactly 1,280 changed pixels
inside those five tiles and zero outside. Items artwork and all existing terrain
artwork remain unchanged for this milestone. The old sign-font blank-strip test
now starts at 140, retaining the actual UI-font/glyph checks.

Verification: zero-warning/error builds; focused --household-test passed, covering
shared source/output distribution, concealed wiring and ceiling feeds, forbidden
gate bypass, six attached devices/five powered, mixed furnace/lamp proportional
allocation, mild/heavy brownouts, real neighboring block light and cached-light
removal, stable light/topology counters, solar/coal shutdown, mounts, geometry,
mining/support drops, finite registered saves and negative streamed seams. Streaming
checks update power during asynchronous publication, copy worker geometry/light,
retire consumers, reload source/switch/mount data and restore illumination. Existing
--electrical-test also passed after final concealed-mount integration.

The full corrected CPU aggregate passed 293/293 (exit 0) and the aggregate graphics
runner passed all 11 suites (exit 0): bin/household-final-self-test.log and
bin/household-graphics.log. Isolated CPU audio loading reports unavailable assets;
the normal graphics audio suite independently loaded/played all 281 WAVs. The
separate --menu-update-test passed with all household models plus distinct powered
and switched-off GPU scenes: bin/household-model-graphics.log. Inspected
bin/headless-graphics-artifacts/household-on.png and household-off.png. These use
Mesa software rendering, not a claim of native-GPU performance. Final mounted-feed
and support-drop additions were rechecked with the focused household suite. No
remaining failures, publishing, commits or writes to installed save originals.

Final model review retains partially exposed diffuser/cap rims while culling only
fully covered internal faces. The updated normal build and repeated household
model/on-off GPU suite passed (exit 0): bin/household-final-models.log. The final
concealed-port and electrical focused suites also exited 0. No further work remains.

## 2026-11-29: Household cable and wall light switches

Added `mdsm:household_cable` and `mdsm:light_switch` through the existing runtime
registries. The original industrial Power Switch retains its directed ports and
five-device limit. Small wall switches instead control household circuits without
their own device cap; any upstream industrial switch still applies its limit.
The plate accepts cable at its left terminal and supplies its right terminal,
viewed from the front, rotated with its mount. A cable behind its one supporting
wall block can supply the input. Right-click toggles a registered `open` property;
mount and off/on state survive both finite registered and Infinite saves.

ElectricalNetwork now represents utility and household conductor buses within
the same topology, reachability and proportional allocation system. Outlets are
one-way utility-to-household adapters, usable only after an output panel. Cable
connects to household ports, not copper wire, generators or heavy machines.
`IElectricalConsumer.HouseholdCompatible` defaults false; fixtures opt in. A
fixture's utility and household ports never join their conductor domains, and a
load is allocated once even with overlapping routes. Household power cannot
backfeed machines through fixtures or another outlet. Output statistics count
real output panels, not adapters or household switches. Existing direct utility
fixture wiring remains supported. Concealed mounted connections remain bounded
to one supporting block and cannot bridge a gate.

Cable geometry is 1/16 block thick, flush with its support, automatically joining
surface runs and corners. Rendering uses one-texel material strips without
stretching. Cable and switches have matching targeting and non-solid placement,
support-loss drops, Creative electrical categorization and shared inventory/held
models. Worker snapshots include household-compatible consumer ports. Publication,
retirement and mutation invalidate topology; steady allocation performs no world
scan or repeated light invalidation. Lamp dimming still uses existing wattage and
block-light logic.

Eight cables craft from one copper wire and one white wool side by side. Two
switches craft from copper/iron above a fired ceramic pot/copper wire in a 2x2
grid. Both work in inventory crafting and ordinary crafting tables. Total recipes
292, obtainable items 338. Wiki data, atlas copy, catalog notes and circuit guide
were regenerated/updated. No new machinery, generic components or other gameplay.

The registered finite-save structure validator now recognizes registry extensions
through RuntimeContent.HasBlock instead of applying byte-era structure rules to
their schema-owned poses. Historical readers keep their previous strict checks.
Section palette normalization remains responsible for registered properties.

Original imagegen sources and prompts are in Content/Artwork/domestic-cable-art.md.
Tools/ImportDomesticCableTextures.ps1 imports terrain tiles 140 and 141. Comparison
with the starting worktree atlas found exactly 512 changed pixels, all in those
two tiles, and zero elsewhere. The obsolete blank sign-font strip check now starts
at tile 142; actual UI-font coverage is retained.

Verification: final dotnet build passed with zero warnings/errors. Focused
--domestic-cable-test, --household-test and --electrical-test all passed. New
coverage includes seven lights, household off/on, steady topology/light counters,
225 W proportional brownout, rejected generator/machine ports and outlet backfeed,
missing-output shutdown, corner geometry, concealed switch inputs, off-state saves,
negative streamed seams, worker snapshots, retirement and reload. The full CPU
aggregate passed 294/294 (exit 0), bin/domestic-final-self-test.log. Its first run
exposed a stale test treating handle 250 as invalid; cable now owns that handle,
so the invalid-handle fixture uses int.MaxValue. A build attempted during that
first running test was temporarily blocked by its DLL lock; rebuilding after
completion passed normally.

All 11 aggregate graphics suites passed (bin/domestic-graphics.log), and the
separate --menu-update-test passed new cable/switch models and visibly distinct
powered/off seven-lamp scenes (bin/domestic-models.log). Inspected
bin/headless-graphics-artifacts/domestic-cable-on.png. Graphics use headless Mesa
software rendering; no native-GPU performance claim. Wiki export validates 338
items and 292 recipes; both new entries and recipe links were checked. Wiki/runtime
atlas hashes match. git diff --check passed. No publishing, commits or changes to
installed save originals.

## 2026-11-29: Household circuit usability, portable sprites, storage blocks

This revision supersedes the directional household-switch instructions above.
Household Light Switches are now circuit controls: branch cable off the lamp's
household circuit to a wall switch, or attach a switch beside its outlet. There
are no input/output terminals and no requirement to run power through the switch.
Concealed cable behind its one full supporting wall still works. Any off switch
on a household bus disables that bus's fixtures; all switches must be on to run
the shared circuit. Use separate cable runs for independently controlled rooms.
The existing industrial Power Switch retains its directed behavior and five-device
limit. Output-panel requirements, one-way outlet domain adapters, machinery/cable
isolation and shared proportional power allocation are retained. Direct utility
feeds cannot defeat an attached household circuit's off control. Switch control
is derived on topology edits/publication, without per-frame terrain searches.

HouseholdConnections defines the same bounded neighbors for simulation and
rendering. Outside corners join diagonal cable cells mounted on two faces of the
same solid block. Inside corners retain the real support-plane coordinates rather
than averaging face offsets into midair; normal-axis legs require a real supporting
surface. Thin outside-edge legs meet just beyond the solid corner. Geometry and
network connectivity agree. Cable edits invalidate diagonal chunk meshes, and
worker snapshots use the existing one-cell halo. Fixture/outlet/switch cable leads
follow their wall/ceiling surfaces to the shared cable endpoint, including
perpendicular mounted fixtures. Existing nine-box targeting budgets merge only
excess selection bounds; cable remains non-solid and 1/16 block thick.

Doors (wooden plus all stained glass doors/hatches), signs, solar panels, household
cable, outlets and light switches now use item sprites in inventory, hand and
drops. Copper wire reuses its preexisting item artwork; first-person selection
now honors that sprite. Sapling and Bed behavior is retained. Placed models are
unchanged apart from household cable/lead fixes. Registered item definitions carry
sprite handles while retaining explicit block placement links. Clear/stained glass
door/hatch items share two sprite tiles, with dye tint applied in UI, held and
dropped rendering. Held sprites use existing cached pixel-edge geometry/framing.

Registered mdsm:iron_block, mdsm:coal_block and mdsm:diamond_block are full solid,
opaque building/storage cubes with original textures. Nine matching ingots/coal/
diamonds compress at a crafting table; one block decompresses to nine materials
in either ordinary crafting grid. Pickaxe harvest tiers are stone/wood/iron,
respectively. Creative categories, self-drops, collision, lighting, batching and
registered saves use the existing systems. Coal blocks burn for 720 seconds in
furnaces and coal generators (nine coal); generator UI reserves and save validation
recognize the larger fuel unit. No extra components or ore generation were added.
There are 341 obtainable items and 298 crafting recipes. Wiki export, catalog
notes, storage/circuit guidance and source atlas copies are updated.

Built-in imagegen generated 3 opaque block sources and 8 transparent item sources
in Content/Artwork. See construction-sprites-art.md for prompts and selected paths.
Tools/ImportConstructionSprites.ps1 samples terrain tiles 142-144 and item tiles
110-117 without procedural artwork. Pixel comparison to the starting worktree
found 768 changed terrain pixels and 639 changed item pixels, zero outside those
regions. Copper wire artwork and all earlier atlas pixels remain unchanged.

Verification: final dotnet build passed with zero warnings/errors. Focused
--household-revision-test and --domestic-cable-test passed after the final
fixture-lead changes. The full --self-test aggregate passed 295/295, exit 0:
bin/household-revision-final-self-test.log. New tests cover actual right-click
branch control, outlet-adjacent switches, saved off state, removal, all 24 outside
and 24 inside edge orientations at chunk boundaries, fixture-lead contact, storage
crafting/decompression, harvest, meshes, fuel and saves. The existing streamed
domestic test now saves a branch-mounted switch across negative chunk retirement
and reload. Old presentation tests were updated to require portable sprites
instead of Door/Sign cuboids; an initial run exposing the stale expectation was
stopped before rebuilding and rerunning the complete suite successfully.

All 11 aggregate graphics suites passed (exit 0),
bin/household-revision-graphics.log. The final --menu-update-test passed (exit 0),
bin/household-revision-final-models.log, including real item icons/held sprites,
stained variants, placed material cubes, an energized outside-corner cable and
visibly different branch-switched lighting. Inspected portable-block-icons.png,
portable-held-44.png and cable-corner-branch-on.png under
bin/headless-graphics-artifacts. These are headless Mesa checks, not native-GPU
performance measurements. Wiki export validates 341 items/298 crafting recipes;
new entries/recipes were checked and runtime/wiki atlas hashes match. Final
git diff --check passed. No publishing, commits or installed-save changes.

## 2026-11-29: Wooden trapdoors

Added mdsm:wooden_trapdoor with registered upper/lower, facing and open states.
Shares the established hatch placement, toggle and collision implementation with
glass trapdoors, while retaining a separate wood identity, normal self-drops,
axe mining, wood sounds and functional Creative category. Six planks in two full
rows at a crafting table produce two hatches. Closed wooden hatches enclose rooms
without counting toward greenhouse glass. Inventory/hand uses its own sprite;
placed hatches use original oak/iron artwork. Named atlas aliases use terrain145
and item118. Source artwork, prompts and importer are documented in
Content/Artwork/wooden-trapdoor-art.md. Wiki catalog, recipe data and guide updated
(342 items, 299 crafting recipes).

Verification: dotnet build passed with zero warnings/errors. Focused wooden hatch
tests pass all four facings, upper/lower closed/open collision, geometry, drops,
Creative/sprite registration, registered finite saves and negative-coordinate
Infinite reload of an open upper hatch. Existing glass construction, crafting,
and all seven compression/persistence checks passed. Headless --menu-update-test
passed with the wooden sprite/placed hatch included in its GPU scenes:
bin/wooden-trapdoor-graphics.log. Final wood-sound addition was rebuilt and the
hatch lifecycle suite passed again. Full CPU aggregate was not rerun for this
addition; the new lifecycle check is included for future --self-test runs.
No publishing or commits.

## 2026-11-29: Reclaimed terrain atlas allocation notes

Marked terrain tile 99 and ranges 117-127 / 128-134 available for future artwork
in Content/Artwork/atlas-allocation.md, linked from AGENTS.md. Verified all 19
slots currently have zero painted pixels and checked current glass/wool shared
texture references. Clarified that the last free range ends at x=111: x=112 is
occupied bulb tile 135. Existing household/material/hatch allocations 135-145
are explicitly retained. No PNG, rendering, registration or game behavior changes.
Documentation-only verification: source/reference inspection, pixel checks and
git diff --check; no build or gameplay tests needed. No commits or publishing.

## 2026-11-29: Consolidated development summaries

Merged the former root CODEX-SUMMARY.md into this canonical summary, retaining
both development records and relocating root-relative links where applicable.
Removed the root duplicate after verifying both records were preserved.

## 2026-11-29: Industrialization milestone 5 - water, storage, steel and towers

Completed the final Industrialization stage through the existing electrical graph,
conservation allocator, machine containers, registered static states, page-aware
rendering and streamed registered metadata. Six named content entries add a water
wheel axle, battery, steel ingot/support, tower base and carbon arc lamp. There are
348 obtainable inventory entries, 304 crafting patterns and 125 electric processing
recipes. No ore, generic component, tool/armor tier or parallel electricity system
was introduced. See [INDUSTRIALIZATION-M5.md](./INDUSTRIALIZATION-M5.md) for construction,
configuration, persistence and rendering details; the existing wiki was regenerated.

Players build a 3x3 vertical wheel from eight existing planks and an oriented axle.
Its textured rim, paddles and spokes rotate without remeshing; wet wheels rotate
before wiring too. A seven-cell channel on each lower face accepts natural source
water (12/14 wet cells), or four wet cells including flow. Up to 400 W powers exactly
one existing processing machine through copper wire alone. Panels, switches,
batteries, household nodes and advanced generators invalidate this primitive feed.
Overlapping rotors cannot share plank cells. Reverse dependencies and bounded
controller probes validate only on relevant edits/publication/retirement; missing
chunks stop operation. Right-click reports construction, water and circuit status.

Batteries store 2 kWh by default, charge at up to 2 kW and discharge at up to 4 kW.
The existing flow solver first allocates generation, then stored energy for deficits,
then real surplus for charging. Each battery mutates once per electrical interval;
battery-to-battery charging and simultaneous charge/discharge are excluded. Loops,
multiple connections and separate circuits cannot create energy. UI shows Wh/kWh,
capacity, direction and actual watts. Optional EnergyWh in registered block-entity
JSON defaults old records to zero; historical binary layouts remain unchanged.
Energy and unrelated timers are validated. Retirement/save capture charge before
runtime removal; mining recovers an empty battery. No offline catch-up was added.

The electric furnace automatically matches 2 iron ingots + 1 coal -> 2 steel ingots
in eight full-power seconds. Ordinary smelting and all primitive stations remain
useful, and a wheel can run this furnace at one-fifth speed. Five steel ingots craft
four useful lattice supports; steel is required for tower bases and arc lamps.
All prerequisites are obtainable before steel, avoiding circular progression.

A tower has four corner foundations at base height, four 12-block steel legs,
a full 3x3 steel platform at +13 and an arc lamp at center +14 (57 placed supports).
Its base requests 3 kW through an existing output panel and strikes the arc at 99%
rated allocation. Resident tower supply circuits continue beyond the ordinary
machine simulation window; normal machines retain that window and fully unloaded
structures stop. Existing solar/access, coal fuel, battery and switch rules apply.

Tower illumination is a separate nighttime visual layer, initially radius 256.
Immutable height snapshots and exact grid/supercover horizons conservatively shadow
hills, thin walls, roofs and caves. Open steel lattices do not cast false solid-roof
shadows. Overlaps take maximum brightness. Four vertical samples pack per RGBA
texel: 40.5 KiB per chunk/halo, at most 256 GPU pages (10.125 MiB), two workers and
resident-only height snapshots. Geometry revisions can retain prior pages during
asynchronous replacement; changes to active power/radius cannot reuse stale power.
No block-light flood, gameplay emission or bulk coverage remesh occurs. Hostile
spawning/crops still require ordinary gameplay lighting. Int64 origins are subtracted
before float rendering; distant active arc beacons extend past ordinary terrain's
far plane while preserving foreground depth and cached terrain-horizon occlusion.
Normal terrain view distance/residency still limits visible coverage.

Creative categories, harvesting/self-drops, wood/metal sounds, collision/targeting,
held/inventory/drop models, crafting, interfaces and saves use existing paths.
The built-in imagegen skill supplied original source art in Content/Artwork; prompts
and importer are documented in industrial-final-art.md. Reclaimed terrain tiles
117-120 and item tile 119 changed, with zero changed pixels outside those regions.
The tower base aliases existing output-panel artwork. README.md is untouched.

Verification: the completed ordinary build passed with zero warnings/errors
(bin/industrial5-delivery-build.log). The full CPU aggregate passed 297/297,
exit 0 (bin/industrial5-completed-self-test.log), and all 12 aggregate graphics
suites passed, exit 0 (bin/industrial5-completed-graphics.log). After the final
animated-wheel illumination refinement, focused CPU and GPU checks passed again,
both exit 0: bin/industrial5-delivery-focused.log and bin/industrial5-delivery-gpu.log.
GPU coverage includes flat/smooth powered/off/restored scenes, live interfaces,
geometry-cache reuse without power reuse, open-lattice/rotor occlusion, an active
arc visible 174 blocks away beyond the normal far plane, negative streamed seams,
asynchronous mesh/shadow pages and floating-origin restoration. Construction,
partial power, capacity/flow limits, multiple batteries/producers, near-empty
energy conservation, loops, independent networks, steel transactions, malformed
state rejection, finite registered saves and streamed retirement/reload are covered.

The separate sustained --infinite-graphics-test also passed (exit 0),
bin/industrial5-final-live.log: 625 chunks/441 meshes initialized; 1,200 exploration
frames stayed within 625 resident chunks; both flight-cap fixtures had zero
loading-paused frames and matched requested movement. Actual positive/negative
Far Lands and 1e12 rendering, F3 teleport coordinates, checkpointing, Save and Return,
menu reload and GPU disposal passed. These are private WSL/Xvfb Mesa llvmpipe
software checks, not native-GPU FPS measurements.

The first CPU aggregate exposed a stale byte.MaxValue invalid-block fixture:
255 now belongs to the previously added wooden trapdoor. It now uses int.MaxValue;
the final full aggregate has no failures. GPU fixtures explicitly warm both meshes
and shadow pages; rebasing tolerates bounded texture-edge rounding rather than
requiring bit-identical pixels. Inspected powered/off tower, wheel and battery UI
captures under bin/headless-graphics-artifacts.

Wiki export/JSON checks validate 348 items, 304 crafting and 125 electric processing
recipes, all six milestone entries, the automatic steel recipe and exact runtime/
wiki atlas copies. Source atlas pixel checks found 1,024 changed terrain pixels
and 156 changed item pixels, all inside the allocated tiles. git diff --check passed.
No outstanding test failures; conservative height-field shadows, ordinary terrain
view/residency limits and visual-only illumination are documented. README and
installed save originals were not edited. No publishing or Git commits were made.


2026-11-30: Industrialization follow-up: actual tower light, wheel repairs and Shift controls
----------------------------------------------------------------------------------------
This supersedes the earlier milestone-5 visual-only illumination description.
Moonlight towers now supply real packed block light over about ten chunks (160
blocks). Removed TowerIllumination, TowerLightCache and all tower shader uniforms,
heightfield shadows and distant beacon handling. BlockLighting.Towers propagates
an extended intermediate source through six neighboring voxels, respects opaque
barriers, caps stored levels at the ordinary 0..14, and merges into the existing
block-light pages, mesh workers, water/entity rendering and gameplay rules.
Light can enter doors and go around corners normally; sealed rooms remain dark.
Tower light now affects hostile spawning and crops. Normal view distance/fog and
resident terrain bounds still apply; the feature does not force chunk loading.

One asynchronous worker reads immutable resident palettes/open-rim snapshots.
Per-chunk pooled fields and indexed neighbor links avoid coordinate-sized arrays
for disconnected resident islands. Results retain 32 KiB per lit resident chunk,
reuse unchanged data and invalidate only changed chunks plus the normal halo.
Power/radius changes discard stale range data, geometry changes keep previous data
until replacement, and revisions reject obsolete jobs. Existing mesh scheduling
still budgets uploads. No quiet-frame floods, structure scans or new save format.
Default radius is 160, currently bounded to 16..224; tower demand remains 3 kW.

A completed plank frame now determines axle orientation, fixing placement-yaw
mismatches. Wheel menus distinguish generated output (up to 400 W even unwired)
from delivered watts. Actual Shift-RMB wire placement powers a working cooker in
the input regression. Assembled rims use partial swept collision/selection geometry,
reveal adjacent terrain faces correctly and derive water in their open volume from
neighboring channel water for mesh surfaces, immersion and breath/camera tests.
Original plank identities remain intact; no virtual bucket source or copied fluid
state is saved. Worker halos retain the rim centers/axes. Water preparation handles
rim-only chunks. Removing/rebuilding an axle updates tower transparency too.

Industrial cuboids, thin axle/support/arc faces and the animated wheel now crop
material art at 16 texels per block and split long faces into repeated sections.
Affected household and vase cuboids use matching crops. No new texture generation
was needed. AGENTS.md now explicitly forbids full-tile stretching on partial faces
and keeps construction/setup reference text in the wiki. Wheel/base menus show
only Ready/Not Ready and actual output/delivery or received/required power.

Either Shift key plus RMB with a held block bypasses functional interaction and
places against stations, containers, axle/base, signs, doors and similar targets.
Shift-left-click supports station/chest transfers, accepted machine input/fuel
routing, output extraction, partial-capacity remainders, hotbar/backpack movement,
armor equip/unequip and repeated atomic crafting results. Transfers merge existing
stacks before empty slots, preserve durability/instance identities and leave an
occupied cursor alone. Creative catalog grants keep their existing Shift behavior.
The wiki and Controls screen document these actions; README.md remains untouched.

Verification: final build passed with zero warnings/errors
(bin/industrial-revision-final-build.log). Full CPU aggregate passed 298/298,
confirmed exit 0 (bin/industrial-revision-final-self-test.log). All 12 aggregate
graphics suites passed, exit 0 (bin/industrial-revision-graphics.log), using private
WSL/Xvfb Mesa software rendering. Inspected above/below-water wheel rotation,
flat tower on/off/restored lighting and concise status-menu captures under
bin/headless-graphics-artifacts. Actual left/right Shift placement, paired chest
transfers and axle-to-cooker production are in the collision graphics suite.
Final focused repair tests passed after the last geometry invalidation fix:
disjoint resident islands, +/-1e12 seams, immutable snapshots, retired/restored
chunks, rotor removal/rebuild, material density and atomic transfers
(bin/industrial-revision-final-repair.log). The final milestone CPU check also
passed (bin/industrial-revision-final-focused.log), including battery conservation,
steel, 160-block real light, enclosure/door propagation, overlapping towers,
power changes and registered/streamed saves. Wiki export still validates 348
inventory entries, 304 crafting and 125 electric processing recipes; radius data
now exports 160 (bin/industrial-revision-wiki.log).

The final --menu-update-test passed, exit 0
(bin/industrial-revision-controls.log), including responsive reference menus,
54-slot chests and the existing household/Creative GPU paths. Sustained
--infinite-graphics-test passed, exit 0 (bin/industrial-revision-infinite.log):
625 resident chunks/441 meshes initialized, 1,200 exploration frames stayed at
or below 625 resident chunks, and both flight-cap fixtures had zero loading-paused
frames and exact requested movement. Actual positive/negative Far Lands and 1e12
rendering, F3 coordinates, two checkpoints, Save and Return, reload and GPU disposal
passed. These software-renderer figures are not native-GPU performance claims.
Wiki JSON/radius validation and git diff --check passed. Temporary patch scripts
were removed. No outstanding test failures, publishing or Git commits.


2026-11-30: Wheel water-surface holes and full-range tower gradient
-----------------------------------------------------------------
The reference Content/ContentReferences/2026-11-30_01-13-16_956.png showed two
missing water top faces beneath the wheel's side rim cells. WaterAt previously
returned the original opaque plank for dry assembled rim cells. Those cells sit
above the submerged lower rim and wrongly culled its water surface. Dry assembled
rim cells now report air to water queries; wet cells still derive adjacent channel
water. Raw construction blocks, drops, saves and collision remain unchanged.
The surface regression now requires all three lower-cell top faces, both axes,
cross-chunk and actual negative Infinite streamed meshes plus immutable snapshots.
The graphics fixture now includes a gravel river bed and a higher viewing angle
matching the reported failure; inspected captures show continuous water surfaces.

Tower lighting no longer clamps an oversized intermediate source to level 14 over
most of its reach. Intermediate strength starts at the configured radius and counts
down along normal six-neighbor open paths. A lookup maps remaining distance to
ceil(14 * remaining / radius). At radius 160 this gives level 14 near the lamp,
13 at distance 12, 12 at 23, 7 at 80, 1 at 159 and zero at 160. Each drop occurs
after 11 or 12 blocks. The existing opaque barriers, overlap maximum, packed
gameplay/mesh lighting and asynchronous resident-chunk cache are retained.
The CPU regression checks every distance from 0 through 160, gameplay agreement,
a rescaled radius of 140, enclosure/door propagation, overlap and shutdown.
The wiki and current milestone technical summary document this corrected falloff.

Build passed with zero warnings/errors (bin/industrial-gradient-build.log).
Focused CPU checks passed, exit 0 (bin/industrial-gradient-final-focused.log,
bin/industrial-gradient-final-repair.log). Focused industrial graphics passed,
exit 0 (bin/industrial-gradient-final-gpu.log), including flat/smooth powered,
off and restored lighting, river-wheel rotations from above/below, actual streamed
negative seams and origin restoration. Captures are under
bin/headless-graphics-artifacts/industrial-wheel-water-10-*.png and
industrial-tower-*.png. The graphics run uses private WSL/Xvfb Mesa software
rendering. README, the supplied reference image and installed worlds are untouched.

The full CPU aggregate passed 298/298, exit 0
(bin/industrial-gradient-self-test.log), including the expanded wheel-water and
tower-gradient checks. git diff --check passed. No outstanding failures; no
publishing or Git commits were performed.


2026-11-30: Idle machine power availability versus actual consumption
------------------------------------------------------------------
Generators already produced their normal output while idle; the processing UI
used AllocatedWatts for HAVE, which correctly becomes zero without an active job
but incorrectly suggested there was no usable supply. Machine menus now show
HAVE from ElectricalNetwork.SupplyAt and USING from actual allocated consumption.
Tower bases likewise show usable supply even when an incomplete structure draws
nothing. Existing wheel OUTPUT/DELIVERED and battery FLOW retain their actual
production/delivery/charge semantics.

SupplyAt is a read-only preview through the existing ElectricalAllocation solver,
using cached directed routes and the latest tick's generation, pre-dispatch battery
discharge limits and real machine requests. It substitutes the inspected endpoint's
rated demand, capped at that rating, preserves generation-first/storage-second
allocation and shares with competing loads. Charging yields to work. Pre-charge
energy snapshots prevent a charging battery's freshly received energy from being
counted twice. Queries are cached per consumer/tick and cannot burn fuel, discharge
storage, reserve watts, advance work or rebuild topology. Inactive, disconnected,
retired, switched-off and switch-cap-excluded consumers report zero usable supply.
No save fields or generation behavior changed. The wiki/current milestone summary
explain the distinction and the normal 0.25-second electrical cadence.

Build passed with zero warnings/errors (bin/electrical-supply-build.log).
Focused advanced-processing checks passed, exit 0
(bin/electrical-supply-focused.log): idle/blocked machines, fair brownouts,
independent networks, solar/night/shade, coal, direct wheel supply, charged/empty/
near-empty batteries, charging priority, parallel output loops and non-mutating
repeated reads. Electrical routing/five-device checks and industrial conservation/
incomplete-tower checks passed, exit 0 (bin/electrical-supply-network.log and
bin/electrical-supply-industrial.log). Actual collision/interface graphics passed,
exit 0 (bin/electrical-supply-gpu.log), including empty powered furnaces/kilns/
cookers before input insertion, their working states and responsive menus.
Inspected bin/headless-graphics-artifacts/advanced-idle-ElectricFurnace.png:
HAVE 2.00 KW, USING 0 W, empty input/output inventory. GPU checks use private
WSL/Xvfb Mesa software rendering. README and installed worlds remain untouched.

Full CPU aggregate passed 299/299, exit 0
(bin/electrical-supply-self-test.log), including the new supply-meter regression.
git diff --check passed. No outstanding failures; no publishing or Git commits.


2026-11-30: Variable-speed electric machines and polarized battery banks
----------------------------------------------------------------------
All electric processing machines now require a minimum allocation of 400 W.
Recipe times/saved work remain reference-power seconds: furnace 2 kW, glass kiln
2.5 kW, cooker 400 W. Speed increases linearly to four times reference, with draw
caps of 8 kW, 10 kW and 1.6 kW respectively. No job or blocked output requests
nothing. The existing generation-first/storage-second allocation now returns
unusable sub-400 W shares and re-solves for remaining loads. Household fixtures
retain zero minima and proportional dimming; tower demand remains 3 kW with its
existing 99% arc threshold. HAVE previews the capped maximum; USING remains actual
draw. Machine UI shows MIN 400 W rather than the former rated-power label.

Added mdsm:battery_output_panel, its Metalworking Bench recipe, Creative/inventory/
mining/drops/interface integration and registered facing. Physical batteries now
have exactly one positive face and one opposite negative face, four insulated
faces, and a registered facing defaulting old cells to north-positive. Fronts use
the existing toward-player placement convention. The panel has matching opposite
side leads and top/bottom utility sockets. Valid panels distribute ordinary grid
power and charge from generation; solar still needs an access panel. Existing
all-face battery hookups must be rewired through a panel, with charge retained.

BatteryBanks reduces directed battery edges over the existing cached copper-wire
buses when topology changes. Series adds flow ratings and uses the smallest
capacity; parallel adds capacities and uses the smallest flow rating. Four cells
therefore report 4 kW/8 kWh parallel or 16 kW/2 kWh series, as requested (output
uses kW and storage uses kWh). Mixed reducible series/parallel networks also work;
there is no voltage model. Banks are bounded to 256 physical cells. Shorts,
reversed/open/nonreducible branches, utility devices touching polarity leads,
shared panels and unknown boundary chunks prevent bank operation. Pole buses are
isolated from utility buses and cannot feed primitive wheel networks.

Each valid panel exposes one storage source through the existing allocator.
Bank energy is the sum of actual physical-cell Wh. Transfers distribute a single
conserved transaction across available cells under both bank and cell flow/energy
limits; unequal cells do not strand other available charge. A discharging bank
cannot charge that interval and bank sources cannot charge other banks. Multiple
panels sharing cells are invalid, preventing duplicate discharge. Per-cell Wh and
dirty callbacks remain the existing save representation; bank metadata is derived.
As explicitly selected by the user, rewiring into a smaller-capacity bank preserves
all existing charge, displays it even above capacity, and prevents further charging
until below capacity. Mining still returns an empty cell. No save-version change.

Built-in imagegen generated the six terminal/case/socket faces. Source and prompt
records are Content/Artwork/battery-terminals-source.png and battery-bank-art.md;
Tools/ImportBatteryTerminalTextures.ps1 reproduces nearest-neighbor atlas import.
Allocated reclaimed terrain tiles 121-126 and registered named face aliases. The
remaining nine reclaimed tiles are documented. Pixel comparison against the
pre-import wiki atlas found exactly 1,536 changed pixels and zero outside those
six slots. Existing tile 118 is retained as historical art. Shared block/item/
held/drop face mapping renders exactly one positive and one negative per cube;
no partial-model textures or procedural artwork were introduced. Runtime atlas
asset was already registered in Content.mgcb, so no separate runtime page is needed.

Verification: final build passed with zero warnings/errors
(bin/battery-banks-final-build.log). Full CPU passed 300/300, exit 0
(bin/battery-banks-self-test.log). All 12 aggregate graphics suites passed, exit 0
(bin/battery-banks-full-graphics.log). Focused bank, processing, household and
industrial checks passed: battery-banks-focused.log, bank-machines-focused.log,
bank-household-focused.log and the full aggregate's industrial checks. Coverage
includes minimum/capped speed, 225 W pause and combined generation/storage at
400 W, reused under-threshold shares, both four-cell examples, mixed banks,
reversed/short/shared ownership, exact cell energy conservation, charge-preserving
rewiring, independent banks, meters, facing/UV uniqueness, registered saves and
negative Infinite chunk retirement/reload. Actual bank world/interface captures
at 320/1280 and powered/idle machine inputs passed; inspected bank-ui-False-1280.png,
bank-ui-True-1280.png and bank-False-True.png in bin/headless-graphics-artifacts.
Graphics used private WSL/Xvfb Mesa software rendering. Wiki export and JSON checks
validate the new panel, three 400 W minima and caps, 349 inventory entries,
305 crafting recipes and 125 processing recipes (bin/battery-banks-wiki.log).
Current technical summary and wiki document wiring, operating ranges and retained
excess charge. README and installed worlds were not edited; no commits/publishing.

Sustained --infinite-graphics-test passed, exit 0
(bin/battery-banks-infinite.log): 625 resident chunks/441 meshes initialized;
1,200 moving exploration frames stayed within the 625-chunk resident bound. Both
Creative flight-cap fixtures had zero loading-paused frames and matched movement.
Positive/negative Far Lands and 1e12 rendering, exact F3 coordinates, checkpoints,
Save and Return, menu reload and GPU disposal passed. These are software-renderer
checks, not native-GPU performance claims. Final git diff --check passed. No
outstanding test failures; no publishing or Git commits were performed.


2026-11-30: Sugarcane, dairy, Scottish shortbread, concrete and finished stone
---------------------------------------------------------------------------
Added registered sugarcane plants and separate 2D cane items. Current Infinite
feature generation occasionally decorates grass/sand beside water with 2-3-high
stalks using coordinate hashes and registered palettes, preserving the existing
terrain/feature PRNG and historical generation versions. Plant on grass or sand
beside source/flowing water, or atop supported cane, to a maximum height of three.
Crossed alpha-cutout planes remain full-height so stalk artwork joins vertically.
The existing sparse vegetation deadline queue grows one segment after a random
540-1620 active seconds (1080 seconds/18 minutes on average), equally on both
substrates. Growth pauses outside simulation distance; remaining deadlines use
existing chunk vegetation persistence. Breaking a lower segment, losing soil or
losing water reserves and drops every affected segment atomically. Unknown chunk
neighbors preserve plants; activation performs a palette-filtered support check
and defers unknown foundations. Unsupported-load cleanup includes the base drop.

One cane makes one sugar in either crafting grid. Sugar and butter are Food-tab
crafting ingredients and cannot be eaten alone. Right-clicking a live cow with an
empty bucket produces milk, with atomic inventory-capacity checks for stacked
buckets. Milk heals four health and returns the empty bucket. Electric cooker
selections preserve old indices and append Butter (5) and Scottish Shortbread (6):
one milk bucket -> three butter plus empty bucket in four reference seconds;
one sugar + two butter + three wheat -> one shortbread in eight reference seconds.
Shortbread restores eight health. Both use the existing 400 W reference, minimum
and variable-speed cap. Machine output reservation now checks product/remainder
space together; partial-work restore validates the exact ingredient quantities.

Electric furnaces automatically mix four sand and four gravel into eight concrete
in eight reference seconds at 2 kW. Partial glass work remains glass even if gravel
is inserted; concrete selection/progress survives saving. Concrete has one block,
17 registered color states and explicit inventory aliases. Table-only dye batches
consume matching concrete/dye quantities up to 64. All colors share base tile 127
and the existing terrain tint shader; inventory, held, dropped and mined items
retain tint. Concrete color does not consume the legacy sparse orientation index.

Cobblestone -> stone -> smooth stone now works in all furnace variants, including
electric furnaces. Existing restrictions for other materials remain intact.
Stone and smooth stone have matching slabs/stairs, upper/lower placement, stair
corners and joined slab states which drop two slabs. Existing 3-block patterns
produce six slabs or four stairs, and all partial material faces use cropped UVs.
Creative sorting now uses separate tuple groups so new block item handles cannot
split tools of the same tier. No new tool/armor progression or generic components.

Built-in imagegen artwork is preserved in Content/Artwork/coastal-materials-source.png
and coastal-items-source.png. Prompts and allocation notes: coastal-art.md;
Tools/ImportCoastalTextures.ps1 reproduces nearest-neighbor atlas import. Allocated
terrain tiles 99/127/128 and item tiles 120-124. Pixel comparisons against HEAD
found 644 terrain and 1254 item pixels changed, zero outside those allocations.
Inspected actual coastal-world-True.png, coastal-icons.png and coastal-cooker-6.png
in bin/headless-graphics-artifacts. Complete technical notes are in
Summaries/COASTAL-FOOD-MATERIALS.md. README and installed saves were not edited.

Verification: dotnet build passed with zero warnings/errors
(bin/coastal-final-build.log). Focused CPU passed (coastal-final-focused.log).
Full --self-test passed 301/301, exit 0 (coastal-final-self-test.log). All 13
--graphics-test suites passed, exit 0 (coastal-full-graphics.log), including the
new coastal suite and existing electrical/battery/wheel/tower/input coverage.
Sustained --infinite-graphics-test passed, exit 0 (coastal-infinite-graphics.log):
625 resident chunks/441 meshes initialized; 1200 exploration frames stayed within
625 resident chunks; both Creative flight caps had zero loading-paused frames.
Positive/negative Far Lands, 1e12 rendering, checkpoints, Save and Return, reload
and GPU disposal passed. Graphics used private WSL/Xvfb Mesa software rendering;
these results are not native-GPU performance claims.

Wiki export passed (coastal-final-wiki.log): 254 block records, 376 inventory
entries, 312 crafting patterns, 10 smelting recipes, 128 electric recipes.
JSON checks verified concrete aliases, exact food/concrete quantities and the
returned bucket. JavaScript syntax checks passed for app.js, notes.js and data.js.
The full regression also covers deterministic generation/palette persistence,
negative chunk boundaries, timers, milking/drinking, atomic cooker remainders,
concrete batches and all furnace variants. Final git diff --check passed. No
outstanding test failures; no publishing or Git commits were performed.


2026-11-30: More frequent music and steel support Z-fighting repair
-----------------------------------------------------------------
WorldSoundtrack now waits exactly 300 active gameplay seconds before the first
song and between completed songs, replacing its random 300-900-second silence.
The existing shuffled playlist, end/route fades, pause/focus gates, rain priority
and volume controls remain in use. CPU coverage checks the five-minute deadline
and pause/focus gating; the streamed soundtrack regression now asserts exactly
300 seconds after each completed song.

Steel support corner posts now span Y=1/8 to Y=7/8, meeting the inner surfaces
of the bottom/top plates rather than passing through them. The union's occupied
volume is unchanged. Shared IndustrialContent.Boxes supplies placed, inventory,
held, dropped, collision and targeting geometry, so the repair applies throughout
the existing model paths. Cropped material UVs still use 16 texels per world block.
A mesh regression rejects overlapping, coplanar, same-facing exterior quads and
checks all four posts meet the plates exactly. No depth offset or new artwork.

Verification: final dotnet build passed with zero warnings/errors
(bin/music-support-final-build.log). Full CPU passed 302/302, exit 0
(music-support-self-test.log); focused audio passed 7/7 (music-support-audio.log)
and industrial repair/UV/geometry checks passed (music-support-geometry.log).
The industrial graphics suite passed, including streamed negative-coordinate tower
meshes, moving wheels and live power interruptions
(music-support-industrial-graphics.log). The dedicated --world-soundtrack-test
passed using real DesktopGL streams: all five songs, exact five-minute completion
waits, shuffled ordering, end/route fades, rain cooldown preservation, pause/focus,
independent effects and missing-file handling (music-support-streamed-audio.log).
Graphics/audio runtime checks used the existing private WSL/Xvfb Mesa/null-audio
runner. Missing-test-assets warnings are intentional failure-path fixtures.
Final git diff --check passed. No outstanding failures; no publishing or commits.


2026-11-30: Beef, chicken and mutton food progression
--------------------------------------------------
Added six registered, non-placeable food items: raw beef/steak, raw/cooked chicken,
and raw/cooked mutton. Raw versions restore 2 HP; steak restores 8 HP, cooked
chicken/mutton 6 HP. Raw pork remains 2 HP and cooked pork 8 HP. New meat retains
the existing nonstackable-food convention and uses normal inventory, Creative,
held, dropped, eating and registered persistence paths.

Adult cows, chickens and sheep now independently drop 1-2 of their raw meat in
addition to existing leather/feathers/wool. Sheared sheep still give mutton but no
extra wool; baby animals retain their no-loot behavior. All primary resource,
meat and leash entities are reserved before applying lethal damage, preventing
partial death/loot when drop capacity is full. Pig maximum was already 2 in the
current source; regression verifies the required 1-2 porkchop range.

All three raw meats cook in ordinary furnaces, smokers and electric furnaces.
Metal/clay-only machine restrictions remain intact. Electric cooker selections
7/8/9 append Steak/Cooked Chicken/Cooked Mutton, preserving all earlier indices.
Each consumes one raw meat for one cooked item in two reference seconds at 400 W;
existing speed limits, output blocking and partial-work save/load are reused.

The owner's edited terrain atlas is byte-identical to its task-start snapshot.
All pre-existing item pixels are preserved: exactly 1536 changed pixels, all in
confirmed-empty slots 125-130. Generated source/prompts and reproducible import:
Content/Artwork/meat-items-source.png, meat-art.md, Tools/ImportMeatTextures.ps1.
No new terrain art or atlas pages. Inspected actual coastal-icons.png with all
six foods and updated cooker captures in bin/headless-graphics-artifacts.

Historical single-drop assertions now separately verify resource/meat counts and
saved drops. The owner-edited flower tiles 85/86 triggered old artwork golden
checks; updated raw and premultiplied hashes to the current editable PNG pixels,
retaining exact hash verification and unchanged tile 84. No artwork was reverted.
Wiki notes, cooking tables and exporter now include the new foods and secondary
animal meat drops (382 inventory entries, 13 smelting, 131 electric recipes;
crafting remains 312). Wiki JSON associations and JavaScript syntax checks pass.

Verification: dotnet build passed with zero warnings/errors
(bin/meat-final-build.log). Focused --meat-test passed (meat-focused.log).
Full --self-test passed 303/303, exit 0 (meat-verified-self-test.log), including
resource/meat ranges, sheared/baby rules, lethal-hit capacity reservation, healing,
all cooking routes, partial jobs, registered inventories and negative Infinite
container/drop retirement/reload. Wiki export passed (meat-wiki.log).

The full graphics run passed 12 suites; its season/lead suite initially rejected
the owner's changed flower artwork (meat-full-graphics.log). After updating only
the expected raw/premultiplied hashes, --season-lead-graphics-test passed, exit 0
(meat-season-graphics.log), completing verification of all 13 suite cases. The
focused coastal/food GPU pass also succeeded (meat-graphics.log), including all
six meat icons/held/dropped sprites and cooker selections 7-9. Actual mob-input
kills and saved meat/resource drops passed in the full mob graphics suite.
Graphics used private WSL/Xvfb Mesa software rendering. No unresolved failures.
Final git diff --check passed; README, installed worlds and user-edited sprite
pixels were preserved. No publishing or Git commits were performed.


2026-11-30: About menu wording and inset padding
----------------------------------------------
Replaced About with the author's three supplied paragraphs, including the full
sentence identifying Mark Arnold / Rusty / Roasteroasting as project author.
The supplied HTML space entity is represented as an actual trailing space.
A shared information-screen text rectangle provides eight UI units of padding on
all sides (16 pixels at scale 2). Wrapping, visible-row counts and text origins
use that same rectangle, keeping About and Controls off the inset border at all
supported sizes. Added the missing UI double-quote glyph so the supplied quotes
around golden age render as quotes instead of missing-character question marks.

Updated the existing responsive interface checks to compare complete paragraphs,
including the corrected author sentence, and verify padded row/width bounds and
quotation marks. Final build passed with zero warnings/errors (bin/about-build.log).
--menu-style-test passed, exit 0 (about-menu-test.log), including CPU layout/copy
checks at 320/640/801/1280/2560 widths and DesktopGL menu renders at 320/854/1280.
Inspected the final menu-style-About-1280.png and menu-style-About-320.png in
bin/headless-graphics-artifacts: author sentence and quotes are correct, margins
are clear, and the small layout retains scrolling. Graphics used private WSL/Xvfb
Mesa rendering. git diff --check passed. No commits, publishing or README edits.


2026-11-30: Explicit content manifest and verification-output cleanup
------------------------------------------------------------------
MDSM.csproj now sets EnableMGCBItems=false and explicitly includes only
Content/Content.mgcb as a MonoGameContentReference. The installed MonoGame target's
recursive **/*.mgcb discovery previously found source-content copies inside bin,
causing NETSDK1152 duplicate publish destinations. MSBuild CollectContentReferences
now reports exactly one manifest: D:/MDSM/MDSM/Content/Content.mgcb.

At the owner's explicit request, removed all 80 extra top-level verification build
folders and their root scratch/log/screenshot/archive files, then removed 104
leftover test-fixture directories and 255 scratch captures inside Debug/net9.0.
Every recursive removal was preflighted against the absolute bin path and checked
for reparse points. Normal Debug and Release build outputs, runtime Content and
runtimes were preserved. No installed saves, source artwork, reference images or
project source files were deleted. About 4.4 GiB reclaimed; bin now contains only
Debug and Release, with 839 files totaling 165.27 MiB after the Release build.
Historical verification logs/screenshots referenced by earlier summary entries
were intentionally removed as part of this authorized cleanup; results remain
recorded in this summary. Do not resume accumulating separate verification builds
or persistent scratch logs under bin; reuse normal outputs and clean transient
artifacts after recording their results.

Verification: dotnet msbuild MDSM.csproj -target:CollectContentReferences
-getItem:MonoGameContentReference confirmed the sole real manifest. dotnet build
MDSM.csproj -c Release -r win-x64 --self-contained true passed with zero warnings
and errors. Output was read directly without creating another log. git diff
--check passed. No publishing commands or Git commits were performed.


2026-12-01: Verification artifact housekeeping instructions
---------------------------------------------------------
Added an explicit AGENTS.md section requiring normal Debug/Release output reuse,
justified task-specific temporary verification directories, cleanup on success,
failure and resumed interrupted work, and a final task-artifact check. Results
belong in this summary; retained evidence needs an explicit purpose and location.
The rule also preserves the sole content-manifest registration and requires safe,
task-scoped cleanup that protects user data and real migration backups.
Documentation-only change; reviewed the diff and ran git diff --check. No build,
test artifacts, publishing or commits were created for this instruction update.



2026-12-03: Agent-agnostic instructions and summary references
--------------------------------------------------------------
Generalized remaining Codex/ChatGPT-specific wording in `AGENTS.md` (image
generation tool/skill wording, `Summaries/AGENT-SUMMARY.md` references, and
agent-agnostic Git co-author trailer guidance) and updated stale
`CODEX-SUMMARY.md` references in `Summaries/COASTAL-FOOD-MATERIALS.md`,
`Summaries/INDUSTRIALIZATION-M5.md`, and `Summaries/INFINITE-WORLD-IMPLEMENTATION.md`
to point to `AGENT-SUMMARY.md`. Preserved historical provenance notes and `README.md`.
Documentation-only change; verified with `git diff` and `git diff --check`. No build,
test artifacts, publishing, or commits were created.



2026-12-03: Right-click inventory drag, scaled tooltips and hotbar item label
-----------------------------------------------------------------------------
Added Minecraft-style right-click drag placement in `UI/InventoryScreen.cs`:
holding RMB while carrying a cursor stack places one item per visited eligible
slot across player inventory, crafting grids and container input/storage slots
(`BlockContainer.CanInsert`), visiting each slot at most once per drag and
ending on RMB release, LMB press, drop, tab switch or empty cursor. Empty-cursor
RMB stack splitting does not trigger drag painting, and container/crafting
output and equipment slots keep their single-click behavior.

Scaled inventory hover tooltips (`InventoryLayout.Tooltip` and
`InventoryScreen.Draw`) to match the active inventory UI scale (`_menuScale`),
shrinking only if needed on very narrow viewports, with scaled padding and
viewport clamping.

Added a gameplay-only hotbar selected item name display (`HotbarItemLabel` in
`UI/Hud.cs` and `ClassicHudLayout.SelectedItemLabel` in `UI/ClassicHudLayout.cs`),
reset on world load in `Core/Game1.cs`. Selecting a different hotbar slot or
held item during gameplay shows the item name in white with a pixel shadow
centered above the hotbar (and above hearts, armor, boots indicator and breath
bubbles) at the HUD UI scale for 2.0 seconds (1.5 s solid, 0.5 s fade-out). It
stays hidden while the inventory or menus are open, does not re-trigger on
count/durability changes of the same item, and hides immediately on empty slots.

Verification: `dotnet build --no-restore` passed with zero warnings/errors.
`--self-test` passed 301/303 in-sandbox plus 3/3 `--network-test` outside
sandbox (303/303 total, including new `HotbarItemLabel`, `SelectedItemLabel`,
and `InventoryLayout.Tooltip` CPU checks). Headless WSL/Xvfb Mesa runs of
`--classic-hud-test` and `--interface-graphics-test` both passed (exit 0),
covering real right-click drag across crafting/inventory/incompatible slots,
split-drag isolation, scaled 1280x720 inventory tooltips, and white hotbar item
label rendering/hiding. Inspected `classic-hud-label-1280.png` and
`inventory-tooltip-1280.png`, then removed disposable `bin/headless-graphics-artifacts`.
`git diff --check` passed. No publishing or Git commits were performed.



2026-12-03: Double-click inventory stack collection
---------------------------------------------------
Added Minecraft-style double-left-click stack collection via
`InventoryTransfers.CollectToCursor` (`Inventories/InventoryTransfers.cs`) and
double-click tracking in `UI/InventoryScreen.cs` (using elapsed frame time from
`Core/Game1.cs`, 0.15 s window).

Double-clicking a compatible item slot in inventory, crafting, chest, or machine
interfaces gathers matching compatible stacks into a single cursor stack up to
the item's stack limit (64 for standard blocks/items), leaving any remainder in
place. Partial stacks are pulled before full stacks, and the clicked region
(e.g. chest vs. player inventory) is prioritized first before pulling from other
open interface regions. Non-stackable items, crafting output slots, Shift-clicks,
right-clicks, incompatible swaps, and slow clicks (> 0.15 s) retain normal
behavior.

Verification: `dotnet build --no-restore` passed with zero warnings/errors.
`--self-test` passed 301/303 in-sandbox (same two sandbox-blocked localhost
network checks as before; `InventoryChecks.MouseOperations` passed with chest
priority, partial-first, 64 cap, crafting, and non-stackable coverage).
Headless WSL/Xvfb Mesa `--interface-graphics-test` passed (exit 0), verifying
real double-click collection with 64-cap remainder and slow-click placement.
Removed disposable `bin/headless-graphics-artifacts` and ran `git diff --check`.
No publishing or Git commits were performed.



2026-12-03: Test project separation, parallel runner and declarative content traits
-----------------------------------------------------------------------------------
Extracted the 19k-line `Testing/` suite out of the shipping `MDSM.csproj` binary
into a dedicated `Testing/MDSM.Tests.csproj` console runner referenced alongside
`MDSM.csproj` in a new `MDSM.sln`. `MDSM.csproj` now excludes `Testing/**/*.cs`,
grants `<InternalsVisibleTo Include="MDSM.Tests" />`, and `Program.cs` is reduced
from a 327-line / 101-branch test dispatcher to a 2-line pure game entry point.

Deleted six completely unreferenced retired finite-world benchmark files from
`Testing/`: `CompletionPerformanceChecks.cs`, `CompressionBenchmarks.cs`,
`DungeonFrequencyChecks.cs`, `GameplayPerformanceChecks.cs`,
`PerformanceChecks.cs`, and `WorldExpansionGraphicsChecks.cs`.

Added `Testing/TestRunner.cs` with a lookup table for all active CPU/graphics
switches, `--help`, `--list`, `--fast-test`, and `--filter <pattern>`. Parallelized
`PrototypeChecks.Run()` across CPU cores (`Parallel.For`, up to 8 workers, after
initializing `RuntimeContent`), cutting full 303-check CPU regression time from
~6 minutes to ~115 s (`--fast-test` ~72 s; `--filter` sub-second). Updated
`Tools/RunHeadlessGraphics.sh` (LF-preserved) to launch `MDSM.Tests.dll` from
`Testing/bin/Debug/net9.0`, and updated `AGENTS.md` with the new test commands
and declarative content-trait conventions.

Streamlined game content wiring by adding optional declarative `BlockTraits`
(`MiningProfile`, `SoundMaterial`) to `RuntimeContent.RegisterBlock` and
optional `Category`, `FoodHealing`, and `FoodContainer` fields to
`ItemDefinition` (including legacy food definitions in `Inventories/Items.cs`).
Migrated `MaterialBlocks`, `WoodenTrapdoors`, `IndustrialContent`,
`HouseholdElectrical`, `GlassConstruction`, `CoastalContent`, `StoneMaterials`,
and `MeatContent` to declare their traits at registration time, removing the
chained per-feature ternaries/switches from `Gameplay/MiningRules.cs`,
`Audio/BlockSounds.cs`, `Inventories/CreativeCategories.cs`, and
`Gameplay/ItemUse.cs`.

Verification: `dotnet restore MDSM.sln`, `dotnet build MDSM.sln --no-restore -m:1`,
and `dotnet build Tools/WikiExport/WikiExport.csproj --no-restore -m:1` all passed
with 0 warnings and 0 errors. `--filter "mouse"` passed 4/4 in 0.2 s; `--fast-test`
passed 295/295 in 71.7 s; full `--self-test` passed 301/303 in 114.8 s in-sandbox
plus 3/3 `--network-test` outside sandbox (303/303 total). Headless WSL/Xvfb Mesa
`Tools/RunHeadlessGraphics.sh --classic-hud-test` passed (exit 0) using
`MDSM.Tests.dll`. Removed disposable `bin/headless-graphics-artifacts` and verified
`git diff --check`. No publishing or Git commits were performed.



2026-12-03: Fast CPU tier tuning and split interface/survival GPU suites
------------------------------------------------------------------------
Profiled `--fast-test` per-check timings (added optional `--timings` flag on
`--self-test` and `--fast-test` in `Testing/TestRunner.cs` /
`Testing/PrototypeChecks.cs`) and expanded `IsSlowCheck` to keep heavy
multi-chunk Infinite generation/streaming and large legacy binary save-migration
fixtures in full `--self-test` while keeping 250 fast unit/gameplay/UI/crafting/
lighting/fluid/electrical/mob checks in `--fast-test`.

Untangled `Testing/InterfaceGraphicsChecks.cs` from the seven legacy milestone
GPU suites previously chained inside frame 1 (`ProgressionGraphicsChecks`,
`RefinementGraphicsChecks`, `CompletionGraphicsChecks` including
`HostileModelChecks`/`TorchChecks`/`PlacementUpdateChecks`, and
`GameplayRefinementGraphicsChecks`). `--interface-graphics-test` now runs the
focused UI/crafting/inventory/HUD/screenshot checks alone; those seven suites
now run as their own `--survival-graphics-test` switch and `"survival graphics"`
case in `Testing/GraphicsTestSuite.cs`, preserving 100% of full `--graphics-test`
coverage.

Verification: `dotnet build Testing/MDSM.Tests.csproj --no-restore --no-dependencies -m:1`
passed with 0 warnings/errors. `--fast-test --timings` passed 250/250 in 20.7 s
(down from 76.1 s). Headless WSL/Xvfb Mesa `--interface-graphics-test` passed
(exit 0) in 25.9 s (down from ~210 s), and `--survival-graphics-test` passed
(exit 0) in 160.0 s. Removed disposable `bin/headless-graphics-artifacts` and
verified `git diff --check`. No publishing or Git commits were performed.



2026-12-03: Multiplayer Phase 1 — session architecture, sync, persistence and avatars
-------------------------------------------------------------------------------------
Implemented Phase 1 of LAN / port-forward multiplayer on top of the existing
LiteNetLib 2.1.5 transport layer, while leaving singleplayer launch and saves
untouched unless hosting or joining is explicitly started:

- Persistent player identity (`Core/GameSettings.cs`): added `PlayerId` (GUID)
  and sanitized `PlayerName` (1–24 printable ASCII chars, default `"PLAYER"`)
  to `GameSettings` and `SettingsStore`.
- Wire protocol v2 (`Networking/NetworkProtocol.cs`, `Networking/NetworkEndpoint.cs`,
  `Networking/MultiplayerMessages.cs`): bumped `NetworkProtocol.Version` to 2,
  enabled `InteractionRequest` (opcode `PlayerJoin`), `PlayerInput`, `WorldState`
  (`Snapshot`, `ClockAndWeather`, `PlayerCorrection`), `EntityLifecycle`
  (`PlayerJoined`/`PlayerLeft`), and `EntityState` with strict length, finiteness,
  range, and UTF-8 bounds validation. Chunk/discovery messages remain reserved
  for Phases 2–4.
- Multi-player Infinite chunk residency (`Worlds/Streaming/StreamingChunks.cs`,
  `Worlds/StreamedWorld.cs`, `Persistence/StreamingSession.cs`): added
  `UpdateCenters(ReadOnlySpan<ChunkAddress>)` / `UpdateStreamingCenters(...)`
  so an Infinite listen host keeps chunks resident around both the host and
  connected friends (up to radius 8 per remote player, dynamically expanding
  `World._slots`) while singleplayer retains its exact single-center bound.
- Per-friend persistence and session adapters (`Persistence/RemotePlayerStore.cs`,
  `Networking/MultiplayerHost.cs`, `Networking/MultiplayerClient.cs`):
  - `RemotePlayerStore` atomically saves/loads each friend's position, pose,
    health, inventory, and armor in `<world-dir>/players/<guid>.json` using
    `RuntimeContent` keys without modifying `world.dat`.
  - `MultiplayerHost` manages `RemotePlayerSession`s, validates join/input
    packets (rejecting stale sequences and correcting oversized teleports),
    broadcasts 20 Hz player state + 1 Hz clock/weather/rules, and persists
    friends on disconnect/save/stop.
  - `MultiplayerClient` handles join handshake, smooth remote player
    interpolation (`RemotePlayerVisual`), 20 Hz local input sending, and
    clock/weather/correction reception.
- Remote player rendering & `Game1` hooks (`Rendering/RemotePlayerRenderer.cs`,
  `Core/Game1.cs`, `Gameplay/ViewBobbing.cs`, `Gameplay/ViewModelSwing.cs`):
  renders friends as retro voxel humanoids matching `FirstPersonRenderer`'s arm
  palette with walking/crouching/swinging animation, head pitch, world lighting,
  fog, camera-relative double-precision positioning, and projected `PixelFont`
  nametags. Keeps host world simulation running while menus are open when
  hosting, saves remote players on world save, and cleans up on exit/return.

Verification: `dotnet build MDSM.sln --no-restore -m:1` passed with 0 warnings/
errors. `--fast-test` passed 251/251 in 21.3 s (including `MultiplayerChecks.Offline`:
settings, codecs, `RemotePlayerStore`, and multi-center `StreamingChunks`).
`--network-test` (3/3) and `--multiplayer-test` (2/2, real loopback host + two
clients join, position/held-item sync, teleport correction, disconnect save, and
reconnect resume) passed. Headless WSL/Xvfb Mesa `--multiplayer-graphics-test`
passed (exit 0); inspected `remote-player-avatar.png` confirming voxel avatar
and `FRIEND` nametag rendering, then removed `bin/headless-graphics-artifacts`.
`git diff --check` passed. No publishing or Git commits were performed.



2026-12-03: Multiplayer Phase 2 — chunk streaming and block synchronization
-------------------------------------------------------------------------
Implemented Phase 2 of multiplayer (chunk streaming, remote-backed client worlds,
and authoritative block edit synchronization):

- Wire protocol (`Networking/NetworkProtocol.cs`, `Networking/MultiplayerMessages.cs`,
  `Networking/ChunkTransfer.cs`):
  - Enabled `ChunkRequest` (Ch 0, Subscribe/Unsubscribe) and `ChunkData` (Ch 2,
    sliced Zstd-compressed `RegisteredPaletteCodec` chunk payloads, up to 960 B
    per slice) while keeping `DiscoveryQuery`/`DiscoveryReply` reserved for Phase 4.
  - Added `BlockDeltaPacket` (`WorldStateKind.BlockDelta`, carrying full
    `RegisteredBlockState` keys & properties) and client interaction requests
    `BlockBreak`, `BlockPlace`, and `BlockUse`.
  - Added `ChunkWireCodec` (compress/slice/decompress) and bounded
    `ChunkReassembler` (handles out-of-order and duplicate slices safely).
- Remote-backed client worlds & edit hooks (`Worlds/StreamedWorld.cs`,
  `Worlds/StreamedGameplay.cs`, `Worlds/World.cs`, `Worlds/RegisteredWorldStates.cs`,
  `Rendering/ChunkRegion.cs`, `Rendering/WaterRenderer.cs`,
  `Rendering/WorldRenderer.cs`, `Rendering/StreamedWorldRenderer.cs`):
  - Added `World.OpenRemote(...)`, `ApplyRemoteChunk(...)`,
    `UnloadRemoteChunk(...)`, and `ApplyRemoteBlockState(...)` so joining clients
    render and collide against host-sent chunks via the existing
    `StreamedWorldRenderer` with no local terrain generation or disk saves.
  - Added dynamic slot-capacity resizing in `ChunkRegion`, `WorldRenderer`, and
    `WaterRenderer` so multi-player chunk bubbles never overrun fixed slot arrays.
  - Added `World.BlockStateChanged` fired at the end of `SetBlockCore` and
    `SetBlockState`.
- Host & client chunk/block sync (`Networking/MultiplayerHost.cs`,
  `Networking/MultiplayerClient.cs`):
  - `MultiplayerHost` subscribes to `World.BlockStateChanged` (deduplicated per
    tick), compresses subscribed resident chunks on background workers (cloning
    `PaletteChunk` on owner thread), drips slices on Ch 2 with backpressure,
    broadcasts `BlockDelta` to subscribed peers, and authoritatively validates
    reach (`<= 6.5` blocks), breakability, overlap against all players, and
    block toggles (`Toggle` / `ToggleGlass` / `HouseholdElectrical.ToggleSwitch`).
  - `MultiplayerClient` manages nearest-first chunk subscriptions around the
    player, reassembles streamed chunks into `World.OpenRemote`, applies
    `BlockDelta`s, and exposes `SendBlockBreak`, `SendBlockPlace`, and
    `SendBlockUse`.

Verification: `dotnet build MDSM.sln --no-restore -m:1` passed with 0 warnings/
errors. `--fast-test` passed 251/251 in 21.0 s (including Phase 2 codecs,
out-of-order chunk reassembly, and remote world apply/delta/unload).
`--network-test` (3/3) and `--multiplayer-test` (2/2, real loopback chunk
streaming, host block delta broadcast, client Wooden Trapdoor place/toggle/break,
and out-of-reach rejection) passed. Headless WSL/Xvfb Mesa
`--multiplayer-graphics-test` passed (exit 0); visually inspected
`remote-world-terrain.png` showing `World.OpenRemote` terrain, replicated
cobblestone, and `GUEST` avatar + nametag, then removed
`bin/headless-graphics-artifacts`. `git diff --check` passed. No publishing or
Git commits were performed.



2026-12-03: Multiplayer Phases 3 & 4 — Inventories, Entities, LAN Discovery & Menus
------------------------------------------------------------------------------------
Implemented Phase 3 (host-authoritative inventories, shared containers, entity
replication, combat, and survival sync) and Phase 4 (LAN discovery, Host/Join
menus, and live multiplayer client session integration in `Game1`):

- Phase 3 wire protocol & codecs (`Networking/MultiplayerMessages.cs`,
  `Networking/MultiplayerMessages.Phase3.cs`, `Networking/NetworkProtocol.cs`):
  - Added Ch 0 client requests `InventoryAction` (click, shift-click, double-click,
    craft output, drop cursor/hovered, creative grant/delete, recipe select, open
    crafting, close interface, select hotbar), `ContainerOpen`, `EatItem`,
    `AttackEntity`, `RespawnRequest`, `DropSelected`, and `ProjectileFire`.
  - Added Ch 0 server states `InventorySync` and `ContainerSync` (auto-batched to
    stay within `MaximumPayloadBytes` even with 36 unique durable tools or 54-slot
    large chests, using `RuntimeContent` keys), `ContainerClose`, and `PlayerVitals`.
  - Added world entity replication on `EntityLifecycle` (`MobSpawned`,
    `DropSpawned`, `ProjectileSpawned`, `EntityRemoved`) and Ch 1 `EntityState`
    (`WorldEntityStatePacket`, IDs >= `1_000_000`) with delta filtering.
- Phase 3 host/client authority & UI routing (`Networking/MultiplayerHost.cs`,
  `Networking/MultiplayerHost.Phase3.cs`, `Networking/MultiplayerClient.cs`,
  `UI/InventoryScreen.cs`, `Inventories/InventoryTransfers.cs`, `Inventories/Inventory.cs`,
  `Entities/PassiveMob.cs`, `Entities/PassiveMobPopulation.cs`,
  `Entities/HostilePopulation.cs`, `Entities/DroppedItems.cs`,
  `Entities/Projectiles.cs`, `Worlds/BlockEntities.cs`, `Gameplay/BreathMeter.cs`):
  - Host executes all remote inventory, crafting, and shared container clicks on the
    single authoritative `BlockContainer` and pushes live `ContainerSync` updates to
    all viewing peers (preventing item duplication).
  - Host replicates nearby passive mobs, hostiles, dropped items, and projectiles
    (64-block interest / 72-block despawn hysteresis), handles remote item pickup,
    melee/projectile combat, food healing, environmental/hostile damage, death item
    drops, and respawn requests.
  - `MultiplayerClient` applies replicated entities directly into the remote
    `GameSession` so existing renderers (`PassiveMobRenderer`, `WorldRenderer`,
    `ProjectileRenderer`) and `EntityRaycaster` work without duplication.
  - `InventoryScreen` routes clicks, right-drags, double-clicks, shift-transfers,
    drops, and creative grants through `MultiplayerClient` when playing remotely.
- Phase 4 LAN discovery, menus, and live client loop (`Networking/LanDiscovery.cs`,
  `Networking/NetworkEndpoint.cs`, `Core/GameState.cs`, `UI/MenuController.cs`,
  `UI/MultiplayerMenu.cs`, `Core/Game1.cs`, `Core/Game1.Multiplayer.cs`,
  `Persistence/StreamingSession.cs`, `Persistence/WorldSave.cs`):
  - Enabled `DiscoveryQuery` and `DiscoveryReply` on unconnected UDP.
    `ListenServer` answers `DiscoveryQuery` directly on the hosted UDP port (plus
    an optional `LanDiscoveryResponder` relay on port `26950` when hosting on a
    custom port). `LanDiscoveryScanner` discovers LAN and loopback hosts with
    ephemeral sockets created only while on the Multiplayer screen.
  - Added `LanDiscovery.TryParseAddress`, async IPv4/DNS `ResolveAsync`, and local
    LAN IPv4 detection (`GetLocalLanIpv4`).
  - Added Main Menu → **MULTIPLAYER** (`GameState.Multiplayer`: persistent Player
    Name, Server Address IP/host:port, live LAN Worlds browser, Connect/Join LAN/
    Refresh/Back) and Infinite Pause Menu → **OPEN TO NETWORK**
    (`GameState.HostMultiplayer`: local LAN IPv4 + port forwarding info, UDP port,
    Max Players 2–8, LAN Broadcast toggle, Start/Stop Hosting), plus client Pause/
    Death **DISCONNECT** options without local world saving.
  - Wired `Game1.BeginRemoteWorld`, remote floating-origin reframing, live client
    mining/placing/using/container/combat/eating/dropping/respawn routing, and
    clean disconnect return to the Multiplayer menu.

Verification: `dotnet build MDSM.sln --no-restore -m:1` passed with 0 warnings and
0 errors. `--fast-test` passed 251/251 in 18.6 s. `--network-test` passed 3/3.
`--multiplayer-test` passed 4/4 (Phase 1–4 offline codecs/address parsing,
Phase 1–2 loopback chunk streaming/blocks/reconnect, Phase 3 loopback authoritative
inventories/crafting/shared-chest anti-duplication/mob & drop replication/combat/
pickup/food/death/respawn, and Phase 4 loopback LAN discovery). Headless WSL/Xvfb
Mesa `--menu-style-test`, `--multiplayer-graphics-test`, and
`--interface-graphics-test` all passed (exit 0); visually inspected rendered
`MainMenu`, `Multiplayer`, and `HostMultiplayer` PNGs at 320x240 and 1280x720,
then removed `bin/headless-graphics-artifacts`. `git diff --check` passed. No
publishing or Git commits were performed.



2026-12-03: Multiplayer Polish Pass — Survival Parity, Audio/Visuals & HUD UX
-----------------------------------------------------------------------------
Completed the post-Phase-4 polish pass ahead of manual two-window playtesting:

- Host survival block/tool parity (`Networking/MultiplayerHost.cs`):
  - Upgraded `HandleBlockBreak` to match `MiningController`: detaches containers
    and drops stored items on break, uses `RemoveHarvestedBlock`, handles Fire,
    GlassCutter, Concrete, Wool, Leaves/Shears, and tool wear.
  - Upgraded `HandleBlockPlace` and `HandleBlockUse` to support Torches, Doors,
    Fence Gates, Beds, Hoe tilling, Wheat/Carrot/Potato planting, Flint & Steel
    ignition, Water/Lava/Empty Bucket pouring and scooping, and Vase interactions.
- Client-side mining/bow/audio/particle feel (`Core/Game1.cs`,
  `Core/Game1.Multiplayer.cs`, `Networking/MultiplayerClient.cs`,
  `Entities/PassiveMob.cs`, `Entities/PassiveMobPopulation.cs`,
  `Entities/HostilePopulation.cs`, `Persistence/StreamingSession.cs`):
  - Wired remote mining crack overlay, hit sounds, break/place sounds and block
    break particle bursts, bow charge HUD bar + draw/shoot sounds, chest
    open/close sounds, hurt/death sounds, pickup sounds, and empty-bucket fluid
    raycasting.
  - Added smooth exponential interpolation for replicated passive and hostile mobs
    and zeroed velocity while waiting for the initial remote spawn chunk.
- Multiplayer UX (`Networking/LanDiscovery.cs`, `UI/Hud.cs`,
  `UI/MultiplayerMenu.cs`, `Core/Game1.cs`, `Core/Game1.Multiplayer.cs`):
  - Improved `LanDiscovery.GetLocalLanIpv4()` to prioritize active physical LAN
    interfaces with an IPv4 gateway over virtual/WSL/Hyper-V/Docker adapters.
  - Added double-click-to-join on LAN world rows, player join/leave HUD notices,
    hold-`Tab` multiplayer player list overlay, and an `F3` multiplayer status line.

Verification: `dotnet build MDSM.sln --no-restore -m:1` passed with 0 warnings
and 0 errors. `--fast-test` passed 251/251 (20.8 s), `--network-test` passed
3/3, `--multiplayer-test` passed 4/4 (including non-empty chest break drops,
Torch placement, Hoe tilling, Wheat planting, Bucket pour/scoop, and host join
notices), and headless WSL `--interface-graphics-test` passed (exit 0). Removed
`bin/headless-graphics-artifacts` and verified `git diff --check`.



2026-12-03: Main Menu Singleplayer Consolidation
------------------------------------------------
Consolidated Create New World and Select World under a single **SINGLEPLAYER**
entry on the main menu (`UI/MenuController.cs`, `Core/Game1.cs`):

- Main Menu now displays four buttons: **SINGLEPLAYER**, **MULTIPLAYER**,
  **SETTINGS**, **EXIT**.
- **SINGLEPLAYER** opens `GameState.WorldSelection` with a balanced 3x2 button
  grid: **LOAD WORLD**, **CREATE NEW WORLD**, **RENAME WORLD**, **DELETE WORLD**,
  **OPEN SAVES FOLDER**, **BACK** (including compact 320x240 layout support).
- Clicking **BACK** from `GameState.WorldCreation` now returns to
  `GameState.WorldSelection` instead of exiting straight to `MainMenu`.

Verification: `dotnet build MDSM.sln --no-restore -m:1` (0 warnings/errors),
`--fast-test` (251/251 in 18.7 s), and headless WSL `--menu-style-test` and
`--interface-graphics-test` all passed. Visually inspected rendered `MainMenu`
and `WorldSelection` PNGs at 320x240 and 1280x720, removed
`bin/headless-graphics-artifacts`, and checked `git diff --check`.



2026-12-03: Multiplayer Full Singleplayer Parity Pass
-----------------------------------------------------
Closed the remaining singleplayer-vs-multiplayer gameplay gaps so clients and
hosts share full survival and creative parity:

- Full remote environmental hazards & PvP (`Networking/MultiplayerHost.cs`,
  `Networking/MultiplayerHost.Phase3.cs`, `Gameplay/Player.cs`,
  `Networking/MultiplayerClient.cs`, `Core/Game1.cs`, `Core/Game1.Multiplayer.cs`):
  - Added per-peer `FallTracker` (using `PlayerPoseFlags.Grounded` + host solid
    support checks), underwater `BreathMeter` drowning + bubble HUD sync,
    `BurningStatus` fire damage + sync, `EnvironmentalHazards.CactusSideContact`
    timed damage, 2 dmg/sec Lava + ignition, and void damage.
  - Fixed two real remote-player bugs caught by loopback parity tests:
    `Player.SetRemotePose(...)` updates remote position/crouch without resetting
    `BreathMeter`, and `Player.TickInvulnerability(dt)` decays post-hit
    invulnerability for remote players.
  - Added two-way melee PvP (client→host, client→client, host→client) with reach,
    Creative immunity, armor wear, and attack cooldown, plus right-click quick
    armor equipping (`InventoryActionKind.EquipSelected`).
- Multi-player mob AI, spawning, projectiles & mob interactions
  (`Entities/HostilePopulation.cs`, `Entities/PassiveMobPopulation.cs`,
  `Entities/Leashes.cs`, `Entities/PassiveMob.cs`, `Entities/Projectiles.cs`):
  - `HostilePopulation.Update` targets and spawns around all alive players (host
    + remote peers) and only despawns beyond 128 blocks from every player.
  - `PassiveMobPopulation.Update` simulates mobs within 32 blocks of any player,
    follows any player holding Wheat, and tracks per-player `LeashOwnerPeerId`
    for leads and fence post tying.
  - `Projectiles.Update` checks hostile arrows against all joined remote players.
  - Added `InteractionKind.InteractEntity` so clients can shear sheep, milk cows,
    feed animals for breeding, and leash/unleash mobs.
- Beds/sleep, signs, in-game chat, Creative pick-block, machine stats & falling
  blocks (`Gameplay/BedSleepController.cs`, `Gameplay/ExplorationTools.cs`,
  `Worlds/BuildingBlocks.cs`, `Worlds/FallingBlock.cs`,
  `Worlds/FallingBlockSimulation.cs`, `UI/SignEditor.cs`,
  `UI/InventoryScreen.cs`, `UI/ElectricMachineScreen.cs`,
  `UI/IndustrialScreen.cs`, `UI/Hud.cs`):
  - Multiplayer bed sleep (`BedSleep` / `SleepState`): validates monsters/night,
    tracks sleeping count across all awake players, skips night and wakes
    everyone once all players are in bed for 4 seconds.
  - Sign text sync & editing (`SignSync` / `SignEdit`): sends signs for streamed
    chunks (buffered on client until `ChunkData` arrives so Ch 0 vs Ch 2 ordering
    never drops sign text), replicates live host/client edits, and auto-opens
    `SignEditor` on remote Sign placement.
  - In-game multiplayer chat (`T` key, `ChatMessage` / `ChatBroadcast`) with a
    fading lower-left HUD chat feed (and `/` commands retained on host when
    `AllowCheats` is enabled).
  - Creative middle-click pick-block (`PickBlock`) routed through host.
  - Live electrical/industrial UI stats (`MachineStats`) synced to clients for
    generators, panels, electric machines, batteries, battery panels, axles, and
    towers, plus falling sand/gravel replication (`FallingSpawned`).

Verification: `dotnet build MDSM.sln --no-restore -m:1` (0 warnings/errors),
`--fast-test` (251/251 in 20.3 s), `--network-test` (3/3), `--multiplayer-test`
(5/5 including the end-to-end `FullParityLoopback` test covering every system
above), and headless WSL `--interface-graphics-test` and
`--multiplayer-graphics-test` all passed. Removed `bin/headless-graphics-artifacts`
and verified `git diff --check`.

### Multiplayer client non-loopback bind fix & WAN timeouts (2026-12-04)

- Fixed a bug in `Networking/MultiplayerClient.cs` where the default
  `NetworkOptions` omitted `BindAddress = IPAddress.Any` (`0.0.0.0`) and
  inherited `IPAddress.Loopback` (`127.0.0.1`), preventing clients from
  connecting to any non-loopback IP (both LAN and port-forwarded WAN).
- Exposed `BindAddress` on `NetworkEndpoint` and `MultiplayerClient`, and
  widened LiteNetLib connect/disconnect timers in `Networking/NetworkEndpoint.cs`
  (`DisconnectTimeout = 10000`, `ReconnectDelay = 500`,
  `MaxConnectAttempts = 10`) for WAN latency tolerance.
- Added a regression assertion in `Testing/MultiplayerChecks.cs` verifying
  `new MultiplayerClient().BindAddress.Equals(IPAddress.Any)`.

Verification: `dotnet build MDSM.sln --no-restore -m:1` (0 errors),
`--fast-test` (251/251 in 27.7 s), `--network-test` (3/3), and
`--multiplayer-test` (5/5) all passed.

### Multiplayer playtest fixes, player prism model, commands/ops, bow & fluid sim (2026-12-04)

- **Chat vs command error fix (`Core/Game1.cs`, `UI/CommandBar.cs`)**:
  - `CommandBar.Open()` now clears stale command result banners so earlier slash
    errors never reappear over chat; blank lines and non-`/` multiplayer chat
    messages close cleanly without invoking `_commands.Execute`.
- **2-block colored prism player model, 8-color picker, facing sync & PvP
  (`Core/GameSettings.cs`, `UI/MultiplayerMenu.cs`, `UI/MenuController.cs`,
  `Rendering/CuboidModelBuilder.cs`, `Rendering/RemotePlayerRenderer.cs`,
  `Networking/MultiplayerMessages.cs`, `Networking/MultiplayerHost.cs`,
  `Networking/MultiplayerHost.Phase3.cs`, `Networking/MultiplayerClient.cs`,
  `Gameplay/Player.cs`, `Core/Game1.cs`, `Core/Game1.Multiplayer.cs`)**:
  - Replaced the humanoid avatar with a 2-block-tall colored rectangular prism
    and two black sphere eyes on the front (`-Z`) face, with red hurt tinting.
  - Added 8 selectable player colors (`PlayerColors`) persisted in `settings.json`,
    exposed as clickable swatches on the Multiplayer screen, and synced via
    `PlayerJoinPacket` / `EntityLifecyclePacket`.
  - Fixed mirrored yaw rotation (`Matrix.CreateRotationY(-remote.Yaw)` matching
    `Camera.HorizontalForward`, plus `HorizontalForward` sign in
    `MultiplayerHost.Phase3.cs`).
  - Fixed PvP hit registration: matched combat hitbox to the 2-block prism with
    a `+0.12` border across both interpolated and authoritative target poses,
    suppressed host block mining when aiming at a remote player, used
    double-precision reach checks, and aligned PvP invulnerability (`0.35 s`)
    with `CombatController.AttackCooldown` (`0.4 s`) so consecutive punches
    register 100% reliably.
- **Moonlight Tower lighting sync (`Worlds/BlockLighting.Towers.cs`,
  `Worlds/StreamedWorld.cs`, `Networking/MultiplayerMessages.Phase3.cs`,
  `Networking/MultiplayerHost.cs`, `Networking/MultiplayerClient.cs`)**:
  - Added `WorldStateKind.TowerLights` (`TowerLightsPacket`) to sync active
    Moonlight Tower lamps to joining and connected clients, triggering client
    tower light rebuilds on chunk/block updates.
- **Creative bow infinite arrows & draw-back animation (`Entities/Projectiles.cs`,
  `UI/Hud.cs`, `Rendering/HeldItemPose.cs`, `Rendering/FirstPersonRenderer.cs`,
  `Core/Game1.cs`, `Core/Game1.Multiplayer.cs`)**:
  - Creative mode bows draw and fire with infinite arrows (even with 0 arrows in
    inventory) without consuming arrows or wearing durability in both
    singleplayer and multiplayer.
  - Removed the HUD yellow bow progress bar and replaced it with a held-bow
    pull-back/tilt/tremor animation (`HeldItemPose.BowDraw`).
- **Host focus-loss tick fix (`Core/Game1.cs`)**:
  - When `!IsActive` while hosting or connected as a multiplayer client,
    `UpdateInterfaceWorld` continues ticking simulation at full 120 Hz instead of
    freezing the server when the host tabs out.
- **Minecraft-accurate liquid simulation (`Worlds/FluidSimulation.cs`,
  `Worlds/WorldDetails.cs`, `Core/Game1.cs`, `Testing/BetaFluidChecks.cs`)**:
  - Replaced recursive drop search with an allocation-free iterative BFS
    (`DropSearchDistance = 4` water, `2` lava) that prevents backtracking through
    the origin cell and wakes nearby fluid cells when terrain edits open a
    drop-off.
  - Added water source regeneration over water sources as well as solid blocks,
    downward lava-onto-water Stone formation, Cobblestone hardening for all
    non-source lava including falling lava, stronger-flow overwrite, receding
    early-return (no outward spreading while draining), waterfall dislodging of
    fragile plants/torches, and expanded per-frame fluid budget (`256`).
- **Operators (`/op`, `/deop`), `/tp` player teleports & per-player vs global
  commands (`Gameplay/WorldCommands.cs`, `Persistence/RemotePlayerStore.cs`,
  `Persistence/StreamingSession.cs`, `Input/CommandCompletion.cs`,
  `Networking/MultiplayerHost.cs`, `Networking/MultiplayerHost.Phase3.cs`)**:
  - Added `/op <player>` and `/deop <player>` persisted in `RemotePlayerStore`.
    Non-op `/` commands are intercepted on the host (never leaked to chat) and
    return a private permission error.
  - Added `/tp <player>`, `/tp <source|@a> <target>`, and coordinate forms with
    host `TeleportGraceSeconds` to prevent stale in-flight inputs from
    rubber-banding teleported peers.
  - Made `GameMode` independent per player (`RemotePlayerSession.PlayerSettings`):
    `/gamemode <mode>` defaults to the sender only, `/gamemode <mode> <player>`
    targets one player, and `/gamemode <mode> @a` applies globally; `/give` and
    `/kill` also support named players and `@a`.
- **Remote Creative block breaking (`Core/Game1.Multiplayer.cs`)**:
  - Enforced the global `0.15 s` break cooldown across cells in remote Creative
    mode and guaranteed `RemoteMiningProgress == 0` so no crack sprite appears.
- **Far-apart players / Far Lands separation (`Worlds/Streaming/StreamingChunks.cs`,
  `Worlds/StreamedGameplay.cs`, `Worlds/StreamedWorld.cs`,
  `Audio/SoundEvents.cs`, `Worlds/BlockParticles.cs`, `Entities/PassiveMob.cs`,
  `Entities/DroppedItems.cs`, `Entities/StreamedEntityState.cs`,
  `Entities/Projectiles.cs`, `Entities/HostilePopulation.cs`,
  `Entities/PassiveMobPopulation.cs`, `Entities/Leashes.cs`,
  `Worlds/SupportDrops.cs`, `Networking/MultiplayerHost*.cs`)**:
  - Updated `World.IsSimulated` and `RefreshSimulationWindow` to simulate chunks
    around ALL active player centers (`ChunkLifecycle.Centers`), not just the host.
  - Added zero-allocation `World.TemporaryOrigin(...)` scoping (suppressing
    distant host-local audio/particles) around remote player interactions,
    mob/item/projectile simulation, and chunk entity attachment, plus
    double-precision reach/merge/pickup checks so friends at spawn experience
    full sub-block precision even while the host is in the Far Lands.

Verification: `dotnet build MDSM.sln --no-restore -m:1` (0 errors),
`--fast-test` (251/251 in 20.4 s), `--network-test` (3/3), `--multiplayer-test`
(6/6 including `PlaytestFixesLoopback` covering color sync, prism facing math,
Moonlight Tower lighting sync, ops/non-op rejection, per-player vs global
gamemode, `/tp`, 3x consecutive PvP hits, Creative bow, and Host-at-Far-Lands +
Friend-at-Spawn simulation), `--multiplayer-graphics-test`, `--menu-style-test`,
and `--interface-graphics-test` all passed. Temporary preview PNGs removed and
`git diff --check` verified.


## Minecraft Beta 1.7.3 First-Person Held-Item & Hand Rendering Overhaul

- Replaced MDSM's ad-hoc first-person held-item, block, plant/torch, and empty-arm presentation with Minecraft Beta 1.7.3's `EntityRenderer.renderHand` / `ItemRenderer.renderItemInFirstPerson` / `ItemRenderer.renderItem` / `renderItemIn2D` pipeline:
  - **Unified full-viewport 70° FOV rendering (`Rendering/FirstPersonRenderer.cs`, `Rendering/HeldItemPose.cs`):** Removed the cropped 50° FOV sub-viewport for the empty hand, the negative-scale (`CreateScale(-1, 1, 1)`) reflection hack, `RasterizerState.CullClockwise` inversion, and `HeldItemPose.SpriteFacing` perspective-slope shearing. All held blocks, tools, 2D items, plants/torches, and the empty arm now render across the full viewport at 70° FOV with positive-determinant transforms and standard `RasterizerState.CullCounterClockwise`.
  - **Exact Beta 1.7.3 poses & meshes (`Rendering/HeldItemPose.cs`, `Rendering/HeldSpriteMeshes.cs`, `Rendering/FirstPersonRenderer.cs`):**
    - 3D blocks normalize to unit `1x1x1` geometry centered at the origin and render at Beta's `(0.56, -0.52, -0.72)` anchor, `45° Y`, and `0.4` scale.
    - 2D items (tools, swords, bows, food, materials, portable block sprites) AND flat block sprites (`BlockShape.Cross` and `BlockShape.Torch`: torches, flowers, saplings, tall grass, dead bush, sugar cane) render via `HeldSpriteMeshes` as cached 1/16-thick (`0.0625f`) extruded pixel meshes in `[0..1, 0..1, -0.0625..0]` using Beta's exact `T(-0.9375, -0.0625, 0) * Rz(335°) * Ry(50°) * S(1.5) * T(0, -0.3, 0)` local item transform (sampling from `items*.png` or `terrain*.png` as appropriate).
    - Empty hand uses Beta's exact `ModelBiped.bipedRightArm` (`4x12x4` pixels) and `T(5.6, 0, 0) * Ry(-135°) * Rx(200°) * Rz(120°) * T(-1, 3.6, 3.5)` placement at `(0.64, -0.60, -0.72)` with `45° Y`.
    - Held bow draw animation (`HeldItemPose.BowDraw`) composes cleanly onto the Beta held bow pose.
  - **Equip slide transitions & camera look-lag sway (`Gameplay/FirstPersonHand.cs`, `Persistence/WorldSave.cs`, `Core/Game1.cs`, `Gameplay/ExplorationTools.cs`, `Persistence/StreamingSession.cs`):**
    - Implemented Beta 1.7.3's `equippedProgress` (`8.0/s` slide rate, `-0.6 * (1 - progress)` Y drop, keeping the previous item visible while dipping down and swapping below `0.1` before raising the new item; same-slot count changes do not re-trigger the dip).
    - Implemented Beta 1.7.3's `renderArmPitch` / `renderArmYaw` damped camera look-lag sway (`0.5` damping per 20 Hz tick, `0.1x` lag rotation with yaw wrap-around safety).
  - **Authentic Beta 1.7.3 swing curves (`Gameplay/ViewModelSwing.cs`):**
    - Updated swing duration to Beta's 6 ticks (`0.30s`) with smooth frame interpolation (`InterpolatedProgress`), halfway re-triggering, and distinct Beta item vs. arm trigonometric translation/rotation curves (`-80° X / -20° Z / -20° Y` item chop; `+70° Y / -20° Z` arm punch).
- **Verification:**
  - `dotnet build MDSM.sln --no-restore -m:1`: succeeded (0 warnings, 0 errors).
  - `dotnet Testing\bin\Debug\net9.0\MDSM.Tests.dll --fast-test`: 251/251 passed (including expanded `PresentationChecks.ViewModels` equip/sway/swing tests and `InventoryIconChecks`).
  - Headless WSL (`xvfb-run`, Mesa `llvmpipe`) via `Tools/RunHeadlessGraphics.sh`:
    - `--held-item-test`: PASS (full obtainable registry positive-determinant + 1/16 extrusion checks, 14 visually inspected 1280×720 previews covering arm, blocks, sword/pickaxe/axe, mid-swing sword, bow rest/drawn, torch, sapling, coal, apple, and 5 aspect ratios).
    - `--classic-hud-test`: PASS (Beta HUD + empty hand composite visually verified).
    - `--menu-update-test`: PASS (7/7 sub-suites including portable held sprites and bob/swing/equip composition).
  - Removed disposable headless preview screenshots from `bin/headless-graphics-artifacts/`.


## Snowy Biome Trees & Frosted Leaf Recoloring

- **Snow on trees in snow biomes ([Worlds/Streaming/InfiniteFeatures.cs](../Worlds/Streaming/InfiniteFeatures.cs)):**
  - Updated Infinite `SnowyForest` surface decoration so `BlockType.Snow` is placed on top of exposed tree canopies (`BlockType.Leaves` and `BlockType.WoodLog`) in addition to `BlockType.Grass`. Live snowfall (`Weather.Update`) and Legacy `Climate.SnowCover` already target `World.SurfaceY` (`Blocks.IsSolid`), and `WorldDetails` already clears unsupported snow automatically when a leaf below is broken or decays.
- **Shader-based snowy leaf recoloring without new textures ([Content/Effects/BlockLighting.fx](../Content/Effects/BlockLighting.fx), [Rendering/ChunkMeshBuilder.cs](../Rendering/ChunkMeshBuilder.cs)):**
  - Extended the existing RGB565 UV-packed block tinting in `BlockLighting.fx` so `packed.y >= 32` selects luminance-preserving foliage recoloring (preserving leaf texture contrast and alpha cutout while shifting toward frosted snow-white `Color(216, 236, 244)`), keeping `packed.y < 32` 100% identical for existing multiplicative wool/stained-glass/concrete tints.
  - Updated `ChunkMeshBuilder` to apply the snowy leaf tint for `BlockType.Leaves` located in `Biome.SnowyForest` columns (using absolute `long` world coordinates so Far Lands and multiplayer remote worlds match).
- **Verification:**
  - `dotnet build MDSM.sln --no-restore -m:1`: succeeded (0 warnings, 0 errors; recompiled `BlockLighting.fx`).
  - `dotnet Testing\bin\Debug\net9.0\MDSM.Tests.dll --fast-test`: 251/251 passed (including new `OvernightGameplayChecks.Weather` checks for Infinite `SnowyForest` tree snow, leaf-removal snow clearing, and SnowyForest vs. Temperate leaf tint encoding).
  - Headless WSL (`Tools/RunHeadlessGraphics.sh --overnight-graphics-test`): PASS (visually verified rendered `snowy-tree.png` with snow on canopy and frosted leaf recoloring).
  - Removed disposable preview screenshots in `bin/headless-graphics-artifacts/`.
- **Infinite worker snapshot fix ([Worlds/MeshSnapshot.cs](../Worlds/MeshSnapshot.cs), [Rendering/ChunkMeshBuilder.cs](../Rendering/ChunkMeshBuilder.cs)):**
  - `World.MeshSnapshot(Chunk)` now copies `Climate.VariedGeneration`, `Climate.NoiseBiomes`, and stores `MeshOriginX`/`MeshOriginZ` for the chunk shifted to `(0, 0)` so background-meshed Infinite chunks evaluate the true world biome for snowy leaf recoloring. Added an Infinite `MeshSnapshot` regression check in `Testing/OvernightGameplayChecks.cs` (`--fast-test` 251/251 passed).
- **Crisp white snowy leaf palette ([Content/Effects/BlockLighting.fx](../Content/Effects/BlockLighting.fx), [Rendering/ChunkMeshBuilder.cs](../Rendering/ChunkMeshBuilder.cs)):**
  - Updated `SnowyLeafTint` to `Color(248, 250, 255)` and raised the shader luminance curve/blend (`0.72 + max * 0.42`, `0.94` blend) so snowy biome leaves render bright snow-white instead of grey-blue. Verified visually via headless `--overnight-graphics-test` (`snowy-tree.png`) and cleaned up disposable artifacts.


## Sugarcane Generation Density Tuning

- Reduced shoreline sugarcane density in [Worlds/Streaming/InfiniteFeatures.cs](../Worlds/Streaming/InfiniteFeatures.cs) (`Sugarcane`) from 1-in-12 shoreline blocks everywhere to sparse 12×12 shoreline patches (1-in-6 patch gate combined with 1-in-14 per-column roll, ~1-in-84 overall, ~7× rarer) so sugarcane appears in occasional natural stands instead of lining every bank.
- Verified with `dotnet build MDSM.sln --no-restore -m:1` (0 warnings, 0 errors) and `dotnet Testing\bin\Debug\net9.0\MDSM.Tests.dll --coastal-test` (PASS).


## Desert Vegetation Density Tuning

- Reduced desert cacti and dead bush frequency in [Worlds/Streaming/InfiniteFeatures.cs](../Worlds/Streaming/InfiniteFeatures.cs) (from 1/80 cacti & 1/25 dead bushes to 1/500 cacti & 1/180 dead bushes, ~6–7× rarer) and [Worlds/DesertVegetation.cs](../Worlds/DesertVegetation.cs) (from 1/100 cacti & 1/25 dead bushes to 1/500 cacti & 1/180 dead bushes) so deserts have wide open sand dunes with sparse, natural vegetation.
- Verified with `dotnet build MDSM.sln --no-restore -m:1` (0 warnings, 0 errors) and `dotnet Testing\bin\Debug\net9.0\MDSM.Tests.dll --landscape-update-test` (PASS).


## Desert Flora Variety & Harvestable Prickly Pear

- **New registered desert flora ([Worlds/DesertFloraContent.cs](../Worlds/DesertFloraContent.cs), [ContentModel/RuntimeContent.cs](../ContentModel/RuntimeContent.cs)):**
  - **Brittlebush (`mdsm:brittlebush`, terrain tile 129):** Low silvery-sage desert shrub with golden-yellow blossoms (`BlockShape.Cross`), supported on `Sand`/`Dirt`, drops itself, grinds to Yellow Dye in the Mortar & Pestle.
  - **Desert Marigold (`mdsm:desert_marigold`, terrain tile 130):** Pale-stemmed golden desert wildflower (`BlockShape.Cross`), supported on `Sand`/`Dirt`, drops itself, grinds to Yellow Dye.
  - **Prickly Pear (`mdsm:prickly_pear`, terrain tiles 131 bare / 132 fruiting):** Branching low oval-padded cactus (`BlockShape.Cross`) with registered `fruiting=false|true` block state. Right-clicking a fruiting prickly pear (in singleplayer or multiplayer) harvests 1–2 edible **Prickly Pear Fruits**, resets the plant to bare, and schedules a `VegetationSimulation` regrowth timer (300–600 s, persisted across chunk unload/reload). Breaking or undermining a fruiting prickly pear drops both the plant and 1 fruit; grinds to Green Dye.
  - **Prickly Pear Fruit (`mdsm:prickly_pear_fruit`, item tile 131):** Edible food (`FoodHealing: 3`, stack limit 64, `CreativeCategory.Food`), grinds to Magenta Dye.
- **Artwork & atlas allocation ([Content/Artwork/desert-flora-art.md](../Content/Artwork/desert-flora-art.md), [Content/Artwork/atlas-allocation.md](../Content/Artwork/atlas-allocation.md), [Tools/ImportDesertFloraTextures.ps1](../Tools/ImportDesertFloraTextures.ps1)):**
  - Generated crisp 16×16 pixel-art source sheets via `image-generator`, stored transparent editable PNG sources in `Content/Artwork/`, and imported exact pixels into reclaimed terrain tiles 129–132 (leaving 133–134 vacant) and item tile 131.
- **World generation & integrations ([Worlds/Streaming/InfiniteFeatures.cs](../Worlds/Streaming/InfiniteFeatures.cs), [Worlds/Blocks.cs](../Worlds/Blocks.cs), [Rendering/ChunkMeshBuilder.cs](../Rendering/ChunkMeshBuilder.cs), [Worlds/VegetationSimulation.cs](../Worlds/VegetationSimulation.cs), [Worlds/StreamedGameplay.cs](../Worlds/StreamedGameplay.cs), [Gameplay/SurvivalInteractions.cs](../Gameplay/SurvivalInteractions.cs), [Gameplay/MiningController.cs](../Gameplay/MiningController.cs), [Worlds/SupportDrops.cs](../Worlds/SupportDrops.cs), [Core/Game1.Multiplayer.cs](../Core/Game1.Multiplayer.cs), [Networking/MultiplayerHost.cs](../Networking/MultiplayerHost.cs), [Inventories/IndustrialRecipes.cs](../Inventories/IndustrialRecipes.cs)):**
  - Populated Infinite deserts (`Biome.Desert` on `Sand`) with natural 12×12 patches of Brittlebush (~3.5/chunk) and Desert Marigold (~2.3/chunk), scattered bare/fruiting Prickly Pear (~2.0/chunk, ~55% fruiting), tall Cacti (~0.57/chunk), and Dead Bushes (~1.6/chunk).
- **Verification:**
  - `dotnet build MDSM.sln --no-restore -m:1`: succeeded (0 warnings, 0 errors; compiled updated `terrain.png` and `items.png`).
  - `dotnet Testing\bin\Debug\net9.0\MDSM.Tests.dll --fast-test`: 251/251 passed (including new `LandscapeUpdateChecks.DesertFlora` checks for registration, Creative catalog, sand/dirt substrate, regrowth, right-click fruit harvesting, eating, fruiting break drops, dyes, and Infinite desert generation; plus updated recipe-count assertions 312 -> 316).
  - Headless WSL (`Tools/RunHeadlessGraphics.sh`): `--overnight-graphics-test` and `--held-item-test` both PASS; visually verified `overnight-cacti-bush.png` and `overnight-held-prickly-pear-fruit.png` on desert sand and in-hand/hotbar, then removed disposable artifacts in `bin/headless-graphics-artifacts/`.
- **Rename to Tuna:** Renamed the Prickly Pear Fruit item (`mdsm:prickly_pear_fruit` -> `mdsm:tuna`, display name `"TUNA"`, texture alias `mdsm:item/tuna`, C# symbol `DesertFloraContent.Tuna` / `TunaSprite`) across gameplay, drops, multiplayer, dye recipes, tests, and artwork docs.
- **Wiki update (`Wiki/`):**
  - Built and ran [Tools/WikiExport/Program.cs](../Tools/WikiExport/Program.cs) (`WikiExport.dll .`) to regenerate [Wiki/data.js](../Wiki/data.js) (257 blocks, 386 inventory entries / 212 standalone items, 316 crafting recipes, 13 smelting recipes, 131 electric processing recipes) and sync `Wiki/assets/terrain.png` and `Wiki/assets/items.png` with `Content/`.
  - Added player-facing notes for `Brittlebush`, `DesertMarigold`, `PricklyPear`, and `Tuna` and updated `Sugarcane`, `Leaves`, and `Snow` notes in [Wiki/notes.js](../Wiki/notes.js).
  - Updated [Wiki/world.html](../Wiki/world.html) (desert flora, frosted snowy-forest canopies, sparse sugarcane patches), [Wiki/guide.html](../Wiki/guide.html) (new Desert flora and Multiplayer sections, updated right-click drag/double-click inventory interactions, updated commands table including `/op`, `/deop`, and multiplayer target selectors), [Wiki/index.html](../Wiki/index.html) (updated fallback counts and guide summary), and [Wiki/app.js](../Wiki/app.js) (global search links for desert flora, coastal food, and multiplayer).
  - Verified all `entry.html?block=`/`?item=` links, `#anchor` links, atlas file hashes, and all 4 new desert flora entries and Mortar & Pestle dye recipes.


## Beta 1.7.3 Water/Swimming Physics & Wooden Boats

- **Beta 1.7.3 water & lava swimming overhaul ([Worlds/Water.cs](../Worlds/Water.cs), [Worlds/Lava.cs](../Worlds/Lava.cs), [Gameplay/Player.cs](../Gameplay/Player.cs), [Audio/PlayerAudio.cs](../Audio/PlayerAudio.cs), [Gameplay/ViewBobbing.cs](../Gameplay/ViewBobbing.cs)):**
  - Replaced the custom `_surfaceSwimming` / `_surfaceDiving` sawtooth stroke machine with authentic Beta 1.7.3 fluid physics (`Water.BodyBounds` inset `0.401` Y / `0.001` XZ; `Lava.BodyBounds` inset `0.4` Y / `0.1` XZ).
  - Implemented closed-form continuous exponential integration matching Beta 1.7.3's exact 20 Hz constants: water drag `0.8`/tick (`k = -20 ln 0.8`), horizontal swim speed `2.0` b/s, current drift `1.4` b/s, gravity sink `-2.0` b/s, Space upward swim `+2.0` b/s, and lava drag `0.5`/tick (`0.8` b/s); latched surface crossings to Beta's steady `0.05 s` (20 Hz) tick clock so surface bobbing is smooth and frame-rate-independent across 30/60/120/144/360 Hz (`~0.64 s` period, eyes comfortably above water).
  - Implemented Beta 1.7.3's shoreline ledge auto-hop (`0.3` b/tick = `6.0` b/s when colliding horizontally in water/lava and the `+0.6 Y` offset is clear of solids and liquids).
  - Updated `PlayerAudio` to use Beta body immersion (and suppress swim/footstep sounds while in a boat) and updated `ViewBobbing` to suppress walking bob while seated in a boat.
- **Wooden Boats ([Entities/BoatContent.cs](../Entities/BoatContent.cs), [Entities/Boat.cs](../Entities/Boat.cs), [Entities/BoatCollection.cs](../Entities/BoatCollection.cs), [Rendering/BoatRenderer.cs](../Rendering/BoatRenderer.cs), [ContentModel/RuntimeContent.cs](../ContentModel/RuntimeContent.cs), [Inventories/IndustrialRecipes.cs](../Inventories/IndustrialRecipes.cs)):**
  - Registered `mdsm:wooden_boat` (`"WOODEN BOAT"`, stack limit `1`, `CreativeCategory.Tools`, item atlas tile 132) with its classic 5-plank U-shaped Crafting Table recipe (`316 -> 317` recipes).
  - Generated crisp 16×16 Wooden Boat inventory sprite via `image-generator`, saved transparent source in [Content/Artwork/boat-item-source.png](../Content/Artwork/boat-item-source.png), imported into `Content/Items/items.png` slot 132 via [Tools/ImportBoatTexture.ps1](../Tools/ImportBoatTexture.ps1), and documented in [Content/Artwork/boat-art.md](../Content/Artwork/boat-art.md) and [Content/Artwork/atlas-allocation.md](../Content/Artwork/atlas-allocation.md).
  - Built 3D wooden boat hull renderer (`BoatRenderer`) reusing the existing `WoodenPlanks` tile (tile 7 in `Content/Blocks/terrain.png`) with proportional 16-texel-per-block cropped and subdivided UVs, rocking wobble on damage, block/sky lighting, and underwater fog.
  - Implemented Beta 1.7.3 5-slice buoyancy, water current drift, look-relative WASD steering (`7.0` b/s max water speed with `0.99`/tick glide vs `1.2` b/s / `0.5`/tick land friction), yaw alignment, safe dismount on Left Shift or right-click, punch-to-recover Wooden Boat item, and high-speed solid-wall crash shattering into 3 Wooden Planks + 2 Sticks.
  - Integrated boat placement/boarding/punching/riding into [Gameplay/SurvivalInteractions.cs](../Gameplay/SurvivalInteractions.cs), [Gameplay/CombatController.cs](../Gameplay/CombatController.cs), [Core/Game1.cs](../Core/Game1.cs), Infinite chunk persistence ([Worlds/Streaming/ChunkGameplay.cs](../Worlds/Streaming/ChunkGameplay.cs), [Worlds/StreamedGameplay.cs](../Worlds/StreamedGameplay.cs), [Persistence/WorldSave.cs](../Persistence/WorldSave.cs), [Persistence/StreamingSession.cs](../Persistence/StreamingSession.cs)), and multiplayer replication ([Networking/MultiplayerMessages.cs](../Networking/MultiplayerMessages.cs), [Networking/MultiplayerMessages.Phase3.cs](../Networking/MultiplayerMessages.Phase3.cs), [Networking/MultiplayerHost.cs](../Networking/MultiplayerHost.cs), [Networking/MultiplayerHost.Phase3.cs](../Networking/MultiplayerHost.Phase3.cs), [Networking/MultiplayerClient.cs](../Networking/MultiplayerClient.cs), [Core/Game1.Multiplayer.cs](../Core/Game1.Multiplayer.cs)).
- **Wiki & Verification:**
  - Re-ran `Tools/WikiExport` (`257` blocks, `387` inventory entries, `317` crafting recipes) and updated [Wiki/notes.js](../Wiki/notes.js), [Wiki/guide.html](../Wiki/guide.html), [Wiki/index.html](../Wiki/index.html), and [Wiki/app.js](../Wiki/app.js) with Beta swimming physics and Wooden Boat documentation.
  - Added [Testing/BoatChecks.cs](../Testing/BoatChecks.cs) (`--boat-test`), updated [Testing/WaterChecks.cs](../Testing/WaterChecks.cs), ensured `RuntimeContent` initializes for standalone focused test suites in [Testing/TestRunner.cs](../Testing/TestRunner.cs), and added GPU floating-boat and held-boat checks in [Testing/OvernightGraphicsChecks.cs](../Testing/OvernightGraphicsChecks.cs).
  - Verified: `dotnet build MDSM.sln --no-restore -m:1` (0 warnings, 0 errors), `--swimming-test` PASS, `--fluid-test` PASS, `--audio-test` 7/7 PASS, `--boat-test` PASS, `--fast-test` 252/252 PASS, and headless WSL `Tools/RunHeadlessGraphics.sh --overnight-graphics-test` PASS (visually inspected `overnight-wooden-boat.png` and `overnight-held-boat.png`, then removed disposable `bin/headless-graphics-artifacts/`).
- **Beta 1.7.3 boat handling & seated camera height refinement ([Gameplay/Player.cs](../Gameplay/Player.cs), [Entities/Boat.cs](../Entities/Boat.cs), [Entities/BoatCollection.cs](../Entities/BoatCollection.cs), [Testing/BoatChecks.cs](../Testing/BoatChecks.cs), [Testing/OvernightGraphicsChecks.cs](../Testing/OvernightGraphicsChecks.cs), [Wiki/notes.js](../Wiki/notes.js), [Wiki/guide.html](../Wiki/guide.html)):**
  - Lowered seated boat camera height to exact Beta 1.7.3 `boat.minY + 1.12` (`Player.SeatedEyeHeight = 1.12f` = `1.62 - 0.50`, with `Boat.SeatOffsetY = 0f`), matching `EntityBoat.getMountedYOffset (-0.3) + yOffset (+0.3) + EntityPlayer.getYOffset (1.12)`.
  - Replaced snappy boat steering with exact Beta 1.7.3 `EntityBoat.onUpdate()` molasses handling: rider thrust `1.50` b/s² (`riddenByEntity.motion * 0.2` from airborne `0.02` b/tick), `0.99`/tick water glide (`MaxWaterSpeed = 8.0` b/s), `0.5`/tick ground friction (`~0.11` b/s dry-land crawl), lazy velocity-driven yaw turning (above `0.63` b/s), and gentle empty-boat player pushing; preserved existing boat model and punch/crash breaking behavior.
  - Verified: `dotnet build MDSM.sln --no-restore -m:1` (0 warnings, 0 errors), `--boat-test` PASS, `--fast-test` 252/252 PASS, and headless WSL `--overnight-graphics-test` PASS (visually confirmed lowered seated POV inside the wooden hull in `overnight-boat-seated.png`, then removed disposable artifacts).
- **Beta 1.7.3 boat waterline buoyancy bob ([Entities/Boat.cs](../Entities/Boat.cs), [Testing/BoatChecks.cs](../Testing/BoatChecks.cs)):**
  - Replaced overdamped `6.5` s⁻¹ vertical water damping with Beta 1.7.3's exact `0.95`/tick vertical drag (`1.026` s⁻¹), `0.007`/tick (`2.8` b/s²) submerged rise, and 20 Hz (`0.05 s`) 5-slice buoyancy sampling so boats naturally bob gently on the waterline (matching `EntityBoat.onUpdate()`). Verified with `dotnet build MDSM.sln --no-restore -m:1` (0 warnings, 0 errors), `--boat-test` PASS, and `--fast-test` 252/252 PASS.


## Playtest Fixes: Multiplayer Polish, Gameplay Parity, and Non-Full Block UV Audit

- **Host player color picker ([UI/MultiplayerMenu.cs](../UI/MultiplayerMenu.cs), [UI/MenuController.cs](../UI/MenuController.cs), [Networking/MultiplayerHost.cs](../Networking/MultiplayerHost.cs)):**
  - Added the player color swatch row to the `HostMultiplayer` ("Open to Network") screen with mouse, arrow-key, Space, and Enter selection both before and while hosting.
  - Updated `MultiplayerHost.Update` to broadcast a host `PlayerJoined` update immediately when the host changes color while hosting so connected clients see the new color live.
- **Quoted string command syntax ([Gameplay/WorldCommands.cs](../Gameplay/WorldCommands.cs), [Input/CommandCompletion.cs](../Input/CommandCompletion.cs)):**
  - Added `WorldCommands.TryTokenize` supporting double-quoted tokens (e.g. `/op "wd gaster"`, `/tp "wd gaster" "player two"`, with escaped `\"` / `\\` and clean error reporting on unclosed quotes).
  - Updated `CommandCompletion.Candidates` to be quote-aware so tab-completion counts quoted names as a single argument.
- **Multiplayer remote boat boarding, riding, steering & dismounting ([Networking/MultiplayerMessages.cs](../Networking/MultiplayerMessages.cs), [Networking/MultiplayerClient.cs](../Networking/MultiplayerClient.cs), [Networking/MultiplayerHost.cs](../Networking/MultiplayerHost.cs), [Networking/MultiplayerHost.Phase3.cs](../Networking/MultiplayerHost.Phase3.cs), [Core/Game1.Multiplayer.cs](../Core/Game1.Multiplayer.cs)):**
  - Fixed Creative remote peers permanently having `Player.Flying == true` on the host by initializing `SetFlightEnabled(false)` on join and syncing `SetFlightEnabled((flags & PlayerPoseFlags.Flying) != 0)` on `PlayerInput`.
  - Added backward-compatible trailing `AssignedPeerId` to `WorldSnapshotPacket` -> `MultiplayerClient.ServerPeerId` so clients (especially Client #2+) unambiguously match their server-assigned `RiderPeerId` in `BoatStates` and filter self in `PlayerJoined`.
  - Stopped `HandlePlayerInput` from overwriting seated boat position/fall tracking while `peer.Player.InBoat`, suppressed empty `BoatStates` packet spam when no boats are nearby, broadcast `BoatStates` immediately on mount/dismount/place/hit, and sent `SendCorrection` when a remote rider dismounts.
- **Multiplayer PvP projectiles, I-frames, dead-player hiding & clean hurt flash ([Entities/Projectiles.cs](../Entities/Projectiles.cs), [Gameplay/Player.cs](../Gameplay/Player.cs), [Networking/MultiplayerMessages.cs](../Networking/MultiplayerMessages.cs), [Networking/MultiplayerHost.cs](../Networking/MultiplayerHost.cs), [Networking/MultiplayerHost.Phase3.cs](../Networking/MultiplayerHost.Phase3.cs), [Rendering/RemotePlayerRenderer.cs](../Rendering/RemotePlayerRenderer.cs), [Core/Game1.cs](../Core/Game1.cs), [Core/Game1.Multiplayer.cs](../Core/Game1.Multiplayer.cs)):**
  - Tracked projectile shooter `Owner` on `ArrowState` so player-fired arrows deal damage + knockback + `0.5 s` invulnerability frames (blocking rapid arrow spam) and snowballs apply knockback + single hurt flash + `0.5 s` I-frames to other living non-Creative players (respecting `PvpEnabled` and skipping the shooter). Added brief `KnockbackHoldSeconds` on the host so stale in-flight `PlayerInput` packets do not overwrite server knockback corrections.
  - Added `PlayerPoseFlags.Dead = 1 << 6`; `RemotePlayerRenderer` skips dead player models and nametags, and `FindAimedRemotePlayer` skips dead targets until respawn.
  - Stripped untrusted `Hurt | Dead` bits from incoming `PlayerInput` and preserved host-authoritative `Hurt` and `Dead` flags on `peer.Visual`, eliminating the rapid multi-flash Z-fighting/flicker effect on hit.
- **General gameplay & rendering fixes:**
  - **Minecraft-style wrong-tool block breaking ([Gameplay/MiningRules.cs](../Gameplay/MiningRules.cs)):** Removed the mineral non-pickaxe `-1` block so every block except Bedrock can be broken with bare hands or any tool; wrong tools/under-tier tools mine slowly (`4×` penalty) and drop nothing.
  - **Arrow 33% block-collision drop ([Entities/Projectiles.cs](../Entities/Projectiles.cs)):** Survival player-fired arrows (`Collectible && !Hostile`) now have a `1/3` (`33.3%`) chance to drop a collectible `Items.Arrow` on solid block collision.
  - **Creative `Shift + X` quick-delete ([UI/InventoryScreen.cs](../UI/InventoryScreen.cs), [Core/Game1.cs](../Core/Game1.cs), [Networking/MultiplayerMessages.Phase3.cs](../Networking/MultiplayerMessages.Phase3.cs), [Networking/MultiplayerHost.Phase3.cs](../Networking/MultiplayerHost.Phase3.cs), [UI/MenuInformation.cs](../UI/MenuInformation.cs)):** Added Creative-only `Shift + X` quick-delete (clears cursor stack if non-empty, else clears hovered inventory/hotbar/equipment/container/crafting slot; ignored while search is focused or in Survival; synced in multiplayer via `InventoryActionKind.QuickDelete`).
  - **Uncapped Creative flight altitude ([Gameplay/Player.cs](../Gameplay/Player.cs), [Networking/MultiplayerMessages.cs](../Networking/MultiplayerMessages.cs), [Persistence/InfiniteWorldPersistence.cs](../Persistence/InfiniteWorldPersistence.cs), [Persistence/StreamingSession.cs](../Persistence/StreamingSession.cs), [Gameplay/ExplorationTools.cs](../Gameplay/ExplorationTools.cs), [Gameplay/WorldCommands.cs](../Gameplay/WorldCommands.cs), [Entities/Projectiles.cs](../Entities/Projectiles.cs)):** Removed the `World.Height + 16` upper Y clamp during Creative flight while keeping the `0..127` block build limit intact, and updated network position bounds, Infinite persistence validation, Creative `/tp`, and projectile altitude bounds to support high-altitude flight.
  - **Pick-block passes through water and lava ([Core/Game1.cs](../Core/Game1.cs), [Gameplay/ExplorationTools.cs](../Gameplay/ExplorationTools.cs)):** Changed pick-block raycast to `includeFluids: false` and removed `Water -> WaterBucket` / `Lava -> LavaBucket` conversion so pick-block ignores fluids and picks the solid block behind them within reach.
  - **Non-full block UV audit & fixes ([Rendering/GlassConstructionMeshes.cs](../Rendering/GlassConstructionMeshes.cs), [Rendering/ChunkMeshBuilder.cs](../Rendering/ChunkMeshBuilder.cs), [Rendering/WoolMeshes.cs](../Rendering/WoolMeshes.cs)):** Fixed all stretched full-`16×16` UVs on Wooden Trapdoors, Glass Trapdoors, Glass Doors (including subdividing the 2-block-tall inventory/dropped Glass Door into two `1×1` panels), Glass Railings (and metal clips), Farmland (placed + inventory/dropped `15/16` sides), Snow (inventory/dropped `3/16` sides), and Carpet (dropped/inventory `1/16` sides), mapping every partial and thin face proportionally at 16 texels per world block with crisp frame borders on thin edges.
- **Verification & docs ([Testing/PlaytestFixesChecks.cs](../Testing/PlaytestFixesChecks.cs), [Testing/ProgressionChecks.cs](../Testing/ProgressionChecks.cs), [Testing/ExplorationChecks.cs](../Testing/ExplorationChecks.cs), [Testing/GameplayRefinementChecks.cs](../Testing/GameplayRefinementChecks.cs), [Wiki/guide.html](../Wiki/guide.html)):**
  - `dotnet build MDSM.sln --no-restore -m:1`: succeeded (0 code warnings, 0 errors).
  - `--playtest-fixes-test`: PASS (offline + live 2-client loopback covering all 13 fixes and exhaustive quad UV-density checks).
  - `--multiplayer-test`: 6/6 PASS (all loopback & parity suites).
  - `--fast-test`: 253/253 PASS.
  - Headless WSL (`Tools/RunHeadlessGraphics.sh`): `--door-graphics-test`, `--multiplayer-graphics-test`, and `--menu-style-test` all PASS; removed disposable `bin/headless-graphics-artifacts/`.
- **Arrow damage tune ([Entities/Projectiles.cs](../Entities/Projectiles.cs), [Testing/ProgressionChecks.cs](../Testing/ProgressionChecks.cs)):** Bumped player-fired arrow damage from `1–5` (`1 + round(power * 4)`) to `2–7` (`2 + round(power * 5)`), raising `Projectiles.Validate` max arrow damage to `7` while preserving compatibility with saved `1–5` arrows. Verified with `dotnet build MDSM.sln --no-restore -m:1` and `--survival-test` / `--fast-test`.


## Flint Dust & Gunpowder (Mortar & Pestle)

- **Registered items ([Inventories/PowderContent.cs](../Inventories/PowderContent.cs), [ContentModel/RuntimeContent.cs](../ContentModel/RuntimeContent.cs)):**
  - **Flint Dust (`mdsm:flint_dust`, `"FLINT DUST"`, item atlas slot 133):** Stack limit 64, `CreativeCategory.Ingredients`.
  - **Gunpowder (`mdsm:gunpowder`, `"GUNPOWDER"`, item atlas slot 134):** Stack limit 64, `CreativeCategory.Ingredients`.
- **Mortar & Pestle recipes ([Inventories/IndustrialRecipes.cs](../Inventories/IndustrialRecipes.cs)):**
  - `1 Flint` in Mortar & Pestle (shapeless) → `1 Flint Dust`.
  - `1 Charcoal + 1 Flint Dust` in Mortar & Pestle (shapeless) → `1 Gunpowder` (requires `Items.Charcoal` specifically; rejects `Items.Coal`).
- **Artwork & Wiki ([Content/Artwork/flint-dust-item-source.png](../Content/Artwork/flint-dust-item-source.png), [Content/Artwork/gunpowder-item-source.png](../Content/Artwork/gunpowder-item-source.png), [Content/Artwork/powder-art.md](../Content/Artwork/powder-art.md), [Content/Artwork/atlas-allocation.md](../Content/Artwork/atlas-allocation.md), [Tools/ImportPowderTextures.ps1](../Tools/ImportPowderTextures.ps1), [Wiki/data.js](../Wiki/data.js), [Wiki/notes.js](../Wiki/notes.js)):**
  - Generated 16×16 pixel-art item icons via `image-generator`, stored transparent editable sources in `Content/Artwork/`, imported into `Content/Items/items.png` slots 133–134, and regenerated `Wiki/data.js` & `Wiki/assets/items.png` via `Tools/WikiExport`.
- **Verification:** `dotnet build MDSM.sln --no-restore -m:1` (0 warnings, 0 errors), `--crafting-test` PASS, `--fast-test` 253/253 PASS, and headless WSL `--held-item-test` PASS.
- **Consolidated atlas texture importers ([Tools/ImportAtlasTiles.ps1](../Tools/ImportAtlasTiles.ps1)):** Replaced 17 single-purpose `Tools/Import*.ps1` scripts with one reusable `Tools/ImportAtlasTiles.ps1` supporting single tiles (`-Slots`), consecutive ranges (`-FirstSlot`/`-Count`), multi-cell sheets (`-Columns`/`-Rows`), optional binary alpha cutout (`-AlphaCutout`), and JSON batch manifests (`-Manifest`) using pixel-exact 32bpp `Clone()` and atomic file replacement. Verified 0 pixel diffs across all 65,536 pixels of `Content/Items/items.png` and updated `Content/Artwork/*.md` references.


## TNT Block & 3× Mortar & Pestle Powder Yields

- **Mortar & Pestle recipe yield bump ([Inventories/IndustrialRecipes.cs](../Inventories/IndustrialRecipes.cs)):**
  - `1 Flint` (Mortar & Pestle) → `3 Flint Dust` (was `1`).
  - `1 Charcoal + 1 Flint Dust` (Mortar & Pestle) → `3 Gunpowder` (was `1`; still requires Charcoal specifically).
- **TNT block & Metalworking Bench recipe ([Entities/TntContent.cs](../Entities/TntContent.cs), [ContentModel/RuntimeContent.cs](../ContentModel/RuntimeContent.cs), [Inventories/IndustrialRecipes.cs](../Inventories/IndustrialRecipes.cs)):**
  - Registered `mdsm:tnt` (`"TNT"`, `CreativeCategory.Functional`, stack limit 64, instant hand-mining drop when unprimed).
  - Shaped **Metalworking Bench** recipe (Minecraft X-pattern): `Gravel, Sand, Gravel / Sand, Gunpowder, Sand / Gravel, Sand, Gravel` → `4 TNT` (not craftable at the Crafting Table).
- **Primed TNT entity, mining-focused blast & rendering ([Entities/PrimedTnt.cs](../Entities/PrimedTnt.cs), [Rendering/TntRenderer.cs](../Rendering/TntRenderer.cs), [Gameplay/SurvivalInteractions.cs](../Gameplay/SurvivalInteractions.cs), [Persistence/WorldSave.cs](../Persistence/WorldSave.cs), [Core/Game1.cs](../Core/Game1.cs)):**
  - Right-clicking placed TNT with **Flint and Steel** removes the block, wears Flint and Steel in Survival, and spawns a live `PrimedTnt` entity with a **4.0 second** fuse (with gravity/solid collision, 0.25s white-flash cadence, and pre-detonation swell).
  - Detonation uses Minecraft's 16×16×16 raycast with `power = 4.0f` (same blast radius as Minecraft) but much lower mining-friendly block blast resistances (`Mineral = 0.80`, `Wood = 0.25`, `Earth = 0.15`, `Obsidian = 4.5`), **Bedrock** is indestructible (`PositiveInfinity`), **100% of blown-up blocks drop themselves/their loot** (merged into stacks and preserving container contents), adjacent TNT blocks chain-ignite, and nearby players/mobs/boats take blast damage and knockback.
- **Multiplayer sync ([Networking/MultiplayerMessages.cs](../Networking/MultiplayerMessages.cs), [Networking/MultiplayerMessages.Phase3.cs](../Networking/MultiplayerMessages.Phase3.cs), [Networking/MultiplayerHost.cs](../Networking/MultiplayerHost.cs), [Networking/MultiplayerHost.Phase3.cs](../Networking/MultiplayerHost.Phase3.cs), [Networking/MultiplayerClient.cs](../Networking/MultiplayerClient.cs)):**
  - Added `WorldStateKind.TntStates = 15` (`EncodeTntStates`/`TryDecodeTntStates`), host-side Flint & Steel priming on `HandleBlockPlace`, and client-side `SyncRemote` rendering of live primed TNT.
- **Artwork & Wiki ([Content/Artwork/tnt-side-source.png](../Content/Artwork/tnt-side-source.png), [Content/Artwork/tnt-top-source.png](../Content/Artwork/tnt-top-source.png), [Content/Artwork/tnt-bottom-source.png](../Content/Artwork/tnt-bottom-source.png), [Content/Artwork/tnt-art.md](../Content/Artwork/tnt-art.md), [Content/Artwork/atlas-allocation.md](../Content/Artwork/atlas-allocation.md), [Wiki/data.js](../Wiki/data.js), [Wiki/notes.js](../Wiki/notes.js), [Wiki/guide.html](../Wiki/guide.html)):**
  - Generated 16×16 pixel-art TNT side, top, and bottom textures via `image-generator`, imported into `Content/Blocks/terrain.png` tiles 133, 134, and 146 via `Tools/ImportAtlasTiles.ps1`, regenerated `Wiki/data.js` (`258` blocks, `390` inventory entries, `320` crafting recipes), and updated `Wiki/notes.js` and `Wiki/guide.html`.
- **Verification ([Testing/PlaytestFixesChecks.cs](../Testing/PlaytestFixesChecks.cs), [Testing/CraftingChecks.cs](../Testing/CraftingChecks.cs), [Testing/CompletionChecks.cs](../Testing/CompletionChecks.cs), [Testing/ProgressionChecks.cs](../Testing/ProgressionChecks.cs), [Testing/OvernightChecks.cs](../Testing/OvernightChecks.cs)):**
  - `dotnet build MDSM.sln --no-restore -m:1`: 0 warnings, 0 errors.
  - `--crafting-test`: PASS.
  - `--fast-test`: 253/253 PASS.
  - `--playtest-fixes-test`: PASS (Flint & Steel priming, 4.0s fuse, strong stone carving, Bedrock immunity, 100% cobblestone drops, chain-ignition, `TntStates` codec, plus live 2-client loopback).
  - Headless WSL (`Tools/RunHeadlessGraphics.sh`): `--held-item-test` and `--door-graphics-test` PASS; removed disposable `bin/headless-graphics-artifacts/`.


## Presentation Pacing: VSync, OpenGL Fence Sync, Static Menu Panorama & Menu/Unfocused Safeguards

- **VSync toggle ([Core/GameSettings.cs](../Core/GameSettings.cs), [UI/SettingsLayout.cs](../UI/SettingsLayout.cs), [UI/MenuController.cs](../UI/MenuController.cs), [Core/Game1.cs](../Core/Game1.cs)):**
  - Added persistent `GameSettings.VSync` (defaults to `false` for backward compatibility) with a **VSYNC** checkbox in Settings (row 5, focus 12) that updates `_graphics.SynchronizeWithVerticalRetrace` live via `ApplyPresentationSettings()`.
  - While active in the foreground with `VSync` enabled, `FrameLimiter` yields pacing to OpenGL's swap interval to prevent `Thread.Sleep` overshoot judder.
- **OpenGL 1-frame-in-flight fence pacer & static panorama buffer ([Rendering/GlFramePacer.cs](../Rendering/GlFramePacer.cs), [Rendering/MenuPanorama.cs](../Rendering/MenuPanorama.cs), [Core/Game1.cs](../Core/Game1.cs)):**
  - Added `GlFramePacer` resolving `glFenceSync` / `glClientWaitSync` / `glDeleteSync` through SDL2's `SDL_GL_GetProcAddress` (graceful no-op fallback if unavailable) and waiting on the *previous* frame's fence in `EndDraw()`, allowing full CPU/GPU overlap while capping queued frames to 1 so uncapped `SwapBuffers` cannot flood the OpenGL command queue and starve Windows DWM.
  - Replaced per-frame `DrawUserPrimitives` in `MenuPanorama` with a single static `VertexBuffer` uploaded once at construction.
- **Menu & unfocused frame pacing safeguards ([Core/FrameTiming.cs](../Core/FrameTiming.cs), [Core/Game1.cs](../Core/Game1.cs)):**
  - Added `FrameLimiter.ResolveTargetFps`: when `UncappedFps` is enabled (and `VSync` is off), non-gameplay menus are capped at `120 FPS` (while world loading/meshing and active gameplay stay uncapped), and unfocused windows throttle to `30 FPS` (`60 FPS` when hosting or connected to multiplayer, never exceeding a lower user `FpsCap`).
- **Verification ([Testing/PresentationChecks.cs](../Testing/PresentationChecks.cs), [Testing/InterfaceGraphicsChecks.cs](../Testing/InterfaceGraphicsChecks.cs), [Testing/LightingChecks.cs](../Testing/LightingChecks.cs)):**
  - `dotnet build MDSM.sln --no-restore -m:1`: 0 warnings, 0 errors.
  - `--fast-test`: 253/253 PASS (including VSync persistence/layout and all `FrameLimiter.ResolveTargetFps` states).
  - Headless WSL (`Tools/RunHeadlessGraphics.sh`): `--menu-style-test` PASS (verified 1280×720 Settings layout screenshot) and `--interface-graphics-test` PASS (verified live keyboard VSync toggle, `SynchronizeWithVerticalRetrace`, persistence, and `GlFramePacer.Available`); removed disposable `bin/headless-graphics-artifacts/`.
- **Farmland hydration radius ([Worlds/FarmingSimulation.cs](../Worlds/FarmingSimulation.cs), [Worlds/World.cs](../Worlds/World.cs), [Testing/CompletionChecks.cs](../Testing/CompletionChecks.cs), [Wiki/notes.js](../Wiki/notes.js), [Wiki/guide.html](../Wiki/guide.html)):** Increased horizontal farmland hydration radius (`FarmingSimulation.HydrationRadius`) from `2` to `4` blocks (hydrating a 9×9 area around a water block, ±1 block vertically) while preserving deterministic 2-block pond-shore crop worldgen in `World.GenerateShoreCrops`.


## Bowls, Mashed Potatoes, Potato Knishes & Cooked Mashed Potatoes

- **Registered items ([Inventories/PotatoContent.cs](../Inventories/PotatoContent.cs), [ContentModel/RuntimeContent.cs](../ContentModel/RuntimeContent.cs)):**
  - **Bowl (`mdsm:bowl`, `"BOWL"`, item atlas slot 135):** Stack limit 64, `CreativeCategory.Ingredients`.
  - **Mashed Potatoes (`mdsm:mashed_potatoes`, `"MASHED POTATOES"`, item atlas slot 136):** Stack limit 64, `CreativeCategory.Food`, inedible (`FoodHealing: 0`).
  - **Potato Knish (`mdsm:potato_knish`, `"POTATO KNISH"`, item atlas slot 137):** Stack limit 1, `CreativeCategory.Food`, edible (`FoodHealing: 7`).
  - **Cooked Mashed Potatoes (`mdsm:cooked_mashed_potatoes`, `"COOKED MASHED POTATOES"`, item atlas slot 138):** Stack limit 1, `CreativeCategory.Food`, edible (`FoodHealing: 6`, `FoodContainer: Bowl` — eating returns 1 empty Bowl).
- **Recipes & Electric Cooker UI ([Inventories/IndustrialRecipes.cs](../Inventories/IndustrialRecipes.cs), [Worlds/AdvancedProcessing.cs](../Worlds/AdvancedProcessing.cs), [Worlds/BlockContainer.Electric.cs](../Worlds/BlockContainer.Electric.cs), [UI/ElectricMachineScreen.cs](../UI/ElectricMachineScreen.cs)):**
  - **Crafting Table:** 3×2 bucket-shaped V of wooden planks → **3 Bowls**.
  - **Mortar & Pestle:** `1 Potato` (shapeless) → **1 Mashed Potatoes**.
  - **Electric Cooker (choice 10, `"POTATO KNISH"`):** `1 Mashed Potatoes + 1 Wheat` → **1 Potato Knish** (4 reference seconds at 400 W).
  - **Electric Cooker (choice 11, `"MASHED POTATO BOWL"`):** `1 Mashed Potatoes + 1 Bowl` → **1 Cooked Mashed Potatoes** (3 reference seconds at 400 W; consumes Bowl in cooker, returns empty Bowl when eaten).
- **Artwork & Wiki ([Content/Artwork/potato-dishes-art.md](../Content/Artwork/potato-dishes-art.md), [Content/Artwork/atlas-allocation.md](../Content/Artwork/atlas-allocation.md), [Wiki/data.js](../Wiki/data.js), [Wiki/notes.js](../Wiki/notes.js), [Wiki/guide.html](../Wiki/guide.html)):**
  - Generated 16×16 pixel-art icons via `image-generator`, stored transparent PNG sources in `Content/Artwork/`, imported into `Content/Items/items.png` slots 135–138 via `Tools/ImportAtlasTiles.ps1`, regenerated `Wiki/data.js` (`394` inventory entries, `322` crafting recipes, `133` electric processing recipes), and updated `Wiki/notes.js` and `Wiki/guide.html`.
- **Verification ([Testing/CraftingChecks.cs](../Testing/CraftingChecks.cs), [Testing/CompletionChecks.cs](../Testing/CompletionChecks.cs), [Testing/ProgressionChecks.cs](../Testing/ProgressionChecks.cs)):**
  - `dotnet build MDSM.sln --no-restore -m:1`: 0 warnings, 0 errors.
  - `--crafting-test`: PASS (Bowl 3× recipe, Mortar-only Mashed Potatoes, inedible check, Electric Cooker Potato Knish + 7 HP eat, Electric Cooker Cooked Mashed Potatoes + Bowl consumption + save/restore + 6 HP eat & empty Bowl return).
  - `--advanced-processing-test`: PASS.
  - `--fast-test`: 253/253 PASS.
  - Headless WSL (`Tools/RunHeadlessGraphics.sh`): `--held-item-test` PASS; removed disposable `bin/headless-graphics-artifacts/`.
- **Multiplayer early-development disclaimer ([UI/MultiplayerMenu.cs](../UI/MultiplayerMenu.cs), [UI/MenuController.cs](../UI/MenuController.cs)):** Added `"MULTIPLAYER IS IN EARLY DEVELOPMENT; EXPECT BUGS."` disclaimer banners below the action buttons on both the Multiplayer (join) and Open to Network (host) menus, scaled responsively across compact (`320×240`) and standard (`854×480`, `1280×720`) viewports, and aligned the `OPEN TO NETWORK` title `Y` with its status box at `1280×720`. Verified with `dotnet build MDSM.sln --no-restore -m:1` (0 warnings, 0 errors) and headless WSL `--menu-style-test` PASS.
- **`/weather [clear|rain]` command ([Worlds/Climate.cs](../Worlds/Climate.cs), [Gameplay/WorldCommands.cs](../Gameplay/WorldCommands.cs), [Input/CommandCompletion.cs](../Input/CommandCompletion.cs), [Testing/CommandChecks.cs](../Testing/CommandChecks.cs), [Wiki/guide.html](../Wiki/guide.html)):** Added `Weather.SetClear()` and `Weather.SetRain(WorldPosition)` plus `/weather [clear|rain]` (querying weather with no arguments, clearing active precipitation, or starting 4-minute rain/snow centered on the caller and immediately marking multiplayer peers' weather clock dirty), along with `/help weather`, Tab completion, wiki documentation, and regression tests.


## Minecraft Beta 1.7.3 Fancy Clouds Overhaul

- **Root cause of cloud striping:** The previous `SkyRenderer` greedy-merged cloud cells into irregular long strips (emitting full 6-faced cuboids with internal walls and tiling the Snow block texture), so `BasicEffect`'s per-vertex fog interpolated at wildly different rates across adjacent strips of differing lengths—creating sharp light/dark stripes across cloud undersides.
- **Beta 1.7.3 `RenderGlobal.renderCloudsFancy()` implementation ([Rendering/CloudPattern.cs](../Rendering/CloudPattern.cs), [Rendering/SkyRenderer.cs](../Rendering/SkyRenderer.cs), [Rendering/WorldRenderer.cs](../Rendering/WorldRenderer.cs)):**
  - **Dimensions, altitude & drift:** Uniform `12 × 4 × 12` block cells at `Y = 132.0` drifting westward (`-X`) at `0.6` blocks/second (`0.03` blocks per 20 Hz tick).
  - **Uniform tessellation & neighbor-culled walls:** Each occupied cell emits uniform `12 × 12` top/bottom quads (eliminating per-vertex fog striping) and only exterior side faces where adjacent cells are empty (eliminating internal seams), uploaded to a cached `DynamicVertexBuffer`.
  - **Clean flat Beta 1.7.3 face shading & cloud color:** Removed the tiled Snow grain texture; shaded faces with Beta 1.7.3's exact multipliers (`+Y = 1.0`, `±X = 0.9`, `±Z = 0.8`, `-Y = 0.7`) at `0.8` alpha, tinted by Beta 1.7.3's daylight/rain cloud color curve.
  - **Two-pass translucent depth prepass & smooth fog fade:** Split `SkyRenderer` into `DrawSky` (before terrain) and `DrawClouds` (in `WorldRenderer.DrawWater` after opaque terrain, entities, and water). Pass 0 writes depth-only (`ColorWriteChannels.None`, `DepthStencilState.Default`); Pass 1 blends with premultiplied `BlendState.AlphaBlend` (matching `BasicEffect`'s premultiplied `FogColor * Alpha` output) against `CompareFunction.LessEqual` depth with `FogStart = 72`, `FogEnd = 140` so distant clouds dissolve invisibly into the sky before the 160-block far plane with zero hard cutoff or double-blending.
- **Verification ([Testing/PlacementDropCloudChecks.cs](../Testing/PlacementDropCloudChecks.cs), [Testing/OvernightGraphicsChecks.cs](../Testing/OvernightGraphicsChecks.cs)):**
  - `dotnet build MDSM.sln --no-restore -m:1`: 0 warnings, 0 errors.
  - `--fast-test`: 254/254 PASS.
  - Headless WSL (`Tools/RunHeadlessGraphics.sh`): `--placement-drop-cloud-test` PASS (10,932 cached vertices; visually verified `clouds-connected.png` and `clouds-overhead.png` have zero striping and smooth radial fog) and `--overnight-graphics-test` PASS; removed disposable `bin/headless-graphics-artifacts/`.
