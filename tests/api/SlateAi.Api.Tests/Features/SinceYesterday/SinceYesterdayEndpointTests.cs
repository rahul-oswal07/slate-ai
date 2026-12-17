using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.SinceYesterday;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.SinceYesterday;

public sealed class SinceYesterdayEndpointTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly Guid ClassId = Guid.NewGuid();
    private static readonly Guid OtherClassId = Guid.NewGuid();
    private static readonly Guid TeacherId = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 12, 16); // a Wednesday
    private static readonly Guid Ravi = Guid.NewGuid();
    private readonly FakeStore _store = new();

    private static string Url(Guid classId) => $"/api/classes/{classId}/since-yesterday";
    private static DateTimeOffset At(int daysBack, int hour) => SchoolClock.At(Today.AddDays(-daysBack), new TimeOnly(hour, 0));
    private static FamilyUpdate Update(string kind, int daysBack, int hour, string? level = null, string? category = null) =>
        new(Ravi, "Ravi", kind, Today.AddDays(-daysBack), At(daysBack, hour), level, category);

    [Fact]
    public async Task Lists_what_families_did_the_latest_first_without_todays_own_answers()
    {
        _store.Updates[ClassId] =
        [
            Update(UpdateKind.Picture, 1, 19, "needsHelp"),
            Update(UpdateKind.Reason, 1, 20, category: "unwell"),
            Update(UpdateKind.Picture, 0, 7, "gotIt"), // in today's own table
            Update(UpdateKind.Stopped, 0, 6),
            Update(UpdateKind.Help, 1, 18, category: "callMe"),
            Update(UpdateKind.CatchUp, 2, 18, "gotIt"), // before the window
        ];
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);

        var body = (await client.GetFromJsonAsync<SinceYesterdayResponse>(Url(ClassId), Ct))!;

        Assert.Equal(At(1, 0), body.Since);
        // Help first (T-181), though it is the oldest.
        Assert.Equal([UpdateKind.Help, UpdateKind.Stopped, UpdateKind.Reason, UpdateKind.Picture], body.Updates.Select(u => u.Kind));
        Assert.Equal(("Ravi", "needsHelp", Today.AddDays(-1)), (body.Updates[3].FirstName, body.Updates[3].Level, body.Updates[3].Date));
        Assert.Equal(["callMe", null, "unwell", null], body.Updates.Select(u => u.Category));
    }

    [Fact]
    public async Task A_holiday_on_the_calendar_is_not_the_previous_school_day()
    {
        _store.Holidays.Add((Today.AddDays(-2), Today.AddDays(-1)));
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);

        // Monday and Tuesday off, Sunday and the second Saturday closed: Friday.
        Assert.Equal(At(5, 0), (await client.GetFromJsonAsync<SinceYesterdayResponse>(Url(ClassId), Ct))!.Since);
    }

    [Fact]
    public async Task Each_class_has_its_own_window_and_opening_one_keeps_todays()
    {
        _store.Opens[(ClassId, TeacherId)] = new(At(6, 8), null);
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);
        using var other = factory.CreateTeacherClient(OtherClassId, TeacherId);

        var before = (await client.GetFromJsonAsync<SinceYesterdayResponse>(Url(ClassId), Ct))!.Since;
        var request = new TodayOpenedRequest(Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync($"{Url(ClassId)}/opened", request, Ct)).StatusCode);
        var after = (await client.GetFromJsonAsync<SinceYesterdayResponse>(Url(ClassId), Ct))!.Since;

        Assert.Equal(At(6, 8), before);
        Assert.Equal(before, after);
        Assert.Equal(At(1, 0), (await other.GetFromJsonAsync<SinceYesterdayResponse>(Url(OtherClassId), Ct))!.Since);
        Assert.Equal((ClassId, TeacherId, request.ClientRequestId), Assert.Single(_store.Saved));
    }

    [Fact]
    public async Task Another_teachers_class_is_not_found_and_an_empty_request_id_is_400()
    {
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Url(OtherClassId), Ct)).StatusCode);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"{Url(ClassId)}/opened", new TodayOpenedRequest(Guid.Empty), Ct)).StatusCode);
        Assert.Empty(_store.Saved);
    }

    private ApiFactory Create() => FakeApi.Create(services =>
    {
        services.AddSingleton<ISinceYesterdayStore>(_store);
        services.AddSingleton<TimeProvider>(new FixedClock(At(0, 9)));
    });

    private sealed class FakeStore : ISinceYesterdayStore
    {
        public Dictionary<(Guid, Guid), TodayOpens> Opens { get; } = [];
        public List<(DateOnly, DateOnly)> Holidays { get; } = [];
        public Dictionary<Guid, List<FamilyUpdate>> Updates { get; } = [];
        public List<(Guid, Guid, Guid)> Saved { get; } = [];

        public Task<TodayOpens> OpensAsync(Guid classId, Guid teacherId, CancellationToken cancellationToken) =>
            Task.FromResult(Opens.GetValueOrDefault((classId, teacherId), new TodayOpens(null, null)));

        public Task<IReadOnlyList<(DateOnly From, DateOnly To)>> HolidaysAsync(
            DateOnly first, DateOnly last, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<(DateOnly From, DateOnly To)>>(Holidays);

        public Task<IReadOnlyList<FamilyUpdate>> UpdatesAsync(
            Guid classId, DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FamilyUpdate>>(
                [.. Updates.GetValueOrDefault(classId, []).Where(u => u.At >= since && u.At <= until)]);

        public Task SaveOpenedAsync(
            Guid classId, Guid teacherId, Guid clientRequestId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Saved.Add((classId, teacherId, clientRequestId));
            var opens = Opens.GetValueOrDefault((classId, teacherId), new TodayOpens(null, null));
            Opens[(classId, teacherId)] = new(now, opens.OpenedAt);
            return Task.CompletedTask;
        }
    }
}
