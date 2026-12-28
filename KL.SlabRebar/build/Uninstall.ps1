param(
    [string]$RevitVersion = "2024"
)
$ErrorActionPreference = "Stop"

$addinsDir = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$RevitVersion"
$pluginDir = Join-Path $addinsDir "KL.SlabRebar"
$addinPath = Join-Path $addinsDir "KL.SlabRebar.addin"

if (Test-Path $addinPath) { Remove-Item $addinPath -Force }
if (Test-Path $pluginDir) { Remove-Item $pluginDir -Recurse -Force }
Write-Host "Uninstalled KL Slab Rebar from Revit $RevitVersion add-ins directory."
