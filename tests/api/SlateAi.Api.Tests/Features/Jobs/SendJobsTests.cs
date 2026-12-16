using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.EveningMessages;
using SlateAi.Api.Features.Jobs;
using SlateAi.Api.Features.LessonAudio;
using SlateAi.Api.Features.TodaysMessage;

namespace SlateAi.Api.Tests.Features.Jobs;

/// <summary>When each job runs, and where a class's messages are tonight (T-162).</summary>
public sealed class SendJobsTests
{
    private static readonly TimeOnly SendAt = new(18, 0);

    // 20 Oct 2026 is a Tuesday, 24 Oct a Saturday, 25 Oct a Sunday.
    [Theory]
    [InlineData(SendJobs.Evening, 20, 17, 59, false, 20, 18, 0)]
    [InlineData(SendJobs.Evening, 20, 18, 0, true, 20, 18, 1)]
    [InlineData(SendJobs.CatchUps, 20, 23, 59, true, 21, 18, 0)]
    [InlineData(SendJobs.Evening, 21, 0, 0, false, 21, 18, 0)]
    [InlineData(SendJobs.WeeklyStar, 20, 19, 0, false, 24, 18, 0)]
    [InlineData(SendJobs.WeeklyStar, 24, 18, 30, true, 24, 18, 31)]
    [InlineData(SendJobs.WeeklyStar, 25, 23, 59, true, 31, 18, 0)]
    [InlineData(SendJobs.Deliveries, 20, 9, 0, true, 20, 9, 1)]
    public void Each_job_runs_at_its_own_times_in_IST(
        string job, int day, int hour, int minute, bool due, int nextDay, int nextHour, int nextMinute)
    {
        var now = At(day, hour, minute).ToUniversalTime();

        Assert.Equal(due, SendJobs.Due(job, now, SendAt));
        Assert.Equal(At(nextDay, nextHour, nextMinute), SendJobs.Next(job, now, SendAt));
    }

    [Fact]
    public void Tonight_says_sent_goes_nobody_or_blocked()
    {
        Assert.Equal(TonightState.Sent, For(Day(families: 2, sent: 2)).State);
        Assert.Equal((TonightState.Goes, null), (For(Day(families: 2, sent: 1)).State, For(Day(families: 2, sent: 1)).Until)); // the next run
        Assert.Equal(TonightState.Nobody, For(Day(families: 0, sent: 0)).State);
        var blocked = For(Day(families: 2, sent: 0, blocked: EveningBlock.LessonNotConfirmed));
        Assert.Equal((TonightState.Blocked, EveningBlock.LessonNotConfirmed), (blocked.State, blocked.Reason));
        // A message that went before the lesson was changed stays sent.
        Assert.Equal(TonightState.Sent, For(Day(families: 2, sent: 2, blocked: EveningBlock.LessonNotConfirmed)).State);
    }

    [Fact]
    public void Tonight_names_what_holds_the_class_and_until_when()
    {
        var now = At(20, 18, 2);
        var day = Day(families: 2, sent: 0);

        Assert.Equal((TonightState.Held, "todaysWriting", null), Held(day, [], Todays(TodaysMessageStatus.Generating, now), now));
        Assert.Equal((TonightState.Held, "todaysReady", At(20, 18, 6)), Held(day, [], Todays(TodaysMessageStatus.Ready, At(20, 18, 1)), now));
        Assert.Equal((TonightState.Held, "clipWriting", null), Held(day, [Clip(LessonAudioStatus.Generating, now)], null, now));
        // The clip was ready later than today's message, so it is what still holds the class.
        Assert.Equal(
            (TonightState.Held, "clipReady", At(20, 18, 7)),
            Held(day, [Clip(LessonAudioStatus.Ready, At(20, 18, 2))], Todays(TodaysMessageStatus.Ready, At(20, 18, 1)), now));
    }

    private static (string, string?, DateTimeOffset?) Held(
        EveningDayResponse day, IReadOnlyList<LessonAudioRow> clips, TodaysMessageRow? todays, DateTimeOffset now)
    {
        var tonight = Tonight.For(day, clips, todays, now, At(20, 18, 0), new EveningOptions());
        return (tonight.State, tonight.Reason, tonight.Until);
    }

    private static Tonight For(EveningDayResponse day) => Tonight.For(day, [], null, At(20, 18, 2), At(20, 18, 0), new EveningOptions());

    private static EveningDayResponse Day(int families, int sent, string? blocked = null) =>
        new(new DateOnly(2026, 10, 20), blocked, true, true, 3, families, sent, SendAt, []);

    private static LessonAudioRow Clip(string status, DateTimeOffset updatedAt) =>
        JobEndpointTests.Clip(Guid.NewGuid(), new DateOnly(2026, 10, 20), status, updatedAt);

    private static TodaysMessageRow Todays(string status, DateTimeOffset updatedAt) => new(
        Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 10, 20), ["M3.SUB.BORROW"], status, 1, null, null, null, null, updatedAt, false);

    private static DateTimeOffset At(int day, int hour, int minute) => SchoolClock.At(new DateOnly(2026, 10, day), new TimeOnly(hour, minute));
}
