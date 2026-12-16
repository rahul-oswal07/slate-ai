using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Features.Delivery;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Delivery;

/// <summary>The admin delivery log (T-154): what was queued on a day, masked numbers, and Retry of a failed one only.</summary>
public sealed class DeliveryLogEndpointTests
{
    private const string Url = "/api/admin/deliveries";
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly FakeLogStore _log = new();
    private readonly FakeDeliveryStore _outbox = new();

    [Fact]
    public async Task Lists_the_days_deliveries_with_the_number_masked()
    {
        var failed = Entry(DeliveryStatus.Failed, "graph-131026");
        _log.Entries.Add(failed);
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var response = await client.GetAsync($"{Url}?date=2026-12-15&classId={failed.ClassId}", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.DoesNotContain("9876543644", await response.Content.ReadAsStringAsync(Ct));
        var log = (await response.Content.ReadFromJsonAsync<DeliveryLogResponse>(Ct))!;
        Assert.Equal((new DateOnly(2026, 12, 15), (Guid?)failed.ClassId), _log.Asked);
        Assert.Equal(new DateOnly(2026, 12, 15), log.Date);
        var row = Assert.Single(log.Deliveries);
        Assert.Equal(("98•••••644", "failed", "graph-131026", "Ravi", 3), (row.Phone, row.Status, row.Error, row.FirstName, row.Attempts));
    }

    [Fact]
    public async Task Says_when_Meta_delivered_it_T200()
    {
        var at = new DateTimeOffset(2026, 12, 15, 12, 32, 0, TimeSpan.Zero);
        _log.Entries.Add(Entry(DeliveryStatus.Sent, null) with { DeliveredAt = at });
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var log = (await client.GetFromJsonAsync<DeliveryLogResponse>($"{Url}?date=2026-12-15", Ct))!;

        Assert.Equal(at, Assert.Single(log.Deliveries).DeliveredAt);
    }

    [Fact]
    public async Task Adds_up_the_days_and_the_months_cost_T202()
    {
        _log.Entries.AddRange([
            Entry(DeliveryStatus.Sent, null) with { Price = 0.115m },
            Entry(DeliveryStatus.Sent, null) with { Price = 0.115m },
            Entry(DeliveryStatus.Sent, null) with { Price = 0m }, // Meta said it wasn't billable
            Entry(DeliveryStatus.Sent, null), // sent before prices were kept
            Entry(DeliveryStatus.Failed, "graph-131026") with { Price = 0.115m }, // not delivered: not charged
            Entry(DeliveryStatus.Skipped, "demo") with { Channel = "demo" },
        ]);
        _log.Month.AddRange([(0.115m, 200), (0.8631m, 1), (null, 3)]);
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var cost = (await client.GetFromJsonAsync<DeliveryLogResponse>($"{Url}?date=2026-12-15", Ct))!.Cost;

        Assert.Equal(new DeliveryLogCost("INR", new MessageCost(0.230m, 4, 1), new MessageCost(23.8631m, 204, 3)), cost);
    }

    [Fact]
    public async Task Without_a_date_it_is_today()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var log = (await client.GetFromJsonAsync<DeliveryLogResponse>(Url, Ct))!;

        Assert.Equal(log.Date, _log.Asked.Date);
        Assert.Null(_log.Asked.ClassId);
    }

    [Fact]
    public async Task Retry_queues_a_failed_one_and_sends_at_once_and_a_replay_sends_nothing()
    {
        var failed = Entry(DeliveryStatus.Failed, "http-502");
        _log.Entries.Add(failed);
        await using var factory = Create();
        using var client = factory.CreateAdminClient();
        var request = new RetryDeliveryRequest(Guid.NewGuid());
        var before = _outbox.Runs;

        var first = await client.PostAsJsonAsync($"{Url}/{failed.Id}/retry", request, Ct);
        var ran = _outbox.Runs - before;
        var replay = await client.PostAsJsonAsync($"{Url}/{failed.Id}/retry", request, Ct);

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(1, ran);
        Assert.Equal(HttpStatusCode.NoContent, replay.StatusCode);
        Assert.Equal(1, _outbox.Runs - before);
    }

    [Theory]
    [InlineData(DeliveryStatus.Sent)]
    [InlineData(DeliveryStatus.Skipped)]
    [InlineData(DeliveryStatus.Pending)]
    public async Task Only_a_failed_one_can_be_retried(string status)
    {
        var entry = Entry(status, null);
        _log.Entries.Add(entry);
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var response = await client.PostAsJsonAsync($"{Url}/{entry.Id}/retry", new RetryDeliveryRequest(Guid.NewGuid()), Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(0, _outbox.Runs);
    }

    [Fact]
    public async Task An_unknown_delivery_is_404_and_no_request_id_400()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        Assert.Equal(HttpStatusCode.NotFound,
            (await client.PostAsJsonAsync($"{Url}/{Guid.NewGuid()}/retry", new RetryDeliveryRequest(Guid.NewGuid()), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"{Url}/{Guid.NewGuid()}/retry", new RetryDeliveryRequest(Guid.Empty), Ct)).StatusCode);
    }

    private static DeliveryLogEntry Entry(string status, string? error) => new(
        Guid.NewGuid(), Guid.NewGuid(), DeliveryLogKind.Todays, Guid.NewGuid(), 4, "Ravi", 1, "+919876543644", status,
        "whatsapp", error, 3, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null);

    private ApiFactory Create() => FakeApi.Create(services =>
    {
        services.AddSingleton<IDeliveryLogStore>(_log);
        services.AddSingleton<IDeliveryStore>(_outbox);
    });

    internal sealed class FakeLogStore : IDeliveryLogStore
    {
        private readonly HashSet<Guid> _applied = [];

        public List<DeliveryLogEntry> Entries { get; } = [];

        public (DateOnly Date, Guid? ClassId) Asked { get; private set; }

        public Task<IReadOnlyList<DeliveryLogEntry>> GetDayAsync(DateOnly date, Guid? classId, CancellationToken cancellationToken)
        {
            Asked = (date, classId);
            return Task.FromResult<IReadOnlyList<DeliveryLogEntry>>(Entries);
        }

        public List<(decimal? Price, int Count)> Month { get; } = [];

        public Task<IReadOnlyList<(decimal? Price, int Count)>> GetMonthPricesAsync(
            DateOnly date, Guid? classId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<(decimal? Price, int Count)>>(Month);

        public DateTimeOffset? LastWebhookAt { get; init; }

        public Task<DateTimeOffset?> GetLastWebhookAtAsync(CancellationToken cancellationToken) => Task.FromResult(LastWebhookAt);

        public Task<DeliveryRetry> RetryAsync(Guid clientRequestId, Guid id, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (_applied.Contains(clientRequestId))
            {
                return Task.FromResult(DeliveryRetry.Replay);
            }

            var index = Entries.FindIndex(e => e.Id == id);
            if (index < 0)
            {
                return Task.FromResult(DeliveryRetry.NotFound);
            }

            if (Entries[index].Status != DeliveryStatus.Failed)
            {
                return Task.FromResult(DeliveryRetry.NotFailed);
            }

            _applied.Add(clientRequestId);
            Entries[index] = Entries[index] with { Status = DeliveryStatus.Pending };
            return Task.FromResult(DeliveryRetry.Queued);
        }
    }
}
