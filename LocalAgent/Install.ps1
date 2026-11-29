$ErrorActionPreference = 'Stop'
$root = 'C:\KStructAgent'
$source = Join-Path $PSScriptRoot 'Extensions\KStructAutoTest.extension'
if (!(Test-Path $source -PathType Container)) { throw 'Extension source missing. Extract the complete branch ZIP first.' }
if (Get-Process Revit -ErrorAction SilentlyContinue) { throw 'Close Revit before installing the extension.' }
foreach ($name in @('Extensions','TestModels','TestResults','Builds','Logs','Jobs','Backup')) {
    New-Item -ItemType Directory -Path (Join-Path $root $name) -Force | Out-Null
}
$dest = Join-Path $root 'Extensions\KStructAutoTest.extension'
if (Test-Path $dest) {
    $backup = Join-Path $root ('Backup\KStructAutoTest-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
    Copy-Item $dest $backup -Recurse
}
Copy-Item $source (Join-Path $root 'Extensions') -Recurse -Force
Write-Host "Installed extension at $dest"
Write-Host 'In pyRevit Settings, add C:\KStructAgent\Extensions as a custom extension directory, then reload.'
if (Get-Command pyrevit -ErrorAction SilentlyContinue) { pyrevit env } else { Write-Warning 'pyRevit CLI not on PATH; verify pyRevit is installed for Revit 2024.' }
