namespace SlateAi.Api.Data.Entities;

/// <summary>
/// One evening message sent to one family for one day of absence (FR-20). At most one per child per day.
/// <see cref="Token"/> opens the parent view; listens are not tracked (D-36).
/// </summary>
public sealed class EveningMessage
{
    public Guid Id { get; set; }
    public Guid ClassId { get; set; }
    public Guid ChildId { get; set; }
    public DateOnly Date { get; set; }
    public Guid TemplateId { get; set; }
    public Guid LessonId { get; set; }

    /// <summary>The approved lesson audio that goes with this message (T-62), or null: the plain message.</summary>
    public Guid? LessonAudioId { get; set; }

    /// <summary>
    /// Today's message that goes with this message (D-91, T-88), approved at its current version when sent; or null: the
    /// plain message. When set, its concept clip plays instead of the lesson audio.
    /// </summary>
    public Guid? TodaysMessageId { get; set; }

    /// <summary>
    /// The child's first submit on today's picture question (T-90): "&gt;", "&lt;" or "=", or for a sum the number chosen
    /// ("686", D-116); or null. Scored by code.
    /// </summary>
    public string? PictureFirst { get; set; }

    /// <summary>The second tap, only after a first one that wasn't right; or null.</summary>
    public string? PictureSecond { get; set; }

    /// <summary>When the last tap came in.</summary>
    public DateTimeOffset? PictureAnsweredAt { get; set; }

    /// <summary>
    /// "Was this helpful?" on Done (T-182): the family's latest yes or no; null when they didn't say. Shown only as counts
    /// per lesson, never next to a family.
    /// </summary>
    public bool? Helpful { get; set; }

    /// <summary>
    /// "We need help" (T-181): the family's latest choice on this link, one of <c>HelpChoice</c>, or null. The teacher sees
    /// it; it never changes a level.
    /// </summary>
    public string? HelpChoice { get; set; }

    /// <summary>When they last chose it.</summary>
    public DateTimeOffset? HelpAt { get; set; }

    /// <summary>"kn", "te", "ta", "en" or "hi": the child's home language when it was sent.</summary>
    public required string Language { get; set; }

    /// <summary>The code-filled slot values as JSON (lesson names and page; the child's name is never stored here).</summary>
    public required string SlotValues { get; set; }

    /// <summary>128-bit random, base64url. The only key to the parent view.</summary>
    public required string Token { get; set; }

    public DateTimeOffset SentAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}
