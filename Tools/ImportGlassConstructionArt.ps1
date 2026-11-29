$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
foreach($entry in @(@('Content/Items/items.png','Content/Artwork/glass-cutter-source.png',109),@('Content/Blocks/terrain.png','Content/Artwork/peony-refreshed-source.png',85),@('Content/Blocks/terrain.png','Content/Artwork/violet-refreshed-source.png',86))){
 $original=[System.Drawing.Bitmap]::new((Resolve-Path $entry[0]).Path)
 $atlas=$original.Clone();$original.Dispose()
 $source=[System.Drawing.Bitmap]::new((Resolve-Path $entry[1]).Path)
 $tile=[int]$entry[2]
 for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 16;$x++){
  $pixel=$source.GetPixel([int][Math]::Floor(($x+.5)*$source.Width/16),[int][Math]::Floor(($y+.5)*$source.Height/16))
  $atlas.SetPixel(($tile%16)*16+$x,[int][Math]::Floor($tile/16)*16+$y,$pixel)
 }}
 $temporary=Join-Path (Get-Location) ($entry[0]+'.import.png')
 $atlas.Save($temporary,[System.Drawing.Imaging.ImageFormat]::Png);$atlas.Dispose();$source.Dispose()
 Move-Item -LiteralPath $temporary -Destination $entry[0] -Force
}
