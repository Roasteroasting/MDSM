"""Author and validate MDSM's Generic Blockbench (.bbmodel) player & armor models
and paint exact-fit 64x64 Box UV pixel-art textures.

Outputs:
  - Content/Models/player.bbmodel
  - Content/Models/player_armor.bbmodel
  - Content/Mobs/player.png
  - Content/Mobs/armor_leather.png
  - Content/Mobs/armor_wood.png
  - Content/Mobs/armor_stone.png
  - Content/Mobs/armor_iron.png
  - Content/Mobs/armor_diamond.png
  - Content/Mobs/armor_obsidian.png
  - Content/Mobs/armor_running.png
"""

from __future__ import annotations

import json
import struct
import uuid
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODEL_DIR = ROOT / "Content" / "Models"
TEX_DIR = ROOT / "Content" / "Mobs"
TEX_W = 64
TEX_H = 64

RGBA = tuple[int, int, int, int]
CLEAR: RGBA = (0, 0, 0, 0)


def stable_uuid(tag: str) -> str:
    return str(uuid.uuid5(uuid.NAMESPACE_DNS, f"mdsm.player.{tag}"))


def hex_c(h: str, a: int = 255) -> RGBA:
    h = h.lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), a)


def mix(c1: RGBA, c2: RGBA, t: float) -> RGBA:
    t = max(0.0, min(1.0, t))
    return (
        round(c1[0] + (c2[0] - c1[0]) * t),
        round(c1[1] + (c2[1] - c1[1]) * t),
        round(c1[2] + (c2[2] - c1[2]) * t),
        round(c1[3] + (c2[3] - c1[3]) * t),
    )


def h2(x: int, y: int, s: int = 0) -> float:
    n = (x * 374761393 + y * 668265263 + s * 1442695041) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    n = n ^ (n >> 16)
    return (n & 0xFFFFFF) / float(0x1000000)


class ModelBuilder:
    def __init__(self, name: str, tex_w: int = TEX_W, tex_h: int = TEX_H):
        self.name = name
        self.tex_w = tex_w
        self.tex_h = tex_h
        self.elements: list[dict] = []
        self.bones: list[dict] = []
        self._bone_map: dict[str, dict] = {}
        self.cube_by_name: dict[str, dict] = {}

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
        assert dx >= 0 and dy >= 0 and dz >= 0, f"{self.name}.{name}: invalid size"
        assert (
            abs(dx - round(dx)) < 1e-5
            and abs(dy - round(dy)) < 1e-5
            and abs(dz - round(dz)) < 1e-5
        ), f"{self.name}.{name}: non-integer size {(dx, dy, dz)} breaks 1:1 Box UV"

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
            "faces": {
                "north": {"uv": [0, 0, 0, 0], "texture": 0},
                "east": {"uv": [0, 0, 0, 0], "texture": 0},
                "south": {"uv": [0, 0, 0, 0], "texture": 0},
                "west": {"uv": [0, 0, 0, 0], "texture": 0},
                "up": {"uv": [0, 0, 0, 0], "texture": 0},
                "down": {"uv": [0, 0, 0, 0], "texture": 0},
            },
            "type": "cube",
            "uuid": cid,
        }
        self.elements.append(el)
        self.cube_by_name[name] = el
        self._bone_map[bone]["children"].append(cid)
        return el

    def pack_box_uvs(self) -> None:
        items = []
        for el in self.elements:
            dx = round(el["to"][0] - el["from"][0])
            dy = round(el["to"][1] - el["from"][1])
            dz = round(el["to"][2] - el["from"][2])
            items.append((el, dx, dy, dz, 2 * dz + 2 * dx, dz + dy))
        items.sort(key=lambda t: (-t[5], -t[4], t[0]["name"]))

        skyline = [(0, 0, self.tex_w)]
        placed = []
        for el, dx, dy, dz, iw, ih in items:
            best = None
            for i in range(len(skyline)):
                sx = skyline[i][0]
                if sx + iw > self.tex_w:
                    continue
                end_x = sx + iw
                cur_y = 0
                j = i
                while j < len(skyline) and skyline[j][0] < end_x:
                    cur_y = max(cur_y, skyline[j][1])
                    j += 1
                if cur_y + ih > self.tex_h:
                    continue
                key = (cur_y, sx)
                if best is None or key < best[0]:
                    best = (key, sx, cur_y, iw, ih)
            if best is None:
                raise RuntimeError(f"Model '{self.name}' Box UV islands overflow {self.tex_w}x{self.tex_h}")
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

        occupied: list[tuple[int, int, int, int, str]] = []
        for el, dx, dy, dz, iw, ih, u, v in placed:
            assert u >= 0 and v >= 0 and u + iw <= self.tex_w and v + ih <= self.tex_h
            for ou, ov, ow, oh, oname in occupied:
                if u < ou + ow and u + iw > ou and v < ov + oh and v + ih > ov:
                    raise RuntimeError(f"UV overlap in {self.name}: {el['name']} overlaps {oname}")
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

    def write(self, texture_name: str) -> Path:
        data = {
            "meta": {
                "format_version": "4.10",
                "model_format": "free",
                "box_uv": True,
            },
            "name": self.name,
            "model_identifier": f"mdsm:{self.name}",
            "visible_box": [1, 1, 0],
            "resolution": {"width": self.tex_w, "height": self.tex_h},
            "elements": self.elements,
            "outliner": self.bones,
            "textures": [
                {
                    "path": f"../Mobs/{texture_name}",
                    "name": texture_name,
                    "id": "0",
                    "width": self.tex_w,
                    "height": self.tex_h,
                    "uv_width": self.tex_w,
                    "uv_height": self.tex_h,
                }
            ],
        }
        MODEL_DIR.mkdir(parents=True, exist_ok=True)
        out_path = MODEL_DIR / f"{self.name}.bbmodel"
        out_path.write_text(json.dumps(data, indent=2), encoding="utf-8")
        used_area = sum(
            (2 * round(e["to"][2] - e["from"][2]) + 2 * round(e["to"][0] - e["from"][0]))
            * (round(e["to"][2] - e["from"][2]) + round(e["to"][1] - e["from"][1]))
            for e in self.elements
        )
        print(
            f"Wrote {out_path.name}: {len(self.elements)} cubes, "
            f"{used_area}/{self.tex_w * self.tex_h} UV px ({used_area * 100 / (self.tex_w * self.tex_h):.1f}%)"
        )
        return out_path


def audit_combined_coplanar(models: list[ModelBuilder]) -> list[str]:
    eps = 0.015
    boxes = []
    for m in models:
        for el in m.elements:
            if any(abs(r) > 1e-4 for r in el["rotation"]):
                continue
            inf = el["inflate"]
            f = [el["from"][i] - inf for i in range(3)]
            t = [el["to"][i] + inf for i in range(3)]
            boxes.append((f"{m.name}.{el['name']}", f, t))
    issues: list[str] = []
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
                            axis_name = "XYZ"[axis]
                            issues.append(f"{n1} vs {n2} coplanar on {axis_name}={p1:.3f}/{p2:.3f}")
    return issues


def build_player() -> ModelBuilder:
    m = ModelBuilder("player")
    m.bone("root", (0, 0, 0))
    m.bone("torso", (0, 11.2, 0), "root")
    m.cube("torso_belt", "torso", (-4, 11.20, -2), (4, 13.20, 2), inflate=0.10)
    m.cube("torso_tunic", "torso", (-4, 13.20, -2), (4, 21.20, 2))

    m.bone("head", (0, 21.28, 0), "torso")
    m.cube("head_main", "head", (-4, 21.28, -4), (4, 29.28, 4))
    m.cube("hair_cap", "head", (-4, 26.28, -4), (4, 29.28, 4), inflate=0.22)

    m.bone("arm_left", (5.68, 20.1, 0), "torso")
    m.cube("arm_left_sleeve", "arm_left", (4.18, 16.20, -1.5), (7.18, 21.20, 1.5), inflate=0.12)
    m.cube("arm_left_forearm", "arm_left", (4.18, 10.20, -1.5), (7.18, 16.20, 1.5))

    m.bone("arm_right", (-5.68, 20.1, 0), "torso")
    m.cube("arm_right_sleeve", "arm_right", (-7.18, 16.20, -1.5), (-4.18, 21.20, 1.5), inflate=0.12)
    m.cube("arm_right_forearm", "arm_right", (-7.18, 10.20, -1.5), (-4.18, 16.20, 1.5))
    m.bone("hand_right", (-5.68, 11.2, -1.0), "arm_right")

    m.bone("leg_left", (2.24, 11.08, 0), "root")
    m.cube("leg_left_pants", "leg_left", (0.24, 4.08, -2.0), (4.24, 11.08, 2.0))
    m.cube("leg_left_boot", "leg_left", (0.24, 0.10, -2.0), (4.24, 4.10, 2.0), inflate=0.08)

    m.bone("leg_right", (-2.24, 11.08, 0), "root")
    m.cube("leg_right_pants", "leg_right", (-4.24, 4.08, -2.0), (-0.24, 11.08, 2.0))
    m.cube("leg_right_boot", "leg_right", (-4.24, 0.10, -2.0), (-0.24, 4.10, 2.0), inflate=0.08)

    m.pack_box_uvs()
    return m


def build_player_armor() -> ModelBuilder:
    m = ModelBuilder("player_armor")
    m.bone("root", (0, 0, 0))
    m.bone("torso", (0, 11.2, 0), "root")
    m.cube("armor_chest", "torso", (-4, 13.20, -2), (4, 21.20, 2), inflate=0.60)
    m.cube("armor_waist", "torso", (-4, 11.20, -2), (4, 13.20, 2), inflate=0.48)

    m.bone("head", (0, 21.28, 0), "torso")
    m.cube("armor_helmet", "head", (-4, 21.28, -4), (4, 29.28, 4), inflate=0.64)

    m.bone("arm_left", (5.68, 20.1, 0), "torso")
    m.cube("armor_shoulder_left", "arm_left", (4.18, 16.20, -1.5), (7.18, 21.20, 1.5), inflate=0.52)

    m.bone("arm_right", (-5.68, 20.1, 0), "torso")
    m.cube("armor_shoulder_right", "arm_right", (-7.18, 16.20, -1.5), (-4.18, 21.20, 1.5), inflate=0.52)

    m.bone("leg_left", (2.24, 11.08, 0), "root")
    m.cube("armor_leg_left", "leg_left", (0.44, 4.08, -2.0), (4.44, 11.08, 2.0), inflate=0.36)
    m.cube("armor_boot_left", "leg_left", (0.56, 0.52, -2.0), (4.56, 4.52, 2.0), inflate=0.52)

    m.bone("leg_right", (-2.24, 11.08, 0), "root")
    m.cube("armor_leg_right", "leg_right", (-4.44, 4.08, -2.0), (-0.44, 11.08, 2.0), inflate=0.36)
    m.cube("armor_boot_right", "leg_right", (-4.56, 0.52, -2.0), (-0.56, 4.52, 2.0), inflate=0.52)

    m.pack_box_uvs()
    return m


# ---------------------------------------------------------------------------
# Pixel-art canvas helper operating directly on packed Box UV face rects
# ---------------------------------------------------------------------------

class PixelImage:
    def __init__(self, width: int, height: int, fill: RGBA = CLEAR):
        self.width = width
        self.height = height
        self.data = bytearray(bytes(fill) * (width * height))

    def __setitem__(self, pos: tuple[int, int], color: RGBA) -> None:
        x, y = pos
        if 0 <= x < self.width and 0 <= y < self.height:
            i = (y * self.width + x) * 4
            self.data[i : i + 4] = bytes(color)

    def save(self, path: Path) -> None:
        def chunk(tag: bytes, data: bytes) -> bytes:
            crc = zlib.crc32(tag + data) & 0xFFFFFFFF
            return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", crc)

        raw = bytearray()
        stride = self.width * 4
        for y in range(self.height):
            raw.append(0)
            raw.extend(self.data[y * stride : (y + 1) * stride])
        ihdr = struct.pack(">IIBBBBB", self.width, self.height, 8, 6, 0, 0, 0)
        path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b""))


class Sheet:
    def __init__(self, model: ModelBuilder):
        self.model = model
        self.img = PixelImage(model.tex_w, model.tex_h, CLEAR)
        self.px = self.img

    def face_rect(self, cube_name: str, face: str) -> tuple[int, int, int, int]:
        u1, v1, u2, v2 = self.model.cube_by_name[cube_name]["faces"][face]["uv"]
        return int(u1), int(v1), int(u2 - u1), int(v2 - v1)

    def set(self, cube: str, face: str, x: int, y: int, c: RGBA) -> None:
        u, v, w, h = self.face_rect(cube, face)
        if 0 <= x < w and 0 <= y < h:
            self.px[u + x, v + y] = c

    def fill(self, cube: str, face: str, c: RGBA) -> None:
        u, v, w, h = self.face_rect(cube, face)
        for y in range(h):
            for x in range(w):
                self.px[u + x, v + y] = c

    def rect(self, cube: str, face: str, x0: int, y0: int, x1: int, y1: int, c: RGBA) -> None:
        u, v, w, h = self.face_rect(cube, face)
        for y in range(max(0, y0), min(h, y1)):
            for x in range(max(0, x0), min(w, x1)):
                self.px[u + x, v + y] = c

    def noise_fill(self, cube: str, face: str, base: RGBA, dark: RGBA, light: RGBA, seed: int, amt: float = 0.20) -> None:
        u, v, w, h = self.face_rect(cube, face)
        for y in range(h):
            for x in range(w):
                n = h2(x, y, seed)
                if n < 0.28:
                    c = mix(base, dark, (0.28 - n) / 0.28 * amt * 2.2)
                elif n > 0.72:
                    c = mix(base, light, (n - 0.72) / 0.28 * amt * 2.0)
                else:
                    c = base
                self.px[u + x, v + y] = c

    def save(self, filename: str) -> Path:
        TEX_DIR.mkdir(parents=True, exist_ok=True)
        out = TEX_DIR / filename
        self.img.save(out)
        print(f"Wrote {out.relative_to(ROOT)} ({self.img.width}x{self.img.height})")
        return out


# ---------------------------------------------------------------------------
# Player texture: charming blocky MDSM explorer (tintable tunic/sleeves)
# ---------------------------------------------------------------------------

def paint_player_texture(model: ModelBuilder) -> None:
    s = Sheet(model)

    # Warm skin palette
    skin = hex_c("#e3b088")
    skin_hi = hex_c("#f0c6a2")
    skin_sh = hex_c("#c78f68")
    skin_dk = hex_c("#ad7450")
    blush = hex_c("#de8d7e")
    lip = hex_c("#b86b5c")
    eye_dark = hex_c("#261d24")
    eye_iris = hex_c("#3e6478")
    eye_white = hex_c("#f4f6f8")
    eye_glint = hex_c("#ffffff")

    # Chestnut hair palette
    hair = hex_c("#5c3a28")
    hair_hi = hex_c("#7a4f36")
    hair_sh = hex_c("#402619")
    hair_dk = hex_c("#2d1910")

    # Neutral bright grayscale cloth (multiplied by PlayerColors in C#!)
    cloth = hex_c("#e8eaef")
    cloth_hi = hex_c("#f7f8fb")
    cloth_sh = hex_c("#cfd3dc")
    cloth_dk = hex_c("#b2b8c4")
    cloth_trim = hex_c("#d8dce5")

    # Leather belt & buckle
    belt = hex_c("#5e3e28")
    belt_sh = hex_c("#3f2718")
    belt_hi = hex_c("#7a5438")
    brass = hex_c("#d9b44a")
    brass_hi = hex_c("#f0d878")
    brass_sh = hex_c("#9b7822")

    # Slate trousers
    pants = hex_c("#3f4959")
    pants_hi = hex_c("#525e72")
    pants_sh = hex_c("#2d3542")
    pants_dk = hex_c("#222833")

    # Explorer leather boots
    boot = hex_c("#63412b")
    boot_hi = hex_c("#7d563a")
    boot_sh = hex_c("#452b1b")
    sole = hex_c("#2b211a")

    # ---- Head ----
    for face, sd in [("north", 1), ("south", 2), ("east", 3), ("west", 4), ("up", 5), ("down", 6)]:
        s.noise_fill("head_main", face, skin, skin_sh, skin_hi, sd, amt=0.14)
    # Soft hair base on top/back/sides of head_main so peeking under cutout hair_cap looks full
    s.noise_fill("head_main", "up", hair, hair_sh, hair_hi, 11, amt=0.28)
    s.noise_fill("head_main", "south", hair, hair_sh, hair_hi, 12, amt=0.28)
    for f, sd in [("east", 13), ("west", 14)]:
        s.noise_fill("head_main", f, hair, hair_sh, hair_hi, sd, amt=0.25)
        # Expose cheek/jaw skin and ear
        s.rect("head_main", f, 0 if f == "west" else 3, 3, 5 if f == "west" else 8, 8, skin)
        s.rect("head_main", f, 1 if f == "west" else 6, 4, 2 if f == "west" else 7, 7, skin)
        # Little sideburn step
        if f == "west":
            s.rect("head_main", f, 0, 2, 2, 4, hair_sh)
            s.rect("head_main", f, 2, 4, 3, 6, skin_sh)
            s.set("head_main", f, 2, 5, skin_hi)
        else:
            s.rect("head_main", f, 6, 2, 8, 4, hair_sh)
            s.rect("head_main", f, 5, 4, 6, 6, skin_sh)
            s.set("head_main", f, 5, 5, skin_hi)
    # Back neck skin strip
    s.rect("head_main", "south", 0, 6, 8, 8, skin_sh)
    s.rect("head_main", "south", 1, 5, 7, 6, hair_sh)
    s.rect("head_main", "south", 2, 6, 6, 7, hair_dk)
    # Neck shadow under chin
    s.noise_fill("head_main", "down", skin_sh, skin_dk, skin, 19, amt=0.18)

    # Front face (north: 8x8, maxX left u=0, minX right u=7, maxY top v=0, minY bottom v=7)
    s.rect("head_main", "north", 0, 0, 8, 2, hair)
    for x in (0, 2, 5, 7):
        s.set("head_main", "north", x, 0, hair_hi)
    s.set("head_main", "north", 0, 2, hair_sh)
    s.set("head_main", "north", 7, 2, hair_sh)
    s.set("head_main", "north", 1, 2, hair)
    s.set("head_main", "north", 6, 2, hair)
    # Subtle eyebrows (row 3)
    s.rect("head_main", "north", 1, 3, 3, 4, hair_sh)
    s.rect("head_main", "north", 5, 3, 7, 4, hair_sh)
    # Expressive 2x2 eyes (rows 4-5) with clean catchlight
    # Left eye (x=1..2)
    s.set("head_main", "north", 1, 4, eye_white)
    s.set("head_main", "north", 2, 4, eye_dark)
    s.set("head_main", "north", 1, 5, eye_white)
    s.set("head_main", "north", 2, 5, eye_iris)
    s.set("head_main", "north", 2, 4, eye_dark)
    # Add tiny bright catchlight pixel shifted naturally
    s.set("head_main", "north", 1, 4, eye_glint)
    # Right eye (x=5..6)
    s.set("head_main", "north", 5, 4, eye_dark)
    s.set("head_main", "north", 6, 4, eye_white)
    s.set("head_main", "north", 5, 5, eye_iris)
    s.set("head_main", "north", 6, 5, eye_white)
    s.set("head_main", "north", 5, 4, eye_dark)
    s.set("head_main", "north", 6, 4, eye_glint)
    # Nose subtle shadow, warm cheeks, gentle smile
    s.set("head_main", "north", 3, 5, skin_sh)
    s.set("head_main", "north", 4, 5, skin_hi)
    s.set("head_main", "north", 1, 6, blush)
    s.set("head_main", "north", 6, 6, blush)
    s.set("head_main", "north", 3, 6, lip)
    s.set("head_main", "north", 4, 6, lip)
    s.rect("head_main", "north", 0, 7, 8, 8, skin_sh)
    s.rect("head_main", "north", 2, 7, 6, 8, skin)

    # ---- Tousled Hair Cap (8x3x8, alpha cutout bangs & sides) ----
    s.noise_fill("hair_cap", "up", hair, hair_sh, hair_hi, 21, amt=0.32)
    # Parting / crown highlight streak
    for x in range(1, 7):
        s.set("hair_cap", "up", x, 2, hair_hi)
    s.set("hair_cap", "up", 3, 3, hair_hi)
    s.set("hair_cap", "up", 4, 1, hair_dk)
    s.set("hair_cap", "up", 2, 5, hair_sh)
    s.set("hair_cap", "up", 5, 5, hair_sh)
    # Cutout bottom stays transparent
    s.fill("hair_cap", "down", CLEAR)
    # Front bangs (north: 8x3)
    for x in range(8):
        s.set("hair_cap", "north", x, 0, hair_hi if x in (1, 2, 5) else hair)
        s.set("hair_cap", "north", x, 1, hair if x not in (3, 4) else hair_sh)
        # Asymmetric swept bangs cutout
        if x in (0, 2, 6, 7):
            s.set("hair_cap", "north", x, 2, hair_sh if x == 0 else hair)
        else:
            s.set("hair_cap", "north", x, 2, CLEAR)
    # Back hair (south: 8x3)
    for y in range(3):
        for x in range(8):
            c = hair_sh if y == 2 else (hair_hi if (x + y) % 4 == 1 else hair)
            if y == 2 and x in (1, 5):
                c = CLEAR
            s.set("hair_cap", "south", x, y, c)
    # Sides (east/west: 8x3)
    for f in ("east", "west"):
        for y in range(3):
            for x in range(8):
                c = hair_sh if y == 2 else (hair_hi if (x + y) % 3 == 0 else hair)
                if y == 2 and x in (2, 3, 4):
                    c = CLEAR
                s.set("hair_cap", f, x, y, c)

    # ---- Tunic (8x8x4, grayscale for vivid PlayerColors tinting) ----
    for face, sd in [("north", 31), ("south", 32), ("east", 33), ("west", 34), ("up", 35), ("down", 36)]:
        s.noise_fill("torso_tunic", face, cloth, cloth_sh, cloth_hi, sd, amt=0.09)
    # Collar & laced explorer V-neck placket on front (north) — kept bright cloth so PlayerColors tint vividly
    s.rect("torso_tunic", "north", 2, 0, 6, 1, cloth_hi)
    s.rect("torso_tunic", "north", 3, 1, 5, 3, cloth_dk)
    s.set("torso_tunic", "north", 3, 1, cloth_hi)
    s.set("torso_tunic", "north", 4, 2, cloth_hi)
    # Subtle fabric folds & hem shading
    for y in range(4, 8):
        s.set("torso_tunic", "north", 1, y, cloth_sh)
        s.set("torso_tunic", "north", 6, y, cloth_sh)
    s.rect("torso_tunic", "north", 0, 7, 8, 8, cloth_dk)
    s.rect("torso_tunic", "north", 1, 7, 7, 8, cloth_sh)
    # Back yoke & seam
    s.rect("torso_tunic", "south", 0, 1, 8, 2, cloth_hi)
    s.rect("torso_tunic", "south", 3, 2, 5, 7, cloth_sh)
    s.rect("torso_tunic", "south", 0, 7, 8, 8, cloth_dk)
    # Side seams
    for f in ("east", "west"):
        s.rect("torso_tunic", f, 1, 1, 3, 7, cloth_sh)
        s.rect("torso_tunic", f, 0, 7, 4, 8, cloth_dk)
    # Shoulder highlights
    s.rect("torso_tunic", "up", 2, 1, 6, 3, cloth_dk)
    s.rect("torso_tunic", "up", 0, 0, 2, 4, cloth_hi)
    s.rect("torso_tunic", "up", 6, 0, 8, 4, cloth_hi)
    s.fill("torso_tunic", "down", cloth_dk)

    # ---- Leather Belt (8x2x4, untinted) ----
    for face, sd in [("north", 41), ("south", 42), ("east", 43), ("west", 44), ("up", 45), ("down", 46)]:
        s.noise_fill("torso_belt", face, belt, belt_sh, belt_hi, sd, amt=0.22)
    # Bottom row slightly darker hem
    for face in ("north", "south", "east", "west"):
        u, v, w, h = s.face_rect("torso_belt", face)
        s.rect("torso_belt", face, 0, 1, w, 2, belt_sh)
    # Brass front buckle
    s.rect("torso_belt", "north", 3, 0, 5, 2, brass)
    s.set("torso_belt", "north", 3, 0, brass_hi)
    s.set("torso_belt", "north", 4, 1, brass_sh)
    # Small side pouch accent on left side (east)
    s.rect("torso_belt", "east", 1, 0, 3, 2, belt_hi)
    s.set("torso_belt", "east", 2, 0, brass_hi)

    # ---- Sleeves (3x5x3, tinted grayscale) & Forearms (3x6x3, skin) ----
    for name in ("arm_left_sleeve", "arm_right_sleeve"):
        for face, sd in [("north", 51), ("south", 52), ("east", 53), ("west", 54), ("up", 55), ("down", 56)]:
            s.noise_fill(name, face, cloth, cloth_sh, cloth_hi, sd, amt=0.09)
        s.fill(name, "up", cloth_hi)
        s.fill(name, "down", cloth_dk)
        # Rolled cuff band at bottom
        for f in ("north", "south", "east", "west"):
            s.rect(name, f, 0, 4, 3, 5, cloth_trim)
            s.set(name, f, 1, 3, cloth_dk)

    for name in ("arm_left_forearm", "arm_right_forearm"):
        for face, sd in [("north", 61), ("south", 62), ("east", 63), ("west", 64), ("up", 65), ("down", 66)]:
            s.noise_fill(name, face, skin, skin_sh, skin_hi, sd, amt=0.14)
        # Darker wrist seam under cuff and slightly rosy knuckles on hands
        for f in ("north", "south", "east", "west"):
            s.rect(name, f, 0, 0, 3, 1, skin_sh)
            s.set(name, f, 1, 5, skin_dk)
        s.fill(name, "down", skin_sh)

    # ---- Pants (4x7x4) & Boots (4x4x4) ----
    for name, sd0 in [("leg_left_pants", 70), ("leg_right_pants", 80)]:
        for i, f in enumerate(("north", "south", "east", "west", "up", "down")):
            s.noise_fill(name, f, pants, pants_sh, pants_hi, sd0 + i, amt=0.22)
        for f in ("north", "south", "east", "west"):
            # Subtle knee highlight & inner seam shadow
            s.rect(name, f, 1, 3, 3, 5, pants_hi)
            s.rect(name, f, 0, 6, 4, 7, pants_dk)
        s.fill(name, "up", pants_sh)
        s.fill(name, "down", pants_dk)

    for name, sd0 in [("leg_left_boot", 90), ("leg_right_boot", 100)]:
        for i, f in enumerate(("north", "south", "east", "west", "up", "down")):
            s.noise_fill(name, f, boot, boot_sh, boot_hi, sd0 + i, amt=0.20)
        for f in ("north", "south", "east", "west"):
            # Cuff fold at top, tough dark sole at bottom
            s.rect(name, f, 0, 0, 4, 1, boot_hi)
            s.rect(name, f, 0, 3, 4, 4, sole)
        # Boot toe laces/buckle detail on front
        s.rect(name, "north", 1, 1, 3, 2, boot_sh)
        s.set(name, "north", 1, 1, brass_sh)
        s.fill(name, "down", sole)

    s.save("player.png")


# ---------------------------------------------------------------------------
# Armor textures (64x64 exact Box UV matching player_armor.bbmodel)
# ---------------------------------------------------------------------------

def paint_armor_material(
    model: ModelBuilder,
    filename: str,
    base: RGBA,
    hi: RGBA,
    sh: RGBA,
    dk: RGBA,
    trim: RGBA,
    rivet: RGBA,
    seed: int,
    running_wings: bool = False,
) -> None:
    s = Sheet(model)

    # ---- Helmet (8x8x8) — alpha cutout visor opening over face! ----
    for i, f in enumerate(("up", "down", "east", "west", "south")):
        s.noise_fill("armor_helmet", f, base, sh, hi, seed + i, amt=0.22)
    s.fill("armor_helmet", "down", CLEAR)
    # Crest / crown trim on top
    s.rect("armor_helmet", "up", 3, 0, 5, 8, hi)
    s.rect("armor_helmet", "up", 0, 0, 8, 1, trim)
    s.rect("armor_helmet", "up", 0, 7, 8, 8, trim)
    # Cheek & neck guard bottom border on sides/back
    for f in ("east", "west", "south"):
        s.rect("armor_helmet", f, 0, 0, 8, 1, trim)
        s.rect("armor_helmet", f, 0, 1, 8, 2, hi)
        s.rect("armor_helmet", f, 0, 7, 8, 8, dk)
        # Open jawline slightly at bottom front of side plates
    s.rect("armor_helmet", "east", 5, 4, 8, 8, CLEAR)
    s.rect("armor_helmet", "east", 6, 3, 8, 4, CLEAR)
    s.rect("armor_helmet", "west", 0, 4, 3, 8, CLEAR)
    s.rect("armor_helmet", "west", 0, 3, 2, 4, CLEAR)
    # Subtle side rivets & clean back ridge (no symmetrical white dots on the back!)
    s.set("armor_helmet", "east", 2, 2, mix(hi, rivet, 0.5))
    s.set("armor_helmet", "west", 5, 2, mix(hi, rivet, 0.5))
    s.rect("armor_helmet", "south", 3, 1, 5, 7, hi)
    s.rect("armor_helmet", "south", 1, 5, 7, 6, sh)
    s.rect("armor_helmet", "south", 3, 5, 5, 6, trim)

    # Front visor frame (north: 8x8) — leaves rows 3..7 inner face completely visible!
    s.fill("armor_helmet", "north", CLEAR)
    s.rect("armor_helmet", "north", 0, 0, 8, 3, base)
    s.rect("armor_helmet", "north", 0, 0, 8, 1, trim)
    s.rect("armor_helmet", "north", 1, 1, 7, 2, hi)
    s.rect("armor_helmet", "north", 0, 2, 8, 3, dk)
    # Side cheek frames on front
    s.rect("armor_helmet", "north", 0, 3, 1, 6, sh)
    s.rect("armor_helmet", "north", 7, 3, 8, 6, sh)
    # Center brow nose-guard tab
    s.rect("armor_helmet", "north", 3, 2, 5, 4, trim)
    s.set("armor_helmet", "north", 3, 2, rivet)
    s.set("armor_helmet", "north", 4, 2, hi)

    # ---- Chestplate (8x8x4) ----
    for i, f in enumerate(("north", "south", "east", "west", "up", "down")):
        s.noise_fill("armor_chest", f, base, sh, hi, seed + 10 + i, amt=0.22)
    s.fill("armor_chest", "down", dk)
    # Neck cutout transparent-look dark trim on top & front
    s.rect("armor_chest", "up", 2, 1, 6, 3, CLEAR)
    s.rect("armor_chest", "up", 0, 0, 2, 4, trim)
    s.rect("armor_chest", "up", 6, 0, 8, 4, trim)
    s.rect("armor_chest", "north", 2, 0, 6, 1, CLEAR)
    s.rect("armor_chest", "north", 3, 1, 5, 2, CLEAR)
    s.rect("armor_chest", "north", 2, 1, 3, 2, trim)
    s.rect("armor_chest", "north", 5, 1, 6, 2, trim)
    s.rect("armor_chest", "north", 2, 2, 6, 3, trim)
    # Sculpted cuirass highlight plates
    s.rect("armor_chest", "north", 1, 3, 3, 5, hi)
    s.rect("armor_chest", "north", 5, 3, 7, 5, hi)
    s.rect("armor_chest", "north", 3, 3, 5, 7, sh)
    s.rect("armor_chest", "north", 0, 7, 8, 8, dk)
    s.set("armor_chest", "north", 1, 2, rivet)
    s.set("armor_chest", "north", 6, 2, rivet)
    s.set("armor_chest", "north", 1, 6, rivet)
    s.set("armor_chest", "north", 6, 6, rivet)
    # Back plate cross-strap / ridge
    s.rect("armor_chest", "south", 2, 0, 6, 1, CLEAR)
    s.rect("armor_chest", "south", 0, 2, 8, 3, trim)
    s.rect("armor_chest", "south", 3, 3, 5, 7, hi)
    s.rect("armor_chest", "south", 0, 7, 8, 8, dk)
    for f in ("east", "west"):
        s.rect( "armor_chest", f, 0, 2, 4, 3, trim)
        s.rect( "armor_chest", f, 0, 6, 4, 7, dk)

    # ---- Pauldrons / Shoulders (3x5x3) ----
    for name, sd in [("armor_shoulder_left", 20), ("armor_shoulder_right", 26)]:
        for i, f in enumerate(("north", "south", "east", "west", "up", "down")):
            s.noise_fill(name, f, base, sh, hi, seed + sd + i, amt=0.22)
        s.fill(name, "up", hi)
        s.rect(name, "up", 0, 0, 3, 1, trim)
        s.fill(name, "down", CLEAR)
        for f in ("north", "south", "east", "west"):
            s.rect(name, f, 0, 0, 3, 1, trim)
            s.rect(name, f, 0, 3, 3, 4, dk)
            # Leave bottom row open so pauldron wraps gracefully over rolled sleeve
            s.rect(name, f, 0, 4, 3, 5, CLEAR)
            s.set(name, f, 1, 2, rivet)

    # ---- Waist / Leggings Belt (8x2x4) ----
    for i, f in enumerate(("north", "south", "east", "west", "up", "down")):
        s.noise_fill("armor_waist", f, sh, dk, base, seed + 35 + i, amt=0.22)
    s.fill("armor_waist", "up", CLEAR)
    s.fill("armor_waist", "down", CLEAR)
    for f in ("north", "south", "east", "west"):
        u, v, w, h = s.face_rect("armor_waist", f)
        s.rect("armor_waist", f, 0, 0, w, 1, trim)
    s.rect("armor_waist", "north", 3, 0, 5, 2, rivet)

    # ---- Leggings Greaves (4x7x4) ----
    for name, sd in [("armor_leg_left", 40), ("armor_leg_right", 50)]:
        for i, f in enumerate(("north", "south", "east", "west", "up", "down")):
            s.noise_fill(name, f, base, sh, hi, seed + sd + i, amt=0.20)
        s.fill(name, "up", CLEAR)
        s.fill(name, "down", CLEAR)
        for f in ("north", "south", "east", "west"):
            s.rect(name, f, 0, 0, 4, 1, trim)
            s.rect(name, f, 1, 2, 3, 4, hi)
            s.rect(name, f, 0, 6, 4, 7, dk)
        s.set(name, "north", 1, 3, rivet)
        s.set(name, "north", 2, 3, rivet)

    # ---- Boots (4x4x4) ----
    for name, sd in [("armor_boot_left", 60), ("armor_boot_right", 70)]:
        for i, f in enumerate(("north", "south", "east", "west", "up", "down")):
            s.noise_fill(name, f, base, sh, hi, seed + sd + i, amt=0.22)
        s.fill(name, "up", CLEAR)
        s.fill(name, "down", dk)
        for f in ("north", "south", "east", "west"):
            s.rect(name, f, 0, 0, 4, 1, trim)
            s.rect(name, f, 0, 3, 4, 4, dk)
        s.rect(name, "north", 1, 1, 3, 2, hi)
        s.set("armor_boot_left" if name == "armor_boot_left" else "armor_boot_right", "north", 1, 0, rivet)

        if running_wings:
            # Crisp red/silver speed boots with white feathered wings on outer faces
            wing = hex_c("#f7fafc")
            wing_sh = hex_c("#cfd9e6")
            stripe = hex_c("#fff2b2")
            outer = "east" if "left" in name else "west"
            s.rect(name, "north", 0, 1, 4, 2, stripe)
            s.set(name, outer, 0, 0, wing)
            s.set(name, outer, 1, 0, wing)
            s.set(name, outer, 1, 1, wing)
            s.set(name, outer, 2, 1, wing_sh)
            s.set(name, outer, 2, 2, wing)
            s.set(name, outer, 3, 2, wing_sh)
            # Trailing wing tips on back corners
            s.set(name, "south", 0 if "left" in name else 3, 0, wing)
            s.set(name, "south", 0 if "left" in name else 3, 1, wing_sh)

    if running_wings:
        # Running boots only occupy boot slots; clear unused armor islands so nothing strays
        for unused in ("armor_helmet", "armor_chest", "armor_shoulder_left", "armor_shoulder_right",
                       "armor_waist", "armor_leg_left", "armor_leg_right"):
            for f in ("north", "south", "east", "west", "up", "down"):
                s.fill(unused, f, CLEAR)

    s.save(filename)


def main() -> None:
    player = build_player()
    armor = build_player_armor()

    issues = audit_combined_coplanar([player, armor])
    if issues:
        print(f"COPLANAR AUDIT FAILED ({len(issues)} issue(s)):")
        for msg in issues:
            print("  -", msg)
        raise SystemExit(1)
    print("Combined coplanar audit: 0 issues.")

    player.write("player.png")
    armor.write("armor_iron.png")

    paint_player_texture(player)
    paint_armor_material(
        armor, "armor_leather.png",
        base=hex_c("#9e6238"), hi=hex_c("#be7d4c"), sh=hex_c("#754424"),
        dk=hex_c("#4d2a14"), trim=hex_c("#c48f5a"), rivet=hex_c("#e3c168"), seed=101,
    )
    paint_armor_material(
        armor, "armor_wood.png",
        base=hex_c("#a07948"), hi=hex_c("#bd955e"), sh=hex_c("#785831"),
        dk=hex_c("#523a1e"), trim=hex_c("#8c6538"), rivet=hex_c("#5e646e"), seed=202,
    )
    paint_armor_material(
        armor, "armor_stone.png",
        base=hex_c("#8e9296"), hi=hex_c("#adb2b8"), sh=hex_c("#696d72"),
        dk=hex_c("#484b50"), trim=hex_c("#b8bcc2"), rivet=hex_c("#42454a"), seed=303,
    )
    paint_armor_material(
        armor, "armor_iron.png",
        base=hex_c("#c2c7cf"), hi=hex_c("#e6ebf2"), sh=hex_c("#8d94a0"),
        dk=hex_c("#585e6a"), trim=hex_c("#d8dde6"), rivet=hex_c("#f5f7fb"), seed=404,
    )
    paint_armor_material(
        armor, "armor_diamond.png",
        base=hex_c("#3bd4d4"), hi=hex_c("#8bf2ee"), sh=hex_c("#1ea3a8"),
        dk=hex_c("#106670"), trim=hex_c("#6cf0eb"), rivet=hex_c("#e4ffff"), seed=505,
    )
    paint_armor_material(
        armor, "armor_obsidian.png",
        base=hex_c("#2d2240"), hi=hex_c("#4f3b6e"), sh=hex_c("#1c142a"),
        dk=hex_c("#0e0a16"), trim=hex_c("#6d4596"), rivet=hex_c("#b980e8"), seed=606,
    )
    paint_armor_material(
        armor, "armor_running.png",
        base=hex_c("#c93832"), hi=hex_c("#e85c54"), sh=hex_c("#94221e"),
        dk=hex_c("#4f1311"), trim=hex_c("#d9e0ea"), rivet=hex_c("#f8fafc"), seed=707,
        running_wings=True,
    )
    paint_armor_material(
        armor, "armor_titanium.png",
        base=hex_c("#d2e2ea"), hi=hex_c("#f2f9fc"), sh=hex_c("#9cb4c2"),
        dk=hex_c("#637a89"), trim=hex_c("#b8e4f0"), rivet=hex_c("#ffffff"), seed=808,
    )
    paint_armor_material(
        armor, "armor_hardened_steel.png",
        base=hex_c("#4c5964"), hi=hex_c("#748694"), sh=hex_c("#333d45"),
        dk=hex_c("#1e252b"), trim=hex_c("#637c86"), rivet=hex_c("#a6c2cc"), seed=909,
    )
    paint_armor_material(
        armor, "armor_tantalum.png",
        base=hex_c("#6c529a"), hi=hex_c("#a284d4"), sh=hex_c("#47346c"),
        dk=hex_c("#2b1e44"), trim=hex_c("#8c6ec0"), rivet=hex_c("#e2cffc"), seed=1010,
    )
    paint_armor_material(
        armor, "armor_tungsten_carbide.png",
        base=hex_c("#4c423f"), hi=hex_c("#73625c"), sh=hex_c("#322a28"),
        dk=hex_c("#1e1816"), trim=hex_c("#8e6958"), rivet=hex_c("#c4967e"), seed=1111,
    )
    paint_armor_material(
        armor, "armor_thc.png",
        base=hex_c("#3a151c"), hi=hex_c("#6b2224"), sh=hex_c("#220b10"),
        dk=hex_c("#140508"), trim=hex_c("#f09822"), rivet=hex_c("#fff09c"), seed=1212,
    )


if __name__ == "__main__":
    main()
