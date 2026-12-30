$ErrorActionPreference = 'Stop'

$revit = Get-Process -Name Revit -ErrorAction SilentlyContinue
if ($revit) {
    throw 'Close Revit before building Debug; Revit is loading and locking KStruct.dll in bin\Debug.'
}

$solution = Join-Path $PSScriptRoot 'KStruct.sln'
dotnet build $solution -c Debug
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

$outputDir = Join-Path $PSScriptRoot 'bin\Debug'
$assemblyPath = Join-Path $outputDir 'KStruct.dll'
if (-not (Test-Path $assemblyPath)) {
    throw "KStruct build output was not found: $assemblyPath"
}

$requiredAssemblies = @(
    'Modules\KStruct.Slab.dll',
    'Modules\KStruct.Foundation.dll',
    'Modules\KStruct.Column.dll',
    'Modules\KStruct.Beam.dll',
    'Modules\KStruct.Stair.dll',
    'Modules\KStruct.Other.dll'
)
foreach ($assemblyName in $requiredAssemblies) {
    $requiredPath = Join-Path $outputDir $assemblyName
    if (-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)) {
        throw "Required module build output was not found: $requiredPath"
    }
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
