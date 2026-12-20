# SKUD

Каркас веб-приложения для журнала отметок СКУД. Стек проекта — C#, .NET 10 LTS, ASP.NET Core Razor Pages и MySQL 8.4. Для доступа к БД подключены MySqlConnector и Dapper, для CSV — CsvHelper, для будущих тестов — xUnit.

## Запуск в Windows

Понадобятся .NET 10 SDK и MySQL Community Server 8.4 для Windows x64. Все команды выполняются в PowerShell из корня репозитория.

1. Распакуйте [ZIP-архив MySQL 8.4](https://dev.mysql.com/downloads/mysql/8.4.html) в `.mysql`. Если имя папки отличается от `mysql-8.4.13.1-winx64`, передайте её путь через `-MySqlHome`. Запустите локальный процесс MySQL.

   ```powershell
   .\scripts\Start-DevDatabase.ps1
   ```

   При первом запуске скрипт создаёт отдельную базу `skud` и пользователя `skud_app`. По умолчанию сервер слушает `127.0.0.1:3307`. Если порт уже занят, укажите `-Port 3308` при первом запуске и используйте тот же порт дальше. Параметры подключения находятся в `.mysql/client.ini`.

2. Соберите решение и запустите веб-каркас.

   ```powershell
   dotnet build SKUD.slnx
   dotnet run --project src/Skud.Web --no-build -- --urls http://127.0.0.1:5080
   ```

   Адрес страницы — http://127.0.0.1:5080/. При локальной установке SDK в `.dotnet` используйте `& .\.dotnet\dotnet.exe` вместо `dotnet`.

3. Чтобы остановить MySQL с сохранением данных, используйте `mysqladmin.exe` из того же архива.

   ```powershell
   & .\.mysql\mysql-8.4.13.1-winx64\bin\mysqladmin.exe --defaults-file=.mysql/admin.ini shutdown
   ```

## Состав решения

- `src/Skud.Web` — стартовая Razor-страница и конфигурация веб-хоста.
- `tests/Skud.Web.Tests` — проект xUnit для будущих тестов.
- `scripts/Start-DevDatabase.ps1` — локальный запуск MySQL. Бинарные файлы, данные и учётные данные находятся в игнорируемой Git папке `.mysql`.

## Импорт тестовых отметок

Команда `import-json` принимает UTF-8 файл с массивом событий одного источника. Пример с двумя разными сотрудниками с одинаковыми ФИО находится в `examples/marks.json`. Это тестовый формат проекта. `eventId` и `employeeId` — положительные целые числа. Фамилия `lastName`, имя `firstName` и необязательное отчество `patronymic` хранятся в справочнике сотрудников. Отметка содержит ссылку на сотрудника и время. Время `occurredAt` задаётся с точностью до секунды со смещением или с суффиксом Z и сохраняется в UTC.

После запуска локальной базы примените схему и запустите импорт из корня проекта:

```powershell
$mysql = '.\.mysql\mysql-8.4.13.1-winx64\bin\mysql.exe'
Get-Content -Raw db/001_access_marks.sql | & $mysql --defaults-file=.mysql/client.ini
Get-Content -Raw db/002_employee_names.sql | & $mysql --defaults-file=.mysql/client.ini
$config = ConvertFrom-StringData ((Get-Content .mysql/client.ini | Where-Object { $_ -match '=' }) -join [Environment]::NewLine)
$env:ConnectionStrings__Skud = "Server=$($config.host);Port=$($config.port);Database=$($config.database);User ID=$($config.user);Password=$($config.password)"
& .\.dotnet\dotnet.exe run --project src/Skud.Web -- import-json examples/marks.json
```

Повтор того же события пропускается. Если под прежним `eventId` пришли другие данные события или имя для прежнего `employeeId` отличается от справочника, импорт сообщает о конфликте и откатывает изменения всего файла.

Миграцию 002 применяют при остановленном импорте. Она переносит старые ФИО в порядке «фамилия имя [отчество]» и сохраняет идентификаторы и время отметок. При нескольких вариантах имени для одного сотрудника или неоднозначной записи миграция останавливается до изменения таблиц. Повторный запуск после успешной миграции допустим.

## Проверка перед публикацией ветки

Из корня проекта запустите `.\scripts\Test-EventImport.ps1` в PowerShell. Скрипт собирает приложение и вызывает его команду импорта на локальной MySQL. В консоли появятся входной JSON, счётчики импорта и строки базы. После первого запуска должны появиться две отметки с одинаковым ФИО и разными ID сотрудников, после второго — два повтора. Время 08:10 и 08:12 со смещением +07:00 сохраняется как 01:10 и 01:12 UTC. В третьем файле намеренно есть конфликт. Успешная проверка завершается строкой `PASS`, тестовые записи удаляются.

Для пошаговой отладки парсера откройте `SKUD.slnx` в Visual Studio с поддержкой .NET 10. Поставьте точку останова на `yield return new AccessMark` в `src/Skud.Web/Import/EventImport.cs`. В обозревателе тестов выберите `ConvertsTimeToUtc` и запустите «Отладить». Переменные `time` и `occurred` покажут исходную строку и разобранное время.
