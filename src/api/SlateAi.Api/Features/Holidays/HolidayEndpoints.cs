using Microsoft.AspNetCore.Http.HttpResults;
using SlateAi.Api.Features.Admin;
using SlateAi.Api.Features.Attendance;

namespace SlateAi.Api.Features.Holidays;

/// <param name="To">The last day; null for one day.</param>
public sealed record AddHolidayRequest(Guid ClientRequestId, string Name, DateOnly From, DateOnly? To);

/// <param name="Today">The school's day (IST).</param>
public sealed record AdminCalendar(DateOnly Today, IReadOnlyList<AdminHoliday> Holidays);

/// <summary>
/// The school calendar (T-163, D-134): holidays and breaks for every class on the server. Admin only (D-131). On one,
/// <see cref="AttendanceDayLoader"/> asks for no register, and a day without a register is not a school day anywhere.
/// </summary>
public static class HolidayEndpoints
{
    public const int MaxName = 60;

    /// <summary>Longer than any school break; a longer one is a mistyped year.</summary>
    public const int MaxDays = 120;

    public static IServiceCollection AddHolidays(this IServiceCollection services) =>
        services.AddScoped<IHolidayStore, HolidayStore>();

    /// <summary>Mapped by <see cref="AdminEndpoints.MapAdminEndpoints"/>.</summary>
    public static IEndpointRouteBuilder MapHolidayEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/holidays", GetAsync)
            .WithTags("Admin")
            .WithSummary("The school calendar: every holiday and break (T-163)")
            .WithDescription(
                "By date. classesWithRegister: classes that already have a register on one of its days; it stays and the day " +
                "counts for them (D-134). Admin only (D-131).");

        app.MapPost("/api/admin/holidays", AddAsync)
            .WithTags("Admin")
            .WithSummary("Add a holiday or a break (T-163)")
            .WithDescription(
                "Body { clientRequestId, name, from, to? }. 409 when another holiday has one of its days. Deletes nothing. " +
                "Replaying the same clientRequestId is a no-op. Returns the calendar. Admin only (D-131).");

        app.MapDelete("/api/admin/holidays/{id:guid}", RemoveAsync)
            .WithTags("Admin")
            .WithSummary("Remove a holiday (T-163)")
            .WithDescription(
                "Its days are ordinary days again. Removing one that is gone is a no-op. Returns the calendar. Admin only (D-131).");
        return app;
    }

    /// <summary>The problems with a holiday, by field; empty when it can be saved. Pure.</summary>
    public static Dictionary<string, string[]> Validate(AddHolidayRequest request)
    {
        var problems = new Dictionary<string, string[]>();
        if (request.ClientRequestId == Guid.Empty)
        {
            problems["clientRequestId"] = ["Required."];
        }

        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > MaxName)
        {
            problems["name"] = [$"1 to {MaxName} characters."];
        }

        if (request.From == default)
        {
            problems["from"] = ["Required."];
        }
        else if (request.To is { } to && (to < request.From || to.DayNumber - request.From.DayNumber >= MaxDays))
        {
            problems["to"] = [$"On or after the first day, {MaxDays} days at most."];
        }

        return problems;
    }

    private static async Task<Ok<AdminCalendar>> GetAsync(
        HttpContext http, IHolidayStore store, TimeProvider clock, CancellationToken cancellationToken)
    {
        AdminEndpoints.NoStore(http);
        return TypedResults.Ok(await CalendarAsync(store, clock, cancellationToken));
    }

    private static async Task<Results<Ok<AdminCalendar>, Conflict, ValidationProblem>> AddAsync(
        AddHolidayRequest request, HttpContext http, IHolidayStore store, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (Validate(request) is { Count: > 0 } problems)
        {
            return TypedResults.ValidationProblem(problems);
        }

        AdminEndpoints.NoStore(http);
        return await store.AddAsync(
            request.ClientRequestId, request.Name.Trim(), request.From, request.To ?? request.From, clock.GetUtcNow(), cancellationToken)
            ? TypedResults.Ok(await CalendarAsync(store, clock, cancellationToken))
            : TypedResults.Conflict();
    }

    private static async Task<Ok<AdminCalendar>> RemoveAsync(
        Guid id, HttpContext http, IHolidayStore store, TimeProvider clock, CancellationToken cancellationToken)
    {
        await store.RemoveAsync(id, cancellationToken);
        AdminEndpoints.NoStore(http);
        return TypedResults.Ok(await CalendarAsync(store, clock, cancellationToken));
    }

    private static async Task<AdminCalendar> CalendarAsync(IHolidayStore store, TimeProvider clock, CancellationToken cancellationToken) =>
        new(SchoolClock.Today(clock), await store.GetAllAsync(cancellationToken));
}
