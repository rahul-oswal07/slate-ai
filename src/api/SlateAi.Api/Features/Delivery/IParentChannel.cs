namespace SlateAi.Api.Features.Delivery;

public static class DeliveryKinds
{
    /// <summary>The plain evening message (D-21): no today's message with it.</summary>
    public const string Evening = "evening";

    /// <summary>The evening message that carries an approved today's message (D-91, T-88).</summary>
    public const string Todays = "todays";

    public const string CatchUp = "catchup";

    /// <summary>The weekly star for a child present every school day (T-125, D-118).</summary>
    public const string WeeklyStar = "weeklystar";
}

public static class DeliveryStatus
{
    public const string Pending = "pending";
    public const string Sent = "sent";
    public const string Skipped = "skipped";
    public const string Failed = "failed";
}

/// <summary>
/// One message to one family, as the channel needs it. Built by code from stored, teacher-approved records
/// (guardrail 3); names are allowed here because this is the final send (guardrail 1).
/// </summary>
/// <param name="Parameters">
/// The template's body parameters in order: evening {child, lesson, page}; today's {child, lesson names, page number};
/// catch-up {child, lesson names, pages} (<see cref="TemplateValues"/>). Empty when code couldn't build them: not sent.
/// </param>
/// <param name="Token">The parent link token: the URL button opens /p/{token}.</param>
/// <param name="WordingVersion">Evening only: the version of the wording the teacher approved (MessageTemplates.Version).</param>
/// <param name="Phone">The saved number of this row's <paramref name="Recipient"/>, or null: not sent (D-114).</param>
/// <param name="Recipient">The family's number 1 or 2 this row goes to (T-140, D-122).</param>
public sealed record DeliveryMessage(
    Guid DeliveryId,
    Guid ChildId,
    string Kind,
    string Language,
    IReadOnlyList<string> Parameters,
    string Token,
    string? WordingVersion = null,
    string? Phone = null,
    int Recipient = 1);

/// <param name="Outcome">A <see cref="DeliveryStatus"/> value, or <see cref="ChannelOutcome.Retry"/>.</param>
/// <param name="Error">A short code, never message text or a number.</param>
/// <param name="Price">For a sent message, what it should cost by our price list (T-202); null when there is no price.</param>
public sealed record ChannelResult(string Outcome, string? ProviderMessageId = null, string? Error = null, decimal? Price = null)
{
    public static ChannelResult Sent(string id) => new(DeliveryStatus.Sent, id);
    public static ChannelResult Skipped(string reason) => new(DeliveryStatus.Skipped, Error: reason);
    public static ChannelResult Failed(string error) => new(DeliveryStatus.Failed, Error: error);
    public static ChannelResult Retry(string error) => new(ChannelOutcome.Retry, Error: error);
}

public static class ChannelOutcome
{
    /// <summary>A failure worth trying again on the next tick (network, 5xx, rate limit).</summary>
    public const string Retry = "retry";
}

/// <summary>Takes a message to a family's phone. <see cref="Name"/> is stored with the delivery.</summary>
public interface IParentChannel
{
    string Name { get; }

    Task<ChannelResult> SendAsync(DeliveryMessage message, CancellationToken cancellationToken);
}

/// <summary>The demo chat reads sent messages by token, so there's nothing to send: every delivery is skipped.</summary>
public sealed class DemoChannel : IParentChannel
{
    public string Name => DeliveryChannels.Demo;

    public Task<ChannelResult> SendAsync(DeliveryMessage message, CancellationToken cancellationToken) =>
        Task.FromResult(ChannelResult.Skipped("demo"));
}
