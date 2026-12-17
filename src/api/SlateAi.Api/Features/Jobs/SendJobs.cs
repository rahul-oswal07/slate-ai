using System.Text.Json.Serialization;
using SlateAi.Api.Features.Attendance;

namespace SlateAi.Api.Features.Jobs;

/// <summary>The jobs the evening worker runs once a minute (T-162), in the order it runs them.</summary>
public static class SendJobs
{
    /// <summary>The evening messages (FR-20), from the send time until midnight.</summary>
    public const string Evening = "evening";

    /// <summary>Approved catch-ups (FR-08), at the same times.</summary>
    public const string CatchUps = "catchUps";

    /// <summary>The weekly star (T-125), at the same times on Saturday and Sunday.</summary>
    public const string WeeklyStar = "weeklyStar";

    /// <summary>Sends what the others queued to families' phones (T-40), all day.</summary>
    public const string Deliveries = "deliveries";

    public static readonly IReadOnlyList<string> All = [Evening, CatchUps, WeeklyStar, Deliveries];

    /// <summary>Whether the job does anything at <paramref name="now"/>. Pure.</summary>
    public static bool Due(string job, DateTimeOffset now, TimeOnly sendAt)
    {
        var today = SchoolClock.DateOf(now);
        return job == Deliveries || (RunsOn(job, today) && now >= SchoolClock.At(today, sendAt));
    }

    /// <summary>When the job next runs: in a minute while it is due, else its next send time. Pure.</summary>
    public static DateTimeOffset Next(string job, DateTimeOffset now, TimeOnly sendAt)
    {
        var soon = now + EveningMessages.EveningSendWorker.Interval;
        if (Due(job, now, sendAt) && Due(job, soon, sendAt))
        {
            return soon;
        }

        var day = SchoolClock.DateOf(now);
        while (!RunsOn(job, day) || SchoolClock.At(day, sendAt) <= now)
        {
            day = day.AddDays(1);
        }

        return SchoolClock.At(day, sendAt);
    }

    private static bool RunsOn(string job, DateOnly day) =>
        job != WeeklyStar || day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
}

/// <summary>What one run of a job did.</summary>
/// <param name="Sent">Messages it sent (or queued for families' phones).</param>
/// <param name="Held">Classes it held back, waiting for the teacher or for a message being written.</param>
/// <param name="Skipped">Families or messages it must not send to: no consent, stopped, no number.</param>
/// <param name="Failed">Classes or messages that failed.</param>
public sealed record JobOutcome(int Sent = 0, int Held = 0, int Skipped = 0, int Failed = 0)
{
    [JsonIgnore]
    public bool DidSomething => Sent + Held + Skipped + Failed > 0;

    public static JobOutcome operator +(JobOutcome a, JobOutcome b) =>
        new(a.Sent + b.Sent, a.Held + b.Held, a.Skipped + b.Skipped, a.Failed + b.Failed);
}
