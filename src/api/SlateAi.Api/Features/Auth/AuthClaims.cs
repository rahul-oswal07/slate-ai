using System.Globalization;
using System.Security.Claims;

namespace SlateAi.Api.Features.Auth;

/// <summary>Claims in the teacher's session cookie. IDs only, never names or phone numbers.</summary>
public static class AuthClaims
{
    public const string TeacherId = "teacher_id";

    /// <summary>One claim per class she belongs to (T-115); which one the app shows is the browser's choice.</summary>
    public const string ClassId = "class_id";

    /// <summary>
    /// Set only when she signed in with her PIN. The admin check needs it (D-131), so the demo's one-tap sign-in
    /// (<c>POST /api/demo/login</c>) and a session from before the claim existed are never an admin's.
    /// </summary>
    public const string PinSession = "pin_session";

    /// <summary><c>Teacher.SessionVersion</c> at sign-in (D-132). A session from before it existed reads as 0.</summary>
    public const string SessionVersion = "session_version";

    public static ClaimsPrincipal Teacher(
        Guid teacherId,
        IEnumerable<Guid> classIds,
        string authenticationType,
        bool pinSession = false,
        int sessionVersion = 0)
    {
        var claims = new List<Claim> { new(TeacherId, teacherId.ToString()) };
        claims.AddRange(classIds.Distinct().Select(id => new Claim(ClassId, id.ToString())));
        if (pinSession)
        {
            claims.Add(new Claim(PinSession, "true"));
        }

        claims.Add(new Claim(SessionVersion, sessionVersion.ToString(CultureInfo.InvariantCulture)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType));
    }

    public static int GetSessionVersion(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(SessionVersion), CultureInfo.InvariantCulture, out var version) ? version : 0;

    /// <summary>Whether she signed in with her PIN.</summary>
    public static bool IsPinSession(this ClaimsPrincipal user) => user.HasClaim(PinSession, "true");

    public static Guid? GetTeacherId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(TeacherId), out var id) ? id : null;

    /// <summary>Every class she can open, from the session.</summary>
    public static IReadOnlyList<Guid> GetClassIds(this ClaimsPrincipal user) =>
        user.FindAll(ClassId).Select(c => Guid.TryParse(c.Value, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .ToList();

    /// <summary>Whether she belongs to <paramref name="classId"/>: the check for every class route (T-115).</summary>
    public static bool IsInClass(this ClaimsPrincipal user, Guid classId) =>
        user.FindAll(ClassId).Any(c => Guid.TryParse(c.Value, out var id) && id == classId);
}
