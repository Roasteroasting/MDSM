$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
foreach($kind in @('materials','items')){
 $source=[Drawing.Bitmap]::new((Resolve-Path "Content/Artwork/coastal-$kind-source.png").Path)
 $path=if($kind -eq 'materials'){'Content/Blocks/terrain.png'}else{'Content/Items/items.png'}
 $old=[Drawing.Bitmap]::new((Resolve-Path $path).Path);$atlas=$old.Clone();$old.Dispose()
 $columns=if($kind -eq 'materials'){1}else{2};$tiles=if($kind -eq 'materials'){@(99,127,128)}else{@(120,121,122,123,124)}
 for($i=0;$i -lt $tiles.Count;$i++){$tile=$tiles[$i];$col=$i%$columns;$row=[int][Math]::Floor($i/$columns)
  for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 16;$x++){
   $sx=[int][Math]::Floor(($col+($x+.5)/16)*$source.Width/$columns);$sy=[int][Math]::Floor(($row+($y+.5)/16)*$source.Height/3)
   $atlas.SetPixel(($tile%16)*16+$x,[int][Math]::Floor($tile/16)*16+$y,$source.GetPixel($sx,$sy))
  }}
 }
 $source.Dispose();$temp="$path.coastal.png";$atlas.Save($temp,[Drawing.Imaging.ImageFormat]::Png);$atlas.Dispose();Move-Item -LiteralPath $temp -Destination $path -Force
}
