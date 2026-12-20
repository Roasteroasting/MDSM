"""Generate a unified, crisp native 16x16 pixel-art pass for Content/Blocks/terrain.png.

Preserves untouched tiles byte-for-byte:
  - 3: Stone (also used verbatim as the base layer for ores 19, 20, 21, 87)
  - 15: White Wool, 18: Glass
  - 32..38: Wheat stages 0..6
  - 99: Sugarcane
  - 100..126: Industrial / Electrical blocks
  - 127: Concrete, 128: Smooth Stone
  - 131..132: Prickly Pear (bare & fruiting)
  - 135..141: Household Electrical blocks
  - 147: Ice, 148: Cherry Leaves
  - 149..255: Vacant / transparent

Exports individual PNGs, a sprite sheet + JSON manifest for Tools/ImportAtlasTiles.ps1
into Content/Artwork/UnifiedTerrain/, and a 4x before/after contact sheet at
Content/Artwork/unified_terrain_preview.png.
"""

from __future__ import annotations

import json
import struct
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
ATLAS_PATH = ROOT / "Content" / "Blocks" / "terrain.png"
OUT_DIR = ROOT / "Content" / "Artwork" / "UnifiedTerrain"
SHEET_PATH = OUT_DIR / "unified_terrain_sheet.png"
MANIFEST_PATH = OUT_DIR / "manifest.json"
PREVIEW_PATH = ROOT / "Content" / "Artwork" / "unified_terrain_preview.png"

T = (0, 0, 0, 0)

PRESERVED = (
    {3, 15, 18, 99, 127, 128, 131, 132, 147, 148}
    | set(range(32, 39))
    | set(range(100, 127))
    | set(range(135, 142))
    | set(range(149, 256))
)

CUTOUT_TILES = (
    {6, 12, 13, 14, 28, 42, 43, 51, 52, 62, 80, 85, 86, 96, 97, 98, 129, 130}
    | set(range(63, 77))
)

CARROT_HEIGHTS = {63: 4, 64: 6, 65: 7, 66: 9, 67: 10, 68: 12, 69: 14}
POTATO_HEIGHTS = {70: 3, 71: 7, 72: 8, 73: 9, 74: 11, 75: 12, 76: 14}


def read_png_rgba(path: Path) -> tuple[int, int, bytearray]:
    raw = path.read_bytes()
    assert raw[:8] == b"\x89PNG\r\n\x1a\n", f"Not a PNG: {path}"
    pos = 8
    idat = bytearray()
    w = h = color_type = bit_depth = 0
    while pos < len(raw):
        ln = struct.unpack(">I", raw[pos : pos + 4])[0]
        tag = raw[pos + 4 : pos + 8]
        data = raw[pos + 8 : pos + 8 + ln]
        pos += 12 + ln
        if tag == b"IHDR":
            w, h, bit_depth, color_type = struct.unpack(">IIBB", data[:10])
            assert bit_depth == 8 and color_type == 6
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
    path.write_bytes(
        b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", ihdr)
        + chunk(b"IDAT", zlib.compress(bytes(raw_rows), 9))
        + chunk(b"IEND", b"")
    )


def hx(s: str) -> tuple[int, int, int, int]:
    h = s.lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), 255)


def extract_tile(atlas: bytearray, atlas_w: int, tid: int) -> bytearray:
    tx = (tid % 16) * 16
    ty = (tid // 16) * 16
    buf = bytearray(16 * 16 * 4)
    for y in range(16):
        si = ((ty + y) * atlas_w + tx) * 4
        di = y * 64
        buf[di : di + 64] = atlas[si : si + 64]
    return buf


def from_grid(rows: list[str], pal: dict[str, tuple[int, int, int, int]]) -> bytearray:
    assert len(rows) == 16, f"Expected 16 rows, got {len(rows)}"
    buf = bytearray(16 * 16 * 4)
    for y, row in enumerate(rows):
        assert len(row) == 16, f"Row {y} len {len(row)}: {row!r}"
        for x, ch in enumerate(row):
            rgba = pal[ch]
            i = (y * 16 + x) * 4
            buf[i : i + 4] = bytes(rgba)
    return buf


def overlay_grid(base: bytearray, rows: list[str], pal: dict[str, tuple[int, int, int, int]]) -> bytearray:
    buf = bytearray(base)
    assert len(rows) == 16
    for y, row in enumerate(rows):
        assert len(row) == 16, f"Row {y} len {len(row)}: {row!r}"
        for x, ch in enumerate(row):
            if ch == ".":
                continue
            i = (y * 16 + x) * 4
            buf[i : i + 4] = bytes(pal[ch])
    return buf


def build_tiles(stone_base: bytearray) -> dict[int, tuple[str, bytearray]]:
    out: dict[int, tuple[str, bytearray]] = {}

    def put(tid: int, name: str, buf: bytearray) -> None:
        assert tid not in PRESERVED, f"Attempted to overwrite preserved tile {tid}"
        if tid in CUTOUT_TILES:
            for i in range(3, len(buf), 4):
                assert buf[i] in (0, 255), f"Tile {tid} ({name}) non-binary alpha {buf[i]}"
        else:
            for i in range(3, len(buf), 4):
                assert buf[i] == 255, f"Solid tile {tid} ({name}) alpha {buf[i]}"
        # Ensure pure green dominance on SeasonalArtwork tiles 0, 1, 6, 12, 51, 52
        out[tid] = (name, buf)

    # ── Shared cohesive palettes ──
    grass_pal = {
        ".": T,
        "H": hx("#84BD52"),  # sunlit tuft tip (G > R, G > B)
        "l": hx("#6EA63E"),  # light grass
        "m": hx("#598F30"),  # mid grass
        "d": hx("#457524"),  # shaded grass
        "s": hx("#335B1A"),  # deep grass shadow
    }
    dirt_pal = {
        "a": hx("#9E6F48"),  # warm lit clod
        "b": hx("#8A5D3B"),  # mid-light dirt
        "c": hx("#784F32"),  # base dirt
        "d": hx("#644028"),  # shaded dirt
        "e": hx("#4E301D"),  # crevice / root shadow
        "p": hx("#877D74"),  # tiny pebble highlight
        "q": hx("#6B625B"),  # tiny pebble mid
    }
    plank_pal = {
        "h": hx("#D6AE74"),  # sunlit plank edge
        "l": hx("#C09257"),  # light oak
        "m": hx("#A97A43"),  # mid oak
        "d": hx("#8E6232"),  # grain shade
        "s": hx("#6E4923"),  # seam / bevel shadow
        "k": hx("#513418"),  # dark seam line
    }
    log_pal = {
        "h": hx("#7F6040"),
        "l": hx("#6D5034"),
        "m": hx("#5B4128"),
        "d": hx("#48321E"),
        "s": hx("#362415"),
        "p": hx("#DFC496"),  # pith light
        "r": hx("#C6A472"),  # ring light
        "t": hx("#A88352"),  # ring dark
        "u": hx("#8C673B"),  # heartwood
    }
    cobble_pal = {
        "h": hx("#9EA3A8"),
        "l": hx("#8B9095"),
        "m": hx("#797E83"),
        "d": hx("#666B70"),
        "s": hx("#50555B"),
        "k": hx("#3E4348"),
    }
    sand_pal = {
        "h": hx("#EFE0AE"),
        "l": hx("#E5D29A"),
        "m": hx("#D8C184"),
        "d": hx("#C7AE6E"),
        "s": hx("#B2985A"),
    }
    gravel_pal = {
        "h": hx("#A8A29C"),
        "l": hx("#948E88"),
        "m": hx("#7F7974"),
        "d": hx("#6B6561"),
        "s": hx("#56514E"),
        "w": hx("#BDB6AF"),
    }
    snow_pal = {
        "w": hx("#F7FBFF"),  # maxC=1.0, diff=0.03 (triggers SnowSparkle)
        "l": hx("#EBF3FA"),  # maxC=0.98, diff=0.06
        "m": hx("#DCE8F3"),  # maxC=0.95, diff=0.09
        "d": hx("#CEDDEA"),  # maxC=0.92, diff=0.11
    }
    stone_m_pal = {  # furnace / smoker / blast furnace neutral steel-stone
        "h": hx("#B2B7BC"),
        "l": hx("#959BA1"),
        "m": hx("#7D8389"),
        "d": hx("#63686E"),
        "s": hx("#4A4F55"),
        "k": hx("#2A2D32"),
        "r": hx("#1A1C20"),
        "o": hx("#FF8C28"),
        "y": hx("#FFD45A"),
        "c": hx("#5A3E2A"),
        "w": hx("#D8DDE2"),
        "I": hx("#3F444C"),
    }
    brick_pal = {
        "h": hx("#BA614B"),
        "l": hx("#A54E3A"),
        "m": hx("#914130"),
        "d": hx("#743225"),
        "s": hx("#58251B"),
        "g": hx("#BDB4A8"),  # mortar light
        "G": hx("#A39A8E"),  # mortar shade
    }
    metal_pal = {
        "k": hx("#23272E"),
        "s": hx("#3B414A"),
        "d": hx("#565E6A"),
        "m": hx("#7B8492"),
        "l": hx("#A6B0BD"),
        "h": hx("#CFD7E0"),
        "w": hx("#EEF2F6"),
    }
    flora_pal = {
        ".": T,
        # Stems & foliage
        "G": hx("#5EA638"),
        "g": hx("#48882B"),
        "d": hx("#34661E"),
        "l": hx("#7EC450"),
        "t": hx("#6C4C2E"),
        "T": hx("#87633E"),
        "k": hx("#4D341E"),
        # Petals
        "R": hx("#E63E3E"), "r": hx("#B82528"), "c": hx("#FF8070"),
        "Y": hx("#F7D438"), "y": hx("#D49B1E"), "w": hx("#FFF4B8"),
        "W": hx("#F4F7FA"), "q": hx("#C9D2DC"),
        "P": hx("#F48DB6"), "p": hx("#C85584"), "L": hx("#FFBED8"),
        "V": hx("#8C62DE"), "v": hx("#5D38A6"), "u": hx("#BCA0F5"),
        "B": hx("#5888E8"), "b": hx("#3259B4"), "a": hx("#9EC0FF"),
        "O": hx("#F28828"), "o": hx("#BD5814"), "e": hx("#FFC062"),
        # Orange carrot root
        "C": hx("#F07C22"), "K": hx("#C25410"), "H": hx("#FFAB52"),
        # Potato tuber
        "M": hx("#C89B58"), "m": hx("#9E7438"), "n": hx("#E2BA78"),
        # Desert plants
        "S": hx("#A8B88C"), "s": hx("#84966C"), "z": hx("#637250"),
        "x": hx("#D49A60"), "X": hx("#9A6A3E"), "Z": hx("#6D4828"),
    }

    # ── 0: Grass Top (seamless, G > R & G > B everywhere) ──
    put(0, "grass_top", from_grid([
        "mlHlmmldmmlHmlmm",
        "lmllmlmmdmmllHlm",
        "dmmlHlmmdllmmmld",
        "mdmmllmlmmlHllmm",
        "llmmmlHllmdmmmlm",
        "lHldmmllmmmdmlHl",
        "mmllmdmmdllmmllm",
        "dmHllmmlmlHllmdm",
        "mlmdllmmllmdmmlm",
        "llmmHlmdmllmmHll",
        "mldmmlmlHlmldmmm",
        "lmlHllmdmmlmllmm",
        "mdmmlmllmmHlmdml",
        "llmdmHlmldmlmmlm",
        "mllmmllmdmmlHllm",
        "dmlHlmmdllmmllmd",
    ], grass_pal))

    # ── 2: Dirt (seamless, shared by Grass bottom & Farmland sides) ──
    dirt_rows = [
        "bbabccbbcdbbcbab",
        "bcpqbcabccbcbabc",
        "ccdcbcbbcdbbdcde",
        "abccbbdccebbcbab",
        "bbccabccbbabcccd",
        "cdbbcbabccdbcpqb",
        "debbdcdbbcbbcdcc",
        "ccabccbdbcabbbcd",
        "bbcdbbabccbcbabb",
        "cbabcccpqccdcbdc",
        "bcbbcbacdebbcbbd",
        "cdccdbabbbcdabcc",
        "bbabccbbcdbccbcb",
        "abccdcbbabccbbcd",
        "cbabcbdcbbcpqcdc",
        "bcdbbacdebcbbcab",
    ]
    dirt_buf = from_grid(dirt_rows, dirt_pal)
    put(2, "dirt", dirt_buf)

    # ── 1: Grass Side (overlaid directly on Dirt 2) ──
    grass_side_overlay = [
        "lHlmlHllmlHlmmll",
        "mmllHmmllHmmllHm",
        "mlmlmllmmmlmlmlm",
        "dmdsmlHmdmsdmlmd",
        ".d.dsdmd.sd.ds.d",
        "....s..s.....s..",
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
    ]
    put(1, "grass_side", overlay_grid(dirt_buf, grass_side_overlay, grass_pal))

    # ── 84: Snowy Grass Side (overlaid directly on Dirt 2, matching Snow 61) ──
    snow_side_pal = {
        "w": snow_pal["w"], "l": snow_pal["l"], "m": snow_pal["m"], "d": snow_pal["d"],
        "s": hx("#A6B8CC"),
    }
    snow_side_overlay = [
        "wwwlwwwwlwwwlwww",
        "lwwwwlwwwwlwwwwl",
        "mmllwmllwwmlmmlw",
        "dmdmmwldmdmwldmd",
        ".s.d.ms..s.d..s.",
        ".....s..........",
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
    ]
    put(84, "snowy_grass_side", overlay_grid(dirt_buf, snow_side_overlay, snow_side_pal))

    # ── 4: Wood Log Side (vertical bark grooves, seamless) ──
    put(4, "wood_log_side", from_grid([
        "lmdslmhlmdslmdsm",
        "mmdsmhllmmslmdsm",
        "mmdslmlmmdslmhdm",
        "lmdslmmdmdsllmdm",
        "mhdsllmdmdslmmdm",
        "lmmslmmdmdslmhdm",
        "lmdsmhmdmhsllmdm",
        "mmdslmmdlmmslmdm",
        "mhdslmlmmmdslmdm",
        "lmdslmhmmmdsmhdm",
        "lmdslmmdmmdslmdm",
        "mmdsmhmdmhdslmdm",
        "mmdslmlmlmdslmhm",
        "lhdslmmdlmmslmdm",
        "lmdslmmdmmdslmdm",
        "mmdslmhmmmdslmdm",
    ], log_pal))

    # ── 5: Wood Log Top/Bottom (bark rim + clean concentric rings) ──
    put(5, "wood_log_top", from_grid([
        "smdllmdslmmdsmld",
        "mprrrrrrrrrrrrpm",
        "lrttttttttttttrl",
        "drtpppppppppptrd",
        "srtprrrrrrrrptrs",
        "lrtprtttttttrtrl",
        "mrtprtpppppprtrm",
        "drtprtptuutprtrd",
        "srtprtptuutprtrs",
        "lrtprtpppppprtrl",
        "mrtprtttttttrtrm",
        "drtprrrrrrrrptrd",
        "srtpppppppppptrs",
        "lrttttttttttttrl",
        "mprrrrrrrrrrrrpm",
        "dmmdslmdmlmdslmd",
    ], log_pal))

    # ── 6: Leaves (binary cutout, G > R & G > B for SeasonalArtwork) ──
    put(6, "leaves", from_grid([
        ".lHlm.dm.lHlm.d.",
        "lHlmldmm.lmldmlH",
        "mdmlHlm.lHlmldmm",
        ".dmmldmldmlHlm.d",
        "lH.m.dlHlm.m.dlH",
        "mlHlm.mmldmlHlm.",
        "dm.lHld.dmlHlm.d",
        ".lHmdmm.l.mmldml",
        "lHlm.lHlm.dm.lHl",
        "mdmldmmldmlHlmdm",
        ".d.lHlm.dmlHlm..",
        "lHlm.mm.lHlm.lHl",
        "mmldmlHlmdmmldmm",
        "dmlHlmmldmlHlm.d",
        ".m.dm.dlHlm.d.lm",
        "lHlm.lHm.d.lHlm.",
    ], grass_pal))

    # ── 7: Wooden Planks (4 crisp horizontal oak planks, 4px each) ──
    put(7, "wooden_planks", from_grid([
        "hhhhhhhhhhhhhhhh",
        "llmllmllmllmllmd",
        "dmdmdmmdmdmdmmdk",
        "sssksssssssssssk",
        "hhhhhhkhhhhhhhhh",
        "mmllmdkllmllmmld",
        "dmdmmdklmdmdmdms",
        "sssssskssssssssk",
        "hhhhhhhhhhhhkhhh",
        "llmllmmllmllklmd",
        "mdmdmdmdmdmdkmds",
        "sssssssssssskssk",
        "hhkhhhhhhhhhhhhh",
        "mlkmmllmllmmllmd",
        "dskdmdmdmdmdmdms",
        "kkkkkkkkkkkkkkkk",
    ], plank_pal))

    # ── 8: Cobblestone (organic interlocking rounded stones, seamless) ──
    cobble_rows = [
        "shhllmmskkhllmsk",
        "hlmmmmmdkhlmmdks",
        "lmmddmdkslmddksh",
        "mmdsskkshlsskkhl",
        "kkssshllmmmmslmk",
        "hlmslhlmmmmdkmdk",
        "mmdkllmmdddkskss",
        "mdskmmmdsskkhllm",
        "kkkkhllmskhllmmm",
        "shllmmmmdklmmmdk",
        "hlmmmmdkskmdssks",
        "lmmddskhlmkkshhl",
        "skksskhlmmmdklmm",
        "hlmskhllmmddkmds",
        "mmdkslmmddskskks",
        "kkkkksskkkkksskk",
    ]
    cobble_buf = from_grid(cobble_rows, cobble_pal)
    put(8, "cobblestone", cobble_buf)

    # ── 60: Mossy Cobblestone (emerald moss directly in Cobble 8 crevices) ──
    moss_pal = {
        ".": T,
        "L": hx("#6EB043"),
        "M": hx("#4E8E31"),
        "D": hx("#366821"),
    }
    put(60, "mossy_cobblestone", overlay_grid(cobble_buf, [
        ".......DM.......",
        "......DML...D..M",
        "....L..D.M..DM..",
        "...DMDMD...DMD..",
        "DMDMD..L....M...",
        "...M..D...L.D...",
        "..D...M..DMD.DMD",
        ".D.M..L.DMDD....",
        "DMDD...M.D..L...",
        "...L...D.D..M...",
        "..M...DMD.MDMM..",
        "...DMD...LDD..L.",
        "DMDD.D...M..D...",
        "...MD...D..DM...",
        "..D..M.DMDM.MDMD",
        "MDMDMDDMDMDMDDMD",
    ], moss_pal))

    # ── 9: Sand (warm soft ripples, seamless) ──
    put(9, "sand", from_grid([
        "lhlmllhlmmdllhlm",
        "mmllhlmdllmmllhm",
        "dmdmmlllmdmmllmd",
        "llmmllhmldmmllmm",
        "hmldmmllmmllhlmd",
        "llmmllmdllhmldmm",
        "mmhlmlllmdmmllml",
        "dmmdllhmllmmhlmd",
        "llmmllmdllmdmmll",
        "lhlmllmdmmllhlmm",
        "mmllhlmdllmmllmd",
        "dsdmmlllmhmdmllm",
        "llmmllhlmdmmllhm",
        "hmdmllmmllhlmdmm",
        "llmlhmmdllmmllml",
        "dmldmmllmdmmhlmd",
    ], sand_pal))

    # ── 10: Gravel (chunky rounded pebbles, crisp contrast) ──
    put(10, "gravel", from_grid([
        "lwhmdslhlmdswlhm",
        "hmdslmwmdsmlmhds",
        "mdsmldsmhlmdsmld",
        "slhlmdwhlmsdlhlm",
        "wmmdslmdslmhdmmd",
        "mdslhlmdsmldsmld",
        "dslmmdwhmdswlhlm",
        "hlmdslmdsmldsmmd",
        "mmwdsmlhlmdshmld",
        "dsmhlmdsmmdsmlds",
        "slmdsmwhldsmhlmd",
        "lhlmdslmdswlmdsm",
        "wmmdsmlhlmdshmds",
        "dsmldsmmmdsmldsl",
        "hlmwhdsmldsmhlmd",
        "mdsmldslhlmdsmld",
    ], gravel_pal))

    # ── 11: Bedrock (interlocking dark basalt plates) ──
    bed_pal = {
        "a": hx("#62666C"), "b": hx("#4A4E54"), "c": hx("#36393E"),
        "d": hx("#25282C"), "e": hx("#16181B"),
    }
    put(11, "bedrock", from_grid([
        "ccbaedccbaedcbdc",
        "dbabedbbacedbbde",
        "edccdeccdbdecced",
        "cbdbacdbdcabdbac",
        "aabcebadecbbabce",
        "ccdeedcbadedcbed",
        "dcabdbacdeecabde",
        "bbecbbacedcbdbac",
        "edccdeccdbdecced",
        "baedcbabedcbabed",
        "ccdbdeccdeccdbdc",
        "debbabedbbacedbb",
        "cabceccdbdeecabe",
        "edccdeccabdbacde",
        "bbdcbbdeedccdecc",
        "dcecdcbacdcbaded",
    ], bed_pal))

    # ── 19, 20, 21, 87: Ores built directly on top of Stone 3 ──
    ore_clusters = [
        # (y, x, role) role: 'k'=recess, 'd'=dark, 'm'=mid, 'l'=light, 'h'=highlight
        (2, 2, "k"), (2, 3, "m"), (2, 4, "l"), (3, 1, "k"), (3, 2, "h"), (3, 3, "m"), (3, 4, "d"), (4, 2, "d"), (4, 3, "d"),
        (3, 10, "k"), (3, 11, "h"), (3, 12, "l"), (4, 9, "k"), (4, 10, "m"), (4, 11, "m"), (4, 12, "d"), (5, 10, "d"), (5, 11, "k"),
        (7, 5, "k"), (7, 6, "h"), (7, 7, "l"), (8, 5, "m"), (8, 6, "m"), (8, 7, "d"), (8, 8, "k"), (9, 6, "d"),
        (10, 11, "k"), (10, 12, "h"), (10, 13, "l"), (11, 10, "k"), (11, 11, "m"), (11, 12, "m"), (11, 13, "d"), (12, 11, "d"),
        (12, 2, "k"), (12, 3, "h"), (12, 4, "m"), (13, 2, "m"), (13, 3, "d"), (13, 4, "d"),
    ]
    ore_defs = [
        (19, "iron_ore", {
            "k": hx("#54565A"), "d": hx("#A0765B"), "m": hx("#C89B7B"),
            "l": hx("#DFBA9B"), "h": hx("#F2D9C2"),
        }),
        (20, "coal_ore", {
            "k": hx("#1A1B1F"), "d": hx("#26282E"), "m": hx("#353840"),
            "l": hx("#474B56"), "h": hx("#5E6472"),
        }),
        (21, "diamond_ore", {
            "k": hx("#385862"), "d": hx("#26A8B8"), "m": hx("#4CE0E8"),
            "l": hx("#8AF4F8"), "h": hx("#D6FFFF"),
        }),
        (87, "copper_ore", {
            "k": hx("#4D5652"), "d": hx("#A4522E"), "m": hx("#D07442"),
            "l": hx("#E69864"), "h": hx("#46B28A"),  # tiny verdigris glint
        }),
    ]
    for tid, name, opal in ore_defs:
        buf = bytearray(stone_base)
        for y, x, role in ore_clusters:
            i = (y * 16 + x) * 4
            buf[i : i + 4] = bytes(opal[role])
        put(tid, name, buf)

    # ── 29: Obsidian (glossy volcanic indigo-obsidian facets) ──
    obs_pal = {
        "a": hx("#4E3B78"), "b": hx("#362658"), "c": hx("#22183B"),
        "d": hx("#150E26"), "e": hx("#0B0716"),
    }
    put(29, "obsidian", from_grid([
        "ccdbcbdccdcabccd",
        "cbabcddcbdcbadcc",
        "dcbcdecccbdccbdd",
        "cdcbcdcbabcddcbd",
        "bcddcdcbccdeccab",
        "cbabccddcdcbdcba",
        "dcddcbbcdcbdeccd",
        "ccdeccdcabccddcc",
        "cdcbdccdcddcdbab",
        "bcabcdcdeccdbcdc",
        "dcddcbabcdcddcbd",
        "ccdeccdcddcbabcd",
        "cdcbdccbabccddcc",
        "bcabddccdecdcbde",
        "dcddcbabddcbabdc",
        "ccdceccddccddccc",
    ], obs_pal))

    # ── 30 & 31: Dry & Wet Farmland Tops (horizontal tilled furrows, seamless) ──
    farm_dry_pal = {"a": hx("#986A42"), "b": hx("#7E5432"), "c": hx("#644024"), "d": hx("#482C16")}
    farm_wet_pal = {"a": hx("#5B3C24"), "b": hx("#472D1A"), "c": hx("#342011"), "d": hx("#221409")}
    farm_rows = [
        "dcdcddccdddccddd",
        "bbabbbabbbabbbab",
        "aaabaaaabaaabaaa",
        "bbbbabbbbbabbbbb",
        "dcdcdddccdcdddcc",
        "bbabbbabbbabbbab",
        "aaabaaabaaaabaaa",
        "bbbbabbbbbabbbbb",
        "ddccdddccdddccdd",
        "bbabbbabbbabbbab",
        "aaabaaaabaaabaaa",
        "bbbbabbbbbabbbbb",
        "dcdddccdcdddccdd",
        "bbabbbabbbabbbab",
        "aaabaaabaaaabaaa",
        "bbbbabbbbbabbbbb",
    ]
    put(30, "farmland_dry", from_grid(farm_rows, farm_dry_pal))
    put(31, "farmland_wet", from_grid(farm_rows, farm_wet_pal))

    # ── 50: Lava (molten magma glowing pools, seamless) ──
    lava_pal = {
        "w": hx("#FFF4A8"), "y": hx("#FFD440"), "o": hx("#FF921E"),
        "r": hx("#E65214"), "d": hx("#B52D0C"), "k": hx("#7D1A08"),
    }
    put(50, "lava", from_grid([
        "oorrrddrrrooyyoo",
        "yyoorrdkkrroowyy",
        "wyyoordddoorryoo",
        "ooorrrrrroooyyoo",
        "ddooroyyoorrdorr",
        "kddrroowyyorrkdd",
        "rdrooroyyoorrdkk",
        "orrrrooooorrrddr",
        "ooyyoorrdorrrrro",
        "ywwyyorrddrooyyo",
        "ooyyoorrrrooywyy",
        "rrrroooooorrooyo",
        "dkkrroroyyoorrrd",
        "ddrroroywyyorrdk",
        "orrrooryyoorrrdd",
        "oorrrddrrrooyyoo",
    ], lava_pal))

    # ── 61: Snow Layer (triggers SnowSparkle: maxC >= 0.76, diff <= 0.16) ──
    put(61, "snow", from_grid([
        "wwllwwwwwllwwlww",
        "wwwllwwwlwwwlwww",
        "llmmllwwllmmllww",
        "wwlwwlmmwwwlwlmm",
        "wwwlwwwwlwwwlwww",
        "mmllwwlwwmmllwwl",
        "wwwwwllwwwwwwllw",
        "lmmwwwlwlmmwwwlw",
        "wwllwwwwwllwwlww",
        "wwwlwwlmmwwwlwww",
        "llmmllwwllmmllww",
        "wwwlwwwwlwwwllwm",
        "wllwwlwwwwwlwwwl",
        "mmllwwllmmllwwll",
        "wwwwwlwwwwwwwlww",
        "lmmwwlwwlmmwwlmm",
    ], snow_pal))

    # ── 62: Fire (binary cutout layered flames) ──
    fire_pal = {
        ".": T,
        "r": hx("#CC3214"), "o": hx("#F06E18"),
        "y": hx("#FFB828"), "w": hx("#FFF4A0"),
    }
    put(62, "fire", from_grid([
        ".......r........",
        "......ro........",
        ".....roy..r.....",
        "....royr..ro....",
        "r...royr.royr...",
        "ro..royy.oyyr...",
        "roy.oyyyoyyyr..r",
        "royrooywoyyor.ro",
        "oyyrrowwwoyorroy",
        "oyyroowwwoyoroyy",
        "oyyrowwwwwoyroyy",
        "royrowwwwwoyooyr",
        "royyowwwwwoyoyyr",
        ".oyyowwwwwoyoyy.",
        ".royywwwwwoyyor.",
        "..rooyyyyyyorr..",
    ], fire_pal))

    # ── 77–79: Cactus (strictly preserve 1,0,14,16 side and 1,1,14,14 top/bot crops) ──
    cac_pal = {
        "k": hx("#254A20"), "d": hx("#35682D"), "m": hx("#4B863B"),
        "l": hx("#64A44D"), "h": hx("#80BF62"), "s": hx("#D8E2B4"),
    }
    put(77, "cactus_side", from_grid([
        "dklmdklmldkmlmdk",
        "dkmmdkhlmdkmmdsk",
        "sklmdklmmdklmmdk",
        "dklmdslmldklmmdk",
        "dklmdklmldklmsdk",
        "dkmmdklmmdsmmdkk",
        "dklmsklmmdklmmdk",
        "dklmdklmldklmmdk",
        "dkmmdklmmdklmdsk",
        "sklmdklmldklmmdk",
        "dklmdklmmdslmmdk",
        "dklmdsmmldklmmdk",
        "dkmmdklmmdklmsdk",
        "dklmdklmldklmmdk",
        "skmmdklmmdsmmdkk",
        "dklmdklmldklmmdk",
    ], cac_pal))
    put(78, "cactus_top", from_grid([
        "kkkkkkkkkkkkkkkk",
        "kddddddddddddddk",
        "kdhlmllmlmllmlhk",
        "kdlmmhmmmmhmmlhk",
        "kdmhmlmllmlmhmhk",
        "kdlmmmdmmmdmmmlk",
        "kdlmldhmmlhdlmlk",
        "kdmhmdmllmdmhmhk",
        "kdlmmdmlmldmmmlk",
        "kdlmmdmllmdmmmlk",
        "kdmhmdhmmlhdmhmk",
        "kdlmmmdmmmdmmmlk",
        "kdhmlmllmlmhmhlk",
        "kdlmmhmmmmhmmlhk",
        "kddddddddddddddk",
        "kkkkkkkkkkkkkkkk",
    ], cac_pal))
    put(79, "cactus_bottom", from_grid([
        "kkkkkkkkkkkkkkkk",
        "kddddddddddddddk",
        "kdmmmmmmmmmmmmmk",
        "kdmlmlmlmlmlmlmk",
        "kdmmmdmmmmmdmmmk",
        "kdmlmdmmmmmmdlmk",
        "kdmmmmldmdldmmmk",
        "kdmdmmmdmmmdmdmk",
        "kdmdmmmdmmmdmdmk",
        "kdmmmmldmdldmmmk",
        "kdmlmdmmmmmmdlmk",
        "kdmmmdmmmmmdmmmk",
        "kdmlmlmlmlmlmlmk",
        "kdmmmmmmmmmmmmmk",
        "kddddddddddddddk",
        "kkkkkkkkkkkkkkkk",
    ], cac_pal))

    # ── 81–83: Sandstone (harmonized with Sand 9) ──
    ss_pal = {
        "h": hx("#F2E5B8"), "l": hx("#E6D49F"), "m": hx("#D6BF85"),
        "d": hx("#C0A66A"), "s": hx("#A68C52"), "k": hx("#8C7340"),
    }
    put(81, "sandstone_side", from_grid([
        "hhhhhhhhhhhhhhhh",
        "lllhlhllhlhllhll",
        "mmmmmmmdmmmmmmmd",
        "dddkdddddkdddddk",
        "llhhllhlhhllhlhl",
        "lmllmllmllmllmll",
        "mmddmmmdmmddmmmd",
        "ssskssssssskssss",
        "llhllllhlhlllhll",
        "mmmmmmmdmmmmmmmd",
        "ddddkdddddkddddk",
        "hlhlhlhlhlhlhlhl",
        "mmmlmmmlmmmlmmml",
        "ddddddddsdddddds",
        "ssssssskssssssks",
        "kkkkkkkkkkkkkkkk",
    ], ss_pal))
    put(82, "sandstone_top", from_grid([
        "hhllhhlhhlhhlhhl",
        "hlmmmmmmmmmmmmld",
        "lmmllhlmllhlmmls",
        "lmmlhmmmmmmhmmls",
        "hmmllmmmmmmllmds",
        "lmmmmhllllhmmmld",
        "lmmmhlmmmmhlmmls",
        "hmmlhlmhhmhlmmds",
        "lmmlhlmhhmhlmmls",
        "lmmmhlmmmmhlmmld",
        "hmmllhllllhllmds",
        "lmmmmmmmmmmmmmld",
        "lmmlhllmllhlmmls",
        "lmmllhlmllhlmmls",
        "dmmmmmmmmmmmmmmd",
        "ssdsdsdsdsdsdsds",
    ], ss_pal))
    put(83, "sandstone_bottom", from_grid([
        "mmmmmdmmmmmdmmmm",
        "mdllmmmdllmmmdlm",
        "dmmmdmmmdmmmdmmd",
        "smmmmdsssmmmmdss",
        "mmllmmmdllmmmdmm",
        "dmmmmdmmmmmdmmmd",
        "mmdmmdmmmmmdmmdm",
        "sssmmmmdsssmmmmd",
        "mmlmmmdmmlmmmdmm",
        "dmmmdmmmdmmmdmmd",
        "mmdmmdmmdmmdmmdm",
        "dsmmmmdsssmmmmds",
        "mmllmmmdllmmmdmm",
        "dmmmmdmmmmmdmmmd",
        "mmmdmmdmmmdmmdmm",
        "ssdsdsssssdsdsss",
    ], ss_pal))

    # ── 88: Copper Block (beveled riveted architectural copper panels) ──
    cu_pal = {
        "k": hx("#663218"), "d": hx("#964A28"), "m": hx("#C86D3B"),
        "l": hx("#E08B55"), "h": hx("#F2B07E"), "v": hx("#4EA88A"),
    }
    put(88, "copper_block", from_grid([
        "kllllllllllllllk",
        "lhhmmmmmmmkhhmml",
        "lhmhmmmmmmkhmhml",
        "lmmmmmmmmmkmmmml",
        "lmmmmvmmmmkmmmml",
        "lmmmmmmmmmkmmmml",
        "lmmmmmmmmmkmmmdk",
        "kkkkkkkkkkkkkkkk",
        "lhhmmmkhhhmmmmml",
        "lhmhmmkhmhmmmmml",
        "lmmmmmkmmmmmmmmk",
        "lmmmmmkmmmvmmmml",
        "lmmmmmkmmmmmmmmk",
        "lmmdddkmmmmddmdk",
        "kdddddkddddddddk",
        "kkkkkkkkkkkkkkkk",
    ], cu_pal))

    # ── 89: Clay (smooth cool slate-blue clay) ──
    clay_pal = {
        "h": hx("#B4BFC8"), "l": hx("#A2AEB8"), "m": hx("#929EA8"),
        "d": hx("#808C96"), "s": hx("#6E7A84"),
    }
    put(89, "clay", from_grid([
        "llhllmmllhllmmll",
        "lhhlmmmmlhllmmld",
        "mmmllmmmmdmmllmm",
        "dmmmmlhllmmmmldm",
        "llmmllhlmmllmmll",
        "lhllmmdmmmlhllmm",
        "mmmmllmmmmmdmmlm",
        "dmmdmlhllmmmmlmd",
        "llhllmmmllhllmml",
        "lmmlhllmlmmlhllm",
        "mmmdmmmmmdmmmmmm",
        "dlmmllhllmmllmdm",
        "llmmllmmllmmllmm",
        "lhllmmldlhllmmll",
        "mmmllmmmmmmllmdm",
        "dmmmmlmlmdmmmldm",
    ], clay_pal))

    # ── 90: Bricks (crisp evenly staggered straight masonry) ──
    put(90, "bricks", from_grid([
        "ghhhhhlghhhhhhlg",
        "gmmmmmdgmmmmmmmd",
        "gdddddsgddddddds",
        "GGGGGGGGGGGGGGGG",
        "hhhlgghhhhhlghhl",
        "mmmdggmmmmmdgmmd",
        "dddsggdddddsgdds",
        "GGGGGGGGGGGGGGGG",
        "ghhhhhhlgghhhhlg",
        "gmmmmmmmdgmmmmmd",
        "gdddddddsgddddds",
        "GGGGGGGGGGGGGGGG",
        "hhhlghhhhhlghhhl",
        "mmmdgmmmmmdgmmdg",
        "dddsgdddddsgddsg",
        "GGGGGGGGGGGGGGGG",
    ], brick_pal))

    # ── 39 & 40: Fence & Fence Gate legacy tiles (metadata & break particles, matched to Planks 7) ──
    put(39, "fence_legacy", from_grid([
        "skkllhkkhllkkskk",
        "skkllhkkhllkkskk",
        "skkllhkkhllkkskk",
        "hhhhhhhhhhhhhhhh",
        "mmllmdmmdmmllmdm",
        "ssssssssssssssss",
        "skkllhkkhllkkskk",
        "skkllhkkhllkkskk",
        "skkllhkkhllkkskk",
        "hhhhhhhhhhhhhhhh",
        "llmmldmmllmllmdm",
        "ssssssssssssssss",
        "skkllhkkhllkkskk",
        "skkllhkkhllkkskk",
        "skkllhkkhllkkskk",
        "kkkkkkkkkkkkkkkk",
    ], plank_pal))
    put(40, "fence_gate_legacy", from_grid([
        "kkkkkkkkkkkkkkkk",
        "khhhhhhhhhhhhhhk",
        "khllmmllmmllmmdk",
        "khdkkkkkkkkkkmdk",
        "khdkllhlkhllkmdk",
        "khdkmmmdkmmmdmdk",
        "khdkhhhhhhhhkmdk",
        "khdkllmmllmmkmdk",
        "khdkdmdmdmdmkmdk",
        "khdksssssssskmdk",
        "khdkmmmdkmmmdmdk",
        "khdkssskkssskmdk",
        "khdkkkkkkkkkkmdk",
        "khdddddddddddddk",
        "kssssssssssssssk",
        "kkkkkkkkkkkkkkkk",
    ], plank_pal))

    # ── 16 & 17: Crafting Table top & side (harmonized with Planks 7) ──
    ct_pal = dict(plank_pal)
    ct_pal.update({"i": hx("#8C96A2"), "I": hx("#58606A"), "w": hx("#DCE2E8")})
    put(16, "crafting_table_top", from_grid([
        "kkkkkkkkkkkkkkkk",
        "khhhhhhhhhhhhhhk",
        "khllmmllmllmldhk",
        "khdslllslllsldhk",
        "khdshmlshmlshmdk",
        "khdsmlmsmlmslmdk",
        "khdsdmdsddmsdmdk",
        "khdslllslllsldhk",
        "khdshmlshmlshmdk",
        "khdsmlmsmlmslmdk",
        "khdsdmdsddmsdmdk",
        "khdslllslllsldhk",
        "khdshmlshmlshmdk",
        "khdsmlmsmlmslmdk",
        "khddddddddddddhk",
        "kkkkkkkkkkkkkkkk",
    ], ct_pal))
    put(17, "crafting_table_side", from_grid([
        "kkkkkkkkkkkkkkkk",
        "khhhhhhhhhhhhhhk",
        "khlmldmmllmldmlk",
        "kssskssssssksssk",
        "khlkkhllhkkhllmk",
        "kmmkwiIlkkmmIkmk",
        "kmdkIwkskmkwIkdk",
        "kmdkIkkskmkiIkdk",
        "khlkssskkhllkkmk",
        "kmmklllllmkIIkmk",
        "kmdkmkmmmdkIwkmk",
        "kmdkmkddmdkIwkdk",
        "khlkmmllmdksskmk",
        "kmdkddddddkmmdkk",
        "kssssssssssssssk",
        "kkkkkkkkkkkkkkkk",
    ], ct_pal))

    # ── 22–24: Furnace top/side/front ──
    put(22, "furnace_top", from_grid([
        "shhhhhhhhhhhhhhs",
        "hllllllllllllllh",
        "hlmmmmmmmmmmmmld",
        "hlmldmmmmmmmdmld",
        "hlmmllllllllmmld",
        "hlmmlmmmmmmmlmld",
        "hlmmlmdmmmmdlmdk",
        "hlmmlmmlllmlmmdk",
        "hlmmlmmlllmlmmdk",
        "hlmmlmdmmmmdlmdk",
        "hlmmlmmmmmmmlmld",
        "hlmmddddddddmmld",
        "hlmldmmmmmmmdmld",
        "hlmmmmmmmmmmmmld",
        "sddddddddddddddk",
        "kkkkkkkkkkkkkkkk",
    ], stone_m_pal))
    put(23, "furnace_side", from_grid([
        "khhhhhhhhhhhhhhk",
        "hllllllllllllllh",
        "hlmmmmmmmmmmmmld",
        "hlddddddddddddlh",
        "khhhhhhhhhhhhhhk",
        "hlmmllmmllmmllmd",
        "hlmdmmldmmldmmmd",
        "hlddddddddddddlh",
        "khhhhhhhhhhhhhhk",
        "hlmmmmmmmmmmmmld",
        "hlmmllmmllmmllmd",
        "hlmldmmdmmldmmmd",
        "hlmmmmmmmmmmmmld",
        "hlddddddddddddlh",
        "kssssssssssssssk",
        "kkkkkkkkkkkkkkkk",
    ], stone_m_pal))
    put(24, "furnace_front", from_grid([
        "shhhhhhhhhhhhhhs",
        "hllllllllllllllh",
        "hlmllmmllmmllmmh",
        "hlmmmmssskssmmlh",
        "hlmmsskrrrkssmlh",
        "hlmskrIIIrIksmld",
        "hlmskrIkkrIksmld",
        "hlmskrrrrrrksmld",
        "hldddsssssssddlh",
        "khhhhhhhhhhhhhhk",
        "hlmmsskkkkssmmlh",
        "hlmskrIIIIrksmld",
        "hlmskrIkkIrksmld",
        "hlmmkrrrrrrkmmld",
        "sddddddddddddddk",
        "kkkkkkkkkkkkkkkk",
    ], stone_m_pal))

    # ── 25–27: Chest top/side/front (oak + iron bands + brass latch) ──
    chest_pal = dict(plank_pal)
    chest_pal.update({
        "b": hx("#2C3036"), "B": hx("#5A626D"),
        "g": hx("#F0C24A"), "G": hx("#B88424"), "w": hx("#FFF0A0"),
    })
    put(25, "chest_top", from_grid([
        "bbbbbbbbbbbbbbbb",
        "bBBBBBBBBBBBBBBb",
        "bBhhhhhhhhhhhhBb",
        "bBhlmllmmllmldBb",
        "bBmmmdmmdmmdmdBb",
        "bBssssssssssssBb",
        "bBhlmllmmllmldBb",
        "bBmmmdmmdmmdmdBb",
        "bBssssssssssssBb",
        "bBhlmllmmllmldBb",
        "bBmmmdmmdmmdmdBb",
        "bBssssssssssssBb",
        "bBhlmllmmllmldBb",
        "bBddddddddddddBb",
        "bBBBBBBBBBBBBBBb",
        "bbbbbbbbbbbbbbbb",
    ], chest_pal))
    put(26, "chest_side", from_grid([
        "bbbbbbbbbbbbbbbb",
        "bBBBBBBBBBBBBBBb",
        "bBhhhhhhhhhhhhBb",
        "bBhlmllmmllmldBb",
        "bBssssssssssssBb",
        "bbbbbbbbbbbbbbbb",
        "bBhhhhhhhhhhhhBb",
        "bBhlmllmmllmldBb",
        "bBmmmdmmdmmdmdBb",
        "bBssssssssssssBb",
        "bBhlmllmmllmldBb",
        "bBmmmdmmdmmdmdBb",
        "bBddddddddddddBb",
        "bBssssssssssssBb",
        "bBBBBBBBBBBBBBBb",
        "bbbbbbbbbbbbbbbb",
    ], chest_pal))
    put(27, "chest_front", from_grid([
        "bbbbbbbbbbbbbbbb",
        "bBBBBBBBBBBBBBBb",
        "bBhhhhhhhhhhhhBb",
        "bBhlmllmmllmldBb",
        "bBssssssssssssBb",
        "bbbbbbwggwbbbbbb",
        "bBhhhhgGGglhhhBb",
        "bBhlmlGGGGmldBBb",
        "bBmmmdmbbmmdmdBb",
        "bBssssssssssssBb",
        "bBhlmllmmllmldBb",
        "bBmmmdmmdmmdmdBb",
        "bBddddddddddddBb",
        "bBssssssssssssBb",
        "bBBBBBBBBBBBBBBb",
        "bbbbbbbbbbbbbbbb",
    ], chest_pal))

    # ── 41 & 42: Wooden Door lower & upper (3px edge-safe oak frame + window cutouts) ──
    door_pal = dict(plank_pal)
    door_pal.update({"t": T, "g": hx("#E6B848"), "G": hx("#A87A20"), "i": hx("#5A626D"), "I": hx("#32363C")})
    put(41, "wooden_door_lower", from_grid([
        "kkkhhhhhhhhhhkkk",
        "klkhhllmllmdhklk",
        "klkhlkhhhhhsklkm",
        "klkhlkllmldsklkm",
        "klkhlkmmmdmsklkm",
        "klkhlkssssssklkm",
        "klkhlkddddddklkm",
        "klkhkkkkkkkkklkm",
        "klkhhhhhhhhhhklk",
        "kIkhllmllmldhkmk",
        "klkhlkhhhhhsklkm",
        "klkhlkllmldsklkm",
        "klkhlkmmmdmsklkm",
        "klkhlkddddddklkm",
        "klkhkkkkkkkkklkm",
        "kkkkkkkkkkkkkkkk",
    ], door_pal))
    put(42, "wooden_door_upper", from_grid([
        "kkkkkkkkkkkkkkkk",
        "khhhhhhhhhhhhhhk",
        "klkttttkttttkklk",
        "klkttttkttttkklk",
        "klkttttkttttkklk",
        "klkkkkkkkkkkkklk",
        "klkttttkttttkklk",
        "klkttttkttttkklk",
        "klkttttkttttkklk",
        "klkkkkkkkkkkkklk",
        "klkhllllllllhklk",
        "kIkhllmllmmdhkmk",
        "klkhlkhhhhgGklkm",
        "klkhlkllmlGGklkm",
        "klkhkkkkkkkkklkm",
        "kkkhhhhhhhhhhkkk",
    ], door_pal))

    # ── 43: Torch (STRICT TorchChecks invariant: cols 7..8 rows 6..15 A=255; cols 7..8 rows 6..7 R>=180) ──
    torch_pal = {
        ".": T,
        "w": hx("#FFFCE0"),  # R=255
        "y": hx("#FFD44A"),  # R=255
        "o": hx("#FF9420"),  # R=255
        "r": hx("#CC5018"),  # R=204
        "k": hx("#4E3218"),
        "d": hx("#7A522C"),
        "m": hx("#9C6C3E"),
        "h": hx("#BF8B54"),
    }
    put(43, "torch", from_grid([
        "................",
        "................",
        "................",
        "................",
        "................",
        ".......o........",
        ".......yw.......",  # cols 7..8: y (255), w (255) >= 180!
        ".......wy.......",  # cols 7..8: w (255), y (255) >= 180!
        ".......rk.......",
        ".......hm.......",
        ".......mh.......",
        ".......md.......",
        ".......hm.......",
        ".......md.......",
        ".......dk.......",
        ".......kd.......",
    ], torch_pal))

    # ── 44–46: Smoker top/side/front (dark timber + masonry) ──
    sm_pal = dict(stone_m_pal)
    sm_pal.update({"W": hx("#8C623B"), "V": hx("#6E4A2B"), "U": hx("#4E321B"), "X": hx("#AA7B4E")})
    put(44, "smoker_top", from_grid([
        "VVVVVVVVVVVVVVVV",
        "VXXXXWWWWWXXXXXV",
        "VXWkkkkkkkkkkWXV",
        "VXWksshhhhsskWXV",
        "VXWkshllllhskWXV",
        "VXWkshlrrlhskWXV",
        "VXWkshlrklhskWXV",
        "VXWkshlrrlhskWXV",
        "VXWkshlrrlhskWXV",
        "VXWkshlrklhskWXV",
        "VXWkshlrrlhskWXV",
        "VXWkshllllhskWXV",
        "VXWkssddddsskWXV",
        "VXWkkkkkkkkkkWXV",
        "VUUUUUUUUUUUUUUV",
        "VVVVVVVVVVVVVVVV",
    ], sm_pal))
    put(45, "smoker_side", from_grid([
        "UUUUUUUUUUUUUUUU",
        "UXXWWXXWWXXWWXXU",
        "UWXVVWWVVWWVVXWU",
        "UkkkkkkkkkkkkkkU",
        "UWXhhhhhhhhhhXWU",
        "UWXhlmmmmmmldXWU",
        "UWXhlmdmmldldXWU",
        "UWXhlmmmmmmldXWU",
        "UWXhlmllmmmldXWU",
        "UWXhlmldmmdldXWU",
        "UWXhldddddddhXWU",
        "UkkkkkkkkkkkkkkU",
        "UWXVVWWVVWWVVXWU",
        "UXXWWXXWWXXWWXXU",
        "UUUUUUUUUUUUUUUU",
        "kkkkkkkkkkkkkkkk",
    ], sm_pal))
    put(46, "smoker_front", from_grid([
        "UUUUUUUUUUUUUUUU",
        "UXXWWXXWWXXWWXXU",
        "UWXhhhhhhhhhhXWU",
        "UWXhkkkkkkkkhXWU",
        "UWXhklrrkrklhXWU",
        "UWXhkrrrorrkhXWU",
        "UWXhkroyyorrhXWU",
        "UWXhkroyyorrhXWU",
        "UWXhkrrrorrkhXWU",
        "UWXhkkkkkkkkhXWU",
        "UWXhlmkkkkmdhXWU",
        "UWXhlkrIIrkdhXWU",
        "UWXhlkrrrrkdhXWU",
        "UWXhddddddddhXWU",
        "UXXWWXXWWXXWWXXU",
        "UUUUUUUUUUUUUUUU",
    ], sm_pal))

    # ── 47–49: Blast Furnace top/side/front (heavy riveted steel) ──
    bf_pal = dict(stone_m_pal)
    bf_pal.update({"B": hx("#545B66"), "b": hx("#3B4048"), "a": hx("#8C96A4"), "A": hx("#B4BECB")})
    put(47, "blast_furnace_top", from_grid([
        "kAAAAAAAAAAAAAAk",
        "AaBBBBBBBBBBBBaA",
        "ABkkkkkkkkkkkkBA",
        "ABkAAAAAAAAAAkBA",
        "ABkAaaaaaaaaAkBA",
        "ABkAaBBBBBBaAkBA",
        "ABkAaBkkkkBaAkBA",
        "ABkAaBkrrkBaAkBA",
        "ABkAaBkrrkBaAkBA",
        "ABkAaBkkkkBaAkBA",
        "ABkAaBBBBBBaAkBA",
        "ABkAaaaaaaaaAkBA",
        "ABkbbbbbbbbbbkBA",
        "ABkkkkkkkkkkkkBA",
        "AbbbbbbbbbbbbbbA",
        "kkkkkkkkkkkkkkkk",
    ], bf_pal))
    put(48, "blast_furnace_side", from_grid([
        "kAAAAAAAAAAAAAAk",
        "AaBBBBBBBBBBBBaA",
        "ABaBBaBBBBaBBaBA",
        "ABkkkkkkkkkkkkBA",
        "AkkkkkkkkkkkkkkA",
        "AaBBBBBBBBBBBBaA",
        "ABkBBkBBkBBkBBBA",
        "ABkBBkBBkBBkBBBA",
        "ABkkkkkkkkkkkkBA",
        "AbbbbbbbbbbbbbbA",
        "kAAAAAAAAAAAAAAk",
        "AaBBaBBBBBBaBBaA",
        "ABBBBBBBBBBBBBBA",
        "AbbbbbbbbbbbbbbA",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
    ], bf_pal))
    put(49, "blast_furnace_front", from_grid([
        "kAAAAAAAAAAAAAAk",
        "AaBBBBBBBBBBBBaA",
        "ABkkkkkkkkkkkkBA",
        "ABkBkkBBBBkkBkBA",
        "ABkBkkBBBBkkBkBA",
        "ABkkkkkkkkkkkkBA",
        "AbbbbbbbbbbbbbbA",
        "kAAAAAAAAAAAAAAk",
        "AaBBBBBBBBBBBBaA",
        "ABkrrrrrrrrrrkBA",
        "ABkrrooyyoorrkBA",
        "ABkrrkooykkrrkBA",
        "ABkrrrrrrrrrrkBA",
        "ABkkkkkkkkkkkkBA",
        "AbbbbbbbbbbbbbbA",
        "kkkkkkkkkkkkkkkk",
    ], bf_pal))

    # ── 53–59: Bed (55..58 STRICTLY OPAQUE; rows 3..8 hold the exact cropped 16x6 side/end faces!) ──
    bed_pal = dict(plank_pal)
    bed_pal.update({
        "R": hx("#D63838"), "r": hx("#B4282A"), "q": hx("#8E1C1E"), "p": hx("#EE5B52"),
        "W": hx("#F5F2EB"), "w": hx("#DCD7CE"), "v": hx("#BDB6AA"),
    })
    put(53, "bed_head_top", from_grid([
        "kkkkkkkkkkkkkkkk",
        "kWwwwwwwwwwwwwWk",
        "kWwwwwWWWWwwwwWk",
        "kWwwWWWWWWWWwwWk",
        "kWwWWWWWWWWWWwWk",
        "kWwwwwwwwwwwwwWk",
        "kvvvvvvvvvvvvvvk",
        "kppppppppppppppk",
        "kRRRRRRRRRRRRRRk",
        "kRRRRRRRRRRRRRRk",
        "krrrrrrrrrrrrrrk",
        "kRRRRRRRRRRRRRRk",
        "kRRRRRRRRRRRRRRk",
        "kRRRRRRRRRRRRRRk",
        "krrrrrrrrrrrrrrk",
        "kRRRRRRRRRRRRRRk",
    ], bed_pal))
    put(54, "bed_foot_top", from_grid([
        "kRRRRRRRRRRRRRRk",
        "kRRRRRRRRRRRRRRk",
        "krrrrrrrrrrrrrrk",
        "kRRRRRRRRRRRRRRk",
        "kRRRRRRRRRRRRRRk",
        "krrrrrrrrrrrrrrk",
        "kRRRRRRRRRRRRRRk",
        "kRRRRRRRRRRRRRRk",
        "kRRRRRRRRRRRRRRk",
        "krrrrrrrrrrrrrrk",
        "kRRRRRRRRRRRRRRk",
        "kRRRRRRRRRRRRRRk",
        "kqqqqqqqqqqqqqqk",
        "khhhhhhhhhhhhhhk",
        "kllmllmmllmllmmk",
        "kkkkkkkkkkkkkkkk",
    ], bed_pal))
    # Rows 3..8 = exact Bed side/end crop! Keep rows 0..2 and 9..15 cleanly filled & opaque.
    put(55, "bed_head_side", from_grid([
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kWWWWWWppppppppp",  # row 3 (top of crop)
        "kWwwwwWRRRRRRRRR",  # row 4
        "kvvvvvvrrrrrrrrr",  # row 5
        "khhhhhhhhhhhhhhh",  # row 6 (oak rail)
        "kllmllmmllmllmml",  # row 7
        "kkkkkkkkkkkkkkkk",  # row 8 (bottom of crop)
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
    ], bed_pal))
    put(56, "bed_foot_side", from_grid([
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "pppppppppppppppk",  # row 3
        "RRRRRRRRRRRRRRRk",  # row 4
        "rrrrrrrrrrrrrrrk",  # row 5
        "hhhhhhhhhhhhhhhk",  # row 6
        "llmllmmllmllmmlk",  # row 7
        "kkkkkkkkkkkkkkkk",  # row 8
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
    ], bed_pal))
    put(57, "bed_head_end", from_grid([
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kWWwwwwwwwwwwWWk",  # row 3
        "kWwwwwWWWWwwwwWk",  # row 4
        "kvvvvvvvvvvvvvvk",  # row 5
        "khhhhhhhhhhhhhhk",  # row 6
        "kllmllmmllmllmmk",  # row 7
        "kkkkkkkkkkkkkkkk",  # row 8
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
    ], bed_pal))
    put(58, "bed_foot_end", from_grid([
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kppppppppppppppk",  # row 3
        "kRRRRRRRRRRRRRRk",  # row 4
        "krrrrrrrrrrrrrrk",  # row 5
        "khhhhhhhhhhhhhhk",  # row 6
        "kllmllmmllmllmmk",  # row 7
        "kkkkkkkkkkkkkkkk",  # row 8
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
        "kkkkkkkkkkkkkkkk",
    ], bed_pal))
    put(59, "bed_underside", from_grid([
        "hlskkkkkkkkkkkkh",  # (0,0,3,3) corner used cleanly for bed legs!
        "lmslmmllmllmllml",
        "sssksssssssssssk",
        "hhhhhhhhhhhhhhhh",
        "llmllmmllmllmmld",
        "dmdmdmdmdmdmdmdk",
        "ssssssssssssssss",
        "hhhhhhhhhhhhhhhh",
        "mmllmmllmmllmmld",
        "mdmdmdmdmdmdmdmk",
        "ssssssssssssssss",
        "hhhhhhhhhhhhhhhh",
        "llmllmmllmllmmld",
        "dmdmdmdmdmdmdmdk",
        "ssssssssssssssss",
        "kkkkkkkkkkkkkkkk",
    ], bed_pal))

    # ── 91–93: Brick Kiln side/top/front (harmonized with Bricks 90) ──
    kiln_pal = dict(brick_pal)
    kiln_pal.update({
        "k": hx("#221C1A"), "r": hx("#423632"), "o": hx("#FF8822"),
        "y": hx("#FFD24A"), "w": hx("#FFF4A0"), "i": hx("#5E6670"),
    })
    put(91, "brick_kiln_side", from_grid([
        "ghhhhhlghhhhhhlg",
        "lmmmmmdgmmmmmmmd",
        "GGGGGGGGGGGGGGGG",
        "hhlgiiiiiiiighhg",
        "mmdgiikkkkiigmmm",
        "GGGGiikrrkiigGGG",
        "ghhhiikrrkiihhlg",
        "lmmmiikrrkiimmmd",
        "GGGGiikrrkiigGGG",
        "hhlgiiiiiiiighhg",
        "mmdgmmmmmmmdgmmm",
        "GGGGGGGGGGGGGGGG",
        "ghhhhhlghhhhhhlg",
        "lmmmmmdgmmmmmmmd",
        "ddddddsgddddddds",
        "GGGGGGGGGGGGGGGG",
    ], kiln_pal))
    put(92, "brick_kiln_top", from_grid([
        "ghhhhhlghhhhhhlg",
        "lmmmgGGGGGGgmmmd",
        "GGGgiiiiiiiigGGG",
        "hhlgikkkkkkighhg",
        "mmdgikrrrrkigmmm",
        "GGGgikrrrrkigGGG",
        "ghhgikrrrrkighhg",
        "lmmgikrrrrkigmmd",
        "GGGgikrrrrkigGGG",
        "hhlgikrrrrkighhg",
        "mmdgikrrrrkigmmm",
        "GGGgikkkkkkigGGG",
        "ghhgiiiiiiiighhg",
        "lmmmgGGGGGGgmmmd",
        "ddddddsgddddddds",
        "GGGGGGGGGGGGGGGG",
    ], kiln_pal))
    put(93, "brick_kiln_front", from_grid([
        "ghhhhhlghhhhhhlg",
        "lmmmmmdgmmmmmmmd",
        "GGGGGGGGGGGGGGGG",
        "hhhlgiiiiiiighhg",
        "mmdgikkkkkkigmmm",
        "GGGgikrrrrkigGGG",
        "ghhgikrorkkighhg",
        "lmmgikroyykigmmd",
        "GGGgikowwykigGGG",
        "hhlgikowwykighhg",
        "mmdgikroorkigmmm",
        "GGGGikrrrrkigGGG",
        "ghhgiikkkkiighhg",
        "lmmgiiiiiiiigmmd",
        "dddsgdddddddsgdd",
        "GGGGGGGGGGGGGGGG",
    ], kiln_pal))

    # ── 94–95: Metalworking Bench side & top (oak + dark steel plate + vise) ──
    mb_pal = dict(plank_pal)
    mb_pal.update({
        "i": hx("#5A636E"), "I": hx("#8C96A4"), "a": hx("#B8C2CE"),
        "r": hx("#2E333B"), "c": hx("#D07640"),
    })
    put(94, "metalworking_bench_side", from_grid([
        "rrrrrrrrrrrrrrrr",
        "raaaaaaaaaaaaaar",
        "rIIIIIIIIIIIIIIr",
        "riiiiiiiiiiiiiir",
        "rrrrrrrrrrrrrrrr",
        "khlkhhmllmllhklk",
        "kmdkhkIaaIkhkmdk",
        "kmdkhkirrikhkmdk",
        "kmdkhkIIIIkhkmdk",
        "khlkssccssskhklk",
        "kmmkhhllmllhkmmk",
        "kmdkllmllmmhkmdk",
        "kmdkmmmdmmdmkmdk",
        "kmdkddddddsdkmdk",
        "kssssssssssssssk",
        "kkkkkkkkkkkkkkkk",
    ], mb_pal))
    put(95, "metalworking_bench_top", from_grid([
        "rrrrrrrrrrrrrrrr",
        "raaaaaaaaaaaaaar",
        "raIIIIraaaIIIIar",
        "raIiiIraaaIiiIar",
        "raIIIIrIIrIIIIar",
        "riiiiiiiiiiiiiir",
        "raIccIraaaIaaIar",
        "raIccIrIIrIiiIar",
        "raIccIraaaIiiIar",
        "riiiiiiiiiiiiiir",
        "raIIIIraaaIIIIar",
        "raIiiIraaaIiiIar",
        "raIIIIrIIrIIIIar",
        "riiiiiiiiiiiiiir",
        "rIIIIIIIIIIIIIIr",
        "rrrrrrrrrrrrrrrr",
    ], mb_pal))

    # ── 133, 134, 146: TNT side/top/bottom ──
    tnt_pal = {
        "k": hx("#421210"), "d": hx("#8C221C"), "m": hx("#C8362A"),
        "l": hx("#E65646"), "h": hx("#FF8872"),
        "W": hx("#F2EEE6"), "w": hx("#D8D2C6"), "t": hx("#262220"),
        "f": hx("#38322E"), "g": hx("#7A7066"),
    }
    put(133, "tnt_side", from_grid([
        "khlkhlkhlkhlkhlk",
        "kmmkmmkmmkmmkmmk",
        "kmmkmmkmmkmmkmmk",
        "kddkddkddkddkddk",
        "kmmkmmkmmkmmkmmk",
        "WWWWWWWWWWWWWWWW",
        "WtttWtwWwtWtttWW",
        "WWtWWttWwtWWtWWW",
        "WWtWWtwtWtWWtWWW",
        "WWtWWtwWttWWtWWW",
        "wwwwwwwwwwwwwwww",
        "kmmkmmkmmkmmkmmk",
        "kmmkmmkmmkmmkmmk",
        "kddkddkddkddkddk",
        "kmmkmmkmmkmmkmmk",
        "kddkddkddkddkddk",
    ], tnt_pal))
    put(134, "tnt_top", from_grid([
        "kkkkkkkkkkkkkkkk",
        "khlmkhlmkhlmkhlm",
        "kmmdkmmdkmmdkmmd",
        "kkkkkkkkkkkkkkkk",
        "khlmkhlfkhlmkhlm",
        "kmmdkmmgfmmmdkmm",
        "kkkkkkfggkkkkkkk",
        "khlmkhgffhlmkhlm",
        "kmmdkmmfgmmdkmmd",
        "kkkkkkkffkkkkkkk",
        "khlmkhlmkhlmkhlm",
        "kmmdkmmdkmmdkmmd",
        "kkkkkkkkkkkkkkkk",
        "khlmkhlmkhlmkhlm",
        "kmmdkmmdkmmdkmmd",
        "kkkkkkkkkkkkkkkk",
    ], tnt_pal))
    put(146, "tnt_bottom", from_grid([
        "kkkkkkkkkkkkkkkk",
        "kmmmkmmmkmmmkmmm",
        "kdddkdddkdddkddd",
        "kkkkkkkkkkkkkkkk",
        "kmmmkmmmkmmmkmmm",
        "kdddkdddkdddkddd",
        "kkkkkkkkkkkkkkkk",
        "kmmmkmmmkmmmkmmm",
        "kdddkdddkdddkddd",
        "kkkkkkkkkkkkkkkk",
        "kmmmkmmmkmmmkmmm",
        "kdddkdddkdddkddd",
        "kkkkkkkkkkkkkkkk",
        "kmmmkmmmkmmmkmmm",
        "kdddkdddkdddkddd",
        "kkkkkkkkkkkkkkkk",
    ], tnt_pal))

    # ── 142–144: Iron, Coal, Diamond storage blocks ──
    put(142, "iron_block", from_grid([
        "swwwwwwwwwwwwwws",
        "whhhhhhhhhhhhhls",
        "whlmmmmmmmmmmlms",
        "whlmkssssssskmms",
        "whlmswlllllhdmms",
        "whlmslwwwwwldmms",
        "whlmslwllllldmms",
        "whlmslwlmmwldmms",
        "whlmslwlmmlldmms",
        "whlmslwlmllldmms",
        "whlmsllllllldmms",
        "whlmsddddddddmms",
        "whlmmmmmmmmmmlms",
        "wlmdmmmmmmmmddms",
        "sddddddddddddddk",
        "kkkkkkkkkkkkkkkk",
    ], metal_pal))
    coal_blk_pal = {
        "k": hx("#121317"), "s": hx("#1E2026"), "d": hx("#2B2E36"),
        "m": hx("#3B3F4A"), "l": hx("#4E5362"), "h": hx("#646B7D"),
    }
    put(143, "coal_block", from_grid([
        "kllllllllllllllk",
        "lhhmmmmmmmkhhmml",
        "lhmhmdmmmmkhmhml",
        "lmmmdmdmmmkmmmml",
        "lmdmmmmmmmkmdmml",
        "lmmmmmdmmmkmmmdk",
        "kssssssssskssssk",
        "lhhmmkhhmmmmmmml",
        "lhmhmkhmhmdmmmml",
        "lmmmmkmmmmmdmmml",
        "lmdmmkmmmdmmmmml",
        "lmmmmkmmmmmmdmmk",
        "lmmddkmmddmmmmmk",
        "kssssksssssssssk",
        "kddddkdddddddddk",
        "kkkkkkkkkkkkkkkk",
    ], coal_blk_pal))
    dia_blk_pal = {
        "k": hx("#1A6674"), "s": hx("#289AA8"), "d": hx("#3CC2CC"),
        "m": hx("#60E0E8"), "l": hx("#96F4F8"), "h": hx("#D2FFFF"),
        "w": hx("#F0FFFF"),
    }
    put(144, "diamond_block", from_grid([
        "kwwwwwwwwwwwwwwk",
        "whhhhhhhhhhhhhls",
        "whlmmmmmmmmmmlms",
        "whlmkssssssskmms",
        "whlmswhhhhhldmms",
        "whlmslwwwwwldmms",
        "whlmslwllllldmms",
        "whlmslwlmmwldmms",
        "whlmslwlmmlldmms",
        "whlmslwlmllldmms",
        "whlmsllllllldmms",
        "whlmsddddddddmms",
        "whlmmmmmmmmmmlms",
        "wlmdmmmmmmmmddms",
        "sddddddddddddddk",
        "kkkkkkkkkkkkkkkk",
    ], dia_blk_pal))

    # ── 145: Wooden Trapdoor (harmonized with Planks 7 + iron hinges) ──
    trap_pal = dict(plank_pal)
    trap_pal.update({"i": hx("#7A8490"), "I": hx("#3D434C"), "a": hx("#B2BCC8")})
    put(145, "wooden_trapdoor", from_grid([
        "kkkkkkkkkkkkkkkk",
        "khhaihhhhhhiahhk",
        "khllIhmllmhIllmk",
        "khdkkkkkkkkkkmdk",
        "khdkhlmllmdhkmdk",
        "khdkmmmdmmdmkmdk",
        "khdksssssssskmdk",
        "khdkkkkkkkkkkmdk",
        "khdkhhhhhhhhkmdk",
        "khdkhlmllmdhkmdk",
        "khdkmmmdmmdmkmdk",
        "khdksssssssskmdk",
        "khdkkkkkkkkkkmdk",
        "khllddddddddllmk",
        "khhaihhhhhhiahhk",
        "kkkkkkkkkkkkkkkk",
    ], trap_pal))

    # ── 12: Tall Grass (airy pointed blades, G > R & G > B, rooted row 15) ──
    put(12, "tall_grass", from_grid([
        "................",
        "................",
        "..H.........H...",
        "..l...H.....l...",
        "..m...l..H..m...",
        "..m...m..l..m...",
        ".Hmd..m.Hm..m.H.",
        ".lmd.Hm.ml.md.l.",
        ".mmd.ml.md.md.m.",
        ".dm..md.m..dm.m.",
        "..m.Hmd.md.dm.d.",
        "..m.lmd.md.md...",
        "..d.dm..dm.dm...",
        "..d.dm..dm.ds...",
        "...sdm..dmsds...",
        "...sdms.dsds....",
    ], grass_pal))

    # ── 51 & 52: Double Tall Grass lower/upper (airy pointed blades, continuous across seam) ──
    put(52, "double_tall_grass_upper", from_grid([
        "................",
        "....H......H....",
        "....l..H...l....",
        "..H.m..l...m.H..",
        "..l.m..m..Hm.l..",
        "..m.m..m..lm.m..",
        "..mHm.Hm..md.m..",
        ".Hlm..lm.Hm..m..",
        ".lmm..md.lm..mH.",
        ".mmd..m..md..ml.",
        ".dm..Hm.Hm..dm..",
        ".dm..lm.lm..dm..",
        "..m..md.md..dm..",
        "..m..md.dm..ms..",
        "..d..dm.dm..ds..",
        "..d..dm.dm..ds..",
    ], grass_pal))
    put(51, "double_tall_grass_lower", from_grid([
        "..d..dm.dm..ds..",
        ".Hm.Hmd.md.Hms..",
        ".lm.lmd.md.lmdH.",
        ".mm.dmm.dm.dmdl.",
        ".dm.dmm.dm.dmmd.",
        ".dm..m..dm..mmd.",
        ".ds..m..dm..dms.",
        "..m..mH.dm..dm..",
        "..m..ml.md..ds..",
        "..d..md.md..ds..",
        "..d..dm.dm..ds..",
        "..s..dm.dm..ds..",
        "...s.dm.dm..s...",
        "...s.dm.ds.s....",
        "...ssdmsds.s....",
        "...ssdmdms.s....",
    ], grass_pal))

    # ── 80: Dead Bush (binary cutout, fuller wild desert twigs) ──
    put(80, "dead_bush", from_grid([
        "................",
        "................",
        "................",
        "........T.......",
        ".T..T...t...T...",
        "..t..t..t..t..T.",
        "..Tt.t.t..t..t..",
        "...t.t.t.tT.t...",
        ".T..tttTt.tt..T.",
        "..tt.tkttt..tt..",
        "...t..tkt..t....",
        "......tktk......",
        "......tkk.......",
        ".......kk.......",
        ".......kk.......",
        "......kttk......",
    ], flora_pal))

    # ── 13: Red Flower (clean poppy, binary cutout) ──
    put(13, "red_flower", from_grid([
        "................",
        "................",
        "................",
        "......cRc.......",
        ".....cRRRc......",
        ".....RRrRR......",
        "......rRr.......",
        ".......g........",
        ".......G..l.....",
        "....l..G.lG.....",
        "....Gl.g.g......",
        ".....g.g........",
        ".......g........",
        ".......d........",
        ".......d........",
        "......ddd.......",
    ], flora_pal))

    # ── 14: Yellow Flower (dandelion, binary cutout) ──
    put(14, "yellow_flower", from_grid([
        "................",
        "................",
        "................",
        "......wYw.......",
        ".....wYYYw......",
        ".....YYyYY......",
        "......yGy.......",
        ".......g........",
        ".......G...l....",
        "....l..G..lG....",
        "....Gl.g.gg.....",
        ".....ggd........",
        ".......d........",
        ".......d........",
        ".......d........",
        "......ddd.......",
    ], flora_pal))

    # ── 28: Sapling (organic layered oak sapling, binary cutout) ──
    put(28, "sapling", from_grid([
        "................",
        ".....lGl..l.....",
        "....lGGGlGGl....",
        "...lGGlGGGGGl...",
        "..lGdgGGGdgGG...",
        "..GGgGGdGggGGl..",
        "...gGdGggdGGg...",
        "....ddgTgdgg....",
        "......tTt.d.....",
        ".....k.Tt.......",
        ".......Tk.......",
        ".......Tk.......",
        "......tTk.......",
        "......tTk.......",
        ".....kTTkk......",
        ".....kk.kk......",
    ], flora_pal))

    # ── 85: Peony (binary cutout, zero semi-alpha fringes) ──
    put(85, "peony", from_grid([
        "................",
        "......LPL.......",
        "....LPPPPPPL....",
        "...LPpLPLPpPL...",
        "...PPpPPpPpPP...",
        "....pPPpPPpp....",
        ".....ppGppG.....",
        "...lG..g..Gl....",
        "..lGGg.g.gGGl...",
        "...ggg.g.ggg....",
        ".......g........",
        ".....l.g.l......",
        ".....GggGG......",
        "......dgd.......",
        ".......d........",
        "......ddd.......",
    ], flora_pal))

    # ── 86: Violet (binary cutout, zero semi-alpha fringes) ──
    put(86, "violet", from_grid([
        "................",
        "................",
        "......uVu.......",
        ".....uVVVu..uV..",
        ".....VVYVV.uVVv.",
        "..uV..vVv...vv..",
        ".uVVv..g...gG...",
        "..vv..gGg.gG....",
        "...Gg..g..g.....",
        "....Gg.g.g......",
        ".....ggggd......",
        ".......gd.......",
        ".......d........",
        ".......d........",
        ".......d........",
        "......ddd.......",
    ], flora_pal))

    # ── 96: Cornflower (binary cutout) ──
    put(96, "cornflower", from_grid([
        "................",
        "................",
        ".....a.B.a......",
        "....aBBbBBa.....",
        ".....bBaBb......",
        "....aBBbBBa.....",
        ".....a.g.a......",
        ".......G........",
        "....l..G..l.....",
        ".....lGgGl......",
        "......ggd.......",
        ".......d........",
        ".......d........",
        ".......d........",
        ".......d........",
        "......ddd.......",
    ], flora_pal))

    # ── 97: Daisy (binary cutout) ──
    put(97, "daisy", from_grid([
        "................",
        "................",
        "......W.W.......",
        "....W.WWW.W.....",
        ".....WWYWW......",
        "....qWYyYWq.....",
        ".....qWWWq......",
        "......qgq.......",
        ".......G...l....",
        "....l..G..lG....",
        "....Gl.g.gg.....",
        ".....ggd........",
        ".......d........",
        ".......d........",
        ".......d........",
        "......ddd.......",
    ], flora_pal))

    # ── 98: Marigold (binary cutout) ──
    put(98, "marigold", from_grid([
        "................",
        "................",
        ".....eOOOe......",
        "....eOOYOOe.....",
        "....OeoYoeO.....",
        ".....ooOoo......",
        "......ogo.......",
        ".......G..l.....",
        "....l..G.lG.....",
        "....Gl.g.g......",
        ".....ggg........",
        ".......d........",
        ".......d........",
        ".......d........",
        ".......d........",
        "......ddd.......",
    ], flora_pal))

    # ── 129: Brittlebush (silver-sage mound + crisp yellow desert daisies) ──
    put(129, "brittlebush", from_grid([
        "................",
        "................",
        "................",
        "....Y.....Y.....",
        "...yYy.S.yYy....",
        "..S.S.sSs.S.S...",
        ".sSsSSlslSSsSs..",
        ".ssSssSSSssSss..",
        "..zssSSsSSssz...",
        "..zsSSszsSSsz...",
        "...zssszsssz....",
        "...zszsTszzz....",
        "....zzTkTzz.....",
        "......kTk.......",
        "......kTk.......",
        ".....kkTkk......",
    ], flora_pal))

    # ── 130: Desert Marigold (clump of bright yellow-gold blooms on silver-green stems) ──
    put(130, "desert_marigold", from_grid([
        "................",
        "................",
        ".....wYw........",
        "....wYYYw..Y....",
        ".....yYy..yYy...",
        "...Y..s...sSs...",
        "..yYy.s...s.....",
        "...sS.sS..s.....",
        "....s..s.s......",
        "....sS.sSs......",
        ".....s.s.s......",
        ".....szszz......",
        "......zsz.......",
        "......zz........",
        "......zz........",
        ".....zzzz.......",
    ], flora_pal))

    # ── 63–69: Carrots stages 0–6 (STRICTLY bottom-anchored inside CropVisualPixels heights!) ──
    carrot_grids = {
        63: [  # height 4 (rows 12..15)
            "................", "................", "................", "................",
            "................", "................", "................", "................",
            "................", "................", "................", "................",
            "......l..l......",
            "......G..G......",
            ".......gg.......",
            "......dCCd......",
        ],
        64: [  # height 6 (rows 10..15)
            "................", "................", "................", "................",
            "................", "................", "................", "................",
            "................", "................",
            ".....l...l......",
            "....lG...Gl.....",
            ".....GG.GG......",
            "......ggg.......",
            ".....dCKCd......",
            "......KCK.......",
        ],
        65: [  # height 7 (rows 9..15)
            "................", "................", "................", "................",
            "................", "................", "................", "................",
            "................",
            "....l..l..l.....",
            "...lG..G..Gl....",
            "....GGgGgGG.....",
            ".....ggggg......",
            "......dgd.......",
            ".....KCHCK......",
            ".....dCCKd......",
        ],
        66: [  # height 9 (rows 7..15)
            "................", "................", "................", "................",
            "................", "................", "................",
            "...l...l...l....",
            "..lG..lG..lG....",
            "...GGlGGG.GG....",
            "....gGGgGGg.....",
            ".....ggdgg......",
            "......dgd.......",
            ".....KCHCK......",
            ".....dCCKd......",
            "......KKK.......",
        ],
        67: [  # height 10 (rows 6..15)
            "................", "................", "................", "................",
            "................", "................",
            "..l...l...l...l.",
            "..Gl.lGl.lGl.lG.",
            "...GGGGGgGGGGG..",
            "....gGGgGGgGg...",
            ".....ggggggg....",
            "......dgggd.....",
            ".....KCHHCK.....",
            "....KCHCCCKd....",
            ".....dCCCKd.....",
            "......KKKK......",
        ],
        68: [  # height 12 (rows 4..15)
            "................", "................", "................", "................",
            "..l...l..l...l..",
            ".lGl.lG..Gl.lGl.",
            "..GG.GGllGG.GG..",
            "..gGGlGGGGlGGg..",
            "...gggggggggg...",
            "....dggdgggd....",
            ".....dggggd.....",
            "....KCHHHCKd....",
            "...KCHCCCCCKd...",
            "....KCHCCCKd....",
            ".....dCCKKd.....",
            "......KKKK......",
        ],
        69: [  # height 14 (rows 2..15)
            "................", "................",
            "..l...l..l...l..",
            ".lGl.lGl.Gl.lGl.",
            ".GGG.GGllGG.GGG.",
            "..gGGlGGGGGlGg..",
            "..gGggGGGGggGg..",
            "...gggggggggg...",
            "....dggggggd....",
            ".....dggggd.....",
            "...KCHHHHHCKd...",
            "...KCHCCCCCKd...",
            "...dCCHCCCKKd...",
            "....KCCHCCKd....",
            ".....dCCKKd.....",
            "......KKKK......",
        ],
    }
    for tid, rows in carrot_grids.items():
        buf = from_grid(rows, flora_pal)
        h = CARROT_HEIGHTS[tid]
        for y in range(16 - h):
            for x in range(16):
                assert buf[(y * 16 + x) * 4 + 3] == 0, f"Carrot {tid} has pixel above row {16-h} at ({x},{y})"
        put(tid, f"carrots_{tid - 63}", buf)

    # ── 70–76: Potatoes stages 0–6 (STRICTLY bottom-anchored inside CropVisualPixels heights!) ──
    potato_grids = {
        70: [  # height 3 (rows 13..15)
            "................", "................", "................", "................",
            "................", "................", "................", "................",
            "................", "................", "................", "................",
            "................",
            "......l..l......",
            "......gGGg......",
            ".......dd.......",
        ],
        71: [  # height 7 (rows 9..15)
            "................", "................", "................", "................",
            "................", "................", "................", "................",
            "................",
            "......l..l......",
            ".....lG..Gl.....",
            "....lGGggGGl....",
            ".....ggGGgg.....",
            "......gddg......",
            ".......dd.......",
            "......dddd......",
        ],
        72: [  # height 8 (rows 8..15)
            "................", "................", "................", "................",
            "................", "................", "................", "................",
            ".....l....l.....",
            "....lGl..lGl....",
            "...lGGG..GGGl...",
            "....gGGggGGg....",
            ".....ggddgg.....",
            "......gddg......",
            ".......dd.......",
            "......dddd......",
        ],
        73: [  # height 9 (rows 7..15)
            "................", "................", "................", "................",
            "................", "................", "................",
            "....l..l..l.....",
            "...lG.lG.lGl....",
            "..lGGGGGGGGGg...",
            "...gGGgGGgGGg...",
            "....ggdggdgg....",
            ".....gddddg.....",
            "......gddg......",
            "......dMMd......",
            ".....mMMMMm.....",
        ],
        74: [  # height 11 (rows 5..15)
            "................", "................", "................", "................",
            "................",
            "...l..l..l..l...",
            "..lG.lG..Gl.Gl..",
            ".lGGGGlGGGlGGGl.",
            "..gGGGgGGgGGGg..",
            "...ggdggggdgg...",
            "....ggddddgg....",
            ".....gddddg.....",
            "......dMMd......",
            "....mMnMMnMm....",
            "....mMMMMMMm....",
            ".....mMmmMm.....",
        ],
        75: [  # height 12 (rows 4..15)
            "................", "................", "................", "................",
            "...l..W..l..l...",
            "..lG.WYW.Gl.Gl..",
            ".lGGGlGlGGGlGGGl",
            "..gGGgGGGGgGGGg.",
            "..gggGGggGGggg..",
            "...ddgddddgdd...",
            "....ddgddgdd....",
            ".....dMMMMd.....",
            "...mMnMMMMnMm...",
            "...mMMMMMMMMm...",
            "....mMMmmMMm....",
            ".....mMmmMm.....",
        ],
        76: [  # height 14 (rows 2..15)
            "................", "................",
            "...W...l...W....",
            "..WYW.lGl.WYW...",
            "..lGGlGGGlGGGl..",
            ".lGGGGGGGGGGGGl.",
            "..gGGgGGggGGgGg.",
            "..gggGGggGGggg..",
            "...dggddddggd...",
            "....ddgddgdd....",
            "...dMnMMMMnMd...",
            "..mMnMMMMMMnMm..",
            "..mMMmMMMMmMMm..",
            "..mMMMMMMMMMMm..",
            "...mMMmmmmMMm...",
            "....mMmmMmMm....",
        ],
    }
    for tid, rows in potato_grids.items():
        buf = from_grid(rows, flora_pal)
        h = POTATO_HEIGHTS[tid]
        for y in range(16 - h):
            for x in range(16):
                assert buf[(y * 16 + x) * 4 + 3] == 0, f"Potato {tid} has pixel above row {16-h} at ({x},{y})"
        put(tid, f"potatoes_{tid - 70}", buf)

    return out


def save_preview(tiles: dict[int, tuple[str, bytearray]], before: bytearray, after: bytearray, atlas_w: int) -> None:
    ordered = sorted(tiles.keys())
    scale = 4
    tp = 16 * scale
    pair_w = tp * 2 + 4
    pad = 8
    cols = 7
    rows = (len(ordered) + cols - 1) // cols
    tw = cols * pair_w + (cols + 1) * pad
    th = rows * tp + (rows + 1) * pad
    canvas = bytearray(bytes((28, 32, 40, 255)) * (tw * th))

    def blit(src: bytearray, sw: int, sx0: int, sy0: int, dx0: int, dy0: int) -> None:
        for py in range(tp):
            sy = sy0 + py // scale
            for px in range(tp):
                sx = sx0 + px // scale
                si = (sy * sw + sx) * 4
                r, g, b, a = src[si], src[si + 1], src[si + 2], src[si + 3]
                di = ((dy0 + py) * tw + (dx0 + px)) * 4
                if a == 0:
                    bg = (58, 64, 74) if ((px // 8 + py // 8) & 1) == 0 else (46, 52, 62)
                    canvas[di : di + 4] = bytes((*bg, 255))
                else:
                    canvas[di : di + 4] = bytes((r, g, b, 255))

    for idx, tid in enumerate(ordered):
        tx = (tid % 16) * 16
        ty = (tid // 16) * 16
        cx = pad + (idx % cols) * (pair_w + pad)
        cy = pad + (idx // cols) * (tp + pad)
        blit(before, atlas_w, tx, ty, cx, cy)
        blit(after, atlas_w, tx, ty, cx + tp + 4, cy)
    write_png_rgba(PREVIEW_PATH, tw, th, canvas)
    print(f"Wrote {PREVIEW_PATH.name} ({tw}x{th}, {len(ordered)} before/after pairs)")


def main() -> None:
    atlas_w, atlas_h, before = read_png_rgba(ATLAS_PATH)
    assert atlas_w == 256 and atlas_h == 256
    stone_base = extract_tile(before, atlas_w, 3)

    tiles = build_tiles(stone_base)
    OUT_DIR.mkdir(parents=True, exist_ok=True)

    ordered = sorted(tiles.keys())
    cols = 14
    rows = (len(ordered) + cols - 1) // cols
    sheet = bytearray(cols * 16 * rows * 16 * 4)
    slots_list = []

    after = bytearray(before)
    for idx, tid in enumerate(ordered):
        name, buf = tiles[tid]
        write_png_rgba(OUT_DIR / f"tile_{tid:03d}_{name}.png", 16, 16, buf)
        sc = idx % cols
        sr = idx // cols
        for ly in range(16):
            si = ly * 64
            di = ((sr * 16 + ly) * (cols * 16) + sc * 16) * 4
            sheet[di : di + 64] = buf[si : si + 64]
            ai = (((tid // 16) * 16 + ly) * atlas_w + (tid % 16) * 16) * 4
            after[ai : ai + 64] = buf[si : si + 64]
        slots_list.append(tid)

    write_png_rgba(SHEET_PATH, cols * 16, rows * 16, sheet)
    MANIFEST_PATH.write_text(json.dumps([{
        "atlas": "terrain",
        "source": f"Content/Artwork/UnifiedTerrain/{SHEET_PATH.name}",
        "columns": cols,
        "rows": rows,
        "slots": slots_list,
    }], indent=2), encoding="utf-8")

    # Verify untouched tiles remain byte-for-byte identical.
    for tid in PRESERVED:
        tx = (tid % 16) * 16
        ty = (tid // 16) * 16
        for ly in range(16):
            s = ((ty + ly) * atlas_w + tx) * 4
            assert before[s : s + 64] == after[s : s + 64], f"Preserved tile {tid} changed!"
            if tid >= 149:
                for lx in range(16):
                    assert after[s + lx * 4 + 3] == 0, f"Vacant tile {tid} not transparent!"

    save_preview(tiles, before, after, atlas_w)
    print(f"Prepared {len(tiles)} unified terrain tiles + manifest (import via Tools/ImportAtlasTiles.ps1).")


if __name__ == "__main__":
    main()
