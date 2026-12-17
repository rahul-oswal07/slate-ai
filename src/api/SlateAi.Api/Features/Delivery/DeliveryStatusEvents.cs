using Microsoft.EntityFrameworkCore;
using SlateAi.Api.Data;

namespace SlateAi.Api.Features.Delivery;

/// <summary>What Meta says became of a message it accepted (T-200), from its status webhook.</summary>
/// <param name="MessageId">The message's ID, hashed as we store it (<see cref="ProviderMessageIds"/>).</param>
/// <param name="DeliveryId">Our delivery, which we put on the message when sending; null for messages that aren't one.</param>
/// <param name="At">Meta's time for it.</param>
/// <param name="Error">For a failure, its short code ("graph-131026"); null when it arrived.</param>
/// <param name="Price">What Meta charges for it (T-202): 0 when it says it isn't billable; null when it says nothing we can price.</param>
public sealed record DeliveryStatusEvent(string MessageId, Guid? DeliveryId, DateTimeOffset At, string? Error, decimal? Price = null)
{
    public bool Arrived => Error is null;
}

public enum DeliveryStatusResult
{
    Applied,

    /// <summary>Not one of our deliveries, already applied, or older than what the row says.</summary>
    Ignored,

    /// <summary>A failure of ours, but the send that gave it this ID isn't saved yet: Meta should send the event again.</summary>
    NotYet,
}

/// <summary>Writes Meta's status events on the outbox rows (T-200), behind an interface so the webhook can be tested with a fake.</summary>
public interface IDeliveryStatusStore
{
    /// <summary>
    /// Applies one event. A row only moves forward: arrived wins over a failure whichever comes first, and the same event
    /// again changes nothing, so events need no record of their own.
    /// </summary>
    Task<DeliveryStatusResult> ApplyAsync(DeliveryStatusEvent status, CancellationToken cancellationToken);
}

public sealed class DeliveryStatusStore(AppDbContext db) : IDeliveryStatusStore
{
    public async Task<DeliveryStatusResult> ApplyAsync(DeliveryStatusEvent status, CancellationToken cancellationToken)
    {
        var at = status.At.ToUniversalTime();
        var row = db.ParentDeliveries.Where(d => d.ProviderMessageId == status.MessageId);
        // One conditional update each, so two events at once can't undo one another.
        var updated = status.Arrived
            // Also over a failure, and over one waiting for an admin's retry: it has arrived, so it isn't sent again.
            ? await row
                .Where(d => d.DeliveredAt == null || d.DeliveredAt > at)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(d => d.Status, DeliveryStatus.Sent)
                    .SetProperty(d => d.DeliveredAt, at)
                    .SetProperty(d => d.Price, d => status.Price ?? d.Price)
                    .SetProperty(d => d.LastError, (string?)null), cancellationToken)
            : await row
                .Where(d => d.Status == DeliveryStatus.Sent && d.DeliveredAt == null)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(d => d.Status, DeliveryStatus.Failed)
                    .SetProperty(d => d.LastError, status.Error), cancellationToken);
        if (updated > 0)
        {
            return DeliveryStatusResult.Applied;
        }

        // Meta can be quicker than our own write of the message ID, or have taken a message whose answer we never got
        // (a timeout). The row is then still pending, and only our ID on the message finds it.
        if (status.DeliveryId is not { } id)
        {
            return DeliveryStatusResult.Ignored;
        }

        var waiting = db.ParentDeliveries.Where(d => d.Id == id && d.Status == DeliveryStatus.Pending);
        if (!status.Arrived)
        {
            return await waiting.AnyAsync(d => d.ProviderMessageId == null || d.ProviderMessageId != status.MessageId, cancellationToken)
                ? DeliveryStatusResult.NotYet
                : DeliveryStatusResult.Ignored;
        }

        // It has arrived, so it must not be sent again.
        return await waiting.ExecuteUpdateAsync(s => s
            .SetProperty(d => d.Status, DeliveryStatus.Sent)
            .SetProperty(d => d.Channel, DeliveryChannels.WhatsApp)
            .SetProperty(d => d.ProviderMessageId, status.MessageId)
            .SetProperty(d => d.SentAt, d => d.SentAt ?? at)
            .SetProperty(d => d.DeliveredAt, at)
            .SetProperty(d => d.Price, status.Price)
            .SetProperty(d => d.LastError, (string?)null), cancellationToken) > 0
                ? DeliveryStatusResult.Applied
                : DeliveryStatusResult.Ignored;
    }
}
