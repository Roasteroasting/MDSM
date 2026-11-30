# Industrialization milestone 5

The Infinite implementation extends ElectricalNetwork, ElectricalAllocation,
BlockContainer, RuntimeContent, registered state palettes, streamed metadata,
page-aware mesh builders and the existing BlockLighting terrain effect. It adds
no parallel electricity graph. Towers now extend the existing block-light system.

## Content and Survival progression

Registered keys are `mdsm:water_wheel_axle`, `mdsm:electrical_battery`,
`mdsm:steel_support`, `mdsm:moonlight_tower_base`, `mdsm:tower_arc_lamp`, and
`mdsm:steel_ingot`. Placement links are explicit and numeric handles remain local.
Five new crafting recipes bring the total to 304; the furnace adds one processing
recipe, 2 iron ingots + 1 coal -> 2 steel ingots in 8 seconds at 2 kW. Existing
smelting recipes and primitive stations remain available. No tools, armor, new
ore, generic components or additional equipment tier were added.

The axle uses ordinary table ingredients (wood, iron, wire). Other construction
recipes use the established Metalworking Bench. Steel supports are useful lattice
building blocks as well as tower construction: five ingots produce four supports.
Steel is required for both the tower base and carbon arc lamp. A primitive wheel
can run an electric furnace at 20% speed, providing a non-circular steel path.

## Water wheels

The player places eight existing plank blocks around an axle in a vertical 3x3
plane. The axle aligns its registered horizontal axis to the completed plank frame.
The assembled
wooden octagonal rim, paddles and spokes animate without chunk remeshing; original
plank identities remain the recoverable construction materials. Collision and
selection use a partial swept wheel profile. Worker snapshots carry reconstructed
rim centers/axes in their local halo. Water beside a wet rim fills its open volume
for surface meshing and immersion without creating bucket sources or overwriting
planks. Dry assembled rim cells report air to water queries so the hidden
construction cubes cannot cull water surfaces directly below them.

Water is sampled beside the bottom row on the wheel's two faces, three tangent
blocks to either side. Stationary source channels require 12 of 14 wet positions;
flowing channels require at least four wet positions and one flowing block. This
supports generated source-block rivers without adding biome-dependent flow flags.
A lone isolated source is insufficient. Rotors that share plank cells are rejected. Wet
complete rotors also turn before wiring. One compatible electric processing machine
may attach using only copper wire (and other wheels). Panels, batteries, switches,
fixtures and advanced generators invalidate this primitive supply. Up to 400 W
is dispatched through the existing allocator. Multiple attached machines stop
wheel delivery rather than choosing a hidden arbitrary winner.

Reverse cell/chunk dependencies invalidate bounded structure/water checks only
on relevant edits, facing changes, publication or retirement. Missing required
chunks suspend operation. Right-click shows Ready/Not Ready, generated watts and delivered watts. Instructions live in the wiki. All persistent materials are ordinary registered cells, not copied
multiblock inventories or opaque save blobs.

## Storage and electrical lifecycle

Batteries are unique resident source/storage endpoints in ElectricalNetwork.
Allocation is three passes through the existing conservation solver:

1. Real generation supplies ordinary consumers.
2. Stored energy supplies residual demand.
3. Only unused real generation charges reachable batteries.

A battery that discharges cannot charge in the same interval, and batteries are
never charging producers. Thus cycles, parallel ports and battery peers cannot
multiply energy. Every battery is debited/credited once using W * seconds / 3600.
Default capacity is 2 kWh, maximum input 2 kW, maximum output 4 kW. These settings,
wheel output, tower demand and radius are centralized in IndustrialBalance.
Right-click shows Wh/kWh, capacity, direction and live watts.

An optional `EnergyWh` field extends existing registered BlockEntityState JSON;
old records default to zero, and historical binary readers/layouts are untouched.
Non-finite, negative and non-battery energy is rejected. Battery mutation invokes
the existing dirty callback. Retirement captures charge, then drops runtime
ownership. Reload reconstructs it once. Mining recovers an empty battery, so
there is no charged-stack copying or simultaneous placed/item ownership.

Electrical topology may traverse resident passive conductors outside ordinary
simulation distance. Ordinary machine consumers retain their simulation-window
rules. Resident complete towers keep their connected sources active, including
solar exposure/access rules, coal fuel and battery discharge; disconnected dormant
sources do not burn fuel for this exception. Fully unloaded structures stop.
No arbitrary chunk pinning or extra terrain generation was added.

## Moonlight tower construction

A base centers a 3x3 footprint. Its four corner cells at base height must be full
solid foundation blocks. Four corner steel legs rise through relative Y=1..12;
a full 3x3 steel platform is at +13; one arc lamp is at center +14. This requires
57 placed steel supports, a base and an arc lamp, plus existing foundation blocks.
Copper wire from an existing output panel supplies the base. Industrial switches
retain directed ports and the five-device limit. Full demand is initially 3 kW;
99% of rated allocation strikes the arc. The base menu shows Ready/Not Ready, usable supply and required watts.

## Ordinary block lighting and performance

The visual-only TowerIllumination/TowerLightCache and shader lookup were removed.
`BlockLighting.Towers.cs` computes six-neighbor block-light propagation, with
opaque barriers and a gradual falloff across the full range. Intermediate strength
counts remaining path distance; stored levels are ceil(14 * remaining / radius),
so a 160-block radius drops one level every 11 or 12 blocks, reaching zero at 160.
Stored levels remain normal packed 0..14. Default radius
is 160 (ten chunks), constrained to 16..224. Distance follows open voxel routes,
so ground coverage is somewhat shorter than horizontal coverage at lamp height.
Light enters openings and goes around corners normally; sealed caves stay dark.
This data also affects spawning, crops, entities, water and all terrain light modes.
Overlaps use maximum strength. No special beacon, heightfield or visual overlay remains.

One asynchronous job uses immutable resident chunk palettes and open-rim metadata.
Pooled per-chunk byte fields and indexed neighboring chunks bound work to resident
terrain, including widely separated resident islands; no allocation spans world
coordinates. The result stores 32 KiB per lit chunk and reuses unchanged pages.
Edits, streaming, power and radius changes cancel/reject obsolete revisions.
Geometry-only changes retain the old field until replacement. Source/power changes
clear old range data immediately and recompute remaining sources. Results dirty
only changed light chunks plus the normal mesh halo; mesh uploads keep their
existing frame budget. Quiet frames perform no lighting flood or structural scan.
Terrain and water meshes share the ordinary packed light copied into worker halos.
Large coordinates use integer chunk addressing and origin-relative geometry.
No forced chunk loading, persistent light payload or parallel save format is added.

## Machine power meters

HAVE is the power a machine could draw at its rated demand while sharing with
currently working loads; USING is its actual allocated consumption. Idle and
output-blocked machines retain their live supply reading without requesting work.
ElectricalNetwork.SupplyAt probes the existing conservation solver using cached
routes and the latest tick's generation, battery discharge limits and real demand.
It preserves generation-first/storage-second dispatch and yields battery charging
to real work. Readings are capped at the caller's rated demand, cached per consumer
per tick, and never consume energy, fuel, ingredients or simulation time. Directed
outputs, switches, device caps and resident ownership still constrain each probe.
Tower bases also show usable supply while incomplete. These readings are derived,
not saved; actual allocation and battery transactions remain demand-driven.

## Material UVs and input

Material cuboids crop at 16 texels per block and subdivide faces longer than one
block. This applies to industrial parts and the animated wheel, along with affected
household cuboids and vase geometry. Art remains in editable atlases. AGENTS.md
explicitly prohibits full-tile stretching on partial material faces.

Either Shift key plus RMB with a held block bypasses functional interaction and
places normally. Shift+left-click uses merge-first station/chest transfers, accepts
only valid input/fuel slots, supports partial/full inventory capacity, equipment,
hotbar/backpack movement and repeated atomic crafting output. It preserves tool
identities/durability and never changes an occupied cursor.

## Verification

Focused CPU: `dotnet run -- --industrial-final-test` (included in --self-test).
Focused GPU: `--industrial-final-graphics-test`, including powered/off/restored
scenes in both lighting modes and real battery/wheel/base interfaces. GPU runs use
Tools/RunHeadlessGraphics.sh with private Xvfb/Mesa, not native-GPU FPS evidence.
The canonical CODEX-SUMMARY records final build/full-suite results and log paths.
Artwork sources, exact prompts and the reproducible importer are documented in
Content/Artwork/industrial-final-art.md. The wiki export includes the steel
processing recipe and configurable electrical defaults.
