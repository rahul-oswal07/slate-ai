using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Features.Delivery;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Delivery;

/// <summary>T-205: Meta's status of each template against what the app sends, from recorded Graph API answers.</summary>
public sealed class TemplateStatusEndpointTests
{
    private const string Url = "/api/admin/whatsapp/templates";
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>Two pages in the shape Meta gives them, "next" with the token in it included; IDs are made up.</summary>
    private const string First = """
        {"data":[
          {"name":"todays_lesson_link_v1","language":"en","status":"APPROVED","id":"1"},
          {"name":"todays_lesson_link_v1","language":"kn","status":"PAUSED","id":"2"},
          {"name":"todays_lesson_link_v1","language":"te","status":"APPROVED","id":"3"},
          {"name":"todays_lesson_link_v1","language":"hi","status":"APPROVED","id":"4"},
          {"name":"catchup_link_v1","language":"ta","status":"APPROVED","id":"5"}],
         "paging":{"cursors":{"before":"AAA","after":"BBB"},"next":"https://graph.facebook.com/v23.0/55/message_templates?access_token=leak&after=BBB"}}
        """;

    private const string Second = """
        {"data":[
          {"name":"weekly_star_v1","language":"en","status":"PENDING","id":"6"},
          {"name":"todays_lesson_chat_v1","language":"en","status":"APPROVED","id":"7"},
          {"name":"evening_absence_v1","language":"en","status":"APPROVED","id":"8"},
          {"name":"old_one","language":"en","status":"REJECTED","id":"9"},
          {"name":"hello_world","language":"en_US","status":"APPROVED","id":"10"}],
         "paging":{"cursors":{"before":"BBB","after":"CCC"}}}
        """;

    private readonly MovableClock _clock = new() { Now = new(2026, 12, 17, 6, 0, 0, TimeSpan.Zero) };

    [Fact]
    public async Task Flags_a_language_sent_but_not_approved_and_one_approved_but_not_sent()
    {
        var http = new StubHttpHandler(() => StubHttpHandler.Json(First), () => StubHttpHandler.Json(Second));
        await using var factory = Create(http);
        using var client = factory.CreateAdminClient();

        var response = await client.GetAsync(Url, Ct);
        Assert.DoesNotContain("test-token", await response.Content.ReadAsStringAsync(Ct));
        var status = (await response.Content.ReadFromJsonAsync<TemplateStatusResponse>(Ct))!;

        Assert.Equal((TemplateListState.Ok, _clock.Now), (status.State, status.CheckedAt));
        // No plain evening template yet (D-107), so it isn't listed.
        Assert.Equal(["todays", "catchUp", "weeklyStar", "chatLesson"], status.Templates.Select(t => t.Kind));
        Assert.Equal(
            [
                new("en", "approved", true, null), new("hi", "approved", true, null), new("kn", "paused", true, "notApproved"),
                new("ta", "missing", true, "notApproved"), new("te", "approved", true, null),
            ],
            status.Templates[0].Languages);
        Assert.Equal(new TemplateLanguage("ta", "approved", false, "unused"), status.Templates[1].Languages.Single(l => l.Language == "ta"));
        Assert.Equal([new("en", "pending", false, null)], status.Templates[2].Languages);
        // The chat lesson is off, so nothing of it is sent, approved or not.
        Assert.All(status.Templates[3].Languages, l => Assert.False(l.Sent));
        Assert.Equal(["evening_absence_v1"], status.Others);

        Assert.Equal(2, http.Requests.Count);
        Assert.All(http.Requests, r => Assert.Equal((HttpMethod.Get, "Bearer test-token"), (r.Request.Method, r.Request.Headers.Authorization!.ToString())));
        Assert.Equal("/v23.0/55/message_templates", http.Requests[0].Request.RequestUri!.AbsolutePath);
        Assert.EndsWith("&after=BBB", http.Requests[1].Request.RequestUri!.Query);
        Assert.DoesNotContain("access_token", http.Requests[1].Request.RequestUri!.Query);
    }

    [Fact]
    public async Task Meta_is_asked_once_in_five_minutes_and_sooner_after_a_failure()
    {
        var http = new StubHttpHandler(
            () => StubHttpHandler.Json("""{"error":{"code":2}}""", HttpStatusCode.InternalServerError), () => StubHttpHandler.Json(Second));
        await using var factory = Create(http);
        using var client = factory.CreateAdminClient();

        async Task<string> StateAfter(TimeSpan later)
        {
            _clock.Now += later;
            return (await client.GetFromJsonAsync<TemplateStatusResponse>(Url, Ct))!.State;
        }

        Assert.Equal("unreachable", await StateAfter(TimeSpan.Zero));
        Assert.Equal("unreachable", await StateAfter(TimeSpan.FromSeconds(20)));
        Assert.Single(http.Requests);
        Assert.Equal("ok", await StateAfter(TimeSpan.FromSeconds(10)));
        Assert.Equal("ok", await StateAfter(TimeSpan.FromMinutes(4)));
        Assert.Equal(2, http.Requests.Count);
        await StateAfter(TimeSpan.FromMinutes(1));
        Assert.Equal(3, http.Requests.Count);
    }

    [Theory]
    [InlineData(401, """{"error":{"code":190}}""", "refused")]
    [InlineData(403, """{"error":{"code":200}}""", "refused")]
    [InlineData(400, """{"error":{"code":100}}""", "refused")]
    [InlineData(429, "{}", "unreachable")]
    [InlineData(200, "<html>", "unreachable")]
    public async Task A_refusal_and_no_proper_answer_are_told_apart(int code, string body, string state)
    {
        await using var factory = Create(new StubHttpHandler(() => StubHttpHandler.Json(body, (HttpStatusCode)code)));
        using var client = factory.CreateAdminClient();

        var status = (await client.GetFromJsonAsync<TemplateStatusResponse>(Url, Ct))!;

        Assert.Equal(state, status.State);
        Assert.Empty(status.Templates);
    }

    [Theory]
    [InlineData("WhatsApp:AccessToken")]
    [InlineData("WhatsApp:BusinessAccountId")]
    public async Task Without_the_token_or_the_account_Meta_is_not_asked(string missing)
    {
        var http = new StubHttpHandler(() => StubHttpHandler.Json(First));
        await using var factory = Create(http, missing);
        using var client = factory.CreateAdminClient();

        Assert.Equal("notSet", (await client.GetFromJsonAsync<TemplateStatusResponse>(Url, Ct))!.State);
        Assert.Empty(http.Requests);
    }

    private ApiFactory Create(StubHttpHandler http, string? without = null) => FakeApi.Create(
        services =>
        {
            services.AddHttpClient<WhatsAppClient>().ConfigurePrimaryHttpMessageHandler(() => http);
            services.AddSingleton<TimeProvider>(_clock);
        },
        settings: new Dictionary<string, string?> { ["WhatsApp:AccessToken"] = "test-token", ["WhatsApp:BusinessAccountId"] = "55" }
            .ToDictionary(s => s.Key, s => s.Key == without ? "" : s.Value));
}
