param(
    [string]$RevitVersion = "2024",
    [string]$Configuration = "Release"
)
$ErrorActionPreference = "Stop"

if (Get-Process -Name "Revit" -ErrorAction SilentlyContinue) {
    throw "Please close Autodesk Revit before installing KL Slab Rebar."
}

$srcDir = Join-Path $PSScriptRoot "..\src\KL.SlabRebar.Revit2024\bin\x64\$Configuration\net48"
if (-not (Test-Path (Join-Path $srcDir "KL.SlabRebar.Revit2024.dll"))) {
    throw "Built DLL not found at $srcDir. Run build/Build.ps1 first."
}

$addinsDir = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$RevitVersion"
$pluginDir = Join-Path $addinsDir "KL.SlabRebar"
New-Item -ItemType Directory -Force -Path $pluginDir | Out-Null
Copy-Item -Path (Join-Path $srcDir "*.dll") -Destination $pluginDir -Force

$addinPath = Join-Path $addinsDir "KL.SlabRebar.addin"
$dllFullPath = Join-Path $pluginDir "KL.SlabRebar.Revit2024.dll"
@"
<?xml version="1.0" encoding="utf-8" standalone="no"?>
<RevitAddIns>
  <AddIn Type="Application">
    <Name>KL Slab Rebar 3.0</Name>
    <Assembly>$dllFullPath</Assembly>
    <AddInId>9E4A2B1C-6D7F-4A88-9C10-2E5B7D9F3001</AddInId>
    <FullClassName>KL.SlabRebar.Revit2024.App</FullClassName>
    <VendorId>KLST</VendorId>
    <VendorDescription>KL STRUCTURE — Slab Rebar BIM Suite</VendorDescription>
  </AddIn>
</RevitAddIns>
"@ | Set-Content -Path $addinPath -Encoding UTF8

Write-Host "Installed KL Slab Rebar to $pluginDir and $addinPath"
