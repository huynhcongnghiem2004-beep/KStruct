param(
    [Parameter(Mandatory=$true)][string]$ArtifactZip,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{64}$')][string]$Sha256,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{40}$')][string]$Commit
)
$ErrorActionPreference = 'Stop'
if (Get-Process Revit -ErrorAction SilentlyContinue) { throw 'Close Revit before staging.' }
$root = 'C:\KStructAgent'
$zip = (Resolve-Path -LiteralPath $ArtifactZip).Path
if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $Sha256) { throw 'Artifact checksum mismatch.' }
$stage = Join-Path $root ('Builds\' + $Commit)
if (Test-Path -LiteralPath $stage) { throw 'Commit already staged; use a new approved build.' }
New-Item -ItemType Directory -Path $stage -Force | Out-Null
try {
    Expand-Archive -LiteralPath $zip -DestinationPath $stage
    $dlls = @(Get-ChildItem -LiteralPath $stage -Recurse -File -Filter KStruct.dll)
    if ($dlls.Count -ne 1) { throw 'Expected exactly one KStruct.dll.' }
    $dll = $dlls[0]
    $meta = [Reflection.AssemblyName]::GetAssemblyName($dll.FullName)
    if ($meta.Name -ne 'KStruct') { throw 'Unexpected assembly name.' }
    Get-ChildItem -LiteralPath $stage -Recurse -File | Unblock-File
    $record = [ordered]@{schema=3; commit=$Commit; artifact_sha256=$Sha256; dll_sha256=(Get-FileHash -LiteralPath $dll.FullName -Algorithm SHA256).Hash; dll=$dll.FullName; utc=[DateTime]::UtcNow.ToString('o')}
    $record | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $stage 'stage.json') -Encoding UTF8
    Write-Host "Staged approved artifact: $stage"
} catch {
    Write-Warning "Staging failed; inspect $stage. No installed DLL was changed."
    throw
}
