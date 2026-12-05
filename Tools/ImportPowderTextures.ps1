$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$atlasPath = Join-Path $root 'Content\Items\items.png'

$orig = [System.Drawing.Bitmap]::FromFile($atlasPath)
$atlas = New-Object System.Drawing.Bitmap($orig.Width, $orig.Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($atlas)
$g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
$g.DrawImage($orig, 0, 0, $orig.Width, $orig.Height)
$g.Dispose()
$orig.Dispose()

$imports = @(
    @{ Slot = 133; File = 'Content\Artwork\flint-dust-item-source.png'; Name = 'Flint Dust' },
    @{ Slot = 134; File = 'Content\Artwork\gunpowder-item-source.png'; Name = 'Gunpowder' }
)

foreach ($entry in $imports) {
    $srcPath = Join-Path $root $entry.File
    $src = [System.Drawing.Bitmap]::FromFile($srcPath)
    $slot = $entry.Slot
    $ox = ($slot % 16) * 16
    $oy = [int]([math]::Floor($slot / 16)) * 16
    for ($y = 0; $y -lt 16; $y++) {
        for ($x = 0; $x -lt 16; $x++) {
            $atlas.SetPixel($ox + $x, $oy + $y, $src.GetPixel($x, $y))
        }
    }
    $src.Dispose()
    Write-Host "Imported $($entry.Name) icon into Content\Items\items.png slot $slot ($ox,$oy)."
}

$atlas.Save($atlasPath, [System.Drawing.Imaging.ImageFormat]::Png)
$atlas.Dispose()
