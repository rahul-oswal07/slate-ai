using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Features.Admin;
using SlateAi.Api.Features.Children;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Admin;

/// <summary>The class list on the admin children page (T-152): add, edit, move, remove and import.</summary>
public sealed class AdminRosterEndpointTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly Guid ClassA = Guid.NewGuid();
    private static readonly Guid ClassB = Guid.NewGuid();

    private readonly FakeRosterStore _store = new();

    private static string Children(Guid classId) => $"/api/admin/classes/{classId}/children";

    [Fact]
    public async Task Adds_a_child_once()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();
        var request = new AddChildRequest(Guid.NewGuid(), 7, " Asha ", "te", "98450 12345", null);

        var first = await client.PostAsJsonAsync(Children(ClassA), request, Ct);
        var replay = await client.PostAsJsonAsync(Children(ClassA), request, Ct);

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, replay.StatusCode);
        var (classId, child) = Assert.Single(_store.Rows);
        Assert.Equal(ClassA, classId);
        Assert.Equal(new NewChild(request.ClientRequestId, 7, "Asha", "te", "+919845012345", null), child);
    }

    [Fact]
    public async Task A_bad_child_is_400_with_every_problem_a_taken_roll_number_409_and_an_unknown_class_404()
    {
        _store.Rows.Add((ClassA, new NewChild(Guid.NewGuid(), 4, "Ravi", "te", null, null)));
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var bad = await client.PostAsJsonAsync(Children(ClassA), new AddChildRequest(Guid.NewGuid(), 0, "", "fr", null, "12"), Ct);
        var taken = await client.PostAsJsonAsync(Children(ClassA), new AddChildRequest(Guid.NewGuid(), 4, "Asha", "kn", null, null), Ct);
        var nowhere = await client.PostAsJsonAsync(Children(Guid.NewGuid()), new AddChildRequest(Guid.NewGuid(), 4, "Asha", "kn", null, null), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal(["rollNo", "name", "language", "phone2"], (await bad.Content.ReadFromJsonAsync<RosterRefused>(Ct))!.Problems);
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Equal(["rollTaken"], (await taken.Content.ReadFromJsonAsync<RosterRefused>(Ct))!.Problems);
        Assert.Equal(HttpStatusCode.NotFound, nowhere.StatusCode);
        Assert.Single(_store.Rows);
    }

    [Fact]
    public async Task Edits_and_moves_a_child_unless_the_new_class_has_the_roll_number()
    {
        var ravi = Guid.NewGuid();
        _store.Rows.Add((ClassA, new NewChild(ravi, 4, "Ravi", "te", null, null)));
        _store.Rows.Add((ClassB, new NewChild(Guid.NewGuid(), 4, "Meena", "kn", null, null)));
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var clash = await client.PutAsJsonAsync($"/api/admin/children/{ravi}", new EditChildRequest(Guid.NewGuid(), ClassB, 4, "Ravi"), Ct);
        var moved = await client.PutAsJsonAsync($"/api/admin/children/{ravi}", new EditChildRequest(Guid.NewGuid(), ClassB, 5, "Ravi K"), Ct);

        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, moved.StatusCode);
        var (classId, child) = _store.Rows.Single(r => r.Child.Id == ravi);
        Assert.Equal((ClassB, 5, "Ravi K", "te"), (classId, child.RollNo, child.FirstName, child.HomeLanguage));
    }

    [Fact]
    public async Task Removing_uses_the_same_delete_as_the_teachers()
    {
        var ravi = Guid.NewGuid();
        _store.Rows.Add((ClassA, new NewChild(ravi, 4, "Ravi", "te", null, null)));
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var noId = await client.DeleteAsync($"{Children(ClassA)}/{ravi}", Ct);
        var otherClass = await client.DeleteAsync($"{Children(ClassB)}/{ravi}?clientRequestId={Guid.NewGuid()}", Ct);
        Assert.Single(_store.Rows);
        var removed = await client.DeleteAsync($"{Children(ClassA)}/{ravi}?clientRequestId={Guid.NewGuid()}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, noId.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherClass.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Empty(_store.Rows);
    }

    [Fact]
    public async Task An_import_previews_saves_nothing_with_a_bad_row_and_skips_it_when_asked()
    {
        const string csv = "Roll,Name,Language\n1,Ananya,kn\n2,,te\n3,Meena,ta";
        await using var factory = Create();
        using var client = factory.CreateAdminClient();
        async Task<ImportRosterResponse> Import(bool save, bool skip, Guid id) =>
            (await (await client.PostAsJsonAsync($"{Children(ClassA)}/import", new ImportRosterRequest(id, csv, save, skip), Ct))
                .Content.ReadFromJsonAsync<ImportRosterResponse>(Ct))!;

        var preview = await Import(save: false, skip: false, Guid.NewGuid());
        var refused = await Import(save: true, skip: false, Guid.NewGuid());
        Assert.Empty(_store.Rows);
        var saved = await Import(save: true, skip: true, Guid.NewGuid());
        var again = await Import(save: true, skip: true, Guid.NewGuid());

        Assert.Equal([0, 1, 0], preview.Rows.Select(r => r.Problems.Count));
        Assert.Equal(0, refused.Saved);
        Assert.Equal(2, saved.Saved);
        // The same file again: every row clashes, so nobody is added twice.
        Assert.Equal(0, again.Saved);
        Assert.Equal(["Ananya", "Meena"], _store.Rows.Select(r => r.Child.FirstName));
    }

    [Fact]
    public async Task An_empty_or_far_too_long_file_is_400()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();
        var tooLong = string.Join('\n', Enumerable.Range(1, RosterCsv.MaxRows + 1).Select(i => $"{i},Child,kn"));

        foreach (var csv in new[] { null, "", tooLong })
        {
            var response = await client.PostAsJsonAsync(
                $"{Children(ClassA)}/import", new ImportRosterRequest(Guid.NewGuid(), csv, true, true), Ct);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.Empty(_store.Rows);
    }

    private ApiFactory Create() => FakeApi.Create(services =>
    {
        services.AddSingleton<IAdminChildStore>(_store);
        services.AddSingleton<IChildStore>(_store);
    });

    private sealed class FakeRosterStore : IAdminChildStore, IChildStore
    {
        private readonly HashSet<Guid> _applied = [];

        public List<(Guid ClassId, NewChild Child)> Rows { get; } = [];

        public Task<IReadOnlySet<int>?> GetRollNosAsync(Guid classId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<int>?>(classId == ClassA || classId == ClassB
                ? Rows.Where(r => r.ClassId == classId).Select(r => r.Child.RollNo).ToHashSet()
                : null);

        public async Task<RosterSave> AddAsync(
            Guid clientRequestId, Guid classId, IReadOnlyList<NewChild> children, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (_applied.Contains(clientRequestId))
            {
                return RosterSave.Saved;
            }

            if (await GetRollNosAsync(classId, cancellationToken) is not { } taken)
            {
                return RosterSave.NotFound;
            }

            if (children.Any(c => taken.Contains(c.RollNo)))
            {
                return RosterSave.RollTaken;
            }

            _applied.Add(clientRequestId);
            Rows.AddRange(children.Select(c => (classId, c)));
            return RosterSave.Saved;
        }

        public Task<RosterSave> EditAsync(
            Guid clientRequestId, Guid childId, Guid classId, int rollNo, string firstName, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var index = Rows.FindIndex(r => r.Child.Id == childId);
            if (Rows.Any(r => r.ClassId == classId && r.Child.RollNo == rollNo && r.Child.Id != childId))
            {
                return Task.FromResult(RosterSave.RollTaken);
            }

            Rows[index] = (classId, Rows[index].Child with { RollNo = rollNo, FirstName = firstName });
            return Task.FromResult(RosterSave.Saved);
        }

        public Task<ChildDelete> DeleteAsync(Guid classId, Guid childId, Guid clientRequestId, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.RemoveAll(r => r.ClassId == classId && r.Child.Id == childId) > 0 ? ChildDelete.Deleted : ChildDelete.NotFound);

        public Task<IReadOnlyList<AdminChildClass>> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<AdminChildRow?> SetPhoneAsync(
            Guid clientRequestId, Guid childId, int slot, string? phone, DateTimeOffset now, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AdminChildRow?> SetLanguageAsync(
            Guid clientRequestId, Guid childId, string language, DateTimeOffset now, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AdminChildRow?> SetConsentAsync(
            Guid clientRequestId, Guid childId, string consent, Guid changedBy, DateTimeOffset now, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<SavedNumber>> GetSavedPhonesAsync(Guid childId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
