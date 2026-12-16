using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Jobs;

namespace SlateAi.Api.Tests.Features.Jobs;

/// <summary>In-memory <see cref="IJobRunStore"/> with the real one's rule: an idle run only moves <c>RanAt</c>.</summary>
public sealed class FakeJobRunStore : IJobRunStore
{
    private readonly Lock _gate = new();
    private readonly HashSet<Guid> _started = [];

    public Dictionary<string, JobRun> Runs { get; } = [];

    public Task<IReadOnlyList<JobRun>> GetAllAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<JobRun>>([.. Runs.Values]);
        }
    }

    public Task RecordAsync(string job, DateTimeOffset now, JobOutcome outcome, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var run = Runs.TryGetValue(job, out var known) ? known : Runs[job] = new JobRun { Job = job };
            run.RanAt = now;
            if (outcome.DidSomething)
            {
                (run.DidAt, run.Sent, run.Held, run.Skipped, run.Failed) = (now, outcome.Sent, outcome.Held, outcome.Skipped, outcome.Failed);
            }

            return Task.CompletedTask;
        }
    }

    public Task<bool> TryStartAsync(Guid clientRequestId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_started.Add(clientRequestId));
        }
    }
}
