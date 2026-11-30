$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
foreach($spec in @(@('Content/Blocks/terrain.png','wooden-trapdoor-block',145),@('Content/Items/items.png','wooden-trapdoor-item',118))){
 $path=$spec[0];$old=[Drawing.Bitmap]::new((Resolve-Path $path).Path);$atlas=$old.Clone();$old.Dispose()
 $source=[Drawing.Bitmap]::new((Resolve-Path "Content/Artwork/$($spec[1])-source.png").Path);$tile=[int]$spec[2]
 for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 16;$x++){$atlas.SetPixel(($tile%16)*16+$x,[int][Math]::Floor($tile/16)*16+$y,$source.GetPixel([int][Math]::Floor(($x+.5)*$source.Width/16),[int][Math]::Floor(($y+.5)*$source.Height/16)))}}
 $source.Dispose();$temp="$path.import.png";$atlas.Save($temp,[Drawing.Imaging.ImageFormat]::Png);$atlas.Dispose();Move-Item -LiteralPath $temp -Destination $path -Force
}
