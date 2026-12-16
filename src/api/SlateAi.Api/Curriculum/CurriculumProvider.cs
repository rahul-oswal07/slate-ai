using System.Collections.Concurrent;

namespace SlateAi.Api.Curriculum;

/// <summary>
/// The curriculum a class follows (T-145, D-125). Everything that reads lessons, chapters or prerequisites for a class goes
/// through this, never a single app-wide graph, because classes can follow different books.
/// </summary>
public interface ICurriculumProvider
{
    /// <summary>The class's published curriculum, or the built-in one when it has none (or there is no such class).</summary>
    Task<CurriculumGraph> ForClassAsync(Guid classId, CancellationToken cancellationToken);

    /// <summary>
    /// The ID of that curriculum, which keys its lesson descriptions and links (T-147): <see cref="BuiltInCurriculum.Id"/>
    /// for the built-in one.
    /// </summary>
    Task<Guid> IdForClassAsync(Guid classId, CancellationToken cancellationToken);

    /// <summary>
    /// The published curriculum with this ID, or the built-in one for <see cref="BuiltInCurriculum.Id"/>; null when there
    /// is none or it is a draft (T-160).
    /// </summary>
    Task<CurriculumGraph?> FindAsync(Guid curriculumId, CancellationToken cancellationToken);
}

/// <summary>
/// The curriculum from <c>data/curriculum/*.json</c>, checked at startup (T-05). Classes without a stored curriculum use
/// it, and the lesson-content file describes it.
/// </summary>
public sealed record BuiltInCurriculum(CurriculumGraph Graph)
{
    /// <summary>The built-in curriculum has no <c>Curricula</c> row; this keys its lesson descriptions and links (T-147).</summary>
    public static readonly Guid Id = Guid.Empty;
}

/// <summary>Graphs of stored curricula by ID. Safe to keep for the app's life: a published curriculum never changes.</summary>
public sealed class CurriculumCache
{
    private readonly ConcurrentDictionary<Guid, CurriculumGraph> _graphs = new();

    public bool TryGet(Guid curriculumId, out CurriculumGraph graph) => _graphs.TryGetValue(curriculumId, out graph!);

    public void Add(Guid curriculumId, CurriculumGraph graph) => _graphs.TryAdd(curriculumId, graph);
}

public sealed class CurriculumProvider(ICurriculumStore store, BuiltInCurriculum builtIn, CurriculumCache cache)
    : ICurriculumProvider
{
    public async Task<Guid> IdForClassAsync(Guid classId, CancellationToken cancellationToken) =>
        await store.GetClassCurriculumIdAsync(classId, cancellationToken) ?? BuiltInCurriculum.Id;

    public async Task<CurriculumGraph> ForClassAsync(Guid classId, CancellationToken cancellationToken)
    {
        var curriculumId = await IdForClassAsync(classId, cancellationToken);

        // Publishing checks the whole curriculum and only a published one can be given to a class, so a failure here
        // means the database was changed by hand: fail loudly rather than teach from the wrong book.
        return await FindAsync(curriculumId, cancellationToken)
               ?? throw new InvalidOperationException($"Class {classId} follows curriculum {curriculumId}, which is not published.");
    }

    public async Task<CurriculumGraph?> FindAsync(Guid curriculumId, CancellationToken cancellationToken)
    {
        if (curriculumId == BuiltInCurriculum.Id)
        {
            return builtIn.Graph;
        }

        if (cache.TryGet(curriculumId, out var cached))
        {
            return cached;
        }

        if (await store.GetPublishedAsync(curriculumId, cancellationToken) is not { } file)
        {
            return null;
        }

        var graph = CurriculumLoader.Load([($"curriculum {curriculumId}", file)]);
        cache.Add(curriculumId, graph);
        return graph;
    }
}
