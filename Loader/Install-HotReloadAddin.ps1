param(
    [switch]$Disable,
    [string]$Configuration = "Debug",
    [string]$RevitYear = "2024"
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$addinDir = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$RevitYear"
$addinPath = Join-Path $addinDir "KStruct.addin"
$targetDll = Join-Path $repoRoot "bin\$Configuration\KStruct.dll"
$loaderProj = Join-Path $PSScriptRoot "KStruct.Loader.csproj"
$loaderDll = Join-Path $repoRoot "bin\Loader\KStruct.Loader.dll"
$targetConfig = Join-Path $repoRoot "bin\Loader\kstruct-target.txt"

New-Item -ItemType Directory -Force -Path $addinDir | Out-Null

if ($Disable) {
    $xml = @"
<?xml version="1.0" encoding="utf-8"?>
<RevitAddIns>
  <AddIn Type="Application">
    <Name>KStruct</Name>
    <Assembly>$targetDll</Assembly>
    <AddInId>A1B2C3D4-E5F6-4789-ABCD-EF0123456789</AddInId>
    <FullClassName>SDK_HD.KStruct.App</FullClassName>
    <VendorId>KSTR</VendorId>
    <VendorDescription>KStruct - Structural Rebar &amp; Documentation for Revit</VendorDescription>
  </AddIn>
</RevitAddIns>
"@
    Set-Content -Path $addinPath -Value $xml -Encoding UTF8
    Write-Host "Disabled Hot-Reload. KStruct.addin now points directly to: $targetDll" -ForegroundColor Yellow
    exit 0
}

Write-Host "Building KStruct.Loader..." -ForegroundColor Cyan
dotnet build $loaderProj -c Release
if ($LASTEXITCODE -ne 0) { throw "Failed to build KStruct.Loader.csproj" }

Set-Content -Path $targetConfig -Value $targetDll -Encoding UTF8

$xml = @"
<?xml version="1.0" encoding="utf-8"?>
<RevitAddIns>
  <AddIn Type="Application">
    <Name>KStruct</Name>
    <Assembly>$loaderDll</Assembly>
    <AddInId>A1B2C3D4-E5F6-4789-ABCD-EF0123456789</AddInId>
    <FullClassName>SDK_HD.KStruct.Loader.HotReloadApp</FullClassName>
    <VendorId>KSTR</VendorId>
    <VendorDescription>KStruct - Hot-Reload Loader for Revit $RevitYear</VendorDescription>
  </AddIn>
</RevitAddIns>
"@
Set-Content -Path $addinPath -Value $xml -Encoding UTF8

Write-Host "Installed KStruct Hot-Reload Loader successfully!" -ForegroundColor Green
Write-Host "  Addin : $addinPath"
Write-Host "  Loader: $loaderDll"
Write-Host "  Target: $targetDll"
Write-Host "Restart Revit $RevitYear once to activate Hot-Reload. After that, rebuild KStruct.csproj anytime without closing Revit!" -ForegroundColor Cyan
