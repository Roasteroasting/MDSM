# MDSM Agent Development Instructions

## Project overview

MDSM (Mojang Don't Sue Me) is an original, open-source voxel survival sandbox inspired by classic Minecraft, particularly Beta 1.7.3, with its own evolving gameplay and identity. It uses C# with .NET 9 and MonoGame DesktopGL. It includes Survival and Creative modes, infinite procedural worlds, authentic Far Lands, lighting, fluids, entities, crafting, and farming.

## Development targets

- Infinite is the development target. Implement new features for Infinite worlds and exercise them through the streamed chunk lifecycle.
- Legacy is the existing 1024×1024 world option. Limit Legacy changes to basic bug fixes unless the user asks for broader coverage. Use `dotnet run --project Testing -- --legacy-smoke-test` only for basic Legacy bug triage.
- Small, Normal, and Massive are retired. Keep them out of generation runs, benchmarks, and regression matrices. Compact, hand-built in-memory maps can still serve as fixtures for shared gameplay, rendering, and save-code tests.

## Development principles

- Inspect the relevant code first. Treat the current source as authoritative and verify older documentation against it.
- Reuse existing architecture, utilities, and conventions. Follow project naming, directory organization, rendering style, and UI design. Prefer straightforward, maintainable, performant solutions and avoid unnecessary abstractions or large dependencies.
- Complete requested features and their integrations. Preserve existing behavior unless the request changes it, and avoid unrelated refactoring.
- Keep work within scope. Avoid inventing gameplay content, crafting materials, placeholder items, or mechanics. Make routine implementation decisions independently and ask for clarification when a major gameplay or architecture decision cannot reasonably be inferred.

- When implementing new gameplay content, distinguish explicit feature requirements from illustrative examples and future possibilities. Do not interpret broad categories such as "mechanical parts," "decorative materials," or "industrial components" as literal item or block names. Only introduce new content with a specific identity, defined appearance, and meaningful gameplay or building purpose. When the request leaves room for design judgment, make sensible, concrete choices rather than creating generic placeholder content. Avoid unnecessary additions beyond the requested scope.

## World generation and simulation

- Preserve deterministic terrain generation, existing biome behavior, and authentic Far Lands unless the request changes them. Maintain accuracy at large coordinates with double-precision calculations and camera-relative rendering where appropriate.
- Work within the existing chunk loading, meshing, lighting, fluid simulation, and persistence architecture. Account for chunk boundaries, asynchronous loading, and unloaded neighbors.
- Avoid unbounded memory growth, excessive remeshing, unnecessary allocations, and expensive per-frame world scans. Keep visual behavior separate from gameplay simulation where appropriate.

## Gameplay and compatibility

- Preserve compatibility with existing worlds and saves wherever possible. Respect gameplay settings and world-specific rules.
- Give new items, blocks, and mechanics complete, meaningful behavior. Integrate them with crafting, inventory, Creative mode, drops, rendering, lighting, collision, and persistence as applicable.
- Register blocks and items with stable namespaced keys through `RuntimeContent`, with explicit item placement links and declarative `BlockTraits` / `ItemDefinition` metadata (`MiningProfile`, `SoundMaterial`, `Category`, `FoodHealing`, `FoodContainer`) instead of adding per-feature switch branches. Treat numeric handles as process-local; do not add byte/ushort capacities or infer item identities from block numbers. Store static properties in registered block states and dynamic inventories/timers in block entities.
- Preserve the registered save formats and legacy migration readers. Convert old worlds only through verified copies with retained original backups and recoverable directory switching; never narrow registered state/item handles into historical payloads.
- Check progression for circular dependencies. Players must be able to obtain a required component before using machinery that depends on it.

## Graphics and UI

- Maintain the retro voxel aesthetic and match existing menus, inventory interfaces, fonts, controls, and visual conventions.
- Never stretch a full 16x16 material tile onto a non-full block or model face. Crop atlas regions at 16 texels per world block; subdivide/repeat faces longer than one block at the same density. Apply this to placed, inventory, held, dropped, and animated geometry. Inspect thin sides and partial faces explicitly. Sprite artwork and billboards retain their intentional sprite mapping.
- Use the existing rendering paths for world blocks, item sprites, 3D inventory models, and held items. Check lighting, transparency, texture atlases, and seasonal coloration where applicable.
- Use the available image generation tool or skill to create new block and item textures. Add block artwork to `Content/Blocks/terrain.png` (packed `256×256`, `16px` stride) and item artwork to `Content/Items/items.png` (gridded `273×273`, `1px` `#4A4A52` grid lines, `17px` stride, `16×16` interiors at `1 + col * 17, 1 + row * 17`); preserve grid lines when editing `items.png`.
- Mobs and the player use data-driven Blockbench `.bbmodel` rigs (`Content/Models/Mobs/`, `Content/Models/player.bbmodel`) with exact-fit Box UV textures in `Content/Mobs/`; avoid coplanar faces to prevent Z-fighting. `Content/Effects/` shaders target `ps_3_0`—watch ALU limits and guard divisions/powers against FXC branch-flattening NaNs.
- Additional named PNG atlas pages may be registered under `Content/Blocks/terrain-*.png` or `Content/Items/items-*.png` when needed. Register source rectangles through `TextureRegistries` before graphics loading, add the assets to `Content.mgcb`, and use page-aware rendering. Preserve existing atlas pixels and share aliases instead of duplicating artwork.
- Consult `Content/Artwork/atlas-allocation.md` before allocating terrain textures. Prefer its reclaimed vacant tiles and update the allocation list when using them; preserve occupied neighboring tiles.
- Store generated source sheets, reference images, and other supporting artwork in `Content/Artwork/`. Keep them out of runtime texture directories such as `Content/Blocks/` and `Content/Items/`; update import scripts and documentation when moving artwork sources.
- Never draw or synthesize block/item texture artwork procedurally in code; load it from the editable PNG atlases. When migrating existing generated artwork, copy its exact pixels instead of redesigning it.
- UI remains drawn in code using the existing UI rendering paths.
- Keep functional-block interfaces focused on live operational status, power, inventories and controls. Put construction patterns, setup instructions and explanatory reference material in the wiki rather than machine menus.
- Preserve rendering performance in dense chunks and complex terrain.

## Testing and verification

- Run `dotnet build` and focused checks for the change. Add regression coverage for substantial changes when practical. Cover relevant edge cases, especially chunk boundaries, save/load, world generation, and interactions between gameplay systems.
- Use `dotnet run --project Testing -- --fast-test` or `--filter <pattern>` for rapid iteration, `--audio-test` for audio packs, `--self-test` for full parallel CPU regression, `Tools/RunHeadlessGraphics.sh` for graphics regression (including `--visual-polish-graphics-test` and other `--*-graphics-test` / `--menu-style-test` flags), and `--infinite-graphics-test` for sustained live Infinite profiling. Run `dotnet run --project Tools/WikiExport -- .` when adding or changing blocks, items, recipes, or mobs.
- Always run graphics tests headlessly through `Tools/RunHeadlessGraphics.sh` (WSL/`xvfb-run`). Do not run MonoGame DesktopGL graphics tests directly via Windows `dotnet`, as that opens visible game windows on the user's Windows desktop/taskbar. If headless WSL execution is unavailable, report that instead of spawning visible Windows windows unless the user explicitly asks for a live windowed run.
- Claim completion or verification only when the relevant checks have succeeded. Report build or test failures, unresolved problems, and important limitations.

## Verification artifact housekeeping

- Reuse the normal `bin/Debug` and `bin/Release` outputs. Do not accumulate named verification builds, copied source trees, baseline archives, browser profiles, logs, or screenshots under `bin`. Keep the explicit `Content/Content.mgcb` registration; do not restore recursive content-manifest discovery.
- Create a separate verification build or baseline copy only when the check actually requires isolation or comparison. Use one task-specific temporary directory under `obj/verification/`, reuse it during the task, and remove it afterward. Do not relocate permanent clutter from `bin` to another directory.
- Give test fixtures and runners cleanup paths that run on success and failure, preferably with `try/finally` or the equivalent. Include temporary worlds, test migration/recovery backups, copied assets, screenshots, and helper processes. Check for leftovers from interrupted runs when resuming the same task.
- Before marking a task complete, inspect and remove its disposable verification artifacts after recording brief verification notes in `Summaries/AGENT-SUMMARY.md`. Retain only evidence explicitly requested by the user or needed for an unresolved issue; report its location and why it remains. Do not leave hundreds of logs or duplicate builds as a substitute for the summary.
- Scope cleanup to verified task-owned paths. Resolve absolute paths before recursive removal and check for links/reparse points. Preserve user saves, real migration backups, source/reference artwork, normal build/publish outputs, and unrelated work; do not delete unknown files merely to satisfy this rule.

## Workflow and Git attribution

- Keep edits within this project unless explicitly authorized to work elsewhere, including in the separate Rust rewrite or any other repository.
- Leave `README.md` for the project author. Keep `Summaries/AGENT-SUMMARY.md` as a cleanly condensed log to minimize context usage: compress updates from the same calendar day into a single brief daily entry (covering what changed, key files, and verification—no verbose dumps or duplicated unchanged architecture), and fold updates older than one week into the general summary sections above. Summarize completed changes, verification, and outstanding issues at the end of the task.
- The project owner handles publishing and distribution manually. Do not run `dotnet publish`. Create Git commits, tags, or releases only when explicitly requested.
- For an explicitly requested agent-assisted commit, preserve the human developer as primary author and include an appropriate `Co-authored-by` trailer if applicable.
