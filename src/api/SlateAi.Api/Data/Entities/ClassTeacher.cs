namespace SlateAi.Api.Data.Entities;

/// <summary>A teacher who can sign in to a class. <see cref="Class.TeacherId"/> stays the class's main teacher (named to families).</summary>
public sealed class ClassTeacher
{
    public Guid ClassId { get; set; }
    public Guid TeacherId { get; set; }

    /// <summary>When she last opened Today for this class (T-164, D-53).</summary>
    public DateTimeOffset? TodayOpenedAt { get; set; }

    /// <summary>When she last opened it on an earlier day than <see cref="TodayOpenedAt"/>, so a reload keeps the same window.</summary>
    public DateTimeOffset? TodayOpenedBefore { get; set; }
}
