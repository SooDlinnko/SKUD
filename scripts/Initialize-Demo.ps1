param(
    [ValidateRange(1024, 65535)]
    [int]$Port = 3307,
    [string]$StateDirectory
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$demoState = if ($StateDirectory) {
    $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($StateDirectory)
} else {
    Join-Path $repo '.mysql'
}
$previousConnection = $env:ConnectionStrings__Skud
Push-Location $repo
try {
    $sdk = if (Test-Path .dotnet/dotnet.exe) { './.dotnet/dotnet.exe' } else { 'dotnet' }
    $output = Join-Path $repo '.dotnet/demo-import'
    & $sdk build src/Skud.Web/Skud.Web.csproj --nologo --output $output
    if ($LASTEXITCODE) { throw 'SKUD build failed.' }

    & ./scripts/Start-DevDatabase.ps1 -StateDirectory $demoState -Port $Port
    $mysql = './.mysql/mysql-8.4.13.1-winx64/bin/mysql.exe'
    $shortState = (New-Object -ComObject Scripting.FileSystemObject).GetFolder($demoState).ShortPath
    $clientConfig = Join-Path $shortState 'client.ini'
    foreach ($migration in Get-ChildItem db -Filter '*.sql' -File | Sort-Object Name) {
        Get-Content -LiteralPath $migration.FullName -Raw | & $mysql "--defaults-file=$clientConfig"
        if ($LASTEXITCODE) { throw "Migration failed: $($migration.Name)" }
    }

    $settings = ConvertFrom-StringData ((Get-Content -LiteralPath $clientConfig | Where-Object { $_ -match '=' }) -join [Environment]::NewLine)
    $env:ConnectionStrings__Skud = "Server=$($settings.host);Port=$($settings.port);Database=$($settings.database);User ID=$($settings.user);Password=$($settings.password)"
    & $sdk (Join-Path $output 'Skud.Web.dll') import-json examples/kd-marks.json
    if ($LASTEXITCODE) { throw 'Demo events could not be imported.' }
    Write-Output "Demo data is ready in the local MySQL database on port $Port."
}
finally {
    $env:ConnectionStrings__Skud = $previousConnection
    Pop-Location
}
