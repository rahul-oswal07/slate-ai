using SlateAi.Api.Ai;

namespace SlateAi.Api.Speech;

/// <summary>Speech-to-text with <see cref="BriefRetry"/> (T-196); <paramref name="inner"/> is the logged client.</summary>
public sealed class RetryingSpeechToText(ISpeechToText inner, BriefRetry retry) : ISpeechToText
{
    public async Task<Transcription> TranscribeAsync(
        Stream audio,
        string fileName,
        string contentType,
        string languageCode,
        IReadOnlyList<string> keyTerms,
        CancellationToken cancellationToken)
    {
        // Sending a recording reads and closes its stream, so each try gets its own.
        using var copy = new MemoryStream();
        await audio.CopyToAsync(copy, cancellationToken);
        var recording = copy.ToArray();
        return await retry.RunAsync(
            async () =>
            {
                using var stream = new MemoryStream(recording, writable: false);
                return await inner.TranscribeAsync(stream, fileName, contentType, languageCode, keyTerms, cancellationToken);
            },
            e => e is SpeechException { IsBrief: true },
            cancellationToken);
    }
}

/// <summary>Text-to-speech with <see cref="BriefRetry"/> (T-196); <paramref name="inner"/> is the logged client.</summary>
public sealed class RetryingTextToSpeech(ITextToSpeech inner, BriefRetry retry) : ITextToSpeech
{
    public Task<SpokenAudio> SynthesizeAsync(string text, string languageCode, CancellationToken cancellationToken) =>
        retry.RunAsync(
            () => inner.SynthesizeAsync(text, languageCode, cancellationToken),
            e => e is SpeechException { IsBrief: true },
            cancellationToken);
}
