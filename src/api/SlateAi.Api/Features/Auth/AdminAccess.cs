using System.Security.Claims;
using Microsoft.Extensions.Options;

namespace SlateAi.Api.Features.Auth;

/// <summary>
/// Who may open the admin pages (D-131): teachers whose phone is listed in <c>Admin:Phones</c>. Set on a server from the
/// environment (<c>Admin__Phones__0</c>, …), never in the repo for staging or prod. An empty list means no admins.
/// </summary>
public sealed class AdminOptions
{
    public const string Section = "Admin";

    public string[] Phones { get; set; } = [];
}

/// <summary>Whether a signed-in teacher is an admin (D-131). Checked on every request, so a removed phone loses access.</summary>
public interface IAdminAccess
{
    Task<bool> IsAdminAsync(ClaimsPrincipal user, CancellationToken cancellationToken);

    /// <summary>Whether a normalised phone is listed in <c>Admin:Phones</c>.</summary>
    bool IsListed(string phone);
}

public sealed class AdminAccess(IAuthStore store, IOptions<AdminOptions> options) : IAdminAccess
{
    private readonly HashSet<string> phones = options.Value.Phones
        .Select(PhoneNumber.Normalise)
        .OfType<string>()
        .ToHashSet(StringComparer.Ordinal);

    public bool IsListed(string phone) => phones.Contains(phone);

    public async Task<bool> IsAdminAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        // Only a PIN sign-in counts: the demo's needs none, and a session from before D-131 doesn't say which it was.
        if (phones.Count == 0 || !user.IsPinSession() || user.GetTeacherId() is not { } teacherId)
        {
            return false;
        }

        var phone = PhoneNumber.Normalise(await store.GetPhoneAsync(teacherId, cancellationToken));
        return phone is not null && phones.Contains(phone);
    }
}

/// <summary>
/// Guards every route under <c>/api/admin</c> (D-131): 401 without a session, 404 for a teacher who isn't an admin, so
/// a teacher can't tell the routes exist (as in D-83). By path, so a new admin route is covered without opting in.
/// </summary>
public static class AdminGuard
{
    public const string PathPrefix = "/api/admin";

    public static IApplicationBuilder UseAdminGuard(this IApplicationBuilder app) =>
        app.Use(async (http, next) =>
        {
            if (!http.Request.Path.StartsWithSegments(PathPrefix, StringComparison.OrdinalIgnoreCase))
            {
                await next(http);
                return;
            }

            if (http.User.GetTeacherId() is null)
            {
                http.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            var access = http.RequestServices.GetRequiredService<IAdminAccess>();
            if (!await access.IsAdminAsync(http.User, http.RequestAborted))
            {
                http.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            await next(http);
        });
}
