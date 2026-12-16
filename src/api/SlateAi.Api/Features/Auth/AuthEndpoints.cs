using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using SlateAi.Api.Data;
using SlateAi.Api.Data.Entities;
using SlateAi.Api.Data.Seed;
using SlateAi.Api.Features.Demo;

namespace SlateAi.Api.Features.Auth;

public sealed record PinLoginRequest(string Phone, string Pin);

public sealed record WelcomeRequest(Guid ClientRequestId);

/// <summary>Her recorded greeting: where to play it (<c>/api/audio/{id}</c>) and how long it is.</summary>
public sealed record GreetingInfo(string Url, double Seconds);

/// <summary>
/// The signed-in teacher. <c>SetupComplete</c> is false until the first-run welcome is done; <c>Greeting</c> is null
/// until she has recorded one (Today then offers it).
/// </summary>
/// <param name="Demo">Only on <c>GET /api/me</c> for the demo teacher (T-93); null otherwise.</param>
/// <param name="PhoneLast4">The last 4 digits of her phone, for her Profile screen (T-109). The full number never leaves the server.</param>
/// <param name="Grade">Her class's grade (T-109); null without a class.</param>
/// <param name="Medium">Her class's medium of instruction as a language code, e.g. "kn" (T-109); null without a class.</param>
/// <param name="ClassTeacherName">Her class's main teacher, for "Shobha's class" in the header (T-135); null without a class.</param>
/// <param name="Classes">
/// Every class she belongs to (T-115), the one she is main teacher of first; the app shows the one she picks on Today.
/// <c>ClassId</c>, <c>Grade</c>, <c>Medium</c>, <c>ClassTeacherName</c> and <c>Demo</c> describe the first, her default.
/// </param>
/// <param name="IsAdmin">Whether she may open the admin pages (D-131): her phone is in <c>Admin:Phones</c>.</param>
/// <param name="VoiceWithdrawn">She withdrew her voice consent (T-172): Today doesn't ask for a greeting again.</param>
public sealed record MeResponse(
    Guid TeacherId,
    string DisplayName,
    Guid? ClassId,
    bool SetupComplete,
    GreetingInfo? Greeting = null,
    DemoFlags? Demo = null,
    string? PhoneLast4 = null,
    int? Grade = null,
    string? Medium = null,
    string? ClassTeacherName = null,
    IReadOnlyList<MeClass>? Classes = null,
    bool IsAdmin = false,
    bool VoiceWithdrawn = false)
{
    /// <summary>The classes her session cookie lists (T-115).</summary>
    [JsonIgnore]
    public IReadOnlyList<Guid> ClassIds =>
        Classes is { } classes ? classes.Select(c => c.Id).ToList() : ClassId is { } id ? [id] : [];
}

/// <summary>One of her classes (T-115), for the class dropdown on Today and "Shobha's class" in the header.</summary>
/// <param name="Name">The section, e.g. "3A"; empty when the class has none.</param>
/// <param name="Demo">Only for the demo class (T-93); null otherwise.</param>
public sealed record MeClass(Guid Id, string Name, int Grade, string Medium, string ClassTeacherName, DemoFlags? Demo = null);

public sealed record PinLockedResponse(DateTimeOffset LockedUntil);

/// <summary>
/// Teacher sign-in for seeded teachers: phone + PIN, then a long-lived session cookie (T-47, D-40).
/// There is no registration.
/// </summary>
public static class AuthEndpoints
{
    public const int MaxPinAttempts = 5;
    public static readonly TimeSpan PinLockout = TimeSpan.FromMinutes(15);

    // A shared Android phone with patchy data: stay signed in for a month of use.
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(30);

    private const string WrongPinTitle = "Phone or PIN is wrong";

    // Verified when the phone is unknown, so both failures take the same time.
    private static readonly string DummyHash = new PasswordHasher<Teacher>().HashPassword(null!, "000000");

    public static IServiceCollection AddAuth(this IServiceCollection services)
    {
        services.AddScoped<IAuthStore, AuthStore>();
        services.AddScoped<IOwnPinStore, OwnPinStore>();
        services.AddSingleton<UnknownPhoneLocks>();
        services.AddOptions<AdminOptions>().BindConfiguration(AdminOptions.Section);
        services.AddScoped<IAdminAccess, AdminAccess>();
        services.AddSingleton<IPasswordHasher<Teacher>, PasswordHasher<Teacher>>();

        // Keys in Postgres so sessions survive restarts and deploys.
        services.AddDataProtection().SetApplicationName("slate-ai").PersistKeysToDbContext<AppDbContext>();

        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = "slate.session";
                // The real clock even when a demo date is fixed (T-75): the cookie's expiry is for the browser.
                options.TimeProvider = TimeProvider.System;
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.ExpireTimeSpan = SessionLifetime;
                options.SlidingExpiration = true;
                options.Events.OnValidatePrincipal = CheckSessionAsync;
                // An API: answer with status codes, never redirect to a login page.
                options.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                };
                options.Events.OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                };
            });
        services.AddAuthorization();
        return services;
    }

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/pin", SignInAsync)
            .WithTags("Auth")
            .WithSummary("Sign in with phone and PIN")
            .WithDescription(
                $"Sets the session cookie. Wrong phone and wrong PIN give the same 401. After {MaxPinAttempts} " +
                $"wrong PINs the phone is locked out for {PinLockout.TotalMinutes} minutes (429 with lockedUntil), also one " +
                "without an account, so the answer never says which phones have one (T-175).");

        app.MapPost("/api/auth/logout", SignOutAsync)
            .WithTags("Auth")
            .WithSummary("Sign out");

        app.MapGet("/api/me", GetMeAsync)
            .RequireAuthorization()
            .WithTags("Auth")
            .WithSummary("The signed-in teacher")
            .WithDescription(
                "setupComplete is false until the first-run welcome is done (Teacher.ConsentAt). greeting is her " +
                "recorded greeting, or null. classes lists every class she belongs to (T-115), her default first; the " +
                "session follows them on every request (T-150). isAdmin says whether she may open the admin pages " +
                "(D-131: her phone is in Admin:Phones).");

        app.MapPost("/api/me/welcome", WelcomeAsync)
            .RequireAuthorization()
            .WithTags("Auth")
            .WithSummary("Finish the first-run welcome without a greeting")
            .WithDescription(
                "For a teacher who continues without recording (microphone blocked, D-34). Sets Teacher.ConsentAt on " +
                "the first call; replays keep the original time. Saving a greeting sets it too (POST /api/me/greeting).");

        app.MapOwnPinEndpoint();
        return app;
    }

    private static async Task<Results<Ok<MeResponse>, ValidationProblem, ProblemHttpResult, JsonHttpResult<PinLockedResponse>>>
        SignInAsync(
            PinLoginRequest request,
            HttpContext http,
            IAuthStore store,
            IPasswordHasher<Teacher> hasher,
            IAdminAccess admin,
            UnknownPhoneLocks unknownPhones,
            TimeProvider clock,
            CancellationToken cancellationToken)
    {
        var phone = PhoneNumber.Normalise(request.Phone);
        var errors = new Dictionary<string, string[]>();
        if (phone is null)
        {
            errors["phone"] = ["Enter a 10-digit mobile number."];
        }

        if (!PinRules.IsValid(request.Pin))
        {
            errors["pin"] = [PinRules.Message];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var now = clock.GetUtcNow();
        var teacher = await store.FindByPhoneAsync(phone!, cancellationToken);
        if (teacher?.PinLockedUntil is { } lockedUntil && lockedUntil > now)
        {
            return Locked(lockedUntil);
        }

        var verified = hasher.VerifyHashedPassword(null!, teacher?.PinHash ?? DummyHash, request.Pin)
            != PasswordVerificationResult.Failed;
        if (teacher is null)
        {
            return unknownPhones.CountTry(phone!, now) is { } until ? Locked(until) : WrongPin();
        }

        if (teacher.PinHash is null || !verified)
        {
            return await CountWrongPinAsync(store, teacher, now, cancellationToken) is { } lockEnd ? Locked(lockEnd) : WrongPin();
        }

        if (teacher.FailedPinAttempts > 0 || teacher.PinLockedUntil is not null)
        {
            await store.SetPinFailuresAsync(teacher.TeacherId, 0, null, cancellationToken);
        }

        var me = await store.GetMeAsync(teacher.TeacherId, cancellationToken);
        if (me is null)
        {
            return WrongPin();
        }

        var principal = AuthClaims.Teacher(
            me.TeacherId,
            me.ClassIds,
            CookieAuthenticationDefaults.AuthenticationScheme,
            pinSession: true,
            sessionVersion: teacher.SessionVersion);
        await http.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties { IsPersistent = true });
        return TypedResults.Ok(me with { IsAdmin = await admin.IsAdminAsync(principal, cancellationToken) });
    }

    /// <summary>
    /// Checked on every request with a session (D-132): one signed in at an older <c>Teacher.SessionVersion</c>, or of
    /// a teacher who no longer exists, is ended, so the request goes on signed out. One whose classes changed since
    /// (T-115, T-150) gets them as they are now, so a class she was removed from is closed at once.
    /// </summary>
    private static async Task CheckSessionAsync(CookieValidatePrincipalContext context)
    {
        var store = context.HttpContext.RequestServices.GetRequiredService<IAuthStore>();
        if (context.Principal is { } user
            && user.GetTeacherId() is { } teacherId
            && await store.GetSessionAsync(teacherId, context.HttpContext.RequestAborted) is { } current
            && current.Version == user.GetSessionVersion())
        {
            if (!user.GetClassIds().ToHashSet().SetEquals(current.ClassIds))
            {
                context.ReplacePrincipal(AuthClaims.Teacher(
                    teacherId,
                    current.ClassIds,
                    CookieAuthenticationDefaults.AuthenticationScheme,
                    pinSession: user.IsPinSession(),
                    sessionVersion: current.Version));
                context.ShouldRenew = true;
            }

            return;
        }

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }

    private static async Task<NoContent> SignOutAsync(HttpContext http, CancellationToken cancellationToken)
    {
        await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<MeResponse>, UnauthorizedHttpResult>> GetMeAsync(
        HttpContext http,
        IAuthStore store,
        IAdminAccess admin,
        IOptions<DemoOptions> demo,
        IOptions<DatabaseOptions> database,
        SchoolDateSwitch schoolDate,
        ISchoolDateSwitchStore schoolDateStore,
        CancellationToken cancellationToken)
    {
        var me = http.User.GetTeacherId() is { } teacherId
            ? await store.GetMeAsync(teacherId, cancellationToken)
            : null;
        if (me is null)
        {
            // The teacher was deleted after the cookie was issued.
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return TypedResults.Unauthorized();
        }

        Task<DemoFlags?> FlagsAsync(Guid? classId) => DemoVoiceNote.FlagsAsync(
            classId, demo.Value, database.Value, ct => schoolDate.IsOnAsync(schoolDateStore, ct), cancellationToken);
        List<MeClass>? classes = null;
        if (me.Classes is { } list)
        {
            classes = [];
            foreach (var c in list)
            {
                classes.Add(c with { Demo = await FlagsAsync(c.Id) });
            }
        }

        return TypedResults.Ok(me with
        {
            Demo = await FlagsAsync(me.ClassId),
            Classes = classes,
            IsAdmin = await admin.IsAdminAsync(http.User, cancellationToken),
        });
    }

    private static async Task<Results<Ok<MeResponse>, ValidationProblem, UnauthorizedHttpResult>> WelcomeAsync(
        WelcomeRequest request,
        HttpContext http,
        IAuthStore store,
        IAdminAccess admin,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["clientRequestId"] = ["Required."],
            });
        }

        var me = http.User.GetTeacherId() is { } teacherId
            ? await store.MarkWelcomedAsync(teacherId, clock.GetUtcNow(), cancellationToken)
            : null;
        return me is null
            ? TypedResults.Unauthorized()
            : TypedResults.Ok(me with { IsAdmin = await admin.IsAdminAsync(http.User, cancellationToken) });
    }

    private static ProblemHttpResult WrongPin() =>
        TypedResults.Problem(title: WrongPinTitle, statusCode: StatusCodes.Status401Unauthorized);

    /// <summary>Counts one wrong PIN; the lock's end when it was the last one allowed, else null.</summary>
    internal static async Task<DateTimeOffset?> CountWrongPinAsync(
        IAuthStore store, TeacherLogin teacher, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var failures = teacher.FailedPinAttempts + 1;
        // The count restarts at zero, so a lapsed lock gives a fresh set of attempts.
        DateTimeOffset? until = failures >= MaxPinAttempts ? now + PinLockout : null;
        await store.SetPinFailuresAsync(teacher.TeacherId, until is null ? failures : 0, until, cancellationToken);
        return until;
    }

    internal static JsonHttpResult<PinLockedResponse> Locked(DateTimeOffset until) =>
        TypedResults.Json(new PinLockedResponse(until), statusCode: StatusCodes.Status429TooManyRequests);
}
