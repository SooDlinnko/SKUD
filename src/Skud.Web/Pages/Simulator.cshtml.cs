using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;

namespace Skud.Web.Pages;

public sealed class SimulatorModel(IConfiguration configuration, ILogger<SimulatorModel> logger, JournalUpdates updates) : PageModel
{
    public sealed record EmployeeOption(long Id, string FullName);

    public IReadOnlyList<EmployeeOption> Employees { get; private set; } = [];
    public string? Error { get; private set; }

    [BindProperty]
    public long? EmployeeId { get; set; }

    [BindProperty]
    public string? EventKind { get; set; }

    public async Task OnGetAsync() => await LoadEmployeesAsync();

    public async Task<IActionResult> OnPostAsync()
    {
        var details = EventKind switch
        {
            "entry" => (Type: "passage", Direction: "in"),
            "exit" => (Type: "passage", Direction: "out"),
            "denied" => (Type: "denied", Direction: "in"),
            _ => default
        };

        if (!ModelState.IsValid || EmployeeId is null or <= 0 || details.Type is null)
            return BadRequest(new { message = "Выберите сотрудника и событие." });

        var connectionString = configuration.GetConnectionString("Skud");
        if (string.IsNullOrWhiteSpace(connectionString))
            return StatusCode(503, new { message = "Подключение к MySQL не настроено." });

        try
        {
            await using var db = new MySqlConnection(connectionString);
            var eventId = Random.Shared.NextInt64(1, long.MaxValue);
            var inserted = await db.ExecuteAsync(new CommandDefinition("""
                INSERT INTO access_marks (source_code, event_id, employee_id, occurred_utc, point_code, direction, event_type)
                SELECT 'SIMULATOR', @EventId, id, UTC_TIMESTAMP(), 'Учебный турникет', @Direction, @Type
                FROM employees WHERE id = @EmployeeId
                """, new { EmployeeId, EventId = eventId, details.Direction, details.Type },
                cancellationToken: HttpContext.RequestAborted));
            if (inserted == 0)
                return BadRequest(new { message = "Сотрудник не найден. Выберите его из списка." });

            updates.Publish();
            return new JsonResult(new { message = $"Тестовое событие № {eventId} записано в журнал." });
        }
        catch (MySqlException ex)
        {
            logger.LogWarning("Simulator insert failed with MySQL code {Code}.", ex.ErrorCode);
            return StatusCode(503, new { message = "Событие не удалось записать. Проверьте подключение к MySQL." });
        }
    }

    private async Task LoadEmployeesAsync()
    {
        var connectionString = configuration.GetConnectionString("Skud");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            DatabaseUnavailable();
            return;
        }

        try
        {
            await using var db = new MySqlConnection(connectionString);
            Employees = (await db.QueryAsync<EmployeeOption>(new CommandDefinition("""
                SELECT id AS Id, CONCAT_WS(' ', last_name, first_name, patronymic) AS FullName
                FROM employees
                ORDER BY last_name, first_name, patronymic, id
                """, cancellationToken: HttpContext.RequestAborted))).AsList();
        }
        catch (MySqlException ex)
        {
            logger.LogWarning("Simulator employee query failed with MySQL code {Code}.", ex.ErrorCode);
            DatabaseUnavailable();
        }
    }

    private void DatabaseUnavailable()
    {
        Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        Error = "Симулятор временно недоступен. Проверьте подключение к MySQL и миграции.";
    }
}
