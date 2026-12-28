param(
    [string]$Configuration = "Release"
)
$ErrorActionPreference = "Stop"

$root = Join-Path $PSScriptRoot ".."
$srcDir = Join-Path $root "src\KL.SlabRebar.Revit2024\bin\x64\$Configuration\net48"
$artifacts = Join-Path $root "artifacts"
New-Item -ItemType Directory -Force -Path $artifacts | Out-Null

$zipPath = Join-Path $artifacts "KL.SlabRebar-3.0.0-preview.1-$Configuration.zip"
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }

Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($srcDir, $zipPath)
$hash = (Get-FileHash -Path $zipPath -Algorithm SHA256).Hash
Set-Content -Path "$zipPath.sha256" -Value "$hash  $(Split-Path $zipPath -Leaf)" -Encoding ASCII
Write-Host "Packaged: $zipPath (SHA256: $hash)"
