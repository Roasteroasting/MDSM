$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$projectRoot=Split-Path -Parent $PSScriptRoot
$atlas=[Drawing.Bitmap]::new(32,16,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
try {
    $sources=@('creative-search-source.png','creative-backpack-source.png')
    for($tile=0;$tile -lt $sources.Count;$tile++) {
        $source=[Drawing.Bitmap]::new((Join-Path $projectRoot ('Content/Artwork/'+$sources[$tile])))
        try {
            for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 16;$x++){
                $sx=[int][Math]::Floor(($x+.5)*$source.Width/16)
                $sy=[int][Math]::Floor(($y+.5)*$source.Height/16)
                $atlas.SetPixel($tile*16+$x,$y,$source.GetPixel($sx,$sy))
            }}
        } finally {$source.Dispose()}
    }
    $atlas.Save((Join-Path $projectRoot 'Content/UI/creative-tabs.png'),[Drawing.Imaging.ImageFormat]::Png)
} finally {$atlas.Dispose()}
