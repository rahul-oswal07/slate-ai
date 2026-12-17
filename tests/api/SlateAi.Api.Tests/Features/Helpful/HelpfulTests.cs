using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.Helpful;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Helpful;

/// <summary>The counts behind "Was this helpful?" (T-182), and the team's page.</summary>
public sealed class HelpfulTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly DateOnly Mon = new(2026, 12, 14);
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();

    private static HelpfulRow Row(Guid cls, string kind, DateOnly date, bool helpful, params string[] lessons) =>
        new(cls, kind, date, lessons, helpful);

    [Fact]
    public void A_week_has_one_line_per_message_oldest_first_the_catch_up_after_the_days_message()
    {
        var lines = HelpfulCounts.ByDay(
        [
            Row(A, HelpfulCounts.Todays, Mon.AddDays(2), true, "M3.SUB.BORROW"),
            Row(A, HelpfulCounts.CatchUp, Mon, false, "M3.ADD.CARRY", "M3.SUB.BORROW"),
            Row(A, HelpfulCounts.Todays, Mon, true, "M3.ADD.CARRY"),
            Row(A, HelpfulCounts.Todays, Mon, false, "M3.ADD.CARRY"),
            Row(A, HelpfulCounts.Todays, Mon, true, "M3.ADD.CARRY"),
        ]);

        Assert.Equal(
            [("todays", Mon, 2, 1), ("catchUp", Mon, 0, 1), ("todays", Mon.AddDays(2), 1, 0)],
            lines.Select(l => (l.Kind, l.Date, l.Yes, l.No)));
    }

    [Fact]
    public void Over_all_classes_a_lesson_is_one_line_with_the_most_no_first()
    {
        var lines = HelpfulCounts.ByLesson(
        [
            Row(A, HelpfulCounts.Todays, Mon, true, "M3.ADD.CARRY"),
            Row(B, HelpfulCounts.Todays, Mon.AddDays(1), true, "M3.ADD.CARRY"),
            Row(B, HelpfulCounts.Todays, Mon, false, "M3.SUB.BORROW"),
        ]);

        Assert.Equal(
            [("M3.SUB.BORROW", Mon, 0, 1), ("M3.ADD.CARRY", Mon.AddDays(1), 2, 0)],
            lines.Select(l => (l.CompetencyIds[0], l.Date, l.Yes, l.No)));
    }

    [Fact]
    public async Task The_teams_page_is_admin_only_looks_back_30_days_and_names_the_lessons()
    {
        var store = new FakeHelpfulStore();
        store.Rows.AddRange(
        [
            Row(A, HelpfulCounts.Todays, Mon, true, "M3.ADD.CARRY"),
            Row(A, HelpfulCounts.Todays, Mon.AddDays(-31), false, "M3.ADD.CARRY"),
        ]);
        await using var factory = FakeApi.Create(services =>
        {
            services.AddSingleton<IHelpfulStore>(store);
            services.AddSingleton<TimeProvider>(new FixedClock(SchoolClock.At(Mon, new TimeOnly(15, 0))));
        });
        using var admin = factory.CreateAdminClient();
        using var teacher = factory.CreateTeacherClient(A);

        var recent = (await admin.GetFromJsonAsync<AdminHelpfulResponse>("/api/admin/helpful", Ct))!;
        var all = (await admin.GetFromJsonAsync<AdminHelpfulResponse>("/api/admin/helpful?from=2026-11-01", Ct))!;
        var raw = await admin.GetStringAsync("/api/admin/helpful", Ct);

        Assert.Equal((1, 0), (Assert.Single(recent.Lessons).Yes, recent.Lessons[0].No));
        Assert.Equal((1, 1), (Assert.Single(all.Lessons).Yes, all.Lessons[0].No));
        Assert.NotEmpty(recent.Names["M3.ADD.CARRY"].NameEn);
        Assert.DoesNotContain(A.ToString(), raw);
        Assert.Equal(HttpStatusCode.NotFound, (await teacher.GetAsync("/api/admin/helpful", Ct)).StatusCode);
    }
}
