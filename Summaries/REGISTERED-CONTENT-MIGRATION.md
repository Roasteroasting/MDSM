# Registered content transition

Status: **partial implementation; not a completed content-limit migration**.
No registered world-save writer or automatic conversion has been enabled.

## Identity and lifetime

`ContentModel/ContentKey.cs` validates lowercase namespaced persistent names.
`ContentRegistry<T>` separates these names from dense, signed 32-bit runtime
handles. Builders reject duplicate names and freeze before publication. Keys are
sorted ordinally, so registration order does not affect handles for the same key
set. The key fingerprint identifies that set; it is not a complete compatibility
hash of gameplay definitions or state schemas. Future protocol negotiation must
include schema/definition versions and exchange explicit mappings. No networking
behavior is added here.

Blocks and items have independent registries. `LegacyContentNames.cs` is a frozen
translation manifest for current identities, including unnamed numeric glass
variants. Do not regenerate persistent names from display strings. The existing
numeric gameplay IDs remain in service during this transition; the new runtime
handles must not be cast to legacy IDs.

`RegisteredBlockState` provides canonical immutable properties, independent of
their insertion order. `BuiltInContent.Migrate` translates legacy wool color,
stained glass color, axes, facing, slab/stair half, door/gate hinge, open state and
torch/sign support into named properties. This translation is not yet the live
world-state store. Existing structures and machine data remain authoritative.
Inventories, burning deadlines, production progress, allocated electricity and
sign text belong to dynamic block entities, not the static state palette.

## Storage implemented

Resident chunks now contain eight `PaletteSection`s, each 16x16x16. World height,
chunk coordinates, generation algorithms and streaming radii are unchanged.
Sections store dense local indices in 64-bit words, without crossing word
boundaries. Uniform sections require no cell words. Index width grows as needed;
state handles are 32-bit integers. Compaction removes stale entries and bounds
palette growth during repeated edits. Snapshots clone section words and palette
tables. The owner world and streaming coordinator share one `PaletteChunk`.

Generation still emits existing bytes; bulk import builds each section palette
before allocating its cell words. Lighting reads cells directly; mesh snapshots
clone palette storage without expanding it to bytes. Electrical publication
rejects ordinary chunks by palette contents. A stale palette entry can cause an
extra publication scan but cannot create an electrical block.

Legacy readers/tests have a read-only byte view. It rejects handles above 255
using checked conversion. Its weakly held cache is invalidated by mutation; it
does not permanently retain a second raw chunk array. Streaming save captures
produce independent byte arrays, preserving worker ownership. This transitional
adapter is not a registered save representation.

## State section schema implemented

`RegisteredPaletteCodec` schema 1 writes a section-local palette of namespaced
block names and sorted property pairs, followed by packed local cell indices.
Names and properties survive decoding without resolving installed definitions.
The consumer supplies the interning/unknown-content policy; runtime handles are
never serialized. Lengths, property counts, index width/range and padding are
validated. Existing checksummed/compressed save containers must wrap this codec
when the registered world writer is implemented. The section codec itself does
not provide checksums or a full world format.

## Texture work implemented and remaining

`AtlasLayout` resolves named references to page-specific pixel rectangles and
texel-center UVs, with independent width/height per page. Multiple names may
reference identical pixels without copying artwork. This layout is not yet
connected to terrain/item effects or all inventory rendering paths. Existing
terrain/items PNGs and their pixel contents are unchanged.

Inventory model icons are integrated with dense item-to-slot lookup and lazily
allocated 512x512 render-target pages, 256 icons per page. Item IDs no longer
index fixed 512-entry arrays. UI drawing selects each model's page and rectangle.
Pages are disposed with the icon atlas. This removes the icon cache ceiling;
the legacy item registry still constrains actual obtainable item registration.

## Required world migration sequence (not yet implemented)

1. Finish replacing byte/ushort gameplay identities, arithmetic ranges, numeric
   item/block coupling, fixed definition arrays and atlas tile arithmetic with
   registered definitions and explicit links. Keep legacy translation readers.
2. Make registered static states authoritative for world reads, edits, collision,
   meshing and shape connections. Restore dynamic entities separately. Validate
   declared property domains; preserve unknown states without treating them as air.
3. Introduce a new finite container version, Infinite manifest version, chunk
   snapshot schema and entity/item schemas. All persisted identities use names
   or bounded per-file mappings; section cells use local indices. No runtime
   handle may be written as a legacy byte/ushort. Include item inventories,
   equipment, drops, active falling blocks and all nested machine/entity fields.
4. Convert exclusively in a new sibling directory. Reject conversion of an active
   world. Copy/checksum the original manifest and every region/entity record,
   translate in the copy, and keep an incomplete marker until verification ends.
   Load the converted copy with the normal reader, check every record and compare
   canonical blocks/states/items/entities/timers, not file bytes or runtime IDs.
5. Activation must preserve the original directory under a durable backup name
   and use an atomic, recoverable switch/journal. A crash, unknown required schema,
   failed verification or disk-full error must leave the original loadable.
   Loading a world alone must not rewrite it. Conversion must be resumable or
   safely restartable from the untouched original.
6. Exercise both existing save copies and synthetic content beyond 255 blocks,
   65,535 items and one texture page through the actual game/save/render paths.
   Compare retained memory and real rendering/streaming timings with a baseline.

The current code does not satisfy steps 1–6. In particular, gameplay `BlockType`
is still byte-based, `ItemId` is still ushort-based, wool still uses legacy
structure metadata at runtime, the finite writer remains version 15 and Infinite
snapshots remain schema 2. The new section codec must not be mistaken for an
activated world migration. No installed world has been converted in place.
