using SlateAi.Api.Features.Attendance;

namespace SlateAi.Api.Features.SinceYesterday;

/// <summary>
/// From when Today's "Since yesterday" card counts (T-164, D-53): since she last opened Today for this class, and always at
/// least since the start of the previous school day. Pure.
/// </summary>
public static class SinceYesterdayWindow
{
    /// <summary>The longest break it looks back over for a school day.</summary>
    public const int MaxDaysBack = 90;

    /// <param name="openedAt">Her latest open; today's doesn't count, so opening it again the same day changes nothing.</param>
    /// <param name="openedBefore">Her latest open on an earlier day than that one.</param>
    public static DateTimeOffset Since(
        DateOnly today, DateTimeOffset? openedAt, DateTimeOffset? openedBefore, Func<DateOnly, bool> isSchoolDay)
    {
        var atLeast = SchoolClock.At(PreviousSchoolDay(today, isSchoolDay), TimeOnly.MinValue);
        var last = openedAt is { } at && SchoolClock.DateOf(at) < today ? openedAt : openedBefore;
        return (last is { } l && l < atLeast ? l : atLeast).ToUniversalTime();
    }

    public static DateOnly PreviousSchoolDay(DateOnly today, Func<DateOnly, bool> isSchoolDay)
    {
        for (var back = 1; back <= MaxDaysBack; back++)
        {
            if (isSchoolDay(today.AddDays(-back)))
            {
                return today.AddDays(-back);
            }
        }

        return today.AddDays(-1);
    }
}
