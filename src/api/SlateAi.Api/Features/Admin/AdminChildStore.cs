using Microsoft.EntityFrameworkCore;
using SlateAi.Api.Data;
using SlateAi.Api.Data.Entities;

namespace SlateAi.Api.Features.Admin;

/// <summary>One child as the admin children page sees it (T-118).</summary>
/// <param name="SavedPhone">Number 1 saved on the admin page; null when none (seeded numbers are never shown).</param>
/// <param name="LanguageChanged">The home language was changed on the admin page (T-122), not the seed's.</param>
/// <param name="SavedPhone2">Number 2 saved on the admin page (T-140, D-122); null when none.</param>
/// <param name="ConsentChangedAt">When the consent was set on the admin page (T-153); null while it is the seed's.</param>
/// <param name="ConsentChangedBy">The name of the admin who set it.</param>
public sealed record AdminChildRow(
    Guid Id, int RollNo, string FirstName, string HomeLanguage, string Consent, bool Stopped, string? SavedPhone,
    bool LanguageChanged, string? SavedPhone2 = null, DateTimeOffset? ConsentChangedAt = null, string? ConsentChangedBy = null);

/// <summary>A number saved on the admin page and which of the family's two it is (T-140, D-122).</summary>
/// <param name="Slot">1 or 2.</param>
public sealed record SavedNumber(int Slot, string? Phone);

/// <summary>One class with its children by roll number.</summary>
/// <param name="TeacherName">The class's main teacher, for the "Shobha · Grade 3" label.</param>
/// <param name="Name">"3A"; empty for a class that has none yet.</param>
public sealed record AdminChildClass(
    Guid Id, string TeacherName, int Grade, IReadOnlyList<AdminChildRow> Children, string Name = "");

/// <summary>A child to add, already checked by <see cref="RosterCsv"/>.</summary>
public sealed record NewChild(Guid Id, int RollNo, string FirstName, string HomeLanguage, string? Phone, string? Phone2);

public enum RosterSave
{
    Saved,

    /// <summary>No such child, or no such class.</summary>
    NotFound,

    /// <summary>A child of the class has the roll number.</summary>
    RollTaken,
}

/// <summary>Database side of the admin children page (T-118), behind an interface so endpoint tests can use a fake.</summary>
public interface IAdminChildStore
{
    /// <summary>Every class, by main teacher then grade, with its children by roll number.</summary>
    Task<IReadOnlyList<AdminChildClass>> ListAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves (<paramref name="phone"/>, E.164) or clears (null) the family's number 1 or 2 (<paramref name="slot"/>,
    /// T-140), leaving the other as it is, unless <paramref name="clientRequestId"/> was already applied. Returns the
    /// child afterwards, or null for an unknown child.
    /// </summary>
    Task<AdminChildRow?> SetPhoneAsync(
        Guid clientRequestId, Guid childId, int slot, string? phone, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Changes the child's home language (T-122, D-113), unless <paramref name="clientRequestId"/> was already applied.
    /// Returns the child afterwards, or null for an unknown child.
    /// </summary>
    Task<AdminChildRow?> SetLanguageAsync(
        Guid clientRequestId, Guid childId, string language, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Records what the family's paper consent form says ("yes", "no" or "nophone"; T-153, D-133) with when and who,
    /// unless <paramref name="clientRequestId"/> was already applied. The family's own stop stays as it is (D-30).
    /// Returns the child afterwards, or null for an unknown child.
    /// </summary>
    Task<AdminChildRow?> SetConsentAsync(
        Guid clientRequestId, Guid childId, string consent, Guid changedBy, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The roll numbers of a class (T-152), or null for an unknown class.</summary>
    Task<IReadOnlySet<int>?> GetRollNosAsync(Guid classId, CancellationToken cancellationToken);

    /// <summary>
    /// Adds all the children to the class, or none when a roll number is taken (T-152), unless
    /// <paramref name="clientRequestId"/> was already applied. They start without consent, so nothing is sent yet.
    /// </summary>
    Task<RosterSave> AddAsync(
        Guid clientRequestId, Guid classId, IReadOnlyList<NewChild> children, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Saves a child's name, roll number and class (T-152), unless <paramref name="clientRequestId"/> was already applied.
    /// Registers, lessons and messages from before a move stay with the old class.
    /// </summary>
    Task<RosterSave> EditAsync(
        Guid clientRequestId, Guid childId, Guid classId, int rollNo, string firstName, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// The numbers saved for the child on the admin page, number 1 first; empty when none (seeded numbers never count,
    /// D-114).
    /// </summary>
    Task<IReadOnlyList<SavedNumber>> GetSavedPhonesAsync(Guid childId, CancellationToken cancellationToken);
}

public sealed class AdminChildStore(AppDbContext db) : IAdminChildStore
{
    private const string Endpoint = "admin-parent-phone";
    private const string LanguageEndpoint = "admin-home-language";
    private const string ConsentEndpoint = "admin-family-consent";

    public async Task<IReadOnlyList<AdminChildClass>> ListAsync(CancellationToken cancellationToken)
    {
        var classes = await (
                from cls in db.Classes.AsNoTracking()
                join teacher in db.Teachers on cls.TeacherId equals teacher.Id
                select new { cls.Id, teacher.DisplayName, cls.Grade, cls.Name })
            .ToListAsync(cancellationToken);
        var children = await Rows(db.Children).ToListAsync(cancellationToken);
        var byClass = children.ToLookup(c => c.ClassId, c => c.Row);
        return classes
            .OrderBy(c => c.DisplayName).ThenBy(c => c.Grade).ThenBy(c => c.Name, StringComparer.Ordinal)
            .Select(c => new AdminChildClass(
                c.Id, c.DisplayName, c.Grade, byClass[c.Id].OrderBy(r => r.RollNo).ToList(), c.Name))
            .ToList();
    }

    public async Task<AdminChildRow?> SetPhoneAsync(
        Guid clientRequestId, Guid childId, int slot, string? phone, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // One lock per child for both numbers: a save of each touches the same row.
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({$"parent-phone:{childId}"}, 0))", cancellationToken);
        if (await db.Children.SingleOrDefaultAsync(c => c.Id == childId, cancellationToken) is not { } child)
        {
            return null;
        }

        if (!await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            if (slot == 2)
            {
                child.ParentPhone2 = phone;
                child.ParentPhone2SetAt = phone is null ? null : now;
            }
            else
            {
                child.ParentPhone = phone;
                child.ParentPhoneSetAt = phone is null ? null : now;
            }

            db.ProcessedRequests.Add(new ProcessedRequest { ClientRequestId = clientRequestId, Endpoint = Endpoint, CreatedAt = now });
            await db.SaveChangesAsync(cancellationToken);
        }

        var row = await RowAsync(childId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return row;
    }

    public async Task<AdminChildRow?> SetLanguageAsync(
        Guid clientRequestId, Guid childId, string language, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({$"home-language:{childId}"}, 0))", cancellationToken);
        if (await db.Children.SingleOrDefaultAsync(c => c.Id == childId, cancellationToken) is not { } child)
        {
            return null;
        }

        if (!await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            child.HomeLanguage = language;
            child.HomeLanguageSetAt = now;
            db.ProcessedRequests.Add(new ProcessedRequest { ClientRequestId = clientRequestId, Endpoint = LanguageEndpoint, CreatedAt = now });
            await db.SaveChangesAsync(cancellationToken);
        }

        var row = await RowAsync(childId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return row;
    }

    public async Task<AdminChildRow?> SetConsentAsync(
        Guid clientRequestId, Guid childId, string consent, Guid changedBy, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({$"consent:{childId}"}, 0))", cancellationToken);
        if (await db.Children.SingleOrDefaultAsync(c => c.Id == childId, cancellationToken) is not { } child)
        {
            return null;
        }

        if (!await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            child.Consent = consent;
            child.ConsentChangedAt = now;
            child.ConsentChangedBy = changedBy;
            db.ProcessedRequests.Add(new ProcessedRequest { ClientRequestId = clientRequestId, Endpoint = ConsentEndpoint, CreatedAt = now });
            await db.SaveChangesAsync(cancellationToken);
        }

        var row = await RowAsync(childId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return row;
    }

    public async Task<IReadOnlySet<int>?> GetRollNosAsync(Guid classId, CancellationToken cancellationToken) =>
        await db.Classes.AnyAsync(c => c.Id == classId, cancellationToken)
            ? (await db.Children.Where(c => c.ClassId == classId).Select(c => c.RollNo).ToListAsync(cancellationToken)).ToHashSet()
            : null;

    public async Task<RosterSave> AddAsync(
        Guid clientRequestId, Guid classId, IReadOnlyList<NewChild> children, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await LockRostersAsync(cancellationToken);
        if (await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            return RosterSave.Saved;
        }

        if (await GetRollNosAsync(classId, cancellationToken) is not { } taken)
        {
            return RosterSave.NotFound;
        }

        if (children.Any(c => taken.Contains(c.RollNo)))
        {
            return RosterSave.RollTaken;
        }

        db.Children.AddRange(children.Select(c => new Child
        {
            Id = c.Id,
            ClassId = classId,
            RollNo = c.RollNo,
            FirstName = c.FirstName,
            HomeLanguage = c.HomeLanguage,
            HasPhone = c.Phone is not null || c.Phone2 is not null,
            ParentPhone = c.Phone,
            ParentPhoneSetAt = c.Phone is null ? null : now,
            ParentPhone2 = c.Phone2,
            ParentPhone2SetAt = c.Phone2 is null ? null : now,
        }));
        db.ProcessedRequests.Add(
            new ProcessedRequest { ClientRequestId = clientRequestId, Endpoint = "admin-children-add", CreatedAt = now });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return RosterSave.Saved;
    }

    public async Task<RosterSave> EditAsync(
        Guid clientRequestId, Guid childId, Guid classId, int rollNo, string firstName, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await LockRostersAsync(cancellationToken);
        if (await db.Children.SingleOrDefaultAsync(c => c.Id == childId, cancellationToken) is not { } child
            || !await db.Classes.AnyAsync(c => c.Id == classId, cancellationToken))
        {
            return RosterSave.NotFound;
        }

        if (await db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId, cancellationToken))
        {
            return RosterSave.Saved;
        }

        if (await db.Children.AnyAsync(c => c.ClassId == classId && c.RollNo == rollNo && c.Id != childId, cancellationToken))
        {
            return RosterSave.RollTaken;
        }

        child.ClassId = classId;
        child.RollNo = rollNo;
        child.FirstName = firstName;
        db.ProcessedRequests.Add(
            new ProcessedRequest { ClientRequestId = clientRequestId, Endpoint = "admin-child-edit", CreatedAt = now });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return RosterSave.Saved;
    }

    /// <summary>One roster change at a time, so two can't take one roll number.</summary>
    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> LockRostersAsync(CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({"admin-rosters"}, 0))", cancellationToken);
        return transaction;
    }

    public async Task<IReadOnlyList<SavedNumber>> GetSavedPhonesAsync(Guid childId, CancellationToken cancellationToken)
    {
        var saved = await db.Children.AsNoTracking()
            .Where(c => c.Id == childId)
            .Select(c => new
            {
                One = c.ParentPhoneSetAt != null ? c.ParentPhone : null,
                Two = c.ParentPhone2SetAt != null ? c.ParentPhone2 : null,
            })
            .SingleOrDefaultAsync(cancellationToken);
        return saved is null
            ? []
            : new[] { new SavedNumber(1, saved.One), new SavedNumber(2, saved.Two) }.Where(n => n.Phone is not null).ToList();
    }

    private sealed record ClassRow(Guid ClassId, AdminChildRow Row);

    private IQueryable<ClassRow> Rows(IQueryable<Child> children) =>
        from c in children.AsNoTracking()
        join t in db.Teachers on c.ConsentChangedBy equals (Guid?)t.Id into changedBy
        from t in changedBy.DefaultIfEmpty()
        select new ClassRow(c.ClassId, new AdminChildRow(
            c.Id, c.RollNo, c.FirstName, c.HomeLanguage, c.Consent, c.ParentStoppedAt != null,
            c.ParentPhoneSetAt != null ? c.ParentPhone : null, c.HomeLanguageSetAt != null,
            c.ParentPhone2SetAt != null ? c.ParentPhone2 : null, c.ConsentChangedAt, t == null ? null : t.DisplayName));

    private async Task<AdminChildRow> RowAsync(Guid childId, CancellationToken cancellationToken) =>
        (await Rows(db.Children.Where(c => c.Id == childId)).SingleAsync(cancellationToken)).Row;
}
