using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using SlateAi.Api.Features.Admin;

namespace SlateAi.Api.Features.Delivery;

/// <summary>One language of one template in our WhatsApp account, as Meta lists it (T-205).</summary>
/// <param name="Language">Meta's language code.</param>
/// <param name="Status">Meta's word in lower case: "approved", "pending", "rejected", "paused", "disabled", …</param>
public sealed record MetaTemplate(string Name, string Language, string Status);

public static class TemplateListState
{
    public const string Ok = "ok";

    /// <summary>The access token or the business account ID isn't set on this server.</summary>
    public const string NotSet = "notSet";

    /// <summary>Meta answered no: the token has expired, or may not read this account's templates.</summary>
    public const string Refused = "refused";

    public const string Unreachable = "unreachable";
}

/// <param name="State">A <see cref="TemplateListState"/>; the list is empty unless it is ok.</param>
public sealed record MetaTemplates(string State, DateTimeOffset CheckedAt, IReadOnlyList<MetaTemplate> Templates);

/// <param name="Language">Our language code, or Meta's for one we have none for.</param>
/// <param name="Status">Meta's status; "missing" when Meta has no such template in this language.</param>
/// <param name="Sent">The app's settings send it.</param>
/// <param name="Problem">"notApproved": sent by the app, not approved. "unused": approved, not sent by the app. Else null.</param>
public sealed record TemplateLanguage(string Language, string Status, bool Sent, string? Problem);

/// <param name="Kind">As in <see cref="WhatsAppTemplateSetup"/>.</param>
public sealed record TemplateStatus(string Kind, string Name, IReadOnlyList<TemplateLanguage> Languages);

/// <param name="Others">Names of approved templates in the account that the app never uses.</param>
public sealed record TemplateStatusResponse(
    string State, DateTimeOffset CheckedAt, IReadOnlyList<TemplateStatus> Templates, IReadOnlyList<string> Others);

/// <summary>Meta's list against what our settings send (T-205). Pure.</summary>
public static class TemplateStatuses
{
    public const string Approved = "approved";
    public const string Missing = "missing";
    public const string NotApproved = "notApproved";
    public const string Unused = "unused";

    /// <summary>Meta's own sample, which the test send uses (T-40).</summary>
    private const string Sample = "hello_world";

    public static TemplateStatusResponse Compare(MetaTemplates meta, WhatsAppOptions settings)
    {
        if (meta.State != TemplateListState.Ok)
        {
            return new TemplateStatusResponse(meta.State, meta.CheckedAt, [], []);
        }

        var used = Used(settings).Where(u => !string.IsNullOrWhiteSpace(u.Template.Name)).ToList();
        return new TemplateStatusResponse(
            meta.State,
            meta.CheckedAt,
            used.Select(u => new TemplateStatus(u.Kind, u.Template.Name, Languages(u.Template, u.On, meta.Templates))).ToList(),
            meta.Templates
                .Where(t => t.Status == Approved && t.Name != Sample && used.All(u => u.Template.Name != t.Name))
                .Select(t => t.Name).Distinct().Order(StringComparer.Ordinal).ToList());
    }

    private static List<TemplateLanguage> Languages(WhatsAppTemplate template, bool on, IReadOnlyList<MetaTemplate> all)
    {
        var atMeta = all.Where(t => t.Name == template.Name).ToLookup(t => t.Language, t => t.Status);
        var ours = template.Languages.Select(l => (Ours: l.Key, Metas: l.Value)).ToList();
        var rest = atMeta.Select(g => g.Key).Where(code => ours.All(o => o.Metas != code)).Select(code => (Ours: code, Metas: code));
        return ours.Select(l => (Language: l, Sent: on)).Concat(rest.Select(l => (Language: l, Sent: false)))
            .Select(l =>
            {
                var status = atMeta[l.Language.Metas].FirstOrDefault() ?? Missing;
                var problem = l.Sent && status != Approved ? NotApproved : !l.Sent && status == Approved ? Unused : null;
                return new TemplateLanguage(l.Language.Ours, status, l.Sent, problem);
            })
            .OrderBy(l => l.Language, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Each template the app knows, and whether it is in use at all.</summary>
    private static IEnumerable<(string Kind, WhatsAppTemplate Template, bool On)> Used(WhatsAppOptions settings) =>
    [
        (DeliveryLogKind.Evening, settings.Evening, true),
        (DeliveryLogKind.Todays, settings.Todays, true),
        (DeliveryLogKind.CatchUp, settings.CatchUp, true),
        (DeliveryLogKind.WeeklyStar, settings.WeeklyStar, true),
        (WhatsAppSetupEndpoint.ChatLessonKind, settings.ChatLesson.Template, settings.ChatLesson.Enabled),
    ];
}

/// <summary>Meta's list, asked for at most every few minutes however often the page is opened (T-205).</summary>
public sealed class TemplateStatusCache(TimeProvider clock)
{
    public static readonly TimeSpan Keep = TimeSpan.FromMinutes(5);

    /// <summary>A failure is asked again sooner: someone may be fixing it.</summary>
    public static readonly TimeSpan KeepFailure = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim _one = new(1, 1);
    private MetaTemplates? _last;

    public async Task<MetaTemplates> GetAsync(Func<CancellationToken, Task<MetaTemplates>> ask, CancellationToken cancellationToken)
    {
        await _one.WaitAsync(cancellationToken);
        try
        {
            if (_last is { } last && clock.GetUtcNow() < last.CheckedAt + (last.State == TemplateListState.Ok ? Keep : KeepFailure))
            {
                return last;
            }

            return _last = await ask(cancellationToken);
        }
        finally
        {
            _one.Release();
        }
    }
}

/// <summary>The status of each template at Meta, on the WhatsApp setup check (T-205): read only, admin only (D-131).</summary>
public static class TemplateStatusEndpoint
{
    /// <summary>Mapped by <see cref="DeliveryLogEndpoints.MapDeliveryLogEndpoints"/>.</summary>
    public static IEndpointRouteBuilder MapTemplateStatusEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/whatsapp/templates", GetAsync)
            .WithTags("Admin")
            .WithSummary("Whether Meta has approved each WhatsApp template, per language (T-205)")
            .WithDescription(
                "Asks Meta for the account's templates (kept 5 minutes) and compares them with what the settings send: " +
                "problem is \"notApproved\" for a language the app sends and Meta hasn't approved, \"unused\" for one approved " +
                "that the app doesn't send. state says why there is no list: notSet (WhatsApp:AccessToken or " +
                "WhatsApp:BusinessAccountId), refused or unreachable. Changes nothing. Admin only (D-131).");
        return app;
    }

    private static async Task<Ok<TemplateStatusResponse>> GetAsync(
        HttpContext http,
        WhatsAppClient client,
        TemplateStatusCache cache,
        IOptions<WhatsAppOptions> options,
        CancellationToken cancellationToken)
    {
        AdminEndpoints.NoStore(http);
        return TypedResults.Ok(TemplateStatuses.Compare(await cache.GetAsync(client.GetTemplatesAsync, cancellationToken), options.Value));
    }
}
