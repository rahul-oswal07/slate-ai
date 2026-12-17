using Microsoft.EntityFrameworkCore;
using SlateAi.Api.Data;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.Parent;
using SlateAi.Api.Features.TodaysMessage;

namespace SlateAi.Api.Features.SinceYesterday;

public static class UpdateKind
{
    /// <summary>An answer to the picture question of a day's message (D-108).</summary>
    public const string Picture = "picture";

    /// <summary>An answer to a catch-up's picture check (FR-11).</summary>
    public const string CatchUp = "catchUp";

    public const string Reason = "reason";
    public const string Stopped = "stopped";

    /// <summary>"We need help" (T-181).</summary>
    public const string Help = "help";
}

/// <summary>One thing a family did.</summary>
/// <param name="Kind">"picture", "catchUp", "reason", "stopped" or "help".</param>
/// <param name="Date">What it is about: the message's day, the day away, or for the others the day it happened.</param>
/// <param name="At">When the family did it.</param>
/// <param name="Level">"gotIt" or "needsHelp" for the two kinds of answer, else null.</param>
/// <param name="Category">The reason's category (FR-21) or the help they asked for (T-181), else null.</param>
/// <param name="CompetencyIds">For help: the lessons the message was about.</param>
public sealed record FamilyUpdate(
    Guid ChildId, string FirstName, string Kind, DateOnly Date, DateTimeOffset At, string? Level = null, string? Category = null,
    IReadOnlyList<string>? CompetencyIds = null);

/// <summary>When a teacher opened Today for a class: the latest, and the latest on an earlier day.</summary>
public sealed record TodayOpens(DateTimeOffset? OpenedAt, DateTimeOffset? OpenedBefore);

/// <summary>Database side of "Since yesterday" (T-164), behind an interface so endpoint tests can use a fake.</summary>
public interface ISinceYesterdayStore
{
    Task<TodayOpens> OpensAsync(Guid classId, Guid teacherId, CancellationToken cancellationToken);

    /// <summary>The school calendar's holidays with a day between the two dates (T-163).</summary>
    Task<IReadOnlyList<(DateOnly From, DateOnly To)>> HolidaysAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken);

    /// <summary>What the class's families did from <paramref name="since"/> to <paramref name="until"/>, in no order.</summary>
    Task<IReadOnlyList<FamilyUpdate>> UpdatesAsync(
        Guid classId, DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken);

    /// <summary>Notes that she opened Today now. A replayed <paramref name="clientRequestId"/> changes nothing.</summary>
    Task SaveOpenedAsync(
        Guid classId, Guid teacherId, Guid clientRequestId, DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed class SinceYesterdayStore(AppDbContext db) : ISinceYesterdayStore
{
    private const string Endpoint = "today-opened";

    public async Task<TodayOpens> OpensAsync(Guid classId, Guid teacherId, CancellationToken cancellationToken) =>
        await db.ClassTeachers.AsNoTracking()
            .Where(m => m.ClassId == classId && m.TeacherId == teacherId)
            .Select(m => new TodayOpens(m.TodayOpenedAt, m.TodayOpenedBefore))
            .SingleOrDefaultAsync(cancellationToken)
        ?? new TodayOpens(null, null);

    public async Task<IReadOnlyList<(DateOnly From, DateOnly To)>> HolidaysAsync(
        DateOnly first, DateOnly last, CancellationToken cancellationToken)
    {
        var rows = await db.Holidays.AsNoTracking()
            .Where(h => h.From <= last && h.To >= first)
            .Select(h => new { h.From, h.To })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(h => (h.From, h.To))];
    }

    public async Task<IReadOnlyList<FamilyUpdate>> UpdatesAsync(
        Guid classId, DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken)
    {
        var children = db.Children.AsNoTracking().Where(c => c.ClassId == classId);
        var pictures = await (
                from m in db.EveningMessages.AsNoTracking()
                where m.ClassId == classId && m.PictureAnsweredAt >= since && m.PictureAnsweredAt <= until
                join c in children on m.ChildId equals c.Id
                join t in db.TodaysMessages on m.TodaysMessageId equals t.Id
                select new { m.ChildId, c.FirstName, m.Date, At = m.PictureAnsweredAt!.Value, m.PictureFirst, m.PictureSecond, MessageId = t.Id })
            .ToListAsync(cancellationToken);
        var messageIds = pictures.Select(p => p.MessageId).Distinct().ToList();
        var answers = messageIds.Count == 0
            ? []
            : (await db.TodaysMessages.AsNoTracking()
                .Where(t => messageIds.Contains(t.Id))
                .Select(t => new { t.Id, t.Sections })
                .ToListAsync(cancellationToken))
            .ToDictionary(t => t.Id, t => TodaysSections.Parse(t.Sections)?.Picture?.Answer);
        var catchUps = await (
                from r in db.CheckResponses.AsNoTracking()
                where r.AnsweredAt >= since && r.AnsweredAt <= until
                join a in db.CatchUpAssignments on r.AssignmentId equals a.Id
                where a.ClassId == classId
                join c in children on a.ChildId equals c.Id
                select new { a.ChildId, c.FirstName, r.AnsweredAt, r.Correct })
            .ToListAsync(cancellationToken);
        var reasons = await (
                from r in db.AbsenceReasons.AsNoTracking()
                where r.ClassId == classId && r.UpdatedAt >= since && r.UpdatedAt <= until
                join c in children on r.ChildId equals c.Id
                select new { r.ChildId, c.FirstName, r.Date, r.UpdatedAt, r.Category })
            .ToListAsync(cancellationToken);
        var help = await HelpRequests.For(db, classId)
            .Where(h => h.At >= since && h.At <= until)
            .Join(children, h => h.ChildId, c => c.Id, (h, c) => new { h.ChildId, c.FirstName, h.At, h.Choice, h.CompetencyIds })
            .ToListAsync(cancellationToken);
        var stopped = await children
            .Where(c => c.ParentStoppedAt >= since && c.ParentStoppedAt <= until)
            .Select(c => new { c.Id, c.FirstName, At = c.ParentStoppedAt!.Value })
            .ToListAsync(cancellationToken);

        return
        [
            // A message whose picture question was since removed has nothing to score against.
            .. pictures.Where(p => answers[p.MessageId] is not null).Select(p => new FamilyUpdate(
                p.ChildId, p.FirstName, UpdateKind.Picture, p.Date, p.At,
                TodaysLevel.For(p.PictureFirst, p.PictureSecond, answers[p.MessageId]!))),
            .. catchUps.Select(a => new FamilyUpdate(
                a.ChildId, a.FirstName, UpdateKind.CatchUp, SchoolClock.DateOf(a.AnsweredAt), a.AnsweredAt,
                a.Correct ? TodaysLevel.GotIt : TodaysLevel.NeedsHelp)),
            .. reasons.Select(r => new FamilyUpdate(
                r.ChildId, r.FirstName, UpdateKind.Reason, r.Date, r.UpdatedAt, Category: r.Category)),
            .. help.Select(h => new FamilyUpdate(
                h.ChildId, h.FirstName, UpdateKind.Help, SchoolClock.DateOf(h.At), h.At, Category: h.Choice,
                CompetencyIds: h.CompetencyIds)),
            .. stopped.Select(c => new FamilyUpdate(c.Id, c.FirstName, UpdateKind.Stopped, SchoolClock.DateOf(c.At), c.At)),
        ];
    }

    public async Task SaveOpenedAsync(
        Guid classId, Guid teacherId, Guid clientRequestId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var key = $"{Endpoint}:{classId}:{teacherId}";
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
        if (await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            return;
        }

        var row = await db.ClassTeachers
            .SingleOrDefaultAsync(m => m.ClassId == classId && m.TeacherId == teacherId, cancellationToken);
        if (row is not null)
        {
            if (row.TodayOpenedAt is { } last && SchoolClock.DateOf(last) < SchoolClock.DateOf(now))
            {
                row.TodayOpenedBefore = last;
            }

            row.TodayOpenedAt = now;
        }

        db.ProcessedRequests.Add(new ProcessedRequest { ClientRequestId = clientRequestId, Endpoint = Endpoint, CreatedAt = now });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
