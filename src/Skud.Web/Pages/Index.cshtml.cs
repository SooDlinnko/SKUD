using System.Globalization;
using Dapper;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace Skud.Web.Pages;

public sealed class IndexModel(IConfiguration configuration, ILogger<IndexModel> logger) : PageModel
{
    private const int PageSize = 50;
    private static readonly TimeZoneInfo Tomsk = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tomsk");

    public sealed record JournalRow(long EventId, long EmployeeId, string FullName, DateTime OccurredUtc)
    {
        public DateTime LocalTime => TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(OccurredUtc, DateTimeKind.Utc), Tomsk);
    }

    public IReadOnlyList<JournalRow> Rows { get; private set; } = [];
    public string Search { get; private set; } = "";
    public string From { get; private set; } = "";
    public string To { get; private set; } = "";
    public int CurrentPage { get; private set; } = 1;
    public bool HasNext { get; private set; }
    public string? Error { get; private set; }

    public async Task OnGetAsync(string? search, string? from, string? to, int p = 1)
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
                   {fullName} AS FullName, m.occurred_utc AS OccurredUtc
            FROM access_marks m
            JOIN employees e ON e.id = m.employee_id
            WHERE (@FromUtc IS NULL OR m.occurred_utc >= @FromUtc)
              AND (@ToUtc IS NULL OR m.occurred_utc < @ToUtc)
              AND (@Pattern IS NULL OR {fullName} LIKE @Pattern ESCAPE '!')
            ORDER BY m.occurred_utc DESC, m.event_id DESC
            LIMIT @Limit OFFSET @Offset
            """;
        var parameters = new
        {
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
            HasNext = result.Count > PageSize && CurrentPage < int.MaxValue;
            Rows = result.Take(PageSize).ToArray();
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
