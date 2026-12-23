param([string]$ProfileDirectory,[string]$OutputPath,[switch]$LibraryOnly)
function Read-DiagnosticText([string]$Path) {
    $taskStream = [IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
    try {
        if ($taskStream.Length -gt 2097152) { throw 'Diagnostic log exceeds the collection limit.' }
        $taskReader = New-Object IO.StreamReader($taskStream)
        try { return $taskReader.ReadToEnd() } finally { $taskReader.Dispose() }
    } finally { $taskStream.Dispose() }
}
function Get-StorageDiagnosticReport([string]$Profile) {
    $taskRoot = Join-Path $Profile 'EBWebView'
    $taskStorage = Join-Path $taskRoot 'Default\Local Storage\leveldb'
    $taskFiles = @()
    $taskLogs = @()
    $taskMetadataReadable = $true
    $taskCreated = $null
    try {
        if ([IO.Directory]::Exists($taskRoot)) { $taskCreated = [IO.Directory]::GetCreationTimeUtc($taskRoot).ToString('o') }
        if ([IO.Directory]::Exists($taskStorage)) {
            $taskFiles = @(Get-ChildItem -LiteralPath $taskStorage -File -ErrorAction Stop | Select-Object -First 512 | Where-Object { $_.Name -match '^(\d+\.(log|ldb|sst)|CURRENT|LOCK|LOG(\.old)?|MANIFEST-\d+)$' } | ForEach-Object {
                [pscustomobject]@{ Name=$_.Name; Bytes=$_.Length; ModifiedUtc=$_.LastWriteTimeUtc.ToString('o') }
            })
        }
    } catch { $taskMetadataReadable = $false }
    foreach ($taskLogName in @('LOG.old','LOG')) {
        $taskLogPath = Join-Path $taskStorage $taskLogName
        if (-not [IO.File]::Exists($taskLogPath)) { continue }
        $taskText = ''
        $taskReadable = $true
        try { $taskText = Read-DiagnosticText $taskLogPath } catch { $taskReadable = $false }
        $taskDropped = [long]0
        foreach ($taskMatch in [regex]::Matches($taskText,'(?i)dropping\s+(\d{1,12})\s+bytes')) { $taskDropped += [long]$taskMatch.Groups[1].Value }
        $taskRecovered = @([regex]::Matches($taskText,'(?i)Recovering log #(\d{1,12})') | ForEach-Object { [long]$_.Groups[1].Value } | Select-Object -Unique)
        # Only fixed flags and numbers leave this function. Never export raw lines.
        $taskLogs += [pscustomobject]@{
            Name=$taskLogName; Readable=$taskReadable
            CorruptionReported=[bool]($taskText -match '(?i)corruption')
            ChecksumMismatch=[bool]($taskText -match '(?i)checksum mismatch')
            DroppedBytes=$taskDropped; RecoveredLogNumbers=$taskRecovered
            IoErrorReported=[bool]($taskText -match '(?i)IO error|I/O error|Access is denied|Permission denied')
            MissingFileReported=[bool]($taskText -match '(?i)missing files|does not exist|No such file')
        }
    }
    return [pscustomobject]@{
        ProfileExists=[IO.Directory]::Exists($taskRoot); ProfileCreatedUtc=$taskCreated
        StorageExists=[IO.Directory]::Exists($taskStorage); MetadataReadable=$taskMetadataReadable
        StorageFiles=$taskFiles; RecoveryLogs=$taskLogs
    }
}
if ($LibraryOnly) { return }
$ErrorActionPreference = 'Stop'
try {
    if (-not $ProfileDirectory) { $ProfileDirectory = Join-Path $env:LOCALAPPDATA 'LightTranslate\DeepSeekWebProfile' }
    if (-not $OutputPath) { $OutputPath = Join-Path $env:USERPROFILE 'Downloads\DaFeiYi-storage-diagnostics.txt' }
    $taskReport = Get-StorageDiagnosticReport $ProfileDirectory
    $taskBoot = $null
    try { $taskBoot = (Get-CimInstance Win32_OperatingSystem).LastBootUpTime.ToUniversalTime().ToString('o') } catch { }
    $taskExport = [pscustomobject]@{
        Build='storage-diagnostics-1'; CollectedUtc=[DateTimeOffset]::UtcNow.ToString('o'); BootUtc=$taskBoot
        ProfileOverrideEnvironmentPresent=[bool]$env:WEBVIEW2_USER_DATA_FOLDER
        Storage=$taskReport
        Note='Read-only metadata and fixed recovery flags. No account, credential values, raw log lines, or personal paths. Missing errors do not prove the database is healthy.'
    }
    [IO.File]::WriteAllText([IO.Path]::GetFullPath($OutputPath),($taskExport | ConvertTo-Json -Depth 8),(New-Object Text.UTF8Encoding($false)))
    Write-Output 'Saved: Downloads\DaFeiYi-storage-diagnostics.txt (unless a custom output was selected).'
} catch {
    Write-Output 'Collection failed. No browser storage was changed.'
    exit 1
}
