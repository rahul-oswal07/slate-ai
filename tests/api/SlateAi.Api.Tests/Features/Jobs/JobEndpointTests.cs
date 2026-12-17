using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Curriculum;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.Attendance.Source;
using SlateAi.Api.Features.CatchUps;
using SlateAi.Api.Features.Delivery;
using SlateAi.Api.Features.EveningMessages;
using SlateAi.Api.Features.Holidays;
using SlateAi.Api.Features.Jobs;
using SlateAi.Api.Tests.Features.Holidays;
using SlateAi.Api.Features.LessonAudio;
using SlateAi.Api.Features.TodaysMessage;
using SlateAi.Api.Tests.Features.Attendance;
using SlateAi.Api.Tests.Features.CatchUps;
using SlateAi.Api.Tests.Features.Delivery;
using SlateAi.Api.Tests.Features.EveningMessages;
using SlateAi.Api.Tests.Features.LessonAudio;
using SlateAi.Api.Tests.Features.TodaysMessage;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Jobs;

/// <summary>T-162: Run now is the 6 pm job's own run, so it keeps every rule and sends nothing twice.</summary>
public sealed class JobEndpointTests
{
    private const string Url = "/api/admin/jobs";
    private static readonly DateOnly Today = new(2026, 10, 20);
    private static readonly Guid ClassId = Guid.NewGuid();
    private static readonly Guid TeacherId = Guid.NewGuid();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly EveningWording Wording = new("1", new Dictionary<string, LanguageWording>
    {
        ["kn"] = new("{child} {lesson} {page}", "{part} {page}", "{page}"),
    });

    private static readonly EveningChild Asha = new(Guid.NewGuid(), 1, "Asha", "kn", "yes", false);
    private static readonly EveningChild NoForm = new(Guid.NewGuid(), 2, "Bhavana", "kn", "no", false);

    private readonly MovableClock _clock = new() { Now = Ist(18, 30) };
    private readonly FakeEveningStore _store = new(ClassId, TeacherId);
    private readonly FakeAttendanceStore _attendance = new(ClassId, [Asha.Id, NoForm.Id]);
    private readonly FakeTodaysMessageStore _todays = new();
    private readonly FakeLessonAudioStore _lessonAudio = new();
    private readonly FakeJobRunStore _runs = new();
    private readonly FakeSendAlertStore _alerts = new();
    private readonly FakeAlertSender _email = new();

    public JobEndpointTests()
    {
        _store.Children.AddRange([Asha, NoForm]);
        _store.Lessons.Add(new ConfirmedLesson(Guid.NewGuid(), Today, ["M3.SUB.BORROW"]));
        _attendance.SetDay(Today, [Absent(Asha), Absent(NoForm)]);
    }

    [Fact]
    public async Task Run_now_sends_once_however_often_it_is_pressed_and_never_without_consent()
    {
        Approve();
        await using var factory = Create();
        using var client = factory.CreateAdminClient();
        var request = new RunJobRequest(Guid.NewGuid());

        var first = await RunAsync(client, SendJobs.Evening, request);
        var replay = await RunAsync(client, SendJobs.Evening, request);
        var again = await RunAsync(client, SendJobs.Evening);

        Assert.Equal((true, new JobOutcome(Sent: 1, Skipped: 1)), (first.Ran, first.Outcome));
        Assert.False(replay.Ran);
        Assert.Equal((true, new JobOutcome()), (again.Ran, again.Outcome));
        Assert.Equal(Asha.Id, Assert.Single(_store.Messages).Message.ChildId);

        // An idle run moves only "last run"; the page still says what the last real one did.
        _clock.Now = Ist(18, 40);
        await RunAsync(client, SendJobs.Evening);
        var jobs = await JobsAsync(client);
        var evening = jobs.Jobs.Single(j => j.Job == SendJobs.Evening);
        Assert.Equal((Ist(18, 40), Ist(18, 30), new JobOutcome(1, 0, 1, 0)), (evening.RanAt, evening.DidAt, evening.Last));
        Assert.Equal(TonightState.Sent, Assert.Single(jobs.Classes).Tonight.State);
    }

    [Fact]
    public async Task Run_now_before_6_pm_does_nothing()
    {
        Approve();
        _clock.Now = Ist(17, 59);
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var run = await RunAsync(client, SendJobs.Evening);

        Assert.Equal((false, false), (run.Ran, run.Due));
        Assert.Empty(_store.Messages);
        Assert.Empty(_runs.Runs);
        var tonight = Assert.Single((await JobsAsync(client)).Classes).Tonight;
        Assert.Equal((TonightState.Goes, Ist(18, 0)), (tonight.State, tonight.Until));
    }

    [Fact]
    public async Task Run_now_never_sends_what_she_has_not_approved()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var run = await RunAsync(client, SendJobs.Evening);

        Assert.Equal((true, new JobOutcome()), (run.Ran, run.Outcome));
        Assert.Empty(_store.Messages);
        var tonight = Assert.Single((await JobsAsync(client)).Classes).Tonight;
        Assert.Equal((TonightState.Blocked, EveningBlock.TemplateNotApproved), (tonight.State, tonight.Reason));
    }

    [Fact]
    public async Task Run_now_holds_a_class_whose_todays_message_waits_for_her()
    {
        Approve();
        _todays.Rows.Add(new TodaysMessageRow(
            Guid.NewGuid(), ClassId, Today, ["M3.SUB.BORROW"], TodaysMessageStatus.Ready, 1, null, null, null, null, Ist(18, 28), false));
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var held = await RunAsync(client, SendJobs.Evening);
        var tonight = Assert.Single((await JobsAsync(client)).Classes).Tonight;

        Assert.Equal(new JobOutcome(Held: 1), held.Outcome);
        Assert.Empty(_store.Messages);
        Assert.Equal((TonightState.Held, "todaysReady", Ist(18, 33)), (tonight.State, tonight.Reason, tonight.Until));

        _clock.Now = Ist(18, 33);
        Assert.Equal(1, (await RunAsync(client, SendJobs.Evening)).Outcome.Sent);
    }

    [Fact]
    public async Task Nothing_goes_on_a_holiday()
    {
        Approve();
        var holidays = new FakeHolidayStore();
        holidays.Holidays.Add(new AdminHoliday(Guid.NewGuid(), "Dasara", Today, Today, 0));
        var attendance = new FakeAttendanceStore(ClassId, [Asha.Id, NoForm.Id]);
        await using var factory = Create(more: services =>
        {
            services.AddSingleton<IHolidayStore>(holidays);
            services.AddSingleton<IAttendanceStore>(attendance);
            services.AddSingleton<IAttendanceSource>(new EveryoneAwaySource());
        });
        using var client = factory.CreateAdminClient();

        Assert.Equal(new JobOutcome(), (await RunAsync(client, SendJobs.Evening)).Outcome);
        Assert.Empty(_store.Messages);

        // The same evening without the holiday: the register comes in and the message goes.
        holidays.Holidays.Clear();
        Assert.Equal(1, (await RunAsync(client, SendJobs.Evening)).Outcome.Sent);
    }

    [Fact]
    public async Task The_minute_run_is_noted_and_a_worker_that_stopped_shows_as_stuck()
    {
        Approve();
        await using var factory = Create(scheduler: true);
        using var client = factory.CreateAdminClient();
        await factory.Services.GetRequiredService<EveningSendWorker>().RunOnceAsync(Ct);

        var jobs = await JobsAsync(client);
        Assert.Equal((true, false, Today), (jobs.Running, jobs.Stuck, jobs.Date));
        Assert.Equal(SendJobs.All, jobs.Jobs.Select(j => j.Job));
        Assert.Equal(Ist(18, 31), jobs.Jobs[0].NextAt);
        Assert.Null(jobs.Jobs.Single(j => j.Job == SendJobs.WeeklyStar).RanAt); // a Tuesday

        _clock.Now = Ist(18, 35);
        Assert.True((await JobsAsync(client)).Stuck);
    }

    [Fact]
    public async Task Jobs_switched_off_on_this_server_have_no_next_run_and_are_not_stuck()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var jobs = await JobsAsync(client);

        Assert.Equal((false, false), (jobs.Running, jobs.Stuck));
        Assert.All(jobs.Jobs, j => Assert.Null(j.NextAt));
    }

    [Fact]
    public async Task A_failed_evening_is_emailed_once_and_shown_T201()
    {
        _alerts.Day = new DaySends(1, 0, 4, 0, "http-502");
        await using var factory = Create(scheduler: true, email: true);
        using var client = factory.CreateAdminClient();
        var worker = factory.Services.GetRequiredService<EveningSendWorker>();

        await worker.RunOnceAsync(Ct);
        _clock.Now = Ist(18, 31);
        _alerts.Day = new DaySends(1, 0, 9, 0, "http-502");
        await worker.RunOnceAsync(Ct);

        var email = Assert.Single(_email.Emails);
        Assert.Equal("Tappida Paatha (test): 4 of 5 messages to families failed", email.Subject);
        Assert.DoesNotContain(Asha.FirstName, email.Body);
        var jobs = await JobsAsync(client);
        Assert.True(jobs.AlertsByEmail);
        Assert.Equal(
            new AdminAlert(Today, SendAlertKind.ManyFailed, Ist(18, 30), 4, 5, "http-502", Ist(18, 30), 1), Assert.Single(jobs.Alerts));
    }

    [Fact]
    public async Task After_the_tokens_refusal_nothing_else_is_said_that_evening()
    {
        _alerts.Day = new DaySends(0, 0, 1, 1, "graph-190");
        await using var factory = Create(scheduler: true, email: true);
        var worker = factory.Services.GetRequiredService<EveningSendWorker>();

        await worker.RunOnceAsync(Ct);
        _alerts.Day = new DaySends(0, 0, 5, 0, "graph-131026"); // the token's failures were tried again
        await worker.RunOnceAsync(Ct);

        Assert.Equal(SendAlertKind.TokenRefused, Assert.Single(_alerts.Alerts).Kind);
        Assert.Single(_email.Emails);
    }

    [Fact]
    public async Task Messages_the_job_could_not_make_raise_an_alert_but_a_class_that_waits_for_her_does_not()
    {
        await using var factory = Create(scheduler: true, email: true);
        var worker = factory.Services.GetRequiredService<EveningSendWorker>();
        await worker.RunOnceAsync(Ct); // wording not approved: hers to do, not an outage
        Assert.Empty(_alerts.Alerts);

        Approve();
        _store.FailSends = true;
        await worker.RunOnceAsync(Ct);

        var alert = Assert.Single(_alerts.Alerts);
        Assert.Equal((SendAlertKind.NothingSent, 1, null), (alert.Kind, alert.Missed, alert.Error));
    }

    [Fact]
    public async Task An_email_that_fails_is_tried_three_times_and_without_an_address_none_is_sent()
    {
        _alerts.Day = new DaySends(0, 0, 3, 0, "http-502");
        _email.Works = false;
        await using (var factory = Create(scheduler: true, email: true))
        {
            var worker = factory.Services.GetRequiredService<EveningSendWorker>();
            for (var i = 0; i < 5; i++)
            {
                await worker.RunOnceAsync(Ct);
            }
        }

        Assert.Equal(3, _email.Emails.Count);
        Assert.Null(Assert.Single(_alerts.Alerts).EmailedAt);

        _alerts.Alerts.Clear();
        _email.Emails.Clear();
        await using var quiet = Create(scheduler: true);
        await quiet.Services.GetRequiredService<EveningSendWorker>().RunOnceAsync(Ct);
        using var client = quiet.CreateAdminClient();
        var jobs = await JobsAsync(client);

        Assert.Empty(_email.Emails);
        Assert.False(jobs.AlertsByEmail);
        Assert.Single(jobs.Alerts);
    }

    [Fact]
    public async Task An_unknown_job_is_404_and_a_missing_request_id_400()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"{Url}/nope/run", new RunJobRequest(Guid.NewGuid()), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"{Url}/evening/run", new RunJobRequest(Guid.Empty), Ct)).StatusCode);
    }

    internal static LessonAudioRow Clip(Guid classId, DateOnly date, string status, DateTimeOffset updatedAt)
    {
        var store = new FakeLessonAudioStore();
        store.Rows.Add(new FakeLessonAudioStore.Row
        {
            Id = Guid.NewGuid(), ClassId = classId, Date = date, Language = "kn", Status = status,
            ClipId = status == LessonAudioStatus.Generating ? null : Guid.NewGuid(), UpdatedAt = updatedAt,
        });
        return store.GetDayAsync(classId, date, CancellationToken.None).GetAwaiter().GetResult().Single();
    }

    private static AttendanceRow Absent(EveningChild child) => new(child.Id, false, AttendanceSources.Manual, null, null, null);

    private static DateTimeOffset Ist(int hour, int minute) => SchoolClock.At(Today, new TimeOnly(hour, minute));

    private static async Task<RunJobResponse> RunAsync(HttpClient client, string job, RunJobRequest? request = null)
    {
        var response = await client.PostAsJsonAsync($"{Url}/{job}/run", request ?? new RunJobRequest(Guid.NewGuid()), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RunJobResponse>(Ct))!;
    }

    private static async Task<AdminJobs> JobsAsync(HttpClient client) => (await client.GetFromJsonAsync<AdminJobs>(Url, Ct))!;

    private void Approve()
    {
        _store.GetTemplatesAsync(ClassId, Wording, Ct).GetAwaiter().GetResult();
        _store.ApproveAsync(ClassId, Guid.NewGuid(), Wording.Version, TeacherId, Ct).GetAwaiter().GetResult();
    }

    private ApiFactory Create(bool scheduler = false, Action<IServiceCollection>? more = null, bool email = false) =>
        FakeApi.Create(
            services =>
            {
                services.AddSingleton<IEveningStore>(_store);
                services.AddSingleton<ILessonAudioStore>(_lessonAudio);
                services.AddSingleton<ITodaysMessageStore>(_todays);
                services.AddSingleton<IAttendanceStore>(_attendance);
                services.AddSingleton<IAttendanceSource>(new NotYetSource());
                services.AddSingleton<ICatchUpStore>(new FakeCatchUpStore(ClassId));
                services.AddSingleton<IJobRunStore>(_runs);
                services.AddSingleton<ISendAlertStore>(_alerts);
                services.AddSingleton<IAlertSender>(_email);
                services.AddSingleton(new BuiltInCurriculum(new CurriculumGraph(
                [
                    new Competency("M3.SUB.BORROW", "ವ್ಯವಕಲನ", "Subtraction", [], null, 5, 4, [], new TextbookPage("textbook", 2, 15)),
                ])));
                services.AddSingleton(Wording);
                services.AddSingleton<TimeProvider>(_clock);
                more?.Invoke(services);
                if (scheduler)
                {
                    // Says the jobs are on without starting the timer: the test runs them itself.
                    services.PostConfigure<EveningOptions>(o => o.SchedulerEnabled = true);
                    services.Remove(services.Single(d => d.ServiceType == typeof(Microsoft.Extensions.Hosting.IHostedService)
                        && d.ImplementationFactory?.Method.ReturnType == typeof(EveningSendWorker)));
                }
            },
            settings: email
                ? new Dictionary<string, string?>
                {
                    ["Alerts:To:0"] = "team@example.org",
                    ["Alerts:From"] = "alerts@example.org",
                    ["Alerts:Server"] = "test",
                    ["Alerts:Smtp:Host"] = "mail.example.org",
                }
                : null);

    private sealed class EveryoneAwaySource : IAttendanceSource
    {
        public Task<SourceResult> FetchAsync(
            Guid classId, DateOnly date, IReadOnlyList<RosterChild> roster, CancellationToken cancellationToken) =>
            Task.FromResult<SourceResult>(new SourceResult.Arrived(roster.Select(c => c.Id).ToHashSet(), Ist(9, 0)));
    }

    private sealed class NotYetSource : IAttendanceSource
    {
        public Task<SourceResult> FetchAsync(
            Guid classId, DateOnly date, IReadOnlyList<RosterChild> roster, CancellationToken cancellationToken) =>
            Task.FromResult<SourceResult>(new SourceResult.NotYet());
    }
}
