using Microsoft.EntityFrameworkCore;
using SlateAi.Api.Data;

namespace SlateAi.Api.Features.Admin;

/// <summary>One logged call as stored (T-157). No children: the page names no one.</summary>
public sealed record AiCallEntry(
    Guid Id, DateTimeOffset CreatedAt, string Purpose, int? PromptVersion, string Model, int LatencyMs,
    int InputTokens, int OutputTokens, int CacheReadTokens, int CacheWriteTokens, string? Verdict, string? Error);

/// <summary>Reads the AI call log (T-157), behind an interface so endpoint tests can use a fake.</summary>
public interface IAiCallLogStore
{
    /// <summary>The calls from <paramref name="start"/> up to <paramref name="end"/>, newest first.</summary>
    /// <param name="classId">Only calls about a child now in this class; a call about no child belongs to no class.</param>
    Task<IReadOnlyList<AiCallEntry>> ListAsync(
        DateTimeOffset start, DateTimeOffset end, Guid? classId, CancellationToken cancellationToken);

    /// <summary>The newest call of each purpose (T-159).</summary>
    Task<IReadOnlyList<AiCallEntry>> LatestPerPurposeAsync(CancellationToken cancellationToken);
}

public sealed class AiCallLogStore(AppDbContext db) : IAiCallLogStore
{
    public async Task<IReadOnlyList<AiCallEntry>> ListAsync(
        DateTimeOffset start, DateTimeOffset end, Guid? classId, CancellationToken cancellationToken)
    {
        // Npgsql takes timestamptz as UTC only.
        var (first, last) = (start.ToUniversalTime(), end.ToUniversalTime());
        var calls = db.AiCalls.AsNoTracking().Where(c => c.CreatedAt >= first && c.CreatedAt < last);
        if (classId is { } id)
        {
            var children = await db.Children.Where(c => c.ClassId == id).Select(c => c.Id).ToArrayAsync(cancellationToken);
            calls = calls.Where(c => c.ChildIds != null && c.ChildIds.Any(child => children.Contains(child)));
        }

        return await calls
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new AiCallEntry(
                c.Id, c.CreatedAt, c.Purpose, c.PromptVersion, c.Model, c.LatencyMs,
                c.InputTokens, c.OutputTokens, c.CacheReadTokens, c.CacheWriteTokens, c.Verdict, c.Error))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AiCallEntry>> LatestPerPurposeAsync(CancellationToken cancellationToken) =>
        (await db.AiCalls.AsNoTracking()
            .GroupBy(c => c.Purpose)
            .Select(g => g.OrderByDescending(c => c.CreatedAt).First())
            .ToListAsync(cancellationToken))
        .Select(c => new AiCallEntry(
            c.Id, c.CreatedAt, c.Purpose, c.PromptVersion, c.Model, c.LatencyMs,
            c.InputTokens, c.OutputTokens, c.CacheReadTokens, c.CacheWriteTokens, c.Verdict, c.Error))
        .ToList();
}
