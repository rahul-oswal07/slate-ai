using Microsoft.Extensions.Options;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.EveningMessages;
using SlateAi.Api.Features.LessonAudio;
using SlateAi.Api.Features.TodaysMessage;

namespace SlateAi.Api.Features.Jobs;

/// <summary>Where a class's evening messages are tonight (T-162).</summary>
public static class TonightState
{
    /// <summary>Every family due one has it.</summary>
    public const string Sent = "sent";

    /// <summary>They go at <see cref="Tonight.Until"/>; null: on the next run.</summary>
    public const string Goes = "goes";

    /// <summary>Held while something is being written, or until the teacher approves it.</summary>
    public const string Held = "held";

    /// <summary>Nothing can go: <see cref="Tonight.Reason"/> is an <see cref="EveningBlock"/>.</summary>
    public const string Blocked = "blocked";

    /// <summary>No child is absent, or no absent child's family gets messages.</summary>
    public const string Nobody = "nobody";
}

/// <param name="Reason">Why it is held ("todaysWriting", "todaysReady", "clipWriting", "clipReady") or blocked.</param>
/// <param name="Until">When they go if nobody does anything; null while something is being written, and once that time has passed.</param>
/// <param name="Families">Absent children whose family gets (or got) the message.</param>
public sealed record Tonight(string State, string? Reason, DateTimeOffset? Until, int Absent, int Families, int Sent)
{
    /// <summary>The same plan and the same schedule as the 6 pm job and Today's card (T-86). Pure.</summary>
    public static Tonight For(
        EveningDayResponse day, IReadOnlyList<LessonAudioRow> clips, TodaysMessageRow? todays, DateTimeOffset now,
        DateTimeOffset sendAt, EveningOptions options)
    {
        Tonight At(string state, string? reason = null, DateTimeOffset? until = null) =>
            new(state, reason, until, day.Absent, day.Families, day.Sent);

        if (day.Sent > 0 && day.Sent == day.Families)
        {
            return At(TonightState.Sent);
        }

        if (day.Blocked is not null)
        {
            return At(TonightState.Blocked, day.Blocked);
        }

        if (day.Families == 0)
        {
            return At(TonightState.Nobody);
        }

        var next = EveningSchedule.Next(clips, todays, now, sendAt, options);
        if (next.Waiting is not { } waiting)
        {
            return At(TonightState.Goes, until: next.GoesAt > now ? next.GoesAt : null);
        }

        // Both can hold it; name the one that holds it longest, or is still being written.
        var alone = EveningSchedule.Next([], todays, now, sendAt, options);
        var what = alone.Waiting == waiting && alone.GoesAt == next.GoesAt ? "todays" : "clip";
        return At(TonightState.Held, what + (waiting == EveningWaiting.Writing ? "Writing" : "Ready"), next.GoesAt);
    }
}

public sealed record AdminTonight(Guid ClassId, Tonight Tonight);

/// <summary>Every class's evening messages now, for /admin/jobs (T-162) and the send alerts (T-201).</summary>
public sealed class TonightReader(
    IEveningStore evening,
    EveningSender sender,
    ILessonAudioStore lessonAudio,
    ITodaysMessageStore todaysMessages,
    IOptions<EveningOptions> options)
{
    public async Task<IReadOnlyList<AdminTonight>> GetAsync(DateOnly today, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var classes = new List<AdminTonight>();
        foreach (var classId in await evening.GetClassIdsAsync(cancellationToken))
        {
            if (await sender.PlanAsync(classId, today, cancellationToken) is { } day)
            {
                classes.Add(new AdminTonight(classId, Tonight.For(
                    day,
                    await lessonAudio.GetDayAsync(classId, today, cancellationToken),
                    await todaysMessages.GetAsync(classId, today, cancellationToken),
                    now,
                    SchoolClock.At(today, settings.SendAt),
                    settings)));
            }
        }

        return classes;
    }
}
