"""Generate the 11 new MDSM ecosystem mobs (.bbmodel + pixel-art textures incl. variants),
Tigerskin Rug terrain tiles (235 legacy + 236..241 2x3 multi-block), 19 item sprites
(199..217) in gridded 273x273 items.png, and 66 pitch-shifted mono PCM WAV clips.

Preserves all existing terrain.png tiles (0..234, 242..255) and items.png tiles
(0..198, 218..255) and #4A4A52 grid lines byte-for-byte.
"""

from __future__ import annotations

import array
import json
import sys
import wave
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from generate_wildlife_assets import (  # noqa: E402
    ART_DIR,
    ITEMS_PATH,
    MOB_TEX_DIR,
    MODEL_DIR,
    ROOT,
    TERRAIN_PATH,
    Image,
    ModelBuilder,
    hash2,
    hex_rgb,
    mix,
    shade,
)

SOUNDS_DIR = ROOT / "Content" / "Sounds" / "Mobs"


def write_variant(m: ModelBuilder, img: Image, variant_name: str) -> None:
    MOB_TEX_DIR.mkdir(parents=True, exist_ok=True)
    img.save(MOB_TEX_DIR / f"{variant_name}.png", "PNG")
    print(f"Wrote variant texture {variant_name}.png ({m.tex_w}x{m.tex_h})")


# ---------------------------------------------------------------------------
# 1. TIGER (64x64) — sleek muscular big cat w/ bold black stripes & 2-seg tail
# ---------------------------------------------------------------------------

def build_tiger():
    m = ModelBuilder("tiger")
    m.bone("body", (0, 11.5, 0))
    m.bone("tail", (0, 13.0, 9.0), parent="body", rotation=(-20, 0, 0))
    m.bone("tail_tip", (0, 10.6, 15.6), parent="tail", rotation=(12, 0, 0))
    m.bone("head", (0, 13.4, -8.8), parent="body")
    m.bone("ear_left", (2.6, 16.8, -10.8), parent="head")
    m.bone("ear_right", (-2.6, 16.8, -10.8), parent="head")
    for lname, (ox, oz) in (("leg_fl", (2.9, -6.5)), ("leg_fr", (-2.9, -6.5)), ("leg_bl", (2.95, 6.5)), ("leg_br", (-2.95, 6.5))):
        m.bone(lname, (ox, 9.2, oz))

    m.cube("torso", "body", (-4.5, 8.2, -9.0), (4.5, 16.2, 9.0))
    m.cube("head_c", "head", (-3.5, 10.6, -15.6), (3.5, 16.6, -8.6))
    m.cube("muzzle", "head", (-2.0, 10.65, -18.5), (2.0, 13.65, -15.5))
    m.cube("ear_l", "ear_left", (1.6, 16.5, -11.4), (3.6, 18.5, -10.4))
    m.cube("ear_r", "ear_right", (-3.6, 16.5, -11.4), (-1.6, 18.5, -10.4))
    m.cube("tail_c", "tail", (-1.0, 11.4, 9.1), (1.0, 13.4, 16.1))
    m.cube("tail_tip_c", "tail_tip", (-1.0, 11.2, 16.2), (1.0, 13.2, 22.2))
    m.cube("leg_fl_c", "leg_fl", (1.4, 0.0, -8.0), (4.4, 9.0, -5.0))
    m.cube("leg_fr_c", "leg_fr", (-4.4, 0.0, -8.0), (-1.4, 0.0 + 9.0, -5.0))
    m.cube("leg_bl_c", "leg_bl", (1.45, 0.0, 5.0), (4.45, 9.0, 8.0))
    m.cube("leg_br_c", "leg_br", (-4.45, 0.0, 5.0), (-1.45, 9.0, 8.0))

    m.pack_box_uvs()
    img = Image.new("RGBA", (64, 64), (0, 0, 0, 0))

    orange = hex_rgb("#DF7224")
    orange_deep = hex_rgb("#B85014")
    white = hex_rgb("#F6EFE2")
    stripe = hex_rgb("#1C1612")
    nose = hex_rgb("#9E4B42")
    amber = hex_rgb("#E8B638")
    pupil = hex_rgb("#18120E")

    m.paint_cube(img, "torso", orange, 0.08, 101)
    m.paint_fur_face(img, "torso", "down", white, "v", 0.04, 102, 1.0)
    # Bold asymmetrical vertical tiger stripes across back and flanks!
    for f in ("east", "west"):
        m.paint_rect(img, "torso", f, 1, 6, 17, 8, white, 0.03, 103)
        stripes_x = (2, 5, 8, 11, 14) if f == "east" else (3, 6, 9, 12, 15)
        for sx in stripes_x:
            m.paint_rect(img, "torso", f, sx, 0, sx + 1, 5 + (sx % 2), stripe, 0.02, 104)
            m.paint_rect(img, "torso", "up", 1 if f == "east" else 5, sx, 4 if f == "east" else 8, sx + 1, stripe, 0.02, 105)
    for sz in (2, 6, 10, 14):
        m.paint_rect(img, "torso", "up", 3, sz, 6, sz + 1, stripe, 0.02, 106)

    m.paint_cube(img, "head_c", orange, 0.07, 110)
    # Crisp white cheek ruffs + forehead tiger markings
    m.paint_rect(img, "head_c", "north", 0, 3, 2, 6, white, 0.03, 111)
    m.paint_rect(img, "head_c", "north", 5, 3, 7, 6, white, 0.03, 112)
    m.paint_rect(img, "head_c", "north", 2, 0, 5, 1, stripe, 0.02, 113)
    m.paint_rect(img, "head_c", "north", 3, 1, 4, 2, stripe, 0.02, 114)
    # Piercing amber eyes
    m.set_face_px(img, "head_c", "north", 1, 2, amber)
    m.set_face_px(img, "head_c", "north", 2, 2, pupil)
    m.set_face_px(img, "head_c", "north", 4, 2, pupil)
    m.set_face_px(img, "head_c", "north", 5, 2, amber)

    m.paint_cube(img, "muzzle", white, 0.04, 116)
    m.paint_rect(img, "muzzle", "up", 1, 0, 3, 3, orange, 0.04, 117)
    m.paint_rect(img, "muzzle", "north", 1, 0, 3, 1, nose, 0.02, 118)
    m.set_face_px(img, "muzzle", "north", 0, 2, stripe)
    m.set_face_px(img, "muzzle", "north", 3, 2, stripe)

    # Rounded ears with iconic white back spots!
    for ename in ("ear_l", "ear_r"):
        m.paint_cube(img, ename, stripe, 0.04, 120)
        m.set_face_px(img, ename, "south", 0 if ename == "ear_l" else 1, 0, white)
        m.set_face_px(img, ename, "north", 0 if ename == "ear_r" else 1, 1, orange_deep)

    # Ringed 2-segment flexible tail with black tip
    m.paint_cube(img, "tail_c", orange, 0.06, 122)
    for sz in (1, 4):
        m.paint_rect(img, "tail_c", "up", 0, sz, 2, sz + 1, stripe, 0.02, 123)
        m.paint_rect(img, "tail_c", "east", sz, 0, sz + 1, 2, stripe, 0.02, 124)
        m.paint_rect(img, "tail_c", "west", sz, 0, sz + 1, 2, stripe, 0.02, 125)
    m.paint_cube(img, "tail_tip_c", orange, 0.06, 126)
    m.paint_rect(img, "tail_tip_c", "up", 0, 1, 2, 2, stripe, 0.02, 127)
    m.paint_rect(img, "tail_tip_c", "up", 0, 4, 2, 6, stripe, 0.02, 128)
    m.paint_face(img, "tail_tip_c", "south", stripe, 0.02, 129)

    for i, lname in enumerate(("leg_fl_c", "leg_fr_c", "leg_bl_c", "leg_br_c")):
        m.paint_cube(img, lname, orange, 0.07, 130 + i)
        inner = "west" if i % 2 == 0 else "east"
        m.paint_rect(img, lname, inner, 0, 1, 3, 9, white, 0.03, 134 + i)
        for f in ("north", "south", "east", "west"):
            if f != inner:
                m.paint_rect(img, lname, f, 0, 2, 3, 3, stripe, 0.02, 138 + i)
                m.paint_rect(img, lname, f, 0, 5, 3, 6, stripe, 0.02, 142 + i)
            m.paint_rect(img, lname, f, 0, 8, 3, 9, white, 0.03, 146 + i)

    m.write(img)


# ---------------------------------------------------------------------------
# 2. RABBIT (64x64) — 3 biome coat variants (chestnut, snow-white, sandy-tan)
# ---------------------------------------------------------------------------

def build_rabbit():
    m = ModelBuilder("rabbit")
    m.bone("body", (0, 3.8, 0))
    m.bone("tail", (0, 4.4, 3.6), parent="body")
    m.bone("head", (0, 6.2, -3.2), parent="body")
    m.bone("snout", (0, 5.2, -6.2), parent="head")
    m.bone("ear_left", (1.2, 8.2, -3.0), parent="head", rotation=(-10, 0, -10))
    m.bone("ear_right", (-1.2, 8.2, -3.0), parent="head", rotation=(-10, 0, 10))
    m.bone("leg_fl", (1.3, 3.0, -2.2), parent="body")
    m.bone("leg_fr", (-1.3, 3.0, -2.2), parent="body")
    m.bone("leg_bl", (2.0, 2.8, 1.8), parent="body")
    m.bone("leg_br", (-2.0, 2.8, 1.8), parent="body")

    m.cube("torso", "body", (-2.5, 1.6, -3.5), (2.5, 6.6, 3.5))
    m.cube("tail_c", "tail", (-1.0, 3.4, 3.6), (1.0, 5.4, 5.6))
    m.cube("head_c", "head", (-2.0, 4.8, -6.4), (2.0, 8.8, -1.4))
    m.cube("nose_c", "snout", (-1.0, 5.0, -7.3), (1.0, 6.0, -6.3))
    m.cube("ear_l", "ear_left", (0.7, 8.5, -3.5), (1.7, 12.5, -2.5))
    m.cube("ear_r", "ear_right", (-1.7, 8.5, -3.5), (-0.7, 12.5, -2.5))
    m.cube("leg_fl_c", "leg_fl", (0.8, 0.0, -3.0), (1.8, 3.0, -1.0))
    m.cube("leg_fr_c", "leg_fr", (-1.8, 0.0, -3.0), (-0.8, 3.0, -1.0))
    m.cube("leg_bl_c", "leg_bl", (1.6, 0.0, 0.3), (2.6, 3.0, 3.3))
    m.cube("leg_br_c", "leg_br", (-2.6, 0.0, 0.3), (-1.6, 3.0, 3.3))

    m.pack_box_uvs()

    def paint(coat: str, belly: str, ear_in: str, nose: str, eye: str, seed: int) -> Image:
        img = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
        c_coat = hex_rgb(coat)
        c_belly = hex_rgb(belly)
        c_ear = hex_rgb(ear_in)
        c_nose = hex_rgb(nose)
        c_eye = hex_rgb(eye)

        m.paint_cube(img, "torso", c_coat, 0.08, seed)
        m.paint_fur_face(img, "torso", "down", c_belly, "v", 0.04, seed + 1, 1.0)
        m.paint_cube(img, "tail_c", c_belly, 0.05, seed + 2)
        m.paint_cube(img, "head_c", c_coat, 0.07, seed + 3)
        m.paint_rect(img, "head_c", "north", 1, 2, 3, 4, c_belly, 0.03, seed + 4)
        m.set_face_px(img, "head_c", "north", 0, 1, c_eye)
        m.set_face_px(img, "head_c", "north", 3, 1, c_eye)
        m.paint_cube(img, "nose_c", c_nose, 0.03, seed + 5)
        for ename in ("ear_l", "ear_r"):
            m.paint_cube(img, ename, c_coat, 0.06, seed + 6)
            m.paint_rect(img, ename, "north", 0, 1, 1, 4, c_ear, 0.03, seed + 7)
        for lname in ("leg_fl_c", "leg_fr_c", "leg_bl_c", "leg_br_c"):
            m.paint_cube(img, lname, mix(c_coat, c_belly, 0.35), 0.06, seed + 8)
        return img

    m.write(paint("#8E6240", "#E8DFD0", "#D9A7A0", "#C97D82", "#1A1310", 200))
    write_variant(m, paint("#F2F4F7", "#FFFFFF", "#EAC2C8", "#D99AA2", "#B82A30", 210), "rabbit_snow")
    write_variant(m, paint("#CFA878", "#F4EAD6", "#E2BFA8", "#B87E78", "#1C1510", 220), "rabbit_sand")


# ---------------------------------------------------------------------------
# 3. PHEASANT (64x64) — emerald neck, white ring, copper-gold body, long tail
# ---------------------------------------------------------------------------

def build_pheasant():
    m = ModelBuilder("pheasant")
    m.bone("body", (0, 6.2, 0))
    m.bone("neck", (0, 8.2, -3.4), parent="body", rotation=(-10, 0, 0))
    m.bone("head", (0, 11.4, -4.4), parent="neck", rotation=(10, 0, 0))
    m.bone("wing_left", (2.6, 8.4, -1.6), parent="body")
    m.bone("wing_right", (-2.6, 8.4, -1.6), parent="body")
    m.bone("tail", (0, 7.6, 4.0), parent="body", rotation=(8, 0, 0))
    m.bone("leg_left", (1.2, 5.0, 0.0))
    m.bone("leg_right", (-1.2, 5.0, 0.0))

    m.cube("torso", "body", (-2.5, 4.8, -4.0), (2.5, 9.8, 4.0))
    m.cube("neck_c", "neck", (-1.0, 8.6, -4.6), (1.0, 12.6, -2.6))
    m.cube("head_c", "head", (-1.5, 11.6, -6.5), (1.5, 14.6, -2.5))
    m.cube("beak", "head", (-0.5, 12.2, -8.4), (0.5, 13.2, -6.4))
    m.cube("wing_l", "wing_left", (2.55, 5.2, -3.2), (3.55, 9.2, 2.8))
    m.cube("wing_r", "wing_right", (-3.55, 5.2, -3.2), (-2.55, 9.2, 2.8))
    m.cube("tail_c", "tail", (-1.0, 6.8, 4.1), (1.0, 7.8, 14.1))
    m.cube("leg_l", "leg_left", (0.7, 0.0, -0.5), (1.7, 5.0, 0.5))
    m.cube("leg_r", "leg_right", (-1.7, 0.0, -0.5), (-0.7, 5.0, 0.5))

    m.pack_box_uvs()
    img = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    copper = hex_rgb("#B86E2B")
    gold = hex_rgb("#DCA242")
    dark_br = hex_rgb("#3C2618")
    emerald = hex_rgb("#1E7A56")
    ring = hex_rgb("#F4F2EC")
    red = hex_rgb("#C9342C")
    beak = hex_rgb("#D8C27A")
    leg = hex_rgb("#8C7E66")

    m.paint_cube(img, "torso", copper, 0.11, 300)
    for f in ("east", "west", "up"):
        for lx in range(0, 6):
            for ly in range(0, 5):
                if hash2(lx, ly, 301) % 3 == 0:
                    m.set_face_px(img, "torso", f, lx, ly, gold)
                elif hash2(lx, ly, 302) % 4 == 0:
                    m.set_face_px(img, "torso", f, lx, ly, dark_br)
    m.paint_cube(img, "neck_c", emerald, 0.08, 305)
    for f in ("north", "south", "east", "west"):
        m.paint_rect(img, "neck_c", f, 0, 3, 2, 4, ring, 0.02, 306)
    m.paint_cube(img, "head_c", emerald, 0.08, 308)
    m.set_face_px(img, "head_c", "east", 1, 1, red)
    m.set_face_px(img, "head_c", "west", 2, 1, red)
    m.set_face_px(img, "head_c", "north", 0, 1, hex_rgb("#141210"))
    m.set_face_px(img, "head_c", "north", 2, 1, hex_rgb("#141210"))
    m.paint_cube(img, "beak", beak, 0.04, 310)
    for wname in ("wing_l", "wing_r"):
        m.paint_cube(img, wname, mix(copper, gold, 0.35), 0.10, 312)
        m.paint_rect(img, wname, "east" if wname == "wing_l" else "west", 1, 2, 5, 3, dark_br, 0.04, 313)
    m.paint_cube(img, "tail_c", gold, 0.08, 315)
    for tz in (1, 3, 5, 7, 9):
        m.paint_rect(img, "tail_c", "up", 0, tz, 2, tz + 1, dark_br, 0.03, 316)
    m.paint_cube(img, "leg_l", leg, 0.05, 318)
    m.paint_cube(img, "leg_r", leg, 0.05, 319)
    m.write(img)


# ---------------------------------------------------------------------------
# 4. TURKEY (64x64) — broad bronze torso, red snood & wattle, flared tail fan
# ---------------------------------------------------------------------------

def build_turkey():
    m = ModelBuilder("turkey")
    m.bone("body", (0, 8.0, 0))
    m.bone("neck", (0, 11.2, -4.6), parent="body")
    m.bone("head", (0, 15.6, -5.2), parent="neck")
    m.bone("snood", (0, 15.8, -7.8), parent="head")
    m.bone("wing_left", (4.1, 11.2, -2.5), parent="body")
    m.bone("wing_right", (-4.1, 11.2, -2.5), parent="body")
    m.bone("tail", (0, 10.6, 5.2), parent="body", rotation=(-18, 0, 0))
    m.bone("leg_left", (2.0, 6.0, 0.2))
    m.bone("leg_right", (-2.0, 6.0, 0.2))

    m.cube("torso", "body", (-4, 5.8, -5), (4, 12.8, 5))
    m.cube("neck_c", "neck", (-1.5, 11.8, -6.1), (1.5, 16.8, -3.1))
    m.cube("head_c", "head", (-2, 15.6, -7.2), (2, 19.6, -3.2))
    m.cube("beak", "head", (-0.5, 16.4, -9.0), (0.5, 17.4, -7.0))
    m.cube("snood_c", "snood", (-0.35, 14.0, -8.8), (0.65, 17.0, -7.8), inflate=0.04)
    m.cube("wing_l", "wing_left", (4.05, 6.6, -3.5), (5.05, 11.6, 3.5))
    m.cube("wing_r", "wing_right", (-5.05, 6.6, -3.5), (-4.05, 11.6, 3.5))
    m.cube("tail_c", "tail", (-4.5, 9.8, 5.25), (4.5, 17.8, 7.25))
    m.cube("leg_l", "leg_left", (1.0, 0.0, -0.8), (3.0, 6.0, 1.2))
    m.cube("leg_r", "leg_right", (-3.0, 0.0, -0.8), (-1.0, 6.0, 1.2))

    m.pack_box_uvs()
    img = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    bronze = hex_rgb("#4A3422")
    copper = hex_rgb("#8C5528")
    dark = hex_rgb("#241812")
    band = hex_rgb("#C98A42")
    skin = hex_rgb("#8A98A8")
    red = hex_rgb("#C43028")
    beak = hex_rgb("#C9B278")
    leg = hex_rgb("#9E8068")

    m.paint_cube(img, "torso", bronze, 0.11, 330)
    for f in ("east", "west", "south"):
        for ly in range(0, 7, 2):
            m.paint_rect(img, "torso", f, 0, ly, 10, ly + 1, mix(bronze, copper, 0.5), 0.06, 331)
    m.paint_cube(img, "neck_c", skin, 0.06, 334)
    m.paint_cube(img, "head_c", skin, 0.06, 335)
    m.paint_rect(img, "head_c", "north", 1, 2, 3, 4, red, 0.04, 336)
    m.set_face_px(img, "head_c", "north", 0, 1, hex_rgb("#141210"))
    m.set_face_px(img, "head_c", "north", 3, 1, hex_rgb("#141210"))
    m.paint_cube(img, "beak", beak, 0.04, 337)
    m.paint_cube(img, "snood_c", red, 0.04, 338)
    for wname in ("wing_l", "wing_r"):
        m.paint_cube(img, wname, bronze, 0.10, 340)
        m.paint_rect(img, wname, "east" if wname == "wing_l" else "west", 0, 2, 7, 3, band, 0.04, 341)
    # Iconic copper-and-black banded upright tail fan
    m.paint_cube(img, "tail_c", bronze, 0.08, 345)
    for f in ("north", "south"):
        m.paint_rect(img, "tail_c", f, 0, 0, 9, 1, band, 0.03, 346)
        m.paint_rect(img, "tail_c", f, 0, 1, 9, 2, dark, 0.03, 347)
        m.paint_rect(img, "tail_c", f, 0, 2, 9, 4, copper, 0.06, 348)
        for sx in (1, 3, 5, 7):
            m.paint_rect(img, "tail_c", f, sx, 2, sx + 1, 8, dark, 0.02, 349)
    m.paint_cube(img, "leg_l", leg, 0.05, 350)
    m.paint_cube(img, "leg_r", leg, 0.05, 351)
    m.write(img)


# ---------------------------------------------------------------------------
# 5-8. SONGBIRDS (64x64) — Robin, Cardinal, Blue Jay, Goldfinch
# ---------------------------------------------------------------------------

def build_songbird(name: str, back_hex: str, breast_hex: str, head_hex: str, wing_hex: str, beak_hex: str,
                   crest: bool = False, mask_hex: str | None = None, cap_hex: str | None = None,
                   collar_hex: str | None = None, wingbar_hex: str | None = None, eye_ring: bool = False, seed: int = 400):
    m = ModelBuilder(name)
    m.bone("body", (0, 4.2, 0))
    m.bone("head", (0, 6.2, -2.0), parent="body")
    m.bone("wing_left", (2.05, 5.8, -1.2), parent="body")
    m.bone("wing_right", (-2.05, 5.8, -1.2), parent="body")
    m.bone("tail", (0, 5.0, 2.5), parent="body", rotation=(12, 0, 0))
    m.bone("leg_left", (1.0, 3.0, 0.0))
    m.bone("leg_right", (-1.0, 3.0, 0.0))

    m.cube("torso", "body", (-2, 2.8, -2.5), (2, 6.8, 2.5))
    m.cube("head_c", "head", (-1.5, 6.2, -3.6), (1.5, 9.2, -0.6))
    m.cube("beak", "head", (-0.5, 7.0, -5.5), (0.5, 8.0, -3.5))
    if crest:
        m.cube("crest", "head", (-1.0, 9.1, -2.4), (1.0, 11.1, -0.4), origin=(0, 9.1, -1.4), rotation=(-22, 0, 0))
    m.cube("wing_l", "wing_left", (2.05, 3.4, -2.0), (3.05, 6.4, 3.0))
    m.cube("wing_r", "wing_right", (-3.05, 3.4, -2.0), (-2.05, 6.4, 3.0))
    m.cube("tail_c", "tail", (-1.0, 4.4, 2.6), (1.0, 5.4, 6.6))
    m.cube("leg_l", "leg_left", (0.5, 0.0, -0.5), (1.5, 3.0, 0.5))
    m.cube("leg_r", "leg_right", (-1.5, 0.0, -0.5), (-0.5, 3.0, 0.5))

    m.pack_box_uvs()
    img = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    c_back = hex_rgb(back_hex)
    c_breast = hex_rgb(breast_hex)
    c_head = hex_rgb(head_hex)
    c_wing = hex_rgb(wing_hex)
    c_beak = hex_rgb(beak_hex)
    c_eye = hex_rgb("#141210")

    m.paint_cube(img, "torso", c_back, 0.07, seed)
    m.paint_face(img, "torso", "north", c_breast, 0.05, seed + 1)
    m.paint_face(img, "torso", "down", c_breast, 0.04, seed + 2)
    if collar_hex:
        m.paint_rect(img, "torso", "north", 0, 0, 4, 1, hex_rgb(collar_hex), 0.02, seed + 3)
    m.paint_cube(img, "head_c", c_head, 0.06, seed + 4)
    if mask_hex:
        m.paint_rect(img, "head_c", "north", 0, 1, 3, 3, hex_rgb(mask_hex), 0.02, seed + 5)
    if cap_hex:
        m.paint_face(img, "head_c", "up", hex_rgb(cap_hex), 0.03, seed + 6)
        m.paint_rect(img, "head_c", "north", 0, 0, 3, 1, hex_rgb(cap_hex), 0.02, seed + 7)
    if eye_ring:
        m.set_face_px(img, "head_c", "east", 1, 1, hex_rgb("#FFFFFF"))
        m.set_face_px(img, "head_c", "west", 1, 1, hex_rgb("#FFFFFF"))
    m.set_face_px(img, "head_c", "north", 0, 1, c_eye)
    m.set_face_px(img, "head_c", "north", 2, 1, c_eye)
    m.paint_cube(img, "beak", c_beak, 0.03, seed + 8)
    if crest:
        m.paint_cube(img, "crest", c_head, 0.06, seed + 9)
    for wname in ("wing_l", "wing_r"):
        m.paint_cube(img, wname, c_wing, 0.07, seed + 10)
        if wingbar_hex:
            m.paint_rect(img, wname, "east" if wname == "wing_l" else "west", 1, 1, 4, 2, hex_rgb(wingbar_hex), 0.02, seed + 11)
            m.paint_rect(img, wname, "up", 0, 2, 1, 4, hex_rgb(wingbar_hex), 0.02, seed + 12)
    m.paint_cube(img, "tail_c", c_wing, 0.06, seed + 13)
    if wingbar_hex:
        m.paint_rect(img, "tail_c", "up", 0, 2, 2, 3, hex_rgb(wingbar_hex), 0.02, seed + 14)
    m.paint_cube(img, "leg_l", hex_rgb("#4A3E36"), 0.04, seed + 15)
    m.paint_cube(img, "leg_r", hex_rgb("#4A3E36"), 0.04, seed + 16)
    m.write(img)


# ---------------------------------------------------------------------------
# 9. CROW (64x64) — glossy jet-black w/ blue-violet sheen, fan tail
# ---------------------------------------------------------------------------

def build_crow():
    m = ModelBuilder("crow")
    m.bone("body", (0, 6.2, 0))
    m.bone("head", (0, 8.6, -3.4), parent="body")
    m.bone("wing_left", (2.6, 8.2, -1.8), parent="body")
    m.bone("wing_right", (-2.6, 8.2, -1.8), parent="body")
    m.bone("tail", (0, 7.2, 4.0), parent="body", rotation=(10, 0, 0))
    m.bone("leg_left", (1.2, 4.2, 0.0))
    m.bone("leg_right", (-1.2, 4.2, 0.0))

    m.cube("torso", "body", (-2.5, 4.2, -4.0), (2.5, 9.2, 4.0))
    m.cube("head_c", "head", (-2.0, 8.4, -5.8), (2.0, 12.4, -1.8))
    m.cube("beak", "head", (-0.5, 9.2, -8.6), (0.5, 11.2, -5.6))
    m.cube("wing_l", "wing_left", (2.55, 5.0, -3.0), (3.55, 9.0, 4.0))
    m.cube("wing_r", "wing_right", (-3.55, 5.0, -3.0), (-2.55, 9.0, 4.0))
    m.cube("tail_c", "tail", (-1.5, 6.6, 4.1), (1.5, 7.6, 9.1))
    m.cube("leg_l", "leg_left", (0.7, 0.0, -0.5), (1.7, 4.0, 0.5))
    m.cube("leg_r", "leg_right", (-1.7, 0.0, -0.5), (-0.7, 4.0, 0.5))

    m.pack_box_uvs()
    img = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    black = hex_rgb("#1E202B")
    sheen = hex_rgb("#2E344F")
    m.paint_cube(img, "torso", black, 0.06, 500)
    m.paint_face(img, "torso", "up", sheen, 0.08, 501)
    m.paint_cube(img, "head_c", black, 0.06, 502)
    m.set_face_px(img, "head_c", "north", 0, 1, hex_rgb("#3C4256"))
    m.set_face_px(img, "head_c", "north", 3, 1, hex_rgb("#3C4256"))
    m.paint_cube(img, "beak", hex_rgb("#141418"), 0.03, 503)
    for wname in ("wing_l", "wing_r"):
        m.paint_cube(img, wname, black, 0.06, 504)
        m.paint_rect(img, wname, "east" if wname == "wing_l" else "west", 1, 0, 5, 2, sheen, 0.06, 505)
    m.paint_cube(img, "tail_c", black, 0.06, 506)
    m.paint_cube(img, "leg_l", hex_rgb("#262426"), 0.04, 507)
    m.paint_cube(img, "leg_r", hex_rgb("#262426"), 0.04, 508)
    m.write(img)


# ---------------------------------------------------------------------------
# 10. RAVEN (64x64) — larger charcoal-black w/ shaggy throat & wedge tail
# ---------------------------------------------------------------------------

def build_raven():
    m = ModelBuilder("raven")
    m.bone("body", (0, 7.6, 0))
    m.bone("head", (0, 10.6, -4.4), parent="body")
    m.bone("wing_left", (3.1, 10.2, -2.2), parent="body")
    m.bone("wing_right", (-3.1, 10.2, -2.2), parent="body")
    m.bone("tail", (0, 8.8, 5.0), parent="body", rotation=(8, 0, 0))
    m.bone("leg_left", (1.6, 5.2, 0.2))
    m.bone("leg_right", (-1.6, 5.2, 0.2))

    m.cube("torso", "body", (-3, 4.9, -5), (3, 10.9, 5))
    m.cube("throat", "body", (-2, 8.0, -6.2), (2, 11.0, -4.2), inflate=0.04)
    m.cube("head_c", "head", (-2, 10.6, -6.8), (2, 14.6, -1.8))
    m.cube("beak", "head", (-1, 11.2, -9.6), (1, 13.2, -6.6))
    m.cube("wing_l", "wing_left", (3.1, 5.8, -3.5), (5.1, 10.8, 5.5))
    m.cube("wing_r", "wing_right", (-5.1, 5.8, -3.5), (-3.1, 10.8, 5.5))
    m.cube("tail_c", "tail", (-2, 8.2, 5.1), (2, 9.2, 12.1))
    m.cube("leg_l", "leg_left", (1.0, 0.0, -0.5), (2.0, 5.0, 0.5))
    m.cube("leg_r", "leg_right", (-2.0, 0.0, -0.5), (-1.0, 5.0, 0.5))

    m.pack_box_uvs()
    img = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    char = hex_rgb("#1A1822")
    irid = hex_rgb("#342A4A")
    green = hex_rgb("#243A36")
    m.paint_cube(img, "torso", char, 0.07, 520)
    m.paint_face(img, "torso", "up", irid, 0.08, 521)
    m.paint_cube(img, "throat", irid, 0.09, 522)
    m.paint_cube(img, "head_c", char, 0.06, 523)
    m.set_face_px(img, "head_c", "north", 0, 1, hex_rgb("#484252"))
    m.set_face_px(img, "head_c", "north", 3, 1, hex_rgb("#484252"))
    m.paint_cube(img, "beak", hex_rgb("#121216"), 0.03, 524)
    for wname in ("wing_l", "wing_r"):
        m.paint_cube(img, wname, char, 0.06, 525)
        m.paint_rect(img, wname, "up", 0, 2, 2, 7, green, 0.07, 526)
    m.paint_cube(img, "tail_c", char, 0.06, 527)
    m.paint_cube(img, "leg_l", hex_rgb("#232024"), 0.04, 528)
    m.paint_cube(img, "leg_r", hex_rgb("#232024"), 0.04, 529)
    m.write(img)


# ---------------------------------------------------------------------------
# 11. OWL (64x64) — upright plump torso, facial disc, ear tufts, open/closed eyes
# ---------------------------------------------------------------------------

def build_owl():
    m = ModelBuilder("owl")
    m.bone("body", (0, 6.2, 0))
    m.bone("head", (0, 10.6, 0.0), parent="body")
    m.bone("eyes_open", (0, 12.6, -2.59), parent="head", visibility=True)
    m.bone("eyes_closed", (0, 12.6, -2.59), parent="head", visibility=False)
    m.bone("ear_left", (2.4, 15.2, -1.0), parent="head", rotation=(0, 0, -18))
    m.bone("ear_right", (-2.4, 15.2, -1.0), parent="head", rotation=(0, 0, 18))
    m.bone("wing_left", (3.1, 9.6, -0.5), parent="body")
    m.bone("wing_right", (-3.1, 9.6, -0.5), parent="body")
    m.bone("tail", (0, 4.4, 2.8), parent="body", rotation=(28, 0, 0))
    m.bone("leg_left", (1.4, 3.0, 0.0))
    m.bone("leg_right", (-1.4, 3.0, 0.0))

    m.cube("torso", "body", (-3, 2.9, -3), (3, 9.9, 3))
    m.cube("head_c", "head", (-3, 10.2, -2.5), (3, 15.2, 2.5), inflate=0.04)
    m.cube("beak", "head", (-0.5, 11.2, -4.3), (0.5, 12.2, -2.3))
    m.cube("eyes_open_c", "eyes_open", (-2.5, 12.2, -2.58), (2.5, 14.2, -2.58))
    m.cube("eyes_closed_c", "eyes_closed", (-2.5, 12.2, -2.58), (2.5, 14.2, -2.58))
    m.cube("ear_l", "ear_left", (1.9, 15.0, -1.5), (2.9, 17.0, -0.5))
    m.cube("ear_r", "ear_right", (-2.9, 15.0, -1.5), (-1.9, 17.0, -0.5))
    m.cube("wing_l", "wing_left", (3.05, 4.0, -3.5), (5.05, 10.0, 4.5))
    m.cube("wing_r", "wing_right", (-5.05, 4.0, -3.5), (-3.05, 10.0, 4.5))
    m.cube("tail_c", "tail", (-1.5, 2.4, 3.05), (1.5, 3.4, 7.05))
    m.cube("leg_l", "leg_left", (0.9, 0.0, -0.5), (1.9, 3.0, 0.5))
    m.cube("leg_r", "leg_right", (-1.9, 0.0, -0.5), (-0.9, 3.0, 0.5))

    m.pack_box_uvs()

    def paint(main: str, bar: str, disc: str, ear: str, beak: str, seed: int) -> Image:
        img = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
        c_main = hex_rgb(main)
        c_bar = hex_rgb(bar)
        c_disc = hex_rgb(disc)
        c_ear = hex_rgb(ear)
        c_beak = hex_rgb(beak)
        c_gold = hex_rgb("#F0B830")
        c_dark = hex_rgb("#181410")

        m.paint_cube(img, "torso", c_main, 0.10, seed)
        m.paint_fur_face(img, "torso", "north", c_disc, "v", 0.08, seed + 1, 1.0)
        for ly in (1, 3, 5):
            m.paint_rect(img, "torso", "north", 0, ly, 6, ly + 1, c_bar, 0.06, seed + 2)
        m.paint_cube(img, "head_c", c_main, 0.09, seed + 3)
        m.paint_rect(img, "head_c", "north", 0, 1, 6, 4, c_disc, 0.05, seed + 4)
        m.paint_cube(img, "beak", c_beak, 0.03, seed + 5)
        m.paint_cube(img, "ear_l", c_ear, 0.06, seed + 6)
        m.paint_cube(img, "ear_r", c_ear, 0.06, seed + 7)
        for wname in ("wing_l", "wing_r"):
            m.paint_cube(img, wname, c_main, 0.10, seed + 8)
            for ly in (1, 3, 5):
                m.paint_rect(img, wname, "east" if wname == "wing_l" else "west", 0, ly, 8, ly + 1, c_bar, 0.06, seed + 9)
        m.paint_cube(img, "tail_c", c_bar, 0.07, seed + 10)
        m.paint_cube(img, "leg_l", hex_rgb("#8C7250"), 0.04, seed + 11)
        m.paint_cube(img, "leg_r", hex_rgb("#8C7250"), 0.04, seed + 12)

        # Open golden eyes vs sleepy closed lids
        clear = (0, 0, 0, 0)
        m.paint_cube(img, "eyes_open_c", clear, 0.0, seed + 13)
        for ex in (0, 1, 3, 4):
            for ey in (0, 1):
                m.set_face_px(img, "eyes_open_c", "north", ex, ey, c_gold)
        m.set_face_px(img, "eyes_open_c", "north", 1, 1, c_dark)
        m.set_face_px(img, "eyes_open_c", "north", 3, 1, c_dark)

        m.paint_cube(img, "eyes_closed_c", clear, 0.0, seed + 14)
        for ex in (0, 1, 3, 4):
            m.set_face_px(img, "eyes_closed_c", "north", ex, 1, c_dark)
        return img

    m.write(paint("#7C5838", "#4A321F", "#E6D8BE", "#3A2616", "#D9A858", 600))
    write_variant(m, paint("#F2F4F8", "#9CA2AE", "#FFFFFF", "#D8DCE4", "#323034", 620), "owl_snowy")


# ---------------------------------------------------------------------------
# Tigerskin Rug: terrain.png 235 (legacy 1x1) & 236..241 (2x3 multi-block)
# ---------------------------------------------------------------------------

def update_tiger_rug_tiles():
    terrain = Image.open(TERRAIN_PATH).convert("RGBA")
    assert terrain.size == (256, 256)
    rects = [
        (12, 0, 20, 2), (10, 2, 22, 6), (9, 6, 23, 8),
        (8, 3, 10, 5), (22, 3, 24, 5),
        (6, 8, 26, 16), (7, 16, 25, 28), (6, 28, 26, 35), (9, 35, 23, 38),
        (13, 38, 19, 43), (14, 43, 18, 48),
        (3, 9, 6, 14), (1, 8, 3, 12), (26, 9, 29, 14), (29, 8, 31, 12),
        (3, 29, 6, 34), (1, 31, 3, 36), (26, 29, 29, 34), (29, 31, 31, 36),
    ]
    w, h = 32, 48
    mask = [[False] * w for _ in range(h)]
    for x0, y0, x1, y1 in rects:
        for y in range(y0, y1):
            for x in range(x0, x1):
                mask[y][x] = True

    orange = hex_rgb("#DF7224")
    hi = hex_rgb("#F09446")
    deep = hex_rgb("#B85014")
    stripe = hex_rgb("#1C1612")
    white = hex_rgb("#F6EFE2")
    nose = hex_rgb("#9E4B42")
    canvas = [[(0, 0, 0, 0) for _ in range(w)] for _ in range(h)]
    for y in range(h):
        for x in range(w):
            if not mask[y][x]:
                continue
            border = (x == 0 or x == w - 1 or y == 0 or y == h - 1
                      or not mask[y - 1][x] or not mask[y + 1][x]
                      or not mask[y][x - 1] or not mask[y][x + 1])
            dc = abs(x + 0.5 - 16.0)
            if y == 0 and dc <= 2.0:
                canvas[y][x] = nose
            elif y == 4 and abs(dc - 3.5) < 0.6:
                canvas[y][x] = stripe
            elif border:
                canvas[y][x] = white if (x in (1, 2, 29, 30) and (y in (8, 9, 31, 32))) else deep
            elif y >= 45:
                canvas[y][x] = stripe
            elif y >= 38 and (y % 4 == 0):
                canvas[y][x] = stripe
            elif 8 <= y < 37 and (y % 5 == 1) and dc > 1.5:
                canvas[y][x] = stripe
            elif 8 <= y < 37 and dc <= 1.2:
                canvas[y][x] = stripe
            elif 2 <= y <= 5 and dc <= 3.0:
                canvas[y][x] = white
            else:
                v = hash2(x, y // 2, 236) % 10
                canvas[y][x] = hi if v >= 8 else deep if v <= 1 else orange

    # Write 2x3 tiles 236..241
    for v in range(3):
        for u in range(2):
            slot = 236 + v * 2 + u
            ox, oy = (slot % 16) * 16, (slot // 16) * 16
            for py in range(16):
                for px in range(16):
                    terrain.putpixel((ox + px, oy + py), canvas[v * 16 + py][u * 16 + px])
    # Write legacy 1x1 preview tile 235 (downsampled 2x3 -> 16x16)
    ox, oy = (235 % 16) * 16, (235 // 16) * 16
    for py in range(16):
        for px in range(16):
            terrain.putpixel((ox + px, oy + py), canvas[py * 3][px * 2])

    terrain.save(TERRAIN_PATH, "PNG")
    print("Updated terrain.png Tigerskin Rug tiles 235 & 236..241 (0..234 & 242..255 untouched).")


# ---------------------------------------------------------------------------
# 19 Crisp Cutout Item Sprites (199..217) in Gridded 273x273 items.png
# ---------------------------------------------------------------------------

def update_item_sprites():
    items = Image.open(ITEMS_PATH).convert("RGBA")
    assert items.size == (273, 273)

    def put(slot: int, grid: list[str], pal: dict[str, tuple[int, int, int, int]]):
        ox, oy = 1 + (slot % 16) * 17, 1 + (slot // 16) * 17
        for y in range(16):
            for x in range(16):
                items.putpixel((ox + x, oy + y), pal.get(grid[y][x], (0, 0, 0, 0)))

    def feather(slot: int, o: str, d: str, m: str, h: str, q: str = "#EAE2D4"):
        put(slot, [
            "................",
            "...........ooo..",
            "..........omhho.",
            ".........omhhmo.",
            "........omhmmo..",
            ".......odmmmo...",
            "......odmmmo....",
            ".....odmmdo.....",
            "....odmmdo......",
            "...oqdddo.......",
            "..oqddoo........",
            "..oqoo..........",
            ".oqo............",
            ".oo.............",
            "................",
            "................",
        ], {"o": hex_rgb(o), "d": hex_rgb(d), "m": hex_rgb(m), "h": hex_rgb(h), "q": hex_rgb(q)})

    # 199: Tiger Pelt
    put(199, [
        "................",
        "....oooooooo....",
        "..oomhsmmmhsmo..",
        ".omsmmmhhmmmhmo.",
        ".omhmmmsssmmmmo.",
        ".oWmmmhsmmmhWwo.",
        ".oWsmmmhhmmmWwo.",
        ".omhmmsssssmmmo.",
        "..odsmmmmmmsdo..",
        "...oooddddooo...",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
    ], {"o": hex_rgb("#261408"), "d": hex_rgb("#9E4212"), "m": hex_rgb("#DF7224"), "h": hex_rgb("#F29A4E"), "s": hex_rgb("#1C1612"), "W": hex_rgb("#F6EFE2")})

    # 200: Tigerskin Rug item sprite
    put(200, [
        "......oooo......",
        ".....omWmmo.....",
        ".oo.omhmmhmo.oo.",
        "oWmoomsmmsmoomWo",
        "oommmhsmmhsmmmoo",
        "..ommmmmmmmmmo..",
        "..omsmmmmmmsmo..",
        "..omhmmmssmhmo..",
        "..omsmmmmmmsmo..",
        ".oommmhmmhsmmoo.",
        "oWmoomsmmsmoomWo",
        ".oo..ommmmo..oo.",
        "......osmo......",
        "......omso......",
        "......osoo......",
        "......oooo......",
    ], {"o": hex_rgb("#261408"), "m": hex_rgb("#DF7224"), "h": hex_rgb("#F29A4E"), "s": hex_rgb("#1C1612"), "W": hex_rgb("#F6EFE2")})

    # 201: Tiger Fang
    put(201, [
        "................",
        "........oooo....",
        ".......oWWWWo...",
        "......oWWwwWo...",
        "......oWwwwwo...",
        ".....oWwwwwo....",
        ".....oWwwwo.....",
        "....oWwwwo......",
        "....oWwwo.......",
        "...oWwwo........",
        "...oWwo.........",
        "...ooo..........",
        "................",
        "................",
        "................",
        "................",
    ], {"o": hex_rgb("#3C362C"), "W": hex_rgb("#FAF6EC"), "w": hex_rgb("#DCD3BF")})

    meat = [
        "................",
        ".....oooooo.....",
        "...oommhhmmoo...",
        "..omhmmmmhhmmo..",
        ".omhmmffmmhdmmo.",
        ".omhmmmffmmddmo.",
        ".odmmfmmmmdbbdo.",
        ".oddmmmmmmdbbdo.",
        "..oddmmmmddmdo..",
        "..oodddmmdddoo..",
        "...ooddddddoo...",
        ".....oooooo.....",
        "................",
        "................",
        "................",
        "................",
    ]
    def mp(o, d, m, h, f, b="#ECE4D0"):
        return {"o": hex_rgb(o), "d": hex_rgb(d), "m": hex_rgb(m), "h": hex_rgb(h), "f": hex_rgb(f), "b": hex_rgb(b)}

    put(202, meat, mp("#4A1E22", "#9A4A4C", "#CC787A", "#E8A2A4", "#F4DCD8"))  # Raw Rabbit
    put(203, meat, mp("#2C1608", "#683618", "#9A562B", "#C27A48", "#E2B888"))  # Cooked Rabbit

    # 204: Rabbit Pelt
    put(204, [
        "................",
        ".....oooooo.....",
        "...oommhhmmoo...",
        "..omhhmmmmhmmo..",
        "..ommmWWWWmmmo..",
        "..odmmWWWWmmdo..",
        "...odddmmmddo...",
        "....oooooooo....",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
    ], {"o": hex_rgb("#362214"), "d": hex_rgb("#68462C"), "m": hex_rgb("#8E6240"), "h": hex_rgb("#B2845C"), "W": hex_rgb("#EFE8DA")})

    put(205, meat, mp("#46241E", "#964C42", "#CC766A", "#EAA498", "#F4DFDA"))  # Raw Pheasant
    put(206, meat, mp("#2B1406", "#663214", "#984E22", "#C4703A", "#E6AC78"))  # Cooked Pheasant
    feather(207, "#2E1C0E", "#8A4A1E", "#C9822C", "#E8C248")                  # Pheasant Feather
    put(208, meat, mp("#421C18", "#8E4038", "#C26A5E", "#E2988C", "#F4DED6"))  # Raw Turkey
    put(209, meat, mp("#261004", "#622E10", "#9E4E1E", "#CC7232", "#EEB878"))  # Roast Turkey
    feather(210, "#1E140C", "#422E1E", "#7C522E", "#C48A42")                  # Turkey Feather
    feather(211, "#2A1610", "#686E78", "#C9522E", "#F08A54")                  # Songbird Feather (Robin)
    feather(212, "#380A0C", "#8A141A", "#CC262C", "#F0585C")                  # Crimson Feather (Cardinal)
    feather(213, "#0E2042", "#204C9A", "#3A7CE0", "#82B8FA")                  # Blue Jay Feather
    feather(214, "#3A3008", "#A89014", "#E6CC26", "#FAF078")                  # Golden Feather (Goldfinch)
    feather(215, "#0C0E14", "#1C202C", "#2E344A", "#525C7A", "#2C2E38")       # Black Feather (Crow)
    feather(216, "#0A0910", "#1E1A2E", "#382E54", "#486E66", "#2A2832")       # Raven Feather
    feather(217, "#2C1E12", "#68482C", "#B08A5E", "#ECE0C8")                  # Owl Feather

    items.save(ITEMS_PATH, "PNG")
    print("Updated items.png sprites 199..217 (0..198 & #4A4A52 grid untouched).")


# ---------------------------------------------------------------------------
# 66 Pitch-Shifted Mono PCM WAVs (11 species x idle/hurt/death x 2 variants)
# ---------------------------------------------------------------------------

def pitch_shift_wav(src: Path, dst: Path, rate_mul: float, gain: float = 0.9) -> None:
    with wave.open(str(src), "rb") as r:
        params = r.getparams()
        raw = r.readframes(params.nframes)
    assert params.sampwidth == 2, f"Expected 16-bit PCM WAV: {src}"
    samples = array.array("h")
    samples.frombytes(raw)
    if params.nchannels > 1:
        samples = array.array("h", samples[0::params.nchannels])
    out_len = max(64, int(round(len(samples) / rate_mul)))
    out = array.array("h", [0] * out_len)
    last = len(samples) - 1
    for i in range(out_len):
        pos = i * rate_mul
        idx = int(pos)
        frac = pos - idx
        s0 = samples[idx] if idx <= last else 0
        s1 = samples[idx + 1] if idx + 1 <= last else s0
        val = int(round((s0 + (s1 - s0) * frac) * gain))
        out[i] = max(-32767, min(32767, val))
    dst.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(dst), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(params.framerate)
        w.writeframes(out.tobytes())


def generate_audio():
    specs = {
        "tiger":     ("grizzly_bear", 0.92, 1.05, 0.85, 0.85),
        "rabbit":    ("desert_fox",   1.75, 1.90, 1.60, 0.70),
        "pheasant":  ("chicken",      0.86, 0.96, 0.82, 0.85),
        "turkey":    ("chicken",      0.66, 0.74, 0.62, 0.92),
        "robin":     ("chicken",      1.85, 1.98, 1.75, 0.62),
        "cardinal":  ("chicken",      2.05, 2.18, 1.92, 0.62),
        "blue_jay":  ("chicken",      1.68, 1.82, 1.58, 0.68),
        "goldfinch": ("chicken",      2.28, 2.42, 2.10, 0.58),
        "crow":      ("chicken",      0.78, 0.86, 0.72, 0.80),
        "raven":     ("chicken",      0.56, 0.64, 0.52, 0.85),
        "owl":       ("desert_fox",   0.62, 0.72, 0.58, 0.78),
    }
    count = 0
    for sp, (src_sp, r_idle, r_hurt, r_death, gain) in specs.items():
        for act, base_r in (("idle", r_idle), ("hurt", r_hurt), ("death", r_death)):
            for var in (0, 1):
                src = SOUNDS_DIR / src_sp / f"{act}-{var}.wav"
                dst = SOUNDS_DIR / sp / f"{act}-{var}.wav"
                pitch_shift_wav(src, dst, base_r * (0.96 if var == 0 else 1.04), gain)
                count += 1
    print(f"Generated {count} pitch-shifted mono 16-bit PCM WAV clips.")


def main() -> int:
    build_tiger()
    build_rabbit()
    build_pheasant()
    build_turkey()
    build_songbird("robin",     "#6E747E", "#D95F30", "#5C626C", "#545A64", "#E6A638", eye_ring=True, seed=400)
    build_songbird("cardinal",  "#C42228", "#DA3036", "#CC242A", "#9E1A20", "#E66A2C", crest=True, mask_hex="#181618", seed=420)
    build_songbird("blue_jay",  "#326ED6", "#EFECE4", "#3878E0", "#2858B8", "#20222A", crest=True, collar_hex="#1C1E26", wingbar_hex="#F4F6FA", seed=440)
    build_songbird("goldfinch", "#E8CC26", "#F2DA3C", "#EED22A", "#1C1A1C", "#E0B69C", cap_hex="#1A181A", wingbar_hex="#F6F4EA", seed=460)
    build_crow()
    build_raven()
    build_owl()
    update_tiger_rug_tiles()
    update_item_sprites()
    generate_audio()
    print("Done generating all 11 ecosystem mobs, rugs, sprites, and WAV clips.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
