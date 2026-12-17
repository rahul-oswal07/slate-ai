using Microsoft.EntityFrameworkCore;
using SlateAi.Api.Data;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Data.Seed;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.Audio;
using SlateAi.Api.Features.CatchUps;
using SlateAi.Api.Features.Lessons;

namespace SlateAi.Api.Features.Demo;

/// <summary>
/// One message on the simulated parent phone: an evening link or a catch-up link. <c>GreetingSeconds</c> is the length
/// of the teacher's greeting when an evening message carries one, so the chat can show its voice-note row.
/// </summary>
public sealed record FamilyMessage(string Kind, DateOnly Date, DateTimeOffset SentAt, string Token, double? GreetingSeconds = null)
{
    public const string Evening = "evening";
    public const string CatchUp = "catchUp";

    /// <summary>The weekly star (T-125, D-118); <c>Date</c> is the week's Monday.</summary>
    public const string WeeklyStar = "weeklyStar";
}

/// <summary>One row of the "Under the hood" panel. <see cref="AiCall"/> holds no prompt text or names.</summary>
/// <param name="ChildIds">From the store: who the call was about (T-73). Not sent to the browser.</param>
/// <param name="Children">To the browser: their first names, demo-class children only.</param>
/// <param name="OtherChildren">How many of them are in another class, so not named.</param>
public sealed record AiCallRow(
    Guid Id, DateTimeOffset CreatedAt, string Purpose, string Model, int? PromptVersion,
    int InputTokens, int OutputTokens, int CacheReadTokens, int LatencyMs, string? Verdict, string? Error,
    IReadOnlyList<Guid>? ChildIds = null, IReadOnlyList<string>? Children = null, int OtherChildren = 0);

/// <summary>
/// What Reset writes besides the seed class: the story's past days and, when there is one, the pre-made catch-up for
/// <see cref="SnapshotChildId"/> with what they missed so far (<see cref="SnapshotMissed"/>, or the snapshot's own).
/// <see cref="Today"/> is today's simulated register, written as if SATS sent it at <see cref="RegisterArrivesAt"/> (T-93).
/// </summary>
public sealed record DemoReset(
    Guid ClientRequestId,
    DemoSeedFile Seed,
    IReadOnlyList<DemoDay> Days,
    TimeOnly RegisterArrivesAt,
    DateOnly WeekOf,
    DemoSnapshot? Snapshot,
    Guid? SnapshotChildId,
    IReadOnlyList<string> SnapshotMissed,
    IReadOnlyList<DemoRegisterDay>? StarDays = null,
    DemoRegisterDay? Today = null);

/// <summary>The day's simulated SATS register that "Reset today" writes back (T-143), as the demo Reset does for today.</summary>
public sealed record DemoDayRegister(IReadOnlyList<Guid> ChildIds, IReadOnlySet<Guid> AbsentChildIds, DateTimeOffset ReceivedAt);

public enum DemoResetResult
{
    Reset,
    Replay,
}

/// <summary>Database side of the demo shell (T-18), behind an interface so endpoint tests use a fake.</summary>
public interface IDemoStore
{
    /// <summary>
    /// Puts the demo class back to the start of the story in one transaction: deletes everything the class has done
    /// (children re-added from the seed, so consent, stops and deletions are undone), then writes the story's days and the
    /// pre-made catch-up. A replayed clientRequestId changes nothing. AI call rows stay: they are the cost log.
    /// </summary>
    Task<DemoResetResult> ResetAsync(DemoReset reset, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// "Reset today" in Settings (T-143): deletes what the class did on <paramref name="date"/> only: the register, the
    /// lesson, today's message, lesson audio, tonight's messages (and their deliveries and answers), absence reasons and
    /// buddy ticks. Earlier days, the children, catch-ups and weekly stars stay. <paramref name="register"/> (null on a
    /// day without school) is written back as SATS sent it, so Today is ready at any hour. A replay changes nothing.
    /// </summary>
    Task<DemoResetResult> ResetDayAsync(
        Guid classId, DateOnly date, DemoDayRegister? register, Guid clientRequestId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The links sent to a child's family, newest first; null when the child isn't in the class.</summary>
    Task<IReadOnlyList<FamilyMessage>?> GetFamilyAsync(Guid classId, Guid childId, CancellationToken cancellationToken);

    /// <summary>A child of the class, for the family phone's header (T-126); null if not in the class.</summary>
    Task<DemoChildResponse?> GetChildAsync(Guid classId, Guid childId, CancellationToken cancellationToken);

    /// <summary>When the demo was last reset (the Reset's own request record), or null if never.</summary>
    Task<DateTimeOffset?> GetLastResetAsync(CancellationToken cancellationToken);

    /// <summary>The latest AI calls, newest first, optionally only those from <paramref name="since"/>.</summary>
    Task<IReadOnlyList<AiCallRow>> GetAiCallsAsync(DateTimeOffset? since, int limit, CancellationToken cancellationToken);

    /// <summary>A package of the class with its audio, to save as the demo's pre-made catch-up; null if not found.</summary>
    Task<DemoSnapshot?> ExportAsync(Guid classId, Guid packageId, CancellationToken cancellationToken);
}

public sealed class DemoStore(AppDbContext db) : IDemoStore
{
    private const string ResetEndpoint = "demo-reset";

    public async Task<DemoResetResult> ResetDayAsync(
        Guid classId, DateOnly date, DemoDayRegister? register, Guid clientRequestId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({DemoSeeder.SeedLockKey})", cancellationToken);
        if (await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            return DemoResetResult.Replay;
        }

        // Tonight's messages cascade their deliveries; picture answers live on them.
        await db.EveningMessages.Where(m => m.ClassId == classId && m.Date == date).ExecuteDeleteAsync(cancellationToken);
        await db.TodaysMessages.Where(t => t.ClassId == classId && t.Date == date).ExecuteDeleteAsync(cancellationToken);
        await db.LessonAudios.Where(l => l.ClassId == classId && l.Date == date).ExecuteDeleteAsync(cancellationToken);
        await db.Lessons.Where(l => l.ClassId == classId && l.Date == date).ExecuteDeleteAsync(cancellationToken);
        await db.AbsenceReasons.Where(r => r.ClassId == classId && r.Date == date).ExecuteDeleteAsync(cancellationToken);
        await db.BuddyCards.Where(b => b.ClassId == classId && b.Date == date).ExecuteDeleteAsync(cancellationToken);
        // The register too, then the simulated SATS one as it arrived that morning: her corrections are gone.
        await db.Attendance.Where(a => a.ClassId == classId && a.Date == date).ExecuteDeleteAsync(cancellationToken);
        if (register is not null)
        {
            db.Attendance.AddRange(register.ChildIds.Select(id => new Data.Entities.Attendance
            {
                ClassId = classId,
                Date = date,
                ChildId = id,
                Present = !register.AbsentChildIds.Contains(id),
                Source = AttendanceSources.Sats,
                SourcePresent = !register.AbsentChildIds.Contains(id),
                ReceivedAt = register.ReceivedAt.ToUniversalTime(),
            }));
        }

        db.ProcessedRequests.Add(new ProcessedRequest { ClientRequestId = clientRequestId, Endpoint = "demo-reset-today", CreatedAt = now });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return DemoResetResult.Reset;
    }

    public async Task<DemoResetResult> ResetAsync(DemoReset reset, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var classId = reset.Seed.Class.Id;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({DemoSeeder.SeedLockKey})", cancellationToken);
        if (await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == reset.ClientRequestId, cancellationToken))
        {
            return DemoResetResult.Replay;
        }

        // Children first: their rows cascade (attendance, evening messages, catch-up links and answers, reasons, buddy
        // cards). Packages cascade their own audio; shared clips (the disclosure) have no package and stay.
        // Numbers saved on the admin page come back on the re-created children, both of them (T-118, T-140, D-110).
        // Not tracked: the same children are added back below with the same IDs. One moved to another class (T-152) comes
        // back too, or adding her again would fail.
        var seedIds = reset.Seed.Children.Select(c => c.Id).ToList();
        var saved = (await db.Children.AsNoTracking()
                .Where(c => (c.ClassId == classId || seedIds.Contains(c.Id)) && (c.ParentPhoneSetAt != null || c.ParentPhone2SetAt != null))
                .Select(c => new
                {
                    c.Id,
                    Phone = c.ParentPhoneSetAt != null ? c.ParentPhone : null,
                    c.ParentPhoneSetAt,
                    Phone2 = c.ParentPhone2SetAt != null ? c.ParentPhone2 : null,
                    c.ParentPhone2SetAt,
                })
                .ToListAsync(cancellationToken))
            .ToDictionary(c => c.Id, c => new SavedPhone(c.Phone, c.ParentPhoneSetAt, c.Phone2, c.ParentPhone2SetAt));

        // So do home languages changed there (T-122, D-113).
        var languages = (await db.Children.AsNoTracking()
                .Where(c => (c.ClassId == classId || seedIds.Contains(c.Id)) && c.HomeLanguageSetAt != null)
                .Select(c => new { c.Id, c.HomeLanguage, SetAt = c.HomeLanguageSetAt!.Value })
                .ToListAsync(cancellationToken))
            .ToDictionary(c => c.Id, c => new SavedLanguage(c.HomeLanguage, c.SetAt));

        // And the consent set there (T-153, D-133): a family marked No must not get messages again after a Reset.
        var consents = (await db.Children.AsNoTracking()
                .Where(c => (c.ClassId == classId || seedIds.Contains(c.Id)) && c.ConsentChangedAt != null)
                .Select(c => new { c.Id, c.Consent, ChangedAt = c.ConsentChangedAt!.Value, c.ConsentChangedBy })
                .ToListAsync(cancellationToken))
            .ToDictionary(c => c.Id, c => new SavedConsent(c.Consent, c.ChangedAt, c.ConsentChangedBy));
        await db.PacingDecisions.Where(d => d.ClassId == classId).ExecuteDeleteAsync(cancellationToken);
        await db.Children.Where(c => c.ClassId == classId || seedIds.Contains(c.Id)).ExecuteDeleteAsync(cancellationToken);
        await db.CatchUpPackages.Where(p => p.ClassId == classId).ExecuteDeleteAsync(cancellationToken);
        await db.Attendance.Where(a => a.ClassId == classId).ExecuteDeleteAsync(cancellationToken);
        await db.LessonAudios.Where(l => l.ClassId == classId).ExecuteDeleteAsync(cancellationToken); // unticked again (T-62)
        await db.TodaysMessages.Where(t => t.ClassId == classId).ExecuteDeleteAsync(cancellationToken); // no draft yet (T-88)
        await db.Lessons.Where(l => l.ClassId == classId).ExecuteDeleteAsync(cancellationToken);

        var children = reset.Seed.Children.Select(c => c.ToEntity(classId)).ToList();
        SavedPhones.Apply(children, saved);
        SavedLanguages.Apply(children, languages);
        SavedConsents.Apply(children, consents);
        db.Children.AddRange(children);
        foreach (var day in reset.Days)
        {
            db.Lessons.Add(new Lesson
            {
                Id = Guid.NewGuid(),
                ClassId = classId,
                Date = day.Date,
                Source = LessonValues.Picked,
                CompetencyIds = [day.CompetencyId],
                Status = LessonValues.Confirmed,
            });
            db.Attendance.AddRange(reset.Seed.Children.Select(c => new Data.Entities.Attendance
            {
                ClassId = classId,
                Date = day.Date,
                ChildId = c.Id,
                Present = !day.AbsentChildIds.Contains(c.Id),
                Source = AttendanceSources.Sats,
                SourcePresent = !day.AbsentChildIds.Contains(c.Id),
                ReceivedAt = SchoolClock.At(day.Date, reset.RegisterArrivesAt).ToUniversalTime(),
            }));
        }

        // Earlier weeks of register only (no lessons), for the stars card (T-63), and today's register with no lesson
        // yet, so Today is ready at any hour (T-93, R6).
        foreach (var day in (reset.StarDays ?? []).Concat(reset.Today is { } today ? [today] : []))
        {
            db.Attendance.AddRange(reset.Seed.Children.Select(c => new Data.Entities.Attendance
            {
                ClassId = classId,
                Date = day.Date,
                ChildId = c.Id,
                Present = !day.AbsentChildIds.Contains(c.Id),
                Source = AttendanceSources.Sats,
                SourcePresent = !day.AbsentChildIds.Contains(c.Id),
                ReceivedAt = SchoolClock.At(day.Date, reset.RegisterArrivesAt).ToUniversalTime(),
            }));
        }

        if (reset is { Snapshot: { } snapshot, SnapshotChildId: { } childId })
        {
            await AddSnapshotAsync(reset, snapshot, childId, now, cancellationToken);
        }

        db.ProcessedRequests.Add(new ProcessedRequest
        {
            ClientRequestId = reset.ClientRequestId,
            Endpoint = ResetEndpoint,
            CreatedAt = now,
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return DemoResetResult.Reset;
    }

    public async Task<IReadOnlyList<FamilyMessage>?> GetFamilyAsync(
        Guid classId, Guid childId, CancellationToken cancellationToken)
    {
        if (!await db.Children.AnyAsync(c => c.Id == childId && c.ClassId == classId, cancellationToken))
        {
            return null;
        }

        // Her greeting plays first on the evening page; the catch-up has its own segment list.
        var greetingSeconds = await db.AudioClips
            .Where(a => a.Kind == AudioKind.Greeting && db.Classes.Any(k => k.Id == classId && k.TeacherId == a.TeacherId))
            .Select(a => (double?)Math.Round(a.Seconds, 1))
            .FirstOrDefaultAsync(cancellationToken);
        var evening = await db.EveningMessages
            .Where(m => m.ChildId == childId)
            .Select(m => new FamilyMessage(FamilyMessage.Evening, m.Date, m.SentAt, m.Token, greetingSeconds))
            .ToListAsync(cancellationToken);
        var catchUps = await db.CatchUpAssignments
            .Where(a => a.ChildId == childId && a.Token != null && a.SentAt != null)
            .Select(a => new FamilyMessage(FamilyMessage.CatchUp, a.WeekOf, a.SentAt!.Value, a.Token!))
            .ToListAsync(cancellationToken);
        var stars = await db.WeeklyStarMessages
            .Where(m => m.ChildId == childId)
            .Select(m => new FamilyMessage(FamilyMessage.WeeklyStar, m.WeekOf, m.SentAt, m.Token, null))
            .ToListAsync(cancellationToken);
        return evening.Concat(catchUps).Concat(stars).OrderByDescending(m => m.SentAt).ToList();
    }

    public Task<DemoChildResponse?> GetChildAsync(Guid classId, Guid childId, CancellationToken cancellationToken) =>
        db.Children
            .Where(c => c.Id == childId && c.ClassId == classId)
            .Select(c => new DemoChildResponse(c.Id, c.FirstName, c.HomeLanguage))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<DateTimeOffset?> GetLastResetAsync(CancellationToken cancellationToken) =>
        db.ProcessedRequests
            .Where(r => r.Endpoint == ResetEndpoint)
            .MaxAsync(r => (DateTimeOffset?)r.CreatedAt, cancellationToken);

    public async Task<IReadOnlyList<AiCallRow>> GetAiCallsAsync(
        DateTimeOffset? since, int limit, CancellationToken cancellationToken) =>
        await db.AiCalls
            .Where(c => since == null || c.CreatedAt >= since)
            .OrderByDescending(c => c.CreatedAt)
            .Take(limit)
            .Select(c => new AiCallRow(
                c.Id, c.CreatedAt, c.Purpose, c.Model, c.PromptVersion,
                c.InputTokens, c.OutputTokens, c.CacheReadTokens, c.LatencyMs, c.Verdict, c.Error, c.ChildIds))
            .ToListAsync(cancellationToken);

    public async Task<DemoSnapshot?> ExportAsync(Guid classId, Guid packageId, CancellationToken cancellationToken)
    {
        var package = await db.CatchUpPackages.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == packageId && p.ClassId == classId, cancellationToken);
        if (package is null)
        {
            return null;
        }

        var assignment = await db.CatchUpAssignments.AsNoTracking()
            .Where(a => a.PackageId == packageId)
            .OrderBy(a => a.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        var clipIds = DemoSnapshot.ClipIds(package);
        var clips = await db.AudioClips.AsNoTracking().Where(c => clipIds.Contains(c.Id)).ToListAsync(cancellationToken);
        return DemoSnapshot.From(package, assignment, clips);
    }

    private async Task AddSnapshotAsync(
        DemoReset reset, DemoSnapshot snapshot, Guid childId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var packageId = Guid.NewGuid();
        var newIds = new Dictionary<Guid, Guid>();
        foreach (var clip in snapshot.Clips)
        {
            // A shared clip (the disclosure) may already be stored under another ID: reuse it.
            var existing = clip.TextHash is null
                ? null
                : await db.AudioClips
                    .Where(c => c.Kind == clip.Kind && c.Language == clip.Language && c.TextHash == clip.TextHash)
                    .Select(c => (Guid?)c.Id)
                    .SingleOrDefaultAsync(cancellationToken);
            if (existing is { } id)
            {
                newIds[clip.Id] = id;
                continue;
            }

            var clipId = Guid.NewGuid();
            newIds[clip.Id] = clipId;
            db.AudioClips.Add(new AudioClip
            {
                Id = clipId,
                Kind = clip.Kind,
                Language = clip.Language,
                PackageId = clip.Shared ? null : packageId,
                TextHash = clip.TextHash,
                ContentType = clip.ContentType,
                Bytes = Convert.FromBase64String(clip.Base64),
                Seconds = clip.Seconds,
                CreatedAt = now,
            });
        }

        db.CatchUpPackages.Add(new CatchUpPackage
        {
            Id = packageId,
            ClassId = reset.Seed.Class.Id,
            WeekOf = reset.WeekOf,
            TargetCompetencyIds = snapshot.TargetCompetencyIds.ToList(),
            TargetKey = snapshot.TargetKey,
            Language = snapshot.Language,
            Status = PackageStatus.Ready,
            ScriptVersion = 1,
            PromptVersion = snapshot.PromptVersion,
            Verdict = snapshot.Verdict,
            Script = snapshot.Script,
            KeyWordsKn = snapshot.KeyWordsKn.ToList(),
            GlossKn = snapshot.GlossKn,
            GlossEn = snapshot.GlossEn,
            Activity = snapshot.Activity,
            CheckItem = snapshot.CheckItem,
            Review = snapshot.Review,
            AudioUrl = DemoSnapshot.Remap(snapshot.AudioUrl, newIds),
            AudioSegments = DemoSnapshot.Remap(snapshot.AudioSegments, newIds),
            CreatedAt = now,
            UpdatedAt = now,
        });
        db.CatchUpAssignments.Add(new CatchUpAssignment
        {
            Id = Guid.NewGuid(),
            ClassId = reset.Seed.Class.Id,
            ChildId = childId,
            PackageId = packageId,
            WeekOf = reset.WeekOf,
            MissedCompetencyIds = (reset.SnapshotMissed.Count > 0 ? reset.SnapshotMissed : snapshot.MissedCompetencyIds).ToList(),
            CompressionRationale = snapshot.CompressionRationale,
            CreatedAt = now,
        });
    }
}
