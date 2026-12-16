using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Features.Delivery;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Delivery;

/// <summary>The WhatsApp setup check (T-156): what is set on this server, and never a secret.</summary>
public sealed class WhatsAppSetupEndpointTests
{
    private const string Url = "/api/admin/whatsapp/setup";
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly string[] Secrets = ["AccessToken", "PhoneNumberId", "AppSecret", "VerifyToken"];

    [Fact]
    public async Task Everything_set_shows_as_set_and_no_value_leaves_the_server()
    {
        var at = new DateTimeOffset(2026, 12, 15, 13, 0, 0, TimeSpan.Zero);
        var settings = Secrets.ToDictionary(s => $"WhatsApp:{s}", s => (string?)$"secret-{s}-123456");
        settings["Delivery:Channel"] = "whatsapp";
        settings["WhatsApp:ChatLesson:Enabled"] = "true";
        settings["WhatsApp:WeeklyStar:Languages:en"] = "en";
        await using var factory = Create(settings, at);
        using var client = factory.CreateAdminClient();

        var response = await client.GetAsync(Url, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        var setup = (await response.Content.ReadFromJsonAsync<WhatsAppSetupResponse>(Ct))!;

        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.DoesNotContain("secret-", body);
        Assert.DoesNotContain("123456", body);
        Assert.Equal(("whatsapp", true, true, true, true, true),
            (setup.Channel, setup.AccessTokenSet, setup.PhoneNumberIdSet, setup.AppSecretSet, setup.VerifyTokenSet, setup.ChatLesson));
        Assert.Equal(at, setup.LastWebhookAt);
        Assert.Equal(["en"], setup.Templates.Single(t => t.Kind == "weeklyStar").Languages);
    }

    [Fact]
    public async Task Nothing_set_shows_as_not_set()
    {
        var settings = Secrets.ToDictionary(s => $"WhatsApp:{s}", _ => (string?)"");
        settings["Delivery:Channel"] = "demo";
        await using var factory = Create(settings, null);
        using var client = factory.CreateAdminClient();

        var setup = (await client.GetFromJsonAsync<WhatsAppSetupResponse>(Url, Ct))!;

        Assert.Equal(("demo", false, false, false, false, false),
            (setup.Channel, setup.AccessTokenSet, setup.PhoneNumberIdSet, setup.AppSecretSet, setup.VerifyTokenSet, setup.ChatLesson));
        Assert.Null(setup.LastWebhookAt);
        Assert.Equal(["evening", "todays", "catchUp", "weeklyStar", "chatLesson"], setup.Templates.Select(t => t.Kind));
        // The defaults: no evening template yet (D-107), no Tamil catch-up, no star language until Meta approves one.
        Assert.Null(setup.Templates[0].Name);
        Assert.Equal(["en", "hi", "kn", "te"], setup.Templates[2].Languages);
        Assert.Empty(setup.Templates[3].Languages);
    }

    private static ApiFactory Create(Dictionary<string, string?> settings, DateTimeOffset? lastWebhookAt) => FakeApi.Create(
        services => services.AddSingleton<IDeliveryLogStore>(
            new DeliveryLogEndpointTests.FakeLogStore { LastWebhookAt = lastWebhookAt }),
        settings: settings);
}
