# Erzeugt src\EVA\Resources\eva.ico (EVA-Logo in mehreren Groessen, PNG-Eintraege).
# Gleiches Motiv wie Branding.DrawLogo im Programm.
param([string]$OutFile = (Join-Path $PSScriptRoot '..\src\EVA\Resources\eva.ico'))

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-RoundRectPath([System.Drawing.RectangleF]$r, [single]$radius) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [Math]::Max(1, $radius * 2)
    $p.AddArc($r.Left, $r.Top, $d, $d, 180, 90)
    $p.AddArc($r.Right - $d, $r.Top, $d, $d, 270, 90)
    $p.AddArc($r.Right - $d, $r.Bottom - $d, $d, $d, 0, 90)
    $p.AddArc($r.Left, $r.Bottom - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-LogoPng([int]$size) {
    $green = [System.Drawing.Color]::FromArgb(0x39, 0xFF, 0x5A)
    $bg = [System.Drawing.Color]::FromArgb(0x06, 0x14, 0x0A)
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.Clear([System.Drawing.Color]::Transparent)
    $border = [Math]::Max(1.0, $size / 16.0)
    $rect = New-Object System.Drawing.RectangleF(($border / 2), ($border / 2), ($size - $border), ($size - $border))
    $path = New-RoundRectPath $rect ($size * 0.18)
    $g.FillPath((New-Object System.Drawing.SolidBrush($bg)), $path)
    if ($size -ge 32) {
        $g.SetClip($path)
        $line = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(28, $green), 1)
        $step = [Math]::Max(2, [int]($size / 24))
        for ($y = 2; $y -lt $size; $y += $step) { $g.DrawLine($line, 0, $y, $size, $y) }
        $g.ResetClip()
    }
    $g.DrawPath((New-Object System.Drawing.Pen($green, $border)), $path)
    if ($size -ge 48) { $text = 'EVA'; $px = $size * 0.34 } else { $text = 'E'; $px = $size * 0.74 }
    $font = New-Object System.Drawing.Font('Consolas', [single]$px, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = 'Center'
    $sf.LineAlignment = 'Center'
    $g.DrawString($text, $font, (New-Object System.Drawing.SolidBrush($green)), (New-Object System.Drawing.RectangleF(0, ($size * 0.02), $size, $size)), $sf)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return ,$ms.ToArray()
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$images = @()
foreach ($s in $sizes) { $images += ,(New-LogoPng $s) }

$dir = Split-Path -Parent $OutFile
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
$fs = [System.IO.File]::Create($OutFile)
$w = New-Object System.IO.BinaryWriter($fs)
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $b = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$b); $w.Write([byte]$b); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32)
    $w.Write([UInt32]$images[$i].Length); $w.Write([UInt32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $w.Write([byte[]]$img) }
$w.Close()
Write-Output ("Icon geschrieben: " + (Resolve-Path $OutFile) + " (" + (Get-Item $OutFile).Length + " Bytes)")
