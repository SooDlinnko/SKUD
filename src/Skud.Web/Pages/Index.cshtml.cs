using System.Globalization;
using System.Text;
using CsvHelper;
using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace Skud.Web.Pages;

public sealed class IndexModel(IConfiguration configuration, ILogger<IndexModel> logger) : PageModel
{
    private const int PageSize = 50;
    private static readonly TimeZoneInfo Tomsk = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tomsk");

    public sealed record JournalRow(long EventId, long EmployeeId, string FullName, DateTime OccurredUtc,
        string Source, string? Point, string Direction, string EventType)
    {
        public DateTime LocalTime => TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(OccurredUtc, DateTimeKind.Utc), Tomsk);
        public string DirectionLabel => Direction switch
        {
            "in" => "Вход",
            "out" => "Выход",
            _ => "Не указано"
        };
        public string EventLabel => EventType switch
        {
            "passage" => "Проход",
            "denied" => "Отказ",
            "access_granted" => "Доступ разрешён",
            "other" => "Другое",
            _ => "Не указан"
        };
    }

    public IReadOnlyList<JournalRow> Rows { get; private set; } = [];
    public string Search { get; private set; } = "";
    public string From { get; private set; } = "";
    public string To { get; private set; } = "";
    public int CurrentPage { get; private set; } = 1;
    public bool HasNext { get; private set; }
    public string? Error { get; private set; }

    public Task OnGetAsync(string? search, string? from, string? to, int p = 1) =>
        LoadRowsAsync(search, from, to, p, export: false);

    public async Task<IActionResult> OnGetCsvAsync(string? search, string? from, string? to)
    {
        await LoadRowsAsync(search, from, to, 1, export: true);
        if (Error is not null)
            return Page();

        using var output = new MemoryStream();
        await using (var writer = new StreamWriter(output, new UTF8Encoding(true), leaveOpen: true))
        using (var csv = CsvWriter.Create(writer, new CsvWriterOptions
        {
            Separator = ';',
            Injection = CsvInjection.Escape
        }, leaveOpen: true))
        {
            csv.WriteField("ФИО");
            csv.WriteField("Дата");
            csv.WriteField("Время");
            csv.EndRecord();
            foreach (var row in Rows)
            {
                var local = row.LocalTime;
                csv.WriteField(row.FullName);
                csv.WriteField(local.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture));
                csv.WriteField(local.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
                csv.EndRecord();
            }
        }
        return File(output.ToArray(), "text/csv; charset=utf-8", "skud-passages.csv");
    }

    private async Task LoadRowsAsync(string? search, string? from, string? to, int p, bool export)
    {
        Search = search?.Trim() ?? "";
        From = from ?? "";
        To = to ?? "";
        CurrentPage = Math.Max(1, p);

        if (!TryParseDate(From, out var start) || !TryParseDate(To, out var end) || start > end)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            Error = "Проверьте даты. Начало периода должно быть не позже окончания.";
            return;
        }

        var connectionString = configuration.GetConnectionString("Skud");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            Error = "Подключение к базе не настроено. Запустите журнал через scripts/Start-WebJournal.ps1.";
            return;
        }

        const string fullName = "CONCAT_WS(' ', e.last_name, e.first_name, e.patronymic)";
        var sql = $"""
            SELECT m.event_id AS EventId, m.employee_id AS EmployeeId,
                   {fullName} AS FullName, m.occurred_utc AS OccurredUtc, m.source_code AS Source,
                   m.point_code AS Point, m.direction AS Direction, m.event_type AS EventType
            FROM access_marks m
            JOIN employees e ON e.id = m.employee_id
            WHERE (@FromUtc IS NULL OR m.occurred_utc >= @FromUtc)
              AND (@ToUtc IS NULL OR m.occurred_utc < @ToUtc)
              AND (@Pattern IS NULL OR {fullName} LIKE @Pattern ESCAPE '!')
              AND (@PassagesOnly = FALSE OR m.event_type = 'passage')
            ORDER BY m.occurred_utc DESC, m.source_code DESC, m.event_id DESC
            """;
        if (!export)
            sql += "\nLIMIT @Limit OFFSET @Offset";
        var parameters = new
        {
            PassagesOnly = export,
            FromUtc = ToUtc(start),
            ToUtc = end == DateOnly.MaxValue ? null : ToUtc(end?.AddDays(1)),
            Pattern = Search.Length == 0 ? null : "%" +
                Search.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%",
            Limit = PageSize + 1,
            Offset = ((long)CurrentPage - 1) * PageSize
        };

        try
        {
            await using var db = new MySqlConnection(connectionString);
            var result = (await db.QueryAsync<JournalRow>(
                new CommandDefinition(sql, parameters, cancellationToken: HttpContext.RequestAborted))).AsList();
            HasNext = !export && result.Count > PageSize && CurrentPage < int.MaxValue;
            Rows = export ? result : result.Take(PageSize).ToArray();
        }
        catch (MySqlException ex)
        {
            logger.LogWarning("MySQL journal query failed with code {Code}.", ex.ErrorCode);
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            Error = "Журнал временно недоступен. Проверьте, что MySQL запущена и миграции применены.";
        }
    }

    private static bool TryParseDate(string text, out DateOnly? date)
    {
        date = null;
        if (text.Length == 0)
            return true;
        if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var parsed) || parsed.Year < 1000)
            return false;
        date = parsed;
        return true;
    }

    private static DateTime? ToUtc(DateOnly? date) =>
        date is null ? null : TimeZoneInfo.ConvertTimeToUtc(date.Value.ToDateTime(TimeOnly.MinValue), Tomsk);
}
