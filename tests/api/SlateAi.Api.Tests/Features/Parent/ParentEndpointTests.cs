using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Ai;
using SlateAi.Api.Curriculum;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.Audio;
using SlateAi.Api.Features.CatchUps;
using SlateAi.Api.Features.EveningMessages;
using SlateAi.Api.Features.Parent;
using SlateAi.Api.Speech;
using SlateAi.Api.Tests.Features.Audio;
using SlateAi.Api.Tests.Features.CatchUps;
using SlateAi.Api.Tests.Features.EveningMessages;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Parent;

public sealed class ParentEndpointTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly DateOnly Friday = new(2026, 10, 23);
    private static readonly Guid Ravi = Guid.NewGuid();
    private const string Token = "AbCdEfGhIjKlMnOpQrStUv";
    private const string EveningToken = "ZyXwVuTsRqPoNmLkJiHgFe";

    private readonly MovableClock _clock = new() { Now = SchoolClock.At(Friday, new TimeOnly(19, 0)) };
    private readonly FakeParentStore _parents = new();
    private static readonly Guid ClassId = Guid.NewGuid();
    private static readonly Guid TemplateId = Guid.NewGuid();
    private readonly FakeAudioStore _audio = new();
    private readonly FakeEveningStore _evening = new(ClassId, Guid.NewGuid());
    private readonly Guid _assignmentId = Guid.NewGuid();
    private readonly Guid _script;
    private readonly Guid _disclosure;
    private readonly Guid _otherScript;

    public ParentEndpointTests()
    {
        var package = Guid.NewGuid();
        var silence = FakeTextToSpeech.Silence(2);
        _script = _audio.ReplaceScriptAsync(package, "te", silence, Ct).GetAwaiter().GetResult().Id;
        _disclosure = _audio.SaveSharedAsync(AudioKind.Disclosure, "te", "hash", silence, Ct).GetAwaiter().GetResult().Id;
        _otherScript = _audio.ReplaceScriptAsync(Guid.NewGuid(), "te", silence, Ct).GetAwaiter().GetResult().Id;
        _parents.CatchUps[Token] = Record();
        _parents.EveningLinks[EveningToken] = new EveningLink(Ravi, ClassId, Friday, _clock.Now.AddDays(14), false, null);
        _evening.Children.Add(new EveningChild(Ravi, 4, "Ravi", "te", "yes", false));
        _evening.Templates.Add(new TemplateRecord(TemplateId, "te", "2", "ఈ రోజు మేము {child}ని గుర్తు చేసుకున్నాం.", "", "", "approved", _clock.Now));
        _evening.Messages.Add((Friday, new NewEveningMessage(
            Ravi, TemplateId, Guid.NewGuid(), "te", new SlotValues("", ""), EveningToken, _clock.Now, _clock.Now.AddDays(14))));
    }

    [Fact]
    public async Task Approved_catch_up_serves_the_lesson_without_the_correct_answer()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var response = await client.GetAsync($"/api/p/{Token}", Ct);
        var raw = await response.Content.ReadAsStringAsync(Ct);
        var page = (await response.Content.ReadFromJsonAsync<ParentCatchUpResponse>(Ct))!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"kind\":\"catchUp\"", raw);
        Assert.DoesNotContain("correct", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("answer\":", raw); // the activity's and the check's answers stay on the server
        Assert.Equal("Ravi", page.ChildName);
        Assert.Equal("Shobha", page.TeacherName);
        Assert.Equal("te", page.Language);
        Assert.False(page.Stopped);
        Assert.False(page.Answered);
        Assert.Equal(new TextbookPage("textbook", 2, 15), page.Homework);
        Assert.Equal([0, 1, 2], page.Check!.Options.Select(o => o.Id));
        Assert.Equal([35, 25, 15], page.Check.Options.Select(o => o.Number));
        Assert.Equal(43, page.Activity!.Number);
        Assert.Equal("ఈ రోజు పాఠం …", page.Transcript!.Script);
        Assert.Equal("ఇది మీ బిడ్డ టీచర్ పంపిన పాఠం.", page.Transcript.DisclosureText);
        Assert.Equal(
            [$"/api/p/{Token}/audio/{_disclosure}", $"/api/p/{Token}/audio/{_script}"],
            page.Audio!.Segments.Select(s => s.Url));
    }

    [Fact]
    public async Task Her_note_and_the_video_go_to_the_family_unless_she_removed_them()
    {
        // T-103: the catch-up has today's message's sections; a removed one is not sent.
        _parents.CatchUps[Token] = Record() with
        {
            TeacherNote = "ఆకులపై సంఖ్యలు రాశాం.",
            VideoUrl = "https://diksha.gov.in/play/content/do_1",
            RemovedSections = ["video"],
        };
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var page = (await client.GetFromJsonAsync<ParentCatchUpResponse>($"/api/p/{Token}", Ct))!;

        Assert.Equal("ఆకులపై సంఖ్యలు రాశాం.", page.Note);
        Assert.Null(page.VideoUrl);

        _parents.CatchUps[Token] = Record() with { VideoUrl = "https://diksha.gov.in/play/content/do_1" };
        var plain = (await client.GetFromJsonAsync<ParentCatchUpResponse>($"/api/p/{Token}", Ct))!;
        Assert.Equal(("https://diksha.gov.in/play/content/do_1", null), (plain.VideoUrl, plain.Note));
    }

    [Theory]
    [InlineData(PackageStatus.Ready, 2)]
    [InlineData(PackageStatus.Generating, 2)]
    [InlineData(PackageStatus.Approved, 1)] // approved an older version
    public async Task Anything_not_approved_at_its_version_is_404(string status, int approvedVersion)
    {
        _parents.CatchUps[Token] = Record() with { Status = status, ApprovedScriptVersion = approvedVersion };
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/p/{Token}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/p/{Token}/audio/{_script}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Stopped_family_gets_no_lesson_only_the_stopped_view()
    {
        _parents.Stopped[Ravi] = _clock.Now;
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var page = (await client.GetFromJsonAsync<ParentCatchUpResponse>($"/api/p/{Token}", Ct))!;

        Assert.True(page.Stopped);
        Assert.Equal("Ravi", page.ChildName);
        Assert.Null(page.Audio);
        Assert.Null(page.Transcript);
        Assert.Null(page.Activity);
        Assert.Null(page.Check);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/p/{Token}/audio/{_script}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Expired_link_is_410_with_the_homework_page()
    {
        _clock.Now = _clock.Now.AddDays(15);
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var response = await client.GetAsync($"/api/p/{Token}", Ct);
        var expired = (await response.Content.ReadFromJsonAsync<ParentExpiredResponse>(Ct))!;

        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
        Assert.Equal("Shobha", expired.TeacherName);
        Assert.Equal("Ravi", expired.ChildName);
        Assert.Equal(new TextbookPage("textbook", 2, 15), expired.Homework);
    }

    [Fact]
    public async Task Unknown_token_is_404()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/p/AAAAAAAAAAAAAAAAAAAAAA", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/p/short", Ct)).StatusCode);
    }

    [Fact]
    public async Task Audio_plays_only_this_catch_ups_segments()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var script = await client.GetAsync($"/api/p/{Token}/audio/{_script}", Ct);
        var disclosure = await client.GetAsync($"/api/p/{Token}/audio/{_disclosure}", Ct);

        Assert.Equal(HttpStatusCode.OK, script.StatusCode);
        Assert.Equal("audio/ogg", script.Content.Headers.ContentType!.MediaType);
        Assert.Equal(HttpStatusCode.OK, disclosure.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/p/{Token}/audio/{_otherScript}", Ct)).StatusCode);
    }

    [Fact]
    public async Task After_a_drop_the_rest_of_a_clip_comes_without_the_part_already_heard_T177()
    {
        var greeting = _audio.AddGreeting(Guid.NewGuid(), ClassId, seconds: 8);
        _evening.Greeting = new ParentGreeting(greeting.Id, 8);
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        foreach (var url in new[] { $"/api/p/{Token}/audio/{_script}", $"/api/p/{EveningToken}/greeting" })
        {
            var whole = await client.GetByteArrayAsync(url, Ct);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(1, null);
            var rest = await client.SendAsync(request, Ct);

            Assert.Equal(HttpStatusCode.PartialContent, rest.StatusCode);
            Assert.Equal((1, whole.Length), (rest.Content.Headers.ContentRange!.From, rest.Content.Headers.ContentRange.Length));
            Assert.Equal(whole[1..], await rest.Content.ReadAsByteArrayAsync(Ct));
        }
    }

    [Fact]
    public async Task A_greeting_she_deleted_leaves_the_catch_up_and_the_lesson_still_plays()
    {
        // T-172: the catch-up keeps the greeting it was made with. Once she withdraws or records again that clip is
        // gone, and a player that starts with it would stop at a 404 before the lesson.
        var greeting = _audio.AddGreeting(Guid.NewGuid(), ClassId, seconds: 8);
        var segments = new AudioSegments(
            [
                new AudioSegment(AudioKind.Greeting, AudioSegments.Url(greeting.Id), 8),
                new AudioSegment(AudioKind.Disclosure, AudioSegments.Url(_disclosure), 2),
                new AudioSegment(AudioKind.Script, AudioSegments.Url(_script), 2),
            ],
            12, 1000, "disclosure");
        _parents.CatchUps[Token] = Record() with { Audio = segments };
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var before = (await client.GetFromJsonAsync<ParentCatchUpResponse>($"/api/p/{Token}", Ct))!;
        _audio.Clips.RemoveAll(c => c.Info.Id == greeting.Id);
        var after = (await client.GetFromJsonAsync<ParentCatchUpResponse>($"/api/p/{Token}", Ct))!;

        Assert.Equal(["greeting", "disclosure", "script"], before.Audio!.Segments.Select(s => s.Kind));
        Assert.Equal(12, before.Audio.TotalSeconds);
        Assert.Equal(["disclosure", "script"], after.Audio!.Segments.Select(s => s.Kind));
        Assert.Equal(4, after.Audio.TotalSeconds);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(2, false)]
    public async Task Answer_is_scored_by_code_and_the_response_never_says_which(int choice, bool correct)
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var response = await client.PostAsJsonAsync($"/api/p/{Token}/answer", new AnswerRequest(choice, Guid.NewGuid()), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("{\"attempt\":1,\"locked\":false}", await response.Content.ReadAsStringAsync(Ct));
        var stored = Assert.Single(_parents.Answers);
        Assert.Equal(correct, stored.Correct);
        Assert.Equal(correct ? CheckOutcome.CaughtUp : CheckOutcome.NeedsBuddy, stored.Outcome);
        Assert.Equal(_assignmentId, stored.AssignmentId);
    }

    [Fact]
    public async Task Two_submits_the_latest_counts_a_third_is_refused_and_replays_change_nothing()
    {
        // D-108 (changing D-62): the second submit replaces the first on the teacher's ledger.
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        var request = new AnswerRequest(0, Guid.NewGuid());

        var first = await (await client.PostAsJsonAsync($"/api/p/{Token}/answer", request, Ct)).Content.ReadFromJsonAsync<AnswerResponse>(Ct);
        var replay = await (await client.PostAsJsonAsync($"/api/p/{Token}/answer", request, Ct)).Content.ReadFromJsonAsync<AnswerResponse>(Ct);
        var open = (await client.GetFromJsonAsync<ParentCatchUpResponse>($"/api/p/{Token}", Ct))!;
        var second = await (await client.PostAsJsonAsync($"/api/p/{Token}/answer", new AnswerRequest(1, Guid.NewGuid()), Ct))
            .Content.ReadFromJsonAsync<AnswerResponse>(Ct);
        var third = await client.PostAsJsonAsync($"/api/p/{Token}/answer", new AnswerRequest(2, Guid.NewGuid()), Ct);
        var locked = (await client.GetFromJsonAsync<ParentCatchUpResponse>($"/api/p/{Token}", Ct))!;

        Assert.Equal(new AnswerResponse(1, false), first);
        Assert.Equal(first, replay);
        Assert.Equal((true, 0, false), (open.Answered, open.ChoiceId, open.Locked));
        Assert.Equal(new AnswerResponse(2, true), second);
        Assert.Equal(HttpStatusCode.Conflict, third.StatusCode);
        var stored = Assert.Single(_parents.Answers);
        Assert.Equal((1, CheckOutcome.CaughtUp, 2), (stored.ChoiceId, stored.Outcome, stored.Attempts));
        Assert.Equal((true, 1, true), (locked.Answered, locked.ChoiceId, locked.Locked));
    }

    [Fact]
    public async Task Answer_is_refused_when_stopped_expired_or_not_approved()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        Task<HttpResponseMessage> Answer() =>
            client.PostAsJsonAsync($"/api/p/{Token}/answer", new AnswerRequest(1, Guid.NewGuid()), Ct);

        _parents.Stopped[Ravi] = _clock.Now;
        var stopped = await Answer();
        _parents.Stopped.Clear();
        _clock.Now = _clock.Now.AddDays(15);
        var expired = await Answer();
        _clock.Now = _clock.Now.AddDays(-15);
        _parents.CatchUps[Token] = Record() with { Status = PackageStatus.Ready };
        var unapproved = await Answer();

        Assert.Equal(HttpStatusCode.Conflict, stopped.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, expired.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, unapproved.StatusCode);
        Assert.Empty(_parents.Answers);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public async Task Answer_outside_the_pictures_is_400(int choice)
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var response = await client.PostAsJsonAsync($"/api/p/{Token}/answer", new AnswerRequest(choice, Guid.NewGuid()), Ct);
        var missingId = await client.PostAsJsonAsync($"/api/p/{Token}/answer", new AnswerRequest(1, Guid.Empty), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missingId.StatusCode);
        Assert.Empty(_parents.Answers);
    }

    [Fact]
    public async Task Stop_and_restart_are_idempotent_and_keep_the_first_stop_time()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var stop = await client.PostAsJsonAsync($"/api/p/{Token}/stop", new StopRequest(Guid.NewGuid()), Ct);
        var stoppedAt = _parents.Stopped[Ravi];
        _clock.Now = _clock.Now.AddMinutes(5);
        var again = await client.PostAsJsonAsync($"/api/p/{Token}/stop", new StopRequest(Guid.NewGuid()), Ct);
        var page = (await client.GetFromJsonAsync<ParentCatchUpResponse>($"/api/p/{Token}", Ct))!;

        Assert.Equal(HttpStatusCode.OK, stop.StatusCode);
        Assert.True((await stop.Content.ReadFromJsonAsync<StopResponse>(Ct))!.Stopped);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(stoppedAt, _parents.Stopped[Ravi]);
        Assert.True(page.Stopped);

        var restart = await client.PostAsJsonAsync($"/api/p/{Token}/restart", new StopRequest(Guid.NewGuid()), Ct);
        var restartAgain = await client.PostAsJsonAsync($"/api/p/{Token}/restart", new StopRequest(Guid.NewGuid()), Ct);

        Assert.False((await restart.Content.ReadFromJsonAsync<StopResponse>(Ct))!.Stopped);
        Assert.Equal(HttpStatusCode.OK, restartAgain.StatusCode);
        Assert.Empty(_parents.Stopped);
    }

    [Fact]
    public async Task Stop_works_from_an_evening_link_and_after_expiry()
    {
        _clock.Now = _clock.Now.AddDays(30);
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var fromEvening = await client.PostAsJsonAsync($"/api/p/{EveningToken}/stop", new StopRequest(Guid.NewGuid()), Ct);
        _parents.Stopped.Clear();
        var expiredCatchUp = await client.PostAsJsonAsync($"/api/p/{Token}/stop", new StopRequest(Guid.NewGuid()), Ct);
        var unknown = await client.PostAsJsonAsync("/api/p/AAAAAAAAAAAAAAAAAAAAAA/stop", new StopRequest(Guid.NewGuid()), Ct);
        var noRequestId = await client.PostAsJsonAsync($"/api/p/{Token}/stop", new StopRequest(Guid.Empty), Ct);

        Assert.Equal(HttpStatusCode.OK, fromEvening.StatusCode);
        Assert.Equal(HttpStatusCode.OK, expiredCatchUp.StatusCode);
        Assert.True(_parents.Stopped.ContainsKey(Ravi));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noRequestId.StatusCode);
    }

    [Theory]
    [InlineData(ReasonCategory.Unwell)]
    [InlineData(ReasonCategory.TravelOrWork)]
    [InlineData(ReasonCategory.Festival)]
    [InlineData(ReasonCategory.NeededAtHome)]
    [InlineData(ReasonCategory.Other)]
    public async Task Reason_is_stored_as_a_category_for_that_child_and_day(string category)
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var response = await client.PostAsJsonAsync($"/api/p/{EveningToken}/reason", new ReasonRequest(category, Guid.NewGuid()), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"{{\"category\":\"{category}\"}}", await response.Content.ReadAsStringAsync(Ct));
        var stored = Assert.Single(_parents.Reasons);
        Assert.Equal((Ravi, ClassId, Friday, category), (stored.ChildId, stored.ClassId, stored.Date, stored.Category));
    }

    [Theory]
    [InlineData("fever")]
    [InlineData("Unwell")]
    [InlineData("")]
    public async Task Reason_outside_the_five_pictures_is_400_and_nothing_is_stored(string category)
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var response = await client.PostAsJsonAsync($"/api/p/{EveningToken}/reason", new ReasonRequest(category, Guid.NewGuid()), Ct);
        var noRequestId = await client.PostAsJsonAsync(
            $"/api/p/{EveningToken}/reason", new ReasonRequest(ReasonCategory.Other, Guid.Empty), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noRequestId.StatusCode);
        Assert.Empty(_parents.Reasons);
    }

    [Fact]
    public async Task Reason_belongs_to_an_evening_link_not_a_catch_up()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var catchUp = await client.PostAsJsonAsync($"/api/p/{Token}/reason", new ReasonRequest(ReasonCategory.Other, Guid.NewGuid()), Ct);
        var unknown = await client.PostAsJsonAsync(
            "/api/p/AAAAAAAAAAAAAAAAAAAAAA/reason", new ReasonRequest(ReasonCategory.Other, Guid.NewGuid()), Ct);

        Assert.Equal(HttpStatusCode.NotFound, catchUp.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Empty(_parents.Reasons);
    }

    [Fact]
    public async Task Helpful_keeps_one_answer_per_link_the_latest_and_a_replay_changes_nothing_T182()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        var url = $"/api/p/{Token}/helpful";
        var yes = new HelpfulRequest(true, Guid.NewGuid());

        Assert.Null((await client.GetFromJsonAsync<ParentCatchUpResponse>($"/api/p/{Token}", Ct))!.Helpful);
        await client.PostAsJsonAsync(url, yes, Ct);
        await client.PostAsJsonAsync(url, new HelpfulRequest(false, Guid.NewGuid()), Ct);
        var replay = await client.PostAsJsonAsync(url, yes, Ct);

        Assert.Equal("""{"helpful":false}""", await replay.Content.ReadAsStringAsync(Ct));
        Assert.False((await client.GetFromJsonAsync<ParentCatchUpResponse>($"/api/p/{Token}", Ct))!.Helpful);
        Assert.Empty(_parents.Answers); // it isn't the child's answer
    }

    [Fact]
    public async Task Helpful_is_for_links_with_a_Done_page_and_needs_a_yes_or_no()
    {
        var withTodays = "TodaysTokenTodaysToken";
        _evening.TodaysMessage = new ParentTodaysMessage("Place value", null, null, null, null);
        _evening.Messages.Add((Friday, new NewEveningMessage(
            Ravi, TemplateId, Guid.NewGuid(), "te", new SlotValues("", ""), withTodays, _clock.Now, _clock.Now.AddDays(14),
            TodaysMessageId: Guid.NewGuid())));
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        async Task<HttpStatusCode> Send(string token, HelpfulRequest request) =>
            (await client.PostAsJsonAsync($"/api/p/{token}/helpful", request, Ct)).StatusCode;

        Assert.Equal(HttpStatusCode.OK, await Send(withTodays, new(true, Guid.NewGuid())));
        Assert.Equal(HttpStatusCode.NotFound, await Send(EveningToken, new(true, Guid.NewGuid()))); // the plain message
        Assert.Equal(HttpStatusCode.NotFound, await Send("AAAAAAAAAAAAAAAAAAAAAA", new(true, Guid.NewGuid())));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(Token, new(null, Guid.NewGuid())));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(Token, new(true, Guid.Empty)));
        Assert.Equal([withTodays], _parents.Helpful.Keys);
    }

    [Fact]
    public async Task Helpful_is_refused_once_stopped_or_expired()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        async Task<HttpStatusCode> Send() =>
            (await client.PostAsJsonAsync($"/api/p/{Token}/helpful", new HelpfulRequest(true, Guid.NewGuid()), Ct)).StatusCode;

        _parents.Stopped[Ravi] = _clock.Now;
        Assert.Equal(HttpStatusCode.Conflict, await Send());
        _parents.Stopped.Clear();
        _clock.Now = _clock.Now.AddDays(15);
        Assert.Equal(HttpStatusCode.Conflict, await Send());
        Assert.Empty(_parents.Helpful);
    }

    [Fact]
    public async Task We_need_help_keeps_one_choice_per_link_the_latest_and_a_replay_changes_nothing_T181()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        var url = $"/api/p/{Token}/help";
        var first = new HelpRequest(HelpChoice.CouldntDo, Guid.NewGuid());

        Assert.Null((await client.GetFromJsonAsync<ParentCatchUpResponse>($"/api/p/{Token}", Ct))!.Help);
        await client.PostAsJsonAsync(url, first, Ct);
        await client.PostAsJsonAsync(url, new HelpRequest(HelpChoice.CallMe, Guid.NewGuid()), Ct);
        var replay = await client.PostAsJsonAsync(url, first, Ct);

        Assert.Equal("""{"choice":"callMe"}""", await replay.Content.ReadAsStringAsync(Ct));
        Assert.Equal(HelpChoice.CallMe, (await client.GetFromJsonAsync<ParentCatchUpResponse>($"/api/p/{Token}", Ct))!.Help);
        Assert.Empty(_parents.Answers); // it isn't the child's answer, so no level changes
    }

    [Fact]
    public async Task We_need_help_takes_the_three_choices_only_on_a_link_that_works()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        async Task<HttpStatusCode> Send(string token, string? choice, Guid? id = null) =>
            (await client.PostAsJsonAsync($"/api/p/{token}/help", new HelpRequest(choice, id ?? Guid.NewGuid()), Ct)).StatusCode;

        Assert.Equal(HttpStatusCode.OK, await Send(EveningToken, HelpChoice.AudioUnclear)); // the plain message too
        Assert.Equal(HttpStatusCode.BadRequest, await Send(Token, "my own words"));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(Token, null));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(Token, HelpChoice.CallMe, Guid.Empty));
        Assert.Equal(HttpStatusCode.NotFound, await Send("AAAAAAAAAAAAAAAAAAAAAA", HelpChoice.CallMe));
        _parents.Stopped[Ravi] = _clock.Now;
        Assert.Equal(HttpStatusCode.Conflict, await Send(Token, HelpChoice.CallMe));
        _parents.Stopped.Clear();
        _clock.Now = _clock.Now.AddDays(15);
        Assert.Equal(HttpStatusCode.Gone, await Send(Token, HelpChoice.CallMe));
        Assert.Equal(HttpStatusCode.Gone, await Send(EveningToken, HelpChoice.CallMe));
        Assert.Equal([EveningToken], _parents.Help.Keys);
    }

    [Fact]
    public async Task Recent_lessons_lists_this_childs_open_approved_links_newest_first_T183()
    {
        SentLesson Sent(string kind, int daysAgo, string token, bool approved = true, bool? done = null) => new(
            kind, Friday.AddDays(-daysAgo), token, _clock.Now.AddDays(-daysAgo), _clock.Now.AddDays(14 - daysAgo), approved, done);
        _parents.Sent.AddRange(
        [
            (Ravi, Sent(RecentLessons.WeeklyStar, 6, "star")),
            (Ravi, Sent(RecentLessons.CatchUp, 1, "catchup", done: false)),
            (Ravi, Sent(RecentLessons.CatchUp, 8, "withdrawn", approved: false)),
            (Ravi, Sent(RecentLessons.Todays, 2, "todays", done: true)),
            (Ravi, Sent(RecentLessons.Evening, 14, "expired")),
            (Guid.NewGuid(), Sent(RecentLessons.Evening, 0, "another-child")),
        ]);
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var response = await client.GetAsync($"/api/p/{Token}/recent", Ct);
        var lessons = (await response.Content.ReadFromJsonAsync<RecentLessonsResponse>(Ct))!.Lessons;

        Assert.Equal(
            [("catchUp", "catchup", false), ("todays", "todays", true), ("weeklyStar", "star", null)],
            lessons.Select(l => (l.Kind, l.Token, l.Done)));
        Assert.True(response.Headers.CacheControl!.NoStore);
    }

    [Fact]
    public async Task Recent_lessons_need_a_link_that_still_opens()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        async Task<HttpStatusCode> Get(string token) => (await client.GetAsync($"/api/p/{token}/recent", Ct)).StatusCode;

        Assert.Equal(HttpStatusCode.OK, await Get(EveningToken));
        Assert.Equal(HttpStatusCode.NotFound, await Get("AAAAAAAAAAAAAAAAAAAAAA"));
        _parents.Stopped[Ravi] = _clock.Now;
        Assert.Equal(HttpStatusCode.Conflict, await Get(EveningToken));
        _parents.Stopped.Clear();
        _clock.Now = _clock.Now.AddDays(14); // an old link must not lead to newer ones
        Assert.Equal(HttpStatusCode.Gone, await Get(EveningToken));
    }

    [Fact]
    public async Task Reason_is_refused_once_expired_or_stopped()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        Task<HttpResponseMessage> Send() =>
            client.PostAsJsonAsync($"/api/p/{EveningToken}/reason", new ReasonRequest(ReasonCategory.Unwell, Guid.NewGuid()), Ct);

        _parents.Stopped[Ravi] = _clock.Now;
        var stopped = await Send();
        _parents.Stopped.Clear();
        _clock.Now = _clock.Now.AddDays(15);
        var expired = await Send();

        Assert.Equal(HttpStatusCode.Conflict, stopped.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, expired.StatusCode);
        Assert.Empty(_parents.Reasons);
    }

    [Fact]
    public async Task A_later_tap_replaces_the_reason_and_a_replay_changes_nothing()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();
        var first = new ReasonRequest(ReasonCategory.Unwell, Guid.NewGuid());

        await client.PostAsJsonAsync($"/api/p/{EveningToken}/reason", first, Ct);
        await client.PostAsJsonAsync($"/api/p/{EveningToken}/reason", new ReasonRequest(ReasonCategory.Festival, Guid.NewGuid()), Ct);
        var replay = await client.PostAsJsonAsync($"/api/p/{EveningToken}/reason", first, Ct);

        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(ReasonCategory.Festival, Assert.Single(_parents.Reasons).Category);
    }

    [Fact]
    public async Task Evening_link_shows_the_reason_already_given()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var before = (await client.GetFromJsonAsync<ParentEveningResponse>($"/api/p/{EveningToken}", Ct))!;
        await client.PostAsJsonAsync($"/api/p/{EveningToken}/reason", new ReasonRequest(ReasonCategory.NeededAtHome, Guid.NewGuid()), Ct);
        var raw = await client.GetStringAsync($"/api/p/{EveningToken}", Ct);
        var after = (await client.GetFromJsonAsync<ParentEveningResponse>($"/api/p/{EveningToken}", Ct))!;

        Assert.Null(before.Reason);
        Assert.Equal(ReasonCategory.NeededAtHome, after.Reason);
        Assert.Contains("\"kind\":\"evening\"", raw);
        Assert.Equal("ఈ రోజు మేము Raviని గుర్తు చేసుకున్నాం.", after.Text);
    }

    [Fact]
    public async Task Evening_link_plays_her_greeting_through_the_token_not_a_teacher_session()
    {
        var greeting = _audio.AddGreeting(Guid.NewGuid(), ClassId, seconds: 8.04);
        _evening.Greeting = new ParentGreeting(greeting.Id, 8.04);
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var page = (await client.GetFromJsonAsync<ParentEveningResponse>($"/api/p/{EveningToken}", Ct))!;
        var audio = await client.GetAsync(page.Greeting!.Url, Ct);

        // The address changes with the recording, so a phone that kept the old one gets the new one (T-179).
        Assert.Equal(new ParentGreetingView($"/api/p/{EveningToken}/greeting?v={greeting.Id.ToString("N")[..8]}", 8), page.Greeting);
        Assert.Equal(_clock.Now.AddDays(14), page.ExpiresAt);
        Assert.Equal(HttpStatusCode.OK, audio.StatusCode);
        Assert.Equal("audio/ogg", audio.Content.Headers.ContentType!.MediaType);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/p/{Token}/greeting", Ct)).StatusCode); // a catch-up link
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/p/NoSuchTokenNoSuchToken0/greeting", Ct)).StatusCode);
    }

    [Fact]
    public async Task Evening_link_without_a_greeting_has_none_and_its_route_is_404()
    {
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var page = (await client.GetFromJsonAsync<ParentEveningResponse>($"/api/p/{EveningToken}", Ct))!;

        Assert.Null(page.Greeting);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/p/{EveningToken}/greeting", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_family_that_stopped_messages_no_longer_gets_her_greeting()
    {
        var greeting = _audio.AddGreeting(Guid.NewGuid(), ClassId);
        _evening.Greeting = new ParentGreeting(greeting.Id, 8);
        _evening.Children[0] = _evening.Children[0] with { Stopped = true };
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var page = (await client.GetFromJsonAsync<ParentEveningResponse>($"/api/p/{EveningToken}", Ct))!;

        Assert.True(page.Stopped);
        Assert.Null(page.Greeting);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/p/{EveningToken}/greeting", Ct)).StatusCode);
    }

    /// <summary>An evening message that carries an approved lesson clip (T-62), with the disclosure made for Telugu.</summary>
    private async Task<(string Token, Guid Lesson, Guid Disclosure)> WithLessonAudioAsync(bool attach = true)
    {
        const string token = "LessonAudioTokenLessonA";
        var wording = DisclosureWording.Load(Path.Combine(AppContext.BaseDirectory, DisclosureWording.File));
        var disclosure = await new DisclosureClips(new FakeTextToSpeech(), _audio, wording).GetOrMakeAsync("te", Ct);
        var lesson = await _audio.SaveSharedAsync(AudioKind.Lesson, "te", "lesson-hash", FakeTextToSpeech.Silence(20), Ct, transcript: "ఈ రోజు ముఖ విలువ.");
        _evening.LessonAudio = new ParentLessonAudio(lesson.Id, lesson.Seconds, "ఈ రోజు ముఖ విలువ.");
        _evening.Messages.Add((Friday, new NewEveningMessage(
            Ravi, TemplateId, Guid.NewGuid(), "te", new SlotValues("", ""), token, _clock.Now, _clock.Now.AddDays(14),
            attach ? Guid.NewGuid() : null)));
        return (token, lesson.Id, disclosure.Id);
    }

    [Fact]
    public async Task Evening_link_plays_the_approved_lesson_after_the_disclosure_through_the_token()
    {
        var (token, lesson, disclosure) = await WithLessonAudioAsync();
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var page = (await client.GetFromJsonAsync<ParentEveningResponse>($"/api/p/{token}", Ct))!;

        var audio = page.LessonAudio!;
        Assert.Equal([AudioKind.Disclosure, AudioKind.Script], audio.Segments.Select(x => x.Kind));
        Assert.Equal([$"/api/p/{token}/lesson-audio/{disclosure}", $"/api/p/{token}/lesson-audio/{lesson}"], audio.Segments.Select(x => x.Url));
        Assert.Equal("ఈ రోజు ముఖ విలువ.", audio.Transcript);
        Assert.False(string.IsNullOrWhiteSpace(audio.DisclosureText));
        foreach (var segment in audio.Segments)
        {
            var served = await client.GetAsync(segment.Url, Ct);
            Assert.Equal(HttpStatusCode.OK, served.StatusCode);
            Assert.Equal("audio/ogg", served.Content.Headers.ContentType!.MediaType);
        }
    }

    [Fact]
    public async Task Evening_link_without_an_approved_lesson_has_none_and_its_route_serves_nothing()
    {
        var (token, lesson, _) = await WithLessonAudioAsync(attach: false);
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var page = (await client.GetFromJsonAsync<ParentEveningResponse>($"/api/p/{token}", Ct))!;

        Assert.Null(page.LessonAudio);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/p/{token}/lesson-audio/{lesson}", Ct)).StatusCode);
    }

    [Fact]
    public async Task The_lesson_route_serves_only_this_messages_two_clips_and_only_while_the_family_has_not_stopped()
    {
        var (token, _, _) = await WithLessonAudioAsync();
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/p/{token}/lesson-audio/{_script}", Ct)).StatusCode); // a catch-up clip
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/p/{token}/lesson-audio/{Guid.NewGuid()}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/p/{Token}/lesson-audio/{_script}", Ct)).StatusCode); // a catch-up link

        _evening.Children[0] = _evening.Children[0] with { Stopped = true };
        var stopped = (await client.GetFromJsonAsync<ParentEveningResponse>($"/api/p/{token}", Ct))!;
        Assert.Null(stopped.LessonAudio);
    }

    [Fact]
    public async Task Todays_activity_steps_play_after_the_disclosure_through_the_token_and_only_this_messages_clips()
    {
        // T-120: the steps of an approved today's message are voiced, for a parent who reads little.
        const string token = "ActivityAudioTokenTodayA";
        var wording = DisclosureWording.Load(Path.Combine(AppContext.BaseDirectory, DisclosureWording.File));
        var disclosure = await new DisclosureClips(new FakeTextToSpeech(), _audio, wording).GetOrMakeAsync("te", Ct);
        var steps = await _audio.SaveSharedAsync(AudioKind.Lesson, "te", "steps-hash", FakeTextToSpeech.Silence(12), Ct, transcript: "75 మరియు 57.");
        _evening.TodaysMessage = new ParentTodaysMessage("భావన", ["75 మరియు 57."], null, null, null);
        _evening.ActivityAudio = new ParentLessonAudio(steps.Id, steps.Seconds, "75 మరియు 57.");
        _evening.Messages.Add((Friday, new NewEveningMessage(
            Ravi, TemplateId, Guid.NewGuid(), "te", new SlotValues("", ""), token, _clock.Now, _clock.Now.AddDays(14), null, Guid.NewGuid())));
        await using var factory = Create();
        using var client = factory.CreateHttpsClient();

        var page = (await client.GetFromJsonAsync<ParentEveningResponse>($"/api/p/{token}", Ct))!;

        Assert.Null(page.LessonAudio); // no concept clip on this message: the activity still plays
        var audio = page.ActivityAudio!;
        Assert.Equal([AudioKind.Disclosure, AudioKind.Script], audio.Segments.Select(x => x.Kind));
        Assert.Equal([$"/api/p/{token}/lesson-audio/{disclosure.Id}", $"/api/p/{token}/lesson-audio/{steps.Id}"], audio.Segments.Select(x => x.Url));
        Assert.Equal("75 మరియు 57.", audio.Transcript);
        foreach (var segment in audio.Segments)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(segment.Url, Ct)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/p/{token}/lesson-audio/{_script}", Ct)).StatusCode);
        _evening.Children[0] = _evening.Children[0] with { Stopped = true };
        Assert.Null((await client.GetFromJsonAsync<ParentEveningResponse>($"/api/p/{token}", Ct))!.ActivityAudio);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/p/{token}/lesson-audio/{steps.Id}", Ct)).StatusCode);
    }

    private ParentCatchUpRecord Record() => new(
        _assignmentId,
        Ravi,
        Guid.NewGuid(),
        "Ravi",
        "Shobha",
        "te",
        PackageStatus.Sent,
        ScriptVersion: 2,
        ApprovedScriptVersion: 2,
        ["M3.SUB.BORROW"],
        "ఈ రోజు పాఠం …",
        ["ಕಳೆ", "ದಶಕ"],
        new ActivityData("M3.SUB.BORROW", "sub", "43 − 18", [43, 18], 25, "ఒక కట్ట విప్పు.", "సీసా మూతలు వాడండి."),
        new CheckData("M3.SUB.BORROW", "sub", "52 − 27", [35, 25, 15], CorrectIndex: 1, Answer: 25, "సరైన బొమ్మను నొక్కు"),
        new AudioSegments(
            [
                new AudioSegment(AudioKind.Disclosure, AudioSegments.Url(_disclosure), 4),
                new AudioSegment(AudioKind.Script, AudioSegments.Url(_script), 50),
            ],
            54, 150_000, "ఇది మీ బిడ్డ టీచర్ పంపిన పాఠం."),
        ExpiresAt: _clock.Now.AddDays(14),
        Stopped: false,
        Attempts: 0);

    private ApiFactory Create() =>
        FakeApi.Create(services =>
        {
            services.AddSingleton<IParentStore>(_parents);
            services.AddSingleton<IEveningStore>(_evening);
            services.AddSingleton<ILlmClient>(new ThrowingLlmClient()); // no AI anywhere on the family's side
            services.AddSingleton<IAudioStore>(_audio);
            services.AddSingleton(new BuiltInCurriculum(A3ValidatorTests.Book));
            services.AddSingleton<TimeProvider>(_clock);
        });
}
