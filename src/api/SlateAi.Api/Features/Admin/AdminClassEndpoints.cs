using Microsoft.AspNetCore.Http.HttpResults;

namespace SlateAi.Api.Features.Admin;

/// <param name="Teachers">Every teacher who can be given a class.</param>
public sealed record AdminClasses(IReadOnlyList<AdminClass> Classes, IReadOnlyList<AdminTeacherChoice> Teachers);

/// <param name="ClientRequestId">Also the new class's ID, so a replay finds the class it made.</param>
/// <param name="TeacherIds">Everyone who can open the class, the main teacher included.</param>
/// <param name="MainTeacherId">The one families hear and see named.</param>
public sealed record NewClassRequest(
    Guid ClientRequestId, string? Name, int Grade, string? Medium, IReadOnlyList<Guid>? TeacherIds, Guid MainTeacherId);

/// <summary>As <see cref="NewClassRequest"/>; the grade stays.</summary>
public sealed record EditClassRequest(
    Guid ClientRequestId, string? Name, string? Medium, IReadOnlyList<Guid>? TeacherIds, Guid MainTeacherId);

/// <summary>
/// The admin classes page (T-150): every class with its teachers, new classes, renaming, and who can open each one.
/// Admin only, like the other admin pages (D-131).
/// </summary>
public static class AdminClassEndpoints
{
    public static IServiceCollection AddAdminClasses(this IServiceCollection services) =>
        services.AddScoped<IAdminClassStore, AdminClassStore>();

    /// <summary>Mapped by <see cref="AdminEndpoints.MapAdminEndpoints"/>.</summary>
    public static IEndpointRouteBuilder MapAdminClassEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/classes", ListAsync)
            .WithTags("Admin")
            .WithSummary("Every class with its teachers, and every teacher (T-150)")
            .WithDescription(
                "canDelete is true only while a class has no children and no register, lesson or catch-up. Admin only (D-131).");

        app.MapPost("/api/admin/classes", CreateAsync)
            .WithTags("Admin")
            .WithSummary("Create a class and choose its teachers (T-150)")
            .WithDescription(
                "clientRequestId becomes the class's ID, so a replay makes no second class. 400 with the field for a bad " +
                "value, 409 when another class of the same grade and medium has the name. Admin only (D-131).");

        app.MapPut("/api/admin/classes/{classId:guid}", EditAsync)
            .WithTags("Admin")
            .WithSummary("Rename a class, change its medium or its teachers (T-150)")
            .WithDescription(
                "teacherIds is the whole list: a teacher left out can't open the class from her next request. At least one, " +
                "and mainTeacherId is one of them. The grade stays. Idempotent per clientRequestId. 400, 404, or 409 when " +
                "the name is taken. Admin only (D-131).");

        app.MapDelete("/api/admin/classes/{classId:guid}", DeleteAsync)
            .WithTags("Admin")
            .WithSummary("Delete an empty class (T-150)")
            .WithDescription(
                "?clientRequestId=. 409 when the class has children or a register, lesson or catch-up. Admin only (D-131).");
        return app;
    }

    private static async Task<Ok<AdminClasses>> ListAsync(
        HttpContext http, IAdminClassStore store, CancellationToken cancellationToken)
    {
        AdminEndpoints.NoStore(http);
        return TypedResults.Ok(await ViewAsync(store, cancellationToken));
    }

    private static async Task<Results<Ok<AdminClasses>, NotFound, Conflict, ValidationProblem>> CreateAsync(
        NewClassRequest request, HttpContext http, IAdminClassStore store, CancellationToken cancellationToken)
    {
        var errors = ClassRules.Check(
            request.ClientRequestId, request.Name, request.Grade, request.Medium, request.TeacherIds, request.MainTeacherId);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var edit = Edit(request.Name, request.Medium, request.TeacherIds!, request.MainTeacherId);
        return await AnswerAsync(
            await store.CreateAsync(request.ClientRequestId, request.Grade, edit, cancellationToken), http, store, cancellationToken);
    }

    private static async Task<Results<Ok<AdminClasses>, NotFound, Conflict, ValidationProblem>> EditAsync(
        Guid classId,
        EditClassRequest request,
        HttpContext http,
        IAdminClassStore store,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var errors = ClassRules.Check(
            request.ClientRequestId, request.Name, null, request.Medium, request.TeacherIds, request.MainTeacherId);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var edit = Edit(request.Name, request.Medium, request.TeacherIds!, request.MainTeacherId);
        return await AnswerAsync(
            await store.EditAsync(classId, request.ClientRequestId, edit, clock.GetUtcNow(), cancellationToken),
            http, store, cancellationToken);
    }

    private static async Task<Results<Ok<AdminClasses>, NotFound, Conflict, ValidationProblem>> DeleteAsync(
        Guid classId,
        Guid? clientRequestId,
        HttpContext http,
        IAdminClassStore store,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (clientRequestId is not { } requestId || requestId == Guid.Empty)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["clientRequestId"] = ["Required."] });
        }

        return await AnswerAsync(
            await store.DeleteAsync(classId, requestId, clock.GetUtcNow(), cancellationToken), http, store, cancellationToken);
    }

    private static ClassEdit Edit(string? name, string? medium, IReadOnlyList<Guid> teacherIds, Guid mainTeacherId) =>
        new(ClassRules.Name(name), HomeLanguageRules.Normalise(medium).Language!, teacherIds, mainTeacherId);

    private static async Task<Results<Ok<AdminClasses>, NotFound, Conflict, ValidationProblem>> AnswerAsync(
        ClassSave result, HttpContext http, IAdminClassStore store, CancellationToken cancellationToken)
    {
        switch (result)
        {
            case ClassSave.NotFound:
                return TypedResults.NotFound();
            case ClassSave.NameTaken or ClassSave.InUse:
                return TypedResults.Conflict();
            case ClassSave.UnknownTeacher:
                return TypedResults.ValidationProblem(
                    new Dictionary<string, string[]> { ["teacherIds"] = ["One of these teachers no longer exists."] });
            default:
                AdminEndpoints.NoStore(http);
                return TypedResults.Ok(await ViewAsync(store, cancellationToken));
        }
    }

    private static async Task<AdminClasses> ViewAsync(IAdminClassStore store, CancellationToken cancellationToken) =>
        new(await store.ListAsync(cancellationToken), await store.ListTeachersAsync(cancellationToken));
}
