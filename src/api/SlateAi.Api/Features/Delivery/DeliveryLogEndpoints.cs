using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using SlateAi.Api.Features.Admin;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.Auth;

namespace SlateAi.Api.Features.Delivery;

/// <param name="Kind">"evening", "todays" (the evening message with today's message), "catchUp" or "weeklyStar".</param>
/// <param name="Slot">The family's number 1 or 2.</param>
/// <param name="Phone">That number masked ("98•••••644"), or null when none is saved. Never the whole number.</param>
/// <param name="Status">"pending", "sent", "skipped" or "failed".</param>
/// <param name="Channel">"demo" or "whatsapp": what settled it; null while waiting for its first try.</param>
/// <param name="Error">Why it was skipped or failed, as a short code ("no-recipient", "graph-131026").</param>
/// <param name="DeliveredAt">When it reached the phone, as Meta told us (T-200); null when it hasn't, or Meta hasn't said.</param>
public sealed record DeliveryLogRow(
    Guid Id, Guid ClassId, string Kind, Guid ChildId, int RollNo, string FirstName, int Slot, string? Phone, string Status,
    string? Channel, string? Error, int Attempts, DateTimeOffset QueuedAt, DateTimeOffset? LastTriedAt, DateTimeOffset? SentAt,
    DateTimeOffset? DeliveredAt);

/// <param name="Date">The school day (IST) the messages were queued on.</param>
/// <param name="Cost">What the WhatsApp messages cost (T-202): an estimate from our price list, without tax.</param>
public sealed record DeliveryLogResponse(DateOnly Date, IReadOnlyList<DeliveryLogRow> Deliveries, DeliveryLogCost Cost);

/// <param name="Currency">ISO code of the amounts ("INR").</param>
/// <param name="Day">Of the messages queued on the day asked for.</param>
/// <param name="Month">Of its whole calendar month.</param>
public sealed record DeliveryLogCost(string Currency, MessageCost Day, MessageCost Month);

public sealed record RetryDeliveryRequest(Guid ClientRequestId);

/// <summary>
/// The delivery log (T-154): every message queued for a family's number on a day, what became of it and why, and Retry
/// for a failed one. Admin only (D-131). It reads the outbox and can only send again what is already in it, so nothing
/// here can write or change a message to a family (guardrail 3).
/// </summary>
public static class DeliveryLogEndpoints
{
    /// <summary>Mapped by <see cref="DeliveryEndpoints.MapDeliveryEndpoints"/>.</summary>
    public static IEndpointRouteBuilder MapDeliveryLogEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/deliveries", ListAsync)
            .WithTags("Admin")
            .WithSummary("Every message queued for families on one day, with what became of it (T-154)")
            .WithDescription(
                "?date=YYYY-MM-DD (the school day in IST, today without it) and ?classId= (all classes without it). One row " +
                "per message and family number. Numbers are masked. cost has the day's and the month's WhatsApp total from " +
                "WhatsApp:Prices (T-202); a message without a price is counted apart. Admin only (D-131).");

        app.MapPost("/api/admin/deliveries/{deliveryId:guid}/retry", RetryAsync)
            .WithTags("Admin")
            .WithSummary("Try a failed delivery again, now (T-154)")
            .WithDescription(
                "Body { clientRequestId }. Puts the same message back in the outbox and runs the dispatcher, which checks " +
                "consent, the family's stop and the link's expiry again. 409 unless it failed, 404 for an unknown delivery. " +
                "A replayed clientRequestId sends nothing. Read the list again for the result. Admin only (D-131).");
        app.MapWhatsAppSetupEndpoint();
        app.MapTemplateStatusEndpoint();
        return app;
    }

    private static async Task<Ok<DeliveryLogResponse>> ListAsync(
        DateOnly? date, Guid? classId, HttpContext http, IDeliveryLogStore store, IOptions<WhatsAppOptions> whatsApp, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var day = date ?? SchoolClock.Today(clock);
        var entries = await store.GetDayAsync(day, classId, cancellationToken);
        var cost = new DeliveryLogCost(
            whatsApp.Value.Currency,
            MessagePrices.Total(entries
                .Where(e => e is { Status: DeliveryStatus.Sent, Channel: DeliveryChannels.WhatsApp })
                .Select(e => (e.Price, 1))),
            MessagePrices.Total(await store.GetMonthPricesAsync(day, classId, cancellationToken)));
        AdminEndpoints.NoStore(http);
        return TypedResults.Ok(new DeliveryLogResponse(day, entries
            .Select(e => new DeliveryLogRow(
                e.Id, e.ClassId, e.Kind, e.ChildId, e.RollNo, e.FirstName, e.Slot, PhoneMask.Middle(e.Phone), e.Status,
                e.Channel, e.Error, e.Attempts, e.QueuedAt, e.LastTriedAt, e.SentAt, e.DeliveredAt))
            .ToList(), cost));
    }

    private static async Task<Results<NoContent, NotFound, Conflict, ValidationProblem>> RetryAsync(
        Guid deliveryId,
        RetryDeliveryRequest request,
        HttpContext http,
        IDeliveryLogStore store,
        DeliveryDispatcher dispatcher,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (request.ClientRequestId == Guid.Empty)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["clientRequestId"] = ["Required."] });
        }

        AdminEndpoints.NoStore(http);
        switch (await store.RetryAsync(request.ClientRequestId, deliveryId, clock.GetUtcNow(), cancellationToken))
        {
            case DeliveryRetry.NotFound:
                return TypedResults.NotFound();
            case DeliveryRetry.NotFailed:
                return TypedResults.Conflict();
            case DeliveryRetry.Queued:
                // Now rather than on the next minute's tick.
                await dispatcher.RunOnceAsync(cancellationToken);
                break;
        }

        return TypedResults.NoContent();
    }
}
