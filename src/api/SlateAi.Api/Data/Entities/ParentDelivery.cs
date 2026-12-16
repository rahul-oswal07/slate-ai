namespace SlateAi.Api.Data.Entities;

/// <summary>
/// The outbox for a message to a family's phone (T-40, FR-16). Written in the same transaction as the evening message
/// or the catch-up token it carries, so only what already passed guardrail 3 is ever queued; the 6 pm job then sends
/// it over the configured channel. Exactly one of <see cref="EveningMessageId"/>, <see cref="CatchUpAssignmentId"/> and
/// <see cref="WeeklyStarMessageId"/> is set. Holds no names, numbers or message text: those are looked up at send time.
/// </summary>
public sealed class ParentDelivery
{
    public Guid Id { get; set; }
    public Guid ClassId { get; set; }
    public Guid ChildId { get; set; }

    /// <summary>
    /// Which of the family's saved numbers this row goes to: 1 or 2 (T-140, D-122). Each message is queued once per
    /// number, so each send, retry and failure is its own; the number itself is looked up at send time.
    /// </summary>
    public short Recipient { get; set; } = 1;
    public Guid? EveningMessageId { get; set; }
    public Guid? CatchUpAssignmentId { get; set; }

    /// <summary>The weekly star message (T-125, D-118).</summary>
    public Guid? WeeklyStarMessageId { get; set; }

    /// <summary>
    /// "pending", "sent" (Meta accepted it), "skipped" (demo channel, or no registered number) or "failed": refused, or
    /// accepted and then not delivered (T-200).
    /// </summary>
    public required string Status { get; set; }

    /// <summary>"demo" or "whatsapp": the channel that settled it; null while pending.</summary>
    public string? Channel { get; set; }

    /// <summary>WhatsApp's message ID once accepted, hashed (the wamid holds the number): its status events are matched on it.</summary>
    public string? ProviderMessageId { get; set; }

    public int Attempts { get; set; }

    /// <summary>A short error code from the last failed attempt (e.g. "http-500", "graph-131026"); never message text.</summary>
    public string? LastError { get; set; }

    /// <summary>When it was last tried (T-154): sent, refused, skipped or failed. Null until the first try.</summary>
    public DateTimeOffset? LastTriedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }

    /// <summary>
    /// When it reached the phone, from Meta's status webhook (T-200); null until then, and always for the demo channel.
    /// Whether the family opened it is not kept (D-20).
    /// </summary>
    public DateTimeOffset? DeliveredAt { get; set; }

    /// <summary>
    /// What Meta charges for it, as an estimate in <c>WhatsApp:Currency</c> (T-202): our price list's at the send, then 0
    /// when Meta says it isn't billable. Null without a price. Meta charges only what it delivers, so a failed row's counts
    /// nowhere.
    /// </summary>
    public decimal? Price { get; set; }
}
