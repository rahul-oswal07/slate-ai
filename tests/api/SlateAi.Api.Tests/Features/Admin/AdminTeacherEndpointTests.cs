using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Admin;
using SlateAi.Api.Features.Auth;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Admin;

/// <summary>
/// The admin teachers page (T-133): each teacher's voice consent and greeting, and Clear consent, which deletes her
/// greeting (D-44) and sends her back to the first-run Welcome to record it again.
/// </summary>
public sealed class AdminTeacherEndpointTests
{
    private const string Url = "/api/admin/teachers";
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly Guid Shobha = Guid.NewGuid();
    private static readonly Guid Monika = Guid.NewGuid();
    private static readonly DateTimeOffset ConsentAt = new(2026, 11, 15, 4, 30, 0, TimeSpan.Zero);

    private readonly FakeAdminTeacherStore _store = new();

    public AdminTeacherEndpointTests()
    {
        _store.Rows.AddRange(
        [
            new AdminTeacherRow(Monika, "Monika", "Shobha", 3, null, null),
            new AdminTeacherRow(Shobha, "Shobha", "Shobha", 3, ConsentAt, 9.6),
        ]);
    }

    [Fact]
    public async Task Lists_each_teacher_with_her_class_consent_and_greeting()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var response = await client.GetAsync(Url, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(
            [
                new AdminTeacher(Monika, "Monika", "Shobha · Grade 3", null, null),
                new AdminTeacher(Shobha, "Shobha", "Shobha · Grade 3", ConsentAt, 9.6),
            ],
            (await response.Content.ReadFromJsonAsync<List<AdminTeacher>>(Ct))!);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Development")]
    public async Task Opens_for_an_admin_in_every_environment_and_is_not_indexed_D131(string environment)
    {
        await using var factory = Create(environment);
        using var client = factory.CreateAdminClient();

        var response = await client.GetAsync(Url, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("noindex", Assert.Single(response.Headers.GetValues("X-Robots-Tag")));
    }

    [Fact]
    public async Task A_teacher_without_a_class_has_no_class_label()
    {
        _store.Rows.Add(new AdminTeacherRow(Guid.NewGuid(), "Asha", null, null, null, null));
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var teachers = (await client.GetFromJsonAsync<List<AdminTeacher>>(Url, Ct))!;

        Assert.Null(teachers.Single(t => t.Name == "Asha").ClassLabel);
    }

    [Fact]
    public async Task Clearing_consent_returns_her_without_consent_or_greeting()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var response = await client.PostAsJsonAsync($"{Url}/{Shobha}/clear-consent", new ClearConsentRequest(Guid.NewGuid()), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(
            new AdminTeacher(Shobha, "Shobha", "Shobha · Grade 3", null, null),
            await response.Content.ReadFromJsonAsync<AdminTeacher>(Ct));
        Assert.Equal(1, _store.Clears);
    }

    [Fact]
    public async Task A_replayed_request_clears_once()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();
        var request = new ClearConsentRequest(Guid.NewGuid());

        await client.PostAsJsonAsync($"{Url}/{Shobha}/clear-consent", request, Ct);
        var replay = await client.PostAsJsonAsync($"{Url}/{Shobha}/clear-consent", request, Ct);

        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(1, _store.Clears);
    }

    [Fact]
    public async Task An_unknown_teacher_is_404()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var response = await client.PostAsJsonAsync($"{Url}/{Guid.NewGuid()}/clear-consent", new ClearConsentRequest(Guid.NewGuid()), Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, _store.Clears);
    }

    [Fact]
    public async Task Clearing_without_a_client_request_id_is_400()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var response = await client.PostAsJsonAsync($"{Url}/{Shobha}/clear-consent", new ClearConsentRequest(Guid.Empty), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, _store.Clears);
    }

    [Fact]
    public async Task Resetting_a_pin_saves_only_a_hash_that_the_new_pin_matches_and_never_returns_it()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var response = await client.PostAsJsonAsync($"{Url}/{Shobha}/pin", new { clientRequestId = Guid.NewGuid(), pin = "481516" }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain("481516", body);
        Assert.DoesNotContain("hash", body, StringComparison.OrdinalIgnoreCase);
        var hasher = new PasswordHasher<Teacher>();
        Assert.Equal(PasswordVerificationResult.Success, hasher.VerifyHashedPassword(null!, _store.PinHash!, "481516"));
        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(null!, _store.PinHash!, "2468"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("123")]
    [InlineData("1234567")]
    [InlineData("12a4")]
    [InlineData("१२३४")]
    public async Task A_pin_that_is_not_4_to_6_digits_is_refused_and_changes_nothing(string? pin)
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var response = await client.PostAsJsonAsync($"{Url}/{Shobha}/pin", new ResetPinRequest(Guid.NewGuid(), pin), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("The PIN is 4 to 6 digits.", await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(0, _store.Resets);
    }

    [Fact]
    public async Task A_replayed_reset_applies_once_and_one_without_an_id_or_for_nobody_is_refused()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();
        var request = new ResetPinRequest(Guid.NewGuid(), "4815");

        await client.PostAsJsonAsync($"{Url}/{Shobha}/pin", request, Ct);
        var replay = await client.PostAsJsonAsync($"{Url}/{Shobha}/pin", request, Ct);
        var noId = await client.PostAsJsonAsync($"{Url}/{Shobha}/pin", new ResetPinRequest(Guid.Empty, "4815"), Ct);
        var nobody = await client.PostAsJsonAsync($"{Url}/{Guid.NewGuid()}/pin", new ResetPinRequest(Guid.NewGuid(), "4815"), Ct);

        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noId.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, nobody.StatusCode);
        Assert.Equal(1, _store.Resets);
    }

    [Fact]
    public async Task Only_an_admin_who_resets_her_own_pin_gets_a_new_session_D132()
    {
        await using var factory = Create();
        using var admin = factory.CreateTeacherClient([], Shobha);
        admin.DefaultRequestHeaders.Add(TestAuth.AdminHeader, "true");

        var own = await admin.PostAsJsonAsync($"{Url}/{Shobha}/pin", new ResetPinRequest(Guid.NewGuid(), "4815"), Ct);
        var other = await admin.PostAsJsonAsync($"{Url}/{Monika}/pin", new ResetPinRequest(Guid.NewGuid(), "4815"), Ct);

        Assert.Contains("slate.session=", Assert.Single(own.Headers.GetValues("Set-Cookie")));
        Assert.False(other.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public void The_request_never_prints_its_pin() =>
        Assert.DoesNotContain("4815", new ResetPinRequest(Guid.Empty, "4815").ToString());

    [Fact]
    public async Task Adding_a_teacher_saves_her_normalised_phone_and_a_hash_of_her_pin_once()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();
        var request = new { clientRequestId = Guid.NewGuid(), name = " Asha ", phone = "+91 98450 12345", pin = "4815", classIds = Array.Empty<Guid>() };

        var first = await client.PostAsJsonAsync(Url, request, Ct);
        await client.PostAsJsonAsync(Url, request, Ct);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.DoesNotContain("4815", await first.Content.ReadAsStringAsync(Ct));
        var asha = Assert.Single(_store.Rows, r => r.Name == "Asha");
        Assert.Equal((request.clientRequestId, "9845012345"), (asha.Id, asha.Phone));
        Assert.Equal(
            PasswordVerificationResult.Success,
            new PasswordHasher<Teacher>().VerifyHashedPassword(null!, _store.PinHash!, "4815"));
    }

    [Theory]
    [InlineData("", "9845012345", "4815", "name")]
    [InlineData("Asha", "98450", "4815", "phone")]
    [InlineData("Asha", "9845012345", "48", "pin")]
    public async Task A_new_teacher_with_a_bad_value_is_400_with_the_field(string name, string phone, string pin, string field)
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var response = await client.PostAsJsonAsync(
            Url, new { clientRequestId = Guid.NewGuid(), name, phone, pin, classIds = Array.Empty<Guid>() }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains($"\"{field}\"", await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(2, _store.Rows.Count);
    }

    [Fact]
    public async Task A_phone_another_teacher_signs_in_with_is_refused_when_adding_and_when_editing()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();
        await client.PutAsJsonAsync($"{Url}/{Shobha}", new EditTeacherRequest(Guid.NewGuid(), "Shobha K", "9000000000"), Ct);

        var added = await client.PostAsJsonAsync(Url, new NewTeacherRequest(Guid.NewGuid(), "Asha", "90000 00000", "4815", []), Ct);
        var edited = await client.PutAsJsonAsync($"{Url}/{Monika}", new EditTeacherRequest(Guid.NewGuid(), "Monika", "9000000000"), Ct);

        Assert.Equal("Shobha K", _store.Rows.Single(r => r.Id == Shobha).Name);
        Assert.Equal(HttpStatusCode.Conflict, added.StatusCode);
        Assert.Equal("phone-taken", (await added.Content.ReadFromJsonAsync<TeacherRefused>(Ct))!.Reason);
        Assert.Equal(HttpStatusCode.Conflict, edited.StatusCode);
    }

    [Fact]
    public async Task Switching_off_a_classs_main_teacher_is_refused_with_the_class_and_another_teacher_can_be_switched_off_and_on()
    {
        _store.MainOf[Shobha] = ["3A"];
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var main = await client.PostAsJsonAsync($"{Url}/{Shobha}/switch", new SwitchTeacherRequest(Guid.NewGuid(), true), Ct);
        var off = await client.PostAsJsonAsync($"{Url}/{Monika}/switch", new SwitchTeacherRequest(Guid.NewGuid(), true), Ct);
        var on = await client.PostAsJsonAsync($"{Url}/{Monika}/switch", new SwitchTeacherRequest(Guid.NewGuid(), false), Ct);

        var refused = (await main.Content.ReadFromJsonAsync<TeacherRefused>(Ct))!;
        Assert.Equal(HttpStatusCode.Conflict, main.StatusCode);
        Assert.Equal("main-teacher", refused.Reason);
        Assert.Equal(["3A"], refused.Classes);
        Assert.NotNull((await off.Content.ReadFromJsonAsync<AdminTeacher>(Ct))!.SwitchedOffAt);
        Assert.Null((await on.Content.ReadFromJsonAsync<AdminTeacher>(Ct))!.SwitchedOffAt);
    }

    [Fact]
    public async Task An_admin_cannot_lock_herself_out_of_the_page()
    {
        await using var factory = Create();
        using var admin = factory.CreateTeacherClient([], Monika);
        admin.DefaultRequestHeaders.Add(TestAuth.AdminHeader, "true");

        var off = await admin.PostAsJsonAsync($"{Url}/{Monika}/switch", new SwitchTeacherRequest(Guid.NewGuid(), true), Ct);
        var phone = await admin.PutAsJsonAsync($"{Url}/{Monika}", new EditTeacherRequest(Guid.NewGuid(), "Monika", "9845012345"), Ct);

        Assert.Equal("self", (await off.Content.ReadFromJsonAsync<TeacherRefused>(Ct))!.Reason);
        Assert.Equal("self", (await phone.Content.ReadFromJsonAsync<TeacherRefused>(Ct))!.Reason);
        Assert.Null(_store.Rows.Single(r => r.Id == Monika).SwitchedOffAt);
    }

    private ApiFactory Create(string environment = "Testing") =>
        FakeApi.Create(
            services =>
            {
                services.AddSingleton<IAdminTeacherStore>(_store);
                services.AddSingleton<IAuthStore>(new FakeSessionStore());
            },
            environment: environment);

    private sealed class FakeAdminTeacherStore : IAdminTeacherStore
    {
        private readonly HashSet<Guid> _applied = [];

        public List<AdminTeacherRow> Rows { get; } = [];

        /// <summary>How many times a clear was applied (not replayed).</summary>
        public int Clears { get; private set; }

        /// <summary>The classes each teacher is main teacher of.</summary>
        public Dictionary<Guid, string[]> MainOf { get; } = [];

        public Task<TeacherSaveResult> CreateAsync(
            Guid id, string name, string phone, string pinHash, IReadOnlyList<Guid> classIds, CancellationToken cancellationToken)
        {
            if (Rows.All(r => r.Id != id))
            {
                if (Rows.Any(r => r.Phone == phone))
                {
                    return Task.FromResult(new TeacherSaveResult(TeacherSave.PhoneTaken));
                }

                PinHash = pinHash;
                Rows.Add(new AdminTeacherRow(id, name, null, null, null, null, phone));
            }

            return Task.FromResult(new TeacherSaveResult(TeacherSave.Saved, Rows.Single(r => r.Id == id)));
        }

        public Task<TeacherSaveResult> EditAsync(
            Guid clientRequestId, Guid teacherId, string name, string phone, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.Any(r => r.Phone == phone && r.Id != teacherId)
                ? new TeacherSaveResult(TeacherSave.PhoneTaken)
                : Change(teacherId, row => row with { Name = name, Phone = phone }));

        public Task<TeacherSaveResult> SwitchAsync(
            Guid clientRequestId, Guid teacherId, bool off, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(off && MainOf.TryGetValue(teacherId, out var classes)
                ? new TeacherSaveResult(TeacherSave.MainTeacher, MainOf: classes)
                : Change(teacherId, row => row with { SwitchedOffAt = off ? now : null }));

        private TeacherSaveResult Change(Guid teacherId, Func<AdminTeacherRow, AdminTeacherRow> change)
        {
            var index = Rows.FindIndex(r => r.Id == teacherId);
            if (index < 0)
            {
                return new TeacherSaveResult(TeacherSave.NotFound);
            }

            Rows[index] = change(Rows[index]);
            return new TeacherSaveResult(TeacherSave.Saved, Rows[index]);
        }

        /// <summary>How many PIN resets were applied (not replayed), and the last hash saved.</summary>
        public int Resets { get; private set; }
        public string? PinHash { get; private set; }

        public Task<AdminTeacherRow?> ResetPinAsync(
            Guid clientRequestId, Guid teacherId, string pinHash, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var row = Rows.SingleOrDefault(r => r.Id == teacherId);
            if (row is not null && _applied.Add(clientRequestId))
            {
                PinHash = pinHash;
                Resets++;
            }

            return Task.FromResult(row);
        }

        public Task<IReadOnlyList<AdminTeacherRow>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AdminTeacherRow>>([.. Rows.OrderBy(r => r.Name)]);

        public Task<AdminTeacherRow?> ClearConsentAsync(
            Guid clientRequestId, Guid teacherId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var index = Rows.FindIndex(r => r.Id == teacherId);
            if (index < 0)
            {
                return Task.FromResult<AdminTeacherRow?>(null);
            }

            if (_applied.Add(clientRequestId))
            {
                Rows[index] = Rows[index] with { ConsentAt = null, GreetingSeconds = null };
                Clears++;
            }

            return Task.FromResult<AdminTeacherRow?>(Rows[index]);
        }
    }

    /// <summary>Only what a reset of her own PIN asks: her session version afterwards.</summary>
    private sealed class FakeSessionStore : IAuthStore
    {
        public Task<TeacherSession?> GetSessionAsync(Guid teacherId, CancellationToken cancellationToken) =>
            Task.FromResult<TeacherSession?>(new TeacherSession(1, []));

        public Task<string?> GetPhoneAsync(Guid teacherId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<TeacherLogin?> FindByPhoneAsync(string phone, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task SetPinFailuresAsync(Guid teacherId, int failedAttempts, DateTimeOffset? lockedUntil, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<MeResponse?> GetMeAsync(Guid teacherId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<MeResponse?> MarkWelcomedAsync(Guid teacherId, DateTimeOffset at, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
