using Microsoft.AspNetCore.Http.HttpResults;
using SlateAi.Api.Curriculum;
using SlateAi.Api.Features.Attendance;

namespace SlateAi.Api.Features.Helpful;

public sealed record HelpfulLessonName(string NameKn, string NameEn);

/// <param name="Lessons">One line per message kind and lesson, the most No first. <c>Date</c> is the latest day.</param>
/// <param name="Names">The lessons' names by ID; one no longer in its class's book is left out.</param>
public sealed record AdminHelpfulResponse(
    DateOnly From, DateOnly To, IReadOnlyList<HelpfulLesson> Lessons, IReadOnlyDictionary<string, HelpfulLessonName> Names);

/// <summary>What families found helpful, for the team (T-182; admin only, D-131): counts per lesson over every class.</summary>
public static class HelpfulEndpoints
{
    /// <summary>How far back it looks without a date.</summary>
    public const int DefaultDays = 30;

    public static IServiceCollection AddHelpful(this IServiceCollection services) =>
        services.AddScoped<IHelpfulStore, HelpfulStore>();

    public static IEndpointRouteBuilder MapHelpfulEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/helpful", GetAsync)
            .WithTags("Admin")
            .WithSummary("\"Was this helpful?\": yes and no per lesson, over every class")
            .WithDescription(
                "Counts only, the most No first; no class, child or family is in the answer. from=YYYY-MM-DD keeps the " +
                "lesson days from then on (30 days back when left out). Admin page; admin only (D-131).");
        return app;
    }

    private static async Task<Ok<AdminHelpfulResponse>> GetAsync(
        DateOnly? from, IHelpfulStore store, ICurriculumProvider curricula, TimeProvider clock, HttpContext http,
        CancellationToken cancellationToken)
    {
        Admin.AdminEndpoints.NoStore(http);
        var to = SchoolClock.Today(clock);
        var since = from ?? to.AddDays(-DefaultDays);
        var rows = await store.RowsAsync(null, since, to, cancellationToken);
        var names = new Dictionary<string, HelpfulLessonName>(StringComparer.Ordinal);
        foreach (var ofClass in rows.GroupBy(r => r.ClassId))
        {
            var book = await curricula.ForClassAsync(ofClass.Key, cancellationToken);
            foreach (var id in ofClass.SelectMany(r => r.CompetencyIds).Distinct())
            {
                if (book.Get(id) is { } lesson)
                {
                    names.TryAdd(id, new HelpfulLessonName(lesson.NameKn, lesson.NameEn));
                }
            }
        }

        return TypedResults.Ok(new AdminHelpfulResponse(since, to, HelpfulCounts.ByLesson(rows), names));
    }
}
