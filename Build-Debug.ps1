$ErrorActionPreference = 'Stop'

$outputDir = Join-Path $PSScriptRoot 'bin\Debug'
$assemblyPath = Join-Path $outputDir 'KStruct.dll'

function Test-FileLocked {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        return $false
    }
    try {
        $stream = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
        $stream.Dispose()
        return $false
    }
    catch [IO.IOException] {
        return $true
    }
}

$revit = Get-Process -Name Revit -ErrorAction SilentlyContinue
if ($revit) {
    if (Test-FileLocked -Path $assemblyPath) {
        throw "Revit is locking $assemblyPath. Close Revit once, or run .\Loader\Install-KStructLoader.ps1 to enable building and hot-reloading without closing Revit."
    }
    Write-Host 'Revit is running, and bin\Debug\KStruct.dll is unlocked (Hot-Reload Loader active). Building...'
}

$project = Join-Path $PSScriptRoot 'KStruct.csproj'
dotnet build $project -c Debug
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

if (-not (Test-Path $assemblyPath)) {
    throw "KStruct build output was not found: $assemblyPath"
}

# Assembly reference names are stored as plain UTF-8 strings in the managed metadata.
# A byte scan avoids PowerShell-host-specific System.Reflection.Metadata failures while
# still detecting any BimSpeed assembly name in this build.
$assemblyBytes = [IO.File]::ReadAllBytes((Resolve-Path $assemblyPath).Path)
$assemblyText = [Text.Encoding]::ASCII.GetString($assemblyBytes)
$bimSpeedReferences = @([regex]::Matches($assemblyText, 'BimSpeed[A-Za-z0-9_.]*') |
    ForEach-Object { $_.Value } | Sort-Object -Unique)
if ($bimSpeedReferences.Count -gt 0) {
    $names = $bimSpeedReferences -join ', '
    throw "KStruct has runtime references to BimSpeed assemblies: $names"
}

$unexpectedOutput = @(Get-ChildItem $outputDir -File | Where-Object { $_.Name -match '^BimSpeed' })
if ($unexpectedOutput.Count -gt 0) {
    $names = ($unexpectedOutput | ForEach-Object { $_.Name }) -join ', '
    throw "BimSpeed assemblies were copied into KStruct output: $names"
}

Write-Host 'Dependency check passed: no BimSpeed assembly references or copied BimSpeed files.'
