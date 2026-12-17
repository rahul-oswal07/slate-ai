using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Curriculum;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Curricula;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Curricula;

/// <summary>T-147: review, publish and give out a curriculum over HTTP.</summary>
public sealed class CurriculumAdminEndpointTests
{
    private const string Url = "/api/admin/curricula";
    private static readonly Guid ClassId = Guid.NewGuid();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeCurriculumAdminStore _store = new();
    private readonly Guid _id;

    public CurriculumAdminEndpointTests()
    {
        var draft = DraftRulesTests.Draft();
        _id = draft.Meta.Id;
        _store.Drafts[_id] = draft;
        _store.Classes.Add(new AdminClassChoice(ClassId, "Shobha · Grade 3", null));
    }

    [Fact]
    public async Task The_list_has_every_curriculum_and_class_and_a_curriculum_shows_answers_flags_and_why_it_can_t_be_published()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var list = (await client.GetFromJsonAsync<AdminCurricula>(Url, Ct))!;
        var view = (await client.GetFromJsonAsync<AdminCurriculumView>($"{Url}/{_id}", Ct))!;

        var summary = Assert.Single(list.Curricula);
        Assert.Equal((CurriculumStatuses.Draft, 2, 1, 1), (summary.Status, summary.Lessons, summary.NeedsReview, summary.Flagged));
        Assert.Equal("Shobha · Grade 3", Assert.Single(list.Classes).Label);
        Assert.Equal(2, list.BuiltInLessons);
        Assert.Equal(["M3.NUM.TENS", "M3.ADD.CARRY"], view.Lessons.Select(l => l.Lesson.Id));
        Assert.Equal(["A flag"], view.Lessons[1].Flags);
        Assert.Equal(["M3.ADD.CARRY: not reviewed yet."], view.PublishProblems);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Url}/{Guid.NewGuid()}", Ct)).StatusCode);
    }

    [Fact]
    public async Task An_edit_that_breaks_a_rule_is_400_by_field_and_a_good_one_returns_the_curriculum_with_code_s_answers()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();
        var lesson = $"{Url}/{_id}/lessons/M3.ADD.CARRY";

        var bad = await client.PutAsJsonAsync(lesson, DraftRulesTests.Edit() with { Prerequisites = ["M3.ADD.CARRY"] }, Ct);
        var noRequest = await client.PutAsJsonAsync(lesson, DraftRulesTests.Edit() with { ClientRequestId = Guid.Empty }, Ct);
        var good = await client.PutAsJsonAsync(lesson, DraftRulesTests.Edit() with
        {
            Exercises = new ExerciseList(Add: [[248, 438]]),
            Reviewed = true,
        }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Contains("\"prerequisites\"", await bad.Content.ReadAsStringAsync(Ct));
        Assert.Equal(HttpStatusCode.BadRequest, noRequest.StatusCode);
        var view = (await good.Content.ReadFromJsonAsync<AdminCurriculumView>(Ct))!;
        Assert.Equal([686], view.Lessons[1].Answers.Add);
        Assert.Empty(view.PublishProblems);
    }

    [Fact]
    public async Task Publishing_a_draft_with_unreviewed_lessons_is_409_with_why_and_a_published_one_never_changes()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var early = await client.PostAsJsonAsync($"{Url}/{_id}/publish", new PublishCurriculumRequest(Guid.NewGuid()), Ct);
        await client.PutAsJsonAsync($"{Url}/{_id}/lessons/M3.ADD.CARRY", DraftRulesTests.Edit() with { Reviewed = true }, Ct);
        var published = await client.PostAsJsonAsync($"{Url}/{_id}/publish", new PublishCurriculumRequest(Guid.NewGuid()), Ct);
        var edit = await client.PutAsJsonAsync($"{Url}/{_id}/lessons/M3.ADD.CARRY", DraftRulesTests.Edit(), Ct);
        var remove = await client.DeleteAsync($"{Url}/{_id}/lessons/M3.ADD.CARRY?clientRequestId={Guid.NewGuid()}", Ct);

        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        Assert.Equal(["M3.ADD.CARRY: not reviewed yet."], (await early.Content.ReadFromJsonAsync<CurriculumProblems>(Ct))!.Problems);
        Assert.Equal(CurriculumStatuses.Published, (await published.Content.ReadFromJsonAsync<AdminCurriculumView>(Ct))!.Summary.Status);
        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, remove.StatusCode);
    }

    [Fact]
    public async Task A_class_moves_only_to_a_published_curriculum_that_keeps_every_lesson_it_has_used()
    {
        _store.Used[ClassId] = ["M3.NUM.TENS"];
        await using var factory = Create();
        using var client = factory.CreateAdminClient();
        var url = $"/api/admin/classes/{ClassId}/curriculum";

        var draft = await client.PutAsJsonAsync(url, new SetClassCurriculumRequest(Guid.NewGuid(), _id), Ct);
        _store.Drafts[_id].Meta.Status = CurriculumStatuses.Published;
        var moved = await client.PutAsJsonAsync(url, new SetClassCurriculumRequest(Guid.NewGuid(), _id), Ct);
        _store.Used[ClassId].Add("M3.SHAPE.ONLY.HERE");
        var back = await client.PutAsJsonAsync(url, new SetClassCurriculumRequest(Guid.NewGuid(), null), Ct);
        var unknown = await client.PutAsJsonAsync($"/api/admin/classes/{Guid.NewGuid()}/curriculum", new SetClassCurriculumRequest(Guid.NewGuid(), null), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, draft.StatusCode);
        Assert.Equal(_id, (await moved.Content.ReadFromJsonAsync<AdminClassChoice>(Ct))!.CurriculumId);
        Assert.Equal(HttpStatusCode.Conflict, back.StatusCode);
        Assert.Equal(["M3.SHAPE.ONLY.HERE"], (await back.Content.ReadFromJsonAsync<ClassCurriculumConflict>(Ct))!.Missing);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task A_new_version_is_corrected_and_published_while_the_old_one_and_its_classes_stay_T161()
    {
        _store.Drafts[_id] = Published();
        _store.Classes[0] = _store.Classes[0] with { CurriculumId = _id };
        _store.Used[ClassId] = ["M3.ADD.CARRY"];
        await using var factory = Create();
        using var client = factory.CreateAdminClient();
        var request = new NewCurriculumVersionRequest(Guid.NewGuid());

        var created = await client.PostAsJsonAsync($"{Url}/{_id}/versions", request, Ct);
        var draft = (await created.Content.ReadFromJsonAsync<AdminCurriculumView>(Ct))!;
        var replay = await client.PostAsJsonAsync($"{Url}/{_id}/versions", request, Ct);
        var second = await client.PostAsJsonAsync($"{Url}/{_id}/versions", new NewCurriculumVersionRequest(Guid.NewGuid()), Ct);

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        Assert.Equal((CurriculumStatuses.Draft, 2, 1, 0), (draft.Summary.Status, draft.Summary.Version, draft.Summary.FromVersion, draft.Summary.NeedsReview));
        Assert.Equal(draft.Summary.Id, (await replay.Content.ReadFromJsonAsync<AdminCurriculumView>(Ct))!.Summary.Id);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(draft.Summary.Id, (await second.Content.ReadFromJsonAsync<NewVersionConflict>(Ct))!.DraftId);

        var lesson = $"{Url}/{draft.Summary.Id}/lessons/M3.ADD.CARRY";
        var fix = DraftRulesTests.Edit() with { NameEn = "Adding with carrying", Reviewed = true };
        var edited = (await (await client.PutAsJsonAsync(lesson, fix, Ct)).Content.ReadFromJsonAsync<AdminCurriculumView>(Ct))!;
        Assert.Equal(["M3.ADD.CARRY: not reviewed yet."], edited.PublishProblems);
        await client.PutAsJsonAsync(lesson, fix with { ClientRequestId = Guid.NewGuid() }, Ct);
        var published = await client.PostAsJsonAsync($"{Url}/{draft.Summary.Id}/publish", new PublishCurriculumRequest(Guid.NewGuid()), Ct);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        var old = (await client.GetFromJsonAsync<AdminCurriculumView>($"{Url}/{_id}", Ct))!;
        Assert.Equal((CurriculumStatuses.Published, 1, "Addition with carrying"), (old.Summary.Status, old.Summary.Classes, old.Lessons[1].Lesson.NameEn));

        var moved = await client.PutAsJsonAsync(
            $"/api/admin/classes/{ClassId}/curriculum", new SetClassCurriculumRequest(Guid.NewGuid(), draft.Summary.Id), Ct);
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);

        var third = await client.PostAsJsonAsync($"{Url}/{_id}/versions", new NewCurriculumVersionRequest(Guid.NewGuid()), Ct);
        var summary = (await third.Content.ReadFromJsonAsync<AdminCurriculumView>(Ct))!.Summary;
        Assert.Equal((3, 1), (summary.Version, summary.FromVersion));
    }

    [Fact]
    public async Task Only_a_published_curriculum_gets_a_new_version_and_only_that_draft_can_be_discarded_T161()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();
        var request = new NewCurriculumVersionRequest(Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"{Url}/{_id}/versions", request, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"{Url}/{_id}?clientRequestId={Guid.NewGuid()}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"{Url}/{Guid.NewGuid()}/versions", request, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"{Url}/{_id}/versions", new NewCurriculumVersionRequest(Guid.Empty), Ct)).StatusCode);

        _store.Drafts[_id] = Published();
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"{Url}/{_id}?clientRequestId={Guid.NewGuid()}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"{Url}/{_id}/versions", request, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.DeleteAsync($"{Url}/{request.ClientRequestId}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"{Url}/{request.ClientRequestId}?clientRequestId={Guid.NewGuid()}", Ct)).StatusCode);
        Assert.Equal([_id], _store.Drafts.Keys);
    }

    /// <summary>The test draft with every lesson checked, published under the same ID.</summary>
    private CurriculumDraft Published()
    {
        var draft = _store.Drafts[_id];
        draft.Meta.Status = CurriculumStatuses.Published;
        return draft with { Lessons = draft.Lessons.Select(l => l with { ReviewStatus = CurriculumReviewStatuses.Reviewed }).ToList() };
    }

    private ApiFactory Create() =>
        FakeApi.Create(services =>
        {
            services.AddSingleton<ICurriculumAdminStore>(_store);
            services.AddSingleton(new BuiltInCurriculum(new CurriculumGraph(
            [
                new Competency("M3.NUM.TENS", "ಹತ್ತು", "Tens and ones", [], null, 1, 1, [], null),
                new Competency("M3.ADD.CARRY", "ಕೂಡು", "Addition with carrying", [], null, 2, 2, [], null),
            ])));
        });
}
