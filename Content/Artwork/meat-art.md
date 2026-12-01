# Meat item artwork

Source: meat-items-source.png, generated with the built-in imagegen skill.
Tools/ImportMeatTextures.ps1 copies exact nearest-neighbor source pixels into
confirmed-empty item atlas tiles 125-130, in row-major order: raw beef, steak,
raw chicken, cooked chicken, raw mutton, cooked mutton. No terrain pixels or
pre-existing item artwork are changed; the owner's edited sprites are preserved.

Prompt: Transparent retro voxel-game inventory sprite sheet. Exactly TWO columns
and THREE rows of equal square cells, no gutters, text, labels, grid or margins
between cells. Each cell contains one centered crisp 16x16 logical pixel sprite
enlarged nearest-neighbor, with transparent margins around the silhouette. Row1:
left RAW BEEF a red marbled boneless beef cut with pale fat edge; right STEAK the
same cut cooked dark brown with seared marks. Row2: left RAW CHICKEN a small pale
pink plucked chicken breast/thigh cut; right COOKED CHICKEN the same golden brown
roasted chicken cut. Row3: left RAW MUTTON a compact pink-red lamb chop with a
short ivory bone; right COOKED MUTTON a brown cooked lamb chop with a short ivory
bone. Friendly simple non-graphic food icons, 8-color palettes, classic pixel-game
style. Hard edges, no antialiasing, no glow, no halo, no shadows or scenery. Every
space outside the item silhouettes must be fully transparent alpha zero. Distinct
easily readable silhouettes. No whole live animals. Transparent background enabled.
