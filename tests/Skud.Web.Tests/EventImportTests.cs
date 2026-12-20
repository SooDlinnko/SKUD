using System.Text.Json;
using Skud.Web.Import;
using Xunit;

namespace Skud.Web.Tests;

public class EventImportTests
{
    [Theory]
    [InlineData("2026-12-01T08:10:00+07:00")]
    [InlineData("2026-12-01T01:10:00Z")]
    public void ConvertsTimeToUtc(string timestamp)
    {
        using var doc = JsonDocument.Parse($$"""
            [{"employeeId":1,"eventId":102,"lastName":"Иванов","firstName":"Иван","occurredAt":"{{timestamp}}"}]
            """);
        var mark = Assert.Single(EventImport.Parse(doc.RootElement));
        Assert.Equal(new DateTime(2026, 12, 1, 1, 10, 0, DateTimeKind.Utc), mark.OccurredUtc);
        Assert.Null(mark.Patronymic);
    }

    [Theory]
    [InlineData("2026-12-01T01:10:00")]
    [InlineData("2026-02-30T01:10:00Z")]
    public void RejectsAmbiguousOrInvalidTime(string timestamp)
    {
        using var doc = JsonDocument.Parse($$"""
            [{"employeeId":1,"eventId":102,"lastName":"Иванов","firstName":"Иван","occurredAt":"{{timestamp}}"}]
            """);
        Assert.Throws<InvalidDataException>(() => EventImport.Parse(doc.RootElement).ToArray());
    }
}
