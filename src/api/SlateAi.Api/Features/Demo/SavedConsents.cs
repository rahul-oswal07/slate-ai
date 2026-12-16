using SlateAi.Api.Data.Entities;

namespace SlateAi.Api.Features.Demo;

/// <summary>A family's consent set on the admin page (T-153), kept across the demo Reset.</summary>
public sealed record SavedConsent(string Consent, DateTimeOffset ChangedAt, Guid? ChangedBy);

public static class SavedConsents
{
    /// <summary>
    /// Puts each consent set on the admin page back on the re-created rows (D-133). The saved numbers come back too, so
    /// without this a family marked No would get messages again after a Reset. Others keep the seed's consent.
    /// </summary>
    public static void Apply(IEnumerable<Child> children, IReadOnlyDictionary<Guid, SavedConsent> saved)
    {
        foreach (var child in children)
        {
            if (saved.TryGetValue(child.Id, out var consent))
            {
                child.Consent = consent.Consent;
                child.ConsentChangedAt = consent.ChangedAt;
                child.ConsentChangedBy = consent.ChangedBy;
            }
        }
    }
}
