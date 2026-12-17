using Microsoft.AspNetCore.Http.HttpResults;
using SlateAi.Api.Features.Children;

namespace SlateAi.Api.Features.Admin;

/// <param name="ClientRequestId">Also the new child's ID.</param>
/// <param name="HomeLanguage">"kn", "en", "te", "ta" or "hi".</param>
public sealed record AddChildRequest(
    Guid ClientRequestId, int RollNo, string? FirstName, string? HomeLanguage, string? Phone, string? Phone2);

/// <param name="ClassId">The child's class; another one than now moves the child.</param>
public sealed record EditChildRequest(Guid ClientRequestId, Guid ClassId, int RollNo, string? FirstName);

/// <param name="Csv">The file's text: roll number, name, home language, Number 1, Number 2.</param>
/// <param name="Save">False: only check it, for the preview.</param>
/// <param name="SkipProblems">Save the good rows and leave out those with a problem; otherwise one problem saves nothing.</param>
public sealed record ImportRosterRequest(Guid ClientRequestId, string? Csv, bool Save, bool SkipProblems);

/// <param name="Problems">By field or rule, as <see cref="RosterProblem"/> codes; empty when the child can be saved.</param>
public sealed record RosterRefused(IReadOnlyList<string> Problems);

/// <param name="Saved">How many children were added; 0 for a preview or when a problem stopped it.</param>
public sealed record ImportRosterResponse(int Saved, IReadOnlyList<RosterRow> Rows);

/// <summary>
/// The class list on the admin children page (T-152): add, edit, move and remove a child, and import a CSV. Admin only
/// (D-131). Nothing here calls AI, and no name or number is logged (guardrail 1).
/// </summary>
public static class AdminRosterEndpoints
{
    private static readonly HashSet<int> NoneTaken = [];

    public static IEndpointRouteBuilder MapAdminRosterEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/admin/classes/{classId:guid}/children", AddAsync)
            .WithTags("Admin")
            .WithSummary("Add a child to a class (T-152)")
            .WithDescription(
                "clientRequestId becomes the child's ID. The child starts without consent, so nothing is sent until it is " +
                "marked. 400 { problems } for bad values, 409 { problems: [rollTaken] }, 404 for an unknown class. Admin only (D-131).");

        app.MapPut("/api/admin/children/{childId:guid}", EditAsync)
            .WithTags("Admin")
            .WithSummary("Change a child's name, roll number or class (T-152)")
            .WithDescription(
                "Another classId moves the child at once; registers, lessons and messages from before stay with the old " +
                "class. Idempotent per clientRequestId. 400 or 409 { problems }, 404. Admin only (D-131).");

        app.MapDelete("/api/admin/classes/{classId:guid}/children/{childId:guid}", RemoveAsync)
            .WithTags("Admin")
            .WithSummary("Delete a child and everything about them (T-152, FR-15)")
            .WithDescription(
                "?clientRequestId=. The same delete as the teacher's: every row about the child goes, for good. 204, also " +
                "for a replay; 404 for a child who isn't in the class. Admin only (D-131).");

        app.MapPost("/api/admin/classes/{classId:guid}/children/import", ImportAsync)
            .WithTags("Admin")
            .WithSummary("Check or import a class list from a CSV (T-152)")
            .WithDescription(
                "Rows are roll number, name, home language (a code or its name), Number 1, Number 2; a header row is fine. " +
                "save false only returns the rows with their problems. With save, one problem saves nothing unless " +
                "skipProblems. Idempotent per clientRequestId; the same file again clashes on its roll numbers. 400 for an " +
                $"empty file or more than {RosterCsv.MaxRows} rows. Admin only (D-131).");
        return app;
    }

    private static async Task<Results<NoContent, NotFound, BadRequest<RosterRefused>, Conflict<RosterRefused>, ValidationProblem>> AddAsync(
        Guid classId, AddChildRequest request, HttpContext http, IAdminChildStore store, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return MissingRequestId();
        }

        var row = RosterCsv.Check(
            0, Text(request.RollNo), request.FirstName, request.HomeLanguage, request.Phone, request.Phone2, NoneTaken);
        if (row.Problems.Count > 0)
        {
            return TypedResults.BadRequest(new RosterRefused(row.Problems));
        }

        return Answer(
            await store.AddAsync(request.ClientRequestId, classId, [New(row, request.ClientRequestId)], clock.GetUtcNow(), cancellationToken),
            http);
    }

    private static async Task<Results<NoContent, NotFound, BadRequest<RosterRefused>, Conflict<RosterRefused>, ValidationProblem>> EditAsync(
        Guid childId, EditChildRequest request, HttpContext http, IAdminChildStore store, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return MissingRequestId();
        }

        // The language and numbers have their own controls on the page.
        var row = RosterCsv.Check(0, Text(request.RollNo), request.FirstName, "kn", null, null, NoneTaken);
        if (row.Problems.Count > 0)
        {
            return TypedResults.BadRequest(new RosterRefused(row.Problems));
        }

        return Answer(
            await store.EditAsync(
                request.ClientRequestId, childId, request.ClassId, row.RollNo!.Value, row.Name, clock.GetUtcNow(), cancellationToken),
            http);
    }

    private static async Task<Results<NoContent, NotFound, ValidationProblem>> RemoveAsync(
        Guid classId,
        Guid childId,
        Guid? clientRequestId,
        HttpContext http,
        IChildStore children,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        if (clientRequestId is not { } requestId || requestId == Guid.Empty)
        {
            return MissingRequestId();
        }

        var result = await children.DeleteAsync(classId, childId, requestId, cancellationToken);
        if (result == ChildDelete.NotFound)
        {
            return TypedResults.NotFound();
        }

        if (result == ChildDelete.Deleted)
        {
            // The ID only: no name in the logs.
            loggers.CreateLogger(typeof(AdminRosterEndpoints)).LogInformation("Child {ChildId} deleted by an admin (FR-15)", childId);
        }

        AdminEndpoints.NoStore(http);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<ImportRosterResponse>, NotFound, ValidationProblem>> ImportAsync(
        Guid classId, ImportRosterRequest request, HttpContext http, IAdminChildStore store, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return MissingRequestId();
        }

        if (await store.GetRollNosAsync(classId, cancellationToken) is not { } taken)
        {
            return TypedResults.NotFound();
        }

        var rows = RosterCsv.Parse(request.Csv ?? "", taken);
        if (rows.Count is 0 or > RosterCsv.MaxRows)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["csv"] = [rows.Count == 0 ? "The file has no rows." : $"At most {RosterCsv.MaxRows} rows."],
            });
        }

        var good = rows.Where(r => r.Problems.Count == 0).ToList();
        var saved = 0;
        if (request.Save && good.Count > 0 && (request.SkipProblems || good.Count == rows.Count))
        {
            var result = await store.AddAsync(
                request.ClientRequestId, classId, good.Select(r => New(r, Guid.NewGuid())).ToList(), clock.GetUtcNow(), cancellationToken);
            saved = result == RosterSave.Saved ? good.Count : 0;
        }

        AdminEndpoints.NoStore(http);
        return TypedResults.Ok(new ImportRosterResponse(saved, rows));
    }

    private static Results<NoContent, NotFound, BadRequest<RosterRefused>, Conflict<RosterRefused>, ValidationProblem> Answer(
        RosterSave result, HttpContext http)
    {
        AdminEndpoints.NoStore(http);
        return result switch
        {
            RosterSave.NotFound => TypedResults.NotFound(),
            RosterSave.RollTaken => TypedResults.Conflict(new RosterRefused([RosterProblem.RollTaken])),
            _ => TypedResults.NoContent(),
        };
    }

    private static NewChild New(RosterRow row, Guid id) =>
        new(id, row.RollNo!.Value, row.Name, row.Language!, row.Phone, row.Phone2);

    private static string Text(int number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static ValidationProblem MissingRequestId() =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["clientRequestId"] = ["Required."] });
}
