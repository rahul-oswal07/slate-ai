using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SlateAi.Api.Features.Delivery;

namespace SlateAi.Api.Features.WhatsAppChat;

/// <summary>
/// One message a family sent us (T-106). <see cref="From"/> is their number as WhatsApp gives it (digits, no "+"): used to
/// check it against the saved numbers and to reply, never logged or stored.
/// </summary>
/// <param name="Id">WhatsApp's message ID (wamid): the key that makes a repeated event count once.</param>
/// <param name="ReplyId">The payload of a quick reply, or the ID of a reply button or list row we sent; null for text.</param>
/// <param name="Text">A typed message's text (a STOP reply), or null.</param>
/// <param name="Written">They wrote or recorded something themselves: text, a voice note, a photo. Not a tap or a reaction.</param>
public sealed record InboundMessage(
    string Id, string From, DateTimeOffset Timestamp, string? ReplyId, string? Text, bool Written = false);

/// <summary>Meta's webhook POST: the signature check, and the messages and delivery statuses in it. Pure.</summary>
public static class WebhookPayload
{
    public const string SignatureHeader = "X-Hub-Signature-256";

    /// <summary>
    /// <c>X-Hub-Signature-256</c> is "sha256=" and the hex HMAC-SHA256 of the raw body with the app secret. Compared in
    /// constant time; a missing header, secret or malformed value is invalid.
    /// </summary>
    public static bool SignatureValid(ReadOnlySpan<byte> body, string? header, string? appSecret)
    {
        const string prefix = "sha256=";
        if (string.IsNullOrEmpty(appSecret) || header is null || !header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        byte[] given;
        try
        {
            given = Convert.FromHexString(header.AsSpan(prefix.Length));
        }
        catch (FormatException)
        {
            return false;
        }

        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), body);
        return CryptographicOperations.FixedTimeEquals(expected, given);
    }

    /// <summary>The signature a body would have: for tests and local checks with a known secret.</summary>
    public static string Sign(ReadOnlySpan<byte> body, string appSecret) =>
        "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), body));

    /// <summary>
    /// The family messages in a <c>whatsapp_business_account</c> event: template quick replies ("button"), reply button
    /// and list taps ("interactive") and text. Anything for another phone number ID is skipped.
    /// </summary>
    /// <exception cref="JsonException">The body isn't JSON.</exception>
    public static IReadOnlyList<InboundMessage> Messages(string json, string? phoneNumberId)
    {
        using var document = JsonDocument.Parse(json);
        List<InboundMessage> messages = [];
        foreach (var message in Values(document, phoneNumberId).SelectMany(v => Array(v, "messages")))
        {
            if (String(message, "id") is not { Length: > 0 } id
                || String(message, "from") is not { Length: > 0 } from
                || Time(message) is not { } at)
            {
                continue;
            }

            var type = String(message, "type");
            var (replyId, text) = type switch
            {
                "button" => (Object(message, "button") is { } button ? String(button, "payload") : null, null),
                "interactive" => (Object(message, "interactive") is { } interactive
                    ? (Object(interactive, "button_reply") ?? Object(interactive, "list_reply")) is { } reply ? String(reply, "id") : null
                    : null, null),
                "text" => ((string?)null, Object(message, "text") is { } body ? String(body, "body") : null),
                _ => (null, null),
            };
            messages.Add(new InboundMessage(
                id, from, at, replyId, text,
                Written: type is "text" or "audio" or "image" or "video" or "document" or "sticker" or "location" or "contacts"));
        }

        return messages;
    }

    /// <summary>
    /// What became of messages we sent (T-200): "delivered" and "failed". "read" counts as delivered, since Meta may leave
    /// "delivered" out when the chat is open, and nothing says it was read (D-20); "sent" adds nothing to Meta's answer.
    /// </summary>
    /// <param name="price">Our price for a category, a number and a time (T-202). Only a delivered message is charged.</param>
    /// <exception cref="JsonException">The body isn't JSON.</exception>
    public static IReadOnlyList<DeliveryStatusEvent> Statuses(
        string json, string? phoneNumberId, Func<string, string, DateTimeOffset, decimal?> price)
    {
        using var document = JsonDocument.Parse(json);
        List<DeliveryStatusEvent> statuses = [];
        foreach (var status in Values(document, phoneNumberId).SelectMany(v => Array(v, "statuses")))
        {
            if (String(status, "id") is not { Length: > 0 } id || Time(status) is not { } at)
            {
                continue;
            }

            var what = String(status, "status");
            if (what is not ("delivered" or "read" or "failed"))
            {
                continue;
            }

            var delivery = Guid.TryParse(String(status, "biz_opaque_callback_data"), out var ours) ? ours : (Guid?)null;
            statuses.Add(what == "failed"
                ? new DeliveryStatusEvent(ProviderMessageIds.Hash(id), delivery, at, ErrorOf(status))
                : new DeliveryStatusEvent(ProviderMessageIds.Hash(id), delivery, at, null, PriceOf(status, at, price)));
        }

        return statuses;
    }

    /// <summary>
    /// Meta says whether it charges for the message and in which category, which it can change after approving a template.
    /// </summary>
    private static decimal? PriceOf(JsonElement status, DateTimeOffset at, Func<string, string, DateTimeOffset, decimal?> price) =>
        Object(status, "pricing") is not { } pricing ? null
        : pricing.TryGetProperty("billable", out var billable) && billable.ValueKind == JsonValueKind.False ? 0
        : String(pricing, "category") is { } category && String(status, "recipient_id") is { } to ? price(category, to, at)
        : null;

    /// <summary>Meta's code for the first error, as the send's own errors are written; never its text.</summary>
    private static string ErrorOf(JsonElement status) =>
        Array(status, "errors").FirstOrDefault() is { ValueKind: JsonValueKind.Object } error
        && error.TryGetProperty("code", out var code) && code.TryGetInt32(out var number)
            ? $"graph-{number}"
            : "graph-unknown";

    /// <summary>The <c>value</c> of each change that is for our phone number ID.</summary>
    private static IEnumerable<JsonElement> Values(JsonDocument document, string? phoneNumberId) =>
        Array(document.RootElement, "entry")
            .SelectMany(entry => Array(entry, "changes"))
            .Select(change => Object(change, "value"))
            .OfType<JsonElement>()
            .Where(value => string.IsNullOrEmpty(phoneNumberId)
                || (Object(value, "metadata") is { } metadata && String(metadata, "phone_number_id") == phoneNumberId));

    private static DateTimeOffset? Time(JsonElement element) =>
        long.TryParse(String(element, "timestamp"), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;

    private static IEnumerable<JsonElement> Array(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array
            ? array.EnumerateArray().ToList()
            : [];

    private static JsonElement? Object(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object
            ? value
            : null;

    private static string? String(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
