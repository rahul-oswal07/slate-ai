using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Data.Seed;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Tests.Features.Attendance;
using SlateAi.Api.Features.Auth;
using SlateAi.Api.Features.Demo;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Demo;

/// <summary>The demo shell's login, Reset, parent phone and "Under the hood" endpoints (T-18), over fakes.</summary>
public sealed class DemoShellEndpointTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly DemoSeedFile Seed = DemoSeedFile.LoadAsync("data/seed/demo-class.json", Ct).GetAwaiter().GetResult();
    private static readonly Guid ClassId = Seed.Class.Id;
    private static readonly Guid TeacherId = Seed.Teacher.Id;
    private static readonly Guid Manjunath = Seed.Children.Single(c => c.RollNo == DemoStory.ManjunathRollNo).Id;
    private static readonly Guid Rohan = Seed.Children.Single(c => c.RollNo == 24).Id;

    // Fri 23 Oct 2026, 10:00 IST.
    private static readonly DateTimeOffset Now = SchoolClock.At(new DateOnly(2026, 10, 23), new TimeOnly(10, 0));

    private readonly FakeDemoStore _store = new();
    private readonly FakeAuthStore _auth = new();

    [Fact]
    public async Task Login_signs_in_the_demo_teacher_without_a_pin()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var response = await client.PostAsync("/api/demo/login", null, Ct);
        var me = await client.GetFromJsonAsync<MeResponse>("/api/me", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("slate.session=", Assert.Single(response.Headers.GetValues("Set-Cookie")));
        Assert.Equal(TeacherId, me!.TeacherId);
        Assert.Equal(ClassId, me.ClassId);
    }

    [Fact]
    public async Task A_demo_session_never_opens_the_admin_pages_even_with_her_phone_listed_D131()
    {
        // The demo's sign-in needs no PIN, so its session isn't marked as a PIN one and the admin check refuses it.
        await using var factory = Create(adminPhones: ["9000000000"]);
        using var client = factory.CreateHttpsClient();

        await client.PostAsync("/api/demo/login", null, Ct);
        var me = await client.GetFromJsonAsync<MeResponse>("/api/me", Ct);
        var admin = await client.GetAsync("/api/admin/lesson-links", Ct);

        Assert.Equal(TeacherId, me!.TeacherId);
        Assert.False(me.IsAdmin);
        Assert.Equal(HttpStatusCode.NotFound, admin.StatusCode);
    }

    [Fact]
    public async Task Me_gives_the_demo_teacher_the_demo_flags()
    {
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);

        var me = await client.GetFromJsonAsync<MeResponse>("/api/me", Ct);

        Assert.Equal(new DemoFlags(SampleVoiceNote: false), me!.Demo);
    }

    [Fact]
    public async Task Me_says_whether_the_admin_switch_lets_her_act_as_a_past_day()
    {
        // T-134: the web shows the school-day bar only when this is on.
        await using var factory = Create(schoolDate: true);
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);

        var me = await client.GetFromJsonAsync<MeResponse>("/api/me", Ct);

        Assert.Equal(new DemoFlags(SampleVoiceNote: false, SchoolDate: true), me!.Demo);
    }

    [Fact]
    public async Task Me_has_no_demo_flags_when_the_demo_is_off()
    {
        await using var factory = Create(enabled: false);
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);

        var me = await client.GetFromJsonAsync<MeResponse>("/api/me", Ct);

        Assert.Null(me!.Demo);
    }

    [Fact]
    public async Task Voice_note_is_404_until_the_sample_clip_is_there()
    {
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);

        var response = await client.GetAsync("/api/demo/voice-note", Ct);
        var me = await client.GetFromJsonAsync<MeResponse>("/api/me", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.False(me!.Demo!.SampleVoiceNote);
    }

    [Fact]
    public async Task Voice_note_serves_the_sample_clip_to_the_demo_teacher_only()
    {
        var file = Path.Combine(AppContext.BaseDirectory, $"demo-voice-{Guid.NewGuid():N}.webm");
        await File.WriteAllBytesAsync(file, [0x1a, 0x45, 0xdf, 0xa3], Ct);
        try
        {
            await using var factory = Create(voiceNoteFile: Path.GetFileName(file));
            using var client = factory.CreateTeacherClient(ClassId, TeacherId);
            using var other = factory.CreateTeacherClient(Guid.NewGuid());

            var response = await client.GetAsync("/api/demo/voice-note", Ct);
            var notDemo = await other.GetAsync("/api/demo/voice-note", Ct);
            var me = await client.GetFromJsonAsync<MeResponse>("/api/me", Ct);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("audio/webm", response.Content.Headers.ContentType!.MediaType);
            Assert.Equal([0x1a, 0x45, 0xdf, 0xa3], await response.Content.ReadAsByteArrayAsync(Ct));
            Assert.Equal(HttpStatusCode.NotFound, notDemo.StatusCode);
            Assert.True(me!.Demo!.SampleVoiceNote);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Login_is_404_when_the_demo_teacher_is_not_seeded()
    {
        _auth.Seeded = false;
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var response = await client.PostAsync("/api/demo/login", null, Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Theory]
    [InlineData("POST", "/api/demo/login")]
    [InlineData("POST", "/api/demo/reset")]
    [InlineData("POST", "/api/demo/reset-today")]
    [InlineData("GET", "/api/demo")]
    [InlineData("GET", "/api/demo/ai-calls")]
    public async Task Nothing_is_mapped_unless_demo_is_enabled(string method, string url)
    {
        await using var factory = Create(enabled: false);
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);

        var response = await client.SendAsync(
            new HttpRequestMessage(new HttpMethod(method), url) { Content = JsonContent.Create(new DemoResetRequest(Guid.NewGuid())) },
            Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Info_puts_manjunaths_kannada_family_on_the_parent_phone_and_gives_the_last_reset()
    {
        _store.LastReset = Now.AddMinutes(-3);
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);

        var info = await client.GetFromJsonAsync<DemoInfoResponse>("/api/demo", Ct);

        Assert.Equal(new DemoInfoResponse(ClassId, Manjunath, Now.AddMinutes(-3), "Manjunath", "kn"), info);
    }

    [Fact]
    public async Task Reset_today_clears_only_the_school_day_of_the_demo_class()
    {
        // T-143: Settings' "Reset today"; the store deletes the day's rows (Db-tested), the endpoint picks class and day.
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);
        var requestId = Guid.NewGuid();

        var response = await client.PostAsJsonAsync("/api/demo/reset-today", new DemoResetDayRequest(requestId), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var today = SchoolClock.Today(new FixedClock(Now));
        Assert.Equal(new DemoResetDayResponse(today), await response.Content.ReadFromJsonAsync<DemoResetDayResponse>(Ct));
        Assert.Equal((ClassId, today, requestId), Assert.Single(_store.DayResets));
        Assert.Empty(_store.Resets);
        // A school day: the register goes back as SATS sent it that morning, for every child, stamped at its arrival.
        var register = _store.LastDayRegister!;
        Assert.Equal(Seed.Children.Count, register.ChildIds.Count);
        Assert.Equal(today, SchoolClock.DateOf(register.ReceivedAt));
    }

    [Fact]
    public async Task Me_gives_the_demo_flags_to_the_demo_class_only()
    {
        // T-115: Monika's default is her own 3B; the flags travel with the demo class in her list, not with her.
        var other = Guid.NewGuid();
        _auth.Classes = [new MeClass(other, "3B", 3, "kn", "Monika"), new MeClass(ClassId, "3A", 3, "kn", "Shobha")];
        await using var factory = Create(schoolDate: true);
        using var client = factory.CreateTeacherClient([other, ClassId], TeacherId);

        var me = await client.GetFromJsonAsync<MeResponse>("/api/me", Ct);

        Assert.Equal(other, me!.ClassId);
        Assert.Null(me.Demo);
        Assert.Null(me.Classes![0].Demo);
        Assert.Equal(new DemoFlags(SampleVoiceNote: false, SchoolDate: true), me.Classes[1].Demo);
    }

    [Fact]
    public async Task A_teacher_whose_default_is_another_class_still_runs_the_demo()
    {
        // T-115: she picked the demo class on Today; her session lists it beside her own.
        _store.Families[(ClassId, Manjunath)] = [];
        await using var factory = Create();
        using var client = factory.CreateTeacherClient([Guid.NewGuid(), ClassId], TeacherId);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/demo", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/demo/family/{Manjunath}", Ct)).StatusCode);
        Assert.Equal(
            HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/api/demo/reset-today", new DemoResetDayRequest(Guid.NewGuid()), Ct)).StatusCode);
    }

    [Fact]
    public async Task Reset_today_is_not_found_for_another_class()
    {
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(Guid.NewGuid(), TeacherId);

        var response = await client.PostAsJsonAsync("/api/demo/reset-today", new DemoResetDayRequest(Guid.NewGuid()), Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(_store.DayResets);
    }

    [Fact]
    public async Task Reset_writes_the_story_days_without_a_pre_made_catch_up_when_there_is_none()
    {
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);
        var requestId = Guid.NewGuid();

        var response = await client.PostAsJsonAsync("/api/demo/reset", new DemoResetRequest(requestId), Ct);
        var body = await response.Content.ReadFromJsonAsync<DemoResetResponse>(Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new DemoResetResponse(Now, PreMade: false), body);
        var reset = Assert.Single(_store.Resets);
        Assert.Equal(requestId, reset.ClientRequestId);
        Assert.Equal(new DateOnly(2026, 10, 19), reset.WeekOf);
        Assert.Equal(5, reset.Days.Count);
        Assert.NotEmpty(reset.StarDays!);
        Assert.Equal(36, reset.Seed.Children.Count);
        Assert.Null(reset.Snapshot);
        Assert.Null(reset.SnapshotChildId);
    }

    [Fact]
    public async Task Reset_writes_todays_register_with_only_manjunath_away()
    {
        // T-93, R6: the store stamps today's register at the feed's usual time (RegisterArrivesAt = 9:00), whatever the clock says.
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);

        await client.PostAsJsonAsync("/api/demo/reset", new DemoResetRequest(Guid.NewGuid()), Ct);

        var reset = Assert.Single(_store.Resets);
        Assert.Equal(new DateOnly(2026, 10, 23), reset.Today!.Date);
        Assert.Equal([Manjunath], reset.Today.AbsentChildIds);
        Assert.Equal(new TimeOnly(9, 0), reset.RegisterArrivesAt);
        Assert.DoesNotContain(reset.Days, d => d.Date == reset.Today.Date);
    }

    [Theory]
    [InlineData("kn", 2)] // Wed–Thu this week
    public async Task Reset_gives_the_pre_made_catch_up_to_the_story_child_of_its_language(string language, int missed)
    {
        var rollNo = DemoStory.ManjunathRollNo;
        var file = Path.Combine(AppContext.BaseDirectory, $"demo-snapshot-{language}-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(file, $$"""
            { "targetCompetencyIds": ["M3.ADD.CARRY"], "targetKey": "M3.ADD.CARRY", "language": "{{language}}",
              "keyWordsKn": [], "activity": "{}", "checkItem": "{}", "missedCompetencyIds": ["M3.ADD.CARRY"],
              "compressionRationale": "{}", "clips": [] }
            """, Ct);
        try
        {
            await using var factory = Create(snapshotFile: Path.GetFileName(file));
            using var client = factory.CreateTeacherClient(ClassId, TeacherId);

            var body = await (await client.PostAsJsonAsync("/api/demo/reset", new DemoResetRequest(Guid.NewGuid()), Ct))
                .Content.ReadFromJsonAsync<DemoResetResponse>(Ct);

            Assert.True(body!.PreMade);
            var reset = Assert.Single(_store.Resets);
            Assert.Equal(Seed.Children.Single(c => c.RollNo == rollNo).Id, reset.SnapshotChildId);
            Assert.Equal(missed, reset.SnapshotMissed.Count);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Reset_is_only_for_the_demo_teacher()
    {
        await using var factory = Create();
        using var other = factory.CreateTeacherClient(Guid.NewGuid());
        using var anonymous = factory.CreateHttpsClient();

        var notDemo = await other.PostAsJsonAsync("/api/demo/reset", new DemoResetRequest(Guid.NewGuid()), Ct);
        var signedOut = await anonymous.PostAsJsonAsync("/api/demo/reset", new DemoResetRequest(Guid.NewGuid()), Ct);

        Assert.Equal(HttpStatusCode.NotFound, notDemo.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, signedOut.StatusCode);
        Assert.Empty(_store.Resets);
    }

    [Fact]
    public async Task Family_lists_the_links_sent_to_a_child_of_her_class()
    {
        var sent = new FamilyMessage(FamilyMessage.Evening, new DateOnly(2026, 10, 22), Now, "token-1");
        _store.Families[(ClassId, Rohan)] = [sent];
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);
        using var other = factory.CreateTeacherClient(Guid.NewGuid());

        var messages = await client.GetFromJsonAsync<List<FamilyMessage>>($"/api/demo/family/{Rohan}", Ct);
        var notHers = await other.GetAsync($"/api/demo/family/{Rohan}", Ct);

        Assert.Equal([sent], messages);
        Assert.Equal(HttpStatusCode.NotFound, notHers.StatusCode);
    }

    [Fact]
    public async Task Ai_calls_pass_since_and_the_panel_limit()
    {
        var call = new AiCallRow(Guid.NewGuid(), Now, "a3-script", "claude-opus-5-5", 2, 900, 400, 0, 5200, "ready", null);
        _store.AiCalls.Add(call);
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);
        var since = Now.AddMinutes(-5);

        var calls = await client.GetFromJsonAsync<List<AiCallRow>>(
            $"/api/demo/ai-calls?since={Uri.EscapeDataString(since.ToString("O"))}", Ct);

        Assert.Equal(call.Id, Assert.Single(calls!).Id);
        Assert.Empty(calls![0].Children!);
        Assert.Equal((since, DemoEndpoints.AiCallLimit), _store.LastAiCallQuery);
    }

    [Fact]
    public async Task Ai_calls_name_the_demo_children_they_were_about_and_only_count_anyone_else()
    {
        // T-73: the AI log holds IDs only; names come from the demo roster, and another class's child is never named.
        var manjunath = Seed.Children.Single(c => c.RollNo == DemoStory.ManjunathRollNo).Id;
        _store.AiCalls.Add(new AiCallRow(Guid.NewGuid(), Now, "a2-compression", "claude-opus-5-5", 3, 900, 400, 0, 5200, "valid", null,
            ChildIds: [Rohan, manjunath, Guid.NewGuid()]));
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);

        var call = Assert.Single((await client.GetFromJsonAsync<List<AiCallRow>>("/api/demo/ai-calls", Ct))!);

        Assert.Equal(["Rohan", "Manjunath"], call.Children);
        Assert.Equal(1, call.OtherChildren);
        Assert.Null(call.ChildIds);
    }

    [Fact]
    public async Task Snapshot_export_is_development_only()
    {
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);

        var response = await client.GetAsync($"/api/demo/snapshot/{Guid.NewGuid()}", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.False(_store.Exported);
    }

    [Fact]
    public async Task Reset_skips_a_pre_made_catch_up_in_a_language_no_story_child_speaks()
    {
        var file = Path.Combine(AppContext.BaseDirectory, $"demo-snapshot-hi-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(file, """
            { "targetCompetencyIds": ["M3.ADD.CARRY"], "targetKey": "M3.ADD.CARRY", "language": "hi",
              "keyWordsKn": [], "activity": "{}", "checkItem": "{}", "missedCompetencyIds": ["M3.ADD.CARRY"],
              "compressionRationale": "{}", "clips": [] }
            """, Ct);
        try
        {
            await using var factory = Create(snapshotFile: Path.GetFileName(file));
            using var client = factory.CreateTeacherClient(ClassId, TeacherId);

            var body = await (await client.PostAsJsonAsync("/api/demo/reset", new DemoResetRequest(Guid.NewGuid()), Ct))
                .Content.ReadFromJsonAsync<DemoResetResponse>(Ct);

            Assert.False(body!.PreMade);
            Assert.Null(Assert.Single(_store.Resets).SnapshotChildId);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Child_gives_a_demo_childs_name_and_saved_language()
    {
        _store.Children[(ClassId, Rohan)] = new DemoChildResponse(Rohan, "Rohan", "te");
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);

        var child = await client.GetFromJsonAsync<DemoChildResponse>($"/api/demo/children/{Rohan}", Ct);

        Assert.Equal(new DemoChildResponse(Rohan, "Rohan", "te"), child);
    }

    [Fact]
    public async Task Child_is_404_for_a_child_outside_the_demo_class()
    {
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);

        var response = await client.GetAsync($"/api/demo/children/{Guid.NewGuid()}", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Child_is_404_for_a_teacher_of_another_class()
    {
        var other = Guid.NewGuid();
        _store.Children[(other, Rohan)] = new DemoChildResponse(Rohan, "Rohan", "te");
        _store.Children[(ClassId, Rohan)] = new DemoChildResponse(Rohan, "Rohan", "te");
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(other);

        var response = await client.GetAsync($"/api/demo/children/{Rohan}", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private ApiFactory Create(
        bool enabled = true,
        string snapshotFile = "no-such-snapshot.json",
        string voiceNoteFile = "no-such-voice-note.webm",
        bool schoolDate = false,
        string[]? adminPhones = null) =>
        FakeApi.Create(
            services =>
            {
                if (adminPhones is not null)
                {
                    services.AddScoped<IAdminAccess, AdminAccess>();
                }

                services.AddSingleton<ISchoolDateSwitchStore>(new FakeSchoolDateSwitchStore(schoolDate));
                services.AddSingleton<IDemoStore>(_store);
                services.AddSingleton<IAuthStore>(_auth);
                // Reset today writes the class's simulated register back (T-143).
                services.AddSingleton<IAttendanceStore>(new FakeAttendanceStore(ClassId, Seed.Children.Select(c => c.Id).ToList()));
                services.AddSingleton<TimeProvider>(new FixedClock(Now));
            },
            settings: new Dictionary<string, string?>
            {
                ["Demo:Enabled"] = enabled.ToString(),
                ["Demo:SnapshotFile"] = snapshotFile,
                ["Demo:VoiceNoteFile"] = voiceNoteFile,
                ["Admin:Phones:0"] = adminPhones?.FirstOrDefault(),
            });

    private sealed class FakeDemoStore : IDemoStore
    {
        public List<DemoReset> Resets { get; } = [];
        public List<(Guid ClassId, DateOnly Date, Guid RequestId)> DayResets { get; } = [];
        public DemoDayRegister? LastDayRegister { get; private set; }

        public Task<DemoResetResult> ResetDayAsync(
            Guid classId, DateOnly date, DemoDayRegister? register, Guid clientRequestId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            DayResets.Add((classId, date, clientRequestId));
            LastDayRegister = register;
            return Task.FromResult(DemoResetResult.Reset);
        }
        public Dictionary<(Guid ClassId, Guid ChildId), IReadOnlyList<FamilyMessage>> Families { get; } = [];
        public List<AiCallRow> AiCalls { get; } = [];
        public (DateTimeOffset? Since, int Limit)? LastAiCallQuery { get; private set; }
        public bool Exported { get; private set; }
        public DateTimeOffset? LastReset { get; set; }

        public Task<DateTimeOffset?> GetLastResetAsync(CancellationToken cancellationToken) => Task.FromResult(LastReset);

        public Task<DemoResetResult> ResetAsync(DemoReset reset, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Resets.Add(reset);
            return Task.FromResult(DemoResetResult.Reset);
        }

        public Task<IReadOnlyList<FamilyMessage>?> GetFamilyAsync(Guid classId, Guid childId, CancellationToken cancellationToken) =>
            Task.FromResult(Families.GetValueOrDefault((classId, childId)));

        public Dictionary<(Guid ClassId, Guid ChildId), DemoChildResponse> Children { get; } = [];

        public Task<DemoChildResponse?> GetChildAsync(Guid classId, Guid childId, CancellationToken cancellationToken) =>
            Task.FromResult(Children.GetValueOrDefault((classId, childId)));

        public Task<IReadOnlyList<AiCallRow>> GetAiCallsAsync(DateTimeOffset? since, int limit, CancellationToken cancellationToken)
        {
            LastAiCallQuery = (since, limit);
            return Task.FromResult<IReadOnlyList<AiCallRow>>(AiCalls);
        }

        public Task<DemoSnapshot?> ExportAsync(Guid classId, Guid packageId, CancellationToken cancellationToken)
        {
            Exported = true;
            return Task.FromResult<DemoSnapshot?>(null);
        }
    }

    private sealed class FakeAuthStore : IAuthStore
    {
        public bool Seeded { get; set; } = true;

        /// <summary>Her classes (T-115), default first; null: only the demo class, as before T-115.</summary>
        public IReadOnlyList<MeClass>? Classes { get; set; }

        public Task<TeacherLogin?> FindByPhoneAsync(string phone, CancellationToken cancellationToken) =>
            Task.FromResult<TeacherLogin?>(null);

        /// <summary>The demo teacher's seeded phone.</summary>
        public Task<string?> GetPhoneAsync(Guid teacherId, CancellationToken cancellationToken) =>
            Task.FromResult(Seeded && teacherId == TeacherId ? "9000000000" : null);

        /// <summary>Not 0, so a demo session without the current version would fail (D-132).</summary>
        public Task<TeacherSession?> GetSessionAsync(Guid teacherId, CancellationToken cancellationToken) =>
            Task.FromResult(Seeded && teacherId == TeacherId
                ? new TeacherSession(3, Classes is { } classes ? [.. classes.Select(c => c.Id)] : [ClassId])
                : null);

        public Task SetPinFailuresAsync(
            Guid teacherId, int failedAttempts, DateTimeOffset? lockedUntil, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<MeResponse?> GetMeAsync(Guid teacherId, CancellationToken cancellationToken) =>
            Task.FromResult(Seeded && teacherId == TeacherId
                ? new MeResponse(TeacherId, "Shobha", Classes?.FirstOrDefault()?.Id ?? ClassId, true, Classes: Classes)
                : null);

        public Task<MeResponse?> MarkWelcomedAsync(Guid teacherId, DateTimeOffset at, CancellationToken cancellationToken) =>
            GetMeAsync(teacherId, cancellationToken);
    }
}
