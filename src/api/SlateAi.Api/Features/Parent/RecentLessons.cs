namespace SlateAi.Api.Features.Parent;

/// <summary>The child behind any kind of link, and whether the link still opens (T-183).</summary>
public sealed record FamilyLink(Guid ChildId, DateTimeOffset ExpiresAt, bool Stopped);

/// <summary>One message sent to the child's family, as stored.</summary>
/// <param name="Approved">Its page shows its content: always for an evening message or a star, which are sent only once approved.</param>
/// <param name="Done">Whether the child answered its question; null when it has none.</param>
public sealed record SentLesson(
    string Kind, DateOnly Date, string Token, DateTimeOffset SentAt, DateTimeOffset ExpiresAt, bool Approved, bool? Done);

/// <param name="Kind">"evening", "todays", "catchUp" or "weeklyStar".</param>
/// <param name="Date">The day, or the Monday of the week for a catch-up or a star.</param>
/// <param name="Done">Whether the child answered its question; null when it has none, since opens are never counted (D-20).</param>
public sealed record RecentLesson(string Kind, DateOnly Date, string Token, bool? Done);

public sealed record RecentLessonsResponse(IReadOnlyList<RecentLesson> Lessons);

/// <summary>What <b>Recent lessons</b> lists (T-183): links that still open and show something, newest first. Pure.</summary>
public static class RecentLessons
{
    public const string Evening = "evening";
    public const string Todays = "todays";
    public const string CatchUp = "catchUp";
    public const string WeeklyStar = "weeklyStar";

    public static IReadOnlyList<RecentLesson> For(IEnumerable<SentLesson> sent, DateTimeOffset now) =>
        sent.Where(s => s.Approved && now < s.ExpiresAt)
            .OrderByDescending(s => s.SentAt)
            .ThenBy(s => s.Token, StringComparer.Ordinal)
            .Select(s => new RecentLesson(s.Kind, s.Date, s.Token, s.Done))
            .ToList();
}
