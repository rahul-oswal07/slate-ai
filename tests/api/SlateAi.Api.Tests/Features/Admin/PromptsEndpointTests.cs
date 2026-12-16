using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Ai;
using SlateAi.Api.Features.Admin;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Admin;

/// <summary>The prompts and models page (T-159): what runs here, without the text of a prompt or a key.</summary>
public sealed class PromptsEndpointTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly DateTimeOffset At = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);

    private static async Task<(PromptsResponse Page, string Json, PromptLibrary Library)> GetAsync(
        IReadOnlyList<AiCallEntry>? calls = null, Dictionary<string, string?>? settings = null)
    {
        await using var factory = FakeApi.Create(
            services => services.AddSingleton<IAiCallLogStore>(new AiCallLogTests.FakeLogStore { Calls = calls ?? [] }), settings: settings);
        using var client = factory.CreateAdminClient();
        var response = await client.GetAsync("/api/admin/prompts", Ct);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        return ((await response.Content.ReadFromJsonAsync<PromptsResponse>(Ct))!, await response.Content.ReadAsStringAsync(Ct),
            factory.Services.GetRequiredService<PromptLibrary>());
    }

    [Fact]
    public async Task Lists_every_prompt_file_with_its_version_and_model_but_not_its_text()
    {
        var (page, json, library) = await GetAsync();

        var files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "prompts"), "*.md")
            .Select(f => Path.GetFileNameWithoutExtension(f)!).Where(f => f != "README").ToList();
        Assert.NotEmpty(files);
        Assert.Equal(files.Order(), page.Prompts.Select(p => p.Id).Order());
        Assert.All(page.Prompts, p => Assert.Equal(library.Get(p.Id).Version, p.Version));
        Assert.Equal(("Check", "claude-haiku-5-5"), page.Prompts.Where(p => p.Id == "a4-check").Select(p => (p.ModelKey, p.Model)).Single());
        Assert.All(library.All, p => Assert.DoesNotContain(p.Text[..40], json));
        Assert.True(
            page.Prompts.ToList().FindIndex(p => p.Id == "a2-compression") < page.Prompts.ToList().FindIndex(p => p.Id == "a10-textbook-outline"));
    }

    [Fact]
    public async Task Says_when_each_was_last_used_and_how_it_went()
    {
        AiCallEntry Call(string purpose, int days, string? verdict, string? error = null) =>
            new(Guid.NewGuid(), At.AddDays(days), purpose, 2, "a-model", 900, 1, 1, 0, 0, verdict, error);

        var (page, _, _) = await GetAsync(
            [Call("a3-script", 0, "valid"), Call("a3-script", 1, "fallback:name"), Call("tts", 0, null, "Rejected: x")]);

        Assert.Equal(new LastAiCall(At.AddDays(1), 2, "a-model", "fallback", "fallback:name"), page.Prompts.Single(p => p.Id == "a3-script").LastCall);
        Assert.Null(page.Prompts.Single(p => p.Id == "a4-check").LastCall);
        Assert.Equal("Rejected: x", page.TextToSpeech.LastCall!.Detail);
        Assert.Null(page.SpeechToText.LastCall);
    }

    [Fact]
    public async Task Keys_show_only_as_set_or_not()
    {
        var (set, json, _) = await GetAsync(settings: new() { ["Anthropic:ApiKey"] = "secret-claude", ["Sarvam:ApiKey"] = "secret-sarvam" });
        var (missing, _, _) = await GetAsync(settings: new() { ["Anthropic:ApiKey"] = "", ["Sarvam:ApiKey"] = "" });

        Assert.True(set is { ClaudeKeySet: true, SarvamKeySet: true });
        Assert.DoesNotContain("secret-", json);
        Assert.True(missing is { ClaudeKeySet: false, SarvamKeySet: false });
    }
}
