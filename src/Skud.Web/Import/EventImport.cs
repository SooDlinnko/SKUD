using System.Globalization;
using System.Text.Json;
using Dapper;
using MySqlConnector;

namespace Skud.Web.Import;

public sealed record AccessMark(long EventId, long EmployeeId, string LastName, string FirstName,
    string? Patronymic, DateTime OccurredUtc, string Source, string? Point, string Direction, string EventType);

public static class EventImport
{
    public static IEnumerable<AccessMark> Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Ожидается массив отметок.");

        int row = 0;
        foreach (var item in root.EnumerateArray())
        {
            row++;
            if (item.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException($"Строка {row}: ожидается объект.");

            long Id(string field)
            {
                if (item.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.Number
                    && value.TryGetInt64(out long id) && id > 0)
                    return id;
                throw new InvalidDataException($"Строка {row}: проверьте {field}.");
            }
            string? Field(string field) =>
                item.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String
                    ? value.GetString() : null;

            string? Text(string field, int maxLength, bool optional = false)
            {
                if (optional && (!item.TryGetProperty(field, out var value) || value.ValueKind == JsonValueKind.Null))
                    return null;
                var part = Field(field)?.Trim();
                if (string.IsNullOrEmpty(part) || part.Length > maxLength)
                    throw new InvalidDataException($"Строка {row}: проверьте {field}.");
                return part;
            }

            string Choice(string field, params string[] allowed)
            {
                var value = Text(field, 24, optional: true) ?? "unknown";
                if (!allowed.Contains(value, StringComparer.Ordinal))
                    throw new InvalidDataException($"Строка {row}: неизвестное значение {field}.");
                return value;
            }

            var time = Field("occurredAt");
            if (!DateTimeOffset.TryParseExact(time, ["yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:ss'Z'"],
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var occurred))
                throw new InvalidDataException($"Строка {row}: occurredAt требует даты и времени со смещением.");
            yield return new AccessMark(Id("eventId"), Id("employeeId"), Text("lastName", 255)!,
                Text("firstName", 255)!, Text("patronymic", 255, optional: true), occurred.UtcDateTime,
                Text("source", 64, optional: true) ?? "", Text("point", 128, optional: true),
                Choice("direction", "in", "out", "unknown"),
                Choice("eventType", "passage", "denied", "access_granted", "other", "unknown"));
        }
    }

    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("Использование: import-json <файл.json>");
            return 2;
        }
        try
        {
            await using var input = File.OpenRead(args[1]);
            using var document = await JsonDocument.ParseAsync(input);
            var marks = Parse(document.RootElement).ToArray();
            var settings = Environment.GetEnvironmentVariable("ConnectionStrings__Skud");
            if (string.IsNullOrWhiteSpace(settings))
                throw new InvalidDataException("Задайте ConnectionStrings__Skud.");
            await using var db = new MySqlConnection(settings);
            await db.OpenAsync();
            await using var tx = await db.BeginTransactionAsync();
            int added = 0;
            foreach (var mark in marks)
            {
                await db.ExecuteAsync(
                    """
                    INSERT INTO employees (id, last_name, first_name, patronymic)
                    VALUES (@EmployeeId, @LastName, @FirstName, @Patronymic)
                    ON DUPLICATE KEY UPDATE id = employees.id
                    """, mark, tx);
                var sameEmployee = await db.QuerySingleAsync<int>("""
                    SELECT CAST(last_name AS BINARY) = CAST(@LastName AS BINARY)
                        AND CAST(first_name AS BINARY) = CAST(@FirstName AS BINARY)
                        AND (CAST(patronymic AS BINARY) <=> CAST(@Patronymic AS BINARY))
                    FROM employees WHERE id = @EmployeeId FOR UPDATE
                    """, mark, tx);
                if (sameEmployee != 1)
                    throw new InvalidDataException($"Конфликт имени для employeeId {mark.EmployeeId}.");
                try
                {
                    await db.ExecuteAsync("""
                        INSERT INTO access_marks (source_code, event_id, employee_id, occurred_utc, point_code, direction, event_type)
                        VALUES (@Source, @EventId, @EmployeeId, @OccurredUtc, @Point, @Direction, @EventType)
                        """, mark, tx);
                    added++;
                }
                catch (MySqlException ex) when (ex.Number == 1062)
                {
                    var same = await db.QuerySingleAsync<int>("""
                        SELECT employee_id = @EmployeeId AND occurred_utc = @OccurredUtc
                            AND (point_code <=> @Point) AND direction = @Direction AND event_type = @EventType
                        FROM access_marks WHERE source_code = @Source AND event_id = @EventId FOR UPDATE
                        """, mark, tx);
                    if (same != 1)
                        throw new InvalidDataException($"Конфликт данных для eventId {mark.EventId}.");
                }
            }
            await tx.CommitAsync();
            Console.WriteLine($"Добавлено: {added}. Повторов: {marks.Length - added}.");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or JsonException or MySqlException or InvalidDataException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}
