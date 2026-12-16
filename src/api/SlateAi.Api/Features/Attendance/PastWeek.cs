using Microsoft.AspNetCore.Http.HttpResults;
using SlateAi.Api.Features.CatchUps.Compression;

namespace SlateAi.Api.Features.Attendance;

/// <summary>
/// Looking back a week (T-170): every class can open a past week on Missed, Back today and Week, and nothing can be
/// written there. The demo class acting as a past day (T-134) has another clock, so for it that week is the current one.
/// </summary>
public static class PastWeek
{
    /// <summary>The Monday of <paramref name="date"/>'s school week.</summary>
    public static DateOnly MondayOf(DateOnly date) => CompressionPlanner.Week(date).From;

    /// <summary>Whether <paramref name="date"/> is in a week before the one <paramref name="today"/> is in.</summary>
    public static bool Is(DateOnly date, DateOnly today) => date < MondayOf(today);

    public static ValidationProblem ReadOnly() =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["date"] = ["A past week can't be changed."] });
}
