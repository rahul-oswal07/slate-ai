using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.SinceYesterday;

namespace SlateAi.Api.Tests.Features.SinceYesterday;

public sealed class SinceYesterdayWindowTests
{
    private static readonly DateOnly Wed = new(2026, 12, 16);
    private static bool NotSunday(DateOnly day) => day.DayOfWeek != DayOfWeek.Sunday;
    private static DateTimeOffset At(DateOnly day, int hour) => SchoolClock.At(day, new TimeOnly(hour, 0));
    private static DateTimeOffset Midnight(DateOnly day) => SchoolClock.At(day, TimeOnly.MinValue);

    [Fact]
    public void Never_opened_goes_back_to_the_start_of_the_previous_school_day()
    {
        Assert.Equal(Midnight(Wed.AddDays(-1)), SinceYesterdayWindow.Since(Wed, null, null, NotSunday));
        // Monday: Sunday isn't a school day, so from Saturday.
        Assert.Equal(Midnight(Wed.AddDays(-4)), SinceYesterdayWindow.Since(Wed.AddDays(-2), null, null, NotSunday));
    }

    [Fact]
    public void An_open_yesterday_evening_still_shows_all_of_yesterday() =>
        Assert.Equal(Midnight(Wed.AddDays(-1)), SinceYesterdayWindow.Since(Wed, At(Wed.AddDays(-1), 19), null, NotSunday));

    [Fact]
    public void After_days_away_it_goes_back_to_her_last_open() =>
        Assert.Equal(At(Wed.AddDays(-6), 8), SinceYesterdayWindow.Since(Wed, At(Wed.AddDays(-6), 8), At(Wed.AddDays(-7), 8), NotSunday));

    [Fact]
    public void Opening_it_again_the_same_day_keeps_the_window() =>
        Assert.Equal(At(Wed.AddDays(-6), 8), SinceYesterdayWindow.Since(Wed, At(Wed, 8), At(Wed.AddDays(-6), 8), NotSunday));

    [Fact]
    public void No_school_day_found_means_yesterday() =>
        Assert.Equal(Midnight(Wed.AddDays(-1)), SinceYesterdayWindow.Since(Wed, null, null, _ => false));
}
