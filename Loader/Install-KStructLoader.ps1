param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [string]$TargetDll = '',
    [string]$RevitVersion = '2024',
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$loaderProject = Join-Path $PSScriptRoot 'KStruct.Loader.csproj'

if ([string]::IsNullOrWhiteSpace($TargetDll)) {
    $TargetDll = Join-Path $repoRoot ("bin\$Configuration\KStruct.dll")
}
$TargetDll = [IO.Path]::GetFullPath($TargetDll)

if (-not $SkipBuild) {
    dotnet build $loaderProject -c $Configuration
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }
}

$builtLoaderDll = Join-Path $repoRoot ("bin\$Configuration\Loader\KStruct.Loader.dll")
if (-not (Test-Path -LiteralPath $builtLoaderDll -PathType Leaf)) {
    throw "Built KStruct.Loader.dll was not found: $builtLoaderDll"
}

$installDir = Join-Path $env:APPDATA 'KStruct\Loader'
New-Item -ItemType Directory -Path $installDir -Force | Out-Null
$installedLoaderDll = Join-Path $installDir 'KStruct.Loader.dll'

$needCopy = $true
if (Test-Path -LiteralPath $installedLoaderDll -PathType Leaf) {
    $srcHash = (Get-FileHash -LiteralPath $builtLoaderDll -Algorithm SHA256).Hash
    $dstHash = (Get-FileHash -LiteralPath $installedLoaderDll -Algorithm SHA256).Hash
    if ($srcHash -eq $dstHash) {
        $needCopy = $false
    }
}

if ($needCopy) {
    try {
        Copy-Item -LiteralPath $builtLoaderDll -Destination $installedLoaderDll -Force
    }
    catch {
        throw "Could not update $installedLoaderDll (close Revit once to install or upgrade KStruct.Loader.dll). Original error: $($_.Exception.Message)"
    }
}

$configPath = Join-Path $installDir 'KStruct.Loader.config.json'
$configJson = @{
    targetDll = $TargetDll
} | ConvertTo-Json
Set-Content -LiteralPath $configPath -Value $configJson -Encoding UTF8

$addinDir = Join-Path $env:APPDATA ("Autodesk\Revit\Addins\$RevitVersion")
New-Item -ItemType Directory -Path $addinDir -Force | Out-Null
$addinPath = Join-Path $addinDir 'KStruct.addin'

if (Test-Path -LiteralPath $addinPath -PathType Leaf) {
    $existingContent = Get-Content -LiteralPath $addinPath -Raw
    if ($existingContent -notmatch 'SDK_HD\.KStruct\.Loader\.LoaderApp') {
        $backupPath = $addinPath + '.bak-' + (Get-Date -Format 'yyyyMMdd-HHmmss')
        Copy-Item -LiteralPath $addinPath -Destination $backupPath -Force
        Write-Host "Backed up previous KStruct.addin to: $backupPath"
    }
}

$addinXml = @"
<?xml version="1.0" encoding="utf-8"?>
<RevitAddIns>
  <AddIn Type="Application">
    <Name>KStruct (Hot-Reload Loader)</Name>
    <Assembly>$installedLoaderDll</Assembly>
    <AddInId>9B5B7B8E-3F4C-4F0F-9D2B-7E8C2A1D4B61</AddInId>
    <FullClassName>SDK_HD.KStruct.Loader.LoaderApp</FullClassName>
    <VendorId>KSTRUCT</VendorId>
    <VendorDescription>KStruct Hot-Reload Loader for Revit $RevitVersion</VendorDescription>
  </AddIn>
</RevitAddIns>
"@

Set-Content -LiteralPath $addinPath -Value $addinXml -Encoding UTF8

Write-Host "Installed KStruct Hot-Reload Loader:"
Write-Host "  Loader DLL : $installedLoaderDll"
Write-Host "  Target DLL : $TargetDll"
Write-Host "  Manifest   : $addinPath"
Write-Host "Restart Revit once to activate the loader. After that, you can rebuild KStruct.dll without closing Revit."
