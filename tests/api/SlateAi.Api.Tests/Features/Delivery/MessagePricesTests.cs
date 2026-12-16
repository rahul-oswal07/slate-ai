using SlateAi.Api.Features.Delivery;

namespace SlateAi.Api.Tests.Features.Delivery;

/// <summary>T-202: what a message costs, from the dated price list.</summary>
public sealed class MessagePricesTests
{
    private static readonly DateOnly Day = new(2026, 12, 17);

    private static readonly List<MessagePrice> Prices =
    [
        Price("91", new(2026, 1, 1), 0.10m),
        Price("91", new(2026, 10, 1), 0.115m),
        Price("91", new(2027, 1, 1), 0.20m),
        Price("1", new(2026, 1, 1), 5m),
    ];

    [Theory]
    [InlineData("2025-12-31", null)]
    [InlineData("2026-09-30", "0.10")]
    [InlineData("2026-10-01", "0.115")]
    [InlineData("2026-12-31", "0.115")]
    [InlineData("2027-01-01", "0.20")]
    public void The_price_is_the_one_in_force_that_day(string day, string? expected) =>
        Assert.Equal(
            expected is null ? null : decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            MessagePrices.For(Prices, "utility", "+919812345678", DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void Country_and_category_decide_and_without_a_price_there_is_none()
    {
        Assert.Equal(5m, MessagePrices.For(Prices, "UTILITY", "15550001111", Day));
        Assert.Null(MessagePrices.For(Prices, "marketing", "+919812345678", Day));
        Assert.Null(MessagePrices.For(Prices, "utility", "+4512345678", Day));
        Assert.Null(MessagePrices.For([], "utility", "+919812345678", Day));
    }

    [Fact]
    public void A_total_counts_the_ones_without_a_price_apart()
    {
        Assert.Equal(new MessageCost(0.345m, 6, 2), MessagePrices.Total([(0.115m, 3), (0m, 1), (null, 2)]));
        Assert.Equal(new MessageCost(0, 0, 0), MessagePrices.Total([]));
    }

    private static MessagePrice Price(string country, DateOnly from, decimal utility) =>
        new() { CountryCode = country, From = from, Categories = new() { ["utility"] = utility } };
}
