$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
function Import-Industrial($path,$sourcePath,$tiles,$columns,$rows){
 $old=[Drawing.Bitmap]::new((Resolve-Path $path).Path);$atlas=$old.Clone();$old.Dispose()
 $source=[Drawing.Bitmap]::new((Resolve-Path $sourcePath).Path)
 for($i=0;$i -lt $tiles.Length;$i++){
  $tile=$tiles[$i];$col=$i%$columns;$row=[int][Math]::Floor($i/$columns)
  for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 16;$x++){
   $sx=[int][Math]::Floor(($col+($x+.5)/16)*$source.Width/$columns)
   $sy=[int][Math]::Floor(($row+($y+.5)/16)*$source.Height/$rows)
   $atlas.SetPixel(($tile%16)*16+$x,[int][Math]::Floor($tile/16)*16+$y,$source.GetPixel($sx,$sy))
  }}
 }
 $source.Dispose();$temp="$path.import.png";$atlas.Save($temp,[Drawing.Imaging.ImageFormat]::Png);$atlas.Dispose();Move-Item -LiteralPath $temp -Destination $path -Force
}
Import-Industrial 'Content/Blocks/terrain.png' 'Content/Artwork/industrial-final-materials-source.png' @(117,118,119,120) 2 2
Import-Industrial 'Content/Items/items.png' 'Content/Artwork/steel-ingot-source.png' @(119) 1 1
