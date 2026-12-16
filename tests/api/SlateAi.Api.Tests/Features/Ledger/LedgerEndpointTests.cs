using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.Ledger;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Ledger;

public sealed class LedgerEndpointTests
{
    private static readonly Guid ClassId = Guid.NewGuid();

    [Fact]
    public async Task Returns_the_computed_ledger_for_the_class()
    {
        var child = new LedgerChildRow(Guid.NewGuid(), 1, "A");
        var day = new DateOnly(2026, 10, 12);
        var data = new LedgerData([child], [new RegisterRow(child.Id, day, Present: false)], []);

        var response = await GetAsync(ClassId, data);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var ledger = await response.Content.ReadFromJsonAsync<LedgerResponse>(TestContext.Current.CancellationToken);
        Assert.Equal(ClassId, ledger!.ClassId);
        var row = Assert.Single(ledger.Children);
        Assert.Equal(1, row.CurrentAbsenceDays);
        // "This week" ends today in IST, not at the latest register day.
        Assert.Equal(new DateOnly(2026, 10, 19), ledger.WeekOf);
        Assert.Equal(0, row.DaysAwayThisWeek);
        Assert.Empty(row.History);
    }

    [Fact]
    public async Task A_past_week_is_the_ledger_as_it_stood_then_with_each_lessons_status_now()
    {
        // Today is Wednesday 21 October. Away on Tuesday 13 and again on Monday 19.
        var child = new LedgerChildRow(Guid.NewGuid(), 1, "A");
        DateOnly first = new(2026, 10, 6), then = new(2026, 10, 13), later = new(2026, 10, 19);
        var data = new LedgerData(
            [child],
            [new(child.Id, first, true), new(child.Id, then, false), new(child.Id, then.AddDays(1), true), new(child.Id, later, false)],
            [new(Guid.NewGuid(), then, ["M3.SUB.BORROW"]), new(Guid.NewGuid(), later, ["M3.ADD.CARRY"])],
            [new(child.Id, new DateOnly(2026, 10, 12), ["M3.SUB.BORROW"], "kn", SchoolClock.At(later, new TimeOnly(18, 0)), "caughtUp", SchoolClock.At(later, new TimeOnly(19, 0)))]);

        var past = (await (await GetAsync(ClassId, data, week: "2026-10-14")).Content.ReadFromJsonAsync<LedgerResponse>(TestContext.Current.CancellationToken))!;
        var now = (await (await GetAsync(ClassId, data)).Content.ReadFromJsonAsync<LedgerResponse>(TestContext.Current.CancellationToken))!;

        Assert.Equal(new DateOnly(2026, 10, 12), past.WeekOf);
        Assert.Equal(new DateOnly(2026, 10, 5), past.FirstWeekOf);
        Assert.Equal(past.FirstWeekOf, now.FirstWeekOf);
        Assert.Equal(then, Assert.Single(past.Lessons).Date);
        var row = Assert.Single(past.Children);
        Assert.Equal((1, 0), (row.DaysAwayThisWeek, row.CurrentAbsenceDays));
        var missed = Assert.Single(row.MissedLessons); // not the one missed the week after
        Assert.Equal((then, LedgerStatus.CaughtUp), (missed.Date, missed.Status));
        Assert.Equal(new DateOnly(2026, 10, 19), now.WeekOf);
    }

    [Fact]
    public async Task This_week_asked_by_date_is_the_usual_ledger_and_a_future_week_is_400()
    {
        var data = new LedgerData([], [], []);

        var current = (await (await GetAsync(ClassId, data, week: "2026-10-19")).Content.ReadFromJsonAsync<LedgerResponse>(TestContext.Current.CancellationToken))!;

        Assert.Equal((new DateOnly(2026, 10, 19), null), (current.WeekOf, current.FirstWeekOf));
        Assert.Equal(HttpStatusCode.BadRequest, (await GetAsync(ClassId, data, week: "2026-10-26")).StatusCode);
    }

    [Fact]
    public async Task Unknown_class_is_404()
    {
        var response = await GetAsync(Guid.NewGuid(), new LedgerData([], [], []));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Requires_a_signed_in_teacher()
    {
        var response = await GetAsync(ClassId, new LedgerData([], [], []), signedInClassId: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Another_teachers_class_is_404()
    {
        var response = await GetAsync(ClassId, new LedgerData([], [], []), signedInClassId: Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static Task<HttpResponseMessage> GetAsync(Guid classId, LedgerData data, string? week = null) =>
        GetAsync(classId, data, signedInClassId: classId, week);

    private static async Task<HttpResponseMessage> GetAsync(
        Guid classId, LedgerData data, Guid? signedInClassId, string? week = null)
    {
        await using var factory = FakeApi.Create(services =>
        {
            services.AddSingleton<ILedgerStore>(new FakeLedgerStore(ClassId, data));
            services.AddSingleton<TimeProvider>(new FixedClock(new DateTimeOffset(2026, 10, 21, 9, 0, 0, TimeSpan.FromHours(5.5))));
        });
        using var client = signedInClassId is { } id ? factory.CreateTeacherClient(id) : factory.CreateHttpsClient();
        return await client.GetAsync($"/api/classes/{classId}/ledger{(week is null ? "" : $"?week={week}")}", TestContext.Current.CancellationToken);
    }

    private sealed class FakeLedgerStore(Guid classId, LedgerData data) : ILedgerStore
    {
        public Task<LedgerData?> LoadAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(id == classId ? data : null);
    }
}
