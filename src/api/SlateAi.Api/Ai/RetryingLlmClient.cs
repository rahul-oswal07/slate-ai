namespace SlateAi.Api.Ai;

/// <summary>Claude with <see cref="BriefRetry"/> (T-196). <paramref name="inner"/> is the logged client, so every try is logged.</summary>
public sealed class RetryingLlmClient(ILlmClient inner, BriefRetry retry) : ILlmClient
{
    public Task<LlmResponse> CompleteJsonAsync(LlmRequest request, CancellationToken cancellationToken) =>
        retry.RunAsync(
            () => inner.CompleteJsonAsync(request, cancellationToken), e => e is LlmException { IsBrief: true }, cancellationToken);
}
