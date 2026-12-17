using SlateAi.Api.Data.Entities;
using SlateAi.Api.Features.Audio;
using SlateAi.Api.Features.Demo;

namespace SlateAi.Api.Tests.Features.Demo;

public sealed class DemoSnapshotTests
{
    [Fact]
    public void A_snapshot_file_never_holds_her_greeting()
    {
        // T-172: a copy in a file would outlive her withdrawing her consent (D-44).
        var package = new CatchUpPackage { TargetKey = "M3.ADD", Language = "te", Activity = "{}", CheckItem = "{}", Status = "ready" };

        var snapshot = DemoSnapshot.From(package, null, [Clip(AudioKind.Greeting), Clip(AudioKind.Disclosure), Clip(AudioKind.Script)]);

        Assert.Equal([AudioKind.Disclosure, AudioKind.Script], snapshot.Clips.Select(c => c.Kind));
    }

    private static AudioClip Clip(string kind) =>
        new() { Id = Guid.NewGuid(), Kind = kind, Language = "te", ContentType = "audio/ogg", Bytes = [1, 2], Seconds = 2 };
}
