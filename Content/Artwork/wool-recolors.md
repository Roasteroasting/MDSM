# Wool and carpet colors

The user requested recolors of the existing white wool, preserving its pattern.
No replacement artwork was generated. `Tools/RecolorWool.ps1` reads terrain tile
15 and multiplies each RGB channel by the corresponding existing dye-palette
channel divided by 255, rounded to the nearest integer. Alpha and pixel positions
are unchanged. White continues using tile 15 unchanged; the other fifteen colors
occupy terrain tiles 120–134 in DyeColor order (Orange through Black).

Wool cubes and carpets share these actual atlas tiles. No texture recoloring or
artwork generation occurs at runtime. The importer clones the original bitmap
to preserve all pixels outside the new tiles, including transparent RGB.
