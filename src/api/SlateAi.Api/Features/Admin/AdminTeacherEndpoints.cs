using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Auth;

namespace SlateAi.Api.Features.Admin;

/// <param name="ClassLabel">"Shobha · Grade 3": her class's main teacher and grade; null when she has no class.</param>
/// <param name="ConsentAt">Her voice consent; null: at her next visit she sees the Welcome and records her greeting.</param>
/// <param name="GreetingSeconds">Her greeting's length; null when she has none.</param>
public sealed record AdminTeacher(Guid Id, string Name, string? ClassLabel, DateTimeOffset? ConsentAt, double? GreetingSeconds);

public sealed record ClearConsentRequest(Guid ClientRequestId);

/// <param name="Pin">Her new PIN, 4 to 6 digits. Only its hash is stored; it is never returned or logged.</param>
public sealed record ResetPinRequest(Guid ClientRequestId, string? Pin)
{
    /// <summary>Without the PIN, so logging the request can't show it.</summary>
    public override string ToString() => $"{nameof(ResetPinRequest)} {{ ClientRequestId = {ClientRequestId} }}";
}

/// <summary>
/// The admin teachers page (T-133): each teacher's voice consent and greeting, and Clear consent. Clearing deletes her
/// greeting (D-44) and sends her back to the first-run Welcome (T0) to record it with her consent again. Reset PIN
/// (T-149) gives her a new PIN and signs her out everywhere (D-132). Admin only, like the other admin pages (D-131).
/// </summary>
public static class AdminTeacherEndpoints
{
    public static IServiceCollection AddAdminTeachers(this IServiceCollection services) =>
        services.AddScoped<IAdminTeacherStore, AdminTeacherStore>();

    /// <summary>Mapped by <see cref="AdminEndpoints.MapAdminEndpoints"/>.</summary>
    public static IEndpointRouteBuilder MapAdminTeacherEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/teachers", ListAsync)
            .WithTags("Admin")
            .WithSummary("Every teacher with her voice consent and greeting (T-133)")
            .WithDescription(
                "consentAt is Teacher.ConsentAt, the first-run gate: null means she sees the Welcome at her next visit. " +
                "greetingSeconds is her recorded greeting's length, null when she has none. Admin only (D-131).");

        app.MapPost("/api/admin/teachers/{teacherId:guid}/clear-consent", ClearConsentAsync)
            .WithTags("Admin")
            .WithSummary("Clear a teacher's voice consent and delete her greeting (T-133, D-44)")
            .WithDescription(
                "Body { clientRequestId }. Sets Teacher.ConsentAt to null and deletes her greeting clips (D-44): at her " +
                "next visit she sees the first-run Welcome and records her greeting with her consent again. The " +
                "evening message's approval is untouched. Idempotent per clientRequestId. 400 without it, 404 for an " +
                "unknown teacher. Admin only (D-131).");

        app.MapPost("/api/admin/teachers/{teacherId:guid}/pin", ResetPinAsync)
            .WithTags("Admin")
            .WithSummary("Give a teacher a new PIN and sign her out everywhere (T-149, D-132)")
            .WithDescription(
                "Body { clientRequestId, pin }, the PIN 4 to 6 digits; only its hash is stored and it is never returned. " +
                "The old PIN stops working, a lockout is lifted and every open session of hers ends, except that an " +
                "admin who resets her own PIN stays signed in here. Idempotent per clientRequestId. 400 without it or " +
                "for another PIN, 404 for an unknown teacher. Admin only (D-131).");
        return app;
    }

    private static async Task<Ok<List<AdminTeacher>>> ListAsync(
        HttpContext http, IAdminTeacherStore store, CancellationToken cancellationToken)
    {
        var teachers = await store.ListAsync(cancellationToken);
        AdminEndpoints.NoStore(http);
        return TypedResults.Ok(teachers.Select(View).ToList());
    }

    private static async Task<Results<Ok<AdminTeacher>, NotFound, ValidationProblem>> ClearConsentAsync(
        Guid teacherId,
        ClearConsentRequest request,
        HttpContext http,
        IAdminTeacherStore store,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["clientRequestId"] = ["Required."] });
        }

        if (await store.ClearConsentAsync(request.ClientRequestId, teacherId, clock.GetUtcNow(), cancellationToken) is not { } row)
        {
            return TypedResults.NotFound();
        }

        AdminEndpoints.NoStore(http);
        return TypedResults.Ok(View(row));
    }

    private static async Task<Results<Ok<AdminTeacher>, NotFound, ValidationProblem>> ResetPinAsync(
        Guid teacherId,
        ResetPinRequest request,
        HttpContext http,
        IAdminTeacherStore store,
        IAuthStore auth,
        IPasswordHasher<Teacher> hasher,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.ClientRequestId == Guid.Empty)
        {
            errors["clientRequestId"] = ["Required."];
        }

        if (!PinRules.IsValid(request.Pin))
        {
            errors["pin"] = [PinRules.Message];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        // The hasher doesn't use the teacher, as at sign-in and in the seeder.
        var hash = hasher.HashPassword(null!, request.Pin!);
        if (await store.ResetPinAsync(request.ClientRequestId, teacherId, hash, clock.GetUtcNow(), cancellationToken) is not { } row)
        {
            return TypedResults.NotFound();
        }

        if (http.User.GetTeacherId() == teacherId)
        {
            // Her own PIN: this browser stays signed in, on the new version; her other sessions have ended.
            await http.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                AuthClaims.Teacher(
                    teacherId,
                    http.User.GetClassIds(),
                    CookieAuthenticationDefaults.AuthenticationScheme,
                    pinSession: http.User.IsPinSession(),
                    sessionVersion: (await auth.GetSessionAsync(teacherId, cancellationToken))?.Version ?? 0),
                new AuthenticationProperties { IsPersistent = true });
        }

        AdminEndpoints.NoStore(http);
        return TypedResults.Ok(View(row));
    }

    private static AdminTeacher View(AdminTeacherRow row) => new(
        row.Id,
        row.Name,
        row.ClassTeacherName is { } main && row.Grade is { } grade ? $"{main} · Grade {grade}" : null,
        row.ConsentAt,
        row.GreetingSeconds);
}
