using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Auth;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Auth;

public sealed class AuthEndpointTests
{
    private const string Phone = "9000000000";
    private const string Pin = "2468";

    private static readonly DateTimeOffset Now = new(2026, 10, 21, 4, 0, 0, TimeSpan.Zero);
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly FakeAuthStore _store = new(Phone, Pin);
    private readonly MovableClock _clock = new() { Now = Now };

    [Fact]
    public async Task Right_pin_signs_in_and_returns_the_teacher()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var response = await SignInAsync(client, "+91 90000 00000", Pin);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await response.Content.ReadFromJsonAsync<MeResponse>(Ct);
        Assert.Equal(
            new MeResponse(_store.TeacherId, "Shobha", _store.ClassId, SetupComplete: false, PhoneLast4: "0000", Grade: 3, Medium: "kn", ClassTeacherName: "Shobha"),
            me);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.Contains("slate.session=", cookie);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_session_cookie_opens_the_teachers_own_class()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Phone, Pin);

        var me = await client.GetFromJsonAsync<MeResponse>("/api/me", Ct);

        Assert.Equal(_store.TeacherId, me!.TeacherId);
    }

    [Fact]
    public async Task Me_carries_the_class_and_the_last_4_digits_never_the_whole_phone()
    {
        // T-109: the Profile screen shows "•••• 0000" and "Grade 3 · Kannada medium".
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Phone, Pin);

        var body = await client.GetStringAsync("/api/me", Ct);
        var me = System.Text.Json.JsonSerializer.Deserialize<MeResponse>(body, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;

        Assert.Equal(Phone[^4..], me.PhoneLast4);
        Assert.Equal(3, me.Grade);
        Assert.Equal("kn", me.Medium);
        Assert.DoesNotContain(Phone, body);
        // T-135: the header says whose class it is: the main teacher, even for a co-teacher.
        Assert.Contains("\"classTeacherName\":\"Shobha\"", body);
    }

    [Fact]
    public async Task Sign_in_opens_every_class_she_belongs_to_and_me_lists_them()
    {
        // T-115: Monika is the main teacher of 3B and a co-teacher of 3A; the dropdown on Today picks between them.
        var other = Guid.NewGuid();
        _store.Classes = [Class(other, "3B", "Monika"), Class(_store.ClassId, "3A", "Shobha")];
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Phone, Pin);

        var me = await client.GetFromJsonAsync<MeResponse>("/api/me", Ct);

        Assert.Equal(other, me!.ClassId);
        Assert.Equal(["3B", "3A"], me.Classes!.Select(c => c.Name));
        Assert.Equal(["Monika", "Shobha"], me.Classes!.Select(c => c.ClassTeacherName));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(CurriculumUrl(other), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(CurriculumUrl(_store.ClassId), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(CurriculumUrl(Guid.NewGuid()), Ct)).StatusCode);
    }

    [Fact]
    public async Task A_session_follows_her_classes_on_the_next_request_and_is_renewed()
    {
        // T-150: a class she is given opens, and one she is taken off closes, at once and not only after /api/me (T-115).
        _store.Classes = [Class(_store.ClassId, "3A", "Shobha")];
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Phone, Pin);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(CurriculumUrl(_store.ClassId), Ct)).StatusCode);
        var added = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(CurriculumUrl(added), Ct)).StatusCode);

        _store.Classes = [Class(added, "3B", "Monika")];
        var removed = await client.GetAsync(CurriculumUrl(_store.ClassId), Ct);

        Assert.Equal(HttpStatusCode.NotFound, removed.StatusCode);
        Assert.Contains("slate.session=", Assert.Single(removed.Headers.GetValues("Set-Cookie")));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(CurriculumUrl(added), Ct)).StatusCode);
    }

    [Fact]
    public async Task Me_leaves_the_session_alone_while_her_classes_are_the_same()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Phone, Pin);

        var me = await client.GetAsync("/api/me", Ct);

        Assert.False(me.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Me_without_a_session_is_401()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var response = await client.GetAsync("/api/me", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Sign_out_ends_the_session()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Phone, Pin);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me", Ct)).StatusCode);
    }

    [Fact]
    public async Task Wrong_pin_and_unknown_phone_give_the_same_401()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var wrongPin = await SignInAsync(client, Phone, "1111");
        var unknownPhone = await SignInAsync(client, "9123456789", Pin);

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPin.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownPhone.StatusCode);
        Assert.Equal(await Title(wrongPin), await Title(unknownPhone));
        Assert.Equal(1, _store.FailedPinAttempts);
        Assert.False(wrongPin.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Fifth_wrong_pin_locks_for_15_minutes_even_for_the_right_pin()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        for (var i = 1; i < AuthEndpoints.MaxPinAttempts; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(client, Phone, "1111")).StatusCode);
        }

        var locking = await SignInAsync(client, Phone, "1111");
        var rightPinWhileLocked = await SignInAsync(client, Phone, Pin);

        Assert.Equal(HttpStatusCode.TooManyRequests, locking.StatusCode);
        var body = await locking.Content.ReadFromJsonAsync<PinLockedResponse>(Ct);
        Assert.Equal(Now + AuthEndpoints.PinLockout, body!.LockedUntil);
        Assert.Equal(HttpStatusCode.TooManyRequests, rightPinWhileLocked.StatusCode);
    }

    [Fact]
    public async Task After_the_lock_lapses_the_right_pin_works_and_clears_the_count()
    {
        _store.PinLockedUntil = Now.AddMinutes(-1);
        _store.FailedPinAttempts = 0;
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var response = await SignInAsync(client, Phone, Pin);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(_store.PinLockedUntil);
    }

    [Fact]
    public async Task Right_pin_resets_earlier_failures()
    {
        _store.FailedPinAttempts = 3;
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        await SignInAsync(client, Phone, Pin);

        Assert.Equal(0, _store.FailedPinAttempts);
    }

    [Fact]
    public async Task A_teacher_without_a_pin_cannot_sign_in()
    {
        _store.PinHash = null;
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(client, Phone, Pin)).StatusCode);
    }

    [Theory]
    [InlineData("12345", Pin)]
    [InlineData(Phone, "12")]
    [InlineData(Phone, "12ab")]
    [InlineData(Phone, "1234567")]
    public async Task Malformed_phone_or_pin_is_400_and_not_a_failed_attempt(string phone, string pin)
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        Assert.Equal(HttpStatusCode.BadRequest, (await SignInAsync(client, phone, pin)).StatusCode);
        Assert.Equal(0, _store.FailedPinAttempts);
    }

    [Fact]
    public async Task Welcome_completes_setup_once_and_a_replay_keeps_the_first_time()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Phone, Pin);
        var request = new WelcomeRequest(Guid.NewGuid());

        var first = await client.PostAsJsonAsync("/api/me/welcome", request, Ct);
        var consentAt = _store.ConsentAt;
        _clock.Now = Now.AddHours(1);
        var replay = await client.PostAsJsonAsync("/api/me/welcome", request, Ct);

        Assert.True((await first.Content.ReadFromJsonAsync<MeResponse>(Ct))!.SetupComplete);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(Now, consentAt);
        Assert.Equal(Now, _store.ConsentAt);
    }

    [Fact]
    public async Task Welcome_needs_a_session_and_a_client_request_id()
    {
        await using var factory = Create();
        using var anonymous = factory.CreateHttpsClient();
        using var teacher = factory.CreateHttpsClient();
        await SignInAsync(teacher, Phone, Pin);

        var noSession = await anonymous.PostAsJsonAsync("/api/me/welcome", new WelcomeRequest(Guid.NewGuid()), Ct);
        var noRequestId = await teacher.PostAsJsonAsync("/api/me/welcome", new WelcomeRequest(Guid.Empty), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, noSession.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noRequestId.StatusCode);
        Assert.Null(_store.ConsentAt);
    }

    [Fact]
    public async Task A_teacher_whose_phone_is_listed_is_an_admin_and_opens_the_admin_routes_D131()
    {
        await using var factory = Create(adminPhones: "+91 90000 00000");
        using var client = factory.CreateHttpsClient();

        var signedIn = await (await SignInAsync(client, Phone, Pin)).Content.ReadFromJsonAsync<MeResponse>(Ct);
        var me = await client.GetFromJsonAsync<MeResponse>("/api/me", Ct);
        var admin = await client.GetAsync("/api/admin/lesson-links", Ct);

        Assert.True(signedIn!.IsAdmin);
        Assert.True(me!.IsAdmin);
        Assert.Equal(HttpStatusCode.OK, admin.StatusCode);
    }

    [Fact]
    public async Task A_teacher_whose_phone_is_not_listed_is_not_an_admin_and_gets_404_D131()
    {
        await using var factory = Create(adminPhones: "9123456789");
        using var client = factory.CreateHttpsClient();

        var signedIn = await (await SignInAsync(client, Phone, Pin)).Content.ReadFromJsonAsync<MeResponse>(Ct);
        var me = await client.GetFromJsonAsync<MeResponse>("/api/me", Ct);
        var admin = await client.GetAsync("/api/admin/lesson-links", Ct);

        Assert.False(signedIn!.IsAdmin);
        Assert.False(me!.IsAdmin);
        Assert.Equal(HttpStatusCode.NotFound, admin.StatusCode);
    }

    [Fact]
    public async Task Signing_out_closes_the_admin_routes_D131()
    {
        await using var factory = Create(adminPhones: Phone);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Phone, Pin);

        await client.PostAsync("/api/auth/logout", null, Ct);
        var admin = await client.GetAsync("/api/admin/lesson-links", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, admin.StatusCode);
    }

    [Fact]
    public async Task A_session_ends_when_her_session_version_is_raised_and_signing_in_again_works_D132()
    {
        await using var factory = Create(adminPhones: Phone);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Phone, Pin);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/me", Ct)).StatusCode);

        _store.SessionVersion++;

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/lesson-links", Ct)).StatusCode);

        await SignInAsync(client, Phone, Pin);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/me", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_session_of_a_teacher_who_no_longer_exists_ends_on_every_route_D132()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Phone, Pin);

        _store.Exists = false;

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(CurriculumUrl(_store.ClassId), Ct)).StatusCode);
    }

    [Fact]
    public async Task Wrong_pins_lock_an_unknown_phone_like_a_known_one_so_the_lock_tells_nothing()
    {
        // T-175: only a real number used to lock, so five tries said whether a phone has an account.
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        async Task<List<string>> TriesAsync(string phone)
        {
            var answers = new List<string>();
            for (var i = 0; i < AuthEndpoints.MaxPinAttempts + 1; i++)
            {
                var response = await SignInAsync(client, phone, "9999");
                answers.Add($"{(int)response.StatusCode} {(await response.Content.ReadAsStringAsync(Ct))}");
            }

            return answers;
        }

        var known = await TriesAsync(Phone);
        var unknown = await TriesAsync("9111111111");

        Assert.StartsWith("429", known[^1]);
        Assert.Equal(known, unknown);

        // Both open again at the same time, with a fresh set of tries.
        _clock.Now = Now + AuthEndpoints.PinLockout;
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(client, "9111111111", "9999")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(client, Phone, "9999")).StatusCode);
    }

    [Fact]
    public async Task She_changes_her_own_pin_and_only_this_phone_stays_signed_in()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        using var other = factory.CreateHttpsClient();
        await SignInAsync(client, Phone, Pin);
        await SignInAsync(other, Phone, Pin);
        var request = new ChangePinRequest(Guid.NewGuid(), Pin, "135790");

        var changed = await client.PostAsJsonAsync("/api/me/pin", request, Ct);
        var replay = await client.PostAsJsonAsync("/api/me/pin", request, Ct);

        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        // The replay's current PIN is the old one by now: it must not count as a wrong try.
        Assert.Equal((HttpStatusCode.NoContent, 0, 1), (replay.StatusCode, _store.FailedPinAttempts, _store.SessionVersion));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/me", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await other.GetAsync("/api/me", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(other, Phone, Pin)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(other, Phone, "135790")).StatusCode);
        Assert.DoesNotContain("135790", request.ToString());
    }

    [Theory]
    [InlineData("9999", "135790", "currentPin", 1)]
    [InlineData(null, "135790", "currentPin", 1)]
    [InlineData(Pin, "12", "newPin", 0)]
    [InlineData(Pin, Pin, "newPin", 0)]
    public async Task A_wrong_current_pin_or_a_bad_new_one_changes_nothing(string? current, string next, string field, int failures)
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Phone, Pin);

        var response = await client.PostAsJsonAsync("/api/me/pin", new ChangePinRequest(Guid.NewGuid(), current, next), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(field, await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal((failures, 0), (_store.FailedPinAttempts, _store.SessionVersion));
    }

    [Fact]
    public async Task Wrong_current_pins_lock_the_change_and_sign_in_alike()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Phone, Pin);

        HttpResponseMessage response = null!;
        for (var i = 0; i < AuthEndpoints.MaxPinAttempts; i++)
        {
            response = await client.PostAsJsonAsync("/api/me/pin", new ChangePinRequest(Guid.NewGuid(), "9999", "135790"), Ct);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal(Now + AuthEndpoints.PinLockout, (await response.Content.ReadFromJsonAsync<PinLockedResponse>(Ct))!.LockedUntil);
        Assert.Equal(HttpStatusCode.TooManyRequests,
            (await client.PostAsJsonAsync("/api/me/pin", new ChangePinRequest(Guid.NewGuid(), Pin, "135790"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await SignInAsync(client, Phone, Pin)).StatusCode);
    }

    [Fact]
    public async Task A_shared_demo_login_keeps_its_pin()
    {
        // D-135: the demo PIN is public, so one visitor could shut everyone else out.
        var seed = await SlateAi.Api.Data.Seed.DemoSeedFile.LoadAsync(new SlateAi.Api.Data.DatabaseOptions().SeedFile, Ct);
        _store.Classes = [Class(Guid.NewGuid(), "3B", "Monika"), Class(seed.Class.Id, "3A", "Shobha")];
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Phone, Pin);

        var response = await client.PostAsJsonAsync("/api/me/pin", new ChangePinRequest(Guid.NewGuid(), Pin, "135790"), Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("demo", (await response.Content.ReadFromJsonAsync<ChangePinRefused>(Ct))!.Reason);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, Phone, Pin)).StatusCode);
    }

    [Fact]
    public async Task Changing_a_pin_needs_a_session()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var response = await client.PostAsJsonAsync("/api/me/pin", new ChangePinRequest(Guid.NewGuid(), Pin, "135790"), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private ApiFactory Create(string? adminPhones = null) =>
        FakeApi.Create(
            services =>
            {
                services.AddSingleton<IAuthStore>(_store);
                services.AddSingleton<IOwnPinStore>(_store);
                services.AddSingleton<TimeProvider>(_clock);
                // The real check (D-131): her phone against Admin:Phones.
                services.AddScoped<IAdminAccess, AdminAccess>();
            },
            settings: new Dictionary<string, string?> { ["Admin:Phones:0"] = adminPhones });

    private static string CurriculumUrl(Guid classId) => $"/api/classes/{classId}/curriculum";

    private static MeClass Class(Guid id, string name, string mainTeacher) => new(id, name, 3, "kn", mainTeacher);

    private static Task<HttpResponseMessage> SignInAsync(HttpClient client, string phone, string pin) =>
        client.PostAsJsonAsync("/api/auth/pin", new PinLoginRequest(phone, pin), Ct);

    private static async Task<string?> Title(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ProblemTitle>(Ct))?.Title;

    private sealed record ProblemTitle(string? Title);

    /// <summary>One teacher, held in memory.</summary>
    private sealed class FakeAuthStore : IAuthStore, IOwnPinStore
    {
        private readonly HashSet<Guid> _applied = [];

        private readonly string _phone;

        public FakeAuthStore(string phone, string pin)
        {
            _phone = phone;
            PinHash = new PasswordHasher<Teacher>().HashPassword(null!, pin);
        }

        public Guid TeacherId { get; } = Guid.NewGuid();
        public Guid ClassId { get; } = Guid.NewGuid();
        public string? PinHash { get; set; }
        public int FailedPinAttempts { get; set; }
        public DateTimeOffset? PinLockedUntil { get; set; }
        public DateTimeOffset? ConsentAt { get; private set; }
        public int SessionVersion { get; set; }

        /// <summary>False: she was deleted after she signed in.</summary>
        public bool Exists { get; set; } = true;

        /// <summary>Her classes (T-115), default first; null: the one class <see cref="ClassId"/>, as before T-115.</summary>
        public IReadOnlyList<MeClass>? Classes { get; set; }

        public Task<TeacherLogin?> FindByPhoneAsync(string phone, CancellationToken cancellationToken) =>
            Task.FromResult(phone == _phone
                ? new TeacherLogin(TeacherId, PinHash, FailedPinAttempts, PinLockedUntil, SessionVersion)
                : null);

        public Task<TeacherLogin?> FindAsync(Guid teacherId, CancellationToken cancellationToken) => FindByPhoneAsync(_phone, cancellationToken);

        public Task<bool> AppliedAsync(Guid clientRequestId, CancellationToken cancellationToken) =>
            Task.FromResult(_applied.Contains(clientRequestId));

        public Task<int?> ChangeAsync(
            Guid clientRequestId, Guid teacherId, string pinHash, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (_applied.Add(clientRequestId))
            {
                (PinHash, FailedPinAttempts, PinLockedUntil) = (pinHash, 0, null);
                SessionVersion++;
            }

            return Task.FromResult<int?>(SessionVersion);
        }

        public Task<string?> GetPhoneAsync(Guid teacherId, CancellationToken cancellationToken) =>
            Task.FromResult(teacherId == TeacherId ? _phone : null);

        public Task<TeacherSession?> GetSessionAsync(Guid teacherId, CancellationToken cancellationToken) =>
            Task.FromResult(Exists && teacherId == TeacherId
                ? new TeacherSession(SessionVersion, Classes is { } classes ? [.. classes.Select(c => c.Id)] : [ClassId])
                : null);

        public Task SetPinFailuresAsync(
            Guid teacherId, int failedAttempts, DateTimeOffset? lockedUntil, CancellationToken cancellationToken)
        {
            FailedPinAttempts = failedAttempts;
            PinLockedUntil = lockedUntil;
            return Task.CompletedTask;
        }

        public Task<MeResponse?> GetMeAsync(Guid teacherId, CancellationToken cancellationToken) =>
            Task.FromResult(teacherId == TeacherId
                ? new MeResponse(
                    TeacherId, "Shobha", Classes is { } classes ? classes.FirstOrDefault()?.Id : ClassId, ConsentAt is not null,
                    PhoneLast4: PhoneMask.Last4(_phone), Grade: 3, Medium: "kn", ClassTeacherName: "Shobha", Classes: Classes)
                : null);

        public Task<MeResponse?> MarkWelcomedAsync(Guid teacherId, DateTimeOffset at, CancellationToken cancellationToken)
        {
            ConsentAt ??= at;
            return GetMeAsync(teacherId, cancellationToken);
        }
    }
}
