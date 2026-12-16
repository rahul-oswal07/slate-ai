using Microsoft.EntityFrameworkCore;
using SlateAi.Api.Data;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Audio;

namespace SlateAi.Api.Features.Greeting;

/// <summary>
/// The one place a teacher's voice consent ends (D-44): by herself in Settings (T-172) or by an admin (T-133). Every
/// greeting recording of hers is deleted, and messages look the clip up when they are opened or sent, so none uses it
/// afterwards, approved before or not.
/// </summary>
public static class VoiceConsent
{
    /// <summary>The same lock as saving a greeting, so a recording can't be stored half-way through a withdrawal.</summary>
    public static Task LockAsync(AppDbContext db, Guid teacherId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({$"greeting:{teacherId}"}, 0))", cancellationToken);

    /// <summary>
    /// Deletes her recordings and clears <c>ConsentAt</c>. <paramref name="withdrawnAt"/> is set when she did it herself:
    /// she stays set up. Null when an admin did: her next visit opens the Welcome. The caller saves and commits.
    /// </summary>
    public static async Task EndAsync(
        AppDbContext db, Teacher teacher, DateTimeOffset? withdrawnAt, CancellationToken cancellationToken)
    {
        await db.AudioClips
            .Where(c => c.TeacherId == teacher.Id && c.Kind == AudioKind.Greeting)
            .ExecuteDeleteAsync(cancellationToken);
        teacher.ConsentAt = null;
        teacher.GreetingAudioUrl = null;
        teacher.VoiceConsentWithdrawnAt = withdrawnAt;
    }
}
