using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.CatchUps;
using SlateAi.Api.Features.CatchUps.Compression;
using SlateAi.Api.Features.CatchUps.Practice;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.CatchUps;

public sealed class CatchUpApprovalEndpointTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly Guid ClassId = Guid.NewGuid();
    private static readonly Guid TeacherId = Guid.NewGuid();
    private static readonly DateOnly Friday = new(2026, 10, 23);
    private static readonly Guid Ravi = Guid.NewGuid();
    private static readonly Guid NoForm = Guid.NewGuid();
    private static readonly Guid Stopped = Guid.NewGuid();

    private readonly MovableClock _clock = new() { Now = SchoolClock.At(Friday, new TimeOnly(15, 0)) };
    private readonly FakeCatchUpStore _store;
    private readonly Guid _packageId;

    public CatchUpApprovalEndpointTests()
    {
        _store = new FakeCatchUpStore(ClassId, _clock);
        _store.Families[Ravi] = ("Ravi", "yes", false);
        _store.Families[NoForm] = ("Bhavana", "no", false);
        _store.Families[Stopped] = ("Esha", "yes", true);
        var weekOf = CompressionPlanner.Week(Friday).From;
        var problems = PackagePractice.For(["M3.SUB.BORROW"], A3ValidatorTests.Book, "seed");
        var rationale = """{"targets":[{"id":"M3.SUB.BORROW","reason":"Next week needs it."}],"dropped":[],"source":"ai","verdict":"valid"}""";
        _store.SaveGenerationAsync(ClassId, weekOf,
            [new PlannedPackage(["M3.SUB.BORROW"], "M3.SUB.BORROW", "te", problems)],
            new[] { Ravi, NoForm, Stopped }.Select(c => new PlannedAssignment(c, "M3.SUB.BORROW", "te", ["M3.SUB.BORROW"], rationale)).ToList(),
            Ct).GetAwaiter().GetResult();
        var package = _store.Packages.Single();
        package.Status = PackageStatus.Ready;
        package.ScriptVersion = 2;
        _packageId = package.Id;
    }

    [Fact]
    public async Task Approving_the_version_she_checked_approves_it()
    {
        var response = await PostAsync("approve", new ApprovePackageRequest(Guid.NewGuid(), 2));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var view = (await response.Content.ReadFromJsonAsync<PackageView>(Ct))!;
        Assert.Equal(PackageStatus.Approved, view.Status);
        Assert.NotNull(view.ApprovedAt);
        Assert.Equal(TeacherId, _store.Packages.Single().ApprovedByTeacherId);
        Assert.Equal(["Ravi", "Bhavana", "Esha"], view.Children.Select(c => c.FirstName));
        Assert.Equal(1, view.FamiliesReachable); // Bhavana has no consent; Esha's family stopped
    }

    [Fact]
    public async Task An_older_version_is_409_with_the_latest()
    {
        var response = await PostAsync("approve", new ApprovePackageRequest(Guid.NewGuid(), 1));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var latest = (await response.Content.ReadFromJsonAsync<PackageView>(Ct))!;
        Assert.Equal(2, latest.ScriptVersion);
        Assert.Equal(PackageStatus.Ready, latest.Status);
    }

    [Theory]
    [InlineData(PackageStatus.NeedsReview)]
    [InlineData(PackageStatus.Generating)]
    [InlineData(PackageStatus.Failed)]
    public async Task Only_a_ready_catch_up_can_be_approved(string status)
    {
        _store.Packages.Single().Status = status;

        var response = await PostAsync("approve", new ApprovePackageRequest(Guid.NewGuid(), 2));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(status, _store.Packages.Single().Status);
    }

    [Fact]
    public async Task Replaying_an_approval_is_a_no_op()
    {
        var id = Guid.NewGuid();
        await PostAsync("approve", new ApprovePackageRequest(id, 2));

        var again = await PostAsync("approve", new ApprovePackageRequest(id, 2));

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
    }

    [Fact]
    public async Task Withdrawing_before_6_pm_makes_it_wait_for_her_again_and_the_job_sends_nothing()
    {
        await PostAsync("approve", new ApprovePackageRequest(Guid.NewGuid(), 2));

        var response = await PostAsync("withdraw", new WithdrawPackageRequest(Guid.NewGuid()));
        var view = (await response.Content.ReadFromJsonAsync<PackageView>(Ct))!;
        _clock.Now = SchoolClock.At(Friday, new TimeOnly(18, 5));
        var sent = await new CatchUpSender(_store, _clock, NullLogger<CatchUpSender>.Instance).SendApprovedAsync(ClassId, Friday, Ct);
        var send = await PostAsync("send", new SendPackageRequest(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal((PackageStatus.Ready, 2, null), (view.Status, view.ScriptVersion, view.ApprovedAt));
        Assert.Equal(0, sent);
        Assert.Equal(HttpStatusCode.Conflict, send.StatusCode);
        var package = _store.Packages.Single();
        Assert.Null(package.ApprovedByTeacherId);
        Assert.Null(package.ApprovedScriptVersion);
        Assert.Equal(0, (await _store.GetViewAsync(_packageId, Ct))!.FamiliesSent);

        // Approved again, it goes.
        await PostAsync("approve", new ApprovePackageRequest(Guid.NewGuid(), 2));
        Assert.Equal(1, await new CatchUpSender(_store, _clock, NullLogger<CatchUpSender>.Instance).SendApprovedAsync(ClassId, Friday, Ct));
    }

    [Fact]
    public async Task Withdrawing_after_it_was_sent_is_409_and_the_links_stay()
    {
        await PostAsync("approve", new ApprovePackageRequest(Guid.NewGuid(), 2, Send: true));

        var response = await PostAsync("withdraw", new WithdrawPackageRequest(Guid.NewGuid()));
        var latest = (await response.Content.ReadFromJsonAsync<PackageView>(Ct))!;

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(PackageStatus.Sent, latest.Status);
        Assert.Equal(1, latest.FamiliesSent);
    }

    [Fact]
    public async Task A_replayed_withdrawal_leaves_a_newer_approval_and_one_without_an_id_is_400()
    {
        await PostAsync("approve", new ApprovePackageRequest(Guid.NewGuid(), 2));
        var request = new WithdrawPackageRequest(Guid.NewGuid());
        await PostAsync("withdraw", request);
        await PostAsync("approve", new ApprovePackageRequest(Guid.NewGuid(), 2));

        var replay = await PostAsync("withdraw", request);
        var withoutId = await PostAsync("withdraw", new WithdrawPackageRequest(Guid.Empty));

        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, withoutId.StatusCode);
        Assert.Equal(PackageStatus.Approved, _store.Packages.Single().Status);
    }

    [Theory]
    [InlineData(PackageStatus.Ready)]
    [InlineData(PackageStatus.NeedsReview)]
    [InlineData(PackageStatus.Generating)]
    [InlineData(PackageStatus.Failed)]
    public async Task Only_an_approved_catch_up_can_be_withdrawn(string status)
    {
        _store.Packages.Single().Status = status;

        var response = await PostAsync("withdraw", new WithdrawPackageRequest(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(status, _store.Packages.Single().Status);
    }

    [Fact]
    public async Task Simpler_starts_a_new_version_and_queues_it_and_an_approved_one_cannot_be_regenerated()
    {
        var queue = new CatchUpQueue();
        var response = await PostAsync("regenerate", new RegeneratePackageRequest(Guid.NewGuid(), "simpler"), queue);

        // The response shows generating; the background writer may already have picked the job up since.
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(PackageStatus.Generating, (await response.Content.ReadFromJsonAsync<PackageView>(Ct))!.Status);
        var package = _store.Packages.Single();
        Assert.Equal("simpler", package.Hint);

        package.Status = PackageStatus.Approved;
        Assert.Equal(HttpStatusCode.Conflict,
            (await PostAsync("regenerate", new RegeneratePackageRequest(Guid.NewGuid(), "shorter"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await PostAsync("regenerate", new RegeneratePackageRequest(Guid.NewGuid(), "funnier"))).StatusCode);
    }

    [Fact]
    public async Task A_catch_up_cut_off_while_being_written_shows_as_failed_and_try_again_takes_it()
    {
        // T-136: a restart empties the in-memory queue, so the row stays "generating". After 5 minutes the list and the
        // catch-up itself show it as failed, and Try again must start a new version instead of answering 409.
        var package = _store.Packages.Single();
        package.Status = PackageStatus.Generating;
        package.UpdatedAt = _clock.Now.AddMinutes(-6);
        var queue = new CatchUpQueue();
        await using var factory = Create(queue, demo: true);
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);

        var shown = await client.GetFromJsonAsync<PackageView>($"/api/packages/{_packageId}", Ct);
        var retry = await client.PostAsJsonAsync(
            $"/api/packages/{_packageId}/regenerate", new RegeneratePackageRequest(Guid.NewGuid(), null), Ct);

        Assert.Equal((PackageStatus.Failed, "error:stale"), (shown!.Status, shown.Verdict));
        Assert.Equal(HttpStatusCode.Accepted, retry.StatusCode);
        Assert.Equal(PackageStatus.Generating, package.Status);
        Assert.Equal(_clock.Now, package.UpdatedAt);
    }

    [Fact]
    public async Task A_catch_up_still_being_written_cannot_be_started_again()
    {
        var package = _store.Packages.Single();
        package.Status = PackageStatus.Generating;
        package.UpdatedAt = _clock.Now.AddMinutes(-1);

        var retry = await PostAsync("regenerate", new RegeneratePackageRequest(Guid.NewGuid(), null));

        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);
    }

    [Fact]
    public async Task Sending_an_unapproved_catch_up_is_409_and_nothing_goes_out()
    {
        var response = await PostAsync("send", new SendPackageRequest(Guid.NewGuid()), demo: true);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.All(_store.Assignments, a => Assert.Null(a.Token));
        Assert.Equal(PackageStatus.Ready, _store.Packages.Single().Status);
    }

    [Fact]
    public async Task An_approved_catch_up_whose_version_changed_is_not_sent()
    {
        var package = _store.Packages.Single();
        package.Status = PackageStatus.Approved;
        package.ApprovedScriptVersion = 1; // approved v1, but the stored words are v2

        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync("send", new SendPackageRequest(Guid.NewGuid()), demo: true)).StatusCode);
        Assert.All(_store.Assignments, a => Assert.Null(a.Token));
    }

    [Fact]
    public async Task Approved_and_sent_reaches_only_families_with_consent_who_have_not_stopped()
    {
        await PostAsync("approve", new ApprovePackageRequest(Guid.NewGuid(), 2));

        var response = await PostAsync("send", new SendPackageRequest(Guid.NewGuid()), demo: true);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var view = (await response.Content.ReadFromJsonAsync<PackageView>(Ct))!;
        Assert.Equal(PackageStatus.Sent, view.Status);
        Assert.Equal(1, view.FamiliesSent);
        var ravi = _store.Assignments.Single(a => a.ChildId == Ravi);
        Assert.Equal(22, ravi.Token!.Length);
        Assert.Equal(ravi.SentAt!.Value.AddDays(14), ravi.ExpiresAt);
        Assert.Null(_store.Assignments.Single(a => a.ChildId == NoForm).Token);
        Assert.Null(_store.Assignments.Single(a => a.ChildId == Stopped).Token);

        var again = await PostAsync("send", new SendPackageRequest(Guid.NewGuid()), demo: true);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(ravi.Token, _store.Assignments.Single(a => a.ChildId == Ravi).Token);
    }

    [Fact]
    public async Task Before_6_pm_sending_waits_unless_the_demo_is_on()
    {
        await PostAsync("approve", new ApprovePackageRequest(Guid.NewGuid(), 2));

        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync("send", new SendPackageRequest(Guid.NewGuid()), demo: false)).StatusCode);
        _clock.Now = SchoolClock.At(Friday, new TimeOnly(18, 5));
        Assert.Equal(HttpStatusCode.OK, (await PostAsync("send", new SendPackageRequest(Guid.NewGuid()), demo: false)).StatusCode);
    }

    [Fact]
    public async Task Approve_and_send_now_sends_at_once_to_consenting_families_only()
    {
        // T-117: her Approve and send now goes at 15:00, not at 6 pm.
        var response = await PostAsync("approve", new ApprovePackageRequest(Guid.NewGuid(), 2, Send: true));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var view = (await response.Content.ReadFromJsonAsync<PackageView>(Ct))!;
        Assert.Equal(PackageStatus.Sent, view.Status);
        Assert.Equal(1, view.FamiliesSent);
        Assert.NotNull(_store.Assignments.Single(a => a.ChildId == Ravi).Token);
        Assert.Null(_store.Assignments.Single(a => a.ChildId == NoForm).Token);
        Assert.Null(_store.Assignments.Single(a => a.ChildId == Stopped).Token);
    }

    [Fact]
    public async Task Approve_alone_leaves_the_catch_up_for_6_pm()
    {
        var response = await PostAsync("approve", new ApprovePackageRequest(Guid.NewGuid(), 2, Send: false));

        var view = (await response.Content.ReadFromJsonAsync<PackageView>(Ct))!;
        Assert.Equal(PackageStatus.Approved, view.Status);
        Assert.All(_store.Assignments, a => Assert.Null(a.Token));
    }

    [Theory]
    [InlineData(1, PackageStatus.Ready)] // she ticked an older version
    [InlineData(2, PackageStatus.NeedsReview)]
    [InlineData(2, PackageStatus.Generating)]
    public async Task Approve_and_send_now_never_sends_what_was_not_approved(int version, string status)
    {
        _store.Packages.Single().Status = status;

        var response = await PostAsync("approve", new ApprovePackageRequest(Guid.NewGuid(), version, Send: true));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(status, _store.Packages.Single().Status);
        Assert.All(_store.Assignments, a => Assert.Null(a.Token));
    }

    [Fact]
    public async Task Approve_and_send_now_works_without_the_demo()
    {
        var response = await PostAsync("approve", new ApprovePackageRequest(Guid.NewGuid(), 2, Send: true), demo: false);

        Assert.Equal(PackageStatus.Sent, (await response.Content.ReadFromJsonAsync<PackageView>(Ct))!.Status);
    }

    [Fact]
    public async Task The_6_pm_job_sends_approved_catch_ups_and_never_unapproved_ones()
    {
        var sender = new CatchUpSender(_store, _clock, NullLogger<CatchUpSender>.Instance);
        Assert.Equal(0, await sender.SendApprovedAsync(ClassId, Friday, Ct));

        _store.Packages.Single().Status = PackageStatus.Approved;
        _store.Packages.Single().ApprovedScriptVersion = 2;

        Assert.Equal(1, await sender.SendApprovedAsync(ClassId, Friday, Ct));
        Assert.Equal(PackageStatus.Sent, _store.Packages.Single().Status);
    }

    [Fact]
    public async Task A_teacher_in_two_classes_opens_a_catch_up_of_either()
    {
        // T-115: the package is in her second class, not her default one.
        await using var factory = Create(new CatchUpQueue(), demo: true);
        using var client = factory.CreateTeacherClient([Guid.NewGuid(), ClassId], TeacherId);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/packages/{_packageId}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Another_class_gets_404_and_signed_out_gets_401()
    {
        await using var factory = Create(new CatchUpQueue(), demo: true);
        using var other = factory.CreateTeacherClient(Guid.NewGuid());
        using var anonymous = factory.CreateHttpsClient();

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/packages/{_packageId}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await other.PostAsJsonAsync($"/api/packages/{_packageId}/approve", new ApprovePackageRequest(Guid.NewGuid(), 2), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.PostAsJsonAsync($"/api/packages/{_packageId}/send", new SendPackageRequest(Guid.NewGuid()), Ct)).StatusCode);
    }

    [Fact]
    public async Task Together_approves_only_those_ready_at_the_version_she_ticked_and_names_the_others()
    {
        var changed = Copy(PackageStatus.Ready, version: 3);
        var review = Copy(PackageStatus.NeedsReview, version: 2);
        var writing = Copy(PackageStatus.Generating, version: 2);
        var elsewhere = Copy(PackageStatus.Ready, version: 2, classId: Guid.NewGuid());
        var unknown = Guid.NewGuid();
        var notTicked = Copy(PackageStatus.Ready, version: 2);

        var response = await TogetherAsync(
            Guid.NewGuid(), [_packageId, changed.Id, review.Id, writing.Id, elsewhere.Id, unknown]);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<ApproveTogetherResponse>(Ct))!;
        Assert.Equal(["approved", "changed", "notReady", "notReady", "notFound", "notFound"], body.Results.Select(r => r.Result));
        Assert.Equal([_packageId, changed.Id, review.Id, writing.Id], body.Packages.Select(p => p.Id)); // never another class's
        var approved = _store.Packages.Where(p => p.Status == PackageStatus.Approved).ToList();
        Assert.Equal([_packageId], approved.Select(p => p.Id));
        Assert.Equal((2, TeacherId), (approved[0].ApprovedScriptVersion, approved[0].ApprovedByTeacherId));
        Assert.Equal((PackageStatus.Ready, 3), (changed.Status, changed.ScriptVersion));
        Assert.Equal(PackageStatus.Ready, notTicked.Status);
        Assert.All(_store.Assignments, a => Assert.Null(a.Token)); // nothing goes before the 6 pm send
    }

    [Fact]
    public async Task Together_replayed_approves_nothing_twice_and_says_how_each_stands()
    {
        var second = Copy(PackageStatus.Ready, version: 2);
        var request = Guid.NewGuid();
        await TogetherAsync(request, [_packageId, second.Id]);
        await PostAsync("withdraw", new WithdrawPackageRequest(Guid.NewGuid()));

        var replay = (await (await TogetherAsync(request, [_packageId, second.Id])).Content.ReadFromJsonAsync<ApproveTogetherResponse>(Ct))!;

        // The one she withdrew meanwhile stays withdrawn.
        Assert.Equal(["changed", "approved"], replay.Results.Select(r => r.Result));
        Assert.Equal(PackageStatus.Ready, _store.Packages.Single(p => p.Id == _packageId).Status);
    }

    [Fact]
    public async Task Together_refuses_an_empty_list_the_same_one_twice_and_another_class()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await TogetherAsync(Guid.NewGuid(), [])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await TogetherAsync(Guid.NewGuid(), [_packageId, _packageId])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await TogetherAsync(Guid.Empty, [_packageId])).StatusCode);

        await using var factory = Create(new CatchUpQueue(), demo: false);
        using var other = factory.CreateTeacherClient(Guid.NewGuid());
        var body = new ApproveTogetherRequest(Guid.NewGuid(), [new TickedPackage(_packageId, 2)]);
        var response = await other.PostAsJsonAsync($"/api/classes/{ClassId}/packages/approve", body, Ct);
        Assert.False(response.IsSuccessStatusCode);
        Assert.Equal(PackageStatus.Ready, _store.Packages.Single().Status);
    }

    private CatchUpPackage Copy(string status, int version, Guid? classId = null)
    {
        var from = _store.Packages[0];
        var copy = new CatchUpPackage
        {
            Id = Guid.NewGuid(), ClassId = classId ?? ClassId, WeekOf = from.WeekOf, TargetCompetencyIds = from.TargetCompetencyIds,
            TargetKey = from.TargetKey, Language = "hi", Status = status, ScriptVersion = version, Activity = from.Activity,
            CheckItem = from.CheckItem, CreatedAt = _clock.Now, UpdatedAt = _clock.Now,
        };
        _store.Packages.Add(copy);
        return copy;
    }

    private async Task<HttpResponseMessage> TogetherAsync(Guid request, IReadOnlyList<Guid> ids)
    {
        await using var factory = Create(new CatchUpQueue(), demo: false);
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);
        return await client.PostAsJsonAsync(
            $"/api/classes/{ClassId}/packages/approve",
            new ApproveTogetherRequest(request, ids.Select(id => new TickedPackage(id, 2)).ToList()), Ct);
    }

    private async Task<HttpResponseMessage> PostAsync<T>(
        string action, T body, CatchUpQueue? queue = null, bool demo = true)
    {
        await using var factory = Create(queue ?? new CatchUpQueue(), demo);
        using var client = factory.CreateTeacherClient(ClassId, TeacherId);
        return await client.PostAsJsonAsync($"/api/packages/{_packageId}/{action}", body, Ct);
    }

    private ApiFactory Create(CatchUpQueue queue, bool demo) =>
        FakeApi.Create(
            services =>
            {
                services.AddSingleton<ICatchUpStore>(_store);
                services.AddSingleton(queue);
                services.AddSingleton<TimeProvider>(_clock);
            },
            settings: new Dictionary<string, string?>
            {
                ["Demo:Enabled"] = demo.ToString(),
            });
}
