using SlateAi.Api.Features.Lessons;
using SlateAi.Api.Features.Lessons.Voice;

namespace SlateAi.Api.Tests.Features.Lessons;

/// <summary>One class's lessons in memory. Locked: the mapping worker writes from a background thread.</summary>
public sealed class FakeLessonStore : ILessonStore
{
    private readonly object _gate = new();
    private readonly HashSet<Guid> _processed = [];

    public Dictionary<DateOnly, LessonRecord> Lessons { get; } = [];

    public ClassNames Names { get; set; } = new(["Ravi", "Ananya"], "Shobha");

    public int Starts { get; private set; }

    public LessonRecord? Day(DateOnly date)
    {
        lock (_gate)
        {
            return Lessons.GetValueOrDefault(date);
        }
    }

    /// <summary>Runs before each <see cref="GetDayAsync"/>: lets a test hold a read back until the worker has written.</summary>
    public Func<Task>? BeforeGetDay { get; set; }

    public async Task<LessonRecord?> GetDayAsync(Guid classId, DateOnly date, CancellationToken cancellationToken)
    {
        if (BeforeGetDay is { } wait)
        {
            await wait();
        }

        return Day(date);
    }

    public Task<IReadOnlyList<string>> LastConfirmedBeforeAsync(Guid classId, DateOnly date, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(Lessons.Where(l => l.Key < date && l.Value.Status == LessonValues.Confirmed)
                .OrderByDescending(l => l.Key).Select(l => l.Value.CompetencyIds).FirstOrDefault() ?? []);
        }
    }

    public Task<LessonRecord> SaveConfirmedAsync(
        Guid classId, Guid clientRequestId, DateOnly date, IReadOnlyList<string> competencyIds, string source,
        LessonFeedbackRecord? feedback, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_processed.Add(clientRequestId))
            {
                var lesson = Lessons.GetValueOrDefault(date);
                if (feedback is not null && lesson?.MappingStartedAt == feedback.MappingStartedAt)
                {
                    var saved = Feedback.FindIndex(f => f.Feedback.Date == date && f.Feedback.MappingStartedAt == feedback.MappingStartedAt);
                    if (saved >= 0)
                    {
                        Feedback[saved] = Feedback[saved] with { Feedback = feedback };
                    }
                    else if (lesson.Status is LessonValues.Mapped or LessonValues.Low)
                    {
                        Feedback.Add(new SavedLessonFeedback(Guid.NewGuid(), classId, DateTimeOffset.UnixEpoch, feedback));
                    }
                }

                // Like the real one: what the note gave (its start, A1's summary) stays on the day's row.
                Lessons[date] = lesson is null
                    ? new LessonRecord(competencyIds, source, LessonValues.Confirmed)
                    : lesson with { CompetencyIds = competencyIds, Source = source, Status = LessonValues.Confirmed };
            }

            return Task.FromResult(Lessons[date]);
        }
    }

    public Task<LessonFeedbackRecord?> FindFeedbackAsync(
        Guid classId, DateOnly date, DateTimeOffset mappingStartedAt, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(
                Feedback.FirstOrDefault(f => f.Feedback.Date == date && f.Feedback.MappingStartedAt == mappingStartedAt)?.Feedback);
        }
    }

    /// <summary>Eval cases saved by confirming over a match (T-102), oldest first.</summary>
    public List<SavedLessonFeedback> Feedback { get; } = [];

    public Task<IReadOnlyList<SavedLessonFeedback>> ListFeedbackAsync(DateOnly? from, int limit, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<SavedLessonFeedback>>(
                Feedback.Where(f => from is null || f.Feedback.Date >= from).Reverse().Take(limit).ToList());
        }
    }

    public Task<VoiceStart> StartVoiceAsync(
        Guid classId, Guid clientRequestId, DateOnly date, DateTimeOffset startedAt, bool replaceConfirmed, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_processed.Contains(clientRequestId))
            {
                return Task.FromResult(VoiceStart.Replay);
            }

            if (Lessons.GetValueOrDefault(date)?.Status == LessonValues.Confirmed && !replaceConfirmed)
            {
                return Task.FromResult(VoiceStart.AlreadyConfirmed);
            }

            _processed.Add(clientRequestId);
            Starts++;
            Lessons[date] = new LessonRecord([], LessonValues.Voice, LessonValues.Processing, MappingStartedAt: startedAt);
            return Task.FromResult(VoiceStart.Started);
        }
    }

    public Task SaveMappingAsync(
        Guid classId, DateOnly date, DateTimeOffset startedAt, A1Result result, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (Lessons.GetValueOrDefault(date) is { Status: LessonValues.Processing } lesson && lesson.MappingStartedAt == startedAt)
            {
                Lessons[date] = lesson with
                {
                    CompetencyIds = result.CompetencyIds,
                    Status = result.Status,
                    SummaryKn = result.SummaryKn,
                    SummaryEn = result.SummaryEn,
                    ExamplesUsed = result.ExamplesUsed,
                    Confidence = result.Confidence,
                };
            }

            return Task.CompletedTask;
        }
    }

    public Task<ClassNames> GetNamesAsync(Guid classId, CancellationToken cancellationToken) => Task.FromResult(Names);
}
