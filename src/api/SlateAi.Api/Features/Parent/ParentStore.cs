using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SlateAi.Api.Data;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Audio;
using SlateAi.Api.Features.CatchUps;

namespace SlateAi.Api.Features.Parent;

/// <summary>A catch-up link as stored: the assignment, its package and the family's state.</summary>
/// <param name="ChildName">Written text only (the page header, "Well done"); never sent to an AI provider (D-50).</param>
/// <param name="ClassId">The child's class: its curriculum names the homework page (T-145).</param>
/// <param name="VideoUrl">The lesson's video link (T-103), or null.</param>
/// <param name="TeacherNote">Her note as she typed it (T-103), or null.</param>
/// <param name="RemovedSections">The sections she removed: "video", "note".</param>
/// <param name="Helpful">Their latest answer to "Was this helpful?" (T-182), or null.</param>
/// <param name="Help">Their latest choice under "We need help" (T-181), or null.</param>
public sealed record ParentCatchUpRecord(
    Guid AssignmentId,
    Guid ChildId,
    Guid ClassId,
    string ChildName,
    string TeacherName,
    string Language,
    string Status,
    int ScriptVersion,
    int? ApprovedScriptVersion,
    IReadOnlyList<string> TargetIds,
    string? Script,
    IReadOnlyList<string> KeyWordsKn,
    ActivityData Activity,
    CheckData Check,
    AudioSegments? Audio,
    DateTimeOffset ExpiresAt,
    bool Stopped,
    int Attempts = 0,
    int? ChoiceId = null,
    string? VideoUrl = null,
    string? TeacherNote = null,
    IReadOnlyList<string>? RemovedSections = null,
    bool? Helpful = null,
    string? Help = null)
{
    /// <summary>At least one submit.</summary>
    public bool Answered => Attempts > 0;

    /// <summary>Both submits used (D-108): the page shows their choice with Next only.</summary>
    public bool Locked => Attempts >= ParentRules.MaxAnswers;
}

/// <summary>An evening-message link: the child and day it is about, and the reason already given.</summary>
public sealed record EveningLink(Guid ChildId, Guid ClassId, DateOnly Date, DateTimeOffset ExpiresAt, bool Stopped, string? Reason);

/// <summary>Database side of the parent page, behind an interface so endpoint tests can use a fake.</summary>
public interface IParentStore
{
    /// <summary>The catch-up behind a link token, or null when the token isn't a catch-up link.</summary>
    Task<ParentCatchUpRecord?> FindCatchUpAsync(string token, CancellationToken cancellationToken);

    /// <summary>The child behind any parent link: a catch-up or an evening message, expired or not.</summary>
    Task<Guid?> FindChildAsync(string token, CancellationToken cancellationToken);

    /// <summary>The child behind any parent link, with the link's own expiry, or null when there is no such link (T-183).</summary>
    Task<FamilyLink?> FindFamilyLinkAsync(string token, CancellationToken cancellationToken);

    /// <summary>The messages sent to this child's family that expire after <paramref name="now"/> (T-183).</summary>
    Task<IReadOnlyList<SentLesson>> SentLessonsAsync(Guid childId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Stores a submit for the assignment: the first, or a second that replaces it (the latest counts, D-108). A replayed
    /// clientRequestId changes nothing. Returns the number of submits after it, or null when both are already used.
    /// </summary>
    Task<int?> SaveAnswerAsync(CheckResponse response, CancellationToken cancellationToken);

    /// <summary>The evening message behind a link token, or null when the token isn't an evening link.</summary>
    Task<EveningLink?> FindEveningAsync(string token, CancellationToken cancellationToken);

    /// <summary>
    /// Stores the reason for (ChildId, Date); a later one replaces it (the family may correct a tap). A replayed
    /// <paramref name="clientRequestId"/> changes nothing, even after a newer tap (<c>ProcessedRequests</c>).
    /// </summary>
    Task SaveReasonAsync(AbsenceReason reason, Guid clientRequestId, CancellationToken cancellationToken);

    /// <summary>
    /// Stores "Was this helpful?" on the catch-up or evening message behind the link (T-182); a later answer replaces it. A
    /// replayed <paramref name="clientRequestId"/> changes nothing. Returns the answer now stored.
    /// </summary>
    Task<bool> SaveHelpfulAsync(
        string token, bool helpful, Guid clientRequestId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Stores "We need help" on the catch-up or evening message behind the link (T-181); a later choice replaces it. A
    /// replayed <paramref name="clientRequestId"/> changes nothing. Returns the choice now stored.
    /// </summary>
    Task<string> SaveHelpAsync(
        string token, string choice, Guid clientRequestId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Sets or clears <see cref="Child.ParentStoppedAt"/> (D-19).</summary>
    Task SetStoppedAsync(Guid childId, bool stopped, DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed class ParentStore(AppDbContext db) : IParentStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<ParentCatchUpRecord?> FindCatchUpAsync(string token, CancellationToken cancellationToken)
    {
        var row = await (
                from a in db.CatchUpAssignments.AsNoTracking()
                where a.Token == token
                join p in db.CatchUpPackages on a.PackageId equals p.Id
                join c in db.Children on a.ChildId equals c.Id
                join k in db.Classes on a.ClassId equals k.Id
                join t in db.Teachers on k.TeacherId equals t.Id
                select new
                {
                    a.Id, a.ChildId, a.ClassId, c.FirstName, t.DisplayName, p.Language, p.Status, p.ScriptVersion,
                    p.ApprovedScriptVersion, p.TargetCompetencyIds, p.Script, p.KeyWordsKn, p.Activity, p.CheckItem,
                    p.AudioSegments, a.ExpiresAt, Stopped = c.ParentStoppedAt != null, p.VideoUrl, p.TeacherNote, p.RemovedSections,
                    a.Helpful,
                    a.HelpChoice,
                    Attempts = db.CheckResponses.Where(r => r.AssignmentId == a.Id).Select(r => r.Attempts).FirstOrDefault(),
                    ChoiceId = db.CheckResponses.Where(r => r.AssignmentId == a.Id).Select(r => (int?)r.ChoiceId).FirstOrDefault(),
                })
            .SingleOrDefaultAsync(cancellationToken);
        return row is null
            ? null
            : new ParentCatchUpRecord(
                row.Id, row.ChildId, row.ClassId, row.FirstName, row.DisplayName, row.Language, row.Status, row.ScriptVersion,
                row.ApprovedScriptVersion, row.TargetCompetencyIds, row.Script, row.KeyWordsKn,
                JsonSerializer.Deserialize<ActivityData>(row.Activity, Json)!,
                JsonSerializer.Deserialize<CheckData>(row.CheckItem, Json)!,
                row.AudioSegments is null ? null : JsonSerializer.Deserialize<AudioSegments>(row.AudioSegments, Json),
                // A token is only set when sent, together with ExpiresAt; treat a missing one as already expired.
                row.ExpiresAt ?? DateTimeOffset.MinValue,
                row.Stopped,
                row.Attempts,
                row.ChoiceId,
                row.VideoUrl,
                row.TeacherNote,
                row.RemovedSections,
                row.Helpful,
                row.HelpChoice);
    }

    public async Task<Guid?> FindChildAsync(string token, CancellationToken cancellationToken) =>
        await db.CatchUpAssignments.Where(a => a.Token == token).Select(a => (Guid?)a.ChildId)
            .SingleOrDefaultAsync(cancellationToken)
        ?? await db.EveningMessages.Where(m => m.Token == token).Select(m => (Guid?)m.ChildId)
            .SingleOrDefaultAsync(cancellationToken)
        ?? await db.WeeklyStarMessages.Where(m => m.Token == token).Select(m => (Guid?)m.ChildId)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<FamilyLink?> FindFamilyLinkAsync(string token, CancellationToken cancellationToken)
    {
        var link = await db.CatchUpAssignments.Where(a => a.Token == token)
                .Select(a => new { a.ChildId, ExpiresAt = a.ExpiresAt ?? DateTimeOffset.MinValue })
                .SingleOrDefaultAsync(cancellationToken)
            ?? await db.EveningMessages.Where(m => m.Token == token).Select(m => new { m.ChildId, m.ExpiresAt })
                .SingleOrDefaultAsync(cancellationToken)
            ?? await db.WeeklyStarMessages.Where(m => m.Token == token).Select(m => new { m.ChildId, m.ExpiresAt })
                .SingleOrDefaultAsync(cancellationToken);
        return link is null
            ? null
            : new FamilyLink(
                link.ChildId, link.ExpiresAt,
                await db.Children.AnyAsync(c => c.Id == link.ChildId && c.ParentStoppedAt != null, cancellationToken));
    }

    public async Task<IReadOnlyList<SentLesson>> SentLessonsAsync(
        Guid childId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = now.ToUniversalTime(); // Npgsql takes timestamptz as UTC only
        var evenings = await db.EveningMessages.AsNoTracking()
            .Where(m => m.ChildId == childId && m.ExpiresAt > now)
            .Select(m => new
            {
                m.Date, m.Token, m.SentAt, m.ExpiresAt, m.Language, Answered = m.PictureFirst != null,
                Sections = db.TodaysMessages.Where(t => t.Id == m.TodaysMessageId).Select(t => t.Sections).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        var catchUps = await (
                from a in db.CatchUpAssignments.AsNoTracking()
                where a.ChildId == childId && a.Token != null && a.SentAt != null && a.ExpiresAt > now
                join p in db.CatchUpPackages on a.PackageId equals p.Id
                select new
                {
                    a.WeekOf, a.Token, a.SentAt, a.ExpiresAt, p.Status, p.ApprovedScriptVersion, p.ScriptVersion,
                    Answered = db.CheckResponses.Any(r => r.AssignmentId == a.Id),
                })
            .ToListAsync(cancellationToken);
        var stars = await db.WeeklyStarMessages.AsNoTracking()
            .Where(m => m.ChildId == childId && m.ExpiresAt > now)
            .Select(m => new { m.WeekOf, m.Token, m.SentAt, m.ExpiresAt })
            .ToListAsync(cancellationToken);
        return
        [
            .. evenings.Select(m =>
            {
                var todays = m.Sections is null ? null : TodaysMessage.TodaysSections.Parse(m.Sections);
                var asked = todays is not null && TodaysMessage.TodaysFamilyView.For(todays, m.Language).Picture is not null;
                return new SentLesson(
                    todays is null ? RecentLessons.Evening : RecentLessons.Todays, m.Date, m.Token, m.SentAt, m.ExpiresAt,
                    Approved: true, asked ? m.Answered : null);
            }),
            .. catchUps.Select(c => new SentLesson(
                RecentLessons.CatchUp, c.WeekOf, c.Token!, c.SentAt!.Value, c.ExpiresAt!.Value,
                ParentRules.CanServe(c.Status, c.ApprovedScriptVersion, c.ScriptVersion), c.Answered)),
            .. stars.Select(s => new SentLesson(
                RecentLessons.WeeklyStar, s.WeekOf, s.Token, s.SentAt, s.ExpiresAt, Approved: true, Done: null)),
        ];
    }

    public async Task<int?> SaveAnswerAsync(CheckResponse response, CancellationToken cancellationToken)
    {
        // Two submits racing (a retry while the first is still in flight) must not both count.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var key = $"answer:{response.AssignmentId}";
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
        var stored = await db.CheckResponses.SingleOrDefaultAsync(r => r.AssignmentId == response.AssignmentId, cancellationToken);
        if (await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == response.ClientRequestId, cancellationToken))
        {
            return stored?.Attempts ?? 0;
        }

        if (stored is null)
        {
            response.Attempts = 1;
            db.CheckResponses.Add(response);
        }
        else if (stored.Attempts < ParentRules.MaxAnswers)
        {
            stored.ChoiceId = response.ChoiceId;
            stored.Correct = response.Correct;
            stored.Outcome = response.Outcome;
            stored.ClientRequestId = response.ClientRequestId;
            stored.AnsweredAt = response.AnsweredAt;
            stored.Attempts++;
        }
        else
        {
            return null;
        }

        db.ProcessedRequests.Add(new ProcessedRequest
        {
            ClientRequestId = response.ClientRequestId, Endpoint = "catchup-answer", CreatedAt = response.AnsweredAt,
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return stored?.Attempts ?? 1;
    }

    public Task<EveningLink?> FindEveningAsync(string token, CancellationToken cancellationToken) =>
        (from m in db.EveningMessages.AsNoTracking()
         where m.Token == token
         join c in db.Children on m.ChildId equals c.Id
         select new EveningLink(
             m.ChildId, m.ClassId, m.Date, m.ExpiresAt, c.ParentStoppedAt != null,
             db.AbsenceReasons.Where(r => r.ChildId == m.ChildId && r.Date == m.Date).Select(r => r.Category).FirstOrDefault()))
        .SingleOrDefaultAsync(cancellationToken);

    public async Task SaveReasonAsync(AbsenceReason reason, Guid clientRequestId, CancellationToken cancellationToken)
    {
        // A double tap or a retry racing its original must not trip the unique (ChildId, Date) index.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var key = $"reason:{reason.ChildId}:{reason.Date:yyyy-MM-dd}";
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
        if (await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            return;
        }

        var stored = await db.AbsenceReasons
            .SingleOrDefaultAsync(r => r.ChildId == reason.ChildId && r.Date == reason.Date, cancellationToken);
        if (stored is null)
        {
            db.AbsenceReasons.Add(reason);
        }
        else
        {
            stored.Category = reason.Category;
            stored.UpdatedAt = reason.UpdatedAt;
        }

        db.ProcessedRequests.Add(new ProcessedRequest
        {
            ClientRequestId = clientRequestId, Endpoint = "parent-reason", CreatedAt = reason.UpdatedAt,
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public Task<bool> SaveHelpfulAsync(
        string token, bool helpful, Guid clientRequestId, DateTimeOffset now, CancellationToken cancellationToken) =>
        SaveOnLinkAsync(
            token, "helpful", clientRequestId, now,
            catchUp => catchUp.Helpful = helpful, evening => evening.Helpful = helpful,
            (catchUp, evening) => catchUp?.Helpful ?? evening?.Helpful ?? helpful, cancellationToken);

    public Task<string> SaveHelpAsync(
        string token, string choice, Guid clientRequestId, DateTimeOffset now, CancellationToken cancellationToken) =>
        SaveOnLinkAsync(
            token, "help", clientRequestId, now,
            catchUp => (catchUp.HelpChoice, catchUp.HelpAt) = (choice, now),
            evening => (evening.HelpChoice, evening.HelpAt) = (choice, now),
            (catchUp, evening) => catchUp?.HelpChoice ?? evening?.HelpChoice ?? choice, cancellationToken);

    /// <summary>
    /// Changes the catch-up or evening message behind a link, once per <paramref name="clientRequestId"/>, and returns what
    /// is stored then.
    /// </summary>
    private async Task<T> SaveOnLinkAsync<T>(
        string token, string what, Guid clientRequestId, DateTimeOffset now,
        Action<CatchUpAssignment> onCatchUp, Action<EveningMessage> onEvening,
        Func<CatchUpAssignment?, EveningMessage?, T> stored, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var key = $"{what}:{token}";
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
        var catchUp = await db.CatchUpAssignments.SingleOrDefaultAsync(a => a.Token == token, cancellationToken);
        var evening = catchUp is null
            ? await db.EveningMessages.SingleOrDefaultAsync(m => m.Token == token, cancellationToken)
            : null;
        if (await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            return stored(catchUp, evening);
        }

        if (catchUp is not null)
        {
            onCatchUp(catchUp);
        }
        else if (evening is not null)
        {
            onEvening(evening);
        }

        db.ProcessedRequests.Add(new ProcessedRequest
        {
            ClientRequestId = clientRequestId, Endpoint = $"parent-{what}", CreatedAt = now,
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return stored(catchUp, evening);
    }

    public async Task SetStoppedAsync(Guid childId, bool stopped, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Keep the first stop time on a repeated stop.
        if (stopped)
        {
            await db.Children.Where(c => c.Id == childId && c.ParentStoppedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.ParentStoppedAt, now), cancellationToken);
        }
        else
        {
            await db.Children.Where(c => c.Id == childId)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.ParentStoppedAt, (DateTimeOffset?)null), cancellationToken);
        }
    }
}
