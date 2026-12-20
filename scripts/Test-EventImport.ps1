$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
Push-Location $repo
$oldConnection = $env:ConnectionStrings__Skud
$oldEncoding = [Console]::OutputEncoding
try {
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    & ./scripts/Start-DevDatabase.ps1
    $mysql = './.mysql/mysql-8.4.13.1-winx64/bin/mysql.exe'
    $sdk = if (Test-Path .dotnet/dotnet.exe) { './.dotnet/dotnet.exe' } else { 'dotnet' }
    function Query([string]$sql) {
        $rows = & $mysql --defaults-file=.mysql/client.ini --default-character-set=utf8mb4 --batch --skip-column-names --execute $sql
        if ($LASTEXITCODE) { throw 'MySQL query failed.' }
        return $rows
    }

    & $sdk build src/Skud.Web/Skud.Web.csproj --nologo
    if ($LASTEXITCODE) { throw 'Build failed.' }
    Query (Get-Content db/001_access_marks.sql -Raw)
    foreach ($migration in 'db/002_employee_names.sql', 'db/003_event_details.sql') {
        Get-Content $migration -Raw | & $mysql --defaults-file=.mysql/client.ini
        if ($LASTEXITCODE) { throw "Migration failed: $migration" }
    }
    $config = ConvertFrom-StringData ((Get-Content .mysql/client.ini | Where-Object { $_ -match '=' }) -join [Environment]::NewLine)
    $env:ConnectionStrings__Skud = "Server=$($config.host);Port=$($config.port);Database=$($config.database);User ID=$($config.user);Password=$($config.password)"
    $dll = 'src/Skud.Web/bin/Debug/net10.0/Skud.Web.dll'
    $marks = Get-Content examples/marks.json -Raw -Encoding UTF8 | ConvertFrom-Json
    $baseId = [BitConverter]::ToInt64([Guid]::NewGuid().ToByteArray(), 0) -band 0x0FFFFFFFFFFFFFFF
    $ids = @(($baseId + 1), ($baseId + 2), ($baseId + 3))
    $list = $ids -join ','
    $counts = "SELECT (SELECT COUNT(*) FROM access_marks WHERE event_id IN ($list)), (SELECT COUNT(*) FROM employees WHERE id IN ($list))"
    if ((Query $counts) -ne "0`t0") { throw 'Test IDs already exist. Rerun the check.' }
    $file = [IO.Path]::GetTempFileName()
    try {
        for ($i = 0; $i -lt 2; $i++) {
            $marks[$i].eventId = $ids[$i]
            $marks[$i].employeeId = $ids[$i]
        }
        $json = $marks | ConvertTo-Json
        [IO.File]::WriteAllText($file, $json)
        Write-Host "Input JSON:`n$json"
        Write-Host 'Before import: 0 events, 0 employees.'
        $snapshotSql = "SELECT m.event_id, m.employee_id, e.last_name, e.first_name, e.patronymic, m.occurred_utc FROM access_marks m JOIN employees e ON e.id = m.employee_id WHERE m.event_id IN ($list) ORDER BY m.event_id"
        foreach ($run in 1, 2) {
            Write-Host "Import #$run"
            & $sdk $dll import-json $file
            if ($LASTEXITCODE) { throw 'Import failed.' }
            if ((Query $counts) -ne "2`t2") { throw 'Expected two events and two employees.' }
            $rows = @(Query $snapshotSql)
            Write-Host "event_id`temployee_id`tlast_name`tfirst_name`tpatronymic`toccurred_utc"
            $rows | ForEach-Object { Write-Host $_ }
            foreach ($i in 0, 1) {
                $utc = @('2026-12-01 01:10:00', '2026-12-01 01:12:00')[$i]
                $mark = $marks[$i]
                if ($rows[$i] -cne "$($ids[$i])`t$($ids[$i])`t$($mark.lastName)`t$($mark.firstName)`t$($mark.patronymic)`t$utc") { throw 'Unexpected stored event.' }
            }
        }
        Write-Host 'Conflict check: a new row followed by an existing event ID with a different employee.'
        $marks[0].eventId = $ids[2]
        $marks[1].employeeId = $ids[2]
        [IO.File]::WriteAllText($file, ($marks | ConvertTo-Json))
        & $sdk $dll import-json $file
        if ($LASTEXITCODE -ne 1) { throw 'Expected the conflicting file to be rejected.' }
        if ((Query $counts) -ne "2`t2" -or (@(Query $snapshotSql) -join '|') -ne ($rows -join '|')) {
            throw 'Conflict changed stored data.'
        }
    } finally {
        Query "START TRANSACTION; DELETE FROM access_marks WHERE event_id IN ($list); DELETE FROM employees WHERE id IN ($list); COMMIT;"
        [IO.File]::Delete($file)
    }
    Write-Host 'PASS: import, replay, UTC, employee identity and rollback. Test records removed.'
} finally {
    $env:ConnectionStrings__Skud = $oldConnection
    [Console]::OutputEncoding = $oldEncoding
    Pop-Location
}
