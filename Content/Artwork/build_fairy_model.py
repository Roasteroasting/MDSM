"""Author and validate the Willow Fen Fairy Blockbench (.bbmodel) rig and 64x64 Box UV texture.

Outputs:
  - Content/Models/Mobs/fairy.bbmodel
  - Content/Mobs/fairy.png
"""

from __future__ import annotations

import json
import struct
import uuid
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODEL_PATH = ROOT / "Content" / "Models" / "Mobs" / "fairy.bbmodel"
TEX_PATH = ROOT / "Content" / "Mobs" / "fairy.png"
TEX_W = 64
TEX_H = 64

RGBA = tuple[int, int, int, int]
CLEAR: RGBA = (0, 0, 0, 0)


def stable_uuid(tag: str) -> str:
    return str(uuid.uuid5(uuid.NAMESPACE_DNS, f"mdsm.fairy.{tag}"))


def write_png_rgba(path: Path, w: int, h: int, pixels: bytearray) -> None:
    def chunk(ctype: bytes, data: bytes) -> bytes:
        return struct.pack(">I", len(data)) + ctype + data + struct.pack(">I", zlib.crc32(ctype + data) & 0xFFFFFFFF)

    stride = w * 4
    raw = bytearray((stride + 1) * h)
    for y in range(h):
        raw[y * (stride + 1)] = 0
        raw[y * (stride + 1) + 1 : (y + 1) * (stride + 1)] = pixels[y * stride : (y + 1) * stride]
    ihdr = struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b"")
    path.write_bytes(png)


class FairyBuilder:
    def __init__(self) -> None:
        self.elements: list[dict] = []
        self.bones: list[dict] = []
        self._bone_map: dict[str, dict] = {}
        self.cube_by_name: dict[str, dict] = {}

    def bone(self, name: str, origin: tuple[float, float, float], parent: str | None = None, rotation=(0, 0, 0)) -> str:
        node = {
            "name": name,
            "origin": list(origin),
            "rotation": list(rotation),
            "color": 0,
            "uuid": stable_uuid(f"bone.{name}"),
            "export": True,
            "mirror_uv": False,
            "isOpen": True,
            "locked": False,
            "visibility": True,
            "autouv": 0,
            "children": [],
        }
        self._bone_map[name] = node
        if parent is None:
            self.bones.append(node)
        else:
            self._bone_map[parent]["children"].append(node)
        return name

    def cube(self, name: str, bone: str, frm: tuple[float, float, float], to: tuple[float, float, float], inflate: float = 0.0) -> dict:
        dx, dy, dz = to[0] - frm[0], to[1] - frm[1], to[2] - frm[2]
        assert dx >= 0 and dy >= 0 and dz >= 0
        assert all(abs(v - round(v)) < 1e-5 for v in (dx, dy, dz)), f"{name} non-integer size {(dx, dy, dz)}"
        cid = stable_uuid(f"cube.{name}")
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
            "origin": [(frm[0] + to[0]) * 0.5, (frm[1] + to[1]) * 0.5, (frm[2] + to[2]) * 0.5],
            "rotation": [0, 0, 0],
            "uv_offset": [0, 0],
            "visibility": True,
            "faces": {k: {"uv": [0, 0, 0, 0], "texture": 0} for k in ("north", "east", "south", "west", "up", "down")},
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
        skyline = [(0, 0, TEX_W)]
        occupied: list[tuple[int, int, int, int, str]] = []
        for el, dx, dy, dz, iw, ih in items:
            best = None
            for i in range(len(skyline)):
                sx = skyline[i][0]
                if sx + iw > TEX_W:
                    continue
                cur_y = 0
                j = i
                while j < len(skyline) and skyline[j][0] < sx + iw:
                    cur_y = max(cur_y, skyline[j][1])
                    j += 1
                if cur_y + ih > TEX_H:
                    continue
                cand = ((cur_y, sx), sx, cur_y)
                if best is None or cand[0] < best[0]:
                    best = cand
            assert best is not None, f"Box UV overflow on {el['name']}"
            _, u, v = best
            for ou, ov, ow, oh, oname in occupied:
                assert not (u < ou + ow and u + iw > ou and v < ov + oh and v + ih > ov), f"Overlap {el['name']} / {oname}"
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
            new_sky = []
            seg_end = u + iw
            inserted = False
            for sx, sy, sw in skyline:
                se = sx + sw
                if se <= u or sx >= seg_end:
                    new_sky.append((sx, sy, sw))
                else:
                    if sx < u:
                        new_sky.append((sx, sy, u - sx))
                    if not inserted:
                        new_sky.append((u, v + ih, iw))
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

    def write(self) -> None:
        doc = {
            "meta": {"format_version": "4.10", "model_format": "free", "box_uv": True},
            "name": "fairy",
            "model_identifier": "mdsm:fairy",
            "visible_box": [1, 1, 0],
            "resolution": {"width": TEX_W, "height": TEX_H},
            "elements": self.elements,
            "outliner": self.bones,
            "textures": [
                {
                    "path": "../Mobs/fairy.png",
                    "name": "fairy.png",
                    "id": "0",
                    "width": TEX_W,
                    "height": TEX_H,
                    "uv_width": TEX_W,
                    "uv_height": TEX_H,
                }
            ],
        }
        MODEL_PATH.parent.mkdir(parents=True, exist_ok=True)
        MODEL_PATH.write_text(json.dumps(doc, indent=2) + "\n", encoding="utf-8")


def fill_rect(buf: bytearray, rect: list[int], color: RGBA) -> None:
    u0, v0, u1, v1 = rect
    for y in range(v0, v1):
        for x in range(u0, u1):
            idx = (y * TEX_W + x) * 4
            buf[idx : idx + 4] = bytes(color)


def paint_grid(buf: bytearray, rect: list[int], rows: list[str], pal: dict[str, RGBA], flip_x: bool = False) -> None:
    u0, v0, u1, v1 = rect
    w = u1 - u0
    h = v1 - v0
    assert len(rows) == h and all(len(r) == w for r in rows), f"Grid mismatch for {rect}: {len(rows)}x{len(rows[0])}"
    for y in range(h):
        for x in range(w):
            sx = w - 1 - x if flip_x else x
            idx = ((v0 + y) * TEX_W + (u0 + x)) * 4
            buf[idx : idx + 4] = bytes(pal[rows[y][sx]])


def main() -> None:
    b = FairyBuilder()
    b.bone("body", (0.0, 6.0, 0.0))
    b.bone("head", (0.0, 8.0, 0.0), parent="body")
    b.bone("arm_left", (1.6, 7.6, 0.0), parent="body")
    b.bone("arm_right", (-1.6, 7.6, 0.0), parent="body")
    b.bone("leg_left", (0.7, 2.5, 0.0), parent="body")
    b.bone("leg_right", (-0.7, 2.5, 0.0), parent="body")
    b.bone("wing_left_upper", (1.1, 7.0, 1.1), parent="body", rotation=(0, -18, 0))
    b.bone("wing_left_lower", (1.1, 5.2, 1.1), parent="body", rotation=(0, -24, 0))
    b.bone("wing_right_upper", (-1.1, 7.0, 1.1), parent="body", rotation=(0, 18, 0))
    b.bone("wing_right_lower", (-1.1, 5.2, 1.1), parent="body", rotation=(0, 24, 0))

    # Dainty woodland fairy proportions (16 units = 1 block; fits cleanly inside RenderBounds r=0.85, h=1.05)
    b.cube("torso", "body", (-1.5, 4.0, -1.0), (1.5, 8.0, 1.0))
    b.cube("skirt", "body", (-2.0, 2.0, -1.5), (2.0, 4.0, 1.5))
    b.cube("head_c", "head", (-2.0, 8.0, -2.0), (2.0, 12.0, 2.0))
    b.cube("arm_l", "arm_left", (1.6, 5.0, -0.5), (2.6, 8.0, 0.5))
    b.cube("arm_r", "arm_right", (-2.6, 5.0, -0.5), (-1.6, 8.0, 0.5))
    b.cube("leg_l", "leg_left", (0.2, 0.2, -0.5), (1.2, 2.2, 0.5))
    b.cube("leg_r", "leg_right", (-1.2, 0.2, -0.5), (-0.2, 2.2, 0.5))

    # Flat double-sided butterfly wing pairs (dz = 0) with luminous cutout butterfly silhouettes
    b.cube("wing_lu", "wing_left_upper", (1.1, 6.0, 1.1), (8.1, 12.0, 1.1))
    b.cube("wing_ll", "wing_left_lower", (1.1, 2.0, 1.1), (6.1, 6.0, 1.1))
    b.cube("wing_ru", "wing_right_upper", (-8.1, 6.0, 1.1), (-1.1, 12.0, 1.1))
    b.cube("wing_rl", "wing_right_lower", (-6.1, 2.0, 1.1), (-1.1, 6.0, 1.1))

    b.pack_box_uvs()
    b.write()

    buf = bytearray(TEX_W * TEX_H * 4)
    skin: RGBA = (252, 224, 198, 255)
    cheek: RGBA = (248, 178, 186, 255)
    eye: RGBA = (36, 172, 164, 255)
    hair: RGBA = (246, 212, 118, 255)
    hair_dark: RGBA = (196, 148, 62, 255)
    dress: RGBA = (82, 214, 178, 255)
    dress_dark: RGBA = (42, 148, 124, 255)
    sash: RGBA = (252, 228, 134, 255)
    shoe: RGBA = (138, 92, 64, 255)

    wing_pal = {
        ".": CLEAR,
        "e": (46, 152, 162, 255),    # teal wing border
        "c": (118, 244, 232, 255),   # mint cyan membrane
        "w": (228, 255, 250, 255),   # luminous white-mint inner
        "p": (232, 182, 255, 255),   # soft lavender tip
        "g": (255, 232, 136, 255),   # fairy gold spot
    }
    upper_wing = [
        "..eeeee",
        ".epppwe",
        "ecccgwe",
        "ewwccce",
        "ecwcce.",
        ".eeee..",
    ]
    lower_wing = [
        "eeee.",
        "egwce",
        "epcce",
        ".eee.",
    ]

    for name, col in (("torso", dress), ("skirt", dress_dark), ("arm_l", skin), ("arm_r", skin), ("leg_l", shoe), ("leg_r", shoe)):
        for face, rect in b.cube_by_name[name]["faces"].items():
            fill_rect(buf, rect["uv"], col)

    # Gold sash band on torso front/back/sides
    for face in ("north", "south", "east", "west"):
        u0, v0, u1, v1 = b.cube_by_name["torso"]["faces"][face]["uv"]
        fill_rect(buf, [u0, v1 - 1, u1, v1], sash)

    # Skirt petal accent on bottom edges
    for face in ("north", "south", "east", "west"):
        u0, v0, u1, v1 = b.cube_by_name["skirt"]["faces"][face]["uv"]
        fill_rect(buf, [u0, v0, u1, v0 + 1], dress)

    # Head: golden hair top/back/sides, smiling face on north
    head_faces = b.cube_by_name["head_c"]["faces"]
    for face in ("up", "south"):
        fill_rect(buf, head_faces[face]["uv"], hair)
    for face in ("down",):
        fill_rect(buf, head_faces[face]["uv"], skin)
    for face in ("east", "west"):
        u0, v0, u1, v1 = head_faces[face]["uv"]
        fill_rect(buf, [u0, v0, u1, v1], hair_dark)
        fill_rect(buf, [u0, v0, u1, v0 + 2], hair)
    paint_grid(buf, head_faces["north"]["uv"], [
        "HHHH",
        "hSSh",
        "ESSE",
        "CSSC",
    ], {"H": hair, "h": hair_dark, "S": skin, "E": eye, "C": cheek})

    # Wings (left wings point +X, right wings mirror -X)
    for fname in ("north", "south"):
        paint_grid(buf, b.cube_by_name["wing_lu"]["faces"][fname]["uv"], upper_wing, wing_pal, flip_x=(fname == "south"))
        paint_grid(buf, b.cube_by_name["wing_ru"]["faces"][fname]["uv"], upper_wing, wing_pal, flip_x=(fname == "north"))
        paint_grid(buf, b.cube_by_name["wing_ll"]["faces"][fname]["uv"], lower_wing, wing_pal, flip_x=(fname == "south"))
        paint_grid(buf, b.cube_by_name["wing_rl"]["faces"][fname]["uv"], lower_wing, wing_pal, flip_x=(fname == "north"))

    TEX_PATH.parent.mkdir(parents=True, exist_ok=True)
    write_png_rgba(TEX_PATH, TEX_W, TEX_H, buf)
    print(f"Wrote {MODEL_PATH} and {TEX_PATH}")


if __name__ == "__main__":
    main()
