# Baut EVA (Release) und packt dist\EVA-<Version>.zip zum Weitergeben.
# Aufruf: powershell -ExecutionPolicy Bypass -File build.ps1
param([string]$Configuration = 'Release')

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$proj = Join-Path $root 'src\EVA\EVA.csproj'

if (-not (Test-Path (Join-Path $root 'src\EVA\Resources\eva.ico'))) {
    & (Join-Path $root 'tools\make_icon.ps1')
}
if (-not (Test-Path (Join-Path $root 'sounds\live.wav'))) {
    & (Join-Path $root 'tools\make_placeholder_sounds.ps1')
}

# Fehlt eine Uebersetzung oder ein Textschluessel, bricht das Bauen hier ab
& (Join-Path $root 'tools\check_lang.ps1')

dotnet build $proj -c $Configuration --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw 'Build fehlgeschlagen' }

$out = Join-Path $root "src\EVA\bin\$Configuration\net48"
$exe = Join-Path $out 'EVA.exe'
$version = (Get-Item $exe).VersionInfo.FileVersion
$version = ($version -split '\.')[0..2] -join '.'

$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$zip = Join-Path $dist "EVA-$version.zip"
if (Test-Path $zip) { Remove-Item $zip }

# ZIP mit Schraegstrichen in den Pfaden (Compress-Archive in PowerShell 5.1 nutzt Backslashes)
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$files = @(
    @{ Src = $exe; Name = 'EVA.exe' },
    @{ Src = (Join-Path $out 'EVA.exe.config'); Name = 'EVA.exe.config' },
    @{ Src = (Join-Path $root 'docs\LIESMICH.txt'); Name = 'LIESMICH.txt' }
)
foreach ($f in Get-ChildItem (Join-Path $out 'sounds') -File) {
    $files += @{ Src = $f.FullName; Name = 'sounds/' + $f.Name }
}
$archive = [System.IO.Compression.ZipFile]::Open($zip, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($f in $files) {
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $f.Src, $f.Name, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
}
finally {
    $archive.Dispose()
}
Write-Output ("Fertig: " + $zip + " (" + [Math]::Round((Get-Item $zip).Length / 1KB) + " KB)")
