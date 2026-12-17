using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SlateAi.Api.Ai;
using SlateAi.Api.Features.Admin;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Admin;

/// <summary>The AI call log (T-157): costs and totals worked out in code, and nothing but the log shown.</summary>
public sealed class AiCallLogTests
{
    private const string Url = "/api/admin/ai-calls";
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly DateOnly Monday = new(2026, 12, 14);
    private static readonly DateTimeOffset At = new(2026, 12, 14, 10, 0, 0, TimeSpan.FromHours(5.5));

    private static readonly Dictionary<string, AiPrice> Prices = new()
    {
        ["big"] = new AiPrice { Input = 4, Output = 20, CacheRead = 0.20m, CacheWrite = 5 },
        ["small"] = new AiPrice
        {
            Input = 1, Output = 2, CacheRead = 0.5m, CacheWrite = 3,
            LongPrompt = new LongPromptPrice { OverTokens = 1000, Input = 10, Output = 20, CacheRead = 5, CacheWrite = 30 },
        },
    };

    private static AiCallEntry Call(
        string purpose = "a3-script", string model = "big", string? verdict = "valid", string? error = null, DateTimeOffset? at = null,
        int input = 0, int output = 0, int cacheRead = 0, int cacheWrite = 0) =>
        new(Guid.NewGuid(), at ?? At, purpose, 4, model, 1200, input, output, cacheRead, cacheWrite, verdict, error);

    private static AiCallLogResponse Build(IReadOnlyList<AiCallEntry> calls, string? purpose = null, string? result = null) =>
        AiCallLogBuilder.Build(Monday, Monday.AddDays(1), calls, purpose, result, Prices);

    [Fact]
    public void Each_kind_of_token_has_its_own_price()
    {
        // 1,000 × $4 + 500 × $20 + 2,000 × $0.20 + 400 × $5, per million.
        Assert.Equal(0.0164m, Prices["big"].Cost(1000, 500, 2000, 400));
        Assert.Equal(0m, Prices["big"].Cost(0, 0, 0, 0));
    }

    [Fact]
    public void A_long_prompt_is_charged_at_the_long_price_and_cached_input_counts_towards_it()
    {
        Assert.Equal((400 * 1 + 100 * 2 + 500 * 0.5m + 100 * 3) / 1_000_000m, Prices["small"].Cost(400, 100, 500, 100));
        Assert.Equal((401 * 10 + 100 * 20 + 500 * 5 + 100 * 30) / 1_000_000m, Prices["small"].Cost(401, 100, 500, 100));
    }

    [Theory]
    [InlineData("valid", null, "ok")]
    [InlineData("pass", null, "ok")]
    [InlineData(null, null, "ok")]
    [InlineData("fallback:name", null, "fallback")]
    [InlineData("fail:numbers", null, "checkFailed")]
    [InlineData("error:voice", null, "failed")]
    [InlineData(null, "Unavailable: HttpRequestException", "failed")]
    public void A_call_ended_one_way(string? verdict, string? error, string result) =>
        Assert.Equal(result, AiCallResult.Of(Call(verdict: verdict, error: error)));

    [Fact]
    public void Totals_per_day_and_per_purpose()
    {
        // 00:30 IST on Tuesday is still Monday in UTC: days are school days.
        var tuesday = new DateTimeOffset(2026, 12, 15, 0, 30, 0, TimeSpan.FromHours(5.5)).ToUniversalTime();
        var log = Build(
        [
            Call("a4-check", verdict: "fail:numbers", at: tuesday, input: 250_000),
            Call(input: 1_000_000, cacheRead: 5),
            Call(verdict: "fallback:name", output: 50_000),
            Call(error: "Unavailable: x", verdict: null),
            Call("tts", model: "bulbul:v3/ishita", verdict: null),
        ]);

        Assert.Equal(new AiCallTotals(5, 1, 1, 6.000001m, 1), log.Totals);
        Assert.Equal(
            [new(Monday.AddDays(1), new(1, 0, 0, 1m, 0)), new(Monday, new(4, 1, 1, 5.000001m, 1))], log.Days);
        Assert.Equal(
            [new("a3-script", new(3, 1, 1, 5.000001m, 0)), new("a4-check", new(1, 0, 0, 1m, 0)), new("tts", new(1, 0, 0, null, 1))],
            log.ByPurpose);
        Assert.Equal(1_000_005, log.Calls[1].InputTokens);
        Assert.Null(log.Calls[4].Cost);
    }

    [Fact]
    public void Filters_by_purpose_and_result_but_still_offers_every_purpose()
    {
        AiCallEntry[] calls = [Call(), Call(verdict: "fallback:name"), Call("stt", verdict: "fallback:no-speech")];

        var log = Build(calls, "a3-script", "fallback");

        Assert.Equal(calls[1].Id, Assert.Single(log.Calls).Id);
        Assert.Equal(1, log.Totals.Calls);
        Assert.Equal(["a3-script", "stt"], log.Purposes);
    }

    [Fact]
    public void Lists_the_newest_calls_and_counts_them_all()
    {
        var log = Build([.. Enumerable.Range(0, 250).Select(_ => Call())]);

        Assert.Equal((200, 250), (log.Calls.Count, log.Totals.Calls));
    }

    [Fact]
    public async Task Shows_the_last_week_by_default_and_passes_the_class_on()
    {
        var store = new FakeLogStore { Calls = [Call(model: "claude-sonnet-5-5", input: 1_000_000)] };
        await using var factory = FakeApi.Create(services => services.AddSingleton<IAiCallLogStore>(store));
        using var client = factory.CreateAdminClient();
        var classId = Guid.NewGuid();

        var response = await client.GetAsync($"{Url}?classId={classId}", Ct);

        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var log = (await response.Content.ReadFromJsonAsync<AiCallLogResponse>(Ct))!;
        Assert.Equal(6, log.To.DayNumber - log.From.DayNumber);
        Assert.Equal(classId, store.ClassId);
        Assert.Equal(7, (store.End - store.Start).TotalDays);
        Assert.Equal(2m, Assert.Single(log.Calls).Cost); // the price in appsettings.json
    }

    [Theory]
    [InlineData("?from=2026-12-15&to=2026-12-14")]
    [InlineData("?from=2026-09-01&to=2026-12-14")]
    [InlineData("?result=great")]
    public async Task Refuses_days_the_wrong_way_round_too_many_days_and_an_unknown_result(string query)
    {
        await using var factory = FakeApi.Create(services => services.AddSingleton<IAiCallLogStore>(new FakeLogStore()));
        using var client = factory.CreateAdminClient();

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(Url + query, Ct)).StatusCode);
    }

    [Fact]
    public async Task Every_configured_model_has_a_price()
    {
        await using var factory = FakeApi.Create();

        var ai = factory.Services.GetRequiredService<IOptions<AiOptions>>().Value;

        Assert.All(ai.Models.Values, model => Assert.True(ai.Prices.ContainsKey(model), $"Ai:Prices has no {model}."));
        Assert.All(ai.Prices.Values, p => Assert.True(p.Input > 0 && p.Output > 0 && p.CacheRead > 0 && p.CacheWrite > 0));
    }

    internal sealed class FakeLogStore : IAiCallLogStore
    {
        public IReadOnlyList<AiCallEntry> Calls { get; init; } = [];

        public DateTimeOffset Start { get; private set; }

        public DateTimeOffset End { get; private set; }

        public Guid? ClassId { get; private set; }

        public Task<IReadOnlyList<AiCallEntry>> ListAsync(
            DateTimeOffset start, DateTimeOffset end, Guid? classId, CancellationToken cancellationToken)
        {
            (Start, End, ClassId) = (start, end, classId);
            return Task.FromResult(Calls);
        }

        public Task<IReadOnlyList<AiCallEntry>> LatestPerPurposeAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AiCallEntry>>(
                Calls.GroupBy(c => c.Purpose).Select(g => g.MaxBy(c => c.CreatedAt)!).ToList());
    }
}
