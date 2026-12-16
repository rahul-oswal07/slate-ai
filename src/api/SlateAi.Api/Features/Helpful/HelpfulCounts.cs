namespace SlateAi.Api.Features.Helpful;

/// <summary>One family's answer (T-182), with what it was about and nothing about the family.</summary>
/// <param name="Kind">"todays" (today's message) or "catchUp".</param>
/// <param name="Date">The lesson's day, or the Monday of the catch-up's week.</param>
/// <param name="CompetencyIds">The lessons it covered, in the order they are stored.</param>
public sealed record HelpfulRow(Guid ClassId, string Kind, DateOnly Date, IReadOnlyList<string> CompetencyIds, bool Helpful);

/// <summary>How many families said yes and no to one message. Counts only: no family is named or numbered.</summary>
public sealed record HelpfulLesson(string Kind, DateOnly Date, IReadOnlyList<string> CompetencyIds, int Yes, int No);

/// <summary>Counts the answers. Pure; no AI (guardrail 4).</summary>
public static class HelpfulCounts
{
    public const string Todays = "todays";
    public const string CatchUp = "catchUp";

    /// <summary>One line per message kind, day and lesson, oldest first: a class's week.</summary>
    public static IReadOnlyList<HelpfulLesson> ByDay(IEnumerable<HelpfulRow> rows) =>
        rows.GroupBy(r => (r.Kind, r.Date, Lessons: Key(r)))
            .Select(g => Count(g.Key.Date, g))
            .OrderBy(l => l.Date)
            .ThenBy(l => l.Kind == CatchUp) // the day's message before the week's catch-up
            .ThenBy(l => string.Join(',', l.CompetencyIds), StringComparer.Ordinal)
            .ToList();

    /// <summary>One line per message kind and lesson over every class and day, the most No first: where to look.</summary>
    public static IReadOnlyList<HelpfulLesson> ByLesson(IEnumerable<HelpfulRow> rows) =>
        rows.GroupBy(r => (r.Kind, Lessons: Key(r)))
            .Select(g => Count(g.Max(r => r.Date), g))
            .OrderByDescending(l => l.No)
            .ThenByDescending(l => l.Yes)
            .ThenBy(l => string.Join(',', l.CompetencyIds), StringComparer.Ordinal)
            .ThenBy(l => l.Kind, StringComparer.Ordinal)
            .ToList();

    private static HelpfulLesson Count(DateOnly date, IEnumerable<HelpfulRow> rows)
    {
        var list = rows.ToList();
        var yes = list.Count(r => r.Helpful);
        return new HelpfulLesson(list[0].Kind, date, list[0].CompetencyIds, yes, list.Count - yes);
    }

    private static string Key(HelpfulRow row) => string.Join(',', row.CompetencyIds);
}
