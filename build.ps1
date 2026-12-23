param([switch]$Test,[switch]$IncludeTests,[string]$OutputDirectory)
$ErrorActionPreference='Stop'
& (Join-Path $PSScriptRoot 'scripts\build.ps1') @PSBoundParameters