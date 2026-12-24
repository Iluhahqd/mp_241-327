# VS Code may pick up a runtime-only install before the per-user SDK.
$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root
$paths = @(
    "$HOME\.dotnet\dotnet.exe"
    (Get-Command dotnet.exe -ErrorAction SilentlyContinue).Source
    "$env:ProgramFiles\dotnet\dotnet.exe"
)
foreach ($cli in $paths) {
    if (-not $cli -or -not (Test-Path -LiteralPath $cli -PathType Leaf)) { continue }
    $version = & $cli --version 2>$null
    if ($LASTEXITCODE -ne 0 -or $version -notlike '10.*') { continue }
    $env:DOTNET_ROOT = Split-Path -Parent $cli
    $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
    & $cli @args
    exit $LASTEXITCODE
}
Write-Error 'Install .NET SDK 10 from https://dotnet.microsoft.com/download/dotnet/10.0'
exit 1
