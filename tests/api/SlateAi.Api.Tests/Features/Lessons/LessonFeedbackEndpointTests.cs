using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Curriculum;
using SlateAi.Api.Features.Lessons;
using SlateAi.Api.Tests.Evals;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Lessons;

/// <summary>The lesson feedback page's list (T-158): what the A1 eval can run as it is, and the lessons' names.</summary>
public sealed class LessonFeedbackEndpointTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly Guid ClassId = Guid.NewGuid();
    private static readonly DateOnly Day = new(2026, 12, 14);

    private static SavedLessonFeedback Saved(string[] chosen, string? summaryKn = "ಕೂಡಿಸುವುದು", string? summaryEn = null) =>
        new(Guid.NewGuid(), ClassId, DateTimeOffset.UnixEpoch, new LessonFeedbackRecord(
            Day, DateTimeOffset.UnixEpoch, 3, LessonValues.Mapped, ["M3.ADD.CARRY"], 0.9, chosen, "picked",
            LessonFeedbackBuilder.Replaced, summaryKn, summaryEn, []));

    private static async Task<string> ListAsync(params SavedLessonFeedback[] saved)
    {
        var store = new FakeLessonStore();
        store.Feedback.AddRange(saved);
        await using var factory = FakeApi.Create(services => services.AddSingleton<ILessonStore>(store));
        using var client = factory.CreateAdminClient();
        return await client.GetStringAsync("/api/admin/lesson-feedback", Ct);
    }

    [Fact]
    public async Task The_a1_eval_reads_the_list_as_its_own_case_file()
    {
        var json = await ListAsync(Saved(["M3.SUB.NOBORROW", "M3.SUB.BORROW"]));

        var @case = Assert.Single(JsonSerializer.Deserialize<A1LessonMappingEvals.CaseFile>(json, A1LessonMappingEvals.Json)!.Cases);

        Assert.StartsWith("feedback-2026-12-14-", @case.Id);
        Assert.Equal("ಕೂಡಿಸುವುದು", @case.Transcript);
        Assert.Equal("M3.SUB.NOBORROW", @case.Expected);
        Assert.Equal(["M3.SUB.BORROW"], @case.AlsoAcceptable!);
        Assert.False(@case.ExpectLow);
        Assert.Null(@case.Photo);
    }

    [Fact]
    public async Task A_case_without_a_summary_or_with_a_lesson_of_another_book_is_not_for_the_eval()
    {
        var json = await ListAsync(
            Saved(["M3.SUB.NOBORROW"]), Saved(["M3.SUB.NOBORROW"], summaryKn: null, summaryEn: "Taking away"),
            Saved(["M3.SUB.NOBORROW"], summaryKn: null), Saved(["M3.SUB.NOBORROW", "X9.OTHER.BOOK"]));

        // Newest (last saved) first.
        var list = JsonSerializer.Deserialize<LessonFeedbackCases>(json, JsonSerializerOptions.Web)!;
        Assert.Equal([false, false, true, true], list.Cases.Select(c => c.InEval));
    }

    [Fact]
    public async Task Names_the_lessons_and_leaves_out_one_it_does_not_know()
    {
        var list = JsonSerializer.Deserialize<LessonFeedbackCases>(await ListAsync(Saved(["X9.OTHER.BOOK"])), JsonSerializerOptions.Web)!;

        var (id, name) = Assert.Single(list.Lessons);
        Assert.Equal("M3.ADD.CARRY", id);
        Assert.NotEmpty(name.NameKn);
        Assert.NotEmpty(name.NameEn);
    }
}
