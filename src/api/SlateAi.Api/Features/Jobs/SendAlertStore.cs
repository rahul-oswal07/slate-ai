using Microsoft.EntityFrameworkCore;
using SlateAi.Api.Data;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.Delivery;

namespace SlateAi.Api.Features.Jobs;

/// <summary>Database side of the send alerts (T-201), behind an interface so the rest can be tested with a fake.</summary>
public interface ISendAlertStore
{
    /// <summary>What became of the messages queued for phones on a day (IST). Skipped ones never count.</summary>
    Task<DaySends> GetDayAsync(DateOnly date, CancellationToken cancellationToken);

    /// <summary>The alerts from a day on, newest first.</summary>
    Task<IReadOnlyList<SendAlert>> GetSinceAsync(DateOnly date, CancellationToken cancellationToken);

    /// <summary>False when the day already has one of this kind.</summary>
    Task<bool> TryRaiseAsync(DateOnly date, RaisedAlert alert, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Takes the alert's email for one try: false when it has gone, or another run has this try.</summary>
    Task<bool> TryClaimEmailAsync(DateOnly date, string kind, int tries, CancellationToken cancellationToken);

    Task MarkEmailedAsync(DateOnly date, string kind, DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed class SendAlertStore(AppDbContext db) : ISendAlertStore
{
    public async Task<DaySends> GetDayAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var start = SchoolClock.At(date, TimeOnly.MinValue).ToUniversalTime(); // Npgsql takes timestamptz as UTC only
        var end = start.AddDays(1);
        var counts = await db.ParentDeliveries
            .Where(d => d.CreatedAt >= start && d.CreatedAt < end
                && (d.Status == DeliveryStatus.Sent || d.Status == DeliveryStatus.Failed
                    || (d.Status == DeliveryStatus.Pending && d.Attempts > 0)))
            .GroupBy(d => new { d.Status, d.LastError })
            .Select(g => new { g.Key.Status, g.Key.LastError, Count = g.Count(), First = g.Min(d => d.LastTriedAt) })
            .ToListAsync(cancellationToken);
        var notGone = counts.Where(c => c.Status != DeliveryStatus.Sent && c.LastError is not null).ToList();
        return new DaySends(
            counts.Where(c => c.Status == DeliveryStatus.Sent).Sum(c => c.Count),
            counts.Where(c => c.Status == DeliveryStatus.Pending).Sum(c => c.Count),
            counts.Where(c => c.Status == DeliveryStatus.Failed).Sum(c => c.Count),
            notGone.Where(c => SendAlertRules.TokenCodes.Contains(c.LastError)).Sum(c => c.Count),
            notGone.OrderBy(c => c.First).FirstOrDefault()?.LastError);
    }

    public async Task<IReadOnlyList<SendAlert>> GetSinceAsync(DateOnly date, CancellationToken cancellationToken) =>
        await db.SendAlerts.AsNoTracking()
            .Where(a => a.Date >= date)
            .OrderByDescending(a => a.RaisedAt)
            .ToListAsync(cancellationToken);

    public async Task<bool> TryRaiseAsync(DateOnly date, RaisedAlert alert, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "SendAlerts" ("Date", "Kind", "RaisedAt", "Missed", "Total", "Error", "EmailTries")
            VALUES ({date}, {alert.Kind}, {now.ToUniversalTime()}, {alert.Missed}, {alert.Total}, {alert.Error}, 0)
            ON CONFLICT DO NOTHING
            """,
            cancellationToken) == 1;

    public async Task<bool> TryClaimEmailAsync(DateOnly date, string kind, int tries, CancellationToken cancellationToken) =>
        await db.SendAlerts
            .Where(a => a.Date == date && a.Kind == kind && a.EmailedAt == null && a.EmailTries == tries)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.EmailTries, tries + 1), cancellationToken) == 1;

    public Task MarkEmailedAsync(DateOnly date, string kind, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var at = now.ToUniversalTime();
        return db.SendAlerts
            .Where(a => a.Date == date && a.Kind == kind)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.EmailedAt, at), cancellationToken);
    }
}
