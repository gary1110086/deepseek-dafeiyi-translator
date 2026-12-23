param([string]$PackageDirectory,[string]$InstallDirectory)
$ErrorActionPreference='Stop'
if(-not $PackageDirectory) { $PackageDirectory=Join-Path $PSScriptRoot 'package' }
if(-not $InstallDirectory) { $InstallDirectory=Join-Path $env:LOCALAPPDATA 'Programs\LightTranslate' }
$taskTarget=[IO.Path]::GetFullPath((Join-Path $InstallDirectory '轻译.exe'))
$taskRunning=@(Get-Process -Name '轻译' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $taskTarget })
if($taskRunning.Count -gt 1) { throw 'More than one installed instance was found.' }
$taskWaitId=0
if($taskRunning.Count -eq 1) {
    $taskWaitId=$taskRunning[0].Id
    Write-Output 'Please choose Exit from the DaFeiYi tray menu. Waiting up to 2 minutes for a normal exit...'
}
& (Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe') -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PackageDirectory 'update-install.ps1') -PackageDirectory $PackageDirectory -InstallDirectory $InstallDirectory -WaitProcessId $taskWaitId
if($LASTEXITCODE -ne 0) { throw 'The update failed; the old application was retained. Check update-result.json.' }
$taskResult=Get-Content -LiteralPath (Join-Path $PackageDirectory 'update-result.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if($taskResult.status -ne 'updated') { throw ('The update did not complete: '+$taskResult.message) }
Write-Output 'Installed session-diagnostics-2. This is a diagnostic update, not a confirmed login repair.'
