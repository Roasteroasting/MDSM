"""Import crisp 16x16 Iron, Diamond, and Tungsten Nugget sprites into items-2.png.

Pure Python stdlib (no Pillow required). Preserves every existing pixel and #4A4A52 grid line.
Matches Content/Artwork/nuggets-source.png reference art generated via image-generator.

Updates Content/Items/items-2.png (273x273 gridded, 1px #4A4A52 border, stride 17):
  - slot 54 (global 310): Iron Nugget
  - slot 55 (global 311): Diamond Nugget
  - slot 56 (global 312): Tungsten Nugget
"""

from __future__ import annotations

import shutil
import struct
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
ITEMS2 = ROOT / "Content" / "Items" / "items-2.png"

RGBA = tuple[int, int, int, int]
CLEAR: RGBA = (0, 0, 0, 0)
GRID: RGBA = (0x4A, 0x4A, 0x52, 255)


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
        elif flt == 2 and y > 0:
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
                pa, pb, pc = abs(b - c), abs(a - c), abs(a + b - 2 * c)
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


def parse_sprite(rows: list[str], pal: dict[str, RGBA]) -> list[list[RGBA]]:
    assert len(rows) == 16
    out = []
    for y, r in enumerate(rows):
        assert len(r) == 16, f"Row {y} len={len(r)}"
        out.append([pal[ch] for ch in r])
    return out


def blit_items2(buf: bytearray, w: int, slot: int, sprite: list[list[RGBA]]) -> None:
    ox = 1 + (slot % 16) * 17
    oy = 1 + (slot // 16) * 17
    for y in range(16):
        for x in range(16):
            idx = ((oy + y) * w + (ox + x)) * 4
            buf[idx : idx + 4] = bytes(sprite[y][x])


def make_iron_nugget() -> list[list[RGBA]]:
    pal = {
        ".": CLEAR,
        "K": (72, 78, 88, 255),      # cool slate outline
        "D": (122, 132, 146, 255),   # dark steel shade
        "M": (176, 186, 198, 255),   # mid metallic silver
        "L": (222, 228, 236, 255),   # light silver highlight
        "W": (248, 250, 255, 255),   # bright specular glint
    }
    rows = [
        "................",
        "................",
        "................",
        "................",
        "......KKKKK.....",
        "....KKLLMWMK....",
        "...KLWWLLMDDK...",
        "...KLWLLMDDDK...",
        "....KLLMDDDK....",
        ".....KDDDDK.....",
        "......KKKK......",
        "................",
        "................",
        "................",
        "................",
        "................",
    ]
    return parse_sprite(rows, pal)


def make_diamond_nugget() -> list[list[RGBA]]:
    pal = {
        ".": CLEAR,
        "K": (20, 96, 108, 255),     # deep teal outline
        "D": (38, 170, 178, 255),    # deep aqua edge
        "M": (68, 224, 220, 255),    # bright cyan facet
        "L": (146, 248, 244, 255),   # light aqua sheen
        "W": (236, 255, 254, 255),   # pure crystal glint
    }
    rows = [
        "................",
        "................",
        "................",
        ".......KK.......",
        "......KWWK......",
        ".....KWLMMK.....",
        "....KWLMMMDK....",
        "...KWLMMMMDDK...",
        "...KLLMMMDDDK...",
        "....KLMMDDDK....",
        ".....KDDDDK.....",
        "......KKKK......",
        "................",
        "................",
        "................",
        "................",
    ]
    return parse_sprite(rows, pal)


def make_tungsten_nugget() -> list[list[RGBA]]:
    pal = {
        ".": CLEAR,
        "K": (22, 24, 30, 255),      # heavy charcoal outline
        "D": (42, 46, 54, 255),      # dark gunmetal facet
        "M": (68, 76, 88, 255),      # gunmetal midtone
        "L": (106, 118, 134, 255),   # cool steel bevel
        "W": (182, 204, 224, 255),   # cool metallic edge sheen
    }
    rows = [
        "................",
        "................",
        "................",
        ".......KKKK.....",
        ".....KKLLMMK....",
        "....KWLMMMDK....",
        "...KWLMMMDMDK...",
        "...KLMDMDDMDK...",
        "...KDDDMDDMDK...",
        "....KDDDDDDK....",
        ".....KDDDDK.....",
        "......KKKK......",
        "................",
        "................",
        "................",
        "................",
    ]
    return parse_sprite(rows, pal)


def main() -> None:
    w, h, buf = read_png_rgba(ITEMS2)
    assert (w, h) == (273, 273), f"Unexpected items-2 size: {w}x{h}"

    blit_items2(buf, w, 54, make_iron_nugget())
    blit_items2(buf, w, 55, make_diamond_nugget())
    blit_items2(buf, w, 56, make_tungsten_nugget())

    # Verify grid lines remain exact #4A4A52.
    for y in range(h):
        for x in range(w):
            if x % 17 == 0 or y % 17 == 0:
                idx = (y * w + x) * 4
                assert tuple(buf[idx : idx + 4]) == GRID, f"Grid broken at ({x},{y})"

    # Verify cutout silhouette on slots 54..56.
    for slot in (54, 55, 56):
        ox, oy = 1 + (slot % 16) * 17, 1 + (slot // 16) * 17
        opaque = clear = False
        for y in range(16):
            for x in range(16):
                a = buf[((oy + y) * w + (ox + x)) * 4 + 3]
                opaque |= a >= 128
                clear |= a == 0
        assert opaque and clear, f"Slot {slot} missing cutout silhouette"

    write_png_rgba(ITEMS2, w, h, buf)
    print("Updated Content/Items/items-2.png slots 54 (Iron), 55 (Diamond), 56 (Tungsten).")


if __name__ == "__main__":
    main()
