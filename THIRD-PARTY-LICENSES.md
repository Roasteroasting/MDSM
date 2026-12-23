# Third-Party Licenses & Attributions

MDSM's source code is licensed under the **MIT License** (see [LICENSE](LICENSE)).
The third-party audio assets listed below were imported from the Minetest Game `default` mod sound pack preserved at `Content/Sounds/default_sounds_for_other_games/` (original `README.txt` and `license.txt` retained in that directory).

> **Note on LGPLv2.1+:** The LGPLv2.1+ license in `Content/Sounds/default_sounds_for_other_games/license.txt` applies solely to Minetest Game's Lua source code. **None of that source code is used in MDSM**—only the sound recordings below.

## Modifications Made to All Imported Audio

Using `Tools/ImportPackSounds.py` and FFmpeg, every imported Ogg Vorbis (`.ogg`) file was:
- Decoded and resampled to **44,100 Hz, mono, 16-bit signed PCM WAV** (`pcm_s16le`) with metadata stripped.
- DC-offset corrected and peak-normalized to approximately **-3.2 dB** (`-3.5 dB` for looping fire crackle and grass footsteps; gain capped at `+20 dB`).
- Processed with short click-free fade-ins/fade-outs (`3 ms`).
- Adjusted in pitch slightly where noted in `Tools/ImportPackSounds.py` to produce varied hit/break/place/step/land/action sounds.
- Trimmed of dead leading/trailing silence on dirt, grass, water, and till clips, with water clips capped (`0.40–0.65 s`) and smoothly faded out.
- Sliced into two `3.0 s` seamless equal-power crossfaded loops for `Ambient/firecrackle-{0,1}.wav`.

---

## Attribution-ShareAlike 3.0 Unported (CC BY-SA 3.0)

License: <https://creativecommons.org/licenses/by-sa/3.0/>

**All modified WAV files derived from the CC BY-SA 3.0 sources below remain distributed under CC BY-SA 3.0** (ShareAlike).

- **Author:** Mito551 and Minetest Game `default` mod contributors (Copyright © 2010–2018: celeron55 / Perttu Ahola, Cisoun, G4JC, VanessaE, RealBadAngel, Calinou, MirceaKitsune, Jordach, PilzAdam, jojoa1997, InfinityProject, Splizard, Zeg9, paramat, BlockMen, sofar, Neuromancer, Gambit, asl97, KevDoy, Mito551, GreenXenith, kaeza, kilbith, tobyplowy, CloudyProton, TumeniNodes, Mossmanikin, random-geek, Extex101, An0n3m0us)
- **Source files & MDSM derivatives:**
  - `default_dig_crumbly.ogg` → `Blocks/dirt/hit-{0..2}.wav`, `Blocks/dirt/break-2.wav`, `Blocks/grass/hit-{0..2}.wav`, `Blocks/grass/break-2.wav`, `Interactions/till-0.wav`
  - `default_dig_dig_immediate.ogg` → `Blocks/plant/break-0.wav`, `Blocks/plant/place-2.wav`, `Interactions/plant-0.wav`
  - `default_dig_oddly_breakable_by_hand.ogg` → `Blocks/plant/break-2.wav`
  - `default_dug_node.{1,2}.ogg` → `Blocks/stone/break-{0..2}.wav`, `Blocks/dirt/break-{0,1}.wav`, `Blocks/grass/break-{0,1}.wav`
  - `default_grass_footstep.{1,2,3}.ogg` → `Blocks/grass/step-{0..2}.wav`, `Blocks/grass/land-{0..2}.wav`, `Blocks/leaves/break-{1,2}.wav`, `Blocks/leaves/place-{0..2}.wav`, `Blocks/leaves/step-{0..2}.wav`, `Blocks/leaves/land-{0..2}.wav`, `Blocks/plant/step-{0..2}.wav`, `Blocks/plant/land-{0..2}.wav`
  - `default_gravel_footstep.{1..4}.ogg` → `Blocks/gravel/place-{0..2}.wav`, `Blocks/gravel/step-{0..2}.wav`, `Blocks/gravel/land-{0..2}.wav`
  - `default_place_node.{1..3}.ogg` → `Blocks/dirt/place-{0..2}.wav`, `Blocks/dirt/land-2.wav`, `Blocks/grass/place-{0..2}.wav`, `Blocks/plant/place-{0,1}.wav`
  - `default_place_node_hard.{1,2}.ogg` → `Blocks/stone/place-{0..2}.wav`, `Blocks/wood/place-{0,1}.wav`, `Blocks/wood/land-2.wav`, `Blocks/glass/place-{0,1}.wav`
  - `default_glass_footstep.ogg` → `Blocks/glass/hit-{0..2}.wav`, `Blocks/glass/place-2.wav`, `Blocks/glass/step-{0..2}.wav`, `Blocks/glass/land-{0..2}.wav`
  - `default_wood_footstep.{1,2}.ogg` → `Blocks/wood/place-2.wav`, `Blocks/wood/step-{0..2}.wav`, `Blocks/wood/land-{0,1}.wav`
  - `default_dirt_footstep.{1,2}.ogg` → `Blocks/dirt/step-{0..2}.wav`, `Blocks/dirt/land-{0,1}.wav`, `Interactions/till-1.wav`
- **Additional pack files without separate line attribution in the pack README** (covered by the pack's general CC BY-SA 3.0 media license):
  - `default_cool_lava.{1,2}.ogg` → `Interactions/fizz-{0,1}.wav`

---

## Attribution 3.0 Unported (CC BY 3.0)

License: <https://creativecommons.org/licenses/by/3.0/>

- **cmusounddesign** (Copyright © 2009), **Tomlija** (Copyright © 2010), **lsprice** (Copyright © 2010)
  - Sources: <https://www.freesound.org/people/cmusounddesign/sounds/71947/>, <https://www.freesound.org/people/Tomlija/sounds/97669/>, <https://www.freesound.org/people/lsprice/sounds/88808/>
  - Files: `default_break_glass.{1..3}.ogg` → `Blocks/glass/break-{0..2}.wav`
- **yadronoff** (Copyright © 2015)
  - Source: <https://www.freesound.org/people/yadronoff/sounds/320397/>
  - Files: `default_dig_metal.ogg` → `Blocks/metal/hit-{0..2}.wav`
- **HerbertBoland** (Copyright © 2007, added by sofar)
  - Source: <https://www.freesound.org/people/HerbertBoland/sounds/33206/>
  - Files: `default_tool_breaks.{1,2}.ogg` → `Interactions/toolbreak-{0,1}.wav`
- **AGFX** (Copyright © 2006)
  - Source: <https://www.freesound.org/people/AGFX/packs/1253/>
  - Files: `default_water_footstep.{1..3}.ogg` → `Water/waterenter-{0,1}.wav`, `Water/waterexit-{0,1}.wav`, `Water/swim-{0,1}.wav`
- **sofar (chest mix)** derived from **Percy Duke**, **kingsamas**, **bulbastre** (CC BY 3.0) and **Sevin7**, **Yoyodaman234** (CC0 1.0)
  - Sources: <https://www.freesound.org/people/Sevin7/sounds/269722/>, <https://www.freesound.org/people/Percy%20Duke/sounds/23448/>, <https://www.freesound.org/people/kingsamas/sounds/135576/>, <https://www.freesound.org/people/bulbastre/sounds/126887/>, <https://www.freesound.org/people/Yoyodaman234/sounds/183541/>
  - Files: `default_chest_open.ogg`, `default_chest_close.ogg` → `Interactions/chestopen-{0,1}.wav`, `Interactions/chestclose-{0,1}.wav`
- **sonictechtonic** (Copyright © 2014)
  - Source: <https://www.freesound.org/people/sonictechtonic/sounds/241872/>
  - Files: `player_damage.ogg` → `Player/playerhurt-{0,1}.wav`
- **Benboncan**
  - Source: <https://www.freesound.org/people/Benboncan/sounds/71823/>
  - Files: `default_dig_cracky.{1..3}.ogg` → `Blocks/stone/hit-{0..2}.wav`
- **Erdie**
  - Source: <https://www.freesound.org/people/Erdie/sounds/41579/>
  - Files: `default_hard_footstep.{1..3}.ogg` → `Blocks/stone/step-{0..2}.wav`, `Blocks/stone/land-{0..2}.wav`
- **dheming**
  - Source: <https://www.freesound.org/people/dheming/sounds/268023/>
  - Files: `default_ice_dig.{1..3}.ogg` → `Blocks/ice/hit-{0..2}.wav`, `Blocks/ice/place-2.wav`
- **InspectorJ**
  - Source: <https://www.freesound.org/people/InspectorJ/sounds/416967/>
  - Files: `default_ice_footstep.{1..3}.ogg` → `Blocks/ice/place-{0,1}.wav`, `Blocks/ice/step-{0..2}.wav`, `Blocks/ice/land-{0..2}.wav`
- **Angel_Perez_Grandi**
  - Source: <https://www.freesound.org/people/Angel_Perez_Grandi/sounds/49190/>
  - Files: `default_ice_dug.ogg` → `Blocks/ice/break-{0..2}.wav`

---

## CC0 1.0 Universal (Public Domain Dedication)

License: <https://creativecommons.org/publicdomain/zero/1.0/>

- **Iwan Gabovitch (qubodup)** — <https://opengameart.org/users/qubodup>
  - `default_dug_metal.{1,2}.ogg` → `Blocks/metal/break-{0..2}.wav`
- **mypantsfelldown** — <https://freesound.org/people/mypantsfelldown/sounds/398937/>
  - `default_metal_footstep.{1..3}.ogg` → `Blocks/metal/step-{0..2}.wav`, `Blocks/metal/land-{0..2}.wav`
- **Ogrebane** — <https://opengameart.org/content/wood-and-metal-sound-effects-volume-2>
  - `default_place_node_metal.{1,2}.ogg` → `Blocks/metal/place-{0..2}.wav`
- **blukotek** — <https://freesound.org/people/blukotek/sounds/251660/>
  - `default_dig_snappy.ogg` → `Blocks/leaves/hit-{0..2}.wav`, `Blocks/leaves/break-0.wav`, `Blocks/plant/hit-{0..2}.wav`, `Blocks/plant/break-1.wav`, `Interactions/plant-1.wav`
- **Ryding** — <https://freesound.org/people/Ryding/sounds/94337/>
  - `default_snow_footstep.{1..5}.ogg` → `Blocks/snow/{hit,break,place,step,land}-{0..2}.wav`
- **Sheyvan** — <https://freesound.org/people/Sheyvan/sounds/476113/>
  - `default_dig_choppy.{1..3}.ogg` → `Blocks/wood/hit-{0..2}.wav`, `Blocks/wood/break-{0..2}.wav`
- **lolamadeus** — <https://freesound.org/people/lolamadeus/sounds/179341/>
  - `default_gravel_dig.{1,2}.ogg` → `Blocks/gravel/hit-{0..2}.wav`
  - `default_gravel_dug.{1..3}.ogg` → `Blocks/gravel/break-{0..2}.wav`
- **worthahep88** — <https://freesound.org/people/worthahep88/sounds/319224/>
  - `default_sand_footstep.{1..3}.ogg` → `Blocks/sand/{hit,break,place,step,land}-{0..2}.wav`
- **iankath** — <https://freesound.org/people/iankath/sounds/173991/>
  - `default_furnace_active.ogg` → `Ambient/firecrackle-{0,1}.wav`

## Unused Pack Files

The following files remain inside `Content/Sounds/default_sounds_for_other_games/sounds/` for archival reference and are **not** copied into `Content/Content.mgcb` or shipped by the build:
- `default_cool_lava.3.ogg`
- `default_item_smoke.ogg` (Ferk / bart, CC0 1.0)
- `default_tool_breaks.3.ogg` (HerbertBoland / sofar, CC BY 3.0)
