using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Features.Admin;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Admin;

/// <summary>The approvals page (T-155): the senders' rules, shown and never changed.</summary>
public sealed class ApprovalsEndpointTests
{
    private const string Url = "/api/admin/approvals";
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly DateTimeOffset At = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);

    private static ClassApprovalsRow Build(ClassApprovals stored) => ApprovalsBuilder.Build(stored, "4", ["kn", "te"], "2");

    private static ClassApprovals Class(
        IReadOnlyList<StoredTemplate>? evening = null, StoredStarApproval? star = null, StoredTodays? todays = null,
        IReadOnlyList<StoredCatchUp>? catchUps = null) =>
        new(Guid.NewGuid(), "3A", "Shobha", 3, evening ?? [], star, todays, catchUps ?? []);

    [Fact]
    public void A_class_where_nothing_was_approved()
    {
        var row = Build(Class());

        Assert.Equal("Shobha · Grade 3", row.Label);
        Assert.Equal(("notApproved", null, null), (row.Evening.State, row.Evening.At, row.Evening.By));
        Assert.Equal([new("kn", "notApproved"), new("te", "notApproved")], row.Evening.Languages);
        Assert.Equal("notApproved", row.Star.State);
        Assert.Equal("none", row.Todays);
        Assert.Equal(new CatchUpApprovals(0, 0, 0), row.CatchUps);
    }

    [Fact]
    public void The_evening_message_is_approved_only_when_every_language_is()
    {
        StoredTemplate kn = new("kn", "4", "approved", At, "Shobha"), te = new("te", "4", "approved", At, "Shobha");

        var all = Build(Class([kn, te])).Evening;
        Assert.Equal(("approved", At, "Shobha"), (all.State, all.At, all.By));
        Assert.Equal("notApproved", Build(Class([kn])).Evening.State);
        Assert.Equal("notApproved", Build(Class([kn, te with { Status = "draft", ApprovedAt = null }])).Evening.State);
    }

    [Fact]
    public void An_approval_at_an_older_version_is_not_an_approval()
    {
        var row = Build(Class(
            [new("kn", "3", "approved", At, "Shobha"), new("te", "3", "approved", At, "Shobha")],
            new StoredStarApproval("1", At, "Shobha"),
            new StoredTodays("approved", Version: 3, ApprovedVersion: 2, Sent: false),
            [new StoredCatchUp("approved", 2, 1)]));

        Assert.Equal("outdated", row.Evening.State);
        Assert.Equal("outdated", row.Star.State);
        Assert.Equal("notApproved", row.Todays);
        Assert.Equal(new CatchUpApprovals(1, 0, 0), row.CatchUps);
    }

    [Theory]
    [InlineData("generating", null, false, "writing")]
    [InlineData("ready", null, false, "notApproved")]
    [InlineData("approved", 1, false, "approved")]
    [InlineData("approved", 1, true, "sent")]
    [InlineData("failed", null, false, "failed")]
    public void Todays_message(string status, int? approvedVersion, bool sent, string state) =>
        Assert.Equal(state, Build(Class(todays: new StoredTodays(status, 1, approvedVersion, sent))).Todays);

    [Fact]
    public void Catch_ups_are_counted_by_what_they_wait_for()
    {
        var row = Build(Class(catchUps:
        [
            new("ready", 1, null), new("needsReview", 1, null), new("approved", 2, 2), new("sent", 1, 1),
            new("generating", 1, null), new("failed", 1, null),
        ]));

        Assert.Equal(new CatchUpApprovals(2, 1, 1), row.CatchUps);
    }

    [Fact]
    public async Task The_page_reads_the_current_wording_and_has_no_write()
    {
        var store = new FakeApprovalsStore { Classes = [Class(star: new StoredStarApproval("an-old-version", At, "Shobha"))] };
        await using var factory = FakeApi.Create(services => services.AddSingleton<IApprovalsStore>(store));
        using var client = factory.CreateAdminClient();

        var response = await client.GetAsync(Url, Ct);

        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var row = Assert.Single((await response.Content.ReadFromJsonAsync<ApprovalsResponse>(Ct))!.Classes);
        Assert.Equal("outdated", row.Star.State);
        Assert.NotEqual("an-old-version", row.Star.Version);
        Assert.Contains(row.Evening.Languages, l => l.Language == "kn");
        Assert.Equal(DayOfWeek.Monday, store.WeekOf.DayOfWeek);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync(Url, null, Ct)).StatusCode); // no such route
    }

    private sealed class FakeApprovalsStore : IApprovalsStore
    {
        public IReadOnlyList<ClassApprovals> Classes { get; init; } = [];

        public DateOnly WeekOf { get; private set; }

        public Task<IReadOnlyList<ClassApprovals>> ListAsync(DateOnly today, DateOnly weekOf, CancellationToken cancellationToken)
        {
            WeekOf = weekOf;
            return Task.FromResult(Classes);
        }
    }
}
