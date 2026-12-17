using Microsoft.EntityFrameworkCore;
using SlateAi.Api.Data;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Audio;

namespace SlateAi.Api.Features.Admin;

/// <summary>One teacher as the admin teachers page sees it (T-133).</summary>
/// <param name="ClassTeacherName">Her class's main teacher, for "Shobha · Grade 3"; null when she has no class.</param>
/// <param name="ConsentAt">Her voice consent (<c>Teacher.ConsentAt</c>), the first-run gate; null: she sees the Welcome.</param>
/// <param name="GreetingSeconds">Her recorded greeting's length, or null when she has none.</param>
/// <param name="Phone">The 10-digit number she signs in with, or null.</param>
/// <param name="SwitchedOffAt">When an admin switched her off (T-151); null: she can sign in.</param>
public sealed record AdminTeacherRow(
    Guid Id,
    string Name,
    string? ClassTeacherName,
    int? Grade,
    DateTimeOffset? ConsentAt,
    double? GreetingSeconds,
    string? Phone = null,
    DateTimeOffset? SwitchedOffAt = null);

public enum TeacherSave
{
    Saved,
    NotFound,

    /// <summary>Another teacher signs in with that phone, switched off or not.</summary>
    PhoneTaken,
    UnknownClass,

    /// <summary>She is the main teacher of a class, so she can't be switched off yet.</summary>
    MainTeacher,
}

/// <param name="MainOf">With <see cref="TeacherSave.MainTeacher"/>: the names of the classes she is main teacher of.</param>
public sealed record TeacherSaveResult(TeacherSave Outcome, AdminTeacherRow? Teacher = null, IReadOnlyList<string>? MainOf = null);

/// <summary>Database side of the admin teachers page (T-133), behind an interface so endpoint tests can use a fake.</summary>
public interface IAdminTeacherStore
{
    /// <summary>Every teacher, by name.</summary>
    Task<IReadOnlyList<AdminTeacherRow>> ListAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Clears her voice consent and deletes her greeting (D-44), unless <paramref name="clientRequestId"/> was already
    /// applied. Her next visit opens the first-run Welcome, where she records it again. Returns her afterwards, or null
    /// for an unknown teacher.
    /// </summary>
    Task<AdminTeacherRow?> ClearConsentAsync(
        Guid clientRequestId, Guid teacherId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Saves her new PIN's hash, lifts a lockout and ends every open session of hers (D-132), unless
    /// <paramref name="clientRequestId"/> was already applied. Returns her afterwards, or null for an unknown teacher.
    /// </summary>
    Task<AdminTeacherRow?> ResetPinAsync(
        Guid clientRequestId, Guid teacherId, string pinHash, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Adds a teacher with <paramref name="id"/>; one that already exists is a replay and is left as it is.</summary>
    Task<TeacherSaveResult> CreateAsync(
        Guid id, string name, string phone, string pinHash, IReadOnlyList<Guid> classIds, CancellationToken cancellationToken);

    /// <summary>Saves her name and phone, unless <paramref name="clientRequestId"/> was already applied.</summary>
    Task<TeacherSaveResult> EditAsync(
        Guid clientRequestId, Guid teacherId, string name, string phone, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Switches her off, which ends her sessions, or on again, unless <paramref name="clientRequestId"/> was already
    /// applied. The main teacher of a class can't be switched off: the class would have nobody to name to families.
    /// </summary>
    Task<TeacherSaveResult> SwitchAsync(
        Guid clientRequestId, Guid teacherId, bool off, DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed class AdminTeacherStore(AppDbContext db) : IAdminTeacherStore
{
    private const string Endpoint = "admin-clear-consent";
    private const string ResetPinEndpoint = "admin-reset-pin";

    public Task<IReadOnlyList<AdminTeacherRow>> ListAsync(CancellationToken cancellationToken) =>
        RowsAsync(null, cancellationToken);

    public async Task<AdminTeacherRow?> ClearConsentAsync(
        Guid clientRequestId, Guid teacherId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({$"teacher-consent:{teacherId}"}, 0))", cancellationToken);
        if (await db.Teachers.SingleOrDefaultAsync(t => t.Id == teacherId, cancellationToken) is not { } teacher)
        {
            return null;
        }

        if (!await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            // Withdrawn consent deletes her greeting recordings (D-44), as re-recording replaces them (GreetingStore).
            await db.AudioClips
                .Where(c => c.TeacherId == teacherId && c.Kind == AudioKind.Greeting)
                .ExecuteDeleteAsync(cancellationToken);
            teacher.ConsentAt = null;
            teacher.GreetingAudioUrl = null;
            db.ProcessedRequests.Add(new ProcessedRequest { ClientRequestId = clientRequestId, Endpoint = Endpoint, CreatedAt = now });
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return (await RowsAsync(teacherId, cancellationToken)).Single();
    }

    public async Task<AdminTeacherRow?> ResetPinAsync(
        Guid clientRequestId, Guid teacherId, string pinHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({$"teacher-pin:{teacherId}"}, 0))", cancellationToken);
        if (await db.Teachers.SingleOrDefaultAsync(t => t.Id == teacherId, cancellationToken) is not { } teacher)
        {
            return null;
        }

        if (!await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            teacher.PinHash = pinHash;
            teacher.FailedPinAttempts = 0;
            teacher.PinLockedUntil = null;
            teacher.SessionVersion++;
            db.ProcessedRequests.Add(
                new ProcessedRequest { ClientRequestId = clientRequestId, Endpoint = ResetPinEndpoint, CreatedAt = now });
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return (await RowsAsync(teacherId, cancellationToken)).Single();
    }

    public async Task<TeacherSaveResult> CreateAsync(
        Guid id, string name, string phone, string pinHash, IReadOnlyList<Guid> classIds, CancellationToken cancellationToken)
    {
        await using var transaction = await LockAsync(cancellationToken);
        if (!await db.Teachers.AnyAsync(t => t.Id == id, cancellationToken))
        {
            if (await db.Teachers.AnyAsync(t => t.Phone == phone, cancellationToken))
            {
                return new TeacherSaveResult(TeacherSave.PhoneTaken);
            }

            var ids = classIds.Distinct().ToList();
            if (await db.Classes.CountAsync(c => ids.Contains(c.Id), cancellationToken) != ids.Count)
            {
                return new TeacherSaveResult(TeacherSave.UnknownClass);
            }

            db.Teachers.Add(new Teacher { Id = id, DisplayName = name, Phone = phone, PinHash = pinHash });
            db.ClassTeachers.AddRange(ids.Select(c => new ClassTeacher { ClassId = c, TeacherId = id }));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return new TeacherSaveResult(TeacherSave.Saved, (await RowsAsync(id, cancellationToken)).Single());
    }

    public async Task<TeacherSaveResult> EditAsync(
        Guid clientRequestId, Guid teacherId, string name, string phone, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await LockAsync(cancellationToken);
        if (await db.Teachers.SingleOrDefaultAsync(t => t.Id == teacherId, cancellationToken) is not { } teacher)
        {
            return new TeacherSaveResult(TeacherSave.NotFound);
        }

        if (!await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            if (await db.Teachers.AnyAsync(t => t.Phone == phone && t.Id != teacherId, cancellationToken))
            {
                return new TeacherSaveResult(TeacherSave.PhoneTaken);
            }

            teacher.DisplayName = name;
            teacher.Phone = phone;
            teacher.EditedAt = now;
            db.ProcessedRequests.Add(
                new ProcessedRequest { ClientRequestId = clientRequestId, Endpoint = "admin-teacher-edit", CreatedAt = now });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return new TeacherSaveResult(TeacherSave.Saved, (await RowsAsync(teacherId, cancellationToken)).Single());
    }

    public async Task<TeacherSaveResult> SwitchAsync(
        Guid clientRequestId, Guid teacherId, bool off, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await LockAsync(cancellationToken);
        if (await db.Teachers.SingleOrDefaultAsync(t => t.Id == teacherId, cancellationToken) is not { } teacher)
        {
            return new TeacherSaveResult(TeacherSave.NotFound);
        }

        if (!await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            if (off)
            {
                var mainOf = await db.Classes.Where(c => c.TeacherId == teacherId).OrderBy(c => c.Name)
                    .Select(c => c.Name == "" ? "Grade " + c.Grade : c.Name)
                    .ToListAsync(cancellationToken);
                if (mainOf.Count > 0)
                {
                    return new TeacherSaveResult(TeacherSave.MainTeacher, MainOf: mainOf);
                }

                teacher.SwitchedOffAt ??= now;
                // Switched on again, she signs in again: a session from before doesn't come back (D-132).
                teacher.SessionVersion++;
            }
            else
            {
                teacher.SwitchedOffAt = null;
            }

            db.ProcessedRequests.Add(
                new ProcessedRequest { ClientRequestId = clientRequestId, Endpoint = "admin-teacher-switch", CreatedAt = now });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return new TeacherSaveResult(TeacherSave.Saved, (await RowsAsync(teacherId, cancellationToken)).Single());
    }

    /// <summary>
    /// One change to teachers or classes at a time (the same lock as <see cref="AdminClassStore"/>), so two can't take a
    /// phone and nobody is made main teacher while being switched off.
    /// </summary>
    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> LockAsync(CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({"admin-classes"}, 0))", cancellationToken);
        return transaction;
    }

    /// <summary>
    /// Every teacher by name (or only <paramref name="teacherId"/>). Her class is the one she is main teacher of, else the
    /// first she teaches in, as on /api/me. Three small queries joined here: there are a handful of teachers.
    /// </summary>
    private async Task<IReadOnlyList<AdminTeacherRow>> RowsAsync(Guid? teacherId, CancellationToken cancellationToken)
    {
        var teachers = await db.Teachers.AsNoTracking()
            .Where(t => teacherId == null || t.Id == teacherId)
            .Select(t => new { t.Id, t.DisplayName, t.ConsentAt, t.Phone, t.SwitchedOffAt })
            .ToListAsync(cancellationToken);
        var ids = teachers.Select(t => t.Id).ToList();
        var classes = (await (
                from m in db.ClassTeachers.AsNoTracking()
                join c in db.Classes on m.ClassId equals c.Id
                join main in db.Teachers on c.TeacherId equals main.Id
                where ids.Contains(m.TeacherId)
                select new { m.TeacherId, IsMain = c.TeacherId == m.TeacherId, MainName = main.DisplayName, c.Grade })
            .ToListAsync(cancellationToken))
            .GroupBy(m => m.TeacherId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(m => m.IsMain).First());
        var greetings = (await db.AudioClips.AsNoTracking()
                .Where(c => c.Kind == AudioKind.Greeting && c.TeacherId != null && ids.Contains(c.TeacherId.Value))
                .Select(c => new { TeacherId = c.TeacherId!.Value, c.Seconds })
                .ToListAsync(cancellationToken))
            .GroupBy(c => c.TeacherId)
            .ToDictionary(g => g.Key, g => Math.Round(g.First().Seconds, 1));

        return teachers
            .OrderBy(t => t.DisplayName, StringComparer.Ordinal)
            .Select(t => new AdminTeacherRow(
                t.Id,
                t.DisplayName,
                classes.GetValueOrDefault(t.Id)?.MainName,
                classes.GetValueOrDefault(t.Id)?.Grade,
                t.ConsentAt,
                greetings.TryGetValue(t.Id, out var seconds) ? seconds : null,
                t.Phone,
                t.SwitchedOffAt))
            .ToList();
    }
}
