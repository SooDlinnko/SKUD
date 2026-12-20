param(
    [string]$Url = 'http://127.0.0.1:5080'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$previousConnection = $env:ConnectionStrings__Skud
Push-Location $repo
try {
    if (-not (Test-Path .mysql/client.ini)) {
        throw 'Start the local database with scripts/Start-DevDatabase.ps1 first.'
    }
    $config = ConvertFrom-StringData ((Get-Content .mysql/client.ini | Where-Object { $_ -match '=' }) -join [Environment]::NewLine)
    $env:ConnectionStrings__Skud = "Server=$($config.host);Port=$($config.port);Database=$($config.database);User ID=$($config.user);Password=$($config.password)"
    $sdk = if (Test-Path .dotnet/dotnet.exe) { './.dotnet/dotnet.exe' } else { 'dotnet' }
    & $sdk run --project src/Skud.Web -- --urls $Url
    if ($LASTEXITCODE) { throw "The web journal exited with code $LASTEXITCODE." }
}
finally {
    $env:ConnectionStrings__Skud = $previousConnection
    Pop-Location
}
