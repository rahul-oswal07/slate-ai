using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Jobs;

namespace SlateAi.Api.Tests.Features.Jobs;

/// <summary>In-memory <see cref="ISendAlertStore"/> with the real one's rule: one alert per day and kind.</summary>
public sealed class FakeSendAlertStore : ISendAlertStore
{
    private readonly Lock _gate = new();

    /// <summary>What every day's deliveries came to.</summary>
    public DaySends Day { get; set; } = new(0, 0, 0, 0, null);

    public List<SendAlert> Alerts { get; } = [];

    public Task<DaySends> GetDayAsync(DateOnly date, CancellationToken cancellationToken) => Task.FromResult(Day);

    public Task<IReadOnlyList<SendAlert>> GetSinceAsync(DateOnly date, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<SendAlert>>(
                [.. Alerts.Where(a => a.Date >= date).OrderByDescending(a => a.RaisedAt)]);
        }
    }

    public Task<bool> TryRaiseAsync(DateOnly date, RaisedAlert alert, DateTimeOffset now, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (Alerts.Any(a => a.Date == date && a.Kind == alert.Kind))
            {
                return Task.FromResult(false);
            }

            Alerts.Add(new SendAlert
            {
                Date = date, Kind = alert.Kind, RaisedAt = now, Missed = alert.Missed, Total = alert.Total, Error = alert.Error,
            });
            return Task.FromResult(true);
        }
    }

    public Task<bool> TryClaimEmailAsync(DateOnly date, string kind, int tries, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var alert = Alerts.Single(a => a.Date == date && a.Kind == kind);
            if (alert.EmailedAt is not null || alert.EmailTries != tries)
            {
                return Task.FromResult(false);
            }

            alert.EmailTries++;
            return Task.FromResult(true);
        }
    }

    public Task MarkEmailedAsync(DateOnly date, string kind, DateTimeOffset now, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            Alerts.Single(a => a.Date == date && a.Kind == kind).EmailedAt = now;
            return Task.CompletedTask;
        }
    }
}

/// <summary>Keeps the emails instead of sending them.</summary>
public sealed class FakeAlertSender : IAlertSender
{
    public List<(string Subject, string Body)> Emails { get; } = [];
    public bool Works { get; set; } = true;

    public Task<bool> SendAsync(string subject, string body, CancellationToken cancellationToken)
    {
        Emails.Add((subject, body));
        return Task.FromResult(Works);
    }
}
