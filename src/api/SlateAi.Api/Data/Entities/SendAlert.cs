namespace SlateAi.Api.Data.Entities;

/// <summary>
/// An alert to the team about one evening's sends (T-201): at most one per day and kind, which is the key. Counts and a
/// code only, never who (NFR-05).
/// </summary>
public sealed class SendAlert
{
    /// <summary>The school day (IST).</summary>
    public DateOnly Date { get; set; }

    /// <summary>A <c>SendAlertKind</c>.</summary>
    public required string Kind { get; set; }

    public DateTimeOffset RaisedAt { get; set; }

    /// <summary>Messages (or families) that didn't get through.</summary>
    public int Missed { get; set; }

    /// <summary>Out of how many.</summary>
    public int Total { get; set; }

    /// <summary>The evening's first error, as on <see cref="ParentDelivery.LastError"/>; null when nothing was tried.</summary>
    public string? Error { get; set; }

    /// <summary>When the email went; null: not yet, not at all, or no address is set.</summary>
    public DateTimeOffset? EmailedAt { get; set; }

    public int EmailTries { get; set; }
}
