"""Generate exact-dimension 64x64 pixel-art mob texture sheets from MDSM .bbmodel UVs.

Reads each Content/Models/Mobs/<species>.bbmodel directly so every painted UV island
matches its exact Box UV coordinates with zero overlap, zero stretching, and zero clipping.
Saves editable runtime PNGs to Content/Mobs/<species>.png and a magnified preview contact
sheet to Content/Artwork/mob_textures_preview.png.
"""

from __future__ import annotations

import json
import random
import struct
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODEL_DIR = ROOT / "Content" / "Models" / "Mobs"
OUT_DIR = ROOT / "Content" / "Mobs"
ART_DIR = ROOT / "Content" / "Artwork"


def write_png(path: Path, width: int, height: int, rgba_bytes: bytes) -> None:
    def chunk(tag: bytes, data: bytes) -> bytes:
        crc = zlib.crc32(tag + data) & 0xFFFFFFFF
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", crc)

    raw_rows = bytearray()
    stride = width * 4
    for y in range(height):
        raw_rows.append(0)  # Filter type 0 (None)
        raw_rows.extend(rgba_bytes[y * stride : (y + 1) * stride])
    ihdr = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(bytes(raw_rows), 9)) + chunk(b"IEND", b"")
    path.write_bytes(png)


class PixelImage:
    def __init__(self, width: int, height: int, fill=(0, 0, 0, 0)):
        self.width = width
        self.height = height
        self.data = bytearray(bytes(fill) * (width * height))

    def __setitem__(self, pos: tuple[int, int], color: tuple[int, ...]) -> None:
        x, y = pos
        i = (y * self.width + x) * 4
        self.data[i] = color[0]
        self.data[i + 1] = color[1]
        self.data[i + 2] = color[2]
        self.data[i + 3] = color[3] if len(color) > 3 else 255

    def __getitem__(self, pos: tuple[int, int]) -> tuple[int, int, int, int]:
        x, y = pos
        i = (y * self.width + x) * 4
        return (self.data[i], self.data[i + 1], self.data[i + 2], self.data[i + 3])

    def save(self, path: Path) -> None:
        write_png(path, self.width, self.height, bytes(self.data))


def clamp_byte(v: float) -> int:
    return max(0, min(255, int(round(v))))


def shift(c: tuple[int, int, int], dr: float, dg: float | None = None, db: float | None = None) -> tuple[int, int, int, int]:
    if dg is None:
        dg = dr
    if db is None:
        db = dr
    return (clamp_byte(c[0] + dr), clamp_byte(c[1] + dg), clamp_byte(c[2] + db), 255)


def mix(a: tuple[int, int, int], b: tuple[int, int, int], t: float) -> tuple[int, int, int, int]:
    return (
        clamp_byte(a[0] + (b[0] - a[0]) * t),
        clamp_byte(a[1] + (b[1] - a[1]) * t),
        clamp_byte(a[2] + (b[2] - a[2]) * t),
        255,
    )


def rgba(c: tuple[int, int, int] | tuple[int, int, int, int]) -> tuple[int, int, int, int]:
    return c if len(c) == 4 else (c[0], c[1], c[2], 255)


class Canvas:
    def __init__(self, model_name: str):
        data = json.loads((MODEL_DIR / f"{model_name}.bbmodel").read_text(encoding="utf-8"))
        self.name = model_name
        self.w = data["resolution"]["width"]
        self.h = data["resolution"]["height"]
        self.img = PixelImage(self.w, self.h, (0, 0, 0, 0))
        self.px = self.img
        self.cubes = {el["name"]: el for el in data["elements"]}
        self.owner = [[None] * self.w for _ in range(self.h)]
        for el in data["elements"]:
            for fname, fobj in el["faces"].items():
                u1, v1, u2, v2 = fobj["uv"]
                for y in range(int(v1), int(v2)):
                    for x in range(int(u1), int(u2)):
                        assert 0 <= x < self.w and 0 <= y < self.h, f"{model_name} UV OOB {el['name']}.{fname}"
                        assert self.owner[y][x] is None, f"{model_name} UV overlap at {x},{y}: {self.owner[y][x]} vs {el['name']}.{fname}"
                        self.owner[y][x] = f"{el['name']}.{fname}"

    def face_rect(self, cube_name: str, face: str) -> tuple[int, int, int, int]:
        u1, v1, u2, v2 = self.cubes[cube_name]["faces"][face]["uv"]
        return int(u1), int(v1), int(u2), int(v2)

    def put(self, cube_name: str, face: str, lx: int, ly: int, color):
        u1, v1, u2, v2 = self.face_rect(cube_name, face)
        w, h = u2 - u1, v2 - v1
        if 0 <= lx < w and 0 <= ly < h:
            self.px[u1 + lx, v1 + ly] = rgba(color)

    def fill(self, cube_name: str, face: str, color):
        u1, v1, u2, v2 = self.face_rect(cube_name, face)
        c = rgba(color)
        for y in range(v1, v2):
            for x in range(u1, u2):
                self.px[x, y] = c

    def fill_all(self, cube_name: str, color):
        for face in ("up", "down", "north", "south", "east", "west"):
            self.fill(cube_name, face, color)

    def shade_all(self, cube_name: str, base, noise: int = 8, seed: int = 0, top_boost: int = 10, bottom_drop: int = -14):
        rng = random.Random(f"{self.name}.{cube_name}.{seed}")
        for face in ("up", "down", "north", "south", "east", "west"):
            u1, v1, u2, v2 = self.face_rect(cube_name, face)
            fw, fh = u2 - u1, v2 - v1
            fboost = top_boost if face == "up" else (bottom_drop if face == "down" else (-4 if face in ("east", "west") else 0))
            for ly in range(fh):
                for lx in range(fw):
                    grad = 0
                    if face not in ("up", "down") and fh > 1:
                        grad = int(round((0.5 - ly / (fh - 1)) * 10))
                    edge = -5 if (fw >= 4 and fh >= 4 and (lx in (0, fw - 1) and ly in (0, fh - 1))) else 0
                    n = rng.randint(-noise, noise)
                    self.px[u1 + lx, v1 + ly] = shift(base, fboost + grad + edge + n)

    def spots(self, cube_name: str, color, count: int, seed: int, size_range=(2, 4), faces=("up", "north", "south", "east", "west")):
        rng = random.Random(f"{self.name}.spots.{cube_name}.{seed}")
        for _ in range(count):
            face = rng.choice(faces)
            u1, v1, u2, v2 = self.face_rect(cube_name, face)
            fw, fh = u2 - u1, v2 - v1
            if fw < 2 or fh < 2:
                continue
            sw = rng.randint(min(size_range[0], fw), min(size_range[1], fw))
            sh = rng.randint(min(size_range[0], fh), min(size_range[1], fh))
            ox = rng.randint(0, max(0, fw - sw))
            oy = rng.randint(0, max(0, fh - sh))
            for dy in range(sh):
                for dx in range(sw):
                    # Round corners slightly for organic blotches
                    if sw >= 3 and sh >= 3 and dx in (0, sw - 1) and dy in (0, sh - 1) and rng.random() < 0.65:
                        continue
                    self.px[u1 + ox + dx, v1 + oy + dy] = shift(color, rng.randint(-7, 7))

    def save(self) -> PixelImage:
        OUT_DIR.mkdir(parents=True, exist_ok=True)
        path = OUT_DIR / f"{self.name}.png"
        self.img.save(path)
        print(f"Wrote {path.name} ({self.w}x{self.h})")
        return self.img


def paint_cow() -> PixelImage:
    c = Canvas("cow")
    cream = (228, 217, 198)
    chestnut = (96, 62, 40)
    dark_brown = (68, 44, 29)
    muzzle = (209, 174, 158)
    muzzle_dk = (165, 128, 114)
    nostril = (62, 42, 38)
    pink_ear = (212, 152, 146)
    udder_col = (226, 175, 174)
    hoof = (52, 43, 39)
    horn_base = (196, 180, 148)
    horn_tip = (132, 116, 94)

    # Torso: creamy hide with bold warm chestnut dairy patches
    c.shade_all("torso", cream, noise=7, seed=1, top_boost=8, bottom_drop=-16)
    c.spots("torso", chestnut, count=10, seed=11, size_range=(3, 6), faces=("up", "east", "west", "south", "north"))
    c.spots("torso", dark_brown, count=4, seed=12, size_range=(2, 4), faces=("up", "east", "west"))

    # Chest dewlap & udder
    c.shade_all("chest", cream, noise=6, seed=2, top_boost=4, bottom_drop=-14)
    c.spots("chest", chestnut, count=2, seed=21, size_range=(2, 3))
    c.shade_all("udder", udder_col, noise=5, seed=3, top_boost=2, bottom_drop=-12)
    for lx, ly in ((1, 1), (4, 1), (1, 4), (4, 4)):
        c.put("udder", "down", lx, ly, shift(udder_col, -28))

    # Tail stalk + fluffy dark tufted tip
    c.shade_all("tail_stalk", cream, noise=5, seed=4)
    c.spots("tail_stalk", chestnut, count=2, seed=41, size_range=(1, 2))
    c.shade_all("tail_tuft", dark_brown, noise=8, seed=5, top_boost=10, bottom_drop=-16)

    # Head cranium (8x7x7): warm chestnut mask with creamy blaze between expressive eyes
    c.shade_all("cranium", chestnut, noise=7, seed=6, top_boost=10, bottom_drop=-12)
    # Creamy blaze & lower cheek patch on north (front) face
    for y in range(1, 5):
        c.put("cranium", "north", 3, y, shift(cream, -4 + y))
        c.put("cranium", "north", 4, y, shift(cream, -2 + y))
    c.put("cranium", "north", 3, 0, shift(cream, 6))
    c.put("cranium", "north", 4, 0, shift(cream, 4))
    # Subtle cream poll on top
    for lx in (2, 3, 4, 5):
        for ly in (3, 4, 5, 6):
            c.put("cranium", "up", lx, ly, shift(cream, 6 if ly > 4 else 0))
    # Expressive, natural eyes (2x2 with white catchlight) positioned cleanly above muzzle
    for ex, catch in ((1, 2), (5, 5)):
        c.put("cranium", "north", ex, 3, (34, 24, 22))
        c.put("cranium", "north", ex + 1, 3, (34, 24, 22))
        c.put("cranium", "north", ex, 4, (52, 38, 34))
        c.put("cranium", "north", ex + 1, 4, (52, 38, 34))
        c.put("cranium", "north", catch, 3, (238, 242, 248))
    # Cheek highlights & dark forehead brow
    for x in (0, 7):
        c.put("cranium", "north", x, 4, shift(chestnut, -10))
        c.put("cranium", "north", x, 5, shift(cream, -8))

    # Muzzle (6x3x3)
    c.shade_all("muzzle", muzzle, noise=4, seed=7, top_boost=12, bottom_drop=-14)
    c.put("muzzle", "north", 1, 1, nostril)
    c.put("muzzle", "north", 4, 1, nostril)
    for x in range(1, 5):
        c.put("muzzle", "north", x, 2, muzzle_dk)
    c.put("muzzle", "north", 2, 0, shift(muzzle, 14))
    c.put("muzzle", "north", 3, 0, shift(muzzle, 14))

    # Floppy ears with pink inner face facing forward (-Z = north)
    for ear in ("ear_left_cube", "ear_right_cube"):
        c.shade_all(ear, chestnut, noise=5, seed=8)
        for lx in (1, 2):
            c.put(ear, "north", lx, 0, pink_ear)
            c.put(ear, "north", lx, 1, shift(pink_ear, -18))

    # Two-segment curved ivory horns
    for hb in ("horn_left_base", "horn_right_base"):
        c.shade_all(hb, horn_base, noise=5, seed=9, top_boost=10, bottom_drop=-10)
    for ht in ("horn_left_tip", "horn_right_tip"):
        c.shade_all(ht, horn_tip, noise=5, seed=10, top_boost=14, bottom_drop=-10)

    # Legs (3x10x3) with dark cloven hooves and subtle knee/spot markings
    for i, leg in enumerate(("leg_fl_cube", "leg_fr_cube", "leg_bl_cube", "leg_br_cube")):
        c.shade_all(leg, cream, noise=6, seed=30 + i, top_boost=4, bottom_drop=-12)
        if i in (0, 3):
            c.spots(leg, chestnut, count=2, seed=40 + i, size_range=(2, 3), faces=("north", "east", "west", "south"))
        for face in ("north", "south", "east", "west"):
            for lx in range(3):
                c.put(leg, face, lx, 8, shift(hoof, 14))
                c.put(leg, face, lx, 9, hoof)
        c.fill("leg_fl_cube" if i == 0 else leg, "down", shift(hoof, -10))

    return c.save()


def paint_sheep() -> PixelImage:
    c = Canvas("sheep")
    wool_hi = (242, 240, 232)
    wool_mid = (224, 220, 209)
    wool_lo = (196, 190, 178)
    skin = (205, 192, 176)
    face_col = (108, 98, 90)
    face_light = (138, 126, 116)
    pink_ear = (212, 158, 154)
    hoof = (58, 52, 49)

    def paint_wool(cube_name: str, seed: int):
        rng = random.Random(f"sheep.wool.{cube_name}.{seed}")
        for face in ("up", "down", "north", "south", "east", "west"):
            u1, v1, u2, v2 = c.face_rect(cube_name, face)
            fw, fh = u2 - u1, v2 - v1
            for ly in range(fh):
                for lx in range(fw):
                    # Curly tufted 2x2 / checkered wool clusters
                    cluster = ((lx + (ly // 2)) % 3 == 0 and (ly + (lx // 2)) % 2 == 0)
                    ridge = ((lx + ly * 2) % 4 == 0)
                    base = wool_hi if (face == "up" or cluster) else (wool_lo if (face == "down" or ridge) else wool_mid)
                    n = rng.randint(-6, 6)
                    c.px[u1 + lx, v1 + ly] = shift(base, n)

    # Shorn inner body (warm pale skin with subtle ribs/shading)
    c.shade_all("torso", skin, noise=6, seed=1, top_boost=8, bottom_drop=-14)
    # Fluffy wool coat, crown puff, tail puff, leg cuffs
    paint_wool("fleece_core", 2)
    paint_wool("fleece_top", 3)
    paint_wool("fleece_tail", 4)
    paint_wool("fleece_cap", 5)
    c.shade_all("tail_stub", skin, noise=4, seed=6)
    for i, cuff in enumerate(("fleece_leg_fl", "fleece_leg_fr", "fleece_leg_bl", "fleece_leg_br")):
        paint_wool(cuff, 10 + i)

    # Head cranium (6x5x5): warm charcoal-taupe face with expressive gentle eyes
    c.shade_all("cranium", face_col, noise=5, seed=7, top_boost=8, bottom_drop=-10)
    # Subtle lighter forehead bridge
    c.put("cranium", "north", 2, 0, face_light)
    c.put("cranium", "north", 3, 0, face_light)
    c.put("cranium", "north", 2, 1, face_light)
    c.put("cranium", "north", 3, 1, face_light)
    # Cute dark eyes with subtle warm inner-cheek glow positioned cleanly on front face
    c.put("cranium", "north", 0, 2, (226, 224, 218))
    c.put("cranium", "north", 1, 2, (26, 24, 28))
    c.put("cranium", "north", 4, 2, (26, 24, 28))
    c.put("cranium", "north", 5, 2, (226, 224, 218))
    # Soft warm cheek highlights
    c.put("cranium", "north", 0, 3, shift(face_light, -8))
    c.put("cranium", "north", 5, 3, shift(face_light, -8))

    # Muzzle (4x3x2)
    c.shade_all("muzzle", face_light, noise=4, seed=8, top_boost=8, bottom_drop=-12)
    c.put("muzzle", "north", 1, 1, (68, 56, 54))
    c.put("muzzle", "north", 2, 1, (68, 56, 54))
    c.put("muzzle", "north", 1, 2, (166, 134, 128))
    c.put("muzzle", "north", 2, 2, (166, 134, 128))

    # Floppy ears with rosy pink interior
    for ear in ("ear_left_cube", "ear_right_cube"):
        c.shade_all(ear, face_col, noise=4, seed=9)
        c.put(ear, "north", 1, 0, pink_ear)
        c.put(ear, "north", 1, 1, shift(pink_ear, -18))

    # Slender legs (2x7x2) with dark hooves
    for i, leg in enumerate(("leg_fl_cube", "leg_fr_cube", "leg_bl_cube", "leg_br_cube")):
        c.shade_all(leg, face_light, noise=5, seed=20 + i, top_boost=4, bottom_drop=-10)
        for face in ("north", "south", "east", "west"):
            for lx in range(2):
                c.put(leg, face, lx, 5, shift(hoof, 16))
                c.put(leg, face, lx, 6, hoof)
        c.fill(leg, "down", shift(hoof, -8))

    return c.save()


def paint_pig() -> PixelImage:
    c = Canvas("pig")
    rose = (232, 162, 160)
    rose_hi = (242, 184, 182)
    rose_dk = (196, 126, 126)
    snout_col = (222, 136, 138)
    nostril = (102, 54, 58)
    hoof = (118, 78, 76)

    # Plump rosy torso with subtle warm saddle/belly gradient
    c.shade_all("torso", rose, noise=6, seed=1, top_boost=12, bottom_drop=-18)
    # Soft back stripe highlight
    u1, v1, u2, v2 = c.face_rect("torso", "up")
    for y in range(v1, v2):
        for x in range(u1 + 3, u2 - 3):
            c.px[x, y] = shift(rose_hi, -2 + ((x + y) % 2) * 3)

    # Curly tail
    c.shade_all("tail_base", rose_dk, noise=4, seed=2, top_boost=8, bottom_drop=-8)
    c.shade_all("tail_curl", rose, noise=4, seed=3, top_boost=10, bottom_drop=-10)

    # Head cranium (8x7x7): cute expressive dark eyes framed cleanly above chunky snout
    c.shade_all("cranium", rose, noise=5, seed=4, top_boost=10, bottom_drop=-12)
    # Rosy forehead blush & gentle eyes
    c.put("cranium", "north", 1, 2, shift(rose_hi, 6))
    c.put("cranium", "north", 6, 2, shift(rose_hi, 6))
    # Eyes at (2, 2)-(2, 3) and (5, 2)-(5, 3) — charmingly centered, NOT stuck on outer corners!
    for ex in (2, 5):
        c.put("cranium", "north", ex, 2, (38, 28, 30))
        c.put("cranium", "north", ex, 3, (56, 40, 42))
        c.put("cranium", "north", ex, 2, (38, 28, 30))
    c.put("cranium", "north", 2, 2, (34, 24, 26))
    c.put("cranium", "north", 1, 2, (248, 244, 244))  # crisp sclera/catchlight
    c.put("cranium", "north", 5, 2, (34, 24, 26))
    c.put("cranium", "north", 6, 2, (248, 244, 244))
    # Cute rosy cheeks below eyes
    c.put("cranium", "north", 1, 4, (238, 144, 152))
    c.put("cranium", "north", 6, 4, (238, 144, 152))

    # Chunky snout (5x4x3)
    c.shade_all("muzzle", snout_col, noise=4, seed=5, top_boost=10, bottom_drop=-14)
    c.put("muzzle", "north", 1, 1, nostril)
    c.put("muzzle", "north", 1, 2, shift(nostril, 12))
    c.put("muzzle", "north", 3, 1, nostril)
    c.put("muzzle", "north", 3, 2, shift(nostril, 12))
    for x in range(5):
        c.put("muzzle", "north", x, 0, shift(snout_col, 14))
        c.put("muzzle", "north", x, 3, shift(snout_col, -16))

    # Floppy ears (1x4x3)
    for ear in ("ear_left_cube", "ear_right_cube"):
        c.shade_all(ear, rose_dk, noise=4, seed=6, top_boost=10, bottom_drop=-10)
        c.fill(ear, "north", shift(snout_col, 6))

    # Stout trotters (3x5x3) with warm brown hooves
    for i, leg in enumerate(("leg_fl_cube", "leg_fr_cube", "leg_bl_cube", "leg_br_cube")):
        c.shade_all(leg, rose, noise=5, seed=10 + i, top_boost=6, bottom_drop=-14)
        for face in ("north", "south", "east", "west"):
            for lx in range(3):
                c.put(leg, face, lx, 3, shift(hoof, 18))
                c.put(leg, face, lx, 4, hoof)
        c.fill(leg, "down", shift(hoof, -12))

    return c.save()


def paint_chicken() -> PixelImage:
    c = Canvas("chicken")
    feather = (242, 238, 228)
    feather_warm = (224, 214, 198)
    feather_dk = (196, 184, 166)
    beak = (232, 174, 48)
    beak_dk = (194, 134, 30)
    comb = (214, 42, 38)
    comb_hi = (236, 68, 58)
    leg_col = (218, 168, 54)

    # Plump feathered torso & breast puff
    c.shade_all("torso", feather, noise=5, seed=1, top_boost=10, bottom_drop=-18)
    c.shade_all("breast", feather, noise=4, seed=2, top_boost=8, bottom_drop=-12)
    # Soft layered feather scallops along sides
    for face in ("east", "west"):
        u1, v1, u2, v2 = c.face_rect("torso", face)
        for ly in range(v1 + 1, v2 - 1):
            for lx in range(u1 + 1, u2 - 1):
                if (lx + ly) % 2 == 0:
                    c.px[lx, ly] = shift(feather_warm, 4)

    # Flared 3-feather tail fan with creamy tips
    for i, tcube in enumerate(("tail_mid", "tail_left", "tail_right")):
        c.shade_all(tcube, feather_warm if i > 0 else feather, noise=5, seed=20 + i, top_boost=12, bottom_drop=-14)
        for face in ("north", "south", "east", "west"):
            u1, v1, u2, v2 = c.face_rect(tcube, face)
            for x in range(u1, u2):
                if v1 < v2:
                    c.px[x, v1] = shift(feather_dk, 10 if i == 0 else -4)

    # Head cranium (4x5x4) with bright clean eyes
    c.shade_all("cranium", feather, noise=4, seed=3, top_boost=10, bottom_drop=-10)
    c.put("cranium", "north", 0, 2, (28, 24, 24))
    c.put("cranium", "north", 0, 1, (246, 246, 248))
    c.put("cranium", "north", 3, 2, (28, 24, 24))
    c.put("cranium", "north", 3, 1, (246, 246, 248))
    # Also crisp side-eye dots so side profile reads clearly
    c.put("cranium", "east", 3, 2, (28, 24, 24))
    c.put("cranium", "west", 0, 2, (28, 24, 24))

    # Golden beak, vivid scarlet wattle & sculpted comb
    c.shade_all("beak", beak, noise=3, seed=4, top_boost=14, bottom_drop=-18)
    c.fill("beak", "down", beak_dk)
    c.shade_all("wattle", comb, noise=4, seed=5, top_boost=12, bottom_drop=-16)
    c.shade_all("comb_main", comb_hi, noise=4, seed=6, top_boost=14, bottom_drop=-14)
    c.shade_all("comb_tip", comb_hi, noise=4, seed=7, top_boost=16, bottom_drop=-10)

    # Wings with layered covert/flight feather stripes
    for i, wing in enumerate(("wing_left_cube", "wing_right_cube")):
        c.shade_all(wing, feather_warm, noise=5, seed=30 + i, top_boost=12, bottom_drop=-14)
        for face in ("east", "west"):
            u1, v1, u2, v2 = c.face_rect(wing, face)
            for x in range(u1, u2):
                if v2 - 1 >= v1:
                    c.px[x, v2 - 1] = feather_dk
                if v2 - 2 >= v1 and (x % 2 == 0):
                    c.px[x, v2 - 2] = feather_dk

    # Slender golden legs & 3-toed webbed-feel feet
    for leg, foot in (("leg_left_shank", "leg_left_foot"), ("leg_right_shank", "leg_right_foot")):
        c.shade_all(leg, leg_col, noise=3, seed=8)
        c.shade_all(foot, leg_col, noise=4, seed=9, top_boost=10, bottom_drop=-16)
        c.put(foot, "up", 1, 0, shift(leg_col, -24))
        c.put(foot, "up", 1, 2, shift(leg_col, -24))

    return c.save()


def paint_zombie() -> PixelImage:
    c = Canvas("zombie")
    skin = (110, 134, 88)
    skin_dk = (76, 94, 60)
    eye_socket = (38, 44, 30)
    eye_glow = (176, 198, 92)
    shirt = (64, 108, 114)
    shirt_dk = (44, 76, 82)
    moss = (82, 106, 62)
    pants = (74, 60, 52)
    boots = (52, 44, 38)

    # Torso (8x11x4) — weathered tattered teal tunic with grime & exposed shoulder patch
    c.shade_all("chest", shirt, noise=8, seed=1, top_boost=8, bottom_drop=-16)
    c.spots("chest", shirt_dk, count=6, seed=11, size_range=(2, 4))
    c.spots("chest", moss, count=3, seed=12, size_range=(1, 2))
    # Torn V-neck collar showing pale olive skin
    for x in (3, 4):
        c.put("chest", "north", x, 0, skin_dk)
    c.put("chest", "north", 3, 1, skin)

    # Tattered coat hem (9x3x5) with frayed teeth along bottom
    c.shade_all("coat_hem", shirt_dk, noise=7, seed=2, top_boost=6, bottom_drop=-14)
    for face in ("north", "south", "east", "west"):
        u1, v1, u2, v2 = c.face_rect("coat_hem", face)
        for x in range(u1, u2):
            if (x - u1) % 3 == 1:
                c.px[x, v2 - 1] = shift(pants, -6)
            elif (x - u1) % 2 == 0:
                c.px[x, v2 - 1] = shift(moss, -12)

    # Ragged collar
    c.shade_all("collar", shirt_dk, noise=6, seed=3, top_boost=8, bottom_drop=-10)
    c.put("collar", "north", 3, 0, skin_dk)
    c.put("collar", "north", 4, 0, skin_dk)

    # Head cranium (8x8x8) — brooding undead with sunken sockets & faint sickly eyes
    c.shade_all("cranium", skin, noise=8, seed=4, top_boost=10, bottom_drop=-14)
    c.spots("cranium", skin_dk, count=5, seed=41, size_range=(2, 3), faces=("up", "east", "west", "south"))
    # Sunken dark eye sockets + faint glowing pale-yellow iris
    for ex in (1, 5):
        c.put("cranium", "north", ex, 3, eye_socket)
        c.put("cranium", "north", ex + 1, 3, eye_socket)
        c.put("cranium", "north", ex, 4, eye_socket)
        c.put("cranium", "north", ex + 1, 4, eye_glow)
    # Darkened grimace mouth & nose shadow
    c.put("cranium", "north", 3, 5, skin_dk)
    c.put("cranium", "north", 4, 5, skin_dk)
    for x in (2, 3, 4, 5):
        c.put("cranium", "north", x, 6, eye_socket if x in (2, 5) else shift(skin_dk, -14))
    # Heavy overhanging brow ridge
    c.shade_all("brow", skin_dk, noise=6, seed=5, top_boost=10, bottom_drop=-12)

    # Arms: upper sleeve transitioning into exposed zombie forearms & gnarled hands
    for i, (upper, fore) in enumerate((("arm_left_upper", "arm_left_fore"), ("arm_right_upper", "arm_right_fore"))):
        c.shade_all(upper, shirt, noise=7, seed=20 + i)
        c.spots(upper, shirt_dk, count=2, seed=25 + i, size_range=(2, 3))
        c.shade_all(fore, skin, noise=7, seed=30 + i)
        # Torn sleeve cuff where forearm attaches
        for face in ("up", "down", "east", "west"):
            u1, v1, u2, v2 = c.face_rect(fore, face)
            for x in range(u1, u2):
                if v2 - 1 >= v1 and (x + i) % 2 == 0:
                    c.px[x, v2 - 1] = shift(shirt_dk, -6)
        c.fill(fore, "north", shift(skin_dk, -6))

    # Legs: worn brown trousers with dark muddy boots
    for i, leg in enumerate(("leg_left_cube", "leg_right_cube")):
        c.shade_all(leg, pants, noise=7, seed=40 + i, top_boost=4, bottom_drop=-12)
        c.spots(leg, moss, count=2, seed=45 + i, size_range=(1, 2))
        for face in ("north", "south", "east", "west"):
            for lx in range(3):
                c.put(leg, face, lx, 8, shift(boots, 10))
                c.put(leg, face, lx, 9, boots)
                c.put(leg, face, lx, 10, shift(boots, -8))
        c.fill(leg, "down", shift(boots, -10))

    return c.save()


def paint_skeleton() -> PixelImage:
    c = Canvas("skeleton")
    bone = (224, 218, 204)
    bone_hi = (240, 236, 224)
    bone_dk = (166, 158, 142)
    socket = (34, 30, 32)
    joint = (132, 124, 112)

    # Spine, pelvis, collarbone
    c.shade_all("spine", bone_dk, noise=6, seed=1, top_boost=10, bottom_drop=-10)
    for y in range(0, 10, 2):
        for face in ("north", "south", "east", "west"):
            c.put("spine", face, 0, y, bone)
            c.put("spine", face, 1, y, bone_hi)

    c.shade_all("pelvis", bone, noise=6, seed=2, top_boost=10, bottom_drop=-14)
    for x in (2, 3):
        c.put("pelvis", "north", x, 1, socket)
    c.shade_all("collarbone", bone_hi, noise=5, seed=3, top_boost=8, bottom_drop=-12)

    # Rib slats
    for i in range(3):
        for side in ("front", "left", "right"):
            c.shade_all(f"rib_{i}_{side}", bone if i < 2 else bone_dk, noise=5, seed=10 + i * 3 + len(side), top_boost=12, bottom_drop=-12)

    # Sculpted skull (7x6x7) — dramatic hollow dark eye sockets & nasal cavity
    c.shade_all("skull", bone, noise=6, seed=4, top_boost=12, bottom_drop=-12)
    c.put("skull", "north", 1, 2, socket)
    c.put("skull", "north", 2, 2, socket)
    c.put("skull", "north", 1, 3, socket)
    c.put("skull", "north", 2, 3, shift(socket, 10))
    c.put("skull", "north", 4, 2, socket)
    c.put("skull", "north", 5, 2, socket)
    c.put("skull", "north", 4, 3, shift(socket, 10))
    c.put("skull", "north", 5, 3, socket)
    # Nasal cavity triangle
    c.put("skull", "north", 3, 4, socket)
    c.put("skull", "north", 3, 5, shift(socket, 14))
    # Subtle brow highlight & hairline crack
    for x in range(1, 6):
        c.put("skull", "north", x, 1, bone_hi)
    c.put("skull", "up", 4, 2, bone_dk)
    c.put("skull", "up", 4, 3, joint)

    # Jawbone (5x2x5) with crisp teeth!
    c.shade_all("jaw", bone_dk, noise=4, seed=5, top_boost=8, bottom_drop=-14)
    for x in range(5):
        c.put("jaw", "north", x, 0, bone_hi if x % 2 == 0 else socket)
        c.put("jaw", "north", x, 1, bone if x % 2 == 1 else bone_dk)

    # Bony arms & legs with joint caps
    for i, arm in enumerate(("arm_left_bone", "arm_right_bone")):
        c.shade_all(arm, bone, noise=5, seed=20 + i)
        for face in ("north", "south", "east", "west"):
            c.put(arm, face, 0, 0, joint)
            c.put(arm, face, 1, 5, joint)
            c.put(arm, face, 0, 10, bone_dk)

    for i, (leg, foot) in enumerate((("leg_left_bone", "foot_left"), ("leg_right_bone", "foot_right"))):
        c.shade_all(leg, bone, noise=5, seed=30 + i)
        for face in ("north", "south", "east", "west"):
            c.put(leg, face, 0, 4, joint)
            c.put(leg, face, 1, 4, joint)
            c.put(leg, face, 0, 9, bone_dk)
        c.shade_all(foot, bone_dk, noise=4, seed=35 + i, top_boost=10, bottom_drop=-16)

    return c.save()


def paint_spider() -> PixelImage:
    c = Canvas("spider")
    chitin = (48, 42, 54)
    chitin_hi = (78, 68, 88)
    chitin_dk = (28, 24, 34)
    eye_red = (228, 42, 52)
    eye_hi = (255, 134, 118)
    mark_red = (156, 42, 52)
    joint_band = (92, 74, 86)

    # Compact thorax
    c.shade_all("thorax_core", chitin, noise=5, seed=1, top_boost=12, bottom_drop=-12)
    c.spots("thorax_core", chitin_hi, count=3, seed=11, size_range=(1, 2), faces=("up", "east", "west"))

    # Bulbous segmented abdomen with sleek subtle crimson chevron markings on top
    c.shade_all("abdomen_main", chitin, noise=6, seed=2, top_boost=14, bottom_drop=-14)
    # Specular chitin sheen & crisp crimson chevron
    u1, v1, u2, v2 = c.face_rect("abdomen_main", "up")
    fw, fh = u2 - u1, v2 - v1
    for ly in range(fh):
        for lx in range(fw):
            cx = abs(lx - (fw - 1) * 0.5)
            # Glossy dorsal highlight strip
            if cx <= 2.1 and ly in (1, 2, 7, 8):
                c.px[u1 + lx, v1 + ly] = shift(chitin_hi, 14)
            # Crimson chevron diamond marking
            if (ly == 3 and cx < 1.2) or (ly == 4 and 0.5 <= cx <= 2.1) or (ly == 5 and cx < 1.2) or (ly == 6 and 0.5 <= cx <= 1.6):
                c.px[u1 + lx, v1 + ly] = mark_red
    # Subtle segment bands along abdomen sides
    for face in ("east", "west"):
        su1, sv1, su2, sv2 = c.face_rect("abdomen_main", face)
        for sx in range(su1, su2):
            if (sx - su1) % 3 == 0:
                for sy in range(sv1, sv2):
                    c.px[sx, sy] = shift(chitin_dk, 4)

    c.shade_all("spinneret", chitin_dk, noise=4, seed=3, top_boost=10, bottom_drop=-8)

    # Head (6x4x5) with fierce clustered crimson eyes!
    c.shade_all("head_core", chitin, noise=4, seed=4, top_boost=12, bottom_drop=-10)
    # 2 larger primary eyes + 4 smaller secondary eyes cleanly arranged on front
    c.put("head_core", "north", 1, 1, eye_red)
    c.put("head_core", "north", 1, 2, eye_red)
    c.put("head_core", "north", 1, 1, eye_hi)
    c.put("head_core", "north", 2, 1, eye_red)
    c.put("head_core", "north", 2, 2, shift(eye_red, -30))

    c.put("head_core", "north", 4, 1, eye_red)
    c.put("head_core", "north", 4, 2, eye_red)
    c.put("head_core", "north", 4, 1, eye_hi)
    c.put("head_core", "north", 3, 1, eye_red)
    c.put("head_core", "north", 3, 2, shift(eye_red, -30))

    # Outer secondary eyes
    c.put("head_core", "north", 0, 2, eye_red)
    c.put("head_core", "north", 5, 2, eye_red)
    # Side glint eyes
    c.put("head_core", "east", 4, 1, shift(eye_red, -18))
    c.put("head_core", "west", 0, 1, shift(eye_red, -18))

    # Articulated fangs / pedipalps
    for fang in ("fang_left_cube", "fang_right_cube"):
        c.shade_all(fang, chitin_dk, noise=4, seed=5, top_boost=10, bottom_drop=-6)
        c.put(fang, "north", 0, 2, (164, 52, 62))
        c.put(fang, "north", 1, 2, (198, 72, 78))

    # 8 articulated 2-segment banded legs
    for i in range(4):
        for side in ("l", "r"):
            femur = f"leg_{side}{i}_femur"
            tibia = f"knee_{side}{i}_tibia"
            c.shade_all(femur, chitin, noise=4, seed=40 + i, top_boost=10, bottom_drop=-12)
            c.shade_all(tibia, chitin_dk, noise=4, seed=50 + i, top_boost=12, bottom_drop=-10)
            # Crisp joint banding along femurs & tibias
            for face in ("up", "down", "north", "south"):
                fu1, fv1, fu2, fv2 = c.face_rect(femur, face)
                for fx in range(fu1, fu2):
                    if (fx - fu1) in (1, 4):
                        for fy in range(fv1, fv2):
                            c.px[fx, fy] = joint_band
                tu1, tv1, tu2, tv2 = c.face_rect(tibia, face)
                for tx in range(tu1, tu2):
                    if (tx - tu1) in (2, 6):
                        for ty in range(tv1, tv2):
                            c.px[tx, ty] = shift(joint_band, -12)

    return c.save()


def save_preview(sheets: list[tuple[str, PixelImage]]) -> None:
    scale = 4
    cell = 64 * scale
    pad = 12
    cols = 4
    rows = (len(sheets) + cols - 1) // cols
    tw = cols * cell + (cols + 1) * pad
    th = rows * (cell + pad) + pad
    canvas = PixelImage(tw, th, (30, 34, 42, 255))
    for idx, (_name, img) in enumerate(sheets):
        cx = pad + (idx % cols) * (cell + pad)
        cy = pad + (idx // cols) * (cell + pad)
        for y in range(cell):
            sy = y // scale
            for x in range(cell):
                sx = x // scale
                sr, sg, sb, sa = img[sx, sy]
                if sa == 0:
                    bg = (52, 58, 70) if ((sx // 4 + sy // 4) & 1) == 0 else (44, 50, 62)
                    canvas[cx + x, cy + y] = (bg[0], bg[1], bg[2], 255)
                else:
                    canvas[cx + x, cy + y] = (sr, sg, sb, 255)
    ART_DIR.mkdir(parents=True, exist_ok=True)
    preview = ART_DIR / "mob_textures_preview.png"
    canvas.save(preview)
    print(f"Wrote {preview.name}")


def main() -> None:
    sheets = [
        ("cow", paint_cow()),
        ("sheep", paint_sheep()),
        ("pig", paint_pig()),
        ("chicken", paint_chicken()),
        ("zombie", paint_zombie()),
        ("skeleton", paint_skeleton()),
        ("spider", paint_spider()),
    ]
    save_preview(sheets)


if __name__ == "__main__":
    main()
