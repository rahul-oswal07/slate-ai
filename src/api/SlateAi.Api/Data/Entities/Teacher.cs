namespace SlateAi.Api.Data.Entities;

public sealed class Teacher
{
    public Guid Id { get; set; }
    public required string DisplayName { get; set; }
    public string? Phone { get; set; }
    public string? PinHash { get; set; }
    /// <summary><c>/api/audio/{id}</c> of the teacher's own greeting clip (AudioClip kind "greeting"), or null.</summary>
    public string? GreetingAudioUrl { get; set; }

    /// <summary>
    /// Set once by the greeting step (the voice-consent tick plus the recording), or by "Continue without a greeting"
    /// when the microphone is blocked (D-34). It is the first-run gate: null sends the teacher to the Welcome.
    /// </summary>
    public DateTimeOffset? ConsentAt { get; set; }

    /// <summary>Wrong PINs since the last success or lockout.</summary>
    public int FailedPinAttempts { get; set; }

    public DateTimeOffset? PinLockedUntil { get; set; }

    /// <summary>
    /// Raised when every open session of hers must end, e.g. her PIN was reset (T-149, D-132). Her session carries the
    /// version it was signed in with; another one is refused.
    /// </summary>
    public int SessionVersion { get; set; }

    /// <summary>
    /// When an admin switched her off (T-151), or null: she can't sign in, and what she approved and recorded stays.
    /// </summary>
    public DateTimeOffset? SwitchedOffAt { get; set; }

    /// <summary>When an admin last changed her name or phone (T-151); from then on the demo seed leaves her name alone.</summary>
    public DateTimeOffset? EditedAt { get; set; }
}
