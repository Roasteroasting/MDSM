# Ice block artwork

Source generated for `mdsm:ice` (terrain atlas tile `147`, pixels `48,144`..`63,159` in `Content/Blocks/terrain.png`):

- `Content/Artwork/ice-block-source.png`: 1024×1024 orthographic 16×16 pixel-art tile (pale icy sky-blue body, subtle 1-pixel rim shading, diagonal white/cyan glossy shine streaks).
- Downsampled to exact 16×16 texels into slot `147` of `Content/Blocks/terrain.png` using per-cell center sampling with luminance-derived translucent alpha (`min=176`, `max=245`, `avg=200.1`): semi-transparent in-world under `BlendState.NonPremultiplied`, and `>= 176 > 128` everywhere so `AlphaTestEffect` inventory icons, held blocks, and dropped items render intact without cutout holes.
