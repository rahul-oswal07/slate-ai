using System.Diagnostics.CodeAnalysis;

namespace SlateAi.Api.Features.Auth;

/// <summary>What a teacher's PIN may be (D-40): the same at sign-in and when an admin resets it (T-149).</summary>
public static class PinRules
{
    public const string Message = "The PIN is 4 to 6 digits.";

    public static bool IsValid([NotNullWhen(true)] string? pin) =>
        pin is { Length: >= 4 and <= 6 } && pin.All(char.IsAsciiDigit);
}
