using Microsoft.Extensions.Options;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.CatchUps;
using SlateAi.Api.Features.Delivery;
using SlateAi.Api.Features.Jobs;
using SlateAi.Api.Features.LessonAudio;
using SlateAi.Api.Features.TodaysMessage;
using SlateAi.Api.Features.WeeklyStar;

namespace SlateAi.Api.Features.EveningMessages;

/// <summary>
/// The 6 pm job (FR-20, and approved catch-ups, FR-08). Once a minute from <see cref="EveningOptions.SendAt"/> IST until midnight it sends each
/// class's evening messages. Sending is idempotent per child and day, so a lesson confirmed at 7 pm still goes on
/// the next tick and a restart never sends twice. A class whose ticked lesson clip awaits her approval waits while it is
/// made and then <see cref="EveningOptions.LessonAudioWait"/> for her to check it (T-82, T-85). A class whose today's
/// message is being written or awaits her approval waits the same way, for
/// <see cref="EveningOptions.TodaysMessageWait"/> (T-111, D-100).
/// </summary>
public sealed class EveningSendWorker(
    IServiceScopeFactory scopes,
    IOptions<EveningOptions> options,
    TimeProvider clock,
    ILogger<EveningSendWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.SchedulerEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(Interval, clock);
        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// One tick: before the send time it only delivers what is already queued (a catch-up sent from the demo); otherwise
    /// it sends for every class, then delivers to families' phones (T-40). Each job's run is noted for /admin/jobs (T-162).
    /// Returns the classes whose evening messages it looked at.
    /// </summary>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var classes = 0;
        foreach (var job in SendJobs.All)
        {
            var run = await RunAsync(job, cancellationToken);
            classes = Math.Max(classes, run.Classes);
        }

        await AlertAsync(cancellationToken);
        return classes;
    }

    /// <summary>Tells the team once when an evening's sends fail (T-201); its own failure never stops a send.</summary>
    private async Task AlertAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<SendAlertService>().CheckAsync(cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogError(e, "Checking the evening's sends failed");
        }
    }

    /// <summary>One run of one job, by the timer or by Run now (T-162); null when it isn't due. Never throws for a failure.</summary>
    public async Task<JobOutcome?> RunJobAsync(string job, CancellationToken cancellationToken) =>
        (await RunAsync(job, cancellationToken)).Outcome;

    private async Task<(JobOutcome? Outcome, int Classes)> RunAsync(string job, CancellationToken cancellationToken)
    {
        // A Run now waits for the minute's run instead of racing it.
        await _oneAtATime.WaitAsync(cancellationToken);
        try
        {
            if (!SendJobs.Due(job, clock.GetUtcNow(), options.Value.SendAt))
            {
                return (null, 0);
            }

            var today = SchoolClock.Today(clock);
            var (outcome, classes) = job switch
            {
                SendJobs.Evening => await EachClassAsync(job, (services, id) => SendEveningAsync(services, id, today, cancellationToken), cancellationToken),
                // Approved catch-ups go out at the same time (T3: "Goes after 6 pm"); unapproved ones never (guardrail 3).
                SendJobs.CatchUps => await EachClassAsync(job, async (services, id) => new JobOutcome(
                    Sent: await services.GetRequiredService<CatchUpSender>().SendApprovedAsync(id, today, cancellationToken)), cancellationToken),
                // The weekly star (T-125, D-118): Saturday once the register is in, or Sunday; only with her approval.
                SendJobs.WeeklyStar => await EachClassAsync(job, async (services, id) => new JobOutcome(
                    Sent: (await services.GetRequiredService<WeeklyStarSender>().SendDueAsync(id, today, cancellationToken))?.Sent ?? 0), cancellationToken),
                _ => (await DeliverAsync(cancellationToken), 0),
            };
            await RecordAsync(job, outcome, cancellationToken);
            return (outcome, classes);
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    private async Task<JobOutcome> DeliverAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<DeliveryDispatcher>().RunAsync(cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogError(e, "Delivery to families' phones failed");
            return new JobOutcome(Failed: 1);
        }
    }

    private async Task<JobOutcome> SendEveningAsync(
        IServiceProvider services, Guid classId, DateOnly today, CancellationToken cancellationToken)
    {
        var lessonAudio = await services.GetRequiredService<ILessonAudioStore>().GetDayAsync(classId, today, cancellationToken);
        var todays = await services.GetRequiredService<ITodaysMessageStore>().GetAsync(classId, today, cancellationToken);
        var now = clock.GetUtcNow();
        // The same rule Today's card shows her (T-86): one place decides when the message goes.
        var next = EveningSchedule.Next(lessonAudio, todays, now, SchoolClock.At(today, options.Value.SendAt), options.Value);
        if (next.Holds(now))
        {
            // Today's message (or a ticked clip) is being written or she is reading it: the plain message now
            // would leave her Approve with nothing to attach to (T-82, T-111).
            logger.LogInformation(
                "Evening messages for class {ClassId} on {Date}: waiting ({Waiting}) until {GoesAt}",
                classId, today, next.Waiting, next.GoesAt);
            return new JobOutcome(Held: 1);
        }

        var (day, added) = await services.GetRequiredService<EveningSender>().RunAsync(classId, today, cancellationToken);
        // Families it must not send to are counted once, on the run that sends.
        return new JobOutcome(Sent: added, Skipped: added > 0 ? day!.Absent - day.Families : 0);
    }

    /// <summary>Runs the job for every class; one class's failure is counted and never stops the others.</summary>
    private async Task<(JobOutcome Outcome, int Classes)> EachClassAsync(
        string job, Func<IServiceProvider, Guid, Task<JobOutcome>> work, CancellationToken cancellationToken)
    {
        var total = new JobOutcome();
        var classes = 0;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var classIds = await scope.ServiceProvider.GetRequiredService<IEveningStore>().GetClassIdsAsync(cancellationToken);
            classes = classIds.Count;
            foreach (var classId in classIds)
            {
                // A fresh scope per class: one class's failure doesn't leave a broken DbContext for the next.
                await using var classScope = scopes.CreateAsyncScope();
                try
                {
                    total += await work(classScope.ServiceProvider, classId);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    logger.LogError(e, "Job {Job} failed for class {ClassId}", job, classId);
                    total += new JobOutcome(Failed: 1);
                }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogError(e, "Job {Job} failed", job);
            total += new JobOutcome(Failed: 1);
        }

        return (total, classes);
    }

    /// <summary>The log is for the admin page only: losing a note never stops a send.</summary>
    private async Task RecordAsync(string job, JobOutcome outcome, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IJobRunStore>()
                .RecordAsync(job, clock.GetUtcNow(), outcome, cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogWarning(e, "Could not note the run of job {Job}", job);
        }
    }
}
