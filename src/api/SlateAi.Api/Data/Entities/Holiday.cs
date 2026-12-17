namespace SlateAi.Api.Data.Entities;

/// <summary>A holiday or break for every class on the server (T-163, D-134), one day or a range. Ranges never overlap.</summary>
public sealed class Holiday
{
    /// <summary>The client request ID of the form that added it.</summary>
    public Guid Id { get; set; }

    /// <summary>As the admin typed it, e.g. "Dasara"; teachers read it on Today.</summary>
    public required string Name { get; set; }

    public DateOnly From { get; set; }

    /// <summary>The last day, the same as <see cref="From"/> for one day.</summary>
    public DateOnly To { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
