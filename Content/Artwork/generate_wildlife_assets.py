"""Generate all 8 new MDSM wildlife/slime Generic Blockbench (.bbmodel) models,
exact-fit 64x64 pixel-art mob textures, 8 terrain tiles (213..220), and
24 item sprites (171..194) matching MDSM's existing pixel-art style.

Preserves all existing Content/Blocks/terrain.png tiles (0..212) and
Content/Items/items.png tiles (0..170) and #4A4A52 grid lines byte-for-byte.
"""

from __future__ import annotations

import json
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


def hex_rgb(h: str) -> tuple[int, int, int, int]:
    h = h.lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), 255)


def shade(rgba: tuple[int, int, int, int], factor: float) -> tuple[int, int, int, int]:
    r, g, b, a = rgba
    return (
        max(0, min(255, int(round(r * factor)))),
        max(0, min(255, int(round(g * factor)))),
        max(0, min(255, int(round(b * factor)))),
        a,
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
            abs(dx - round(dx)) < 1e-4
            and abs(dy - round(dy)) < 1e-4
            and abs(dz - round(dz)) < 1e-4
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

    def paint_face(self, img: Image.Image, cube_name: str, face: str, color: tuple[int, int, int, int], noise: float = 0.06, seed: int = 1):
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

    def paint_cube(self, img: Image.Image, cube_name: str, base: tuple[int, int, int, int], noise: float = 0.07, seed: int = 1):
        self.paint_face(img, cube_name, "up", shade(base, 1.12), noise, seed + 1)
        self.paint_face(img, cube_name, "down", shade(base, 0.78), noise, seed + 2)
        self.paint_face(img, cube_name, "north", shade(base, 1.02), noise, seed + 3)
        self.paint_face(img, cube_name, "south", shade(base, 0.90), noise, seed + 4)
        self.paint_face(img, cube_name, "east", shade(base, 0.95), noise, seed + 5)
        self.paint_face(img, cube_name, "west", shade(base, 0.95), noise, seed + 6)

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
        print(f"Wrote {self.name}.bbmodel + {self.name}.png ({len(self.elements)} cubes, {used}/{TEX_W*TEX_H} UV px, coplanar={len(coplanar)})")


# ---------------------------------------------------------------------------
# 8 New Mob Models & Exact-Fit 64x64 Box UV Textures
# ---------------------------------------------------------------------------

def build_deer():
    m = ModelBuilder("deer")
    m.bone("root", (0, 0, 0))
    m.bone("body", (0, 13, 0), "root")
    m.cube("torso", "body", (-3, 10.04, -6), (3, 16.04, 6))
    m.bone("neck", (0, 15, -5.5), "body", rotation=(-24, 0, 0))
    m.cube("neck_cube", "neck", (-1.5, 14.5, -7), (1.5, 19.5, -4))
    m.bone("head", (0, 19.2, -7.2), "neck")
    m.cube("cranium", "head", (-2, 18.04, -10.04), (2, 22.04, -5.04))
    m.cube("muzzle", "head", (-1, 18.1, -12.0), (1, 20.1, -10.0), inflate=0.02)
    m.bone("snout", (0, 19.1, -12.2), "head")

    m.bone("ear_left", (2, 21.5, -7), "head", rotation=(0, 0, -28))
    m.cube("ear_left_c", "ear_left", (2.04, 21, -7.5), (3.04, 24, -5.5))
    m.bone("ear_right", (-2, 21.5, -7), "head", rotation=(0, 0, 28))
    m.cube("ear_right_c", "ear_right", (-3.04, 21, -7.5), (-2.04, 24, -5.5))

    m.bone("antler_left", (1.2, 22, -6.8), "head", rotation=(-10, 0, -18))
    m.cube("antler_l_main", "antler_left", (0.92, 22.12, -7), (1.92, 27.12, -6))
    m.cube("antler_l_tine", "antler_left", (0.96, 24, -9), (1.96, 25, -7), origin=(1.46, 24.5, -7), rotation=(25, 0, 0))

    m.bone("antler_right", (-1.2, 22, -6.8), "head", rotation=(-10, 0, 18))
    m.cube("antler_r_main", "antler_right", (-1.92, 22.12, -7), (-0.92, 27.12, -6))
    m.cube("antler_r_tine", "antler_right", (-1.96, 24, -9), (-0.96, 25, -7), origin=(-1.46, 24.5, -7), rotation=(25, 0, 0))

    m.bone("tail", (0, 15, 6), "body")
    m.cube("tail_c", "tail", (-1, 13.08, 6.06), (1, 16.08, 8.06), origin=(0, 15, 6), rotation=(22, 0, 0))

    for lname, x, z in (("leg_fl", 2.0, -4.5), ("leg_fr", -2.0, -4.5), ("leg_bl", 2.0, 4.5), ("leg_br", -2.0, 4.5)):
        m.bone(lname, (x, 10, z), "root")
        m.cube(f"{lname}_c", lname, (x - 1, 0, z - 1), (x + 1, 10, z + 1), inflate=-0.04 if "f" in lname else -0.02)

    m.pack_box_uvs()
    img = Image.new("RGBA", (TEX_W, TEX_H), (0, 0, 0, 0))
    coat = hex_rgb("#9B6A42")
    dark = hex_rgb("#6E482A")
    cream = hex_rgb("#E8DAC2")
    antler = hex_rgb("#DFD2B8")
    hoof = hex_rgb("#2C2018")
    eye = hex_rgb("#1B1410")

    m.paint_cube(img, "torso", coat, 0.08, 11)
    m.paint_face(img, "torso", "down", cream, 0.04, 12)
    m.paint_cube(img, "neck_cube", coat, 0.07, 13)
    m.paint_cube(img, "cranium", coat, 0.06, 14)
    m.paint_cube(img, "muzzle", shade(coat, 0.85), 0.05, 15)
    m.paint_face(img, "muzzle", "north", hex_rgb("#352419"), 0.02, 16)
    m.set_face_px(img, "cranium", "north", 0, 1, eye)
    m.set_face_px(img, "cranium", "north", 3, 1, eye)
    m.paint_cube(img, "ear_left_c", coat, 0.06, 17)
    m.paint_face(img, "ear_left_c", "north", cream, 0.04, 18)
    m.paint_cube(img, "ear_right_c", coat, 0.06, 19)
    m.paint_face(img, "ear_right_c", "north", cream, 0.04, 20)
    for cn in ("antler_l_main", "antler_l_tine", "antler_r_main", "antler_r_tine"):
        m.paint_cube(img, cn, antler, 0.08, 21)
    m.paint_cube(img, "tail_c", coat, 0.05, 22)
    m.paint_face(img, "tail_c", "south", cream, 0.04, 23)
    m.paint_face(img, "tail_c", "down", cream, 0.04, 24)
    for lname in ("leg_fl_c", "leg_fr_c", "leg_bl_c", "leg_br_c"):
        m.paint_cube(img, lname, dark, 0.06, 25)
        m.paint_face(img, lname, "down", hoof, 0.02, 26)
        for face in ("north", "south", "east", "west"):
            m.set_face_px(img, lname, face, 0, 9, hoof)
            m.set_face_px(img, lname, face, 1, 9, hoof)
    m.write(img)


def build_grizzly_bear():
    m = ModelBuilder("grizzly_bear")
    m.bone("root", (0, 0, 0))
    m.bone("body", (0, 13, 0), "root")
    m.cube("torso", "body", (-6, 8.04, -7), (6, 18.04, 7))
    m.cube("shoulder_hump", "body", (-5, 18.08, -6), (5, 20.08, 0))
    m.bone("tail", (0, 14, 7), "body")
    m.cube("tail_c", "tail", (-1.5, 12.12, 7.06), (1.5, 15.12, 9.06))

    m.bone("head", (0, 15, -7), "body")
    m.cube("cranium", "head", (-4, 12.06, -13.06), (4, 19.06, -7.06))
    m.cube("muzzle", "head", (-2, 12.12, -16.08), (2, 15.12, -13.08))
    m.bone("snout", (0, 13.6, -16.2), "head")

    m.bone("ear_left", (3, 19, -9.5), "head")
    m.cube("ear_l_c", "ear_left", (2.06, 19.1, -10.5), (4.06, 21.1, -9.5))
    m.bone("ear_right", (-3, 19, -9.5), "head")
    m.cube("ear_r_c", "ear_right", (-4.06, 19.1, -10.5), (-2.06, 21.1, -9.5))

    for lname, x, z in (("leg_fl", 4.0, -4.5), ("leg_fr", -4.0, -4.5), ("leg_bl", 4.0, 4.5), ("leg_br", -4.0, 4.5)):
        m.bone(lname, (x, 8, z), "root")
        m.cube(f"{lname}_c", lname, (x - 2, 0, z - 2), (x + 2, 8, z + 2), inflate=-0.02 if "f" in lname else -0.04)

    m.pack_box_uvs()
    img = Image.new("RGBA", (TEX_W, TEX_H), (0, 0, 0, 0))
    fur = hex_rgb("#6B4226")
    dark_fur = hex_rgb("#4A2D18")
    muzzle = hex_rgb("#A67B53")
    nose = hex_rgb("#1E1510")
    claw = hex_rgb("#2C221A")

    m.paint_cube(img, "torso", fur, 0.10, 31)
    m.paint_cube(img, "shoulder_hump", shade(fur, 0.90), 0.10, 32)
    m.paint_cube(img, "tail_c", dark_fur, 0.08, 33)
    m.paint_cube(img, "cranium", fur, 0.09, 34)
    m.paint_cube(img, "muzzle", muzzle, 0.07, 35)
    m.set_face_px(img, "muzzle", "north", 1, 0, nose)
    m.set_face_px(img, "muzzle", "north", 2, 0, nose)
    m.set_face_px(img, "cranium", "north", 1, 2, nose)
    m.set_face_px(img, "cranium", "north", 6, 2, nose)
    m.paint_cube(img, "ear_l_c", dark_fur, 0.08, 36)
    m.paint_cube(img, "ear_r_c", dark_fur, 0.08, 37)
    for lname in ("leg_fl_c", "leg_fr_c", "leg_bl_c", "leg_br_c"):
        m.paint_cube(img, lname, dark_fur, 0.09, 38)
        for lx in range(4):
            m.set_face_px(img, lname, "north", lx, 7, claw)
        m.paint_face(img, lname, "down", claw, 0.04, 39)
    m.write(img)


def build_mountain_goat():
    m = ModelBuilder("mountain_goat")
    m.bone("root", (0, 0, 0))
    m.bone("body", (0, 10, 0), "root")
    m.cube("torso", "body", (-3.5, 7.04, -6), (3.5, 14.04, 6))
    m.bone("tail", (0, 13, 6), "body")
    m.cube("tail_c", "tail", (-1, 12.1, 6.06), (1, 15.1, 8.06), origin=(0, 13, 6), rotation=(28, 0, 0))

    m.bone("head", (0, 13.5, -6), "body")
    m.cube("cranium", "head", (-2.5, 12.08, -11.06), (2.5, 17.08, -5.06))
    m.cube("muzzle", "head", (-1.5, 12.12, -13.08), (1.5, 15.12, -11.08))
    m.bone("snout", (0, 13.6, -13.2), "head")
    m.bone("beard", (0, 12, -11), "head")
    m.cube("beard_c", "beard", (-1, 9.04, -12.04), (1, 12.04, -10.04), inflate=-0.04)

    m.bone("ear_left", (2.5, 15.5, -8), "head", rotation=(0, 0, -25))
    m.cube("ear_l_c", "ear_left", (2.54, 14.5, -8.5), (3.54, 16.5, -6.5))
    m.bone("ear_right", (-2.5, 15.5, -8), "head", rotation=(0, 0, 25))
    m.cube("ear_r_c", "ear_right", (-3.54, 14.5, -8.5), (-2.54, 16.5, -6.5))

    m.bone("horn_left", (1.3, 17.1, -8), "head", rotation=(26, 0, -8))
    m.cube("horn_l_c", "horn_left", (0.8, 17.1, -8.5), (1.8, 22.1, -7.5))
    m.bone("horn_right", (-1.3, 17.1, -8), "head", rotation=(26, 0, 8))
    m.cube("horn_r_c", "horn_right", (-1.8, 17.1, -8.5), (-0.8, 22.1, -7.5))

    for lname, x, z in (("leg_fl", 2.0, -4.0), ("leg_fr", -2.0, -4.0), ("leg_bl", 2.0, 4.0), ("leg_br", -2.0, 4.0)):
        m.bone(lname, (x, 7, z), "root")
        m.cube(f"{lname}_c", lname, (x - 1.5, 0, z - 1.5), (x + 1.5, 7, z + 1.5), inflate=-0.04 if "f" in lname else -0.02)

    m.pack_box_uvs()
    img = Image.new("RGBA", (TEX_W, TEX_H), (0, 0, 0, 0))
    wool = hex_rgb("#ECE6D9")
    shag = hex_rgb("#CFC7B6")
    horn = hex_rgb("#352E28")
    hoof = hex_rgb("#241F1B")
    eye = hex_rgb("#1C1A14")

    m.paint_cube(img, "torso", wool, 0.08, 41)
    m.paint_cube(img, "tail_c", wool, 0.06, 42)
    m.paint_cube(img, "cranium", wool, 0.06, 43)
    m.paint_cube(img, "muzzle", shag, 0.05, 44)
    m.paint_face(img, "muzzle", "north", hex_rgb("#483F3A"), 0.03, 45)
    m.set_face_px(img, "cranium", "north", 0, 2, eye)
    m.set_face_px(img, "cranium", "north", 4, 2, eye)
    m.paint_cube(img, "beard_c", shag, 0.08, 46)
    m.paint_cube(img, "ear_l_c", shag, 0.06, 47)
    m.paint_cube(img, "ear_r_c", shag, 0.06, 48)
    m.paint_cube(img, "horn_l_c", horn, 0.09, 49)
    m.paint_cube(img, "horn_r_c", horn, 0.09, 50)
    for lname in ("leg_fl_c", "leg_fr_c", "leg_bl_c", "leg_br_c"):
        m.paint_cube(img, lname, shag, 0.06, 51)
        for lx in range(3):
            m.set_face_px(img, lname, "north", lx, 6, hoof)
            m.set_face_px(img, lname, "south", lx, 6, hoof)
    m.write(img)


def build_desert_fox():
    m = ModelBuilder("desert_fox")
    m.bone("root", (0, 0, 0))
    m.bone("body", (0, 7, 0), "root")
    m.cube("torso", "body", (-2.5, 5.04, -4.5), (2.5, 9.04, 4.5))
    m.bone("tail", (0, 7.5, 4.5), "body", rotation=(-14, 0, 0))
    m.cube("tail_c", "tail", (-1.5, 6.08, 4.56), (1.5, 9.08, 11.56))

    m.bone("head", (0, 8, -4.5), "body")
    m.cube("cranium", "head", (-2.5, 6.08, -9.56), (2.5, 10.08, -4.56))
    m.cube("muzzle", "head", (-1, 6.12, -12.58), (1, 8.12, -9.58))
    m.bone("snout", (0, 7.1, -12.7), "head")

    # Oversized iconic fennec ears
    m.bone("ear_left", (1.8, 10.1, -6.5), "head", rotation=(0, -8, -14))
    m.cube("ear_l_c", "ear_left", (0.5, 10.1, -7.0), (3.5, 16.1, -6.0))
    m.bone("ear_right", (-1.8, 10.1, -6.5), "head", rotation=(0, 8, 14))
    m.cube("ear_r_c", "ear_right", (-3.5, 10.1, -7.0), (-0.5, 16.1, -6.0))

    for lname, x, z in (("leg_fl", 1.5, -3.0), ("leg_fr", -1.5, -3.0), ("leg_bl", 1.5, 3.0), ("leg_br", -1.5, 3.0)):
        m.bone(lname, (x, 5, z), "root")
        m.cube(f"{lname}_c", lname, (x - 1, 0, z - 1), (x + 1, 5, z + 1), inflate=-0.04 if "f" in lname else -0.02)

    m.pack_box_uvs()
    img = Image.new("RGBA", (TEX_W, TEX_H), (0, 0, 0, 0))
    sand = hex_rgb("#E2B97F")
    warm = hex_rgb("#C99658")
    cream = hex_rgb("#F7EDD4")
    ear_in = hex_rgb("#DF9F8E")
    dark = hex_rgb("#3B2B1E")
    eye = hex_rgb("#19120D")

    m.paint_cube(img, "torso", sand, 0.06, 61)
    m.paint_face(img, "torso", "down", cream, 0.04, 62)
    m.paint_cube(img, "tail_c", sand, 0.07, 63)
    m.paint_face(img, "tail_c", "south", dark, 0.04, 64)
    m.paint_cube(img, "cranium", sand, 0.06, 65)
    m.paint_cube(img, "muzzle", cream, 0.04, 66)
    m.set_face_px(img, "muzzle", "north", 0, 0, dark)
    m.set_face_px(img, "muzzle", "north", 1, 0, dark)
    m.set_face_px(img, "cranium", "north", 0, 2, eye)
    m.set_face_px(img, "cranium", "north", 4, 2, eye)
    for cn in ("ear_l_c", "ear_r_c"):
        m.paint_cube(img, cn, warm, 0.06, 67)
        for ly in range(1, 5):
            m.set_face_px(img, cn, "north", 1, ly, ear_in)
    for lname in ("leg_fl_c", "leg_fr_c", "leg_bl_c", "leg_br_c"):
        m.paint_cube(img, lname, warm, 0.05, 68)
        m.paint_face(img, lname, "down", dark, 0.03, 69)
    m.write(img)


def build_marsh_frog():
    m = ModelBuilder("marsh_frog")
    m.bone("root", (0, 0, 0))
    m.bone("body", (0, 3, 0), "root")
    m.cube("torso", "body", (-4, 1.04, -3), (4, 5.04, 5))
    m.bone("head", (0, 3.5, -3), "body")
    m.cube("cranium", "head", (-4, 2.08, -6.06), (4, 5.08, -3.06), inflate=0.04)
    m.bone("snout", (0, 3.5, -6.2), "head")

    m.bone("eye_left", (2.5, 5.1, -4.5), "head")
    m.cube("eye_l_c", "eye_left", (1.5, 5.14, -5.5), (3.5, 7.14, -3.5))
    m.bone("eye_right", (-2.5, 5.1, -4.5), "head")
    m.cube("eye_r_c", "eye_right", (-3.5, 5.14, -5.5), (-1.5, 7.14, -3.5))

    m.bone("leg_fl", (3.5, 2.5, -2.5), "root")
    m.cube("leg_fl_c", "leg_fl", (3.08, 0, -4.5), (5.08, 3, -2.5))
    m.bone("leg_fr", (-3.5, 2.5, -2.5), "root")
    m.cube("leg_fr_c", "leg_fr", (-5.08, 0, -4.5), (-3.08, 3, -2.5))

    m.bone("leg_bl", (4.2, 2.5, 2.5), "root")
    m.cube("leg_bl_thigh", "leg_bl", (4.06, 0.12, 0.5), (6.06, 3.12, 5.5))
    m.cube("leg_bl_foot", "leg_bl", (4.12, 0, -1.5), (7.12, 1, 2.5), inflate=-0.02)

    m.bone("leg_br", (-4.2, 2.5, 2.5), "root")
    m.cube("leg_br_thigh", "leg_br", (-6.06, 0.12, 0.5), (-4.06, 3.12, 5.5))
    m.cube("leg_br_foot", "leg_br", (-7.12, 0, -1.5), (-4.12, 1, 2.5), inflate=-0.02)

    m.pack_box_uvs()
    img = Image.new("RGBA", (TEX_W, TEX_H), (0, 0, 0, 0))
    moss = hex_rgb("#5A7D36")
    dark = hex_rgb("#3E5824")
    belly = hex_rgb("#C9C77B")
    gold = hex_rgb("#E8B93A")
    pupil = hex_rgb("#161A0D")

    m.paint_cube(img, "torso", moss, 0.09, 71)
    m.paint_face(img, "torso", "down", belly, 0.05, 72)
    m.paint_cube(img, "cranium", moss, 0.07, 73)
    m.paint_face(img, "cranium", "north", shade(moss, 0.92), 0.04, 74)
    for lx in range(1, 7):
        m.set_face_px(img, "cranium", "north", lx, 2, dark)
    for cn in ("eye_l_c", "eye_r_c"):
        m.paint_cube(img, cn, moss, 0.05, 75)
        m.paint_face(img, cn, "north", gold, 0.02, 76)
        m.set_face_px(img, cn, "north", 0, 0, pupil)
        m.set_face_px(img, cn, "north", 1, 0, pupil)
    for cn in ("leg_fl_c", "leg_fr_c", "leg_bl_thigh", "leg_br_thigh"):
        m.paint_cube(img, cn, dark, 0.08, 77)
    for cn in ("leg_bl_foot", "leg_br_foot"):
        m.paint_cube(img, cn, shade(moss, 0.85), 0.06, 78)
    m.write(img)


def build_wolf():
    m = ModelBuilder("wolf")
    m.bone("root", (0, 0, 0))
    m.bone("body", (0, 10, 0), "root")
    m.cube("torso", "body", (-3, 7.04, -3), (3, 12.04, 7))
    m.cube("ruff", "body", (-3.5, 6.5, -7.06), (3.5, 12.5, -3.06), inflate=0.04)
    m.bone("tail", (0, 11, 7), "body", rotation=(-18, 0, 0))
    m.cube("tail_c", "tail", (-1, 9.08, 7.06), (1, 11.08, 14.06))

    m.bone("head", (0, 11, -7.1), "body")
    m.cube("cranium", "head", (-2.5, 8.5, -12.14), (2.5, 13.5, -7.14))
    m.cube("muzzle", "head", (-1, 8.56, -15.18), (1, 10.56, -12.18))
    m.bone("snout", (0, 9.6, -15.3), "head")

    m.bone("ear_left", (1.8, 13.5, -9), "head")
    m.cube("ear_l_c", "ear_left", (0.8, 13.54, -9.5), (2.8, 16.54, -8.5))
    m.bone("ear_right", (-1.8, 13.5, -9), "head")
    m.cube("ear_r_c", "ear_right", (-2.8, 13.54, -9.5), (-0.8, 16.54, -8.5))

    for lname, x, z in (("leg_fl", 2.0, -5.0), ("leg_fr", -2.0, -5.0), ("leg_bl", 2.0, 5.0), ("leg_br", -2.0, 5.0)):
        m.bone(lname, (x, 7, z), "root")
        m.cube(f"{lname}_c", lname, (x - 1, 0, z - 1), (x + 1, 7, z + 1), inflate=-0.04 if "f" in lname else -0.02)

    m.pack_box_uvs()
    img = Image.new("RGBA", (TEX_W, TEX_H), (0, 0, 0, 0))
    coat = hex_rgb("#96989C")
    ruff = hex_rgb("#7A7C82")
    light = hex_rgb("#D2D4D8")
    dark = hex_rgb("#35383E")
    amber = hex_rgb("#D9B24C")

    m.paint_cube(img, "torso", coat, 0.08, 81)
    m.paint_face(img, "torso", "down", light, 0.04, 82)
    m.paint_cube(img, "ruff", ruff, 0.10, 83)
    m.paint_cube(img, "tail_c", coat, 0.09, 84)
    m.paint_face(img, "tail_c", "south", dark, 0.04, 85)
    m.paint_cube(img, "cranium", coat, 0.07, 86)
    m.paint_cube(img, "muzzle", light, 0.05, 87)
    m.set_face_px(img, "muzzle", "north", 0, 0, dark)
    m.set_face_px(img, "muzzle", "north", 1, 0, dark)
    m.set_face_px(img, "cranium", "north", 0, 2, amber)
    m.set_face_px(img, "cranium", "north", 4, 2, amber)
    m.paint_cube(img, "ear_l_c", ruff, 0.07, 88)
    m.paint_cube(img, "ear_r_c", ruff, 0.07, 89)
    for lname in ("leg_fl_c", "leg_fr_c", "leg_bl_c", "leg_br_c"):
        m.paint_cube(img, lname, light, 0.06, 90)
        m.paint_face(img, lname, "down", dark, 0.03, 91)
    m.write(img)


def build_coyote():
    m = ModelBuilder("coyote")
    m.bone("root", (0, 0, 0))
    m.bone("body", (0, 11, 0), "root")
    m.cube("torso", "body", (-2.5, 8.04, -5), (2.5, 13.04, 5))
    m.bone("tail", (0, 11.5, 5), "body", rotation=(-24, 0, 0))
    m.cube("tail_c", "tail", (-1, 9.58, 5.06), (1, 11.58, 12.06))

    m.bone("head", (0, 12.2, -5), "body")
    m.cube("cranium", "head", (-2.5, 10.08, -10.06), (2.5, 14.08, -5.06))
    m.cube("muzzle", "head", (-1, 10.12, -14.10), (1, 12.12, -10.10))
    m.bone("snout", (0, 11.1, -14.2), "head")

    m.bone("ear_left", (1.6, 14.1, -7), "head")
    m.cube("ear_l_c", "ear_left", (0.6, 14.12, -7.5), (2.6, 17.12, -6.5))
    m.bone("ear_right", (-1.6, 14.1, -7), "head")
    m.cube("ear_r_c", "ear_right", (-2.6, 14.12, -7.5), (-0.6, 17.12, -6.5))

    for lname, x, z in (("leg_fl", 1.6, -3.5), ("leg_fr", -1.6, -3.5), ("leg_bl", 1.6, 3.5), ("leg_br", -1.6, 3.5)):
        m.bone(lname, (x, 8, z), "root")
        m.cube(f"{lname}_c", lname, (x - 1, 0, z - 1), (x + 1, 8, z + 1), inflate=-0.04 if "f" in lname else -0.02)

    m.pack_box_uvs()
    img = Image.new("RGBA", (TEX_W, TEX_H), (0, 0, 0, 0))
    ochre = hex_rgb("#C89B62")
    rust = hex_rgb("#9E6E3C")
    cream = hex_rgb("#EBD8B5")
    dark = hex_rgb("#35261A")
    eye = hex_rgb("#E0C454")

    m.paint_cube(img, "torso", ochre, 0.09, 95)
    m.paint_face(img, "torso", "down", cream, 0.05, 96)
    m.paint_cube(img, "tail_c", rust, 0.08, 97)
    m.paint_face(img, "tail_c", "south", dark, 0.04, 98)
    m.paint_cube(img, "cranium", ochre, 0.08, 99)
    m.paint_cube(img, "muzzle", cream, 0.05, 100)
    m.set_face_px(img, "muzzle", "north", 0, 0, dark)
    m.set_face_px(img, "muzzle", "north", 1, 0, dark)
    m.set_face_px(img, "cranium", "north", 0, 1, eye)
    m.set_face_px(img, "cranium", "north", 4, 1, eye)
    m.paint_cube(img, "ear_l_c", rust, 0.08, 101)
    m.paint_cube(img, "ear_r_c", rust, 0.08, 102)
    for lname in ("leg_fl_c", "leg_fr_c", "leg_bl_c", "leg_br_c"):
        m.paint_cube(img, lname, cream, 0.06, 103)
        m.paint_face(img, lname, "down", dark, 0.03, 104)
    m.write(img)


def build_slime():
    m = ModelBuilder("slime")
    m.bone("root", (0, 0, 0))
    m.bone("body", (0, 0, 0), "root")
    # Squishy ~1.0 wide x ~0.5 tall outer gel shell + rounded top cap + inner core
    # Draw inner core BEFORE translucent outer shell & dome so DepthRead layers gel cleanly over it.
    m.cube("core", "body", (-5, 1.5, -5), (5, 5.5, 5))
    m.cube("shell", "body", (-8, 0, -8), (8, 7, 8))
    m.cube("dome", "body", (-6, 7.04, -6), (6, 9.04, 6))
    # Separate thin face plates offset forward from north plane (z=-8) for crisp dark SCP-999 face (mutually exclusive)
    m.bone("face_awake", (0, 3.5, -8.06), "body")
    m.cube("face_awake_c", "face_awake", (-4, 2, -8.06), (4, 6, -8.06))
    m.bone("face_sleepy", (0, 3.5, -8.10), "body", visibility=False)
    m.cube("face_sleepy_c", "face_sleepy", (-4, 2, -8.10), (4, 6, -8.10))

    m.pack_box_uvs()
    img = Image.new("RGBA", (TEX_W, TEX_H), (0, 0, 0, 0))
    # Neutral white/light-grey with translucent gel alpha so DyeColor tint produces all 16 vivid colors cleanly!
    shell_c = (240, 240, 240, 178)
    dome_c = (252, 252, 252, 165)
    core_c = (198, 198, 198, 225)
    m.paint_cube(img, "shell", shell_c, 0.04, 111)
    m.paint_cube(img, "dome", dome_c, 0.03, 112)
    m.paint_cube(img, "core", core_c, 0.06, 113)
    # Highlight sheen speckles along top/front rim
    for lx, ly in ((2, 2), (3, 2), (2, 3), (12, 3)):
        m.set_face_px(img, "shell", "up", lx, ly, (255, 255, 255, 215))

    # Crisp transparent face overlays with dark charcoal eyes & cute smile (rendered untinted!)
    clear = (0, 0, 0, 0)
    dark = (22, 22, 28, 255)
    shine = (255, 255, 255, 255)
    m.paint_cube(img, "face_awake_c", clear, 0.0, 114)
    # Awake SCP-999 cute dot eyes + gentle smile on 8x4 face
    for ex, ey in ((1, 1), (1, 2), (6, 1), (6, 2)):
        m.set_face_px(img, "face_awake_c", "north", ex, ey, dark)
    m.set_face_px(img, "face_awake_c", "north", 1, 1, shine)
    m.set_face_px(img, "face_awake_c", "north", 6, 1, shine)
    for mx, my in ((2, 3), (3, 3), (4, 3), (5, 3)):
        m.set_face_px(img, "face_awake_c", "north", mx, my, dark)

    m.paint_cube(img, "face_sleepy_c", clear, 0.0, 115)
    # Sleepy relaxed closed u-u eyes + calm tiny mouth
    for mx, my in ((0, 2), (1, 2), (2, 2), (5, 2), (6, 2), (7, 2), (3, 3), (4, 3)):
        m.set_face_px(img, "face_sleepy_c", "north", mx, my, dark)

    m.write(img)


# ---------------------------------------------------------------------------
# 16x16 Terrain Tiles (213..220)
# ---------------------------------------------------------------------------

def draw_tile(canvas: Image.Image, tile: int, grid: list[str], pal: dict[str, tuple[int, int, int, int]]):
    col = tile % 16
    row = tile // 16
    ox, oy = col * 16, row * 16
    for y in range(16):
        line = grid[y]
        for x in range(16):
            ch = line[x]
            canvas.putpixel((ox + x, oy + y), pal.get(ch, (0, 0, 0, 0)))


def make_terrain_tiles():
    terrain = Image.open(TERRAIN_PATH).convert("RGBA")
    assert terrain.size == (256, 256), f"Expected 256x256 terrain.png, got {terrain.size}"
    source_sheet = Image.new("RGBA", (8 * 16, 16), (0, 0, 0, 0))

    def put_tile(slot: int, grid: list[str], pal: dict[str, tuple[int, int, int, int]]):
        draw_tile(terrain, slot, grid, pal)
        idx = slot - 213
        for y in range(16):
            for x in range(16):
                source_sheet.putpixel((idx * 16 + x, y), pal.get(grid[y][x], (0, 0, 0, 0)))

    # 213: Lavender (cutout cross)
    put_tile(213, [
        "................",
        "......bB........",
        ".....bLVb..bB...",
        ".....BVLb.bLVb..",
        "..bB..bB..BVLb..",
        ".bLVb.sS...bB...",
        ".BVLb.sS...sS...",
        "..bB..gG..sSg...",
        "..sS.gsS.gGsS...",
        "..gS.sGg..sGg...",
        "..gsGgGs..sG....",
        "...gSsGg.gsG....",
        "...gsGgG.gSs....",
        "....gsGg.gG.....",
        "....gSsGgG......",
        "....gGsGgG......",
    ], {
        "b": hex_rgb("#4A2D6B"), "B": hex_rgb("#6D449B"),
        "L": hex_rgb("#9B6ED0"), "V": hex_rgb("#C4A1EE"),
        "s": hex_rgb("#4B6B46"), "S": hex_rgb("#6B8F60"),
        "g": hex_rgb("#395437"), "G": hex_rgb("#5A7E52"),
    })

    # 214: Antler Trophy (wooden mounting plaque + subtle wood grain)
    put_tile(214, [
        "dddddddddddddddd",
        "dwwwwwwwwwwwwwwd",
        "dwWWWWWWWWWWWWwd",
        "dwWwwwwwWwWwwwWd",
        "dwWwwwwwwwwwwwWd",
        "dwWwAAAwwAAAwwWd",
        "dwWwwAAwwAAwwwWd",
        "dwWwwwAAAAwwwwWd",
        "dwWwwwwAAwwwwwWd",
        "dwWwwAAwwAAwwwWd",
        "dwWwwwwwwwwwwwWd",
        "dwWwwwwwWWwwwwWd",
        "dwWWWWWWWWWWWWwd",
        "dwwwwwwwwwwwwwwd",
        "dDDDDDDDDDDDDDDd",
        "dddddddddddddddd",
    ], {
        "d": hex_rgb("#3E2414"), "D": hex_rgb("#4F301B"),
        "w": hex_rgb("#6F462A"), "W": hex_rgb("#8B5C3B"),
        "A": hex_rgb("#DFD2B8"),
    })

    def make_rug(slot: int, c_edge: str, c_dark: str, c_mid: str, c_hi: str, seed: int):
        grid = []
        for y in range(16):
            row = ""
            for x in range(16):
                dist = min(x, 15 - x, y, 15 - y)
                if dist == 0:
                    row += "e"
                elif abs(x - 7.5) < 1.5 and 2 <= y <= 13:
                    row += "d"
                else:
                    h = hash2(x, y, seed) % 10
                    row += "h" if h >= 8 else "d" if h <= 1 else "m"
            grid.append(row)
        put_tile(slot, grid, {
            "e": hex_rgb(c_edge), "d": hex_rgb(c_dark),
            "m": hex_rgb(c_mid), "h": hex_rgb(c_hi),
        })

    make_rug(215, "#331E10", "#4A2C17", "#6B4226", "#875736", 215)  # Bearskin Rug
    make_rug(216, "#9A6232", "#C0854B", "#E2B576", "#F4E4C6", 216)  # Foxskin Rug
    make_rug(217, "#383C42", "#62666E", "#96989E", "#CBD0D6", 217)  # Wolfskin Rug
    make_rug(218, "#6E4B28", "#9B6F3E", "#C89B62", "#E4C592", 218)  # Coyoteskin Rug

    # 219: Marsh Lantern Side (iron/timber frame + glowing chartreuse-gold core)
    put_tile(219, [
        "FFFFFFFFFFFFFFFF",
        "FDDDDDDDDDDDDDDF",
        "FDggYYYYYYYYggDF",
        "FDgYYYYWWYYYYgDF",
        "FDgYYWWWWWWYYgDF",
        "FDgYYWWWWWWYYgDF",
        "FDgYYWWWWWWYYgDF",
        "FDgYYYWWWWYYYgDF",
        "FDgYYYYWWYYYYgDF",
        "FDggYYYYYYYYggDF",
        "FDgggyyyyyygggDF",
        "FDggggggggggggDF",
        "FDDDDDDDDDDDDDDF",
        "FFFFFFFFFFFFFFFF",
        "DDDDDDDDDDDDDDDD",
        "FFFFFFFFFFFFFFFF",
    ], {
        "F": hex_rgb("#242B22"), "D": hex_rgb("#394435"),
        "g": hex_rgb("#6BA84A"), "y": hex_rgb("#A9DE55"),
        "Y": hex_rgb("#DBFA78"), "W": hex_rgb("#F7FFE0"),
    })

    # 220: Marsh Lantern Top/Bottom cap
    put_tile(220, [
        "FFFFFFFFFFFFFFFF",
        "FDDDDDDDDDDDDDDF",
        "FDFFDDDDDDDDFFDF",
        "FDDDDGGGGGGDDDDF",
        "FDDDGYYYYYYGDDDF",
        "FDDDGYYWWYYGDDDF",
        "FDDDGYYWWYYGDDDF",
        "FDDDGYYWWYYGDDDF",
        "FDDDGYYWWYYGDDDF",
        "FDDDGYYYYYYGDDDF",
        "FDDDDGGGGGGDDDDF",
        "FDFFDDDDDDDDFFDF",
        "FDDDDDDDDDDDDDDF",
        "FDDDDDDDDDDDDDDF",
        "FFFFFFFFFFFFFFFF",
        "FFFFFFFFFFFFFFFF",
    ], {
        "F": hex_rgb("#222820"), "D": hex_rgb("#3B4736"),
        "G": hex_rgb("#5D7349"), "Y": hex_rgb("#9FC94E"), "W": hex_rgb("#E1F88C"),
    })

    terrain.save(TERRAIN_PATH, "PNG")
    source_sheet.save(ART_DIR / "wildlife_terrain_source.png", "PNG")
    print("Updated terrain.png tiles 213..220 (0..212 untouched)")


# ---------------------------------------------------------------------------
# 24 Crisp 16x16 Item Sprites (171..194) in Gridded 273x273 items.png
# ---------------------------------------------------------------------------

def make_item_tiles():
    atlas = Image.open(ITEMS_PATH).convert("RGBA")
    assert atlas.size == (273, 273), f"Expected 273x273 gridded items.png, got {atlas.size}"
    source_sheet = Image.new("RGBA", (24 * 16, 16), (0, 0, 0, 0))

    def put_item(slot: int, grid: list[str], pal: dict[str, tuple[int, int, int, int]]):
        col = slot % 16
        row = slot // 16
        ox = 1 + col * 17
        oy = 1 + row * 17
        sx = (slot - 171) * 16
        for y in range(16):
            line = grid[y]
            for x in range(16):
                px = pal.get(line[x], (0, 0, 0, 0))
                atlas.putpixel((ox + x, oy + y), px)
                source_sheet.putpixel((sx + x, y), px)

    def meat_pal(o, d, m, h, f, b="#E8E0CC"):
        return {"o": hex_rgb(o), "d": hex_rgb(d), "m": hex_rgb(m), "h": hex_rgb(h), "f": hex_rgb(f), "b": hex_rgb(b)}

    steak_grid = [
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
    put_item(171, steak_grid, meat_pal("#421010", "#7E2022", "#B83438", "#DE5A5E", "#F0D2CE"))  # Raw Venison
    put_item(172, steak_grid, meat_pal("#2A1308", "#592A12", "#87421E", "#AD6034", "#D9A97E"))  # Cooked Venison
    put_item(173, steak_grid, meat_pal("#3A0D0D", "#6E181A", "#A22A2E", "#CC4A4F", "#F2C6C6"))  # Raw Bear Meat
    put_item(174, steak_grid, meat_pal("#210E06", "#4B2210", "#733619", "#9A522C", "#D4A070"))  # Cooked Bear Steak
    put_item(175, steak_grid, meat_pal("#461818", "#883234", "#C25054", "#E27C7E", "#F4DEDA"))  # Raw Chevon
    put_item(176, steak_grid, meat_pal("#2D180B", "#62351A", "#92522B", "#B87444", "#DFB58E"))  # Cooked Chevon

    frog_grid = [
        "................",
        "................",
        "....ooo..ooo....",
        "...omhmoomhmo...",
        "..omhmdoodmhmo..",
        "..odmmo..ommdo..",
        "...oddo..oddo...",
        "....odo..odo....",
        "....obo..obo....",
        "...oboo..oobo...",
        "..obbo....obbo..",
        "..oooo....oooo..",
        "................",
        "................",
        "................",
        "................",
    ]
    put_item(177, frog_grid, meat_pal("#2E3A1C", "#657B3E", "#9CB062", "#C9D692", "#E6ECD0", "#EFE5CE"))  # Raw Frog Legs
    put_item(178, frog_grid, meat_pal("#361E0A", "#7A481B", "#B27030", "#D69A52", "#ECC58A", "#EFE2CA"))  # Cooked Frog Legs

    # 179: Deer Antler
    put_item(179, [
        "................",
        "..........oo....",
        "....oo...oha....",
        "...oha..ohao....",
        "...oao..oao.oo..",
        "....oao.oaohao..",
        "....oaooaooao...",
        ".....oahaaao....",
        "......oaaho.....",
        "......oaao......",
        ".....oaao.......",
        "....ohaao.......",
        "...ohaoo........",
        "...ooo..........",
        "................",
        "................",
    ], {"o": hex_rgb("#3C3020"), "a": hex_rgb("#C9BA9A"), "h": hex_rgb("#EAE0C8")})

    # 180: Bone Meal
    put_item(180, [
        "................",
        "................",
        "................",
        "................",
        ".......oo.......",
        "......ohwo......",
        ".....ohwwwo.....",
        "....ohwwwwwo....",
        "...oswwwwwwso...",
        "..osswsssswsso..",
        ".ossswwwwwwssso.",
        ".osssssssssssso.",
        "..oooooooooooo..",
        "................",
        "................",
        "................",
    ], {"o": hex_rgb("#5A5A5E"), "s": hex_rgb("#CBCBC6"), "w": hex_rgb("#EAEAE4"), "h": hex_rgb("#FFFFFF")})

    def pelt_grid():
        return [
            "................",
            "..ooo......ooo..",
            ".omhmooooooomho.",
            ".omhmmmmmmhmmdo.",
            "..omhmdmmmhmmbo.",
            "..odmmddmmmdmdo.",
            "..odmmddmmmmmdo.",
            "..odmmdmmmmmmdo.",
            "..ommhmmdmmdmmo.",
            ".omhmmmmmmmmhmo.",
            ".odddmddddmdddo.",
            "..oooooooooooo..",
            "................",
            "................",
            "................",
            "................",
        ]
    def pelt_pal(o, d, m, h, b):
        return {"o": hex_rgb(o), "d": hex_rgb(d), "m": hex_rgb(m), "h": hex_rgb(h), "b": hex_rgb(b)}

    put_item(181, pelt_grid(), pelt_pal("#26150A", "#4A2C17", "#6B4226", "#8B5A38", "#5A361E"))  # Bear Pelt

    # 182: Goat Horn
    put_item(182, [
        "................",
        "..........oooo..",
        "........ooaaho..",
        ".......oaahddo..",
        "......oahddao...",
        ".....oahddao....",
        "....oahddao.....",
        "....oaddao......",
        "...oaddao.......",
        "..oadddo........",
        "..oaaao.........",
        "..oooo..........",
        "................",
        "................",
        "................",
        "................",
    ], {"o": hex_rgb("#1E1A16"), "d": hex_rgb("#3C352E"), "a": hex_rgb("#685D52"), "h": hex_rgb("#A69B8C")})

    put_item(183, pelt_grid(), pelt_pal("#4D2F16", "#B07842", "#E2B576", "#F4DFBA", "#C99658"))  # Fox Pelt

    # 184: Copper Nugget
    put_item(184, [
        "................",
        "................",
        "................",
        "................",
        "......oooo......",
        ".....ohhmmo.....",
        "....ohmmmdmo....",
        "....ommmddmo....",
        ".....ommddo.....",
        "......oooo......",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
    ], {"o": hex_rgb("#4A2112"), "d": hex_rgb("#8C4326"), "m": hex_rgb("#C96B3D"), "h": hex_rgb("#F0A270")})

    # 185: Marsh Slime (distinct mossy-olive goo glob)
    put_item(185, [
        "................",
        "................",
        "......oooo......",
        "....oomhhmoo....",
        "...omhhmmmmmo...",
        "..omhmddmmmmmo..",
        "..ommmmddmdmmo..",
        "..odmmmmmmmmmo..",
        "..odddmmmdmdoo..",
        "...ooddddddoo...",
        ".....oooooo.....",
        "................",
        "................",
        "................",
        "................",
        "................",
    ], {"o": hex_rgb("#1F3316"), "d": hex_rgb("#3B6326"), "m": hex_rgb("#649D3D"), "h": hex_rgb("#B2DE6E")})

    put_item(186, pelt_grid(), pelt_pal("#24262B", "#5A5E66", "#96989E", "#CBD0D6", "#747880"))  # Wolf Pelt
    put_item(187, pelt_grid(), pelt_pal("#3E2814", "#8A6035", "#C89B62", "#E7CFA4", "#A67746"))  # Coyote Pelt

    # 188: Fur-Lined Boots
    put_item(188, [
        "................",
        "................",
        "..oooo....oooo..",
        ".oFFFFo..oFFFFo.",
        ".oFffFo..oFffFo.",
        ".odmmmo..odmmmo.",
        ".odmmmo..odmmmo.",
        ".odmmmo..odmmmo.",
        ".odmhmmo.ommhdo.",
        ".odddddo.oddddo.",
        ".ooooooo.oooooo.",
        "................",
        "................",
        "................",
        "................",
        "................",
    ], {"o": hex_rgb("#26150A"), "d": hex_rgb("#4A2C17"), "m": hex_rgb("#6F462A"), "h": hex_rgb("#966340"), "F": hex_rgb("#D9D2C4"), "f": hex_rgb("#FFFFFF")})

    # 189: Fur-Lined Coat
    put_item(189, [
        "................",
        "..ooo....ooo....",
        ".oFFFo..oFFFo...",
        "oFfffFooFfffFo..",
        "odmhmFFFFmhmmo..",
        "odmmmFffFmmmmo..",
        ".odmmFFFFmmmo...",
        "..odmmFFmmdo....",
        "..odmmFFmmdo....",
        "..odmmFFmmdo....",
        "..odmmFFmmdo....",
        "..oFFFFFFFFo....",
        "..oooooooooo....",
        "................",
        "................",
        "................",
    ], {"o": hex_rgb("#26150A"), "d": hex_rgb("#4A2C17"), "m": hex_rgb("#6F462A"), "h": hex_rgb("#966340"), "F": hex_rgb("#D9D2C4"), "f": hex_rgb("#FFFFFF")})

    # 190: Desert Boots
    put_item(190, [
        "................",
        "................",
        "..oooo....oooo..",
        ".oCCCCo..oCCCCo.",
        ".oChhCo..oChhCo.",
        ".odmmmo..odmmmo.",
        ".odmmmo..odmmmo.",
        ".odmmmo..odmmmo.",
        ".odmhmmo.ommhdo.",
        ".odddddo.oddddo.",
        ".ooooooo.oooooo.",
        "................",
        "................",
        "................",
        "................",
        "................",
    ], {"o": hex_rgb("#4D2F16"), "d": hex_rgb("#A66F3B"), "m": hex_rgb("#D9A86A"), "h": hex_rgb("#F0CFA0"), "C": hex_rgb("#EDE2CC")})

    # 191: Lavender sprig
    put_item(191, [
        "................",
        "..........ooo...",
        ".........oLVlo..",
        "........oBVLBo..",
        ".......oBVLBo...",
        "......oBVLBo....",
        "......oBBLo.....",
        ".....oSooo......",
        "....oSGSo.......",
        "...oSGSo........",
        "...oGSo.........",
        "..oGSo..........",
        "..oSo...........",
        "..oo............",
        "................",
        "................",
    ], {"o": hex_rgb("#2C1B40"), "B": hex_rgb("#6D449B"), "L": hex_rgb("#9B6ED0"), "V": hex_rgb("#C9A6F2"), "l": hex_rgb("#B088E2"), "S": hex_rgb("#6A8E60"), "G": hex_rgb("#4A6A45")})

    # 192: Paper
    put_item(192, [
        "................",
        "....ooooooooo...",
        "...oWWWWWWWWwo..",
        "...oWwwwwwwwwo..",
        "...oWWssWWWWwo..",
        "...oWWWWWWWWwo..",
        "...oWWssssWWwo..",
        "...oWWWWWWWWwo..",
        "...oWWsssWWWwo..",
        "...oWWWWWWWWwo..",
        "...oWWWWWWWWwo..",
        "...ossssssssso..",
        "...ooooooooooo..",
        "................",
        "................",
        "................",
    ], {"o": hex_rgb("#5A5650"), "W": hex_rgb("#F7F5EE"), "w": hex_rgb("#E2DDD0"), "s": hex_rgb("#C8C2B4")})

    # 193: Nametag
    put_item(193, [
        "................",
        ".........ooooo..",
        "........oSssSso.",
        ".......oSo..oSo.",
        "......ooo.oo.oo.",
        ".....oTttOooT...",
        "....oThhttTTto..",
        "...oThhtttTtto..",
        "..oTttwwtttTto..",
        ".oTttwwwtttTo...",
        ".oTtttttttTo....",
        ".oTTtttttTo.....",
        "..ooTTTToo......",
        "....oooo........",
        "................",
        "................",
    ], {"o": hex_rgb("#3B3226"), "S": hex_rgb("#B8C0C8"), "s": hex_rgb("#7A828C"), "O": hex_rgb("#261F18"), "T": hex_rgb("#B5A280"), "t": hex_rgb("#DFD2B8"), "h": hex_rgb("#F5EFE0"), "w": hex_rgb("#6B5A42")})

    # 194: Antler Trophy item icon
    put_item(194, [
        "................",
        ".oo..........oo.",
        "oaho........ohao",
        ".oao..oo..oo.oa.",
        "..oaooaaooaaoo..",
        "...oWWWWWWWWo...",
        "...oWwAAAAwWo...",
        "...oWwwAAwwWo...",
        "...oWwwAAwwWo...",
        "...oWwwwwwwWo...",
        "...oDDDDDDDDo...",
        "....oooooooo....",
        "................",
        "................",
        "................",
        "................",
    ], {"o": hex_rgb("#2E1A0E"), "W": hex_rgb("#8B5C3B"), "w": hex_rgb("#6F462A"), "D": hex_rgb("#4A2C17"), "A": hex_rgb("#DFD2B8"), "a": hex_rgb("#C9BA9A"), "h": hex_rgb("#F0E6CE")})

    atlas.save(ITEMS_PATH, "PNG")
    source_sheet.save(ART_DIR / "wildlife_items_source.png", "PNG")
    print("Updated items.png tiles 171..194 (0..170 and #4A4A52 grid lines untouched)")


def main() -> int:
    build_deer()
    build_grizzly_bear()
    build_mountain_goat()
    build_desert_fox()
    build_marsh_frog()
    build_wolf()
    build_coyote()
    build_slime()
    make_terrain_tiles()
    make_item_tiles()
    print("Done generating all wildlife & slime assets.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
