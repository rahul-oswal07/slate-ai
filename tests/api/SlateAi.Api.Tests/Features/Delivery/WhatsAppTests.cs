using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SlateAi.Api.Features.Delivery;
using SlateAi.Api.Features.EveningMessages;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Delivery;

public sealed class WhatsAppTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly Guid Ravi = Guid.NewGuid();
    private static readonly Guid Unregistered = Guid.NewGuid();

    /// <summary>Ravi's number as saved on the admin page; the delivery store passes it on each message (D-114).</summary>
    private const string RaviPhone = "+919812345678";

    private static WhatsAppOptions Settings() => new()
    {
        PhoneNumberId = "1234567890",
        AccessToken = "test-token",
        // The shipped default has no plain evening template (D-107); these tests give it one to test the send itself.
        Evening = new WhatsAppTemplate { Name = "evening_absence_v2", WordingVersion = "4" },
    };

    private static DeliveryMessage Evening(Guid child, string language = "te", string wordingVersion = "4") =>
        new(Guid.NewGuid(), child, DeliveryKinds.Evening, language, ["Ravi", "పది తీసుకుని తీసివేత", "పేజీ 15"], "tok_123", wordingVersion,
            child == Ravi ? RaviPhone : null);

    private static (WhatsAppChannel Channel, StubHttpHandler Http) Create(
        WhatsAppOptions? settings = null, params Func<HttpResponseMessage>[] responses)
    {
        var http = new StubHttpHandler(responses.Length > 0
            ? responses
            : [() => StubHttpHandler.Json("""{"messaging_product":"whatsapp","messages":[{"id":"wamid.ABC"}]}""")]);
        var options = Options.Create(settings ?? Settings());
        var client = new WhatsAppClient(new HttpClient(http), options, NullLogger<WhatsAppClient>.Instance, TimeProvider.System);
        return (new WhatsAppChannel(client, options, new FixedClock(new(2026, 12, 17, 13, 0, 0, TimeSpan.Zero))), http);
    }

    [Fact]
    public async Task Sends_the_template_with_body_parameters_and_the_token_as_the_url_button()
    {
        var (channel, http) = Create();

        var result = await channel.SendAsync(Evening(Ravi), Ct);

        Assert.Equal(ChannelResult.Sent(ProviderMessageIds.Hash("wamid.ABC")), result);
        var (request, body) = Assert.Single(http.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://graph.facebook.com/v23.0/1234567890/messages", request.RequestUri!.ToString());
        Assert.Equal("Bearer test-token", request.Headers.Authorization!.ToString());

        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.Equal("whatsapp", root.GetProperty("messaging_product").GetString());
        Assert.Equal("919812345678", root.GetProperty("to").GetString());
        Assert.Equal("template", root.GetProperty("type").GetString());
        var template = root.GetProperty("template");
        Assert.Equal("evening_absence_v2", template.GetProperty("name").GetString());
        Assert.Equal("te", template.GetProperty("language").GetProperty("code").GetString());
        var components = template.GetProperty("components").EnumerateArray().ToList();
        Assert.Equal(
            ["Ravi", "పది తీసుకుని తీసివేత", "పేజీ 15"],
            components[0].GetProperty("parameters").EnumerateArray().Select(p => p.GetProperty("text").GetString()));
        Assert.Equal("button", components[1].GetProperty("type").GetString());
        Assert.Equal("url", components[1].GetProperty("sub_type").GetString());
        Assert.Equal("0", components[1].GetProperty("index").GetString());
        Assert.Equal("tok_123", components[1].GetProperty("parameters")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task A_delivery_carries_our_own_id_which_Meta_gives_back_with_its_statuses_T200()
    {
        var (channel, http) = Create();
        var message = Evening(Ravi);

        await channel.SendAsync(message, Ct);

        using var json = JsonDocument.Parse(Assert.Single(http.Requests).Body);
        Assert.Equal(message.DeliveryId.ToString(), json.RootElement.GetProperty("biz_opaque_callback_data").GetString());
    }

    [Theory]
    [InlineData("utility", true, "0.115")]
    [InlineData("marketing", true, null)] // not in the list: no price, rather than free
    [InlineData("utility", false, null)] // refused: not charged
    public async Task A_sent_message_gets_the_price_of_its_templates_category_T202(string category, bool accepted, string? price)
    {
        var settings = Settings();
        settings.Evening.Category = category;
        settings.Prices = [new() { CountryCode = "91", From = new(2026, 10, 1), Categories = new() { ["utility"] = 0.115m } }];
        var (channel, _) = accepted
            ? Create(settings)
            : Create(settings, () => StubHttpHandler.Json("""{"error":{"code":132001}}""", System.Net.HttpStatusCode.BadRequest));

        var result = await channel.SendAsync(Evening(Ravi), Ct);

        Assert.Equal(price, result.Price?.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task The_wamid_is_kept_only_as_a_hash_because_it_encodes_the_number()
    {
        // Shaped like a real wamid: base64 that contains the recipient's number (here the fictional 919812345678).
        const string wamid = "wamid.GAw5MTk4MTIzNDU2NzgVAgARGBJBQkNERUYwMTIzNDU2Nzg5QUIA";
        var (channel, _) = Create(null, () => StubHttpHandler.Json($$"""{"messages":[{"id":"{{wamid}}"}]}"""));

        var result = await channel.SendAsync(Evening(Ravi), Ct);

        Assert.Equal(ProviderMessageIds.Hash(wamid), result.ProviderMessageId);
        Assert.StartsWith("sha256:", result.ProviderMessageId);
        Assert.Equal(71, result.ProviderMessageId!.Length);
        Assert.DoesNotContain("wamid", result.ProviderMessageId);
    }

    [Fact]
    public async Task The_plain_evening_message_is_not_sent_until_its_template_is_approved()
    {
        // D-107: no approved template yet, so the family keeps the demo chat; nothing of ours goes as hello_world.
        var settings = Settings();
        settings.Evening = new WhatsAppOptions().Evening;
        var (channel, http) = Create(settings);

        Assert.Equal(ChannelResult.Skipped("no-template"), await channel.SendAsync(Evening(Ravi), Ct));
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData("ta", false)]
    [InlineData("kn", true)]
    [InlineData("hi", true)]
    public async Task A_catch_up_goes_only_in_a_language_its_template_is_approved_in(string language, bool sent)
    {
        // catchup_link_v1 is approved in en, kn, te and hi (15 Nov); a Tamil catch-up stays on the demo chat.
        var (channel, http) = Create();

        var result = await channel.SendAsync(
            new DeliveryMessage(Guid.NewGuid(), Ravi, DeliveryKinds.CatchUp, language, ["Ravi", "x", "y"], "tok_9", Phone: RaviPhone), Ct);

        Assert.Equal(sent ? DeliveryStatus.Sent : DeliveryStatus.Skipped, result.Outcome);
        Assert.Equal(sent ? 1 : 0, http.Requests.Count);
    }

    [Fact]
    public void The_shipped_settings_bind_as_approved_at_Meta()
    {
        // appsettings.json merges into the defaults: no evening template, today's message in all five, catch-up not in ta.
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"))
            .Build();
        var settings = new WhatsAppOptions();
        configuration.GetSection(WhatsAppOptions.Section).Bind(settings);

        Assert.Equal("", settings.Evening.Name);
        // T-202: a price for today in both categories Meta could bill our templates in.
        Assert.Equal("INR", settings.Currency);
        Assert.All(["utility", "marketing"], c => Assert.NotNull(MessagePrices.For(settings.Prices, c, RaviPhone, new(2026, 12, 17))));
        Assert.Equal("todays_lesson_link_v1", settings.Todays.Name);
        Assert.Equal(["en", "hi", "kn", "ta", "te"], settings.Todays.Languages.Keys.Order());
        Assert.Equal("catchup_link_v1", settings.CatchUp.Name);
        Assert.Equal(["en", "hi", "kn", "te"], settings.CatchUp.Languages.Keys.Order());
        // weekly_star_v1 is in review at Meta (T-125): no language until it is approved.
        Assert.Equal(("weekly_star_v1", "1"), (settings.WeeklyStar.Name, settings.WeeklyStar.WordingVersion));
        Assert.Empty(settings.WeeklyStar.Languages);
        // Step 2 (T-106) is off until Rahul switches it on.
        Assert.False(settings.ChatLesson.Enabled);
        Assert.Equal("todays_lesson_chat_v1", settings.ChatLesson.Template.Name);
        Assert.True(settings.ChatLesson.JoinDisclosure);
    }

    [Fact]
    public async Task Switched_on_todays_message_goes_as_the_chat_template_with_send_it_here_and_the_link_T106()
    {
        var settings = Settings();
        settings.ChatLesson.Enabled = true;
        var (channel, http) = Create(settings);

        var result = await channel.SendAsync(
            new DeliveryMessage(Guid.NewGuid(), Ravi, DeliveryKinds.Todays, "te", ["Ravi", "lesson", "4"], "tok_9", "4", RaviPhone), Ct);

        Assert.Equal(DeliveryStatus.Sent, result.Outcome);
        using var json = JsonDocument.Parse(Assert.Single(http.Requests).Body);
        var template = json.RootElement.GetProperty("template");
        Assert.Equal("todays_lesson_chat_v1", template.GetProperty("name").GetString());
        var components = template.GetProperty("components").EnumerateArray().ToList();
        Assert.Equal(("quick_reply", "0"), (components[1].GetProperty("sub_type").GetString(), components[1].GetProperty("index").GetString()));
        Assert.Equal("lesson:tok_9", components[1].GetProperty("parameters")[0].GetProperty("payload").GetString());
        Assert.Equal(("url", "1"), (components[2].GetProperty("sub_type").GetString(), components[2].GetProperty("index").GetString()));
        Assert.Equal("tok_9", components[2].GetProperty("parameters")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task Switched_on_a_language_without_the_chat_template_and_other_kinds_keep_the_link_templates_T106()
    {
        var settings = Settings();
        settings.ChatLesson.Enabled = true;
        settings.ChatLesson.Template.Languages.Remove("ta");
        var (channel, http) = Create(settings);

        await channel.SendAsync(
            new DeliveryMessage(Guid.NewGuid(), Ravi, DeliveryKinds.Todays, "ta", ["Ravi", "lesson", "4"], "tok_9", "4", RaviPhone), Ct);
        await channel.SendAsync(
            new DeliveryMessage(Guid.NewGuid(), Ravi, DeliveryKinds.CatchUp, "kn", ["Ravi", "x", "y"], "tok_8", Phone: RaviPhone), Ct);

        Assert.Equal(2, http.Requests.Count);
        Assert.Contains("todays_lesson_link_v1", http.Requests[0].Body);
        Assert.Contains("catchup_link_v1", http.Requests[1].Body);
        Assert.DoesNotContain(http.Requests, r => r.Body.Contains("quick_reply"));
    }

    [Theory]
    [InlineData("en", "1", "sent")]
    [InlineData("kn", "1", "no-template")] // not approved at Meta in Kannada: stays on the demo chat
    [InlineData("en", "0", "wording-version")] // she approved other wording than the Meta template copies
    public async Task The_weekly_star_goes_as_weekly_star_v1_with_only_the_childs_name(string language, string version, string outcome)
    {
        var settings = Settings();
        settings.WeeklyStar.Languages["en"] = "en";
        var (channel, http) = Create(settings);

        var result = await channel.SendAsync(
            new DeliveryMessage(Guid.NewGuid(), Ravi, DeliveryKinds.WeeklyStar, language, ["Ravi"], "tok_star", version, RaviPhone), Ct);

        if (outcome == "sent")
        {
            Assert.Equal(DeliveryStatus.Sent, result.Outcome);
            var (_, body) = Assert.Single(http.Requests);
            Assert.Contains("weekly_star_v1", body);
            Assert.Contains("tok_star", body);
        }
        else
        {
            Assert.Equal(ChannelResult.Skipped(outcome), result);
            Assert.Empty(http.Requests);
        }
    }

    [Fact]
    public async Task By_default_no_weekly_star_goes_over_WhatsApp()
    {
        var (channel, http) = Create();

        var result = await channel.SendAsync(
            new DeliveryMessage(Guid.NewGuid(), Ravi, DeliveryKinds.WeeklyStar, "en", ["Ravi"], "tok_star", "1", RaviPhone), Ct);

        Assert.Equal(ChannelResult.Skipped("no-template"), result);
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData(DeliveryKinds.Todays, "todays_lesson_link_v1", new[] { "Ravi", "ಹೆಚ್ಚು – ಕಡಿಮೆ – ಸಮ", "4" })]
    [InlineData(DeliveryKinds.CatchUp, "catchup_link_v1", new[] { "Ravi", "ಹೆಚ್ಚು – ಕಡಿಮೆ – ಸಮ ಮತ್ತು ಸ್ಥಾನಬೆಲೆ", "ಪುಟ 4 ಮತ್ತು 6" })]
    public async Task Todays_message_and_catch_up_send_monikas_templates_with_their_values_and_the_link(
        string kind, string name, string[] parameters)
    {
        // D-98: the templates submitted on 14 Nov. A today's message is sent at the wording version of its evening row,
        // which its template doesn't check (its text is fixed; guardrail 3 rests on the approved today's message).
        var (channel, http) = Create();

        var result = await channel.SendAsync(
            new DeliveryMessage(Guid.NewGuid(), Ravi, kind, "kn", parameters, "tok_9", kind == DeliveryKinds.Todays ? "3" : null, RaviPhone), Ct);

        Assert.Equal(DeliveryStatus.Sent, result.Outcome);
        using var json = JsonDocument.Parse(Assert.Single(http.Requests).Body);
        var template = json.RootElement.GetProperty("template");
        Assert.Equal(name, template.GetProperty("name").GetString());
        Assert.Equal("kn", template.GetProperty("language").GetProperty("code").GetString());
        var components = template.GetProperty("components").EnumerateArray().ToList();
        Assert.Equal(parameters, components[0].GetProperty("parameters").EnumerateArray().Select(p => p.GetProperty("text").GetString()));
        Assert.Equal("url", components[1].GetProperty("sub_type").GetString());
        Assert.Equal("tok_9", components[1].GetProperty("parameters")[0].GetProperty("text").GetString());
    }

    [Theory]
    [InlineData(DeliveryKinds.Todays)]
    [InlineData(DeliveryKinds.CatchUp)]
    public async Task A_message_code_could_not_fill_is_skipped_without_calling_whatsapp(string kind)
    {
        // e.g. a lesson whose page isn't in Nalikali: the template's fixed text says Nalikali, so nothing goes.
        var (channel, http) = Create();

        var result = await channel.SendAsync(new DeliveryMessage(Guid.NewGuid(), Ravi, kind, "kn", [], "tok_9", Phone: RaviPhone), Ct);

        Assert.Equal(ChannelResult.Skipped("no-values"), result);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task A_child_without_a_registered_number_is_skipped_without_calling_whatsapp()
    {
        var (channel, http) = Create();

        var result = await channel.SendAsync(Evening(Unregistered), Ct);

        Assert.Equal(ChannelResult.Skipped("no-recipient"), result);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task It_dials_the_number_saved_on_the_admin_page()
    {
        // T-118; the only number WhatsApp uses since D-114.
        var (channel, http) = Create();
        var message = Evening(Unregistered) with { Phone = "+447700900123" };

        var result = await channel.SendAsync(message, Ct);

        Assert.Equal(ChannelResult.Sent(ProviderMessageIds.Hash("wamid.ABC")), result);
        using var json = JsonDocument.Parse(Assert.Single(http.Requests).Body);
        Assert.Equal("447700900123", json.RootElement.GetProperty("to").GetString());
    }

    [Fact]
    public async Task Without_a_saved_number_nothing_is_sent_D114()
    {
        var (channel, http) = Create();

        var result = await channel.SendAsync(Evening(Unregistered), Ct);

        Assert.Equal(ChannelResult.Skipped("no-recipient"), result);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task A_language_without_an_approved_template_is_skipped()
    {
        var settings = Settings();
        settings.Evening.Languages.Remove("te");
        var (channel, http) = Create(settings);

        Assert.Equal(ChannelResult.Skipped("no-template"), await channel.SendAsync(Evening(Ravi), Ct));
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task An_evening_approved_at_another_wording_version_is_skipped()
    {
        // The Meta template copies the wording at version 4; a message she approved at v3 is not what WhatsApp shows.
        var (channel, http) = Create();

        Assert.Equal(ChannelResult.Skipped("wording-version"), await channel.SendAsync(Evening(Ravi, wordingVersion: "3"), Ct));
        Assert.Empty(http.Requests);
    }

    [Fact]
    public void The_evening_template_copies_the_current_approved_wording_version()
    {
        // Bumping evening-message.json (D-49) means a new Meta template whose body copies the new text, and this default
        // (or WhatsApp:Evening:WordingVersion) moved with it; until then evening WhatsApp sends are skipped.
        var wording = EveningWording.Load(Path.Combine(AppContext.BaseDirectory, "data/seed/evening-message.json"));

        Assert.Equal(wording.Version, new WhatsAppOptions().Evening.WordingVersion);
    }

    [Fact]
    public async Task Missing_credentials_fail_without_calling_whatsapp()
    {
        var settings = Settings();
        settings.AccessToken = null;
        var (channel, http) = Create(settings);

        Assert.Equal(ChannelResult.Failed("not-configured"), await channel.SendAsync(Evening(Ravi), Ct));
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"code":132001,"message":"Template does not exist"}}""", "failed", "graph-132001")]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":{"code":190,"message":"Token expired"}}""", "failed", "graph-190")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"code":131048,"message":"Spam rate limit"}}""", "retry", "graph-131048")]
    [InlineData(HttpStatusCode.TooManyRequests, "", "retry", "http-429")]
    [InlineData(HttpStatusCode.BadGateway, "<html>bad gateway</html>", "retry", "http-502")]
    [InlineData(HttpStatusCode.OK, """{"messages":[]}""", "failed", "no-message-id")]
    public async Task Errors_map_to_retry_or_failed(HttpStatusCode status, string body, string outcome, string error)
    {
        var (channel, _) = Create(null, () => StubHttpHandler.Json(body, status));

        var result = await channel.SendAsync(Evening(Ravi), Ct);

        Assert.Equal(outcome, result.Outcome);
        Assert.Equal(error, result.Error);
    }

    [Fact]
    public async Task A_network_error_is_retried()
    {
        var (channel, _) = Create(null, () => throw new HttpRequestException("connection refused"));

        Assert.Equal(ChannelResult.Retry("network"), await channel.SendAsync(Evening(Ravi), Ct));
    }
}
