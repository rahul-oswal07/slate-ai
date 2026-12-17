using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Ai;
using SlateAi.Api.Curriculum;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.EveningMessages;
using SlateAi.Api.Features.Lessons;
using SlateAi.Api.Features.Lessons.Voice;
using SlateAi.Api.Features.TodaysMessage;
using SlateAi.Api.Tests.Features.EveningMessages;
using SlateAi.Api.Tests.Features.TodaysMessage;
using SlateAi.Api.Tests.Infrastructure;
using SlateAi.Api.Tests.Features.Attendance;

namespace SlateAi.Api.Tests.Features.Lessons.Voice;

/// <summary>Upload → background worker → fake Sarvam + fake Claude (Ai:Provider=Fake) → stored match.</summary>
public sealed class VoiceUploadEndpointTests
{
    private static readonly Guid ClassId = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 10, 22);
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly string DayUrl = $"/api/classes/{ClassId}/lessons/{Today:yyyy-MM-dd}";

    // The fake Claude picks the first ID in the enum, with confidence 0.9.
    private static readonly CurriculumGraph Book = new(
        new[] { "M3.ADD.CARRY", "M3.SUB.NOBORROW" }.Select((id, i) => new Competency(id, "ಕ", id, [], null, 5, i, [], null)));

    private readonly FakeLessonStore _store = new();
    private readonly FakeAiCallStore _aiCalls = new();
    private readonly FakeTodaysMessageStore _todays = new();
    private readonly FakeEveningStore _evening = new(ClassId, Guid.NewGuid());
    private readonly MovableClock _clock = new() { Now = SchoolClock.At(Today, new TimeOnly(11, 0)) };

    [Fact]
    public async Task Accepts_at_once_then_the_worker_maps_the_note()
    {
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);

        var response = await UploadAsync(client, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("processing", (await response.Content.ReadFromJsonAsync<LessonDayResponse>(Ct))!.Lesson!.Status);
        var day = await WaitForMatchAsync(client);
        Assert.Equal("mapped", day.Lesson!.Status);
        Assert.Equal(["M3.ADD.CARRY"], day.Lesson.CompetencyIds);
        Assert.Equal("voice", day.Lesson.Source);
        Assert.Contains(_aiCalls.Calls, c => c.Purpose == "a1-lesson-mapping" && c.Verdict == "valid");
        Assert.Contains(_aiCalls.Calls, c => c.Purpose == "stt");
    }

    [Fact]
    public async Task The_202_says_processing_even_when_the_worker_has_already_mapped_the_note()
    {
        // T-124: CI once saw "mapped" here. The reply must describe the upload it accepted, not wherever the background
        // mapper has got to. Every read waits (up to a second) for the worker to finish, so a reply built after the job
        // is queued always sees "mapped".
        _store.BeforeGetDay = async () =>
        {
            for (var i = 0; i < 100 && _store.Day(Today)?.Status == LessonValues.Processing; i++)
            {
                await Task.Delay(10, Ct);
            }
        };
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);

        var response = await UploadAsync(client, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("processing", (await response.Content.ReadFromJsonAsync<LessonDayResponse>(Ct))!.Lesson!.Status);
    }

    [Fact]
    public async Task A_replay_is_not_processed_twice()
    {
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);
        var requestId = Guid.NewGuid();

        await UploadAsync(client, requestId);
        await WaitForMatchAsync(client);
        var replay = await UploadAsync(client, requestId);

        Assert.Equal(HttpStatusCode.Accepted, replay.StatusCode);
        Assert.Equal(1, _store.Starts);
        Assert.Equal("mapped", (await replay.Content.ReadFromJsonAsync<LessonDayResponse>(Ct))!.Lesson!.Status);
    }

    [Fact]
    public async Task A_new_note_before_confirming_replaces_the_first_and_its_match()
    {
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);
        await UploadAsync(client, Guid.NewGuid());
        await WaitForMatchAsync(client);
        _clock.Now = _clock.Now.AddMinutes(1);

        var again = await UploadAsync(client, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Accepted, again.StatusCode);
        Assert.Equal(2, _store.Starts);
        Assert.Equal(_clock.Now, _store.Day(Today)!.MappingStartedAt);
        Assert.Equal("mapped", (await WaitForMatchAsync(client)).Lesson!.Status);
    }

    [Fact]
    public async Task After_confirming_a_new_note_replaces_the_lesson_while_todays_message_is_not_approved()
    {
        // D-104: the lesson is unconfirmed until she confirms the new match.
        await ConfirmAsync();
        AddTodays(TodaysMessageStatus.Ready, approvedVersion: null);
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);

        var response = await UploadAsync(client, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("processing", (await response.Content.ReadFromJsonAsync<LessonDayResponse>(Ct))!.Lesson!.Status);
    }

    [Fact]
    public async Task After_confirming_a_new_note_replaces_the_lesson_on_a_day_without_todays_message_before_the_send()
    {
        await ConfirmAsync();
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);

        var response = await UploadAsync(client, Guid.NewGuid());

        // The 202's body, not the store: the background mapper may already have moved the store on to "mapped".
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(LessonValues.Processing, (await response.Content.ReadFromJsonAsync<LessonDayResponse>(Ct))!.Lesson!.Status);
        Assert.Equal("mapped", (await WaitForMatchAsync(client)).Lesson!.Status);
    }

    [Fact]
    public async Task No_new_note_once_todays_message_is_approved()
    {
        await ConfirmAsync();
        AddTodays(TodaysMessageStatus.Approved, approvedVersion: 1);
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);

        Assert.Equal(HttpStatusCode.Conflict, (await UploadAsync(client, Guid.NewGuid())).StatusCode);
        Assert.Equal(LessonValues.Confirmed, _store.Day(Today)!.Status);
    }

    [Fact]
    public async Task No_new_note_once_todays_message_has_gone()
    {
        await ConfirmAsync();
        var row = AddTodays(TodaysMessageStatus.Approved, approvedVersion: 1);
        _todays.IsSent = id => id == row.Id;
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);

        Assert.Equal(HttpStatusCode.Conflict, (await UploadAsync(client, Guid.NewGuid())).StatusCode);
    }

    [Fact]
    public async Task No_new_note_once_tonights_message_has_gone_on_a_day_without_todays_message()
    {
        await ConfirmAsync();
        _evening.Messages.Add((Today, new NewEveningMessage(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "kn", new SlotValues("x", "y"), "tok", _clock.Now, _clock.Now.AddDays(7))));
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);

        Assert.Equal(HttpStatusCode.Conflict, (await UploadAsync(client, Guid.NewGuid())).StatusCode);
        Assert.Equal(LessonValues.Confirmed, _store.Day(Today)!.Status);
    }

    private Task ConfirmAsync() =>
        _store.SaveConfirmedAsync(ClassId, Guid.NewGuid(), Today, ["M3.SUB.NOBORROW"], "picked", null, Ct);

    private TodaysMessageRow AddTodays(string status, int? approvedVersion)
    {
        var row = new TodaysMessageRow(
            Guid.NewGuid(), ClassId, Today, ["M3.SUB.NOBORROW"], status, 1, approvedVersion, null, "valid", null, _clock.Now, false);
        _todays.Rows.Add(row);
        return row;
    }

    [Fact]
    public async Task Confirming_a_voice_match_keeps_source_voice()
    {
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);
        await UploadAsync(client, Guid.NewGuid());
        await WaitForMatchAsync(client);

        var confirmed = await client.PutAsJsonAsync(
            DayUrl, new SaveLessonRequest(Guid.NewGuid(), ["M3.ADD.CARRY"], "voice"), Ct);

        var day = await confirmed.Content.ReadFromJsonAsync<LessonDayResponse>(Ct);
        Assert.Equal("confirmed", day!.Lesson!.Status);
        Assert.Equal("voice", day.Lesson.Source);
    }

    [Fact]
    public async Task Her_correction_of_the_match_is_saved_once_as_an_eval_case_without_names()
    {
        // T-102: the fake Claude matches M3.ADD.CARRY; she picks another lesson instead. The phone's outbox may send it twice.
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);
        await UploadAsync(client, Guid.NewGuid());
        var match = (await WaitForMatchAsync(client)).Lesson!;
        var confirm = new SaveLessonRequest(Guid.NewGuid(), ["M3.SUB.NOBORROW"], "picked");

        await client.PutAsJsonAsync(DayUrl, confirm, Ct);
        await client.PutAsJsonAsync(DayUrl, confirm, Ct);
        using var admin = factory.CreateAdminClient();
        var listed = await admin.GetAsync("/api/admin/lesson-feedback", Ct);

        var saved = Assert.Single(_store.Feedback).Feedback;
        Assert.Equal(["M3.ADD.CARRY"], saved.MatchedCompetencyIds);
        Assert.Equal(["M3.SUB.NOBORROW"], saved.ChosenCompetencyIds);
        Assert.Equal(LessonFeedbackBuilder.Replaced, saved.Outcome);
        Assert.Equal("picked", saved.ConfirmedVia);
        Assert.Equal(0.9, saved.Confidence);
        Assert.Equal(match.SummaryKn, saved.SummaryKn);
        Assert.Equal("no-store", listed.Headers.CacheControl?.ToString());
        var json = await listed.Content.ReadAsStringAsync(Ct);
        var @case = Assert.Single((await listed.Content.ReadFromJsonAsync<LessonFeedbackCases>(Ct))!.Cases);
        Assert.Equal("M3.SUB.NOBORROW", @case.Expected);
        Assert.Empty(@case.AlsoAcceptable);
        Assert.Equal(["M3.ADD.CARRY"], @case.Matched);
        Assert.Equal(match.SummaryKn, @case.Transcript);
        Assert.Equal(Today, @case.Date);
        Assert.All(_store.Names.Children.Append(_store.Names.Teacher!), name => Assert.DoesNotContain(name, json));
    }

    [Fact]
    public async Task Confirming_the_match_as_offered_is_saved_as_accepted()
    {
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);
        await UploadAsync(client, Guid.NewGuid());
        await WaitForMatchAsync(client);

        await client.PutAsJsonAsync(DayUrl, new SaveLessonRequest(Guid.NewGuid(), ["M3.ADD.CARRY"], "voice"), Ct);

        var saved = Assert.Single(_store.Feedback).Feedback;
        Assert.Equal(LessonFeedbackBuilder.Accepted, saved.Outcome);
        Assert.Equal(["M3.ADD.CARRY"], saved.ChosenCompetencyIds);
    }

    [Fact]
    public async Task A_change_after_confirming_corrects_the_notes_case_so_there_is_still_one()
    {
        // T-190: she confirmed A1's match, then saw it was wrong. Two cases for one note would contradict each other.
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);
        await UploadAsync(client, Guid.NewGuid());
        var match = (await WaitForMatchAsync(client)).Lesson!;
        await client.PutAsJsonAsync(DayUrl, new SaveLessonRequest(Guid.NewGuid(), ["M3.ADD.CARRY"], "voice"), Ct);
        var id = _store.Feedback.Single().Id;

        var change = new SaveLessonRequest(Guid.NewGuid(), ["M3.SUB.NOBORROW"], "picked");
        await client.PutAsJsonAsync(DayUrl, change, Ct);
        await client.PutAsJsonAsync(DayUrl, change, Ct);

        var saved = Assert.Single(_store.Feedback);
        Assert.Equal(id, saved.Id);
        Assert.Equal((LessonFeedbackBuilder.Replaced, "picked"), (saved.Feedback.Outcome, saved.Feedback.ConfirmedVia));
        Assert.Equal(["M3.ADD.CARRY"], saved.Feedback.MatchedCompetencyIds);
        Assert.Equal(["M3.SUB.NOBORROW"], saved.Feedback.ChosenCompetencyIds);
        Assert.Equal((0.9, match.SummaryKn), (saved.Feedback.Confidence, saved.Feedback.SummaryKn));
    }

    [Fact]
    public async Task A_change_after_a_note_that_matched_nothing_saves_no_case()
    {
        await _store.StartVoiceAsync(ClassId, Guid.NewGuid(), Today, _clock.Now, false, Ct);
        await _store.SaveMappingAsync(ClassId, Today, _clock.Now, A1Validator.Unclear("fallback:no-speech"), Ct);
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);

        await client.PutAsJsonAsync(DayUrl, new SaveLessonRequest(Guid.NewGuid(), ["M3.ADD.CARRY"], "picked"), Ct);
        await client.PutAsJsonAsync(DayUrl, new SaveLessonRequest(Guid.NewGuid(), ["M3.SUB.NOBORROW"], "picked"), Ct);

        Assert.Empty(_store.Feedback);
    }

    [Fact]
    public async Task A_note_stuck_in_processing_reads_as_unclear()
    {
        await _store.StartVoiceAsync(ClassId, Guid.NewGuid(), Today, _clock.Now.AddMinutes(-3), false, Ct);
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);

        var day = await client.GetFromJsonAsync<LessonDayResponse>(DayUrl, Ct);

        Assert.Equal("unclear", day!.Lesson!.Status);
    }

    [Fact]
    public async Task Rejects_bad_uploads()
    {
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);
        using var other = factory.CreateTeacherClient(Guid.NewGuid());

        Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(client, Guid.Empty)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(client, Guid.NewGuid(), bytes: 0)).StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge,
            (await UploadAsync(client, Guid.NewGuid(), bytes: 1024 * 1024 + 1)).StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType,
            (await UploadAsync(client, Guid.NewGuid(), contentType: "text/plain")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await UploadAsync(other, Guid.NewGuid())).StatusCode);
        Assert.Equal(0, _store.Starts);
    }

    [Fact]
    public async Task A_photo_alone_is_matched_without_speech_to_text()
    {
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);

        var response = await UploadAsync(client, Guid.NewGuid(), bytes: null, photoBytes: 4096);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var day = await WaitForMatchAsync(client);
        Assert.Equal("mapped", day.Lesson!.Status);
        Assert.Contains(_aiCalls.Calls, c => c.Purpose == "a1-lesson-mapping" && c.Verdict == "valid");
        Assert.DoesNotContain(_aiCalls.Calls, c => c.Purpose == "stt");
    }

    [Fact]
    public async Task A_note_with_a_photo_is_accepted_once()
    {
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);
        var requestId = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Accepted, (await UploadAsync(client, requestId, photoBytes: 4096)).StatusCode);
        Assert.Equal("mapped", (await WaitForMatchAsync(client)).Lesson!.Status);
        Assert.Equal(HttpStatusCode.Accepted, (await UploadAsync(client, requestId, photoBytes: 4096)).StatusCode);
        Assert.Equal(1, _store.Starts);
    }

    [Fact]
    public async Task Rejects_bad_photos()
    {
        await using var factory = Create();
        using var client = factory.CreateTeacherClient(ClassId);

        Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(client, Guid.NewGuid(), bytes: null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(client, Guid.NewGuid(), bytes: null, photoBytes: 0)).StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge,
            (await UploadAsync(client, Guid.NewGuid(), bytes: null, photoBytes: 2 * 1024 * 1024 + 1)).StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType,
            (await UploadAsync(client, Guid.NewGuid(), bytes: null, photoBytes: 4096, photoType: "image/gif")).StatusCode);
        Assert.Equal(0, _store.Starts);
    }

    private ApiFactory Create() =>
        FakeApi.Create(services =>
        {
            services.AddSingleton<ILessonStore>(_store);
            services.AddSingleton<IAiCallStore>(_aiCalls);
            services.AddSingleton<ITodaysMessageStore>(_todays);
            services.AddSingleton<IEveningStore>(_evening);
            // Confirming any lesson now checks who is due today's message (T-139): an empty register, nobody due.
            services.AddSingleton<IAttendanceStore>(new FakeAttendanceStore(ClassId, []));
            services.AddSingleton(new BuiltInCurriculum(Book));
            services.AddSingleton<TimeProvider>(_clock);
        });

    /// <param name="bytes">Audio size; null sends no audio part.</param>
    /// <param name="photoBytes">Photo size; null sends no photo part.</param>
    private static async Task<HttpResponseMessage> UploadAsync(
        HttpClient client,
        Guid requestId,
        int? bytes = 2048,
        string contentType = "audio/webm",
        int? photoBytes = null,
        string photoType = "image/jpeg")
    {
        using var form = new MultipartFormDataContent();
        if (bytes is { } size)
        {
            var file = new ByteArrayContent(new byte[size]);
            file.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
            form.Add(file, "file", "note.webm");
        }

        if (photoBytes is { } photoSize)
        {
            var photo = new ByteArrayContent(new byte[photoSize]);
            photo.Headers.ContentType = MediaTypeHeaderValue.Parse(photoType);
            form.Add(photo, "photo", "page.jpg");
        }

        form.Add(new StringContent(requestId.ToString()), "clientRequestId");
        return await client.PostAsync($"{DayUrl}/audio", form, Ct);
    }

    private static async Task<LessonDayResponse> WaitForMatchAsync(HttpClient client)
    {
        for (var i = 0; i < 100; i++)
        {
            var day = await client.GetFromJsonAsync<LessonDayResponse>(DayUrl, Ct);
            if (day!.Lesson?.Status is not (null or "processing"))
            {
                return day;
            }

            await Task.Delay(50, Ct);
        }

        throw new TimeoutException("The worker never finished the note.");
    }
}
