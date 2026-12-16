using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SlateAi.Api.Data;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Data.Seed;

namespace SlateAi.Api.Features.Auth;

public sealed record ChangePinRequest(Guid ClientRequestId, string? CurrentPin, string? NewPin)
{
    /// <summary>Without the PINs, so logging the request can't show them.</summary>
    public override string ToString() => $"{nameof(ChangePinRequest)} {{ ClientRequestId = {ClientRequestId} }}";
}

/// <param name="Reason">"demo": a demo login is shared, so only an admin changes its PIN (D-135).</param>
public sealed record ChangePinRefused(string Reason);

/// <summary>Database side of changing her own PIN (T-174), behind an interface so endpoint tests can use a fake.</summary>
public interface IOwnPinStore
{
    /// <summary>Her sign-in state, or null if she no longer exists or is switched off.</summary>
    Task<TeacherLogin?> FindAsync(Guid teacherId, CancellationToken cancellationToken);

    /// <summary>Whether this request already changed her PIN: its current PIN is the old one, so it must not count as wrong.</summary>
    Task<bool> AppliedAsync(Guid clientRequestId, CancellationToken cancellationToken);

    /// <summary>Stores the new hash, clears failed tries and raises her session version (D-132). Returns that version.</summary>
    Task<int?> ChangeAsync(Guid clientRequestId, Guid teacherId, string pinHash, DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed class OwnPinStore(AppDbContext db) : IOwnPinStore
{
    private const string Endpoint = "me-pin";

    public Task<TeacherLogin?> FindAsync(Guid teacherId, CancellationToken cancellationToken) =>
        db.Teachers
            .Where(t => t.Id == teacherId && t.SwitchedOffAt == null)
            .Select(t => new TeacherLogin(t.Id, t.PinHash, t.FailedPinAttempts, t.PinLockedUntil, t.SessionVersion))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<bool> AppliedAsync(Guid clientRequestId, CancellationToken cancellationToken) =>
        db.ProcessedRequests.AnyAsync(r => r.ClientRequestId == clientRequestId && r.Endpoint == Endpoint, cancellationToken);

    public async Task<int?> ChangeAsync(
        Guid clientRequestId, Guid teacherId, string pinHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({$"{Endpoint}:{teacherId}"}, 0))", cancellationToken);
        if (await db.Teachers.SingleOrDefaultAsync(t => t.Id == teacherId, cancellationToken) is not { } teacher)
        {
            return null;
        }

        if (!await AppliedAsync(clientRequestId, cancellationToken))
        {
            teacher.PinHash = pinHash;
            teacher.FailedPinAttempts = 0;
            teacher.PinLockedUntil = null;
            teacher.SessionVersion++;
            db.ProcessedRequests.Add(new ProcessedRequest { ClientRequestId = clientRequestId, Endpoint = Endpoint, CreatedAt = now });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return teacher.SessionVersion;
    }
}

/// <summary>
/// Change PIN on Profile (T-174). She gives her current PIN, so a phone left open can't be used to take her account;
/// wrong ones count toward the sign-in lockout (T-47).
/// </summary>
public static class OwnPinEndpoint
{
    /// <summary>Mapped by <see cref="AuthEndpoints.MapAuthEndpoints"/>.</summary>
    public static IEndpointRouteBuilder MapOwnPinEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/me/pin", ChangeAsync)
            .RequireAuthorization()
            .WithTags("Auth")
            .WithSummary("Change her own PIN (T-174)")
            .WithDescription(
                "Body { clientRequestId, currentPin, newPin }, 4 to 6 digits; only the hash is stored and neither is ever " +
                "returned. 400 names the field: currentPin when it is wrong (it counts toward the lockout), newPin when it " +
                "isn't 4 to 6 digits or is the same as now. 429 { lockedUntil } once locked, as at sign-in. 409 { reason: demo } " +
                "for a teacher of the demo class, whose logins are shared (D-135). Her other sessions end (D-132); this one " +
                "stays. Replaying the same clientRequestId changes nothing.");
        return app;
    }

    private static async Task<Results<NoContent, ValidationProblem, Conflict<ChangePinRefused>, JsonHttpResult<PinLockedResponse>, UnauthorizedHttpResult>>
        ChangeAsync(
            ChangePinRequest request,
            HttpContext http,
            IOwnPinStore store,
            IAuthStore auth,
            IPasswordHasher<Teacher> hasher,
            IOptions<DatabaseOptions> database,
            TimeProvider clock,
            CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return Problem("clientRequestId", "Required.");
        }

        if (!PinRules.IsValid(request.NewPin))
        {
            return Problem("newPin", PinRules.Message);
        }

        if (http.User.GetTeacherId() is not { } teacherId || await store.FindAsync(teacherId, cancellationToken) is not { } teacher)
        {
            return TypedResults.Unauthorized();
        }

        // The PIN is right there in the repo: whoever tries the demo must not be able to shut the others out.
        var seed = await DemoSeedFile.LoadAsync(database.Value.SeedFile, cancellationToken);
        if (http.User.GetClassIds().Contains(seed.Class.Id))
        {
            return TypedResults.Conflict(new ChangePinRefused("demo"));
        }

        if (await store.AppliedAsync(request.ClientRequestId, cancellationToken))
        {
            return TypedResults.NoContent();
        }

        var now = clock.GetUtcNow();
        if (teacher.PinLockedUntil is { } lockedUntil && lockedUntil > now)
        {
            return AuthEndpoints.Locked(lockedUntil);
        }

        if (teacher.PinHash is null || !PinRules.IsValid(request.CurrentPin)
            || hasher.VerifyHashedPassword(null!, teacher.PinHash, request.CurrentPin) == PasswordVerificationResult.Failed)
        {
            return await AuthEndpoints.CountWrongPinAsync(auth, teacher, now, cancellationToken) is { } until
                ? AuthEndpoints.Locked(until)
                : Problem("currentPin", "Wrong PIN.");
        }

        if (request.NewPin == request.CurrentPin)
        {
            return Problem("newPin", "The same as now.");
        }

        var hash = hasher.HashPassword(null!, request.NewPin);
        if (await store.ChangeAsync(request.ClientRequestId, teacherId, hash, now, cancellationToken) is not { } version)
        {
            return TypedResults.Unauthorized();
        }

        await http.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            AuthClaims.Teacher(
                teacherId,
                http.User.GetClassIds(),
                CookieAuthenticationDefaults.AuthenticationScheme,
                pinSession: http.User.IsPinSession(),
                sessionVersion: version),
            new AuthenticationProperties { IsPersistent = true });
        return TypedResults.NoContent();
    }

    private static ValidationProblem Problem(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
