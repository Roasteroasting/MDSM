$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$old=[System.Drawing.Bitmap]::new((Resolve-Path Content/Blocks/terrain.png).Path)
$atlas=$old.Clone();$old.Dispose()
$names=@('bulb','wall','ceiling','lantern','outlet')
for($i=0;$i -lt $names.Count;$i++){
 $source=[System.Drawing.Bitmap]::new((Resolve-Path "Content/Artwork/household-$($names[$i])-source.png").Path)
 $tile=135+$i
 for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 16;$x++){
  $pixel=$source.GetPixel([int][Math]::Floor(($x+.5)*$source.Width/16),[int][Math]::Floor(($y+.5)*$source.Height/16))
  $atlas.SetPixel(($tile%16)*16+$x,[int][Math]::Floor($tile/16)*16+$y,$pixel)
 }}
 $source.Dispose()
}
$temporary=Join-Path (Get-Location) 'Content/Blocks/terrain.household-import.png'
$atlas.Save($temporary,[System.Drawing.Imaging.ImageFormat]::Png);$atlas.Dispose()
Move-Item -LiteralPath $temporary -Destination Content/Blocks/terrain.png -Force
