using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Demo;

namespace SlateAi.Api.Tests.Features.Demo;

/// <summary>A consent set on the admin page comes through the demo Reset (T-153, D-133).</summary>
public sealed class SavedConsentsTests
{
    [Fact]
    public void A_family_marked_no_stays_no_and_the_others_keep_the_seeds_consent()
    {
        var at = new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);
        var admin = Guid.NewGuid();
        Child ravi = Child("Ravi"), meena = Child("Meena");

        SavedConsents.Apply([ravi, meena], new Dictionary<Guid, SavedConsent> { [ravi.Id] = new("no", at, admin) });

        Assert.Equal(("no", at, admin), (ravi.Consent, ravi.ConsentChangedAt, ravi.ConsentChangedBy));
        Assert.Equal(("yes", null, null), (meena.Consent, meena.ConsentChangedAt, meena.ConsentChangedBy));
    }

    private static Child Child(string name) =>
        new() { Id = Guid.NewGuid(), FirstName = name, HomeLanguage = "kn", Consent = "yes" };
}
