namespace SlateAi.Api.Ai;

public sealed class AiOptions
{
    public const string Section = "Ai";

    /// <summary>"Claude" (default) or "Fake" (no keys needed; local UI work and tests).</summary>
    public string Provider { get; set; } = "Claude";

    /// <summary>Model ID per prompt <c>model_key</c>, e.g. Mapping → claude-sonnet-5-5 (guardrail 5).</summary>
    public Dictionary<string, string> Models { get; set; } = [];

    /// <summary>
    /// What each model costs, by model ID, for the AI call log's estimate (T-157). A model without one shows "no price":
    /// Sarvam's speech is not billed by token, and the fakes cost nothing.
    /// </summary>
    public Dictionary<string, AiPrice> Prices { get; set; } = [];

    /// <summary>Trying again after a brief error from Claude or Sarvam (T-196).</summary>
    public AiRetryOptions Retry { get; set; } = new();

    /// <summary>Folder of prompt files, relative to the app's output directory.</summary>
    public string PromptsDirectory { get; set; } = "prompts";

    public bool UseFakes => string.Equals(Provider, "Fake", StringComparison.OrdinalIgnoreCase);

    public string ModelFor(string modelKey) =>
        Models.TryGetValue(modelKey, out var model) && !string.IsNullOrWhiteSpace(model)
            ? model
            : throw new LlmException(LlmFailure.NotConfigured, $"No model configured for Ai:Models:{modelKey}.");
}

/// <summary>US dollars per million tokens, from the provider's price list.</summary>
public class AiTokenPrice
{
    /// <summary>Input neither read from nor written to the prompt cache.</summary>
    public decimal Input { get; set; }

    public decimal Output { get; set; }
    public decimal CacheRead { get; set; }

    /// <summary>The 5-minute cache, the one <see cref="ClaudeLlmClient"/> writes to.</summary>
    public decimal CacheWrite { get; set; }
}

public sealed class AiPrice : AiTokenPrice
{
    /// <summary>Prices for the whole call once its prompt passes a length (Claude Haiku 5.5); null when there are none.</summary>
    public LongPromptPrice? LongPrompt { get; set; }

    /// <summary>What one call cost, in US dollars. Its prompt length counts cached input too.</summary>
    public decimal Cost(int input, int output, int cacheRead, int cacheWrite)
    {
        AiTokenPrice price = LongPrompt is { } tier && (long)input + cacheRead + cacheWrite > tier.OverTokens ? tier : this;
        return ((input * price.Input) + (output * price.Output) + (cacheRead * price.CacheRead) + (cacheWrite * price.CacheWrite))
            / 1_000_000m;
    }
}

public sealed class LongPromptPrice : AiTokenPrice
{
    public int OverTokens { get; set; }
}

public sealed class AnthropicOptions
{
    public const string Section = "Anthropic";

    /// <summary>From user-secrets or the environment only, never appsettings.</summary>
    public string? ApiKey { get; set; }
}
