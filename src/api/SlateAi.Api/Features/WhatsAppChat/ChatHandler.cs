using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.Delivery;
using SlateAi.Api.Features.Parent;
using SlateAi.Api.Speech;

namespace SlateAi.Api.Features.WhatsAppChat;

/// <summary>What the webhook did with one message; logged with the hashed message ID, and returned for tests.</summary>
public static class ChatOutcome
{
    public const string Duplicate = "duplicate";
    public const string LessonSent = "lesson-sent";
    public const string PictureSaved = "picture";
    public const string ReasonSaved = "reason";
    public const string StopSaved = "stop";
    public const string StartSaved = "start";

    /// <summary>START from a family that isn't sent anything: no consent, or it stopped again after that START.</summary>
    public const string StartRefused = "start-refused";
    /// <summary>They wrote something nobody reads, and were told so (T-207).</summary>
    public const string NotReadSaid = "not-read-said";
    public const string UnknownToken = "unknown-token";
    public const string UnknownSender = "unknown-sender";
    public const string NotApproved = "not-approved";
    public const string WindowClosed = "window-closed";
    public const string BadChoice = "bad-choice";
    public const string Ignored = "ignored";
}

/// <summary>
/// WhatsApp media IDs of uploaded voice notes by their clips (T-106): each clip (or joined pair) is uploaded once per
/// lesson and language and its ID reused for every family. Kept in memory, 29 days (Meta keeps media 30): after a restart
/// a clip is uploaded once more.
/// </summary>
public sealed class WhatsAppMediaCache
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(29);

    private readonly ConcurrentDictionary<string, (string MediaId, DateTimeOffset UploadedAt)> _ids = new();

    public string? Get(string key, DateTimeOffset now) =>
        _ids.TryGetValue(key, out var entry) && now < entry.UploadedAt + Lifetime ? entry.MediaId : null;

    public void Set(string key, string mediaId, DateTimeOffset now) => _ids[key] = (mediaId, now);
}

/// <summary>
/// Handles one family message from the webhook (T-106). Each event is handled once (by its wamid). "Send it here" sends
/// today's message into the chat, only when it is approved at its current version (guardrail 3), consent is yes, the
/// family hasn't stopped and the link hasn't expired; a picture tap or reason is saved as on the family page; STOP stops
/// the family's messages and START undoes it; anything else they write gets one fixed reply a day (T-207). Only a tap from one of the family's saved numbers counts. Nothing is sent once the 24-hour
/// window has closed. Logs IDs and codes only: never a name, number or text.
/// </summary>
public sealed class ChatHandler(
    IWhatsAppChatStore store,
    WhatsAppClient client,
    WhatsAppMediaCache media,
    ChatWording wording,
    IOptions<WhatsAppOptions> options,
    TimeProvider clock,
    ILogger<ChatHandler> logger)
{
    public async Task<string> HandleAsync(InboundMessage inbound, CancellationToken cancellationToken)
    {
        var eventId = ProviderMessageIds.Hash(inbound.Id);
        string outcome;
        if (!await store.TryRecordEventAsync(EventGuid("event", inbound.Id), clock.GetUtcNow(), cancellationToken))
        {
            outcome = ChatOutcome.Duplicate;
        }
        else if (ChatReplyIds.Parse(inbound.ReplyId) is { } reply)
        {
            // Switched off (T-200: the webhook also runs for statuses), only STOP and START count.
            outcome = !options.Value.ChatLesson.Enabled ? ChatOutcome.Ignored : reply.Kind switch
            {
                ChatReplyIds.Lesson => await LessonAsync(inbound, reply.Token, eventId, cancellationToken),
                ChatReplyIds.Picture => await PictureAsync(inbound, reply.Token, reply.Value, eventId, cancellationToken),
                _ => await ReasonAsync(inbound, reply.Token, reply.Value, eventId, cancellationToken),
            };
        }
        else
        {
            outcome = wording.IsStop(inbound.Text) ? await StopAsync(inbound, eventId, cancellationToken)
                : wording.IsStart(inbound.Text) ? await StartAsync(inbound, eventId, cancellationToken)
                : inbound.Written ? await NotReadAsync(inbound, eventId, cancellationToken)
                : ChatOutcome.Ignored;
        }

        logger.LogInformation("WhatsApp event {EventId}: {Outcome}", eventId, outcome);
        return outcome;
    }

    /// <summary>A stable ID for one use of one wamid (the event itself, its picture submit), for <c>ProcessedRequests</c>.</summary>
    public static Guid EventGuid(string purpose, string messageId) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"whatsapp:{purpose}:{messageId}")).AsSpan(0, 16));

    private async Task<string> LessonAsync(InboundMessage inbound, string token, string eventId, CancellationToken cancellationToken)
    {
        var (lesson, problem) = await FindAsync(inbound, token, cancellationToken);
        if (lesson is null)
        {
            return problem;
        }

        var now = clock.GetUtcNow();
        if (!lesson.TodaysApproved || lesson.Todays is null)
        {
            return ChatOutcome.NotApproved;
        }

        if (DeliveryRules.Block(lesson.Consent, lesson.Stopped, lesson.ExpiresAt, now) is { } blocked)
        {
            return blocked;
        }

        if (!ChatLessonPlan.WindowOpen(inbound.Timestamp, now))
        {
            return ChatOutcome.WindowClosed;
        }

        if (wording.For(lesson.Language) is not { } words)
        {
            return ChatOutcome.Ignored;
        }

        var plan = ChatLessonPlan.Lesson(lesson, token, words, options.Value.ChatLesson.JoinDisclosure);
        await SendAsync(inbound, plan, eventId, cancellationToken);
        return ChatOutcome.LessonSent;
    }

    private async Task<string> PictureAsync(
        InboundMessage inbound, string token, string choice, string eventId, CancellationToken cancellationToken)
    {
        var (lesson, problem) = await FindAsync(inbound, token, cancellationToken);
        if (lesson is null)
        {
            return problem;
        }

        if (lesson is not { Todays.Picture: { } picture, PictureAnswer: not null })
        {
            return ChatOutcome.UnknownToken;
        }

        if (!ChatLessonPlan.Choices(picture).Contains(choice))
        {
            return ChatOutcome.BadChoice;
        }

        // As the family page: a stopped family or an expired link takes no answer.
        var now = clock.GetUtcNow();
        if (lesson.Stopped || now >= lesson.ExpiresAt)
        {
            return lesson.Stopped ? "stopped" : "expired";
        }

        var after = await store.SavePictureAnswerAsync(token, EventGuid("picture", inbound.Id), choice, now, cancellationToken);
        if (wording.For(lesson.Language) is { } words)
        {
            await SendAsync(
                inbound, [new ChatText(ChatLessonPlan.PictureReply(words, lesson.ChildName, choice, after))], eventId, cancellationToken);
        }

        return ChatOutcome.PictureSaved;
    }

    private async Task<string> ReasonAsync(
        InboundMessage inbound, string token, string category, string eventId, CancellationToken cancellationToken)
    {
        var (lesson, problem) = await FindAsync(inbound, token, cancellationToken);
        if (lesson is null)
        {
            return problem;
        }

        if (!ReasonCategory.All.Contains(category))
        {
            return ChatOutcome.BadChoice;
        }

        var now = clock.GetUtcNow();
        if (lesson.Stopped || now >= lesson.ExpiresAt)
        {
            return lesson.Stopped ? "stopped" : "expired";
        }

        await store.SaveReasonAsync(lesson, category, EventGuid("reason", inbound.Id), now, cancellationToken);
        if (wording.For(lesson.Language) is { } words)
        {
            await SendAsync(inbound, [new ChatText(words.ReasonThanks)], eventId, cancellationToken);
        }

        return ChatOutcome.ReasonSaved;
    }

    /// <summary>
    /// STOP (FR-19): stops every child this number is saved for, even after the window closed; one reply, in their
    /// languages, while it is open.
    /// </summary>
    private async Task<string> StopAsync(InboundMessage inbound, string eventId, CancellationToken cancellationToken)
    {
        var children = await store.FindByPhoneAsync("+" + inbound.From, cancellationToken);
        if (children.Count == 0)
        {
            return ChatOutcome.UnknownSender;
        }

        foreach (var child in children)
        {
            // The time they sent it, so a START that arrives late can't undo a newer STOP (T-206).
            await store.SetStoppedAsync(child.Id, inbound.Timestamp, cancellationToken);
        }

        await ReplyAsync(inbound, children, w => $"{w.Stopped}\n{w.StartHint}", eventId, cancellationToken);
        return ChatOutcome.StopSaved;
    }

    /// <summary>
    /// START (T-206, D-30): undoes the family's own stop for every child this number is saved for. Consent stays as the
    /// school recorded it, so only children whose messages really come again are confirmed.
    /// </summary>
    private async Task<string> StartAsync(InboundMessage inbound, string eventId, CancellationToken cancellationToken)
    {
        var children = await store.FindByPhoneAsync("+" + inbound.From, cancellationToken);
        if (children.Count == 0)
        {
            return ChatOutcome.UnknownSender;
        }

        List<ChatChild> started = [];
        foreach (var child in children)
        {
            if (await store.RestartAsync(child.Id, inbound.Timestamp, cancellationToken) && child.Consent == "yes")
            {
                started.Add(child);
            }
        }

        if (started.Count == 0)
        {
            return ChatOutcome.StartRefused;
        }

        await ReplyAsync(inbound, started, w => w.Started, eventId, cancellationToken);
        return ChatOutcome.StartSaved;
    }

    /// <summary>
    /// Anything else a family writes or records (T-207): one fixed reply a day that nobody reads this number. What they
    /// sent is not read, kept or logged, and no AI sees it. Nothing to a family that stopped or hasn't consented.
    /// </summary>
    private async Task<string> NotReadAsync(InboundMessage inbound, string eventId, CancellationToken cancellationToken)
    {
        var children = (await store.FindByPhoneAsync("+" + inbound.From, cancellationToken))
            .Where(c => c.Consent == "yes" && !c.Stopped).ToList();
        if (children.Count == 0)
        {
            return ChatOutcome.UnknownSender;
        }

        // Once per family and school day: the key is a child, never the number, whose hash could be guessed.
        var now = clock.GetUtcNow();
        var family = EventGuid($"not-read:{SchoolClock.DateOf(now):yyyy-MM-dd}", children.Min(c => c.Id).ToString());
        if (!ChatLessonPlan.WindowOpen(inbound.Timestamp, now) || !await store.TryRecordEventAsync(family, now, cancellationToken))
        {
            return ChatOutcome.Ignored;
        }

        await ReplyAsync(inbound, children, w => w.NotRead, eventId, cancellationToken);
        return ChatOutcome.NotReadSaid;
    }

    /// <summary>One text with the line in each of the children's languages.</summary>
    private async Task ReplyAsync(
        InboundMessage inbound, IReadOnlyList<ChatChild> children, Func<ChatWords, string> line, string eventId,
        CancellationToken cancellationToken)
    {
        var lines = children.Select(c => c.Language).Distinct().Select(wording.For).OfType<ChatWords>().Select(line).ToList();
        if (lines.Count > 0)
        {
            await SendAsync(inbound, [new ChatText(string.Join('\n', lines))], eventId, cancellationToken);
        }
    }

    /// <summary>The lesson behind the token, if the message came from one of the family's saved numbers.</summary>
    private async Task<(ChatLesson? Lesson, string Problem)> FindAsync(
        InboundMessage inbound, string token, CancellationToken cancellationToken)
    {
        if (await store.FindLessonAsync(token, cancellationToken) is not { } lesson)
        {
            return (null, ChatOutcome.UnknownToken);
        }

        return lesson.Phones.Contains("+" + inbound.From)
            ? (lesson, "")
            : (null, ChatOutcome.UnknownSender);
    }

    /// <summary>
    /// Sends in order, each only while the window opened by <paramref name="inbound"/> is still open. One that fails is
    /// logged and the rest still go: the text carries the lesson even if a voice note doesn't.
    /// </summary>
    private async Task SendAsync(
        InboundMessage inbound, IReadOnlyList<ChatMessage> messages, string eventId, CancellationToken cancellationToken)
    {
        foreach (var message in messages)
        {
            if (!ChatLessonPlan.WindowOpen(inbound.Timestamp, clock.GetUtcNow()))
            {
                logger.LogInformation("WhatsApp event {EventId}: window closed, rest not sent", eventId);
                return;
            }

            var result = message is ChatVoice voice
                ? await VoiceAsync(inbound.From, voice, cancellationToken)
                : await client.SendChatAsync(inbound.From, message, cancellationToken);
            logger.LogInformation(
                "WhatsApp event {EventId}: {Kind} {Outcome} {Error}", eventId, message.GetType().Name, result.Outcome, result.Error);
        }
    }

    private async Task<ChannelResult> VoiceAsync(string to, ChatVoice voice, CancellationToken cancellationToken)
    {
        if (media.Get(voice.Key, clock.GetUtcNow()) is not { } mediaId)
        {
            List<byte[]> clips = [];
            foreach (var id in voice.ClipIds)
            {
                // Voice notes are Ogg Opus: every clip we store is (greetings, disclosure, lesson audio).
                if (await store.GetClipAsync(id, cancellationToken) is not { } clip
                    || !clip.ContentType.StartsWith(OpusEncoding.ContentType, StringComparison.OrdinalIgnoreCase))
                {
                    return ChannelResult.Skipped("no-clip");
                }

                clips.Add(clip.Bytes);
            }

            var bytes = clips.Count == 1 ? clips[0] : OpusEncoding.Join(clips).Ogg;
            var upload = await client.UploadMediaAsync(bytes, OpusEncoding.ContentType, cancellationToken);
            if (upload is not { Outcome: DeliveryStatus.Sent, ProviderMessageId: { } uploaded })
            {
                return upload;
            }

            media.Set(voice.Key, uploaded, clock.GetUtcNow());
            mediaId = uploaded;
        }

        return await client.SendChatAsync(to, new ChatAudio(mediaId), cancellationToken);
    }
}
