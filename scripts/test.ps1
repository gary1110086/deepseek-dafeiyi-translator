$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$localDotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $localDotnet) { $localDotnet } else { (Get-Command dotnet -ErrorAction Stop).Source }
& $dotnet test (Join-Path $repoRoot 'DaFeiYi.sln') -c Release --no-restore --nologo --verbosity minimal --logger "console;verbosity=normal"
exit $LASTEXITCODE
