using Microsoft.EntityFrameworkCore;
using SlateAi.Api.Data;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Attendance.Source;
using Microsoft.Extensions.Options;

namespace SlateAi.Api.Features.Holidays;

/// <summary>A day the calendar says is a holiday, as Today shows it.</summary>
/// <param name="To">The last day of it; the same day for a one-day holiday.</param>
public sealed record HolidayOn(string Name, DateOnly To);

/// <param name="ClassesWithRegister">
/// Classes that already have a register on one of its days: it stays, and the day counts for them (D-134). Without the
/// demo class, which has one every day (D-84).
/// </param>
public sealed record AdminHoliday(Guid Id, string Name, DateOnly From, DateOnly To, int ClassesWithRegister);

/// <summary>The school calendar's database side (T-163), behind an interface so endpoint tests can use a fake.</summary>
public interface IHolidayStore
{
    /// <summary>The holiday a date falls in, or null.</summary>
    Task<HolidayOn?> FindAsync(DateOnly date, CancellationToken cancellationToken);

    /// <summary>All of them, by date.</summary>
    Task<IReadOnlyList<AdminHoliday>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// False when another holiday has one of its days. A <paramref name="id"/> already applied changes nothing, even when
    /// that holiday was removed since.
    /// </summary>
    Task<bool> AddAsync(Guid id, string name, DateOnly from, DateOnly to, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Removing one that is gone changes nothing.</summary>
    Task RemoveAsync(Guid id, CancellationToken cancellationToken);
}

public sealed class HolidayStore(AppDbContext db, IOptions<SatsOptions> sats) : IHolidayStore
{
    private const string Endpoint = "admin-holiday";

    public async Task<HolidayOn?> FindAsync(DateOnly date, CancellationToken cancellationToken) =>
        await db.Holidays
            .Where(h => h.From <= date && h.To >= date)
            .Select(h => new HolidayOn(h.Name, h.To))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<AdminHoliday>> GetAllAsync(CancellationToken cancellationToken)
    {
        var demo = sats.Value.EveryDayClassIds;
        return await db.Holidays
            .OrderBy(h => h.From)
            .Select(h => new AdminHoliday(
                h.Id, h.Name, h.From, h.To,
                db.Attendance
                    .Where(a => a.Date >= h.From && a.Date <= h.To && !demo.Contains(a.ClassId))
                    .Select(a => a.ClassId).Distinct().Count()))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> AddAsync(
        Guid id, string name, DateOnly from, DateOnly to, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // One change at a time, so two admins can't add overlapping ones.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({Endpoint}, 0))", cancellationToken);
        if (await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == id, cancellationToken))
        {
            return true;
        }

        if (await db.Holidays.AnyAsync(h => h.From <= to && h.To >= from, cancellationToken))
        {
            return false;
        }

        db.Holidays.Add(new Holiday { Id = id, Name = name, From = from, To = to, CreatedAt = now });
        db.ProcessedRequests.Add(new ProcessedRequest { ClientRequestId = id, Endpoint = Endpoint, CreatedAt = now });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public Task RemoveAsync(Guid id, CancellationToken cancellationToken) =>
        db.Holidays.Where(h => h.Id == id).ExecuteDeleteAsync(cancellationToken);
}
