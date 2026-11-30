$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$path='Content/Blocks/terrain.png';$old=[Drawing.Bitmap]::new((Resolve-Path $path).Path);$atlas=$old.Clone();$old.Dispose()
$source=[Drawing.Bitmap]::new((Resolve-Path 'Content/Artwork/battery-terminals-source.png').Path)
for($i=0;$i -lt 6;$i++){$tile=121+$i;$col=$i%2;$row=[int][Math]::Floor($i/2)
 for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 16;$x++){
  $sx=[int][Math]::Floor(($col+($x+.5)/16)*$source.Width/2);$sy=[int][Math]::Floor(($row+($y+.5)/16)*$source.Height/3)
  $atlas.SetPixel(($tile%16)*16+$x,[int][Math]::Floor($tile/16)*16+$y,$source.GetPixel($sx,$sy))
 }}
}
$source.Dispose();$atlas.Save('Content/Blocks/terrain.terminals.png',[Drawing.Imaging.ImageFormat]::Png);$atlas.Dispose();Move-Item -LiteralPath 'Content/Blocks/terrain.terminals.png' -Destination $path -Force
