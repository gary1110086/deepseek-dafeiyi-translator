param(
    [Parameter(Mandatory=$true)][string]$PackageDirectory,
    [string]$InstallDirectory=(Join-Path $env:LOCALAPPDATA 'Programs\LightTranslate'),
    [string]$ReportDirectory=(Join-Path $env:LOCALAPPDATA ('LightTranslateRecovery\'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))),
    [switch]$StartWithWindows,
    [switch]$NoLaunch
)
$ErrorActionPreference='Stop'
$taskPackage=[IO.Path]::GetFullPath($PackageDirectory).TrimEnd('\')
$taskTarget=[IO.Path]::GetFullPath($InstallDirectory).TrimEnd('\')
$taskReport=[IO.Path]::GetFullPath($ReportDirectory).TrimEnd('\')
$taskProfile=[IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'LightTranslate')).TrimEnd('\')
foreach($taskPath in @($taskTarget,$taskReport)) {
    if($taskPath -eq $taskProfile -or $taskPath.StartsWith($taskProfile+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Installation and recovery reports must be outside user data.' }
}
if($taskReport -eq $taskPackage -or $taskReport.StartsWith($taskPackage+'\',[StringComparison]::OrdinalIgnoreCase) -or $taskReport -eq $taskTarget -or $taskReport.StartsWith($taskTarget+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Recovery reports must be outside package and installation directories.' }
$taskProgram=Join-Path $taskTarget '大肥译.exe'
if(@(Get-Process -Name '大肥译','轻译' -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq $taskProgram -or $_.Path -eq (Join-Path $taskTarget '轻译.exe')}).Count) { throw 'Exit DaFeiYi normally before repairing. No files were changed.' }
$taskStatus=Get-MpComputerStatus
if(-not $taskStatus.AntivirusEnabled -or -not $taskStatus.RealTimeProtectionEnabled) { throw 'Enable Microsoft Defender and real-time protection before repairing.' }
$taskPlatforms=Join-Path $env:ProgramData 'Microsoft\Windows Defender\Platform'
$taskMp=@(Get-ChildItem -LiteralPath $taskPlatforms -Directory -ErrorAction SilentlyContinue | Sort-Object Name -Descending | ForEach-Object {Join-Path $_.FullName 'MpCmdRun.exe'} | Where-Object {Test-Path -LiteralPath $_}) | Select-Object -First 1
if(-not $taskMp) { $taskMp=Join-Path $env:ProgramFiles 'Windows Defender\MpCmdRun.exe' }
if(-not (Test-Path -LiteralPath $taskMp -PathType Leaf)) { throw 'Microsoft Defender scanner was not found.' }
New-Item -ItemType Directory -Path $taskReport -Force | Out-Null
function Invoke-RepairScan([string]$Path,[string]$Name) {
    # Diagnostic custom scan only. Real-time protection stays enabled; exclusions
    # are ignored and detections remain in the output rather than being removed.
    & $taskMp -Scan -ScanType 3 -File $Path -DisableRemediation 2>&1 | Tee-Object -FilePath (Join-Path $taskReport ($Name+'.txt')) | Write-Output
    if($LASTEXITCODE -ne 0) { throw 'Defender scan did not pass. Repair stopped; review the scan report and submit a suspected false positive to Microsoft.' }
}
try {
    Invoke-RepairScan $taskPackage 'package-scan'
    $taskBefore=@(Get-ChildItem -LiteralPath $taskProfile -File -ErrorAction SilentlyContinue | ForEach-Object { [pscustomobject]@{name=$_.Name;sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash} })
    $taskDataBackup=Join-Path $taskReport 'user-data-backup'
    New-Item -ItemType Directory -Path $taskDataBackup -Force | Out-Null
    foreach($taskEntry in $taskBefore) { Copy-Item -LiteralPath (Join-Path $taskProfile $taskEntry.name) -Destination (Join-Path $taskDataBackup $taskEntry.name) }
    $taskBefore | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskReport 'user-data-before.json') -Encoding UTF8
    # Use the local reviewed installer, never an executable or script supplied by
    # a potentially damaged package. Its manifest checks precede program writes.
    $taskInstaller=Join-Path $taskReport 'apply-repair.ps1'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'update-install.ps1') -Destination $taskInstaller
    & (Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe') -NoProfile -ExecutionPolicy Bypass -File $taskInstaller -PackageDirectory $taskPackage -InstallDirectory $taskTarget -Repair -NoLaunch
    if($LASTEXITCODE -ne 0) { throw 'Repair installation failed. See update-result.json and the program backup.' }
    Invoke-RepairScan $taskTarget 'installed-scan'
    foreach($taskEntry in $taskBefore) {
        if((Get-FileHash -LiteralPath (Join-Path $taskProfile $taskEntry.name) -Algorithm SHA256).Hash -ne $taskEntry.sha256) { throw 'User data changed during repair. Review the backup before launching.' }
    }
    if(-not (Test-Path -LiteralPath $taskProgram -PathType Leaf)) { throw 'The executable is still missing. Check Windows Security protection history.' }
    $taskShell=New-Object -ComObject WScript.Shell
    $taskFolders=@([Environment]::GetFolderPath('Desktop'))
    if($StartWithWindows) { $taskFolders += [Environment]::GetFolderPath('Startup') }
    foreach($taskFolder in $taskFolders) {
        $taskLink=$taskShell.CreateShortcut((Join-Path $taskFolder '大肥译.lnk'))
        $taskLink.TargetPath=$taskProgram; $taskLink.WorkingDirectory=$taskTarget
        $taskLink.IconLocation=$taskProgram+',0'
        $taskLink.Description='大肥译 · 划词翻译与肥鱼陪伴'; $taskLink.Save()
    }
    @{status='repaired';signatureVersion=$taskStatus.AntivirusSignatureVersion;userDataVerified=$taskBefore.Count;startWithWindows=[bool]$StartWithWindows;launched=$false} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskReport 'repair-result.json') -Encoding UTF8
    if(-not $NoLaunch) {
        $taskProcess=Start-Process -FilePath $taskProgram -WorkingDirectory $taskTarget -WindowStyle Hidden -PassThru
        if($taskProcess.WaitForExit(5000)) { throw 'The application exited during startup. Check Windows Security and application errors.' }
        @{status='repaired';signatureVersion=$taskStatus.AntivirusSignatureVersion;userDataVerified=$taskBefore.Count;startWithWindows=[bool]$StartWithWindows;launched=$true;processId=$taskProcess.Id} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskReport 'repair-result.json') -Encoding UTF8
    }
    Write-Output ('Repair verified. Report: '+$taskReport)
} catch {
    @{status='failed';message=$_.Exception.Message} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskReport 'repair-result.json') -Encoding UTF8
    throw
}
