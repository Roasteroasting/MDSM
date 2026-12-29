"""Generate and import Phase 3-5 subterranean bundle atlas tiles and Locator Glasses overlay.

Pure Python stdlib (no Pillow required). Preserves every existing pixel and grid line.

Updates:
  - Content/Blocks/terrain-2.png (256x256 packed, stride 16):
      slot 46 (global 302): Teleporter Top
      slot 47 (global 303): Teleporter Side
  - Content/Items/items-2.png (273x273 gridded, 1px #4A4A52 border, stride 17):
      slot 51 (global 307): Obsidian Sack
      slot 52 (global 308): Locator Glasses
      slot 53 (global 309): Fairy Dust
  - Content/Models/player_armor.bbmodel:
      Adds 'armor_face' cube on 'head' bone at eye height (uv_offset [0, 32])
      without moving any existing cube's UV coordinates.
  - Content/Mobs/armor_locator_glasses.png (64x64 RGBA):
      Exact-fit Box UV texture for Locator Glasses on the 'armor_face' cube.
"""

from __future__ import annotations

import json
import math
import struct
import uuid
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TERRAIN2 = ROOT / "Content" / "Blocks" / "terrain-2.png"
ITEMS2 = ROOT / "Content" / "Items" / "items-2.png"
ARMOR_MODEL = ROOT / "Content" / "Models" / "player_armor.bbmodel"
GLASSES_TEX = ROOT / "Content" / "Mobs" / "armor_locator_glasses.png"

RGBA = tuple[int, int, int, int]
CLEAR: RGBA = (0, 0, 0, 0)


def read_png_rgba(path: Path) -> tuple[int, int, bytearray]:
    raw = path.read_bytes()
    assert raw[:8] == b"\x89PNG\r\n\x1a\n", f"Not a PNG: {path}"
    pos = 8
    idat = bytearray()
    w = h = bit_depth = color_type = 0
    while pos < len(raw):
        length = struct.unpack(">I", raw[pos : pos + 4])[0]
        ctype = raw[pos + 4 : pos + 8]
        chunk = raw[pos + 8 : pos + 8 + length]
        pos += 12 + length
        if ctype == b"IHDR":
            w, h, bit_depth, color_type = struct.unpack(">IIBB", chunk[:10])
            assert bit_depth == 8 and color_type == 6, f"Expected 8-bit RGBA PNG: {path}"
        elif ctype == b"IDAT":
            idat.extend(chunk)
        elif ctype == b"IEND":
            break
    data = zlib.decompress(bytes(idat))
    stride = w * 4
    out = bytearray(h * stride)
    i = 0
    for y in range(h):
        flt = data[i]
        i += 1
        row = bytearray(data[i : i + stride])
        i += stride
        if flt == 1:
            for x in range(4, stride):
                row[x] = (row[x] + row[x - 4]) & 0xFF
        elif flt == 2:
            if y > 0:
                prev = (y - 1) * stride
                for x in range(stride):
                    row[x] = (row[x] + out[prev + x]) & 0xFF
        elif flt == 3:
            prev = (y - 1) * stride
            for x in range(stride):
                a = row[x - 4] if x >= 4 else 0
                b = out[prev + x] if y > 0 else 0
                row[x] = (row[x] + ((a + b) >> 1)) & 0xFF
        elif flt == 4:
            prev = (y - 1) * stride
            for x in range(stride):
                a = row[x - 4] if x >= 4 else 0
                b = out[prev + x] if y > 0 else 0
                c = out[prev + x - 4] if (y > 0 and x >= 4) else 0
                pa = abs(b - c)
                pb = abs(a - c)
                pc = abs(a + b - 2 * c)
                pr = a if (pa <= pb and pa <= pc) else (b if pb <= pc else c)
                row[x] = (row[x] + pr) & 0xFF
        out[y * stride : (y + 1) * stride] = row
    return w, h, out


def write_png_rgba(path: Path, w: int, h: int, pixels: bytes | bytearray) -> None:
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


def set_px(buf: bytearray, w: int, x: int, y: int, c: RGBA) -> None:
    idx = (y * w + x) * 4
    buf[idx : idx + 4] = bytes(c)


def blit_tile(buf: bytearray, w: int, ox: int, oy: int, tile: list[list[RGBA]]) -> None:
    for y in range(16):
        for x in range(16):
            set_px(buf, w, ox + x, oy + y, tile[y][x])


def parse_sprite(rows: list[str], palette: dict[str, RGBA]) -> list[list[RGBA]]:
    assert len(rows) == 16, f"Expected 16 rows, got {len(rows)}"
    out: list[list[RGBA]] = []
    for y, row in enumerate(rows):
        assert len(row) == 16, f"Row {y} has length {len(row)} (expected 16)"
        out.append([palette[ch] for ch in row])
    return out


def make_teleporter_top() -> list[list[RGBA]]:
    pal = {
        ".": (0, 0, 0, 0),
        "K": (28, 32, 38, 255),     # dark steel seam
        "S": (54, 62, 72, 255),     # dark steel plate
        "s": (74, 84, 96, 255),     # mid steel highlight
        "c": (166, 98, 52, 255),    # copper coil dark
        "C": (214, 134, 72, 255),   # copper coil bright
        "r": (40, 88, 96, 255),     # deep teal ring
        "e": (46, 178, 176, 255),   # cyan fairy energy
        "E": (108, 240, 224, 255),  # bright mint energy
        "W": (218, 255, 248, 255),  # core glow white-mint
    }
    rows = [
        "KKSSSSSSSSSSSSKK",
        "KCCsSsKKKKsSsCCK",
        "KCcssrrrrrrssCCK",
        "KSsrreeeeeeerrsK",
        "KSsreeEEEEEEersK",
        "KSsreEEWWWWEErsK",
        "KSsreEWeeeeWErsK",
        "KSKKeEWeWWeeEKKS",
        "KSKKeEeeWWeWEKKS",
        "KSsreEWeeeeWErsK",
        "KSsreEEWWWWEErsK",
        "KSsreeEEEEEEersK",
        "KSsrreeeeeeerrsK",
        "KCcssrrrrrrssCCK",
        "KCCsSsKKKKsSsCCK",
        "KKSSSSSSSSSSSSKK",
    ]
    # Fix symmetry cleanly on middle row 7/8
    rows[7] = "KSKKeEWeWWeeEKKS"
    rows[7] = "KSKKeEWeWWeeEKKK"
    rows[8] = "KSKKeEeeWWeeEKKK"
    # Symmetric copper-rimmed energy core
    rows = [
        "KKSSSSSSSSSSSSKK",
        "KCCsSsKKKKsSsCCK",
        "KCcssrrrrrrssCCK",
        "KSsrreeeeeeerrsK",
        "KSsreeEEEEEEersK",
        "KSsreEEWWWWEErsK",
        "KSsreEWeEEeWErsK",
        "KSsreEWEWWEWErsK",
        "KSsreEWEWWEWErsK",
        "KSsreEWeEEeWErsK",
        "KSsreEEWWWWEErsK",
        "KSsreeEEEEEEersK",
        "KSsrreeeeeeerrsK",
        "KCcssrrrrrrssCCK",
        "KCCsSsKKKKsSsCCK",
        "KKSSSSSSSSSSSSKK",
    ]
    # Swap a few corners to warm copper coil rivets
    rows[1] = "KCCSSsKKKKsSSCCK"
    rows[14] = "KCCSSsKKKKsSSCCK"
    rows[2] = "KccssrrrrrrssccK"
    rows[13] = "KccssrrrrrrssccK"
    return parse_sprite(rows, pal)


def make_teleporter_side() -> list[list[RGBA]]:
    pal = {
        "K": (28, 32, 38, 255),
        "S": (54, 62, 72, 255),
        "s": (74, 84, 96, 255),
        "L": (98, 110, 124, 255),
        "c": (152, 88, 46, 255),
        "C": (214, 134, 72, 255),
        "e": (46, 178, 176, 255),
        "E": (108, 240, 224, 255),
        "W": (218, 255, 248, 255),
        "d": (40, 46, 54, 255),
    }
    rows = [
        "KKLLLLLLLLLLLLKK",
        "KCCsEEEEEEEEsCCK",
        "KcceWWeeeeWWecCK",
        "KCCsEEEEEEEEsCCK",
        "KKKKKKKKKKKKKKKK",
        "KSsSSSSSSSSSSsSK",
        "KSsdddSSSSdddsSK",
        "KSsddCEEEECddsSK",
        "KSsddceeeecddsSK",
        "KSsddCEEEECddsSK",
        "KSsdddSSSSdddsSK",
        "KSsSSSSSSSSSSsSK",
        "KccssKKKKKKssccK",
        "KCCSsSssssSsSCCK",
        "KSSSsSSSSSSsSSSK",
        "KKKKKKKKKKKKKKKK",
    ]
    return parse_sprite(rows, pal)


def make_obsidian_sack() -> list[list[RGBA]]:
    pal = {
        ".": CLEAR,
        "K": (20, 14, 28, 255),      # deep outline
        "o": (42, 26, 60, 255),      # obsidian shadow
        "O": (66, 40, 92, 255),      # obsidian body
        "p": (104, 64, 142, 255),    # purple crystal sheen
        "P": (156, 108, 204, 255),   # bright highlight
        "g": (110, 74, 42, 255),     # leather tie dark
        "G": (176, 128, 72, 255),    # leather/cord bright
        "t": (196, 174, 136, 255),   # drawstring highlight
    }
    rows = [
        "................",
        ".....KKKKKK.....",
        "....KOoOOoOK....",
        ".....KpOOoK.....",
        "....KggGGggK....",
        "...KgGttttGgK...",
        "....KggGGggK....",
        "...KooOOOOooK...",
        "..KoOOppppOOoK..",
        ".KoOOpPOOOoOOoK.",
        ".KoOOpOOOoOOOOo.",
        ".KooOOoooOOOOoK.",
        ".KooOooooOOOoKK.",
        "..KoooOOooOooK..",
        "...KKooooooKK...",
        ".....KKKKKK.....",
    ]
    rows[10] = ".KoOOpOOOoOOOOoK"
    return parse_sprite(rows, pal)


def make_locator_glasses() -> list[list[RGBA]]:
    pal = {
        ".": CLEAR,
        "K": (24, 28, 32, 255),      # frame outline
        "I": (88, 96, 104, 255),     # dark iron frame
        "L": (140, 150, 160, 255),   # bright metal highlight
        "c": (166, 102, 54, 255),    # copper hinge
        "d": (14, 52, 28, 255),      # deep visor green
        "g": (36, 152, 72, 255),     # emerald lens
        "G": (74, 232, 118, 255),    # glowing visor green
        "W": (196, 255, 206, 255),   # specular glint
    }
    rows = [
        "................",
        "................",
        "................",
        "....KK....KK....",
        "...KLLK..KLLK...",
        "..KcIIK..KIIcK..",
        ".KKKKKKKKKKKKKK.",
        ".KcILIIIIIIILcK.",
        ".KIKdWGgKdWGgdK.",
        ".KIKgGGgKgGGggK.",
        ".KIKdggdKdggddK.",
        ".KcIKKKK.KKKKcK.",
        "..KKK......KKK..",
        "................",
        "................",
        "................",
    ]
    # Make bridge solid and lenses crisp
    rows[7] = ".KcIIKKKKKKIIcK."
    rows[8] = ".KIKdWGgdKdWGdK."
    rows[9] = ".KIKgGGggKgGGgK."
    rows[10] = ".KIKdggddKdggdK."
    rows[11] = ".KKIKKKKKKKKIKK."
    rows[12] = "...KKK....KKK..."
    return parse_sprite(rows, pal)


def make_fairy_dust() -> list[list[RGBA]]:
    pal = {
        ".": CLEAR,
        "w": (255, 255, 240, 255),   # sparkle white
        "y": (252, 224, 128, 255),   # warm fairy gold
        "Y": (218, 172, 74, 255),    # amber base
        "c": (132, 246, 232, 255),   # mint-cyan shimmer
        "C": (68, 198, 192, 255),    # teal depth
        "p": (232, 186, 255, 255),   # soft lavender sparkle
        "P": (176, 118, 218, 255),   # violet shadow
    }
    rows = [
        "................",
        "........w.......",
        ".......wcw......",
        "...p....w.......",
        ".......y...c....",
        "......ycy..w....",
        ".....ywwcy......",
        "....yYcwypY.....",
        "...yYcwywcpY....",
        "..yYPcycwypCY...",
        ".yYPwYcwwcypCY..",
        ".YYPCYcyycyPPY..",
        "..YYPPYccYPPYY..",
        "...YYYPPPPYYY...",
        "....YYYYYYYY....",
        "................",
    ]
    return parse_sprite(rows, pal)


def update_player_armor_model_and_glasses_tex() -> None:
    data = json.loads(ARMOR_MODEL.read_text(encoding="utf-8"))
    # Remove any previous armor_face so the script is 100% idempotent
    existing_ids = {el["uuid"] for el in data["elements"] if el["name"] == "armor_face"}
    data["elements"] = [el for el in data["elements"] if el["name"] != "armor_face"]

    def strip_ids(nodes: list) -> None:
        for node in nodes:
            if isinstance(node, dict):
                node["children"] = [c for c in node["children"] if not (isinstance(c, str) and c in existing_ids)]
                strip_ids(node["children"])

    strip_ids(data["outliner"])

    # Verify [0..31, 32..41] is strictly vacant against all existing armor elements
    occ: set[tuple[int, int]] = set()
    for el in data["elements"]:
        for f in el["faces"].values():
            u0, v0, u1, v1 = f["uv"]
            for y in range(v0, v1):
                for x in range(u0, u1):
                    occ.add((x, y))
    u, v = 0, 32
    dx, dy, dz = 8, 2, 8
    for y in range(v, v + dz + dy):
        for x in range(u, u + 2 * dz + 2 * dx):
            assert (x, y) not in occ, f"UV collision at ({x},{y})!"

    face_uuid = str(uuid.uuid5(uuid.NAMESPACE_DNS, "mdsm.player.player_armor.cube.armor_face"))
    # Eye row on player head_main is y = 23.28..25.28; inflate 0.42 sits cleanly above hair_cap (0.22) and inside helmet (0.64).
    face_el = {
        "name": "armor_face",
        "box_uv": True,
        "rescale": False,
        "locked": False,
        "from": [-4, 23.28, -4],
        "to": [4, 25.28, 4],
        "autouv": 0,
        "color": 0,
        "inflate": 0.42,
        "origin": [0.0, 24.28, 0.0],
        "rotation": [0, 0, 0],
        "uv_offset": [u, v],
        "visibility": True,
        "faces": {
            "up": {"uv": [u + dz, v, u + dz + dx, v + dz], "texture": 0},
            "down": {"uv": [u + dz + dx, v, u + dz + 2 * dx, v + dz], "texture": 0},
            "east": {"uv": [u, v + dz, u + dz, v + dz + dy], "texture": 0},
            "north": {"uv": [u + dz, v + dz, u + dz + dx, v + dz + dy], "texture": 0},
            "west": {"uv": [u + dz + dx, v + dz, u + 2 * dz + dx, v + dz + dy], "texture": 0},
            "south": {"uv": [u + 2 * dz + dx, v + dz, u + 2 * dz + 2 * dx, v + dz + dy], "texture": 0},
        },
        "type": "cube",
        "uuid": face_uuid,
    }
    data["elements"].append(face_el)

    attached = False

    def attach_to_head(nodes: list) -> None:
        nonlocal attached
        for node in nodes:
            if isinstance(node, dict):
                if node["name"] == "head":
                    node["children"].append(face_uuid)
                    attached = True
                    return
                attach_to_head(node["children"])

    attach_to_head(data["outliner"])
    assert attached, "Could not find 'head' bone in player_armor.bbmodel"
    ARMOR_MODEL.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")

    # Paint Content/Mobs/armor_locator_glasses.png (64x64 RGBA, only armor_face island opaque)
    w, h = 64, 64
    buf = bytearray(w * h * 4)
    frame_dark: RGBA = (32, 36, 42, 255)
    frame_mid: RGBA = (82, 92, 102, 255)
    copper: RGBA = (196, 122, 64, 255)
    lens_dark: RGBA = (18, 86, 42, 255)
    lens_bright: RGBA = (68, 232, 114, 255)
    lens_glint: RGBA = (198, 255, 208, 255)

    # North face (front across eyes): uv [8..15, 40..41]
    north_rows = [
        [frame_dark, lens_glint, lens_bright, frame_mid, frame_mid, lens_glint, lens_bright, frame_dark],
        [frame_dark, lens_bright, lens_dark, frame_dark, frame_dark, lens_bright, lens_dark, frame_dark],
    ]
    for ry in range(2):
        for rx in range(8):
            set_px(buf, w, u + dz + rx, v + dz + ry, north_rows[ry][rx])

    # East face (right temple arm): uv [0..7, 40..41]
    for rx in range(8):
        col = copper if rx == 6 else (frame_mid if rx in (5, 7) else frame_dark)
        set_px(buf, w, u + rx, v + dz, col)
        if rx >= 5:
            set_px(buf, w, u + rx, v + dz + 1, frame_dark)

    # West face (left temple arm): uv [16..23, 40..41]
    for rx in range(8):
        col = copper if rx == 1 else (frame_mid if rx in (0, 2) else frame_dark)
        set_px(buf, w, u + dz + dx + rx, v + dz, col)
        if rx <= 2:
            set_px(buf, w, u + dz + dx + rx, v + dz + 1, frame_dark)

    # South face (rear strap): uv [24..31, 40..41]
    for rx in range(8):
        set_px(buf, w, u + 2 * dz + dx + rx, v + dz, frame_dark)

    write_png_rgba(GLASSES_TEX, w, h, buf)


def main() -> None:
    tw, th, tbuf = read_png_rgba(TERRAIN2)
    assert (tw, th) == (256, 256)
    blit_tile(tbuf, tw, (46 % 16) * 16, (46 // 16) * 16, make_teleporter_top())
    blit_tile(tbuf, tw, (47 % 16) * 16, (47 // 16) * 16, make_teleporter_side())
    write_png_rgba(TERRAIN2, tw, th, tbuf)

    iw, ih, ibuf = read_png_rgba(ITEMS2)
    assert (iw, ih) == (273, 273)
    for slot, tile in [(51, make_obsidian_sack()), (52, make_locator_glasses()), (53, make_fairy_dust())]:
        ox = 1 + (slot % 16) * 17
        oy = 1 + (slot // 16) * 17
        blit_tile(ibuf, iw, ox, oy, tile)
    # Ensure grid lines remain strictly intact
    grid = bytes((0x4A, 0x4A, 0x52, 0xFF))
    for i in range(0, 273, 17):
        for p in range(273):
            ibuf[(i * 273 + p) * 4 : (i * 273 + p) * 4 + 4] = grid
            ibuf[(p * 273 + i) * 4 : (p * 273 + i) * 4 + 4] = grid
    write_png_rgba(ITEMS2, iw, ih, ibuf)

    update_player_armor_model_and_glasses_tex()
    print("Wrote terrain-2 slots 46..47, items-2 slots 51..53, player_armor.bbmodel (armor_face), armor_locator_glasses.png")


if __name__ == "__main__":
    main()
