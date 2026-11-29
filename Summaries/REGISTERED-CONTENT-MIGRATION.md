# Registered content and save migration

The registered-content overhaul is integrated. Current finite saves use container
version **16**; Infinite manifests use version **2**, chunk snapshots use schema
**3**, and streamed gameplay records use version **2**. Historical readers remain
available. Block/item artwork has not been regenerated or changed.

## Registries and runtime identities

`ContentModel/RuntimeContent.cs` is the authoritative block/item registry. BlockType
and ItemId now carry signed 32-bit handles. The named built-in constants remain
compatibility aliases, so existing gameplay rules and deterministic terrain keep
working. New content is registered by ContentKey, independently of those aliases.
An item has its own identity and an explicit optional placement link; no numeric
relationship between new block and item handles is assumed. Blocks without item
registrations do not invent drops or Creative entries.

`LegacyContentNames.cs` freezes historical names. `BuiltInContent` translates old
states and exposes historical registry snapshots; it is not the live extension
registry. Never derive persistent names from display labels. Runtime handles are
process-local and may differ with registration order. Saves store names; future
networking must exchange name/schema mappings. No multiplayer services or gameplay
were added. The generic immutable ContentRegistry builder remains available for
publishing sorted mappings; its key fingerprint is not a complete gameplay
compatibility hash.

Register content before loading graphics content or starting world workers:

```csharp
var block = RuntimeContent.RegisterBlock(new("mdsm:example_machine"),
    new("EXAMPLE MACHINE", true, true, BlockShape.Cube, sideTexture));
var item = RuntimeContent.RegisterItem(new("mdsm:example_machine"),
    new("EXAMPLE MACHINE"), placement: block);
```

This illustrates the API only; no example/placeholder content is installed.
Crafting, inventory, Creative categorization, drops, placement, picking and model
rendering consume the existing Items/Blocks facades backed by these registrations.
Existing enum ranges classify built-in gameplay families; they are not capacities
for new registrations.

## Static states versus dynamic entities

BlockStates interns immutable RegisteredBlockState records. State identities are
canonical names plus sorted property pairs. Optional BlockStateSchema declarations
validate value domains and add defaults without enumerating the Cartesian product.
Unknown properties are retained for forward compatibility. Chunk cells contain
state handles, and GetBlock projects a state's registered block/material type.
World.BlockState and World.SetBlockState expose static state access.

Color is a separate property from orientation. Glass colors, log axes, slab/stair
halves, facing, hinges, open states and support directions are represented as
named properties. The old geometry-facing fields are cached projections used by
existing collision/meshing code. StructureStateMap is a sparse compatibility view
whose values live in chunk palettes, not a second authoritative dictionary. Its
legacy export view alone projects wool color back into the old field when writing
historical test payloads. World.Structure returns actual geometry orientation;
World.WoolColor reads color directly. Transitional geometry scopes retain the
previous state during nested block-change callbacks, including lava reactions.

Inventories, furnace fuel, processing progress, recipes, sign text and electrical
allocation remain dynamic block-entity/simulation data. They are not static state
properties. Unknown block/item names survive round trips. Missing blocks remain
named solid cells with a recognizable existing fallback texture, without an
obtainable placeholder item. Unknown containers and extension JSON fields are
retained; unknown equipment keeps durability and instance identities, including
armor slots, while its unavailable behavior remains inactive.

## Palette storage and streaming

Each existing 16x128x16 chunk has eight 16-cubed palette sections. Cell indices
are bit-packed into 64-bit words without straddling words. Uniform sections need
no cell words. Local palettes widen and compact independently of global content
counts. Owner chunks and the streaming coordinator share the same storage;
worker snapshots clone it. Lighting and meshing read state handles directly.
Paired-grass validation also reads registered cells, so high-ID blocks may share
chunks with vegetation. No per-frame whole-world scans were introduced.

The original Beta generator still emits its historical byte aliases internally
to preserve exact generation. IChunkGenerator and WorldGeneratorRegistry provide
named generator factories that may return registered palette snapshots directly.
Generator key/version and dimension identity are persisted separately; a missing
generator is rejected rather than silently substituting different terrain.
World dimensions, chunk dimensions, radii and existing Far Lands math are unchanged.

Byte views and binary writers remain only for genuine historical compatibility
fixtures/readers. Their narrowing conversions are checked; current saves do not
use them. Old chunk schemas reject bytes outside their historical definition set,
even when new runtime content has handles with those numbers.

## Named texture pages and rendering

TextureRegistries contains independent terrain/item registries. A texture name
resolves to a runtime handle, source PNG page and pixel rectangle. Aliases reuse
handles/pixels. Existing names have per-face and per-item aliases, e.g.
mdsm:block/copper_block/side and mdsm:item/copper_wire. Existing numeric tile
constants describe the historical sheet layout, not registration limits.

```csharp
int page = TextureRegistries.Terrain.AddPage(new("mdsm:industrial_art"),
    "Blocks/terrain-industrial", 512, 256);
int sideTexture = TextureRegistries.Terrain.Register(
    new("mdsm:block/example_machine/side"), page, new Rectangle(0, 0, 16, 16));
```

PNG pages remain editable artwork, built through Content.mgcb. Actual dimensions
are read at load and validated against registered regions. The original PNGs may
be enlarged while keeping existing pixels in place; additional pages avoid a
single GPU texture-size ceiling. TextureAtlas.Source/Uv resolve extended handles;
item, cropped, wool and seasonal paths use actual dimensions. UI/font layout
constants are separate.

Chunk meshes retain a parallel integer page stream during CPU construction. Page
IDs are never packed into floating-point UVs, preserving pixel-center precision.
Prepared opaque geometry is grouped by page in one vertex buffer; drawing changes
texture bindings per batch. Inventory models use dense icon slots and additional
512x512 render-target pages. Held models, extruded sprites, drops and particles
select their source pages as well. ContentManager shares repeated PNG uploads;
no artwork is synthesized or unnecessarily duplicated.

## Current persistence formats

Finite v16 retains the bounded metadata header shape, followed by container schema
2 options and a metadata checksum. Records have the existing 56-byte checksummed
header, stored or Zstandard payloads and explicit ordering: player/environment,
one registered chunk at a time, then end. A whole-file SHA-256 rejects truncation,
corruption and trailing bytes. Decoded records have a 16 MiB allocation budget;
this is validation, not a content-type count. Reads also work with nonseekable
streams. The v10-v15 compressed writers are retained for genuine legacy fixtures.

Chunk schema 3 records names/properties through RegisteredPaletteCodec for each
section. Local palette indices are packed; runtime handles are never serialized.
Streamed JSON writes block/item names, including nested stacks, work items, drops
and active falling blocks. Readers accept legacy numeric and object-shaped item
encodings. Infinite manifests are checksummed and retain the existing prepared
checkpoint transaction/recovery mechanism. Region payload buffers grow on demand
up to a 16 MiB decoded safety budget. No networking serialization was enabled.

## Recoverable conversion

WorldSaveManager checks legacy formats before opening an old world or replacing
an old save. A registered world loads normally. Opening a legacy world performs
conversion before starting its streamed workers:

1. Copy the complete source directory into a unique sibling named
   `<world-id>.migration-<token>`. Links are rejected; source files are fingerprinted.
2. Recover pending checkpoints in the copy, translate every stored region record
   (including unloaded chunks) and all player/entity metadata. Work one chunk at
   a time. Reopen each written record and compare its canonical representation.
   Compact converted region copies so both indexes contain registered records.
3. Reopen/verify the converted world. Finite conversion compares canonical
   registered serialization fingerprints. Recheck original file fingerprints.
4. Durably write `<world-id>.migration.json` only after verification succeeds.
   Rename the original to `<world-id>.pre-registry-<token>`, then move the verified
   copy into the original world path. The original backup is retained indefinitely.
5. If switching fails, restore the original directory. If interrupted between
   renames, world selection/Load replays the ready journal. Invalid/incomplete
   conversion never replaces the original; leftover stages are available for
   inspection and ignored by normal world listing.

Active-world conversion is rejected. Existing worlds are not regenerated. The
backup is a complete original directory, not just world.dat; restore it only with
the game closed. Do not delete backups automatically. This development task tests
copies under ignored bin, not the installed originals.

## Verification and profiling

Use --registered-overhaul-test for actual high-ID placement, state properties,
finite/Infinite persistence, chunk seams and retirement, unknown data and migration
failure/recovery tests. It registers synthetic content only in that test process.
--registered-order-test reads its artifact in a separate process with different
handle assignments. --registered-overhaul-graphics-test exercises multiple pages,
wide IDs, dense icon pagination, held items and drops. The complete --self-test and
--graphics-test suites remain required for changes to shared systems.

Matched Release/Mesa profiling against the prior palette-groundwork checkout used
49 loaded Infinite chunks, 9 rendered chunks, 960x540, 60 warmup and 240 measured
frames. Both drew 97,410 vertices and used 2,433,024 geometry-buffer bytes. Median
frame time was 5.052 ms before and 4.490 ms after; p95 was 5.779/5.139 ms. Managed
heap samples were 27,462,864/28,110,944 bytes. This is a sample, not a universal FPS
guarantee; the baseline already included palette storage. Logs are in ignored
bin/registered-matched-before.log and bin/registered-matched-after.log.
