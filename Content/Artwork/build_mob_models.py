"""Author and validate all 7 MDSM Generic Blockbench (.bbmodel) mob assets.

Outputs standard Generic Blockbench JSON files to Content/Models/Mobs/<species>.bbmodel
with resolution 64x64, exact integer cube dimensions for strict 1:1 Box UV texel density,
clean hierarchical bone pivots, and guaranteed zero overlapping Box UV islands.
"""

from __future__ import annotations

import json
import math
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
OUT_DIR = ROOT / "Content" / "Models" / "Mobs"
TEX_W = 64
TEX_H = 64


def stable_uuid(tag: str) -> str:
    return str(uuid.uuid5(uuid.NAMESPACE_DNS, f"mdsm.mob.{tag}"))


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
        assert dx >= 0 and dy >= 0 and dz >= 0, f"{self.name}.{name}: invalid size {dx},{dy},{dz}"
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
        self._cube_by_name[name] = el
        self._bone_map[bone]["children"].append(cid)
        return el

    def pack_box_uvs(self) -> None:
        # Pack each cube's exact Box UV island (2*dz + 2*dx, dz + dy) with zero overlap.
        items = []
        for el in self.elements:
            dx = round(el["to"][0] - el["from"][0])
            dy = round(el["to"][1] - el["from"][1])
            dz = round(el["to"][2] - el["from"][2])
            iw = 2 * dz + 2 * dx
            ih = dz + dy
            items.append((el, dx, dy, dz, iw, ih))

        # Sort tallest first, then widest first for tight shelf/guillotine packing.
        items.sort(key=lambda t: (-t[5], -t[4], t[0]["name"]))

        # Try exact zero-padding first, then 1px padding if it fits cleanly.
        placed = None
        for pad in (0,):
            res = self._try_pack_maxrects(items, pad)
            if res is not None:
                placed = res
                break

        if placed is None:
            area = sum(t[4] * t[5] for t in items)
            raise RuntimeError(
                f"Model '{self.name}' Box UV islands overflow {self.tex_w}x{self.tex_h} (sum area={area})"
            )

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

    def _try_pack_maxrects(self, items, pad: int):
        # Simple bottom-left skyline packer (very reliable for pixel-exact boxes).
        skyline = [(0, 0, self.tex_w)]  # (x, y, width)
        placed = []
        for el, dx, dy, dz, iw, ih in items:
            rw = iw + pad
            rh = ih + pad
            best = None
            for i in range(len(skyline)):
                sx = skyline[i][0]
                if sx + iw > self.tex_w:
                    continue
                # Find max y across spanned segments.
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
            # Update skyline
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
            # Merge adjacent same-height segments
            merged = []
            for seg in new_sky:
                if merged and merged[-1][1] == seg[1] and merged[-1][0] + merged[-1][2] == seg[0]:
                    merged[-1] = (merged[-1][0], merged[-1][1], merged[-1][2] + seg[2])
                else:
                    merged.append(seg)
            skyline = merged
        return placed

    def write(self) -> Path:
        self.pack_box_uvs()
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
        OUT_DIR.mkdir(parents=True, exist_ok=True)
        out_path = OUT_DIR / f"{self.name}.bbmodel"
        out_path.write_text(json.dumps(data, indent=2), encoding="utf-8")
        used_area = sum(
            (2 * round(e["to"][2] - e["from"][2]) + 2 * round(e["to"][0] - e["from"][0]))
            * (round(e["to"][2] - e["from"][2]) + round(e["to"][1] - e["from"][1]))
            for e in self.elements
        )
        print(f"Wrote {out_path.name}: {len(self.elements)} cubes, {used_area}/{self.tex_w * self.tex_h} UV px ({used_area*100/(self.tex_w*self.tex_h):.1f}%)")
        return out_path


def build_cow() -> ModelBuilder:
    m = ModelBuilder("cow")
    m.bone("root", (0, 0, 0))
    m.bone("body", (0, 15, 0), "root")
    m.cube("torso", "body", (-5, 10, -8), (5, 19, 8))
    m.cube("chest", "body", (-4, 8, -7), (4, 10, -3))
    m.cube("udder", "body", (-2, 8, 2), (2, 10, 6))

    m.bone("tail", (0, 18, 8), "body")
    m.cube("tail_stalk", "tail", (-1, 11, 8), (1, 18, 10), origin=(0, 18, 8), rotation=(-18, 0, 0))
    m.cube("tail_tuft", "tail", (-1, 9, 10), (1, 12, 12), origin=(0, 11, 10), rotation=(-12, 0, 0))

    m.bone("head", (0, 17, -8), "body")
    m.cube("cranium", "head", (-4, 14, -14), (4, 21, -7))
    m.cube("muzzle", "head", (-3, 14, -17), (3, 17, -14))
    m.bone("snout", (0, 15.5, -17.5), "head")

    m.bone("ear_left", (4, 19, -11), "head", rotation=(0, 0, -22))
    m.cube("ear_left_cube", "ear_left", (4, 18, -12), (8, 20, -10), origin=(4, 19, -11))
    m.bone("ear_right", (-4, 19, -11), "head", rotation=(0, 0, 22))
    m.cube("ear_right_cube", "ear_right", (-8, 18, -12), (-4, 20, -10), origin=(-4, 19, -11))

    m.bone("horn_left", (3, 21, -10), "head", rotation=(-12, 0, -24))
    m.cube("horn_left_base", "horn_left", (3, 21, -11), (5, 24, -9), origin=(4, 21, -10))
    m.cube("horn_left_tip", "horn_left", (4, 24, -11), (5, 26, -10), origin=(4, 24, -10), rotation=(-16, 0, 18))

    m.bone("horn_right", (-3, 21, -10), "head", rotation=(-12, 0, 24))
    m.cube("horn_right_base", "horn_right", (-5, 21, -11), (-3, 24, -9), origin=(-4, 21, -10))
    m.cube("horn_right_tip", "horn_right", (-5, 24, -11), (-4, 26, -10), origin=(-4, 24, -10), rotation=(-16, 0, -18))

    for name, x, z in [
        ("leg_fl", 3.5, -5.5),
        ("leg_fr", -3.5, -5.5),
        ("leg_bl", 3.5, 5.5),
        ("leg_br", -3.5, 5.5),
    ]:
        m.bone(name, (x, 10, z), "root")
        m.cube(f"{name}_cube", name, (x - 1.5, 0, z - 1.5), (x + 1.5, 10, z + 1.5))
    return m


def build_sheep() -> ModelBuilder:
    m = ModelBuilder("sheep")
    m.bone("root", (0, 0, 0))
    m.bone("body", (0, 10.5, 0), "root")
    m.cube("torso", "body", (-4, 7, -6), (4, 13, 6))

    m.bone("wool_body", (0, 10.5, 0), "body")
    m.cube("fleece_core", "wool_body", (-5, 6, -6), (5, 14, 6), inflate=0.45)
    m.cube("fleece_top", "wool_body", (-4, 14, -4), (4, 15, 4), inflate=0.25)

    m.bone("tail", (0, 11.5, 6), "body")
    m.cube("tail_stub", "tail", (-1, 10.5, 6), (1, 12.5, 7))
    m.bone("wool_tail", (0, 11.5, 6.5), "tail")
    m.cube("fleece_tail", "wool_tail", (-1.5, 10, 6.5), (1.5, 13, 9.5), inflate=0.2)

    m.bone("head", (0, 12.5, -6), "body")
    m.cube("cranium", "head", (-3, 10, -11), (3, 15, -6))
    m.cube("muzzle", "head", (-2, 10, -13), (2, 13, -11))
    m.bone("snout", (0, 11.5, -13.5), "head")

    m.bone("wool_head", (0, 15, -8.5), "head")
    m.cube("fleece_cap", "wool_head", (-3, 15, -11), (3, 17, -6), inflate=0.25)

    m.bone("ear_left", (3, 13.5, -8.5), "head", rotation=(0, 0, -28))
    m.cube("ear_left_cube", "ear_left", (3, 12.5, -9.5), (6, 14.5, -7.5), origin=(3, 13.5, -8.5))
    m.bone("ear_right", (-3, 13.5, -8.5), "head", rotation=(0, 0, 28))
    m.cube("ear_right_cube", "ear_right", (-6, 12.5, -9.5), (-3, 14.5, -7.5), origin=(-3, 13.5, -8.5))

    for name, x, z in [
        ("leg_fl", 2.5, -4),
        ("leg_fr", -2.5, -4),
        ("leg_bl", 2.5, 4),
        ("leg_br", -2.5, 4),
    ]:
        m.bone(name, (x, 7, z), "root")
        m.cube(f"{name}_cube", name, (x - 1, 0, z - 1), (x + 1, 7, z + 1))
        m.bone(f"wool_{name}", (x, 5.5, z), name)
        m.cube(f"fleece_{name}", f"wool_{name}", (x - 1.5, 4.5, z - 1.5), (x + 1.5, 6.5, z + 1.5), inflate=0.15)
    return m


def build_pig() -> ModelBuilder:
    m = ModelBuilder("pig")
    m.bone("root", (0, 0, 0))
    m.bone("body", (0, 9, 0), "root")
    m.cube("torso", "body", (-5, 5, -7), (5, 13, 7))

    m.bone("tail", (0, 10, 7), "body")
    m.cube("tail_base", "tail", (-1, 9, 7), (1, 11, 9), origin=(0, 10, 7), rotation=(-18, 0, 0))
    m.cube("tail_curl", "tail", (0, 11, 8), (2, 13, 10), origin=(1, 11, 9), rotation=(12, 18, 22))

    m.bone("head", (0, 10, -7), "body")
    m.cube("cranium", "head", (-4, 7, -13), (4, 14, -6))
    m.cube("muzzle", "head", (-2.5, 7, -16), (2.5, 11, -13))
    m.bone("snout", (0, 9, -16.5), "head")

    m.bone("ear_left", (3.5, 13, -9), "head", rotation=(-16, 0, -24))
    m.cube("ear_left_cube", "ear_left", (3.5, 10, -10), (4.5, 14, -7), origin=(4, 13, -8.5))
    m.bone("ear_right", (-3.5, 13, -9), "head", rotation=(-16, 0, 24))
    m.cube("ear_right_cube", "ear_right", (-4.5, 10, -10), (-3.5, 14, -7), origin=(-4, 13, -8.5))

    for name, x, z in [
        ("leg_fl", 3.0, -4.5),
        ("leg_fr", -3.0, -4.5),
        ("leg_bl", 3.0, 4.5),
        ("leg_br", -3.0, 4.5),
    ]:
        m.bone(name, (x, 5, z), "root")
        m.cube(f"{name}_cube", name, (x - 1.5, 0, z - 1.5), (x + 1.5, 5, z + 1.5))
    return m


def build_chicken() -> ModelBuilder:
    m = ModelBuilder("chicken")
    m.bone("root", (0, 0, 0))
    m.bone("body", (0, 7, 0), "root")
    m.cube("torso", "body", (-3, 4, -4), (3, 10, 4))
    m.cube("breast", "body", (-2, 5, -5), (2, 9, -4))

    m.bone("tail", (0, 9, 4), "body")
    m.cube("tail_mid", "tail", (-1, 9, 3), (1, 13, 6), origin=(0, 9, 4), rotation=(24, 0, 0))
    m.cube("tail_left", "tail", (1, 8, 3), (2, 11, 6), origin=(1, 9, 4), rotation=(16, -24, -18))
    m.cube("tail_right", "tail", (-2, 8, 3), (-1, 11, 6), origin=(-1, 9, 4), rotation=(16, 24, 18))

    m.bone("head", (0, 9, -3), "body")
    m.cube("cranium", "head", (-2, 9, -5), (2, 14, -1))
    m.cube("beak", "head", (-1, 10, -8), (1, 12, -5))
    m.cube("wattle", "head", (-1, 8, -7), (1, 10, -6))
    m.cube("comb_main", "head", (-0.5, 14, -5), (0.5, 16, -2))
    m.cube("comb_tip", "head", (-0.5, 16, -4), (0.5, 17, -3))
    m.bone("snout", (0, 11, -8.5), "head")

    m.bone("wing_left", (3, 9, -1), "body")
    m.cube("wing_left_cube", "wing_left", (3, 5, -2), (4, 9, 3), origin=(3, 9, -1))
    m.bone("wing_right", (-3, 9, -1), "body")
    m.cube("wing_right_cube", "wing_right", (-4, 5, -2), (-3, 9, 3), origin=(-3, 9, -1))

    for name, x in [("leg_left", 1.5), ("leg_right", -1.5)]:
        m.bone(name, (x, 4, 0), "root")
        m.cube(f"{name}_shank", name, (x - 0.5, 1, -0.5), (x + 0.5, 4, 0.5))
        m.cube(f"{name}_foot", name, (x - 1.5, 0, -2.5), (x + 1.5, 1, 0.5))
    return m


def build_zombie() -> ModelBuilder:
    m = ModelBuilder("zombie")
    m.bone("root", (0, 0, 0))
    # Subtle forward hunch gives Zombie a distinct MDSM shambling silhouette.
    m.bone("torso", (0, 11, 0), "root", rotation=(-6, 0, 0))
    m.cube("chest", "torso", (-4, 11, -2), (4, 22, 2))
    m.cube("coat_hem", "torso", (-4.5, 9, -2.5), (4.5, 12, 2.5))
    m.cube("collar", "torso", (-4, 21, -2.5), (4, 23, 1.5))

    m.bone("head", (0, 22, -0.5), "torso", rotation=(4, 0, -4))
    m.cube("cranium", "head", (-4, 22, -4.5), (4, 30, 3.5))
    m.cube("brow", "head", (-4, 27, -5.5), (4, 29, -4.5))
    m.bone("snout", (0, 24.5, -5), "head")

    # Forward-reaching arms along local -Z with slight elbow bend.
    m.bone("arm_left", (5.5, 20.5, -0.5), "torso")
    m.cube("arm_left_upper", "arm_left", (4, 18.5, -6), (7, 21.5, 0), origin=(5.5, 20.5, -0.5), rotation=(-4, 0, 0))
    m.cube("arm_left_fore", "arm_left", (4, 18.5, -11), (7, 21.5, -6), origin=(5.5, 20.0, -6), rotation=(6, 0, 0))

    m.bone("arm_right", (-5.5, 20.5, -0.5), "torso")
    m.cube("arm_right_upper", "arm_right", (-7, 18.5, -6), (-4, 21.5, 0), origin=(-5.5, 20.5, -0.5), rotation=(-6, 0, 0))
    m.cube("arm_right_fore", "arm_right", (-7, 18.5, -11), (-4, 21.5, -6), origin=(-5.5, 20.0, -6), rotation=(10, 0, 0))

    m.bone("leg_left", (2, 11, 0), "root")
    m.cube("leg_left_cube", "leg_left", (0.5, 0, -1.5), (3.5, 11, 1.5))
    m.bone("leg_right", (-2, 11, 0), "root")
    m.cube("leg_right_cube", "leg_right", (-3.5, 0, -1.5), (-0.5, 11, 1.5))
    return m


def build_skeleton() -> ModelBuilder:
    m = ModelBuilder("skeleton")
    m.bone("root", (0, 0, 0))
    m.bone("torso", (0, 11, 0), "root")
    m.cube("spine", "torso", (-1, 12, -1), (1, 22, 1))
    m.cube("pelvis", "torso", (-3, 10, -1.5), (3, 12, 1.5))
    m.cube("collarbone", "torso", (-4, 20, -1.5), (4, 21, 0.5))
    # 3-tier sculpted ribcage wraps around spine with visible negative space.
    for i, ry in enumerate((18, 16, 14)):
        w = 3.5 if i < 2 else 3.0
        m.cube(f"rib_{i}_front", "torso", (-w, ry, -2.5), (w, ry + 1, -1.5))
        m.cube(f"rib_{i}_left", "torso", (w - 1, ry, -1.5), (w, ry + 1, 1.5))
        m.cube(f"rib_{i}_right", "torso", (-w, ry, -1.5), (-w + 1, ry + 1, 1.5))

    m.bone("head", (0, 22, 0), "torso")
    m.cube("skull", "head", (-3.5, 24, -3.5), (3.5, 30, 3.5))
    m.cube("jaw", "head", (-2.5, 22, -3.5), (2.5, 24, 1.5))
    m.bone("snout", (0, 24, -4), "head")

    # Mob faces -Z so -X is its left (bow) hand and +X is its right (draw) hand.
    m.bone("arm_left", (4.5, 20.5, 0), "torso", rotation=(48, 0, 0))
    m.cube("arm_left_bone", "arm_left", (3.5, 10, -1), (5.5, 21, 1))

    m.bone("arm_right", (-4.5, 20.5, 0), "torso", rotation=(74, 0, 0))
    m.cube("arm_right_bone", "arm_right", (-5.5, 10, -1), (-3.5, 21, 1))
    m.bone("bow_grip", (-4.5, 11.0, -1.6), "arm_right")

    m.bone("leg_left", (2, 11, 0), "root")
    m.cube("leg_left_bone", "leg_left", (1, 1, -1), (3, 11, 1))
    m.cube("foot_left", "leg_left", (1, 0, -2), (3, 1, 1))
    m.bone("leg_right", (-2, 11, 0), "root")
    m.cube("leg_right_bone", "leg_right", (-3, 1, -1), (-1, 11, 1))
    m.cube("foot_right", "leg_right", (-3, 0, -2), (-1, 1, 1))
    return m


def build_spider() -> ModelBuilder:
    m = ModelBuilder("spider")
    m.bone("root", (0, 0, 0))
    m.bone("thorax", (0, 6.5, -1), "root")
    m.cube("thorax_core", "thorax", (-3, 4, -4), (3, 8, 2))

    m.bone("abdomen", (0, 6.5, 2), "thorax", rotation=(-8, 0, 0))
    m.cube("abdomen_main", "abdomen", (-4.5, 4, 2), (4.5, 10, 12))
    m.cube("spinneret", "abdomen", (-2, 5, 12), (2, 8, 14))

    m.bone("head", (0, 6, -4), "thorax")
    m.cube("head_core", "head", (-3, 4, -9), (3, 8, -4))
    m.bone("fang_left", (1.5, 5, -9), "head", rotation=(12, 0, -6))
    m.cube("fang_left_cube", "fang_left", (0.5, 2.5, -11), (2.5, 5.5, -9))
    m.bone("fang_right", (-1.5, 5, -9), "head", rotation=(12, 0, 6))
    m.cube("fang_right_cube", "fang_right", (-2.5, 2.5, -11), (-0.5, 5.5, -9))
    m.bone("snout", (0, 5.5, -10.5), "head")

    # 8 articulated 2-segment legs: femur angles UP+OUT, tibia angles sharply DOWN to y~0.
    z_offsets = [-3.0, -1.5, 0.0, 1.5]
    yaw_fan = [28, 10, -10, -28]  # Spread legs gracefully fore & aft
    for i, (z, fan) in enumerate(zip(z_offsets, yaw_fan)):
        for side_name, s in (("l", 1), ("r", -1)):
            leg_name = f"leg_{side_name}{i}"
            knee_name = f"knee_{side_name}{i}"
            # Upper femur starts at (s*3, 6.5, z), rises outward ~30 deg
            # Length = 6 -> tip is at x = s*3 + s*6*cos(30) = s*8.2, y = 6.5 + 6*sin(30) = 9.5
            m.bone(leg_name, (s * 3, 6.5, z), "thorax", rotation=(0, s * fan, s * 30))
            if s > 0:
                m.cube(f"{leg_name}_femur", leg_name, (3, 5.5, z - 1), (9, 7.5, z + 1), origin=(3, 6.5, z))
            else:
                m.cube(f"{leg_name}_femur", leg_name, (-9, 5.5, z - 1), (-3, 7.5, z + 1), origin=(-3, 6.5, z))

            # Child knee bone at femur tip (s*9, 6.5, z) in parent-local space;
            # Rotate back down by -s*94 deg so net angle = -64 deg downward (tip lands cleanly at y~0.2!).
            # Use compact 10-unit tibia so sin(64)*10 ≈ 9.0 -> 9.5 - 9.0 ≈ 0.5 (touches floor smoothly with tip thickness!).
            m.bone(knee_name, (s * 9, 6.5, z), leg_name, rotation=(0, 0, -s * 95))
            if s > 0:
                m.cube(f"{knee_name}_tibia", knee_name, (9, 5.5, z - 0.5), (19, 7.5, z + 0.5), origin=(9, 6.5, z))
            else:
                m.cube(f"{knee_name}_tibia", knee_name, (-19, 5.5, z - 0.5), (-9, 7.5, z + 0.5), origin=(-9, 6.5, z))
    return m


def verify_spider_grounding():
    # Double-check leg tip height in world space for the spider geometry:
    deg = math.pi / 180.0
    # Upper femur length 6 at +30 deg, tibia length 10 at (30 - 95) = -65 deg
    knee_y = 6.5 + 6.0 * math.sin(30 * deg)
    tip_y = knee_y + 10.0 * math.sin(-65 * deg)
    tip_x = 3.0 + 6.0 * math.cos(30 * deg) + 10.0 * math.cos(-65 * deg)
    print(f"Spider leg check: knee_y={knee_y:.2f} BB ({knee_y/16:.2f}m), tip_y={tip_y:.2f} BB ({tip_y/16:.2f}m), tip_x={tip_x:.2f} BB ({tip_x/16:.2f}m)")


def main() -> None:
    builders = [
        build_cow(),
        build_sheep(),
        build_pig(),
        build_chicken(),
        build_zombie(),
        build_skeleton(),
        build_spider(),
    ]
    for b in builders:
        try:
            b.write()
        except Exception as exc:
            print(f"ERROR in {b.name}: {exc}")
            raise
    verify_spider_grounding()


if __name__ == "__main__":
    main()
