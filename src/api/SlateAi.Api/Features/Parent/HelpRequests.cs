using Microsoft.EntityFrameworkCore;
using SlateAi.Api.Data;

namespace SlateAi.Api.Features.Parent;

/// <summary>A family's "We need help" with the lessons its message was about (T-181).</summary>
public sealed class HelpRequestRow
{
    public required Guid ChildId { get; init; }
    public required string Choice { get; init; }
    public required DateTimeOffset At { get; init; }
    public required List<string> CompetencyIds { get; init; }
}

public static class HelpRequests
{
    /// <summary>A class's requests, from evening messages and catch-ups; the one query Today and the child's history share.</summary>
    public static IQueryable<HelpRequestRow> For(AppDbContext db, Guid classId) =>
        (from m in db.EveningMessages.AsNoTracking()
         where m.ClassId == classId && m.HelpChoice != null && m.HelpAt != null
         join l in db.Lessons on m.LessonId equals l.Id
         select new HelpRequestRow
         {
             ChildId = m.ChildId, Choice = m.HelpChoice!, At = m.HelpAt!.Value, CompetencyIds = l.CompetencyIds,
         })
        .Concat(
            from a in db.CatchUpAssignments.AsNoTracking()
            where a.ClassId == classId && a.HelpChoice != null && a.HelpAt != null
            join p in db.CatchUpPackages on a.PackageId equals p.Id
            select new HelpRequestRow
            {
                ChildId = a.ChildId, Choice = a.HelpChoice!, At = a.HelpAt!.Value, CompetencyIds = p.TargetCompetencyIds,
            });
}
