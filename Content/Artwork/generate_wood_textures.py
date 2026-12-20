"""Pure-stdlib 16x16 pixel-art texture generator for MDSM's 8 new wood families.

Preserves:
  - Content/Blocks/terrain.png tiles 0..148 byte-for-byte (including Oak 4/5/6 and Cherry Leaves 148).
  - Content/Items/items.png (273x273, 17px stride) tiles 0..85, 87..138 and every #4A4A52 grid pixel byte-for-byte.

Allocates:
  - terrain.png tiles 149..211 (leaves 212..255 vacant transparent).
  - items.png tiles 139..170 (leaves 86 and 171..255 vacant transparent).
  - Writes Content/Artwork/wood_families_preview.png (4x contact sheet for inspection).
"""

from __future__ import annotations

import math
import struct
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TERRAIN_PATH = ROOT / "Content" / "Blocks" / "terrain.png"
ITEMS_PATH = ROOT / "Content" / "Items" / "items.png"
PREVIEW_PATH = ROOT / "Content" / "Artwork" / "wood_families_preview.png"

RGBA = tuple[int, int, int, int]
CLEAR: RGBA = (0, 0, 0, 0)
GRID: RGBA = (0x4A, 0x4A, 0x52, 255)


def hx(s: str, a: int = 255) -> RGBA:
    s = s.lstrip("#")
    return (int(s[0:2], 16), int(s[2:4], 16), int(s[4:6], 16), a)


def mix(c1: RGBA, c2: RGBA, t: float) -> RGBA:
    t = max(0.0, min(1.0, t))
    return (
        round(c1[0] + (c2[0] - c1[0]) * t),
        round(c1[1] + (c2[1] - c1[1]) * t),
        round(c1[2] + (c2[2] - c1[2]) * t),
        round(c1[3] + (c2[3] - c1[3]) * t),
    )


def h2(x: int, y: int, seed: int) -> float:
    n = (x * 374761393 + y * 668265263 + seed * 1442695041) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    n = n ^ (n >> 16)
    return (n & 0xFFFFFF) / float(0x1000000)


# ---------------- Pure-stdlib RGBA8 PNG reader/writer ----------------

def paeth(a: int, b: int, c: int) -> int:
    p = a + b - c
    pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
    return a if pa <= pb and pa <= pc else (b if pb <= pc else c)


def read_png(path: Path) -> tuple[int, int, bytearray]:
    raw = path.read_bytes()
    assert raw[:8] == b"\x89PNG\r\n\x1a\n", f"Not PNG: {path}"
    pos = 8
    w = h = 0
    idat = bytearray()
    while pos < len(raw):
        length = struct.unpack(">I", raw[pos : pos + 4])[0]
        tag = raw[pos + 4 : pos + 8]
        chunk = raw[pos + 8 : pos + 8 + length]
        pos += 12 + length
        if tag == b"IHDR":
            w, h, depth, ctype, comp, filt, inter = struct.unpack(">IIBBBBB", chunk)
            assert depth == 8 and ctype == 6 and inter == 0, f"Expected RGBA8 non-interlaced PNG: {path}"
        elif tag == b"IDAT":
            idat.extend(chunk)
        elif tag == b"IEND":
            break
    data = zlib.decompress(bytes(idat))
    stride = w * 4
    out = bytearray(w * h * 4)
    src = 0
    for y in range(h):
        filt = data[src]
        src += 1
        row_out = y * stride
        for x in range(stride):
            val = data[src + x]
            left = out[row_out + x - 4] if x >= 4 else 0
            up = out[row_out - stride + x] if y > 0 else 0
            ul = out[row_out - stride + x - 4] if (y > 0 and x >= 4) else 0
            if filt == 0:
                out[row_out + x] = val
            elif filt == 1:
                out[row_out + x] = (val + left) & 0xFF
            elif filt == 2:
                out[row_out + x] = (val + up) & 0xFF
            elif filt == 3:
                out[row_out + x] = (val + ((left + up) >> 1)) & 0xFF
            elif filt == 4:
                out[row_out + x] = (val + paeth(left, up, ul)) & 0xFF
            else:
                raise ValueError(f"Unknown filter {filt}")
        src += stride
    return w, h, out


def write_png(path: Path, w: int, h: int, pixels: bytearray) -> None:
    def chunk(tag: bytes, data: bytes) -> bytes:
        crc = zlib.crc32(tag + data) & 0xFFFFFFFF
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", crc)

    raw = bytearray()
    stride = w * 4
    for y in range(h):
        raw.append(0)
        raw.extend(pixels[y * stride : (y + 1) * stride])
    ihdr = struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b""))


def make_tile() -> list[RGBA]:
    return [CLEAR] * 256


def set_px(t: list[RGBA], x: int, y: int, c: RGBA) -> None:
    if 0 <= x < 16 and 0 <= y < 16:
        t[y * 16 + x] = c


def get_px(t: list[RGBA], x: int, y: int) -> RGBA:
    return t[y * 16 + x]


def blit_tile(atlas: bytearray, aw: int, ox: int, oy: int, tile: list[RGBA]) -> None:
    for y in range(16):
        row = ((oy + y) * aw + ox) * 4
        for x in range(16):
            c = tile[y * 16 + x]
            atlas[row + x * 4 : row + x * 4 + 4] = bytes(c)


def extract_tile(atlas: bytearray, aw: int, ox: int, oy: int) -> list[RGBA]:
    out = []
    for y in range(16):
        row = ((oy + y) * aw + ox) * 4
        for x in range(16):
            i = row + x * 4
            out.append((atlas[i], atlas[i + 1], atlas[i + 2], atlas[i + 3]))
    return out


# ---------------- Wood Palette Definitions ----------------

WOODS = [
    {
        "name": "maple", "seed": 110, "base": 149, "item_base": 139, "has_leaves": True,
        "bark": (hx("#433128"), hx("#5d4537"), hx("#765a48"), hx("#8c6e59")),
        "bark_style": "furrowed",
        "plank": (hx("#9c6838"), hx("#bc854d"), hx("#d29f66"), hx("#e2b67e")),
        "heart": (hx("#8c582e"), hx("#b07644"), hx("#cf9a62")),
        "leaf": (hx("#2c601c"), hx("#438328"), hx("#5fa136"), hx("#7ec048")),
        "leaf_style": "palmate",
        "door_style": "panel_window",
    },
    {
        "name": "sycamore", "seed": 220, "base": 157, "item_base": 143, "has_leaves": True,
        "bark": (hx("#5c4a39"), hx("#8d7f5e"), hx("#c4bca2"), hx("#dfd9c4")),
        "bark_style": "mottled",
        "plank": (hx("#a6987a"), hx("#c5b89a"), hx("#dcd2b8"), hx("#ede6d2")),
        "heart": (hx("#9a8b6a"), hx("#bfb08f"), hx("#ddd3b9")),
        "leaf": (hx("#3f6830"), hx("#588642"), hx("#74a356"), hx("#94be70")),
        "leaf_style": "airy",
        "door_style": "arch_pane",
    },
    {
        "name": "willow", "seed": 330, "base": 165, "item_base": 147, "has_leaves": True,
        "bark": (hx("#363526"), hx("#4d4c36"), hx("#676347"), hx("#7c7758")),
        "bark_style": "gnarled",
        "plank": (hx("#756e48"), hx("#948b5e"), hx("#b1a778"), hx("#c9bf90")),
        "heart": (hx("#68613d"), hx("#8a8156"), hx("#a99f72")),
        "leaf": (hx("#2d582b"), hx("#467a3e"), hx("#619b50"), hx("#84bc68")),
        "leaf_style": "weeping",
        "door_style": "slatted",
    },
    {
        "name": "cherry", "seed": 440, "base": 173, "item_base": 151, "has_leaves": False,
        "bark": (hx("#2e1c22"), hx("#462a31"), hx("#5e3b42"), hx("#c79aa2")),
        "bark_style": "lenticel",
        "plank": (hx("#b37476"), hx("#d19496"), hx("#e4b3b4"), hx("#f2cdcd")),
        "heart": (hx("#a86568"), hx("#cb8a8c"), hx("#e6b9ba")),
        "leaf": (hx("#9e4e68"), hx("#d47e9a"), hx("#f0adc4"), hx("#ffdce8")),
        "leaf_style": "cherry_sap",
        "door_style": "lattice",
    },
    {
        "name": "spruce", "seed": 550, "base": 180, "item_base": 155, "has_leaves": True,
        "bark": (hx("#2e2420"), hx("#47362e"), hx("#5d483c"), hx("#725848")),
        "bark_style": "flaky",
        "plank": (hx("#968870"), hx("#b3a48a"), hx("#cabca2"), hx("#ddd1b8")),
        "heart": (hx("#877860"), hx("#a8987e"), hx("#c6b89e")),
        "leaf": (hx("#183635"), hx("#24524e"), hx("#326d66"), hx("#488a7f")),
        "leaf_style": "spruce_needle",
        "door_style": "plank_iron",
    },
    {
        "name": "fir", "seed": 660, "base": 188, "item_base": 159, "has_leaves": True,
        "bark": (hx("#26201f"), hx("#3c3330"), hx("#524743"), hx("#685c56")),
        "bark_style": "deep_fissure",
        "plank": (hx("#876944"), hx("#a88459"), hx("#c29d70"), hx("#d8b688")),
        "heart": (hx("#775c3a"), hx("#9b7950"), hx("#bc976c")),
        "leaf": (hx("#18301d"), hx("#24482a"), hx("#326338"), hx("#47804c")),
        "leaf_style": "fir_needle",
        "door_style": "cross_brace",
    },
    {
        "name": "pine", "seed": 770, "base": 196, "item_base": 163, "has_leaves": True,
        "bark": (hx("#472a1d"), hx("#6b402a"), hx("#8e5839"), hx("#a86e4a")),
        "bark_style": "puzzle",
        "plank": (hx("#9e7234"), hx("#bf9048"), hx("#d9ac62"), hx("#ecc57e")),
        "heart": (hx("#8c622b"), hx("#b2843e"), hx("#d3a55c")),
        "leaf": (hx("#2e441c"), hx("#446228"), hx("#5d8036"), hx("#7ba048")),
        "leaf_style": "pine_tuft",
        "door_style": "diamond_win",
    },
    {
        "name": "larch", "seed": 880, "base": 204, "item_base": 167, "has_leaves": True,
        "bark": (hx("#381f1a"), hx("#563026"), hx("#754234"), hx("#905442")),
        "bark_style": "furrowed_red",
        "plank": (hx("#6e3a28"), hx("#8f4f38"), hx("#ab674c"), hx("#c28062")),
        "heart": (hx("#5e2f20"), hx("#82442e"), hx("#a25d42")),
        "leaf": (hx("#366622"), hx("#528e32"), hx("#70b242"), hx("#96d25e")),
        "leaf_style": "larch_needle",
        "door_style": "narrow_win",
    },
]


# ---------------- Tile Generators ----------------

def draw_log_side(w: dict) -> list[RGBA]:
    dk, sh, mid, hi = w["bark"]
    style = w["bark_style"]
    sd = w["seed"]
    t = make_tile()
    for y in range(16):
        for x in range(16):
            n = h2(x, y, sd)
            if style == "mottled":
                # Signature peeling sycamore camouflage plates (olive-tan, brown, pale cream)
                cell = h2(x // 3, y // 3, sd + 1)
                c2 = h2((x + 1) // 2, (y + 2) // 3, sd + 2)
                if cell > 0.64:
                    c = hi if n > 0.35 else mid
                elif cell > 0.38:
                    c = mid if c2 > 0.4 else sh
                elif cell > 0.16:
                    c = sh if n > 0.3 else dk
                else:
                    c = dk
                # Crisp dark edge where pale patches peel
                if x % 4 == 0 and n < 0.25:
                    c = mix(c, dk, 0.45)
            elif style == "lenticel":
                # Cherry mahogany bark with crisp horizontal pale lenticel dashes
                band = h2(0, y, sd + 3)
                c = sh if band < 0.35 else (mid if band < 0.8 else dk)
                if n < 0.22:
                    c = dk
                if y in (2, 5, 9, 12, 14) and ((x + y * 3) % 7 in (0, 1, 2)):
                    c = hi if (x + y * 3) % 7 != 2 else mix(mid, hi, 0.5)
                if y == 7 and x in (11, 12, 13):
                    c = hi
            elif style == "puzzle":
                # Scots/Ponderosa pine scaly russet plates with dark cracks
                ridge = ((x + (y // 4)) % 5 == 0) or (y % 5 == 0 and h2(x // 2, y, sd) < 0.55)
                if ridge:
                    c = dk
                else:
                    c = hi if n > 0.72 else (mid if n > 0.3 else sh)
            elif style == "flaky":
                # Spruce vertical flaky scales
                col = x % 4
                row_off = (x // 4) * 3
                if col == 0 or ((y + row_off) % 5 == 0 and col in (1, 2)):
                    c = dk if n < 0.7 else sh
                elif col == 1 and n > 0.5:
                    c = hi
                else:
                    c = mid if n > 0.38 else sh
            elif style == "gnarled":
                # Willow diagonal wavy ridges
                wob = (x + int(math.sin(y * 0.6) * 1.4)) % 4
                if wob == 0:
                    c = dk if n < 0.75 else sh
                elif wob == 1:
                    c = sh if n < 0.4 else mid
                elif wob == 2:
                    c = hi if n > 0.55 else mid
                else:
                    c = sh
            else:
                # Crisp vertical hardwood/conifer bark ridges
                col = x % 4
                if style == "deep_fissure":
                    col = x % 5
                if col == 0 or (col == 2 and h2(x, y // 2, sd + 4) < 0.25):
                    c = dk
                elif col == 1:
                    c = sh if n < 0.35 else mid
                elif col == 2:
                    c = hi if n > 0.62 else mid
                else:
                    c = mid if n > 0.45 else sh
            set_px(t, x, y, c)
    return t


def draw_log_top(w: dict) -> list[RGBA]:
    bdk, bsh, bmid, _ = w["bark"]
    hdk, hmid, hhi = w["heart"]
    sd = w["seed"] + 10
    t = make_tile()
    for y in range(16):
        for x in range(16):
            dx = max(abs(x - 7.5), abs(y - 7.5))
            if dx >= 6.8:
                c = bdk if (x + y) % 3 == 0 else bsh
            elif dx >= 5.8:
                c = bmid if h2(x, y, sd) > 0.4 else bsh
            elif dx >= 4.4:
                c = hdk if h2(x, y, sd) < 0.5 else hmid
            elif dx >= 3.2:
                c = hhi if h2(x, y, sd) > 0.3 else hmid
            elif dx >= 2.0:
                c = hmid if h2(x, y, sd) > 0.35 else hdk
            elif dx >= 0.9:
                c = hhi
            else:
                c = hdk
            set_px(t, x, y, c)
    return t


def draw_planks(w: dict) -> list[RGBA]:
    dk, sh, mid, hi = w["plank"]
    sd = w["seed"] + 20
    t = make_tile()
    # 4 crisp horizontal boards with subtle staggered end joints and natural grain
    joints = {0: 4, 1: 11, 2: 2, 3: 8}
    for y in range(16):
        band = y // 4
        row = y % 4
        jx = joints[band]
        for x in range(16):
            n = h2(x, y, sd)
            if row == 3:
                c = dk
            elif x == jx:
                c = sh if row == 0 else dk
            elif row == 0:
                c = hi if n > 0.35 else mid
            elif row == 1:
                c = mid if n > 0.25 else (hi if n > 0.85 else sh)
            else:
                c = sh if n < 0.42 else mid
            # Subtle horizontal grain streak
            if row in (1, 2) and h2(x // 3, y, sd + 1) > 0.78:
                c = mix(c, hi, 0.45)
            # Tiny nail pixel beside joint
            if row == 1 and x in ((jx + 1) % 16, (jx - 1) % 16) and (x + band) % 2 == 0:
                c = mix(dk, sh, 0.35)
            set_px(t, x, y, c)
    return t


def draw_leaves(w: dict) -> list[RGBA]:
    dk, sh, mid, hi = w["leaf"]
    style = w["leaf_style"]
    sd = w["seed"] + 30
    t = make_tile()
    if style == "palmate":
        # Maple broad palmate leaf clusters (crisp star-lobed look)
        for y in range(16):
            for x in range(16):
                n = h2(x, y, sd)
                lobe = (math.sin(x * 0.9) + math.cos(y * 0.9)) * 0.5 + (n - 0.5) * 0.8
                if lobe < -0.58:
                    c = CLEAR
                elif lobe < -0.15:
                    c = dk
                elif lobe < 0.22:
                    c = sh
                elif lobe < 0.58:
                    c = mid
                else:
                    c = hi
                set_px(t, x, y, c)
    elif style == "airy":
        # Sycamore airy open dappled leaves
        for y in range(16):
            for x in range(16):
                n = h2(x, y, sd)
                cl = math.sin(x * 0.78 + 1.0) * math.cos(y * 0.78) + (n - 0.5) * 0.9
                if n < 0.32 and cl < 0.25:
                    c = CLEAR
                elif cl < -0.2:
                    c = dk
                elif cl < 0.15:
                    c = sh
                elif cl < 0.48:
                    c = mid
                else:
                    c = hi
                set_px(t, x, y, c)
    elif style == "weeping":
        # Weeping Willow slender vertical hanging strands!
        for x in range(16):
            col_seed = h2(x, 0, sd + 1)
            active = (x % 2 == 0) or col_seed > 0.38
            gap_y = int(col_seed * 16)
            for y in range(16):
                n = h2(x, y, sd)
                if not active and n < 0.62:
                    c = CLEAR
                elif (y == gap_y or (y + 7) % 16 == gap_y) and n < 0.75:
                    c = CLEAR
                elif x % 3 == 0:
                    c = hi if y < 6 else mid
                elif y > 11:
                    c = sh if n > 0.3 else dk
                else:
                    c = mid if n > 0.45 else sh
                set_px(t, x, y, c)
    elif style == "spruce_needle":
        # Spruce deep blue-green drooping layered needles
        for y in range(16):
            for x in range(16):
                n = h2(x, y, sd)
                pat = ((x + y // 2) % 3)
                if n < 0.22 and y % 4 == 3:
                    c = CLEAR
                elif pat == 0 and y % 3 == 0:
                    c = hi
                elif y % 4 == 0:
                    c = mid
                elif n < 0.38:
                    c = dk
                else:
                    c = sh
                set_px(t, x, y, c)
    elif style == "fir_needle":
        # Fir dense symmetrical dark forest-green needles
        for y in range(16):
            for x in range(16):
                n = h2(x, y, sd)
                if n < 0.14:
                    c = CLEAR
                elif (x + y * 2) % 5 == 0 and n > 0.35:
                    c = hi
                elif (x * 2 + y) % 4 == 0:
                    c = mid
                elif n < 0.36:
                    c = dk
                else:
                    c = sh
                set_px(t, x, y, c)
    elif style == "pine_tuft":
        # Pine radiating tufted olive-green needle bursts
        centers = [(4, 4), (12, 5), (5, 12), (12, 12)]
        for y in range(16):
            for x in range(16):
                best_d = 99.0
                for cx, cy in centers:
                    dx = min(abs(x - cx), 16 - abs(x - cx))
                    dy = min(abs(y - cy), 16 - abs(y - cy))
                    best_d = min(best_d, math.hypot(dx, dy))
                n = h2(x, y, sd)
                if best_d > 4.2 and n < 0.72:
                    c = CLEAR
                elif best_d < 1.8:
                    c = dk
                elif best_d < 2.8:
                    c = sh if n < 0.55 else mid
                elif n > 0.55:
                    c = hi
                else:
                    c = mid
                set_px(t, x, y, c)
    else:
        # Larch feathery soft bright-green deciduous needles
        for y in range(16):
            for x in range(16):
                n = h2(x, y, sd)
                sprig = (x - y) % 4
                if sprig == 0 and n < 0.65:
                    c = CLEAR
                elif n < 0.25:
                    c = CLEAR
                elif sprig == 1:
                    c = hi if n > 0.38 else mid
                elif sprig == 2:
                    c = mid if n > 0.3 else sh
                else:
                    c = dk if n < 0.45 else sh
                set_px(t, x, y, c)
    return t


def draw_door_lower(w: dict) -> list[RGBA]:
    dk, sh, mid, hi = w["plank"]
    hinge = hx("#3e434d")
    knob = hx("#d9b44a")
    knob_dk = hx("#8f7222")
    t = make_tile()
    for y in range(16):
        for x in range(16):
            if x in (0, 15) or y == 15:
                c = dk
            elif x in (1, 14) or y in (0, 14):
                c = sh
            elif x in (2, 13) or y in (1, 13):
                c = hi
            elif x in (3, 12) or y in (2, 12):
                c = dk
            else:
                # Recessed interior panel matching wood species
                if w["door_style"] == "slatted":
                    c = sh if x % 3 == 0 else mid
                elif w["door_style"] == "cross_brace":
                    c = dk if (x - 4 == y - 3 or 11 - x == y - 3) else (sh if (x + y) % 4 == 0 else mid)
                else:
                    c = hi if (x in (4, 5) and y in (3, 4)) else (sh if y > 9 or x > 9 else mid)
            set_px(t, x, y, c)
    # Hinges on left edge, handle plate on right
    for hy in (3, 4, 11, 12):
        set_px(t, 0, hy, hinge)
        set_px(t, 1, hy, mix(hinge, hx("#6b7280"), 0.5))
    set_px(t, 12, 1, knob)
    set_px(t, 13, 1, knob)
    set_px(t, 12, 2, knob_dk)
    set_px(t, 13, 2, knob_dk)
    return t


def draw_door_upper(w: dict) -> list[RGBA]:
    dk, sh, mid, hi = w["plank"]
    hinge = hx("#3e434d")
    t = make_tile()
    style = w["door_style"]
    for y in range(16):
        for x in range(16):
            if x in (0, 15) or y == 0:
                c = dk
            elif x in (1, 14) or y in (1, 15):
                c = sh
            elif x in (2, 13) or y in (2, 14):
                c = hi
            elif x in (3, 12) or y in (3, 13):
                c = dk
            else:
                # Distinct window cutout per species
                hole = False
                if style == "panel_window":
                    hole = (4 <= x <= 11 and 4 <= y <= 10) and not (x in (7, 8) and y == 7)
                    if 4 <= x <= 11 and 4 <= y <= 10 and (x == 7 or y == 7):
                        hole = False
                elif style == "arch_pane":
                    hole = (4 <= x <= 11 and 5 <= y <= 11) or (5 <= x <= 10 and y == 4)
                elif style == "slatted":
                    hole = (4 <= x <= 11 and 4 <= y <= 11) and (x % 3 != 0)
                elif style == "lattice":
                    hole = (4 <= x <= 11 and 4 <= y <= 11) and not ((x + y) % 4 == 0)
                elif style == "plank_iron":
                    hole = (5 <= x <= 10 and 4 <= y <= 8)
                elif style == "cross_brace":
                    hole = (4 <= x <= 11 and 4 <= y <= 10) and not (x == y or x + y == 15)
                elif style == "diamond_win":
                    hole = abs(x - 7.5) + abs(y - 7.5) <= 3.6
                else:  # narrow_win
                    hole = (6 <= x <= 9 and 4 <= y <= 11)
                c = CLEAR if hole else (mid if (x + y) % 3 else sh)
            set_px(t, x, y, c)
    for hy in (4, 5, 11, 12):
        set_px(t, 0, hy, hinge)
        set_px(t, 1, hy, mix(hinge, hx("#6b7280"), 0.5))
    return t


def draw_trapdoor(w: dict) -> list[RGBA]:
    dk, sh, mid, hi = w["plank"]
    iron = hx("#434852")
    t = make_tile()
    for y in range(16):
        for x in range(16):
            if x in (0, 15) or y in (0, 15):
                c = dk
            elif x in (1, 14) or y in (1, 14):
                c = hi if (x == 1 or y == 1) else sh
            elif x in (2, 13) or y in (2, 13):
                c = mid
            elif (3 <= x <= 6 and 3 <= y <= 6) or (9 <= x <= 12 and 3 <= y <= 6) or (3 <= x <= 6 and 9 <= y <= 12) or (9 <= x <= 12 and 9 <= y <= 12):
                c = CLEAR
            elif x in (7, 8) or y in (7, 8):
                c = sh if (x == 8 or y == 8) else hi
            else:
                c = dk
            set_px(t, x, y, c)
    # Iron corner hinges & pull ring
    for p in ((0, 3), (0, 4), (0, 11), (0, 12), (14, 7), (14, 8)):
        set_px(t, p[0], p[1], iron)
    return t


def draw_sapling(w: dict) -> list[RGBA]:
    bdk, bsh, bmid, _ = w["bark"]
    ldk, lsh, lmid, lhi = w["leaf"]
    style = w["leaf_style"]
    t = make_tile()
    if style in ("spruce_needle", "fir_needle", "pine_tuft", "larch_needle"):
        # Conifer sapling silhouette
        for y in range(11, 16):
            set_px(t, 7, y, bsh)
            set_px(t, 8, y, bdk)
        rows = [
            (2, 7, 8), (3, 7, 8),
            (4, 6, 9), (5, 5, 10),
            (6, 6, 9), (7, 4, 11),
            (8, 5, 10), (9, 3, 12),
            (10, 4, 11), (11, 5, 10),
        ]
        for y, x0, x1 in rows:
            for x in range(x0, x1 + 1):
                c = lhi if x == x0 or y <= 3 else (lmid if x < (x0 + x1) // 2 + 1 else (lsh if y < 10 else ldk))
                if style == "larch_needle" and (x + y) % 4 == 0 and x in (x0, x1):
                    continue
                set_px(t, x, y, c)
    elif style == "weeping":
        # Drooping miniature willow sapling
        for y in range(6, 16):
            set_px(t, 7, y, bmid if y < 12 else bsh)
            if y >= 10:
                set_px(t, 8, y, bdk)
        for x, y0, y1 in [(4, 5, 11), (5, 3, 9), (6, 2, 7), (7, 2, 6), (8, 2, 6), (9, 2, 7), (10, 3, 9), (11, 5, 12)]:
            for y in range(y0, y1 + 1):
                c = lhi if y < 5 else (lmid if y < 8 else (lsh if y < 11 else ldk))
                set_px(t, x, y, c)
    else:
        # Broadleaf / cherry sapling
        for y in range(9, 16):
            set_px(t, 7, y, bmid)
            set_px(t, 8, y, bdk)
        set_px(t, 6, 10, bsh)
        set_px(t, 9, 9, bdk)
        for y in range(2, 10):
            for x in range(3, 13):
                d = math.hypot(x - 7.5, (y - 5.5) * 1.1)
                n = h2(x, y, w["seed"] + 99)
                if d <= 4.1 or (d <= 4.8 and n > 0.55):
                    c = lhi if (y <= 4 and x <= 8) else (lmid if y <= 6 else (lsh if x <= 9 else ldk))
                    set_px(t, x, y, c)
    return t


# ---------------- Item Sprite Generators (16x16 with crisp dark-tinted outline) ----------------

def outline_sprite(t: list[RGBA], out_c: RGBA) -> list[RGBA]:
    res = list(t)
    for y in range(16):
        for x in range(16):
            if t[y * 16 + x][3] != 0:
                continue
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                nx, ny = x + dx, y + dy
                if 0 <= nx < 16 and 0 <= ny < 16 and t[ny * 16 + nx][3] >= 128:
                    res[y * 16 + x] = out_c
                    break
    return res


def draw_door_item(w: dict) -> list[RGBA]:
    dk, sh, mid, hi = w["plank"]
    knob = hx("#e6c453")
    upper = draw_door_upper(w)
    lower = draw_door_lower(w)
    t = make_tile()
    # Clean centered 8x14 door silhouette representing both halves!
    for y in range(1, 15):
        src = upper if y < 8 else lower
        sy = (y - 1) * 2 if y < 8 else (y - 8) * 2
        for x in range(4, 12):
            sx = (x - 4) * 2
            c = src[sy * 16 + sx]
            if x in (4, 11) or y in (1, 14):
                c = dk
            elif y == 8:
                c = sh
            elif c[3] == 0:
                c = hx("#cfe8f7")  # subtle glass/window glint inside mini icon
            set_px(t, x, y, c)
    set_px(t, 10, 8, knob)
    return outline_sprite(t, mix(dk, hx("#181210"), 0.55))


def draw_trapdoor_item(w: dict) -> list[RGBA]:
    dk, sh, mid, hi = w["plank"]
    iron = hx("#434852")
    t = make_tile()
    # Crisp 12x12 isometric-ish framed trapdoor sprite
    for y in range(3, 13):
        for x in range(2, 14):
            if x in (2, 13) or y in (3, 12):
                c = dk
            elif x in (3, 12) or y in (4, 11):
                c = hi if (x == 3 or y == 4) else sh
            elif (4 <= x <= 6 or 9 <= x <= 11) and (5 <= y <= 6 or 9 <= y <= 10):
                c = CLEAR
            elif x in (7, 8) or y in (7, 8):
                c = mid
            else:
                c = sh
            set_px(t, x, y, c)
    set_px(t, 2, 5, iron)
    set_px(t, 2, 10, iron)
    set_px(t, 12, 8, iron)
    return outline_sprite(t, mix(dk, hx("#181210"), 0.55))


def draw_sign_item(w: dict) -> list[RGBA]:
    dk, sh, mid, hi = w["plank"]
    text_c = mix(dk, hx("#201812"), 0.5)
    t = make_tile()
    # Post
    for y in range(9, 15):
        set_px(t, 7, y, sh)
        set_px(t, 8, y, dk)
    # Sign board
    for y in range(2, 10):
        for x in range(2, 14):
            if x in (2, 13) or y in (2, 9):
                c = dk
            elif y == 3:
                c = hi
            elif y == 8:
                c = sh
            else:
                c = mid
            set_px(t, x, y, c)
    # Subtle pixel lines of "text"
    for x in (4, 5, 6, 8, 9, 10, 11):
        set_px(t, x, 5, text_c)
    for x in (4, 5, 7, 8, 9):
        set_px(t, x, 7, text_c)
    return outline_sprite(t, mix(dk, hx("#181210"), 0.55))


def main() -> None:
    tw, th, terrain = read_png(TERRAIN_PATH)
    assert tw == 256 and th == 256, f"Unexpected terrain size {tw}x{th}"
    iw, ih, items = read_png(ITEMS_PATH)
    assert iw == 273 and ih == 273, f"Unexpected items size {iw}x{ih}"

    # Verify target slots are currently vacant before writing (safety guard).
    for tile in range(149, 212):
        ox, oy = (tile % 16) * 16, (tile // 16) * 16
        for px in extract_tile(terrain, tw, ox, oy):
            assert px[3] == 0, f"Terrain tile {tile} is not empty!"
    for tile in range(139, 171):
        ox, oy = 1 + (tile % 16) * 17, 1 + (tile // 16) * 17
        for px in extract_tile(items, iw, ox, oy):
            assert px[3] == 0, f"Item tile {tile} is not empty!"

    preview_rows: list[tuple[str, list[list[RGBA]]]] = []
    for w in WOODS:
        b = w["base"]
        log_s = draw_log_side(w)
        log_t = draw_log_top(w)
        plank = draw_planks(w)
        door_l = draw_door_lower(w)
        door_u = draw_door_upper(w)
        trap = draw_trapdoor(w)
        sap = draw_sapling(w)

        if w["has_leaves"]:
            leaves = draw_leaves(w)
            tiles = [log_s, log_t, plank, leaves, door_l, door_u, trap, sap]
        else:
            leaves = extract_tile(terrain, tw, (148 % 16) * 16, (148 // 16) * 16)
            tiles = [log_s, log_t, plank, door_l, door_u, trap, sap]

        for i, tile in enumerate(tiles):
            tid = b + i
            blit_tile(terrain, tw, (tid % 16) * 16, (tid // 16) * 16, tile)

        ib = w["item_base"]
        it_door = draw_door_item(w)
        it_trap = draw_trapdoor_item(w)
        it_sign = draw_sign_item(w)
        it_sap = sap
        it_list = [it_door, it_trap, it_sign, it_sap]
        for i, sprite in enumerate(it_list):
            tid = ib + i
            blit_tile(items, iw, 1 + (tid % 16) * 17, 1 + (tid // 16) * 17, sprite)

        preview_rows.append((w["name"], [log_s, log_t, plank, leaves, door_u, door_l, trap, sap, it_door, it_trap, it_sign, it_sap]))

    # Re-verify every #4A4A52 grid pixel in items.png is untouched.
    for y in range(ih):
        for x in range(iw):
            if x % 17 == 0 or y % 17 == 0:
                idx = (y * iw + x) * 4
                assert tuple(items[idx : idx + 4]) == GRID, f"Grid line damaged at ({x},{y})"

    write_png(TERRAIN_PATH, tw, th, terrain)
    write_png(ITEMS_PATH, iw, ih, items)

    # Render magnified 4x contact sheet (12 cols x 8 rows) on dark neutral checkerboard.
    scale = 4
    cell = 16 * scale + 6
    pw, ph = 12 * cell + 8, len(preview_rows) * cell + 8
    prev = bytearray(bytes(hx("#2a2f38")) * (pw * ph))
    for r, (name, tiles) in enumerate(preview_rows):
        for c, tile in enumerate(tiles):
            ox, oy = 4 + c * cell + 3, 4 + r * cell + 3
            for y in range(16):
                for x in range(16):
                    bg = hx("#3a404c") if ((x + y) & 1) == 0 else hx("#323742")
                    col = tile[y * 16 + x]
                    if col[3] == 0:
                        col = bg
                    for sy in range(scale):
                        for sx in range(scale):
                            pi = ((oy + y * scale + sy) * pw + (ox + x * scale + sx)) * 4
                            prev[pi : pi + 4] = bytes(col)
    write_png(PREVIEW_PATH, pw, ph, prev)
    print(f"Updated terrain.png (149..211), items.png (139..170), and wrote {PREVIEW_PATH.relative_to(ROOT)} ({pw}x{ph}).")


if __name__ == "__main__":
    main()
