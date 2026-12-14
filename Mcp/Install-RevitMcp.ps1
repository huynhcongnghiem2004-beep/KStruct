<#
.SYNOPSIS
    Cài đặt KStruct Revit MCP proxy server và đăng ký vào cấu hình Antigravity (~/.gemini/config/mcp_config.json).
#>
[CmdletBinding()]
param(
    [string]$NodePath = ''
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($NodePath)) {
    $nodeCmd = Get-Command node -ErrorAction SilentlyContinue
    if ($nodeCmd) {
        $NodePath = $nodeCmd.Source
    } elseif (Test-Path 'C:\Program Files\nodejs\node.exe') {
        $NodePath = 'C:\Program Files\nodejs\node.exe'
    } else {
        throw 'Không tìm thấy Node.js. Vui lòng cài đặt Node.js hoặc truyền tham số -NodePath.'
    }
}

$sourceScript = Join-Path $PSScriptRoot 'revit-mcp-server.js'
if (-not (Test-Path $sourceScript)) {
    throw "Không tìm thấy file proxy: $sourceScript"
}

$targetDir = Join-Path $env:APPDATA 'KStruct\McpServer'
New-Item -ItemType Directory -Force -Path $targetDir | Out-Null
$targetScript = Join-Path $targetDir 'revit-mcp-server.js'
Copy-Item -Path $sourceScript -Destination $targetScript -Force

$configDir = Join-Path $env:USERPROFILE '.gemini\config'
New-Item -ItemType Directory -Force -Path $configDir | Out-Null
$configPath = Join-Path $configDir 'mcp_config.json'

if (Test-Path $configPath) {
    $config = Get-Content -Path $configPath -Raw -Encoding UTF8 | ConvertFrom-Json
} else {
    $config = [PSCustomObject]@{}
}

if (-not ($config.PSObject.Properties.Name -contains 'mcpServers') -or $null -eq $config.mcpServers) {
    $config | Add-Member -NotePropertyName 'mcpServers' -NotePropertyValue ([PSCustomObject]@{}) -Force
}

$revitEntry = [PSCustomObject]@{
    command  = $NodePath
    args     = @($targetScript)
    disabled = $false
}

$config.mcpServers | Add-Member -NotePropertyName 'revit' -NotePropertyValue $revitEntry -Force

$json = $config | ConvertTo-Json -Depth 10
[System.IO.File]::WriteAllText($configPath, $json + [Environment]::NewLine, [System.Text.UTF8Encoding]::new($false))

Write-Host "Đã cài đặt KStruct Revit MCP proxy tại: $targetScript"
Write-Host "Đã đăng ký server 'revit' trong: $configPath"
Write-Host "Khởi động lại Revit 2024 (đã nạp KStruct.dll) và tải lại MCP Servers trong Antigravity để sử dụng."
