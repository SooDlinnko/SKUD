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
        Assert.Equal("unknown", mark.EventType);
        Assert.Equal("unknown", mark.Direction);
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

    [Fact]
    public void PreservesDenialAndItsSource()
    {
        using var doc = JsonDocument.Parse("""
            [{"employeeId":1,"eventId":102,"lastName":"Иванов","firstName":"Иван",
              "occurredAt":"2026-12-01T08:10:00+07:00","source":"C3","point":"1","direction":"in","eventType":"denied"}]
            """);
        var mark = Assert.Single(EventImport.Parse(doc.RootElement));
        Assert.Equal(("C3", "1", "in", "denied"), (mark.Source, mark.Point, mark.Direction, mark.EventType));
    }

    [Fact]
    public void RejectsUnrecognizedEventType()
    {
        using var doc = JsonDocument.Parse("""
            [{"employeeId":1,"eventId":102,"lastName":"Иванов","firstName":"Иван",
              "occurredAt":"2026-12-01T08:10:00+07:00","eventType":"opened"}]
            """);
        Assert.Throws<InvalidDataException>(() => EventImport.Parse(doc.RootElement).ToArray());
    }
}
