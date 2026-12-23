# Third-Party Licenses & Attributions

MDSM's source code is licensed under the **MIT License** (see [LICENSE](LICENSE)).
The third-party audio assets listed below were imported from:
1. The Minetest Game `default` mod sound pack preserved at `Content/Sounds/default_sounds_for_other_games/` (original `README.txt` and `license.txt` retained in that directory).
2. **Kenney** CC0 1.0 audio packs preserved at `Content/Sounds/kenney_interface-sounds/`, `Content/Sounds/kenney_impact-sounds/`, and `Content/Sounds/kenney_rpg-audio/` (original `License.txt` files retained in each directory).
3. **congusbongus** `bones_rattle` CC0 1.0 sounds preserved at `Content/Sounds/bones_rattle/`, plus CC0 1.0 ambient rain, music, and mob recordings listed below.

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
  - `default_dig_crumbly.ogg` → `Blocks/dirt/{hit,break}-{0..2}.wav`, `Blocks/dirt/place-2.wav`, `Blocks/grass/{hit,break}-{0..2}.wav`, `Interactions/till-0.wav`
  - `default_gravel_footstep.{1..4}.ogg` → `Blocks/gravel/place-{0..2}.wav`, `Blocks/gravel/step-{0..2}.wav`, `Blocks/gravel/land-{0..2}.wav`
  - `default_glass_footstep.ogg` → `Blocks/glass/hit-{0..2}.wav`, `Blocks/glass/step-{0..2}.wav`, `Blocks/glass/land-{0..2}.wav`
  - `default_dirt_footstep.{1,2}.ogg` → `Blocks/dirt/place-{0,1}.wav`, `Blocks/dirt/step-{0..2}.wav`, `Blocks/dirt/land-{0..2}.wav`, `Interactions/till-1.wav`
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
  - Files: `default_dig_cracky.{1..3}.ogg` → `Blocks/stone/{hit,break}-{0..2}.wav`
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
  - `default_dig_snappy.ogg` → `Blocks/leaves/{hit,break,place}-{0..2}.wav`, `Blocks/plant/{hit,break,place}-{0..2}.wav`, `Interactions/plant-{0,1}.wav`
- **Ryding** — <https://freesound.org/people/Ryding/sounds/94337/>
  - `default_snow_footstep.{1..5}.ogg` → `Blocks/snow/{hit,break,place}-{0..2}.wav`
- **Sheyvan** — <https://freesound.org/people/Sheyvan/sounds/476113/>
  - `default_dig_choppy.{1..3}.ogg` → `Blocks/wood/hit-{0..2}.wav`, `Blocks/wood/break-{0..2}.wav`
- **lolamadeus** — <https://freesound.org/people/lolamadeus/sounds/179341/>
  - `default_gravel_dig.{1,2}.ogg` → `Blocks/gravel/hit-{0..2}.wav`
  - `default_gravel_dug.{1..3}.ogg` → `Blocks/gravel/break-{0..2}.wav`
- **worthahep88** — <https://freesound.org/people/worthahep88/sounds/319224/>
  - `default_sand_footstep.{1..3}.ogg` → `Blocks/sand/{hit,break,place,step,land}-{0..2}.wav`
- **iankath** — <https://freesound.org/people/iankath/sounds/173991/>
  - `default_furnace_active.ogg` → `Ambient/firecrackle-{0,1}.wav`
- **Kenney Vleugels (Kenney)** — <https://www.kenney.nl/> (CC0 1.0, credit appreciated though not mandatory)
  - **Interface Sounds (1.0)** (`Content/Sounds/kenney_interface-sounds/`):
    - `click_001.ogg` → `Interface/click-{0,1}.wav`
    - `drop_002.ogg` → `Interface/drop-1.wav`
    - `pluck_{001,002}.ogg` → `Player/pickup-{0,1}.wav`
  - **Impact Sounds (1.0)** (`Content/Sounds/kenney_impact-sounds/`):
    - `footstep_concrete_{000..004}.ogg` → `Blocks/stone/{place,step,land}-{0..2}.wav`
    - `footstep_grass_{000..004}.ogg` → `Blocks/grass/{place,step,land}-{0..2}.wav`, `Blocks/leaves/{step,land}-{0..2}.wav`, `Blocks/plant/{step,land}-{0..2}.wav`
    - `footstep_wood_{000..004}.ogg` → `Blocks/wood/{step,land}-{0..2}.wav`
    - `footstep_snow_{000..004}.ogg` → `Blocks/snow/{step,land}-{0..2}.wav`
    - `footstep_carpet_{000..004}.ogg`, `impactSoft_heavy_000.ogg`, `impactSoft_medium_{000..004}.ogg` → `Blocks/wool/{hit,place,step,land}-{0..2}.wav`
    - `impactGlass_light_{000..002}.ogg` → `Blocks/glass/place-{0..2}.wav`
    - `impactWood_light_{000,001}.ogg` → `Interface/craft-{0,1}.wav`
    - `impactWood_light_{002..004}.ogg` → `Blocks/wood/place-{0..2}.wav`
    - `impactWood_medium_{000,001}.ogg` → `Interactions/arrowhit-{0,1}.wav`
    - `impactMining_{000,001}.ogg` → `Interactions/ignite-{0,1}.wav`
    - `impactPunch_heavy_{000,001}.ogg` → `Player/playerdeath-{0,1}.wav`
  - **RPG Audio** (`Content/Sounds/kenney_rpg-audio/`):
    - `cloth{1..4}.ogg` → `Blocks/wool/break-{0..2}.wav`, `Blocks/wool/place-2.wav`, `Player/jump-{0,1}.wav`
    - `bookOpen.ogg`, `bookClose.ogg` → `Interface/inventoryopen-{0,1}.wav`, `Interface/inventoryclose-{0,1}.wav`
    - `handleSmallLeather{,2}.ogg` → `Interface/inventorymove-{0,1}.wav`
    - `beltHandle{1,2}.ogg` → `Interface/equip-{0,1}.wav`
    - `dropLeather.ogg` → `Interface/drop-0.wav`
    - `doorOpen_{1,2}.ogg`, `doorClose_{1..4}.ogg` → `Interactions/dooropen-{0,1}.wav`, `Interactions/doorclose-{0,1}.wav`, `Interactions/gateclose-{0,1}.wav`
    - `creak{1..3}.ogg` → `Interactions/gateopen-{0,1}.wav`, `Interactions/bowdraw-{0,1}.wav`
    - `knifeSlice{,2}.ogg` → `Interactions/swing-{0,1}.wav`, `Interactions/shear-1.wav`, `Interactions/bowshoot-{0,1}.wav`
    - `metalClick.ogg`, `metalLatch.ogg` → `Interactions/shear-0.wav`, `Interactions/smelt-{0,1}.wav`
- **congusbongus** — <https://opengameart.org/content/bones-rattle> (CC0 1.0)
  - `bones_rattle/{0,6}.ogg` → `Mobs/skeleton/idle-{0,1}.wav` (regular pitch), `Mobs/skeleton/hurt-{0,1}.wav` (pitched up: `1.24`/`1.22`), `Mobs/skeleton/death-{0,1}.wav` (pitched down: `0.72`/`0.74`)
- **kindland** — <https://opengameart.org/content/rain-and-thunders> (CC0 1.0)
  - Rain & thunder ambience → `Ambient/Rain-Thunder-Ambience.ogg`
- **Music tracks** (`Content/Sounds/Music/song-{0..4}.ogg`, all CC0 1.0):
  - **Umplix** — *Sinking Feeling* (<https://opengameart.org/content/sinking-feeling>)
  - **Adiutorium** — *Veritas* (`Music/song-2.ogg`, <https://opengameart.org/content/veritas>)
  - **RandomMind** — *Medieval King's Feast* (<https://opengameart.org/content/medieval-kings-feast>)
  - **JaggedStone** — *Dark Theme* (<https://opengameart.org/content/dark-theme>)
  - **Sudocolon** — *Alone* (<https://opengameart.org/content/alone>)
- **Passive mob recordings** (`Content/Sounds/Mobs/`, all CC0 1.0):
  - **qubodup** (Iwan Gabovitch) — <https://freesound.org/people/qubodup/sounds/442907/>, <https://freesound.org/people/qubodup/sounds/442904/> → `Mobs/pig/{idle,hurt,death}-{0,1}.wav`
  - **esperar** — <https://freesound.org/people/esperar/sounds/170808/> → `Mobs/chicken/{idle,hurt,death}-{0,1}.wav`
  - **esperar** — <https://freesound.org/people/esperar/sounds/171152/>, <https://freesound.org/people/esperar/sounds/171151/> → `Mobs/sheep/{idle,hurt,death}-{0,1}.wav`
  - **reinsamba** — <https://freesound.org/people/reinsamba/sounds/57790/> & **Zozzy** — <https://freesound.org/people/Zozzy/sounds/59245/> → `Mobs/cow/{idle,hurt,death}-{0,1}.wav`
- **Unattributed CC0 1.0 mob recordings:** `Mobs/zombie/` and `Mobs/spider/` also use CC0 1.0 recordings whose original source URLs are currently unrecorded.

## Unused Pack Files

The following Minetest pack files remain inside `Content/Sounds/default_sounds_for_other_games/sounds/` for archival reference and are **not** copied into `Content/Content.mgcb` or shipped by the build (alongside unused files in the three `kenney_*` and `bones_rattle` reference folders):
- `default_cool_lava.3.ogg`
- `default_dig_dig_immediate.ogg` (replaced by `default_dig_snappy.ogg` pitch variants)
- `default_dig_oddly_breakable_by_hand.ogg` (replaced by `default_dig_snappy.ogg` pitch variants)
- `default_dug_node.{1,2}.ogg` (replaced by material-specific dig/cracky/crumbly pitch variants)
- `default_grass_footstep.{1..3}.ogg` (replaced by Kenney `footstep_grass`)
- `default_hard_footstep.{1..3}.ogg` (replaced by Kenney `footstep_concrete`)
- `default_item_smoke.ogg` (Ferk / bart, CC0 1.0)
- `default_place_node.{1..3}.ogg` (replaced by material-specific dirt/grass/plant clips)
- `default_place_node_hard.{1,2}.ogg` (replaced by Kenney `impactGlass_light`, `impactWood_light`, and `footstep_concrete`)
- `default_tool_breaks.3.ogg` (HerbertBoland / sofar, CC BY 3.0)
- `default_wood_footstep.{1,2}.ogg` (replaced by Kenney `footstep_wood` / `impactWood_light`)
