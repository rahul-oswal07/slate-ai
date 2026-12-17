using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using SlateAi.Api.Data.Seed;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.Auth;
using SlateAi.Api.Features.Delivery;
using SlateAi.Api.Features.EveningMessages;

namespace SlateAi.Api.Features.CatchUps;

/// <param name="Send">"Approve and send now" (T-117): sent to the families at once. False: the 6 pm job sends it.</param>
public sealed record ApprovePackageRequest(Guid ClientRequestId, int ScriptVersion, bool Send = false);

/// <param name="Ticked">Each catch-up she ticked, at the version she ticked.</param>
public sealed record ApproveTogetherRequest(Guid ClientRequestId, IReadOnlyList<TickedPackage>? Ticked);

/// <param name="Results">One per ticked catch-up, in the order asked: approved, changed, notReady or notFound.</param>
/// <param name="Packages">The latest of each one that is in her class.</param>
public sealed record ApproveTogetherResponse(IReadOnlyList<TickedResult> Results, IReadOnlyList<PackageView> Packages);

/// <param name="Hint">"simpler", "shorter", or null for "Try again".</param>
public sealed record RegeneratePackageRequest(Guid ClientRequestId, string? Hint);

/// <param name="ScriptVersion">The version she was reading; a newer one means 409 with the latest.</param>
public sealed record AnotherQuestionRequest(Guid ClientRequestId, int ScriptVersion);

public sealed record WithdrawPackageRequest(Guid ClientRequestId);

public sealed record SendPackageRequest(Guid ClientRequestId);

/// <param name="ScriptVersion">The version she was editing; a newer one means 409 with the latest.</param>
/// <param name="Text">The script (concept), the activity's instruction, or her note.</param>
/// <param name="ObjectOption">The activity's other-objects line; empty to leave it out.</param>
public sealed record EditPackageSectionRequest(Guid ClientRequestId, int ScriptVersion, string? Text = null, string? ObjectOption = null);

public sealed record SetPackageSectionRequest(Guid ClientRequestId, bool Removed);

/// <summary>
/// T3 Approve (FR-08, guardrail 3): one catch-up at a time, bound to the script version she ticked; Simpler /
/// Shorter / Try again; and the send step that refuses anything not approved. She can withdraw an approval until it is sent (T-167). Bulk approve is roadmap (D-70).
/// </summary>
public static class CatchUpApprovalEndpoints
{
    private static readonly string?[] Hints = [null, "simpler", "shorter"];

    public static IEndpointRouteBuilder MapCatchUpApprovalEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/packages/{id:guid}", GetAsync)
            .RequireAuthorization()
            .WithTags("Catch-ups")
            .WithSummary("One catch-up with its children, reasons, review and audio (T3 detail)");

        app.MapPost("/api/packages/{id:guid}/approve", ApproveAsync)
            .RequireAuthorization()
            .WithTags("Catch-ups")
            .WithSummary("Approve one catch-up at the version she checked (guardrail 3), and send it now or after 6 pm")
            .WithDescription(
                "Only a ready catch-up whose scriptVersion is current. 409 with the latest otherwise (needs review, " +
                "generating, a newer version after Simpler/Shorter, already approved or sent). Replaying the same " +
                "clientRequestId is a no-op. send: true (\"Approve and send now\", T-117) sends it at once, whatever the " +
                "time, and it comes back as sent; send: false leaves it approved for the 6 pm job.");

        app.MapPost("/api/classes/{classId:guid}/packages/approve", ApproveTogetherAsync)
            .RequireClassOwner()
            .WithTags("Catch-ups")
            .WithSummary("Approve together the catch-ups she checked (T-166, D-28)")
            .WithDescription(
                "Body { clientRequestId, ticked: [{ packageId, scriptVersion }] }. Each one is judged on its own by the rule " +
                "of a single approval: ready, and at the version she ticked (guardrail 3). Always 200 with one result per " +
                "ticked catch-up: approved, changed (a newer version, or withdrawn: she checks it again), notReady or " +
                "notFound; those refused stay as they were. Approved ones go with the 6 pm send. Replaying the same " +
                "clientRequestId approves nothing and says how each one stands. 400 for an empty list, over 100, or the " +
                "same catch-up twice.");

        app.MapPost("/api/packages/{id:guid}/withdraw", WithdrawAsync)
            .RequireAuthorization()
            .WithTags("Catch-ups")
            .WithSummary("Withdraw her approval of a catch-up that hasn't gone yet (T-167, D-37)")
            .WithDescription(
                "Body { clientRequestId }. The catch-up is ready again at the same scriptVersion and isn't sent until she " +
                "approves it again. 409 with the latest when it isn't approved, above all once it was sent. Replaying the " +
                "same clientRequestId is a no-op.");

        app.MapPost("/api/packages/{id:guid}/regenerate", RegenerateAsync)
            .RequireAuthorization()
            .WithTags("Catch-ups")
            .WithSummary("Write a new version: Simpler, Shorter, or Try again (hint null)")
            .WithDescription(
                "From ready, needs review or failed; 409 once approved, sent or while generating. 202: the package goes " +
                "to generating and comes back with scriptVersion + 1, so any earlier tick no longer counts. Same numbers.");

        app.MapPut("/api/packages/{id:guid}/sections/{kind}", EditSectionAsync)
            .RequireAuthorization()
            .WithTags("Catch-ups")
            .WithSummary("Save her words for the concept (the script), the activity or her note (T-103)")
            .WithDescription(
                "The same sections as today's message. Her words go through code checks, never an AI: not empty, the length " +
                "limits, no name, braces or signs, the family's script (her note may be in any language), every sum right, " +
                "only numbers the catch-up already uses, and the script keeps the activity's numbers. 400 with problem, " +
                "detail and the allowed numbers when a check fails; nothing is saved. Otherwise a new scriptVersion and her " +
                "approval cleared, so she ticks again (guardrail 3): 202 and generating for the script, which is voiced " +
                "again (her words, no AI) and comes back ready or needs review; 200 and ready for the activity or the note. " +
                "409 with the latest for an older version, while generating, once sent or failed. Replaying the same " +
                "clientRequestId is a no-op.");

        app.MapPatch("/api/packages/{id:guid}/sections/{kind}", SetSectionAsync)
            .RequireAuthorization()
            .WithTags("Catch-ups")
            .WithSummary("Remove or put back the video or her note (T-103)")
            .WithDescription(
                "A removed section is not sent. A new scriptVersion with her approval cleared. The concept, the activity " +
                "and the picture question stay: the family's page needs them (400). 409 while generating, once sent, or " +
                "when there is no such section. Replaying the same clientRequestId is a no-op.");

        app.MapPost("/api/packages/{id:guid}/another-question", AnotherQuestionAsync)
            .RequireAuthorization()
            .WithTags("Catch-ups")
            .WithSummary("Choose another picture question for a catch-up (T-168)")
            .WithDescription(
                "Code makes another question of the same kind for the same lesson and works out its answer; never an AI. A " +
                "new scriptVersion with her approval cleared, so she ticks again (guardrail 3). 400 with problem no-other " +
                "when there is none to offer. 409 with the latest for an older version, while generating, once sent or " +
                "failed. Replaying the same clientRequestId is a no-op.");

        app.MapPost("/api/packages/{id:guid}/send", SendAsync)
            .RequireAuthorization()
            .WithTags("Catch-ups")
            .WithSummary("Send an approved catch-up to the families (the 6 pm job does this by itself)")
            .WithDescription(
                "409 unless the catch-up is approved at its current version (guardrail 3), and before 18:00 IST unless " +
                "Demo:Enabled. Families with consent Yes who haven't stopped get a link; others stay on the buddy card.");
        return app;
    }

    private static async Task<Results<Ok<PackageView>, NotFound>> GetAsync(
        Guid id, HttpContext http, ICatchUpStore store, TimeProvider clock, CancellationToken cancellationToken) =>
        await OwnedAsync(id, http, store, cancellationToken) is { } view
            ? TypedResults.Ok(StaleGenerating.Shown(view, clock.GetUtcNow())) // a cut-off one shows as failed (T-136)
            : TypedResults.NotFound();

    private static async Task<Results<Ok<PackageView>, Conflict<PackageView>, NotFound, ValidationProblem>> ApproveAsync(
        Guid id,
        ApprovePackageRequest request,
        HttpContext http,
        ICatchUpStore store,
        CatchUpSender sender,
        SendNow sendNow,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return Required();
        }

        if (await OwnedAsync(id, http, store, cancellationToken) is null)
        {
            return TypedResults.NotFound();
        }

        var result = await store.ApproveAsync(
            id, request.ClientRequestId, request.ScriptVersion, http.User.GetTeacherId()!.Value, cancellationToken);
        if (result == PackageChange.Applied && request.Send)
        {
            // Her choice skips the 6 pm wait; the send keeps its own check that this exact version is approved (guardrail 3).
            await sendNow.RunAsync(ct => sender.SendAsync(id, ct), cancellationToken);
        }

        var latest = (await store.GetViewAsync(id, cancellationToken))!;
        return result == PackageChange.Conflict ? TypedResults.Conflict(latest) : TypedResults.Ok(latest);
    }

    private static async Task<Results<Ok<ApproveTogetherResponse>, ValidationProblem>> ApproveTogetherAsync(
        Guid classId,
        ApproveTogetherRequest request,
        HttpContext http,
        ICatchUpStore store,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return Required();
        }

        var ticked = request.Ticked ?? [];
        if (ticked.Count is 0 or > ApproveTogether.Max || ticked.DistinctBy(t => t.PackageId).Count() != ticked.Count)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["ticked"] = [$"1 to {ApproveTogether.Max} catch-ups, each once."],
            });
        }

        var results = await store.ApproveTogetherAsync(
            classId, request.ClientRequestId, ticked, http.User.GetTeacherId()!.Value, cancellationToken);
        var packages = new List<PackageView>();
        foreach (var result in results.Where(r => r.Result != ApproveTogether.NotFound))
        {
            if (await store.GetViewAsync(result.PackageId, cancellationToken) is { } view)
            {
                packages.Add(StaleGenerating.Shown(view, clock.GetUtcNow()));
            }
        }

        return TypedResults.Ok(new ApproveTogetherResponse(results, packages));
    }

    private static async Task<Results<Ok<PackageView>, Conflict<PackageView>, NotFound, ValidationProblem>> WithdrawAsync(
        Guid id,
        WithdrawPackageRequest request,
        HttpContext http,
        ICatchUpStore store,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return Required();
        }

        if (await OwnedAsync(id, http, store, cancellationToken) is null)
        {
            return TypedResults.NotFound();
        }

        var result = await store.WithdrawAsync(id, request.ClientRequestId, cancellationToken);
        var latest = (await store.GetViewAsync(id, cancellationToken))!;
        return result == PackageChange.Conflict ? TypedResults.Conflict(latest) : TypedResults.Ok(latest);
    }

    private static async Task<Results<Accepted<PackageView>, Conflict<PackageView>, NotFound, ValidationProblem>> RegenerateAsync(
        Guid id,
        RegeneratePackageRequest request,
        HttpContext http,
        ICatchUpStore store,
        CatchUpQueue queue,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return Required();
        }

        if (!Hints.Contains(request.Hint))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["hint"] = ["Use \"simpler\", \"shorter\" or null."] });
        }

        if (await OwnedAsync(id, http, store, cancellationToken) is null)
        {
            return TypedResults.NotFound();
        }

        var result = await store.StartRegenerateAsync(id, request.ClientRequestId, request.Hint, cancellationToken);
        if (result == PackageChange.Applied)
        {
            queue.TryEnqueue(id);
        }

        var latest = (await store.GetViewAsync(id, cancellationToken))!;
        return result == PackageChange.Conflict ? TypedResults.Conflict(latest) : TypedResults.Accepted((string?)null, latest);
    }

    private static async Task<Results<Ok<PackageView>, Accepted<PackageView>, Conflict<PackageView>, NotFound, ValidationProblem>> EditSectionAsync(
        Guid id,
        string kind,
        EditPackageSectionRequest request,
        HttpContext http,
        ICatchUpStore store,
        CatchUpEditor editor,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return Required();
        }

        if (!CatchUpSectionKind.Editable.Contains(kind))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["kind"] = ["Use concept, activity or note."] });
        }

        if (await OwnedAsync(id, http, store, cancellationToken) is not { } view)
        {
            return TypedResults.NotFound();
        }

        var (change, problem) = await editor.EditAsync(
            view, request.ClientRequestId, request.ScriptVersion, new PackageEdit(kind, request.Text, request.ObjectOption), cancellationToken);
        if (problem is not null)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["problem"] = [problem.Problem],
                ["detail"] = [problem.Detail ?? ""],
                ["allowed"] = [.. problem.Allowed],
            });
        }

        var latest = (await store.GetViewAsync(id, cancellationToken))!;
        return change switch
        {
            PackageChange.Conflict => TypedResults.Conflict(latest),
            _ when latest.Status == PackageStatus.Generating => TypedResults.Accepted((string?)null, latest),
            _ => TypedResults.Ok(latest),
        };
    }

    private static async Task<Results<Ok<PackageView>, Conflict<PackageView>, NotFound, ValidationProblem>> SetSectionAsync(
        Guid id,
        string kind,
        SetPackageSectionRequest request,
        HttpContext http,
        ICatchUpStore store,
        CatchUpEditor editor,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return Required();
        }

        if (!CatchUpSectionKind.All.Contains(kind))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["kind"] = [$"Use one of: {string.Join(", ", CatchUpSectionKind.All)}."],
            });
        }

        if (!CatchUpSectionKind.Removable.Contains(kind))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["kind"] = ["The family's page needs this section (listen, activity, answer), so it stays. Edit it instead."],
            });
        }

        if (await OwnedAsync(id, http, store, cancellationToken) is null)
        {
            return TypedResults.NotFound();
        }

        var change = await editor.SetRemovedAsync(id, request.ClientRequestId, kind, request.Removed, cancellationToken);
        var latest = (await store.GetViewAsync(id, cancellationToken))!;
        return change == PackageChange.Conflict ? TypedResults.Conflict(latest) : TypedResults.Ok(latest);
    }

    private static async Task<Results<Ok<PackageView>, Conflict<PackageView>, NotFound, ValidationProblem>> AnotherQuestionAsync(
        Guid id,
        AnotherQuestionRequest request,
        HttpContext http,
        ICatchUpStore store,
        CatchUpEditor editor,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return Required();
        }

        if (await OwnedAsync(id, http, store, cancellationToken) is not { } view)
        {
            return TypedResults.NotFound();
        }

        var (change, found) = await editor.AnotherQuestionAsync(view, request.ClientRequestId, request.ScriptVersion, cancellationToken);
        if (!found && CatchUpRevision.CanChange(view.Status))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["problem"] = ["no-other"] });
        }

        var latest = (await store.GetViewAsync(id, cancellationToken))!;
        return change == PackageChange.Conflict ? TypedResults.Conflict(latest) : TypedResults.Ok(latest);
    }

    private static async Task<Results<Ok<PackageView>, Conflict<PackageView>, NotFound, ValidationProblem>> SendAsync(
        Guid id,
        SendPackageRequest request,
        HttpContext http,
        ICatchUpStore store,
        CatchUpSender sender,
        IOptions<EveningOptions> evening,
        IOptions<DemoOptions> demo,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return Required();
        }

        if (await OwnedAsync(id, http, store, cancellationToken) is not { } view)
        {
            return TypedResults.NotFound();
        }

        var early = clock.GetUtcNow() < SchoolClock.At(SchoolClock.Today(clock), evening.Value.SendAt);
        if (early && !demo.Value.Enabled)
        {
            return TypedResults.Conflict(view);
        }

        var result = await sender.SendAsync(id, cancellationToken);
        var latest = (await store.GetViewAsync(id, cancellationToken))!;
        return result == PackageChange.Conflict ? TypedResults.Conflict(latest) : TypedResults.Ok(latest);
    }

    /// <summary>The package if it belongs to one of the signed-in teacher's classes; 404 otherwise.</summary>
    private static async Task<PackageView?> OwnedAsync(Guid id, HttpContext http, ICatchUpStore store, CancellationToken cancellationToken) =>
        await store.GetViewAsync(id, cancellationToken) is { } view && http.User.IsInClass(view.ClassId) ? view : null;

    private static ValidationProblem Required() =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["clientRequestId"] = ["Required."] });
}
