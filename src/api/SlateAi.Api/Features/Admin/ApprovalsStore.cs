using Microsoft.EntityFrameworkCore;
using SlateAi.Api.Data;

namespace SlateAi.Api.Features.Admin;

/// <summary>One language of a class's evening message as stored (T-155).</summary>
public sealed record StoredTemplate(string Language, string Version, string Status, DateTimeOffset? ApprovedAt, string? ApprovedBy);

public sealed record StoredStarApproval(string Version, DateTimeOffset ApprovedAt, string? ApprovedBy);

/// <param name="Sent">At least one family got it with their evening message.</param>
public sealed record StoredTodays(string Status, int Version, int? ApprovedVersion, bool Sent);

/// <summary>One of the week's catch-ups: its status, version and the version she approved.</summary>
public sealed record StoredCatchUp(string Status, int ScriptVersion, int? ApprovedScriptVersion);

/// <summary>A class with everything its teacher approves, as stored (T-155).</summary>
public sealed record ClassApprovals(
    Guid Id, string Name, string TeacherName, int Grade, IReadOnlyList<StoredTemplate> Evening, StoredStarApproval? Star,
    StoredTodays? Todays, IReadOnlyList<StoredCatchUp> CatchUps);

/// <summary>
/// Reads what each class's teacher has approved (T-155). Only reads: the teacher's own evening message page makes
/// missing drafts as it opens, and this page must not.
/// </summary>
public interface IApprovalsStore
{
    /// <param name="today">The school day for today's message.</param>
    /// <param name="weekOf">The Monday of the week whose catch-ups are read.</param>
    Task<IReadOnlyList<ClassApprovals>> ListAsync(DateOnly today, DateOnly weekOf, CancellationToken cancellationToken);
}

public sealed class ApprovalsStore(AppDbContext db) : IApprovalsStore
{
    public async Task<IReadOnlyList<ClassApprovals>> ListAsync(DateOnly today, DateOnly weekOf, CancellationToken cancellationToken)
    {
        var teachers = await db.Teachers.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.DisplayName, cancellationToken);
        string? Name(Guid? id) => id is { } teacher ? teachers.GetValueOrDefault(teacher) : null;

        var classes = await db.Classes.AsNoTracking()
            .Select(c => new { c.Id, c.Name, c.TeacherId, c.Grade }).ToListAsync(cancellationToken);
        var templates = (await db.MessageTemplates.AsNoTracking()
                .Select(t => new { t.ClassId, t.Language, t.Version, t.Status, t.ApprovedAt, t.ApprovedByTeacherId })
                .ToListAsync(cancellationToken))
            .ToLookup(t => t.ClassId);
        var stars = await db.WeeklyStarApprovals.AsNoTracking().ToDictionaryAsync(a => a.ClassId, cancellationToken);
        var todays = await db.TodaysMessages.AsNoTracking().Where(t => t.Date == today)
            .Select(t => new
            {
                t.ClassId, t.Status, t.Version, t.ApprovedVersion,
                Sent = db.EveningMessages.Any(m => m.TodaysMessageId == t.Id),
            })
            .ToDictionaryAsync(t => t.ClassId, cancellationToken);
        var catchUps = (await db.CatchUpPackages.AsNoTracking().Where(p => p.WeekOf == weekOf)
                .Select(p => new { p.ClassId, p.Status, p.ScriptVersion, p.ApprovedScriptVersion })
                .ToListAsync(cancellationToken))
            .ToLookup(p => p.ClassId);

        return classes
            .OrderBy(c => c.Grade).ThenBy(c => c.Name, StringComparer.Ordinal)
            .Select(c => new ClassApprovals(
                c.Id, c.Name, teachers.GetValueOrDefault(c.TeacherId) ?? "", c.Grade,
                templates[c.Id].Select(t => new StoredTemplate(t.Language, t.Version, t.Status, t.ApprovedAt, Name(t.ApprovedByTeacherId))).ToList(),
                stars.TryGetValue(c.Id, out var star) ? new StoredStarApproval(star.Version, star.ApprovedAt, Name(star.ApprovedByTeacherId)) : null,
                todays.TryGetValue(c.Id, out var t) ? new StoredTodays(t.Status, t.Version, t.ApprovedVersion, t.Sent) : null,
                catchUps[c.Id].Select(p => new StoredCatchUp(p.Status, p.ScriptVersion, p.ApprovedScriptVersion)).ToList()))
            .ToList();
    }
}
