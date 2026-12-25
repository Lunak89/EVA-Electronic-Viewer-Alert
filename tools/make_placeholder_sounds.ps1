# Erzeugt Platzhalter-Toene fuer EVA (16 Bit, Mono, 22050 Hz) im Ordner sounds\.
# Lunak ersetzt sie spaeter durch eigene Dateien mit gleichem Namen.
param([string]$OutDir = (Join-Path $PSScriptRoot '..\sounds'))

$ErrorActionPreference = 'Stop'
$rate = 22050
if (-not (Test-Path $OutDir)) { New-Item -ItemType Directory -Force -Path $OutDir | Out-Null }

function Add-Tone([System.Collections.Generic.List[double]]$buf, [double]$freq, [double]$dur, [double]$vol) {
    $n = [int]($dur * $rate)
    $attack = [int](0.006 * $rate)
    $release = [int](0.035 * $rate)
    for ($i = 0; $i -lt $n; $i++) {
        $t = $i / $rate
        $env = 1.0
        if ($i -lt $attack) { $env = $i / $attack }
        elseif ($i -gt $n - $release) { $env = ($n - $i) / $release }
        $v = [Math]::Sin(2 * [Math]::PI * $freq * $t) + 0.25 * [Math]::Sin(4 * [Math]::PI * $freq * $t)
        $buf.Add($vol * $env * $v / 1.25)
    }
}

function Add-Silence([System.Collections.Generic.List[double]]$buf, [double]$dur) {
    $n = [int]($dur * $rate)
    for ($i = 0; $i -lt $n; $i++) { $buf.Add(0.0) }
}

function Add-Static([System.Collections.Generic.List[double]]$buf, [double]$dur, [double]$vol) {
    $n = [int]($dur * $rate)
    $rnd = New-Object System.Random 42
    $last = 0.0
    for ($i = 0; $i -lt $n; $i++) {
        $env = [Math]::Sin([Math]::PI * $i / $n)
        $raw = $rnd.NextDouble() * 2 - 1
        $last = 0.6 * $last + 0.4 * $raw
        $buf.Add($vol * $env * $last)
    }
}

function Save-Wav([string]$path, [System.Collections.Generic.List[double]]$buf) {
    $fs = [System.IO.File]::Create($path)
    $w = New-Object System.IO.BinaryWriter($fs)
    $dataLen = $buf.Count * 2
    $w.Write([Text.Encoding]::ASCII.GetBytes('RIFF')); $w.Write([UInt32](36 + $dataLen))
    $w.Write([Text.Encoding]::ASCII.GetBytes('WAVE'))
    $w.Write([Text.Encoding]::ASCII.GetBytes('fmt ')); $w.Write([UInt32]16)
    $w.Write([UInt16]1); $w.Write([UInt16]1); $w.Write([UInt32]$rate); $w.Write([UInt32]($rate * 2))
    $w.Write([UInt16]2); $w.Write([UInt16]16)
    $w.Write([Text.Encoding]::ASCII.GetBytes('data')); $w.Write([UInt32]$dataLen)
    foreach ($s in $buf) {
        $v = [Math]::Max(-1.0, [Math]::Min(1.0, $s))
        $w.Write([Int16]([Math]::Round($v * 32000)))
    }
    $w.Close()
}

# EVA startet: kurzes Funkknacken, dann zwei aufsteigende Toene
$b = New-Object 'System.Collections.Generic.List[double]'
Add-Static $b 0.06 0.25; Add-Silence $b 0.03
Add-Tone $b 660 0.09 0.45; Add-Silence $b 0.04; Add-Tone $b 990 0.16 0.45
Save-Wav (Join-Path $OutDir 'eva_start.wav') $b

# Kanal geht live: Funkrauschen, dann Dreiklang wie eine eingehende Uebertragung
$b = New-Object 'System.Collections.Generic.List[double]'
Add-Static $b 0.14 0.3; Add-Silence $b 0.04
Add-Tone $b 880 0.08 0.5; Add-Silence $b 0.02
Add-Tone $b 1175 0.08 0.5; Add-Silence $b 0.02
Add-Tone $b 1568 0.22 0.5
Save-Wav (Join-Path $OutDir 'live.wav') $b

# Verbindung verloren: absteigend und leiser
$b = New-Object 'System.Collections.Generic.List[double]'
Add-Tone $b 784 0.12 0.35; Add-Silence $b 0.03
Add-Tone $b 523 0.12 0.35; Add-Silence $b 0.03
Add-Tone $b 392 0.2 0.35
Save-Wav (Join-Path $OutDir 'connection_lost.wav') $b

Get-ChildItem $OutDir -Filter *.wav | ForEach-Object { Write-Output ("{0} {1} Bytes" -f $_.Name, $_.Length) }
