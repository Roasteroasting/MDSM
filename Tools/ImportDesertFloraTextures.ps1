$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing

# Terrain tiles 129-132: brittlebush, desert marigold, prickly pear (bare), prickly pear (fruiting)
$terrainSrc = [Drawing.Bitmap]::new((Resolve-Path 'Content/Artwork/desert-flora-terrain-source.png').Path)
$terrainPath = (Resolve-Path 'Content/Blocks/terrain.png').Path
$oldTerrain = [Drawing.Bitmap]::new($terrainPath); $terrainAtlas = $oldTerrain.Clone(); $oldTerrain.Dispose()
$terrainTiles = @(129, 130, 131, 132)
for ($i = 0; $i -lt $terrainTiles.Count; $i++) {
    $tile = $terrainTiles[$i]
    $dx = ($tile % 16) * 16; $dy = [int][Math]::Floor($tile / 16) * 16
    for ($y = 0; $y -lt 16; $y++) {
        for ($x = 0; $x -lt 16; $x++) {
            $terrainAtlas.SetPixel($dx + $x, $dy + $y, $terrainSrc.GetPixel($i * 16 + $x, $y))
        }
    }
}
$terrainSrc.Dispose()
$terrainTmp = "$terrainPath.desertflora.png"
$terrainAtlas.Save($terrainTmp, [Drawing.Imaging.ImageFormat]::Png); $terrainAtlas.Dispose()
Move-Item -LiteralPath $terrainTmp -Destination $terrainPath -Force

# Item tile 131: prickly pear fruit
$itemSrc = [Drawing.Bitmap]::new((Resolve-Path 'Content/Artwork/desert-flora-item-source.png').Path)
$itemPath = (Resolve-Path 'Content/Items/items.png').Path
$oldItems = [Drawing.Bitmap]::new($itemPath); $itemAtlas = $oldItems.Clone(); $oldItems.Dispose()
$itemTile = 131
$idx = ($itemTile % 16) * 16; $idy = [int][Math]::Floor($itemTile / 16) * 16
for ($y = 0; $y -lt 16; $y++) {
    for ($x = 0; $x -lt 16; $x++) {
        $itemAtlas.SetPixel($idx + $x, $idy + $y, $itemSrc.GetPixel($x, $y))
    }
}
$itemSrc.Dispose()
$itemTmp = "$itemPath.desertflora.png"
$itemAtlas.Save($itemTmp, [Drawing.Imaging.ImageFormat]::Png); $itemAtlas.Dispose()
Move-Item -LiteralPath $itemTmp -Destination $itemPath -Force
