namespace SlateAi.Api.Data.Entities;

/// <summary>
/// The last run of one background job (T-162), for <c>/admin/jobs</c>: one row per job, overwritten. Counts only, never
/// who (NFR-05).
/// </summary>
public sealed class JobRun
{
    /// <summary>A <c>SendJobs</c> name, e.g. "evening".</summary>
    public required string Job { get; set; }

    /// <summary>When it last ran, whether or not there was anything to do.</summary>
    public DateTimeOffset RanAt { get; set; }

    /// <summary>When it last had something to do; the counts are that run's. Null: never yet.</summary>
    public DateTimeOffset? DidAt { get; set; }

    public int Sent { get; set; }

    /// <summary>Classes held back, waiting for the teacher or for a message being written.</summary>
    public int Held { get; set; }

    public int Skipped { get; set; }

    public int Failed { get; set; }
}
