# Registered world formats

Current writers use finite container **v16**, Infinite manifest **v2**, chunk
snapshot **schema 3**, and gameplay JSON **v2**. Historical v1-v15 finite worlds,
Infinite manifest v1 and chunk schemas 1/2 remain readable. The owner-facing
recovery workflow and registration APIs are documented in
[REGISTERED-CONTENT-MIGRATION.md](../Summaries/REGISTERED-CONTENT-MIGRATION.md).

## Finite v16 metadata

Integers/floats are little-endian. The metadata header retains the historical
shape so listing remains bounded and independent of bulk decompression:

- UInt32 magic 0x4d53444d; Int32 version 16.
- Int32 width, height, depth, seed, UTF-8 name byte count; name bytes.
- Float32 player X/Y/Z, yaw/pitch; Int32 logical cell count.
- Four Int32 options: container schema 2, chunks per record 1, maximum decoded
  record bytes 16,777,216, default codec 2 (Zstandard).
- SHA-256 of the header and options.

Dimensions and legacy world-size identities remain unchanged. Metadata readers
validate dimensions, pose, names, options and checksum before allocating world
data. This is not a byte-per-cell payload; cell count describes logical volume.

## Checksummed records

Each record starts with the existing 56-byte header:

| Offset | Type | Meaning |
| --- | --- | --- |
| 0 | UInt32 | Tag |
| 4 | UInt16 | Record schema 1 |
| 6 | UInt16 | Required flag 1 |
| 8 | Byte | Codec: 0 stored, 2 Zstandard |
| 9 | 3 bytes | Reserved zero |
| 12 | Int32 | Sequence |
| 16 | Int32 | Decoded byte count |
| 20 | Int32 | Encoded byte count |
| 24 | 32 bytes | SHA-256 of decoded bytes |

Records are ordered: tag 1 / sequence 0 holds player/environment JSON; tag 2
holds each registered chunk in canonical finite chunk order, with sequence equal
to its chunk index; tag 0 / sequence 0 is the empty end record. A final SHA-256
covers all preceding file bytes, including compressed payloads and headers.
Truncation, missing/reordered records, bad padding, invalid lengths, corruption
and trailing bytes are rejected. Stored payloads are used when compression would
not save space. Only one chunk record needs decoding at a time. The 16 MiB record
budget bounds hostile allocations and is not a content-count limit.

Player/environment data includes inventory and armor, selected slot, health and
fractional health, burning, drops, passive/hostile mobs, population scheduling,
projectiles, world rules/time, climate/weather, seasons and named dimension.
Known semantic limits and equipment ownership checks still apply.

## Registered chunk schema 3

The chunk payload starts with Int32 schema 3, Int32 generator version, Int64
chunk X/Z and Int32 logical cell count 32768. It contains eight vertical section
records, then an Int32 gameplay JSON byte count and those bytes. Chunk dimensions
remain 16x128x16; section dimensions are 16x16x16.

RegisteredPaletteCodec section schema 1 contains:

1. Int32 magic 0x5352444d, schema 1, local palette count (1..4096).
2. For each entry: namespaced block key and sorted property name/value pairs.
   Text is strict UTF-8 with UInt16 byte lengths (1..256); property count is Int32,
   bounded at 64. Duplicate palette entries/properties are rejected.
3. Byte index width: zero for a uniform section, otherwise ceil(log2(palette count)).
4. UInt64 packed local indices. floor(64/width) cells fit in a word; indices never
   straddle words. Unused bits must be zero and every index must belong to the palette.

No global runtime handles are persisted. Unknown valid names/properties are
retained. Block entities are separate gameplay JSON, not palette properties.

## Infinite manifests, regions and checkpoints

world.dat uses the existing ASCII MDSM-INF envelope, SHA-256 and JSON body.
Manifest v2 writes named block/item identities, a dimension key, generator key and
version, double-precision framed position/spawn, inventory/equipment and existing
world/player rules and timers. Default dimension/generator keys are mdsm:overworld
and mdsm:beta. Unknown generators fail explicitly instead of regenerating terrain.

Regions retain their indexed append-only layout, checksummed records and two
recovery indexes. Records now contain chunk schema 3. Decoded payloads are bounded
at 16 MiB and codec buffers grow on demand. Converted copies are compacted after
all records are verified. The normal prepared-checkpoint journal remains in use
for atomic multi-record saves and crash replay.

Streamed gameplay JSON v2 omits redundant placement metadata: static properties
come from the palette. It preserves inventories, machine progress/fuel/work items,
vegetation/crop/fluid/fire/gravity scheduling and chunk-owned entities. Item/block
converters write stable names and read historical numeric encodings, including
old ItemId objects. Unknown block entities and extension JSON fields are preserved;
unknown equipment retains durability and GUIDs while unavailable behavior is inactive.

## Legacy readers and conversion

Finite versions 1-10 remain the genuine historical byte layouts. Versions 11-15
retain the original compressed schema-1 container, groups of 32 byte chunks,
1 MiB frames and codec support for stored/Brotli/Zstandard payloads. The legacy
writers are explicit test/compatibility helpers, not the default game writer.
Their narrowing conversions are checked. Never emit new registered content through
these helpers. Old byte chunks are validated against their historical palette,
not whichever extension handles happen to exist in the current process.

Before a legacy world is opened/replaced, SaveMigrationWorkspace creates a full
sibling copy, converts and verifies it, fingerprints the untouched original, then
writes a durable ready journal. The original directory becomes
<id>.pre-registry-<token> and remains an exact, complete backup. Only the verified
copy is switched into <id>. Active-world conversion is rejected. Interrupted
switches are recovered by world selection/Load; incomplete stages never replace
an original. See the technical migration notes for rollback details.
