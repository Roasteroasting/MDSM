# Cherry blossom leaves artwork

Source generated for `mdsm:cherry_leaves` (terrain atlas tile `148`, pixels `64,144`..`79,159` in `Content/Blocks/terrain.png`):

- `Content/Artwork/cherry-leaves-source.png`: 1024×1024 orthographic 16×16 pixel-art tile (clustered sakura pink, rose-blush, dusty-rose, and pale petal-white highlights over scattered `#00FF00` cutout gaps).
- Center-sampled to exact 16×16 RGBA with binary alpha (`A = 255` solid blossom clusters, `A = 0` cutout gaps; zero semi-transparent stray pixels) and imported via `Tools/ImportAtlasTiles.ps1` into slot `148`.
- Subtle per-block blush-pink / sakura-pink / pale-white variation is applied via RGB565 tint in `ChunkMeshBuilder.CherryLeafColor`; Fast graphics fills cutout gaps with deep rose backing `(92, 42, 62)` in `SeasonalArtwork.cs`.
