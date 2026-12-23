"""Generate all 8 MDSM wildlife/slime Generic Blockbench (.bbmodel) models,
exact-fit pixel-art mob textures (64x64; grizzly_bear 128x64), splayed-hide
terrain tiles (215..218) + preserved 213..214 & 219..220, and 4 new splayed-hide
pelt rug item sprites (195..198) in gridded 273x273 items.png.

Preserves all existing Content/Blocks/terrain.png tiles (0..212, 221..255) and
Content/Items/items.png tiles (0..194, 199..255) and #4A4A52 grid lines byte-for-byte.
"""

from __future__ import annotations

import json
import random
import struct
import sys
import uuid
import zlib
from pathlib import Path


class PngImage:
    """Minimal zero-dependency RGBA PNG reader/writer (supports 8-bit RGB/RGBA, filters 0-4)."""

    def __init__(self, width: int, height: int, data: bytearray | None = None):
        self.width = width
        self.height = height
        self.size = (width, height)
        self.data = data if data is not None else bytearray(width * height * 4)

    @staticmethod
    def new(mode: str, size: tuple[int, int], color=(0, 0, 0, 0)) -> "PngImage":
        w, h = size
        buf = bytearray(bytes(color) * (w * h))
        return PngImage(w, h, buf)

    @staticmethod
    def open(path: Path) -> "PngImage":
        raw = path.read_bytes()
        assert raw[:8] == b"\x89PNG\r\n\x1a\n", f"Not a PNG: {path}"
        pos = 8
        width = height = bit_depth = color_type = 0
        idat = bytearray()
        while pos < len(raw):
            length = struct.unpack(">I", raw[pos:pos + 4])[0]
            ctype = raw[pos + 4:pos + 8]
            cdata = raw[pos + 8:pos + 8 + length]
            pos += 12 + length
            if ctype == b"IHDR":
                width, height, bit_depth, color_type, _, _, _ = struct.unpack(">IIBBBBB", cdata)
                assert bit_depth == 8 and color_type in (2, 6), f"Unsupported PNG format: depth={bit_depth} type={color_type}"
            elif ctype == b"IDAT":
                idat.extend(cdata)
            elif ctype == b"IEND":
                break
        bpp = 4 if color_type == 6 else 3
        stride = width * bpp
        decomp = zlib.decompress(bytes(idat))
        recon = bytearray(height * stride)
        src = 0
        for y in range(height):
            flt = decomp[src]
            src += 1
            row_start = y * stride
            prev_start = (y - 1) * stride
            for x in range(stride):
                val = decomp[src + x]
                a = recon[row_start + x - bpp] if x >= bpp else 0
                b = recon[prev_start + x] if y > 0 else 0
                c = recon[prev_start + x - bpp] if (y > 0 and x >= bpp) else 0
                if flt == 0:
                    recon[row_start + x] = val
                elif flt == 1:
                    recon[row_start + x] = (val + a) & 0xFF
                elif flt == 2:
                    recon[row_start + x] = (val + b) & 0xFF
                elif flt == 3:
                    recon[row_start + x] = (val + ((a + b) >> 1)) & 0xFF
                elif flt == 4:
                    p = a + b - c
                    pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                    pr = a if (pa <= pb and pa <= pc) else (b if pb <= pc else c)
                    recon[row_start + x] = (val + pr) & 0xFF
                else:
                    raise ValueError(f"Unsupported PNG filter {flt}")
            src += stride
        if bpp == 4:
            return PngImage(width, height, recon)
        rgba = bytearray(width * height * 4)
        for i in range(width * height):
            rgba[i * 4] = recon[i * 3]
            rgba[i * 4 + 1] = recon[i * 3 + 1]
            rgba[i * 4 + 2] = recon[i * 3 + 2]
            rgba[i * 4 + 3] = 255
        return PngImage(width, height, rgba)

    def convert(self, mode: str) -> "PngImage":
        return self

    def putpixel(self, xy: tuple[int, int], rgba: tuple[int, int, int, int]) -> None:
        x, y = xy
        idx = (y * self.width + x) * 4
        self.data[idx] = rgba[0]
        self.data[idx + 1] = rgba[1]
        self.data[idx + 2] = rgba[2]
        self.data[idx + 3] = rgba[3]

    def load(self):
        return _PixelView(self)

    def save(self, path: Path, fmt: str = "PNG") -> None:
        def chunk(ctype: bytes, payload: bytes) -> bytes:
            return struct.pack(">I", len(payload)) + ctype + payload + struct.pack(">I", zlib.crc32(ctype + payload) & 0xFFFFFFFF)
        stride = self.width * 4
        raw = bytearray()
        for y in range(self.height):
            raw.append(0)
            row = y * stride
            raw.extend(self.data[row:row + stride])
        ihdr = struct.pack(">IIBBBBB", self.width, self.height, 8, 6, 0, 0, 0)
        idat = zlib.compress(bytes(raw), 9)
        path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", idat) + chunk(b"IEND", b""))


class _PixelView:
    def __init__(self, img: PngImage):
        self._img = img

    def __setitem__(self, xy: tuple[int, int], rgba: tuple[int, int, int, int]) -> None:
        self._img.putpixel(xy, rgba)


Image = PngImage

ROOT = Path(__file__).resolve().parents[2]
MODEL_DIR = ROOT / "Content" / "Models" / "Mobs"
MOB_TEX_DIR = ROOT / "Content" / "Mobs"
ART_DIR = ROOT / "Content" / "Artwork"
TERRAIN_PATH = ROOT / "Content" / "Blocks" / "terrain.png"
ITEMS_PATH = ROOT / "Content" / "Items" / "items.png"

TEX_W = 64
TEX_H = 64


def stable_uuid(tag: str) -> str:
    return str(uuid.uuid5(uuid.NAMESPACE_DNS, f"mdsm.wildlife.{tag}"))


def hex_rgb(h: str, alpha: int = 255) -> tuple[int, int, int, int]:
    h = h.lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), alpha)


def shade(rgba: tuple[int, int, int, int], factor: float) -> tuple[int, int, int, int]:
    r, g, b, a = rgba
    return (
        max(0, min(255, int(round(r * factor)))),
        max(0, min(255, int(round(g * factor)))),
        max(0, min(255, int(round(b * factor)))),
        a,
    )


def mix(a: tuple[int, int, int, int], b: tuple[int, int, int, int], t: float) -> tuple[int, int, int, int]:
    return (
        max(0, min(255, int(round(a[0] + (b[0] - a[0]) * t)))),
        max(0, min(255, int(round(a[1] + (b[1] - a[1]) * t)))),
        max(0, min(255, int(round(a[2] + (b[2] - a[2]) * t)))),
        max(0, min(255, int(round(a[3] + (b[3] - a[3]) * t)))),
    )


def hash2(x: int, y: int, seed: int) -> int:
    n = (x * 374761393 + y * 668265263 + seed * 1442695041) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    return n ^ (n >> 16)


class ModelBuilder:
    def __init__(self, name: str, tex_w: int = TEX_W, tex_h: int = TEX_H):
        self.name = name
        self.tex_w = tex_w
        self.tex_h = tex_h
        self.elements: list[dict] = []
        self.bones: list[dict] = []
        self._bone_map: dict[str, dict] = {}
        self._cube_by_name: dict[str, dict] = {}

    def bone(
        self,
        name: str,
        origin: tuple[float, float, float],
        parent: str | None = None,
        rotation: tuple[float, float, float] = (0, 0, 0),
        visibility: bool = True,
    ) -> str:
        node = {
            "name": name,
            "origin": list(origin),
            "rotation": list(rotation),
            "color": 0,
            "uuid": stable_uuid(f"{self.name}.bone.{name}"),
            "export": True,
            "mirror_uv": False,
            "isOpen": True,
            "locked": False,
            "visibility": visibility,
            "autouv": 0,
            "children": [],
        }
        self._bone_map[name] = node
        if parent is None:
            self.bones.append(node)
        else:
            self._bone_map[parent]["children"].append(node)
        return name

    def cube(
        self,
        name: str,
        bone: str,
        frm: tuple[float, float, float],
        to: tuple[float, float, float],
        origin: tuple[float, float, float] | None = None,
        rotation: tuple[float, float, float] = (0, 0, 0),
        inflate: float = 0.0,
    ) -> dict:
        dx = to[0] - frm[0]
        dy = to[1] - frm[1]
        dz = to[2] - frm[2]
        assert dx >= 0 and dy >= 0 and dz >= 0, f"{self.name}.{name}: bad size {dx},{dy},{dz}"
        assert (
            abs(dx - round(dx)) < 0.1
            and abs(dy - round(dy)) < 0.1
            and abs(dz - round(dz)) < 0.1
        ), f"{self.name}.{name}: non-integer size {(dx, dy, dz)}"
        cid = stable_uuid(f"{self.name}.cube.{name}")
        if origin is None:
            origin = ((frm[0] + to[0]) * 0.5, (frm[1] + to[1]) * 0.5, (frm[2] + to[2]) * 0.5)
        el = {
            "name": name,
            "box_uv": True,
            "rescale": False,
            "locked": False,
            "from": list(frm),
            "to": list(to),
            "autouv": 0,
            "color": 0,
            "inflate": inflate,
            "origin": list(origin),
            "rotation": list(rotation),
            "uv_offset": [0, 0],
            "visibility": True,
            "faces": {k: {"uv": [0, 0, 0, 0], "texture": 0} for k in ("north", "east", "south", "west", "up", "down")},
            "type": "cube",
            "uuid": cid,
        }
        self.elements.append(el)
        self._cube_by_name[name] = el
        self._bone_map[bone]["children"].append(cid)
        return el

    def pack_box_uvs(self) -> None:
        items = []
        for el in self.elements:
            dx = round(el["to"][0] - el["from"][0])
            dy = round(el["to"][1] - el["from"][1])
            dz = round(el["to"][2] - el["from"][2])
            iw = 2 * dz + 2 * dx
            ih = dz + dy
            items.append((el, dx, dy, dz, iw, ih))
        items.sort(key=lambda t: (-t[5], -t[4], t[0]["name"]))
        placed = self._try_pack_skyline(items, 0)
        if placed is None:
            area = sum(t[4] * t[5] for t in items)
            raise RuntimeError(f"Model '{self.name}' UV overflow {self.tex_w}x{self.tex_h} (area={area})")
        occupied: list[tuple[int, int, int, int, str]] = []
        for el, dx, dy, dz, iw, ih, u, v in placed:
            for ou, ov, ow, oh, oname in occupied:
                if u < ou + ow and u + iw > ou and v < ov + oh and v + ih > ov:
                    raise RuntimeError(f"UV overlap in {self.name}: {el['name']} vs {oname}")
            occupied.append((u, v, iw, ih, el["name"]))
            el["uv_offset"] = [u, v]
            el["faces"] = {
                "up": {"uv": [u + dz, v, u + dz + dx, v + dz], "texture": 0},
                "down": {"uv": [u + dz + dx, v, u + dz + 2 * dx, v + dz], "texture": 0},
                "east": {"uv": [u, v + dz, u + dz, v + dz + dy], "texture": 0},
                "north": {"uv": [u + dz, v + dz, u + dz + dx, v + dz + dy], "texture": 0},
                "west": {"uv": [u + dz + dx, v + dz, u + 2 * dz + dx, v + dz + dy], "texture": 0},
                "south": {"uv": [u + 2 * dz + dx, v + dz, u + 2 * dz + 2 * dx, v + dz + dy], "texture": 0},
            }

    def _try_pack_skyline(self, items, pad: int):
        skyline = [(0, 0, self.tex_w)]
        placed = []
        for el, dx, dy, dz, iw, ih in items:
            rw = iw + pad
            rh = ih + pad
            best = None
            for i in range(len(skyline)):
                sx = skyline[i][0]
                if sx + iw > self.tex_w:
                    continue
                end_x = sx + min(rw, self.tex_w - sx)
                cur_y = 0
                j = i
                while j < len(skyline) and skyline[j][0] < end_x:
                    cur_y = max(cur_y, skyline[j][1])
                    j += 1
                if cur_y + ih > self.tex_h:
                    continue
                key = (cur_y, sx)
                if best is None or key < best[0]:
                    best = (key, sx, cur_y, min(rw, self.tex_w - sx), min(rh, self.tex_h - cur_y))
            if best is None:
                return None
            _, bx, by, bw, bh = best
            placed.append((el, dx, dy, dz, iw, ih, bx, by))
            new_sky = []
            seg_end = bx + bw
            inserted = False
            for sx, sy, sw in skyline:
                se = sx + sw
                if se <= bx or sx >= seg_end:
                    new_sky.append((sx, sy, sw))
                else:
                    if sx < bx:
                        new_sky.append((sx, sy, bx - sx))
                    if not inserted:
                        new_sky.append((bx, by + bh, bw))
                        inserted = True
                    if se > seg_end:
                        new_sky.append((seg_end, sy, se - seg_end))
            merged = []
            for seg in new_sky:
                if merged and merged[-1][1] == seg[1] and merged[-1][0] + merged[-1][2] == seg[0]:
                    merged[-1] = (merged[-1][0], merged[-1][1], merged[-1][2] + seg[2])
                else:
                    merged.append(seg)
            skyline = merged
        return placed

    def audit_coplanar(self) -> list[str]:
        eps = 0.015
        issues: list[str] = []
        boxes = []
        for el in self.elements:
            if any(abs(r) > 1e-4 for r in el["rotation"]):
                continue
            inf = el["inflate"]
            f = [el["from"][i] - inf for i in range(3)]
            t = [el["to"][i] + inf for i in range(3)]
            boxes.append((el["name"], f, t))
        for i in range(len(boxes)):
            n1, f1, t1 = boxes[i]
            for j in range(i + 1, len(boxes)):
                n2, f2, t2 = boxes[j]
                if {n1, n2} in ({"face_awake_c", "face_sleepy_c"}, {"eyes_open_c", "eyes_closed_c"}):
                    continue
                for axis in range(3):
                    a1, a2 = (axis + 1) % 3, (axis + 2) % 3
                    if min(t1[a1], t2[a1]) <= max(f1[a1], f2[a1]) + 1e-4:
                        continue
                    if min(t1[a2], t2[a2]) <= max(f1[a2], f2[a2]) + 1e-4:
                        continue
                    for p1 in (f1[axis], t1[axis]):
                        for p2 in (f2[axis], t2[axis]):
                            if abs(p1 - p2) < eps:
                                issues.append(f"{self.name}: {n1} vs {n2} coplanar on {'XYZ'[axis]}={p1:.3f}/{p2:.3f}")
        return issues

    def face_size(self, cube_name: str, face: str) -> tuple[int, int]:
        u1, v1, u2, v2 = self._cube_by_name[cube_name]["faces"][face]["uv"]
        return u2 - u1, v2 - v1

    def paint_face(self, img: Image.Image, cube_name: str, face: str, color: tuple[int, int, int, int], noise: float = 0.05, seed: int = 1):
        el = self._cube_by_name[cube_name]
        u1, v1, u2, v2 = el["faces"][face]["uv"]
        px = img.load()
        for y in range(v1, v2):
            for x in range(u1, u2):
                if noise > 0:
                    h = (hash2(x, y, seed) % 1000) / 1000.0 - 0.5
                    px[x, y] = shade(color, 1.0 + h * noise * 2.0)
                else:
                    px[x, y] = color

    def paint_fur_face(
        self,
        img: Image.Image,
        cube_name: str,
        face: str,
        base: tuple[int, int, int, int],
        streak_dir: str = "v",
        contrast: float = 0.11,
        seed: int = 1,
        top_light: float = 1.0,
    ):
        """Directional fur/wool shading with subtle vertical/horizontal tufts and edge depth."""
        el = self._cube_by_name[cube_name]
        u1, v1, u2, v2 = el["faces"][face]["uv"]
        w, h = u2 - u1, v2 - v1
        rng = random.Random(f"{self.name}.{cube_name}.{face}.{seed}")
        px = img.load()
        for ly in range(h):
            for lx in range(w):
                if streak_dir == "v":
                    strand = (hash2(lx, ly // 2, seed) % 1000) / 1000.0 - 0.5
                else:
                    strand = (hash2(lx // 2, ly, seed) % 1000) / 1000.0 - 0.5
                speck = (rng.random() - 0.5) * 0.45
                grad = ((0.5 - ly / max(1, h - 1)) * 0.08) if face not in ("up", "down") and h > 2 else 0.0
                edge = -0.05 if (w >= 4 and h >= 4 and lx in (0, w - 1) and ly in (0, h - 1)) else 0.0
                f = top_light + (strand * 0.75 + speck) * contrast * 2.0 + grad + edge
                px[u1 + lx, v1 + ly] = shade(base, f)

    def paint_cube(self, img: Image.Image, cube_name: str, base: tuple[int, int, int, int], noise: float = 0.07, seed: int = 1):
        self.paint_fur_face(img, cube_name, "up", base, "v", noise, seed + 1, top_light=1.10)
        self.paint_fur_face(img, cube_name, "down", base, "v", noise, seed + 2, top_light=0.76)
        self.paint_fur_face(img, cube_name, "north", base, "v", noise, seed + 3, top_light=1.02)
        self.paint_fur_face(img, cube_name, "south", base, "v", noise, seed + 4, top_light=0.90)
        self.paint_fur_face(img, cube_name, "east", base, "h", noise, seed + 5, top_light=0.96)
        self.paint_fur_face(img, cube_name, "west", base, "h", noise, seed + 6, top_light=0.96)

    def paint_rect(self, img: Image.Image, cube_name: str, face: str, lx0: int, ly0: int, lx1: int, ly1: int, color: tuple[int, int, int, int], noise: float = 0.0, seed: int = 7):
        el = self._cube_by_name[cube_name]
        u1, v1, u2, v2 = el["faces"][face]["uv"]
        w, h = u2 - u1, v2 - v1
        for ly in range(max(0, ly0), min(h, ly1)):
            for lx in range(max(0, lx0), min(w, lx1)):
                c = color
                if noise > 0:
                    d = ((hash2(lx, ly, seed) % 1000) / 1000.0 - 0.5) * noise * 2.0
                    c = shade(color, 1.0 + d)
                img.putpixel((u1 + lx, v1 + ly), c)

    def set_face_px(self, img: Image.Image, cube_name: str, face: str, lx: int, ly: int, color: tuple[int, int, int, int]):
        el = self._cube_by_name[cube_name]
        u1, v1, u2, v2 = el["faces"][face]["uv"]
        if 0 <= lx < (u2 - u1) and 0 <= ly < (v2 - v1):
            img.putpixel((u1 + lx, v1 + ly), color)

    def write(self, img: Image.Image) -> None:
        coplanar = self.audit_coplanar()
        if coplanar:
            print(f"COPLANAR AUDIT ({self.name}): {len(coplanar)} issue(s)")
            for c in coplanar:
                print("  -", c)
        assert not coplanar, f"{self.name} has {len(coplanar)} coplanar face issue(s)!"
        MODEL_DIR.mkdir(parents=True, exist_ok=True)
        MOB_TEX_DIR.mkdir(parents=True, exist_ok=True)
        data = {
            "meta": {"format_version": "4.10", "model_format": "free", "box_uv": True},
            "name": self.name,
            "model_identifier": f"mdsm:{self.name}",
            "visible_box": [1, 1, 0],
            "resolution": {"width": self.tex_w, "height": self.tex_h},
            "elements": self.elements,
            "outliner": self.bones,
            "textures": [
                {
                    "path": f"../../Mobs/{self.name}.png",
                    "name": f"{self.name}.png",
                    "id": "0",
                    "width": self.tex_w,
                    "height": self.tex_h,
                    "uv_width": self.tex_w,
                    "uv_height": self.tex_h,
                }
            ],
        }
        (MODEL_DIR / f"{self.name}.bbmodel").write_text(json.dumps(data, indent=2), encoding="utf-8")
        img.save(MOB_TEX_DIR / f"{self.name}.png", "PNG")
        used = sum(
            (2 * round(e["to"][2] - e["from"][2]) + 2 * round(e["to"][0] - e["from"][0]))
            * (round(e["to"][2] - e["from"][2]) + round(e["to"][1] - e["from"][1]))
            for e in self.elements
        )
        print(f"Wrote {self.name}.bbmodel + {self.name}.png ({self.tex_w}x{self.tex_h}, {len(self.elements)} cubes, {used}/{self.tex_w * self.tex_h} UV px, coplanar=0)")


# ---------------------------------------------------------------------------
# 1. DEER (64x64) — slender long legs, neck, multi-tine antlers, fawn_spots
# ---------------------------------------------------------------------------

def build_deer():
    m = ModelBuilder("deer")
    m.bone("body", (0, 11.5, 0))
    # Fawn spots overlay bone: hidden by default on adults, shown when mob.Baby!
    m.bone("fawn_spots", (0, 11.5, 0), parent="body", visibility=False)
    m.bone("tail", (0, 15.2, 6.9), parent="body", rotation=(-16, 0, 0))
    m.bone("neck", (0, 14.8, -5.2), parent="body", rotation=(-18, 0, 0))
    m.bone("head", (0, 19.6, -6.2), parent="neck", rotation=(18, 0, 0))
    m.bone("ear_left", (1.9, 21.8, -6.4), parent="head", rotation=(6, 0, -28))
    m.bone("ear_right", (-1.9, 21.8, -6.4), parent="head", rotation=(6, 0, 28))
    # Negative Z tips +Y outward toward +X; positive Z tips +Y outward toward -X!
    m.bone("antler_left", (1.6, 22.1, -6.8), parent="head", rotation=(-10, 0, -22))
    m.bone("antler_right", (-1.6, 22.1, -6.8), parent="head", rotation=(-10, 0, 22))
    for lname, (ox, oz) in (("leg_fl", (1.9, -5.2)), ("leg_fr", (-1.9, -5.2)), ("leg_bl", (1.95, 5.2)), ("leg_br", (-1.95, 5.2))):
        m.bone(lname, (ox, 10.2, oz))

    # Torso 6x7x14 (strictly offset from legs to avoid coplanar faces)
    m.cube("torso", "body", (-3, 9.6, -7), (3, 16.6, 7))
    m.cube("fawn_spots_c", "fawn_spots", (-3, 9.6, -7), (3, 16.6, 7), inflate=0.04)
    # Tail 2x3x2
    m.cube("tail_c", "tail", (-1, 12.6, 7.1), (1, 15.6, 9.1))
    # Angled neck 4x6x4 (slightly inset from head X to stay non-coplanar)
    m.cube("neck_c", "neck", (-2, 14.0, -8.2), (2, 20.0, -4.2), inflate=-0.04)
    # Elongated head 4x4x6 + crisp tapered nose tip
    m.cube("head_c", "head", (-2, 18.4, -11.4), (2, 22.4, -5.4))
    m.cube("snout", "head", (-1.5, 18.45, -13.35), (1.5, 20.45, -11.35))
    # Angled ears 3x2x1
    m.cube("ear_l", "ear_left", (1.95, 21.1, -6.9), (4.95, 23.1, -5.9))
    m.cube("ear_r", "ear_right", (-4.95, 21.1, -6.9), (-1.95, 23.1, -5.9))
    # Multi-tine branching antlers spreading gracefully outward (max Y < 29.0 inside RenderBounds 29.6)
    m.cube("antler_l_main", "antler_left", (1.1, 22.0, -7.2), (2.1, 27.0, -6.2), origin=(1.6, 22.0, -6.7), rotation=(-8, 0, -12))
    m.cube("antler_l_brow", "antler_left", (1.15, 23.6, -9.0), (2.15, 24.6, -7.0), origin=(1.65, 24.1, -7.0), rotation=(-34, 0, -6))
    m.cube("antler_l_top", "antler_left", (2.1, 25.4, -7.1), (3.1, 28.4, -6.1), origin=(2.3, 25.4, -6.6), rotation=(12, 0, -24))
    m.cube("antler_r_main", "antler_right", (-2.1, 22.0, -7.2), (-1.1, 27.0, -6.2), origin=(-1.6, 22.0, -6.7), rotation=(-8, 0, 12))
    m.cube("antler_r_brow", "antler_right", (-2.15, 23.6, -9.0), (-1.15, 24.6, -7.0), origin=(-1.65, 24.1, -7.0), rotation=(-34, 0, 6))
    m.cube("antler_r_top", "antler_right", (-3.1, 25.4, -7.1), (-2.1, 28.4, -6.1), origin=(-2.3, 25.4, -6.6), rotation=(12, 0, 24))
    # Slender 2x10x2 legs
    m.cube("leg_fl_c", "leg_fl", (0.9, 0.0, -6.2), (2.9, 10.0, -4.2))
    m.cube("leg_fr_c", "leg_fr", (-2.9, 0.0, -6.2), (-0.9, 10.0, -4.2))
    m.cube("leg_bl_c", "leg_bl", (0.95, 0.0, 4.2), (2.95, 10.0, 6.2))
    m.cube("leg_br_c", "leg_br", (-2.95, 0.0, 4.2), (-0.95, 10.0, 6.2))

    m.pack_box_uvs()
    img = Image.new("RGBA", (m.tex_w, m.tex_h), (0, 0, 0, 0))

    chestnut = hex_rgb("#9E6438")
    chestnut_dark = hex_rgb("#683D1E")
    chestnut_hi = hex_rgb("#B97B4A")
    cream = hex_rgb("#EFE2C8")
    ear_in = hex_rgb("#DFB79B")
    hoof = hex_rgb("#2C241E")
    nose = hex_rgb("#241B16")
    eye = hex_rgb("#19130F")
    eye_hi = hex_rgb("#F7EFE2")
    antler = hex_rgb("#D8C7A4")
    antler_dark = hex_rgb("#B09A74")

    m.paint_cube(img, "torso", chestnut, 0.09, 10)
    # Rich darker dorsal spine stripe
    m.paint_rect(img, "torso", "up", 2, 0, 4, 14, chestnut_dark, 0.06, 11)
    m.paint_rect(img, "torso", "up", 1, 1, 2, 13, chestnut_hi, 0.05, 12)
    m.paint_rect(img, "torso", "up", 4, 1, 5, 13, chestnut_hi, 0.05, 13)
    # Cream underbelly
    m.paint_fur_face(img, "torso", "down", cream, "v", 0.05, 14, 1.0)
    for f in ("east", "west"):
        m.paint_rect(img, "torso", f, 1, 6, 13, 7, cream, 0.04, 15)
        m.paint_rect(img, "torso", f, 0, 0, 14, 1, shade(chestnut, 0.85), 0.05, 16)
    m.paint_rect(img, "torso", "south", 1, 4, 5, 7, cream, 0.04, 17)

    # Fawn spots cutout overlay (transparent except crisp white dorsal/flank spots!)
    m.paint_cube(img, "fawn_spots_c", (0, 0, 0, 0), 0.0, 99)
    spot = (250, 244, 232, 255)
    for lx, ly in ((1, 2), (4, 3), (1, 6), (4, 7), (1, 10), (4, 11), (0, 4), (5, 8)):
        m.set_face_px(img, "fawn_spots_c", "up", lx, ly, spot)
    for f in ("east", "west"):
        for lx, ly in ((2, 1), (4, 2), (6, 1), (8, 2), (10, 1), (3, 3), (7, 3), (11, 2), (5, 4), (9, 4)):
            m.set_face_px(img, "fawn_spots_c", f, lx, ly, spot)

    # Neck with cream throat patch
    m.paint_cube(img, "neck_c", chestnut, 0.08, 20)
    m.paint_rect(img, "neck_c", "north", 1, 1, 3, 6, cream, 0.04, 21)
    m.paint_rect(img, "neck_c", "south", 1, 0, 3, 6, chestnut_dark, 0.05, 22)

    # Head + crisp non-derpy side-set eyes + dark nose tip
    m.paint_cube(img, "head_c", chestnut, 0.08, 30)
    m.paint_rect(img, "head_c", "up", 1, 0, 3, 5, chestnut_dark, 0.05, 31)
    m.paint_rect(img, "head_c", "down", 0, 0, 4, 6, cream, 0.04, 32)
    m.paint_rect(img, "head_c", "north", 1, 2, 3, 4, cream, 0.03, 33)
    # Warm, crisp dark eyes on outer-forward head sides (no white overwrite!)
    for f, ex in (("east", 1), ("west", 4)):
        m.set_face_px(img, "head_c", f, ex, 1, eye)
        m.set_face_px(img, "head_c", f, ex, 2, eye)
    m.set_face_px(img, "head_c", "north", 0, 1, eye)
    m.set_face_px(img, "head_c", "north", 3, 1, eye)

    m.paint_cube(img, "snout", chestnut_hi, 0.06, 35)
    m.paint_rect(img, "snout", "down", 0, 0, 3, 2, cream, 0.03, 36)
    m.paint_rect(img, "snout", "north", 0, 0, 3, 1, nose, 0.02, 37)
    m.set_face_px(img, "snout", "north", 1, 1, nose)

    # Tail: chestnut top, fluffy white underside flashed when fleeing!
    m.paint_cube(img, "tail_c", chestnut, 0.06, 40)
    m.paint_face(img, "tail_c", "down", cream, 0.03, 41)
    m.paint_face(img, "tail_c", "north", cream, 0.03, 42)
    m.paint_rect(img, "tail_c", "south", 0, 0, 2, 2, chestnut_dark, 0.04, 43)

    # Ears with soft pale interior
    for ename in ("ear_l", "ear_r"):
        m.paint_cube(img, ename, chestnut, 0.06, 45)
        m.paint_rect(img, ename, "north", 1, 0, 2, 2, ear_in, 0.03, 46)
        m.set_face_px(img, ename, "north", 0 if ename == "ear_r" else 2, 0, chestnut_dark)

    # Antlers with subtle bone tip shading
    for idx, aname in enumerate(("antler_l_main", "antler_l_brow", "antler_l_top", "antler_r_main", "antler_r_brow", "antler_r_top")):
        m.paint_cube(img, aname, antler if idx % 3 != 0 else mix(antler, antler_dark, 0.35), 0.07, 50 + idx)

    # Legs with darker lower shins & crisp hooves
    for i, lname in enumerate(("leg_fl_c", "leg_fr_c", "leg_bl_c", "leg_br_c")):
        m.paint_cube(img, lname, chestnut, 0.08, 60 + i)
        for f in ("north", "south", "east", "west"):
            m.paint_rect(img, lname, f, 0, 6, 2, 8, shade(chestnut, 0.85), 0.04, 65 + i)
            m.paint_rect(img, lname, f, 0, 8, 2, 10, hoof, 0.03, 70 + i)
        m.paint_face(img, lname, "down", hoof, 0.02, 75 + i)

    m.write(img)


# ---------------------------------------------------------------------------
# 2. GRIZZLY BEAR (128x64) — massive torso + shoulder hump, claws, muzzle
# ---------------------------------------------------------------------------

def build_grizzly_bear():
    m = ModelBuilder("grizzly_bear", tex_w=128, tex_h=64)
    # Hind legs at root so torso rears cleanly up on them during melee swipe!
    for lname, ox in (("leg_bl", 4.3), ("leg_br", -4.3)):
        m.bone(lname, (ox, 8.0, 5.5))
    # Body pivoted near hind hips
    m.bone("body", (0, 8.0, 5.2))
    m.bone("tail", (0, 13.0, 8.2), parent="body", rotation=(-15, 0, 0))
    m.bone("leg_fl", (4.2, 8.0, -6.3), parent="body")
    m.bone("leg_fr", (-4.2, 8.0, -6.3), parent="body")
    m.bone("head", (0, 14.0, -9.2), parent="body")
    m.bone("ear_left", (3.4, 18.8, -11.5), parent="head")
    m.bone("ear_right", (-3.4, 18.8, -11.5), parent="head")

    # Massive 14x11x18 torso + distinct raised shoulder hump 12x3x8
    m.cube("torso", "body", (-7, 6.2, -9.8), (7, 17.2, 8.2))
    m.cube("hump", "body", (-6, 17.0, -8.5), (6, 20.0, -0.5))
    m.cube("tail_c", "tail", (-1.5, 11.4, 8.25), (1.5, 14.4, 11.25))
    # Broad 9x8x8 head + protruding 5x4x4 snout + rounded 2x2x1 ears
    m.cube("head_c", "head", (-4.5, 10.6, -16.8), (4.5, 18.6, -8.8))
    m.cube("snout", "head", (-2.5, 10.8, -20.6), (2.5, 14.8, -16.6))
    m.cube("ear_l", "ear_left", (2.4, 18.4, -12.0), (4.4, 20.4, -11.0))
    m.cube("ear_r", "ear_right", (-4.4, 18.4, -12.0), (-2.4, 20.4, -11.0))
    # Chunky 5x8x5 legs with subtle X/Z offsets vs torso so zero coplanar faces
    m.cube("leg_fl_c", "leg_fl", (1.7, 0.0, -8.8), (6.7, 8.0, -3.8))
    m.cube("leg_fr_c", "leg_fr", (-6.7, 0.0, -8.8), (-1.7, 8.0, -3.8))
    m.cube("leg_bl_c", "leg_bl", (1.8, 0.0, 3.0), (6.8, 8.0, 8.0))
    m.cube("leg_br_c", "leg_br", (-6.8, 0.0, 3.0), (-1.8, 8.0, 8.0))

    m.pack_box_uvs()
    img = Image.new("RGBA", (m.tex_w, m.tex_h), (0, 0, 0, 0))

    umber = hex_rgb("#5A3B28")
    umber_dark = hex_rgb("#3C2518")
    grizzle = hex_rgb("#8C6C52")
    grizzle_hi = hex_rgb("#A88A6E")
    muzzle = hex_rgb("#9A7456")
    nose = hex_rgb("#1E1815")
    claw = hex_rgb("#241F1B")
    eye = hex_rgb("#17120F")
    eye_hi = hex_rgb("#E8DAC8")

    m.paint_cube(img, "torso", umber, 0.11, 20)
    # Grizzled frosted tips across upper back
    for ly in range(1, 14):
        for lx in range(1, 13):
            if hash2(lx, ly, 21) % 3 == 0:
                m.set_face_px(img, "torso", "up", lx, ly, grizzle)
            elif hash2(lx, ly, 22) % 5 == 0:
                m.set_face_px(img, "torso", "up", lx, ly, umber_dark)
    m.paint_fur_face(img, "torso", "down", umber_dark, "v", 0.08, 23, 0.9)
    for f in ("east", "west"):
        for ly in range(0, 4):
            for lx in range(0, 18):
                if hash2(lx, ly, 24) % 4 == 0:
                    m.set_face_px(img, "torso", f, lx, ly, grizzle)

    # Shoulder hump: rich grizzled silver-tan crown
    m.paint_cube(img, "hump", mix(umber, grizzle, 0.45), 0.12, 25)
    for ly in range(0, 8):
        for lx in range(0, 12):
            if hash2(lx, ly, 26) % 3 == 0:
                m.set_face_px(img, "hump", "up", lx, ly, grizzle_hi)

    m.paint_cube(img, "head_c", umber, 0.10, 30)
    # Slight grizzled forehead brow ridge
    m.paint_rect(img, "head_c", "north", 1, 1, 8, 3, mix(umber, grizzle, 0.3), 0.08, 31)
    # Expressive small eyes
    m.set_face_px(img, "head_c", "north", 2, 3, eye)
    m.set_face_px(img, "head_c", "north", 6, 3, eye)
    m.set_face_px(img, "head_c", "north", 2, 2, umber_dark)
    m.set_face_px(img, "head_c", "north", 6, 2, umber_dark)
    m.set_face_px(img, "head_c", "north", 1, 3, eye_hi)
    m.set_face_px(img, "head_c", "north", 7, 3, eye_hi)

    m.paint_cube(img, "snout", muzzle, 0.08, 35)
    m.paint_rect(img, "snout", "north", 1, 0, 4, 2, nose, 0.03, 36)
    m.paint_rect(img, "snout", "north", 1, 3, 4, 4, umber_dark, 0.03, 37)

    for ename in ("ear_l", "ear_r"):
        m.paint_cube(img, ename, umber_dark, 0.06, 40)
        m.set_face_px(img, ename, "north", 0 if ename == "ear_r" else 1, 1, muzzle)

    m.paint_cube(img, "tail_c", umber, 0.08, 42)

    # Chunky legs with dark lower paws & distinct front claws
    for i, lname in enumerate(("leg_fl_c", "leg_fr_c", "leg_bl_c", "leg_br_c")):
        m.paint_cube(img, lname, shade(umber, 0.94), 0.10, 50 + i)
        for f in ("north", "south", "east", "west"):
            m.paint_rect(img, lname, f, 0, 6, 5, 8, umber_dark, 0.06, 55 + i)
        # 3 crisp dark claws poking across lower front paw
        for cx in (0, 2, 4):
            m.set_face_px(img, lname, "north", cx, 7, claw)
        m.paint_face(img, lname, "down", claw, 0.04, 60 + i)

    m.write(img)


# ---------------------------------------------------------------------------
# 3. MOUNTAIN GOAT (64x64) — shaggy cream wool, beard, 3-segment curved horns
# ---------------------------------------------------------------------------

def build_mountain_goat():
    m = ModelBuilder("mountain_goat")
    m.bone("body", (0, 9.6, 0))
    m.bone("tail", (0, 12.6, 6.4), parent="body", rotation=(38, 0, 0))
    m.bone("head", (0, 12.8, -5.8), parent="body")
    m.bone("beard", (0, 11.4, -9.2), parent="head")
    m.bone("ear_left", (2.4, 15.2, -6.5), parent="head", rotation=(0, 0, -24))
    m.bone("ear_right", (-2.4, 15.2, -6.5), parent="head", rotation=(0, 0, 24))
    m.bone("horn_left", (1.4, 16.4, -6.4), parent="head")
    m.bone("horn_right", (-1.4, 16.4, -6.4), parent="head")
    for lname, (ox, oz) in (("leg_fl", (2.4, -3.9)), ("leg_fr", (-2.4, -3.9)), ("leg_bl", (2.45, 4.4)), ("leg_br", (-2.45, 4.4))):
        m.bone(lname, (ox, 7.2, oz))

    m.cube("torso", "body", (-4, 6.2, -6.5), (4, 14.2, 6.5))
    m.cube("tail_c", "tail", (-1, 11.2, 6.6), (1, 14.2, 8.6))
    m.cube("head_c", "head", (-2.5, 11.4, -11.8), (2.5, 16.4, -4.8))
    m.cube("beard_c", "beard", (-1, 8.6, -10.3), (1, 11.6, -8.3))
    m.cube("ear_l", "ear_left", (2.45, 14.3, -7.0), (5.45, 16.3, -6.0))
    m.cube("ear_r", "ear_right", (-5.45, 14.3, -7.0), (-2.45, 16.3, -6.0))

    # 3-segment curved swept-back ringed dark horns flaring gently outward
    m.cube("horn_l1", "horn_left", (1.0, 16.2, -6.8), (2.0, 19.2, -5.8), origin=(1.5, 16.2, -6.3), rotation=(-22, 0, -10))
    m.cube("horn_l2", "horn_left", (1.25, 18.6, -5.7), (2.25, 21.6, -4.7), origin=(1.75, 18.6, -5.2), rotation=(-52, 0, -14))
    m.cube("horn_l3", "horn_left", (1.55, 20.1, -3.5), (2.55, 22.1, -2.5), origin=(2.05, 20.1, -3.0), rotation=(-84, 0, -16))
    m.cube("horn_r1", "horn_right", (-2.0, 16.2, -6.8), (-1.0, 19.2, -5.8), origin=(-1.5, 16.2, -6.3), rotation=(-22, 0, 10))
    m.cube("horn_r2", "horn_right", (-2.25, 18.6, -5.7), (-1.25, 21.6, -4.7), origin=(-1.75, 18.6, -5.2), rotation=(-52, 0, 14))
    m.cube("horn_r3", "horn_right", (-2.55, 20.1, -3.5), (-1.55, 22.1, -2.5), origin=(-2.05, 20.1, -3.0), rotation=(-84, 0, 16))

    # Stocky 3x7x3 legs
    m.cube("leg_fl_c", "leg_fl", (0.9, 0.0, -5.4), (3.9, 7.0, -2.4))
    m.cube("leg_fr_c", "leg_fr", (-3.9, 0.0, -5.4), (-0.9, 7.0, -2.4))
    m.cube("leg_bl_c", "leg_bl", (0.95, 0.0, 2.9), (3.95, 7.0, 5.9))
    m.cube("leg_br_c", "leg_br", (-3.95, 0.0, 2.9), (-0.95, 7.0, 5.9))

    m.pack_box_uvs()
    img = Image.new("RGBA", (m.tex_w, m.tex_h), (0, 0, 0, 0))

    cream = hex_rgb("#ECE6D9")
    wool_hi = hex_rgb("#F7F3EA")
    wool_sh = hex_rgb("#CFC6B4")
    hoof = hex_rgb("#484644")
    hoof_split = hex_rgb("#262422")
    horn_dark = hex_rgb("#35322F")
    horn_ring = hex_rgb("#524D48")
    nose = hex_rgb("#685A52")
    amber = hex_rgb("#C99E34")
    pupil = hex_rgb("#1E1A16")

    m.paint_cube(img, "torso", cream, 0.08, 30)
    # Layered pixel-tuft shaggy shading
    for f in ("east", "west"):
        for lx in range(0, 13):
            for ly in range(0, 8):
                h = hash2(lx, ly // 2, 31) % 7
                if h == 0:
                    m.set_face_px(img, "torso", f, lx, ly, wool_hi)
                elif h == 1:
                    m.set_face_px(img, "torso", f, lx, ly, wool_sh)
        # Shaggy lower belly fringe
        for lx in range(0, 13, 2):
            m.set_face_px(img, "torso", f, lx, 7, wool_sh)

    m.paint_cube(img, "head_c", cream, 0.07, 34)
    m.paint_rect(img, "head_c", "north", 1, 0, 4, 2, wool_hi, 0.04, 35)
    m.paint_rect(img, "head_c", "north", 1, 3, 4, 5, nose, 0.04, 36)
    # Distinctive goat horizontal amber/dark pupils on outer head sides
    for f, ex in (("east", 1), ("west", 4)):
        m.set_face_px(img, "head_c", f, ex, 1, amber)
        m.set_face_px(img, "head_c", f, ex + (1 if f == "east" else -1), 1, amber)
        m.set_face_px(img, "head_c", f, ex, 1, pupil)
    m.set_face_px(img, "head_c", "north", 0, 1, pupil)
    m.set_face_px(img, "head_c", "north", 4, 1, pupil)

    m.paint_cube(img, "beard_c", wool_hi, 0.08, 38)
    m.paint_rect(img, "beard_c", "north", 0, 2, 2, 3, wool_sh, 0.04, 39)
    m.paint_cube(img, "tail_c", wool_hi, 0.06, 40)
    for ename in ("ear_l", "ear_r"):
        m.paint_cube(img, ename, cream, 0.06, 42)
        m.paint_rect(img, ename, "north", 1, 0, 2, 2, wool_sh, 0.03, 43)

    # Ringed dark charcoal horn segments
    for idx, hname in enumerate(("horn_l1", "horn_l2", "horn_l3", "horn_r1", "horn_r2", "horn_r3")):
        m.paint_cube(img, hname, horn_dark, 0.05, 45 + idx)
        for f in ("north", "south", "east", "west"):
            m.paint_rect(img, hname, f, 0, 0, 1, 1, horn_ring, 0.03, 48 + idx)
            if idx % 3 != 2:
                m.paint_rect(img, hname, f, 0, 2, 1, 3, horn_ring, 0.03, 50 + idx)

    # Cloven pale-grey hooves
    for i, lname in enumerate(("leg_fl_c", "leg_fr_c", "leg_bl_c", "leg_br_c")):
        m.paint_cube(img, lname, cream, 0.07, 55 + i)
        for f in ("north", "south", "east", "west"):
            m.paint_rect(img, lname, f, 0, 5, 3, 7, hoof, 0.04, 58 + i)
        m.set_face_px(img, lname, "north", 1, 6, hoof_split)
        m.paint_face(img, lname, "down", hoof_split, 0.02, 62 + i)

    m.write(img)


# ---------------------------------------------------------------------------
# 4. DESERT FOX (64x64) — slim fennec body, huge flared ears, bushy tail
# ---------------------------------------------------------------------------

def build_desert_fox():
    m = ModelBuilder("desert_fox")
    m.bone("body", (0, 6.8, 0))
    m.bone("tail", (0, 7.2, 4.9), parent="body", rotation=(-10, 0, 0))
    m.bone("head", (0, 8.2, -4.4), parent="body")
    m.bone("ear_left", (1.8, 10.2, -6.2), parent="head", rotation=(6, 0, -32))
    m.bone("ear_right", (-1.8, 10.2, -6.2), parent="head", rotation=(6, 0, 32))
    for lname, (ox, oz) in (("leg_fl", (1.5, -3.5)), ("leg_fr", (-1.5, -3.5)), ("leg_bl", (1.55, 3.5)), ("leg_br", (-1.55, 3.5))):
        m.bone(lname, (ox, 5.1, oz))

    m.cube("torso", "body", (-2.5, 4.6, -5.0), (2.5, 9.6, 5.0))
    m.cube("tail_c", "tail", (-1.5, 5.4, 5.05), (1.5, 8.4, 13.05))
    m.cube("head_c", "head", (-2.5, 6.4, -9.2), (2.5, 10.4, -4.2), inflate=0.04)
    m.cube("snout", "head", (-1.5, 6.45, -12.0), (1.5, 8.45, -9.0))
    # Oversized flared 3x5x1 fennec ears!
    m.cube("ear_l", "ear_left", (1.0, 10.0, -6.8), (4.0, 15.0, -5.8))
    m.cube("ear_r", "ear_right", (-4.0, 10.0, -6.8), (-1.0, 15.0, -5.8))
    # Dainty 2x5x2 legs
    m.cube("leg_fl_c", "leg_fl", (0.4, 0.0, -4.5), (2.4, 5.0, -2.5))
    m.cube("leg_fr_c", "leg_fr", (-2.4, 0.0, -4.5), (-0.4, 5.0, -2.5))
    m.cube("leg_bl_c", "leg_bl", (0.55, 0.0, 2.5), (2.55, 5.0, 4.5))
    m.cube("leg_br_c", "leg_br", (-2.55, 0.0, 2.5), (-0.55, 5.0, 4.5))

    m.pack_box_uvs()
    img = Image.new("RGBA", (m.tex_w, m.tex_h), (0, 0, 0, 0))

    apricot = hex_rgb("#E1AF72")
    sandy_hi = hex_rgb("#F0CFA0")
    back_warm = hex_rgb("#C99156")
    cream = hex_rgb("#FAF2E4")
    ear_pink = hex_rgb("#F2D9CE")
    dark = hex_rgb("#352418")
    eye = hex_rgb("#19130F")
    eye_hi = hex_rgb("#FFFFFF")

    m.paint_cube(img, "torso", apricot, 0.08, 40)
    m.paint_rect(img, "torso", "up", 1, 0, 4, 10, back_warm, 0.06, 41)
    m.paint_fur_face(img, "torso", "down", cream, "v", 0.04, 42, 1.0)
    for f in ("east", "west"):
        m.paint_rect(img, "torso", f, 0, 4, 10, 5, cream, 0.04, 43)

    m.paint_cube(img, "head_c", sandy_hi, 0.07, 45)
    m.paint_rect(img, "head_c", "up", 1, 0, 4, 4, back_warm, 0.05, 46)
    m.paint_rect(img, "head_c", "north", 0, 2, 5, 4, cream, 0.03, 47)
    # Bright crisp dark eyes (no white overwrite!)
    m.set_face_px(img, "head_c", "north", 1, 1, eye)
    m.set_face_px(img, "head_c", "north", 3, 1, eye)
    m.set_face_px(img, "head_c", "north", 1, 2, eye)
    m.set_face_px(img, "head_c", "north", 3, 2, eye)

    m.paint_cube(img, "snout", cream, 0.05, 50)
    m.paint_rect(img, "snout", "up", 0, 0, 3, 3, sandy_hi, 0.05, 51)
    m.set_face_px(img, "snout", "north", 1, 0, dark)

    for ename in ("ear_l", "ear_r"):
        m.paint_cube(img, ename, apricot, 0.06, 55)
        m.paint_rect(img, ename, "north", 1, 1, 2, 5, ear_pink, 0.03, 56)
        # Dark-brown fennec ear tips!
        m.paint_rect(img, ename, "north", 0, 0, 3, 1, dark, 0.03, 57)
        m.paint_rect(img, ename, "south", 0, 0, 3, 1, dark, 0.03, 58)
        m.paint_face(img, ename, "up", dark, 0.02, 59)

    # Bushy apricot tail with crisp dark tip!
    m.paint_cube(img, "tail_c", apricot, 0.09, 60)
    m.paint_rect(img, "tail_c", "up", 0, 0, 3, 2, cream, 0.04, 61)
    m.paint_rect(img, "tail_c", "up", 0, 5, 3, 8, dark, 0.04, 62)
    m.paint_rect(img, "tail_c", "east", 5, 0, 8, 3, dark, 0.04, 63)
    m.paint_rect(img, "tail_c", "west", 0, 0, 3, 3, dark, 0.04, 64)
    m.paint_face(img, "tail_c", "south", dark, 0.04, 65)

    for i, lname in enumerate(("leg_fl_c", "leg_fr_c", "leg_bl_c", "leg_br_c")):
        m.paint_cube(img, lname, sandy_hi, 0.06, 70 + i)
        for f in ("north", "south", "east", "west"):
            m.paint_rect(img, lname, f, 0, 4, 2, 5, dark, 0.03, 75 + i)

    m.write(img)


# ---------------------------------------------------------------------------
# 5. MARSH FROG (64x64) — squat body, top eye domes, vocal sac, 2-seg hind legs
# ---------------------------------------------------------------------------

def build_marsh_frog():
    m = ModelBuilder("marsh_frog")
    m.bone("body", (0, 2.2, 0))
    m.bone("head", (0, 3.4, -2.0), parent="body")
    m.bone("vocal_sac", (0, 2.2, -2.4), parent="head")
    m.bone("leg_fl", (3.0, 2.6, -2.4), parent="body")
    m.bone("leg_fr", (-3.0, 2.6, -2.4), parent="body")
    # Two-segment folded hind legs (hip -> thigh -> knee/shin + webbed foot)
    m.bone("leg_bl", (3.0, 2.6, 1.8), parent="body")
    m.bone("shin_bl", (3.8, 1.6, 4.0), parent="leg_bl")
    m.bone("leg_br", (-3.0, 2.6, 1.8), parent="body")
    m.bone("shin_br", (-3.8, 1.6, 4.0), parent="leg_br")

    m.cube("torso", "body", (-3, 1.0, -3.6), (3, 5.0, 3.4))
    # Prominent top-mounted 2x2x2 eye domes
    m.cube("eye_left", "head", (0.8, 4.85, -3.2), (2.8, 6.85, -1.2))
    m.cube("eye_right", "head", (-2.8, 4.85, -3.2), (-0.8, 6.85, -1.2))
    # Animated vocal sac under chin
    m.cube("vocal_sac_c", "vocal_sac", (-2.0, 0.75, -3.75), (2.0, 2.75, -0.75))
    # Short splayed front legs + webbed forefoot
    m.cube("leg_fl_c", "leg_fl", (2.8, 0.2, -3.2), (4.8, 3.2, -1.2))
    m.cube("foot_fl", "leg_fl", (3.1, 0.0, -4.6), (5.1, 1.0, -2.6))
    m.cube("leg_fr_c", "leg_fr", (-4.8, 0.2, -3.2), (-2.8, 3.2, -1.2))
    m.cube("foot_fr", "leg_fr", (-5.1, 0.0, -4.6), (-3.1, 1.0, -2.6))
    # Folded 2-segment hind legs (thigh + shin + wide webbed hind foot)
    m.cube("thigh_bl", "leg_bl", (2.85, 1.08, 0.6), (4.85, 4.08, 4.6))
    m.cube("shin_bl_c", "shin_bl", (3.05, 0.25, 1.2), (5.05, 2.25, 5.2))
    m.cube("foot_bl", "shin_bl", (3.2, 0.0, -1.0), (6.2, 1.0, 2.0))
    m.cube("thigh_br", "leg_br", (-4.85, 1.08, 0.6), (-2.85, 4.08, 4.6))
    m.cube("shin_br_c", "shin_br", (-5.05, 0.25, 1.2), (-3.05, 2.25, 5.2))
    m.cube("foot_br", "shin_br", (-6.2, 0.0, -1.0), (-3.2, 1.0, 2.0))

    m.pack_box_uvs()
    img = Image.new("RGBA", (m.tex_w, m.tex_h), (0, 0, 0, 0))

    olive = hex_rgb("#5E8A38")
    moss_dark = hex_rgb("#3A5B22")
    moss_hi = hex_rgb("#7BA848")
    belly = hex_rgb("#DCE6A8")
    sac = hex_rgb("#E8EFA6")
    mouth = hex_rgb("#2C3B1A")
    gold = hex_rgb("#E6B838")
    pupil = hex_rgb("#161410")

    m.paint_cube(img, "torso", olive, 0.09, 50)
    # Rich dark forest mottling blotches on back
    for lx, ly in ((1, 1), (4, 2), (2, 4), (0, 5), (4, 5), (3, 1)):
        m.set_face_px(img, "torso", "up", lx, ly, moss_dark)
    for lx, ly in ((2, 2), (3, 3)):
        m.set_face_px(img, "torso", "up", lx, ly, moss_hi)
    m.paint_fur_face(img, "torso", "down", belly, "v", 0.04, 51, 1.0)
    # Wide flat mouthline across front
    m.paint_rect(img, "torso", "north", 0, 2, 6, 3, mouth, 0.02, 52)
    m.paint_rect(img, "torso", "north", 0, 3, 6, 4, belly, 0.03, 53)

    m.paint_cube(img, "vocal_sac_c", sac, 0.05, 55)
    for ename in ("eye_left", "eye_right"):
        m.paint_cube(img, ename, olive, 0.06, 57)
        m.paint_face(img, ename, "north", gold, 0.03, 58)
        m.set_face_px(img, ename, "north", 0, 1, pupil)
        m.set_face_px(img, ename, "north", 1, 1, pupil)
        m.set_face_px(img, ename, "north", 0, 0, (255, 250, 220, 255))

    for cname in ("leg_fl_c", "leg_fr_c", "thigh_bl", "thigh_br", "shin_bl_c", "shin_br_c"):
        m.paint_cube(img, cname, olive, 0.09, 60)
        m.set_face_px(img, cname, "up", 0, 1, moss_dark)
    for cname in ("foot_fl", "foot_fr", "foot_bl", "foot_br"):
        m.paint_cube(img, cname, mix(olive, belly, 0.35), 0.06, 65)

    m.write(img)


# ---------------------------------------------------------------------------
# 6. WOLF (64x64) — athletic timber-grey, fuller chest ruff, charcoal saddle
# ---------------------------------------------------------------------------

def build_wolf():
    m = ModelBuilder("wolf")
    m.bone("body", (0, 10.6, 0))
    m.bone("tail", (0, 12.6, 7.2), parent="body", rotation=(-18, 0, 0))
    m.bone("head", (0, 12.0, -6.6), parent="body")
    m.bone("ear_left", (2.0, 14.8, -7.8), parent="head")
    m.bone("ear_right", (-2.0, 14.8, -7.8), parent="head")
    for lname, (ox, oz) in (("leg_fl", (2.1, -5.0)), ("leg_fr", (-2.1, -5.0)), ("leg_bl", (2.15, 5.2)), ("leg_br", (-2.15, 5.2))):
        m.bone(lname, (ox, 8.2, oz))

    m.cube("torso", "body", (-3.5, 7.2, -6.5), (3.5, 14.2, 7.5))
    m.cube("ruff", "body", (-4.0, 6.8, -7.2), (4.0, 13.8, -2.2), inflate=0.04)
    m.cube("tail_c", "tail", (-1.5, 10.6, 7.35), (1.5, 13.6, 16.35))
    m.cube("head_c", "head", (-3.0, 9.6, -12.2), (3.0, 14.6, -6.2))
    m.cube("muzzle", "head", (-1.5, 9.65, -16.0), (1.5, 12.65, -12.0))
    m.cube("ear_l", "ear_left", (0.9, 14.5, -8.3), (2.9, 17.5, -7.3))
    m.cube("ear_r", "ear_right", (-2.9, 14.5, -8.3), (-0.9, 17.5, -7.3))
    m.cube("leg_fl_c", "leg_fl", (0.4, 0.0, -6.3), (3.4, 8.0, -3.3))
    m.cube("leg_fr_c", "leg_fr", (-3.4, 0.0, -6.3), (-0.4, 8.0, -3.3))
    m.cube("leg_bl_c", "leg_bl", (0.45, 0.0, 3.7), (3.45, 8.0, 6.7))
    m.cube("leg_br_c", "leg_br", (-3.45, 0.0, 3.7), (-0.45, 8.0, 6.7))

    m.pack_box_uvs()
    img = Image.new("RGBA", (m.tex_w, m.tex_h), (0, 0, 0, 0))

    grey = hex_rgb("#888D96")
    charcoal = hex_rgb("#464A52")
    silver = hex_rgb("#D8DCE2")
    dark_nose = hex_rgb("#212328")
    amber = hex_rgb("#E2B652")
    pupil = hex_rgb("#181A1E")

    m.paint_cube(img, "torso", grey, 0.09, 60)
    # Charcoal dorsal saddle
    m.paint_rect(img, "torso", "up", 1, 0, 6, 14, charcoal, 0.08, 61)
    m.paint_fur_face(img, "torso", "down", silver, "v", 0.05, 62, 1.0)
    for f in ("east", "west"):
        m.paint_rect(img, "torso", f, 1, 0, 13, 2, charcoal, 0.07, 63)

    # Silver-white chest ruff
    m.paint_cube(img, "ruff", mix(grey, silver, 0.55), 0.10, 64)
    m.paint_rect(img, "ruff", "up", 1, 0, 7, 5, charcoal, 0.07, 65)
    m.paint_rect(img, "ruff", "north", 1, 1, 7, 7, silver, 0.06, 66)

    m.paint_cube(img, "head_c", grey, 0.08, 70)
    m.paint_rect(img, "head_c", "up", 1, 0, 5, 6, charcoal, 0.06, 71)
    m.paint_rect(img, "head_c", "north", 0, 3, 6, 5, silver, 0.04, 72)
    # Pale-amber wolf eyes
    m.set_face_px(img, "head_c", "north", 1, 2, amber)
    m.set_face_px(img, "head_c", "north", 4, 2, amber)
    m.set_face_px(img, "head_c", "north", 1, 2, pupil)
    m.set_face_px(img, "head_c", "north", 4, 2, pupil)
    m.set_face_px(img, "head_c", "north", 0, 2, amber)
    m.set_face_px(img, "head_c", "north", 5, 2, amber)

    m.paint_cube(img, "muzzle", silver, 0.05, 74)
    m.paint_rect(img, "muzzle", "up", 0, 0, 3, 4, grey, 0.05, 75)
    m.set_face_px(img, "muzzle", "north", 1, 0, dark_nose)

    for ename in ("ear_l", "ear_r"):
        m.paint_cube(img, ename, charcoal, 0.05, 78)
        m.set_face_px(img, ename, "north", 0 if ename == "ear_r" else 1, 2, silver)

    m.paint_cube(img, "tail_c", grey, 0.09, 80)
    m.paint_rect(img, "tail_c", "up", 0, 0, 3, 9, charcoal, 0.07, 81)
    m.paint_face(img, "tail_c", "south", charcoal, 0.05, 82)
    m.paint_face(img, "tail_c", "down", silver, 0.04, 83)

    for i, lname in enumerate(("leg_fl_c", "leg_fr_c", "leg_bl_c", "leg_br_c")):
        m.paint_cube(img, lname, grey, 0.08, 85 + i)
        for f in ("north", "south", "east", "west"):
            m.paint_rect(img, lname, f, 0, 6, 3, 8, silver, 0.04, 89 + i)

    m.write(img)


# ---------------------------------------------------------------------------
# 7. COYOTE (64x64) — lankier desert canine, slender legs, tall pointed ears
# ---------------------------------------------------------------------------

def build_coyote():
    m = ModelBuilder("coyote")
    m.bone("body", (0, 10.4, 0))
    m.bone("tail", (0, 11.4, 6.4), parent="body", rotation=(-28, 0, 0))
    m.bone("head", (0, 11.6, -6.2), parent="body")
    m.bone("ear_left", (1.6, 13.8, -7.2), parent="head", rotation=(0, 0, -8))
    m.bone("ear_right", (-1.6, 13.8, -7.2), parent="head", rotation=(0, 0, 8))
    for lname, (ox, oz) in (("leg_fl", (1.8, -4.6)), ("leg_fr", (-1.8, -4.6)), ("leg_bl", (1.85, 4.6)), ("leg_br", (-1.85, 4.6))):
        m.bone(lname, (ox, 8.2, oz))

    m.cube("torso", "body", (-3.0, 7.6, -6.2), (3.0, 13.6, 6.8))
    m.cube("tail_c", "tail", (-1.5, 9.6, 6.55), (1.5, 12.6, 14.55))
    m.cube("head_c", "head", (-2.5, 9.8, -11.0), (2.5, 13.8, -6.0))
    m.cube("muzzle", "head", (-1.0, 9.85, -14.8), (1.0, 11.85, -10.8))
    # Taller pointed 2x4x1 ears
    m.cube("ear_l", "ear_left", (0.7, 13.7, -7.6), (2.7, 17.7, -6.6))
    m.cube("ear_r", "ear_right", (-2.7, 13.7, -7.6), (-0.7, 17.7, -6.6))
    # Slender 2x8x2 legs
    m.cube("leg_fl_c", "leg_fl", (0.8, 0.0, -5.6), (2.8, 8.0, -3.6))
    m.cube("leg_fr_c", "leg_fr", (-2.8, 0.0, -5.6), (-0.8, 8.0, -3.6))
    m.cube("leg_bl_c", "leg_bl", (0.85, 0.0, 3.6), (2.85, 8.0, 5.6))
    m.cube("leg_br_c", "leg_br", (-2.85, 0.0, 3.6), (-0.85, 8.0, 5.6))

    m.pack_box_uvs()
    img = Image.new("RGBA", (m.tex_w, m.tex_h), (0, 0, 0, 0))

    ochre = hex_rgb("#C49862")
    grizzle = hex_rgb("#7C684E")
    cream = hex_rgb("#EDE0C4")
    dark = hex_rgb("#2C2218")
    gold_eye = hex_rgb("#D99E36")

    m.paint_cube(img, "torso", ochre, 0.10, 70)
    # Grizzled grey-brown back speckles
    for ly in range(0, 13):
        for lx in range(0, 6):
            if hash2(lx, ly, 71) % 3 == 0:
                m.set_face_px(img, "torso", "up", lx, ly, grizzle)
    m.paint_fur_face(img, "torso", "down", cream, "v", 0.05, 72, 1.0)
    for f in ("east", "west"):
        m.paint_rect(img, "torso", f, 0, 4, 13, 6, cream, 0.05, 73)

    m.paint_cube(img, "head_c", ochre, 0.09, 75)
    m.paint_rect(img, "head_c", "up", 1, 0, 4, 5, grizzle, 0.07, 76)
    m.paint_rect(img, "head_c", "north", 0, 2, 5, 4, cream, 0.04, 77)
    m.set_face_px(img, "head_c", "north", 1, 1, gold_eye)
    m.set_face_px(img, "head_c", "north", 3, 1, gold_eye)
    m.set_face_px(img, "head_c", "north", 1, 1, dark)
    m.set_face_px(img, "head_c", "north", 3, 1, dark)
    m.set_face_px(img, "head_c", "north", 0, 1, gold_eye)
    m.set_face_px(img, "head_c", "north", 4, 1, gold_eye)

    m.paint_cube(img, "muzzle", cream, 0.06, 79)
    m.paint_rect(img, "muzzle", "up", 0, 0, 2, 4, ochre, 0.05, 80)
    m.set_face_px(img, "muzzle", "north", 0, 0, dark)
    m.set_face_px(img, "muzzle", "north", 1, 0, dark)

    for ename in ("ear_l", "ear_r"):
        m.paint_cube(img, ename, ochre, 0.07, 82)
        m.paint_rect(img, ename, "north", 0, 0, 2, 1, dark, 0.03, 83)
        m.paint_rect(img, ename, "south", 0, 0, 2, 1, dark, 0.03, 84)
        m.paint_rect(img, ename, "north", 0, 2, 2, 4, cream, 0.03, 85)

    m.paint_cube(img, "tail_c", ochre, 0.09, 86)
    m.paint_rect(img, "tail_c", "up", 0, 0, 3, 5, grizzle, 0.06, 87)
    m.paint_rect(img, "tail_c", "up", 0, 5, 3, 8, dark, 0.04, 88)
    m.paint_face(img, "tail_c", "south", dark, 0.04, 89)

    for i, lname in enumerate(("leg_fl_c", "leg_fr_c", "leg_bl_c", "leg_br_c")):
        m.paint_cube(img, lname, mix(ochre, cream, 0.3), 0.07, 92 + i)
        for f in ("north", "south", "east", "west"):
            m.paint_rect(img, lname, f, 0, 6, 2, 8, grizzle, 0.04, 96 + i)

    m.write(img)


# ---------------------------------------------------------------------------
# 8. SLIME PET (64x64) — two-layer translucent gel, floor-anchored origin (0,0,0)
# ---------------------------------------------------------------------------

def build_slime():
    m = ModelBuilder("slime")
    # Floor-anchored origin (0,0,0) so squash-and-stretch never floats or sinks!
    m.bone("body", (0, 0, 0))
    m.bone("face_awake", (0, 4, -8.04), parent="body", visibility=True)
    m.bone("face_sleepy", (0, 4, -8.04), parent="body", visibility=False)

    # Emit dense inner core BEFORE translucent outer shell for clean DepthRead layering.
    m.cube("core", "body", (-6, 1, -6), (6, 6, 6))
    m.cube("shell", "body", (-8, 0, -8), (8, 8, 8))
    m.cube("face_awake_c", "face_awake", (-5, 2, -8.04), (5, 6, -8.04))
    m.cube("face_sleepy_c", "face_sleepy", (-5, 2, -8.04), (5, 6, -8.04))

    m.pack_box_uvs()
    img = Image.new("RGBA", (m.tex_w, m.tex_h), (0, 0, 0, 0))

    # Bright, clean neutral jelly base (tinted dynamically by DyePalette.GlassTint!).
    core_col = (242, 242, 242, 226)
    shell_col = (252, 252, 252, 162)
    m.paint_cube(img, "core", core_col, 0.04, 100)
    m.paint_cube(img, "shell", shell_col, 0.025, 110)

    # Soft bottom rim shadow & crisp glossy specular sheen on outer shell.
    for f in ("north", "south", "east", "west"):
        w, h = m.face_size("shell", f)
        m.paint_rect(img, "shell", f, 0, h - 1, w, h, (218, 218, 222, 180))
        m.paint_rect(img, "shell", f, 1, 0, w - 1, 1, (255, 255, 255, 195))
    for lx, ly in ((2, 2), (3, 2), (2, 3), (3, 3), (4, 2), (2, 4), (11, 10), (12, 10)):
        m.set_face_px(img, "shell", "up", lx, ly, (255, 255, 255, 232))

    clear = (0, 0, 0, 0)
    dark = (22, 22, 28, 255)
    shine = (255, 255, 255, 255)
    m.paint_cube(img, "face_awake_c", clear, 0.0, 114)
    # Adorable wide-set SCP-999 dot eyes + distinct gentle smile below (10x4 plane)
    for ex in (1, 2, 7, 8):
        for ey in (0, 1):
            m.set_face_px(img, "face_awake_c", "north", ex, ey, dark)
    m.set_face_px(img, "face_awake_c", "north", 1, 0, shine)
    m.set_face_px(img, "face_awake_c", "north", 7, 0, shine)
    m.set_face_px(img, "face_awake_c", "north", 3, 2, dark)
    m.set_face_px(img, "face_awake_c", "north", 4, 3, dark)
    m.set_face_px(img, "face_awake_c", "north", 5, 3, dark)
    m.set_face_px(img, "face_awake_c", "north", 6, 2, dark)

    m.paint_cube(img, "face_sleepy_c", clear, 0.0, 115)
    # Relaxed closed u-u sleepy eyes + separate calm tiny smile
    for px in (1, 2, 7, 8):
        m.set_face_px(img, "face_sleepy_c", "north", px, 1, dark)
    m.set_face_px(img, "face_sleepy_c", "north", 0, 0, dark)
    m.set_face_px(img, "face_sleepy_c", "north", 3, 0, dark)
    m.set_face_px(img, "face_sleepy_c", "north", 6, 0, dark)
    m.set_face_px(img, "face_sleepy_c", "north", 9, 0, dark)
    m.set_face_px(img, "face_sleepy_c", "north", 4, 3, dark)
    m.set_face_px(img, "face_sleepy_c", "north", 5, 3, dark)

    m.write(img)


# ---------------------------------------------------------------------------
# Splayed Animal-Hide Pelt Rugs: terrain.png 215..218 + items.png 195..198
# ---------------------------------------------------------------------------

def rug_mask(bushy_tail: bool) -> list[list[bool]]:
    """Exact 16x16 footprint matching ChunkMeshBuilder.AppendPeltRug sub-boxes."""
    rects = [
        (3, 3, 13, 12),   # Main torso
        (5, 1, 11, 3),    # Neck & head
        (6, 0, 10, 1),    # Snout tip
        (6, 12, 10, 14),  # Tail base
        (6, 14, 10, 16) if bushy_tail else (7, 14, 9, 16),
        (1, 2, 3, 5), (0, 2, 1, 4),     # FL leg + paw
        (13, 2, 15, 5), (15, 2, 16, 4), # FR leg + paw
        (1, 10, 3, 13), (0, 11, 1, 13), # BL leg + paw
        (13, 10, 15, 13), (15, 11, 16, 13), # BR leg + paw
    ]
    mask = [[False] * 16 for _ in range(16)]
    for x0, y0, x1, y1 in rects:
        for y in range(y0, y1):
            for x in range(x0, x1):
                mask[y][x] = True
    return mask


def paint_splayed_hide(
    edge_hex: str,
    dark_hex: str,
    mid_hex: str,
    hi_hex: str,
    accent_hex: str,
    claw_hex: str,
    tail_tip_hex: str,
    bushy_tail: bool,
    ruff_hex: str | None = None,
    seed: int = 215,
    outline_hex: str | None = None,
) -> list[list[tuple[int, int, int, int]]]:
    mask = rug_mask(bushy_tail)
    c_edge = hex_rgb(edge_hex)
    c_dark = hex_rgb(dark_hex)
    c_mid = hex_rgb(mid_hex)
    c_hi = hex_rgb(hi_hex)
    c_acc = hex_rgb(accent_hex)
    c_claw = hex_rgb(claw_hex)
    c_tip = hex_rgb(tail_tip_hex)
    c_ruff = hex_rgb(ruff_hex) if ruff_hex else None
    c_out = hex_rgb(outline_hex) if outline_hex else None

    out = [[(0, 0, 0, 0) for _ in range(16)] for _ in range(16)]
    for y in range(16):
        for x in range(16):
            if not mask[y][x]:
                continue
            border = (
                x == 0 or x == 15 or y == 0 or y == 15
                or not mask[y - 1][x] or not mask[y + 1][x]
                or not mask[y][x - 1] or not mask[y][x + 1]
            )
            # Paws / claws at outer corners
            if (x == 0 or x == 15) and (y in (2, 3, 11, 12)):
                out[y][x] = c_claw
            # Dark/accent tail tip
            elif y >= 14 and 6 <= x <= 9:
                out[y][x] = c_tip
            # Snout & nose
            elif y == 0 and 7 <= x <= 8:
                out[y][x] = c_claw
            elif c_out is not None and border:
                out[y][x] = c_out
            # Subtle eye dots on head contour
            elif y == 2 and x in (6, 9):
                out[y][x] = c_claw
            # Lighter edge trim along hide flanks
            elif border:
                out[y][x] = c_edge
            # Darker dorsal spine stripe running from head to tail
            elif 7 <= x <= 8 and 3 <= y <= 13:
                h = hash2(x, y, seed + 1) % 3
                out[y][x] = c_dark if h else shade(c_dark, 0.88)
            # Optional pale ruff across shoulders (Wolf!)
            elif c_ruff is not None and 3 <= y <= 5 and 4 <= x <= 11:
                out[y][x] = c_ruff if hash2(x, y, seed + 2) % 3 != 0 else c_hi
            else:
                # Layered fur grain along body axis
                h = hash2(x, y // 2, seed) % 10
                if h >= 8:
                    out[y][x] = c_hi
                elif h == 7:
                    out[y][x] = c_acc
                elif h <= 1:
                    out[y][x] = c_dark
                else:
                    out[y][x] = c_mid
    return out


def update_rug_tiles_and_sprites():
    terrain = Image.open(TERRAIN_PATH).convert("RGBA")
    assert terrain.size == (256, 256), f"Expected 256x256 terrain.png, got {terrain.size}"
    items = Image.open(ITEMS_PATH).convert("RGBA")
    assert items.size == (273, 273), f"Expected 273x273 gridded items.png, got {items.size}"

    specs = [
        # (terrain_tile, item_sprite, edge, dark, mid, hi, accent, claw, tail_tip, bushy, ruff, outline, seed)
        (215, 195, "#4E2E19", "#341C0E", "#653B21", "#855233", "#764427", "#1C130E", "#3D2212", False, None, "#241309", 215), # Bearskin
        (216, 196, "#F2DEC0", "#B06E35", "#D99A5B", "#EAC08A", "#C78344", "#2E2018", "#332219", True,  None, "#5A3318", 216), # Foxskin
        (217, 197, "#C6CCD2", "#3C4048", "#7E848E", "#AEB4BC", "#616670", "#222429", "#32353C", True,  "#E4E8EE", "#282B32", 217), # Wolfskin
        (218, 198, "#E5D0AA", "#785838", "#BA8E56", "#D9B67E", "#96744C", "#2A2016", "#2E2319", True,  None, "#4B351E", 218), # Coyoteskin
    ]

    for t_slot, i_slot, edge, dark, mid, hi, acc, claw, tip, bushy, ruff, outline, seed in specs:
        # Placed rug tile in terrain.png (clean edge trim, transparent outside hide)
        t_px = paint_splayed_hide(edge, dark, mid, hi, acc, claw, tip, bushy, ruff, seed, outline_hex=None)
        tc, tr = t_slot % 16, t_slot // 16
        tox, toy = tc * 16, tr * 16
        for y in range(16):
            for x in range(16):
                terrain.putpixel((tox + x, toy + y), t_px[y][x])

        # Flat held/inventory sprite in items.png (crisp dark hue-shifted 1px outline)
        i_px = paint_splayed_hide(edge, dark, mid, hi, acc, claw, tip, bushy, ruff, seed, outline_hex=outline)
        ic, ir = i_slot % 16, i_slot // 16
        iox, ioy = 1 + ic * 17, 1 + ir * 17
        for y in range(16):
            for x in range(16):
                items.putpixel((iox + x, ioy + y), i_px[y][x])

    terrain.save(TERRAIN_PATH, "PNG")
    items.save(ITEMS_PATH, "PNG")
    print("Updated terrain.png splayed rug tiles 215..218 and items.png rug sprites 195..198 (all other tiles & grid untouched).")


def multi_rug_rects_bear() -> list[tuple[int, int, int, int]]:
    return [
        (12, 0, 20, 2), (10, 2, 22, 5), (9, 5, 23, 8),
        (8, 3, 10, 5), (22, 3, 24, 5),
        (5, 8, 27, 16), (6, 16, 26, 28), (5, 28, 27, 38), (8, 38, 24, 42),
        (12, 42, 20, 45), (14, 45, 18, 48),
        (2, 8, 5, 14), (0, 7, 2, 13), (27, 8, 30, 14), (30, 7, 32, 13),
        (2, 30, 5, 37), (0, 32, 2, 38), (27, 30, 30, 37), (30, 32, 32, 38),
    ]


def multi_rug_rects_wolf() -> list[tuple[int, int, int, int]]:
    return [
        (13, 0, 19, 2), (11, 2, 21, 5), (9, 5, 23, 8),
        (9, 2, 11, 5), (21, 2, 23, 5),
        (6, 8, 26, 14), (8, 14, 24, 21), (7, 21, 25, 25),
        (12, 25, 20, 29), (13, 29, 19, 32),
        (3, 8, 6, 13), (1, 7, 3, 12), (26, 8, 29, 13), (29, 7, 31, 12),
        (3, 20, 7, 24), (1, 21, 3, 25), (25, 20, 29, 24), (29, 21, 31, 25),
    ]


def multi_rug_rects_coyote() -> list[tuple[int, int, int, int]]:
    return [
        (6, 0, 10, 2), (5, 2, 11, 6), (4, 2, 5, 5), (11, 2, 12, 5),
        (3, 6, 13, 16), (4, 16, 12, 20),
        (6, 20, 10, 26), (5, 26, 11, 30), (6, 30, 10, 32),
        (1, 7, 3, 11), (13, 7, 15, 11), (1, 15, 3, 19), (13, 15, 15, 19),
    ]


def multi_rug_rects_fox() -> list[tuple[int, int, int, int]]:
    return [
        (6, 1, 10, 3), (5, 3, 11, 7), (3, 2, 5, 6), (11, 2, 13, 6),
        (4, 7, 12, 16), (5, 16, 11, 18),
        (5, 18, 11, 22), (4, 22, 12, 28), (5, 28, 11, 31), (6, 31, 10, 32),
        (2, 8, 4, 11), (12, 8, 14, 11), (2, 14, 4, 17), (12, 14, 14, 17),
    ]


def paint_multi_hide(
    tw: int,
    tl: int,
    rects: list[tuple[int, int, int, int]],
    edge_hex: str,
    dark_hex: str,
    mid_hex: str,
    hi_hex: str,
    accent_hex: str,
    claw_hex: str,
    tail_tip_hex: str,
    tail_start_y: int,
    head_end_y: int,
    eye_y: int,
    eye_dx: int,
    ruff_hex: str | None = None,
    ruff_range: tuple[int, int] = (0, 0),
    muzzle_hex: str | None = None,
    seed: int = 221,
) -> list[list[tuple[int, int, int, int]]]:
    w, h = tw * 16, tl * 16
    mask = [[False] * w for _ in range(h)]
    for x0, y0, x1, y1 in rects:
        for y in range(y0, y1):
            for x in range(x0, x1):
                mask[y][x] = True

    c_edge = hex_rgb(edge_hex)
    c_dark = hex_rgb(dark_hex)
    c_mid = hex_rgb(mid_hex)
    c_hi = hex_rgb(hi_hex)
    c_acc = hex_rgb(accent_hex)
    c_claw = hex_rgb(claw_hex)
    c_tip = hex_rgb(tail_tip_hex)
    c_ruff = hex_rgb(ruff_hex) if ruff_hex else None
    c_muz = hex_rgb(muzzle_hex) if muzzle_hex else None
    cx = w / 2.0

    # Find horizontal outer bounds for paw claws
    out = [[(0, 0, 0, 0) for _ in range(w)] for _ in range(h)]
    for y in range(h):
        for x in range(w):
            if not mask[y][x]:
                continue
            border = (
                x == 0 or x == w - 1 or y == 0 or y == h - 1
                or not mask[y - 1][x] or not mask[y + 1][x]
                or not mask[y][x - 1] or not mask[y][x + 1]
            )
            dist_center = abs(x + 0.5 - cx)
            outer_paw = (tw == 2 and (x <= 1 or x >= w - 2) and (y % 2 == 0 or x == 0 or x == w - 1)) or (tw == 1 and (x <= 2 or x >= w - 3) and (x == 1 or x == w - 2 or y in (8, 10, 14, 16)))
            if y <= 1 and dist_center <= 2.0:
                out[y][x] = c_claw  # nose tip
            elif outer_paw and border:
                out[y][x] = c_claw  # dark claws on splayed paws
            elif y >= tail_start_y and dist_center <= (4.0 if tw == 2 else 3.5):
                out[y][x] = c_tip
            elif y == eye_y and abs(dist_center - eye_dx) < 0.6:
                out[y][x] = c_claw
            elif c_muz is not None and 2 <= y <= 4 and dist_center <= (3.5 if tw == 2 else 2.0):
                out[y][x] = c_muz
            elif border:
                out[y][x] = c_edge
            elif dist_center <= (2.0 if tw == 2 else 1.1) and head_end_y <= y < tail_start_y:
                out[y][x] = c_dark if (hash2(x, y, seed + 1) % 3) else shade(c_dark, 0.88)
            elif c_ruff is not None and ruff_range[0] <= y < ruff_range[1] and dist_center <= 8.0:
                out[y][x] = c_ruff if (hash2(x, y // 2, seed + 2) % 3 != 0) else c_hi
            else:
                v = hash2(x, y // 2, seed) % 12
                if v >= 10:
                    out[y][x] = c_hi
                elif v >= 8:
                    out[y][x] = c_acc
                elif v <= 1:
                    out[y][x] = c_dark
                else:
                    out[y][x] = c_mid
    return out


def update_multiblock_rug_tiles():
    terrain = Image.open(TERRAIN_PATH).convert("RGBA")
    assert terrain.size == (256, 256), f"Expected 256x256 terrain.png, got {terrain.size}"

    specs = [
        # (base_tile, tw, tl, rects, edge, dark, mid, hi, acc, claw, tip, tail_y, head_y, eye_y, eye_dx, ruff, ruff_rng, muzzle, seed)
        (221, 2, 3, multi_rug_rects_bear(),   "#4F2F19", "#2F190C", "#653C22", "#885636", "#784829", "#1A110C", "#3A2011", 44, 6, 4, 3.5, None,      (0, 0),  "#A07655", 221),
        (227, 2, 2, multi_rug_rects_wolf(),   "#C8CFD6", "#393E46", "#7F8690", "#B4BAC2", "#616772", "#1F2227", "#2F333A", 28, 6, 4, 2.5, "#E4E9EF", (8, 13), "#D8DCE2", 227),
        (231, 1, 2, multi_rug_rects_coyote(), "#E6D2AE", "#725537", "#BE925A", "#DBB882", "#9A774E", "#261C12", "#2D2218", 27, 5, 4, 1.5, None,      (0, 0),  "#EFE2C8", 231),
        (233, 1, 2, multi_rug_rects_fox(),    "#F6E3C6", "#AC6B33", "#DC9D5D", "#EEC48E", "#C98546", "#2C1E16", "#312016", 27, 6, 4, 1.5, None,      (0, 0),  "#FAF2E4", 233),
    ]

    for base_tile, tw, tl, rects, edge, dark, mid, hi, acc, claw, tip, tail_y, head_y, eye_y, eye_dx, ruff, ruff_rng, muzzle, seed in specs:
        canvas = paint_multi_hide(tw, tl, rects, edge, dark, mid, hi, acc, claw, tip, tail_y, head_y, eye_y, eye_dx, ruff, ruff_rng, muzzle, seed)
        idx = 0
        for v in range(tl):
            for u in range(tw):
                slot = base_tile + idx
                tc, tr = slot % 16, slot // 16
                tox, toy = tc * 16, tr * 16
                for py in range(16):
                    for px in range(16):
                        terrain.putpixel((tox + px, toy + py), canvas[v * 16 + py][u * 16 + px])
                idx += 1

    terrain.save(TERRAIN_PATH, "PNG")
    print("Updated terrain.png multi-block rug tiles 221..234 (0..220 and 235..255 untouched).")


def main() -> int:
    build_deer()
    build_grizzly_bear()
    build_mountain_goat()
    build_desert_fox()
    build_marsh_frog()
    build_wolf()
    build_coyote()
    build_slime()
    update_rug_tiles_and_sprites()
    update_multiblock_rug_tiles()
    print("Done generating all overhauled wildlife/slime models, textures, and pelt rugs.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
