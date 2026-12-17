using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SlateAi.Api.Features.Auth;

namespace SlateAi.Api.Tests.Infrastructure;

/// <summary>
/// Signs a request in as a teacher from test headers, so endpoint tests don't go through the PIN flow.
/// Requests without the headers fall through to the real session cookie.
/// </summary>
public static class TestAuth
{
    public const string TeacherHeader = "X-Test-Teacher";
    public const string ClassHeader = "X-Test-Class";

    /// <summary>Marks the test teacher as an admin (D-131); <see cref="TestAdminAccess"/> reads it.</summary>
    public const string AdminHeader = "X-Test-Admin";

    private const string AdminClaim = "test_admin";

    private const string HeaderScheme = "TestHeaders";
    private const string SelectorScheme = "TestHeadersOrCookie";

    public static void Add(IServiceCollection services) =>
        services
            .AddAuthentication(options => options.DefaultScheme = SelectorScheme)
            .AddScheme<AuthenticationSchemeOptions, HeaderHandler>(HeaderScheme, _ => { })
            .AddPolicyScheme(SelectorScheme, null, options => options.ForwardDefaultSelector = context =>
                context.Request.Headers.ContainsKey(TeacherHeader)
                    ? HeaderScheme
                    : CookieAuthenticationDefaults.AuthenticationScheme);

    /// <summary>A client over HTTPS (the session cookie is Secure) with no one signed in.</summary>
    public static HttpClient CreateHttpsClient(this ApiFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    /// <summary>A client signed in as the teacher of <paramref name="classId"/>.</summary>
    public static HttpClient CreateTeacherClient(this ApiFactory factory, Guid classId, Guid? teacherId = null) =>
        factory.CreateTeacherClient([classId], teacherId);

    /// <summary>A client signed in as a teacher of every class in <paramref name="classIds"/> (T-115).</summary>
    public static HttpClient CreateTeacherClient(this ApiFactory factory, IReadOnlyList<Guid> classIds, Guid? teacherId = null)
    {
        var client = factory.CreateHttpsClient();
        client.DefaultRequestHeaders.Add(TeacherHeader, (teacherId ?? Guid.NewGuid()).ToString());
        client.DefaultRequestHeaders.Add(ClassHeader, string.Join(',', classIds));
        return client;
    }

    /// <summary>A client signed in as an admin (D-131), who can open every <c>/api/admin</c> route.</summary>
    public static HttpClient CreateAdminClient(this ApiFactory factory)
    {
        var client = factory.CreateTeacherClient([]);
        client.DefaultRequestHeaders.Add(AdminHeader, "true");
        return client;
    }

    /// <summary>
    /// The admin check in endpoint tests: a teacher is an admin when the test said so with <see cref="AdminHeader"/>.
    /// The real <c>AdminAccess</c> (phone in <c>Admin:Phones</c>) has its own tests.
    /// </summary>
    public sealed class TestAdminAccess : IAdminAccess
    {
        public bool IsListed(string phone) => false;

        public Task<bool> IsAdminAsync(ClaimsPrincipal user, CancellationToken cancellationToken) =>
            Task.FromResult(user.HasClaim(AdminClaim, "true"));
    }

    private sealed class HeaderHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Guid.TryParse(Request.Headers[TeacherHeader], out var teacherId))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            // One class or several, comma-separated (T-115).
            var classIds = Request.Headers[ClassHeader].ToString()
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(value => Guid.TryParse(value, out var id) ? id : Guid.Empty)
                .Where(id => id != Guid.Empty);
            // Stands in for a teacher who signed in with her PIN.
            ClaimsPrincipal user = AuthClaims.Teacher(teacherId, classIds, HeaderScheme, pinSession: true);
            if (Request.Headers[AdminHeader] == "true")
            {
                ((ClaimsIdentity)user.Identity!).AddClaim(new Claim(AdminClaim, "true"));
            }
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(user, HeaderScheme)));
        }
    }
}
