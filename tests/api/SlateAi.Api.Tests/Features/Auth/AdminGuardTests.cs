using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SlateAi.Api.Features.Auth;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Auth;

/// <summary>D-131: every route under /api/admin is closed to anyone who isn't a signed-in admin.</summary>
public sealed partial class AdminGuardTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_admin_route_refuses_without_a_session_and_hides_from_a_teacher_who_is_not_an_admin()
    {
        await using var factory = FakeApi.Create(settings: new Dictionary<string, string?> { ["Demo:Enabled"] = "true" });
        using var anonymous = factory.CreateHttpsClient();
        using var teacher = factory.CreateTeacherClient(Guid.NewGuid());

        var routes = AdminRoutes(factory);

        // The list is read from the app, so a route added later (T-149 onwards) is checked without touching this test.
        Assert.True(routes.Count >= 25, $"Only {routes.Count} admin routes found.");
        Assert.Contains(routes, r => r is ("POST", "/api/admin/whatsapp/test"));
        Assert.Contains(routes, r => r.Url.StartsWith("/api/admin/curriculum-imports", StringComparison.Ordinal));
        Assert.Contains(routes, r => r.Url == "/api/admin/lesson-feedback");
        foreach (var (method, url) in routes)
        {
            using var signedOut = await anonymous.SendAsync(new HttpRequestMessage(new HttpMethod(method), url), Ct);
            using var notAdmin = await teacher.SendAsync(new HttpRequestMessage(new HttpMethod(method), url), Ct);
            Assert.True(signedOut.StatusCode == HttpStatusCode.Unauthorized, $"{method} {url} gave {signedOut.StatusCode} signed out.");
            Assert.True(notAdmin.StatusCode == HttpStatusCode.NotFound, $"{method} {url} gave {notAdmin.StatusCode} to a teacher.");
        }
    }

    [Fact]
    public async Task An_admin_gets_through()
    {
        await using var factory = FakeApi.Create();
        using var admin = factory.CreateAdminClient();

        var response = await admin.GetAsync("/api/admin/lesson-links", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/adminx")]
    [InlineData("/api/me")]
    public async Task Routes_outside_api_admin_are_not_guarded(string url)
    {
        await using var factory = FakeApi.Create();
        using var anonymous = factory.CreateHttpsClient();

        var response = await anonymous.GetAsync(url, Ct);

        // /api/me answers 401 itself; /api/adminx is no route, so 404 rather than the guard's 401.
        Assert.Equal(url == "/api/me" ? HttpStatusCode.Unauthorized : HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("9000000000", true)]
    [InlineData("+91 90000 00000", true)]
    [InlineData("09000000000", true)]
    [InlineData("9123456789", false)]
    [InlineData("", false)]
    public async Task The_real_check_compares_her_stored_phone_with_the_listed_ones(string listed, bool expected)
    {
        var teacherId = Guid.NewGuid();
        var access = new AdminAccess(new PhoneStore(teacherId, "+919000000000"), Options(listed));

        Assert.Equal(expected, await access.IsAdminAsync(User(teacherId), Ct));
    }

    [Fact]
    public async Task No_listed_phones_a_deleted_teacher_a_demo_session_or_no_session_are_never_admins()
    {
        var teacherId = Guid.NewGuid();
        var store = new PhoneStore(teacherId, "+919000000000");

        Assert.False(await new AdminAccess(store, Options()).IsAdminAsync(User(teacherId), Ct));
        Assert.False(await new AdminAccess(store, Options("9000000000")).IsAdminAsync(User(Guid.NewGuid()), Ct));
        Assert.False(await new AdminAccess(store, Options("9000000000")).IsAdminAsync(
            AuthClaims.Teacher(teacherId, [], "Test"), Ct));
        Assert.False(await new AdminAccess(store, Options("9000000000")).IsAdminAsync(new ClaimsPrincipal(), Ct));
    }

    [Fact]
    public async Task A_session_from_before_D131_is_never_an_admin()
    {
        // Sessions last 30 days and renew, and an old one doesn't say whether it came from the demo's sign-in without a PIN.
        var teacherId = Guid.NewGuid();
        var access = new AdminAccess(new PhoneStore(teacherId, "+919000000000"), Options("9000000000"));
        var oldSession = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(AuthClaims.TeacherId, teacherId.ToString())], "Test"));

        Assert.False(await access.IsAdminAsync(oldSession, Ct));
    }

    /// <summary>Every admin route the app maps, with its parameters filled in.</summary>
    private static List<(string Method, string Url)> AdminRoutes(ApiFactory factory)
    {
        _ = factory.Server; // starts the app, so its endpoints are mapped
        return factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/admin", StringComparison.OrdinalIgnoreCase) == true)
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET"])
                .Select(method => (method, Fill(e.RoutePattern.RawText!))))
            .Distinct()
            .ToList();
    }

    private static string Fill(string pattern) =>
        Parameter().Replace(pattern, m => m.Value.Contains(":guid") ? Guid.NewGuid().ToString() : "x");

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex Parameter();

    private static ClaimsPrincipal User(Guid teacherId) =>
        AuthClaims.Teacher(teacherId, [], "Test", pinSession: true);

    private static IOptions<AdminOptions> Options(params string[] phones) =>
        Microsoft.Extensions.Options.Options.Create(new AdminOptions { Phones = phones });

    /// <summary>One teacher's stored phone; only <see cref="GetPhoneAsync"/> is used by the admin check.</summary>
    private sealed class PhoneStore(Guid teacherId, string phone) : IAuthStore
    {
        public Task<string?> GetPhoneAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(id == teacherId ? phone : null);

        public Task<TeacherSession?> GetSessionAsync(Guid teacherId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<TeacherLogin?> FindByPhoneAsync(string phone, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task SetPinFailuresAsync(Guid id, int failedAttempts, DateTimeOffset? lockedUntil, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<MeResponse?> GetMeAsync(Guid id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<MeResponse?> MarkWelcomedAsync(Guid id, DateTimeOffset at, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
