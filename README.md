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

На этом этапе доступны стартовая страница и отдельная база для разработки. Схема предметной области, разбор отметок, журнал и выгрузка относятся к следующему этапу.
