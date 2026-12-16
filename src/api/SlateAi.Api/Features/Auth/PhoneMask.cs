namespace SlateAi.Api.Features.Auth;

/// <summary>
/// What of a phone number may leave the server for her own Profile screen (T-109): the last 4 digits, never the
/// whole number.
/// </summary>
public static class PhoneMask
{
    /// <summary>The last 4 digits, or null when there are fewer than 4 (nothing worth showing).</summary>
    public static string? Last4(string? phone)
    {
        if (phone is null)
        {
            return null;
        }

        var digits = string.Concat(phone.Where(char.IsAsciiDigit));
        return digits.Length < 4 ? null : digits[^4..];
    }

    /// <summary>
    /// "98•••••644" for the delivery log (T-154): the first 2 and last 3 digits, without India's +91. Null when there is
    /// no number, or one too short to hide anything.
    /// </summary>
    public static string? Middle(string? phone)
    {
        var digits = string.Concat((phone ?? "").Where(char.IsAsciiDigit));
        if (phone is not null && phone.StartsWith("+91", StringComparison.Ordinal) && digits.Length == 12)
        {
            digits = digits[2..];
        }

        return digits.Length < 8 ? null : $"{digits[..2]}{new string('•', digits.Length - 5)}{digits[^3..]}";
    }
}
