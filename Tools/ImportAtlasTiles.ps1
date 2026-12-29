<#
.SYNOPSIS
    Reusable 16x16 tile importer for MDSM PNG texture atlases.

.DESCRIPTION
    Imports one or more 16x16 (or upscaled) source images or sprite sheets into
    a target PNG atlas (Content/Blocks/terrain.png, Content/Items/items.png, or
    any custom atlas path) using exact nearest-neighbor sampling while
    preserving all untouched tiles.

.EXAMPLE
    # Single tile into items.png slot 133:
    powershell -ExecutionPolicy Bypass -File Tools/ImportAtlasTiles.ps1 -Atlas items -Source Content/Artwork/flint-dust-item-source.png -Slots 133

.EXAMPLE
    # 4x1 sprite sheet into terrain.png slots 129-132:
    powershell -ExecutionPolicy Bypass -File Tools/ImportAtlasTiles.ps1 -Atlas terrain -Source Content/Artwork/desert-flora-terrain-source.png -Columns 4 -Rows 1 -Slots 129,130,131,132

.EXAMPLE
    # 2x3 sprite sheet into 6 consecutive slots starting at 125:
    powershell -ExecutionPolicy Bypass -File Tools/ImportAtlasTiles.ps1 -Atlas items -Source Content/Artwork/meat-items-source.png -Columns 2 -Rows 3 -FirstSlot 125 -Count 6
#>
[CmdletBinding(DefaultParameterSetName = 'Slots')]
param(
    [Parameter(Mandatory = $true, ParameterSetName = 'Slots')]
    [Parameter(Mandatory = $true, ParameterSetName = 'Range')]
    [string]$Atlas,

    [Parameter(Mandatory = $true, ParameterSetName = 'Slots')]
    [Parameter(Mandatory = $true, ParameterSetName = 'Range')]
    [string]$Source,

    [Parameter(Mandatory = $true, ParameterSetName = 'Slots')]
    [int[]]$Slots,

    [Parameter(Mandatory = $true, ParameterSetName = 'Range')]
    [int]$FirstSlot,

    [Parameter(ParameterSetName = 'Range')]
    [int]$Count = 1,

    [Parameter(ParameterSetName = 'Slots')]
    [Parameter(ParameterSetName = 'Range')]
    [int]$Columns = 1,

    [Parameter(ParameterSetName = 'Slots')]
    [Parameter(ParameterSetName = 'Range')]
    [int]$Rows = 1,

    [Parameter(ParameterSetName = 'Slots')]
    [Parameter(ParameterSetName = 'Range')]
    [int]$AlphaCutout = -1,

    [Parameter(Mandatory = $true, ParameterSetName = 'Manifest')]
    [string]$Manifest
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$projectRoot = Split-Path -Parent $PSScriptRoot

function Resolve-RepoPath([string]$PathValue) {
    if ([System.IO.Path]::IsPathRooted($PathValue)) { return $PathValue }
    return (Join-Path $projectRoot $PathValue)
}

function Resolve-AtlasPath([string]$AtlasName) {
    switch ($AtlasName.ToLowerInvariant()) {
        'terrain'   { return (Join-Path $projectRoot 'Content\Blocks\terrain.png') }
        'terrain-2' { return (Join-Path $projectRoot 'Content\Blocks\terrain-2.png') }
        'terrain2'  { return (Join-Path $projectRoot 'Content\Blocks\terrain-2.png') }
        'blocks'    { return (Join-Path $projectRoot 'Content\Blocks\terrain.png') }
        'items'   { return (Join-Path $projectRoot 'Content\Items\items.png') }
        'items-2' { return (Join-Path $projectRoot 'Content\Items\items-2.png') }
        'items2'  { return (Join-Path $projectRoot 'Content\Items\items-2.png') }
        default   { return (Resolve-RepoPath $AtlasName) }
    }
}

function Invoke-TileImport {
    param(
        [string]$AtlasPath,
        [string]$SourcePath,
        [int[]]$TargetSlots,
        [int]$Cols,
        [int]$RowCount,
        [int]$Cutout,
        [object[]]$SourceCells = $null
    )

    if (-not (Test-Path -LiteralPath $AtlasPath)) { throw "Target atlas not found: $AtlasPath" }
    if (-not (Test-Path -LiteralPath $SourcePath)) { throw "Source artwork not found: $SourcePath" }
    if ($Cols -lt 1 -or $RowCount -lt 1) { throw "Columns and Rows must be >= 1." }
    if ($TargetSlots.Count -eq 0) { throw "At least one target slot is required." }

    $orig = [System.Drawing.Bitmap]::FromFile($AtlasPath)
    $atlas = $orig.Clone([System.Drawing.Rectangle]::new(0, 0, $orig.Width, $orig.Height), [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $orig.Dispose()

    # Note: 256 satisfies (256-1)%17==0 (15*17=255), so exclude packed 16px-multiple atlases explicitly.
    $gridded = ($atlas.Width % 16 -ne 0) -and (($atlas.Width - 1) % 17 -eq 0) -and (($atlas.Height - 1) % 17 -eq 0) -and ($atlas.Width -gt 1) -and ($atlas.Height -gt 1)
    if ($gridded) {
        $margin = 1
        $stride = 17
        $atlasCols = [int](($atlas.Width - 1) / 17)
        $atlasRows = [int](($atlas.Height - 1) / 17)
    } else {
        $margin = 0
        $stride = 16
        $atlasCols = [int]($atlas.Width / 16)
        $atlasRows = [int]($atlas.Height / 16)
    }
    $maxSlots = $atlasCols * $atlasRows
    $src = [System.Drawing.Bitmap]::FromFile($SourcePath)

    try {
        for ($i = 0; $i -lt $TargetSlots.Count; $i++) {
            $slot = $TargetSlots[$i]
            if ($slot -lt 0 -or $slot -ge $maxSlots) {
                throw "Slot $slot is out of range for $AtlasPath (0..$($maxSlots - 1))."
            }

            if ($null -ne $SourceCells) {
                $col = [int]$SourceCells[$i][0]
                $row = [int]$SourceCells[$i][1]
            } else {
                $col = $i % $Cols
                $row = [int][Math]::Floor($i / $Cols)
            }

            $ox = $margin + ($slot % $atlasCols) * $stride
            $oy = $margin + [int][Math]::Floor($slot / $atlasCols) * $stride

            for ($y = 0; $y -lt 16; $y++) {
                for ($x = 0; $x -lt 16; $x++) {
                    $sx = [int][Math]::Floor(($col + ($x + 0.5) / 16.0) * $src.Width / $Cols)
                    $sy = [int][Math]::Floor(($row + ($y + 0.5) / 16.0) * $src.Height / $RowCount)
                    $sx = [Math]::Min([Math]::Max($sx, 0), $src.Width - 1)
                    $sy = [Math]::Min([Math]::Max($sy, 0), $src.Height - 1)
                    $c = $src.GetPixel($sx, $sy)
                    if ($Cutout -ge 0) {
                        if ($c.A -lt $Cutout) { $c = [System.Drawing.Color]::Transparent }
                        else { $c = [System.Drawing.Color]::FromArgb(255, $c.R, $c.G, $c.B) }
                    }
                    $atlas.SetPixel($ox + $x, $oy + $y, $c)
                }
            }
            Write-Host "Imported cell ($col,$row) of $(Split-Path -Leaf $SourcePath) -> $(Split-Path -Leaf $AtlasPath) slot $slot ($ox,$oy)."
        }

        $tempPath = "$AtlasPath.import.tmp.png"
        $atlas.Save($tempPath, [System.Drawing.Imaging.ImageFormat]::Png)
    } finally {
        $src.Dispose()
        $atlas.Dispose()
    }

    Move-Item -LiteralPath $tempPath -Destination $AtlasPath -Force
}

if ($PSCmdlet.ParameterSetName -eq 'Manifest') {
    $manifestPath = Resolve-RepoPath $Manifest
    $entries = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    foreach ($entry in $entries) {
        $targetSlots = if ($null -ne $entry.slots) {
            [int[]]$entry.slots
        } else {
            $c = if ($null -ne $entry.count) { [int]$entry.count } else { 1 }
            @(for ($k = 0; $k -lt $c; $k++) { [int]$entry.firstSlot + $k })
        }
        $cols = if ($null -ne $entry.columns) { [int]$entry.columns } else { 1 }
        $rows = if ($null -ne $entry.rows) { [int]$entry.rows } else { 1 }
        $cutout = if ($null -ne $entry.alphaCutout) { [int]$entry.alphaCutout } else { -1 }
        Invoke-TileImport -AtlasPath (Resolve-AtlasPath $entry.atlas) `
            -SourcePath (Resolve-RepoPath $entry.source) `
            -TargetSlots $targetSlots `
            -Cols $cols -RowCount $rows -Cutout $cutout `
            -SourceCells $entry.sourceCells
    }
} else {
    $targetSlots = if ($PSCmdlet.ParameterSetName -eq 'Range') {
        @(for ($k = 0; $k -lt $Count; $k++) { $FirstSlot + $k })
    } else {
        $Slots
    }
    Invoke-TileImport -AtlasPath (Resolve-AtlasPath $Atlas) `
        -SourcePath (Resolve-RepoPath $Source) `
        -TargetSlots $targetSlots `
        -Cols $Columns -RowCount $Rows -Cutout $AlphaCutout
}
