param(
    [string]$MySqlHome,
    [ValidateRange(1024, 65535)]
    [int]$Port = 3307,
    [string]$StateDirectory
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$local = Join-Path $repo '.mysql'
if (-not $MySqlHome) {
    $MySqlHome = Join-Path $local 'mysql-8.4.13.1-winx64'
}
if ($StateDirectory) {
    $local = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($StateDirectory)
}
$localBootstrap = Join-Path $local 'bootstrap.sql'
$server = Join-Path $MySqlHome 'bin/mysqld.exe'
$client = Join-Path $MySqlHome 'bin/mysql.exe'
if (-not (Test-Path -LiteralPath $server) -or -not (Test-Path -LiteralPath $client)) {
    throw "MySQL binaries not found in $MySqlHome. See README.md."
}
$MySqlHome = (Resolve-Path -LiteralPath $MySqlHome).Path
$null = New-Item -Path $local -ItemType Directory -Force
$fileSystem = New-Object -ComObject Scripting.FileSystemObject
$MySqlHome = $fileSystem.GetFolder($MySqlHome).ShortPath
$local = $fileSystem.GetFolder($local).ShortPath
$server = Join-Path $MySqlHome 'bin/mysqld.exe'
$client = Join-Path $MySqlHome 'bin/mysql.exe'
$data = Join-Path $local 'data'
$serverConfig = Join-Path $local 'my.ini'
$clientConfig = Join-Path $local 'client.ini'
$bootstrap = Join-Path $local 'bootstrap.sql'
$log = Join-Path $local 'mysql-error.log'
$pidFile = Join-Path $local 'mysql.pid'

function Test-DevDatabase {
    if (-not (Test-Path -LiteralPath $clientConfig)) { return $false }
    & $client "--defaults-file=$clientConfig" --connect-timeout=2 --batch --execute 'SELECT 1' 2>$null | Out-Null
    return ($LASTEXITCODE -eq 0)
}

if (Test-Path -LiteralPath $clientConfig) {
    $configuredPort = (Select-String -LiteralPath $clientConfig -Pattern '^port=(\d+)$').Matches.Groups[1].Value
    if ($configuredPort -ne "$Port") {
        throw "The existing database is configured for port $configuredPort. Rerun with -Port $configuredPort."
    }
}

if (Test-DevDatabase) {
    [IO.File]::Delete($localBootstrap)
    Write-Output "MySQL is already running at 127.0.0.1:$Port."
    return
}

if (Test-Path -LiteralPath $pidFile) {
    $serverId = Get-Content -LiteralPath $pidFile -TotalCount 1
    if ($serverId -match '^\d+$' -and (Get-Process -Id $serverId -ErrorAction SilentlyContinue)) {
        throw 'A process is already using the MySQL PID file. Inspect .mysql/mysql-error.log.'
    }
}

if (-not (Test-Path -LiteralPath $data)) {
    $appPassword = [Guid]::NewGuid().ToString('N')
    $rootPassword = [Guid]::NewGuid().ToString('N')
    @"
ALTER USER 'root'@'localhost' IDENTIFIED BY '$rootPassword';
CREATE DATABASE IF NOT EXISTS skud CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;
CREATE USER IF NOT EXISTS 'skud_app'@'127.0.0.1' IDENTIFIED BY '$appPassword';
GRANT ALL PRIVILEGES ON skud.* TO 'skud_app'@'127.0.0.1';
"@ | Set-Content -LiteralPath $bootstrap -Encoding ascii
    @"
[client]
host=127.0.0.1
port=$Port
protocol=TCP
user=skud_app
password=$appPassword
database=skud
"@ | Set-Content -LiteralPath $clientConfig -Encoding ascii
    @"
[client]
user=root
password=$rootPassword
host=127.0.0.1
port=$Port
protocol=TCP
"@ | Set-Content -LiteralPath (Join-Path $local 'admin.ini') -Encoding ascii
}

if (-not (Test-Path -LiteralPath $clientConfig)) {
    throw 'The local data directory exists but .mysql/client.ini is missing.'
}

$configuration = @"
[mysqld]
basedir="$($MySqlHome.Replace('\', '/'))"
datadir="$($data.Replace('\', '/'))"
log-error="$($log.Replace('\', '/'))"
pid-file="$($pidFile.Replace('\', '/'))"
bind-address=127.0.0.1
port=$Port
mysqlx=OFF
skip-name-resolve
"@
[IO.File]::WriteAllText($serverConfig, $configuration)

if (-not (Test-Path -LiteralPath $data)) {
    & $server "--defaults-file=$serverConfig" --initialize-insecure
    if ($LASTEXITCODE -ne 0) { throw 'MySQL initialization failed. See .mysql/mysql-error.log.' }
}

$arguments = @("--defaults-file=`"$serverConfig`"")
if (Test-Path -LiteralPath $bootstrap) {
    $arguments += "--init-file=`"$bootstrap`""
}
$process = Start-Process -FilePath $server -ArgumentList $arguments -WindowStyle Hidden -PassThru
for ($attempt = 0; $attempt -lt 30; $attempt++) {
    if (Test-DevDatabase) {
        [IO.File]::Delete($localBootstrap)
        Write-Output "MySQL is ready at 127.0.0.1:$Port (database skud)."
        return
    }
    if ($process.HasExited) { break }
    Start-Sleep -Seconds 1
}
throw 'MySQL did not become ready. See .mysql/mysql-error.log.'
