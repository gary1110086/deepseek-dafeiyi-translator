$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'collect-storage-diagnostics.ps1') -LibraryOnly
$taskFixture = Join-Path $env:TEMP ('dafeiyi-storage-test-' + [Guid]::NewGuid().ToString('N'))
$taskStorage = Join-Path $taskFixture 'EBWebView\Default\Local Storage\leveldb'
New-Item -ItemType Directory -Path $taskStorage -Force | Out-Null
$taskSecret = 'fixture-private-token-not-for-export'
[IO.File]::WriteAllText((Join-Path $taskStorage 'LOG'), "Recovering log #3`n000003.log: dropping 4731 bytes; Corruption: checksum mismatch`n$taskSecret C:\Private\Account`n")
[IO.File]::WriteAllText((Join-Path $taskStorage '000003.log'), $taskSecret)
$taskBefore = (Get-FileHash -LiteralPath (Join-Path $taskStorage '000003.log')).Hash
$taskReport = Get-StorageDiagnosticReport $taskFixture
if (-not $taskReport.RecoveryLogs[0].ChecksumMismatch -or $taskReport.RecoveryLogs[0].DroppedBytes -ne 4731) { throw 'FAIL: database recovery loss was not detected' }
if ($taskReport.RecoveryLogs[0].RecoveredLogNumbers[0] -ne 3) { throw 'FAIL: recovery record was lost' }
$taskJson = $taskReport | ConvertTo-Json -Depth 8
if ($taskJson.Contains($taskSecret) -or $taskJson.Contains($taskFixture) -or $taskJson.Contains('C:\Private\Account')) { throw 'FAIL: private log contents or paths leaked' }
if ((Get-FileHash -LiteralPath (Join-Path $taskStorage '000003.log')).Hash -ne $taskBefore) { throw 'FAIL: browser storage was modified' }
[IO.File]::WriteAllText((Join-Path $taskStorage 'LOG'), 'Compacted 4 files; Delete type=2 #17')
$taskReport = Get-StorageDiagnosticReport $taskFixture
if ($taskReport.RecoveryLogs[0].CorruptionReported -or $taskReport.RecoveryLogs[0].DroppedBytes -ne 0) { throw 'FAIL: normal compaction was reported as data loss' }
$taskMissing = Get-StorageDiagnosticReport (Join-Path $taskFixture 'missing')
if ($taskMissing.ProfileExists -or $taskMissing.RecoveryLogs.Count -ne 0) { throw 'FAIL: missing profile was reported as readable' }
Write-Output 'PASS: recovery loss detection, privacy, read-only collection, normal compaction, and missing profile'
