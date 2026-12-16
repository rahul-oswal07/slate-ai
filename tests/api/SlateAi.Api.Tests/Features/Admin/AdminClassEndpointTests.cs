using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SlateAi.Api.Features.Admin;
using SlateAi.Api.Tests.Infrastructure;

namespace SlateAi.Api.Tests.Features.Admin;

/// <summary>The admin classes page (T-150): classes, their teachers, and deleting only an empty one.</summary>
public sealed class AdminClassEndpointTests
{
    private const string Url = "/api/admin/classes";
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly Guid Shobha = Guid.NewGuid();
    private static readonly Guid Monika = Guid.NewGuid();
    private static readonly Guid ClassA = Guid.NewGuid();

    private readonly FakeAdminClassStore _store = new();

    [Fact]
    public async Task Lists_classes_and_teachers_and_is_never_cached()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var response = await client.GetAsync(Url, Ct);
        var data = (await response.Content.ReadFromJsonAsync<AdminClasses>(Ct))!;

        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("3A", Assert.Single(data.Classes).Name);
        Assert.Equal(["Monika", "Shobha"], data.Teachers.Select(t => t.Name));
    }

    [Fact]
    public async Task A_new_class_is_saved_once_with_its_name_trimmed()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();
        var request = new NewClassRequest(Guid.NewGuid(), "  3B ", 3, "KN", [Monika, Shobha], Monika);

        var first = await client.PostAsJsonAsync(Url, request, Ct);
        var replay = await client.PostAsJsonAsync(Url, request, Ct);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var classes = (await replay.Content.ReadFromJsonAsync<AdminClasses>(Ct))!.Classes;
        var made = Assert.Single(classes, c => c.Id == request.ClientRequestId);
        Assert.Equal(("3B", 3, "kn", 2), (made.Name, made.Grade, made.Medium, made.Teachers.Count));
        Assert.Equal("Monika", Assert.Single(made.Teachers, t => t.Main).Name);
    }

    [Fact]
    public async Task A_bad_value_is_400_and_an_unknown_teacher_too()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();
        var stranger = Guid.NewGuid();

        var noTeacher = await client.PostAsJsonAsync(Url, new NewClassRequest(Guid.NewGuid(), "3B", 3, "kn", [], Monika), Ct);
        var unknown = await client.PostAsJsonAsync(Url, new NewClassRequest(Guid.NewGuid(), "3B", 3, "kn", [stranger], stranger), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, noTeacher.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Single(_store.Classes);
    }

    [Fact]
    public async Task A_name_another_class_of_the_grade_and_medium_has_is_409()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var same = await client.PostAsJsonAsync(Url, new NewClassRequest(Guid.NewGuid(), "3a", 3, "kn", [Monika], Monika), Ct);
        var otherMedium = await client.PostAsJsonAsync(Url, new NewClassRequest(Guid.NewGuid(), "3A", 3, "te", [Monika], Monika), Ct);

        Assert.Equal(HttpStatusCode.Conflict, same.StatusCode);
        Assert.Equal(HttpStatusCode.OK, otherMedium.StatusCode);
    }

    [Fact]
    public async Task An_edit_changes_the_name_medium_and_teachers_and_keeps_the_grade()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var response = await client.PutAsJsonAsync($"{Url}/{ClassA}", new EditClassRequest(Guid.NewGuid(), "3C", "te", [Monika], Monika), Ct);
        var unknown = await client.PutAsJsonAsync($"{Url}/{Guid.NewGuid()}", new EditClassRequest(Guid.NewGuid(), "3D", "te", [Monika], Monika), Ct);

        var cls = Assert.Single((await response.Content.ReadFromJsonAsync<AdminClasses>(Ct))!.Classes);
        Assert.Equal(("3C", 3, "te"), (cls.Name, cls.Grade, cls.Medium));
        Assert.Equal(["Monika"], cls.Teachers.Select(t => t.Name));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task Only_an_empty_class_can_be_deleted()
    {
        await using var factory = Create();
        using var client = factory.CreateAdminClient();

        var noId = await client.DeleteAsync($"{Url}/{ClassA}", Ct);
        var inUse = await client.DeleteAsync($"{Url}/{ClassA}?clientRequestId={Guid.NewGuid()}", Ct);
        _store.Classes[0] = _store.Classes[0] with { Children = 0, CanDelete = true };
        var empty = await client.DeleteAsync($"{Url}/{ClassA}?clientRequestId={Guid.NewGuid()}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, noId.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, inUse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        Assert.Empty(_store.Classes);
    }

    private ApiFactory Create() => FakeApi.Create(services => services.AddSingleton<IAdminClassStore>(_store));

    private sealed class FakeAdminClassStore : IAdminClassStore
    {
        private static readonly List<AdminTeacherChoice> Teachers = [new(Monika, "Monika"), new(Shobha, "Shobha")];

        public List<AdminClass> Classes { get; } =
            [new AdminClass(ClassA, "3A", 3, "kn", null, 36, false, [new AdminClassTeacher(Shobha, "Shobha", true)])];

        public Task<IReadOnlyList<AdminClass>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AdminClass>>([.. Classes]);

        public Task<IReadOnlyList<AdminTeacherChoice>> ListTeachersAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AdminTeacherChoice>>(Teachers);

        public Task<ClassSave> CreateAsync(Guid id, int grade, ClassEdit edit, CancellationToken cancellationToken)
        {
            if (Classes.Any(c => c.Id == id))
            {
                return Task.FromResult(ClassSave.Saved);
            }

            if (Refused(id, grade, edit) is { } refused)
            {
                return Task.FromResult(refused);
            }

            Classes.Add(new AdminClass(id, edit.Name, grade, edit.Medium, null, 0, true, Named(edit)));
            return Task.FromResult(ClassSave.Saved);
        }

        public Task<ClassSave> EditAsync(
            Guid id, Guid clientRequestId, ClassEdit edit, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var index = Classes.FindIndex(c => c.Id == id);
            if (index < 0)
            {
                return Task.FromResult(ClassSave.NotFound);
            }

            if (Refused(id, Classes[index].Grade, edit) is { } refused)
            {
                return Task.FromResult(refused);
            }

            Classes[index] = Classes[index] with { Name = edit.Name, Medium = edit.Medium, Teachers = Named(edit) };
            return Task.FromResult(ClassSave.Saved);
        }

        public Task<ClassSave> DeleteAsync(Guid id, Guid clientRequestId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var index = Classes.FindIndex(c => c.Id == id);
            if (index < 0 || !Classes[index].CanDelete)
            {
                return Task.FromResult(index < 0 ? ClassSave.NotFound : ClassSave.InUse);
            }

            Classes.RemoveAt(index);
            return Task.FromResult(ClassSave.Saved);
        }

        private ClassSave? Refused(Guid id, int grade, ClassEdit edit) =>
            Classes.Any(c => c.Id != id && c.Grade == grade && c.Medium == edit.Medium
                && c.Name.Equals(edit.Name, StringComparison.OrdinalIgnoreCase)) ? ClassSave.NameTaken
            : edit.TeacherIds.Except(Teachers.Select(t => t.Id)).Any() ? ClassSave.UnknownTeacher
            : null;

        private static List<AdminClassTeacher> Named(ClassEdit edit) =>
            [.. Teachers.Where(t => edit.TeacherIds.Contains(t.Id)).Select(t => new AdminClassTeacher(t.Id, t.Name, t.Id == edit.MainTeacherId))];
    }
}
