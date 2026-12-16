using Microsoft.EntityFrameworkCore;
using SlateAi.Api.Data;
using SlateAi.Api.Data.Entities;

namespace SlateAi.Api.Features.Jobs;

/// <summary>Database side of the job log (T-162), behind an interface so the worker and the endpoints can use a fake.</summary>
public interface IJobRunStore
{
    Task<IReadOnlyList<JobRun>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>Notes that the job ran; the counts change only when it had something to do.</summary>
    Task RecordAsync(string job, DateTimeOffset now, JobOutcome outcome, CancellationToken cancellationToken);

    /// <summary>False when this Run now was already applied.</summary>
    Task<bool> TryStartAsync(Guid clientRequestId, DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed class JobRunStore(AppDbContext db) : IJobRunStore
{
    private const string Endpoint = "admin-job-run";

    public async Task<IReadOnlyList<JobRun>> GetAllAsync(CancellationToken cancellationToken) =>
        await db.JobRuns.AsNoTracking().ToListAsync(cancellationToken);

    public async Task RecordAsync(string job, DateTimeOffset now, JobOutcome outcome, CancellationToken cancellationToken)
    {
        var ranAt = now.ToUniversalTime(); // Npgsql takes timestamptz as UTC only
        DateTimeOffset? didAt = outcome.DidSomething ? ranAt : null;
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "JobRuns" ("Job", "RanAt", "DidAt", "Sent", "Held", "Skipped", "Failed")
            VALUES ({job}, {ranAt}, {didAt}, {outcome.Sent}, {outcome.Held}, {outcome.Skipped}, {outcome.Failed})
            ON CONFLICT ("Job") DO UPDATE SET "RanAt" = EXCLUDED."RanAt"
            """,
            cancellationToken);
        if (outcome.DidSomething)
        {
            await db.JobRuns.Where(j => j.Job == job).ExecuteUpdateAsync(
                s => s.SetProperty(j => j.DidAt, didAt)
                    .SetProperty(j => j.Sent, outcome.Sent)
                    .SetProperty(j => j.Held, outcome.Held)
                    .SetProperty(j => j.Skipped, outcome.Skipped)
                    .SetProperty(j => j.Failed, outcome.Failed),
                cancellationToken);
        }
    }

    public async Task<bool> TryStartAsync(Guid clientRequestId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "ProcessedRequests" ("ClientRequestId", "Endpoint", "CreatedAt")
            VALUES ({clientRequestId}, {Endpoint}, {now.ToUniversalTime()})
            ON CONFLICT DO NOTHING
            """,
            cancellationToken) == 1;
}
