using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using SlateAi.Api.Features.Admin;

namespace SlateAi.Api.Features.Delivery;

/// <param name="Kind">A <see cref="DeliveryLogKind"/>, or "chatLesson" for today's message inside the chat (T-106).</param>
/// <param name="Name">The Meta template's name; null when there is none, and then this kind isn't sent.</param>
/// <param name="Languages">Our language codes this kind is sent in.</param>
public sealed record WhatsAppTemplateSetup(string Kind, string? Name, IReadOnlyList<string> Languages);

/// <summary>What this server has for WhatsApp (T-156). Secrets are only ever "set or not", never a value or a part of one.</summary>
/// <param name="Channel">"demo" or "whatsapp".</param>
/// <param name="LastWebhookAt">When a family's tap or reply last came in; null when none has.</param>
public sealed record WhatsAppSetupResponse(
    string Channel, bool AccessTokenSet, bool PhoneNumberIdSet, bool AppSecretSet, bool VerifyTokenSet, bool ChatLesson,
    DateTimeOffset? LastWebhookAt, IReadOnlyList<WhatsAppTemplateSetup> Templates);

/// <summary>The WhatsApp setup check on the delivery log page (T-156): read only, admin only (D-131).</summary>
public static class WhatsAppSetupEndpoint
{
    public const string ChatLessonKind = "chatLesson";

    /// <summary>Mapped by <see cref="DeliveryLogEndpoints.MapDeliveryLogEndpoints"/>.</summary>
    public static IEndpointRouteBuilder MapWhatsAppSetupEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/whatsapp/setup", GetAsync)
            .WithTags("Admin")
            .WithSummary("What this server has set up for WhatsApp (T-156)")
            .WithDescription(
                "The channel, which secrets are set (never their values), whether the lesson goes into the chat, each " +
                "template with the languages it is sent in, and when the webhook last brought something. It asks Meta " +
                "nothing, so a token that is set can still be refused: the test send and /api/admin/whatsapp/templates show that. " +
                "Admin only (D-131).");
        return app;
    }

    private static async Task<Ok<WhatsAppSetupResponse>> GetAsync(
        HttpContext http,
        IDeliveryLogStore store,
        IOptions<DeliveryOptions> delivery,
        IOptions<WhatsAppOptions> whatsApp,
        CancellationToken cancellationToken)
    {
        var settings = whatsApp.Value;
        AdminEndpoints.NoStore(http);
        return TypedResults.Ok(new WhatsAppSetupResponse(
            delivery.Value.Channel, Set(settings.AccessToken), Set(settings.PhoneNumberId), Set(settings.AppSecret),
            Set(settings.VerifyToken), settings.ChatLesson.Enabled, await store.GetLastWebhookAtAsync(cancellationToken),
            [
                Template(DeliveryLogKind.Evening, settings.Evening),
                Template(DeliveryLogKind.Todays, settings.Todays),
                Template(DeliveryLogKind.CatchUp, settings.CatchUp),
                Template(DeliveryLogKind.WeeklyStar, settings.WeeklyStar),
                Template(ChatLessonKind, settings.ChatLesson.Template),
            ]));
    }

    private static bool Set(string? value) => !string.IsNullOrWhiteSpace(value);

    private static WhatsAppTemplateSetup Template(string kind, WhatsAppTemplate template) =>
        Set(template.Name)
            ? new(kind, template.Name, template.Languages.Keys.Order(StringComparer.Ordinal).ToList())
            : new(kind, null, []);
}
