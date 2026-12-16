using Microsoft.AspNetCore.Http.HttpResults;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.CatchUps;
using SlateAi.Api.Features.CatchUps.Compression;
using SlateAi.Api.Features.EveningMessages;
using SlateAi.Api.Features.TodaysMessage;
using SlateAi.Api.Features.WeeklyStar;

namespace SlateAi.Api.Features.Admin;

/// <summary>Where something the teacher approves stands (T-155).</summary>
public static class ApprovalState
{
    public const string Approved = "approved";

    /// <summary>Never approved.</summary>
    public const string NotApproved = "notApproved";

    /// <summary>Approved, but the wording has changed since: it counts as not approved.</summary>
    public const string Outdated = "outdated";

    /// <summary>Today's message: there is none yet.</summary>
    public const string None = "none";

    /// <summary>Today's message: being written.</summary>
    public const string Writing = "writing";
    public const string Failed = "failed";
    public const string Sent = "sent";
}

public sealed record LanguageApproval(string Language, string State);

/// <param name="At">When it was approved, for the latest language; null unless approved or outdated.</param>
/// <param name="By">The teacher who approved it.</param>
public sealed record EveningApproval(
    string State, string Version, DateTimeOffset? At, string? By, IReadOnlyList<LanguageApproval> Languages);

public sealed record StarApproval(string State, string Version, DateTimeOffset? At, string? By);

/// <param name="Waiting">Ready or needing her review, so waiting for her.</param>
/// <param name="Approved">Approved at their current version and not sent yet.</param>
public sealed record CatchUpApprovals(int Waiting, int Approved, int Sent);

/// <param name="Todays">An <see cref="ApprovalState"/>: none, writing, notApproved, approved, sent or failed.</param>
public sealed record ClassApprovalsRow(
    Guid Id, string Name, string Label, EveningApproval Evening, StarApproval Star, string Todays, CatchUpApprovals CatchUps);

public sealed record ApprovalsResponse(DateOnly Date, IReadOnlyList<ClassApprovalsRow> Classes);

/// <summary>Turns the stored approvals into states (T-155), with the rules the senders use. Pure.</summary>
public static class ApprovalsBuilder
{
    /// <param name="languages">Every language the evening wording has; one without a stored row isn't approved yet.</param>
    public static ClassApprovalsRow Build(ClassApprovals stored, string eveningVersion, IEnumerable<string> languages, string starVersion)
    {
        var perLanguage = languages
            .Select(l => new LanguageApproval(l, stored.Evening.SingleOrDefault(t => t.Language == l) is { } row
                ? State(row.Status == TemplateStatus.Approved, row.Version == eveningVersion)
                : ApprovalState.NotApproved))
            .ToList();
        var evening = perLanguage.Count > 0 && perLanguage.All(l => l.State == ApprovalState.Approved) ? ApprovalState.Approved
            : perLanguage.Any(l => l.State == ApprovalState.Outdated) ? ApprovalState.Outdated
            : ApprovalState.NotApproved;
        var approved = evening == ApprovalState.NotApproved
            ? null
            : stored.Evening.Where(t => t.Status == TemplateStatus.Approved).MaxBy(t => t.ApprovedAt);

        return new ClassApprovalsRow(
            stored.Id, stored.Name, $"{stored.TeacherName} · Grade {stored.Grade}",
            new EveningApproval(evening, eveningVersion, approved?.ApprovedAt, approved?.ApprovedBy, perLanguage),
            new StarApproval(
                State(stored.Star is not null, stored.Star?.Version == starVersion), starVersion, stored.Star?.ApprovedAt, stored.Star?.ApprovedBy),
            Todays(stored.Todays),
            new CatchUpApprovals(
                stored.CatchUps.Count(Waits),
                stored.CatchUps.Count(p => p.Status == PackageStatus.Approved && p.ApprovedScriptVersion == p.ScriptVersion),
                stored.CatchUps.Count(p => p.Status == PackageStatus.Sent)));
    }

    private static string State(bool approved, bool current) =>
        !approved ? ApprovalState.NotApproved : current ? ApprovalState.Approved : ApprovalState.Outdated;

    private static string Todays(StoredTodays? todays) => todays switch
    {
        null => ApprovalState.None,
        { Sent: true } => ApprovalState.Sent,
        { Status: TodaysMessageStatus.Generating } => ApprovalState.Writing,
        { Status: TodaysMessageStatus.Failed } => ApprovalState.Failed,
        { Status: TodaysMessageStatus.Approved } t when t.ApprovedVersion == t.Version => ApprovalState.Approved,
        _ => ApprovalState.NotApproved,
    };

    private static bool Waits(StoredCatchUp package) =>
        package.Status is PackageStatus.Ready or PackageStatus.NeedsReview
        || (package.Status == PackageStatus.Approved && package.ApprovedScriptVersion != package.ScriptVersion);
}

/// <summary>
/// The approvals page (T-155): what each class's teacher has approved and what waits for her. Admin only (D-131) and
/// read only: approving stays the teacher's (guardrail 3), so there is no write here.
/// </summary>
public static class ApprovalsEndpoints
{
    public static IServiceCollection AddAdminApprovals(this IServiceCollection services) =>
        services.AddScoped<IApprovalsStore, ApprovalsStore>();

    /// <summary>Mapped by <see cref="AdminEndpoints.MapAdminEndpoints"/>.</summary>
    public static IEndpointRouteBuilder MapApprovalsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/approvals", ListAsync)
            .WithTags("Admin")
            .WithSummary("What each class's teacher has approved, and what waits for her (T-155)")
            .WithDescription(
                "Per class: the evening message per language, the weekly star wording, today's message and this week's " +
                "catch-ups. An approval of an older version is outdated, which the senders treat as not approved. Reads " +
                "only: nothing can be approved, edited or sent here. Admin only (D-131).");
        return app;
    }

    private static async Task<Ok<ApprovalsResponse>> ListAsync(
        HttpContext http,
        IApprovalsStore store,
        EveningWording evening,
        WeeklyStarWording star,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var today = SchoolClock.Today(clock);
        var classes = await store.ListAsync(today, CompressionPlanner.Week(today).From, cancellationToken);
        AdminEndpoints.NoStore(http);
        return TypedResults.Ok(new ApprovalsResponse(
            today, classes.Select(c => ApprovalsBuilder.Build(c, evening.Version, evening.Languages.Keys, star.Version)).ToList()));
    }
}
