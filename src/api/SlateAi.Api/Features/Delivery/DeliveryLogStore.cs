using Microsoft.EntityFrameworkCore;
using SlateAi.Api.Data;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.WhatsAppChat;

namespace SlateAi.Api.Features.Delivery;

/// <summary>What a delivery carries, for the delivery log (T-154).</summary>
public static class DeliveryLogKind
{
    public const string Evening = "evening";
    public const string Todays = "todays";
    public const string CatchUp = "catchUp";
    public const string WeeklyStar = "weeklyStar";
}

/// <summary>One outbox row as stored, with who it is for (T-154).</summary>
/// <param name="Slot">The family's number 1 or 2 (T-140).</param>
/// <param name="Phone">That number if it is saved on the admin page; a seeded one never counts (D-114).</param>
public sealed record DeliveryLogEntry(
    Guid Id, Guid ClassId, string Kind, Guid ChildId, int RollNo, string FirstName, int Slot, string? Phone, string Status,
    string? Channel, string? Error, int Attempts, DateTimeOffset QueuedAt, DateTimeOffset? LastTriedAt, DateTimeOffset? SentAt,
    DateTimeOffset? DeliveredAt = null, decimal? Price = null);

public enum DeliveryRetry
{
    /// <summary>Waiting again: the dispatcher tries it on its next run.</summary>
    Queued,

    /// <summary>This request was already applied.</summary>
    Replay,
    NotFound,

    /// <summary>Only a failed delivery can be retried.</summary>
    NotFailed,
}

/// <summary>Database side of the delivery log (T-154), behind an interface so endpoint tests can use a fake.</summary>
public interface IDeliveryLogStore
{
    /// <summary>The deliveries queued on a school day (IST), of one class or all, newest first.</summary>
    Task<IReadOnlyList<DeliveryLogEntry>> GetDayAsync(DateOnly date, Guid? classId, CancellationToken cancellationToken);

    /// <summary>
    /// The WhatsApp messages sent and not failed, of those queued in the month (IST) of <paramref name="date"/>, counted by
    /// price (T-202).
    /// </summary>
    Task<IReadOnlyList<(decimal? Price, int Count)>> GetMonthPricesAsync(
        DateOnly date, Guid? classId, CancellationToken cancellationToken);

    /// <summary>Puts a failed delivery back to waiting, with its tries counted from 0 again. It makes no new message.</summary>
    Task<DeliveryRetry> RetryAsync(Guid clientRequestId, Guid id, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>When Meta's webhook last brought a family's tap or reply (T-106, T-156); null when it never has.</summary>
    Task<DateTimeOffset?> GetLastWebhookAtAsync(CancellationToken cancellationToken);
}

public sealed class DeliveryLogStore(AppDbContext db) : IDeliveryLogStore
{
    private const string Endpoint = "admin-delivery-retry";

    public async Task<IReadOnlyList<DeliveryLogEntry>> GetDayAsync(
        DateOnly date, Guid? classId, CancellationToken cancellationToken)
    {
        // Npgsql takes timestamptz as UTC only.
        var start = SchoolClock.At(date, TimeOnly.MinValue).ToUniversalTime();
        var end = start.AddDays(1);
        return await (
                from d in db.ParentDeliveries.AsNoTracking()
                where d.CreatedAt >= start && d.CreatedAt < end && (classId == null || d.ClassId == classId)
                join c in db.Children on d.ChildId equals c.Id
                join m in db.EveningMessages on d.EveningMessageId equals (Guid?)m.Id into evenings
                from m in evenings.DefaultIfEmpty()
                orderby d.CreatedAt descending, c.RollNo, d.Recipient
                select new DeliveryLogEntry(
                    d.Id, d.ClassId,
                    d.CatchUpAssignmentId != null ? DeliveryLogKind.CatchUp
                        : d.WeeklyStarMessageId != null ? DeliveryLogKind.WeeklyStar
                        : m != null && m.TodaysMessageId != null ? DeliveryLogKind.Todays
                        : DeliveryLogKind.Evening,
                    c.Id, c.RollNo, c.FirstName, d.Recipient,
                    d.Recipient == 2
                        ? (c.ParentPhone2SetAt != null ? c.ParentPhone2 : null)
                        : (c.ParentPhoneSetAt != null ? c.ParentPhone : null),
                    d.Status, d.Channel, d.LastError, d.Attempts, d.CreatedAt, d.LastTriedAt, d.SentAt, d.DeliveredAt, d.Price))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<(decimal? Price, int Count)>> GetMonthPricesAsync(
        DateOnly date, Guid? classId, CancellationToken cancellationToken)
    {
        var first = new DateOnly(date.Year, date.Month, 1);
        var start = SchoolClock.At(first, TimeOnly.MinValue).ToUniversalTime();
        var end = SchoolClock.At(first.AddMonths(1), TimeOnly.MinValue).ToUniversalTime();
        var counts = await db.ParentDeliveries
            .Where(d => d.CreatedAt >= start && d.CreatedAt < end && (classId == null || d.ClassId == classId)
                && d.Status == DeliveryStatus.Sent && d.Channel == DeliveryChannels.WhatsApp)
            .GroupBy(d => d.Price)
            .Select(g => new { Price = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        return counts.Select(c => (c.Price, c.Count)).ToList();
    }

    public Task<DateTimeOffset?> GetLastWebhookAtAsync(CancellationToken cancellationToken) =>
        db.ProcessedRequests
            .Where(r => r.Endpoint == WhatsAppChatStore.Endpoint)
            .MaxAsync(r => (DateTimeOffset?)r.CreatedAt, cancellationToken);

    public async Task<DeliveryRetry> RetryAsync(Guid clientRequestId, Guid id, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({$"delivery:{id}"}, 0))", cancellationToken);
        if (await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            return DeliveryRetry.Replay;
        }

        var updated = await db.ParentDeliveries
            .Where(d => d.Id == id && d.Status == DeliveryStatus.Failed)
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.Status, DeliveryStatus.Pending)
                .SetProperty(d => d.Attempts, 0), cancellationToken);
        if (updated == 0)
        {
            return await db.ParentDeliveries.AnyAsync(d => d.Id == id, cancellationToken) ? DeliveryRetry.NotFailed : DeliveryRetry.NotFound;
        }

        db.ProcessedRequests.Add(new ProcessedRequest { ClientRequestId = clientRequestId, Endpoint = Endpoint, CreatedAt = now });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return DeliveryRetry.Queued;
    }
}
