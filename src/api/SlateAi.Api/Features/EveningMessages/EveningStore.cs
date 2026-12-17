using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SlateAi.Api.Data;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Delivery;
using SlateAi.Api.Features.Lessons;

namespace SlateAi.Api.Features.EveningMessages;

public static class TemplateStatus
{
    public const string Draft = "draft";
    public const string Approved = "approved";
}

public sealed record EveningChild(Guid Id, int RollNo, string FirstName, string HomeLanguage, string Consent, bool Stopped);

public sealed record EveningClass(Guid TeacherId, IReadOnlyList<EveningChild> Children);

public sealed record TemplateRecord(
    Guid Id,
    string Language,
    string Version,
    string Text,
    string PageFormat,
    string PageFormatNoPart,
    string Status,
    DateTimeOffset? ApprovedAt)
{
    public LanguageWording Wording => new(Text, PageFormat, PageFormatNoPart);
}

/// <param name="SummaryKn">A1's one-sentence summary of what she taught (no names: A1 keeps the placeholders).</param>
/// <param name="ExamplesUsed">The examples A1 heard in her note or read on her photo; empty for a lesson she picked.</param>
public sealed record ConfirmedLesson(
    Guid Id, DateOnly Date, IReadOnlyList<string> CompetencyIds, string? SummaryKn = null, IReadOnlyList<string>? ExamplesUsed = null);

public sealed record NewEveningMessage(
    Guid ChildId,
    Guid TemplateId,
    Guid LessonId,
    string Language,
    SlotValues Slots,
    string Token,
    DateTimeOffset SentAt,
    DateTimeOffset ExpiresAt,
    Guid? LessonAudioId = null,
    Guid? TodaysMessageId = null);

/// <summary>
/// A message already sent that day (T-86): when, in which language, whether today's message went with it, and the wording
/// and slots it was sent with, so her preview shows exactly what the family got.
/// </summary>
public sealed record SentEvening(
    Guid ChildId, DateTimeOffset SentAt, string Language, bool WithTodays, string TemplateText, SlotValues Slots);

/// <summary>The lesson clip she approved for this message's day and language (T-62), played after the disclosure.</summary>
public sealed record ParentLessonAudio(Guid ClipId, double Seconds, string? Transcript);

/// <summary>The class's main teacher's greeting clip, played first on the evening page.</summary>
public sealed record ParentGreeting(Guid ClipId, double Seconds);

/// <summary>
/// A sent message as the parent view needs it. Names are allowed here: this is the final send (guardrail 1).
/// <c>PictureAnswer</c> is the picture question's answer, for scoring on the server only; never sent to the phone.
/// </summary>
public sealed record ParentMessageRecord(
    DateOnly Date,
    string Language,
    string ChildName,
    string TeacherName,
    ParentGreeting? Greeting,
    string TemplateText,
    SlotValues Slots,
    DateTimeOffset SentAt,
    DateTimeOffset ExpiresAt,
    bool Stopped,
    ParentLessonAudio? LessonAudio = null,
    ParentTodaysMessage? TodaysMessage = null,
    string? PictureAnswer = null,
    ParentLessonAudio? ActivityAudio = null,
    bool? Helpful = null,
    string? Help = null);

/// <summary>
/// Today's message as sent with this evening message (D-91), in the family's language, without the sections she
/// removed. Its concept clip is the message's <see cref="ParentMessageRecord.LessonAudio"/>.
/// </summary>
public sealed record ParentTodaysMessage(
    string? Concept, IReadOnlyList<string>? Steps, ParentPicture? Picture, Features.TodaysMessage.TodaysVideo? Video, string? Note);

/// <summary>
/// The picture question as the family's phone sees it (T-90): the two numbers and the child's own taps so far. Never the
/// answer: code scores each tap on the server.
/// </summary>
/// <param name="Locked">Both submits used (D-108): the page shows their choice with Next only.</param>
/// <param name="Kind">"compare" (tap &gt;, &lt; or =), or "add" / "sub" (pick one of <paramref name="Options"/>, D-116).</param>
/// <param name="Options">For a sum, the three numbers drawn as sticks; their order is code's. Which one is right is never sent.</param>
public sealed record ParentPicture(
    int A,
    int B,
    string? FirstAnswer = null,
    string? SecondAnswer = null,
    bool Locked = false,
    string Kind = Features.TodaysMessage.TodaysPicture.Compare,
    IReadOnlyList<int>? Options = null);

public enum ApproveResult
{
    Approved,

    /// <summary>This clientRequestId was already applied.</summary>
    Replay,

    /// <summary>The version she saw is not the current wording (D-49): show the latest.</summary>
    Stale,
}

/// <summary>Database side of evening messages, behind an interface so endpoint tests can use a fake.</summary>
public interface IEveningStore
{
    /// <summary>The class's teacher and children with consent and stop status, or null if the class doesn't exist.</summary>
    Task<EveningClass?> GetClassAsync(Guid classId, CancellationToken cancellationToken);

    /// <summary>
    /// The class's templates, one per language in <paramref name="wording"/>. Missing languages are added as drafts;
    /// a row from an older wording version is replaced and goes back to draft (a change needs approval again, D-49).
    /// </summary>
    Task<IReadOnlyList<TemplateRecord>> GetTemplatesAsync(Guid classId, EveningWording wording, CancellationToken cancellationToken);

    /// <summary>Approves every language of the class's template at <paramref name="version"/>.</summary>
    Task<ApproveResult> ApproveAsync(
        Guid classId, Guid clientRequestId, string version, Guid teacherId, CancellationToken cancellationToken);

    /// <summary>The latest teacher-confirmed lesson on or before <paramref name="date"/>.</summary>
    Task<ConfirmedLesson?> LatestConfirmedLessonAsync(Guid classId, DateOnly date, CancellationToken cancellationToken);

    Task<IReadOnlySet<Guid>> GetSentChildIdsAsync(Guid classId, DateOnly date, CancellationToken cancellationToken);

    /// <summary>The messages sent that day, one per child (T-86).</summary>
    Task<IReadOnlyList<SentEvening>> GetSentAsync(Guid classId, DateOnly date, CancellationToken cancellationToken);

    /// <summary>The lesson audio she approved for that day, language to row id (T-62). Only approved rows: guardrail 3.</summary>
    Task<IReadOnlyDictionary<string, Guid>> GetApprovedLessonAudioAsync(Guid classId, DateOnly date, CancellationToken cancellationToken);

    /// <summary>
    /// The day's today's message (D-91) with the languages it is written in, only when it is approved at its current
    /// version (guardrail 3); null otherwise, so families get the plain message.
    /// </summary>
    Task<(Guid Id, IReadOnlySet<string> Languages)?> GetApprovedTodaysMessageAsync(Guid classId, DateOnly date, CancellationToken cancellationToken);

    /// <summary>Stores the messages, skipping any child who already has one that date. Returns how many were added.</summary>
    Task<int> AddMessagesAsync(
        Guid classId, DateOnly date, IReadOnlyList<NewEveningMessage> messages, CancellationToken cancellationToken);

    Task<ParentMessageRecord?> FindByTokenAsync(string token, CancellationToken cancellationToken);

    /// <summary>
    /// Records a submit on today's picture question (T-90, D-108): the first, or a second whatever the first was. Returns
    /// the submits after it, or null when both are used (or no such message). A replayed <paramref name="clientRequestId"/>
    /// changes nothing and returns the submits as they are.
    /// </summary>
    Task<(string? First, string? Second)?> SavePictureAnswerAsync(
        string token, Guid clientRequestId, string sign, DateTimeOffset now, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetClassIdsAsync(CancellationToken cancellationToken);
}

public sealed class EveningStore(AppDbContext db, TimeProvider clock) : IEveningStore
{
    private const string ApproveEndpoint = "message-template-approve";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<EveningClass?> GetClassAsync(Guid classId, CancellationToken cancellationToken)
    {
        var teacherId = await db.Classes.Where(c => c.Id == classId).Select(c => (Guid?)c.TeacherId)
            .SingleOrDefaultAsync(cancellationToken);
        if (teacherId is null)
        {
            return null;
        }

        var children = await db.Children
            .Where(c => c.ClassId == classId)
            .OrderBy(c => c.RollNo)
            .Select(c => new EveningChild(
                c.Id, c.RollNo, c.FirstName, c.HomeLanguage, c.Consent, c.ParentStoppedAt != null))
            .ToListAsync(cancellationToken);
        return new EveningClass(teacherId.Value, children);
    }

    public async Task<IReadOnlyList<TemplateRecord>> GetTemplatesAsync(
        Guid classId, EveningWording wording, CancellationToken cancellationToken)
    {
        var rows = await db.MessageTemplates.Where(t => t.ClassId == classId).ToListAsync(cancellationToken);
        if (!NeedsUpdate(rows, wording))
        {
            return rows.Select(Record).ToList();
        }

        await using var transaction = await LockAsync($"evening-template:{classId}", cancellationToken);
        rows = await db.MessageTemplates.Where(t => t.ClassId == classId).ToListAsync(cancellationToken);
        foreach (var (language, text) in wording.Languages)
        {
            var row = rows.SingleOrDefault(r => r.Language == language);
            if (row is null)
            {
                row = new MessageTemplate
                {
                    Id = Guid.NewGuid(),
                    ClassId = classId,
                    Language = language,
                    Version = wording.Version,
                    Text = text.Text,
                    PageFormat = text.Page,
                    PageFormatNoPart = text.PageNoPart,
                    Status = TemplateStatus.Draft,
                };
                db.MessageTemplates.Add(row);
                rows.Add(row);
            }
            else if (row.Version != wording.Version)
            {
                row.Version = wording.Version;
                row.Text = text.Text;
                row.PageFormat = text.Page;
                row.PageFormatNoPart = text.PageNoPart;
                row.Status = TemplateStatus.Draft;
                row.ApprovedAt = null;
                row.ApprovedByTeacherId = null;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return rows.Select(Record).ToList();
    }

    public async Task<ApproveResult> ApproveAsync(
        Guid classId, Guid clientRequestId, string version, Guid teacherId, CancellationToken cancellationToken)
    {
        await using var transaction = await LockAsync($"evening-template:{classId}", cancellationToken);
        if (await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            return ApproveResult.Replay;
        }

        var rows = await db.MessageTemplates.Where(t => t.ClassId == classId).ToListAsync(cancellationToken);
        if (rows.Count == 0 || rows.Any(r => r.Version != version))
        {
            return ApproveResult.Stale;
        }

        var now = clock.GetUtcNow();
        foreach (var row in rows.Where(r => r.Status != TemplateStatus.Approved))
        {
            row.Status = TemplateStatus.Approved;
            row.ApprovedAt = now;
            row.ApprovedByTeacherId = teacherId;
        }

        db.ProcessedRequests.Add(new ProcessedRequest
        {
            ClientRequestId = clientRequestId,
            Endpoint = ApproveEndpoint,
            CreatedAt = now,
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ApproveResult.Approved;
    }

    public Task<ConfirmedLesson?> LatestConfirmedLessonAsync(Guid classId, DateOnly date, CancellationToken cancellationToken) =>
        db.Lessons
            .Where(l => l.ClassId == classId && l.Date <= date && l.Status == LessonValues.Confirmed)
            .OrderByDescending(l => l.Date)
            .Select(l => new ConfirmedLesson(l.Id, l.Date, l.CompetencyIds, l.SummaryKn, l.ExamplesUsed))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlySet<Guid>> GetSentChildIdsAsync(Guid classId, DateOnly date, CancellationToken cancellationToken) =>
        (await db.EveningMessages
            .Where(m => m.ClassId == classId && m.Date == date)
            .Select(m => m.ChildId)
            .ToListAsync(cancellationToken))
        .ToHashSet();

    public async Task<IReadOnlyList<SentEvening>> GetSentAsync(Guid classId, DateOnly date, CancellationToken cancellationToken)
    {
        var rows = await (
                from m in db.EveningMessages
                where m.ClassId == classId && m.Date == date
                join t in db.MessageTemplates on m.TemplateId equals t.Id
                select new { m.ChildId, m.SentAt, m.Language, WithTodays = m.TodaysMessageId != null, t.Text, m.SlotValues })
            .ToListAsync(cancellationToken);
        return rows
            .Select(r => new SentEvening(
                r.ChildId, r.SentAt, r.Language, r.WithTodays, r.Text, JsonSerializer.Deserialize<SlotValues>(r.SlotValues, Json)!))
            .ToList();
    }

    public async Task<IReadOnlyDictionary<string, Guid>> GetApprovedLessonAudioAsync(
        Guid classId, DateOnly date, CancellationToken cancellationToken) =>
        await db.LessonAudios
            .Where(l => l.ClassId == classId && l.Date == date && l.Status == "approved" && l.ApprovedClipId != null && l.ApprovedClipId == l.ClipId)
            .ToDictionaryAsync(l => l.Language, l => l.Id, cancellationToken);

    public async Task<(Guid Id, IReadOnlySet<string> Languages)?> GetApprovedTodaysMessageAsync(
        Guid classId, DateOnly date, CancellationToken cancellationToken)
    {
        var row = await db.TodaysMessages
            .Where(t => t.ClassId == classId && t.Date == date && t.Status == Features.TodaysMessage.TodaysMessageStatus.Approved
                && t.ApprovedVersion == t.Version)
            .Select(t => new { t.Id, t.Sections })
            .SingleOrDefaultAsync(cancellationToken);
        return row is not null && Features.TodaysMessage.TodaysSections.Parse(row.Sections) is { } sections
            ? (row.Id, sections.Languages.ToHashSet())
            : null;
    }

    public async Task<int> AddMessagesAsync(
        Guid classId, DateOnly date, IReadOnlyList<NewEveningMessage> messages, CancellationToken cancellationToken)
    {
        // The 6 pm job and a demo send can overlap; the lock plus the (ChildId, Date) index keep it to one each.
        await using var transaction = await LockAsync($"evening:{classId}:{date:yyyy-MM-dd}", cancellationToken);
        // By child, not by class: one who moved here today (T-152) may have had the old class's message already.
        var childIds = messages.Select(m => m.ChildId).ToList();
        var sent = (await db.EveningMessages.Where(m => m.Date == date && childIds.Contains(m.ChildId))
            .Select(m => m.ChildId).ToListAsync(cancellationToken)).ToHashSet();
        // Guardrail 3 again, under today's message's own lock: an edit or a new draft between the plan and now clears its
        // approval, and then the family gets the plain message instead.
        var todaysId = messages.Select(m => m.TodaysMessageId).FirstOrDefault(id => id is not null);
        if (todaysId is not null)
        {
            var key = $"todays:{classId}:{date:yyyy-MM-dd}";
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
            var current = await db.TodaysMessages.AnyAsync(
                t => t.Id == todaysId && t.Status == Features.TodaysMessage.TodaysMessageStatus.Approved && t.ApprovedVersion == t.Version,
                cancellationToken);
            if (!current)
            {
                messages = messages.Select(m => m with { TodaysMessageId = null }).ToList();
            }
        }

        var added = 0;
        var now = clock.GetUtcNow();
        foreach (var message in messages.Where(m => !sent.Contains(m.ChildId)))
        {
            var id = Guid.NewGuid();
            db.EveningMessages.Add(new EveningMessage
            {
                Id = id,
                ClassId = classId,
                ChildId = message.ChildId,
                Date = date,
                TemplateId = message.TemplateId,
                LessonId = message.LessonId,
                LessonAudioId = message.LessonAudioId,
                TodaysMessageId = message.TodaysMessageId,
                Language = message.Language,
                SlotValues = JsonSerializer.Serialize(message.Slots, Json),
                Token = message.Token,
                SentAt = message.SentAt.ToUniversalTime(),
                ExpiresAt = message.ExpiresAt.ToUniversalTime(),
            });
            // Same transaction as the message: only what passed guardrail 3 is ever queued for a phone (T-40).
            db.ParentDeliveries.AddRange(DeliveryStore.QueueAll(classId, message.ChildId, now, eveningMessageId: id));

            added++;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return added;
    }

    public async Task<ParentMessageRecord?> FindByTokenAsync(string token, CancellationToken cancellationToken)
    {
        var row = await (
                from m in db.EveningMessages
                where m.Token == token
                join c in db.Children on m.ChildId equals c.Id
                join t in db.MessageTemplates on m.TemplateId equals t.Id
                join k in db.Classes on m.ClassId equals k.Id
                join teacher in db.Teachers on k.TeacherId equals teacher.Id
                select new
                {
                    m.Date, m.Language, c.FirstName, teacher.DisplayName, t.Text,
                    m.SlotValues, m.SentAt, m.ExpiresAt, Stopped = c.ParentStoppedAt != null,
                    Greeting = db.AudioClips
                        .Where(a => a.Kind == "greeting" && a.TeacherId == teacher.Id)
                        .Select(a => new ParentGreeting(a.Id, a.Seconds))
                        .FirstOrDefault(),
                    LessonAudio = db.LessonAudios
                        .Where(l => l.Id == m.LessonAudioId && l.Status == "approved" && l.ApprovedClipId == l.ClipId)
                        .Join(db.AudioClips, l => l.ApprovedClipId, a => a.Id, (l, a) => new ParentLessonAudio(a.Id, a.Seconds, a.Transcript))
                        .FirstOrDefault(),
                    // Sent only when it was approved at its version; an edit after that can't happen (it is read only once sent).
                    Todays = db.TodaysMessages.Where(t => t.Id == m.TodaysMessageId).Select(t => t.Sections).FirstOrDefault(),
                    m.PictureFirst,
                    m.PictureSecond,
                    m.Helpful,
                    m.HelpChoice,
                })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        var lessonAudio = row.LessonAudio;
        ParentTodaysMessage? todays = null;
        string? pictureAnswer = null;
        ParentLessonAudio? activityAudio = null;
        if (row.Todays is not null && Features.TodaysMessage.TodaysSections.Parse(row.Todays) is { } sections)
        {
            todays = Features.TodaysMessage.TodaysFamilyView.For(sections, row.Language);
            if (todays.Picture is { } picture && sections.Picture is { } question)
            {
                todays = todays with
                {
                    Picture = picture with
                    {
                        FirstAnswer = row.PictureFirst,
                        SecondAnswer = row.PictureSecond,
                        Locked = Features.TodaysMessage.TodaysLevel.Locked(row.PictureFirst, row.PictureSecond),
                    },
                };
                pictureAnswer = question.Answer;
            }

            // Its concept, voiced, plays instead of the lesson clip (T-88); removed concept means no audio.
            lessonAudio = !sections.Concept.Removed && sections.Concept.Clips.TryGetValue(row.Language, out var clipId)
                ? await db.AudioClips.Where(a => a.Id == clipId).Select(a => new ParentLessonAudio(a.Id, a.Seconds, a.Transcript))
                    .SingleOrDefaultAsync(cancellationToken)
                : null;
            // Its activity steps, voiced (T-120); removed activity means no audio.
            activityAudio = !sections.Activity.Removed && sections.Activity.Clips?.TryGetValue(row.Language, out var stepsId) == true
                ? await db.AudioClips.Where(a => a.Id == stepsId).Select(a => new ParentLessonAudio(a.Id, a.Seconds, a.Transcript))
                    .SingleOrDefaultAsync(cancellationToken)
                : null;
        }

        return new ParentMessageRecord(
            row.Date, row.Language, row.FirstName, row.DisplayName, row.Greeting, row.Text,
            JsonSerializer.Deserialize<SlotValues>(row.SlotValues, Json)!, row.SentAt, row.ExpiresAt, row.Stopped, lessonAudio, todays,
            pictureAnswer, activityAudio, row.Helpful, row.HelpChoice);
    }

    public async Task<(string? First, string? Second)?> SavePictureAnswerAsync(
        string token, Guid clientRequestId, string sign, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await LockAsync($"picture:{token}", cancellationToken);
        if (await db.EveningMessages.SingleOrDefaultAsync(m => m.Token == token, cancellationToken) is not { } message)
        {
            return null;
        }

        if (await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            return (message.PictureFirst, message.PictureSecond);
        }

        if (message.PictureFirst is null)
        {
            message.PictureFirst = sign;
        }
        else if (message.PictureSecond is null)
        {
            message.PictureSecond = sign;
        }
        else
        {
            return null;
        }

        message.PictureAnsweredAt = now;
        db.ProcessedRequests.Add(new ProcessedRequest { ClientRequestId = clientRequestId, Endpoint = "picture-answer", CreatedAt = now });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (message.PictureFirst, message.PictureSecond);
    }

    public async Task<IReadOnlyList<Guid>> GetClassIdsAsync(CancellationToken cancellationToken) =>
        await db.Classes.Select(c => c.Id).ToListAsync(cancellationToken);

    private static bool NeedsUpdate(List<MessageTemplate> rows, EveningWording wording) =>
        wording.Languages.Keys.Any(language =>
            rows.SingleOrDefault(r => r.Language == language) is not { } row || row.Version != wording.Version);

    private static TemplateRecord Record(MessageTemplate t) =>
        new(t.Id, t.Language, t.Version, t.Text, t.PageFormat, t.PageFormatNoPart, t.Status, t.ApprovedAt);

    private async Task<IDbContextTransaction> LockAsync(string key, CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
        return transaction;
    }
}
