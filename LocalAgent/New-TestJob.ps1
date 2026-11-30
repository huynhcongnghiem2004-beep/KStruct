param(
    [ValidateSet('document_identity','free_end_geometry','column_selection')]
    [string[]]$Tests = @('document_identity','free_end_geometry','column_selection')
)
$ErrorActionPreference = 'Stop'
$root = 'C:\KStructAgent\Jobs'
New-Item -ItemType Directory -Path $root -Force | Out-Null
if (!$Tests -or $Tests.Count -eq 0) { throw 'At least one test is required.' }
$Tests = @($Tests | Select-Object -Unique)
$id = 'test-' + [Guid]::NewGuid().ToString('N')
$job = [ordered]@{ schema = 2; job_id = $id; tests = @($Tests) }
$path = Join-Path $root ($id + '.json')
[System.IO.File]::WriteAllText(($path + '.tmp'), ($job | ConvertTo-Json -Depth 4), (New-Object System.Text.UTF8Encoding($false)))
Move-Item -LiteralPath ($path + '.tmp') -Destination $path
Write-Host "Job queued: $path"
Write-Host 'In Revit select the relevant columns or tags, then KStruct Test > Run Local Job.'
