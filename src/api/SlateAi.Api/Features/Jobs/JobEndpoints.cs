using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using SlateAi.Api.Features.Admin;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.EveningMessages;

namespace SlateAi.Api.Features.Jobs;

/// <param name="RanAt">When it last ran; null: not since the job log exists (T-162).</param>
/// <param name="DidAt">When it last had something to do; the counts are that run's.</param>
/// <param name="NextAt">When it runs next; null when the jobs are off on this server.</param>
/// <param name="Due">Run now would do something now; before the send time it wouldn't.</param>
public sealed record AdminJob(
    string Job, DateTimeOffset? RanAt, DateTimeOffset? DidAt, JobOutcome Last, DateTimeOffset? NextAt, bool Due);

/// <param name="Kind">A <see cref="SendAlertKind"/>.</param>
/// <param name="EmailedAt">Null: not emailed, or not yet.</param>
public sealed record AdminAlert(
    DateOnly Date, string Kind, DateTimeOffset RaisedAt, int Missed, int Total, string? Error, DateTimeOffset? EmailedAt,
    int EmailTries);

/// <param name="Running">False when the jobs are switched off on this server (<c>EveningMessages:SchedulerEnabled</c>).</param>
/// <param name="Stuck">They should be running, but nothing has run for five minutes.</param>
/// <param name="Alerts">The last week's alerts to the team, newest first (T-201).</param>
/// <param name="AlertsByEmail">Whether this server has an address and a mail server to send them with.</param>
public sealed record AdminJobs(
    bool Running, bool Stuck, DateOnly Date, TimeOnly SendsAt, IReadOnlyList<AdminJob> Jobs, IReadOnlyList<AdminTonight> Classes,
    IReadOnlyList<AdminAlert> Alerts, bool AlertsByEmail);

public sealed record RunJobRequest(Guid ClientRequestId);

/// <param name="Ran">False for a replay, and for a job that isn't due: nothing happened.</param>
public sealed record RunJobResponse(bool Ran, bool Due, JobOutcome Outcome);

/// <summary>
/// What the background jobs did, and Run now (T-162). Run now is the worker's own run of that job: the same send time,
/// approvals, holds and consent (guardrail 3), and a second one sends nothing twice. Admin only (D-131).
/// </summary>
public static class JobEndpoints
{
    private static readonly TimeSpan StuckAfter = TimeSpan.FromMinutes(5);
    private const int AlertDays = 7;

    public static IServiceCollection AddJobs(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AlertOptions>()
            .Bind(configuration.GetSection(AlertOptions.Section))
            .Validate(
                o => o.MaxFailedShare is >= 0 and <= 1 && o.MinFailed > 0,
                $"{AlertOptions.Section}:MaxFailedShare must be 0 to 1 and {AlertOptions.Section}:MinFailed above 0.")
            .ValidateOnStart();
        services.AddScoped<IJobRunStore, JobRunStore>();
        services.AddScoped<ISendAlertStore, SendAlertStore>();
        services.AddScoped<TonightReader>();
        services.AddScoped<SendAlertService>();
        services.AddSingleton<IAlertSender, SmtpAlertSender>();
        return services;
    }

    /// <summary>Mapped by <see cref="AdminEndpoints.MapAdminEndpoints"/>.</summary>
    public static IEndpointRouteBuilder MapJobEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/jobs", GetAsync)
            .WithTags("Admin")
            .WithSummary("The background jobs, and where each class's evening messages are tonight (T-162)")
            .WithDescription(
                "Per job: last run, the last run that had something to do with its counts, and the next run. Per class: sent, " +
                "goes at, held or blocked with why, from the same code the 6 pm job uses. And the last week's alerts to the team " +
                "about evenings whose sends failed (T-201). Admin only (D-131).");

        app.MapPost("/api/admin/jobs/{job}/run", RunAsync)
            .WithTags("Admin")
            .WithSummary("Run one job now (T-162)")
            .WithDescription(
                "Body { clientRequestId }. The same run the worker makes every minute, with every rule: before the send time " +
                "nothing happens (due false), holds and approvals apply, and nothing is sent twice. A replayed " +
                "clientRequestId does nothing (ran false). 404 for an unknown job. Admin only (D-131).");
        return app;
    }

    private static async Task<Ok<AdminJobs>> GetAsync(
        HttpContext http,
        IJobRunStore runs,
        TonightReader tonight,
        ISendAlertStore alerts,
        IOptions<EveningOptions> options,
        IOptions<AlertOptions> alertOptions,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var today = SchoolClock.DateOf(now);
        var settings = options.Value;
        var last = (await runs.GetAllAsync(cancellationToken)).ToDictionary(r => r.Job);
        var jobs = SendJobs.All
            .Select(job =>
            {
                var run = last.GetValueOrDefault(job);
                return new AdminJob(
                    job, run?.RanAt, run?.DidAt, run is null ? new JobOutcome() : new JobOutcome(run.Sent, run.Held, run.Skipped, run.Failed),
                    settings.SchedulerEnabled ? SendJobs.Next(job, now, settings.SendAt) : null,
                    SendJobs.Due(job, now, settings.SendAt));
            })
            .ToList();

        var classes = await tonight.GetAsync(today, now, cancellationToken);
        var sent = (await alerts.GetSinceAsync(today.AddDays(-AlertDays), cancellationToken))
            .Select(a => new AdminAlert(a.Date, a.Kind, a.RaisedAt, a.Missed, a.Total, a.Error, a.EmailedAt, a.EmailTries))
            .ToList();

        // Deliveries run every minute all day, so their last run says whether the worker is alive.
        var alive = last.GetValueOrDefault(SendJobs.Deliveries) is { } delivery && now - delivery.RanAt < StuckAfter;
        AdminEndpoints.NoStore(http);
        return TypedResults.Ok(new AdminJobs(
            settings.SchedulerEnabled, settings.SchedulerEnabled && !alive, today, settings.SendAt, jobs, classes, sent,
            alertOptions.Value.CanEmail));
    }

    private static async Task<Results<Ok<RunJobResponse>, NotFound, ValidationProblem>> RunAsync(
        string job,
        RunJobRequest request,
        HttpContext http,
        IJobRunStore runs,
        EveningSendWorker worker,
        IOptions<EveningOptions> options,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (!SendJobs.All.Contains(job))
        {
            return TypedResults.NotFound();
        }

        if (request.ClientRequestId == Guid.Empty)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["clientRequestId"] = ["Required."] });
        }

        AdminEndpoints.NoStore(http);
        var now = clock.GetUtcNow();
        if (!SendJobs.Due(job, now, options.Value.SendAt))
        {
            return TypedResults.Ok(new RunJobResponse(Ran: false, Due: false, new JobOutcome()));
        }

        // A job stopped half way carries on at the next minute's run, so closing the page must not cut it short.
        return await runs.TryStartAsync(request.ClientRequestId, now, cancellationToken)
            ? TypedResults.Ok(new RunJobResponse(Ran: true, Due: true, await worker.RunJobAsync(job, CancellationToken.None) ?? new JobOutcome()))
            : TypedResults.Ok(new RunJobResponse(Ran: false, Due: true, new JobOutcome()));
    }
}
