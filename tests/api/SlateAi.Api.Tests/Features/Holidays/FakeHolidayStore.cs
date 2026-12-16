using SlateAi.Api.Features.Holidays;

namespace SlateAi.Api.Tests.Features.Holidays;

/// <summary>In-memory <see cref="IHolidayStore"/> with the real one's rules: no overlaps, and a request ID applies once.</summary>
public sealed class FakeHolidayStore : IHolidayStore
{
    private readonly Lock _gate = new();
    private readonly HashSet<Guid> _applied = [];

    public List<AdminHoliday> Holidays { get; } = [];

    public Task<HolidayOn?> FindAsync(DateOnly date, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(Holidays.Where(h => h.From <= date && h.To >= date).Select(h => new HolidayOn(h.Name, h.To)).FirstOrDefault());
        }
    }

    public Task<IReadOnlyList<AdminHoliday>> GetAllAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<AdminHoliday>>([.. Holidays.OrderBy(h => h.From)]);
        }
    }

    public Task<bool> AddAsync(
        Guid id, string name, DateOnly from, DateOnly to, DateTimeOffset now, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_applied.Contains(id))
            {
                return Task.FromResult(true);
            }

            if (Holidays.Any(h => h.From <= to && h.To >= from))
            {
                return Task.FromResult(false);
            }

            _applied.Add(id);
            Holidays.Add(new AdminHoliday(id, name, from, to, 0));
            return Task.FromResult(true);
        }
    }

    public Task RemoveAsync(Guid id, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            Holidays.RemoveAll(h => h.Id == id);
            return Task.CompletedTask;
        }
    }
}
