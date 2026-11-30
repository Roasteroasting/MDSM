$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
function Import-Tiles($path,$names,$start){
 $old=[Drawing.Bitmap]::new((Resolve-Path $path).Path)
 $atlas=$old.Clone();$old.Dispose()
 for($i=0;$i -lt $names.Length;$i++){
  $source=[Drawing.Bitmap]::new((Resolve-Path "Content/Artwork/$($names[$i])-source.png").Path)
  $tile=$start+$i
  for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 16;$x++){
   $pixel=$source.GetPixel([int][Math]::Floor(($x+.5)*$source.Width/16),[int][Math]::Floor(($y+.5)*$source.Height/16))
   $atlas.SetPixel(($tile%16)*16+$x,[int][Math]::Floor($tile/16)*16+$y,$pixel)
  }}
  $source.Dispose()
 }
 $temp="$path.import.png";$atlas.Save($temp,[Drawing.Imaging.ImageFormat]::Png);$atlas.Dispose()
 Move-Item -LiteralPath $temp -Destination $path -Force
}
Import-Tiles 'Content/Blocks/terrain.png' @('iron-block','coal-block','diamond-block') 142
Import-Tiles 'Content/Items/items.png' @('wooden-door-item','sign-item','solar-panel-item','household-cable-item','outlet-item','light-switch-item','glass-door-item','glass-trapdoor-item') 110
