using System.Net;
using Microsoft.Extensions.Options;

namespace SlateAi.Api.Ai;

/// <summary><c>Ai:Retry</c>: how a brief error from Claude or Sarvam is tried again (T-196).</summary>
public sealed class AiRetryOptions
{
    /// <summary>The first try and the ones after it.</summary>
    public int Tries { get; set; } = 4;

    /// <summary>Before the second try; each wait after it is three times as long (1, 3, 9 seconds).</summary>
    public double FirstWaitSeconds { get; set; } = 1;

    /// <summary>
    /// No new try starts once this long has passed since the first, its wait included. So a quick "busy" is tried again
    /// and a call that already hung for a minute is not: the teacher gets the fallback or the message instead.
    /// </summary>
    public double StopAfterSeconds { get; set; } = 45;
}

/// <summary>
/// Tries a call again after a brief error (rate limit, overloaded, timeout, dropped connection) and after nothing else:
/// a refusal, output cut off at its limit, bad input or a missing key fails at once. It goes around the logged client,
/// so every try is its own <c>AiCall</c> row.
/// </summary>
public sealed class BriefRetry(IOptions<AiOptions> options, TimeProvider clock, ILogger<BriefRetry> logger)
{
    private const int WaitGrowth = 3;

    /// <summary>The statuses a provider gives for "busy" or "try later", its own errors (5xx, Claude's 529) included.</summary>
    public static bool IsBrief(HttpStatusCode status) =>
        status is HttpStatusCode.RequestTimeout or HttpStatusCode.Conflict or HttpStatusCode.TooManyRequests || (int)status >= 500;

    public async Task<T> RunAsync<T>(Func<Task<T>> call, Func<Exception, bool> isBrief, CancellationToken cancellationToken)
    {
        var retry = options.Value.Retry;
        var started = clock.GetTimestamp();
        var wait = TimeSpan.FromSeconds(retry.FirstWaitSeconds);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await call();
            }
            catch (Exception e) when (isBrief(e)
                                          && attempt < retry.Tries
                                          && !cancellationToken.IsCancellationRequested
                                          && clock.GetElapsedTime(started) + wait <= TimeSpan.FromSeconds(retry.StopAfterSeconds))
            {
                logger.LogInformation(
                    "Try {Attempt} of {Tries} failed briefly ({Error}); trying again in {Seconds} s",
                    attempt, retry.Tries, e.InnerException?.GetType().Name ?? e.Message, wait.TotalSeconds);
            }

            await Task.Delay(wait, clock, cancellationToken);
            wait *= WaitGrowth;
        }
    }
}
