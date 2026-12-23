param(
    [Parameter(Mandatory=$true)][string]$PackageDirectory,
    [Parameter(Mandatory=$true)][string]$InstallDirectory,
    [int]$WaitProcessId=0,
    [switch]$NoLaunch,
    [switch]$Repair
)
$ErrorActionPreference='Stop'
$taskPackage=[IO.Path]::GetFullPath($PackageDirectory).TrimEnd('\')
$taskTarget=[IO.Path]::GetFullPath($InstallDirectory).TrimEnd('\')
$taskWork=[IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($PSCommandPath))
$taskBackup=Join-Path $taskWork ('backup-'+[Guid]::NewGuid().ToString('N'))
$taskProgram=Join-Path $taskTarget '大肥译.exe'
$taskLegacyProgram=Join-Path $taskTarget '轻译.exe'
$taskChanged=New-Object 'System.Collections.Generic.List[object]'
$taskResult=Join-Path $taskWork 'update-result.json'
$taskMutex=$null
$taskOwnsMutex=$false
function Release-UpdateMutex {
    if($script:taskMutex) {
        if($script:taskOwnsMutex) { $script:taskMutex.ReleaseMutex(); $script:taskOwnsMutex=$false }
        $script:taskMutex.Dispose(); $script:taskMutex=$null
    }
}
function Get-UpdateHash([string]$path) {
    $taskHasher=[Security.Cryptography.SHA256]::Create()
    $taskStream=[IO.File]::Open($path,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
    try { return [BitConverter]::ToString($taskHasher.ComputeHash($taskStream)).Replace('-','') } finally { $taskStream.Dispose(); $taskHasher.Dispose() }
}
function Allowed-UpdateFile([string]$relative) {
    if (-not $relative -or $relative.Contains('\') -or $relative.Contains(':') -or $relative.StartsWith('/') -or ($relative.Split('/') | Where-Object { $_ -eq '..' -or $_ -eq '.' -or $_ -eq '' })) { return $false }
    if ([IO.Path]::GetFileName($relative) -in @('settings.json','history.dat','terms.dat','reading-dialogs.dat','website-session.dat','website-session.dat.bak')) { return $false }
    return ($relative -in @('大肥译.exe','大肥译.deps.json','大肥译.runtimeconfig.json','轻译.exe','轻译.exe.config','轻译.deps.json','轻译.runtimeconfig.json','setup.ps1','update-install.ps1','README.md','README.en.md','LICENSE','THIRD_PARTY_NOTICES.md','SECURITY.md','安装到桌面.cmd','安装并开机启动.cmd','distribution-manifest.json')) -or (-not $relative.Contains('/') -and $relative.EndsWith('.dll')) -or $relative.StartsWith('Assets/') -or $relative.StartsWith('Libraries/') -or $relative.StartsWith('runtimes/')
}
function Safe-UpdatePath([string]$root,[string]$relative) {
    $taskResolved=[IO.Path]::GetFullPath((Join-Path $root $relative))
    if (-not $taskResolved.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Update path escapes its root.' }
    $taskProbe=$taskResolved
    while ($taskProbe.Length -ge $root.Length) {
        if ((Test-Path -LiteralPath $taskProbe) -and ((Get-Item -LiteralPath $taskProbe -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Update paths cannot pass through a link.' }
        if ($taskProbe -eq $root) { break }
        $taskProbe=[IO.Path]::GetDirectoryName($taskProbe)
    }
    return $taskResolved
}
try {
    if ($taskPackage -eq $taskTarget -or -not (Test-Path -LiteralPath $taskTarget -PathType Container)) { throw 'Existing program directory is invalid.' }
    if (-not (Test-Path -LiteralPath $taskProgram -PathType Leaf) -and -not (Test-Path -LiteralPath $taskLegacyProgram -PathType Leaf)) {
        if (-not $Repair) { throw 'Existing executable is missing. Use the verified repair workflow.' }
        $taskInstalledManifestPath=Safe-UpdatePath $taskTarget 'distribution-manifest.json'
        if (-not (Test-Path -LiteralPath $taskInstalledManifestPath -PathType Leaf)) { throw 'Repair requires an existing installation manifest.' }
        $taskInstalledManifest=Get-Content -LiteralPath $taskInstalledManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($taskInstalledManifest.version -notmatch '^\d+\.\d+\.\d+$' -or @($taskInstalledManifest.files | Where-Object { ($_.path -eq '大肥译.exe' -or $_.path -eq '轻译.exe') -and $_.sha256 -match '^[a-fA-F0-9]{64}$' }).Count -ne 1) { throw 'The existing installation manifest is invalid.' }
    }
    $taskProfile=[IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'LightTranslate')).TrimEnd('\')
    if ($taskTarget -eq $taskProfile -or $taskTarget.StartsWith($taskProfile+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'User data cannot be used as an installation target.' }
    $taskManifest=Get-Content -LiteralPath (Join-Path $taskPackage 'distribution-manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $taskListed=New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($taskEntry in $taskManifest.files) {
        if (-not (Allowed-UpdateFile $taskEntry.path) -or $taskEntry.path -eq 'distribution-manifest.json' -or -not $taskListed.Add($taskEntry.path)) { throw 'Update manifest contains an invalid file.' }
        $taskSource=Safe-UpdatePath $taskPackage $taskEntry.path
        if (-not (Test-Path -LiteralPath $taskSource -PathType Leaf) -or (Get-UpdateHash $taskSource) -ne $taskEntry.sha256) { throw 'Update file checksum mismatch.' }
        $null=Safe-UpdatePath $taskTarget $taskEntry.path
    }
    if (-not $taskListed.Contains('大肥译.exe') -or -not $taskListed.Contains('大肥译.runtimeconfig.json') -or -not $taskListed.Contains('update-install.ps1')) { throw 'Required program files are absent.' }
    if ($WaitProcessId -gt 0) {
        $taskRunning=Get-Process -Id $WaitProcessId -ErrorAction SilentlyContinue
        if ($taskRunning) {
            if ($taskRunning.Path -ne $taskProgram -and $taskRunning.Path -ne $taskLegacyProgram) { throw 'Update process does not match the installed program.' }
            if (-not $taskRunning.WaitForExit(120000)) { throw 'The application did not close. No program files were changed.' }
        }
    }
    $taskDefaultInstall=[IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Programs\LightTranslate')).TrimEnd('\')
    if($taskTarget -eq $taskDefaultInstall) {
        $taskMutex=New-Object Threading.Mutex($false,'Local\LightTranslate.Desktop.v1')
        try { $taskOwnsMutex=$taskMutex.WaitOne(20000) } catch [Threading.AbandonedMutexException] { $taskOwnsMutex=$true }
        if(-not $taskOwnsMutex) { throw 'The installed application is still running. No program files were changed.' }
    }
    $taskNames=@($taskManifest.files | ForEach-Object {$_.path})+@('distribution-manifest.json')
    $taskNames=@($taskNames | Where-Object {
        $taskExisting=Safe-UpdatePath $taskTarget $_
        -not (Test-Path -LiteralPath $taskExisting -PathType Leaf) -or (Get-UpdateHash $taskExisting) -ne (Get-UpdateHash (Safe-UpdatePath $taskPackage $_))
    })
    # The host can exit before WebView2 releases loaded binaries. Wait before changing any file.
    $taskDeadline=[DateTime]::UtcNow.AddSeconds(20)
    foreach($taskRelative in $taskNames) {
        $taskDestination=Safe-UpdatePath $taskTarget $taskRelative
        if(Test-Path -LiteralPath $taskDestination -PathType Leaf) {
            while($true) {
                try { $taskHandle=[IO.File]::Open($taskDestination,[IO.FileMode]::Open,[IO.FileAccess]::ReadWrite,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)); $taskHandle.Dispose(); break }
                catch [IO.IOException] { if([DateTime]::UtcNow -ge $taskDeadline) { throw 'Program files are still in use. No program files were changed.' }; Start-Sleep -Milliseconds 200 }
            }
        }
    }
    New-Item -ItemType Directory -Path $taskBackup -Force | Out-Null
    foreach ($taskRelative in $taskNames) {
        $taskSource=Safe-UpdatePath $taskPackage $taskRelative
        $taskDestination=Safe-UpdatePath $taskTarget $taskRelative
        $taskOld=Safe-UpdatePath $taskBackup $taskRelative
        $taskExisted=Test-Path -LiteralPath $taskDestination -PathType Leaf
        $taskOldHash=$null
        if ($taskExisted) { New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($taskOld)) -Force | Out-Null; Copy-Item -LiteralPath $taskDestination -Destination $taskOld -Force; $taskOldHash=Get-UpdateHash $taskOld }
        $taskChanged.Add([pscustomobject]@{path=$taskRelative;existed=$taskExisted;hash=$taskOldHash})
        New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($taskDestination)) -Force | Out-Null
        Copy-Item -LiteralPath $taskSource -Destination $taskDestination -Force
    }
    foreach ($taskEntry in $taskManifest.files) {
        $taskInstalledFile=Safe-UpdatePath $taskTarget $taskEntry.path
        if (-not (Test-Path -LiteralPath $taskInstalledFile -PathType Leaf) -or (Get-UpdateHash $taskInstalledFile) -ne $taskEntry.sha256) { throw 'Installed file verification failed. Check Windows Security protection history.' }
    }
    @{status='updated';version=$taskManifest.version;message='Program updated. User data was not modified.'} | ConvertTo-Json | Set-Content -LiteralPath $taskResult -Encoding UTF8
} catch {
    $taskFailure=$_.Exception.Message; $taskRollbackFailed=$false
    for ($taskIndex=$taskChanged.Count-1; $taskIndex -ge 0; $taskIndex--) {
        $taskItem=$taskChanged[$taskIndex]
        try {
            $taskDestination=Safe-UpdatePath $taskTarget $taskItem.path
            if ($taskItem.existed) {
                if (-not (Test-Path -LiteralPath $taskDestination) -or (Get-UpdateHash $taskDestination) -ne $taskItem.hash) { Copy-Item -LiteralPath (Safe-UpdatePath $taskBackup $taskItem.path) -Destination $taskDestination -Force }
            } elseif (Test-Path -LiteralPath $taskDestination -PathType Leaf) { Remove-Item -LiteralPath $taskDestination -Force }
        } catch { $taskRollbackFailed=$true }
    }
    @{status= $(if($taskRollbackFailed){'recovery-needed'}else{'restored'});message=$taskFailure;backup=$taskBackup} | ConvertTo-Json | Set-Content -LiteralPath $taskResult -Encoding UTF8
    Release-UpdateMutex
    if (-not $NoLaunch) {
        try { Add-Type -AssemblyName PresentationFramework; $taskMessage=if($taskRollbackFailed){'更新未完成，需要手动恢复程序。你的用户数据未被修改。程序备份：'+$taskBackup}else{'更新未完成，旧版已恢复。你的配置、登录、历史和收藏保留，可稍后重试。'}; [Windows.MessageBox]::Show($taskMessage,'大肥译更新') | Out-Null } catch { }
        if (-not $taskRollbackFailed -and (Test-Path -LiteralPath $taskProgram) -and (-not $taskRunning -or $taskRunning.HasExited)) { Start-Process -FilePath $taskProgram -WorkingDirectory $taskTarget -WindowStyle Hidden | Out-Null }
    }
    exit 1
} finally {
    Release-UpdateMutex
}
if (-not $NoLaunch) { Start-Process -FilePath $taskProgram -WorkingDirectory $taskTarget -WindowStyle Hidden | Out-Null }
