"""Generate crisp native 16x16 pixel-art tiles and patch Content/Blocks/terrain.png.

Updates ONLY the explicitly targeted tile IDs:
  - 3: Stone (clean subtle layered rock)
  - 32..38: Wheat stages 0..6 (grounded cleanly at row 15 for exact 1:1 crop UVs)
  - 99: Sugarcane (crisp segmented stalks + pointed leaves)
  - 100..126: Industrial / Electrical machinery, coils, panels, terminals, supports, lamps
  - 131..132: Prickly Pear (bare & fruiting with magenta-pink tuna buds)
  - 135..141: Household Electrical fixtures, outlets, cable, light switch

Exports individual 16x16 PNGs to Content/Artwork/TerrainOverhaul/ and a 4x before/after
contact sheet to Content/Artwork/terrain_overhaul_preview.png.
Hard-asserts pixel-for-pixel equality on every untouched tile in terrain.png.
"""

from __future__ import annotations

import struct
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
ATLAS_PATH = ROOT / "Content" / "Blocks" / "terrain.png"
OUT_DIR = ROOT / "Content" / "Artwork" / "TerrainOverhaul"
PREVIEW_PATH = ROOT / "Content" / "Artwork" / "terrain_overhaul_preview.png"


def read_png_rgba(path: Path) -> tuple[int, int, bytearray]:
    raw = path.read_bytes()
    assert raw[:8] == b"\x89PNG\r\n\x1a\n", f"Not a PNG: {path}"
    pos = 8
    idat = bytearray()
    w = h = 0
    color_type = bit_depth = 0
    while pos < len(raw):
        ln = struct.unpack(">I", raw[pos : pos + 4])[0]
        tag = raw[pos + 4 : pos + 8]
        data = raw[pos + 8 : pos + 8 + ln]
        pos += 12 + ln
        if tag == b"IHDR":
            w, h, bit_depth, color_type = struct.unpack(">IIBB", data[:10])
            assert bit_depth == 8 and color_type == 6, f"Expected 8-bit RGBA PNG: {bit_depth}/{color_type}"
        elif tag == b"IDAT":
            idat.extend(data)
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
    return w, h, out


def write_png_rgba(path: Path, w: int, h: int, rgba: bytes | bytearray) -> None:
    def chunk(tag: bytes, data: bytes) -> bytes:
        crc = zlib.crc32(tag + data) & 0xFFFFFFFF
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", crc)

    raw_rows = bytearray()
    stride = w * 4
    for y in range(h):
        raw_rows.append(0)
        raw_rows.extend(rgba[y * stride : (y + 1) * stride])
    ihdr = struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(bytes(raw_rows), 9)) + chunk(b"IEND", b""))


def from_grid(rows: list[str], pal: dict[str, tuple[int, int, int, int]]) -> bytearray:
    assert len(rows) == 16, f"Expected 16 rows, got {len(rows)}"
    buf = bytearray(16 * 16 * 4)
    for y, row in enumerate(rows):
        assert len(row) == 16, f"Row {y} has length {len(row)}: {row!r}"
        for x, ch in enumerate(row):
            r, g, b, a = pal[ch]
            i = (y * 16 + x) * 4
            buf[i] = r
            buf[i + 1] = g
            buf[i + 2] = b
            buf[i + 3] = a
    return buf


def h_rgba(hex_str: str) -> tuple[int, int, int, int]:
    h = hex_str.lstrip("#")
    if len(h) == 6:
        return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), 255)
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), int(h[6:8], 16))


T = (0, 0, 0, 0)


def make_steel_frame() -> tuple[list[list[str]], dict[str, tuple[int, int, int, int]]]:
    """Reusable riveted dark-steel housing base (16x16 char grid)."""
    pal = {
        "o": h_rgba("#2b3038"),  # outer dark border
        "d": h_rgba("#3e4550"),  # dark bevel / recess
        "m": h_rgba("#58616e"),  # mid steel
        "l": h_rgba("#768190"),  # highlight bevel
        "h": h_rgba("#96a1b0"),  # bright steel / rivet hi
        "r": h_rgba("#252a31"),  # deep recess / shadow
        "v": h_rgba("#48505c"),  # vent mid
        "k": h_rgba("#1e2228"),  # near-black cavity
        "c": h_rgba("#c8743c"),  # copper mid
        "C": h_rgba("#e69a5c"),  # copper hi
        "x": h_rgba("#8a4620"),  # copper dark
        "g": h_rgba("#46e088"),  # emerald LED/CRT bright
        "G": h_rgba("#1c6e44"),  # emerald dark
        "y": h_rgba("#ffae32"),  # amber glow
        "Y": h_rgba("#ffdf78"),  # amber hot
        "w": h_rgba("#f0f4f8"),  # crisp white
        "R": h_rgba("#d93c3c"),  # crimson red
        "E": h_rgba("#922020"),  # dark red
        "B": h_rgba("#3878e0"),  # cobalt blue
        "b": h_rgba("#1e4692"),  # dark blue
        "a": h_rgba("#7ce6ff"),  # cyan glow
        "A": h_rgba("#38a2d0"),  # cyan mid
        "t": h_rgba("#e8d4b8"),  # cream/ivory
        "T": h_rgba("#bfa88c"),  # cream shade
    }
    grid = [list("o" + "l" * 14 + "o")]
    grid.append(list("oh" + "m" * 12 + "do"))
    for _ in range(12):
        grid.append(list("ol" + "m" * 12 + "do"))
    grid.append(list("od" + "d" * 12 + "do"))
    grid.append(list("o" + "o" * 14 + "o"))
    # Corner rivets
    for ry, rx in ((2, 2), (2, 13), (13, 2), (13, 13)):
        grid[ry][rx] = "h"
        grid[ry][rx + (1 if rx == 2 else -1)] = "d"
    return grid, pal


def to_rows(grid: list[list[str]]) -> list[str]:
    return ["".join(r) for r in grid]


def build_tiles() -> dict[int, tuple[str, bytearray]]:
    out: dict[int, tuple[str, bytearray]] = {}

    def put(tid: int, name: str, rows: list[str], pal: dict[str, tuple[int, int, int, int]]):
        buf = from_grid(rows, pal)
        # Validate binary alpha for cutout flora
        if tid in (32, 33, 34, 35, 36, 37, 38, 99, 131, 132):
            for i in range(3, len(buf), 4):
                assert buf[i] in (0, 255), f"Tile {tid} ({name}) has non-binary alpha {buf[i]}"
        else:
            for i in range(3, len(buf), 4):
                assert buf[i] == 255, f"Solid tile {tid} ({name}) has alpha {buf[i]}"
        out[tid] = (name, buf)

    # 3: Stone — clean, subtle layered classic voxel rock (seamless tiling, zero gravel speckle noise)
    stone_pal = {
        "a": h_rgba("#8e9296"),  # sunlit ridge
        "b": h_rgba("#808488"),  # base light-mid
        "c": h_rgba("#767a7e"),  # base mid
        "d": h_rgba("#6c7074"),  # base shaded
        "e": h_rgba("#606468"),  # strata seam / crevice
    }
    put(3, "stone", [
        "bbabbccccbbbbccb",
        "aabbbbbccccccdbb",
        "ccccddeeeecccdcc",
        "cccdcccbbbaabccc",
        "bbbbcccbbbbbbbcc",
        "bccddcccccccddcc",
        "dddeeeeeeddddeec",
        "cccbbbbbccccbbcc",
        "bbaabbbccccaaabb",
        "bbbccccccbbbbbcc",
        "cdddddcccddddeed",
        "eeedddcccccddccc",
        "ccbbbbbaaabbbccc",
        "bbbbccccbbbbbccc",
        "cccddeedccccddcc",
        "ccbbbbbccccbbccb",
    ], stone_pal)

    # 32..38: Wheat stages 0..6 — crisp native 16x16, grounded strictly at row 15
    # Exact heights: 4, 6, 8, 10, 12, 14, 15 (matching Blocks.CropVisualPixels)
    wheat_pal = {
        ".": T,
        "d": h_rgba("#386a24"),  # dark green stem
        "g": h_rgba("#529232"),  # mid green
        "l": h_rgba("#78ba48"),  # bright shoot green
        "y": h_rgba("#b8b842"),  # ripening yellow-green
        "w": h_rgba("#dfb03e"),  # golden wheat mid
        "h": h_rgba("#f5d664"),  # bright wheat tip
        "o": h_rgba("#9c7224"),  # shaded wheat grain
    }
    put(32, "wheat_0", [
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "...l....l...l...",
        "...g..l.g...g...",
        "...g..g.d..lg...",
        "...d..d.d...d...",
    ], wheat_pal)
    put(33, "wheat_1", [
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "...l...l...l....",
        "...g..lg...g.l..",
        "..lg..g...lg.g..",
        "...g..g.l..g.g..",
        "...d..d.g..d.d..",
        "...d..d.d..d.d..",
    ], wheat_pal)
    put(34, "wheat_2", [
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "..l...l....l....",
        "..g..lg...lg.l..",
        "..g..g..l..g.g..",
        ".lg..g..g..g.g..",
        "..g..g..g..g.d..",
        "..d..d.lg..d.d..",
        "..d..d..d..d.d..",
        "..d..d..d..d.d..",
    ], wheat_pal)
    put(35, "wheat_3", [
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "..l...y...l..l..",
        "..g..lg..lg..g..",
        "..g..g...g..lg..",
        ".lg..g.l.g...g..",
        "..g..g.g.g...g..",
        "..g..g.g.g.l.g..",
        "..d..d.g.d.g.d..",
        "..d..d.d.d.d.d..",
        "..d..d.d.d.d.d..",
        "..d..d.d.d.d.d..",
    ], wheat_pal)
    put(36, "wheat_4", [
        "................",
        "................",
        "................",
        "................",
        "..y...y...y..y..",
        "..l..ly..lg..l..",
        "..g..lg..yg..g..",
        "..g..g..l.g.lg..",
        ".lg..g..g.g..g..",
        "..g..g..g.g..g..",
        "..g..g..g.g..g..",
        "..d..g.lg.d.lg..",
        "..d..d..g.d..d..",
        "..d..d..d.d..d..",
        "..d..d..d.d..d..",
        "..d..d..d.d..d..",
    ], wheat_pal)
    put(37, "wheat_5", [
        "................",
        "................",
        "..y...w...y..y..",
        "..yy.wy..yw.wy..",
        "..ly.yw..wy.yl..",
        "..g..yy..yy..g..",
        ".lg..lg..yg..g..",
        "..g..g.y.g..lg..",
        "..g..g.g.g...g..",
        "..g..g.g.g.l.g..",
        "..g..g.g.g.g.g..",
        "..d..d.g.d.g.d..",
        "..d..d.g.d.d.d..",
        "..d..d.d.d.d.d..",
        "..d..d.d.d.d.d..",
        "..d..d.d.d.d.d..",
    ], wheat_pal)
    put(38, "wheat_6", [
        "................",
        ".h..h..h..h..h..",
        ".wh.wh.wh.wh.wh.",
        ".hwwhw.hw.whwwh.",
        ".owhwo.wh.owhwo.",
        ".wwoow.ow.wooww.",
        ".owhwo.wo.owhwo.",
        ".ywwhy.hy.yhwyy.",
        ".oyyhw.wh.whyyo.",
        ".wyoow.ow.wooyw.",
        ".oyoww.wo.wwoyo.",
        ".oyoyo.oo.oyoyo.",
        ".o.oyo.oy.oyo.o.",
        ".o.o.o.oy.o.o.o.",
        ".o.o.o.oo.o.o.o.",
        ".o.o.o.oo.o.o.o.",
    ], wheat_pal)

    # 99: Sugarcane — crisp segmented bamboo/cane stalks with pale nodes & neat pointed leaves
    cane_pal = {
        ".": T,
        "d": h_rgba("#386c22"),  # deep stalk green
        "g": h_rgba("#5da334"),  # main stalk green
        "l": h_rgba("#8cd04e"),  # sunlit stalk edge
        "n": h_rgba("#c8e27c"),  # crisp horizontal joint node
        "s": h_rgba("#46822a"),  # leaf shade
    }
    put(99, "sugarcane", [
        "..lg..l....lg...",
        "..gd.lgl...gd...",
        "..nn.nn..l.nn...",
        ".sgd..g..g.dg.s.",
        "..gd..gs.g..g...",
        "..lg..l..n..lg..",
        "..nn..n.sg..nn..",
        "..gd..g..g..gd..",
        "..lg..gs.g..lg..",
        "..gd..l..n..dg..",
        ".snn..n..g..nns.",
        "..gd..g..gs.gd..",
        "..lg..lg.l..lg..",
        "..gd..g..n..dg..",
        "..nn..n..g..nn..",
        "..gd..gd.g..gd..",
    ], cane_pal)

    # 131: Prickly Pear (bare) — crisp desert sage cactus pads with natural dark-olive borders & tiny spines
    pp_pal = {
        ".": T,
        "o": h_rgba("#2f5624"),  # natural dark olive edge
        "d": h_rgba("#457830"),  # shaded green pad
        "m": h_rgba("#62a040"),  # main sage pad
        "l": h_rgba("#84be56"),  # sunlit pad top
        "s": h_rgba("#dce0be"),  # subtle spine speck
        "f": h_rgba("#d83c82"),  # vibrant tuna fruit mid
        "F": h_rgba("#f472a8"),  # bright pink fruit hi
        "k": h_rgba("#8e2052"),  # fruit shade
    }
    put(131, "prickly_pear", [
        "................",
        "................",
        "......ooo.......",
        ".....olllo......",
        "....olsmmmo..oo.",
        "....ommmmdo.olmo",
        ".oo..ommdo..omsd",
        "olmo..ooo...omdo",
        "omsdo.ooo...ooo.",
        ".omdo.olmo..oo..",
        "..oo.ommdo.olmo.",
        "...o.omsmo.omdo.",
        "....o.omdo.ooo..",
        ".....ooodo.oo...",
        "......omdo......",
        "......oooo......",
    ], pp_pal)

    # 132: Prickly Pear (fruiting) — same crisp pads + crisp magenta-pink tuna fruit buds perched on upper rims
    put(132, "prickly_pear_fruiting", [
        "......FF........",
        "......fk..F.....",
        "......ooo.fk....",
        ".....olllo.o.F..",
        "....olsmmmo.ofk.",
        "....ommmmdo.olmo",
        ".FF..ommdo..omsd",
        "ofk...ooo...omdo",
        "omsdo.ooo...ooo.",
        ".omdo.olmo..oo..",
        "..oo.ommdo.olmo.",
        "...o.omsmo.omdo.",
        "....o.omdo.ooo..",
        ".....ooodo.oo...",
        "......omdo......",
        "......oooo......",
    ], pp_pal)

    # 100: Copper Wire — crisp braided metallic copper conductor with dark border
    copper_pal = {
        "o": h_rgba("#4e2410"),
        "d": h_rgba("#7a3a18"),
        "m": h_rgba("#b85c28"),
        "l": h_rgba("#e08a48"),
        "h": h_rgba("#f6be7c"),
    }
    put(100, "copper_wire", [
        "oooooooooooooooo",
        "dddddddddddddddd",
        "mmllmmllmmllmmll",
        "llhhllhhllhhllhh",
        "mmllmmllmmllmmll",
        "dddddddddddddddd",
        "ooooooooodoooooo",
        "mmllmmllmmllmmll",
        "llhhllhhllhhllhh",
        "mmllmmllmmllmmll",
        "dddddddddddddddd",
        "oodooooooooooooo",
        "mmllmmllmmllmmll",
        "llhhllhhllhhllhh",
        "dddddddddddddddd",
        "oooooooooooooooo",
    ], copper_pal)

    # 101: Solar Panel top — rich deep-cobalt cells with thin crisp 1px metallic grid lines
    solar_pal = {
        "o": h_rgba("#242b34"),
        "s": h_rgba("#768292"),
        "d": h_rgba("#0e2046"),
        "m": h_rgba("#183872"),
        "l": h_rgba("#2856a4"),
        "g": h_rgba("#9eb2c8"),
        "b": h_rgba("#4e84d6"),
    }
    put(101, "solar_panel_top", [
        "osssssssssssssso",
        "sdmmlmlgsmlmlmds",
        "smllbllgsmllbmls",
        "smmmdmmgsmmmdmms",
        "sdmmdmmgsdmmdmds",
        "sggggggggggggggs",
        "sdmmlmlgsmlmlmds",
        "smllbllgsmllbmls",
        "smmmdmmgsmmmdmms",
        "sdmmdmmgsdmmdmds",
        "sggggggggggggggs",
        "sdmmlmlgsmlmlmds",
        "smllbllgsmllbmls",
        "smmmdmmgsmmmdmms",
        "sdddddddgdddddds",
        "osssssssssssssso",
    ], solar_pal)

    # 102: Solar Panel side/bottom — riveted steel frame with crisp cooling vents
    g, pal = make_steel_frame()
    for y in (5, 7, 9, 11):
        for x in range(3, 13):
            g[y][x] = "r"
            g[y - 1][x] = "d"
    put(102, "solar_panel_side", to_rows(g), pal)

    # 103: Coal Generator side — heavy dark-steel casing with 3 recessed horizontal heat-vent louvers
    g, pal = make_steel_frame()
    for y in range(4, 12):
        for x in range(3, 13):
            g[y][x] = "d"
    for y in (5, 7, 9, 11):
        for x in range(4, 12):
            g[y][x] = "k"
            g[y - 1][x] = "l" if y != 5 else "v"
    put(103, "coal_generator_side", to_rows(g), pal)

    # 104: Steel machine/panel top & bottom — clean brushed plate with corner rivets & center seam
    g, pal = make_steel_frame()
    for x in range(3, 13):
        g[7][x] = "d"
        g[8][x] = "l"
    for y in range(3, 13):
        g[y][7] = "d" if y != 8 else "l"
    put(104, "steel_plate_top", to_rows(g), pal)

    # 105: Coal Generator front — pressure gauge above + glowing amber furnace grate below
    g, pal = make_steel_frame()
    # Top gauge ring
    for y in range(3, 7):
        for x in range(6, 10):
            g[y][x] = "k"
    g[4][7] = "w"; g[4][8] = "w"; g[5][7] = "R"; g[5][8] = "w"
    g[3][5] = "c"; g[3][10] = "c"; g[4][5] = "c"; g[4][10] = "c"
    # Bottom firebox with glowing coals & dark steel grate bars
    for y in range(8, 13):
        for x in range(3, 13):
            g[y][x] = "k"
    for y in range(9, 12):
        for x in range(4, 12):
            g[y][x] = "Y" if (y == 10 and x in (6, 7, 8, 9)) else ("y" if y >= 10 else "R")
    for x in (5, 8, 10):
        for y in range(8, 13):
            g[y][x] = "d"
    put(105, "coal_generator_front", to_rows(g), pal)

    # 106: Steel casing side — clean gunmetal bevel & corner bolts
    g, pal = make_steel_frame()
    for y in range(3, 13):
        g[y][3] = "d"; g[y][12] = "l"
    for x in range(3, 13):
        g[3][x] = "d"; g[12][x] = "l"
    put(106, "steel_casing_side", to_rows(g), pal)

    # 107: Access Panel front — dark CRT screen with bright emerald waveform + status LEDs
    g, pal = make_steel_frame()
    for y in range(3, 10):
        for x in range(3, 13):
            g[y][x] = "k"
    for x in range(4, 12):
        g[4][x] = "G"; g[8][x] = "G"
    # Crisp emerald signal bars
    for x, top in ((4, 7), (5, 5), (6, 6), (7, 4), (8, 5), (9, 7), (10, 6), (11, 5)):
        g[top][x] = "g"
        if top + 1 <= 8:
            g[top + 1][x] = "G"
    # Bottom LED row
    g[11][4] = "g"; g[11][5] = "g"; g[11][7] = "y"; g[11][9] = "R"
    g[12][4] = "d"; g[12][7] = "d"; g[12][9] = "d"
    put(107, "access_panel_front", to_rows(g), pal)

    # 108: Output Panel / Moonlight Tower Base front — copper socket ring + amber '+' mark
    g, pal = make_steel_frame()
    for y in range(4, 12):
        for x in range(4, 12):
            g[y][x] = "d"
    for x in range(5, 11):
        g[4][x] = "c"; g[11][x] = "x"
    for y in range(5, 11):
        g[y][4] = "c"; g[y][11] = "x"
    for y in range(6, 10):
        for x in range(6, 10):
            g[y][x] = "k"
    g[5][5] = "C"; g[5][10] = "c"; g[10][5] = "c"; g[10][10] = "x"
    # Crisp amber '+' emblem on top edge
    g[2][7] = "y"; g[2][8] = "y"
    g[7][7] = "Y"; g[7][8] = "Y"; g[8][7] = "y"; g[8][8] = "y"
    g[13][7] = "C"; g[13][8] = "C"
    put(108, "output_panel_front", to_rows(g), pal)

    # 109: Power Switch front (OFF) — heavy toggle lever DOWN + crimson indicator
    g, pal = make_steel_frame()
    for y in range(4, 12):
        for x in range(5, 11):
            g[y][x] = "k"
    # Top red OFF lamp
    g[2][6] = "R"; g[2][7] = "R"; g[2][8] = "R"; g[2][9] = "R"
    g[3][6] = "E"; g[3][7] = "E"; g[3][8] = "E"; g[3][9] = "E"
    # Heavy lever angled down
    for x in range(6, 10):
        g[6][x] = "d"; g[7][x] = "m"
        g[9][x] = "h"; g[10][x] = "R"; g[11][x] = "E"
    put(109, "power_switch_off", to_rows(g), pal)

    # 110: Power Switch front (ON) — heavy toggle lever UP + emerald indicator
    g, pal = make_steel_frame()
    for y in range(4, 12):
        for x in range(5, 11):
            g[y][x] = "k"
    # Top emerald ON lamp
    g[2][6] = "g"; g[2][7] = "g"; g[2][8] = "g"; g[2][9] = "g"
    g[3][6] = "G"; g[3][7] = "G"; g[3][8] = "G"; g[3][9] = "G"
    # Heavy lever angled up
    for x in range(6, 10):
        g[4][x] = "g"; g[5][x] = "h"; g[6][x] = "l"
        g[8][x] = "m"; g[9][x] = "d"
    put(110, "power_switch_on", to_rows(g), pal)

    # 111: Gate back — recessed copper return socket with cyan/blue '-' badge
    g, pal = make_steel_frame()
    for y in range(4, 12):
        for x in range(4, 12):
            g[y][x] = "d"
    for x in range(5, 11):
        g[4][x] = "B"; g[11][x] = "b"
    for y in range(5, 11):
        g[y][4] = "B"; g[y][11] = "b"
    for y in range(6, 10):
        for x in range(6, 10):
            g[y][x] = "k"
    for x in range(6, 10):
        g[7][x] = "a"; g[8][x] = "A"
    g[2][7] = "B"; g[2][8] = "B"
    put(111, "gate_back", to_rows(g), pal)

    # 112: Electric Furnace front — glowing orange heating coils behind dark grate + amber LED
    g, pal = make_steel_frame()
    g[2][6] = "y"; g[2][7] = "Y"; g[2][9] = "g"
    for y in range(4, 12):
        for x in range(3, 13):
            g[y][x] = "k"
    for y in (5, 7, 9):
        for x in range(4, 12):
            g[y][x] = "Y" if x in (5, 6, 9, 10) else "y"
            g[y + 1][x] = "R"
    for x in (7, 8):
        for y in range(4, 12):
            g[y][x] = "d"
    put(112, "electric_furnace_front", to_rows(g), pal)

    # 113: Electric Glass Kiln front — warm golden refractory window + temp gauge
    g, pal = make_steel_frame()
    # Top dial bar
    for x in range(4, 12):
        g[2][x] = "k"
    g[2][4] = "g"; g[2][5] = "g"; g[2][6] = "y"; g[2][7] = "y"; g[2][8] = "R"
    for y in range(4, 12):
        for x in range(3, 13):
            g[y][x] = "c" if (y in (4, 11) or x in (3, 12)) else "k"
    for y in range(5, 11):
        for x in range(4, 12):
            g[y][x] = "Y" if (6 <= y <= 9 and 6 <= x <= 9) else ("y" if (5 <= y <= 10 and 5 <= x <= 10) else "R")
    g[5][4] = "x"; g[10][11] = "x"
    put(113, "electric_glass_kiln_front", to_rows(g), pal)

    # 114: Electric Cooker front — clean brushed cream/ivory oven door + dark window + 3 knobs
    g, pal = make_steel_frame()
    for y in range(2, 14):
        for x in range(2, 14):
            g[y][x] = "t"
    for x in range(2, 14):
        g[2][x] = "w"; g[13][x] = "T"; g[5][x] = "d"
    # 3 crisp control knobs
    for kx in (4, 7, 10):
        g[3][kx] = "o"; g[3][kx + 1] = "d"
        g[4][kx] = "d"; g[4][kx + 1] = "o"
    # Oven handle & dark viewing glass
    for x in range(4, 12):
        g[6][x] = "h"
    for y in range(7, 12):
        for x in range(4, 12):
            g[y][x] = "k"
    g[8][5] = "d"; g[8][6] = "m"
    g[10][6] = "y"; g[10][7] = "y"; g[10][8] = "y"; g[10][9] = "y"
    put(114, "electric_cooker_front", to_rows(g), pal)

    # 115: Electric machine side — riveted steel with crisp horizontal louvers
    g, pal = make_steel_frame()
    for y in (4, 6, 8, 10, 12):
        for x in range(3, 13):
            g[y][x] = "k"
            g[y - 1][x] = "l"
    put(115, "electric_machine_side", to_rows(g), pal)

    # 116: Electric machine top/bottom — crisp brushed plate with dark bezel & copper vent strip
    g, pal = make_steel_frame()
    for y in range(4, 12):
        for x in range(4, 12):
            g[y][x] = "v"
    for x in range(4, 12):
        g[4][x] = "d"; g[11][x] = "h"
    for x in range(5, 11):
        g[7][x] = "c"; g[8][x] = "C"
    put(116, "electric_machine_top", to_rows(g), pal)

    # 117: Water Wheel Axle — warm oak timber hub with dark-iron bolted flange ring & bore
    axle_pal = {
        "o": h_rgba("#2f2318"),
        "w": h_rgba("#7c5634"),
        "W": h_rgba("#9c7046"),
        "d": h_rgba("#5a3b20"),
        "i": h_rgba("#3e4550"),
        "I": h_rgba("#6e7886"),
        "k": h_rgba("#1e2024"),
    }
    put(117, "water_wheel_axle", [
        "ooWWWWwwwwWWWWoo",
        "oWWwwwddddwwwWWo",
        "oWwwwddddddwwwWo",
        "oWwwiiiiiiiiwwWo",
        "owwiIIIIIIIIiwwo",
        "owwiIwwddwwIiwwo",
        "odwiIwkookwIiwdo",
        "odwiIwkkkkwIiwdo",
        "odwiIwkkkkwIiwdo",
        "odwiIwkookwIiwdo",
        "owwiIwwddwwIiwwo",
        "owwiIIIIIIIIiwwo",
        "oWwwiiiiiiiiwwWo",
        "oWwwwddddddwwwWo",
        "oWWwwwddddwwwWWo",
        "ooddddWWWWddddoo",
    ], axle_pal)

    # 118: Historical battery artwork (retained cleanly)
    g, pal = make_steel_frame()
    for y in range(3, 13):
        for x in range(3, 13):
            g[y][x] = "r"
    for x in (5, 10):
        g[3][x] = "C"; g[4][x] = "c"
    for x in range(5, 11):
        g[7][x] = "g"; g[8][x] = "G"; g[10][x] = "y"
    put(118, "historical_battery", to_rows(g), pal)

    # 119: Steel Support — high-contrast riveted X-brace structural steel plate
    g, pal = make_steel_frame()
    for i in range(2, 14):
        g[i][i] = "h"
        if i + 1 < 14:
            g[i][i + 1] = "d"
        g[i][15 - i] = "h"
        if 14 - i >= 2:
            g[i][14 - i] = "d"
    put(119, "steel_support", to_rows(g), pal)

    # 120: Tower Arc Lamp — dark steel end caps framing crisp icy-white/cyan glowing arc globe
    g, pal = make_steel_frame()
    for y in range(3, 13):
        for x in range(2, 14):
            g[y][x] = "A"
    for y in range(4, 12):
        for x in range(3, 13):
            g[y][x] = "a"
    for y in range(5, 11):
        for x in range(5, 11):
            g[y][x] = "w"
    # Crisp central arc electrodes
    for y in (3, 4, 5, 10, 11, 12):
        g[y][7] = "d"; g[y][8] = "o"
    # Thin dark cage ribs
    for y in range(3, 13):
        g[y][2] = "o"; g[y][13] = "o"
    put(120, "tower_arc_lamp", to_rows(g), pal)

    # 121: Electrical Battery plain case — sleek charcoal-steel double-bevel casing
    g, pal = make_steel_frame()
    for y in range(3, 13):
        for x in range(3, 13):
            g[y][x] = "d"
    for x in range(4, 12):
        g[4][x] = "m"; g[11][x] = "r"
    for y in range(4, 12):
        g[y][4] = "m"; g[y][11] = "r"
    # Subtle side charge ribbing
    for y in (6, 8, 10):
        for x in range(5, 11):
            g[y][x] = "v"
    put(121, "battery_case", to_rows(g), pal)

    # 122: Electrical Battery positive terminal — bold crimson ring + crisp white '+' post
    g, pal = make_steel_frame()
    for y in range(3, 13):
        for x in range(3, 13):
            g[y][x] = "d"
    for y in range(4, 12):
        for x in range(4, 12):
            dist = abs(x - 7.5) + abs(y - 7.5)
            if dist <= 4.5:
                g[y][x] = "R" if dist >= 2.5 else "E"
    for x in range(6, 10):
        g[7][x] = "w"; g[8][x] = "w"
    for y in range(6, 10):
        g[y][7] = "w"; g[y][8] = "w"
    put(122, "battery_positive", to_rows(g), pal)

    # 123: Electrical Battery negative terminal — bold cobalt ring + crisp white '-' post
    g, pal = make_steel_frame()
    for y in range(3, 13):
        for x in range(3, 13):
            g[y][x] = "d"
    for y in range(4, 12):
        for x in range(4, 12):
            dist = abs(x - 7.5) + abs(y - 7.5)
            if dist <= 4.5:
                g[y][x] = "B" if dist >= 2.5 else "b"
    for x in range(6, 10):
        g[7][x] = "w"; g[8][x] = "w"
    put(123, "battery_negative", to_rows(g), pal)

    # 124: Battery Output Panel utility socket top — recessed copper/amber socket ring on steel
    g, pal = make_steel_frame()
    for y in range(4, 12):
        for x in range(4, 12):
            dist = abs(x - 7.5) + abs(y - 7.5)
            if dist <= 5.0 and dist >= 2.5:
                g[y][x] = "C" if (x + y < 15) else "c"
            elif dist < 2.5:
                g[y][x] = "k"
    g[7][7] = "y"; g[7][8] = "y"; g[8][7] = "y"; g[8][8] = "y"
    put(124, "battery_panel_utility", to_rows(g), pal)

    # 125: Battery Output Panel positive terminal — red '+' port on brushed steel
    g, pal = make_steel_frame()
    for y in range(4, 12):
        for x in range(4, 12):
            g[y][x] = "R" if (y in (4, 11) or x in (4, 11)) else "E"
    for y in range(5, 11):
        for x in range(5, 11):
            g[y][x] = "k"
    for x in range(6, 10):
        g[7][x] = "w"; g[8][x] = "w"
    for y in range(6, 10):
        g[y][7] = "w"; g[y][8] = "w"
    put(125, "battery_panel_positive", to_rows(g), pal)

    # 126: Battery Output Panel negative terminal — blue '-' port on brushed steel
    g, pal = make_steel_frame()
    for y in range(4, 12):
        for x in range(4, 12):
            g[y][x] = "B" if (y in (4, 11) or x in (4, 11)) else "b"
    for y in range(5, 11):
        for x in range(5, 11):
            g[y][x] = "k"
    for x in range(6, 10):
        g[7][x] = "w"; g[8][x] = "w"
    put(126, "battery_panel_negative", to_rows(g), pal)

    # 135: Incandescent Bulb — warm frosted ivory-white glass with subtle golden filament glow
    bulb_pal = {
        "a": h_rgba("#ffffff"),
        "b": h_rgba("#fff6dc"),
        "c": h_rgba("#fce8b0"),
        "d": h_rgba("#ecd088"),
        "e": h_rgba("#d8b86a"),
    }
    put(135, "incandescent_bulb", [
        "edddddccccddddde",
        "dccccbbbbbbccccd",
        "dccbbbbaabbbbccd",
        "dcbbbaaaaaabbbcd",
        "cbbbaaaaaaaaabbc",
        "cbbbaaaaaaaaabbc",
        "cbbaaaaaaaaaabbc",
        "cbbaaaaaaaaaabbc",
        "cbbaaaaaaaaaabbc",
        "cbbbaaaaaaaaabbc",
        "dcbbbaaaaaabbbcd",
        "dccbbbbaabbbbccd",
        "dccccbbbbbbccccd",
        "edcccbbbbbbcccde",
        "eeddddccccddddee",
        "eeeeddddddddeeee",
    ], bulb_pal)

    # 136: Wall Lamp — crisp warm amber sconce glass with subtle vertical flutes & brass trim
    wlamp_pal = {
        "o": h_rgba("#6e481e"),
        "b": h_rgba("#b88438"),
        "d": h_rgba("#d89428"),
        "m": h_rgba("#f4ba44"),
        "l": h_rgba("#ffe082"),
        "w": h_rgba("#fff6cc"),
    }
    put(136, "wall_lamp", [
        "obbbbbbbbbbbbbbo",
        "bmmllmmllmmllmmb",
        "bmlwwllwwllwwlmb",
        "bmlwwllwwllwwlmb",
        "bmlwwllwwllwwlmb",
        "bmlwwllwwllwwlmb",
        "bmlwwllwwllwwlmb",
        "bmlwwllwwllwwlmb",
        "bmlwwllwwllwwlmb",
        "bmlwwllwwllwwlmb",
        "bmmllmmllmmllmmb",
        "bmmllmmllmmllmmb",
        "bdmmmmmmmmmmmmdd",
        "bddddddddddddddb",
        "obbbbbbbbbbbbbbo",
        "oooooooooooooooo",
    ], wlamp_pal)

    # 137: Ceiling Lamp — crisp cool-white frosted panel diffuser in clean silver trim
    clamp_pal = {
        "o": h_rgba("#525c68"),
        "s": h_rgba("#9aa4b2"),
        "e": h_rgba("#d8e2ee"),
        "l": h_rgba("#eef4fc"),
        "w": h_rgba("#ffffff"),
    }
    put(137, "ceiling_lamp", [
        "osssssssssssssso",
        "seeeeeeeeeeeeees",
        "selllllllllllles",
        "selwwwwwwwwwwles",
        "selwwwwwwwwwwles",
        "selwwwwwwwwwwles",
        "selwwwwwwwwwwles",
        "selwwwwwwwwwwles",
        "selwwwwwwwwwwles",
        "selwwwwwwwwwwles",
        "selwwwwwwwwwwles",
        "selwwwwwwwwwwles",
        "selllllllllllles",
        "seeeeeeeeeeeeees",
        "osssssssssssssso",
        "oooooooooooooooo",
    ], clamp_pal)

    # 138: Electric Lantern — warm glowing golden glass framed by crisp dark-iron cage bars
    lan_pal = {
        "o": h_rgba("#282c32"),
        "m": h_rgba("#48505a"),
        "d": h_rgba("#d08420"),
        "y": h_rgba("#f6be3c"),
        "l": h_rgba("#ffe47c"),
        "w": h_rgba("#fff8cc"),
    }
    put(138, "electric_lantern", [
        "oooooooooooooomo",
        "ommmmmmmmmmmmmmo",
        "ooyyllwwwwllyyoo",
        "ooyyllwwwwllyyoo",
        "ooyyllwwwwllyyoo",
        "ooyyllwwwwllyyoo",
        "oodyllwwwwllydoo",
        "ommmmmmmmmmmmmmo",
        "oodyllwwwwllydoo",
        "ooyyllwwwwllyyoo",
        "ooyyllwwwwllyyoo",
        "ooyyllwwwwllyyoo",
        "ooddyyllllyyddoo",
        "oodddyyyyyydddoo",
        "ommmmmmmmmmmmmmo",
        "oooooooooooooooo",
    ], lan_pal)

    # 139: Electrical Outlet — crisp cream faceplate with sharp dual-prong + ground slots & screws
    out_pal = {
        "o": h_rgba("#7a6e60"),
        "d": h_rgba("#bfb2a0"),
        "m": h_rgba("#e2d8c8"),
        "l": h_rgba("#f4eee4"),
        "k": h_rgba("#222024"),
        "s": h_rgba("#8c8e94"),
    }
    put(139, "electrical_outlet", [
        "ollllllllllllllo",
        "olmmmmmmmmmmmmmo",
        "olmmmmddddmmmmmo",
        "olmmddmmmmddmmmo",
        "olmmmkmmmmkmmmmo",
        "olmmmkmmmmkmmmmo",
        "olmmmmmmmmmmmmmo",
        "olmmmmmkkmmmmmmo",
        "olmmmmssmmmmmmmo",
        "olmmmmmmmmmmmmmo",
        "olmmddmmmmddmmmo",
        "olmmmkmmmmkmmmmo",
        "olmmmkmmmmkmmmmo",
        "olmmmmmkkmmmmmmo",
        "oddddddddddddddo",
        "oooooooooooooooo",
    ], out_pal)

    # 140: Household Cable — crisp dark insulated rubber jacket with subtle sheen & ribbing
    cab_pal = {
        "o": h_rgba("#181b20"),
        "d": h_rgba("#242932"),
        "m": h_rgba("#343c48"),
        "l": h_rgba("#4c5666"),
    }
    put(140, "household_cable", [
        "oooooooooooooooo",
        "dddddddddddddddd",
        "mmmmmmmmmmmmmmmm",
        "llllllllllllllll",
        "mmmmmmmmmmmmmmmm",
        "dddddddddddddddd",
        "ooddddddddddddoo",
        "dddddddddddddddd",
        "mmmmmmmmmmmmmmmm",
        "llllllllllllllll",
        "mmmmmmmmmmmmmmmm",
        "dddddddddddddddd",
        "ooddddddddddddoo",
        "dddddddddddddddd",
        "oooooooooooooooo",
        "oooooooooooooooo",
    ], cab_pal)

    # 141: Light Switch — crisp cream wall plate with centered dark toggle rocker & screws
    sw_pal = {
        "o": h_rgba("#7a6e60"),
        "d": h_rgba("#bfb2a0"),
        "m": h_rgba("#e2d8c8"),
        "l": h_rgba("#f4eee4"),
        "k": h_rgba("#262a30"),
        "g": h_rgba("#4e5662"),
        "h": h_rgba("#7e8896"),
        "s": h_rgba("#8c8e94"),
    }
    put(141, "light_switch", [
        "ollllllllllllllo",
        "olmmmmssmmmmmmmo",
        "olmmmmmmmmmmmmmo",
        "olmmmmkkkkmmmmmo",
        "olmmmkhhhhkmmmmo",
        "olmmmkhhhhkmmmmo",
        "olmmmkggggkmmmmo",
        "olmmmkggggkmmmmo",
        "olmmmkkkkkkmmmmo",
        "olmmmkggggkmmmmo",
        "olmmmkkkkkkmmmmo",
        "olmmmmmmmmmmmmmo",
        "olmmmmmmmmmmmmmo",
        "olmmmmssmmmmmmmo",
        "oddddddddddddddo",
        "oooooooooooooooo",
    ], sw_pal)

    return out


def save_preview(tiles: dict[int, tuple[str, bytearray]], before_atlas: bytearray, after_atlas: bytearray, atlas_w: int) -> None:
    ordered = sorted(tiles.keys())
    scale = 4
    tile_px = 16 * scale
    pair_w = tile_px * 2 + 4
    pad = 8
    cols = 6
    rows = (len(ordered) + cols - 1) // cols
    tw = cols * pair_w + (cols + 1) * pad
    th = rows * tile_px + (rows + 1) * pad
    canvas = bytearray(bytes((32, 36, 44, 255)) * (tw * th))

    def blit_scaled(src: bytearray, src_w: int, sx0: int, sy0: int, dx0: int, dy0: int):
        for py in range(tile_px):
            sy = sy0 + py // scale
            for px in range(tile_px):
                sx = sx0 + px // scale
                si = (sy * src_w + sx) * 4
                r, g, b, a = src[si], src[si + 1], src[si + 2], src[si + 3]
                di = ((dy0 + py) * tw + (dx0 + px)) * 4
                if a == 0:
                    bg = (58, 64, 74) if ((px // 8 + py // 8) & 1) == 0 else (46, 52, 62)
                    canvas[di] = bg[0]; canvas[di + 1] = bg[1]; canvas[di + 2] = bg[2]; canvas[di + 3] = 255
                else:
                    canvas[di] = r; canvas[di + 1] = g; canvas[di + 2] = b; canvas[di + 3] = 255

    for idx, tid in enumerate(ordered):
        tx = (tid % 16) * 16
        ty = (tid // 16) * 16
        cx = pad + (idx % cols) * (pair_w + pad)
        cy = pad + (idx // cols) * (tile_px + pad)
        blit_scaled(before_atlas, atlas_w, tx, ty, cx, cy)
        blit_scaled(after_atlas, atlas_w, tx, ty, cx + tile_px + 4, cy)

    write_png_rgba(PREVIEW_PATH, tw, th, canvas)
    print(f"Wrote {PREVIEW_PATH.name} ({tw}x{th}, {len(ordered)} before/after pairs)")


def main() -> None:
    atlas_w, atlas_h, before = read_png_rgba(ATLAS_PATH)
    assert atlas_w == 256 and atlas_h == 256, f"Expected 256x256 terrain atlas, got {atlas_w}x{atlas_h}"
    after = bytearray(before)
    tiles = build_tiles()
    OUT_DIR.mkdir(parents=True, exist_ok=True)

    touched: set[int] = set()
    for tid, (name, buf) in sorted(tiles.items()):
        touched.add(tid)
        write_png_rgba(OUT_DIR / f"tile_{tid:03d}_{name}.png", 16, 16, buf)
        tx = (tid % 16) * 16
        ty = (tid // 16) * 16
        for ly in range(16):
            for lx in range(16):
                si = (ly * 16 + lx) * 4
                di = ((ty + ly) * atlas_w + (tx + lx)) * 4
                after[di : di + 4] = buf[si : si + 4]

    # Hard-assert ZERO modified pixels on every untouched tile.
    for tid in range((atlas_w // 16) * (atlas_h // 16)):
        if tid in touched:
            continue
        tx = (tid % 16) * 16
        ty = (tid // 16) * 16
        for ly in range(16):
            row_start = ((ty + ly) * atlas_w + tx) * 4
            assert before[row_start : row_start + 64] == after[row_start : row_start + 64], (
                f"Untouched tile {tid} was modified!"
            )

    write_png_rgba(ATLAS_PATH, atlas_w, atlas_h, after)
    save_preview(tiles, before, after, atlas_w)
    print(f"Updated {len(tiles)} tiles in {ATLAS_PATH.name}; verified all other tiles byte-for-byte identical.")


if __name__ == "__main__":
    main()
