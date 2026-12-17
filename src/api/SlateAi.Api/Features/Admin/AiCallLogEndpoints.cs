using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using SlateAi.Api.Ai;
using SlateAi.Api.Features.Attendance;

namespace SlateAi.Api.Features.Admin;

/// <summary>How an AI call ended (T-157), from its error and the verdict the caller gave its output.</summary>
public static class AiCallResult
{
    public const string Ok = "ok";

    /// <summary>The output was not used: rules, the teacher or the plain message stood in.</summary>
    public const string Fallback = "fallback";

    /// <summary>A4 ran and turned a script down.</summary>
    public const string CheckFailed = "checkFailed";

    /// <summary>The call itself failed.</summary>
    public const string Failed = "failed";

    public static readonly IReadOnlyList<string> All = [Ok, Fallback, CheckFailed, Failed];

    public static string Of(AiCallEntry call) =>
        call.Error is not null || Starts(call, "error:") ? Failed
        : Starts(call, "fallback") ? Fallback
        : Starts(call, "fail:") ? CheckFailed
        : Ok;

    private static bool Starts(AiCallEntry call, string prefix) => call.Verdict?.StartsWith(prefix, StringComparison.Ordinal) == true;
}

/// <param name="Cost">US dollars over the calls whose model has a price; null when none of them has one.</param>
/// <param name="Unpriced">How many calls <paramref name="Cost"/> leaves out because their model has no price.</param>
public sealed record AiCallTotals(int Calls, int Failed, int Fallbacks, decimal? Cost, int Unpriced);

public sealed record AiCallDay(DateOnly Date, AiCallTotals Totals);

public sealed record AiCallPurpose(string Purpose, AiCallTotals Totals);

/// <param name="Purpose">The prompt ID, "stt" or "tts".</param>
/// <param name="InputTokens">All input, cached or not.</param>
/// <param name="Cost">US dollars, or null when the model has no price.</param>
/// <param name="Result">An <see cref="AiCallResult"/>.</param>
public sealed record AiCallLogRow(
    Guid Id, DateTimeOffset CreatedAt, string Purpose, int? PromptVersion, string Model, int LatencyMs,
    int InputTokens, int OutputTokens, decimal? Cost, string Result, string? Verdict, string? Error);

/// <param name="Purposes">Every purpose in these days and this class, for the filter, whatever else is filtered.</param>
/// <param name="Calls">The newest <see cref="AiCallLogBuilder.Shown"/>; the totals count them all.</param>
public sealed record AiCallLogResponse(
    DateOnly From, DateOnly To, AiCallTotals Totals, IReadOnlyList<AiCallDay> Days, IReadOnlyList<AiCallPurpose> ByPurpose,
    IReadOnlyList<string> Purposes, IReadOnlyList<AiCallLogRow> Calls);

/// <summary>Costs and adds up the logged calls (T-157). Pure: every number on the page comes from here (guardrail 4).</summary>
public static class AiCallLogBuilder
{
    public const int Shown = 200;

    /// <param name="calls">Newest first.</param>
    public static AiCallLogResponse Build(
        DateOnly from, DateOnly to, IReadOnlyList<AiCallEntry> calls, string? purpose, string? result,
        IReadOnlyDictionary<string, AiPrice> prices)
    {
        var rows = calls
            .Where(c => (purpose is null || c.Purpose == purpose) && (result is null || AiCallResult.Of(c) == result))
            .Select(c => Row(c, prices))
            .ToList();
        return new AiCallLogResponse(
            from, to, Totals(rows),
            rows.GroupBy(r => SchoolClock.DateOf(r.CreatedAt)).OrderByDescending(g => g.Key)
                .Select(g => new AiCallDay(g.Key, Totals([.. g]))).ToList(),
            rows.GroupBy(r => r.Purpose).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => new AiCallPurpose(g.Key, Totals([.. g]))).ToList(),
            calls.Select(c => c.Purpose).Distinct().Order(StringComparer.Ordinal).ToList(),
            rows.Take(Shown).ToList());
    }

    private static AiCallLogRow Row(AiCallEntry c, IReadOnlyDictionary<string, AiPrice> prices) => new(
        c.Id, c.CreatedAt, c.Purpose, c.PromptVersion, c.Model, c.LatencyMs,
        c.InputTokens + c.CacheReadTokens + c.CacheWriteTokens, c.OutputTokens,
        prices.GetValueOrDefault(c.Model)?.Cost(c.InputTokens, c.OutputTokens, c.CacheReadTokens, c.CacheWriteTokens),
        AiCallResult.Of(c), c.Verdict, c.Error);

    private static AiCallTotals Totals(IReadOnlyList<AiCallLogRow> rows)
    {
        var priced = rows.Where(r => r.Cost is not null).ToList();
        return new AiCallTotals(
            rows.Count,
            rows.Count(r => r.Result == AiCallResult.Failed),
            rows.Count(r => r.Result == AiCallResult.Fallback),
            priced.Count == 0 ? null : priced.Sum(r => r.Cost),
            rows.Count - priced.Count);
    }
}

/// <summary>
/// The AI call log (T-157): every call to Claude and Sarvam with its time, tokens, estimated cost and result. Admin
/// only (D-131) and read only. The table holds no prompt text, transcript or name, and none is joined in.
/// </summary>
public static class AiCallLogEndpoints
{
    /// <summary>The last week, today included, when no days are given.</summary>
    private const int DefaultDays = 7;
    private const int MaxDays = 92;

    public static IServiceCollection AddAdminAiCallLog(this IServiceCollection services) =>
        services.AddScoped<IAiCallLogStore, AiCallLogStore>();

    /// <summary>Mapped by <see cref="AdminEndpoints.MapAdminEndpoints"/>.</summary>
    public static IEndpointRouteBuilder MapAiCallLogEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/ai-calls", ListAsync)
            .WithTags("Admin")
            .WithSummary("Every AI call over some days, with its estimated cost and result (T-157)")
            .WithDescription(
                "?from= and ?to= (YYYY-MM-DD in IST, both included, 92 days at most; the last 7 days without them), ?classId= " +
                "(calls about its children), ?purpose= (a prompt ID, stt or tts) and ?result= (ok, fallback, checkFailed or " +
                "failed). Totals overall, per day and per purpose count every match; calls holds the newest 200. Cost is " +
                "worked out from Ai:Prices and is null for a model without a price. Admin only (D-131).");
        return app;
    }

    private static async Task<Results<Ok<AiCallLogResponse>, ValidationProblem>> ListAsync(
        DateOnly? from, DateOnly? to, Guid? classId, string? purpose, string? result,
        HttpContext http, IAiCallLogStore store, IOptions<AiOptions> ai, TimeProvider clock, CancellationToken cancellationToken)
    {
        // Calls are logged in real time even on a chosen demo day (T-134).
        var last = to ?? SchoolClock.DateOf(SchoolClock.RealNow(clock));
        var first = from ?? last.AddDays(1 - DefaultDays);
        if (first > last || last.DayNumber - first.DayNumber >= MaxDays)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["from"] = [$"1 to {MaxDays} days, first day first."] });
        }

        if (result is not null && !AiCallResult.All.Contains(result))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["result"] = [$"One of {string.Join(", ", AiCallResult.All)}."] });
        }

        var calls = await store.ListAsync(
            SchoolClock.At(first, TimeOnly.MinValue), SchoolClock.At(last.AddDays(1), TimeOnly.MinValue), classId, cancellationToken);
        AdminEndpoints.NoStore(http);
        return TypedResults.Ok(AiCallLogBuilder.Build(first, last, calls, purpose, result, ai.Value.Prices));
    }
}
