param(
    [string]$Configuration = "Release",
    [string]$RevitInstallDir = "C:\Program Files\Autodesk\Revit 2024"
)
$ErrorActionPreference = "Stop"

if (-not (Test-Path (Join-Path $RevitInstallDir "RevitAPI.dll"))) {
    throw "RevitAPI.dll not found at: $RevitInstallDir"
}

$sln = Join-Path $PSScriptRoot "..\KL.SlabRebar.sln"
Write-Host "Building KL.SlabRebar ($Configuration) against $RevitInstallDir ..."
dotnet build $sln -c $Configuration -p:RevitInstallDir="$RevitInstallDir"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Running Core.Tests ..."
dotnet run --no-build --project (Join-Path $PSScriptRoot "..\tests\KL.SlabRebar.Core.Tests\KL.SlabRebar.Core.Tests.csproj") -c $Configuration
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Running Application.Tests ..."
dotnet run --no-build --project (Join-Path $PSScriptRoot "..\tests\KL.SlabRebar.Application.Tests\KL.SlabRebar.Application.Tests.csproj") -c $Configuration
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Build and automated tests PASSED."
