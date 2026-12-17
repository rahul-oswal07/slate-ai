using SlateAi.Api.Features.Helpful;

namespace SlateAi.Api.Tests.Features.Helpful;

/// <summary>In-memory <see cref="IHelpfulStore"/>.</summary>
public sealed class FakeHelpfulStore : IHelpfulStore
{
    public List<HelpfulRow> Rows { get; } = [];

    public Task<IReadOnlyList<HelpfulRow>> RowsAsync(
        Guid? classId, DateOnly first, DateOnly last, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<HelpfulRow>>(
            [.. Rows.Where(r => (classId is null || r.ClassId == classId) && r.Date >= first && r.Date <= last)]);
}
