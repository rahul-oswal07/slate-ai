using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.Holidays;
using SlateAi.Api.Tests.Features.Attendance;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Holidays;

/// <summary>T-163: the school calendar on /admin/calendar.</summary>
public sealed class HolidayEndpointTests
{
    private const string Url = "/api/admin/holidays";
    private static readonly DateOnly Today = new(2026, 10, 14);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeHolidayStore _store = new();

    [Fact]
    public async Task Adds_a_break_once_and_removes_it()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();
        var dasara = new AddHolidayRequest(Guid.NewGuid(), "  Dasara ", new DateOnly(2026, 10, 19), new DateOnly(2026, 10, 24));

        await client.PostAsJsonAsync(Url, dasara, Ct);
        var replay = await client.PostAsJsonAsync(Url, dasara, Ct);
        var gandhi = await client.PostAsJsonAsync(Url, new AddHolidayRequest(Guid.NewGuid(), "Gandhi Jayanti", new DateOnly(2026, 10, 2), null), Ct);

        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var calendar = (await gandhi.Content.ReadFromJsonAsync<AdminCalendar>(Ct))!;
        Assert.Equal(Today, calendar.Today);
        Assert.Equal(["Gandhi Jayanti", "Dasara"], calendar.Holidays.Select(h => h.Name));
        Assert.Equal(new DateOnly(2026, 10, 2), calendar.Holidays[0].To);

        var removed = await client.DeleteAsync($"{Url}/{dasara.ClientRequestId}", Ct);
        Assert.Single((await removed.Content.ReadFromJsonAsync<AdminCalendar>(Ct))!.Holidays);

        // A late retry of the form doesn't bring back what was removed.
        await client.PostAsJsonAsync(Url, dasara, Ct);
        Assert.Single(_store.Holidays);
    }

    [Fact]
    public async Task Two_holidays_never_share_a_day()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();
        await client.PostAsJsonAsync(Url, new AddHolidayRequest(Guid.NewGuid(), "Dasara", new DateOnly(2026, 10, 19), new DateOnly(2026, 10, 24)), Ct);

        var second = await client.PostAsJsonAsync(Url, new AddHolidayRequest(Guid.NewGuid(), "Break", new DateOnly(2026, 10, 24), null), Ct);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Single(_store.Holidays);
    }

    [Theory]
    [InlineData("", "2026-10-19", null, "name")]
    [InlineData("Dasara", "2026-10-19", "2026-10-18", "to")]
    [InlineData("Dasara", "2026-10-19", "2027-10-24", "to")] // a mistyped year
    [InlineData("Dasara", "0001-01-01", null, "from")]
    public void Names_the_field_that_is_wrong(string name, string from, string? to, string field) =>
        Assert.Equal(
            [field],
            HolidayEndpoints.Validate(new AddHolidayRequest(Guid.NewGuid(), name, DateOnly.Parse(from), to is null ? null : DateOnly.Parse(to))).Keys);

    private ApiFactory Create() => FakeApi.Create(services =>
    {
        services.AddSingleton<IHolidayStore>(_store);
        services.AddSingleton<TimeProvider>(new FixedClock(SchoolClock.At(Today, new TimeOnly(12, 0))));
    });
}
