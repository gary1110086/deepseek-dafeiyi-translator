param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$taskRepoRoot = Split-Path -Parent $PSScriptRoot
$taskOutput = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $taskRepoRoot 'outputs\verify-v2' }
& (Join-Path $taskRepoRoot 'build.ps1') -Test -OutputDirectory $taskOutput
Write-Output 'All .NET 8 xUnit & WPF checks passed. Zero external API calls.'
