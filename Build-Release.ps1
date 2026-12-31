param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[0-9A-Za-z][0-9A-Za-z.+-]*$')]
    [string]$Version,
    [string]$RevitInstallDir = "C:\Program Files\Autodesk\Revit 2024",
    [switch]$Activate
)

$ErrorActionPreference = 'Stop'

$worktree = (& git -C $PSScriptRoot status --porcelain)
if ($LASTEXITCODE -ne 0) { throw 'Unable to inspect Git worktree state.' }
if (-not [string]::IsNullOrWhiteSpace(($worktree -join "`n"))) {
    throw 'Commit or otherwise clean the worktree before creating a release so its manifest identifies the exact source.'
}

if (-not (Test-Path -LiteralPath (Join-Path $RevitInstallDir 'RevitAPI.dll') -PathType Leaf)) {
    throw "RevitAPI.dll not found under: $RevitInstallDir"
}
if ($Activate -and @(Get-Process -Name Revit -ErrorAction SilentlyContinue).Count -gt 0) {
    throw 'Close Revit before activating a versioned KStruct release.'
}

$solution = Join-Path $PSScriptRoot 'KStruct.sln'
$projects = @(
    'tests\FootingPreferences\FootingPreferences.csproj',
    'tests\FootingRebarMemory\FootingRebarMemory.csproj',
    'tests\FootingDrawingMath\FootingDrawingMath.csproj',
    'tests\FootingPlanDetail\FootingPlanDetail.csproj',
    'Modules\KStruct.Slab\KL.SlabRebar\tests\KL.SlabRebar.Core.Tests\KL.SlabRebar.Core.Tests.csproj',
    'Modules\KStruct.Slab\KL.SlabRebar\tests\KL.SlabRebar.Application.Tests\KL.SlabRebar.Application.Tests.csproj',
    'tests\StairRebarLogic\StairRebarLogic.csproj',
    'tests\RibbonRegistration\RibbonRegistration.csproj'
)

Write-Host "Building KStruct modules for Revit 2024 ($Version)..."
dotnet build $solution -c Release "-p:RevitInstallDir=$RevitInstallDir"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

foreach ($project in $projects) {
    Write-Host "Running $project..."
    dotnet run --project (Join-Path $PSScriptRoot $project) -c Release
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

$buildDir = Join-Path $PSScriptRoot 'bin\Release'
$assemblyPaths = @(
    'KStruct.dll',
    'Modules\KStruct.Foundation.dll',
    'Modules\KStruct.Slab.dll',
    'Modules\KStruct.Column.dll',
    'Modules\KStruct.Beam.dll',
    'Modules\KStruct.Stair.dll',
    'Modules\KStruct.Other.dll'
)
foreach ($relativePath in $assemblyPaths) {
    $assemblyPath = Join-Path $buildDir $relativePath
    if (-not (Test-Path -LiteralPath $assemblyPath -PathType Leaf)) {
        throw "Required release assembly was not built: $assemblyPath"
    }
}

$releaseRoot = Join-Path $env:LOCALAPPDATA 'KStruct\Revit2024\versions'
$releaseDir = Join-Path $releaseRoot $Version
if (Test-Path -LiteralPath $releaseDir) {
    throw "Release directory already exists; choose a new version instead of overwriting: $releaseDir"
}

New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null
foreach ($relativePath in $assemblyPaths) {
    $releasePath = Join-Path $releaseDir $relativePath
    $releaseParent = Split-Path -Parent $releasePath
    New-Item -ItemType Directory -Force -Path $releaseParent | Out-Null
    Copy-Item -LiteralPath (Join-Path $buildDir $relativePath) -Destination $releasePath
}

$resourcesDir = Join-Path $buildDir 'Resources'
if (Test-Path -LiteralPath $resourcesDir -PathType Container) {
    Copy-Item -LiteralPath $resourcesDir -Destination $releaseDir -Recurse
}

$assemblyMetadata = @()
foreach ($relativePath in $assemblyPaths) {
    $sourcePath = Join-Path $buildDir $relativePath
    $releasePath = Join-Path $releaseDir $relativePath
    $sourceHash = (Get-FileHash -LiteralPath $sourcePath -Algorithm SHA256).Hash
    $releaseHash = (Get-FileHash -LiteralPath $releasePath -Algorithm SHA256).Hash
    if ($sourceHash -ne $releaseHash) {
        throw "Release checksum mismatch for $relativePath."
    }

    $identity = [System.Reflection.AssemblyName]::GetAssemblyName($releasePath)
    $expectedName = [System.IO.Path]::GetFileNameWithoutExtension($relativePath)
    if ($identity.Name -ne $expectedName) {
        throw "Unexpected assembly identity for ${relativePath}: $($identity.Name)"
    }
    $assemblyMetadata += [ordered]@{
        path = $relativePath
        sizeBytes = (Get-Item -LiteralPath $releasePath).Length
        sha256 = $releaseHash
    }
}

$commit = (& git -C $PSScriptRoot rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Unable to resolve the current Git commit.' }
$manifest = [ordered]@{
    version = $Version
    commit = $commit
    target = 'Revit 2024 x64'
    assemblies = $assemblyMetadata
}
$manifestPath = Join-Path $releaseDir 'release-manifest.json'
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $manifestPath -Encoding UTF8

if ($Activate) {
    if (@(Get-Process -Name Revit -ErrorAction SilentlyContinue).Count -gt 0) {
        throw 'Revit started during release preparation; the target was not changed.'
    }

    $targetConfig = Join-Path $PSScriptRoot 'bin\Loader\kstruct-target.txt'
    if (-not (Test-Path -LiteralPath $targetConfig -PathType Leaf)) {
        throw "Loader target config is missing; install the Loader first: $targetConfig"
    }

    $previousTarget = (Get-Content -LiteralPath $targetConfig -Raw).Trim()
    if ([string]::IsNullOrWhiteSpace($previousTarget) -or
        -not (Test-Path -LiteralPath $previousTarget -PathType Leaf)) {
        throw "Current Loader target is not a valid file; refusing to replace it: $previousTarget"
    }

    $rollbackDir = Join-Path $releaseRoot 'rollback'
    New-Item -ItemType Directory -Force -Path $rollbackDir | Out-Null
    $backupPath = Join-Path $rollbackDir ("kstruct-target-" + (Get-Date -Format 'yyyyMMdd-HHmmssfff') + '.txt')
    Copy-Item -LiteralPath $targetConfig -Destination $backupPath

    $temporaryConfig = $targetConfig + '.new'
    Set-Content -LiteralPath $temporaryConfig -Value (Join-Path $releaseDir 'KStruct.dll') -Encoding UTF8
    Move-Item -LiteralPath $temporaryConfig -Destination $targetConfig -Force

    $activeTarget = (Get-Content -LiteralPath $targetConfig -Raw).Trim()
    if ($activeTarget -ne (Join-Path $releaseDir 'KStruct.dll') -or
        -not (Test-Path -LiteralPath $activeTarget -PathType Leaf)) {
        Copy-Item -LiteralPath $backupPath -Destination $targetConfig -Force
        throw "Activation validation failed; restored previous target from $backupPath."
    }

    Write-Host "Activated $Version. Previous target is backed up at $backupPath."
}

Write-Host "Versioned release ready: $releaseDir"
