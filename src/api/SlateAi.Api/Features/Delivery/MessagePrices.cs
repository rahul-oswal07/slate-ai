namespace SlateAi.Api.Features.Delivery;

/// <summary>Meta's price for one message of each category to one country, from a date on (T-202).</summary>
public sealed class MessagePrice
{
    /// <summary>The country's calling code, without "+" ("91").</summary>
    public string CountryCode { get; set; } = "";

    /// <summary>The first day (IST) it applies. A new price is a new entry; the old one stays for the days before it.</summary>
    public DateOnly From { get; set; }

    /// <summary>The price by Meta's category, lower case ("utility", "marketing").</summary>
    public Dictionary<string, decimal> Categories { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>What messages cost (T-202), from <c>WhatsApp:Prices</c>. Pure.</summary>
public static class MessagePrices
{
    /// <summary>The price of one message to <paramref name="number"/> on a day, or null when none is set for it.</summary>
    /// <param name="number">With or without "+". Only its calling code is used.</param>
    public static decimal? For(IEnumerable<MessagePrice> prices, string category, string number, DateOnly day)
    {
        var digits = number.TrimStart('+');
        return prices
            .Where(p => p.CountryCode.Length > 0 && digits.StartsWith(p.CountryCode, StringComparison.Ordinal) && p.From <= day)
            // The longest code is the most exact one.
            .OrderByDescending(p => p.CountryCode.Length).ThenByDescending(p => p.From)
            .Select(p => p.Categories.TryGetValue(category.ToLowerInvariant(), out var price) ? price : (decimal?)null)
            .FirstOrDefault();
    }

    /// <summary>The total of messages counted by price; those without one are counted apart, never as free.</summary>
    public static MessageCost Total(IEnumerable<(decimal? Price, int Count)> messages)
    {
        var all = messages.ToList();
        return new MessageCost(
            all.Sum(m => (m.Price ?? 0) * m.Count), all.Sum(m => m.Count), all.Where(m => m.Price is null).Sum(m => m.Count));
    }
}

/// <param name="Amount">In <see cref="WhatsAppOptions.Currency"/>.</param>
/// <param name="Messages">How many WhatsApp accepted and hasn't said failed.</param>
/// <param name="Unpriced">How many of them have no price, so aren't in the amount.</param>
public sealed record MessageCost(decimal Amount, int Messages, int Unpriced);
