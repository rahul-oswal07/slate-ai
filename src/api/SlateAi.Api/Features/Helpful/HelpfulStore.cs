using Microsoft.EntityFrameworkCore;
using SlateAi.Api.Data;

namespace SlateAi.Api.Features.Helpful;

/// <summary>Reads what families said to "Was this helpful?" (T-182), without who said it.</summary>
public interface IHelpfulStore
{
    /// <summary>
    /// The answers about lesson days (for a catch-up, weeks) between the two dates, for one class or, with null, for every
    /// class.
    /// </summary>
    Task<IReadOnlyList<HelpfulRow>> RowsAsync(Guid? classId, DateOnly first, DateOnly last, CancellationToken cancellationToken);
}

public sealed class HelpfulStore(AppDbContext db) : IHelpfulStore
{
    public async Task<IReadOnlyList<HelpfulRow>> RowsAsync(
        Guid? classId, DateOnly first, DateOnly last, CancellationToken cancellationToken)
    {
        var todays = await (
                from m in db.EveningMessages.AsNoTracking()
                where m.Helpful != null && m.Date >= first && m.Date <= last && (classId == null || m.ClassId == classId)
                join l in db.Lessons on m.LessonId equals l.Id
                select new HelpfulRow(m.ClassId, HelpfulCounts.Todays, m.Date, l.CompetencyIds, m.Helpful!.Value))
            .ToListAsync(cancellationToken);
        var catchUps = await (
                from a in db.CatchUpAssignments.AsNoTracking()
                where a.Helpful != null && a.WeekOf >= first && a.WeekOf <= last && (classId == null || a.ClassId == classId)
                join p in db.CatchUpPackages on a.PackageId equals p.Id
                select new HelpfulRow(a.ClassId, HelpfulCounts.CatchUp, a.WeekOf, p.TargetCompetencyIds, a.Helpful!.Value))
            .ToListAsync(cancellationToken);
        return [.. todays, .. catchUps];
    }
}
