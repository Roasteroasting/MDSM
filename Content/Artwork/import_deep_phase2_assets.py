"""Import Phase 2 deep progression artwork into terrain-2.png and items-2.png.

Pure Python stdlib (no Pillow required), matching build_player_model.py and
generate_terrain_overhaul.py conventions.

Sources:
  - Content/Artwork/deep-ingots-source.png (generated via image-generator subagent)
  - Exact classic Beta 1.7.3 gear silhouettes from Content/Items/items.png (Diamond tools/armor)
  - Exact host-rock base tiles from Content/Blocks/terrain.png:
      0: Stone (3), 1: Limestone (242), 2: Slate (244), 3: Granite (246), 4: Basalt (248), 5: Marble (250)

Outputs:
  - Content/Blocks/terrain-2.png  (local slots 16..45 = global 272..301; preserves 0..15, keeps 46..255 transparent)
  - Content/Items/items-2.png     (273x273 gridded #4A4A52; slots 0..50 populated, 51..255 strictly transparent)
  - Content/Artwork/deep-ores-preview.png
  - Content/Artwork/deep-items-preview.png
"""

from __future__ import annotations

import struct
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
ART_DIR = ROOT / "Content" / "Artwork"
TERRAIN_PATH = ROOT / "Content" / "Blocks" / "terrain.png"
TERRAIN2_PATH = ROOT / "Content" / "Blocks" / "terrain-2.png"
ITEMS_PATH = ROOT / "Content" / "Items" / "items.png"
ITEMS2_PATH = ROOT / "Content" / "Items" / "items-2.png"
INGOT_SRC_PATH = ART_DIR / "deep-ingots-source.png"
ORES_PREVIEW_PATH = ART_DIR / "deep-ores-preview.png"
ITEMS_PREVIEW_PATH = ART_DIR / "deep-items-preview.png"

GRID_COLOR = (0x4A, 0x4A, 0x52, 255)
STRIDE = 17
MARGIN = 1
ITEMS_SIZE = 273

HOST_TILES = [
    ("stone", 3),
    ("limestone", 242),
    ("slate", 244),
    ("granite", 246),
    ("basalt", 248),
    ("marble", 250),
]

REF_GEAR_SLOTS = {
    "pickaxe": 23,
    "axe": 24,
    "sword": 25,
    "shovel": 26,
    "hoe": 43,
    "helmet": 65,
    "chestplate": 66,
    "leggings": 67,
    "boots": 68,
}
GEAR_ORDER = ["pickaxe", "axe", "sword", "shovel", "hoe", "helmet", "chestplate", "leggings", "boots"]

TIER_PALETTES = {
    "titanium": {
        "metal": [
            (48, 66, 78, 255),
            (116, 146, 162, 255),
            (178, 206, 218, 255),
            (218, 238, 245, 255),
            (248, 253, 255, 255),
        ],
        "handle": [
            (60, 40, 22, 255),
            (114, 80, 46, 255),
            (156, 114, 68, 255),
        ],
        "accent": None,
    },
    "hardened_steel": {
        "metal": [
            (24, 31, 36, 255),
            (48, 60, 68, 255),
            (74, 92, 102, 255),
            (108, 130, 140, 255),
            (158, 184, 194, 255),
        ],
        "handle": [
            (38, 28, 20, 255),
            (74, 54, 38, 255),
            (104, 78, 56, 255),
        ],
        "accent": None,
    },
    "tantalum": {
        "metal": [
            (40, 26, 62, 255),
            (74, 50, 116, 255),
            (114, 82, 166, 255),
            (158, 124, 214, 255),
            (226, 206, 252, 255),
        ],
        "handle": [
            (34, 30, 40, 255),
            (62, 54, 74, 255),
            (92, 82, 108, 255),
        ],
        "accent": None,
    },
    "tungsten_carbide": {
        "metal": [
            (26, 20, 19, 255),
            (54, 42, 39, 255),
            (84, 68, 63, 255),
            (126, 98, 86, 255),
            (196, 152, 128, 255),
        ],
        "handle": [
            (24, 26, 30, 255),
            (52, 54, 60, 255),
            (82, 84, 92, 255),
        ],
        "accent": (166, 118, 92, 255),
    },
    "thc": {
        "metal": [
            (22, 6, 10, 255),
            (56, 14, 22, 255),
            (102, 28, 26, 255),
            (188, 66, 22, 255),
            (255, 224, 108, 255),
        ],
        "handle": [
            (22, 14, 24, 255),
            (46, 28, 48, 255),
            (84, 46, 72, 255),
        ],
        "accent": (255, 168, 36, 255),
    },
}

TIER_ORDER = ["titanium", "hardened_steel", "tantalum", "tungsten_carbide", "thc"]

ORE_SPECS = [
    (
        "titanium",
        [
            (38, 56, 68, 255),
            (108, 138, 156, 255),
            (172, 204, 218, 255),
            (220, 240, 248, 255),
            (250, 254, 255, 255),
        ],
        [
            "................",
            "..o23o..........",
            "..1341..........",
            "...o1o....o34o..",
            "..........123o..",
            ".....o2o..o1o...",
            "....o232o.......",
            "....1341o.......",
            ".....o1o....o2o.",
            ".o3o........231.",
            ".142o......o34o.",
            ".o121o.....o1o..",
            "...oo..o23o.....",
            ".......1341.....",
            ".......o12o.....",
            "................",
        ],
    ),
    (
        "molybdenum",
        [
            (24, 34, 48, 255),
            (52, 74, 100, 255),
            (84, 112, 144, 255),
            (126, 158, 192, 255),
            (176, 206, 232, 255),
        ],
        [
            "................",
            "......o23o......",
            ".....o1241......",
            "..o1o.o11o..o2o.",
            ".o23o......o231.",
            ".o12o..oo..o12o.",
            ".......13o..oo..",
            "...o23o142o.....",
            "..o1341.oo..o3o.",
            "..o112o....o121.",
            "....oo..o2o.o1o.",
            ".o2o...o231o....",
            ".131o..o112o....",
            ".o1o....ooo.....",
            "................",
            "................",
        ],
    ),
    (
        "tantalum",
        [
            (36, 20, 56, 255),
            (78, 48, 122, 255),
            (118, 82, 174, 255),
            (164, 126, 222, 255),
            (226, 204, 255, 255),
        ],
        [
            "................",
            ".o23o...........",
            ".1341o....o23o..",
            ".o12o....o1341o.",
            ".........o122o..",
            "....o232o..oo...",
            "...o13421o......",
            "...o1211o...o3o.",
            "....ooo....o241.",
            "..o2o..o2o.o12o.",
            ".o231..132o.oo..",
            ".o141o.o12o.....",
            "..oo...ooo..o2o.",
            "...........o131.",
            "...........o12o.",
            "................",
        ],
    ),
    (
        "tungsten",
        [
            (20, 14, 14, 255),
            (54, 42, 38, 255),
            (88, 70, 64, 255),
            (136, 102, 86, 255),
            (206, 158, 128, 255),
        ],
        [
            "................",
            "..o232o.........",
            "..13431o...o22o.",
            "..1221o...o1341.",
            "...ooo....o122o.",
            "......o22o.ooo..",
            ".....o1342o.....",
            ".o3o.o1221o.o2o.",
            ".141o.oooo.o231.",
            ".122o......1341.",
            ".ooo..o23o.o11o.",
            ".....o1342o.....",
            ".....o1221o.....",
            "......oooo......",
            "................",
            "................",
        ],
    ),
    (
        "hafnium",
        [
            (28, 6, 10, 255),
            (116, 24, 22, 255),
            (208, 74, 18, 255),
            (248, 168, 36, 255),
            (255, 242, 156, 255),
        ],
        [
            "................",
            "...o3o....o12o..",
            "..o242o..o1341o.",
            ".o13431o.o2431..",
            "..o121o...o12o..",
            "...ooo..o2o.oo..",
            ".......o242o....",
            "..o2o..13431o...",
            ".o132o.o121o.o1.",
            ".o2441o.ooo.o24o",
            "..1331o.....o341",
            "..o12o..o2o.o12o",
            "...oo..o141o.oo.",
            ".......o231o....",
            "........ooo.....",
            "................",
        ],
    ),
]


class Img:
    def __init__(self, w: int, h: int, data: bytearray | None = None):
        self.w = w
        self.h = h
        self.data = data if data is not None else bytearray(w * h * 4)

    def get(self, x: int, y: int) -> tuple[int, int, int, int]:
        i = (y * self.w + x) * 4
        return (self.data[i], self.data[i + 1], self.data[i + 2], self.data[i + 3])

    def set(self, x: int, y: int, c: tuple[int, int, int, int]) -> None:
        i = (y * self.w + x) * 4
        self.data[i] = c[0]
        self.data[i + 1] = c[1]
        self.data[i + 2] = c[2]
        self.data[i + 3] = c[3]

    def crop(self, x0: int, y0: int, w: int, h: int) -> Img:
        out = Img(w, h)
        for y in range(h):
            src_start = ((y0 + y) * self.w + x0) * 4
            dst_start = y * w * 4
            out.data[dst_start : dst_start + w * 4] = self.data[src_start : src_start + w * 4]
        return out

    def paste(self, src: Img, ox: int, oy: int, alpha_blend: bool = False) -> None:
        for y in range(src.h):
            for x in range(src.w):
                c = src.get(x, y)
                if alpha_blend and c[3] == 0:
                    continue
                self.set(ox + x, oy + y, c)

    def copy(self) -> Img:
        return Img(self.w, self.h, bytearray(self.data))

    def resize_nearest(self, nw: int, nh: int) -> Img:
        out = Img(nw, nh)
        for y in range(nh):
            sy = min(self.h - 1, (y * self.h) // nh)
            for x in range(nw):
                sx = min(self.w - 1, (x * self.w) // nw)
                out.set(x, y, self.get(sx, sy))
        return out


def read_png(path: Path) -> Img:
    raw = path.read_bytes()
    assert raw[:8] == b"\x89PNG\r\n\x1a\n", f"Not a PNG: {path}"
    pos = 8
    idat = bytearray()
    w = h = 0
    while pos < len(raw):
        ln = struct.unpack(">I", raw[pos : pos + 4])[0]
        tag = raw[pos + 4 : pos + 8]
        chunk = raw[pos + 8 : pos + 8 + ln]
        pos += 12 + ln
        if tag == b"IHDR":
            w, h, bd, ct = struct.unpack(">IIBB", chunk[:10])
            assert bd == 8 and ct == 6, f"Expected RGBA8 PNG in {path}, got bd={bd} ct={ct}"
        elif tag == b"IDAT":
            idat.extend(chunk)
    buf = zlib.decompress(bytes(idat))
    stride = w * 4
    out = bytearray(w * h * 4)

    def paeth(a: int, b: int, c: int) -> int:
        p = a + b - c
        pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
        return a if pa <= pb and pa <= pc else (b if pb <= pc else c)

    src = 0
    for y in range(h):
        ft = buf[src]
        src += 1
        row = y * stride
        for x in range(stride):
            v = buf[src]
            src += 1
            a = out[row + x - 4] if x >= 4 else 0
            b = out[row - stride + x] if y > 0 else 0
            c = out[row - stride + x - 4] if (y > 0 and x >= 4) else 0
            if ft == 0:
                val = v
            elif ft == 1:
                val = (v + a) & 255
            elif ft == 2:
                val = (v + b) & 255
            elif ft == 3:
                val = (v + ((a + b) >> 1)) & 255
            elif ft == 4:
                val = (v + paeth(a, b, c)) & 255
            else:
                raise ValueError(f"Unsupported PNG filter {ft}")
            out[row + x] = val
    return Img(w, h, out)


def write_png(path: Path, img: Img) -> None:
    def chunk(tag: bytes, data: bytes) -> bytes:
        crc = zlib.crc32(tag + data) & 0xFFFFFFFF
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", crc)

    raw_rows = bytearray()
    stride = img.w * 4
    for y in range(img.h):
        raw_rows.append(0)
        raw_rows.extend(img.data[y * stride : (y + 1) * stride])
    ihdr = struct.pack(">IIBBBBB", img.w, img.h, 8, 6, 0, 0, 0)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(bytes(raw_rows), 9)) + chunk(b"IEND", b""))


def grid_pos(slot: int) -> tuple[int, int]:
    return (MARGIN + (slot % 16) * STRIDE, MARGIN + (slot // 16) * STRIDE)


def packed_pos(slot: int) -> tuple[int, int]:
    return ((slot % 16) * 16, (slot // 16) * 16)


def extract_ingot_sprites(src_path: Path) -> list[Img]:
    img = read_png(src_path)
    bg_r, bg_g, bg_b, _ = img.get(8, 8)

    def is_bg(r: int, g: int, b: int) -> bool:
        return abs(r - bg_r) + abs(g - bg_g) + abs(b - bg_b) < 42

    col_has_fg = []
    for x in range(img.w):
        fg = False
        for y in range(img.h // 4, (3 * img.h) // 4):
            r, g, b, _ = img.get(x, y)
            if not is_bg(r, g, b):
                fg = True
                break
        col_has_fg.append(fg)

    spans = []
    in_span = False
    start = 0
    for x, fg in enumerate(col_has_fg):
        if fg and not in_span:
            start = x
            in_span = True
        elif not fg and in_span:
            if x - start > 20:
                spans.append((start, x))
            in_span = False
    if in_span and img.w - start > 20:
        spans.append((start, img.w))

    if len(spans) != 6:
        raise RuntimeError(f"Expected 6 ingot blobs in {src_path}, found {len(spans)}: {spans}")

    sprites: list[Img] = []
    for x0, x1 in spans:
        y0, y1 = img.h, 0
        for y in range(img.h):
            for x in range(x0, x1):
                r, g, b, _ = img.get(x, y)
                if not is_bg(r, g, b):
                    if y < y0:
                        y0 = y
                    if y + 1 > y1:
                        y1 = y + 1
        cw, ch = x1 - x0, y1 - y0
        crop = img.crop(x0, y0, cw, ch)
        # Keep authentic ingot proportions inside 16x16 with transparent 1px margin
        target_w = 14
        target_h = max(8, min(14, round(target_w * ch / cw)))
        small = Img(target_w, target_h)
        for ty in range(target_h):
            sy = min(ch - 1, int((ty + 0.5) * ch / target_h))
            for tx in range(target_w):
                sx = min(cw - 1, int((tx + 0.5) * cw / target_w))
                r, g, b, _ = crop.get(sx, sy)
                small.set(tx, ty, (0, 0, 0, 0) if is_bg(r, g, b) else (r, g, b, 255))

        tile = Img(16, 16)
        tile.paste(small, (16 - target_w) // 2, (16 - target_h) // 2)
        # Keep only the largest 4-connected component to eliminate JPEG edge specks.
        visited = [[False] * 16 for _ in range(16)]
        best_comp = []
        for sy in range(16):
            for sx in range(16):
                if visited[sy][sx] or tile.get(sx, sy)[3] == 0:
                    continue
                comp = []
                stack = [(sx, sy)]
                visited[sy][sx] = True
                while stack:
                    cx, cy = stack.pop()
                    comp.append((cx, cy))
                    for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                        nx, ny = cx + dx, cy + dy
                        if 0 <= nx < 16 and 0 <= ny < 16 and not visited[ny][nx] and tile.get(nx, ny)[3] != 0:
                            visited[ny][nx] = True
                            stack.append((nx, ny))
                if len(comp) > len(best_comp):
                    best_comp = comp
        keep = set(best_comp)
        for sy in range(16):
            for sx in range(16):
                if (sx, sy) not in keep:
                    tile.set(sx, sy, (0, 0, 0, 0))
        sprites.append(tile)
    return sprites


def recolor_gear_sprite(ref: Img, kind: str, tier_name: str) -> Img:
    pal = TIER_PALETTES[tier_name]
    metal = pal["metal"]
    handle = pal["handle"]
    accent = pal["accent"]
    is_armor = kind in ("helmet", "chestplate", "leggings", "boots")

    out = Img(16, 16)

    def is_handle(r: int, g: int, b: int) -> bool:
        return (not is_armor) and (r > b + 15)

    metal_lums = []
    handle_lums = []
    for y in range(16):
        for x in range(16):
            r, g, b, a = ref.get(x, y)
            if a < 128:
                continue
            lum = 0.299 * r + 0.587 * g + 0.114 * b
            if is_handle(r, g, b):
                handle_lums.append(lum)
            else:
                metal_lums.append(lum)

    m_min, m_max = (min(metal_lums), max(metal_lums)) if metal_lums else (0.0, 255.0)
    h_min, h_max = (min(handle_lums), max(handle_lums)) if handle_lums else (0.0, 255.0)
    m_span = max(1.0, m_max - m_min)
    h_span = max(1.0, h_max - h_min)

    for y in range(16):
        for x in range(16):
            r, g, b, a = ref.get(x, y)
            if a < 128:
                continue
            lum = 0.299 * r + 0.587 * g + 0.114 * b
            if is_handle(r, g, b):
                t = (lum - h_min) / h_span
                idx = 0 if t < 0.34 else 1 if t < 0.72 else 2
                out.set(x, y, handle[idx])
            else:
                t = (lum - m_min) / m_span
                idx = 0 if t < 0.18 else 1 if t < 0.42 else 2 if t < 0.68 else 3 if t < 0.88 else 4
                out.set(x, y, metal[idx])

    if accent is not None:
        if tier_name == "thc":
            for y in range(1, 15):
                for x in range(1, 15):
                    c = out.get(x, y)
                    if c == metal[3] and (x + y * 2) % 5 == 0:
                        out.set(x, y, accent)
                    elif c == metal[4] and (x + y) % 3 == 0:
                        out.set(x, y, (255, 244, 168, 255))
        elif tier_name == "tungsten_carbide" and is_armor:
            for y in range(1, 15):
                for x in range(1, 15):
                    if out.get(x, y) == metal[3] and (x + y) % 4 == 0:
                        out.set(x, y, accent)
    return out


def build_items2(items_atlas: Img) -> Img:
    atlas = Img(ITEMS_SIZE, ITEMS_SIZE)
    for y in range(ITEMS_SIZE):
        for x in range(ITEMS_SIZE):
            if x % STRIDE == 0 or y % STRIDE == 0:
                atlas.set(x, y, GRID_COLOR)

    ingots = extract_ingot_sprites(INGOT_SRC_PATH)
    for slot, sprite in enumerate(ingots):
        ox, oy = grid_pos(slot)
        atlas.paste(sprite, ox, oy)

    refs = {}
    for kind, src_slot in REF_GEAR_SLOTS.items():
        rx, ry = grid_pos(src_slot)
        refs[kind] = items_atlas.crop(rx, ry, 16, 16)

    slot = 6
    for tier_name in TIER_ORDER:
        for kind in GEAR_ORDER:
            ox, oy = grid_pos(slot)
            atlas.paste(recolor_gear_sprite(refs[kind], kind, tier_name), ox, oy)
            slot += 1
    assert slot == 51

    # Verify invariants
    for y in range(ITEMS_SIZE):
        for x in range(ITEMS_SIZE):
            if x % STRIDE == 0 or y % STRIDE == 0:
                assert atlas.get(x, y) == GRID_COLOR, f"Grid broken at ({x},{y})"
    for s in range(51):
        ox, oy = grid_pos(s)
        opaque = clear = False
        for y in range(16):
            for x in range(16):
                a = atlas.get(ox + x, oy + y)[3]
                assert a in (0, 255), f"Non-binary alpha {a} in slot {s}"
                opaque |= a == 255
                clear |= a == 0
        assert opaque and clear, f"items-2 slot {s} failed silhouette/transparency check"
    for s in range(51, 256):
        ox, oy = grid_pos(s)
        for y in range(16):
            for x in range(16):
                assert atlas.get(ox + x, oy + y)[3] == 0, f"Vacant items-2 slot {s} not transparent"
    return atlas


def build_terrain2(terrain: Img) -> Img:
    t2 = read_png(TERRAIN2_PATH)
    assert t2.w == 256 and t2.h == 256
    orig_row0 = bytes(t2.data[: 256 * 16 * 4])

    host_imgs = []
    for _, tid in HOST_TILES:
        hx, hy = packed_pos(tid)
        host_imgs.append(terrain.crop(hx, hy, 16, 16))

    local_slot = 16
    for _, ramp, mask in ORE_SPECS:
        for host_img in host_imgs:
            tile = host_img.copy()
            for y in range(16):
                row = mask[y]
                for x in range(16):
                    ch = row[x]
                    if ch == ".":
                        continue
                    if ch == "o":
                        hr, hg, hb, _ = tile.get(x, y)
                        er, eg, eb, _ = ramp[0]
                        tile.set(x, y, (int(hr * 0.45 + er * 0.55), int(hg * 0.45 + eg * 0.55), int(hb * 0.45 + eb * 0.55), 255))
                    else:
                        tile.set(x, y, ramp[int(ch)])
            ox, oy = packed_pos(local_slot)
            t2.paste(tile, ox, oy)
            local_slot += 1
    assert local_slot == 46
    assert bytes(t2.data[: 256 * 16 * 4]) == orig_row0, "terrain-2 slots 0..15 were altered!"
    for s in range(46, 256):
        ox, oy = packed_pos(s)
        for y in range(16):
            for x in range(16):
                assert t2.get(ox + x, oy + y)[3] == 0, f"Vacant terrain-2 slot {s} not transparent"
    return t2


def write_previews(t2: Img, items2: Img) -> None:
    scale = 4
    ores_prev = Img(6 * 18 * scale, 5 * 18 * scale, bytearray([32, 34, 40, 255] * (6 * 18 * scale * 5 * 18 * scale)))
    for r in range(5):
        for c in range(6):
            ox, oy = packed_pos(16 + r * 6 + c)
            tile = t2.crop(ox, oy, 16, 16).resize_nearest(16 * scale, 16 * scale)
            ores_prev.paste(tile, (c * 18 + 1) * scale, (r * 18 + 1) * scale)
    write_png(ORES_PREVIEW_PATH, ores_prev)

    items_prev = Img(9 * 18 * scale, 6 * 18 * scale, bytearray([46, 48, 56, 255] * (9 * 18 * scale * 6 * 18 * scale)))
    for c in range(6):
        ox, oy = grid_pos(c)
        tile = items2.crop(ox, oy, 16, 16).resize_nearest(16 * scale, 16 * scale)
        items_prev.paste(tile, (c * 18 + 1) * scale, 1 * scale, alpha_blend=True)
    for r in range(5):
        for c in range(9):
            ox, oy = grid_pos(6 + r * 9 + c)
            tile = items2.crop(ox, oy, 16, 16).resize_nearest(16 * scale, 16 * scale)
            items_prev.paste(tile, (c * 18 + 1) * scale, ((r + 1) * 18 + 1) * scale, alpha_blend=True)
    write_png(ITEMS_PREVIEW_PATH, items_prev)


def main() -> None:
    terrain = read_png(TERRAIN_PATH)
    items = read_png(ITEMS_PATH)
    t2 = build_terrain2(terrain)
    items2 = build_items2(items)
    write_png(TERRAIN2_PATH, t2)
    write_png(ITEMS2_PATH, items2)
    write_previews(t2, items2)
    print(f"Wrote {TERRAIN2_PATH.name} (local slots 16..45), {ITEMS2_PATH.name} (slots 0..50), and previews.")


if __name__ == "__main__":
    main()
