using Microsoft.EntityFrameworkCore;
using SlateAi.Api.Data;
using SlateAi.Api.Data.Entities;

namespace SlateAi.Api.Features.Admin;

/// <param name="Main">The class's main teacher (<c>Class.TeacherId</c>), whose name and greeting families get.</param>
public sealed record AdminClassTeacher(Guid Id, string Name, bool Main);

/// <param name="CurriculumTitle">The published curriculum it follows; null: the built-in one.</param>
/// <param name="CurriculumVersion">Its version (T-161); null: the built-in one.</param>
/// <param name="CanDelete">True only while it has no children and nothing recorded: no register, lesson or catch-up.</param>
public sealed record AdminClass(
    Guid Id,
    string Name,
    int Grade,
    string Medium,
    string? CurriculumTitle,
    int Children,
    bool CanDelete,
    IReadOnlyList<AdminClassTeacher> Teachers,
    int? CurriculumVersion = null);

public sealed record AdminTeacherChoice(Guid Id, string Name);

/// <summary>A class as the admin saves it, already checked by <see cref="ClassRules"/>.</summary>
public sealed record ClassEdit(string Name, string Medium, IReadOnlyList<Guid> TeacherIds, Guid MainTeacherId);

public enum ClassSave
{
    Saved,
    NotFound,

    /// <summary>Another class of the same grade and medium has the name.</summary>
    NameTaken,
    UnknownTeacher,

    /// <summary>It has children or something recorded, so it can't be deleted.</summary>
    InUse,
}

/// <summary>Database side of the admin classes page (T-150), behind an interface so endpoint tests can use a fake.</summary>
public interface IAdminClassStore
{
    /// <summary>Every class, by grade and name, its main teacher first.</summary>
    Task<IReadOnlyList<AdminClass>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Every teacher who can be given a class, by name: not one switched off (T-151).</summary>
    Task<IReadOnlyList<AdminTeacherChoice>> ListTeachersAsync(CancellationToken cancellationToken);

    /// <summary>Creates the class with <paramref name="id"/>; a class that already has it is a replay and is left as it is.</summary>
    Task<ClassSave> CreateAsync(Guid id, int grade, ClassEdit edit, CancellationToken cancellationToken);

    /// <summary>Saves the name, medium and teachers, unless <paramref name="clientRequestId"/> was already applied.</summary>
    Task<ClassSave> EditAsync(
        Guid id, Guid clientRequestId, ClassEdit edit, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Deletes an empty class; a replay of an applied <paramref name="clientRequestId"/> is <c>Saved</c>.</summary>
    Task<ClassSave> DeleteAsync(Guid id, Guid clientRequestId, DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed class AdminClassStore(AppDbContext db) : IAdminClassStore
{
    public async Task<IReadOnlyList<AdminClass>> ListAsync(CancellationToken cancellationToken)
    {
        var classes = await db.Classes.AsNoTracking()
            .OrderBy(c => c.Grade).ThenBy(c => c.Name).ThenBy(c => c.Id)
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.Grade,
                c.Medium,
                c.TeacherId,
                CurriculumVersion = db.Curricula.Where(k => k.Id == c.CurriculumId).Select(k => (int?)k.Version).FirstOrDefault(),
                CurriculumTitle = db.Curricula.Where(k => k.Id == c.CurriculumId).Select(k => k.Title).FirstOrDefault(),
                Children = db.Children.Count(k => k.ClassId == c.Id),
                Recorded = db.Attendance.Any(a => a.ClassId == c.Id)
                    || db.Lessons.Any(l => l.ClassId == c.Id)
                    || db.CatchUpPackages.Any(p => p.ClassId == c.Id),
            })
            .ToListAsync(cancellationToken);
        var teachers = (await (
                    from m in db.ClassTeachers.AsNoTracking()
                    join t in db.Teachers on m.TeacherId equals t.Id
                    where t.SwitchedOffAt == null
                    select new { m.ClassId, t.Id, t.DisplayName })
                .ToListAsync(cancellationToken))
            .ToLookup(t => t.ClassId);
        return classes
            .Select(c => new AdminClass(
                c.Id,
                c.Name,
                c.Grade,
                c.Medium,
                c.CurriculumTitle,
                c.Children,
                c.Children == 0 && !c.Recorded,
                teachers[c.Id]
                    .Select(t => new AdminClassTeacher(t.Id, t.DisplayName, t.Id == c.TeacherId))
                    .OrderByDescending(t => t.Main).ThenBy(t => t.Name, StringComparer.Ordinal)
                    .ToList(),
                c.CurriculumVersion))
            .ToList();
    }

    public async Task<IReadOnlyList<AdminTeacherChoice>> ListTeachersAsync(CancellationToken cancellationToken) =>
        await db.Teachers.AsNoTracking()
            .Where(t => t.SwitchedOffAt == null)
            .OrderBy(t => t.DisplayName)
            .Select(t => new AdminTeacherChoice(t.Id, t.DisplayName))
            .ToListAsync(cancellationToken);

    public async Task<ClassSave> CreateAsync(Guid id, int grade, ClassEdit edit, CancellationToken cancellationToken)
    {
        await using var transaction = await LockAsync(cancellationToken);
        if (await db.Classes.AnyAsync(c => c.Id == id, cancellationToken))
        {
            return ClassSave.Saved;
        }

        if (await RefusedAsync(id, grade, edit, cancellationToken) is { } refused)
        {
            return refused;
        }

        db.Classes.Add(new Class
        {
            Id = id, Name = edit.Name, Grade = grade, Medium = edit.Medium, TeacherId = edit.MainTeacherId,
        });
        db.ClassTeachers.AddRange(edit.TeacherIds.Distinct().Select(t => new ClassTeacher { ClassId = id, TeacherId = t }));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ClassSave.Saved;
    }

    public async Task<ClassSave> EditAsync(
        Guid id, Guid clientRequestId, ClassEdit edit, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await LockAsync(cancellationToken);
        if (await db.Classes.SingleOrDefaultAsync(c => c.Id == id, cancellationToken) is not { } cls)
        {
            return ClassSave.NotFound;
        }

        if (await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            return ClassSave.Saved;
        }

        if (await RefusedAsync(id, cls.Grade, edit, cancellationToken) is { } refused)
        {
            return refused;
        }

        cls.Name = edit.Name;
        cls.Medium = edit.Medium;
        cls.TeacherId = edit.MainTeacherId;
        // One switched off (T-151) isn't on the page, so leaving her out of the list doesn't take her off the class.
        var current = await db.ClassTeachers
            .Where(m => m.ClassId == id && db.Teachers.Any(t => t.Id == m.TeacherId && t.SwitchedOffAt == null))
            .ToListAsync(cancellationToken);
        db.ClassTeachers.RemoveRange(current.Where(m => !edit.TeacherIds.Contains(m.TeacherId)));
        db.ClassTeachers.AddRange(edit.TeacherIds.Distinct().Except(current.Select(m => m.TeacherId))
            .Select(t => new ClassTeacher { ClassId = id, TeacherId = t }));
        db.ProcessedRequests.Add(
            new ProcessedRequest { ClientRequestId = clientRequestId, Endpoint = "admin-class-edit", CreatedAt = now });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ClassSave.Saved;
    }

    public async Task<ClassSave> DeleteAsync(
        Guid id, Guid clientRequestId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await LockAsync(cancellationToken);
        if (await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            return ClassSave.Saved;
        }

        if (await db.Classes.SingleOrDefaultAsync(c => c.Id == id, cancellationToken) is not { } cls)
        {
            return ClassSave.NotFound;
        }

        // Deleting a class deletes everything under it, so only an empty one may go (T-150).
        if (await db.Children.AnyAsync(c => c.ClassId == id, cancellationToken)
            || await db.Attendance.AnyAsync(a => a.ClassId == id, cancellationToken)
            || await db.Lessons.AnyAsync(l => l.ClassId == id, cancellationToken)
            || await db.CatchUpPackages.AnyAsync(p => p.ClassId == id, cancellationToken))
        {
            return ClassSave.InUse;
        }

        db.Classes.Remove(cls);
        db.ProcessedRequests.Add(
            new ProcessedRequest { ClientRequestId = clientRequestId, Endpoint = "admin-class-delete", CreatedAt = now });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ClassSave.Saved;
    }

    private async Task<ClassSave?> RefusedAsync(Guid id, int grade, ClassEdit edit, CancellationToken cancellationToken)
    {
        var name = edit.Name.ToLowerInvariant();
        if (await db.Classes.AnyAsync(
                c => c.Id != id && c.Grade == grade && c.Medium == edit.Medium && c.Name.ToLower() == name, cancellationToken))
        {
            return ClassSave.NameTaken;
        }

        var ids = edit.TeacherIds.Distinct().ToList();
        return await db.Teachers.CountAsync(t => ids.Contains(t.Id) && t.SwitchedOffAt == null, cancellationToken) == ids.Count
            ? null
            : ClassSave.UnknownTeacher;
    }

    /// <summary>One change to the classes at a time, so two can't take the same name.</summary>
    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> LockAsync(CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({"admin-classes"}, 0))", cancellationToken);
        return transaction;
    }
}
