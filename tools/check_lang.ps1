# Prueft die Sprachdateien in src\EVA\Lang. build.ps1 ruft das Skript vor dem Bauen auf, Fehler brechen ab.
# Neue Sprache: en.json kopieren (z. B. nach fr.json), Werte uebersetzen, "_language" anpassen.
# Nur ASCII in dieser Datei, Windows PowerShell 5.1 liest sie sonst falsch.
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\EVA'
$errors = New-Object System.Collections.Generic.List[string]

function Read-Lang($file) {
    $map = New-Object 'System.Collections.Generic.Dictionary[string,string]'
    try {
        # ConvertFrom-Json meldet auch doppelte Schluessel
        $json = [IO.File]::ReadAllText($file.FullName) | ConvertFrom-Json
        foreach ($p in $json.PSObject.Properties) { $map[$p.Name] = [string]$p.Value }
    }
    catch { $errors.Add("$($file.Name): kein gueltiges JSON: $($_.Exception.Message)") }
    return $map
}

function Get-Placeholders([string]$text) {
    ([regex]::Matches($text, '\{(\d+)') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique) -join ','
}

# en.json ist die Vorlage und der Rueckfall zur Laufzeit
$reference = Read-Lang (Get-Item (Join-Path $src 'Lang\en.json'))
$files = @(Get-ChildItem (Join-Path $src 'Lang') -Filter *.json)
foreach ($file in $files) {
    $texts = Read-Lang $file
    if ($texts.Count -eq 0) { continue }
    foreach ($key in $reference.Keys) {
        if (-not $texts.ContainsKey($key)) { $errors.Add("$($file.Name): '$key' fehlt"); continue }
        $value = $texts[$key]
        if ([string]::IsNullOrWhiteSpace($value)) { $errors.Add("$($file.Name): '$key' ist leer"); continue }
        $want = Get-Placeholders $reference[$key]
        $have = Get-Placeholders $value
        if ($want -ne $have) { $errors.Add("$($file.Name): '$key' hat Platzhalter {$have}, en.json hat {$want}") }
        elseif ($want) {
            try { [void][string]::Format($value, [object[]](0..9)) }
            catch { $errors.Add("$($file.Name): '$key' hat eine kaputte Klammer") }
        }
    }
    foreach ($key in $texts.Keys) {
        if (-not $reference.ContainsKey($key)) { $errors.Add("$($file.Name): '$key' gibt es in en.json nicht") }
    }
}

# Code: jeder verwendete Schluessel muss existieren, und keine deutschen Texte an der Tabelle vorbei.
# Schluessel erkennt das Skript an ihrer ersten Silbe ("settings.", "error." ...), auch wenn sie indirekt an L.T gehen.
$prefixes = ($reference.Keys | Where-Object { $_.Contains('.') } | ForEach-Object { $_.Split('.')[0] } | Sort-Object -Unique) -join '|'
$keyPattern = '"((?:' + $prefixes + ')\.[a-z0-9_.]+)"'
$umlaut = '"[^"]*[' + [string]::new([char[]](0xE4, 0xF6, 0xFC, 0xC4, 0xD6, 0xDC, 0xDF)) + '][^"]*"'
# SelfTest.cs ist ein Pruefwerkzeug ohne Oberflaeche
$code = Get-ChildItem $src -Recurse -File -Filter *.cs | Where-Object { $_.FullName -notmatch '\\(obj|bin)\\' -and $_.Name -ne 'SelfTest.cs' }
foreach ($file in $code) {
    $n = 0
    foreach ($line in [IO.File]::ReadAllLines($file.FullName)) {
        $n++
        if ($line.Trim().StartsWith('//')) { continue }
        foreach ($m in [regex]::Matches($line, $keyPattern)) {
            $key = $m.Groups[1].Value
            if ($key -match '\.(json|dat|log|png|ico|txt|zip|exe)$') { continue } # Dateinamen wie settings.json
            if (-not $reference.ContainsKey($key)) { $errors.Add("$($file.Name):${n}: Schluessel '$key' fehlt in en.json") }
        }
        # Protokollzeilen bleiben deutsch
        if ($line -cmatch $umlaut -and $line -notmatch 'Log\.') { $errors.Add("$($file.Name):${n}: deutscher Text im Code: $($line.Trim())") }
    }
}

if ($errors.Count -gt 0) {
    $errors | ForEach-Object { Write-Output "SPRACHE: $_" }
    throw "Sprachpruefung fehlgeschlagen ($($errors.Count) Fehler)"
}
Write-Output "Sprachpruefung: $($files.Count) Sprachen, $($reference.Count) Eintraege, in Ordnung"
