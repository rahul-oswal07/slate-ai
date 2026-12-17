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
/// <param name="Phone">The 10-digit number she signs in with, or null.</param>
/// <param name="SwitchedOffAt">When an admin switched her off (T-151); null: she can sign in.</param>
/// <param name="WithdrawnAt">
/// When she withdrew her voice consent herself (T-172); null: she didn't. She then doesn't see the Welcome again.
/// </param>
public sealed record AdminTeacher(
    Guid Id,
    string Name,
    string? ClassLabel,
    DateTimeOffset? ConsentAt,
    double? GreetingSeconds,
    string? Phone = null,
    DateTimeOffset? SwitchedOffAt = null,
    DateTimeOffset? WithdrawnAt = null);

/// <param name="ClientRequestId">Also the new teacher's ID, so a replay finds the teacher it added.</param>
/// <param name="Pin">Her first PIN, 4 to 6 digits; only its hash is stored.</param>
/// <param name="ClassIds">The classes she can open; none is fine, she can be added on the classes page later.</param>
public sealed record NewTeacherRequest(
    Guid ClientRequestId, string? Name, string? Phone, string? Pin, IReadOnlyList<Guid>? ClassIds)
{
    /// <summary>Without the PIN, name or phone, so logging the request can't show them.</summary>
    public override string ToString() => $"{nameof(NewTeacherRequest)} {{ ClientRequestId = {ClientRequestId} }}";
}

public sealed record EditTeacherRequest(Guid ClientRequestId, string? Name, string? Phone)
{
    /// <summary>Without the name or phone, so logging the request can't show them.</summary>
    public override string ToString() => $"{nameof(EditTeacherRequest)} {{ ClientRequestId = {ClientRequestId} }}";
}

public sealed record SwitchTeacherRequest(Guid ClientRequestId, bool Off);

/// <param name="Reason">
/// <c>phone-taken</c>; <c>main-teacher</c>, with the classes she is main teacher of; or <c>self</c>: an admin can't
/// switch herself off or give herself a phone that isn't an admin's.
/// </param>
public sealed record TeacherRefused(string Reason, IReadOnlyList<string>? Classes = null);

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
/// (T-149) gives her a new PIN and signs her out everywhere (D-132). Teachers are added, renamed and switched off here
/// too (T-151). Admin only, like the other admin pages (D-131).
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

        app.MapPost("/api/admin/teachers", CreateAsync)
            .WithTags("Admin")
            .WithSummary("Add a teacher with her phone, first PIN and classes (T-151)")
            .WithDescription(
                "clientRequestId becomes her ID, so a replay adds nobody twice. 400 with the field for a bad value, 409 " +
                "{ reason: phone-taken } when another teacher signs in with that phone. Admin only (D-131).");

        app.MapPut("/api/admin/teachers/{teacherId:guid}", EditAsync)
            .WithTags("Admin")
            .WithSummary("Change a teacher's name and phone (T-151)")
            .WithDescription(
                "Idempotent per clientRequestId. 400, 404, or 409 { reason }: phone-taken, or self when an admin would " +
                "give herself a phone that isn't in Admin:Phones and lose these pages. Admin only (D-131).");

        app.MapPost("/api/admin/teachers/{teacherId:guid}/switch", SwitchAsync)
            .WithTags("Admin")
            .WithSummary("Switch a teacher off, or on again (T-151)")
            .WithDescription(
                "Body { clientRequestId, off }. Off: she can't sign in and her open sessions end; what she approved, sent " +
                "and recorded stays. 409 { reason }: main-teacher with the classes that need another main teacher first, " +
                "or self. Idempotent per clientRequestId. Admin only (D-131).");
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

    private static async Task<Results<Ok<AdminTeacher>, NotFound, Conflict<TeacherRefused>, ValidationProblem>> CreateAsync(
        NewTeacherRequest request,
        HttpContext http,
        IAdminTeacherStore store,
        IPasswordHasher<Teacher> hasher,
        CancellationToken cancellationToken)
    {
        var (name, phone, errors) = Check(request.ClientRequestId, request.Name, request.Phone);
        if (!PinRules.IsValid(request.Pin))
        {
            errors["pin"] = [PinRules.Message];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var result = await store.CreateAsync(
            request.ClientRequestId, name, phone!, hasher.HashPassword(null!, request.Pin!), request.ClassIds ?? [], cancellationToken);
        return Answer(result, http);
    }

    private static async Task<Results<Ok<AdminTeacher>, NotFound, Conflict<TeacherRefused>, ValidationProblem>> EditAsync(
        Guid teacherId,
        EditTeacherRequest request,
        HttpContext http,
        IAdminTeacherStore store,
        IAdminAccess admin,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var (name, phone, errors) = Check(request.ClientRequestId, request.Name, request.Phone);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        // She is an admin by her phone (D-131): another one would lock her out of this page.
        if (http.User.GetTeacherId() == teacherId && !admin.IsListed(phone!))
        {
            return TypedResults.Conflict(new TeacherRefused("self"));
        }

        return Answer(
            await store.EditAsync(request.ClientRequestId, teacherId, name, phone!, clock.GetUtcNow(), cancellationToken), http);
    }

    private static async Task<Results<Ok<AdminTeacher>, NotFound, Conflict<TeacherRefused>, ValidationProblem>> SwitchAsync(
        Guid teacherId,
        SwitchTeacherRequest request,
        HttpContext http,
        IAdminTeacherStore store,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["clientRequestId"] = ["Required."] });
        }

        if (request.Off && http.User.GetTeacherId() == teacherId)
        {
            return TypedResults.Conflict(new TeacherRefused("self"));
        }

        return Answer(
            await store.SwitchAsync(request.ClientRequestId, teacherId, request.Off, clock.GetUtcNow(), cancellationToken), http);
    }

    private static (string Name, string? Phone, Dictionary<string, string[]> Errors) Check(
        Guid clientRequestId, string? name, string? phone)
    {
        var errors = new Dictionary<string, string[]>();
        if (clientRequestId == Guid.Empty)
        {
            errors["clientRequestId"] = ["Required."];
        }

        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length is < 1 or > 100)
        {
            errors["name"] = ["Give her a name of 1 to 100 characters."];
        }

        var number = PhoneNumber.Normalise(phone);
        if (number is null)
        {
            errors["phone"] = ["Enter a 10-digit mobile number."];
        }

        return (trimmed, number, errors);
    }

    private static Results<Ok<AdminTeacher>, NotFound, Conflict<TeacherRefused>, ValidationProblem> Answer(
        TeacherSaveResult result, HttpContext http)
    {
        switch (result.Outcome)
        {
            case TeacherSave.NotFound:
                return TypedResults.NotFound();
            case TeacherSave.PhoneTaken:
                return TypedResults.Conflict(new TeacherRefused("phone-taken"));
            case TeacherSave.MainTeacher:
                return TypedResults.Conflict(new TeacherRefused("main-teacher", result.MainOf));
            case TeacherSave.UnknownClass:
                return TypedResults.ValidationProblem(
                    new Dictionary<string, string[]> { ["classIds"] = ["One of these classes no longer exists."] });
            default:
                AdminEndpoints.NoStore(http);
                return TypedResults.Ok(View(result.Teacher!));
        }
    }

    private static AdminTeacher View(AdminTeacherRow row) => new(
        row.Id,
        row.Name,
        row.ClassTeacherName is { } main && row.Grade is { } grade ? $"{main} · Grade {grade}" : null,
        row.ConsentAt,
        row.GreetingSeconds,
        row.Phone,
        row.SwitchedOffAt,
        row.WithdrawnAt);
}
