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
