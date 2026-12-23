param([switch]$Test,[string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$taskRepoRoot = Split-Path -Parent $PSScriptRoot
$taskOut = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { [IO.Path]::GetFullPath((Join-Path $taskRepoRoot '..\大肥译')) }

$taskDotnet = $null
$localDotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
if (Test-Path -LiteralPath $localDotnet) { $taskDotnet = $localDotnet }
elseif (Get-Command dotnet -ErrorAction SilentlyContinue) { $taskDotnet = (Get-Command dotnet).Source }
if (-not $taskDotnet) { throw '未找到 .NET 8 SDK，请安装 .NET 8.0 SDK 后再构建。' }

if ($Test) {
    & $taskDotnet test (Join-Path $taskRepoRoot 'DaFeiYi.sln') -c Release --no-restore --nologo --verbosity minimal --logger "console;verbosity=normal"
    if ($LASTEXITCODE -ne 0) { throw 'xUnit 测试失败' }
}

New-Item -ItemType Directory -Force -Path $taskOut | Out-Null
& $taskDotnet publish (Join-Path $taskRepoRoot 'src\DaFeiYi.Desktop\DaFeiYi.Desktop.csproj') -c Release -r win-x64 --self-contained false --no-restore -o $taskOut -p:DebugType=None -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish 失败' }

$taskAssetsDst = Join-Path $taskOut 'Assets'
if (Test-Path -LiteralPath $taskAssetsDst) { Remove-Item -LiteralPath $taskAssetsDst -Recurse -Force }
Copy-Item -LiteralPath (Join-Path $taskRepoRoot 'Assets') -Destination $taskOut -Recurse -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'install\update-install.ps1') -Destination (Join-Path $taskOut 'update-install.ps1') -Force

Write-Output ('Built: ' + (Join-Path $taskOut '大肥译.exe'))
