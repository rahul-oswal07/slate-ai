using Microsoft.AspNetCore.Http.HttpResults;
using SlateAi.Api.Curriculum;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Audio;
using SlateAi.Api.Features.CatchUps;
using SlateAi.Api.Features.EveningMessages;
using SlateAi.Api.Features.WeeklyStar;

namespace SlateAi.Api.Features.Parent;

/// <summary>
/// The family's side (P1–P4, FR-10, FR-11, FR-19, FR-21): the page behind a link token, the picture answer, the
/// reason for absence and stop / restart. No sign-in: the 128-bit token is the key. Nothing here calls an LLM; a lesson is shown only from a
/// catch-up she approved (guardrail 3).
/// </summary>
public static class ParentEndpoints
{
    public static IServiceCollection AddParent(this IServiceCollection services) =>
        services.AddScoped<IParentStore, ParentStore>();

    public static IEndpointRouteBuilder MapParentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/p/{token}").AllowAnonymous().WithTags("Parent");

        group.MapGet("", GetAsync)
            .WithSummary("What a family's link opens: the catch-up (P1–P4), the evening message or the weekly star")
            .WithDescription(
                "kind \"catchUp\": the lesson only for an approved catch-up at the approved version (404 otherwise); " +
                "no lesson fields when the family stopped messages; the check's options without the correct answer. " +
                "kind \"evening\": the evening message. kind \"weeklyStar\" (T-125): the star page's message and badge " +
                "text, none when the family stopped messages. 404 if unknown; 410 once expired (14 days), with the " +
                "teacher's name and homework page for a catch-up.");

        group.MapGet("/recent", RecentAsync)
            .WithSummary("The child's recent lessons: every message of theirs whose link still opens (T-183)")
            .WithDescription(
                "Newest first: evening messages, today's messages, catch-ups and stars, each with the token of its own page. " +
                "The token decides the child. done: whether the child answered that message's question, null when it has " +
                "none (opens are never counted). Only what the pages themselves would show: a catch-up that isn't approved " +
                "is left out. 404 if unknown, 410 once this link expired, 409 when the family stopped messages.");

        group.MapGet("/audio/{clipId:guid}", GetAudioAsync)
            .WithSummary("One audio segment of the family's catch-up (Ogg Opus)")
            .WithDescription("Only the segments of this link's catch-up, while the link works. Supports range requests.");

        group.MapGet("/greeting", GetGreetingAsync)
            .WithSummary("The teacher's own greeting on an evening message (Ogg Opus)")
            .WithDescription(
                "Only for an evening-message link that is still valid and not stopped; 404 when she has not recorded " +
                "one. Supports range requests.");

        group.MapGet("/lesson-audio/{clipId:guid}", GetLessonAudioAsync)
            .WithSummary("One part of the evening message's lesson audio: the AI disclosure or the lesson (Ogg Opus)")
            .WithDescription(
                "Only for an evening-message link that is valid, not stopped and carries a lesson clip she approved; " +
                "only that message's two clips. 404 otherwise. Supports range requests.");

        group.MapPost("/answer", AnswerAsync)
            .WithSummary("The picture the child chose and submitted (P3), scored by code (FR-11)")
            .WithDescription(
                "correct → caught up, wrong → needs buddy, on the teacher's ledger. Two submits; the second replaces the " +
                "first (D-108). A third is 409, as are a stopped family, an expired link or a catch-up that isn't " +
                "approved. Replaying the same clientRequestId changes nothing. The response never says right or wrong.");

        group.MapPost("/picture", PictureAsync)
            .WithSummary("The child's submit on today's picture question (T-90): >, < or =, or for a sum one of its three numbers (D-116); scored by code")
            .WithDescription(
                "Evening links that carry today's message with its picture question only; 404 otherwise. Two submits " +
                "whatever they are; the latest is what the teacher sees (D-108). A third is 409, as are a stopped family " +
                "and an expired link. 400 for anything but >, < or =. Replaying the same clientRequestId changes nothing. " +
                "The response never says right or wrong, and the answer is never sent to the phone (guardrail 4).");

        group.MapPost("/reason", ReasonAsync)
            .WithSummary("Why the child was away, from the evening message (FR-21, D-23)")
            .WithDescription(
                "Evening-message links only (a reason belongs to one absent day); 404 for a catch-up link. One of " +
                "unwell, travelOrWork, festival, neededAtHome, other; anything else is 400. Category only. A later " +
                "tap replaces it; replaying the same clientRequestId changes nothing. 409 once the link expired or " +
                "the family stopped messages. Skipping sends nothing.");

        group.MapPost("/helpful", HelpfulAsync)
            .WithSummary("\"Was this helpful?\" on Done: yes or no (T-182)")
            .WithDescription(
                "Catch-up links and evening links that carry today's message; 404 otherwise. One answer per link: a later one " +
                "replaces it, and replaying the same clientRequestId changes nothing. 409 once the link expired, the family " +
                "stopped messages or the catch-up isn't approved. Shown only as counts per lesson. Skipping sends nothing.");

        group.MapPost("/help", HelpAsync)
            .WithSummary("\"We need help\": one of three fixed choices (T-181)")
            .WithDescription(
                "Catch-up and evening links; 404 for a star. couldntDo, audioUnclear or callMe; anything else is 400. One " +
                "choice per link: a later one replaces it, and replaying the same clientRequestId changes nothing. 410 once " +
                "the link expired; 409 when the family stopped messages or the catch-up isn't approved. Her teacher sees it " +
                "on Today and in the child's history; it never changes a level.");

        group.MapPost("/stop", StopAsync)
            .WithSummary("Stop these messages (FR-19, D-19)")
            .WithDescription(
                "Works with a catch-up, evening-message or weekly star link, also after it expired. Every send path then " +
                "refuses this child. Repeating it changes nothing.");

        group.MapPost("/restart", RestartAsync)
            .WithSummary("Start the messages again (FR-19, D-30)")
            .WithDescription("Undoes a stop. Repeating it changes nothing.");
        return app;
    }

    private static async Task<Results<Ok<ParentCatchUpResponse>, Ok<ParentEveningResponse>, Ok<ParentWeeklyStarResponse>, JsonHttpResult<ParentExpiredResponse>, NotFound, StatusCodeHttpResult>>
        GetAsync(
            string token,
            IParentStore parents,
            IEveningStore evenings,
            IWeeklyStarStore stars,
            IAudioStore audio,
            DisclosureClips disclosure,
            ICurriculumProvider curricula,
            TimeProvider clock,
            CancellationToken cancellationToken)
    {
        if (!LooksLikeToken(token))
        {
            return TypedResults.NotFound();
        }

        if (await parents.FindCatchUpAsync(token, cancellationToken) is { } record)
        {
            if (!ParentRules.CanServe(record.Status, record.ApprovedScriptVersion, record.ScriptVersion))
            {
                return TypedResults.NotFound();
            }

            var homework = Homework(record, await curricula.ForClassAsync(record.ClassId, cancellationToken));
            if (clock.GetUtcNow() >= record.ExpiresAt)
            {
                return TypedResults.Json(
                    new ParentExpiredResponse(record.Language, record.ChildName, record.TeacherName, homework),
                    statusCode: StatusCodes.Status410Gone);
            }

            if (record.Audio is { GreetingClipId: { } greetingId } made
                && await audio.GetInfoAsync(greetingId, cancellationToken) is null)
            {
                record = record with { Audio = made.WithoutGreeting() };
            }

            return TypedResults.Ok(record.Stopped
                ? new ParentCatchUpResponse(
                    record.Language, record.ChildName, record.TeacherName, true, record.Answered, record.ExpiresAt,
                    homework, null, null, null, null, record.ChoiceId, record.Locked)
                : CatchUp(token, record, homework));
        }

        if (await evenings.FindByTokenAsync(token, cancellationToken) is not { } message)
        {
            return await stars.FindByTokenAsync(token, cancellationToken) is { } star
                ? WeeklyStar(star, clock)
                : TypedResults.NotFound();
        }

        if (clock.GetUtcNow() >= message.ExpiresAt)
        {
            return TypedResults.StatusCode(StatusCodes.Status410Gone);
        }

        var text = EveningSlots.Render(message.TemplateText, message.ChildName, message.Slots).Text;
        var reason = (await parents.FindEveningAsync(token, cancellationToken))?.Reason;
        return TypedResults.Ok(new ParentEveningResponse(
            message.Date, message.Language, message.ChildName, message.TeacherName, text,
            message.Greeting is { } greeting && !message.Stopped
                ? new ParentGreetingView(GreetingUrl(token, greeting.ClipId), Math.Round(greeting.Seconds, 1))
                : null,
            message.SentAt, message.Stopped, reason,
            message.Stopped ? null : await LessonAudioAsync(token, message, message.LessonAudio, disclosure, cancellationToken),
            message.Stopped ? null : message.TodaysMessage,
            message.Stopped ? null : await LessonAudioAsync(token, message, message.ActivityAudio, disclosure, cancellationToken),
            message.Helpful, message.ExpiresAt, message.Help));
    }

    /// <summary>
    /// The weekly star page (T-125, D-118): the texts she approved, with the child's name filled in by code. Nothing else.
    /// </summary>
    private static Results<Ok<ParentCatchUpResponse>, Ok<ParentEveningResponse>, Ok<ParentWeeklyStarResponse>, JsonHttpResult<ParentExpiredResponse>, NotFound, StatusCodeHttpResult>
        WeeklyStar(WeeklyStarPageRecord star, TimeProvider clock)
    {
        if (clock.GetUtcNow() >= star.ExpiresAt)
        {
            return TypedResults.StatusCode(StatusCodes.Status410Gone);
        }

        return TypedResults.Ok(new ParentWeeklyStarResponse(
            star.Language, star.FirstName, star.TeacherName, star.WeekOf, star.Stopped,
            star.Stopped ? null : WeeklyStarWording.Fill(star.MessageText, star.FirstName),
            star.Stopped ? null : WeeklyStarWording.Fill(star.BadgeText, star.FirstName),
            star.ExpiresAt));
    }

    /// <summary>
    /// One approved clip of this message (the lesson or today's concept, T-62; today's activity steps, T-120), behind the AI
    /// disclosure. Null when there is none, or the disclosure for the family's language isn't made yet (it is made when the
    /// clip is).
    /// </summary>
    private static async Task<ParentLessonAudioView?> LessonAudioAsync(
        string token, ParentMessageRecord message, ParentLessonAudio? clip, DisclosureClips disclosure, CancellationToken cancellationToken)
    {
        if (clip is not { } lesson
            || await disclosure.FindAsync(message.Language, cancellationToken) is not { } intro
            || disclosure.Text(message.Language) is not { } introText)
        {
            return null;
        }

        AudioSegment[] segments =
        [
            new(AudioKind.Disclosure, LessonAudioUrl(token, intro.Id), Math.Round(intro.Seconds, 1)),
            new(AudioKind.Script, LessonAudioUrl(token, lesson.ClipId), Math.Round(lesson.Seconds, 1)),
        ];
        return new ParentLessonAudioView(segments, Math.Round(segments.Sum(s => s.Seconds), 1), introText, lesson.Transcript);
    }

    /// <summary>
    /// Phones and browsers keep her greeting (T-179), so the address names the clip: one she records again is a new address.
    /// </summary>
    private static string GreetingUrl(string token, Guid clipId) => $"/api/p/{token}/greeting?v={clipId.ToString("N")[..8]}";

    private static string LessonAudioUrl(string token, Guid clipId) => $"/api/p/{token}/lesson-audio/{clipId}";

    private static async Task<Results<Ok<RecentLessonsResponse>, Conflict, NotFound, StatusCodeHttpResult>> RecentAsync(
        string token, IParentStore parents, TimeProvider clock, HttpContext http, CancellationToken cancellationToken)
    {
        if (!LooksLikeToken(token) || await parents.FindFamilyLinkAsync(token, cancellationToken) is not { } link)
        {
            return TypedResults.NotFound();
        }

        // An old link must not lead to new ones: that would make it work for ever.
        var now = clock.GetUtcNow();
        if (now >= link.ExpiresAt)
        {
            return TypedResults.StatusCode(StatusCodes.Status410Gone);
        }

        if (link.Stopped)
        {
            return TypedResults.Conflict();
        }

        http.Response.Headers.CacheControl = "no-store"; // it holds the keys to the other pages
        return TypedResults.Ok(new RecentLessonsResponse(
            RecentLessons.For(await parents.SentLessonsAsync(link.ChildId, now, cancellationToken), now)));
    }

    private static async Task<Results<FileContentHttpResult, NotFound>> GetAudioAsync(
        string token,
        Guid clipId,
        HttpContext http,
        IParentStore parents,
        IAudioStore audio,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (!LooksLikeToken(token)
            || await parents.FindCatchUpAsync(token, cancellationToken) is not { } record
            || !Usable(record, clock)
            || record.Audio?.Segments.Any(s => AudioSegments.ClipId(s.Url) == clipId) != true
            || await audio.GetBytesAsync(clipId, cancellationToken) is not { } bytes)
        {
            return TypedResults.NotFound();
        }

        var contentType = await audio.GetContentTypeAsync(clipId, cancellationToken) ?? "application/octet-stream";
        http.Response.Headers.CacheControl = "private, max-age=86400";
        return TypedResults.File(bytes, contentType, enableRangeProcessing: true);
    }

    private static async Task<Results<FileContentHttpResult, NotFound>> GetGreetingAsync(
        string token,
        HttpContext http,
        IEveningStore evenings,
        IAudioStore audio,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (!LooksLikeToken(token)
            || await evenings.FindByTokenAsync(token, cancellationToken) is not { Greeting: { } greeting } message
            || message.Stopped
            || clock.GetUtcNow() >= message.ExpiresAt
            || await audio.GetBytesAsync(greeting.ClipId, cancellationToken) is not { } bytes)
        {
            return TypedResults.NotFound();
        }

        var contentType = await audio.GetContentTypeAsync(greeting.ClipId, cancellationToken) ?? "application/octet-stream";
        http.Response.Headers.CacheControl = "private, max-age=86400";
        return TypedResults.File(bytes, contentType, enableRangeProcessing: true);
    }

    private static async Task<Results<FileContentHttpResult, NotFound>> GetLessonAudioAsync(
        string token,
        Guid clipId,
        HttpContext http,
        IEveningStore evenings,
        IAudioStore audio,
        DisclosureClips disclosure,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (!LooksLikeToken(token)
            || await evenings.FindByTokenAsync(token, cancellationToken) is not { } message
            || (message.LessonAudio is null && message.ActivityAudio is null)
            || message.Stopped
            || clock.GetUtcNow() >= message.ExpiresAt)
        {
            return TypedResults.NotFound();
        }

        var intro = await disclosure.FindAsync(message.Language, cancellationToken);
        // Only this message's own clips (T-62, T-120) and the shared disclosure: never another family's audio.
        if ((clipId != message.LessonAudio?.ClipId && clipId != message.ActivityAudio?.ClipId && clipId != intro?.Id)
            || await audio.GetBytesAsync(clipId, cancellationToken) is not { } bytes)
        {
            return TypedResults.NotFound();
        }

        var contentType = await audio.GetContentTypeAsync(clipId, cancellationToken) ?? "application/octet-stream";
        http.Response.Headers.CacheControl = "private, max-age=86400";
        return TypedResults.File(bytes, contentType, enableRangeProcessing: true);
    }

    private static async Task<Results<Ok<AnswerResponse>, Conflict, NotFound, ValidationProblem>> AnswerAsync(
        string token,
        AnswerRequest request,
        IParentStore parents,
        TimeProvider clock,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["clientRequestId"] = ["Required."],
            });
        }

        if (!LooksLikeToken(token) || await parents.FindCatchUpAsync(token, cancellationToken) is not { } record)
        {
            return TypedResults.NotFound();
        }

        if (!Usable(record, clock))
        {
            return TypedResults.Conflict();
        }

        if (AnswerScoring.Score(record.Check, request.ChoiceId) is not { } score)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["choiceId"] = [$"Must be 0 to {record.Check.Options.Count - 1}."],
            });
        }

        var attempts = await parents.SaveAnswerAsync(
            new CheckResponse
            {
                AssignmentId = record.AssignmentId,
                ChoiceId = request.ChoiceId,
                Correct = score.Correct,
                Outcome = score.Outcome,
                ClientRequestId = request.ClientRequestId,
                AnsweredAt = clock.GetUtcNow(),
            },
            cancellationToken);
        if (attempts is not { } count)
        {
            return TypedResults.Conflict();
        }

        loggers.CreateLogger(typeof(ParentEndpoints)).LogInformation(
            "Check answered for assignment {AssignmentId} (submit {Attempt}): {Outcome}", record.AssignmentId, count, score.Outcome);
        return TypedResults.Ok(new AnswerResponse(count, count >= ParentRules.MaxAnswers));
    }

    private static async Task<Results<Ok<ReasonResponse>, Conflict, NotFound, ValidationProblem>> ReasonAsync(
        string token,
        ReasonRequest request,
        IParentStore parents,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty || !ReasonCategory.All.Contains(request.Category ?? ""))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [request.ClientRequestId == Guid.Empty ? "clientRequestId" : "category"] =
                    [request.ClientRequestId == Guid.Empty ? "Required." : $"Must be one of {string.Join(", ", ReasonCategory.All)}."],
            });
        }

        if (!LooksLikeToken(token) || await parents.FindEveningAsync(token, cancellationToken) is not { } link)
        {
            return TypedResults.NotFound();
        }

        var now = clock.GetUtcNow();
        if (now >= link.ExpiresAt || link.Stopped)
        {
            return TypedResults.Conflict();
        }

        await parents.SaveReasonAsync(
            new AbsenceReason
            {
                Id = Guid.NewGuid(),
                ClassId = link.ClassId,
                ChildId = link.ChildId,
                Date = link.Date,
                Category = request.Category!,
                CreatedAt = now,
                UpdatedAt = now,
            },
            request.ClientRequestId,
            cancellationToken);
        return TypedResults.Ok(new ReasonResponse(request.Category!));
    }

    private static async Task<Results<Ok<HelpfulResponse>, Conflict, NotFound, ValidationProblem>> HelpfulAsync(
        string token,
        HelpfulRequest request,
        IParentStore parents,
        IEveningStore evenings,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty || request.Helpful is not { } helpful)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [request.ClientRequestId == Guid.Empty ? "clientRequestId" : "helpful"] = ["Required."],
            });
        }

        if (!LooksLikeToken(token))
        {
            return TypedResults.NotFound();
        }

        var now = clock.GetUtcNow();
        bool open;
        if (await parents.FindCatchUpAsync(token, cancellationToken) is { } record)
        {
            open = Usable(record, clock);
        }
        else if (await evenings.FindByTokenAsync(token, cancellationToken) is { TodaysMessage: not null } message)
        {
            open = !message.Stopped && now < message.ExpiresAt;
        }
        else
        {
            return TypedResults.NotFound();
        }

        return open
            ? TypedResults.Ok(new HelpfulResponse(
                await parents.SaveHelpfulAsync(token, helpful, request.ClientRequestId, now, cancellationToken)))
            : TypedResults.Conflict();
    }

    private static async Task<Results<Ok<HelpResponse>, Conflict, NotFound, StatusCodeHttpResult, ValidationProblem>> HelpAsync(
        string token,
        HelpRequest request,
        IParentStore parents,
        IEveningStore evenings,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty || request.Choice is not { } choice || !HelpChoice.All.Contains(choice))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [request.ClientRequestId == Guid.Empty ? "clientRequestId" : "choice"] =
                    [request.ClientRequestId == Guid.Empty ? "Required." : $"Must be one of {string.Join(", ", HelpChoice.All)}."],
            });
        }

        if (!LooksLikeToken(token))
        {
            return TypedResults.NotFound();
        }

        DateTimeOffset expiresAt;
        bool open;
        if (await parents.FindCatchUpAsync(token, cancellationToken) is { } record)
        {
            (expiresAt, open) = (record.ExpiresAt, Usable(record, clock));
        }
        else if (await evenings.FindByTokenAsync(token, cancellationToken) is { } message)
        {
            (expiresAt, open) = (message.ExpiresAt, !message.Stopped);
        }
        else
        {
            return TypedResults.NotFound();
        }

        var now = clock.GetUtcNow();
        if (now >= expiresAt)
        {
            return TypedResults.StatusCode(StatusCodes.Status410Gone);
        }

        return open
            ? TypedResults.Ok(new HelpResponse(
                await parents.SaveHelpAsync(token, choice, request.ClientRequestId, now, cancellationToken)))
            : TypedResults.Conflict();
    }

    private static Task<Results<Ok<StopResponse>, NotFound, ValidationProblem>> StopAsync(
        string token, StopRequest request, IParentStore parents, TimeProvider clock, CancellationToken cancellationToken) =>
        SetStoppedAsync(token, request, stopped: true, parents, clock, cancellationToken);

    private static Task<Results<Ok<StopResponse>, NotFound, ValidationProblem>> RestartAsync(
        string token, StopRequest request, IParentStore parents, TimeProvider clock, CancellationToken cancellationToken) =>
        SetStoppedAsync(token, request, stopped: false, parents, clock, cancellationToken);

    private static async Task<Results<Ok<StopResponse>, NotFound, ValidationProblem>> SetStoppedAsync(
        string token, StopRequest request, bool stopped, IParentStore parents, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["clientRequestId"] = ["Required."],
            });
        }

        // Expired links still work: a family must always be able to stop (and undo it).
        if (!LooksLikeToken(token) || await parents.FindChildAsync(token, cancellationToken) is not { } childId)
        {
            return TypedResults.NotFound();
        }

        await parents.SetStoppedAsync(childId, stopped, clock.GetUtcNow(), cancellationToken);
        return TypedResults.Ok(new StopResponse(stopped));
    }

    private static ParentCatchUpResponse CatchUp(string token, ParentCatchUpRecord record, TextbookPage? homework)
    {
        var audio = record.Audio is { } segments
            ? new ParentAudio(
                segments.Segments
                    .Select(s => new ParentAudioSegment(s.Kind, $"/api/p/{token}/audio/{AudioSegments.ClipId(s.Url)}", s.Seconds))
                    .ToList(),
                segments.TotalSeconds)
            : null;
        var activity = record.Activity;
        var check = record.Check;
        // Only what she approved at this version: the record is served only then (CanServe), and removed sections stay out.
        var (video, note) = CatchUpRevision.ForFamily(record.VideoUrl, record.TeacherNote, record.RemovedSections ?? []);
        return new ParentCatchUpResponse(
            record.Language,
            record.ChildName,
            record.TeacherName,
            false,
            record.Answered,
            record.ExpiresAt,
            homework,
            audio,
            new ParentTranscript(record.Audio?.DisclosureText ?? "", record.Script ?? "", record.KeyWordsKn),
            new ParentActivity(activity.Question, activity.Numbers.FirstOrDefault(), activity.Instruction, activity.ObjectOption),
            new ParentCheck(check.Question, check.Prompt, check.Options.Select((n, i) => new ParentOption(i, n)).ToList()),
            record.ChoiceId,
            record.Locked,
            note,
            video,
            record.Helpful,
            record.Help);
    }

    /// <summary>The link may show its lesson and take an answer: approved, not expired, not stopped.</summary>
    private static bool Usable(ParentCatchUpRecord record, TimeProvider clock) =>
        ParentRules.CanServe(record.Status, record.ApprovedScriptVersion, record.ScriptVersion)
        && clock.GetUtcNow() < record.ExpiresAt
        && !record.Stopped;

    /// <summary>Homework is the first target's textbook page: the one the check tests (D-22).</summary>
    private static TextbookPage? Homework(ParentCatchUpRecord record, CurriculumGraph curriculum) =>
        record.TargetIds.Count > 0 ? curriculum.Get(record.TargetIds[0])?.TextbookPage : null;

    /// <summary>Segment URLs are <c>/api/audio/{id}</c>.</summary>
    /// <summary>Tokens are 22 URL-safe characters; anything far off is not worth a query.</summary>
    private static async Task<Results<Ok<PictureAnswerResponse>, Conflict, NotFound, ValidationProblem>> PictureAsync(
        string token,
        PictureAnswerRequest request,
        IEveningStore evenings,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["clientRequestId"] = ["Required."] });
        }

        if (!LooksLikeToken(token)
            || await evenings.FindByTokenAsync(token, cancellationToken) is not { TodaysMessage.Picture: { } picture, PictureAnswer: not null } message)
        {
            return TypedResults.NotFound();
        }

        // Compare: one of the three signs. A sum (D-116): one of the three numbers it showed, as text ("686").
        var choices = picture.Options is { Count: > 0 } options
            ? options.Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray()
            : TodaysMessage.TodaysLevel.Signs;
        if (!choices.Contains(request.Sign))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["sign"] = [picture.Options is { Count: > 0 } ? $"Use one of {string.Join(", ", choices)}." : "Use >, < or =."],
            });
        }

        var now = clock.GetUtcNow();
        if (message.Stopped || now >= message.ExpiresAt
            || await evenings.SavePictureAnswerAsync(token, request.ClientRequestId, request.Sign, now, cancellationToken)
                is not var (first, second))
        {
            return TypedResults.Conflict();
        }

        return TypedResults.Ok(new PictureAnswerResponse(second is null ? 1 : 2, TodaysMessage.TodaysLevel.Locked(first, second)));
    }

    private static bool LooksLikeToken(string token) => token.Length is >= 16 and <= 30;
}
