# Sugarcane, dairy, Scottish shortbread and building materials

2026-11-30. New content uses RuntimeContent keys and explicit item placement links;
no byte-era block/item aliases or save-format revisions are added.

## Sugarcane

`mdsm:sugarcane` is a noncolliding, alpha-cutout X-plane plant. Its separate item
sprite places the plant and drops once per segment, by hand or any tool. Planting
requires grass or sand with horizontal water at soil level, or a supported lower
cane segment, with a three-block stalk cap. Sugarcane is not replaceable when
clicked, so another segment can be placed on its top. Water sources and flowing
water both qualify. Breaking a lower segment or losing the ground/water uses the
existing atomic support-drop reservation, including every supported upper segment.

The existing sparse vegetation dictionary/deadline queue owns growth deadlines
for stalk tips; its historical Saplings metadata member also carries cane timers.
A uniform 540-1620 active seconds gives a mean of 1080 seconds (18 minutes), with
identical substrate behavior. Three-high stalks have no growth timer. Edits adjust
only the local stalk; stale queue entries are compacted under a bounded threshold.
Growth pauses outside simulation distance and deadlines persist through chunk
retirement/reload. Unknown neighbors preserve plants and defer support validation.
On chunk activation, a one-time palette-filtered pass checks cane foundations and
reserves all drops before removing unsupported stalks, including the base segment.

InfiniteFeatures adds rare, coordinate-hashed 2-3-high cane on eligible shores in
current generation. It does not alter the shared feature PRNG or byte-era terrain
array. The returned registered PaletteChunk carries extended cane states and the
chunk metadata carries tip deadlines. Density/version algorithms remain unchanged;
historical generation versions below five retain their existing decorations.

## Food and processing

One cane crafts into one sugar in either grid. Sugar and butter are Food-category
stackable ingredients with no eating action. Right-clicking a live cow while
holding an empty bucket atomically produces one milk bucket; stacked empty buckets
require inventory room. Milk heals four health and returns the bucket. Full health
uses existing food behavior and does not consume milk.

The electric cooker preserves existing product indices 0-4 and appends Butter (5)
and Scottish Shortbread (6). One milk bucket makes three butter plus an empty
bucket in four reference seconds. One sugar, two butter and three wheat make one
shortbread in eight reference seconds; eating shortbread heals eight health.
Both use the existing 400 W reference and variable-speed machine limits.

ProcessingRecipe now records secondary/vessel counts and an optional remainder.
Output reservation simulates both results together, preventing a bucket and butter
from claiming the same empty slot. Inputs are consumed only on completed work.
Saved partial work validates exact quantities, including the new recipes.

## Concrete and stone

An electric furnace automatically selects four sand plus four gravel for eight
concrete (eight reference seconds at 2 kW). Ordinary sand still makes glass when
there is no complete mix. A partially completed glass job stays glass; saved
concrete work records selection 1 so it cannot turn into glass on reload.

One registered concrete block has 17 color states (undyed and sixteen dyes), with
explicit inventory aliases. Table-only shapeless dye batches consume exactly an
equal quantity of concrete and one dye, up to 64. Shared tile 127 receives dye tint
through the existing packed terrain UV/color shader path; inventory, held and
dropped models use vertex tint. Mining preserves the state color. Concrete colors
do not consume the sparse legacy orientation index.

Cobblestone -> stone -> smooth stone works in every fuel-fired furnace variant
and the electric furnace. Other machine restrictions remain intact. Stone and
smooth stone each have slabs, stairs and a hidden joined slab state. Recipes use
three horizontal blocks for six slabs, or either three-block 2x2 L for four stairs.
Existing orientation/corner/collision and cropped material UV paths are reused;
joined slabs drop two original slabs. A wooden pickaxe or better harvests these
materials. Ordinary mined stone still yields cobblestone.

## Artwork and verification

See Content/Artwork/coastal-art.md and Tools/ImportCoastalTextures.ps1 for generated
source artwork, prompts and exact nearest-neighbor atlas import. Tiles 99, 127,
128 and item tiles 120-124 were allocated; existing atlas pixels elsewhere stay
unchanged. The wiki exporter includes exact ingredient counts, bucket remainders,
concrete tint metadata and the new processing and stone recipes.

Focused CPU: --coastal-test (also in --self-test). Focused GPU:
--coastal-graphics-test (also in --graphics-test). GPU uses the existing private
WSL/Xvfb Mesa runner. Final verification and log paths are in CODEX-SUMMARY.md.
