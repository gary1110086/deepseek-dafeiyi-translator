param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$taskRepoRoot = Split-Path -Parent $PSScriptRoot
$taskOutput=if($OutputDirectory){[System.IO.Path]::GetFullPath($OutputDirectory)}else{[System.IO.Path]::GetFullPath((Join-Path $taskRepoRoot '..\轻译'))}
& (Join-Path $taskRepoRoot 'build.ps1') -Test -IncludeTests -OutputDirectory $taskOutput
$taskExe = Join-Path $taskOutput '轻译.exe'
$taskReportRoot = Join-Path $taskOutput '验证报告'
New-Item -ItemType Directory -Force -Path $taskReportRoot | Out-Null
foreach ($taskMode in @('update','ui','runtime','pet','render','companion','reading','window','product','web-bridge','website-ui','iteration','reading-dialog','image-ingest','speech-ui')) {
    $taskFolder = Join-Path $taskReportRoot $taskMode
    $taskProcess = Start-Process -FilePath $taskExe -ArgumentList @(('--' + $taskMode + '-test'), ('"' + $taskFolder + '"')) -PassThru -Wait -WindowStyle Hidden
    Get-Content -LiteralPath (Join-Path $taskFolder ($taskMode + '-test.txt')) -Encoding utf8
    if ($taskProcess.ExitCode -ne 0) { throw ($taskMode + ' verification failed') }
}
Write-Output 'All local checks passed. API regression uses a local mock; no paid requests.'
