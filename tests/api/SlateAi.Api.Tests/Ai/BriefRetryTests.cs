using System.Net;
using System.Text.Json;
using Anthropic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SlateAi.Api.Ai;
using SlateAi.Api.Speech;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Ai;

/// <summary>T-196: a brief error is tried again, within a time limit, and nothing else is.</summary>
public sealed class BriefRetryTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly Prompt Prompt = new("a1-lesson-mapping", 1, "Mapping", "text");
    private static readonly JsonElement Schema = JsonDocument.Parse("""{ "type": "object" }""").RootElement;

    private readonly SkippingClock _clock = new();
    private readonly FakeAiCallStore _store = new();
    private readonly AiOptions _options = new() { Models = { ["Mapping"] = "claude-sonnet-5-5" } };

    [Fact]
    public async Task A_busy_claude_is_asked_again_and_every_try_is_logged()
    {
        var tries = 0;
        var client = Llm(() => ++tries < 3 ? throw Busy() : new LlmResponse("{}", "claude-sonnet-5-5", new LlmUsage(1, 1, 0), Guid.Empty));

        var response = await client.CompleteJsonAsync(new LlmRequest(Prompt, "x", Schema), Ct);

        Assert.Equal(3, _store.Calls.Count);
        Assert.Equal([true, true, false], _store.Calls.Select(c => c.Error is not null));
        Assert.Equal(_store.Calls[2].Id, response.AiCallId);
        Assert.Equal([1, 3], _clock.Waits.Select(w => w.TotalSeconds));
    }

    [Fact]
    public async Task A_claude_that_stays_down_fails_as_unavailable_after_the_last_try()
    {
        var client = Llm(() => throw Busy());

        var error = await Assert.ThrowsAsync<LlmException>(() => client.CompleteJsonAsync(new LlmRequest(Prompt, "x", Schema), Ct));

        Assert.Equal(LlmFailure.Unavailable, error.Failure);
        Assert.Equal(4, _store.Calls.Count);
        Assert.Equal([1, 3, 9], _clock.Waits.Select(w => w.TotalSeconds));
    }

    [Theory]
    [InlineData(LlmFailure.Refused)]
    [InlineData(LlmFailure.Truncated)]
    [InlineData(LlmFailure.NotConfigured)]
    [InlineData(LlmFailure.Unavailable)] // not brief: a wrong key, no credits
    public async Task Anything_else_is_asked_once(LlmFailure failure)
    {
        var client = Llm(() => throw new LlmException(failure, "no"));

        await Assert.ThrowsAsync<LlmException>(() => client.CompleteJsonAsync(new LlmRequest(Prompt, "x", Schema), Ct));

        Assert.Single(_store.Calls);
        Assert.Empty(_clock.Waits);
    }

    [Theory]
    [InlineData(50, 1)] // hung past the limit: no second try
    [InlineData(30, 2)] // 30 + 1 is inside 45; after the second, 61 is not
    [InlineData(44.5, 1)] // the wait counts too
    public async Task No_try_starts_after_the_time_limit(double secondsPerTry, int tries)
    {
        var client = Llm(() =>
        {
            _clock.Pass(TimeSpan.FromSeconds(secondsPerTry));
            throw Busy();
        });

        await Assert.ThrowsAsync<LlmException>(() => client.CompleteJsonAsync(new LlmRequest(Prompt, "x", Schema), Ct));

        Assert.Equal(tries, _store.Calls.Count);
    }

    [Fact]
    public async Task A_cancelled_request_is_not_tried_again()
    {
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var client = Llm(() =>
        {
            cancelled.Cancel();
            throw Busy();
        });

        await Assert.ThrowsAsync<LlmException>(
            () => client.CompleteJsonAsync(new LlmRequest(Prompt, "x", Schema), cancelled.Token));

        Assert.Single(_store.Calls);
    }

    [Fact]
    public async Task Each_try_of_a_voice_note_sends_the_whole_recording()
    {
        var sent = new List<byte[]>();
        var speech = new RetryingSpeechToText(new StubSpeech(audio =>
        {
            using var copy = new MemoryStream();
            audio.CopyTo(copy);
            sent.Add(copy.ToArray());
            audio.Dispose(); // as sending it does
            return sent.Count < 2
                ? throw new SpeechException(SpeechFailure.Unavailable, "busy", isBrief: true)
                : new Transcription("ಸಂಕಲನ", "kn-IN", null, Guid.NewGuid());
        }), Retry());

        var heard = await speech.TranscribeAsync(new MemoryStream([1, 2, 3]), "n.webm", "audio/webm", "kn-IN", [], Ct);

        Assert.Equal("ಸಂಕಲನ", heard.Text);
        Assert.Equal([[1, 2, 3], [1, 2, 3]], sent);
    }

    [Fact]
    public async Task The_voice_is_tried_again_when_busy_and_not_when_it_rejects_the_text()
    {
        var (busy, rejected) = (0, 0);
        var voice = new RetryingTextToSpeech(new StubVoice(() => ++busy < 2
            ? throw new SpeechException(SpeechFailure.Unavailable, "busy", isBrief: true)
            : FakeTextToSpeech.Silence(1)), Retry());
        var refusing = new RetryingTextToSpeech(new StubVoice(() =>
        {
            rejected++;
            throw new SpeechException(SpeechFailure.Rejected, "too long");
        }), Retry());

        await voice.SynthesizeAsync("ಕಳೆ", "kn-IN", Ct);
        await Assert.ThrowsAsync<SpeechException>(() => refusing.SynthesizeAsync("ಕಳೆ", "kn-IN", Ct));

        Assert.Equal((2, 1), (busy, rejected));
    }

    [Theory]
    [InlineData(429, true)]
    [InlineData(500, true)]
    [InlineData(503, true)]
    [InlineData(529, true)] // overloaded
    [InlineData(400, false)] // also "no credits"
    [InlineData(401, false)]
    [InlineData(404, false)]
    public async Task Claude_errors_that_are_brief(int status, bool brief)
    {
        var handler = new StubHttpHandler(() => StubHttpHandler.Json(
            """{"type":"error","error":{"type":"x","message":"boom"}}""", (HttpStatusCode)status));

        var error = await Assert.ThrowsAsync<LlmException>(() => Claude(handler).CompleteJsonAsync(new LlmRequest(Prompt, "x", Schema), Ct));

        Assert.Equal((LlmFailure.Unavailable, brief), (error.Failure, error.IsBrief));
        Assert.Single(handler.Requests); // the SDK doesn't retry on its own, unlogged
    }

    [Fact]
    public async Task A_dropped_connection_and_a_timeout_are_brief()
    {
        foreach (var failure in new Exception[] { new HttpRequestException("reset"), new TaskCanceledException("timed out") })
        {
            var handler = new StubHttpHandler(() => throw failure);

            Assert.True((await Assert.ThrowsAsync<LlmException>(
                () => Claude(handler).CompleteJsonAsync(new LlmRequest(Prompt, "x", Schema), Ct))).IsBrief);
        }
    }

    [Theory]
    [InlineData(429, true)]
    [InlineData(503, true)]
    [InlineData(400, false)]
    [InlineData(403, false)]
    public async Task Sarvam_errors_that_are_brief(int status, bool brief)
    {
        StubHttpHandler Handler() => new(() => StubHttpHandler.Json("{}", (HttpStatusCode)status));
        var sarvam = Options.Create(new SarvamOptions { ApiKey = "test" });

        var heard = await Assert.ThrowsAsync<SpeechException>(() => new SarvamSpeechToText(new HttpClient(Handler()), sarvam)
            .TranscribeAsync(new MemoryStream([1]), "n.webm", "audio/webm", "kn-IN", [], Ct));
        var spoken = await Assert.ThrowsAsync<SpeechException>(
            () => new SarvamTextToSpeech(new HttpClient(Handler()), sarvam).SynthesizeAsync("ಕಳೆ", "kn-IN", Ct));

        Assert.Equal((brief, brief), (heard.IsBrief, spoken.IsBrief));
    }

    [Fact]
    public async Task The_app_uses_it_for_every_provider_with_the_limits_from_appsettings()
    {
        await using var factory = FakeApi.Create();
        using var scope = factory.Services.CreateScope();

        Assert.IsType<RetryingLlmClient>(scope.ServiceProvider.GetRequiredService<ILlmClient>());
        Assert.IsType<RetryingSpeechToText>(scope.ServiceProvider.GetRequiredService<ISpeechToText>());
        Assert.IsType<RetryingTextToSpeech>(scope.ServiceProvider.GetRequiredService<ITextToSpeech>());
        Assert.Equal(0, scope.ServiceProvider.GetRequiredService<AnthropicClient>().MaxRetries);
        var retry = scope.ServiceProvider.GetRequiredService<IOptions<AiOptions>>().Value.Retry;
        Assert.Equal((4, 1, 45), (retry.Tries, retry.FirstWaitSeconds, retry.StopAfterSeconds));
    }

    private static LlmException Busy() => new(LlmFailure.Unavailable, "busy", isBrief: true);

    private BriefRetry Retry() => new(Options.Create(_options), _clock, NullLogger<BriefRetry>.Instance);

    private RetryingLlmClient Llm(Func<LlmResponse> respond) => new(
        new LoggedLlmClient(new LoggedLlmClientTests.StubLlm(_ => respond()), _store, Options.Create(_options), _clock), Retry());

    private ClaudeLlmClient Claude(StubHttpHandler handler) => new(
        new AnthropicClient { ApiKey = "test-key", HttpClient = new HttpClient(handler), MaxRetries = 0 },
        Options.Create(_options),
        Options.Create(new AnthropicOptions { ApiKey = "test-key" }));

    private sealed class StubSpeech(Func<Stream, Transcription> respond) : ISpeechToText
    {
        public Task<Transcription> TranscribeAsync(
            Stream audio, string fileName, string contentType, string languageCode, IReadOnlyList<string> keyTerms,
            CancellationToken cancellationToken) => Task.FromResult(respond(audio));
    }

    private sealed class StubVoice(Func<SpokenAudio> respond) : ITextToSpeech
    {
        public Task<SpokenAudio> SynthesizeAsync(string text, string languageCode, CancellationToken cancellationToken) =>
            Task.FromResult(respond());
    }

    /// <summary>Waits take no real time: each one is noted and moves the clock on.</summary>
    private sealed class SkippingClock : TimeProvider
    {
        private long _ticks;

        public List<TimeSpan> Waits { get; } = [];

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public void Pass(TimeSpan time) => _ticks += time.Ticks;

        public override long GetTimestamp() => _ticks;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Waits.Add(dueTime);
            Pass(dueTime);
            ThreadPool.QueueUserWorkItem(_ => callback(state));
            return new Done();
        }

        private sealed class Done : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
