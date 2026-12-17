using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.Attendance.Source;
using SlateAi.Api.Features.Auth;
using SlateAi.Api.Features.Demo;

namespace SlateAi.Api.Features.SinceYesterday;

/// <param name="Since">The start of the window (D-53).</param>
/// <param name="Updates">What families did since then, those asking for help first, then the latest; empty when nothing.</param>
public sealed record SinceYesterdayResponse(DateTimeOffset Since, IReadOnlyList<FamilyUpdate> Updates);

public sealed record TodayOpenedRequest(Guid ClientRequestId);

/// <summary>"Since yesterday" on Today (T-164, D-53): what families did since she last looked. Worked out in code; no AI.</summary>
public static class SinceYesterdayEndpoints
{
    public static IServiceCollection AddSinceYesterday(this IServiceCollection services) =>
        services.AddScoped<ISinceYesterdayStore, SinceYesterdayStore>();

    public static IEndpointRouteBuilder MapSinceYesterdayEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/classes/{classId:guid}/since-yesterday", GetAsync)
            .RequireClassOwner()
            .WithTags("Today")
            .WithSummary("What families did since she last opened Today, and at least since the previous school day began")
            .WithDescription(
                "Answers to a day's picture question or a catch-up's, reasons for absence, stopped messages and \"We need " +
                "help\" (T-181): help first, then the latest (T-164, D-53). Answers to today's own message are left out: Today shows them in its table. The window " +
                "is hers for this class and stays the same all day. No family number.");

        app.MapPost("/api/classes/{classId:guid}/since-yesterday/opened", OpenedAsync)
            .RequireClassOwner()
            .WithTags("Today")
            .WithSummary("Note that she opened Today for this class")
            .WithDescription(
                "Moves the start of tomorrow's window, never today's. Replaying a clientRequestId changes nothing, and " +
                "nothing is noted while the demo acts as a past day (T-134).");
        return app;
    }

    private static async Task<Ok<SinceYesterdayResponse>> GetAsync(
        Guid classId,
        ISinceYesterdayStore store,
        IOptions<SatsOptions> sats,
        TimeProvider clock,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var today = SchoolClock.Today(clock);
        var opens = http.User.GetTeacherId() is { } teacherId
            ? await store.OpensAsync(classId, teacherId, cancellationToken)
            : new TodayOpens(null, null);
        var holidays = await store.HolidaysAsync(today.AddDays(-SinceYesterdayWindow.MaxDaysBack), today, cancellationToken);
        var everyDay = sats.Value.EveryDayClassIds.Contains(classId);
        var since = SinceYesterdayWindow.Since(today, opens.OpenedAt, opens.OpenedBefore, day =>
            everyDay || (SchoolCalendar.IsSchoolDay(day, sats.Value.Holidays) && !holidays.Any(h => h.From <= day && h.To >= day)));
        var updates = await store.UpdatesAsync(classId, since, clock.GetUtcNow(), cancellationToken);
        return TypedResults.Ok(new SinceYesterdayResponse(since,
        [
            .. updates
                .Where(u => u.Kind != UpdateKind.Picture || u.Date != today)
                .OrderByDescending(u => u.Kind == UpdateKind.Help) // a family waiting for her never hides below the fold
                .ThenByDescending(u => u.At)
                .ThenBy(u => u.FirstName, StringComparer.Ordinal),
        ]));
    }

    private static async Task<Results<NoContent, ValidationProblem>> OpenedAsync(
        Guid classId,
        TodayOpenedRequest request,
        ISinceYesterdayStore store,
        TimeProvider clock,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["clientRequestId"] = ["Required."] });
        }

        if (SchoolDate.Current is null && http.User.GetTeacherId() is { } teacherId)
        {
            await store.SaveOpenedAsync(classId, teacherId, request.ClientRequestId, clock.GetUtcNow(), cancellationToken);
        }

        return TypedResults.NoContent();
    }
}
