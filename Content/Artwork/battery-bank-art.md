# Battery-bank terminal artwork

Generated with the built-in imagegen skill/tool. Source: `battery-terminals-source.png`.
Six 16x16 atlas crops sample exact nearest-neighbor source pixels in a 2x3 sheet;
`Tools/ImportBatteryTerminalTextures.ps1` is the reproducible importer. Only terrain
tiles 121-126 are replaced. No procedural painting or new item sprites are used.

Prompt: A production pixel-art voxel-game material texture source sheet, exactly
two columns and three rows, no gaps, perspective, text labels or watermark. Each
square is an opaque 16x16-style pixel-art full-block face with restrained charcoal,
steel, copper and ceramic colors. Reading order: plain charcoal battery case with
rivets and no terminals; same case with exactly one centered red positive terminal
and cream plus; same case with exactly one centered blue negative terminal and
cream minus; steel utility cable socket; steel panel with exactly one red positive
terminal and plus; steel panel with exactly one blue negative terminal and minus.

The battery renders positive on its facing side and negative on the opposite side;
all four remaining faces use the plain case. The panel has matching opposite
polarity faces, utility sockets on top/bottom, and shared plain steel sides. World,
inventory, held and dropped cubes use the same face mapping. Supporting sources
remain here in Artwork rather than runtime atlas directories.
