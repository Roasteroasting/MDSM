$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$projectRoot=Split-Path -Parent $PSScriptRoot
$path=Join-Path $projectRoot 'Content/Blocks/terrain.png'
$original=[Drawing.Bitmap]::new($path);$atlas=$original.Clone();$original.Dispose()
$colors=@(@(243,142,52),@(205,80,179),@(111,183,228),@(247,210,63),@(156,206,58),@(244,152,177),@(104,110,117),@(177,182,183),@(58,172,170),@(135,78,198),@(71,99,218),@(145,91,54),@(76,146,65),@(214,64,61),@(56,57,66))
try {
 for($c=0;$c -lt 15;$c++) { $tile=120+$c
  for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 16;$x++){
   $p=$atlas.GetPixel(240+$x,$y)
   $color=[Drawing.Color]::FromArgb($p.A,[int][Math]::Round($p.R*$colors[$c][0]/255),[int][Math]::Round($p.G*$colors[$c][1]/255),[int][Math]::Round($p.B*$colors[$c][2]/255))
   $atlas.SetPixel(($tile%16)*16+$x,[int][Math]::Floor($tile/16)*16+$y,$color)
  }}
 }
 $atlas.Save($path+'.wool.png',[Drawing.Imaging.ImageFormat]::Png)
} finally {$atlas.Dispose()}
Move-Item -LiteralPath ($path+'.wool.png') -Destination $path -Force
