using SlateAi.Api.Features.Delivery;

namespace SlateAi.Api.Tests.Features.WhatsAppChat;

/// <summary>The outbox rows Meta's statuses touch, in memory, with the rules of <see cref="DeliveryStatusStore"/>.</summary>
public sealed class FakeDeliveryStatusStore : IDeliveryStatusStore
{
    public sealed record Row(Guid Id, string Status, string? MessageId, DateTimeOffset? DeliveredAt = null, string? Error = null,
        decimal? Price = null);

    public List<Row> Rows { get; } = [];
    public List<DeliveryStatusEvent> Events { get; } = [];
    public bool Throw { get; set; }

    public Task<DeliveryStatusResult> ApplyAsync(DeliveryStatusEvent status, CancellationToken cancellationToken)
    {
        Events.Add(status);
        if (Throw)
        {
            throw new InvalidOperationException("database down");
        }

        var i = Rows.FindIndex(r => r.MessageId == status.MessageId);
        if (i >= 0 && status.Arrived && (Rows[i].DeliveredAt is null || Rows[i].DeliveredAt > status.At))
        {
            Rows[i] = Rows[i] with { Status = DeliveryStatus.Sent, DeliveredAt = status.At, Error = null, Price = status.Price ?? Rows[i].Price };
            return Task.FromResult(DeliveryStatusResult.Applied);
        }

        if (i >= 0 && !status.Arrived && Rows[i] is { Status: DeliveryStatus.Sent, DeliveredAt: null })
        {
            Rows[i] = Rows[i] with { Status = DeliveryStatus.Failed, Error = status.Error };
            return Task.FromResult(DeliveryStatusResult.Applied);
        }

        var waiting = Rows.FindIndex(r => r.Id == status.DeliveryId && r.Status == DeliveryStatus.Pending);
        if (waiting < 0)
        {
            return Task.FromResult(DeliveryStatusResult.Ignored);
        }

        if (!status.Arrived)
        {
            return Task.FromResult(Rows[waiting].MessageId == status.MessageId ? DeliveryStatusResult.Ignored : DeliveryStatusResult.NotYet);
        }

        Rows[waiting] = Rows[waiting] with { Status = DeliveryStatus.Sent, MessageId = status.MessageId, DeliveredAt = status.At, Price = status.Price };
        return Task.FromResult(DeliveryStatusResult.Applied);
    }
}
