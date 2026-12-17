using Microsoft.AspNetCore.Http.HttpResults;
using SlateAi.Api.Curriculum;

namespace SlateAi.Api.Features.Lessons;

/// <summary>
/// One saved eval case (T-102), in the shape of <c>evals/cases/a1-lesson-mapping.json</c> plus what A1 offered.
/// </summary>
/// <param name="Transcript">A1's Kannada summary of her note (English when there is none). It stands in for the
/// transcript, which is never stored.</param>
/// <param name="Expected">The first lesson she confirmed (book order).</param>
/// <param name="AlsoAcceptable">The other lessons she confirmed.</param>
/// <param name="Matched">A1's ranked match, as she saw it.</param>
/// <param name="InEval">The A1 eval can run it: there is a summary, and the built-in curriculum, which the eval maps to,
/// has every lesson she confirmed (T-158).</param>
public sealed record LessonFeedbackCase(
    string Id,
    string? Transcript,
    string Expected,
    IReadOnlyList<string> AlsoAcceptable,
    string Outcome,
    string ConfirmedVia,
    string MatchStatus,
    IReadOnlyList<string> Matched,
    double? Confidence,
    string? SummaryEn,
    IReadOnlyList<string> ExamplesUsed,
    int PromptVersion,
    Guid ClassId,
    DateOnly Date,
    DateTimeOffset SavedAt,
    bool InEval);

public sealed record LessonFeedbackName(string NameKn, string NameEn);

/// <param name="Lessons">The names of the lessons in the cases, by ID; one no longer in its class's book is left out (T-158).</param>
public sealed record LessonFeedbackCases(
    IReadOnlyList<LessonFeedbackCase> Cases, IReadOnlyDictionary<string, LessonFeedbackName> Lessons);

/// <summary>Her lesson corrections as A1 eval cases (T-102), on the admin pages (admin only, D-131).</summary>
public static class LessonFeedbackEndpoints
{
    public const int MaxCases = 500;

    public static IEndpointRouteBuilder MapLessonFeedbackEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/lesson-feedback", ListAsync)
            .WithTags("Admin")
            .WithSummary("Teachers' lesson confirmations over A1's match, as A1 eval cases")
            .WithDescription(
                "Newest first, at most 500; from=YYYY-MM-DD keeps the lesson days from then on. Each case is what A1 " +
                "matched for a note and what the teacher confirmed (accepted, edited or replaced). `transcript` is A1's " +
                "own summary of the note: the transcript and audio are never stored, and no names are kept. inEval says whether " +
                "the A1 eval can run the case, and lessons names the lessons by ID. Admin page; " +
                "admin only (D-131).");
        return app;
    }

    private static async Task<Ok<LessonFeedbackCases>> ListAsync(
        DateOnly? from, ILessonStore store, ICurriculumProvider curricula, BuiltInCurriculum builtIn, HttpContext http,
        CancellationToken cancellationToken)
    {
        Admin.AdminEndpoints.NoStore(http);
        var saved = await store.ListFeedbackAsync(from, MaxCases, cancellationToken);
        var lessons = new Dictionary<string, LessonFeedbackName>(StringComparer.Ordinal);
        foreach (var ofClass in saved.GroupBy(s => s.ClassId))
        {
            var book = await curricula.ForClassAsync(ofClass.Key, cancellationToken);
            foreach (var id in ofClass.SelectMany(s => s.Feedback.MatchedCompetencyIds.Concat(s.Feedback.ChosenCompetencyIds)))
            {
                // The class may have changed books since.
                if ((book.Get(id) ?? builtIn.Graph.Get(id)) is { } lesson)
                {
                    lessons.TryAdd(id, new LessonFeedbackName(lesson.NameKn, lesson.NameEn));
                }
            }
        }

        return TypedResults.Ok(new LessonFeedbackCases(saved.Select(s => Case(s, builtIn.Graph)).ToList(), lessons));
    }

    internal static LessonFeedbackCase Case(SavedLessonFeedback saved, CurriculumGraph evalCurriculum)
    {
        var f = saved.Feedback;
        return new LessonFeedbackCase(
            $"feedback-{f.Date:yyyy-MM-dd}-{saved.Id.ToString("N")[..8]}",
            f.SummaryKn ?? f.SummaryEn,
            f.ChosenCompetencyIds[0],
            f.ChosenCompetencyIds.Skip(1).ToList(),
            f.Outcome,
            f.ConfirmedVia,
            f.MatchStatus,
            f.MatchedCompetencyIds,
            f.Confidence,
            f.SummaryEn,
            f.ExamplesUsed,
            f.PromptVersion,
            saved.ClassId,
            f.Date,
            saved.CreatedAt,
            (f.SummaryKn ?? f.SummaryEn) is not null && f.ChosenCompetencyIds.All(evalCurriculum.Contains));
    }
}
