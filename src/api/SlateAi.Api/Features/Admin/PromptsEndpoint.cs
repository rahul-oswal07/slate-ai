using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using SlateAi.Api.Ai;
using SlateAi.Api.Speech;

namespace SlateAi.Api.Features.Admin;

/// <param name="PromptVersion">The version it ran with, which may be older than the one here now.</param>
/// <param name="Result">An <see cref="AiCallResult"/>.</param>
/// <param name="Detail">The log's own code: the error, else the verdict.</param>
public sealed record LastAiCall(DateTimeOffset At, int? PromptVersion, string Model, string Result, string? Detail);

/// <param name="ModelKey">The <c>Ai:Models</c> setting that names its model.</param>
/// <param name="LastCall">Its newest call on this server; null when it has never been called.</param>
public sealed record PromptRow(string Id, int Version, string ModelKey, string Model, LastAiCall? LastCall);

public sealed record SpeechRow(string Model, LastAiCall? LastCall);

/// <param name="Fakes">AI is switched to the built-in fakes: no model below is called.</param>
/// <param name="ClaudeKeySet">Whether there is a key, never the key.</param>
public sealed record PromptsResponse(
    bool Fakes, bool ClaudeKeySet, bool SarvamKeySet, IReadOnlyList<PromptRow> Prompts, SpeechRow SpeechToText,
    SpeechRow TextToSpeech, string Voice, double Pace);

/// <summary>
/// Which prompts and models this server runs (T-159). Admin only (D-131) and read only: a prompt changes in the repo with
/// an eval (guardrail 6) and a model in the server's settings (guardrail 5). Neither prompt text nor a key is shown.
/// </summary>
public static class PromptsEndpoint
{
    /// <summary>Mapped by <see cref="AdminEndpoints.MapAdminEndpoints"/>.</summary>
    public static IEndpointRouteBuilder MapPromptsEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/prompts", GetAsync)
            .WithTags("Admin")
            .WithSummary("The prompts, models and speech settings this server runs, and when each was last used (T-159)")
            .WithDescription(
                "Every file in prompts/ with its version and the model its model_key is set to, plus the Sarvam models and " +
                "voice. Keys only as set or not; prompt text is never returned. Admin only (D-131).");
        return app;
    }

    private static async Task<Ok<PromptsResponse>> GetAsync(
        HttpContext http, PromptLibrary prompts, IAiCallLogStore store, IOptions<AiOptions> aiOptions,
        IOptions<AnthropicOptions> anthropic, IOptions<SarvamOptions> sarvamOptions, CancellationToken cancellationToken)
    {
        var (ai, sarvam) = (aiOptions.Value, sarvamOptions.Value);
        var latest = (await store.LatestPerPurposeAsync(cancellationToken)).ToDictionary(c => c.Purpose, StringComparer.Ordinal);
        LastAiCall? Last(string purpose) => latest.GetValueOrDefault(purpose) is { } c
            ? new LastAiCall(c.CreatedAt, c.PromptVersion, c.Model, AiCallResult.Of(c), c.Error ?? c.Verdict)
            : null;

        AdminEndpoints.NoStore(http);
        return TypedResults.Ok(new PromptsResponse(
            ai.UseFakes,
            !string.IsNullOrWhiteSpace(anthropic.Value.ApiKey),
            !string.IsNullOrWhiteSpace(sarvam.ApiKey),
            prompts.All
                .OrderBy(p => Step(p.Id)).ThenBy(p => p.Id, StringComparer.Ordinal)
                .Select(p => new PromptRow(p.Id, p.Version, p.ModelKey, ai.Models[p.ModelKey], Last(p.Id)))
                .ToList(),
            new SpeechRow(sarvam.SttModel, Last("stt")),
            new SpeechRow(sarvam.TtsModel, Last("tts")),
            sarvam.TtsSpeaker,
            sarvam.TtsPace));
    }

    /// <summary>10 for "a10-textbook-outline", so it comes after a2; an ID without a step number goes last.</summary>
    private static int Step(string id) =>
        int.TryParse(id.AsSpan(1, Math.Max(0, id.IndexOf('-') - 1)), out var step) ? step : int.MaxValue;
}
